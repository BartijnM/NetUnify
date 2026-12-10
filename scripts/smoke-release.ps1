<#
.SYNOPSIS
    Rooktest van een gebouwd releaseartifact: start, migratie, accounts, rollen en herstart.

.DESCRIPTION
    Werkt uitsluitend met het artifact (netunify.ps1 en app\) en een TIJDELIJKE datamap; de
    demodatabase in data\ wordt niet aangeraakt. Volgorde:

      1. check en start voor migrate moeten mislukken
      2. migrate, check (0 openstaande migraties)
      3. twee accounts via de beheeropdracht, met per run willekeurige wachtwoorden (alleen in geheugen)
      4. start in Production over HTTPS: health, frontend met CSP, SPA-route, /dev en /openapi 404,
         401 zonder sessie, onjuist wachtwoord 401, Analyst leest maar krijgt 403 op een import,
         Admin leest de broncatalogus
      5. optioneel (-StedinShapefile): een echte Stedin-import uit lokale bestanden, zonder netwerk
      6. harde stop van het proces en herstart met dezelfde datamap: dezelfde sessiecookie is nog
         geldig (sleutelring en account bewaard) en de job en publicatie zijn er nog
      7. na de laatste stop: check toont de opgeslagen jobs en publicaties

    Er worden nooit Liander- of Enexis-imports gestart: die vragen live bronnen op. De Analyst-poging
    gebruikt het Stedin-profiel, zodat ook een autorisatiefout geen netwerkverkeer zou opleveren.
    Het HTTPS-certificaat voor localhost moet vertrouwd zijn (dotnet dev-certs https --trust).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\smoke-release.ps1 -ReleaseDir artifacts\netunify-0.1.0
    powershell -ExecutionPolicy Bypass -File scripts\smoke-release.ps1 -ReleaseDir artifacts\netunify-0.1.0 -StedinShapefile data\stedin\Middenspanningsverbindingen.shp
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ReleaseDir,

    [ValidateRange(1024, 65535)]
    [int]$Port = 7543,

    [string]$StedinShapefile,

    # Tijdelijke datamap laten staan voor nader onderzoek (bevat geen wachtwoorden, wel hashes).
    [switch]$KeepData
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$release = (Resolve-Path -LiteralPath $ReleaseDir).ProviderPath
$script = Join-Path $release 'netunify.ps1'
if (-not (Test-Path -LiteralPath $script)) { throw "netunify.ps1 ontbreekt in $release." }
if ($StedinShapefile) { $StedinShapefile = (Resolve-Path -LiteralPath $StedinShapefile).ProviderPath }

$data = Join-Path ([System.IO.Path]::GetTempPath()) ('netunify-smoke-' + [Guid]::NewGuid().ToString('N'))
$base = "https://localhost:$Port"
$shell = (Get-Process -Id $PID).Path
$checks = New-Object System.Collections.Generic.List[string]
$process = $null
$lastOutput = $null
$currentLog = 'geen'

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) {
        if ($null -ne $script:lastOutput) { Write-Host $script:lastOutput }
        throw "MISLUKT: $Message"
    }
    $checks.Add($Message)
    Write-Host "  ok  $Message"
}

