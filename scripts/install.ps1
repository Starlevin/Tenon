[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\Tenon'),
    [switch]$AutoStart,
    [switch]$Launch
)

$ErrorActionPreference = 'Stop'
$srcDir = $PSScriptRoot
if (!(Test-Path -LiteralPath (Join-Path $srcDir 'Tenon.exe'))) {
    throw '请先解压 Tenon 发布包并在包含 Tenon.exe 的目录内运行 install.ps1。'
}

Write-Host "[Tenon] 正在安装到: $InstallDir" -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item -Path (Join-Path $srcDir '*') -Destination $InstallDir -Recurse -Force

# 创建桌面与开始菜单快捷方式（不改动用户原有 ok-use Muse 等其他快捷方式与配对文件）
$exePath = Join-Path $InstallDir 'Tenon.exe'
$desktopLnk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Tenon.lnk'
$wsh = New-Object -ComObject WScript.Shell
$sc = $wsh.CreateShortcut($desktopLnk)
$sc.TargetPath = $exePath
$sc.WorkingDirectory = $InstallDir
$sc.Description = 'Tenon · 榫（AI 电脑连接中心）'
$sc.Save()

$startMenu = Join-Path ([Environment]::GetFolderPath('StartMenu')) 'Programs'
$menuLnk = Join-Path $startMenu 'Tenon.lnk'
$sc2 = $wsh.CreateShortcut($menuLnk)
$sc2.TargetPath = $exePath
$sc2.WorkingDirectory = $InstallDir
$sc2.Description = 'Tenon · 榫（AI 电脑连接中心）'
$sc2.Save()

if ($AutoStart) {
    Set-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Tenon' -Value "`"$exePath`" --tray"
}

Write-Host '[Tenon] 安装完成！原有配对与服务均已原样保留。' -ForegroundColor Green
if ($Launch) {
    Start-Process -FilePath $exePath -WorkingDirectory $InstallDir
}
