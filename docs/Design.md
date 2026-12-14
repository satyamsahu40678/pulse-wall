# PulseWall — Windows Audio-Reactive Live Wallpaper

> **Document type:** Product + technical implementation blueprint  
> **Version:** 1.0  
> **Prepared:** 13 December 2026  
> **Initial platform:** Windows 11 (x64)  
> **Working product name:** PulseWall (name/trademark availability not checked)

---

## 1. Executive summary

PulseWall is a Windows desktop application that turns the desktop background into a live audio visualizer. When the user plays music or other audio through Windows—Spotify, YouTube, a browser, VLC, a game, or another player—the wallpaper reacts to the sound in real time. When audio stops, the wallpaper transitions into a calm, continuously animated idle spectrum instead of freezing or becoming blank.

The application should feel like a small, polished Windows utility:

- It installs like normal Windows software.
- It runs quietly in the system tray.
- Its animated surface sits behind desktop icons and remains click-through.
- A separate control window lets the user choose visual styles and adjust sensitivity, colours, performance, and audio-device settings.
- It works locally. It does not need a web server, account, Spotify API key, or cloud connection.
- It does not record, save, upload, or transmit audio. Audio buffers are processed in memory to calculate visual values and then discarded.

### The core product promise

**“Your desktop moves with whatever you hear—even when the music stops.”**

### What makes the idea useful

Most music visualizers are confined to a player window or browser tab. PulseWall makes the visualizer part of the desktop itself. The idle animation is also important: it means the wallpaper always looks intentional, whether music is playing or not.

---

## 2. Product behaviour

### 2.1 Main operating states

PulseWall has four main states:

| State           | Trigger                                                                                  | Wallpaper behaviour                                                                            |
| --------------- | ---------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------- |
| `Starting`      | App launches or audio device is being initialized                                        | Display a subtle loading/ambient animation; do not show a frozen frame.                        |
| `AudioReactive` | System output exceeds the configured audio-activity threshold                            | Use live audio data to animate the selected visualizer.                                        |
| `IdleAmbient`   | Audio stays below the threshold for the configured silence period                        | Transition smoothly to the default animated spectrum/wave.                                     |
| `Paused`        | User pauses it, a configured full-screen rule triggers, or battery-saving rules pause it | Stop expensive animation and show the configured paused state or the normal Windows wallpaper. |

The idle state is a real animation, not a static screenshot. Its wave should move slowly with a gentle amplitude and a subtle colour/gradient drift.

### 2.2 Audio sources

The default behaviour is to capture the **system output mix** from the selected Windows playback device. This is deliberately player-independent:

- Spotify desktop app
- YouTube and other browser audio
- VLC and other media players
- Games
- Video-conferencing or other apps that produce sound
- Windows system sounds, unless the user configures a higher activity threshold

The default mode reacts to all sound reaching the chosen output device. It does not identify the song, artist, or application. A later release can add optional per-process capture where the Windows audio APIs and target application permit it.

### 2.3 Example user journey

1. User installs PulseWall and opens it.
2. A short onboarding screen explains that PulseWall reads the audio output level to animate the wallpaper. It does not save or upload audio.
3. User chooses an output device (or accepts the current Windows default).
4. User previews a style such as Spectrum Bars, Waveform, or Circular.
5. User clicks **Apply to desktop**.
6. User starts Spotify or a YouTube video. The wallpaper responds.
7. User pauses the music. After a short silence delay, the wallpaper eases into its idle wave.
8. User closes the control window. The wallpaper keeps running from the system tray.

---

## 3. MVP scope and product roadmap

Do not try to build every visual style and every Windows integration at once. The riskiest technical part is desktop wallpaper hosting, so prove that first.

### MVP (first usable version)

Must include:

- Windows 11 x64 support.
- System-wide output capture from the default playback device.
- Real-time amplitude and frequency analysis.
- Three working visual styles:
  1. Spectrum Bars
  2. Smooth Waveform
  3. Circular Spectrum
- Animated idle mode when audio is silent.
- Main control window with live preview.
- Apply, pause, resume, and quit controls.
- System tray icon and single-instance behaviour.
- Sensitivity and colour controls.
- Save and restore user settings.
- Basic logging and error handling.
- Safe exit: closing PulseWall removes its wallpaper window and leaves the user's normal Windows wallpaper visible.

### Version 1.0

Add after the MVP is stable:

- All connected monitors, with per-monitor wallpaper windows.
- More visual presets: Aurora, Particle Field, Minimal Line, and Neon Bars.
- Per-preset colour palettes and background styles.
- Start with Windows.
- Pause while a full-screen application/game is active (user configurable).
- Pause or reduce frame rate on battery power (user configurable).
- Display and output-device selection.
- More detailed audio sensitivity controls.
- Import/export theme presets.
- Installer, updater, crash recovery, and polished onboarding.

### Later releases

- Optional per-application audio capture.
- User-created visualizer presets or a simple preset editor.
- Wallpaper profiles that change by time, display, or application.
- Hotkeys and additional tray actions.
- Optional visualizer background images or subtle video textures.
- Android live-wallpaper companion as a separate project phase.

**Mobile is not part of the Windows MVP.** Android and iOS have different restrictions around capturing other applications' audio. The Windows audio implementation should not be assumed to work unchanged on mobile.

---

## 4. Proposed technology stack

The first release should be a local Windows application, not a web application wrapped in a desktop shell.

