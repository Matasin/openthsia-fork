<p align="center">
 <img src="https://i.imgur.com/aN1rSmB.png" width="200" height="200" />
</p>

# Openthesia (macOS fork)

A fork of [ImAxel0/Openthesia](https://github.com/ImAxel0/Openthesia), a MIDI visualizer for piano in the style of Synthesia. This fork adds a native **macOS (Apple Silicon)** build and turns the app into a practice tool. It scores every bar, finds the weak spots, suggests fingerings and tracks progress over days.

![Practice mode: falling notes with finger numbers, the section ribbon and the run panel](docs/screenshots/practice.png)

## What the fork adds

### Practice

- **Practice, Listen and Arrange** for each piece, with start point, starting tempo and hands chosen before you start.
- **Learning mode** waits for the right key. It answers repeated and doubled notes, ignores keys held down in advance, and asks you to hold long notes for a set share of their length.
- **Sections** are found automatically and shown as a ribbon (A, B, C…). Each section is graded clean, rough or new.
- **Section repeat** loops one part with a count-in and a metronome.
- **Session summary** shows accuracy bar by bar and section by section, and lists the worst bars.
- **Drill weak spots** repeats the four bars that went wrong, then moves to the next weak spot.
- **Progress** is kept per piece: dated runs, a best run, a practice streak and a daily goal on the home screen.

### Hands and fingering

- **Automatic hand split** follows the hands through the piece and splits each instrument on its own. It handles wide and pedalled chords, and plays notes that need a third hand as audible assist.
- **Finger suggestions** come from a cost-based search for each hand. They keep the hand position, respect manual fingers, and keep the thumb off black keys.
- **Arrange** lets you correct which hand plays what and set fingers. Edits are saved per file.
- **Pedal-baked holds** are shortened to what a hand can keep, so a piece never asks for a third hand.
- **Piano part extraction** colours one part and waits for it. The other parts play as backing.

### App

- New home screen, library with folders and progress filters, and a settings window with a live preview.
- Interface scale, readable secondary text and colourblind-safe hand colours.
- Each MIDI channel plays on its own synthesizer channel. Channels can be muted.
- The library scans only Downloads by default, so macOS does not ask for access to other folders.

Upstream features stay: MIDI playback at any speed, Free play with recording to MIDI, SoundFonts (`.sf2`), colours and glow effects. On Windows, video recording and VST2 plugins also stay.

## Screenshots

Rendered headless with `tools/rendercheck` at 1440 × 900. Progress, streak and scores are demo data.

| Home | Piece setup |
| --- | --- |
| ![Home screen with today's goal, streak and weak spots](docs/screenshots/home.png) | ![Piece setup with Practice, Listen and Arrange](docs/screenshots/piece-setup.png) |
| **Session summary** | **Settings: Look** |
| ![Session summary with accuracy per bar and per section](docs/screenshots/summary.png) | ![Look settings with a live preview of note blocks and finger numbers](docs/screenshots/settings-look.png) |

## Platforms

| Feature | Windows | Linux (Wine) | macOS (arm64) |
| --- | --- | --- | --- |
| MIDI playback and practice | ✅ | ✅ | ✅ |
| MIDI input/output devices | ✅ | ✅ | ✅ (CoreMIDI) |
| SoundFonts | ✅ | ✅ | ✅ |
| Video recording | ✅ | ✖️ | ✖️ |
| VST2 plugins | ✅ | ✅ (not well tested) | ✖️ |

The macOS build renders through Metal and plays sound through SDL2. Windows keeps `net6.0` and all its packages; Windows-only code is behind `#if OT_WINDOWS`. The fork is developed and tested on macOS. CI also builds and tests on Windows. Linux under Wine is not tested.

Details of the port and its limits are in [MACOS-PORT-REPORT.md](MACOS-PORT-REPORT.md).

## Building

### macOS (Apple Silicon)

```sh
brew install dotnet cmake
xcodebuild -downloadComponent MetalToolchain   # compiles the Metal shaders
./build-macos.sh --install                     # builds and replaces /Applications/Openthesia.app
```

The script publishes a self-contained `osx-arm64` build. It also builds an arm64 SDL2 (the one in `Veldrid.SDL2` is x86_64 only), compiles the ImGui Metal shaders, assembles the bundle and signs it ad hoc. `--install` copies the bundle to `/Applications` and refreshes Launch Services, so Spotlight opens the new build.

Put `.sf2` files in `Openthesia.app/Contents/MacOS/SoundFonts` to get sound. The folder is created on first run. To open a MIDI file at start:

```sh
open -a Openthesia --args ~/Music/song.mid
```

### Windows

1. Install the [.NET 6 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/6.0).
2. Build `Openthesia/Openthesia.csproj` with your IDE or `dotnet build`.
3. For SoundFonts, run the app once to create the `SoundFonts` folder next to the build, then put your `.sf2` files in it.

A ready-made Windows installer of the original app is in the [upstream releases](https://github.com/ImAxel0/Openthesia/releases). This fork has no releases.

## Tests

```sh
dotnet test tests/Openthesia.Tests/Openthesia.Tests.csproj -c Release
```

The tests cover practice gating, hand splitting, fingering, sections, weak spots, the session summary and settings. `tools/` holds headless checks: `rendercheck` renders the real UI into PNGs (the screenshots above come from it), and `midicheck`, `audiocheck`, `soundcheck` and `keycheck` check MIDI, audio and input.

## SoundFonts credits

From https://freepats.zenvoid.org/

- **Upright Piano KW**: [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)
- **YDP Grand Piano**: [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/)
- **Salamander Grand Piano**: [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/)
- **Old Piano FB**: [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)

## Thanks to

- [ImAxel0](https://github.com/ImAxel0) for the original Openthesia
- [DryWetMidi](https://melanchall.github.io/drywetmidi/index.html)
- [NAudio](https://github.com/naudio/NAudio)
- [MeltySynth](https://github.com/sinshu/meltysynth)
- [VST.NET](https://github.com/obiwanjacobi/vst.net)
- [Dear ImGui](https://github.com/ocornut/imgui) & [ImGui.NET](https://github.com/ImGuiNET/ImGui.NET)
- [Veldrid](https://github.com/veldrid/veldrid) and [SDL2](https://www.libsdl.org/)
