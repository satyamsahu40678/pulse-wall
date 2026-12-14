# PulseWall

**A live Windows wallpaper that reacts to the sound playing on your PC.**

PulseWall is designed to be simple: open the app, choose one of two visualizers, select your speaker/headphone output, and click **Apply as wallpaper**. It becomes the desktop background behind your icons and reacts to audio from Spotify, browsers, games, VLC, and other players. When playback stops, a subtle ambient animation continues.

## The first two looks

- **Aurora Spectrum** — neon spectrum bars, soft glow, and a flowing audio line.
- **Neon Orbit** — a circular audio reactor with glowing radial bars and orbital rings.

Both share the same live system-audio engine and idle animation.

## Current capabilities

- Windows system-output capture using WASAPI loopback and NAudio 3.3.0.
- 64-band FFT and attack/release smoothing.
- Synthetic silence frames and ambient idle animation.
- WinUI 3 control application with a live preview.
- Win2D rendering shared by the preview and desktop wallpaper window.
- Explorer WorkerW desktop hosting behind icons, with periodic re-attachment checks.
- Apply/remove wallpaper controls; applying starts audio capture automatically.
- Self-contained win-x64 single-file EXE publishing.

## Get the Windows EXE

The Windows package is built by GitHub Actions and uploaded as a workflow artifact after the build and tests pass. Download the latest successful **PulseWall Windows x64** artifact from the repository Actions page.

The archive contains:

- PulseWall.exe
- README-FIRST.txt

The EXE is unpackaged and self-contained, so .NET and the Windows App SDK do not need to be installed separately. WinUI single-file publishing extracts native/runtime dependencies to a temporary folder on first launch.

## Build the package yourself

On Windows with .NET 10 SDK, PowerShell, and Make installed:

    make package

Or:

    powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package.ps1

Output: artifacts/PulseWall-win-x64.zip

## Use it

1. Run PulseWall.exe.
2. Select Aurora Spectrum or Neon Orbit.
3. Choose the Windows output device you use for sound.
4. Click **Apply as wallpaper**.
5. Play music or a video. The wallpaper reacts automatically.
6. Click **Remove wallpaper** to restore the normal Windows background.

## Important first-release limitations

- The first package targets Windows 10/11 x64 and the primary display.
- Desktop hosting uses the Explorer WorkerW window hierarchy. This is a shell-integration technique and must be tested on supported Windows builds; it is not a Microsoft-documented public wallpaper API.
- The first EXE is unsigned. Windows SmartScreen may show a reputation warning.
- Multi-monitor support, settings persistence, startup integration, code signing, and installer polish are planned follow-ups.

## Privacy

Audio is analyzed locally. PulseWall does not record, upload, or store your audio.

See docs/architecture/overview.md and docs/checkpoints/04-real-wallpaper-exe.md.