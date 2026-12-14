# Checkpoint 03 — Live visualizer preview

## Goal

Show PulseWall's audio-reactive spectrum inside a real Windows desktop application before attaching the renderer to the Windows desktop.

## Included

- `PulseWall.Visualization`: testable bridge between WASAPI packets and the DSP core.
- Rolling 2,048-sample mono window, 64 logarithmic spectrum bands, and 256-point waveform.
- A 180 ms quiet timeout that transitions back to the ambient idle animation.
- Defensive copies in visualizer snapshots so the UI cannot mutate DSP state.
- `PulseWall.Windows`: unpackaged WinUI 3 desktop preview application.
- Win2D CanvasControl renderer with Spectrum Bars, Flowing Waveform, and Circular Spectrum styles.
- Audio output selection, Start Capture and Stop controls, level meter, and live/idle status.
- Windows CI builds the desktop app and runs all device-independent tests.

## Run on Windows

Install the .NET 10 SDK and Visual Studio 2026 with the WinUI / Windows App SDK development workload, then run:

    dotnet restore PulseWall.sln
    dotnet build PulseWall.sln --configuration Release
    dotnet run --project src/PulseWall.Windows/PulseWall.Windows.csproj

Select the output device and press **Start capture**. Play audio in Spotify, a browser, VLC, a game, or another application. Switch between the three visual styles. Press **Stop** to return to the ambient idle animation.

## Rendering notes

The preview uses Win2D's `CanvasControl` and a DispatcherQueue timer. It does not use `CanvasAnimatedControl`, whose WinUI 3 support remains incomplete. The target cadence is 60 FPS; actual frame rate and GPU usage depend on device hardware and desktop load.

## Boundaries

- This is a preview window, not yet a true wallpaper behind desktop icons.
- The user must start capture explicitly; no audio starts automatically.
- Audio is analyzed locally and never uploaded.
- Endpoint changes currently require stopping capture and starting again with the newly selected device.
- Wallpaper hosting, multi-monitor placement, themes, and installer are later checkpoints.
