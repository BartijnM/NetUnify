<#
.SYNOPSIS
    Bouwt het lokale releaseartifact van NetUnify: gepubliceerde API, gebouwde frontend en startscript.

.DESCRIPTION
    Vanuit een checkout, met de SDK uit global.json en Node 24:
      1. npm ci en npm run build (typecheck + Vite) in frontend\
      2. dotnet publish van backend\NetUnify.Api in Release (framework-dependent, zonder apphost)
      3. samenstellen in artifacts\netunify-<versie>\ met app\, frontend\, netunify.ps1 en LEESMIJ.md
      4. controle dat er geen database, sleutels, bronbestanden, certificaten, Development-instellingen
         of test-/E2E-assemblies in zitten
      5. release-manifest.json met SHA-256 per bestand, en een zip met .sha256 ernaast

    Reproduceerbaar betekent hier: dezelfde broncode, lockfile, SDK en Node-versie leveren dezelfde
    bestandsinhoud (vergelijk de manifesten). De zip zelf bevat tijdstempels en verschilt dus wel.
    Het script voert geen tests uit (dat doet CI) en roept geen Git en geen gegevensbronnen aan.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\release.ps1
    powershell -ExecutionPolicy Bypass -File scripts\release.ps1 -OutputRoot C:\Temp\netunify-release -SkipZip
#>
[CmdletBinding()]
param(
    # Standaard de versie uit frontend\package.json.
    [string]$Version,

    # Standaard artifacts\ in de repo (staat in .gitignore).
    [string]$OutputRoot,

    [switch]$SkipZip
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repo = Split-Path -Parent $PSScriptRoot
$frontend = Join-Path $repo 'frontend'
$apiProject = Join-Path $repo 'backend\NetUnify.Api\NetUnify.Api.csproj'
if (-not $OutputRoot) { $OutputRoot = Join-Path $repo 'artifacts' }
$OutputRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)

function Invoke-Checked {
    param([string]$File, [string[]]$Arguments, [string]$WorkingDirectory)
    Push-Location -LiteralPath $WorkingDirectory
    $ErrorActionPreference = 'Continue'
    try {
        & $File @Arguments
        if ($LASTEXITCODE -ne 0) { throw "'$File $($Arguments -join ' ')' faalde met exitcode $LASTEXITCODE." }
    } finally {
        Pop-Location
    }
}

function Get-Output {
    param([string]$File, [string[]]$Arguments, [string]$WorkingDirectory)
    Push-Location -LiteralPath $WorkingDirectory
    $ErrorActionPreference = 'Continue'
    try {
        $text = (& $File @Arguments 2>$null | Out-String).Trim()
        if ($LASTEXITCODE -ne 0) { throw "'$File $($Arguments -join ' ')' faalde met exitcode $LASTEXITCODE." }
        return $text
    } finally {
        Pop-Location
    }
}

# --- Gereedschap -------------------------------------------------------------------------------
$sdk = Get-Output 'dotnet' @('--version') $repo           # global.json bepaalt de SDK
$node = Get-Output 'node' @('--version') $repo
$npm = Get-Output 'npm' @('--version') $repo
if ([int]($node.TrimStart('v').Split('.')[0]) -lt 24) { throw "Node 24 of nieuwer vereist (gevonden: $node)." }

if (-not $Version) {
    $Version = (Get-Content -Raw -LiteralPath (Join-Path $frontend 'package.json') | ConvertFrom-Json).version
}
if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') { throw "Ongeldige versie '$Version' (verwacht bijvoorbeeld 0.1.0)." }

$name = "netunify-$Version"
$target = Join-Path $OutputRoot $name
Write-Host "== NetUnify-release $Version (SDK $sdk, Node $node, npm $npm) naar $target"

