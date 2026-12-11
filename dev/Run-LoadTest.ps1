<#
.SYNOPSIS
    Load test: many clinics on one server, many people using it at once. Fails when
    any request errors or a screen's p95 goes over the limit.

.DESCRIPTION
    1. Makes a fresh local database, sivayaanhms_loadtest (never a clinic's).
    2. Starts a Release API on it at http://localhost:5131 (your dev API on 5130 can
       stay running).
    3. Registers the clinics lt01..ltNN through the API, then fills them with SQL
       (dev\loadtest\seed.sql): patients, medicines, a year of OPD visits and bills.
    4. Runs dev\loadtest\probe.mjs: -Users people spread over the clinics use the busy
       screens (queue, searches, dashboard, month reports) for -Seconds.
    5. Stops the API and drops the database (unless -Keep).

    Run it before a release that touches queries, indexes or the dashboard. Do not run
    it while dev\Run-Tests.ps1 is building - both build the API in Release.
    See docs/PERFORMANCE.md for what the numbers mean and what to do when it fails.

.PARAMETER Quick
    10 clinics, 2 months of data, 40 users for 20 s - a two-minute smoke run.

.EXAMPLE
    .\dev\Run-LoadTest.ps1
    .\dev\Run-LoadTest.ps1 -Quick
    .\dev\Run-LoadTest.ps1 -Clinics 100 -Users 300 -Keep
#>
param(
    [int] $Clinics = 50,
    [int] $Patients = 20000,
    [int] $Products = 3000,
    [int] $Days = 365,
    [int] $VisitsPerDay = 60,
    [int] $SalesPerDay = 40,
    [int] $Users = 150,
    [int] $Seconds = 60,
    [int] $P95LimitMs = 800,
    [switch] $Quick,
    [switch] $Keep)
. "$PSScriptRoot\_common.ps1"
$ErrorActionPreference = 'Continue'

if ($Quick) { $Clinics = 10; $Patients = 2000; $Products = 500; $Days = 60; $Users = 40; $Seconds = 20 }
if ($Clinics -gt 99) { throw 'At most 99 clinics (codes lt01..lt99).' }

$db = 'sivayaanhms_loadtest'
$port = 5131
$base = "http://localhost:$port"
$server = Get-DevPgServer
$psql = Find-Psql
if (-not $psql) { throw 'psql not found - install the PostgreSQL client tools.' }
$env:PGPASSWORD = Get-PgPart $server 'Password'
$pgHost = Get-PgPart $server 'Host'; if (-not $pgHost) { $pgHost = 'localhost' }
$pgPort = Get-PgPart $server 'Port'; if (-not $pgPort) { $pgPort = '5432' }
$pgUser = Get-PgPart $server 'Username'
$env:PGOPTIONS = '-c client_min_messages=warning'
function Invoke-Psql([string] $database, [string[]] $more) { & $psql -h $pgHost -p $pgPort -U $pgUser -d $database @more 2>&1 | ForEach-Object { "$_" } }

Say "fresh database $db"
# FORCE ends the connections it may end; an autovacuum worker it may not (this role is
# not a superuser), so try again for a while - autovacuum gives way within seconds.
function Remove-LoadTestDatabase {
    for ($try = 1; $try -le 20; $try++) {
        $out = Invoke-Psql postgres @('-q', '-c', "DROP DATABASE IF EXISTS $db WITH (FORCE);")
        if (-not ($out -match 'ERROR')) { return }
        Start-Sleep -Seconds 3
    }
    Say "could not drop $db - drop it later: DROP DATABASE $db;"
}
Remove-LoadTestDatabase
Invoke-Psql postgres @('-q', '-c', "CREATE DATABASE $db;")

# A password for the throwaway clinics, made up now and never written down.
$env:LOADTEST_PASSWORD = 'Lt-' + (-join ((48..57) + (65..90) + (97..122) | Get-Random -Count 20 | ForEach-Object { [char]$_ }))

$log = Join-Path $env:TEMP 'sivayaanhms-loadtest-api.log'
Say "starting the API (Release) on $base - log: $log"
$api = Start-Process powershell -PassThru -WindowStyle Hidden -RedirectStandardOutput $log -RedirectStandardError "$log.err" `
    -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "$PSScriptRoot\Start-DevApi.ps1", '-Database', $db, '-Port', $port, '-Release')

$code = 1
try {
    $deadline = (Get-Date).AddMinutes(4)
    do {
        Start-Sleep -Seconds 3
        try { $ready = (Invoke-WebRequest "$base/health/ready" -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 } catch { $ready = $false }
        if ($api.HasExited) { throw "The API stopped while starting - see $log" }
    } until ($ready -or (Get-Date) -gt $deadline)
    if (-not $ready) { throw "The API did not come up in 4 minutes - see $log" }

    Say "registering $Clinics clinics"
    node "$PSScriptRoot\loadtest\probe.mjs" register $base $Clinics
    if ($LASTEXITCODE -ne 0) { throw 'Registering the clinics failed.' }

    Say "filling them: $Patients patients, $Products medicines, $Days days x ($VisitsPerDay visits + $SalesPerDay bills) each"
    Invoke-Psql $db @('-q', '-v', "patients=$Patients", '-v', "products=$Products", '-v', "days=$Days",
        '-v', "visits_per_day=$VisitsPerDay", '-v', "sales_per_day=$SalesPerDay", '-f', "$PSScriptRoot\loadtest\seed.sql")
    if ($LASTEXITCODE -ne 0) { throw 'Seeding failed.' }

    Say "load: $Users people for $Seconds s, p95 limit $P95LimitMs ms"
    node "$PSScriptRoot\loadtest\probe.mjs" run $base $Clinics $Users $Seconds $P95LimitMs
    $code = $LASTEXITCODE

    # Failures once it was listening: on a new database EF logs its first look at the
    # (not yet created) migrations table as a failure, which is expected.
    $lines = Get-Content $log
    $listening = [array]::FindIndex([string[]] $lines, [Predicate[string]] { param($l) $l -match 'Now listening' })
    $failures = @($lines | Select-Object -Skip ([Math]::Max(0, $listening)) | Where-Object { $_ -match '^fail:' }).Count
    if ($failures -gt 0) { Say "the API logged $failures failures - see $log"; $code = 1 }
} finally {
    if (-not $api.HasExited) { taskkill /PID $api.Id /T /F | Out-Null }
    Remove-Item Env:LOADTEST_PASSWORD -ErrorAction SilentlyContinue
    if ($Keep) { Say "kept database $db" }
    else { Start-Sleep -Seconds 2; Remove-LoadTestDatabase }
    Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
}
exit $code
