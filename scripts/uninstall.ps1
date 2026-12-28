[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\Tenon'),
    [switch]$RemoveData
)

$ErrorActionPreference = 'Stop'
Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Tenon' -ErrorAction SilentlyContinue
Get-Process -Name 'Tenon' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

$desktopLnk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Tenon.lnk'
$menuLnk = Join-Path ([Environment]::GetFolderPath('StartMenu')) 'Programs\Tenon.lnk'
if (Test-Path -LiteralPath $desktopLnk) { Remove-Item -LiteralPath $desktopLnk -Force }
if (Test-Path -LiteralPath $menuLnk) { Remove-Item -LiteralPath $menuLnk -Force }
if (Test-Path -LiteralPath $InstallDir) { Remove-Item -LiteralPath $InstallDir -Recurse -Force }

if ($RemoveData) {
    $dataDir = Join-Path $env:APPDATA 'LinkDesk'
    if (Test-Path -LiteralPath $dataDir) { Remove-Item -LiteralPath $dataDir -Recurse -Force }
}

Write-Host '[Tenon] 卸载完成。原有配对与第三方服务未受影响。' -ForegroundColor Green
