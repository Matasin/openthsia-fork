using Veldrid.Sdl2;
using Veldrid;
using System.Diagnostics;
using Veldrid.StartupUtilities;
using System.Numerics;
using ImGuiNET;
using Openthesia.Core.Platform;
using Openthesia.Core;
#if OT_WINDOWS
using Openthesia.Core.Plugins;
#endif
using Openthesia.Settings;
using Openthesia.Core.Midi;

namespace Openthesia;

class Program
{
    public static bool IsRunning = true;
    /* Created by Main before any of them is read, so they are treated as always present. */
    public static Sdl2Window _window = null!;
    private static GraphicsDevice _gd = null!;
    private static CommandList _cl = null!;
    private static ImGuiController _controller = null!;
    private static Vector3 _clearColor = new(0.45f, 0.55f, 0.6f);

    [STAThread]
    static void Main(string[] args)
    {
        NativeUi.SetProcessDpiAware();
        ProgramData.LoadUiScale(); // fonts are baked below, before the rest of the settings load

#if OT_MACOS
        /* Launch Services starts a bundled app before AppKit has activated it, and a window
           created maximized in that window ends up zero sized, so maximize after the first pump. */
        var initialWindowState = WindowState.Normal;
#else
        var initialWindowState = WindowState.Maximized;
#endif

        VeldridStartup.CreateWindowAndGraphicsDevice(
            new WindowCreateInfo(50, 50, 1280, 720, initialWindowState, $"Openthesia {ProgramData.ProgramVersion}"),
            new GraphicsDeviceOptions(false, null, true, ResourceBindingModel.Improved, true, true),
            out _window,
            out _gd);

#if OT_MACOS
        _window.PumpEvents();
        _window.WindowState = WindowState.Maximized;
        _window.PumpEvents();
        _gd.MainSwapchain.Resize((uint)_window.Width, (uint)_window.Height);
#endif

        _cl = _gd.ResourceFactory.CreateCommandList();
        _controller = new ImGuiController(_gd, _gd.MainSwapchain.Framebuffer.OutputDescription, _window.Width, _window.Height);

        _window.Resized += () =>
        {
            int minWidth = (int)(1280 * FontController.DSF);
            int minHeigth = (int)(720 * FontController.DSF);

            if (_window.Width < minWidth)
                _window.Width = minWidth;

            if (_window.Height < minHeigth)
                _window.Height = minHeigth;

            _gd.MainSwapchain.Resize((uint)_window.Width, (uint)_window.Height);
            _controller.WindowResized(_window.Width, _window.Height);
        };

        var stopwatch = Stopwatch.StartNew();
        float deltaTime = 0f;

        ImGuiController.LoadImages(_gd, _controller);
        ProgramData.Initialize();

        Application app = new();
        OpenMidiFileFromArgs(args);

        while (_window.Exists)
        {
            deltaTime = stopwatch.ElapsedTicks / (float)Stopwatch.Frequency;
            stopwatch.Restart();
            InputSnapshot snapshot = _window.PumpEvents();
            if (!_window.Exists) { break; }
            _controller.Update(deltaTime, snapshot);

            if (ImGui.IsKeyPressed(ImGuiKey.F11, false))
            {
                var windowsState = _window.WindowState == WindowState.BorderlessFullScreen 
                    ? WindowState.Normal 
                    : WindowState.BorderlessFullScreen;
                _window.WindowState = windowsState;
            }

#if OT_WINDOWS
            if (CoreSettings.SoundEngine == Enums.SoundEngine.Plugins)
            {
                if (VstPlayer.PluginsChain?.PluginInstrument is VstPlugin instrument)
                {
                    instrument.PluginWindow.PumpEvents();
                }
                foreach (var plugin in VstPlayer.PluginsChain.FxPlugins)
                {
                    if (plugin is VstPlugin plug)
                    {
                        plug.PluginWindow.PumpEvents();
                    }
                }
            }
#endif

            app.OnUpdate();
            if (!app.IsRunning())
            {
                break;
            }

            _cl.Begin();
            _cl.SetFramebuffer(_gd.MainSwapchain.Framebuffer);
            _cl.ClearColorTarget(0, new RgbaFloat(_clearColor.X, _clearColor.Y, _clearColor.Z, 1f));
            _controller.Render(_gd, _cl);
            _cl.End();
            _gd.SubmitCommands(_cl);
            _gd.SwapBuffers(_gd.MainSwapchain);
        }

        ProgramData.SaveSettings();

        _gd.WaitForIdle();
        _controller.Dispose();
        _cl.Dispose();
        _gd.Dispose();
        Process.GetCurrentProcess().Kill(); // temporary solution since process doesn't close when using ASIO4ALL
    }

    /// <summary>
    /// Opens a midi file given on the command line. macOS hands documents to a bundled app this way,
    /// so this is what makes "open -a Openthesia song.mid" and Finder's Open With work.
    /// </summary>
    private static void OpenMidiFileFromArgs(string[] args)
    {
        var path = args.FirstOrDefault(arg =>
            Path.GetExtension(arg).Equals(".mid", StringComparison.OrdinalIgnoreCase) && File.Exists(arg));

        if (path == null)
        {
            return;
        }

        try
        {
            MidiFileHandler.LoadMidiFile(path);

            /* we start and stop the playback so we can change the time before playing the song,
               else falling notes and keypresses are mismatched */
            MidiPlayer.Prime();
            WindowsManager.SetWindow(Enums.Windows.ModeSelection);
        }
        catch (Exception ex)
        {
            NativeUi.MessageBox(ex.Message, $"Couldn't open {Path.GetFileName(path)}", MessageBoxIcon.Error);
        }
    }
}