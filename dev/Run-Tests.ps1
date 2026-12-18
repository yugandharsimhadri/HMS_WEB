<#
.SYNOPSIS
    Runs the backend tests in Release (so the Debug dev API can stay running),
    printing only the summary and any failures.

.PARAMETER Filter
    Optional dotnet test filter, e.g. "FullyQualifiedName~Dental".

.PARAMETER Suite
    One suite only: Dev (no database), QA (one module on a real database) or Integration
    (where parts meet). Each test class carries its suite - docs/architecture/TESTING.md.
    Negative runs the classes marked as all refusals (Kind=Negative) instead.
    .\dev\Run-AllTests.ps1 runs every suite and reports them side by side.

.PARAMETER SamplePdfs
    Folder to write sample PDFs to (tests that render documents save them there
    via SIVAYAANHMS_SAMPLE_PDF_DIR) - for looking at a print by eye.

.EXAMPLE
    .\dev\Run-Tests.ps1
    .\dev\Run-Tests.ps1 -Filter "FullyQualifiedName~Dental"
    .\dev\Run-Tests.ps1 -Suite QA
#>
param([string] $Filter, [ValidateSet('Dev', 'QA', 'Integration', 'Negative')] [string] $Suite, [string] $SamplePdfs)
. "$PSScriptRoot\_common.ps1"
# xUnit writes a failing test to stderr; under Stop PowerShell ended the run there,
# before the failure's message and line were printed. Keep going and show them.
$ErrorActionPreference = 'Continue'

$server = Get-DevPgServer
$env:SIVAYAANHMS_TEST_PG = $server
$env:SIVAYAANHMS_UAT_PG = $server
if ($SamplePdfs) { New-Item -ItemType Directory -Force $SamplePdfs | Out-Null; $env:SIVAYAANHMS_SAMPLE_PDF_DIR = $SamplePdfs }

# The console logger at normal verbosity is what prints a failure's message and line;
# at -v q alone a failing run said only "Failed: 1". Everything else is filtered out below.
$testArgs = @('test', 'tests/SivayaanHMS.Tests', '-c', 'Release', '--nologo', '-v', 'q', '--logger', 'console;verbosity=normal')
# Negative is not a suite but a mark (Kind=Negative) on the classes that are all refusals.
$suiteFilter = if ($Suite -eq 'Negative') { 'Kind=Negative' } elseif ($Suite) { "Category=$Suite" }
if ($Filter -and $suiteFilter) { $Filter = "($Filter)&$suiteFilter" } elseif ($suiteFilter) { $Filter = $suiteFilter }
if ($Filter) { $testArgs += @('--filter', $Filter) }
Push-Location $Backend
try {
    dotnet @testArgs 2>&1 | ForEach-Object { "$_" } |
        Select-String -CaseSensitive -Pattern ' error |^\s+Failed [A-Z]|^Test Run|^Total tests|^\s+(Passed|Failed): |^\s+Total time|^\s+Assert|^\s*(Expected|Actual|Collection|Not found):|\.cs:line' |
        Select-Object -First 80
    $code = $LASTEXITCODE
} finally { Pop-Location }
exit $code
