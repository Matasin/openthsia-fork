using IconFonts;
using ImGuiNET;
using Melanchall.DryWetMidi.Multimedia;
using NAudio.Wave;
using System.Numerics;
using static Openthesia.Settings.CoreSettings;
using static Openthesia.Settings.AudioDriverManager;
using static Openthesia.Settings.DevicesManager;
using static Openthesia.Settings.MidiPathsManager;
using static Openthesia.Settings.SoundFontsPathsManager;
using static Openthesia.Settings.ThemeManager;
using Openthesia.Ui.Helpers;
using Openthesia.Core;
using Openthesia.Core.FileDialogs;
using Openthesia.Core.Midi;
using Openthesia.Core.SoundFonts;
using Openthesia.Enums;
using Openthesia.Settings;
#if OT_WINDOWS
using Openthesia.Core.Plugins;
#endif
using System.IO;
using Openthesia.Core.Platform;

namespace Openthesia.Ui.Windows;

public class SettingsWindow : ImGuiWindow
{
    private static readonly (string Icon, string Name)[] _sections =
    [
        (FontAwesome6.Keyboard, "Devices"),
        (FontAwesome6.Folder, "Library"),
        (FontAwesome6.VolumeHigh, "Sound"),
        (FontAwesome6.Gamepad, "Practice"),
        (FontAwesome6.Paintbrush, "Look"),
    ];

    private static readonly string[] _blurbs =
    [
        "Which keyboard Openthesia listens to, and where it sends what it plays.",
        "The folders Openthesia scans for pieces.",
        "What Openthesia plays sound through.",
        "What shows on screen, how strict a run is, and what happens before it starts.",
        "Everything here changes the preview straight away.",
    ];

    private int _section;

    private int? _lastInputNote;
    private double _lastInputTime;

    public SettingsWindow()
    {
        _id = Enums.Windows.Settings.ToString();
        _active = false;
    }

