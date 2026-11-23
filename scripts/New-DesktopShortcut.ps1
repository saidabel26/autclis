[CmdletBinding()]
param(
    [string]$ExecutablePath = (Join-Path (Split-Path $PSScriptRoot -Parent) 'dist\win-x64\autclis.exe')
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $ExecutablePath)) {
    throw "Published executable not found: $ExecutablePath. Run scripts\\Publish-Windows.ps1 first."
}

$desktop = [Environment]::GetFolderPath([Environment+SpecialFolder]::DesktopDirectory)
$shortcutPath = Join-Path $desktop 'autclis.lnk'
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = (Resolve-Path -LiteralPath $ExecutablePath)
$shortcut.WorkingDirectory = Split-Path $shortcut.TargetPath -Parent
$iconPath = Join-Path (Split-Path $PSScriptRoot -Parent) 'Assets\autclis.ico'
if (-not (Test-Path -LiteralPath $iconPath)) { throw "autclis icon not found: $iconPath" }
$shortcut.IconLocation = "$iconPath,0"
$shortcut.Description = 'autclis — local automation for Windows'
$shortcut.Save()

Write-Output "Shortcut created: $shortcutPath"
