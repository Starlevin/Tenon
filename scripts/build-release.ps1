[CmdletBinding()]
param(
    [string]$Version = '3.0.2',
    [switch]$FrameworkDependent
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $root 'src\LinkDesk\LinkDesk.csproj'
$distDir = Join-Path $root 'dist'
$stageDir = Join-Path $distDir "Tenon-v$Version-win-x64"
$zipPath = Join-Path $distDir "Tenon-v$Version-win-x64.zip"
$sumsPath = Join-Path $distDir 'SHA256SUMS.txt'

New-Item -ItemType Directory -Force -Path $distDir | Out-Null
if (Test-Path -LiteralPath $stageDir) { Remove-Item -LiteralPath $stageDir -Recurse -Force }
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }

$selfContained = if ($FrameworkDependent) { 'false' } else { 'true' }
Write-Host "[Tenon] Publishing v$Version (win-x64, self-contained=$selfContained)..." -ForegroundColor Cyan

dotnet publish $csproj `
    -c Release `
    -r win-x64 `
    --self-contained $selfContained `
    -p:Version=$Version `
    -p:PublishSingleFile=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $stageDir

if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $LASTEXITCODE" }

# 随包带上安装/卸载脚本与说明
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'install.ps1') -Destination $stageDir -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'uninstall.ps1') -Destination $stageDir -Force
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $stageDir -Force
if (Test-Path -LiteralPath (Join-Path $root 'web\index.html')) {
    New-Item -ItemType Directory -Force -Path (Join-Path $stageDir 'web') | Out-Null
    Copy-Item -LiteralPath (Join-Path $root 'web\index.html') -Destination (Join-Path $stageDir 'web\index.html') -Force
}
if (Test-Path -LiteralPath (Join-Path $root 'gateway\tenon_gateway.py')) {
    New-Item -ItemType Directory -Force -Path (Join-Path $stageDir 'gateway') | Out-Null
    Copy-Item -Path (Join-Path $root 'gateway\*') -Destination (Join-Path $stageDir 'gateway') -Recurse -Force
}

Write-Host "[Tenon] Packing ZIP..." -ForegroundColor Cyan
Compress-Archive -Path (Join-Path $stageDir '*') -DestinationPath $zipPath -CompressionLevel Optimal

$hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$zipName = Split-Path -Leaf $zipPath
"$hash  $zipName" | Set-Content -LiteralPath $sumsPath -Encoding ascii

Write-Host "[Tenon] Release package ready:" -ForegroundColor Green
Write-Host "  ZIP:    $zipPath"
Write-Host "  SHA256: $hash"
Write-Host "  Sums:   $sumsPath"
