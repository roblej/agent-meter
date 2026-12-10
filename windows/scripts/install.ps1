<#
.SYNOPSIS
  Installs or removes Agent Meter for Windows from GitHub Releases.

.DESCRIPTION
  Installs to %LOCALAPPDATA%\Programs\AgentMeter and creates a Start menu shortcut.
  No administrator rights are needed.

  This file is kept ASCII-only and without a BOM so that `irm ... | iex` works
  in both Windows PowerShell 5.1 and PowerShell 7.

.EXAMPLE
  irm https://raw.githubusercontent.com/roblej/agent-meter/main/windows/scripts/install.ps1 | iex

.EXAMPLE
  ./install.ps1 -Uninstall
#>
[CmdletBinding()]
param(
    [string]$Repo = $(if ($env:AGENT_METER_REPO) { $env:AGENT_METER_REPO } else { 'roblej/agent-meter' }),
    [string]$Version = 'latest',
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\AgentMeter'),
    [switch]$NoLaunch,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$exePath = Join-Path $InstallDir 'AgentMeter.exe'
$shortcutPath = Join-Path ([Environment]::GetFolderPath('Programs')) 'Agent Meter.lnk'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

function Stop-AgentMeter {
    $running = Get-Process -Name 'AgentMeter' -ErrorAction SilentlyContinue
    if (-not $running) { return }

    Write-Host 'Stopping the running Agent Meter...'
    # Ask for a clean exit first so no ghost tray icon is left behind, then force it if needed.
    if (Test-Path $exePath) {
        Start-Process -FilePath $exePath -ArgumentList '--quit' -Wait -ErrorAction SilentlyContinue
    }
    $running | Wait-Process -Timeout 5 -ErrorAction SilentlyContinue
    Get-Process -Name 'AgentMeter' -ErrorAction SilentlyContinue | Stop-Process -Force
}

if ($Uninstall) {
    Stop-AgentMeter
    if (Test-Path $InstallDir) { Remove-Item $InstallDir -Recurse -Force }
    if (Test-Path $shortcutPath) { Remove-Item $shortcutPath -Force }
    Remove-ItemProperty -Path $runKey -Name 'AgentMeter' -ErrorAction SilentlyContinue
    # App ID registered for Windows notifications (see ToastNotifier.cs).
    Remove-Item -Path 'HKCU:\Software\Classes\AppUserModelId\AgentMeter.App' -Recurse -ErrorAction SilentlyContinue
    Write-Host 'Agent Meter was removed. (Settings in %APPDATA%\AgentMeter were kept.)'
    return
}

# Windows PowerShell 5.1 needs TLS 1.2 enabled explicitly for GitHub downloads.
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$isArm = ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') -or ($env:PROCESSOR_ARCHITEW6432 -eq 'ARM64')
$arch = if ($isArm) { 'arm64' } else { 'x64' }
$asset = "AgentMeter-win-$arch.zip"
$baseUrl = if ($Version -eq 'latest') {
    "https://github.com/$Repo/releases/latest/download"
} else {
    "https://github.com/$Repo/releases/download/$Version"
}

$temp = Join-Path ([IO.Path]::GetTempPath()) ("agent-meter-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    $zipPath = Join-Path $temp $asset
    Write-Host "Downloading $baseUrl/$asset"
    Invoke-WebRequest -UseBasicParsing -Uri "$baseUrl/$asset" -OutFile $zipPath

    $sumsPath = Join-Path $temp 'SHA256SUMS-windows.txt'
    try {
        Invoke-WebRequest -UseBasicParsing -Uri "$baseUrl/SHA256SUMS-windows.txt" -OutFile $sumsPath
        $expected = (Get-Content $sumsPath | Where-Object { $_ -match [regex]::Escape($asset) } | ForEach-Object { ($_ -split '\s+')[0] }) | Select-Object -First 1
        $actual = (Get-FileHash -Algorithm SHA256 -Path $zipPath).Hash
        if (-not $expected) {
            Write-Warning "$asset is not listed in SHA256SUMS-windows.txt; skipping checksum verification."
        } elseif ($expected -ne $actual) {
            throw "Checksum mismatch. Expected $expected, got $actual"
        } else {
            Write-Host 'SHA256 checksum verified.'
        }
    } catch [System.Net.WebException] {
        Write-Warning 'SHA256SUMS-windows.txt was not found; skipping checksum verification.'
    }

    Stop-AgentMeter
    if (Test-Path $InstallDir) { Remove-Item $InstallDir -Recurse -Force }
    New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
    Expand-Archive -Path $zipPath -DestinationPath $InstallDir -Force
    Get-ChildItem $InstallDir -Recurse -File | Unblock-File

    if (-not (Test-Path $exePath)) {
        throw "AgentMeter.exe was not found in the archive: $InstallDir"
    }

    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($shortcutPath)
    $shortcut.TargetPath = $exePath
    $shortcut.WorkingDirectory = $InstallDir
    $shortcut.Description = 'AI coding agent usage meter'
    $shortcut.Save()

    Write-Host "Installed: $exePath"
    Write-Host 'Created the "Agent Meter" Start menu shortcut.'

    if (-not $NoLaunch) {
        Start-Process -FilePath $exePath
        Write-Host 'Agent Meter is running. Look for the usage readout next to the clock on your taskbar.'
    }
} finally {
    Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
}