    protected override void OnImGui()
    {
        ImGui.GetWindowDrawList().AddRectFilled(Vector2.Zero, _io.DisplaySize, Palette.U32(Palette.Canvas));

        AppRail.Draw(Enums.Windows.Settings);

        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false) && !ImGui.IsAnyItemActive())
        {
            WindowsManager.SetWindow(Enums.Windows.Home);
            return;
        }

        float sidebar = ImGuiUtils.Scaled(280);
        DrawSectionList(new Vector2(AppRail.Scaled, 0), sidebar);

        float left = AppRail.Scaled + sidebar;
        DrawPage(new Vector2(left, 0), _io.DisplaySize.X - left);
    }

    /// <summary>
    /// Tabs put five words in a row across the top and made the page under them feel like a dialog.
    /// A column reads as what it is: five places to be, one of them where you are.
    /// </summary>
    private void DrawSectionList(Vector2 origin, float width)
    {
        ImGui.GetWindowDrawList().AddLine(new Vector2(origin.X + width, 0),
            new Vector2(origin.X + width, _io.DisplaySize.Y), Palette.U32(Palette.Hairline));

        var padding = new Vector2(ImGuiUtils.Scaled(24), ImGuiUtils.Scaled(44));

        using (AutoFont title = new(FontController.GetFontOfSize(25)))
        {
            Cards.Text(origin + padding, "Settings", Palette.Text);
        }

        float y = origin.Y + padding.Y + ImGuiUtils.Scaled(52);
        float rowWidth = width - padding.X * 2;

        using AutoFont body = new(FontController.GetFontOfSize(17));

        for (int index = 0; index < _sections.Length; index++)
        {
            var (icon, name) = _sections[index];
            var at = new Vector2(origin.X + padding.X, y);
            var size = new Vector2(rowWidth, ImGuiUtils.Scaled(46));
            bool selected = _section == index;

            if (selected)
            {
                ImGui.GetWindowDrawList().AddRectFilled(at, at + size, Palette.U32(Palette.Hairline),
                    ImGuiUtils.Scaled(10));
            }

            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton($"##settings{name}", size))
            {
                _section = index;
            }

            float textY = at.Y + (size.Y - ImGui.GetTextLineHeight()) / 2;

            using (AutoFont icons = new(FontController.Font16_Icon12))
            {
                Cards.Text(new Vector2(at.X + ImGuiUtils.Scaled(15), textY + ImGuiUtils.Scaled(2)), icon,
                    selected ? Palette.Text : Palette.Secondary);
            }

            Cards.Text(new Vector2(at.X + ImGuiUtils.Scaled(46), textY), name,
                selected ? Palette.Text : Palette.Secondary);

            y += size.Y + ImGuiUtils.Scaled(6);
        }
    }

    private void DrawPage(Vector2 origin, float width)
    {
        var padding = new Vector2(ImGuiUtils.Scaled(48), ImGuiUtils.Scaled(44));
        var (_, name) = _sections[_section];

        using (AutoFont title = new(FontController.GetFontOfSize(30)))
        {
            Cards.Text(origin + padding, name, Palette.Text);
        }

        using (AutoFont body = new(FontController.GetFontOfSize(17)))
        {
            Cards.Text(origin + padding + new Vector2(0, ImGuiUtils.Scaled(42)), _blurbs[_section],
                Palette.Tertiary);
        }

        ImGui.SetCursorScreenPos(origin + padding + new Vector2(0, ImGuiUtils.Scaled(84)));

        ImGui.PushFont(FontController.GetFontOfSize(17));
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, ImGuiUtils.FixedSize(new Vector2(12, 9)));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, ImGuiUtils.FixedSize(new Vector2(10, 12)));

        if (ImGui.BeginChild("Settings page",
            new Vector2(width - padding.X * 2, _io.DisplaySize.Y - padding.Y - ImGuiUtils.Scaled(84) - ImGuiUtils.Scaled(30))))
        {
            switch (_section)
            {
                case 0: DrawDeviceSettings(); break;
                case 1: DrawLibrarySettings(); break;
                case 2: DrawSoundSettings(); break;
                case 3: DrawPracticeSettings(); break;
                default: DrawLookSettings(); break;
            }

            DrawScrollFade();

            ImGui.EndChild();
        }

        ImGui.PopStyleVar(2);
        ImGui.PopFont();
    }

    private void DrawDeviceSettings()
    {
        // One group on the page, so no group heading: the page title already says "Devices".
        // Input and output side by side where they fit, as Look lays out its groups.
        SideBySide(IsTwoColumn(ImGui.GetContentRegionAvail().X, FontController.DSF), DrawInputDevice, DrawOutputDevice);
    }

    private void DrawInputDevice()
    {
        bool hasInputs = InputDevice.GetDevicesCount() > 0;

        ImGui.BeginDisabled(!hasInputs);
        if (BeginSettingsCombo("Input device", IDevice != null ? IDevice.Name : "None"))
        {
            for (int i = 0; i < InputDevice.GetAll().Count; i++)
            {
                if (ImGui.Selectable(InputDevice.GetByIndex(i).Name))
                {
                    SetInputDevice(i);
                }
            }
            ImGui.EndCombo();
        }
        ImGui.EndDisabled();

        if (hasInputs)
        {
            DrawInputCheck();
        }
        else
        {
            HelperText("No MIDI keyboard found. Plug one in by USB and it shows up here.");
        }

        ImGui.Dummy(new Vector2(0, U(4)));

        SettingsCheckbox(VelocityZeroLabel, ref VelocityZeroIsNoteOff, VelocityZeroHelper(hasInputs), isDisabled: !hasInputs);
    }

    private static void DrawOutputDevice()
    {
        bool hasOutputs = OutputDevice.GetDevicesCount() > 0;
        // The same test the Sound page warns with, so the two pages cannot disagree about silence.
        bool isAppSounding = SilenceNotice(CoreSettings.SoundEngine, SoundFontsPaths.Sum(CountSoundFonts), hasOutputDevice: false) == null;

        ImGui.BeginDisabled(!hasOutputs);
        if (BeginSettingsCombo("Output device", OutputDeviceLabel(ODevice?.Name, isAppSounding)))
        {
            if (ImGui.Selectable(OutputDeviceLabel(null, isAppSounding)))
            {
                ReleaseOutputDevice();
            }

            for (int i = 0; i < OutputDevice.GetAll().Count; i++)
            {
                if (ImGui.Selectable(OutputDevice.GetByIndex(i).Name))
                {
                    SetOutputDevice(i);
                }
            }
            ImGui.EndCombo();
        }
        ImGui.EndDisabled();

        HelperText(OutputHelper(hasOutputs, isAppSounding));
    }

    /// <summary>
    /// Whether the chosen keyboard is heard was a guess until a piece was open. A line that names the
    /// last key struck answers it here, where the device is picked.
    /// </summary>
    private void DrawInputCheck()
    {
        var strikes = IOHandle.Keyboard.NewStrikes;
        if (strikes.Count > 0)
        {
            _lastInputNote = strikes[^1];
            _lastInputTime = ImGui.GetTime();
        }

        using AutoFont small = new(FontController.GetFontOfSize(15));
        var at = ImGui.GetCursorScreenPos();
        float lineHeight = ImGui.GetTextLineHeight();
        float radius = U(4);

        bool isFresh = _lastInputNote != null && ImGui.GetTime() - _lastInputTime < 0.35;
        var dot = _lastInputNote == null ? Palette.Divider
            : isFresh ? Palette.Clean : new Vector4(Palette.Clean.X, Palette.Clean.Y, Palette.Clean.Z, 0.55f);

        ImGui.GetWindowDrawList().AddCircleFilled(at + new Vector2(radius, lineHeight / 2), radius, Palette.U32(dot));
        Cards.Text(at + new Vector2(radius * 2 + U(8), 0), InputCheckText(_lastInputNote), Palette.Secondary);
        ImGui.Dummy(new Vector2(0, lineHeight));
    }

    private static void DrawLibrarySettings()
    {
        int index = 0;
        foreach (var path in MidiPaths.ToList())
        {
            // Counted the way the library counts, subfolders included, or the two disagree.
            int pieces = SafeDirectory.GetFilesRecursive(path, "*.mid").Count;
            var (name, location) = FolderLines(path, HomeFolder);

            if (FolderRow($"midi{index}", path, name, location, PieceCountText(pieces),
                pieces == 0 ? Palette.Tertiary : Palette.Secondary, isRemovable: true))
            {
                MidiPaths.Remove(path);
            }
            index++;
        }

        if (MidiPaths.Count == 0)
        {
            HelperText("No folders yet. Add the folder your MIDI files are in.");
        }

        ImGui.Dummy(new Vector2(0, U(4)));

        if (AddFolderButton("##addMidiPath"))
        {
            var dlg = new FolderPicker { InputPath = MidiPaths.FirstOrDefault() ?? HomeFolder };
            if (dlg.ShowDialog(Program._window.Handle) == true && dlg.ResultPath != null)
            {
                if (MidiPaths.Contains(dlg.ResultPath))
                {
                    NativeUi.MessageBox("Specified folder is already present", "Error", MessageBoxIcon.Error);
                }
                else
                {
                    MidiPaths.Add(dlg.ResultPath);
                }
            }
        }
    }

    private static int CountSoundFonts(string path) =>
        SafeDirectory.GetFiles(path).Count(file => Path.GetExtension(file) == ".sf2");

    private static void DrawSoundSettings()
    {
        var fontPaths = SoundFontsPaths.ToList();
        var fontCounts = fontPaths.Select(CountSoundFonts).ToList();

        if (BeginSettingsCombo("Sound engine", CoreSettings.SoundEngine.ToString()))
        {
            foreach (var engine in Enum.GetValues<SoundEngine>())
            {
                if (engine == Enums.SoundEngine.Plugins && !PlatformFeatures.VstPluginsSupported)
                    continue;

                if (ImGui.Selectable(engine.ToString(), engine == CoreSettings.SoundEngine))
                {
                    SetSoundEngine(engine);

                    NativeUi.MessageBox("A restart of the application is required to apply the changes.\n" +
                        "The app will automatically close after closing this window.", "Info", MessageBoxIcon.Information);

                    Application.AppInstance.Quit();
                }

                if (engine == Enums.SoundEngine.SoundFonts)
                    ImGui.SetItemTooltip("Built in or external soundfonts will be used for audio playback");
                else if (engine == Enums.SoundEngine.Plugins)
                    ImGui.SetItemTooltip("VST Plugins will be used for audio playback and processing");
            }
            ImGui.EndCombo();
        }

        string? silence = SilenceNotice(CoreSettings.SoundEngine, fontCounts.Sum(), ODevice != null);
        if (silence != null)
        {
            ImGui.Dummy(new Vector2(0, U(4)));
            Notice(silence);
        }

        if (CoreSettings.SoundEngine != Enums.SoundEngine.None)
        {
            ImGui.Dummy(new Vector2(0, U(8)));

            if (BeginSettingsCombo("Audio driver", AudioDriverType.ToString()))
            {
                foreach (var driver in Enum.GetValues<AudioDriverTypes>())
                {
                    if (driver == AudioDriverTypes.ASIO && !IsAsioSupported)
                        continue;

                    var flag = driver == AudioDriverTypes.ASIO && !AsioDriverNames.Any()
                        ? ImGuiSelectableFlags.Disabled : ImGuiSelectableFlags.None;

                    if (ImGui.Selectable(driver.ToString(), false, flag))
                    {
                        if (driver == AudioDriverTypes.ASIO)
                        {
                            // if switching to ASIO, select the first availible driver
                            SetAsioDriverDevice(AsioDriverNames[0]);
                        }
                        // change driver type
                        SetAudioDriverType(driver);

                        NativeUi.MessageBox("A restart of the application is required.\n" +
                            "The app will automatically close after closing this window.", "Info", MessageBoxIcon.Information);

                        Application.AppInstance.Quit();
                    }
                }
                ImGui.EndCombo();
            }
            Drawings.Tooltip("Driver used by SoundFonts or Plugins for sound playback\n" +
                "- WaveOut: higher latency, good enough for listening only\n" +
                "- ASIO: lower latency, ideal if playing a midi instrument");

#if OT_WINDOWS
            if (AudioDriverType == AudioDriverTypes.ASIO)
            {
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.20f, 0.32f, 0.94f, 1));
                ImGui.SameLine();
                if (ImGui.Button("ASIO settings"))
                {
                    if (CoreSettings.SoundEngine == Enums.SoundEngine.SoundFonts)
                        MidiPlayer.SoundFontEngine?.AsioOut.ShowControlPanel();
                    else if (CoreSettings.SoundEngine == Enums.SoundEngine.Plugins)
                        VstPlayer.AsioOut?.ShowControlPanel();
                }
                ImGui.PopStyleColor();

                ImGui.Dummy(new(10));

                if (BeginSettingsCombo("ASIO driver", SelectedAsioDriverName))
                {
                    foreach (var driver in AsioDriverNames)
                    {
                        if (ImGui.Selectable(driver))
                        {
                            SetAsioDriverDevice(driver);

                            NativeUi.MessageBox("A restart of the application is required.\n" +
                                "The app will automatically close after closing this window.", "Info", MessageBoxIcon.Information);

                            Application.AppInstance.Quit();
                        }
                    }
                    ImGui.EndCombo();
                }
            }
