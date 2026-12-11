<#
.SYNOPSIS
    Bereidt een verse demodatamap voor vanuit het releaseartifact en legt het bewijs vast
    (generale repetitie van de demo van 5-8 minuten).

.DESCRIPTION
    Werkt met het artifact (netunify.ps1 en app\) en een NIEUWE, lege datamap buiten de repository.
    De demodatabase data\netunify.db van de ontwikkelomgeving wordt nooit aangeraakt. Volgorde:

      1. migrate en twee accounts (Admin en Analyst) via de beheeropdracht; wachtwoorden worden
         verborgen gevraagd of als PSCredential meegegeven en alleen in het geheugen gebruikt
      2. eerste start ZONDER Stedin-bestanden: de broncatalogus meldt Stedin niet beschikbaar en een
         Stedin-import via de API mislukt echt met SOURCE_FILES_MISSING. Deze job blijft staan, zodat
         'Opnieuw proberen' in de demo live kan worden getoond
      3. herstart MET Stedin-bestanden (-StedinShapefile): een Stedin-import slaagt; een tweede
         Stedin-import wordt tijdens het lezen geannuleerd en de eerste publicatie blijft gelden
      4. live imports van Liander en Enexis (overslaan met -ZonderLiveBronnen). Een onbereikbare bron
         geeft een mislukte job (SOURCE_HTTP_ERROR); het script gaat dan gewoon door en meldt dat
      5. rollen: Analyst leest, maar krijgt 403 op starten, annuleren en opnieuw proberen
      6. exports en mappingversie: GeoJSON telt evenveel features als geaccepteerde records en draagt
         dezelfde mappingversie als job en broncatalogus; de CSV telt de quarantaineregels
      7. inzichten per bron, daarna een harde stop. Het verslag (zonder wachtwoorden) komt in
         <DataDir>\demo-bewijs-<tijd>.md

    Liander en Enexis worden alleen in stap 4 bevraagd, ieder precies een keer. Dit script hoort niet
    in CI: CI roept geen live bronnen aan. Het HTTPS-certificaat voor localhost moet vertrouwd zijn.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts\demo-voorbereiden.ps1 -ReleaseDir artifacts\netunify-0.1.0 -DataDir C:\NetUnifyDemo -StedinShapefile data\stedin\Middenspanningsverbindingen.shp
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ReleaseDir,

    # Nieuwe of lege map buiten de repository en buiten het artifact.
    [Parameter(Mandatory = $true)]
    [string]$DataDir,

    # Pad naar Middenspanningsverbindingen.shp met .shx/.dbf/.prj/.cpg ernaast (wordt alleen gelezen).
    [Parameter(Mandatory = $true)]
    [string]$StedinShapefile,

    [ValidateRange(1024, 65535)]
    [int]$Port = 7443,

    # Zonder deze parameters vraagt het script de gebruikersnaam-wachtwoordparen verborgen.
    [System.Management.Automation.PSCredential]$AdminCredential,
    [System.Management.Automation.PSCredential]$AnalystCredential,

    # Geen Liander- en Enexis-aanroepen (bijvoorbeeld zonder internet).
    [switch]$ZonderLiveBronnen
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$release = (Resolve-Path -LiteralPath $ReleaseDir).ProviderPath
$netunify = Join-Path $release 'netunify.ps1'
if (-not (Test-Path -LiteralPath $netunify)) { throw "netunify.ps1 ontbreekt in $release." }

