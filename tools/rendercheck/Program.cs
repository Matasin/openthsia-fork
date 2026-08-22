using System.Numerics;
using ImGuiNET;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Veldrid;
using Veldrid.StartupUtilities;
using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core;
using Openthesia.Core.Midi;
using Openthesia.Enums;

int Width = int.TryParse(Environment.GetEnvironmentVariable("RC_WIDTH"), out var w) ? w : 1920;
int Height = int.TryParse(Environment.GetEnvironmentVariable("RC_HEIGHT"), out var h) ? h : 1080;

VeldridStartup.CreateWindowAndGraphicsDevice(
    new WindowCreateInfo(50, 50, Width, Height, WindowState.Hidden, "Openthesia render check"),
    new GraphicsDeviceOptions(false, null, true, ResourceBindingModel.Improved, true, true),
    out var window,
    out var gd);

Console.WriteLine($"Backend: {gd.BackendType}, device: {gd.DeviceName}");

// Program is internal in the app assembly; the render loop reads the window from this field.
var programType = typeof(ProgramData).Assembly.GetType("Openthesia.Program")!;
programType.GetField("_window", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)!
    .SetValue(null, window);

var factory = gd.ResourceFactory;
var colorTarget = factory.CreateTexture(TextureDescription.Texture2D(
    (uint)Width, (uint)Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.RenderTarget | TextureUsage.Sampled));
var framebuffer = factory.CreateFramebuffer(new FramebufferDescription(null, colorTarget));
var staging = factory.CreateTexture(TextureDescription.Texture2D(
    (uint)Width, (uint)Height, 1, 1, PixelFormat.R8_G8_B8_A8_UNorm, TextureUsage.Staging));

var controller = new ImGuiController(gd, framebuffer.OutputDescription, Width, Height);
ImGuiController.LoadImages(gd, controller);
ProgramData.Initialize();

/* The library reads the scanned folders, and a redirected HOME has none of the real ones. Added
   before the first frame so the browser's own scan picks it up. */
if (Environment.GetEnvironmentVariable("RC_SEED_HISTORY") == "1" && args.Length > 1)
{
    var songFolder = Path.GetDirectoryName(Path.GetFullPath(args[1]));
    if (songFolder != null && !Openthesia.Settings.MidiPathsManager.MidiPaths.Contains(songFolder))
    {
        Openthesia.Settings.MidiPathsManager.MidiPaths.Add(songFolder);
    }
}

var app = new Openthesia.Core.Application();

var cl = factory.CreateCommandList();
var outDir = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
var midiPath = args.Length > 1 ? args[1] : null;
Directory.CreateDirectory(outDir);

void Frame(Vector2? pointerAt = null, bool pressed = false)
{
    InputSnapshot snapshot = window.PumpEvents();
    if (pointerAt.HasValue)
    {
        snapshot = new ClickSnapshot(pointerAt.Value, pressed);
    }
    controller.Update(1f / 60f, snapshot);
    app.OnUpdate();

    cl.Begin();
    cl.SetFramebuffer(framebuffer);
    cl.ClearColorTarget(0, new RgbaFloat(0.45f, 0.55f, 0.6f, 1f));
    controller.Render(gd, cl);
    cl.End();
    gd.SubmitCommands(cl);
    gd.WaitForIdle();
}

void Capture(string name)
{
    // A few frames so animated widgets and the font atlas settle.
    for (int frame = 0; frame < 10; frame++)
    {
        Frame();
    }

    cl.Begin();
    cl.CopyTexture(colorTarget, staging);
    cl.End();
    gd.SubmitCommands(cl);
    gd.WaitForIdle();

    var map = gd.Map<Rgba32>(staging, MapMode.Read);
    var pixels = new Rgba32[Width * Height];
    var distinct = new HashSet<uint>();
    for (int y = 0; y < Height; y++)
    {
        for (int x = 0; x < Width; x++)
        {
            var p = map[x, y];
            pixels[y * Width + x] = p;
            distinct.Add(p.PackedValue);
        }
    }
    gd.Unmap(staging);

    using var image = Image.LoadPixelData<Rgba32>(pixels, Width, Height);
    var outPath = Path.Combine(outDir, name + ".png");
    image.SaveAsPng(outPath);
    Console.WriteLine($"{name}: {distinct.Count} distinct colors -> {outPath}");
}

Capture("01-home");

foreach (var device in Melanchall.DryWetMidi.Multimedia.InputDevice.GetAll())
{
    Openthesia.Settings.DevicesManager.SetInputDevice(device.Name);
    Console.WriteLine($"Selected midi input device: {device.Name}");
    break;
}

