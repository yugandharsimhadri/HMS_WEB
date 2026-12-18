<#
.SYNOPSIS
    The whole system, suite by suite: the frontend gate, the Dev, QA and Integration backend
    suites, the API's negative sweep and the browser (UAT) journeys, and optionally the load
    test - with one table of results and a report.

.DESCRIPTION
    Suites (docs/architecture/TESTING.md):
      Static       tsc + oxlint at 0 warnings (Check-Frontend.ps1)
      Dev          one piece of logic, no database
      QA           one module's business rules on a real PostgreSQL database
      Integration  where parts meet: modules, controllers, HTTP pipeline, migrations, tenancy,
                   concurrency - and the running API swept over HTTP (ApiNegativeTests)
      UAT          a clinic user's journey in a real browser
      Performance  Run-LoadTest.ps1 -Quick (with -Load) or the full run (-FullLoad)

    A test's suite is its class's [Trait("Category", ...)]; "Negative" counts the classes marked
    [Trait("Kind", "Negative")] and the tests whose names say a refusal (refused, cannot,
    never, not, wrong, invalid, ...). Results, logs and report.md go to
    backend\artifacts\test-run-<time>\ (git-ignored). Exits 1 if anything failed.

.PARAMETER Load
    Also run the quick load test (~2 min).

.PARAMETER FullLoad
    Also run the full load test (50 clinics) - before a release.

.PARAMETER SkipBrowser
    Leave out the browser project (the API sweep and the UAT journeys).

.EXAMPLE
    .\dev\Run-AllTests.ps1 -Load
#>
param([switch] $Load, [switch] $FullLoad, [switch] $SkipBrowser)
. "$PSScriptRoot\_common.ps1"
$ErrorActionPreference = 'Continue'

$started = Get-Date
$out = Join-Path $Artifacts ('test-run-' + $started.ToString('yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force $out | Out-Null
$server = Get-DevPgServer
$env:SIVAYAANHMS_TEST_PG = $server
$env:SIVAYAANHMS_UAT_PG = $server

$NegativeName = '(?i)refus|reject|cannot|never|_not_|^not_|nothing|wrong|invalid|forbid|denied|closed|blocked|stale|unknown|missing|duplicate|twice|exceed|beyond|outside|another_clinic|isolat|no_longer|locked|forged|altered'

# --- which suite each test class is in, read from the [Trait] lines above it -----------------
$classes = @{}
Get-ChildItem (Join-Path $Backend 'tests') -Recurse -Filter *.cs |
    Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } | ForEach-Object {
        $text = [IO.File]::ReadAllText($_.FullName)
        $pattern = '(?ms)\[Trait\("Category", TestCategory\.(\w+)\)\]\s*(\[Trait\("Kind", TestCategory\.Negative\)\]\s*)?public (?:sealed |abstract )*(?:partial )?class (\w+)'
        foreach ($m in [regex]::Matches($text, $pattern)) {
            $classes[$m.Groups[3].Value] = @{ Category = $m.Groups[1].Value; Negative = $m.Groups[2].Success }
        }
    }

# --- run each piece -------------------------------------------------------------------------
$steps = [ordered]@{}
function Invoke-Step([string] $name, [scriptblock] $body) {
    Say $name
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $code = & $body
    $steps[$name] = @{ Code = $code; Seconds = [int]$watch.Elapsed.TotalSeconds }
    $verdict = if ($code -eq 0) { 'passed' } else { "FAILED (exit $code)" }
    Write-Host ("    {0} in {1}s" -f $verdict, $steps[$name].Seconds)
}

function Invoke-Script([string] $script, [string[]] $arguments, [string] $log) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot $script) @arguments *> $log
    return $LASTEXITCODE
}

function Invoke-TestProject([string] $project, [string] $trx, [string] $log) {
    Push-Location $Backend
    try {
        dotnet test $project -c Release --nologo -v q --logger "trx;LogFileName=$trx" --results-directory $out *> $log
        return $LASTEXITCODE
    } finally { Pop-Location }
}

