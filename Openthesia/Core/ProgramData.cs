using Melanchall.DryWetMidi.Multimedia;
using Newtonsoft.Json;
#if OT_WINDOWS
using Openthesia.Core.Plugins;
#endif
using Openthesia.Core.SoundFonts;
using Openthesia.Settings;
using Openthesia.Core.Platform;

namespace Openthesia.Core;

public static class ProgramData
{
    public const string ProgramVersion = "1.5.3";
    public static IntPtr LogoImage;
    public static string SettingsPath = Path.Combine(UserFolders.ApplicationData, "Openthesia", "Settings.json");
    public static string HandsDataPath = Path.Combine(UserFolders.ApplicationData, "Openthesia", "HandsData");

    public static void Initialize()
    {
        Directory.CreateDirectory(Path.Combine(UserFolders.ApplicationData, "Openthesia"));
        Directory.CreateDirectory(HandsDataPath);
        LoadSettings();
        ScoreBook.Load();
        ImGuiTheme.PushTheme();

        // Always create the SoundFonts directory if it doesn't exist (this is mainly for when building from source)
        // In a built version it will need admin privileges to create the folder if installed in certain directories (e.g Program Files (x86))
        try
        {
            Directory.CreateDirectory(Path.Combine(UserFolders.AppDirectory, "SoundFonts"));
        }
        catch (Exception ex)
        {
            NativeUi.MessageBox($"Failed to create SoundFonts directory:\n{ex.Message}\n\nTry to run the program as administrator", "Error", MessageBoxIcon.Information);
        }

        if (CoreSettings.SoundEngine == Enums.SoundEngine.SoundFonts)
        {
            SoundFontPlayer.Initialize();
        }
#if OT_WINDOWS
        else if (CoreSettings.SoundEngine == Enums.SoundEngine.Plugins)
        {
            VstPlayer.Initialize();
            if (!string.IsNullOrEmpty(PluginsPathManager.InstrumentPath))
            {
                var instrument = new VstPlugin(PluginsPathManager.InstrumentPath);
                if (!CoreSettings.OpenPluginAtStart)
                {
                    instrument.PluginWindow.Close();
                }
                VstPlayer.PluginsChain?.AddPlugin(instrument);
            }

            foreach (var effect in PluginsPathManager.EffectsPath)
            {
                if (!string.IsNullOrEmpty(effect))
                {
                    var fx = new VstPlugin(effect);
                    if (!CoreSettings.OpenPluginAtStart)
                    {
                        fx.PluginWindow.Close();
                    }
                    VstPlayer.PluginsChain?.AddPlugin(fx);
                }
            }
        }
#endif
    }

