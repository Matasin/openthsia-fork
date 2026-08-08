using MeltySynth;
using NAudio.Wave;
using Openthesia.Core.Audio;
using Openthesia.Core.Midi;
using Openthesia.Enums;
using Openthesia.Settings;
using Openthesia.Core.Platform;

namespace Openthesia.Core.SoundFonts;

public class SoundFontPlayer
{
    private Synthesizer _synthesizer = null!;
    public Synthesizer Synthesizer => _synthesizer;

    private MidiSampleProvider _midiSampleProvider = null!;
    public MidiSampleProvider MidiSampleProvider => _midiSampleProvider;

    /// <summary>One output or the other, depending on the driver: never both.</summary>
    private IWavePlayer? _waveOut;
    public IWavePlayer? WaveOut => _waveOut;

    private AsioOut? _asioOut;
    public AsioOut? AsioOut => _asioOut;

    private static string _activeSoundFont = string.Empty;
    public static string ActiveSoundFont => _activeSoundFont;

    // stores loaded soundfonts and their path
    private static Dictionary<string, SoundFont> _soundFontsPool = new();

    public SoundFontPlayer(string soundFontPath, int sampleRate = 44100)
    {
        // if not loaded in memory load and store the soundfont
        if (!_soundFontsPool.ContainsKey(soundFontPath))
        {
            var soundFont = new SoundFont(soundFontPath);
            LoadSynthesizer(soundFont, sampleRate);
            _soundFontsPool.TryAdd(soundFontPath, soundFont);
        }
        else
        {
            // load the already in memory soundfont
            if (_soundFontsPool.TryGetValue(soundFontPath, out SoundFont? soundFont))
            {
                LoadSynthesizer(soundFont, sampleRate);
            }
        }
    }

    private void LoadSynthesizer(SoundFont soundFont, int sampleRate)
    {
        var settings = new SynthesizerSettings(sampleRate);
        settings.MaximumPolyphony = 256;
        _synthesizer = new Synthesizer(soundFont, settings);

        _midiSampleProvider = new MidiSampleProvider(_synthesizer);

        if (AudioDriverManager.AudioDriverType == AudioDriverTypes.WaveOut)
        {
            _asioOut?.Stop();
            _asioOut?.Dispose();

            _waveOut = AudioOutput.Create(CoreSettings.WaveOutLatency);
            _waveOut.Init(_midiSampleProvider);
            _waveOut.Volume = CoreSettings.MutedOutput ? 0f : 1f;
            _waveOut.Play();
        }
        else if (AudioDriverManager.AudioDriverType == AudioDriverTypes.ASIO)
        {
            _waveOut?.Stop();
            _waveOut?.Dispose();

            _asioOut = new AsioOut(AudioDriverManager.SelectedAsioDriverName);
            _asioOut.Init(_midiSampleProvider);
            _asioOut.Play();
        }
    }

    public static void Initialize()
    {
        string basePath = UserFolders.AppDirectory;

        string defaultSoundFontPath = Path.Combine(basePath, "SoundFonts", "SalamanderGrandPiano.sf2");
        if (File.Exists(defaultSoundFontPath))
        {
            // load default sound font
            LoadSoundFont(defaultSoundFontPath);
        }
        else
        {
            // load first available if default is missing or nothing
            var soundFonts = SafeDirectory.GetFiles(Path.Combine(basePath, "SoundFonts")).Where(f => Path.GetExtension(f) == ".sf2");
            if (soundFonts.Any())
            {
                if (File.Exists(soundFonts.ElementAt(0)))
                {
                    LoadSoundFont(soundFonts.ElementAt(0));
                }
            }
        }
    }

    public void ChangeLatency(int newLatency)
    {
        if (_waveOut == null)
        {
            return; // latency is a WaveOut setting; ASIO has its own
        }

        bool isRunning = _waveOut.PlaybackState == PlaybackState.Playing || _waveOut.PlaybackState == PlaybackState.Paused;
        if (isRunning)
        {
            _waveOut.Stop();
        }

        AudioOutput.SetLatency(_waveOut, newLatency);
        _waveOut.Init(_midiSampleProvider);
        _waveOut.Play();
    }

    /// <summary>Silences Openthesia without stopping playback, for playing on your own piano.</summary>
    public void ApplyOutputMute()
    {
        if (_waveOut != null)
        {
            _waveOut.Volume = CoreSettings.MutedOutput ? 0f : 1f;
        }
    }

    public static void LoadSoundFont(string soundFontPath, int sampleRate = 44100)
    {
        MidiPlayer.SoundFontEngine = new SoundFontPlayer(soundFontPath, sampleRate);
        _activeSoundFont = Path.GetFileNameWithoutExtension(soundFontPath);
    }

    public void PlayNote(int channel, int noteNumber, int velocity)
    {
        if (CoreSettings.SoundEngine != SoundEngine.SoundFonts)
            return;

        _synthesizer.NoteOn(channel, noteNumber, velocity);
    }

    public void StopNote(int channel, int noteNumber)
    {
        if (CoreSettings.SoundEngine != SoundEngine.SoundFonts)
            return;

        _synthesizer.NoteOff(channel, noteNumber);
    }

    public void StopAllNote(int channel)
    {
        if (CoreSettings.SoundEngine != SoundEngine.SoundFonts)
            return;

        _synthesizer.NoteOffAll(channel, false);
    }

    public void StopAllNotes()
    {
        if (CoreSettings.SoundEngine != SoundEngine.SoundFonts)
            return;

        _synthesizer.NoteOffAll(false);
    }

    /// <summary>
    /// Forwards a channel message (program change, control change, pitch bend) to the synthesizer,
    /// which is what gives every track of a midi file its own instrument.
    /// </summary>
    public void ProcessMidiMessage(int channel, int command, int data1, int data2)
    {
        if (CoreSettings.SoundEngine != SoundEngine.SoundFonts)
            return;

        _synthesizer.ProcessMidiMessage(channel, command, data1, data2);
    }

    /// <summary>Drops the instruments and controllers a previous file selected.</summary>
    public void ResetChannels()
    {
        if (CoreSettings.SoundEngine != SoundEngine.SoundFonts)
            return;

        _synthesizer.Reset();
    }

    public void Dispose()
    {
        MidiPlayer.SoundFontEngine?.WaveOut?.Dispose();
        MidiPlayer.SoundFontEngine?.AsioOut?.Dispose();
    }
}
