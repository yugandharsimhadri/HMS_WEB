# Shared by the scripts in dev\. Dot-source it: . "$PSScriptRoot\_common.ps1"
#
# Where the local PostgreSQL login comes from, first match wins - never from the repo:
#   1. dev\dev.local.ps1 (git-ignored) setting $DevPgServer to a connection string
#      with no database name, e.g. "Host=localhost;Port=5432;Username=me;Password=..."
#   2. The env variable SIVAYAANHMS_DEV_PG, same shape.
#   3. The Database section of backend\src\SivayaanHMS.Api\appsettings.Local.json -
#      the same file the tests read (TestDb.cs). Only Host/Port/Username/Password are
#      used; the database name there is ignored on purpose.
# The dev API always runs against its own database, $DevDbName (sivayaanhms_localdev),
# never a clinic's real database.

$ErrorActionPreference = 'Stop'
$Repo      = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$Backend   = Join-Path $Repo 'backend'
$Frontend  = Join-Path $Repo 'frontend'
$Artifacts = Join-Path $Backend 'artifacts'     # git-ignored
$DevDbName = 'sivayaanhms_localdev'

function Say([string] $m) { Write-Host "==> $m" -ForegroundColor Cyan }
function Die([string] $m) { Write-Host "  x $m" -ForegroundColor Red; exit 1 }

function Get-DevPgServer {
    $local = Join-Path $PSScriptRoot 'dev.local.ps1'
    if (Test-Path $local) {
        . $local
        if ($DevPgServer) { return $DevPgServer }
    }
    if ($env:SIVAYAANHMS_DEV_PG) { return $env:SIVAYAANHMS_DEV_PG }
    $settings = Join-Path $Backend 'src\SivayaanHMS.Api\appsettings.Local.json'
    if (Test-Path $settings) {
        $db = (Get-Content $settings -Raw | ConvertFrom-Json).Database
        if ($db -and $db.Username -and $db.Password) {
            $dbHost = if ($db.Host) { $db.Host } else { 'localhost' }
            $port = if ($db.Port) { $db.Port } else { 5432 }
            return "Host=$dbHost;Port=$port;Username=$($db.Username);Password=$($db.Password)"
        }
    }
    Die 'No local PostgreSQL login. Create dev\dev.local.ps1 (see dev\dev.local.example.ps1) or appsettings.Local.json.'
}

# Pulls one key out of an Npgsql connection string ("Password", "Username", ...).
function Get-PgPart([string] $conn, [string] $key) {
    foreach ($part in $conn -split ';') {
        $kv = $part -split '=', 2
        if ($kv.Count -eq 2 -and $kv[0].Trim() -ieq $key) { return $kv[1].Trim() }
    }
    return $null
}

# Zips a folder's contents with forward-slash entry names. Windows PowerShell 5.1's
# Compress-Archive writes "assets\x.js", which Cloudflare Pages and non-Windows unzip
# tools take as a file NAMED "assets\x.js" - no assets folder, so every script is then
# answered with index.html ("Expected a JavaScript module script ... text/html").
function New-Zip([string] $sourceDir, [string] $zipPath) {
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    if (Test-Path $zipPath) { Remove-Item $zipPath }
    $root = (Resolve-Path $sourceDir).Path.TrimEnd('\') + '\'
    $zip = [System.IO.Compression.ZipFile]::Open($zipPath, 'Create')
    try {
        Get-ChildItem $sourceDir -Recurse -File | ForEach-Object {
            $name = $_.FullName.Substring($root.Length).Replace('\', '/')
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $name, 'Optimal')
        }
    } finally { $zip.Dispose() }
}

function Find-Psql {
    $cmd = Get-Command psql -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $found = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\psql.exe' -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1
    if ($found) { return $found.FullName }
    return $null
}
