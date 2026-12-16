[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src/PulseWall.Windows/PulseWall.Windows.csproj"
$publish = Join-Path $root "artifacts/publish/$Runtime"
$artifactDir = Join-Path $root "artifacts"
$archive = Join-Path $artifactDir "PulseWall-$Runtime.zip"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET 10 SDK was not found. Install the .NET 10 SDK and retry."
}

New-Item -ItemType Directory -Force -Path $publish | Out-Null
New-Item -ItemType Directory -Force -Path $artifactDir | Out-Null
if (Test-Path $archive) { Remove-Item $archive -Force }

Write-Host "Publishing PulseWall as a self-contained $Runtime single-file EXE..."
dotnet publish $project --configuration $Configuration --runtime $Runtime --self-contained true --property:PublishProfile=win-x64 --output $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }

$exe = Join-Path $publish "PulseWall.exe"
if (-not (Test-Path $exe)) { throw "Publish completed but PulseWall.exe was not found at $exe." }
$assets = Join-Path $publish "Assets"
$icon = Join-Path $assets "PulseWall.ico"
if (-not (Test-Path $icon)) { throw "Publish completed but the PulseWall application icon was not found at $icon." }

$readme = Join-Path $publish "README-FIRST.txt"
@(
    "PULSEWALL — WINDOWS LIVE WALLPAPER",
    "",
    "1. Extract this archive to a folder.",
    "2. Double-click PulseWall.exe.",
    "3. Choose Aurora Spectrum or Neon Orbit.",
    "4. Choose PC screen only, Second screen only, Duplicate, or Extend.",
    "5. Click Apply as wallpaper.",
    "6. Play music in Spotify, a browser, VLC, a game, or another app. PulseWall detects active outputs automatically.",
    "",
    "To restore the normal Windows wallpaper, open PulseWall and click Remove wallpaper.",
    "Audio is processed locally. PulseWall does not record or upload your music.",
    "",
    "This is an early Windows build. Windows SmartScreen may show a warning because the app is unsigned."
) | Set-Content -Path $readme -Encoding UTF8

# Keep a directly runnable EXE for rapid test cycles, alongside the portable ZIP.
Copy-Item -Path $exe -Destination (Join-Path $artifactDir "PulseWall.exe") -Force
$packageItems = @($exe, $readme, $assets)
Compress-Archive -Path $packageItems -DestinationPath $archive -CompressionLevel Optimal
Write-Host "Portable EXE ready: $(Join-Path $artifactDir 'PulseWall.exe')"
Write-Host "Portable archive ready: $archive"