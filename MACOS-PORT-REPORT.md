# Openthesia — macOS Apple Silicon build report

Date: 2026-08-02 · Host: macOS 26.5.1 (25F80), Apple M2 Pro · Xcode 26.3 · .NET SDK 10.0.302 (Homebrew, arm64)

## Result

**Working native arm64 build.** `Openthesia.app` runs, renders through Metal, opens MIDI files and
enumerates CoreMIDI devices. Two features have no macOS counterpart and are compiled out
(video recording, VST2 plugins).

| Artifact | Path |
| --- | --- |
| Installed app | `/Applications/Openthesia.app` (Spotlight finds it) |
| Repo (branch `macos-arm64`) | `~/openthesia-fork` |
| Build output | `~/openthesia-fork/build/macos/Openthesia.app` |
| Build script | `~/openthesia-fork/build-macos.sh` (`--install` copies it to /Applications) |
| Test MIDI file | `~/Documents/openthesia-test.mid` (4 tracks: 2 piano voices, bass, drums — safe to delete) |

```sh
./build-macos.sh --install                       # rebuild and install
open -a Openthesia --args ~/Documents/song.mid   # open a file straight away
```

## Why the upstream project did not build

`Openthesia.csproj` targeted `net6.0` and referenced four Windows-only packages, and the code used
Win32 directly:

| Dependency | Used for | macOS status |
| --- | --- | --- |
| `Vanara.PInvoke.User32` | `MessageBox`, `SetProcessDPIAware`, `GetDpiForWindow`, cursors, `SetWindowPos` | replaced |
| `Syroot.Windows.IO.KnownFolders` | Documents / Downloads / Music / Videos / RoamingAppData | replaced |
| `ScreenRecorderLib` | video capture (Windows Media Foundation) | removed, feature compiled out |
| `VST.NET2-Host` | VST2 hosting — ships `lib/net6.0/x86\|x64` mixed-mode assemblies plus `Ijwhost.dll` | removed, feature compiled out |
| `NAudio` `WaveOutEvent` / `AsioOut` | audio output | replaced with an SDL2 backend |
| `comdlg32` / `IFileOpenDialog` | file and folder pickers | replaced with AppleScript pickers |

Three further blockers were not dependency-level:

1. **No Metal shaders.** `ImGuiController.LoadEmbeddedShaderCode` asks for `imgui-vertex.metallib` /
   `imgui-frag.metallib` when the backend is Metal, but only the D3D11 bytecode was checked in, so
   the renderer had nothing to load.
2. **SDL2 has no arm64 binary.** `Veldrid.SDL2` 4.9.0 ships `runtimes/osx-x64/native/libsdl2.dylib`
   only. `ImGui.NET`'s `libcimgui.dylib` and DryWetMidi's native library *are* universal.
3. **Windows path separators** in `"Openthesia\\HandsData"` and `"SoundFonts\\SalamanderGrandPiano.sf2"`.

## What was changed

35 files, +1136 / −95. Windows behaviour is untouched — every Windows-only path is now behind
`#if OT_WINDOWS`, and the Windows build keeps `net6.0` and all four packages.

### New platform layer — `Openthesia/Core/Platform/`

| File | Purpose |
| --- | --- |
| `NativeUi.cs` | `MessageBox` / `SetProcessDpiAware` / `GetDpiScale`; Win32 on Windows, SDL2 elsewhere |
| `Sdl2Interop.cs` | P/Invoke into the same `libsdl2.dylib` Veldrid loads (message box + audio) |
| `UserFolders.cs` | replaces `KnownFolders`; maps app data to `~/Library/Application Support`, videos to `~/Movies` |
| `PlatformFeatures.cs` | `VstPluginsSupported` / `ScreenRecordingSupported` for UI gating |
| `SafeDirectory.cs` | directory listing that tolerates TCC-denied folders |

### New audio backend — `Openthesia/Core/Audio/`

