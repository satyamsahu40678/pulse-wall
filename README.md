# PulseWall

**Audio-reactive live wallpaper for Windows.** PulseWall turns the sound playing through your PC into a live spectrum wallpaper. When the system output is quiet, it transitions to a subtle animated idle spectrum instead of stopping.

> Current status: **Checkpoint 02 — WASAPI system audio capture**. The capture service and manual Windows AudioProbe are implemented; live visualization and the desktop wallpaper host are next.

## Product goals

- React to system output from Spotify, browsers, VLC, games, and other Windows applications.
- Provide multiple visualizer styles: spectrum bars, waveform, and circular spectrum.
- Keep moving gently when no meaningful audio is playing.
- Stay local-first: no account or cloud audio processing required.
- Offer simple controls for style, colors, sensitivity, FPS, and startup behavior.

## Current implementation

- Pure .NET 10 core library with Hann-windowed radix-2 FFT and logarithmic frequency bands.
- Attack/release smoothing and idle spectrum animation generator.
- WASAPI loopback capture through NAudio 3.3.0.
- 48 kHz stereo float32 packet stream, copied into a bounded channel.
- Synthetic zero frames during quiet periods so the visualizer can return to idle mode.
- Windows render-endpoint discovery and optional endpoint selection by ID.
- Console AudioProbe for manual hardware validation.
- Windows GitHub Actions build and test workflow.

## Planned checkpoints

| Checkpoint | Scope | Status |
|---|---|---|
| 01 | Core DSP, smoothing, idle spectrum, tests, CI | Complete |
| 02 | WASAPI loopback capture, device list, silence frames, probe | In review |
| 03 | Live spectrum preview and GPU renderer | Planned |
| 04 | WinUI 3 control application | Planned |
| 05 | Wallpaper host behind desktop icons | Planned / technical proof required |
| 06 | Themes, settings, multi-monitor support | Planned |
| 07 | Installer, startup integration, release pipeline | Planned |

## Build and test

Requires the .NET 10 SDK. Build and test on Windows:

    dotnet restore PulseWall.sln
    dotnet build PulseWall.sln --configuration Release
    dotnet test PulseWall.sln --configuration Release

## Run the audio probe (Windows)

    dotnet run --project src/PulseWall.AudioProbe

The probe lists active output devices, captures the default system mix, reports RMS/peak levels, and emits synthetic idle frames when there is no audio. To capture a particular endpoint, pass its ID:

    dotnet run --project src/PulseWall.AudioProbe -- --device "{endpoint-id}"

## Repository layout

    PulseWall.sln
    src/PulseWall.Core/
    src/PulseWall.Audio/
    src/PulseWall.AudioProbe/
    tests/PulseWall.Core.Tests/
    tests/PulseWall.Audio.Tests/
    docs/architecture/
    docs/checkpoints/
    .github/workflows/

See [architecture overview](docs/architecture/overview.md) and [checkpoint docs](docs/checkpoints/).

## License

License selection is pending. Until a license is added, all rights are reserved by the repository owner by default.
