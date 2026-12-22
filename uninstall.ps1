# Paste Screenshot uninstaller: removes the right-click menu entry, the app package and its folder.
$ErrorActionPreference = 'Continue'

function Test-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    (New-Object Security.Principal.WindowsPrincipal $id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-Admin)) {
    Write-Host 'Asking Windows for administrator rights (click Yes)...' -ForegroundColor Cyan
    $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList @(
        '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"")
    exit $p.ExitCode
}

Get-Process -Name PasteScreenshot -ErrorAction SilentlyContinue | Stop-Process -Force
Get-AppxPackage -AllUsers -Name PasteScreenshot | Remove-AppxPackage -AllUsers
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'PasteScreenshot' -ErrorAction SilentlyContinue
foreach ($k in 'Directory\Background\shell', 'Directory\shell', 'Drive\shell') {
    Remove-Item "HKCU:\Software\Classes\$k\PasteScreenshot" -Recurse -ErrorAction SilentlyContinue
}

$dir = Join-Path $env:LOCALAPPDATA 'Programs\PasteScreenshot'
Set-Location $env:USERPROFILE
Start-Sleep -Milliseconds 500
Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue

if (Get-AppxPackage -AllUsers -Name PasteScreenshot) {
    Write-Host 'Could not remove the package completely. Try restarting your PC and running Uninstall again.' -ForegroundColor Yellow
} else {
    Write-Host 'Paste Screenshot has been removed.' -ForegroundColor Green
}
Start-Sleep 4
