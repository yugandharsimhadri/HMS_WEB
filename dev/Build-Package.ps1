<#
.SYNOPSIS
    Builds the two packages handed to the clinic's server, into backend\artifacts (git-ignored):
      SivayaanHMS-IIS-<date>-<commit>.zip       published API + deploy\Migrate-Database.ps1
                                                + settings template + VERSION.txt
                                                + apply-pending-migrations.sql + lab-catalogue.sql
      SivayaanHMS-Frontend-<date>-<commit>.zip  frontend\dist
    plus apply-pending-migrations.sql beside them.

.DESCRIPTION
    The working tree must be clean (commit first), so a package always matches a commit.
    VERSION.txt is written for you: the commit subjects and the NEW MIGRATIONS since the
    last package (backend\artifacts\last-build.txt, updated after every successful build),
    or since -Since. If there are new migrations it says so in capitals: the database must
    be migrated BEFORE the new API starts (docs\DATABASE_RELEASES.md).

    apply-pending-migrations.sql is idempotent (every migration from InitialCreate, each
    guarded), BOM-free, and safe to run on any version of the database.

    The server's appsettings.Production.json is copied from the newest earlier IIS package
    that has one (or -SettingsFrom), so the package can be unzipped over the old one. It is
    never in git.

.PARAMETER Since
    Commit to describe changes from. Default: the commit in last-build.txt.

.PARAMETER FrontendOnly
    Build just the frontend zip (no API, no migration script).

.PARAMETER Suffix
    Added to the package names, e.g. "plus" or "hotfix".

.EXAMPLE
    .\dev\Build-Package.ps1
    .\dev\Build-Package.ps1 -FrontendOnly
#>
param(
    [string] $Since,
    [switch] $FrontendOnly,
    [string] $SettingsFrom,
    [string] $Suffix
)
. "$PSScriptRoot\_common.ps1"
# dotnet, npm and git write warnings to stderr; Windows PowerShell 5.1 turns those into
# errors under Stop. Each step checks its exit code or its output file instead.
$ErrorActionPreference = 'Continue'

if (git -C $Repo status --porcelain) { Die 'Working tree not clean - commit (dev\Commit-Push.ps1) first.' }
$commit = (git -C $Repo rev-parse --short HEAD).Trim()
$stamp = Get-Date -Format 'yyyyMMdd'
$tag = "$stamp-$commit$(if ($Suffix) { "-$Suffix" })"
New-Item -ItemType Directory -Force $Artifacts | Out-Null

$lastFile = Join-Path $Artifacts 'last-build.txt'
if (-not $Since -and (Test-Path $lastFile)) { $Since = (Get-Content $lastFile -Raw).Trim() }

# ── Frontend ────────────────────────────────────────────────────────────────
Say 'build frontend'
Push-Location $Frontend
try {
    npm run build 2>&1 | Select-String 'built in|error' | Select-Object -First 5
    if ($LASTEXITCODE -ne 0) { Die 'frontend build failed' }
} finally { Pop-Location }
$feZip = Join-Path $Artifacts "SivayaanHMS-Frontend-$tag.zip"
New-Zip (Join-Path $Frontend 'dist') $feZip
$outputs = @($feZip)

