<#
.SYNOPSIS
    Stages the given paths, refuses anything that looks like a secret, commits and pushes.

.DESCRIPTION
    Refuses to commit:
      - settings and key files that hold secrets (appsettings.Local.json,
        appsettings.Production.json, .env, *.jwtkey, dev.local.ps1);
      - private keys;
      - any added line matching a pattern in $SecretPatterns from dev\dev.local.ps1
        (git-ignored: list fragments of your real production secrets there, never here).
    Only the paths you name are staged - other people's work in the tree is left alone.
    Before committing: dev\Run-Tests.ps1 and dev\Check-Frontend.ps1 pass, and the docs
    are updated (CLAUDE.md "Keep the docs current").

.PARAMETER Paths
    What to stage. Use -All to stage every change instead.

.PARAMETER MessageFile
    Commit message file (first line = subject). Or -Message for a one-liner.

.PARAMETER NoPush
    Commit only.

.EXAMPLE
    .\dev\Commit-Push.ps1 -Paths backend,frontend/src,docs,CLAUDE.md -MessageFile msg.txt
#>
param(
    [string[]] $Paths,
    [switch] $All,
    [string] $Message,
    [string] $MessageFile,
    [switch] $NoPush
)
. "$PSScriptRoot\_common.ps1"
# git writes warnings (line endings) to stderr; Windows PowerShell 5.1 turns those into
# errors under Stop. Every step below checks $LASTEXITCODE instead.
$ErrorActionPreference = 'Continue'
Set-Location $Repo

if (-not $Message -and -not $MessageFile) { Die 'Give -Message or -MessageFile.' }
if (-not $Paths -and -not $All) { Die 'Name the -Paths to commit, or pass -All.' }

if ($All) { git add -A } else { git add -- @Paths }
if ($LASTEXITCODE -ne 0) { Die 'git add failed' }

$staged = git diff --cached --name-only
if (-not $staged) { Die 'Nothing staged.' }

$forbidden = $staged | Where-Object { $_ -match '(^|/)(appsettings\.Local\.json|appsettings\.Production\.json|\.env|dev\.local\.ps1)$|\.jwtkey$' }
if ($forbidden) { git reset -q; Die "Refusing secret-bearing files: $($forbidden -join ', ')" }

$SecretPatterns = @()
$local = Join-Path $PSScriptRoot 'dev.local.ps1'
if (Test-Path $local) { . $local }
$patterns = @('-----BEGIN [A-Z ]*PRIVATE KEY-----') + $SecretPatterns
$added = git diff --cached -U0 | Where-Object { $_ -like '+*' -and $_ -notlike '+++*' }
foreach ($p in $patterns) {
    if ($added | Where-Object { $_ -cmatch $p }) { git reset -q; Die 'A staged line matches a secret pattern - unstaged everything. Find it with git diff.' }
}
Say "secret scan clean ($($staged.Count) files)"

if ($MessageFile) { git commit -q -F $MessageFile } else { git commit -q -m $Message }
if ($LASTEXITCODE -ne 0) { Die 'commit failed' }
git log --oneline -1

if (-not $NoPush) {
    git push -q
    if ($LASTEXITCODE -ne 0) { Die 'push failed' }
    Say "pushed to $(git rev-parse --abbrev-ref --symbolic-full-name '@{u}')"
}