#endif

            if (AudioDriverType == AudioDriverTypes.WaveOut)
            {
                ImGui.Dummy(new Vector2(0, U(8)));

                if (SettingsSlider("SoundFont latency", ref WaveOutLatency, 15, 300, $"{WaveOutLatency} ms",
                    "Lower is quicker but can crackle. Under 100 ms works for most setups (default 75)."))
                {
                    if (CoreSettings.SoundEngine == Enums.SoundEngine.SoundFonts)
                        MidiPlayer.SoundFontEngine?.ChangeLatency(WaveOutLatency);
#if OT_WINDOWS
                    else if (CoreSettings.SoundEngine == Enums.SoundEngine.Plugins)
                        VstPlayer.ChangeLatency(WaveOutLatency);
#endif
                }
            }
        }

        GroupHeader("sound fonts");

        for (int index = 0; index < fontPaths.Count; index++)
        {
            string path = fontPaths[index];
            // The built-in folder ships with the app: its build path means nothing, and removing it
            // can leave the app with no font at all.
            bool isBuiltIn = index == 0;
            var (name, location) = FolderLines(path, HomeFolder);
            if (isBuiltIn)
                name = "Built-in SoundFonts";

            // While the page warns of silence, the empty folders are why: they carry the warning colour.
            var countColour = fontCounts[index] > 0 ? Palette.Secondary
                : silence != null ? Palette.Warning : Palette.Tertiary;

            if (FolderRow($"sf{index}", path, name, location, SoundFontCountText(fontCounts[index]),
                countColour, isRemovable: !isBuiltIn))
            {
                SoundFontsPaths.Remove(path);
            }
        }

        ImGui.Dummy(new Vector2(0, U(4)));

        if (AddFolderButton("##addSoundPath"))
        {
            var dlg = new FolderPicker { InputPath = HomeFolder };
            if (dlg.ShowDialog(Program._window.Handle) == true && dlg.ResultPath != null)
            {
                if (SoundFontsPaths.Contains(dlg.ResultPath))
                {
                    NativeUi.MessageBox("Specified folder is already present", "Error", MessageBoxIcon.Error);
                }
                else
                {
                    SoundFontsPaths.Add(dlg.ResultPath);
                }
            }
        }

