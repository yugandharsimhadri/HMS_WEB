<#
.SYNOPSIS
    The frontend gate: TypeScript build check and oxlint at zero warnings.
    Both must pass before a commit.

.EXAMPLE
    .\dev\Check-Frontend.ps1
#>
. "$PSScriptRoot\_common.ps1"
Push-Location $Frontend
try {
    Say 'tsc -b'
    npx tsc -b
    if ($LASTEXITCODE -ne 0) { Die 'TypeScript errors' }
    Say 'oxlint (0 warnings allowed)'
    npm run --silent lint:ci
    if ($LASTEXITCODE -ne 0) { Die 'lint warnings' }
    Say 'frontend OK'
} finally { Pop-Location }