`SdlAudioOut` implements NAudio's `IWavePlayer` on SDL2's queued-audio API. A feeder thread keeps
roughly `DesiredLatency` ms of float32 audio queued, so nothing has to be marshalled onto SDL's
realtime callback thread. `AudioOutput.Create()` picks `WaveOutEvent` on Windows and `SdlAudioOut`
elsewhere; `SoundFontPlayer` and `VstPlayer` now hold an `IWavePlayer` instead of a `WaveOutEvent`.

### Metal shaders

`Core/Resources/imgui-{vertex,frag}.metal` reproduce the binding model the pipeline declares —
`ResourceBindingModel.Default`, so the vertex buffer takes `buffer(0)` and the projection matrix
`buffer(1)`, with `texture(0)` / `sampler(0)` in the fragment stage. An MSBuild target compiles them
with `xcrun metal` into `obj/.../metal/` and embeds them under the resource names the loader probes.

### File dialogs

`MacFileDialog` drives `osascript` (`choose file`, `choose file name`, `choose folder`) out of
process, so the AppKit modal panel never runs on the render thread SDL owns. Win32 filter strings
such as `"midi files (*.mid)|*.mid"` are translated into AppleScript `of type` lists, with a fallback
to an unfiltered panel. The existing `OpenFileDialog` / `SaveFileDialog` / `FolderPicker` public APIs
are unchanged, so no call site moved.

### Two real macOS bugs found and fixed

1. **TCC crash.** `SettingsWindow` and `MidiBrowserWindow` call `Directory.GetFiles` on the default
   MIDI paths every frame. macOS gates Desktop / Documents / Downloads, so the first render of either
   screen threw `UnauthorizedAccessException` and killed the app. All five scan sites now go through
   `SafeDirectory`, and the bundle declares `NSDocumentsFolderUsageDescription` and friends so macOS
   shows a meaningful consent prompt.
2. **Zero-sized window under Launch Services.** A window created with `WindowState.Maximized` comes
   back 0×0 when the app is started by `open` / Finder (AppKit has not activated the app yet), while
   a direct `exec` was fine. The window is now created normal and maximized after the first event
   pump.

### Build script

`build-macos.sh` publishes self-contained `osx-arm64`, builds SDL2 2.32.10 for arm64 from source
(cached in `build/sdl2-<version>/`), stages it as `libsdl2.dylib` — the exact name `Veldrid.SDL2`
probes for — generates the icon and `Info.plist`, and ad-hoc signs the bundle.

Homebrew's `sdl2` is now `sdl2-compat`, which is a shim over SDL3 and dlopens `libSDL3.dylib` at
runtime. It was tried first: the app started but the window came up 260×202. Building genuine SDL2
also keeps the bundle self-contained instead of depending on a Homebrew SDL3 install.

## Verification

### 1. Application starts ✅

Launched both directly and through `open` (the Finder path). Window is on screen, maximized to
1512×949 points on the built-in display, process stable.

```
owner=Openthesia layer=0 onscreen=1 bounds={Height = 949; Width = 1512; X = 0; Y = 33;}
```

`~/Library/Application Support/Openthesia/HandsData` is created on first run, confirming the
app-data path rewrite.

### 2. Rendering ✅

Screen capture is blocked for the terminal by macOS TCC, so the app's own renderer was driven into
an offscreen Metal framebuffer and read back — same `ImGuiController`, same shaders, same
`Application.OnUpdate()`, rendered by the real `Openthesia.dll`:

```
Backend: Metal, device: Apple M2 Pro
01-home: 2244 distinct colors
02-settings: 1666 distinct colors
03-mode-selection: 1187 distinct colors
04-midi-playback: 5733 distinct colors
```

Home, settings, mode selection and the playback canvas all render correctly — fonts, the logo
texture, alpha blending, the piano keyboard and falling note blocks. Settings shows the macOS paths
(`/Users/patryk/Documents`, `/Users/patryk/Downloads`, `/Users/patryk/Music`) and correctly hides the
ASIO and VST sections.

### 3. Opening a MIDI file ✅

