using System.Numerics;
using ImGuiNET;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Veldrid;
using Veldrid.StartupUtilities;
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

void Capture(string name)
{
    // A few frames so animated widgets and the font atlas settle.
    for (int frame = 0; frame < 10; frame++)
    {
        var snapshot = window.PumpEvents();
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

    MidiPlayer.Playback.MoveToTime(new Melanchall.DryWetMidi.Interaction.MetricTimeSpan(0, 0, 2));
    Console.WriteLine($"Auto split, all channels: right={LeftRightData.S_IsRightNote.Count(x => x)} left={LeftRightData.S_IsRightNote.Count(x => !x)}");
    Capture("05-playback-all-tracks");

    MidiChannels.SetMuted(2, true);  // bass guitar
    MidiChannels.SetMuted(9, true);  // drums
    LeftRightData.S_IsRightNote = HandSplitter.Split(MidiFileData.Notes, MidiFileData.NoteTracks);
    Console.WriteLine($"Auto split, piano only: right={LeftRightData.S_IsRightNote.Count(x => x)} left={LeftRightData.S_IsRightNote.Count(x => !x)}");
    Capture("06-playback-piano-only");
}
