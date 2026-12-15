# PulseWall

**A live Windows wallpaper that reacts to the sound playing on your PC.**

Open PulseWall, choose one of two visualizers, choose a Windows projection layout, and click **Apply as wallpaper**. PulseWall automatically monitors active playback outputs and follows the endpoint that is actually carrying sound, so you do not need to select headphones or speakers manually. It renders behind desktop icons and blends smoothly between live audio and ambient motion.

## The two wallpaper designs

- **Aurora Spectrum** — a wide, mirrored neon spectrum with animated aurora curtains, flowing ribbons, a live waveform, subtle glow, and floating particles.
- **Neon Orbit** — a circular audio reactor with radial spectrum rays, orbital rings, a glowing core, and drifting particles.

Both share the same local audio engine. Spotify, browsers, VLC, games, and other players work through Windows output loopback.

## Current implementation

- WASAPI loopback capture using NAudio 3.3.0.
- Automatic loopback monitoring across all active Windows render endpoints, with audible-stream routing and periodic device discovery.
- Validation of the actual WASAPI format and channel count.
- 64 logarithmic FFT bands, attack/release smoothing, waveform sampling, and ambient idle animation.
- Audio diagnostics: real packet count, sample rate, last-packet age, and RMS.
- WinUI 3 control app with a Win2D preview.
- Explorer WorkerW hosting for classic and raised Windows desktop hierarchies.
- Windows display projection via the built-in DisplaySwitch utility.
- Virtual desktop sizing across connected monitors.
- Windows projection modes: PC screen only, Second screen only, Duplicate, and Extend.
- Persistent settings for visualizer, projection mode, and startup preferences.
- Optional launch-at-sign-in and restore-last-wallpaper behaviour.
- Self-contained win-x64 single-file EXE publishing and a `make package` target.

## Get the Windows EXE

GitHub Actions builds the Windows x64 executable after the solution builds and tests pass. Download the **PulseWall-Windows-x64** artifact from the latest successful run:

[GitHub Actions](https://github.com/satyamsahu40678/pulse-wall/actions)

The archive contains `PulseWall.exe` and `README-FIRST.txt`. WinUI may extract native dependencies to a temporary folder during first launch.

## Build the package yourself

On Windows with .NET 10 SDK and PowerShell:

```powershell
make package
```

Or:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package.ps1
```

Output: `artifacts/PulseWall-win-x64.zip`.

## Use it

1. Run `PulseWall.exe`.
2. Choose **Aurora Spectrum** or **Neon Orbit**.
3. Choose **PC screen only**, **Second screen only**, **Duplicate displays**, or **Extend displays**.
4. Click **Apply as wallpaper**. PulseWall applies the selected Windows projection layout before attaching the wallpaper.
5. Play music or a video on any active Windows output.
6. Check the diagnostics: packet count and RMS should rise, and the detected output name should follow the audible device.
7. Click **Remove wallpaper** to restore the normal desktop.

## Troubleshooting audio

WASAPI loopback captures one selected Windows output endpoint. It does not combine endpoints or identify Spotify separately. If the diagnostic says **0 real audio packets** while music is playing:

- Check Windows Settings → System → Sound → Output.
- Select that same device in PulseWall.
- Check Volume mixer to see whether the music app is routed elsewhere.
- Make sure the app is not muted and audio is playing.
- From a Windows developer checkout, run:

```powershell
dotnet run --project src/PulseWall.AudioProbe
```

The probe prints the endpoint, actual WASAPI format, real packet count, last-packet age, and RMS. Use `--device "{endpoint-id}"` to test a specific output.

## Desktop-host compatibility

PulseWall handles the classic WorkerW and raised Windows desktop hierarchies in code. This relies on Explorer's internal window hierarchy, not a documented public wallpaper-host API. Hosted CI can validate compilation and tests, but only a real Windows machine can verify desktop z-order, icon click-through, and endpoint capture.

The initial target is Windows 10/11 x64. Multi-monitor mixed-DPI and hot-plug behaviour still needs hands-on validation.

## Settings and privacy

Settings are saved locally under `%LOCALAPPDATA%\PulseWall\settings.json`. Startup integration is opt-in. Audio is processed in memory; PulseWall does not record, upload, or store raw audio.

The first EXE is unsigned, so Windows SmartScreen may show a reputation warning.