WindowsManager.SetWindow(Windows.Settings);
Capture("02-settings");

/* Click each entry in the settings sidebar so its contents can be looked at. The list starts at the
   settings container's top left corner and every row is the same height. */
var sidebarTop = new Vector2(84 + 24, 44 + 52);
foreach (var (section, index) in new[] { "Library", "Sound", "Practice", "Look" }.Select((name, i) => (name, i + 1)))
{
    var rowAt = sidebarTop + new Vector2(110, 23 + index * 52);
    Frame(rowAt, pressed: false);
    Frame(rowAt, pressed: true);
    Frame(rowAt, pressed: true);
    Frame(rowAt, pressed: false);
    Capture($"02-settings-{section.ToLower()}");
}

WindowsManager.SetWindow(Windows.Home);

if (midiPath != null)
{
    MidiFileHandler.LoadMidiFile(midiPath);
    MidiPlayer.Prime();
    Console.WriteLine($"Loaded midi: {MidiFileData.FileName}, notes={MidiFileData.Notes.Count}, tracks={MidiFileData.NoteTracks.Distinct().Count()}, title=\"{window.Title}\"");
    Console.WriteLine("Channels: " + string.Join(", ", MidiChannels.Channels.Select(c => $"{c.Channel + 1}={c.Name}({c.NoteCount})")));

    WindowsManager.SetWindow(Windows.MidiBrowser);
    Capture("03-browser");

    WindowsManager.SetWindow(Windows.ModeSelection);
    Capture("04-mode-selection");

    var setupMode = typeof(Openthesia.Ui.Windows.ModeSelectionWindow).GetMethod(
        "SetupMode", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
    setupMode.Invoke(null, new object[] { false, false });

    int seekMs = int.TryParse(Environment.GetEnvironmentVariable("RC_SEEK_MS"), out var ms) ? ms : 2000;
    MidiPlayer.Playback.MoveToTime(new MetricTimeSpan(0, 0, 0, seekMs));
    MidiPlayer.Timer = seekMs / 1000f * 100f * Openthesia.Core.ScreenCanvasControls.FallSpeedVal;
    Console.WriteLine($"Auto split, all channels: right={LeftRightData.S_IsRightNote.Count(x => x)} left={LeftRightData.S_IsRightNote.Count(x => !x)}");
    Capture("05-playback-all-tracks");

    /* The section ribbon is the progress bar, so a click on it has to land on the moment under the
       cursor rather than on the start of the section that moment falls in. */
    var ribbonAt = new Vector2(Width * 0.6f, 82);
    Frame(ribbonAt, pressed: false);
    Frame(ribbonAt, pressed: true);
    Frame(ribbonAt, pressed: false);
    Console.WriteLine($"Ribbon clicked at 60% of the window: playhead now {MidiPlayer.Seconds:F1}s");
    Capture("05b-ribbon-click");

    MidiChannels.SetMuted(2, true);  // bass guitar
    MidiChannels.SetMuted(9, true);  // drums
    LeftRightData.S_IsRightNote = HandSplitter.Split(MidiFileData.Notes, MidiFileData.NoteTracks);
    Console.WriteLine($"Auto split, piano only: right={LeftRightData.S_IsRightNote.Count(x => x)} left={LeftRightData.S_IsRightNote.Count(x => !x)}");
    Capture("06-playback-piano-only");

    // ---- learning mode must stop on every note until it is played ----
    MidiChannels.UnmuteAll();
    setupMode.Invoke(null, new object[] { true, false });
    Capture("07-learning-mode");

    var tempoMap = MidiFileData.TempoMap;
    var expectedPositions = MidiFileData.Notes
        .Select(note => MathF.Round((float)note.TimeAs<MetricTimeSpan>(tempoMap).TotalSeconds
                                    * Openthesia.Core.ScreenCanvasControls.FallSpeedVal * 100f, 2))
        .Distinct()
        .OrderBy(x => x)
        .ToList();
    int expectedStops = expectedPositions.Count;
    var seenPositions = new List<float>();

    if (int.TryParse(Environment.GetEnvironmentVariable("RC_HOLD"), out var hold))
    {
        Openthesia.Settings.CoreSettings.SetHoldStrictness(hold);
    }
    Console.WriteLine($"Hold strictness: {Openthesia.Settings.CoreSettings.HoldStrictness}%");

    // The count-in is paced by real time, which a headless frame loop has none of.
    Openthesia.Settings.CoreSettings.CountIn = false;

    MidiPlayer.Playback.MoveToStart();
    MidiPlayer.Timer = 0;
    MidiPlayer.RequestPlayback();

    int stops = 0;

    // real events, so the app's own idea of struck versus merely held is exercised
    void SendAllKeys(bool down)
    {
        for (int key = 21; key <= 108; key++)
        {
            Melanchall.DryWetMidi.Core.MidiEvent midiEvent = down
                ? new Melanchall.DryWetMidi.Core.NoteOnEvent(
                    (Melanchall.DryWetMidi.Common.SevenBitNumber)key,
                    (Melanchall.DryWetMidi.Common.SevenBitNumber)100)
                : new Melanchall.DryWetMidi.Core.NoteOffEvent(
                    (Melanchall.DryWetMidi.Common.SevenBitNumber)key,
                    (Melanchall.DryWetMidi.Common.SevenBitNumber)0);
            Openthesia.Core.IOHandle.OnEventReceived(null,
                new Melanchall.DryWetMidi.Multimedia.MidiEventReceivedEventArgs(midiEvent));
        }
    }

    float lastStopPosition = -999f;
    float endOfPiece = expectedPositions.Last() + 20f;
    int framesStopped = 0;
    bool keysDown = false;
    bool traceWasRunning = false;

    /* The playback runs on a wall clock while this loop runs as fast as it can draw, so the budget
       is only a backstop against a piece that never finishes — not a limit on how long one is. */
    for (int frame = 0; frame < 400000 && MidiPlayer.Timer <= endOfPiece; frame++)
    {
        Frame();

        // RC_TRACE=1 logs every time the piece stops and starts, which is what a wait looks like.
        if (Environment.GetEnvironmentVariable("RC_TRACE") == "1" && MidiPlayer.IsTimerRunning != traceWasRunning)
        {
            var traced = PracticePlan.Current(MidiPlayer.CurrentSeconds);
            Console.WriteLine($"  frame {frame}: {(MidiPlayer.IsTimerRunning ? "run " : "stop")}" +
                $" at {MidiPlayer.CurrentSeconds:F3}s chord={traced.Progress.Played}/{traced.Progress.Total}" +
                $" awaited=[{string.Join(",", traced.KeysAwaited)}]");
            traceWasRunning = MidiPlayer.IsTimerRunning;
        }

        if (MidiPlayer.IsTimerRunning)
        {
            framesStopped = 0;
            continue;
        }

        if (Math.Abs(MidiPlayer.Timer - lastStopPosition) > 0.001f)
        {
            stops++;
            seenPositions.Add(MidiPlayer.Timer);
            lastStopPosition = MidiPlayer.Timer;
        }

        /* A player who holds what they are told to hold and only re-strikes when the app keeps
           asking. Holding through a repeated note is what used to lock the piece up. */
        framesStopped++;
        if (!keysDown)
        {
            SendAllKeys(down: true);
            keysDown = true;
        }
        else if (framesStopped % 6 == 0)
        {
            SendAllKeys(down: false);
            keysDown = false;
        }
    }

    bool reachedEnd = MidiPlayer.Timer > endOfPiece;
    Console.WriteLine(reachedEnd
        ? "Learning mode: played through to the end"
        : $"Learning mode: STUCK at {MidiPlayer.Timer / 100f / Openthesia.Core.ScreenCanvasControls.FallSpeedVal:F1}s of music");

    SendAllKeys(down: false);
    MidiPlayer.StopTimer();
    MidiPlayer.Playback.Stop();
    var missed = expectedPositions
        .Where(expected => !seenPositions.Any(seen => Math.Abs(seen - expected) <= 7f))
        .ToList();
    Console.WriteLine($"Learning mode: stopped on {stops} of {expectedStops} note positions " +
        $"({100.0 * stops / expectedStops:F1}%)");
    Console.WriteLine($"  expected positions: {string.Join(", ", expectedPositions)}");
    Console.WriteLine($"  stopped at:         {string.Join(", ", seenPositions.Select(p => p.ToString("F1")))}");
    Console.WriteLine($"  missed positions: {(missed.Count == 0 ? "none" : string.Join(", ", missed))}");

    /* ---- session summary ----
       Made up, not played: the screen is about the shape of a run, and a synthetic run with a few
       ragged bars and a gap exercises every state the chart can be in. */
    int summaryBars = Math.Max(1, MidiFileData.BeatTimes.Count / BeatGrid.BeatsPerBar);
    var summaryRun = new RunRecord { StartedUtc = DateTime.UtcNow, Seconds = 640 };

    for (int bar = 1; bar <= summaryBars; bar++)
    {
        if (bar % 9 == 4)
        {
            continue; // a bar the player never reached
        }

        int barWrong = bar % 7 == 3 ? 4 + bar % 3 : bar % 5 == 0 ? 1 : 0;
        int barCorrect = 8 - Math.Min(4, barWrong);
        summaryRun.Bars.Add(new RunTally { Index = bar, Correct = barCorrect, Wrong = barWrong });
        summaryRun.Correct += barCorrect;
        summaryRun.Wrong += barWrong;
    }

    for (int section = 1; section <= MidiFileData.SectionTimes.Count + 1; section++)
    {
        int sectionWrong = section % 2 == 0 ? 12 : 1;
        summaryRun.Sections.Add(new RunTally { Index = section, Correct = 120 - sectionWrong, Wrong = sectionWrong });
    }

    Openthesia.Ui.Windows.SessionSummaryWindow.Show(MidiFileData.FilePath, summaryRun);
    Capture("08-session-summary");

    // ---- the section ribbon and the drill strip, over the practice screen ----
    SectionGrades.LoadFrom([summaryRun]);
    DrillQueue.Set(WeakSpots.From(summaryRun, MidiFileData.BeatTimes,
        MidiFileData.MidiFile.GetDuration<MetricTimeSpan>().TotalSeconds));
    WindowsManager.SetWindow(Windows.MidiPlayback);
    Capture("09-drill");
}

/* The home screen is a view over the score book, so it needs one. Writing runs would land in the
   real Scores.json, so this only runs when RC_SEED_HISTORY says HOME has been pointed somewhere
   throwaway for the purpose. */
if (Environment.GetEnvironmentVariable("RC_SEED_HISTORY") == "1")
{
    var seededAt = DateTime.UtcNow;

    void SeedRun(string piece, int daysAgo, int correct, int wrong, int minutes, params (int Bar, int Wrong)[] bars)
    {
        var run = new RunRecord
        {
            StartedUtc = seededAt.AddDays(-daysAgo),
            Seconds = minutes * 60,
            Correct = correct,
            Wrong = wrong,
        };

        foreach (var (bar, barWrong) in bars)
        {
            run.Bars.Add(new RunTally { Index = bar, Correct = 10 - barWrong, Wrong = barWrong });
        }

        for (int section = 1; section <= 4; section++)
        {
            int sectionWrong = section == 2 ? 14 : 2;
            run.Sections.Add(new RunTally { Index = section, Correct = 120 - sectionWrong, Wrong = sectionWrong });
        }

        Openthesia.Settings.ScoreBook.RecordRun(piece, run);
    }

    // The piece that was loaded, so the library shows a real row with a real record against it.
    string sorrow = MidiFileData.FilePath is { Length: > 0 } loaded
        ? loaded
        : "/Users/piano/Naruto - Sadness and Sorrow.mid";
    const string golden = "/Users/piano/Love Story x Golden Brown.mid";

    SeedRun(golden, 4, 700, 180, 12, (5, 6), (12, 4));
    SeedRun(sorrow, 3, 800, 120, 18, (17, 7), (10, 5), (3, 4));
    SeedRun(sorrow, 2, 850, 90, 21, (17, 6), (24, 4));
    SeedRun(golden, 1, 760, 140, 9, (5, 5), (30, 3));
    SeedRun(sorrow, 0, 900, 60, 14, (17, 5), (10, 3), (24, 2), (33, 2));

    WindowsManager.SetWindow(Windows.Home);
    Capture("10-home-dashboard");

    WindowsManager.SetWindow(Windows.MidiBrowser);

    // Click the first row so the detail column has something to show.
    var rowAt = new Vector2(600, 178);
    Frame(rowAt, pressed: false);
    Frame(rowAt, pressed: true);
    Frame(rowAt, pressed: true);
    Frame(rowAt, pressed: false);

    Capture("11-library");
}


/// <summary>A snapshot with the left button held at one point, so a control can be clicked.</summary>
sealed class ClickSnapshot : InputSnapshot
{
    private readonly Vector2 _at;
    private readonly bool _pressed;

    public ClickSnapshot(Vector2 at, bool pressed)
    {
        _at = at;
        _pressed = pressed;
    }

    public IReadOnlyList<KeyEvent> KeyEvents => Array.Empty<KeyEvent>();
    public IReadOnlyList<MouseEvent> MouseEvents => new[] { new MouseEvent(MouseButton.Left, _pressed) };
    public IReadOnlyList<char> KeyCharPresses => Array.Empty<char>();
    public Vector2 MousePosition => _at;
    public float WheelDelta => 0;
    public bool IsMouseDown(MouseButton button) => _pressed && button == MouseButton.Left;
}
