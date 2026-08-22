using Openthesia.Enums;
using Openthesia.Core.Platform;

namespace Openthesia.Settings;

public static class CoreSettings
{
    private static bool _keyboardInput;
    public static ref bool KeyboardInput => ref _keyboardInput;

    private static bool _velocityZeroIsNoteOff = true;
    public static ref bool VelocityZeroIsNoteOff => ref _velocityZeroIsNoteOff;

    private static bool _animatedBackground = true;
    public static ref bool AnimatedBackground => ref _animatedBackground;

    /// <summary>Off: the glow is three stacked rectangles faking a blur, and the blocks read better flat.</summary>
    private static bool _neonFx;
    public static ref bool NeonFx => ref _neonFx;

    private static bool _keypressColorMatch;
    public static ref bool KeyPressColorMatch => ref _keypressColorMatch;

    private static bool _useVelocityAsNoteOpacity;
    public static ref bool UseVelocityAsNoteOpacity => ref _useVelocityAsNoteOpacity;

    private static bool _fpsCounter;
    public static ref bool FpsCounter => ref _fpsCounter;

    /// <summary>
    /// How much of a note's written length has to be held before practice mode moves on, in percent.
    /// Zero means a tap is enough; a hundred means the key is held for the whole note.
    /// </summary>
    /// <summary>
    /// Multiplies every font size and fixed dimension. Veldrid sizes the swapchain in points on
    /// macOS, so on a Retina display the interface comes out physically small at 100%.
    /// </summary>
    private static bool _showShortcutHints;
    public static ref bool ShowShortcutHints => ref _showShortcutHints;

    private static float _uiScale = 1f;
    public static ref float UiScale => ref _uiScale;

    private static int _holdStrictness = 50;
    public static ref int HoldStrictness => ref _holdStrictness;

    private static bool _autoHandSplit = true;
    public static ref bool AutoHandSplit => ref _autoHandSplit;

    /// <summary>A click on the beat while practising, since a piece that waits has no pulse of its own.</summary>
    private static bool _metronome;
    public static ref bool Metronome => ref _metronome;

    /// <summary>
    /// A bar counted in before a run or a repeat starts. Off: practice waits at the first note
    /// anyway, so counting in only delays a player who is already ready.
    /// </summary>
    private static bool _countIn;
    public static ref bool CountIn => ref _countIn;

    private static bool _mutedOutput;
    public static ref bool MutedOutput => ref _mutedOutput;

    /// <summary>Minutes of practice a day the home screen measures today against.</summary>
    private static int _dailyPracticeMinutes = 20;
    public static ref int DailyPracticeMinutes => ref _dailyPracticeMinutes;

    private static int _noteRoundness = 7;
    public static ref int NoteRoundness => ref _noteRoundness;

    private static int _waveOutLatency = 75;
    public static ref int WaveOutLatency => ref _waveOutLatency;

    private static SoundEngine _soundEngine = SoundEngine.None;
    public static ref SoundEngine SoundEngine => ref _soundEngine;

    private static bool _openPluginAtStart;
    public static ref bool OpenPluginAtStart => ref _openPluginAtStart;

    private static int _sampleRate = 44100;
    public static int SampleRate => _sampleRate;

    #region Video Recording

    private static string _videoRecDestFolder = UserFolders.Videos;
    public static ref string VideoRecDestFolder => ref _videoRecDestFolder;

    private static bool _videoRecStartsPlayback = true;
    public static ref bool VideoRecStartsPlayback => ref _videoRecStartsPlayback;

    private static bool _videoRecOpenDestFolder = true;
    public static ref bool VideoRecOpenDestFolder => ref _videoRecOpenDestFolder;

    private static bool _videoRecAutoPlay;
    public static ref bool VideoRecAutoPlay => ref _videoRecAutoPlay;

    private static int _videoRecFramerate = 60;
    public static ref int VideoRecFramerate => ref _videoRecFramerate;

    #endregion

    public static void SetKeyboardInput(bool onoff)
    {
        _keyboardInput = onoff;
    }

    public static void SetVelocityZeroIsNoteOff(bool onoff)
    {
        _velocityZeroIsNoteOff = onoff;
    }

    public static void SetAnimatedBackground(bool onoff)
    {
        _animatedBackground = onoff;
    }

    public static void SetNeonFx(bool onoff)
    {
        _neonFx = onoff;
    }

    public static void SetKeyPressColorMatch(bool onoff)
    {
        _keypressColorMatch = onoff;
    }

    public static void SetUseVelocityAsNoteOpacity(bool onoff)
    {
        _useVelocityAsNoteOpacity = onoff;
    }

    public static void SetFpsCounter(bool onoff)
    {
        _fpsCounter = onoff;
    }

    public static void SetShowShortcutHints(bool onoff)
    {
        _showShortcutHints = onoff;
    }

    public static void SetUiScale(float scale)
    {
        _uiScale = Math.Clamp(scale, 1f, 2f);
    }

    public static void SetHoldStrictness(int percent)
    {
        _holdStrictness = Math.Clamp(percent, 0, 100);
    }

    public static void SetAutoHandSplit(bool onoff)
    {
        _autoHandSplit = onoff;
    }

    public static void SetMutedOutput(bool onoff)
    {
        _mutedOutput = onoff;
    }

    public static void SetMetronome(bool onoff)
    {
        _metronome = onoff;
    }

    public static void SetCountIn(bool onoff)
    {
        _countIn = onoff;
    }

    public static void SetDailyPracticeMinutes(int minutes)
    {
        _dailyPracticeMinutes = Math.Clamp(minutes, 5, 180);
    }

    public static void SetNoteRoundness(int value)
    {
        _noteRoundness = value;
    }

    public static void SetSoundFontLatency(int value)
    {
        _waveOutLatency = value;
    }

    public static void SetSoundEngine(SoundEngine soundEngine)
    {
        _soundEngine = soundEngine;
    }

    public static void SetVideoRecDestFolder(string path)
    {
        if (Directory.Exists(path))
        {
            _videoRecDestFolder = path;
        }
    }

    public static void SetVideoRecStartsPlayback(bool onoff)
    {
        _videoRecStartsPlayback = onoff;
    }

    public static void SetVideoRecOpenDestFolder(bool onoff)
    {
        _videoRecOpenDestFolder = onoff;
    }

    public static void SetVideoRecAutoPlay(bool onoff)
    {
        _videoRecAutoPlay = onoff;
    }

    public static void SetVideoRecFramerate(int framerate)
    {
        _videoRecFramerate = framerate;
    }

    public static void SetOpenPluginAtStartup(bool onoff)
    {
        _openPluginAtStart = onoff;
    }
}