$data = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DataDir)
$data = [System.IO.Path]::GetFullPath($data).TrimEnd('\')
$repo = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..')).TrimEnd('\')
foreach ($forbidden in @($repo, $release)) {
    if (($data + '\').StartsWith($forbidden + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Kies een DataDir buiten $forbidden; de demodatamap hoort niet in de repository of het artifact."
    }
}
if ((Test-Path -LiteralPath $data) -and @(Get-ChildItem -LiteralPath $data -Force).Count -gt 0) {
    throw "DataDir $data is niet leeg. Kies een nieuwe map; dit script overschrijft geen bestaande demo."
}

$stedin = (Resolve-Path -LiteralPath $StedinShapefile).ProviderPath
foreach ($extension in @('.shp', '.shx', '.dbf', '.prj', '.cpg')) {
    if (-not (Test-Path -LiteralPath ([System.IO.Path]::ChangeExtension($stedin, $extension)))) {
        throw "Stedin-bestand $([System.IO.Path]::ChangeExtension($stedin, $extension)) ontbreekt."
    }
}
if (([System.IO.Path]::GetDirectoryName($stedin) + '\').StartsWith($data + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
    throw 'De Stedin-bestanden mogen niet in de DataDir staan: de eerste start moet zonder Stedin-bestanden.'
}

$listener = $null
try {
    $listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, $Port)
    $listener.Start()
} catch {
    throw "Poort $Port is in gebruik. Stop de andere app of kies -Port."
} finally {
    if ($null -ne $listener) { $listener.Stop() }
}

function Read-NewCredential([string]$DefaultUser, [string]$Role) {
    $user = Read-Host "Gebruikersnaam voor de $Role (Enter = $DefaultUser)"
    if (-not $user) { $user = $DefaultUser }
    $first = Read-Host "Nieuw wachtwoord voor $user (12-128 tekens)" -AsSecureString
    $second = Read-Host "Herhaal het wachtwoord voor $user" -AsSecureString
    $a = [System.Net.NetworkCredential]::new('', $first).Password
    $b = [System.Net.NetworkCredential]::new('', $second).Password
    if ($a -cne $b) { throw "De wachtwoorden voor $user komen niet overeen." }
    return New-Object System.Management.Automation.PSCredential($user, $first)
}

if (-not $AdminCredential) { $AdminCredential = Read-NewCredential 'beheerder' 'Admin' }
if (-not $AnalystCredential) { $AnalystCredential = Read-NewCredential 'analist' 'Analyst' }
if ($AdminCredential.UserName -eq $AnalystCredential.UserName) { throw 'Gebruik twee verschillende accounts.' }

$base = "https://localhost:$Port"
$shell = (Get-Process -Id $PID).Path
$logs = Join-Path $data 'logs'
$process = $null
$lastOutput = $null
$currentLog = 'geen'
$checks = New-Object System.Collections.Generic.List[string]
$report = New-Object System.Collections.Generic.List[string]
$jobs = [ordered]@{}
$warnings = New-Object System.Collections.Generic.List[string]

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) {
        if ($null -ne $script:lastOutput) { Write-Host $script:lastOutput }
        throw "MISLUKT: $Message"
    }
    $checks.Add($Message)
    Write-Host "  ok  $Message"
}

function Write-Warn([string]$Message) {
    $warnings.Add($Message)
    Write-Host "  !!  $Message" -ForegroundColor Yellow
}

function Invoke-Release {
    param([hashtable]$Arguments, [string]$InputText)
    $Arguments = $Arguments.Clone(); $Arguments.DataDir = $data
    $ErrorActionPreference = 'Continue'
    $global:LASTEXITCODE = 0
    try {
        if ($PSBoundParameters.ContainsKey('InputText')) { $output = $InputText | & $netunify @Arguments 2>&1 }
        else { $output = & $netunify @Arguments 2>&1 }
        $code = $LASTEXITCODE
    } catch {
        $output = @($_.Exception.Message); $code = -1
    }
    $script:lastOutput = ($output | ForEach-Object { "$_" }) -join "`n"
    return [pscustomobject]@{ ExitCode = $code; Output = $script:lastOutput }
}

function Quote([string]$Value) { return '"' + $Value + '"' }

