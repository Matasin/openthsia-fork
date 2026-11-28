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
        "The folders scanned for pieces, and how long a run has to be to count.",
        "What the app plays through, and how far behind the keys it is.",
        "How strict a run is, and what happens before it starts.",
        "Everything here changes the preview straight away.",
    ];

    private int _section;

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

            ImGui.EndChild();
        }

        ImGui.PopStyleVar(2);
        ImGui.PopFont();
    }

    private void DrawDeviceSettings()
    {
        // MIDI DEVICES
        ImGui.Text($"MIDI DEVICES {FontAwesome6.Keyboard}");
        ImGui.Spacing();

        if (InputDevice.GetDevicesCount() <= 0)
            ImGui.BeginDisabled();

        var inputName = IDevice != null ? IDevice.Name : "None";
        if (ImGui.BeginCombo($"Input device {FontAwesome6.CircleArrowRight}", inputName))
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

        ImGui.SameLine();
        ImGui.Checkbox("Velocity 0 is Note-Off", ref VelocityZeroIsNoteOff);

        if (InputDevice.GetDevicesCount() <= 0)
            ImGui.EndDisabled();

        ImGui.Dummy(new(10));

        if (OutputDevice.GetDevicesCount() <= 0)
            ImGui.BeginDisabled();

        var outputName = ODevice != null ? ODevice.Name : "None";
        if (ImGui.BeginCombo($"Output device {FontAwesome6.CircleArrowLeft}", outputName))
        {
            if (ImGui.Selectable("None"))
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

        if (OutputDevice.GetDevicesCount() <= 0)
            ImGui.EndDisabled();

        ImGuiTheme.PopButton();

        ImGui.Dummy(new(50));
    }

    private void DrawLibrarySettings()
    {
        // MIDI PATHS
        ImGui.Text($"MIDI PATHS {FontAwesome6.FolderOpen}");
        ImGui.Spacing();

        ImGui.BeginTable("Midi paths scan", 3, ImGuiTableFlags.PadOuterX | ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg);
        ImGui.TableSetupColumn("Path");
        ImGui.TableSetupColumn("N° of midi", ImGuiTableColumnFlags.WidthFixed, 100);
        ImGui.TableSetupColumn("##delete midi path", ImGuiTableColumnFlags.WidthFixed, 50);
        ImGui.TableHeadersRow();

        int index = 0;
        foreach (var path in MidiPaths.ToList())
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);

            ImGui.Text(path);

            // Counted the way the library counts, subfolders included, or the two disagree.
            int nMidis = SafeDirectory.GetFilesRecursive(path, "*.mid").Count;
            ImGui.TableSetColumnIndex(1);
            ImGui.Text(nMidis.ToString());
            ImGui.TableSetColumnIndex(2);
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = new Vector4(1, 0, 0.2f, 1);
            ImGui.PushFont(FontController.Font16_Icon12);
            ImGui.PushID(index.ToString());
            if (ImGui.SmallButton($"{FontAwesome6.CircleXmark}##remove_midi_path"))
            {
                MidiPaths.Remove(path);
            }
            ImGui.PopID();
            ImGui.PopFont();
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = new Vector4(1);
            index++;
        }

        ImGui.EndTable();

        ImGui.SetCursorPosX(ImGui.GetContentRegionAvail().X - ImGuiUtils.FixedSize(new Vector2(100)).X);
        if (ImGui.Button($"{FontAwesome6.FolderPlus}##addMidiPath", ImGuiUtils.FixedSize(new Vector2(100, 50))))
        {
            var dlg = new FolderPicker();
            dlg.InputPath = "C:\\";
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

    private void DrawSoundSettings()
    {
        // SOUND
        ImGui.Text($"SOUND {FontAwesome6.Music}");
        ImGui.Spacing();

        if (ImGui.BeginCombo("Sound Engine", CoreSettings.SoundEngine.ToString()))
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

        if (CoreSettings.SoundEngine != Enums.SoundEngine.None)
        {
            ImGui.Dummy(new(10));

            if (ImGui.BeginCombo("Audio driver", AudioDriverType.ToString()))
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

                if (ImGui.BeginCombo("ASIO driver", SelectedAsioDriverName))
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
                ImGui.Dummy(new(10));

                if (ImGui.SliderInt("SoundFont latency (WaveOut driver only)", ref WaveOutLatency, 15, 300, "%i", ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput))
                {
                    if (CoreSettings.SoundEngine == Enums.SoundEngine.SoundFonts)
                        MidiPlayer.SoundFontEngine?.ChangeLatency(WaveOutLatency);
#if OT_WINDOWS
                    else if (CoreSettings.SoundEngine == Enums.SoundEngine.Plugins)
                        VstPlayer.ChangeLatency(WaveOutLatency);
#endif
                }
                Drawings.Tooltip("Lower values reduce sound lag but can introduce audio artifacts, " +
                    "values under 100 are recommended for an optimal playback (default = 75)");
            }
        }

        ImGui.Dummy(new(10));

        // SOUNDFONTS
        ImGui.Text($"SOUND FONTS {FontAwesome6.FolderOpen}");
        ImGui.Spacing();

        ImGui.BeginTable("Sound fonts paths scan", 3, ImGuiTableFlags.PadOuterX | ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg);
        ImGui.TableSetupColumn("Path");
        ImGui.TableSetupColumn("N° of sound fonts", ImGuiTableColumnFlags.WidthFixed, 220);
        ImGui.TableSetupColumn("##delete sound font path", ImGuiTableColumnFlags.WidthFixed, 50);
        ImGui.TableHeadersRow();

        int index2 = 0;
        foreach (var path in SoundFontsPaths.ToList())
        {
            // disable built in path
            if (path == SoundFontsPaths[0])
                ImGui.BeginDisabled(true);

            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);

            ImGui.Text(path);

            int nSoundFont = 0;
            foreach (var soundFont in SafeDirectory.GetFiles(path))
            {
                if (Path.GetExtension(soundFont) == ".sf2")
                {
                    nSoundFont++;
                }
            }
            ImGui.TableSetColumnIndex(1);
            ImGui.Text(nSoundFont.ToString());
            ImGui.TableSetColumnIndex(2);
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = new Vector4(1, 0, 0.2f, 1);
            ImGui.PushFont(FontController.Font16_Icon12);
            ImGui.PushID(index2.ToString());
            if (ImGui.SmallButton($"{FontAwesome6.CircleXmark}##remove_soundfont_path"))
            {
                SoundFontsPaths.Remove(path);
            }
            ImGui.PopID();
            ImGui.PopFont();
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = new Vector4(1);
            index2++;

            if (path == SoundFontsPaths[0])
                ImGui.EndDisabled();
        }

        ImGui.EndTable();

        ImGui.SetCursorPosX(ImGui.GetContentRegionAvail().X - ImGuiUtils.FixedSize(new Vector2(100)).X);
        if (ImGui.Button($"{FontAwesome6.FolderPlus}##addSoundPath", ImGuiUtils.FixedSize(new Vector2(100, 50))))
        {
            var dlg = new FolderPicker();
            dlg.InputPath = "C:\\";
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
        ImGui.Text($"PLUGINS (VST) {FontAwesome6.Plug}");
        ImGui.Spacing();

        ImGui.Dummy(new(10));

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

        ImGui.Dummy(new(50));
    }

    private void DrawPracticeSettings()
    {
        // INPUT
        ImGui.Text($"INPUT {FontAwesome6.Keyboard}");
        ImGui.Spacing();

        ImGui.Checkbox("Show shortcut hints", ref ShowShortcutHints);
        Drawings.Tooltip("The line of keyboard shortcuts under the transport while a piece is open.");

        bool showFingerings = ScreenCanvasControls.ShowFingerings;
        if (ImGui.Checkbox("Show finger numbers", ref showFingerings))
        {
            ScreenCanvasControls.SetShowFingerings(showFingerings);
        }
        Drawings.Tooltip("Numbers generated or set in Arrange, shown inside the notes.");

        ImGui.Checkbox("Keyboard input", ref KeyboardInput);
        Drawings.Tooltip("When keyboard input is enabled, mouse input and shortcuts using letters are disabled");

        ImGui.Dummy(new(50));

#if OT_WINDOWS
        // VIDEO RECORDING
        ImGui.Text($"VIDEO RECORDING {FontAwesome6.Video}");
        ImGui.Spacing();

        ImGui.Dummy(new(10));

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
        ImGui.Dummy(new(50));

        // PLAYBACK
        ImGui.Text($"PLAYBACK {FontAwesome6.Hands}");
        ImGui.Spacing();

        ImGui.Checkbox("Auto hand separation", ref AutoHandSplit);
        Drawings.Tooltip("Guesses the left and right hand when a midi file is opened, using its two " +
            "voices when it has them and the note register otherwise.\n" +
            "Hands you edit yourself are saved per file and always take priority.");

        float uiScale = UiScale;
        if (ImGui.SliderFloat("Interface scale", ref uiScale, 1f, 2f, "%.2fx", ImGuiSliderFlags.AlwaysClamp)
            && MathF.Abs(uiScale - UiScale) > 0.001f)
        {
            SetUiScale(uiScale);
            NativeUi.MessageBox("A restart of the application is required to apply the new size.",
                "Info", MessageBoxIcon.Information);
        }
        Drawings.Tooltip("Enlarges every font and control. Openthesia draws at one point per pixel, " +
            "so on a Retina display the interface can come out small.");

        ImGui.SliderInt("Hold notes", ref HoldStrictness, 0, 100, "%d%%", ImGuiSliderFlags.AlwaysClamp);
        Drawings.Tooltip("How much of a note's written length has to be held before practice mode " +
            "moves on. 0% lets a tap through, 100% holds you to the whole note.");

        if (ImGui.Checkbox("Mute Openthesia", ref MutedOutput))
        {
            MidiPlayer.SoundFontEngine?.ApplyOutputMute();
        }
        Drawings.Tooltip("Silences the app so you hear only your own instrument.");

        ImGui.Dummy(new(50));

        /* Metronome, count-in and the daily goal were only reachable from the panel over a piece, so
           there was no way to set them up before opening one. */
        ImGui.Text($"EVERY RUN {FontAwesome6.Stopwatch}");
        ImGui.Spacing();

        ImGui.Checkbox("Metronome", ref CoreSettings.Metronome);
        Drawings.Tooltip("Clicks on the beat. A piece that waits for you keeps no tempo of its own.");

        ImGui.Checkbox("Count a bar in", ref CoreSettings.CountIn);
        Drawings.Tooltip("Counts a bar before a run or a repeat starts, so the first note is not late.");

        int goal = DailyPracticeMinutes;
        if (ImGui.SliderInt("Daily goal", ref goal, 5, 180, "%d min", ImGuiSliderFlags.AlwaysClamp))
        {
            SetDailyPracticeMinutes(goal);
        }
        Drawings.Tooltip("The figure the home screen measures today's practice against.");

        ImGui.Dummy(new(50));
    }

    /// <summary>
    /// Note colour, roundness, glow and opacity only mean something once you see a note. This is the
    /// same drawing the canvas does, so what is shown here is what the piece will look like.
    /// </summary>
    private void DrawNotePreview()
    {
        var drawList = ImGui.GetWindowDrawList();
        var origin = ImGui.GetCursorScreenPos();

        float gap = ImGuiUtils.Scaled(14);
        float keyWidth = ImGuiUtils.Scaled(36);
        float blockHeight = ImGuiUtils.Scaled(84);
        float keyHeight = ImGuiUtils.Scaled(66);
        float labelHeight = ImGui.GetTextLineHeight();
        float tileHeight = gap * 2 + blockHeight + labelHeight + keyHeight;

        Cards.Inset(origin, new Vector2(ImGui.GetContentRegionAvail().X, tileHeight));

        const int WhiteKeys = 8;
        const int LeftKey = 0;
        const int RightKey = 4;

        var keys = new Vector2(origin.X + gap, origin.Y + gap + blockHeight + labelHeight);
        DrawPreviewKeys(drawList, keys, WhiteKeys, keyWidth, keyHeight, LeftKey);

        var hands = new[] { (ThemeManager.LeftHandCol, LeftKey, "left"), (ThemeManager.RightHandCol, RightKey, "right") };
        foreach (var (color, key, label) in hands)
        {
            var min = new Vector2(keys.X + key * keyWidth + ImGuiUtils.Scaled(2), origin.Y + gap);
            var max = min + new Vector2(keyWidth - ImGuiUtils.Scaled(4), blockHeight);

            if (NeonFx)
            {
                for (int ring = 0; ring < 3; ring++)
                {
                    var glow = new Vector4(color.X, color.Y, color.Z, 0.2f + (3 - ring) * 0.2f) * 0.5f * 0.7f;
                    drawList.AddRect(min - new Vector2(1), max + new Vector2(1), ImGui.GetColorU32(glow),
                        NoteRoundness, 0, ring * 2);
                }
            }

            var fill = color;
            if (UseVelocityAsNoteOpacity)
            {
                fill.W = key == LeftKey ? 0.45f : 1f;
            }

            drawList.AddRectFilled(min, max, ImGui.GetColorU32(fill), NoteRoundness);

            if (ScreenCanvasControls.ShowTextNotes)
            {
                var text = ScreenCanvasControls.TextType == TextTypes.Velocity ? (key == LeftKey ? "58" : "104")
                    : ScreenCanvasControls.TextType == TextTypes.Octave ? (key == LeftKey ? "3" : "5")
                    : (key == LeftKey ? "C" : "G#");
                var at = (min + max) / 2 - ImGui.CalcTextSize(text) / 2;
                drawList.AddText(at + new Vector2(1), ImGui.GetColorU32(new Vector4(0, 0, 0, 1)), text);
                drawList.AddText(at, ImGui.GetColorU32(Vector4.One), text);
            }

            // under the block, not beside it: beside puts the left label behind the right block
            drawList.AddText(new Vector2(min.X + (max.X - min.X) / 2 - ImGui.CalcTextSize(label).X / 2, max.Y),
                ImGui.GetColorU32(ImGuiCol.TextDisabled), label);
        }

        ImGui.Dummy(new Vector2(0, tileHeight));
    }

    /// <summary>
    /// The same keys the canvas draws, one held down, so coloured keypresses can be judged here
    /// rather than by loading a piece to find out.
    /// </summary>
    private static void DrawPreviewKeys(
        ImDrawListPtr drawList, Vector2 origin, int whiteKeys, float keyWidth, float keyHeight, int pressedKey)
    {
        for (int key = 0; key < whiteKeys; key++)
        {
            uint tint = key != pressedKey
                ? ImGui.GetColorU32(Vector4.One)
                : KeyPressColorMatch
                    ? ImGui.GetColorU32(ThemeManager.LeftHandCol)
                    : ImGui.GetColorU32(ImGuiTheme.HtmlToVec4("#888888"));

            drawList.AddImageRounded(Drawings.C,
                new Vector2(origin.X + key * keyWidth, origin.Y),
                new Vector2(origin.X + key * keyWidth + keyWidth, origin.Y + keyHeight),
                Vector2.Zero, Vector2.One, tint, 4, ImDrawFlags.RoundCornersBottom);
        }

        for (int key = 0; key < whiteKeys; key++)
        {
            if (!KeysUtils.HasBlack(key))
                continue;

            drawList.AddImage(Drawings.CSharp,
                new Vector2(origin.X + key * keyWidth + keyWidth * 3 / 4, origin.Y),
                new Vector2(origin.X + key * keyWidth + keyWidth * 5 / 4 + 1, origin.Y + keyHeight / 1.5f),
                Vector2.Zero, Vector2.One, ImGui.GetColorU32(Vector4.One));
        }
    }

    private void DrawLookSettings()
    {
        DrawNotePreview();
        ImGui.Dummy(new(10));

        // LOOK AND FEEL
        ImGui.Text($"LOOK AND FEEL {FontAwesome6.Paintbrush}");
        ImGui.Spacing();

        ImGui.SliderInt("Note block roundness", ref NoteRoundness, 0, 15);

        ImGui.Dummy(new(10));

        ImGui.ColorEdit4("Background color", ref MainBgCol, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.NoDragDrop);
        ImGui.SameLine();
        ImGui.ColorEdit4("Right Hand color", ref RightHandCol, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.NoDragDrop);
        ImGui.SameLine();
        ImGui.ColorEdit4("Left Hand color", ref LeftHandCol, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoAlpha | ImGuiColorEditFlags.NoDragDrop);
        ImGui.SameLine();
        ImGui.Checkbox("Notes glow FX", ref NeonFx);
        Drawings.Tooltip("Adds a subtle glowing effect around each note");

        ImGui.Dummy(new(10));

        ImGui.Checkbox("Colored keypresses", ref KeyPressColorMatch);
        Drawings.Tooltip("Pressed keys color matches notes color");
        ImGui.SameLine();
        ImGui.Checkbox("Velocity as note opacity", ref UseVelocityAsNoteOpacity);
        Drawings.Tooltip("If enabled, note blocks opacity will correspond to their velocity (Midi playback only)");
        ImGui.SameLine();
        ImGui.Checkbox("Animated background", ref AnimatedBackground);
        ImGui.SameLine();
        ImGui.Checkbox("Fps counter", ref FpsCounter);

        ImGui.Dummy(new(10));

        if (ImGui.BeginCombo($"Hand colors {FontAwesome6.Hands}", "Choose a pair"))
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
        Drawings.Tooltip("Red against green is the pairing most colour blindness affects. " +
            "The colours stay editable next to the note settings above.");

        ImGui.Dummy(new(10));

        ImGuiTheme.PushButton(ImGuiTheme.HtmlToVec4("#0284C7"), ImGuiTheme.HtmlToVec4("#0284C7"), ImGuiTheme.HtmlToVec4("#0284C7"));
        if (ImGui.BeginCombo($"Theme {FontAwesome6.PaintRoller}", Theme.ToString()))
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
        ImGuiTheme.PopButton();
    }
}