```
Loaded midi: openthesia-test.mid, notes=8, title="Openthesia (openthesia-test.mid)"
```

Parsed, tempo map and playback built, hands data initialised, and the playback canvas rendered the
falling notes. Also verified standalone against DryWetMidi 8.0.1 on arm64:

```
RuntimeIdentifier: osx-arm64 · Process arch: Arm64
MIDI READ OK  format=MultiTrack notes=8 duration=0:0:19:791
playback built: duration=0:0:19:791
```

### 4. Audio output ✅

```
Output device type: SdlAudioOut
State after Play(): Playing, format=32 bit IEEFloat: 44100Hz 2 channels
Samples pushed through the provider after 1.5 s: 139040
AUDIO OK: SDL device opened and consumed audio in real time
```

139040 stereo samples in 1.5 s ≈ 1.58 s of audio at 44.1 kHz — real-time consumption, no drift.

> Openthesia ships no `.sf2`, on any platform. For sound, drop a SoundFont into
> `Openthesia.app/Contents/MacOS/SoundFonts/` (created on first run) and pick it in Settings.
> Upstream suggests <https://freepats.zenvoid.org/>.

### 5. CASIO CDP-S110 detection ✅

With the keyboard connected, CoreMIDI exposes it and DryWetMidi enumerates it on arm64:

```
CoreMIDI input devices:
  - CASIO USB-MIDI
CoreMIDI output devices:
  - CASIO USB-MIDI
```

Selecting it in the app binds successfully — Settings → MIDI DEVICES → Input device shows
**CASIO USB-MIDI**. (While the keyboard was unplugged, CoreMIDI still listed the device with
`offline=1` and no endpoints, and both APIs correctly reported nothing online.)

Re-check any time with:

```sh
cd ~/openthesia-fork/tools/midicheck && dotnet run -c Release
```

## Features added on top of the port

| Feature | Notes |
| --- | --- |
| Automatic hand separation | `HandSplitter` guesses left/right on load: separate tracks win when a file provides two voices far enough apart; a single-track part uses a bounded whole-piece search over playable chord cuts. The search penalises held-note overreach, crossings, large jumps and figures changing hands instead of committing greedily at each onset. If an onset itself needs a third hand, its minimum inner harmony becomes faint assisted backing: it still sounds but is not required in practice. On by default (Settings → PLAYBACK). A saved hands file always wins; edit mode has a wand button to re-run it. |
| Per-channel muting | The playback screen lists the channels the file actually uses, named from their program change (`Drums`, `Electric Bass (finger)`, …). Muted channels are neither played nor drawn, and muting re-runs the hand split over what is left — which is what turns a full arrangement into a two-hand piano part. A file written on one channel keeps the row, naming the one instrument it holds, rather than hiding a setting that looks lost. |
| Recent files | Remembered across runs and listed first in the browser. |
| Browser rework | Folder shown per row, cached folder scan instead of a filesystem hit every frame, empty and no-match states. |
| Open a file from the command line | `open -a Openthesia --args song.mid`. |
| Video recording settings hidden | The feature has no macOS backend, so the settings section is compiled out too. |
| Practice decided on the clock | `PracticeSession` reads which chord is owed, whether a strike may answer it and how long a key is held from the playback clock. It was read off the screen before — a note counted as arriving when its block overlapped the keyboard line — which fails differently at every frame rate. Nothing in it knows about pixels or the loaded file, so it is covered by tests. |
| Section repeat, count-in, metronome | The detected sections can be stepped through and one of them repeated until it is clean, with a bar counted in before each pass and a click on the beat. Practice mode stops at every note, so the piece keeps no tempo of its own without one. |
| Pedal-baked holds trimmed | A transcription usually writes the sustain pedal into the note lengths, so a bass note is four beats long because the pedal held it, not a finger. `PedalHolds` shortens any note still sounding at a strike its part cannot cover with two hands, longest held first, until what is left is playable — a note struck within the last 120ms is the same grab and is left alone. The sound is untouched: playback reads the file's own events, so the note still rings. On a well written file it changes nothing. |
| Accuracy per piece | Notes struck when Openthesia asked for them against notes struck when it did not, banked per file as a best run. |
| The top bar stays put | The controls used to fade out unless the pointer was near the top of the screen, and the lock that pinned them lived inside the bar it hid. Both are gone: the bar is always there. |
| Runs recorded with their shape | `ScoreBook` keeps every attempt worth counting — dated, timed, and broken down by section and by bar — alongside the best figures. `PracticeStats` charges each note to the point in the piece it was due at. |
| Session summary | Stopping a practice run opens a screen showing today's best, the change against the best and against the last session, one bar per bar of music, a per-section table and the worst bars, with a button to drill them. |
| Weak spots and drilling | `WeakSpots` cuts a run into four-bar stretches worth repeating, worst first and never overlapping. `PracticeLoop.LoopSpan` repeats an arbitrary stretch rather than a whole section, and the drill queue is stepped through from the practice screen. |
| Section ribbon | The piece under the progress bar, cut into its sections and coloured by how each went last pass — clean, rough, or never played. It is the progress bar too: clicking moves to the moment under the cursor and dragging scrubs, counting in once the drag is over. |
| Home dashboard | Where you left off, today's minutes against a goal, the streak, the weak spots waiting, and the recent pieces with their ribbons. Replaces the four-button splash. |
| Library rows say where a piece stands | A progress ribbon, a state chip, the best run and the length. File lengths are cached by path and last-write time, and parsed a few per frame, so a rescan is not a stall. |
| Settings sidebar and preview | The five tabs became a column, and the Look section previews note blocks over real keys under the current settings. |
| Platform shortcuts | Cmd+Q quits and Cmd+, opens settings (Ctrl elsewhere). SDL hands these keys to the app rather than acting on them. |