Invoke-Step 'Static: frontend gate (tsc, oxlint)' { Invoke-Script 'Check-Frontend.ps1' @() (Join-Path $out 'frontend.log') }
Invoke-Step 'Backend tests: Dev, QA, Integration' { Invoke-TestProject 'tests/SivayaanHMS.Tests' 'backend.trx' (Join-Path $out 'backend.log') }
if (-not $SkipBrowser) {
    Invoke-Step 'API sweep and browser journeys: Integration, UAT' { Invoke-TestProject 'tests/SivayaanHMS.UatTests' 'browser.trx' (Join-Path $out 'browser.log') }
}
if ($Load -or $FullLoad) {
    $loadArgs = if ($FullLoad) { @() } else { @('-Quick') }
    Invoke-Step 'Performance: load test' { Invoke-Script 'Run-LoadTest.ps1' $loadArgs (Join-Path $out 'load.log') }
}

# --- results by suite -----------------------------------------------------------------------
$results = foreach ($trx in Get-ChildItem $out -Filter *.trx) {
    [xml] $doc = Get-Content $trx.FullName -Raw
    foreach ($r in $doc.TestRun.Results.UnitTestResult) {
        $name = $r.testName
        $plain = ($name -split '\(')[0]
        $parts = $plain.Split('.')
        $class = $parts[$parts.Length - 2]
        $method = $parts[$parts.Length - 1]
        $info = $classes[$class]
        $message = ''
        if ($r.Output -and $r.Output.ErrorInfo) { $message = (($r.Output.ErrorInfo.Message -split "`n") | Select-Object -First 3) -join ' ' }
        [pscustomobject]@{
            Suite    = if ($info) { $info.Category } else { 'Uncategorised' }
            Class    = $class
            Name     = $name
            Outcome  = $r.outcome
            Negative = [bool]($info -and $info.Negative) -or ($method -match $NegativeName)
            Message  = $message
        }
    }
}

$about = [ordered]@{
    Dev           = 'One piece of logic, no database: calculations, document layouts, rules read off the code'
    QA            = "One module's business rules on a real PostgreSQL database"
    Integration   = 'Where parts meet: modules, controllers, HTTP, migrations, tenancy, concurrency, the API swept over HTTP'
    UAT           = "A clinic user's journey in a real browser against the real API"
    Uncategorised = 'Test classes with no suite - give each a [Trait("Category", ...)]'
}

$rows = @()
$frontend = $steps['Static: frontend gate (tsc, oxlint)']
$rows += [pscustomobject]@{ Suite = 'Static'; Tests = '-'; Passed = '-'; Failed = $(if ($frontend.Code -eq 0) { 0 } else { 1 }); Skipped = '-'; Negative = '-'; Covers = 'TypeScript build and oxlint at zero warnings' }
foreach ($suite in $about.Keys) {
    $set = @($results | Where-Object Suite -eq $suite)
    if ($set.Count -eq 0 -and $suite -eq 'Uncategorised') { continue }
    $rows += [pscustomobject]@{
        Suite    = $suite
        Tests    = $set.Count
        Passed   = @($set | Where-Object Outcome -eq 'Passed').Count
        Failed   = @($set | Where-Object { $_.Outcome -eq 'Failed' }).Count + $(if ($suite -eq 'Uncategorised') { $set.Count } else { 0 })
        Skipped  = @($set | Where-Object { $_.Outcome -notin 'Passed', 'Failed' }).Count
        Negative = @($set | Where-Object Negative).Count
        Covers   = $about[$suite]
    }
}
if ($steps.Contains('Performance: load test')) {
    $loadStep = $steps['Performance: load test']
    $rows += [pscustomobject]@{ Suite = 'Performance'; Tests = '-'; Passed = '-'; Failed = $(if ($loadStep.Code -eq 0) { 0 } else { 1 }); Skipped = '-'; Negative = '-'; Covers = $(if ($FullLoad) { 'Load test, 50 clinics' } else { 'Quick load test: p95 under 800 ms, no errors' }) }
}

