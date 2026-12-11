<#
.SYNOPSIS
    Runs the API locally on http://localhost:5130 against sivayaanhms_localdev,
    creating that database on first run and migrating it at startup.

.DESCRIPTION
    Pair with `npm run dev` in frontend\ (http://localhost:5173).
    Stop this before building the API in Debug - the running API locks its DLLs.
    Dev\Run-Tests.ps1 builds Release, so tests can run while this is up.
    A stable JWT key is kept in dev\devapi.jwtkey (git-ignored) so a restart does
    not sign everyone out.

.PARAMETER Database
    Another local database instead of sivayaanhms_localdev (dev\Run-LoadTest.ps1 uses
    sivayaanhms_loadtest). Must end in _localdev, _loadtest or _test: never a clinic's.

.PARAMETER Port
    Listen on this port instead of 5130 (no launch profile).

.PARAMETER Release
    Build and run Release - how the server runs it, so timings mean something.

.EXAMPLE
    .\dev\Start-DevApi.ps1
    .\dev\Start-DevApi.ps1 -Database sivayaanhms_loadtest -Port 5131 -Release
#>
param([string] $Database, [int] $Port = 0, [switch] $Release)
. "$PSScriptRoot\_common.ps1"
$ErrorActionPreference = 'Continue'
if (-not $Database) { $Database = $DevDbName }
if ($Database -notmatch '_(localdev|loadtest|test)$') { throw "Refusing database '$Database': local databases end in _localdev, _loadtest or _test." }
$DevDbName = $Database

$server = Get-DevPgServer
$psql = Find-Psql
if ($psql) {
    $env:PGPASSWORD = Get-PgPart $server 'Password'
    $pgHost = Get-PgPart $server 'Host'; if (-not $pgHost) { $pgHost = 'localhost' }
    $pgPort = Get-PgPart $server 'Port'; if (-not $pgPort) { $pgPort = '5432' }
    $user = Get-PgPart $server 'Username'
    $exists = & $psql -h $pgHost -p $pgPort -U $user -d postgres -At -c "select 1 from pg_database where datname = '$DevDbName'"
    if ($exists -ne '1') { & $psql -h $pgHost -p $pgPort -U $user -d postgres -q -c "CREATE DATABASE $DevDbName;"; Say "created database $DevDbName" }
    else { Say "using database $DevDbName" }
    Remove-Item Env:PGPASSWORD
} else {
    Say "psql not found - the API will create $DevDbName itself if the role may create databases"
}

$keyFile = Join-Path $PSScriptRoot 'devapi.jwtkey'
if (-not (Test-Path $keyFile)) {
    -join ((48..57) + (97..122) | Get-Random -Count 64 | ForEach-Object { [char]$_ }) | Set-Content $keyFile -NoNewline
}

$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Database__ConnectionString = "$server;Database=$DevDbName"
$env:Database__MigrateOnStartup = 'true'
$env:Jwt__Key = (Get-Content $keyFile -Raw)
$env:Cors__AllowedOrigins__0 = 'http://localhost:5173'
Set-Location $Repo
# Never send anything to anyone from a local API, whatever the config files say.
$env:SivaCom__Enabled = 'false'
$runArgs = @('run', '--project', 'backend\src\SivayaanHMS.Api')
if ($Release) { $runArgs += @('-c', 'Release') }
if ($Port) { $runArgs += @('--no-launch-profile', '--urls', "http://localhost:$Port") } else { $runArgs += @('--launch-profile', 'http') }
dotnet @runArgs