function New-Password {
    $bytes = New-Object byte[] 24
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    return [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_')
}

function Invoke-Release {
    # Roept netunify.ps1 aan zoals een gebruiker dat doet (in deze sessie, wachtwoord via een pipe);
    # het script zet zijn omgevingsvariabelen na afloop terug. Geeft exitcode en uitvoer terug.
    param([hashtable]$Arguments, [string]$InputText)
    $Arguments = $Arguments.Clone(); $Arguments.DataDir = $data
    $ErrorActionPreference = 'Continue'
    $global:LASTEXITCODE = 0
    try {
        if ($PSBoundParameters.ContainsKey('InputText')) { $output = $InputText | & $script @Arguments 2>&1 }
        else { $output = & $script @Arguments 2>&1 }
        $code = $LASTEXITCODE
    } catch {
        $output = @($_.Exception.Message); $code = -1
    }
    $script:lastOutput = ($output | ForEach-Object { "$_" }) -join "`n"
    return [pscustomobject]@{ ExitCode = $code; Output = $script:lastOutput }
}

function Quote([string]$Value) { return '"' + $Value + '"' }

function Start-Release {
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Quote $script), 'start',
        '-DataDir', (Quote $data), '-Port', $Port)
    if ($StedinShapefile) { $arguments += @('-StedinShapefile', (Quote $StedinShapefile)) }
    $name = 'app-' + [DateTime]::UtcNow.ToString('HHmmssfff')
    $script:currentLog = $name
    return Start-Process -FilePath $shell -ArgumentList $arguments -PassThru -WindowStyle Hidden `
        -RedirectStandardOutput (Join-Path $data "$name.out.log") -RedirectStandardError (Join-Path $data "$name.err.log")
}

function Stop-Release($Started) {
    # Harde stop van de app (het dotnet-kindproces) en daarna van de PowerShell-schil.
    if ($null -eq $Started) { return }
    Get-CimInstance Win32_Process -Filter "ParentProcessId=$($Started.Id)" |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    if (-not $Started.WaitForExit(20000)) { Stop-Process -Id $Started.Id -Force -ErrorAction SilentlyContinue }
}

function Invoke-Http {
    param([string]$Method = 'GET', [string]$Path, $Session, [hashtable]$Headers = @{}, [string]$Body)
    $request = [System.Net.HttpWebRequest]::Create($base + $Path)
    $request.Method = $Method
    $request.AllowAutoRedirect = $false
    $request.Timeout = 30000
    if ($null -ne $Session) { $request.CookieContainer = $Session }
    foreach ($key in $Headers.Keys) { $request.Headers[$key] = $Headers[$key] }
    if ($PSBoundParameters.ContainsKey('Body')) {
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($Body)
        $request.ContentType = 'application/json'
        $request.ContentLength = $bytes.Length
        $stream = $request.GetRequestStream()
        try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
    }
    try { $response = $request.GetResponse() }
    catch [System.Net.WebException] {
        if ($null -eq $_.Exception.Response) { throw }
        $response = $_.Exception.Response
    }
    try {
        $reader = New-Object System.IO.StreamReader($response.GetResponseStream(), [System.Text.Encoding]::UTF8)
        $text = $reader.ReadToEnd()
        $json = $null
        if ($response.ContentType -match 'json' -and $text) { $json = $text | ConvertFrom-Json }
        return [pscustomobject]@{
            Status = [int]$response.StatusCode; Text = $text; Json = $json
            ContentType = $response.ContentType; Headers = $response.Headers
        }
    } finally { $response.Dispose() }
}

function Wait-Ready([int]$Seconds) {
    $deadline = [DateTime]::UtcNow.AddSeconds($Seconds)
    while ([DateTime]::UtcNow -lt $deadline) {
        if ($process.HasExited) { return $false }
        try { if ((Invoke-Http -Path '/health/ready').Status -eq 200) { return $true } } catch { }
        Start-Sleep -Milliseconds 500
    }
    return $false
}

function Get-Csrf($Session) { return (Invoke-Http -Path '/api/v1/auth/csrf' -Session $Session).Json.token }

function Connect-Account([string]$User, [string]$Password) {
    $session = New-Object System.Net.CookieContainer
    $token = Get-Csrf $session
    $login = Invoke-Http -Method POST -Path '/api/v1/auth/login' -Session $session -Headers @{ 'X-CSRF-TOKEN' = $token } `
        -Body (@{ userName = $User; password = $Password } | ConvertTo-Json -Compress)
    return [pscustomobject]@{ Session = $session; Login = $login }
}

$adminPassword = New-Password
$analystPassword = New-Password
New-Item -ItemType Directory -Path $data | Out-Null
Write-Host "== Rooktest van $release met tijdelijke datamap $data"

