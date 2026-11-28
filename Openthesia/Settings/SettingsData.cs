using Openthesia.Enums;
using System.Numerics;

namespace Openthesia.Settings;

public class SettingsData
{
    public string? InputDevice;
    public string? OutputDevice;

    public List<string> MidiPaths = new();
    public List<string> SoundFontsPaths = new();
    public string InstrumentPath = string.Empty;
    public List<string> EffectsPath = new();

    public bool KeyboardInput;
    public bool VelocityZeroIsNoteOff;
    public bool AnimatedBackground;
    public bool NeonFx;
    public bool KeyPressColorMatch;
    public bool UseVelocityAsNoteOpacity;
    public bool FpsCounter;
    public int NoteRoundness;

    // Defaults matter here: a settings file written by an older build simply leaves them alone.
    public bool AutoHandSplit = true;
    public int HoldStrictness = 50;
    public float UiScale = 1f;
    public bool ShowShortcutHints;
    public bool MutedOutput;
    public bool Metronome;
    public bool CountIn;
    public int DailyPracticeMinutes = 20;
    public List<string> RecentMidiFiles = new();

    public Themes Theme;
    public Vector4 MainBg;
    public Vector4 R_HandColor;
    public Vector4 L_HandColor;

    public bool UpDirection;
    public bool ShowTextNotes;
    public bool ShowFingerings = true;
    public TextTypes TextType;

    public SoundEngine SoundEngine;
    public int WaveOutLatency;
    public AudioDriverTypes AudioDriverType;
    public string? SelectedAsioDriverName;
    public bool OpenPluginAtStart;

    public string? VideoRecDestFolder;
    public bool VideoRecStartsPlayback;
    public bool VideoRecOpenDestFolder;
    public bool VideoRecAutoPlay;
    public int VideoRecFramerate;
}