# Alleen de eigen doelmap opruimen, nooit iets daarbuiten.
if (Test-Path -LiteralPath $target) {
    $full = [System.IO.Path]::GetFullPath($target)
    if (-not $full.StartsWith([System.IO.Path]::GetFullPath($OutputRoot).TrimEnd('\') + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Doelmap $full ligt niet onder $OutputRoot."
    }
    Remove-Item -LiteralPath $full -Recurse -Force
}
foreach ($file in @("$target.zip", "$target.zip.sha256")) {
    if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
}
New-Item -ItemType Directory -Path $target | Out-Null

# --- Frontend ----------------------------------------------------------------------------------
Write-Host '== Frontend: npm ci en build'
# Zonder installatiescripts: geen enkel pakket heeft ze nodig, en zo gedragen npm 11 en 12 zich gelijk.
Invoke-Checked 'npm' @('ci', '--no-fund', '--ignore-scripts') $frontend
Invoke-Checked 'npm' @('run', 'build') $frontend
Copy-Item -LiteralPath (Join-Path $frontend 'dist') -Destination (Join-Path $target 'frontend') -Recurse

# --- Backend -----------------------------------------------------------------------------------
Write-Host '== Backend: dotnet publish (Release)'
Invoke-Checked 'dotnet' @(
    'publish', $apiProject,
    '--configuration', 'Release',
    '--output', (Join-Path $target 'app'),
    '--nologo',
    "-p:Version=$Version",
    '-p:UseAppHost=false',
    '-p:ContinuousIntegrationBuild=true',
    '-p:TreatWarningsAsErrors=true'
) $repo

# --- Startscript en uitleg ---------------------------------------------------------------------
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'release\netunify.ps1') -Destination $target
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'release\LEESMIJ.md') -Destination $target

# --- Controle: geen privegegevens of ontwikkelbestanden in het artifact -------------------------------
$forbidden = @(
    '*.db', '*.db-shm', '*.db-wal', '*.sqlite', '*.sqlite3',
    '*.shp', '*.shx', '*.dbf', '*.prj', '*.cpg', '*.zip',
    '*.pfx', '*.p12', '*.pem', '*.key', 'key-*.xml',
    '.env', '.env.*', 'appsettings.Development.json', 'appsettings.Local.json',
    'NetUnify.E2EHost*', '*.Tests.dll', '*.tsbuildinfo', '*.map'
)
$files = @(Get-ChildItem -LiteralPath $target -Recurse -File -Force)
$problems = @($files | Where-Object { $file = $_; $forbidden | Where-Object { $file.Name -like $_ } })
$problems += @(Get-ChildItem -LiteralPath $target -Recurse -Directory -Force |
    Where-Object { $_.Name -in @('keys', 'data', 'node_modules', 'stedin') })
if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host "  niet toegestaan: $($_.FullName)" }
    throw 'Het artifact bevat bestanden die er niet in horen; niets gepubliceerd.'
}
foreach ($required in @('app\NetUnify.Api.dll', 'app\appsettings.json', 'frontend\index.html', 'netunify.ps1')) {
    if (-not (Test-Path -LiteralPath (Join-Path $target $required) -PathType Leaf)) { throw "$required ontbreekt in het artifact." }
}

# --- Manifest ----------------------------------------------------------------------------------
$assembly = [System.Reflection.AssemblyName]::GetAssemblyName((Join-Path $target 'app\NetUnify.Api.dll'))
$informational = [System.Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $target 'app\NetUnify.Api.dll')).ProductVersion
$revision = if ($informational -match '\+([0-9a-f]{7,40})$') { $Matches[1] } else { $null }

$prefix = [System.IO.Path]::GetFullPath($target).TrimEnd('\').Length + 1
$entries = @($files | ForEach-Object {
    [pscustomobject]@{
        path   = $_.FullName.Substring($prefix).Replace('\', '/')
        bytes  = $_.Length
        sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    }
})
# Ordinale sortering: gelijk op iedere machine, los van cultuurinstellingen.
$sorted = [System.Collections.Generic.List[object]]::new()
$entries | ForEach-Object { $sorted.Add($_) }
$sorted.Sort([System.Comparison[object]] { param($a, $b) [string]::CompareOrdinal($a.path, $b.path) })

$manifest = [ordered]@{
    name             = $name
    version          = $Version
    assemblyVersion  = $assembly.Version.ToString()
    sourceRevision   = $revision
    sdk              = $sdk
    node             = $node
    npm              = $npm
    requires         = 'ASP.NET Core Runtime 10 (Microsoft.AspNetCore.App 10.x); HTTPS-certificaat voor localhost'
    environment      = 'Production'
    fileCount        = $sorted.Count
    files            = $sorted.ToArray()
}
$json = $manifest | ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText((Join-Path $target 'release-manifest.json'), $json + "`n", (New-Object System.Text.UTF8Encoding($false)))

# --- Zip ---------------------------------------------------------------------------------------
if (-not $SkipZip) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = "$target.zip"
    [System.IO.Compression.ZipFile]::CreateFromDirectory($target, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    [System.IO.File]::WriteAllText("$zip.sha256", "$hash  $name.zip`n", (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "== Zip: $zip"
}

$size = ($files | Measure-Object -Property Length -Sum).Sum / 1MB
Write-Host ("== Klaar: {0} bestanden, {1:N1} MB, revisie {2}" -f $sorted.Count, $size, $(if ($revision) { $revision } else { 'onbekend' }))
