[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\LinkDesk'),
    [switch]$AutoStart,
    [switch]$Launch
)

$ErrorActionPreference = 'Stop'
$srcDir = $PSScriptRoot
if (!(Test-Path -LiteralPath (Join-Path $srcDir 'LinkDesk.exe'))) {
    throw '请先解压 LinkDesk 发布包并在包含 LinkDesk.exe 的目录内运行 install.ps1。'
}

Write-Host "[LinkDesk] 正在安装到: $InstallDir" -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item -Path (Join-Path $srcDir '*') -Destination $InstallDir -Recurse -Force

# 创建桌面快捷方式
$exePath = Join-Path $InstallDir 'LinkDesk.exe'
$desktopLnk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'LinkDesk.lnk'
$wsh = New-Object -ComObject WScript.Shell
$sc = $wsh.CreateShortcut($desktopLnk)
$sc.TargetPath = $exePath
$sc.WorkingDirectory = $InstallDir
$sc.Description = 'LinkDesk - AI 电脑连接中心'
$sc.Save()

# 创建开始菜单快捷方式
$startMenu = Join-Path ([Environment]::GetFolderPath('StartMenu')) 'Programs'
$menuLnk = Join-Path $startMenu 'LinkDesk.lnk'
$sc2 = $wsh.CreateShortcut($menuLnk)
$sc2.TargetPath = $exePath
$sc2.WorkingDirectory = $InstallDir
$sc2.Description = 'LinkDesk - AI 电脑连接中心'
$sc2.Save()

if ($AutoStart) {
    Set-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'LinkDesk' -Value "`"$exePath`" --tray"
}

Write-Host '[LinkDesk] 安装完成！已创建桌面与开始菜单快捷方式。' -ForegroundColor Green
if ($Launch) {
    Start-Process -FilePath $exePath -WorkingDirectory $InstallDir
}