| Area                 | Proposed technology                                            | Why                                                                                                                                                       |
| -------------------- | -------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Main desktop UI      | C# + WinUI 3 + Windows App SDK                                 | Modern Windows-native UI and desktop window integration. Microsoft describes WinUI 3 as its recommended native UI framework for new Windows desktop apps. |
| Runtime              | .NET 10 LTS                                                    | Stable long-term-support baseline. As of this document date, .NET 10 is supported through November 2028.                                                  |
| Audio capture        | NAudio 3 + WASAPI loopback                                     | Captures audio being rendered by the selected Windows output endpoint without requiring integration with each media player.                               |
| Audio analysis       | C# DSP pipeline; radix-2 FFT or a maintained numerical library | Keeps the analysis local and gives control over frequency bands, smoothing, and activity detection.                                                       |
| Wallpaper rendering  | Win2D / Windows composition-backed rendering                   | Hardware-accelerated drawing for animated bars, paths, gradients, and particles.                                                                          |
| Desktop integration  | Win32 interop (HWND, window styles, desktop host discovery)    | Required to position a wallpaper surface in the desktop window hierarchy. This is the highest-risk component.                                             |
| App architecture     | MVVM + dependency injection                                    | Separates controls, state, audio capture, analysis, rendering, and Windows integration.                                                                   |
| Settings             | Versioned JSON file                                            | Sufficient for preferences and theme settings; no database is needed for the MVP.                                                                         |
| Logging              | Microsoft.Extensions.Logging, with rolling local logs          | Useful for diagnosing device, renderer, and startup failures without collecting audio.                                                                    |
| Tests                | xUnit (or NUnit) + integration test harness                    | DSP unit tests and Windows-specific integration tests.                                                                                                    |
| Source control / CI  | Git + GitHub Actions (Windows runner)                          | Build and test automation.                                                                                                                                |
| Initial distribution | Signed x64 installer or MSIX, chosen after packaging tests     | The packaging choice must be validated against WinUI deployment and desktop shell integration.                                                            |

### Why .NET 10 rather than chasing the newest runtime?

.NET 11 was released in November 2026, but .NET 10 is the current LTS release. For an early desktop utility, the longer support track is a sensible default. Re-evaluate the runtime when starting a major release rather than changing frameworks during the MVP.

### Important audio implementation detail

Use NAudio 3's modern `WasapiRecorder` API and its loopback option (`WithLoopbackCapture`) for new code. The older `WasapiLoopbackCapture` API remains available for backwards compatibility, but NAudio's current documentation recommends `WasapiRecorder` for new development.

The default loopback mode captures the mix being played through an output device. It is not a Spotify-only capture mechanism. NAudio 3 also documents per-process loopback capture, which can be considered later if application-specific selection is desired.

### Why there is no cloud backend

The MVP does not need:

- ASP.NET or a remote API
- A hosted database
- User accounts or authentication
- Spotify OAuth or Spotify Web API
- Cloud audio processing

The local audio engine is the backend for this product. It captures, analyzes, and publishes a small array of visual values to the renderer. Settings are stored locally. This reduces latency, complexity, privacy risk, and operating cost.

---

## 5. High-level architecture

### 5.1 Component diagram

```mermaid
flowchart LR
    A[Spotify / Browser / VLC / Games / Windows sounds] --> B[Windows playback endpoint]
    B --> C[WASAPI loopback capture]
    C --> D[Audio buffer decoder]
    D --> E[Audio activity detector]
    D --> F[FFT analyser]
    F --> G[Frequency band mapper]
    E --> H[Audio state]
    G --> I[SpectrumFrame]
    H --> I
    I --> J[Visualizer renderer]
    J --> K[Desktop wallpaper window]
    L[WinUI 3 control panel] --> M[Application services]
    M --> C
    M --> H
    M --> J
    M --> N[Settings store]
    O[System tray / Windows events] --> M
```

### 5.2 Suggested solution structure

Use one solution with separate projects/libraries. Keep the MVP in one process initially to avoid introducing inter-process communication before it is needed.

```text
PulseWall/
├── PulseWall.sln
├── README.md
├── docs/
│   ├── architecture.md
│   ├── audio-pipeline.md
│   ├── wallpaper-hosting.md
│   └── release-checklist.md
├── src/
│   ├── PulseWall.App/                 # WinUI 3 app, navigation, tray, commands
│   ├── PulseWall.Core/                # Models, interfaces, state, events
│   ├── PulseWall.Audio/               # WASAPI capture and sample conversion
│   ├── PulseWall.Analysis/            # RMS, FFT, bands, smoothing, silence detection
│   ├── PulseWall.Visualization/       # Presets and drawing logic
│   ├── PulseWall.Wallpaper/           # Wallpaper window and desktop host interop
│   └── PulseWall.Infrastructure/      # Settings, logging, display/device helpers
├── tests/
│   ├── PulseWall.Core.Tests/
│   ├── PulseWall.Analysis.Tests/
│   └── PulseWall.Windows.Tests/       # Windows-only integration tests
├── assets/
│   ├── icons/
│   ├── previews/
│   └── themes/
└── installer/
    └── (MSIX or installer project)
```

### 5.3 Main responsibilities

**PulseWall.App**

- Starts the application and registers services.
- Displays the dashboard, preset library, audio settings, and preferences.
- Exposes pause/resume/apply actions.
- Owns the system-tray menu and single-instance coordination.
- Keeps the control window independent from the wallpaper window's visibility.

**PulseWall.Core**

- Defines `SpectrumFrame`, `AudioState`, `VisualizerSettings`, `DisplayInfo`, and app-level interfaces.
- Holds shared application state and contracts.
- Must not depend on WinUI or NAudio.

**PulseWall.Audio**

- Enumerates playback endpoints.
- Starts/stops WASAPI loopback capture.
- Handles format conversion and endpoint changes.
- Publishes sample buffers to the analysis pipeline.

**PulseWall.Analysis**

- Calculates RMS and peak levels.
- Runs FFT analysis.
- Maps bins to perceptual/logarithmic frequency bands.
- Smooths attack and release.
- Detects active audio versus silence.
- Publishes a compact immutable `SpectrumFrame`.

**PulseWall.Visualization**

- Implements each visualizer independently of the audio-capture implementation.
- Accepts a `SpectrumFrame` plus visualizer settings.
- Supports active and idle animation states.

**PulseWall.Wallpaper**

