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
    public SettingsWindow()
    {
        _id = Enums.Windows.Settings.ToString();
        _active = false;
    }

    protected override void OnImGui()
    {
        ImGui.BeginChild("Settings", ImGui.GetContentRegionAvail(), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoScrollbar);
        ImGui.PushFont(FontController.GetFontOfSize(22));

        if (AnimatedBackground)
        {
            Drawings.RenderMatrixBackground();
        }

        ImGui.PushFont(FontController.Font16_Icon16);
        ImGui.SetCursorScreenPos(new(22, 50));
        if (ImGui.Button(FontAwesome6.ArrowLeftLong, ImGuiUtils.FixedSize(new Vector2(100, 50)))
            || ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            WindowsManager.SetWindow(Enums.Windows.Home);
        }
        ImGui.PopFont();

        ImGui.PushFont(FontController.Title);
        var textPos = new Vector2(ImGui.GetIO().DisplaySize.X / 2 - ImGui.CalcTextSize("SETTINGS").X / 2, ImGui.GetIO().DisplaySize.Y / 20);
        ImGui.SetCursorPos(textPos);
        ImGui.Text("SETTINGS");
        ImGui.PopFont();

        ImGuiTheme.Style.FramePadding = ImGuiUtils.FixedSize(new Vector2(15));
        ImGuiTheme.PushButton(ImGuiTheme.HtmlToVec4("#0284C7"), ImGuiTheme.HtmlToVec4("#0284C7"), ImGuiTheme.HtmlToVec4("#0284C7"));
        ImGuiTheme.Style.WindowPadding = new(10);

        ImGui.SetNextWindowPos(ImGui.GetIO().DisplaySize / 2 - new Vector2(ImGui.GetIO().DisplaySize.X / 1.5f, ImGui.GetIO().DisplaySize.Y / 1.4f) / 2);
        ImGui.BeginChild("Settings controls", new(ImGui.GetIO().DisplaySize.X / 1.5f, ImGui.GetIO().DisplaySize.Y / 1.2f), ImGuiChildFlags.AlwaysUseWindowPadding);


        /* One list of nine sections meant scrolling past everything to reach anything. Tabs put the
           four or five controls that belong together on one screen. */
        if (ImGui.BeginTabBar("Settings tabs"))
        {
            if (ImGui.BeginTabItem("Devices"))
            {
                DrawDeviceSettings();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Library"))
            {
                DrawLibrarySettings();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Sound"))
            {
                DrawSoundSettings();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Practice"))
            {
                DrawPracticeSettings();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem("Look"))
            {
                DrawLookSettings();
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }

        ImGui.EndChild();
        ImGui.EndChild();

        ImGui.PopFont();
        ImGuiTheme.PushTheme();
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

            int nMidis = 0;
            foreach (var midiFile in SafeDirectory.GetFiles(path))
            {
                if (Path.GetExtension(midiFile) == ".mid")
                {
                    nMidis++;
                }
            }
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
    }

    /// <summary>
    /// Note colour, roundness, glow and opacity only mean something once you see a note. This is the
    /// same drawing the canvas does, so what is shown here is what the piece will look like.
    /// </summary>
    private void DrawNotePreview()
    {
        var drawList = ImGui.GetWindowDrawList();
        var origin = ImGui.GetCursorScreenPos();
        var blockSize = ImGuiUtils.FixedSize(new Vector2(46, 96));
        float labelHeight = ImGui.GetTextLineHeight();
        float gap = ImGuiUtils.FixedSize(new Vector2(14)).X;

        drawList.AddRectFilled(origin,
            origin + new Vector2(ImGui.GetContentRegionAvail().X, blockSize.Y + labelHeight + gap * 2.5f),
            ImGui.GetColorU32(ThemeManager.MainBgCol), 8);

        var hands = new[] { (ThemeManager.LeftHandCol, "left"), (ThemeManager.RightHandCol, "right") };
        for (int i = 0; i < hands.Length; i++)
        {
            var (color, label) = hands[i];
            var min = origin + new Vector2(gap + i * (blockSize.X + gap), gap);
            var max = min + blockSize;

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
                fill.W = i == 0 ? 0.45f : 1f;
            }

            drawList.AddRectFilled(min, max, ImGui.GetColorU32(fill), NoteRoundness);

            if (ScreenCanvasControls.ShowTextNotes)
            {
                var text = ScreenCanvasControls.TextType == TextTypes.Velocity ? (i == 0 ? "58" : "104")
                    : ScreenCanvasControls.TextType == TextTypes.Octave ? (i == 0 ? "3" : "5")
                    : (i == 0 ? "C" : "G#");
                var textSize = ImGui.CalcTextSize(text);
                var at = (min + max) / 2 - textSize / 2;
                drawList.AddText(at + new Vector2(1), ImGui.GetColorU32(new Vector4(0, 0, 0, 1)), text);
                drawList.AddText(at, ImGui.GetColorU32(Vector4.One), text);
            }

            // under the block, not beside it: beside puts the left label behind the right block
            drawList.AddText(new Vector2(min.X + blockSize.X / 2 - ImGui.CalcTextSize(label).X / 2, max.Y + gap / 3),
                ImGui.GetColorU32(ImGuiCol.TextDisabled), label);
        }

        ImGui.Dummy(new Vector2(0, blockSize.Y + labelHeight + gap * 2.5f));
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