if (-not $FrontendOnly) {
    $name = "SivayaanHMS-IIS-$tag"
    $stage = Join-Path $Artifacts "stage\$name"
    Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force (Join-Path $stage 'api'), (Join-Path $stage 'deploy') | Out-Null

    Say 'publish API'
    dotnet publish (Join-Path $Backend 'src\SivayaanHMS.Api') -c Release -r win-x64 --self-contained false -o (Join-Path $stage 'api') -nologo -v q 2>&1 |
        Select-String ' error' | Select-Object -First 5
    if (-not (Test-Path (Join-Path $stage 'api\SivayaanHMS.Api.dll'))) { Die 'publish failed' }

    Say "carry over the server's appsettings.Production.json"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $candidates = if ($SettingsFrom) { @(Get-Item $SettingsFrom) } else {
        Get-ChildItem $Artifacts -Filter 'SivayaanHMS-IIS-*.zip' | Sort-Object LastWriteTime -Descending }
    $carried = $false
    foreach ($zip in $candidates) {
        $archive = [System.IO.Compression.ZipFile]::OpenRead($zip.FullName)
        try {
            $entry = $archive.Entries | Where-Object { ($_.FullName -replace '/', '\') -eq 'api\appsettings.Production.json' } | Select-Object -First 1
            if ($entry) {
                [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $stage 'api\appsettings.Production.json'), $true)
                Say "  from $($zip.Name)"; $carried = $true
            }
        } finally { $archive.Dispose() }
        if ($carried) { break }
    }
    if (-not $carried) { Write-Host '  ! no earlier package has one - the server keeps its own copy (fill the template on a first install)' -ForegroundColor Yellow }

    Copy-Item (Join-Path $Repo 'deploy\Migrate-Database.ps1') (Join-Path $stage 'deploy')
    Copy-Item (Join-Path $Backend 'src\SivayaanHMS.Api\appsettings.Production.json.template') $stage

    Say 'idempotent migration script'
    $sql = Join-Path $stage 'apply-pending-migrations.sql'
    Push-Location $Backend
    try {
        dotnet ef migrations script 20260920032241_InitialCreate --idempotent --project src\SivayaanHMS.Data --startup-project src\SivayaanHMS.Data -o $sql 2>&1 |
            Select-String 'error' | Select-Object -First 3
    } finally { Pop-Location }
    if (-not (Test-Path $sql)) { Die 'migration script failed' }
    $bytes = [System.IO.File]::ReadAllBytes($sql)
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        [System.IO.File]::WriteAllBytes($sql, $bytes[3..($bytes.Length - 1)])
    }

    # The lab's standard analytes and reports for clinics already live; new ones get them on registering.
    $catalogue = 'deploy/sql/lab-catalogue.sql'
    Copy-Item (Join-Path $Repo $catalogue) $stage

    # VERSION.txt: what changed and which migrations are new since the last package.
    $range = if ($Since) { "$Since..HEAD" } else { 'HEAD~10..HEAD' }
    $subjects = git -C $Repo log --format='  - %s' $range
    $newMigrations = git -C $Repo diff --name-only --diff-filter=A $range -- 'backend/src/SivayaanHMS.Data/Migrations/*.cs' |
        Where-Object { $_ -notmatch 'Designer\.cs$' } | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_) }
    $dbLine = if ($newMigrations) {
        "DATABASE CHANGE: new migrations $($newMigrations -join ', ').`r`nRun apply-pending-migrations.sql (idempotent) or deploy\Migrate-Database.ps1 BEFORE starting the new API."
    } else { 'No database change.' }
    if (git -C $Repo diff --name-only $range -- $catalogue) {
        $dbLine += "`r`nLAB CATALOGUE CHANGED: run lab-catalogue.sql once, after any migrations. It only adds what a clinic is missing."
    }
    @"
SivayaanHMS IIS release $tag
Built $(Get-Date -Format 'yyyy-MM-dd HH:mm') from commit $commit$(if ($Since) { ", changes since $Since" })
$dbLine
Changes:
$($subjects -join "`r`n")
"@ | Set-Content (Join-Path $stage 'VERSION.txt') -Encoding ascii

    Say 'zip API'
    $apiZip = Join-Path $Artifacts "$name.zip"
    New-Zip $stage $apiZip
    Copy-Item $sql (Join-Path $Artifacts 'apply-pending-migrations.sql') -Force
    Remove-Item $stage -Recurse -Force
    $outputs = @($apiZip, $feZip, (Join-Path $Artifacts 'apply-pending-migrations.sql'))
    Set-Content $lastFile $commit -NoNewline
    if ($newMigrations) { Write-Host "  ! DATABASE CHANGE: $($newMigrations -join ', ')" -ForegroundColor Yellow }
}

Get-Item $outputs | ForEach-Object { '{0}  {1:N0} KB' -f $_.FullName, ($_.Length / 1KB) }