function Start-Release([switch]$WithStedin) {
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Quote $netunify), 'start',
        '-DataDir', (Quote $data), '-Port', $Port)
    if ($WithStedin) { $arguments += @('-StedinShapefile', (Quote $stedin)) }
    $name = 'app-' + [DateTime]::Now.ToString('yyyyMMdd-HHmmss')
    $script:currentLog = $name
    return Start-Process -FilePath $shell -ArgumentList $arguments -PassThru -WindowStyle Hidden `
        -RedirectStandardOutput (Join-Path $logs "$name.out.log") -RedirectStandardError (Join-Path $logs "$name.err.log")
}

function Stop-Release($Started) {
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
    $request.Timeout = 60000
    if ($null -ne $Session) { $request.CookieContainer = $Session }
    foreach ($key in $Headers.Keys) { $request.Headers[$key] = $Headers[$key] }
    if ($PSBoundParameters.ContainsKey('Body')) {
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($Body)
        $request.ContentType = 'application/json'
        $request.ContentLength = $bytes.Length
        $stream = $request.GetRequestStream()
        try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
    } elseif ($Method -eq 'POST') {
        $request.ContentLength = 0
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
        return [pscustomobject]@{ Status = [int]$response.StatusCode; Text = $text; Json = $json }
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

function Connect-Account([System.Management.Automation.PSCredential]$Credential) {
    $session = New-Object System.Net.CookieContainer
    $token = Get-Csrf $session
    $body = @{ userName = $Credential.UserName; password = $Credential.GetNetworkCredential().Password } | ConvertTo-Json -Compress
    $login = Invoke-Http -Method POST -Path '/api/v1/auth/login' -Session $session -Headers @{ 'X-CSRF-TOKEN' = $token } -Body $body
    Assert-True ($login.Status -eq 200) "$($Credential.UserName) meldt aan ($($login.Json.role))"
    return $session
}

function Invoke-Mutation($Session, [string]$Path, [string]$Body, [switch]$Idempotent) {
    $headers = @{ 'X-CSRF-TOKEN' = (Get-Csrf $Session) }
    if ($Idempotent) { $headers['Idempotency-Key'] = [Guid]::NewGuid().ToString('N') }
    if ($PSBoundParameters.ContainsKey('Body')) { return Invoke-Http -Method POST -Path $Path -Session $Session -Headers $headers -Body $Body }
    return Invoke-Http -Method POST -Path $Path -Session $Session -Headers $headers
}

function Start-Import($Session, [string]$SourceProfile) {
    $created = Invoke-Mutation $Session '/api/v1/jobs' ('{"sourceProfile":"' + $SourceProfile + '"}') -Idempotent
    Assert-True ($created.Status -eq 202) "Admin start $SourceProfile (202)"
    return $created.Json
}

function Wait-Job($Session, [string]$JobId, [int]$Seconds = 300) {
    $deadline = [DateTime]::UtcNow.AddSeconds($Seconds)
    do {
        Start-Sleep -Milliseconds 500
        $job = (Invoke-Http -Path "/api/v1/jobs/$JobId" -Session $Session).Json
    } while ($job.status -in @('queued', 'running') -and [DateTime]::UtcNow -lt $deadline)
    return $job
}

function Get-Duration($Job) {
    if ($null -eq $Job.startedAt -or $null -eq $Job.finishedAt) { return '-' }
    return ('{0:N1} s' -f ([DateTimeOffset]$Job.finishedAt - [DateTimeOffset]$Job.startedAt).TotalSeconds)
}

function Add-Job([string]$Label, $Job, [string]$Note = '') {
    $jobs[$Label] = [pscustomobject]@{ Label = $Label; Job = $Job; Note = $Note }
}

$started = Get-Date
New-Item -ItemType Directory -Path $logs -Force | Out-Null
Write-Host "== Demovoorbereiding vanuit $release"
Write-Host "   datamap $data, Stedin-bestanden $stedin"

try {
    Write-Host '== 1. Database en accounts'
    $r = Invoke-Release @{ Action = 'migrate' }
    Assert-True ($r.ExitCode -eq 0) 'migrate geslaagd'
    $adminPlain = $AdminCredential.GetNetworkCredential().Password
    $r = Invoke-Release @{ Action = 'account'; AccountAction = 'create'; User = $AdminCredential.UserName; Role = 'Admin' } -InputText $adminPlain
    Assert-True ($r.ExitCode -eq 0) "Admin-account $($AdminCredential.UserName) aangemaakt via de beheeropdracht"
    $analystPlain = $AnalystCredential.GetNetworkCredential().Password
    $r = Invoke-Release @{ Action = 'account'; AccountAction = 'create'; User = $AnalystCredential.UserName; Role = 'Analyst' } -InputText $analystPlain
    Assert-True ($r.ExitCode -eq 0) "Analyst-account $($AnalystCredential.UserName) aangemaakt"
    $adminPlain = $null; $analystPlain = $null

    Write-Host '== 2. Eerste start zonder Stedin-bestanden (foutpad)'
    $process = Start-Release
    Assert-True (Wait-Ready 120) "app ready op $base (Production)"
    $admin = Connect-Account $AdminCredential
    $catalog = (Invoke-Http -Path '/api/v1/sources' -Session $admin).Json.items
    $stedinSource = $catalog | Where-Object { $_.sourceProfile -eq 'stedin-mv-sample' }
    Assert-True (-not $stedinSource.available -and $stedinSource.unavailableReason -eq 'SOURCE_FILES_MISSING') 'broncatalogus: Stedin niet beschikbaar (SOURCE_FILES_MISSING)'
    $failed = Wait-Job $admin (Start-Import $admin 'stedin-mv-sample').jobId
    Assert-True ($failed.status -eq 'failed' -and $failed.errorCode -eq 'SOURCE_FILES_MISSING') 'Stedin-import zonder bestanden mislukt met SOURCE_FILES_MISSING'
    Add-Job 'Stedin zonder bestanden (foutpad, bewust niet herhaald)' $failed
    $failedErrors = Invoke-Http -Path "/api/v1/jobs/$($failed.jobId)/errors" -Session $admin
    $failedAudit = (Invoke-Http -Path "/api/v1/jobs/$($failed.jobId)/audit" -Session $admin).Json.items
    Assert-True ($failedErrors.Status -eq 200 -and @($failedAudit | Where-Object { $_.toStatus -eq 'failed' }).Count -ge 1) 'auditlog van de mislukte job bevat de mislukking'
    Stop-Release $process; $process = $null

    Write-Host '== 3. Herstart met Stedin-bestanden: import en annuleren'
    $process = Start-Release -WithStedin
    Assert-True (Wait-Ready 120) 'app na herstart ready'
    $me = Invoke-Http -Path '/api/v1/auth/me' -Session $admin
    Assert-True ($me.Status -eq 200) 'Admin-sessie geldig na herstart'
    $catalog = (Invoke-Http -Path '/api/v1/sources' -Session $admin).Json.items
    Assert-True (($catalog | Where-Object { $_.sourceProfile -eq 'stedin-mv-sample' }).available) 'broncatalogus: Stedin nu beschikbaar'
    $stedinOk = Wait-Job $admin (Start-Import $admin 'stedin-mv-sample').jobId
    Assert-True ($stedinOk.status -eq 'succeeded') "Stedin-import geslaagd in $(Get-Duration $stedinOk)"
    Add-Job 'Stedin met bestanden' $stedinOk

    $toCancel = Start-Import $admin 'stedin-mv-sample'
    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    do {
        $state = (Invoke-Http -Path "/api/v1/jobs/$($toCancel.jobId)" -Session $admin).Json
        if ($state.status -ne 'queued') { break }
        Start-Sleep -Milliseconds 100
    } while ([DateTime]::UtcNow -lt $deadline)
    $statusAtCancel = $state.status
    $cancel = Invoke-Mutation $admin "/api/v1/jobs/$($toCancel.jobId)/cancel"
    Assert-True ($cancel.Status -eq 202) "annuleren geaccepteerd (status bij annuleren: $statusAtCancel)"
    $cancelled = Wait-Job $admin $toCancel.jobId
    if ($cancelled.status -eq 'cancelled') {
        Assert-True $true "tweede Stedin-import geannuleerd tijdens '$statusAtCancel'"
        Add-Job 'Stedin geannuleerd' $cancelled "geannuleerd tijdens $statusAtCancel"
    } else {
        Write-Warn "tweede Stedin-import was klaar voor het annuleren effect had ($($cancelled.status)); annuleren in de wachtrij wordt getoond"
        $blocker = Start-Import $admin 'stedin-mv-sample'
        $queued = Start-Import $admin 'stedin-mv-sample'
        $cancel = Invoke-Mutation $admin "/api/v1/jobs/$($queued.jobId)/cancel"
        Assert-True ($cancel.Status -eq 202) 'annuleren van een wachtende import geaccepteerd'
        $cancelled = Wait-Job $admin $queued.jobId
        Assert-True ($cancelled.status -eq 'cancelled') 'wachtende Stedin-import geannuleerd'
        Add-Job 'Stedin geannuleerd' $cancelled 'geannuleerd in de wachtrij'
        $null = Wait-Job $admin $blocker.jobId
    }
    $published = Invoke-Http -Path '/api/v1/assets?operator=Stedin' -Session $admin
    $snapshotIds = @($published.Json.metadata.snapshots | ForEach-Object { $_.jobId })
    Assert-True ($published.Status -eq 200 -and $snapshotIds -notcontains $cancelled.jobId -and @($published.Json.features).Count -eq 3) 'geannuleerde import publiceert niets; gepubliceerde Stedin-gegevens blijven 3 assets'

    Write-Host '== 4. Live bronnen'
    if ($ZonderLiveBronnen) {
        Write-Warn 'Liander en Enexis overgeslagen (-ZonderLiveBronnen)'
    } else {
        foreach ($liveProfile in @('liander-lv-sample', 'enexis-mv-sample')) {
            $job = Wait-Job $admin (Start-Import $admin $liveProfile).jobId
            $label = if ($liveProfile -like 'liander*') { 'Liander live' } else { 'Enexis live' }
            if ($job.status -eq 'succeeded') {
                Assert-True $true "$label geslaagd in $(Get-Duration $job): gelezen $($job.counts.read), geaccepteerd $($job.counts.accepted), quarantaine $($job.counts.quarantined)"
                Add-Job $label $job
            } else {
                Write-Warn "$label eindigde als $($job.status) ($($job.errorCode)); de bron antwoordde niet goed. Herhaal later via Opnieuw proberen"
                Add-Job $label $job 'live bron niet goed bereikbaar'
            }
        }
    }

    Write-Host '== 5. Rollen'
    $analyst = Connect-Account $AnalystCredential
    Assert-True ((Invoke-Http -Path '/api/v1/jobs' -Session $analyst).Status -eq 200) 'Analyst leest jobs'
    Assert-True ((Invoke-Http -Path '/api/v1/insights' -Session $analyst).Status -eq 200) 'Analyst leest inzichten'
    $denied = Invoke-Mutation $analyst '/api/v1/jobs' '{"sourceProfile":"stedin-mv-sample"}' -Idempotent
    Assert-True ($denied.Status -eq 403) 'Analyst krijgt 403 op import starten'
    $denied = Invoke-Mutation $analyst "/api/v1/jobs/$($failed.jobId)/retry" -Idempotent
    Assert-True ($denied.Status -eq 403) 'Analyst krijgt 403 op opnieuw proberen'
    $denied = Invoke-Mutation $analyst "/api/v1/jobs/$($failed.jobId)/cancel"
    Assert-True ($denied.Status -eq 403) 'Analyst krijgt 403 op annuleren'
    $still = (Invoke-Http -Path "/api/v1/jobs/$($failed.jobId)" -Session $admin).Json
    Assert-True ($still.status -eq 'failed') 'mislukte Stedin-job staat klaar om in de demo opnieuw te proberen'

    Write-Host '== 6. Exports en mappingversie'
    $catalog = (Invoke-Http -Path '/api/v1/sources' -Session $admin).Json.items
    foreach ($entry in $jobs.Values) {
        $job = $entry.Job
        if ($job.status -ne 'succeeded') { continue }
        $expected = ($catalog | Where-Object { $_.sourceProfile -eq $job.sourceProfile }).mappingVersion
        $geo = Invoke-Http -Path "/api/v1/jobs/$($job.jobId)/exports/assets" -Session $analyst
        $features = @($geo.Json.features)
        Assert-True ($geo.Status -eq 200 -and $features.Count -eq $job.counts.accepted -and $geo.Json.metadata.mappingVersion -eq $job.mappingVersion -and $job.mappingVersion -eq $expected) "$($entry.Label): GeoJSON $($features.Count) features, mapping $($job.mappingVersion) gelijk aan broncatalogus"
        $csv = Invoke-Http -Path "/api/v1/jobs/$($job.jobId)/exports/errors" -Session $analyst
        $rows = @($csv.Text -split "`r?`n" | Where-Object { $_ }).Count - 1
        Assert-True ($csv.Status -eq 200 -and $rows -eq $job.counts.quarantined) "$($entry.Label): CSV met $rows quarantaineregels"
        $entry.Note = (@($entry.Note, "GeoJSON $($features.Count), CSV $rows") | Where-Object { $_ }) -join '; '
    }
    $none = Invoke-Http -Path "/api/v1/jobs/$($failed.jobId)/exports/assets" -Session $analyst
    Assert-True ($none.Status -eq 409 -and $none.Json.code -eq 'RESULT_NOT_AVAILABLE') 'GeoJSON van de mislukte job: 409 RESULT_NOT_AVAILABLE'

    Write-Host '== 7. Inzichten'
    $insights = (Invoke-Http -Path '/api/v1/insights' -Session $analyst).Json
    foreach ($q in @($insights.importQuality)) {
        Assert-True ($null -ne $q.read) "kwaliteit $($q.operator): $($q.accepted)/$($q.read) geaccepteerd, materiaal bekend $($q.knownMaterial), spanning bekend $($q.knownVoltageKv)"
    }
    Stop-Release $process; $process = $null
    $r = Invoke-Release @{ Action = 'check' }
    Assert-True ($r.ExitCode -eq 0) "check na stop: $(($r.Output -split "`n" | Select-Object -Last 1))"

    # Verslag (geen wachtwoorden, geen bronantwoorden).
    $manifest = Get-Content -LiteralPath (Join-Path $release 'release-manifest.json') -Raw | ConvertFrom-Json
    $report.Add("# Demobewijs NetUnify $($started.ToString('yyyy-MM-dd HH:mm'))")
    $report.Add('')
    $report.Add("Release $($manifest.version), bronrevisie $($manifest.sourceRevision). Datamap: $data. Accounts: $($AdminCredential.UserName) (Admin), $($AnalystCredential.UserName) (Analyst).")
    $report.Add('Gemaakt met scripts/demo-voorbereiden.ps1. Liander en Enexis zijn live bevraagd op het genoemde moment; Stedin uit lokale bestanden.')
    $report.Add('')
    $report.Add('| Job | Bronprofiel | Status | Fout | Gelezen | Geaccepteerd | Quarantaine | Mapping | Duur | Opmerking |')
    $report.Add('| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |')
    foreach ($entry in $jobs.Values) {
        $j = $entry.Job
        $c = if ($null -ne $j.counts) { $j.counts } else { [pscustomobject]@{ read = '-'; accepted = '-'; quarantined = '-' } }
        if ($null -ne $j.counts -and -not $j.countsAreFinal) { $entry.Note = (@($entry.Note, 'tellingen voorlopig, niets gepubliceerd') | Where-Object { $_ }) -join '; ' }
        $report.Add("| $($entry.Label) | $($j.sourceProfile) | $($j.status) | $($j.errorCode) | $($c.read) | $($c.accepted) | $($c.quarantined) | $($j.mappingVersion) | $(Get-Duration $j) | $($entry.Note) |")
    }
    $report.Add('')
    $report.Add('## Kwaliteit per gepubliceerde bron')
    $report.Add('')
    $report.Add('| Bron | Gelezen | Geaccepteerd | Quarantaine | Redenen | Spanning bekend | Materiaal bekend |')
    $report.Add('| --- | --- | --- | --- | --- | --- | --- |')
    foreach ($q in @($insights.importQuality)) {
        $reasons = (@($q.quarantineReasons) | ForEach-Object { "$($_.reasonCode) $($_.count)" }) -join ', '
        $report.Add("| $($q.operator) | $($q.read) | $($q.accepted) | $($q.quarantined) | $reasons | $($q.knownVoltageKv) | $($q.knownMaterial) |")
    }
    $report.Add('')
    $report.Add("## Controles ($($checks.Count))")
    $report.Add('')
    foreach ($c in $checks) { $report.Add("- $c") }
    if ($warnings.Count -gt 0) {
        $report.Add('')
        $report.Add('## Waarschuwingen')
        $report.Add('')
        foreach ($w in $warnings) { $report.Add("- $w") }
    }
    $file = Join-Path $data ('demo-bewijs-' + $started.ToString('yyyyMMdd-HHmmss') + '.md')
    [System.IO.File]::WriteAllText($file, ($report -join "`r`n") + "`r`n", (New-Object System.Text.UTF8Encoding($false)))

    Write-Host "== Klaar: $($checks.Count) controles, $($warnings.Count) waarschuwing(en). Verslag: $file"
    Write-Host "   Demo starten: & '$netunify' start -DataDir '$data' -StedinShapefile '$stedin' -Port $Port"
} catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    Get-ChildItem -LiteralPath $logs -Filter "$script:currentLog.*.log" -ErrorAction SilentlyContinue | ForEach-Object {
        Write-Host "--- $($_.Name)"; Get-Content -LiteralPath $_.FullName -Tail 30 | ForEach-Object { Write-Host $_ }
    }
    throw
} finally {
    Stop-Release $process
}