    /// <summary>
    /// The interface scale has to be known before the font atlas is baked, and that happens before
    /// the rest of the settings are read.
    /// </summary>
    public static void LoadUiScale()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return;
            }

            var stored = JsonConvert.DeserializeObject<SettingsData>(File.ReadAllText(SettingsPath));
            if (stored != null)
            {
                CoreSettings.SetUiScale(stored.UiScale);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // falls back to 100%, and LoadSettings will report anything really wrong
        }
    }

    public static void LoadSettings()
    {
        JsonSerializerSettings settings = new()
        {
            TypeNameHandling = TypeNameHandling.Auto,
            Formatting = Formatting.Indented,
            PreserveReferencesHandling = PreserveReferencesHandling.Objects,
            ObjectCreationHandling = ObjectCreationHandling.Replace
        };

        if (File.Exists(SettingsPath))
        {
            string json = File.ReadAllText(SettingsPath);

            try
            {
                var storedSettings = JsonConvert.DeserializeObject<SettingsData>(json, settings);
                if (storedSettings == null)
                {
                    return;
                }

                if (!string.IsNullOrEmpty(storedSettings.InputDevice))
                {
                    DevicesManager.SetInputDevice(storedSettings.InputDevice);
                }

                if (!string.IsNullOrEmpty(storedSettings.OutputDevice))
                {
                    DevicesManager.SetOutputDevice(storedSettings.OutputDevice);
                }

                MidiPathsManager.LoadValidPaths(storedSettings.MidiPaths);
                RecentFilesManager.LoadStoredFiles(storedSettings.RecentMidiFiles);
                SoundFontsPathsManager.LoadValidPaths(storedSettings.SoundFontsPaths);
                PluginsPathManager.LoadValidInstrumentPath(storedSettings.InstrumentPath);
                PluginsPathManager.LoadValidEffectsPath(storedSettings.EffectsPath);
                CoreSettings.SetKeyboardInput(storedSettings.KeyboardInput);
                CoreSettings.SetVelocityZeroIsNoteOff(storedSettings.VelocityZeroIsNoteOff);
                CoreSettings.SetAnimatedBackground(storedSettings.AnimatedBackground);
                CoreSettings.SetNeonFx(storedSettings.NeonFx);
                CoreSettings.SetKeyPressColorMatch(storedSettings.KeyPressColorMatch);
                CoreSettings.SetUseVelocityAsNoteOpacity(storedSettings.UseVelocityAsNoteOpacity);
                CoreSettings.SetFpsCounter(storedSettings.FpsCounter);
                CoreSettings.SetAutoHandSplit(storedSettings.AutoHandSplit);
                CoreSettings.SetHoldStrictness(storedSettings.HoldStrictness);
                CoreSettings.SetUiScale(storedSettings.UiScale);
                CoreSettings.SetShowShortcutHints(storedSettings.ShowShortcutHints);
                CoreSettings.SetMutedOutput(storedSettings.MutedOutput);
                CoreSettings.SetMetronome(storedSettings.Metronome);
                CoreSettings.SetCountIn(storedSettings.CountIn);
                CoreSettings.SetDailyPracticeMinutes(storedSettings.DailyPracticeMinutes);
                CoreSettings.SetNoteRoundness(storedSettings.NoteRoundness);
                ThemeManager.SetTheme(storedSettings.Theme);
                ThemeManager.MainBgCol = storedSettings.MainBg;
                ThemeManager.RightHandCol = storedSettings.R_HandColor;
                ThemeManager.LeftHandCol = storedSettings.L_HandColor;
                ScreenCanvasControls.SetUpDirection(storedSettings.UpDirection);
                ScreenCanvasControls.SetTextNotes(storedSettings.ShowTextNotes);
                ScreenCanvasControls.SetShowFingerings(storedSettings.ShowFingerings);
                ScreenCanvasControls.SetTextType(storedSettings.TextType);
                CoreSettings.SetSoundEngine(storedSettings.SoundEngine);
                CoreSettings.SetSoundFontLatency(storedSettings.WaveOutLatency < 15 ? CoreSettings.WaveOutLatency : storedSettings.WaveOutLatency);
                AudioDriverManager.SetAudioDriverType(storedSettings.AudioDriverType);
                AudioDriverManager.SetAsioDriverDevice(storedSettings.SelectedAsioDriverName ?? string.Empty);
                CoreSettings.SetVideoRecDestFolder(string.IsNullOrEmpty(storedSettings.VideoRecDestFolder)
                    ? UserFolders.Videos
                    : storedSettings.VideoRecDestFolder);
                CoreSettings.SetVideoRecOpenDestFolder(storedSettings.VideoRecOpenDestFolder);
                CoreSettings.SetVideoRecStartsPlayback(storedSettings.VideoRecStartsPlayback);
                CoreSettings.SetVideoRecAutoPlay(storedSettings.VideoRecAutoPlay);
                CoreSettings.SetVideoRecFramerate(storedSettings.VideoRecFramerate == 0 ? 60 : storedSettings.VideoRecFramerate);
                CoreSettings.SetOpenPluginAtStartup(storedSettings.OpenPluginAtStart);
            }
            catch (Exception ex)
            {
                NativeUi.MessageBox($"{ex.Message}", "Error loading program settings", MessageBoxIcon.Error);
            }
        }
    }

    public static void SaveSettings()
    {
        JsonSerializerSettings settings = new()
        {
            TypeNameHandling = TypeNameHandling.Auto,
            Formatting = Formatting.Indented,
            PreserveReferencesHandling = PreserveReferencesHandling.Objects,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
        };

#if OT_WINDOWS
        // Update effect plugins order for next run
        if (CoreSettings.SoundEngine == Enums.SoundEngine.Plugins && VstPlayer.PluginsChain != null)
        {
            PluginsPathManager.EffectsPath.Clear();
            foreach (var effect in VstPlayer.PluginsChain.FxPlugins)
            {
                if (effect is VstPlugin vst)
                {
                    var path = vst.PluginContext.Find<string>("PluginPath");
                    if (!string.IsNullOrEmpty(path))
                    {
                        PluginsPathManager.EffectsPath.Add(path);
                    }
                }
            }
        }
#endif

        var data = new SettingsData()
        {
            InputDevice = DevicesManager.IDevice?.Name,
            OutputDevice = DevicesManager.ODevice?.Name,
            MidiPaths = MidiPathsManager.MidiPaths,
            SoundFontsPaths = SoundFontsPathsManager.SoundFontsPaths,
            InstrumentPath = PluginsPathManager.InstrumentPath,
            EffectsPath = PluginsPathManager.EffectsPath,
            KeyboardInput = CoreSettings.KeyboardInput,
            VelocityZeroIsNoteOff = CoreSettings.VelocityZeroIsNoteOff,
            AnimatedBackground = CoreSettings.AnimatedBackground,
            NeonFx = CoreSettings.NeonFx,
            KeyPressColorMatch = CoreSettings.KeyPressColorMatch,
            UseVelocityAsNoteOpacity = CoreSettings.UseVelocityAsNoteOpacity,
            NoteRoundness = CoreSettings.NoteRoundness,
            FpsCounter = CoreSettings.FpsCounter,
            AutoHandSplit = CoreSettings.AutoHandSplit,
            HoldStrictness = CoreSettings.HoldStrictness,
            UiScale = CoreSettings.UiScale,
            ShowShortcutHints = CoreSettings.ShowShortcutHints,
            MutedOutput = CoreSettings.MutedOutput,
            Metronome = CoreSettings.Metronome,
            CountIn = CoreSettings.CountIn,
            DailyPracticeMinutes = CoreSettings.DailyPracticeMinutes,
            RecentMidiFiles = RecentFilesManager.RecentFiles.ToList(),
            Theme = ThemeManager.Theme,
            MainBg = ThemeManager.MainBgCol,
            R_HandColor = ThemeManager.RightHandCol,
            L_HandColor = ThemeManager.LeftHandCol,
            UpDirection = ScreenCanvasControls.UpDirection,
            ShowTextNotes = ScreenCanvasControls.ShowTextNotes,
            ShowFingerings = ScreenCanvasControls.ShowFingerings,
            TextType = ScreenCanvasControls.TextType,
            SoundEngine = CoreSettings.SoundEngine,
            WaveOutLatency = CoreSettings.WaveOutLatency,
            AudioDriverType = AudioDriverManager.AudioDriverType,
            SelectedAsioDriverName = AudioDriverManager.SelectedAsioDriverName,
            VideoRecDestFolder = CoreSettings.VideoRecDestFolder,
            VideoRecOpenDestFolder = CoreSettings.VideoRecOpenDestFolder,
            VideoRecStartsPlayback = CoreSettings.VideoRecStartsPlayback,
            VideoRecAutoPlay = CoreSettings.VideoRecAutoPlay,
            VideoRecFramerate = CoreSettings.VideoRecFramerate,
            OpenPluginAtStart = CoreSettings.OpenPluginAtStart,
        };

        string json = JsonConvert.SerializeObject(data, settings);

        try
        {
            File.WriteAllText(SettingsPath, json);
        }
        catch (Exception ex)
        {
            NativeUi.MessageBox($"{ex.Message}", "Error saving program settings", MessageBoxIcon.Error);
        }
    }
}