- Creates the borderless wallpaper window.
- Uses Win2D/composition to draw the visualizer.
- Attaches the surface to the appropriate desktop layer.
- Handles display size, DPI, z-order, and desktop-shell changes.
- Keeps the wallpaper surface click-through so desktop icons remain usable.

**PulseWall.Infrastructure**

- Reads/writes versioned JSON settings.
- Provides structured local logs.
- Observes Windows power, display, session, and relevant process/full-screen events.

---

## 6. The most important technical challenge: hosting a window as wallpaper

A normal desktop window is not a wallpaper. It appears above applications, can cover desktop icons, and participates in normal window focus and Alt+Tab behaviour. PulseWall needs a rendering surface that sits behind desktop icons and does not intercept clicks.

Windows does not expose a straightforward, documented public API that lets an arbitrary third-party app register a fully animated window as the desktop wallpaper surface. Existing Windows live-wallpaper projects use Win32 desktop-shell window integration techniques involving the desktop window hierarchy (often discussed in terms of `Progman` and `WorkerW`). These techniques depend on shell implementation details and can change between Windows releases.

### Required implementation strategy

Create a dedicated `DesktopWallpaperHost` abstraction. Do not scatter `FindWindow`, `SetParent`, or other Win32 calls throughout the application.

Its responsibilities:

1. Locate the current desktop shell window hierarchy.
2. Determine which host strategy is appropriate for the current Windows build.
3. Attach the wallpaper HWND behind desktop icons.
4. Apply the required child/borderless/click-through styles and z-order.
5. Size the wallpaper window to the selected monitor's bounds.
6. Detect Explorer restarts and reattach when the desktop shell is recreated.
7. Recalculate bounds on display, resolution, orientation, and DPI changes.
8. Detach and dispose cleanly when the user exits PulseWall.
9. Fail safely if a supported desktop host cannot be found.

### Do not assume one shell trick works forever

There are reports and open-source implementations describing changes to the desktop window hierarchy in Windows 11 24H2 and later. Treat this as an integration risk that needs real testing, not as a stable contract. Keep the desktop-host code isolated behind an interface and maintain a Windows-version test matrix.

### Mandatory proof-of-concept before full UI work

Build a tiny test app first. It should:

- Draw a coloured rectangle or simple animated line.
- Place it behind desktop icons.
- Keep icons clickable and selectable.
- Keep the wallpaper out of Alt+Tab.
- Continue after minimizing the control window.
- Recover after restarting Windows Explorer.
- Close without changing or corrupting the user's normal static wallpaper.

Test on the actual Windows versions targeted for release, including Windows 11 24H2 and later supported builds. Also test with one monitor and two monitors.

**Go/no-go rule:** do not proceed to a large visualizer implementation until this proof-of-concept reliably hosts a wallpaper window on the target Windows builds. If the host approach is unstable, investigate using an established live-wallpaper engine as a host or narrowing the supported Windows versions before building the rest of the product.

---

## 7. Audio capture and analysis pipeline

### 7.1 Capture design

Use WASAPI loopback on the selected **render endpoint** (speaker, headphones, HDMI, USB, Bluetooth, etc.). The default device is selected on first launch, but the user can choose another playback endpoint in settings.

The capture service should:

- Open loopback capture in shared mode.
- Read the endpoint's actual sample format and sample rate.
- Convert incoming samples into a known internal representation, preferably normalized floating-point samples.
- Handle mono, stereo, and other channel layouts safely.
- Send data to the analysis stage without blocking the UI thread.
- Stop and dispose cleanly.
- Detect device removal or default-device changes and recreate the capture stream.

WASAPI loopback captures what is rendered by an output endpoint. It does not require PulseWall to know whether the sound came from Spotify, Chrome, VLC, or a game. It also means that normal system sounds can contribute to the visualizer.

### 7.2 Analysis flow

```mermaid
flowchart TD
    A[WASAPI audio packet] --> B[Decode PCM / float samples]
    B --> C[Channel mix to analysis signal]
    C --> D[Calculate RMS and peak]
    C --> E[Apply Hann window]
    E --> F[FFT]
    F --> G[Magnitude spectrum]
    G --> H[Map bins to logarithmic bands]
    H --> I[Normalize and smooth]
    D --> J[Silence / active detector]
    I --> K[Build SpectrumFrame]
    J --> K
    K --> L[Latest-frame buffer]
    L --> M[Wallpaper renderer]
```

### 7.3 Initial DSP settings

These are starting values, not immutable requirements. They must be tuned using real music and different output devices.

| Setting              |          MVP starting point | Purpose                                                         |
| -------------------- | --------------------------: | --------------------------------------------------------------- |
| FFT size             |                4096 samples | Good visual frequency detail.                                   |
| Hop size             |                1024 samples | Allows overlapping analysis windows and responsive updates.     |
| Frequency bands      |                          64 | Enough detail for a desktop spectrum.                           |
| Frequency mapping    |                 Logarithmic | Gives useful visual space to bass, mids, and treble.            |
| Window function      |                        Hann | Reduces spectral leakage at frame boundaries.                   |
| Active render target |                Up to 60 FPS | Smooth animation while audio is active.                         |
| Idle render target   | 30 FPS (or lower if needed) | Reduces GPU use when audio is silent.                           |
| Silence delay        |           About 1.2 seconds | Prevents brief gaps from repeatedly switching the visual state. |
| Initial noise gate   |        Tune around -55 dBFS | Helps avoid reacting to extremely low-level noise.              |

At 48 kHz, a 4096-sample window spans about 85 ms, and a 1024-sample hop spans about 21 ms. The renderer can interpolate between analysis frames so the animation remains smooth.

### 7.4 Frequency-band mapping

The FFT returns frequency bins. The visualizer should not draw every raw bin directly. Instead:

