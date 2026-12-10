<#
.SYNOPSIS
  Tests Agent Meter for Windows and packages it as single-file zips.

.DESCRIPTION
  Produces windows/dist/AgentMeter-win-<arch>.zip and SHA256SUMS-windows.txt.
  The app is published self-contained as a single file, so it runs on PCs
  without the .NET runtime installed.

.EXAMPLE
  ./windows/scripts/publish.ps1
  ./windows/scripts/publish.ps1 -Runtime x64,arm64
#>
[CmdletBinding()]
param(
    # x64, arm64 (several: -Runtime x64,arm64)
    [string[]]$Runtime = @('x64'),
    [string]$Configuration = 'Release',
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'

# With `powershell -File`, "x64,arm64" arrives as a single string, so split it here.
$Runtime = @($Runtime | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim().ToLowerInvariant() } | Where-Object { $_ })
foreach ($arch in $Runtime) {
    if ($arch -notin @('x64', 'arm64')) {
        throw "Unsupported runtime: $arch (use x64 or arm64)"
    }
}

$windowsRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
$solution = Join-Path $windowsRoot 'AgentMeter.slnx'
$project = Join-Path $windowsRoot 'src\AgentMeter.App\AgentMeter.App.csproj'
$dist = Join-Path $windowsRoot 'dist'

function Invoke-Checked {
    param([string]$File, [string[]]$Arguments)
    & $File @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$File $($Arguments -join ' ') failed with exit code $LASTEXITCODE"
    }
}

if (-not $SkipTests) {
    Invoke-Checked 'dotnet' @('test', $solution, '-c', $Configuration)
}

if (Test-Path $dist) {
    Remove-Item $dist -Recurse -Force
}
New-Item -ItemType Directory -Path $dist | Out-Null

$zips = @()
foreach ($arch in $Runtime) {
    $rid = "win-$arch"
    $output = Join-Path $dist $rid
    Invoke-Checked 'dotnet' @(
        'publish', $project,
        '-c', $Configuration,
        '-r', $rid,
        '--self-contained', 'true',
        '-p:PublishSingleFile=true',
        '-p:IncludeNativeLibrariesForSelfExtract=true',
        '-p:EnableCompressionInSingleFile=true',
        '-p:DebugType=None',
        '-o', $output
    )

    $zip = Join-Path $dist "AgentMeter-$rid.zip"
    Compress-Archive -Path (Join-Path $output '*') -DestinationPath $zip -Force
    $zips += $zip
}

$sums = foreach ($zip in $zips) {
    $hash = (Get-FileHash -Algorithm SHA256 -Path $zip).Hash.ToLowerInvariant()
    "$hash  $(Split-Path $zip -Leaf)"
}
$sums | Set-Content -Path (Join-Path $dist 'SHA256SUMS-windows.txt') -Encoding ascii
$sums | ForEach-Object { Write-Host $_ }
