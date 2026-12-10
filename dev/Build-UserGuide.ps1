<#
.SYNOPSIS
    Rebuilds docs\USER_GUIDE.pdf from docs\USER_GUIDE.md (images from docs\images).

.DESCRIPTION
    Markdown -> HTML with dev\userguide\md2html.js (Node, no packages), then Microsoft
    Edge headless prints it to PDF (A4). Run after every change to USER_GUIDE.md and
    commit both files together.

.EXAMPLE
    .\dev\Build-UserGuide.ps1
#>
. "$PSScriptRoot\_common.ps1"
$ErrorActionPreference = 'Continue'

$docs = Join-Path $Repo 'docs'
$work = Join-Path $env:TEMP 'sivayaanhms-userguide'
New-Item -ItemType Directory -Force $work | Out-Null
$html = Join-Path $work 'USER_GUIDE.html'
$pdf = Join-Path $docs 'USER_GUIDE.pdf'
$base = ([Uri]((Resolve-Path $docs).Path + '\')).AbsoluteUri

Say 'Markdown -> HTML'
node (Join-Path $PSScriptRoot 'userguide\md2html.js') (Join-Path $docs 'USER_GUIDE.md') $html $base
if ($LASTEXITCODE -ne 0) { Die 'md2html failed' }

$edge = @("${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe", "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { Die 'Microsoft Edge not found' }

Say 'HTML -> PDF (Edge headless)'
$before = if (Test-Path $pdf) { (Get-Item $pdf).LastWriteTime } else { [datetime]::MinValue }
$edgeArgs = @('--headless=new', '--disable-gpu', '--no-pdf-header-footer', "--user-data-dir=$work\edgeprofile",
    "--print-to-pdf=$pdf", ([Uri]$html).AbsoluteUri)
Start-Process -FilePath $edge -ArgumentList $edgeArgs -Wait -WindowStyle Hidden
if (-not (Test-Path $pdf) -or (Get-Item $pdf).LastWriteTime -le $before) { Die 'Edge did not write the PDF' }
'{0}  {1:N0} KB' -f $pdf, ((Get-Item $pdf).Length / 1KB)