try {
    Write-Host '== 1. Zonder migratie'
    $r = Invoke-Release @{ Action = 'check' }
    Assert-True ($r.ExitCode -ne 0) 'check voor migrate meldt openstaande migraties (exitcode niet 0)'
    $process = Start-Release
    $exited = $process.WaitForExit(90000)
    if (-not $exited) { Stop-Release $process }
    Assert-True ($exited -and $process.ExitCode -ne 0) 'start voor migrate weigert te starten'
    $process = $null

    Write-Host '== 2. Migratie'
    $r = Invoke-Release @{ Action = 'migrate' }
    Assert-True ($r.ExitCode -eq 0 -and $r.Output -match 'Storage migrations applied') 'migrate geslaagd'
    $r = Invoke-Release @{ Action = 'check' }
    Assert-True ($r.ExitCode -eq 0 -and $r.Output -match '"pendingMigrations":0') 'check: 0 openstaande migraties'
    $r = Invoke-Release @{ Action = 'migrate' }
    Assert-True ($r.ExitCode -eq 0) 'migrate nogmaals is onschadelijk'

    Write-Host '== 3. Accounts'
    $r = Invoke-Release @{ Action = 'account'; AccountAction = 'list' }
    Assert-True ($r.ExitCode -eq 0 -and $r.Output -match 'nog geen accounts') 'na migrate bestaat geen enkel account'
    $r = Invoke-Release @{ Action = 'account'; AccountAction = 'create'; User = 'beheerder'; Role = 'Admin' } -InputText $adminPassword
    Assert-True ($r.ExitCode -eq 0) 'Admin-account aangemaakt via de beheeropdracht (wachtwoord via stdin)'
    $r = Invoke-Release @{ Action = 'account'; AccountAction = 'create'; User = 'analist'; Role = 'Analyst' } -InputText $analystPassword
    Assert-True ($r.ExitCode -eq 0) 'Analyst-account aangemaakt'
    $r = Invoke-Release @{ Action = 'account'; AccountAction = 'list' }
    Assert-True ($r.Output -match 'beheerder\s+Admin\s+actief' -and $r.Output -match 'analist\s+Analyst\s+actief' -and $r.Output -notmatch [regex]::Escape($adminPassword)) 'list toont beide accounts zonder wachtwoord'

    Write-Host '== 4. Start in Production over HTTPS'
    $process = Start-Release
    Assert-True (Wait-Ready 120) "health/ready 200 op $base"
    $page = Invoke-Http -Path '/'
    Assert-True ($page.Status -eq 200 -and $page.Text -match '<div id="root">' -and $page.Headers['Content-Security-Policy'] -match "frame-ancestors 'none'") 'frontend op dezelfde origin met CSP'
    Assert-True ((Invoke-Http -Path '/kaart').Text -match '<div id="root">') 'SPA-route /kaart krijgt index.html'
    Assert-True ((Invoke-Http -Path ('/dev/jobs/' + [Guid]::NewGuid())).Status -eq 404) 'Development-route /dev bestaat niet (404)'
    Assert-True ((Invoke-Http -Path '/openapi/v1.json').Status -eq 404) 'OpenAPI-document niet gepubliceerd (404)'
    Assert-True ((Invoke-Http -Path '/api/v1/jobs').Status -eq 401) 'API zonder sessie 401'
    Assert-True ((Invoke-Http -Path '/api/v1/jobs' -Headers @{ 'X-User-Role' = 'Admin'; 'X-Role' = 'Admin' }).Status -eq 401) 'roleheaders geven geen toegang (401)'

    $wrong = Connect-Account 'beheerder' ($adminPassword + 'x')
    Assert-True ($wrong.Login.Status -eq 401 -and $wrong.Login.Json.code -eq 'INVALID_CREDENTIALS') 'onjuist wachtwoord 401 INVALID_CREDENTIALS'

    $analyst = Connect-Account 'analist' $analystPassword
    Assert-True ($analyst.Login.Status -eq 200) 'Analyst meldt aan'
    # Alleen de attributen van de sessiecookie zelf (zonder Expires, dus zonder komma's).
    $cookie = if ($analyst.Login.Headers['Set-Cookie'] -match 'NetUnify\.Session=[^;,]*(;[^,]*)?') { $Matches[0] } else { '' }
    Assert-True ($cookie -match '(?i);\s*secure' -and $cookie -match '(?i);\s*httponly' -and $cookie -match '(?i);\s*samesite=strict') 'sessiecookie Secure, HttpOnly, SameSite=Strict'
    Assert-True ((Invoke-Http -Path '/api/v1/jobs' -Session $analyst.Session).Status -eq 200) 'Analyst leest jobs'
    $token = Get-Csrf $analyst.Session
    $denied = Invoke-Http -Method POST -Path '/api/v1/jobs' -Session $analyst.Session `
        -Headers @{ 'X-CSRF-TOKEN' = $token; 'Idempotency-Key' = [Guid]::NewGuid().ToString('N') } -Body '{"sourceProfile":"stedin-mv-sample"}'
    Assert-True ($denied.Status -eq 403) 'Analyst krijgt 403 op het starten van een import'

    $admin = Connect-Account 'beheerder' $adminPassword
    Assert-True ($admin.Login.Status -eq 200 -and $admin.Login.Json.role -eq 'Admin') 'Admin meldt aan'
    $sources = Invoke-Http -Path '/api/v1/sources' -Session $admin.Session
    Assert-True ($sources.Status -eq 200) 'Admin leest de broncatalogus'
    $noCsrf = Invoke-Http -Method POST -Path '/api/v1/jobs' -Session $admin.Session `
        -Headers @{ 'Idempotency-Key' = [Guid]::NewGuid().ToString('N') } -Body '{"sourceProfile":"stedin-mv-sample"}'
    Assert-True ($noCsrf.Status -eq 400) 'Admin-mutatie zonder CSRF-token 400'

    $jobId = $null
    if ($StedinShapefile) {
        Write-Host '== 5. Stedin-import uit lokale bestanden (geen netwerk)'
        $token = Get-Csrf $admin.Session
        $created = Invoke-Http -Method POST -Path '/api/v1/jobs' -Session $admin.Session `
            -Headers @{ 'X-CSRF-TOKEN' = $token; 'Idempotency-Key' = [Guid]::NewGuid().ToString('N') } -Body '{"sourceProfile":"stedin-mv-sample"}'
        Assert-True ($created.Status -eq 202) 'Admin start een Stedin-import (202)'
        $jobId = $created.Json.jobId
        $deadline = [DateTime]::UtcNow.AddMinutes(10)
        do {
            Start-Sleep -Seconds 2
            $job = (Invoke-Http -Path "/api/v1/jobs/$jobId" -Session $admin.Session).Json
        } while ($job.status -in @('queued', 'running') -and [DateTime]::UtcNow -lt $deadline)
        Assert-True ($job.status -eq 'succeeded' -and $job.counts.read -eq 3 -and $job.counts.accepted -eq 3) "Stedin-import geslaagd: gelezen $($job.counts.read), geaccepteerd $($job.counts.accepted), quarantaine $($job.counts.quarantined)"
    } else {
        Write-Host '== 5. Geen -StedinShapefile: importcontrole overgeslagen'
    }

    Write-Host '== 6. Harde stop en herstart met dezelfde datamap'
    Stop-Release $process
    Assert-True ($process.HasExited) 'app gestopt'
    $process = Start-Release
    Assert-True (Wait-Ready 120) 'na herstart opnieuw ready'
    $me = Invoke-Http -Path '/api/v1/auth/me' -Session $admin.Session
    Assert-True ($me.Status -eq 200 -and $me.Json.userName -eq 'beheerder') 'bestaande Admin-sessie geldig na herstart (sleutelring bewaard)'
    $fresh = Connect-Account 'analist' $analystPassword
    Assert-True ($fresh.Login.Status -eq 200) 'Analyst meldt opnieuw aan na herstart (account bewaard)'
    if ($jobId) {
        $job = (Invoke-Http -Path "/api/v1/jobs/$jobId" -Session $fresh.Session).Json
        Assert-True ($job.status -eq 'succeeded' -and $job.counts.accepted -eq 3) 'job na herstart nog geslaagd met dezelfde tellingen'
        $assets = Invoke-Http -Path '/api/v1/assets?operator=Stedin' -Session $fresh.Session
        Assert-True ($assets.Status -eq 200 -and @($assets.Json.features).Count -eq 3) 'gepubliceerde Stedin-assets na herstart: 3'
    }
    $logout = Invoke-Http -Method POST -Path '/api/v1/auth/logout' -Session $admin.Session -Headers @{ 'X-CSRF-TOKEN' = (Get-Csrf $admin.Session) }
    Assert-True ($logout.Status -in @(200, 204)) 'Admin meldt af'
    Assert-True ((Invoke-Http -Path '/api/v1/auth/me' -Session $admin.Session).Status -eq 401) 'na afmelden 401'

    Stop-Release $process
    $process = $null

    Write-Host '== 7. Opgeslagen toestand'
    $r = Invoke-Release @{ Action = 'check' }
    $expected = if ($jobId) { '"jobCount":1,"publishedSnapshotCount":1' } else { '"jobCount":0,"publishedSnapshotCount":0' }
    Assert-True ($r.ExitCode -eq 0 -and $r.Output -match [regex]::Escape($expected)) "check na stop: $expected"

    Write-Host "== Rooktest geslaagd: $($checks.Count) controles"
} catch {
    Write-Host $_.Exception.Message
    Get-ChildItem -LiteralPath $data -Filter "$script:currentLog.*.log" -ErrorAction SilentlyContinue | ForEach-Object {
        Write-Host "--- $($_.Name)"; Get-Content -LiteralPath $_.FullName -Tail 30 | ForEach-Object { Write-Host $_ }
    }
    throw
} finally {
    Stop-Release $process
    if (-not $KeepData) {
        Start-Sleep -Seconds 1
        Remove-Item -LiteralPath $data -Recurse -Force -ErrorAction SilentlyContinue
    } else {
        Write-Host "Datamap bewaard: $data"
    }
}
