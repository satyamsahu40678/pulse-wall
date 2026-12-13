# PulseWall

**Audio-reactive live wallpaper for Windows.** PulseWall turns the sound playing through your PC into a live spectrum wallpaper. When the system output is quiet, it transitions to a subtle animated idle spectrum instead of stopping.

> Current status: **Checkpoint 01 — Core DSP foundation**. Audio capture, the Windows UI, and desktop wallpaper hosting are being implemented in later checkpoints.

## Product goals

- React to system output from Spotify, browsers, VLC, games, and other Windows applications.
- Provide multiple visualizer styles: spectrum bars, waveform, and circular spectrum.
- Keep moving gently when no meaningful audio is playing.
- Stay local-first: no account or cloud audio processing required.
- Offer simple controls for style, colors, sensitivity, FPS, and startup behavior.

## Current implementation

- Pure .NET 10 core library.
- Hann-windowed radix-2 FFT with logarithmic frequency bands.
- Attack/release smoothing.
- Idle spectrum animation generator.
- Unit tests and Windows CI workflow.

## Planned checkpoints

| Checkpoint | Scope | Status |
|---|---|---|
| 01 | Core DSP, smoothing, idle spectrum, tests, CI | In progress |
| 02 | WASAPI loopback audio capture | Planned |
| 03 | Live spectrum preview and renderer | Planned |
| 04 | WinUI 3 control application | Planned |
| 05 | Wallpaper host behind desktop icons | Planned / technical proof required |
| 06 | Themes, settings, multi-monitor support | Planned |
| 07 | Installer, startup integration, release pipeline | Planned |

## Build and test

Requires the .NET 10 SDK.

    dotnet restore PulseWall.sln
    dotnet build PulseWall.sln --configuration Release
    dotnet test PulseWall.sln --configuration Release

## Repository layout

    PulseWall.sln
    src/PulseWall.Core/
    tests/PulseWall.Core.Tests/
    docs/architecture/
    docs/checkpoints/
    .github/workflows/

See [architecture overview](docs/architecture/overview.md) and [checkpoint 01](docs/checkpoints/01-core-foundation.md).

## License

License selection is pending. Until a license is added, all rights are reserved by the repository owner by default.
