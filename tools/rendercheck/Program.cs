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

// click each settings tab so its contents can be looked at
foreach (var (tab, x) in new[] { ("Library", 408f), ("Sound", 501f), ("Practice", 599f), ("Look", 690f) })
{
    var tabAt = new Vector2(x, 193f);
    Frame(tabAt, pressed: false);
    Frame(tabAt, pressed: true);
    Frame(tabAt, pressed: true);
    Frame(tabAt, pressed: false);
    Capture($"02-settings-{tab.ToLower()}");
}

WindowsManager.SetWindow(Windows.Home);

if (midiPath != null)
{
    MidiFileHandler.LoadMidiFile(midiPath);
    MidiPlayer.Playback.Start();
    MidiPlayer.Playback.Stop();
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

    for (int frame = 0; frame < 20000 && MidiPlayer.Timer <= endOfPiece; frame++)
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
