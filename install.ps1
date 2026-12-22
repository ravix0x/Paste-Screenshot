# Paste Screenshot installer
# Builds the app from source, copies it to %LOCALAPPDATA%\Programs\PasteScreenshot and registers
# the "Paste screenshot here" entry in the Windows 11 File Explorer right-click menu, plus the
# Ctrl+V shortcut helper that starts at sign-in.
#
# Windows only accepts an uncertified app package that contains a program when it is added with
# administrator rights, so this script asks for them once (a standard Windows "Yes/No" prompt).

param([switch]$Elevated)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$exeName = 'PasteScreenshot.exe'

function Test-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    (New-Object Security.Principal.WindowsPrincipal $id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-Admin)) {
    Write-Host 'Asking Windows for administrator rights (click Yes)...' -ForegroundColor Cyan
    $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList @(
        '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-Elevated')
    if ($p.ExitCode -eq 0) {
        # Start the Ctrl+V helper from this normal (non-admin) session.
        Start-Process (Join-Path $env:LOCALAPPDATA "Programs\PasteScreenshot\$exeName") -ArgumentList '--hotkey'
    }
    exit $p.ExitCode
}

$log = Join-Path $here 'install-log.txt'
Start-Transcript -Path $log -Force | Out-Null
trap {
    Write-Host "`nINSTALL FAILED: $_" -ForegroundColor Red
    Write-Host "Details were saved to $log"
    Stop-Transcript | Out-Null
    Read-Host 'Press Enter to close'
    exit 1
}

if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'Paste Screenshot needs Windows 11.' }

Write-Host '[1/4] Building...' -ForegroundColor Cyan
& (Join-Path $here 'build.ps1') | Out-Null

$src  = Join-Path $here 'dist'
$dest = Join-Path $env:LOCALAPPDATA 'Programs\PasteScreenshot'

Write-Host '[2/4] Removing any earlier version...' -ForegroundColor Cyan
$wasInstalled = [bool](Get-AppxPackage -Name PasteScreenshot)
Get-AppxPackage -Name PasteScreenshot | Remove-AppxPackage
Get-Process -Name PasteScreenshot -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
foreach ($k in 'Directory\Background\shell', 'Directory\shell', 'Drive\shell') {
    Remove-Item "HKCU:\Software\Classes\$k\PasteScreenshot" -Recurse -ErrorAction SilentlyContinue
}

Write-Host "[3/4] Copying to $dest..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item "$src\*" $dest -Recurse -Force

Write-Host '[4/4] Adding "Paste screenshot here" and the Ctrl+V shortcut...' -ForegroundColor Cyan
Add-AppxPackage -Path "$dest\PasteScreenshot.msix" -ExternalLocation $dest -AllowUnsigned
# Start the Ctrl+V helper at sign-in (it shows up in Settings > Apps > Startup, where it can be turned off).
Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'PasteScreenshot' -Value "`"$dest\$exeName`" --hotkey"

# After a reinstall File Explorer keeps the old menu registration until it restarts.
if ($wasInstalled) {
    Write-Host 'Restarting File Explorer so it picks up the new version (open folder windows will close)...' -ForegroundColor Cyan
    Stop-Process -Name explorer -Force
    for ($i = 0; $i -lt 20 -and -not (Get-Process explorer -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 500 }
    if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) {
        Write-Host 'File Explorer did not come back by itself: press Ctrl+Shift+Esc, choose "Run new task" and type explorer.' -ForegroundColor Yellow
    }
}

Write-Host "`nDone! Take a screenshot (Win+Shift+S), open any folder and press Ctrl+V," -ForegroundColor Green
Write-Host "or right-click inside it and choose 'Paste screenshot here'." -ForegroundColor Green
if (-not $Elevated) {
    Write-Host 'The Ctrl+V shortcut starts the next time you sign in.' -ForegroundColor Yellow
}
Stop-Transcript | Out-Null
Start-Sleep 4