1. Convert FFT values into magnitude values.
2. Ignore the DC component and frequencies outside the chosen display range.
3. Group bins into 64 logarithmically spaced bands.
4. Calculate a representative magnitude for each band (for example, maximum or energy average).
5. Apply sensitivity/gain.
6. Normalize using a controlled floor and ceiling so quiet tracks are still visible without making noise look loud.
7. Smooth values over time.

A `SpectrumFrame` can be a compact object such as:

```csharp
public sealed record SpectrumFrame(
    DateTimeOffset Timestamp,
    float Rms,
    float Peak,
    IReadOnlyList<float> Bands,
    bool IsAudioActive);
```

Use a fixed-size array or memory-backed buffer internally if allocation pressure becomes measurable. Do not allocate a new large collection for every render tick without profiling.

### 7.5 Smoothing and responsiveness

Use different attack and release speeds:

- **Attack:** bars should react quickly when a sound begins.
- **Release:** bars should fall smoothly instead of snapping down.
- **Idle transition:** after the silence delay, interpolate from the current spectrum to the idle waveform over a short easing interval.

Use exponential smoothing or an envelope follower. Keep the sensitivity, attack, and release parameters separate from visual styling.

### 7.6 Detecting no-volume / silence

Do not infer silence from the absence of an audio callback alone. Use the signal's RMS/peak values and a time-based state machine.

Suggested logic:

```text
For every analysis window:
    calculate RMS and peak

    if RMS is above the start threshold:
        mark audio as active
        reset silence timer
    else:
        continue the silence timer

    if audio has remained below the stop threshold for the silence delay:
        transition to IdleAmbient
```

Use separate start and stop thresholds (hysteresis) to avoid flickering around the threshold. Expose a sensitivity slider so users can make the visualizer more or less reactive.

### 7.7 Audio privacy and safety

- Process samples in memory only.
- Never write raw audio buffers to logs or files.
- Do not upload samples or spectrum data.
- Do not change Windows volume or mute state.
- Do not inject audio into another application.
- Explain clearly that the default mode reacts to the complete output mix, including system sounds.

---

## 8. Visualizer design system

The visualizers should be built as separate render strategies that share the same `SpectrumFrame` and settings contract.

### 8.1 MVP visual styles

#### A. Spectrum Bars

- Horizontal row of vertical bars, preferably bottom-centred or full-width.
- Bass on the left, treble on the right.
- Rounded bars with a subtle glow.
- Optional mirrored reflection below the baseline.
- Idle mode: low-amplitude flowing bars or a smooth baseline wave.

#### B. Smooth Waveform

- One or two smooth frequency-reactive curves.
- Curves should be anti-aliased and use gradient strokes.
- Idle mode: slow sine-like waves with gradual phase and colour movement.
- This should be the default minimalist preset.

#### C. Circular Spectrum

- Frequency bars arranged around a circle or central orb.
- Bass and treble positions should remain stable.
- Idle mode: subtle rotating rings and a pulsing core.

### 8.2 Version 1.0 styles

- **Aurora:** broad flowing bands with audio-driven brightness and movement.
- **Particle Field:** particles respond to bass energy and overall loudness.
- **Minimal Line:** thin, restrained waveform for users who want a clean desktop.
- **Neon Bars:** a more colourful, high-contrast spectrum.

### 8.3 Visual settings

| Control          | Behaviour                                                           |
| ---------------- | ------------------------------------------------------------------- |
| Preset           | Select a visualizer style.                                          |
| Primary colour   | Main spectrum colour.                                               |
| Secondary colour | Accent/gradient colour.                                             |
| Background       | Transparent, dark tint, gradient, or selected static image (later). |
| Sensitivity      | Overall response gain.                                              |
| Bar count        | Number of visible spectrum bars where applicable.                   |
| Glow             | Off / low / medium / high.                                          |
| Height / scale   | Controls visualizer size on screen.                                 |
| Position         | Bottom, centre, top, or custom anchor.                              |
| Idle animation   | Select a calm idle wave or ring style.                              |
| Idle speed       | Controls the speed of ambient movement.                             |
| Frame rate       | Auto / 30 / 60 FPS.                                                 |

### 8.4 Rendering rules

- Use GPU-backed drawing where supported.
- Reuse geometry and buffers where possible.
- Avoid per-frame UI-element creation; draw into a single rendering surface.
- Clamp all values to valid ranges.
- Interpolate between analysis frames.
- Stop or reduce rendering when the wallpaper is hidden, paused, on a battery-saving mode, or behind a full-screen application according to user preferences.
- Provide a graceful fallback if GPU rendering fails.

---

## 9. UI and UX plan

The UI should be modern, minimal, and easy to understand. It should feel like a Windows utility, not a complex audio workstation.

### 9.1 Navigation

Use a compact left navigation rail or sidebar:

1. **Home**
2. **Wallpapers**
3. **Customize**
4. **Audio**
5. **Performance**
6. **Settings**

### 9.2 Home dashboard

The Home page should show:

- Large preview of the currently selected wallpaper.
- Current status: `Audio reactive`, `Idle ambient`, `Paused`, or `Device unavailable`.
- Current output-device name.
- Main **Apply to desktop** / **Pause wallpaper** action.
- Quick style selector.
- Sensitivity control.
- A small live audio-level meter.

### 9.3 Wallpapers library

- Grid of visual preset cards.
- Every card has a clear preview image or short loop.
- Name and one-line description.
- Select/preview action.
- Active preset indicator.

### 9.4 Customize page

Group controls into sensible sections:

- Appearance: colours, gradients, glow, opacity, placement, size.
- Audio response: sensitivity, attack, release, bass emphasis, bar count.
- Idle state: style, amplitude, speed, transition duration.

Only show settings that apply to the selected visualizer. For example, do not show bar-count controls for a waveform preset.

### 9.5 Audio page

- Output-device dropdown.
- `Use Windows default device` option.
- Live input-level meter.
- Sensitivity/noise-gate control.
- Audio-reactivity test button.
- Short explanation: PulseWall analyses the sound playing through the chosen output device; it does not need access to Spotify itself.