$total = @($results).Count
$failedTests = @($results | Where-Object Outcome -eq 'Failed')
$stepFailures = @($steps.Keys | Where-Object { $steps[$_].Code -ne 0 })
$ok = $failedTests.Count -eq 0 -and $stepFailures.Count -eq 0 -and -not ($results | Where-Object Suite -eq 'Uncategorised')

Write-Host ''
$rows | Format-Table Suite, Tests, Passed, Failed, Skipped, Negative -AutoSize | Out-String | Write-Host
if ($failedTests.Count -gt 0) {
    Write-Host 'Failed:' -ForegroundColor Red
    $failedTests | ForEach-Object { Write-Host "  [$($_.Suite)] $($_.Name)" -ForegroundColor Red; if ($_.Message) { Write-Host "      $($_.Message)" } }
}
foreach ($s in $stepFailures) { Write-Host "  Step failed: $s (log in $out)" -ForegroundColor Red }

# --- report ---------------------------------------------------------------------------------
$md = New-Object System.Text.StringBuilder
[void]$md.AppendLine("# Test run, $($started.ToString('d MMM yyyy HH:mm'))")
[void]$md.AppendLine('')
[void]$md.AppendLine("Branch ``$(git -C $Repo rev-parse --abbrev-ref HEAD)`` at ``$(git -C $Repo rev-parse --short HEAD)``; $total tests in $([int]((Get-Date) - $started).TotalMinutes) min. Result: **$(if ($ok) { 'all passed' } else { 'FAILURES' })**.")
[void]$md.AppendLine('')
[void]$md.AppendLine('| Suite | Tests | Passed | Failed | Skipped | Negative | Covers |')
[void]$md.AppendLine('|---|---:|---:|---:|---:|---:|---|')
foreach ($r in $rows) { [void]$md.AppendLine("| $($r.Suite) | $($r.Tests) | $($r.Passed) | $($r.Failed) | $($r.Skipped) | $($r.Negative) | $($r.Covers) |") }
[void]$md.AppendLine('')
[void]$md.AppendLine('Negative = classes marked `[Trait("Kind", "Negative")]` and tests whose names say a refusal.')
[void]$md.AppendLine('')
[void]$md.AppendLine('## Steps')
[void]$md.AppendLine('')
foreach ($k in $steps.Keys) { [void]$md.AppendLine("- $k - $(if ($steps[$k].Code -eq 0) { 'passed' } else { 'FAILED' }), $($steps[$k].Seconds) s") }
if ($failedTests.Count -gt 0) {
    [void]$md.AppendLine('')
    [void]$md.AppendLine('## Failed')
    [void]$md.AppendLine('')
    foreach ($f in $failedTests) { [void]$md.AppendLine("- [$($f.Suite)] ``$($f.Name)`` - $($f.Message)") }
}
[void]$md.AppendLine('')
[void]$md.AppendLine('## Tests by suite and class')
foreach ($suite in $about.Keys) {
    $set = @($results | Where-Object Suite -eq $suite)
    if ($set.Count -eq 0) { continue }
    [void]$md.AppendLine('')
    [void]$md.AppendLine("### $suite ($($set.Count))")
    [void]$md.AppendLine('')
    foreach ($g in ($set | Group-Object Class | Sort-Object Name)) {
        $passed = @($g.Group | Where-Object Outcome -eq 'Passed').Count
        $neg = @($g.Group | Where-Object Negative).Count
        [void]$md.AppendLine("- ``$($g.Name)`` - $passed/$($g.Count) passed$(if ($neg) { ", $neg negative" })")
    }
}
$report = Join-Path $out 'report.md'
[IO.File]::WriteAllText($report, $md.ToString(), (New-Object System.Text.UTF8Encoding $false))
Write-Host "Report: $report"

if ($ok) { Say 'everything passed' } else { exit 1 }
