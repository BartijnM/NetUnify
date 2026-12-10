<#
.SYNOPSIS
    Beheer en start van de lokale NetUnify-release: Production, HTTPS, SQLite en lokale accounts.

.DESCRIPTION
    Dit script hoort in de hoofdmap van het releaseartifact (naast app\ en frontend\). Het zet de
    configuratie die buiten Development verplicht is via omgevingsvariabelen van dit proces en roept
    de gepubliceerde API aan:

      migrate   database aanmaken of bijwerken (expliciete actie; de app migreert nooit zelf)
      check     controleren dat er geen openstaande migraties zijn; toont aantallen
      account   lokale accounts beheren (create, set-password, set-role, disable, enable, unlock, list)
      start     de app starten op https://localhost:<poort> (Ctrl+C stopt)

    Alle gegevens staan in -DataDir: de database (netunify.db), de sleutelring (keys\) en standaard de
    Stedin-bestanden (stedin\). Die map hoort buiten het artifact en buiten Git; het script schrijft
    nergens anders. Er bestaat geen standaardaccount en geen standaardwachtwoord.

    Vereist: de ASP.NET Core Runtime 10 (dotnet) en voor start een HTTPS-certificaat voor localhost.
    Zonder eigen certificaat gebruikt Kestrel het ASP.NET Core-ontwikkelcertificaat
    (dotnet dev-certs https --trust). De sessiecookie is buiten Development altijd Secure.

.EXAMPLE
    .\netunify.ps1 migrate -DataDir D:\NetUnifyData
    .\netunify.ps1 account -DataDir D:\NetUnifyData -AccountAction create -User beheerder -Role Admin
    .\netunify.ps1 account -DataDir D:\NetUnifyData -AccountAction list
    .\netunify.ps1 start -DataDir D:\NetUnifyData
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateSet('migrate', 'check', 'account', 'start')]
    [string]$Action,

    [Parameter(Mandatory = $true)]
    [string]$DataDir,

    [ValidateSet('create', 'set-password', 'set-role', 'disable', 'enable', 'unlock', 'list')]
    [string]$AccountAction,

    [string]$User,

    [ValidateSet('Analyst', 'Admin')]
    [string]$Role,

    [ValidateRange(1, 65535)]
    [int]$Port = 7443,

    # Optioneel ander pad naar Middenspanningsverbindingen.shp (met .shx/.dbf/.prj/.cpg ernaast).
    [string]$StedinShapefile,

    # Alleen via een pipe (bijvoorbeeld uit een wachtwoordmanager): de doorgegeven regel wordt het
    # wachtwoord bij create/set-password. Als argument geweigerd, zodat het niet in de shellgeschiedenis komt.
    [Parameter(ValueFromPipeline = $true)]
    [string]$PipedInput
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$piped = $MyInvocation.ExpectingInput
if ($PSBoundParameters.ContainsKey('PipedInput') -and -not $piped) {
    throw 'Geef een wachtwoord nooit als argument; laat de app erom vragen of gebruik een pipe.'
}

$root = $PSScriptRoot
$app = Join-Path $root 'app'
$dll = Join-Path $app 'NetUnify.Api.dll'
$dist = Join-Path $root 'frontend'

if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) { throw "app\NetUnify.Api.dll ontbreekt naast dit script; is het artifact volledig uitgepakt?" }
if (-not (Test-Path -LiteralPath (Join-Path $dist 'index.html') -PathType Leaf)) { throw "frontend\index.html ontbreekt naast dit script." }

$runtimes = & dotnet --list-runtimes 2>$null
if ($LASTEXITCODE -ne 0 -or -not ($runtimes | Where-Object { $_ -like 'Microsoft.AspNetCore.App 10.*' })) {
    throw 'De ASP.NET Core Runtime 10 is niet gevonden (dotnet --list-runtimes). Installeer die eerst.'
}

# Pad ten opzichte van de huidige PowerShell-locatie, ook als de map nog niet bestaat.
$data = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DataDir)
if ($data -match '[;"'']') { throw 'DataDir mag geen ; of aanhalingstekens bevatten (deel van de verbindingsreeks).' }
$fullRoot = [System.IO.Path]::GetFullPath($root).TrimEnd('\') + '\'
if (([System.IO.Path]::GetFullPath($data).TrimEnd('\') + '\').StartsWith($fullRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw 'Kies een DataDir buiten het artifact: database en sleutels horen niet in de releasemap.'
}
if (-not (Test-Path -LiteralPath $data)) { New-Item -ItemType Directory -Path $data | Out-Null }
if (-not $StedinShapefile) { $StedinShapefile = Join-Path $data 'stedin\Middenspanningsverbindingen.shp' }
$stedin = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($StedinShapefile)

$arguments = @($dll, '--contentRoot', $app)
switch ($Action) {
    'migrate' { $arguments += '--storage-action=migrate' }
    'check' { $arguments += '--storage-action=check' }
    'account' {
        if (-not $AccountAction) { throw 'Geef -AccountAction (create, set-password, set-role, disable, enable, unlock of list).' }
        $arguments += "--account-action=$AccountAction"
        if ($AccountAction -ne 'list') {
            if (-not $User) { throw 'Geef -User.' }
            $arguments += "--account-user=$User"
        }
        if ($AccountAction -in @('create', 'set-role')) {
            if (-not $Role) { throw 'Geef -Role (Analyst of Admin).' }
            $arguments += "--account-role=$Role"
        }
    }
    'start' { $arguments += @('--urls', "https://localhost:$Port") }
}

# Alleen voor dit proces en de app; na afloop worden de oude waarden teruggezet.
$settings = [ordered]@{
    ASPNETCORE_ENVIRONMENT        = 'Production'
    Storage__Provider             = 'Sqlite'
    Storage__ConnectionString     = "Data Source=$(Join-Path $data 'netunify.db');Foreign Keys=True;Default Timeout=30"
    Api__KeyRingPath              = (Join-Path $data 'keys')
    Frontend__DistPath            = $dist
    Worker__StedinShapefilePath   = $stedin
}
$previous = @{}
foreach ($name in $settings.Keys) {
    $previous[$name] = [System.Environment]::GetEnvironmentVariable($name, 'Process')
    [System.Environment]::SetEnvironmentVariable($name, $settings[$name], 'Process')
}

$exitCode = 1
Push-Location -LiteralPath $app
try {
    if ($Action -eq 'start') {
        Write-Host "NetUnify start op https://localhost:$Port (Production). Gegevens: $data. Stoppen met Ctrl+C."
    }
    # Native fouten afhandelen via de exitcode, niet via stderr (Windows PowerShell 5.1).
    $ErrorActionPreference = 'Continue'
    if ($piped) {
        # Wachtwoord via een pipe (eerste regel); de app negeert de BOM van Windows PowerShell 5.1.
        $PipedInput | & dotnet @arguments
    } else {
        & dotnet @arguments
    }
    $exitCode = $LASTEXITCODE
} finally {
    $ErrorActionPreference = 'Stop'
    Pop-Location
    foreach ($name in $settings.Keys) {
        [System.Environment]::SetEnvironmentVariable($name, $previous[$name], 'Process')
    }
}
exit $exitCode
