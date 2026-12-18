<#
.SYNOPSIS
    Runs the browser tests (backend\tests\SivayaanHMS.UatTests): a real browser, the real
    API and a new throwaway database. Needs nothing running; uses its own ports.

.DESCRIPTION
    -Calls runs only the count of what each screen asks the API for, prints the table, and
    fails when a screen asks for more than its limit (docs\architecture\MODULAR_API_PLAN.md).
    See backend\tools\SivayaanHMS.Automation\README.md for how the suite works.

    -Suite UAT runs the browser journeys only; -Suite Integration the API's negative sweep
    (ApiNegativeTests: every endpoint called over HTTP, no browser); -Suite Negative the
    classes that are all refusals, from both.

.EXAMPLE
    .\dev\Run-BrowserTests.ps1
    .\dev\Run-BrowserTests.ps1 -Calls
    .\dev\Run-BrowserTests.ps1 -Suite Integration
    .\dev\Run-BrowserTests.ps1 -Filter "FullyQualifiedName~PatientEdit"
#>
param([string] $Filter, [switch] $Calls, [ValidateSet('UAT', 'Integration', 'Negative')] [string] $Suite)
. "$PSScriptRoot\_common.ps1"
$ErrorActionPreference = 'Continue'

$env:SIVAYAANHMS_UAT_PG = Get-DevPgServer
if ($Calls) { $Filter = 'FullyQualifiedName~ScreenCalls' }
$testArgs = @('test', 'tests/SivayaanHMS.UatTests', '-c', 'Release', '--nologo', '-v', 'q', '--logger', 'console;verbosity=detailed')
$suiteFilter = if ($Suite -eq 'Negative') { 'Kind=Negative' } elseif ($Suite) { "Category=$Suite" }
if ($Filter -and $suiteFilter) { $Filter = "($Filter)&$suiteFilter" } elseif ($suiteFilter) { $Filter = $suiteFilter }
if ($Filter) { $testArgs += @('--filter', $Filter) }

# The detailed logger prints every browser step; keep the results, any failure, and the counts.
$keep = ' error |^\s+(Passed|Failed) |^Test Run|^Total tests|^\s+(Passed|Failed): |^\s+Total time|^Reason:|^Screenshot:|^\s*\d+ operations called|^\s+(GET|POST|PUT|DELETE) /.* -> \d'
if ($Calls) { $keep += '|^\s+- .*\(limit \d+\)' }
Push-Location $Backend
try {
    dotnet @testArgs 2>&1 | ForEach-Object { "$_" } | Select-String -CaseSensitive -Pattern $keep
    $code = $LASTEXITCODE
} finally { Pop-Location }
exit $code
