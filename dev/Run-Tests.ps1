<#
.SYNOPSIS
    Runs the backend tests in Release (so the Debug dev API can stay running),
    printing only the summary and any failures.

.PARAMETER Filter
    Optional dotnet test filter, e.g. "FullyQualifiedName~Dental".

.PARAMETER SamplePdfs
    Folder to write sample PDFs to (tests that render documents save them there
    via SIVAYAANHMS_SAMPLE_PDF_DIR) - for looking at a print by eye.

.EXAMPLE
    .\dev\Run-Tests.ps1
    .\dev\Run-Tests.ps1 -Filter "FullyQualifiedName~Dental"
#>
param([string] $Filter, [string] $SamplePdfs)
. "$PSScriptRoot\_common.ps1"

$server = Get-DevPgServer
$env:SIVAYAANHMS_TEST_PG = $server
$env:SIVAYAANHMS_UAT_PG = $server
if ($SamplePdfs) { New-Item -ItemType Directory -Force $SamplePdfs | Out-Null; $env:SIVAYAANHMS_SAMPLE_PDF_DIR = $SamplePdfs }

$testArgs = @('test', 'tests/SivayaanHMS.Tests', '-c', 'Release', '--nologo', '-v', 'q')
if ($Filter) { $testArgs += @('--filter', $Filter) }
Push-Location $Backend
try {
    dotnet @testArgs 2>&1 |
        Select-String -Pattern ' error |Failed |Passed!|Failed!|Total tests|Assert|Expected|Actual|\.cs:line' |
        Select-Object -First 80
    $code = $LASTEXITCODE
} finally { Pop-Location }
exit $code