### 9.6 Performance page

- Active frame-rate setting.
- Idle frame-rate setting.
- Pause while a full-screen app is active.
- Pause on battery power.
- Pause when display is turned off or system is locked.
- Optional diagnostic details: renderer status, audio device, current FPS.

### 9.7 Settings page

- Start with Windows.
- Start minimized to tray.
- Launch control panel when tray icon is opened.
- Check for updates (when an updater exists).
- Export/import settings.
- Reset settings.
- About, version, open-source notices, privacy statement, and logs location.

### 9.8 System tray menu

The app should remain available without keeping the dashboard open.

Tray menu actions:

- Open PulseWall
- Pause / Resume
- Next wallpaper preset
- Audio source (optional quick submenu)
- Settings
- Exit

Closing the control window should hide it to the tray by default. The explicit Exit command should stop the wallpaper host and shut down the app cleanly.

---

## 10. Settings and data model

No database is required for the first release. Store versioned JSON under the user's local application-data directory.

Example settings shape:

```json
{
  "schemaVersion": 1,
  "general": {
    "startWithWindows": false,
    "startMinimized": true,
    "closeToTray": true
  },
  "audio": {
    "useDefaultOutputDevice": true,
    "deviceId": null,
    "sensitivity": 1.0,
    "noiseGateDb": -55,
    "silenceDelayMs": 1200
  },
  "visualizer": {
    "selectedPreset": "SpectrumBars",
    "primaryColor": "#42D9FF",
    "secondaryColor": "#8A5CFF",
    "glow": "Medium",
    "frameRate": "Auto"
  },
  "idle": {
    "style": "AmbientWave",
    "speed": 0.35,
    "amplitude": 0.18
  },
  "performance": {
    "pauseOnFullscreen": true,
    "pauseOnBattery": true,
    "idleFps": 30
  }
}
```

Implementation requirements:

- Validate settings when loading.
- Apply defaults for missing or invalid fields.
- Write settings atomically (write temporary file, then replace).
- Include a schema version and migrations for future changes.
- Keep settings local to the current Windows user.
- Do not store audio samples, songs, or audio history.

---

## 11. Non-functional requirements

### Performance

- Active visualizer target: smooth rendering up to 60 FPS on typical recent Windows laptops.
- Idle visualizer target: 30 FPS or lower when the chosen effect allows it.
- Audio capture and FFT work must never block the UI thread.
- Use bounded queues or a latest-frame buffer so rendering does not build up a backlog of old audio frames.
- Profile CPU/GPU and memory on integrated graphics, not just a high-end development PC.

### Reliability

- If audio capture fails, show a recoverable status and continue in idle mode.
- If the selected output device disappears, retry or fall back to the Windows default device based on user settings.
- If Explorer restarts, reattach the wallpaper host.
- If the renderer fails, close the wallpaper window and leave Windows' normal wallpaper visible.
- Prevent multiple PulseWall instances from creating overlapping wallpaper windows.
- Handle lock/unlock, sleep/resume, display changes, and app shutdown.

### Privacy

- No audio recording.
- No network calls required for core functionality.
- No track or playback history collected.
- No analytics by default.
- Make the audio-capture behaviour clear in onboarding and settings.

### Accessibility and usability

- Keyboard-accessible controls in the control panel.
- Clear focus states and readable contrast.
- Do not use rapid flashing effects.
- Include reduced-motion and low-glow options.
- Wallpaper itself must remain click-through so normal desktop use is not interrupted.

---

## 12. Implementation phases: A to Z

The sequence below is intentional. Desktop hosting is the biggest unknown, so validate that before spending time on a large UI or preset library.

### Phase 0 — Feasibility spikes

**Goal:** prove the three hardest foundations independently.

**Spike A: desktop host**

- Build a small Win32/WinUI test window.
- Attach it behind desktop icons.
- Verify click-through behaviour.
- Test z-order and Alt+Tab behaviour.
- Test Explorer restart and display changes.
- Test target Windows 11 builds.

**Spike B: audio capture**

- Build a small console/diagnostic app using NAudio 3.
- Capture the default output endpoint with WASAPI loopback.
- Print RMS/peak values while playing Spotify, YouTube, VLC, and game audio.
- Confirm silence detection after audio pauses.
- Test changing speakers/headphones and disconnecting a device.

**Spike C: visualizer**

- Feed the analysis code a generated sine wave and a sample audio fixture in a test harness.
- Verify the FFT and bands.
- Draw Spectrum Bars and Waveform in a normal preview window.
- Measure CPU/GPU use.

**Deliverables:** a short technical decision record, a working desktop-host prototype, an audio-capture proof, and a waveform proof.

**Exit criteria:** all three spikes work independently; known Windows-version limitations are documented.

### Phase 1 — Repository and app foundation

- Create the Git repository and `PulseWall.sln`.
- Create the WinUI 3 app using the current stable Windows App SDK template.
- Target x64 and the agreed minimum Windows 11 build.
- Create Core, Audio, Analysis, Visualization, Wallpaper, Infrastructure, and test projects.
- Add dependency injection and MVVM structure.
- Add structured logging.
- Implement single-instance coordination.
- Add a basic empty dashboard and navigation.

**Deliverable:** the app opens reliably and its projects build independently.

### Phase 2 — Audio engine

- Add NAudio 3.
- Implement output-device enumeration.
- Implement default-device and selected-device loopback capture.
- Convert captured samples to a consistent float representation.
- Handle mono/stereo formats and channel mixing.
- Add device-change detection and capture restart.
- Implement orderly cancellation and disposal.
- Add a diagnostic audio-level meter.

**Deliverable:** the app shows a stable live level meter for system audio.

### Phase 3 — Signal analysis