#if OT_WINDOWS
        // PLUGINS
        GroupHeader("plugins (vst)");

        ImGui.Checkbox("Open plugins at startup", ref OpenPluginAtStart);
        ImGui.SetItemTooltip("When on, plugin windows are opened when the application is run.");

        ImGui.Dummy(new(10));

        ImGui.SeparatorText("Plugin Instrument");

        string instrumentName = VstPlayer.PluginsChain?.PluginInstrument == null
            ? "None" : VstPlayer.PluginsChain.PluginInstrument.PluginName;

        ImGui.BeginDisabled();
        ImGui.InputText("##instrument", ref instrumentName, 1000, ImGuiInputTextFlags.ReadOnly);
        ImGui.EndDisabled();

        if (VstPlayer.PluginsChain?.PluginInstrument is VstPlugin vst)
        {
            ImGui.SameLine();
            if (ImGui.Button(FontAwesome6.ScrewdriverWrench))
            {
                vst.OpenPluginWindow();
            }
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(CoreSettings.SoundEngine != Enums.SoundEngine.Plugins);
        if (ImGui.Button($"Choose##plugin_instrument"))
        {
            var dialog = new OpenFileDialog()
            {
                Title = "Select a VST2 plugin instrument",
                Filter = "vst plugin (*.dll)|*.dll"
            };
            dialog.ShowOpenFileDialog();

            if (dialog.Success)
            {
                var file = new FileInfo(dialog.Files.First());
                var plugin = new VstPlugin(file.FullName);
                if (plugin.PluginType != PluginType.Instrument)
                {
                    plugin.Dispose();
                    NativeUi.MessageBox("Plugin is not an instrument.", "Error Loading Plugin", MessageBoxIcon.Error);
                }
                else
                {
                    VstPlayer.PluginsChain.AddPlugin(plugin);
                    PluginsPathManager.LoadValidInstrumentPath(file.FullName);
                }
            }
        }
        ImGui.EndDisabled();

        ImGui.Dummy(new(10));
        ImGui.SeparatorText("Plugin Effects");

        ImGui.BeginDisabled();
        if (CoreSettings.SoundEngine != Enums.SoundEngine.Plugins || VstPlayer.PluginsChain?.FxPlugins.Count == 0)
        {
            string effectName = "None";
            ImGui.InputText("##fx", ref effectName, 100, ImGuiInputTextFlags.ReadOnly);

            ImGui.SameLine();
            ImGui.ArrowButton("move_up", ImGuiDir.Up);
            ImGui.SameLine();
            ImGui.ArrowButton("move_down", ImGuiDir.Down);
        }
        else if (CoreSettings.SoundEngine == Enums.SoundEngine.Plugins && VstPlayer.PluginsChain != null)
        {
            foreach (var effect in VstPlayer.PluginsChain.FxPlugins.ToList())
            {
                string effectName = effect.PluginName;
                ImGui.InputText($"##{effect.PluginId}", ref effectName, 1000, ImGuiInputTextFlags.ReadOnly);

                bool enabled = effect.Enabled;

                ImGui.SameLine();
                ImGui.EndDisabled();
                if (ImGui.Checkbox($"##enabled{effect.PluginId}", ref enabled))
                {
                    effect.Enabled = !effect.Enabled;
                }
                ImGui.SameLine();
                if (effect is VstPlugin vstEffect)
                {
                    if (ImGui.Button($"{FontAwesome6.ScrewdriverWrench}##{effect.PluginId}"))
                    {
                        vstEffect.OpenPluginWindow();
                    }
                }
                ImGui.SameLine();
                if (ImGui.ArrowButton($"move_up{effect.PluginId}", ImGuiDir.Up))
                {
                    int pluginIndex = VstPlayer.PluginsChain.FxPlugins.IndexOf(effect);
                    int otherIndex = pluginIndex - 1;
                    if (otherIndex >= 0)
                    {
                        VstPlayer.PluginsChain.SwapFxPlugins(pluginIndex, otherIndex);
                    }
                }
                ImGui.SameLine();
                if (ImGui.ArrowButton($"move_down{effect.PluginId}", ImGuiDir.Down))
                {
                    int pluginIndex = VstPlayer.PluginsChain.FxPlugins.IndexOf(effect);
                    int otherIndex = pluginIndex + 1;
                    if (otherIndex < VstPlayer.PluginsChain.FxPlugins.Count)
                    {
                        VstPlayer.PluginsChain.SwapFxPlugins(pluginIndex, otherIndex);
                    }
                }
                ImGui.SameLine();
                ImGuiTheme.PushButton(new Vector4(0.8f, 0, 0.2f, 1), new Vector4(0.7f, 0, 0.2f, 1), new Vector4(1, 0, 0.2f, 1));
                if (ImGui.Button($"{FontAwesome6.PlugCircleXmark}##remove_plugin{effect.PluginId}"))
                {
                    VstPlayer.PluginsChain.RemovePlugin(effect);
                    if (effect is VstPlugin plug)
                    {
                        var path = plug.PluginContext.Find<string>("PluginPath");
                        PluginsPathManager.EffectsPath.Remove(path);
                    }
                }
                ImGuiTheme.PopButton();
                ImGui.BeginDisabled();
                ImGui.Spacing();
            }
        }
        ImGui.EndDisabled();

        ImGui.Spacing();

        ImGui.BeginDisabled(CoreSettings.SoundEngine != Enums.SoundEngine.Plugins);
        if (ImGui.Button($"Add Effect##plugin_effect"))
        {
            var dialog = new OpenFileDialog()
            {
                Title = "Select a VST2 plugin effect",
                Filter = "vst plugin (*.dll)|*.dll"
            };
            dialog.ShowOpenFileDialog();

            if (dialog.Success)
            {
                var file = new FileInfo(dialog.Files.First());
                var plugin = new VstPlugin(file.FullName);
                if (plugin.PluginType == PluginType.Instrument)
                {
                    plugin.Dispose();
                    NativeUi.MessageBox("Plugin is not an effect.", "Error Loading Plugin", MessageBoxIcon.Error);
                }
                else
                {
                    VstPlayer.PluginsChain.AddPlugin(plugin);
                    PluginsPathManager.EffectsPath.Add(file.FullName);
                }
            }
        }
        ImGui.EndDisabled();
#endif
    }

    private static void DrawPracticeSettings()
    {
        GroupHeader("on screen", isFirst: true);

        bool showFingerings = ScreenCanvasControls.ShowFingerings;
        if (SettingsCheckbox("Show finger numbers", ref showFingerings,
            "Numbers generated or set in Arrange, shown on the notes. Look shows how they read."))
        {
            ScreenCanvasControls.SetShowFingerings(showFingerings);
        }

        SettingsCheckbox("Show shortcut hints", ref ShowShortcutHints,
            "The line of keyboard shortcuts under the transport while a piece is open.");

        GroupHeader("input");

        SettingsCheckbox(KeyboardInputLabel, ref KeyboardInput,
            "Mouse input and letter shortcuts turn off while this is on.");

#if OT_WINDOWS
        // VIDEO RECORDING
        GroupHeader("video recording");

        ImGui.Checkbox("Auto Start Playback", ref VideoRecStartsPlayback);
        ImGui.SetItemTooltip("When turned on, midi playback will automatically start when a video record is fired.");
        ImGui.SameLine();
        ImGui.Checkbox("Open Destination Folder", ref VideoRecOpenDestFolder);
        ImGui.SetItemTooltip("When turned on, the destination folder of the recorded video clip will be opened on record stop.");
        ImGui.SameLine();
        ImGui.Checkbox("Auto Play", ref VideoRecAutoPlay);
        ImGui.SetItemTooltip("When turned on, the recorded video clip will be played using your default video player on record stop.");

        ImGui.Dummy(new(10));

        int[] framerates = { 30, 60, 120 };
        if (ImGui.BeginCombo("Recording Framerate", $"{VideoRecFramerate} FPS"))
        {
            foreach (var framerate in framerates)
            {
                if (ImGui.Selectable($"{framerate} FPS", framerate == VideoRecFramerate))
                {
                    SetVideoRecFramerate(framerate);
                }
            }
            ImGui.EndCombo();
        }
        ImGui.SetItemTooltip("Framerate of the recording.\nUse 30 or 60 if you aim to share the video on platforms like YouTube.");

        ImGui.Dummy(new(10));

        ImGui.BeginDisabled();
        ImGui.InputText("Destination Folder", ref VideoRecDestFolder, 10000, ImGuiInputTextFlags.ReadOnly);
        ImGui.EndDisabled();
        ImGui.SetItemTooltip("Folder where video recordings will be saved.");

        ImGui.SameLine();
        if (ImGui.Button($"Change {FontAwesome6.FolderClosed}##video_rec_path"))
        {
            var dlg = new FolderPicker();
            dlg.InputPath = "C:\\";
            if (dlg.ShowDialog(Program._window.Handle) == true)
            {
                SetVideoRecDestFolder(dlg.ResultPath);
            }
        }

#endif

        GroupHeader("playback");

        SettingsSlider(HoldNotesLabel, ref HoldStrictness, 0, 100, $"{HoldStrictness}%",
            "How much of each long note you must hold for it to count. 0% lets a tap through.");

        ImGui.Dummy(new Vector2(0, U(4)));

        SettingsCheckbox("Auto hand separation", ref AutoHandSplit,
            "Splits a piece into left and right hand when it opens.");
        Drawings.Tooltip("Uses the piece's two voices when it has them and the note register otherwise. " +
            "Hands you edit yourself are saved per file and always take priority.");

        if (SettingsCheckbox("Mute the app's sound", ref MutedOutput,
            "You hear only your own instrument."))
        {
            MidiPlayer.SoundFontEngine?.ApplyOutputMute();
        }

        /* Metronome, count-in and the daily goal were only reachable from the panel over a piece, so
           there was no way to set them up before opening one. */
        GroupHeader("every run");

        SettingsCheckbox("Metronome", ref CoreSettings.Metronome,
            "Clicks on the beat. A piece that waits for you keeps no tempo of its own.");

        SettingsCheckbox("Count a bar in", ref CoreSettings.CountIn,
            "Counts a bar before a run or a repeat starts, so the first note is not late.");

        int goal = DailyPracticeMinutes;
        if (SettingsSlider("Daily goal", ref goal, 5, 180, $"{goal} min",
            "The figure the home screen measures today's practice against."))
        {
            SetDailyPracticeMinutes(goal);
        }

        ImGui.Dummy(new Vector2(0, U(32)));
    }

    /// <summary>One note of the Look preview, on a white key counted from C3.</summary>
    public readonly record struct PreviewNote(
        int WhiteKey, bool IsBlack, bool IsLeft, int Finger, string Name, int Octave, int Velocity, float Start, float Length);

    /// <summary>
    /// Two hands over two octaves, every finger once, so colour, roundness, note text and finger
    /// numbers are judged together. Start and Length are fractions of the fall height; a note that
    /// ends at 1 is the one being played.
    /// </summary>
    public static readonly PreviewNote[] PreviewNotes =
    [
        new(0, false, true, 5, "C", 3, 72, 0.55f, 0.45f),
        new(1, true, true, 4, "D#", 3, 50, 0.05f, 0.25f),
        new(2, false, true, 3, "E", 3, 58, 0.40f, 0.30f),
        new(3, true, true, 2, "F#", 3, 84, 0.45f, 0.25f),
        new(4, false, true, 1, "G", 3, 64, 0.00f, 0.32f),
        new(7, false, false, 1, "C", 4, 96, 0.62f, 0.38f),
        new(8, false, false, 2, "D", 4, 104, 0.30f, 0.25f),
        new(9, false, false, 3, "E", 4, 88, 0.00f, 0.26f),
        new(10, true, false, 4, "F#", 4, 110, 0.40f, 0.22f),
        new(11, false, false, 5, "G", 4, 120, 0.00f, 0.30f),
    ];

    /// <summary>
    /// How far the preview notes fall, in unscaled points. Kept short so the controls under the
    /// preview fit on one screen; every note is still tall enough to hold its finger badge.
    /// </summary>
    public const float PreviewFallHeight = 130;

    /// <summary>White keys in the preview: C3 to C5.</summary>
    private const int PreviewWhiteKeys = 15;

    /// <summary>C3 counted in white keys from A0, the way <see cref="KeysUtils.HasBlack"/> counts.</summary>
    private const int PreviewFirstKey = 16;

    /// <summary>
    /// Where a finger badge sits: 4 points above the bottom of its block, where the eye meets the
    /// note as it arrives. A block too short to hold it gets the badge just above it instead.
    /// </summary>
    public static float FingerBadgeCenterY(float top, float bottom, float badge, float scale)
    {
        float margin = 4 * scale;
        return bottom - top >= 26 * scale
            ? bottom - margin - badge / 2
            : top - margin - badge / 2;
    }

    /// <summary>
    /// Note colour, roundness, glow, text and finger numbers only mean something once you see a
    /// note. This draws the same blocks the canvas does, so what is shown here is what a piece will
    /// look like.
    /// </summary>
    private static void DrawNotePreview()
    {
        var drawList = ImGui.GetWindowDrawList();
        var origin = ImGui.GetCursorScreenPos();
        float width = MathF.Min(ImGui.GetContentRegionAvail().X, U(900));

        float gap = U(16);
        float keyWidth = (width - gap * 2) / PreviewWhiteKeys;
        float fallHeight = U(PreviewFallHeight);
        float keyHeight = MathF.Min(U(56), keyWidth * 2.2f);
        float tileHeight = gap * 2 + fallHeight + keyHeight;

        Cards.Inset(origin, new Vector2(width, tileHeight));

        var fall = new Vector2(origin.X + gap, origin.Y + gap);
        var keys = new Vector2(fall.X, fall.Y + fallHeight);

        var pressed = PreviewNotes.Where(note => note.Start + note.Length >= 0.999f).ToList();
        DrawPreviewKeys(drawList, keys, keyWidth, keyHeight, pressed);

        drawList.PushClipRect(fall, new Vector2(fall.X + keyWidth * PreviewWhiteKeys, keys.Y), true);

        // Black notes over white ones, as on the keyboard, so neither hides the other's badge.
        foreach (var note in PreviewNotes.OrderBy(note => note.IsBlack))
        {
            var color = note.IsLeft ? ThemeManager.LeftHandCol : ThemeManager.RightHandCol;
            float left = note.IsBlack
                ? fall.X + note.WhiteKey * keyWidth + keyWidth * 3 / 4
                : fall.X + note.WhiteKey * keyWidth + U(1);
            float right = note.IsBlack
                ? fall.X + note.WhiteKey * keyWidth + keyWidth * 5 / 4
                : fall.X + (note.WhiteKey + 1) * keyWidth - U(1);
            var min = new Vector2(left, fall.Y + note.Start * fallHeight);
            var max = new Vector2(right, fall.Y + (note.Start + note.Length) * fallHeight);

            if (NeonFx)
            {
                for (int ring = 0; ring < 3; ring++)
                {
                    var glow = new Vector4(color.X, color.Y, color.Z, 0.2f + (3 - ring) * 0.2f) * 0.5f * 0.7f;
                    drawList.AddRect(min - new Vector2(1), max + new Vector2(1), ImGui.GetColorU32(glow),
                        NoteRoundness, 0, ring * 2);
                }
            }

            var fill = note.IsBlack ? ImGuiUtils.DarkenColor(color, 0.25f) : color;
            if (UseVelocityAsNoteOpacity)
            {
                fill.W = Math.Clamp(note.Velocity / 127f, 0.3f, 1f);
            }

            drawList.AddRectFilled(min, max, ImGui.GetColorU32(fill), NoteRoundness);

            float centerX = (min.X + max.X) / 2;
            float badge = FingerBadgeDiameter(note.IsBlack, FontController.DSF);
            float badgeY = FingerBadgeCenterY(min.Y, max.Y, badge, FontController.DSF);

            if (ScreenCanvasControls.ShowTextNotes)
            {
                string text = ScreenCanvasControls.TextType switch
                {
                    TextTypes.Velocity => note.Velocity.ToString(),
                    TextTypes.Octave => note.Octave.ToString(),
                    _ => note.Name,
                };

                using AutoFont label = new(FontController.GetFontOfSize(15));
                var size = ImGui.CalcTextSize(text);
                float textBottom = ScreenCanvasControls.ShowFingerings ? badgeY - badge / 2 - U(2) : (min.Y + max.Y) / 2 + size.Y / 2;
                var at = new Vector2(centerX - size.X / 2, textBottom - size.Y);
                drawList.AddText(at + new Vector2(1), ImGui.GetColorU32(new Vector4(0, 0, 0, 0.75f)), text);
                drawList.AddText(at, ImGui.GetColorU32(new Vector4(1, 1, 1, 0.9f)), text);
            }

            if (ScreenCanvasControls.ShowFingerings)
            {
                // Drawn as the canvas draws it: round for the right hand, square for the left, so
                // hands are not told apart by colour alone.
                var center = new Vector2(centerX, badgeY);
                float radius = badge / 2;
                float outline = U(1.5f);
                uint shadow = ImGui.GetColorU32(new Vector4(0, 0, 0, 0.35f));
                uint paper = ImGui.GetColorU32(Vector4.One);

                if (note.IsLeft)
                {
                    var half = new Vector2(radius * 0.92f);
                    float rounding = radius * 0.4f;
                    drawList.AddRectFilled(center - half - new Vector2(outline), center + half + new Vector2(outline), shadow, rounding + outline);
                    drawList.AddRectFilled(center - half, center + half, paper, rounding);
                }
                else
                {
                    drawList.AddCircleFilled(center, radius + outline, shadow, 24);
                    drawList.AddCircleFilled(center, radius, paper, 24);
                }

                using AutoFont digit = new(FontController.GetFontOfSize(note.IsBlack ? 15 : 17));
                string finger = note.Finger.ToString();
                var at = center - ImGui.CalcTextSize(finger) / 2;
                drawList.AddText(new Vector2(MathF.Round(at.X), MathF.Round(at.Y)), Palette.U32(Palette.Canvas), finger);
            }
        }

        drawList.PopClipRect();

        DrawPreviewLegend(drawList, new Vector2(origin.X + width - gap, origin.Y + gap));

        ImGui.Dummy(new Vector2(width, tileHeight));
    }

    /// <summary>
    /// Which colour and badge shape is which hand, in the empty top right corner of the preview:
    /// the swatch rows below are too far away to answer it.
    /// </summary>
    private static void DrawPreviewLegend(ImDrawListPtr drawList, Vector2 topRight)
    {
        using AutoFont body = new(FontController.GetFontOfSize(15));
        float line = ImGui.GetTextLineHeight();
        float mark = U(12);
        var rows = new[] { ("Left hand", ThemeManager.LeftHandCol, true), ("Right hand", ThemeManager.RightHandCol, false) };

        for (int row = 0; row < rows.Length; row++)
        {
            var (label, colour, isSquare) = rows[row];
            float y = topRight.Y + row * (line + U(6));
            float textX = topRight.X - ImGui.CalcTextSize(label).X;
            Cards.Text(new Vector2(textX, y), label, Palette.Secondary);

            var center = new Vector2(textX - U(10) - mark / 2, y + line / 2);
            if (isSquare)
                drawList.AddRectFilled(center - new Vector2(mark / 2), center + new Vector2(mark / 2), ImGui.GetColorU32(colour), U(3));
            else
                drawList.AddCircleFilled(center, mark / 2, ImGui.GetColorU32(colour), 20);
        }
    }

    /// <summary>
    /// The same keys the canvas draws, the played notes held down, so coloured key presses can be
    /// judged here rather than by loading a piece to find out.
    /// </summary>
    private static void DrawPreviewKeys(
        ImDrawListPtr drawList, Vector2 origin, float keyWidth, float keyHeight, IReadOnlyList<PreviewNote> pressed)
    {
        uint Tint(bool isBlack, int whiteKey)
        {
            var hit = pressed.FirstOrDefault(note => note.IsBlack == isBlack && note.WhiteKey == whiteKey);
            if (hit.Finger == 0)
                return ImGui.GetColorU32(Vector4.One);

            return KeyPressColorMatch
                ? ImGui.GetColorU32(hit.IsLeft ? ThemeManager.LeftHandCol : ThemeManager.RightHandCol)
                : ImGui.GetColorU32(ImGuiTheme.HtmlToVec4("#888888"));
        }

        for (int key = 0; key < PreviewWhiteKeys; key++)
        {
            drawList.AddImageRounded(Drawings.C,
                new Vector2(origin.X + key * keyWidth, origin.Y),
                new Vector2(origin.X + key * keyWidth + keyWidth, origin.Y + keyHeight),
                Vector2.Zero, Vector2.One, Tint(false, key), 4, ImDrawFlags.RoundCornersBottom);
        }

        for (int key = 0; key < PreviewWhiteKeys - 1; key++)
        {
            if (!KeysUtils.HasBlack(PreviewFirstKey + key))
                continue;

            drawList.AddImage(Drawings.CSharp,
                new Vector2(origin.X + key * keyWidth + keyWidth * 3 / 4, origin.Y),
                new Vector2(origin.X + key * keyWidth + keyWidth * 5 / 4 + 1, origin.Y + keyHeight / 1.5f),
                Vector2.Zero, Vector2.One, Tint(true, key));
        }
    }

    private static void DrawLookSettings()
    {
        DrawNotePreview();

        // Side by side where two columns fit, so Theme and Interface scale stay on the first screen.
        bool isTwoColumn = IsTwoColumn(ImGui.GetContentRegionAvail().X, FontController.DSF);
        SideBySide(isTwoColumn, DrawLookNotes, DrawLookInterface);
        SideBySide(isTwoColumn, DrawLookColours, DrawLookEffects);

        ImGui.Dummy(new Vector2(0, U(32)));
    }

    private static void SideBySide(bool isTwoColumn, Action left, Action right)
    {
        if (!isTwoColumn)
        {
            left();
            right();
            return;
        }

        var start = ImGui.GetCursorPos();
        ImGui.BeginGroup();
        left();
        ImGui.EndGroup();
        float leftBottom = ImGui.GetCursorPosY();

        ImGui.SetCursorPos(new Vector2(start.X + U(480 + 48), start.Y));
        ImGui.BeginGroup();
        right();
        ImGui.EndGroup();

        ImGui.SetCursorPos(new Vector2(start.X, MathF.Max(leftBottom, ImGui.GetCursorPosY())));
    }

    private static void DrawLookNotes()
    {
        GroupHeader("notes");
        SettingsSlider("Note block roundness", ref NoteRoundness, 0, 15, $"{NoteRoundness} px");
    }

    private static void DrawLookInterface()
    {
        GroupHeader("interface");

        if (BeginSettingsCombo("Theme", Theme.ToString()))
        {
            foreach (var theme in Enum.GetValues(typeof(Themes)))
            {
                if (ImGui.Selectable(theme.ToString()))
                {
                    SetTheme((Themes)theme);
                }
            }
            ImGui.EndCombo();
        }

        ImGui.Dummy(new Vector2(0, U(8)));

        float uiScale = UiScale;
        if (SettingsSlider("Interface scale", ref uiScale, 1f, 2f, ScaleText(uiScale),
            "Enlarges every font and control. Needs a restart.")
            && MathF.Abs(uiScale - UiScale) > 0.001f)
        {
            SetUiScale(uiScale);
            NativeUi.MessageBox("A restart of the application is required to apply the new size.",
                "Info", MessageBoxIcon.Information);
        }
    }

    private static void DrawLookColours()
    {
        GroupHeader("colours");

        const ImGuiColorEditFlags SwatchFlags =
            ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.NoDragDrop | ImGuiColorEditFlags.NoLabel;

        ColourRow(ColourLabels[0], ref MainBgCol, SwatchFlags);
        ColourRow(ColourLabels[1], ref RightHandCol, SwatchFlags);
        ColourRow(ColourLabels[2], ref LeftHandCol, SwatchFlags);

        ImGui.Dummy(new Vector2(0, U(4)));

        if (BeginSettingsCombo("Hand colour pair", CurrentHandPresetName(LeftHandCol, RightHandCol)))
        {
            foreach (var (preset, presetIndex) in ThemeManager.HandColorPresets.Select((preset, i) => (preset, i)))
            {
                if (ImGui.Selectable(preset.Name))
                {
                    ThemeManager.ApplyHandColorPreset(presetIndex);
                }

                ImGui.SameLine();
                var drawList = ImGui.GetWindowDrawList();
                var swatch = ImGui.GetItemRectMin() + new Vector2(ImGui.GetItemRectSize().X - 46, 4);
                float size = ImGui.GetTextLineHeight() - 4;
                drawList.AddRectFilled(swatch, swatch + new Vector2(size),
                    ImGui.GetColorU32(ImGuiTheme.HtmlToVec4(preset.Left)), 3);
                drawList.AddRectFilled(swatch + new Vector2(size + 6, 0), swatch + new Vector2(size * 2 + 6, size),
                    ImGui.GetColorU32(ImGuiTheme.HtmlToVec4(preset.Right)), 3);
                ImGui.NewLine();
            }
            ImGui.EndCombo();
        }
        HelperText("Red against green is the pair most colour blindness affects.");
    }

    private static void DrawLookEffects()
    {
        GroupHeader("effects");

        SettingsCheckbox(EffectLabels[0], ref NeonFx, "A soft glow around each note.");
        SettingsCheckbox(EffectLabels[1], ref KeyPressColorMatch, "Pressed keys take the colour of their note.");
        SettingsCheckbox(EffectLabels[2], ref UseVelocityAsNoteOpacity, "Softer notes are fainter. MIDI playback only.");
        SettingsCheckbox(EffectLabels[3], ref AnimatedBackground);
        SettingsCheckbox(EffectLabels[4], ref FpsCounter);
    }

    private static void ColourRow(string label, ref Vector4 colour, ImGuiColorEditFlags flags)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, U(6));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
        ImGui.PushStyleColor(ImGuiCol.Border, Palette.Divider);
        ImGui.ColorEdit4($"##{label}", ref colour, flags);
        ImGui.PopStyleColor();
        ImGui.PopStyleVar(2);

        ImGui.SameLine(0, U(12));
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(label);
    }

    /// <summary>
    /// A page taller than the window ends in a "More below" strip, so the controls below the fold
    /// are seen to be there rather than taken for gone. Opaque, not a fade: a translucent gradient
    /// over the canvas reads as a grey band.
    /// </summary>
    private static void DrawScrollFade()
    {
        if (!ShouldShowScrollFade(ImGui.GetScrollY(), ImGui.GetScrollMaxY()))
            return;

        var drawList = ImGui.GetWindowDrawList();
        var min = ImGui.GetWindowPos();
        var max = min + ImGui.GetWindowSize();
        var top = new Vector2(min.X, max.Y - U(36));

        drawList.AddRectFilled(top, max, Palette.U32(Palette.Canvas));
        drawList.AddLine(top, new Vector2(max.X, top.Y), Palette.U32(Palette.Hairline));

        const string Cue = "More below";
        float textWidth;
        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            textWidth = ImGui.CalcTextSize(Cue).X;
            Cards.Text(new Vector2(top.X, top.Y + (U(36) - ImGui.GetTextLineHeight()) / 2), Cue, Palette.Secondary);
        }

        using AutoFont icon = new(FontController.Font16_Icon12);
        Cards.Text(new Vector2(top.X + textWidth + U(8), top.Y + (U(36) - ImGui.GetTextLineHeight()) / 2),
            FontAwesome6.ChevronDown, Palette.Secondary);
    }

    // ---- Copy and layout rules, kept pure so they can be tested ----

    /// <summary>The interface scale with a decimal point whatever the system locale writes.</summary>
    public static string ScaleText(float scale) =>
        scale.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "x";

    public static bool ShouldShowScrollFade(float scrollY, float scrollMaxY) => scrollMaxY - scrollY > 1;

    public const string VelocityZeroLabel = "Treat velocity 0 as key release";
    public const string KeyboardInputLabel = "Play with computer keyboard";
    public const string HoldNotesLabel = "Hold long notes";

    public static readonly string[] ColourLabels = ["Background colour", "Right hand colour", "Left hand colour"];

    public static readonly string[] EffectLabels =
        ["Note glow", "Coloured key presses", "Velocity as note opacity", "Animated background", "FPS counter"];

    public static string Blurb(int section) => _blurbs[section];

    /// <summary>
    /// What to tell a player who will hear nothing: no engine and no keyboard to play through, or the
    /// SoundFont engine with no font to play. Null when something will sound.
    /// </summary>
    public static string? SilenceNotice(SoundEngine engine, int soundFontCount, bool hasOutputDevice)
    {
        if (hasOutputDevice)
            return null;

        return engine switch
        {
            // Choosing the engine alone still plays nothing when no folder holds a font.
            Enums.SoundEngine.None when soundFontCount == 0 =>
                "Openthesia makes no sound right now. Choose SoundFonts above and add a folder with an .sf2 file, or send sound to your keyboard in Devices > Output device.",
            Enums.SoundEngine.None =>
                "Openthesia makes no sound right now. Choose SoundFonts above, or send sound to your keyboard in Devices > Output device.",
            Enums.SoundEngine.SoundFonts when soundFontCount == 0 =>
                "Openthesia makes no sound right now: no .sf2 file was found. Add a folder with one below, or send sound to your keyboard in Devices > Output device.",
            _ => null,
        };
    }

    public static string PieceCountText(int count) => count switch
    {
        0 => "No MIDI files",
        1 => "1 piece",
        _ => $"{count} pieces",
    };

    public static string SoundFontCountText(int count) => count switch
    {
        0 => "No .sf2 files",
        1 => "1 sound font",
        _ => $"{count} sound fonts",
    };

    /// <summary>
    /// A folder told apart by its own name, with its whole path second (home written as ~), so the
    /// path stays readable on the row rather than only in a tooltip.
    /// </summary>
    public static (string Name, string Location) FolderLines(string path, string homeFolder)
    {
        string trimmed = path.Length > 1 ? path.TrimEnd('/', '\\') : path;
        string name = Path.GetFileName(trimmed);
        string home = homeFolder.TrimEnd('/', '\\');

        string location = home.Length > 0 && trimmed.StartsWith(home + "/", StringComparison.Ordinal)
            ? "~" + trimmed[home.Length..]
            : trimmed;

        return (string.IsNullOrEmpty(name) ? trimmed : name, location);
    }

    /// <summary>Two groups side by side once two 480 point columns and their gap fit.</summary>
    public static bool IsTwoColumn(float available, float scale) => available >= (480 * 2 + 48) * scale;

    /// <summary>A finger badge never under 16 points, or its digit stops reading.</summary>
    public static float FingerBadgeDiameter(bool isBlack, float scale) => (isBlack ? 18 : 24) * scale;

    /// <summary>Cuts the middle out of text too wide to fit, so both its start and its end stay.</summary>
    public static string MiddleEllipsis(string text, float maxWidth, Func<string, float> measure)
    {
        if (measure(text) <= maxWidth)
            return text;

        for (int keep = text.Length - 3; keep > 1; keep--)
        {
            int head = keep / 2;
            string fitted = text[..head] + "..." + text[^(keep - head)..];
            if (measure(fitted) <= maxWidth)
                return fitted;
        }

        return "...";
    }

    public static string InputCheckText(int? lastNote) =>
        lastNote is { } note ? $"Hearing you: {KeysUtils.NameOf(note)}" : "Press any key to test";

    public static string OutputDeviceLabel(string? deviceName, bool isAppSounding) =>
        deviceName ?? (isAppSounding ? "None (the app's own sound)" : "None (silent: no sound engine)");

    public static string OutputHelper(bool hasOutputs, bool isAppSounding)
    {
        const string SetEngine = "Set a sound engine in Sound to hear the piece without a keyboard.";

        if (!hasOutputs)
        {
            const string NoOutput = "No MIDI output found. Plug in your keyboard to send it the piece.";
            return isAppSounding ? NoOutput : $"{NoOutput} {SetEngine}";
        }

        return isAppSounding ? "Pick your keyboard to hear the piece through its speakers." : SetEngine;
    }

    public static string VelocityZeroHelper(bool hasInputs)
    {
        const string Helper = "Turn on if notes stay lit after you let go.";
        return hasInputs ? Helper : $"{Helper} (needs a MIDI keyboard)";
    }

    public static string CurrentHandPresetName(Vector4 left, Vector4 right)
    {
        static bool Same(Vector4 a, Vector4 b) =>
            MathF.Abs(a.X - b.X) < 0.002f && MathF.Abs(a.Y - b.Y) < 0.002f && MathF.Abs(a.Z - b.Z) < 0.002f;

        foreach (var preset in ThemeManager.HandColorPresets)
        {
            if (Same(left, ImGuiTheme.HtmlToVec4(preset.Left)) && Same(right, ImGuiTheme.HtmlToVec4(preset.Right)))
                return preset.Name;
        }

        return "Custom";
    }

    /// <summary>A slider track long enough to aim with, short enough that its value sits beside it.</summary>
    public static float SliderTrackWidth(float available, float scale) => MathF.Min(available, 360 * scale);

    /// <summary>Combos and fields stop at 480 points: wider only moves the label away from the value.</summary>
    public static float ControlWidth(float available, float scale) => MathF.Min(available, 480 * scale);

    // ---- Settings widgets: the app's own frames instead of raw ImGui ones ----

    private static readonly Vector4 FieldFill = ImGuiTheme.HtmlToVec4("#1A1D22");
    private static readonly Vector4 FieldFillHover = ImGuiTheme.HtmlToVec4("#22262D");
    private static readonly Vector4 FieldBorder = ImGuiTheme.HtmlToVec4("#2A2E35");
    private static readonly Vector4 CheckboxBorder = ImGuiTheme.HtmlToVec4("#5A606A");
    private static readonly Vector4 CheckboxBorderHover = ImGuiTheme.HtmlToVec4("#7C838F");

    private static readonly string HomeFolder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static float U(float value) => ImGuiUtils.Scaled(value);

    /// <summary>A tracked small caps heading with one fixed gap above it, so every group sits alike.</summary>
    private static void GroupHeader(string text, bool isFirst = false)
    {
        if (!isFirst)
            ImGui.Dummy(new Vector2(0, U(20)));

        GroupLabel(ImGui.GetCursorScreenPos(), text);
        ImGui.Dummy(new Vector2(0, U(18)));
    }

    /// <summary>
    /// The settings group label: 15 px mono, tracked by hand (0.08em), in the label colour. Settings
    /// pages are long lists scanned by their groups, and the label had to read at a glance there
    /// before <see cref="Cards.Label"/> itself grew; it is drawn here so its spacing stays fixed.
    /// </summary>
    private static void GroupLabel(Vector2 position, string text)
    {
        using AutoFont mono = new(FontController.Mono(15));
        var drawList = ImGui.GetWindowDrawList();
        float tracking = ImGui.GetFontSize() * 0.08f;
        float x = position.X;

        foreach (char letter in text.ToUpperInvariant())
        {
            string glyph = letter.ToString();
            drawList.AddText(new Vector2(x, position.Y), Palette.U32(Palette.Label), glyph);
            x += ImGui.CalcTextSize(glyph).X + tracking;
        }
    }

    private static void HelperText(string text)
    {
        using AutoFont small = new(FontController.GetFontOfSize(15));
        ImGui.PushStyleColor(ImGuiCol.Text, Palette.Tertiary);
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + ControlWidth(ImGui.GetContentRegionAvail().X, FontController.DSF));
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.PopStyleColor();
    }

    private static void FieldLabel(string label)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, Palette.Text);
        ImGui.TextUnformatted(label);
        ImGui.PopStyleColor();
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() - U(6));
    }

    private static void PushFieldStyle()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, U(8));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, FieldFill);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, FieldFillHover);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, FieldFillHover);
        ImGui.PushStyleColor(ImGuiCol.Border, FieldBorder);
        ImGui.PushStyleColor(ImGuiCol.PopupBg, Palette.Panel);
    }

    private static void PopFieldStyle()
    {
        ImGui.PopStyleColor(5);
        ImGui.PopStyleVar(2);
    }

    /// <summary>
    /// A combo the way the other screens draw a field: label above, 480 points at most, a hairline
    /// frame and a chevron instead of ImGui's grey arrow block.
    /// </summary>
    private static bool BeginSettingsCombo(string label, string preview)
    {
        FieldLabel(label);

        float width = ControlWidth(ImGui.GetContentRegionAvail().X, FontController.DSF);
        var drawList = ImGui.GetWindowDrawList();
        var at = ImGui.GetCursorScreenPos();
        float height = ImGui.GetFrameHeight();

        ImGui.SetNextItemWidth(width);
        PushFieldStyle();
        bool isOpen = ImGui.BeginCombo($"##{label}", preview, ImGuiComboFlags.NoArrowButton);
        PopFieldStyle();

        using (AutoFont icon = new(FontController.Font16_Icon12))
        {
            var size = ImGui.CalcTextSize(FontAwesome6.ChevronDown);
            drawList.AddText(new Vector2(at.X + width - U(14) - size.X, at.Y + (height - size.Y) / 2),
                Palette.U32(Palette.Secondary), FontAwesome6.ChevronDown);
        }

        return isOpen;
    }

    /// <summary>
    /// A checkbox that reads when it is off: a bordered 20 point box, green with a dark tick when on,
    /// and the label and its helper line both part of the click target.
    /// </summary>
    private static bool SettingsCheckbox(string label, ref bool value, string? helper = null, bool isDisabled = false)
    {
        // A disabled box keeps full colour so its value stays readable; only the label dims.
        // ImGui's disabled alpha would take the tick down to about 1.5:1.
        uint Colour(Vector4 colour) => isDisabled ? ImGui.ColorConvertFloat4ToU32(colour) : Palette.U32(colour);

        var drawList = ImGui.GetWindowDrawList();
        var at = ImGui.GetCursorScreenPos();
        float box = U(20);
        float gap = U(12);
        float lineHeight = ImGui.GetTextLineHeight();

        float helperWidth = 0;
        float helperHeight = 0;
        if (helper != null)
        {
            using AutoFont small = new(FontController.GetFontOfSize(15));
            var size = ImGui.CalcTextSize(helper);
            helperWidth = size.X;
            helperHeight = size.Y + U(2);
        }

        var hit = new Vector2(box + gap + MathF.Max(ImGui.CalcTextSize(label).X, helperWidth), lineHeight + helperHeight);
        ImGui.BeginDisabled(isDisabled);
        bool clicked = ImGui.InvisibleButton($"##check {label}", hit);
        bool isHovered = ImGui.IsItemHovered();
        ImGui.EndDisabled();
        if (clicked)
            value = !value;

        var boxMin = at + new Vector2(0, (lineHeight - box) / 2);
        var boxMax = boxMin + new Vector2(box);
        float radius = U(5);

        if (value)
        {
            drawList.AddRectFilled(boxMin, boxMax, Colour(Palette.Clean), radius);
            var tick = new[]
            {
                boxMin + new Vector2(box * 0.24f, box * 0.52f),
                boxMin + new Vector2(box * 0.43f, box * 0.70f),
                boxMin + new Vector2(box * 0.77f, box * 0.32f),
            };
            drawList.AddPolyline(ref tick[0], tick.Length, Colour(Palette.OnClean), ImDrawFlags.None, U(2.2f));
        }
        else
        {
            drawList.AddRectFilled(boxMin, boxMax, Colour(Palette.Panel), radius);
            drawList.AddRect(boxMin, boxMax, Colour(isHovered ? CheckboxBorderHover : CheckboxBorder), radius, 0, U(1.5f));
        }

        drawList.AddText(new Vector2(at.X + box + gap, at.Y), Colour(isDisabled ? Palette.Tertiary : Palette.Text), label);

        if (helper != null)
        {
            using AutoFont small = new(FontController.GetFontOfSize(15));
            drawList.AddText(new Vector2(at.X + box + gap, at.Y + lineHeight + U(1)), Colour(Palette.Tertiary), helper);
        }

        return clicked;
    }

    /// <summary>
    /// A slider whose value is printed beside the track, not under the grab where it could not be
    /// read. The track stops at 360 points.
    /// </summary>
    private static bool SettingsSlider(string label, ref int value, int min, int max, string valueText, string? helper = null)
    {
        BeginSlider(label);
        bool changed = ImGui.SliderInt($"##{label}", ref value, min, max, string.Empty,
            ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput);
        EndSlider(valueText, helper);
        return changed;
    }

    private static bool SettingsSlider(string label, ref float value, float min, float max, string valueText, string? helper = null)
    {
        BeginSlider(label);
        bool changed = ImGui.SliderFloat($"##{label}", ref value, min, max, string.Empty,
            ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput);
        EndSlider(valueText, helper);
        return changed;
    }

    private static void BeginSlider(string label)
    {
        FieldLabel(label);
        ImGui.SetNextItemWidth(SliderTrackWidth(ImGui.GetContentRegionAvail().X - U(80), FontController.DSF));
        PushFieldStyle();
        ImGui.PushStyleVar(ImGuiStyleVar.GrabMinSize, U(12));
        ImGui.PushStyleVar(ImGuiStyleVar.GrabRounding, U(4));
        ImGui.PushStyleColor(ImGuiCol.SliderGrab, Palette.Secondary);
        ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, Palette.Text);
    }

    private static void EndSlider(string valueText, string? helper)
    {
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar(2);
        PopFieldStyle();

        ImGui.SameLine(0, U(14));
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(valueText);

        if (helper != null)
        {
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() - U(6));
            HelperText(helper);
        }
    }

    /// <summary>
    /// A folder as a row: its own name first, where it lives under it, how much it holds on the
    /// right, and a trash button big enough to aim at. The full path is in the tooltip.
    /// </summary>
    private static bool FolderRow(string id, string path, string name, string location, string count, Vector4 countColour, bool isRemovable)
    {
        var drawList = ImGui.GetWindowDrawList();
        var at = ImGui.GetCursorScreenPos();
        var size = new Vector2(MathF.Min(ImGui.GetContentRegionAvail().X, U(960)), U(56));
        float radius = U(10);

        drawList.AddRectFilled(at, at + size, Palette.U32(Palette.Panel), radius);
        drawList.AddRect(at, at + size, Palette.U32(Palette.Hairline), radius);

        float trash = U(32);
        var trashAt = new Vector2(at.X + size.X - U(12) - trash, at.Y + (size.Y - trash) / 2);

        using (AutoFont icon = new(FontController.Font16_Icon12))
        {
            float iconY = at.Y + (size.Y - ImGui.GetTextLineHeight()) / 2;
            Cards.Text(new Vector2(at.X + U(18), iconY), FontAwesome6.Folder, Palette.Tertiary);
        }

        float textLeft = at.X + U(50);
        float countRight = isRemovable ? trashAt.X - U(12) : at.X + size.X - U(18);

        float countWidth;
        using (AutoFont small = new(FontController.GetFontOfSize(15)))
        {
            countWidth = ImGui.CalcTextSize(count).X;
            Cards.TextRight(countRight, at.Y + (size.Y - ImGui.GetTextLineHeight()) / 2, count,
                countColour);
        }

        float textWidth = countRight - countWidth - U(16) - textLeft;

        using (AutoFont body = new(FontController.GetFontOfSize(17)))
        {
            Cards.Text(new Vector2(textLeft, at.Y + U(7)), MiddleEllipsis(name, textWidth, t => ImGui.CalcTextSize(t).X), Palette.Text);
        }

        using (AutoFont small = new(FontController.GetFontOfSize(15)))
        {
            Cards.Text(new Vector2(textLeft, at.Y + U(30)), MiddleEllipsis(location, textWidth, t => ImGui.CalcTextSize(t).X),
                Palette.Tertiary);
        }

        if (ImGui.IsMouseHoveringRect(at, new Vector2(countRight, at.Y + size.Y)) && ImGui.IsWindowHovered())
        {
            ImGui.SetTooltip(path);
        }

        bool removed = false;
        if (isRemovable)
        {
            ImGui.SetCursorScreenPos(trashAt);
            removed = ImGui.InvisibleButton($"##remove {id}", new Vector2(trash));
            bool isHovered = ImGui.IsItemHovered();
            ImGui.SetItemTooltip("Remove from the list (files stay on disk)");

            if (isHovered)
                drawList.AddRectFilled(trashAt, trashAt + new Vector2(trash), Palette.U32(Palette.Hairline), U(8));

            using AutoFont icon = new(FontController.Font16_Icon12);
            var iconSize = ImGui.CalcTextSize(FontAwesome6.TrashCan);
            Cards.Text(trashAt + (new Vector2(trash) - iconSize) / 2, FontAwesome6.TrashCan,
                isHovered ? Palette.RoughText : Palette.Tertiary);
        }

        ImGui.SetCursorScreenPos(new Vector2(at.X, at.Y + size.Y + U(8)));
        ImGui.Dummy(Vector2.Zero);
        return removed;
    }

    private static bool AddFolderButton(string id)
    {
        string label = $"+   Add a folder{id}";
        var at = ImGui.GetCursorScreenPos();
        float width;
        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            width = ImGui.CalcTextSize("+   Add a folder").X + U(36);
            return Cards.Button(label, at, new Vector2(width, U(40)), primary: false);
        }
    }

    /// <summary>An amber notice for a state that leaves the player without something they expect.</summary>
    private static void Notice(string text)
    {
        var drawList = ImGui.GetWindowDrawList();
        var at = ImGui.GetCursorScreenPos();
        float width = MathF.Min(ImGui.GetContentRegionAvail().X, U(640));
        var padding = new Vector2(U(16), U(12));
        float iconSpace = U(28);

        using AutoFont body = new(FontController.GetFontOfSize(15));
        float wrap = width - padding.X * 2 - iconSpace;
        var textSize = ImGui.CalcTextSize(text, false, wrap);
        var size = new Vector2(width, textSize.Y + padding.Y * 2);

        drawList.AddRectFilled(at, at + size, Palette.U32(new Vector4(Palette.Warning.X, Palette.Warning.Y, Palette.Warning.Z, 0.08f)), U(10));
        drawList.AddRect(at, at + size, Palette.U32(new Vector4(Palette.Warning.X, Palette.Warning.Y, Palette.Warning.Z, 0.35f)), U(10));

        using (AutoFont icon = new(FontController.Font16_Icon12))
        {
            Cards.Text(at + padding + new Vector2(0, U(2)), FontAwesome6.TriangleExclamation, Palette.Warning);
        }

        ImGui.SetCursorScreenPos(at + padding + new Vector2(iconSpace, 0));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrap);
        ImGui.PushStyleColor(ImGuiCol.Text, Palette.Text);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
        ImGui.PopTextWrapPos();

        ImGui.SetCursorScreenPos(new Vector2(at.X, at.Y + size.Y + U(4)));
        ImGui.Dummy(Vector2.Zero);
    }
}