## Tests and CI

`tests/Openthesia.Tests` covers the parts whose output is only visible as behaviour: which notes
practice waits for, which hand a note lands in, where a section starts, how a section is cut, how a
bar is counted in, which bar and section a note is charged to, which stretches a run marks as worth
repeating, how the drill queue steps, and which holds are shortened to what two hands can keep. `.github/workflows/build.yml` builds macOS and Windows and runs them, since
every change made here has to leave the Windows build alone.

```sh
dotnet test tests/Openthesia.Tests/Openthesia.Tests.csproj
```

## Known limitations on macOS

| Limitation | Reason |
| --- | --- |
| No video recording | ScreenRecorderLib is Windows Media Foundation only; the record buttons are compiled out |
| No VST2 plugins | VST.NET2 loads Windows plugin DLLs through mixed-mode interop; the sound engine option is hidden |
| No ASIO | Windows-only driver model; the option is hidden and `AsioOut` is never constructed |
| Non-Retina rendering | Veldrid sizes the Metal swapchain in points; enabling `SDL_WINDOW_ALLOW_HIGHDPI` would need swapchain and mouse-coordinate work in Veldrid |
| Mouse cursor does not change shape | upstream already gated cursor updates to Windows |
| Finder “Open With” does not pass the file | macOS delivers documents via an Apple Event, which SDL2 does not forward to argv; use `open -a Openthesia --args file.mid` |
| First scan of Documents/Downloads prompts | macOS TCC; denied folders render as empty instead of crashing |
| Hand separation is a guess | Single-track files have no hand metadata. The search chooses the lowest-cost playable path; when an onset needs a third hand, it protects the bass and top voice and turns the unreachable inner notes into audible assist. Edit mode overrides the hand choices and saves them per file. |

## Helper projects (verification only, outside the repo)

| Path | Purpose |
| --- | --- |
| `~/openthesia-fork/tools/rendercheck` | renders the real app UI into an offscreen Metal framebuffer and saves PNGs |
| `~/openthesia-fork/tools/midicheck` | DryWetMidi MIDI file read + CoreMIDI device enumeration |
| `~/openthesia-fork/tools/audiocheck` | drives `SdlAudioOut` with a sine wave |