- Implement RMS and peak measurement.
- Add Hann windowing.
- Implement or integrate a tested FFT.
- Map FFT output into logarithmic frequency bands.
- Add attack/release smoothing.
- Add start/stop thresholds and silence hysteresis.
- Create the `SpectrumFrame` model and a thread-safe latest-frame publisher.
- Add tests using generated sine waves at known frequencies.

**Deliverable:** stable, normalized bands and accurate active/idle state transitions.

### Phase 4 — Visualizer engine

- Build a rendering surface in a normal window first.
- Implement Spectrum Bars.
- Implement Smooth Waveform.
- Implement Circular Spectrum.
- Add idle animation for all three.
- Add palette, glow, scale, position, and sensitivity settings.
- Add frame interpolation and frame-rate limiting.
- Profile and optimize the renderer.

**Deliverable:** a working audio visualizer preview that does not require desktop attachment.

### Phase 5 — Desktop wallpaper host

- Move the renderer into the dedicated wallpaper window.
- Implement the `DesktopWallpaperHost` abstraction.
- Add desktop host detection and the supported host strategies identified in Phase 0.
- Add click-through and z-order handling.
- Add primary-monitor placement.
- Add display-change and Explorer-restart recovery.
- Add clean attach/detach lifecycle.
- Keep the Windows static wallpaper underneath as a safe fallback.

**Deliverable:** the visualizer works behind desktop icons and does not interrupt normal desktop interactions.

### Phase 6 — UI and product experience

- Finish Home dashboard.
- Finish Wallpapers library.
- Finish Customize page.
- Finish Audio settings and live meter.
- Finish Performance settings.
- Finish Settings and About pages.
- Add onboarding and privacy explanation.
- Add a consistent visual design system, icons, empty states, and error states.

**Deliverable:** a user can install/run the app, understand it, choose a style, and apply it without developer assistance.

### Phase 7 — Tray, startup, and Windows lifecycle

- Add system tray icon and menu.
- Implement close-to-tray behaviour.
- Implement explicit Exit behaviour.
- Add optional Start with Windows.
- Add fullscreen detection and user-configurable pause rules.
- Add battery/power handling.
- Handle lock/unlock, sleep/resume, display-off, and device changes.
- Test app recovery and single-instance behaviour.

**Deliverable:** the app behaves like a normal background Windows utility.

### Phase 8 — Multi-monitor support

- Enumerate connected displays.
- Create one wallpaper surface per display.
- Apply per-display bounds and DPI scaling.
- Decide whether the same preset runs on all displays or whether each display may have an individual preset.
- Handle display connect/disconnect and monitor rearrangement.
- Test mixed resolution and mixed scaling.

**Deliverable:** reliable wallpaper placement across all connected displays.

### Phase 9 — Settings, diagnostics, and hardening

- Add settings migrations.
- Add log rotation and a `Copy diagnostics` action.
- Add safe fallback states for failed audio capture or wallpaper hosting.
- Add input validation and exception boundaries.
- Remove unnecessary allocations from the audio/render loops.
- Measure startup time, memory, CPU, and GPU.
- Verify no audio is written to disk or sent over the network.

**Deliverable:** a stable release candidate with diagnosable failures.

### Phase 10 — Packaging and release

- Choose MSIX or a signed traditional installer after validating WinUI runtime and desktop-host requirements.
- Publish x64 release builds.
- Include required runtime components or a clear prerequisite installer.
- Add Start Menu shortcut and optional startup registration.
- Add uninstall cleanup for settings only when the user chooses to remove them.
- Ensure uninstall removes startup entries and wallpaper processes.
- Sign the installer and binaries before public distribution.
- Create release notes and a clean first-run experience.

**Deliverable:** a Windows installer that can be installed, updated, and removed cleanly.

---

## 13. Testing plan

### 13.1 Audio test matrix

| Test                            | Expected result                                                   |
| ------------------------------- | ----------------------------------------------------------------- |
| Spotify playing                 | Spectrum reacts to output.                                        |
| YouTube in browser              | Spectrum reacts without browser extension or Spotify integration. |
| VLC playback                    | Spectrum reacts.                                                  |
| Game audio                      | Spectrum reacts to output mix.                                    |
| Windows notification sound      | Brief response if it exceeds the activity threshold.              |
| Pause/stop all audio            | Smooth transition to IdleAmbient after the configured delay.      |
| Very quiet audio                | Behaviour follows sensitivity/noise-gate settings.                |
| Mute output                     | No meaningful reactive signal; idle mode appears after the delay. |
| Switch output device            | Capture reconnects or uses the configured fallback.               |
| Disconnect Bluetooth/USB output | No crash; recoverable status and fallback.                        |
| Different sample rates          | No distortion or invalid buffer access.                           |
| Device in exclusive mode        | Document expected limitations; loopback is a shared-mode feature. |

### 13.2 Desktop host test matrix

- Windows 11 target builds, including 24H2 and later supported versions.
- One monitor and two or more monitors.
- Different monitor resolutions and scaling values.
- Desktop icons remain selectable and draggable.
- Taskbar remains interactive.
- Wallpaper remains behind normal application windows.
- Control window can open without destroying the wallpaper.
- Explorer restart recovers the wallpaper.
- Lock/unlock and sleep/resume recover correctly.
- Display connect/disconnect updates wallpaper bounds.
- Exit leaves the normal static Windows wallpaper visible.

### 13.3 Performance test matrix

- Integrated GPU laptop.
- Discrete GPU laptop, if available.
- Active audio for at least 30 minutes.
- Idle animation for at least 30 minutes.
- Full-screen application pause behaviour.
- Battery power with the configured battery rule.
- Memory usage over a long session.
- Confirm audio buffers do not accumulate in a queue.

### 13.4 Release acceptance criteria

A release candidate is acceptable when:

- A non-developer can install it and apply a wallpaper.
- It reacts to audio from at least Spotify, a browser, and VLC.
- It transitions to the animated idle state reliably.
- Desktop icons and taskbar remain fully usable.
- It survives output-device changes and an Explorer restart.
- It does not leave a black screen or broken desktop if the renderer fails.
- It has no known audio-buffer leak or unbounded render queue.
- Settings persist correctly across restarts.
- Uninstall removes the app and any startup registration.
- No raw audio is stored or transmitted.

---

## 14. Developer setup and how to run

### 14.1 Development environment

Install:

1. Windows 11 x64 development machine.
2. Visual Studio 2022 with the WinUI 3 / Windows App SDK tooling and Windows SDK components.
3. .NET 10 SDK (LTS).
4. Git.
5. A code editor/IDE with C# and XAML support.

Use the current stable Windows App SDK and current stable NAudio 3 package available when the repository is created. Pin dependency versions in the project once the first successful build is verified.

### 14.2 Create the solution

Create the WinUI 3 application project from the Visual Studio template first. Then create the supporting class libraries and tests. A suggested command sequence for the class libraries is:

```powershell
mkdir PulseWall
cd PulseWall

dotnet new sln -n PulseWall

mkdir src, tests

dotnet new classlib -n PulseWall.Core -o src/PulseWall.Core -f net10.0
dotnet new classlib -n PulseWall.Audio -o src/PulseWall.Audio -f net10.0
dotnet new classlib -n PulseWall.Analysis -o src/PulseWall.Analysis -f net10.0
dotnet new classlib -n PulseWall.Visualization -o src/PulseWall.Visualization -f net10.0
dotnet new classlib -n PulseWall.Wallpaper -o src/PulseWall.Wallpaper -f net10.0
dotnet new classlib -n PulseWall.Infrastructure -o src/PulseWall.Infrastructure -f net10.0

dotnet new xunit -n PulseWall.Analysis.Tests -o tests/PulseWall.Analysis.Tests -f net10.0
```

Add the projects to the solution:

```powershell
dotnet sln add src/PulseWall.Core/PulseWall.Core.csproj
dotnet sln add src/PulseWall.Audio/PulseWall.Audio.csproj
dotnet sln add src/PulseWall.Analysis/PulseWall.Analysis.csproj
dotnet sln add src/PulseWall.Visualization/PulseWall.Visualization.csproj
dotnet sln add src/PulseWall.Wallpaper/PulseWall.Wallpaper.csproj
dotnet sln add src/PulseWall.Infrastructure/PulseWall.Infrastructure.csproj
dotnet sln add tests/PulseWall.Analysis.Tests/PulseWall.Analysis.Tests.csproj
```

Create the WinUI 3 project from Visual Studio using the current stable template, then add it to `PulseWall.sln`. The exact template and packaging options can change with Windows App SDK releases, so do not hard-code a stale template name into the setup guide.

Add NAudio to the audio project:

```powershell
dotnet add src/PulseWall.Audio/PulseWall.Audio.csproj package NAudio
```

Add project references according to the dependency direction in Section 5. Keep `PulseWall.Core` independent from UI and audio packages.

### 14.3 Build and test

```powershell
dotnet restore
dotnet build PulseWall.sln -c Debug
dotnet test PulseWall.sln -c Debug
```

Run the WinUI app from Visual Studio during early development so packaging, Windows App SDK bootstrap, and native debugging are configured correctly. Select the x64 target. Do not start by testing the wallpaper host on a critical work desktop; use a development machine or a restore point while iterating on shell integration.

### 14.4 Recommended build order

Run the small proof-of-concept apps from Phase 0 first:

1. `AudioProbe`: reports output level and device state.
2. `SpectrumPreview`: draws a visualizer in a normal window.
3. `WallpaperHostProbe`: places a simple surface behind desktop icons.

Only merge these into the main PulseWall solution after each behaves reliably.

### 14.5 Release build

Use the chosen Windows App SDK deployment model and package format. Generate an x64 Release build, run it on a clean Windows test machine, and verify that all required runtimes are present. Packaging must be tested separately from Visual Studio F5 because the development machine may already have SDK/runtime components installed.

---

## 15. Suggested development milestones

These are sequencing milestones, not calendar promises. The desktop-host feasibility work determines how much implementation is required.

| Milestone                | Completion evidence                                                        |
| ------------------------ | -------------------------------------------------------------------------- |
| M0 — Feasibility         | Desktop host, WASAPI capture, and FFT preview each proven.                 |
| M1 — Audio engine        | Stable live level meter and device switching.                              |
| M2 — Spectrum engine     | 64-band spectrum and reliable silence detection.                           |
| M3 — Preview visualizers | Three visual styles with idle states.                                      |
| M4 — Live desktop        | One-monitor wallpaper hosted behind icons.                                 |
| M5 — Usable app          | Finished dashboard, tray, settings, and onboarding.                        |
| M6 — Reliability         | Explorer restart, device removal, sleep/resume, and error recovery pass.   |
| M7 — Release candidate   | Installer, uninstall, clean-machine verification, and privacy checks pass. |
| M8 — Version 1.0         | Multi-monitor and remaining product polish.                                |

---

## 16. Risks and mitigations

| Risk                                 | Why it matters                                                                                   | Mitigation                                                                                           |
| ------------------------------------ | ------------------------------------------------------------------------------------------------ | ---------------------------------------------------------------------------------------------------- |
| Windows desktop-shell changes        | The wallpaper host relies on shell window hierarchy details that may change.                     | Isolate host code, test Windows builds, keep fallback behaviour, and validate Phase 0 first.         |
| Audio-device switching               | A capture stream may stop when its endpoint disappears or the default device changes.            | Observe endpoint changes and safely recreate the recorder.                                           |
| System sounds trigger the visualizer | Default loopback captures the output mix, not only music.                                        | Expose sensitivity/noise-gate settings and explain the behaviour.                                    |
| Exclusive-mode audio                 | WASAPI loopback is a shared-mode capture feature; some exclusive-mode paths may not be captured. | Document this limitation and test common playback configurations.                                    |
| UI and render thread contention      | Heavy drawing can cause missed frames or delayed controls.                                       | Separate capture, analysis, UI, and render responsibilities; use a latest-frame buffer.              |
| Battery drain                        | A continuously animated wallpaper uses CPU/GPU.                                                  | Idle frame cap, fullscreen pause, battery pause, and performance settings.                           |
| Explorer restart                     | Desktop wallpaper host may be destroyed when the shell restarts.                                 | Detect shell recreation and reattach.                                                                |
| Multi-monitor complexity             | Each monitor has its own size, DPI, and lifecycle.                                               | Ship primary-monitor support first; add per-monitor hosting after the single-monitor path is stable. |
| Installer/runtime mismatch           | The developer machine may already have dependencies installed.                                   | Test packaged release on a clean Windows machine.                                                    |
| Audio privacy concern                | Users may assume the app records music.                                                          | Be explicit: process in memory, no recording, no upload, no audio logs.                              |

