[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$versionFile = Join-Path $root "VERSION"
if (-not (Test-Path $versionFile)) { throw "VERSION file was not found at $versionFile." }
$version = (Get-Content -Path $versionFile -Raw).Trim()
if ($version -notmatch '^\\d+\\.\\d+\\.\\d+
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw ".NET 10 SDK was not found. Install the .NET 10 SDK and retry."
}

New-Item -ItemType Directory -Force -Path $publish | Out-Null
New-Item -ItemType Directory -Force -Path $artifactDir | Out-Null
if (Test-Path $archive) { Remove-Item $archive -Force }

Write-Host "Publishing PulseWall as a self-contained $Runtime single-file EXE..."
dotnet publish $project --configuration $Configuration --runtime $Runtime --self-contained true --property:PublishProfile=win-x64 --property:Version=$version --property:AssemblyVersion=$version --property:FileVersion=$version --output $publish
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }

$exe = Join-Path $publish "PulseWall.exe"
if (-not (Test-Path $exe)) { throw "Publish completed but PulseWall.exe was not found at $exe." }
# ApplicationIcon embeds the icon into PulseWall.exe, but explicitly stage the
# source files too: the app window and installer both use the external ICO.
$sourceAssets = Join-Path $root "src/PulseWall.Windows/Assets"
$assets = Join-Path $publish "Assets"
New-Item -ItemType Directory -Force -Path $assets | Out-Null
foreach ($assetName in @("PulseWall.ico", "PulseWall.svg")) {
    $sourceAsset = Join-Path $sourceAssets $assetName
    $publishedAsset = Join-Path $assets $assetName
    if (-not (Test-Path $sourceAsset)) { throw "Required branding asset was not found: $sourceAsset" }
    Copy-Item -Path $sourceAsset -Destination $publishedAsset -Force
}
$icon = Join-Path $assets "PulseWall.ico"
$publishedVersion = Join-Path $publish "VERSION.txt"
Set-Content -Path $publishedVersion -Value $version -Encoding ASCII

$readme = Join-Path $publish "README-FIRST.txt"
@(
    "PULSEWALL — WINDOWS LIVE WALLPAPER",
    "Version: $version",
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
Copy-Item -Path $exe -Destination $versionedExe -Force

# Stage a predictable folder structure for the portable archive. This ensures
# Assets\\PulseWall.ico remains adjacent to the app in the extracted folder.
$staging = Join-Path $artifactDir "portable"
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
$stagingAssets = Join-Path $staging "Assets"
New-Item -ItemType Directory -Force -Path $stagingAssets | Out-Null
Copy-Item -Path $exe -Destination (Join-Path $staging "PulseWall.exe") -Force
Copy-Item -Path $readme -Destination (Join-Path $staging "README-FIRST.txt") -Force
Copy-Item -Path (Join-Path $assets "PulseWall.ico") -Destination $stagingAssets -Force
Copy-Item -Path (Join-Path $assets "PulseWall.svg") -Destination $stagingAssets -Force
Copy-Item -Path $publishedVersion -Destination (Join-Path $staging "VERSION.txt") -Force
Compress-Archive -Path (Join-Path $staging "*") -DestinationPath $archive -CompressionLevel Optimal
Write-Host "Portable EXE ready: $(Join-Path $artifactDir 'PulseWall.exe')"
Write-Host "Portable archive ready: $archive"
Write-Host "Version: $version") { throw "VERSION must contain a stable semantic version such as 1.2.3. Found: '$version'." }
$project = Join-Path $root "src/PulseWall.Windows/PulseWall.Windows.csproj"
$publish = Join-Path $root "artifacts/publish/$Runtime"
$artifactDir = Join-Path $root "artifacts"
$archive = Join-Path $artifactDir "PulseWall-$Runtime-v$version.zip"
$versionedExe = Join-Path $artifactDir "PulseWall-$Runtime-v$version.exe"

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
# ApplicationIcon embeds the icon into PulseWall.exe, but explicitly stage the
# source files too: the app window and installer both use the external ICO.
$sourceAssets = Join-Path $root "src/PulseWall.Windows/Assets"
$assets = Join-Path $publish "Assets"
New-Item -ItemType Directory -Force -Path $assets | Out-Null
foreach ($assetName in @("PulseWall.ico", "PulseWall.svg")) {
    $sourceAsset = Join-Path $sourceAssets $assetName
    $publishedAsset = Join-Path $assets $assetName
    if (-not (Test-Path $sourceAsset)) { throw "Required branding asset was not found: $sourceAsset" }
    Copy-Item -Path $sourceAsset -Destination $publishedAsset -Force
}
$icon = Join-Path $assets "PulseWall.ico"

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

# Stage a predictable folder structure for the portable archive. This ensures
# Assets\\PulseWall.ico remains adjacent to the app in the extracted folder.
$staging = Join-Path $artifactDir "portable"
if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
$stagingAssets = Join-Path $staging "Assets"
New-Item -ItemType Directory -Force -Path $stagingAssets | Out-Null
Copy-Item -Path $exe -Destination (Join-Path $staging "PulseWall.exe") -Force
Copy-Item -Path $readme -Destination (Join-Path $staging "README-FIRST.txt") -Force
Copy-Item -Path (Join-Path $assets "PulseWall.ico") -Destination $stagingAssets -Force
Copy-Item -Path (Join-Path $assets "PulseWall.svg") -Destination $stagingAssets -Force
Compress-Archive -Path (Join-Path $staging "*") -DestinationPath $archive -CompressionLevel Optimal
Write-Host "Portable EXE ready: $(Join-Path $artifactDir 'PulseWall.exe')"
Write-Host "Portable archive ready: $archive"