[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\LinkDesk'),
    [switch]$RemoveData
)

$ErrorActionPreference = 'Stop'

# 移除开机自启
Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'LinkDesk' -ErrorAction SilentlyContinue

# 停止运行中的实例
Get-Process -Name 'LinkDesk' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

# 移除快捷方式
$desktopLnk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'LinkDesk.lnk'
$menuLnk = Join-Path ([Environment]::GetFolderPath('StartMenu')) 'Programs\LinkDesk.lnk'
if (Test-Path -LiteralPath $desktopLnk) { Remove-Item -LiteralPath $desktopLnk -Force }
if (Test-Path -LiteralPath $menuLnk) { Remove-Item -LiteralPath $menuLnk -Force }

if (Test-Path -LiteralPath $InstallDir) {
    Remove-Item -LiteralPath $InstallDir -Recurse -Force
}

if ($RemoveData) {
    $dataDir = Join-Path $env:APPDATA 'LinkDesk'
    if (Test-Path -LiteralPath $dataDir) { Remove-Item -LiteralPath $dataDir -Recurse -Force }
}

Write-Host '[LinkDesk] 卸载完成。' -ForegroundColor Green