---

## 17. Product polish ideas

These are optional differentiators after the core engine works:

- **Quiet mode:** low-motion idle wallpaper for work or study.
- **Bass pulse:** a subtle glow or orb that responds mainly to low frequencies.
- **Minimal mode:** a thin waveform at the bottom of the screen.
- **Night palette:** automatically switch to a softer palette at a configured time.
- **Per-display themes:** different visual styles for laptop panel and external monitor.
- **Preset packs:** downloadable theme packs in a simple, validated local format.
- **Preview mode:** audition a visualizer using generated test signals without playing music.
- **Resource-aware mode:** automatically reduce FPS when the device is on battery or under heavy load.

Avoid adding online theme downloads, accounts, or a marketplace until the standalone desktop experience is stable.

---

## 18. Future mobile direction

The product can later have an Android companion with a live-wallpaper service and its own on-device audio visualizer. However, mobile operating systems do not offer the same unrestricted system-output capture model as Windows. Android audio playback capture has platform and app opt-in restrictions, and iOS has different limitations around system audio and wallpaper behaviour.

Therefore:

- Reuse the visual design language and spectrum algorithms where practical.
- Keep Windows-specific capture and desktop hosting out of shared code.
- Design shared preset/settings data as portable JSON.
- Research Android and iOS capture rules independently before promising system-wide audio reactivity on those platforms.

---

## 19. Recommended first implementation sprint

The very first code should **not** be the polished dashboard. It should answer whether PulseWall can reliably work as a Windows wallpaper and capture the system sound.

Build these three tiny prototypes:

### Prototype 1 — AudioProbe

- Console or minimal WinUI window.
- NAudio 3 `WasapiRecorder` with loopback capture.
- Show selected render endpoint, sample rate, RMS, and peak.
- Test Spotify, YouTube, VLC, mute, silence, and device changes.

### Prototype 2 — SpectrumPreview

- Normal resizable preview window.
- Feed audio samples to FFT.
- Show 64 frequency bars.
- Switch automatically to a smooth idle wave.
- Add only one sensitivity slider.

### Prototype 3 — WallpaperHostProbe

- Empty borderless rendering window.
- Attach behind desktop icons using the selected host strategy.
- Confirm icons remain clickable.
- Confirm correct z-order and recovery after Explorer restart.

When these three prototypes pass, combine them into the production solution and start building the finished UI.

---

## 20. Definition of done for the Windows MVP

The Windows MVP is complete when a user can:

1. Install PulseWall on a supported Windows 11 x64 machine.
2. Launch it and choose a visualizer preset.
3. Apply it as the desktop wallpaper.
4. Play sound through Spotify, a browser, VLC, or another normal player and see the wallpaper react.
5. Stop the sound and see the wallpaper transition into its animated idle spectrum.
6. Change the output device and visual settings without restarting the app.
7. Close the dashboard while the wallpaper continues running in the tray.
8. Pause, resume, or exit from the tray.
9. Restart Windows or Explorer without leaving a broken desktop state.
10. Uninstall the application without leaving a wallpaper window or startup entry behind.

The product must not interfere with desktop icons, normal application windows, taskbar interaction, or system volume. It must not store or transmit raw audio.

---

## 21. Technical references

The following are the main references to use during implementation. Always check the current documentation and package versions when creating the repository.

1. **Microsoft — Windows app development documentation**  
   https://learn.microsoft.com/en-us/windows/apps/desktop/

2. **Microsoft — WinUI 3** (recommended native UI framework for new Windows desktop apps)  
   https://learn.microsoft.com/en-us/windows/apps/winui/

3. **Microsoft — Windows App SDK**  
   https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/

4. **Microsoft — WASAPI Loopback Recording**  
   https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording

5. **NAudio — Recording Audio with WasapiRecorder** (modern NAudio 3 capture API; includes loopback and per-process loopback documentation)  
   https://naudio.github.io/NAudio/docs/WasapiRecorder.html

6. **Microsoft — .NET releases and support**  
   https://learn.microsoft.com/en-us/dotnet/core/releases-and-support

7. **Lively Wallpaper — open-source project** (use as an architectural reference for Windows live-wallpaper behaviour; review its licence before reusing code)  
   https://github.com/rocksdanister/lively

8. **Lively Wallpaper — building and project structure**  
   https://github.com/lively-community/lively/wiki/Building

9. **Microsoft — WebView2 in WinUI 3** (reference only if a future renderer chooses web-based visuals)  
   https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/webview2

---

## Final recommendation

Build PulseWall as a **local-first Windows desktop product** using C# and .NET, not as a web app or a Spotify-specific integration. Start with the three feasibility prototypes: audio capture, spectrum analysis, and wallpaper hosting. Once the wallpaper-host proof works on the Windows versions we intend to support, build the polished WinUI dashboard and expand the visualizer library.

The feature that will make PulseWall feel complete is not merely reacting to music. It is the seamless transition between **live audio-reactive visuals** and a beautiful **always-moving idle spectrum** when the system is quiet.
