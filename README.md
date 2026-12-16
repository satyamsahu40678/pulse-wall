# PulseWall

**A live Windows wallpaper that reacts to the sound playing on your PC.**

Open PulseWall, choose one of two visualizers, choose a wallpaper screen layout, and click **Apply as wallpaper**. PulseWall automatically monitors active playback outputs and follows the endpoint that is actually carrying sound, so you do not need to select headphones or speakers manually. It renders behind desktop icons and blends smoothly between live audio and ambient motion.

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
- Wallpaper-only screen placement: PC screen only, Second screen only, Duplicate on each screen, and Extend across the virtual desktop.
- Automatic fallback to the PC screen when the selected second screen disconnects.
- One shared Explorer-attached wallpaper surface for all modes. Duplicate repeats the composition inside each monitor region; Extend draws one continuous composition across the virtual desktop. Choosing a mode only changes the pending selection; click Apply as wallpaper to commit it. Windows display topology is never changed.
- Persistent settings for visualizer, wallpaper screen placement, and startup preferences.
- Optional launch-at-sign-in and restore-last-wallpaper behaviour.
- Self-contained win-x64 single-file EXE publishing, a portable ZIP, and a per-user Windows installer with Start Menu integration and uninstall support.
- Branded PulseWall icon, native Windows title bar styling, and standard OS resize/caption controls.

## Get the Windows EXE

GitHub Actions builds and tests the solution before publishing two Windows x64 downloads:

- **PulseWall-Windows-x64** — a directly runnable `PulseWall.exe` for quick testing, plus a portable ZIP containing the EXE, readme, and branding assets.
- **PulseWall-Installer-Windows-x64** — `PulseWall-Setup-win-x64.exe`, a per-user installer that creates a Start Menu shortcut, optionally creates a desktop shortcut, registers PulseWall in Windows Installed Apps, and provides a normal uninstaller.

[GitHub Actions](https://github.com/satyamsahu40678/pulse-wall/actions)

The installer does not require administrator privileges. WinUI may extract native dependencies to a temporary folder during first launch.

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
3. Choose **PC screen only**, **Second screen only**, **Duplicate on each screen**, or **Extend across screens**. These choices affect only where the wallpaper is drawn; they do not change Windows display settings.
4. Click **Apply as wallpaper**. If the selected second screen is disconnected, PulseWall automatically places the wallpaper on the PC screen.
5. Play music or a video on any active Windows output.
6. Check the diagnostics: packet count and RMS should rise, and the detected output name should follow the audible device.
7. Click **Remove wallpaper** to restore the normal desktop.

## Troubleshooting audio

PulseWall opens loopback capture on active Windows playback endpoints and routes audible packets into one continuous visualizer. It ignores idle buffers from inactive devices and emits one silence marker after the selected audible stream has been quiet for about 180 ms, starting a smooth audio-to-ambient fade without flooding the renderer. When playback moves to another endpoint, the same visualizer state is retained. It does not identify individual apps or store audio. If the diagnostic says **0 audio packets** while music is playing, check Windows Settings → System → Sound and Volume mixer to confirm that the app is routed to an active output.
- From a Windows developer checkout, run:

```powershell
dotnet run --project src/PulseWall.AudioProbe
```

The probe prints the endpoint, actual WASAPI format, real packet count, last-packet age, and RMS. Use `--device "{endpoint-id}"` to test a specific output.

## Desktop-host compatibility

PulseWall handles the classic WorkerW and raised Windows desktop hierarchies in code. This relies on Explorer's internal window hierarchy, not a documented public wallpaper-host API. Hosted CI can validate compilation and tests, but only a real Windows machine can verify desktop z-order, icon click-through, and endpoint capture.

The initial target is Windows 10/11 x64. Multi-monitor mixed-DPI behaviour still needs hands-on validation. Screen hot-plug is monitored continuously; selecting Second screen only falls back to the primary monitor if the secondary screen disconnects.

## Settings and privacy

Settings are saved locally under `%LOCALAPPDATA%\PulseWall\settings.json`. Startup integration is opt-in. Audio is processed in memory; PulseWall does not record, upload, or store raw audio.

The first EXE is unsigned, so Windows SmartScreen may show a reputation warning.
