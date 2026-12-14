# PulseWall

**Audio-reactive live wallpaper for Windows.** PulseWall turns the sound playing through your PC into a live spectrum wallpaper. When the system output is quiet, it transitions to a subtle animated idle spectrum instead of stopping.

> Current status: **Checkpoint 03 — Live visualizer preview**. The Windows preview app can render Spectrum Bars, Flowing Waveform, and Circular Spectrum, and capture the selected Windows output mix.

## Current implementation

- .NET 10 core library with Hann-windowed radix-2 FFT and logarithmic frequency bands.
- Attack/release smoothing and idle spectrum animation generator.
- WASAPI loopback capture through NAudio 3.3.0.
- Windows render-endpoint discovery and selectable output device.
- Bounded float32 audio-packet channel and synthetic silence frames.
- `PulseWall.Visualization`: rolling audio window, 64 spectrum bands, 256-point waveform, and idle transition.
- `PulseWall.Windows`: unpackaged WinUI 3 application using Win2D CanvasControl.
- Three renderer styles: Spectrum Bars, Flowing Waveform, and Circular Spectrum.
- Windows CI builds the solution and runs the unit tests.

## Run on Windows

Requires .NET 10 SDK and Visual Studio with the WinUI / Windows App SDK development workload.

    dotnet restore PulseWall.sln
    dotnet build PulseWall.sln --configuration Release
    dotnet run --project src/PulseWall.Windows/PulseWall.Windows.csproj

In the app, choose an output device and press **Start capture**. Play audio in Spotify, a browser, VLC, a game, or another app. Select a visual style. Press **Stop** to return to the idle animation.

## Audio probe

The standalone console probe remains available:

    dotnet run --project src/PulseWall.AudioProbe

## Checkpoint roadmap

| Checkpoint | Scope | Status |
|---|---|---|
| 01 | Core DSP, smoothing, idle spectrum, tests, CI | Complete |
| 02 | WASAPI loopback capture, endpoint list, silence frames | Complete |
| 03 | Visualizer engine and WinUI 3 preview | In review |
| 04 | Control application polish and settings persistence | Planned |
| 05 | Wallpaper host behind desktop icons | Planned / technical proof required |
| 06 | Themes, multi-monitor support, performance tuning | Planned |
| 07 | Installer, startup integration, release pipeline | Planned |

## Privacy

Audio capture and analysis are local. No audio is uploaded or stored by PulseWall.

See [architecture overview](docs/architecture/overview.md) and [checkpoint documentation](docs/checkpoints/).
