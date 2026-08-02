using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Multimedia;
using Openthesia.Core.Midi;
#if OT_WINDOWS
using Openthesia.Core.Plugins;
#endif
using Openthesia.Settings;
using Openthesia.Ui;

namespace Openthesia.Core;

public static class IOHandle
{
    private const int SustainPedalController = 64;

    // Status bytes of the channel messages MeltySynth understands, channel nibble excluded.
    private const int ControlChangeCommand = 0xB0;
    private const int ProgramChangeCommand = 0xC0;
    private const int PitchBendCommand = 0xE0;

    public static List<int> PressedKeys { get; private set; } = new();

    /// <summary>
    /// Keys that have already answered a note practice mode was waiting for. A repeated note has to
    /// be struck again, so a key still held from the note before does not count as playing it.
    /// </summary>
    private static readonly HashSet<int> _spentKeys = new();

    /// <summary>True when the key is down and has not already been used to satisfy a note.</summary>
    public static bool IsKeyStruck(int noteNumber) =>
        PressedKeys.Contains(noteNumber) && !_spentKeys.Contains(noteNumber);

    /// <summary>Marks everything currently held as used, once the notes it answered are behind us.</summary>
    public static void SpendStruckKeys()
    {
        foreach (var key in PressedKeys)
        {
            _spentKeys.Add(key);
        }
    }

    public static List<NoteRect> NoteRects = new();

    /// <summary>Notes whose release a sustain pedal is holding back, per channel.</summary>
    private static readonly HashSet<(int Channel, int Note)> _sustainedNotes = new();

    /// <summary>Sustain is per channel: a pedal in the string part must not hold the piano.</summary>
    private static readonly HashSet<int> _sustainingChannels = new();

    public static bool SustainPedalActive => _sustainingChannels.Count > 0;

    public struct NoteRect
    {
        public int KeyNum;
        public bool IsBlack;
        public float PY1;
        public float PY2;
        public float Time;
        public bool WasReleased;
        public float FinalTime;
    }

    private static void OnKeyPressed(int channel, SevenBitNumber noteNumber, SevenBitNumber velocity, bool isBlack)
    {
        // Check if sustain pedal is active
        if (_sustainingChannels.Contains(channel))
        {
            // add to sustained notes
            _sustainedNotes.Add((channel, noteNumber));
        }

        if (WindowsManager.Window == Enums.Windows.PlayMode)
        {
            var note = new NoteRect()
            {
                KeyNum = noteNumber,
                IsBlack = isBlack,
                PY1 = PianoRenderer.P.Y,
                PY2 = PianoRenderer.P.Y,
                Time = 0f,
            };
            NoteRects.Add(note);
        }

        MidiPlayer.SoundFontEngine?.PlayNote(channel, noteNumber, velocity);
        PressedKeys.Add(noteNumber);
        _spentKeys.Remove(noteNumber); // a fresh strike, whatever the key answered before

        if (ScreenCanvasControls.IsLearningMode)
        {
            if (ScreenCanvas.IsKeyAskedFor(noteNumber))
            {
                PracticeStats.CountCorrect();
            }
            else
            {
                PracticeStats.CountWrong();
            }
        }
    }

    private static void OnKeyReleased(int channel, SevenBitNumber noteNumber)
    {
        if (_sustainingChannels.Contains(channel))
        {
            // If sustain pedal is active, don't stop the note immediately
            _sustainedNotes.Add((channel, noteNumber));
        }
        else
        {
            // If sustain pedal is not active, stop the note immediately
            MidiPlayer.SoundFontEngine?.StopNote(channel, noteNumber);
        }

        if (WindowsManager.Window == Enums.Windows.PlayMode)
        {
            int index = NoteRects.FindIndex(x => x.KeyNum == noteNumber && !x.WasReleased);
            if (index >= 0)
            {
                var n = NoteRects[index];
                n.WasReleased = true;
                n.FinalTime = n.Time;
                NoteRects[index] = n;
            }
        }

        PressedKeys.Remove(noteNumber);
        if (!PressedKeys.Contains(noteNumber))
        {
            _spentKeys.Remove(noteNumber);
        }
    }

    private static void OnNoteOn(NoteOnEvent ev)
    {
        SevenBitNumber velocity = ev.Velocity;
        if (CoreSettings.VelocityZeroIsNoteOff && velocity == 0)
        {
            OnKeyReleased(ev.Channel, ev.NoteNumber);
        }
        else
        {
            bool isBlack = ev.GetNoteName().ToString().EndsWith("Sharp");
            OnKeyPressed(ev.Channel, ev.NoteNumber, velocity, isBlack);
        }
    }

    private static void OnNoteOff(NoteOffEvent ev)
    {
        OnKeyReleased(ev.Channel, ev.NoteNumber);
    }

    private static void OnSustainPedalOff(int channel)
    {
        _sustainingChannels.Remove(channel);

        // Stop all sustained notes when the sustain pedal is released
        var released = _sustainedNotes.Where(note => note.Channel == channel).ToList();
        foreach (var note in released)
        {
            MidiPlayer.SoundFontEngine?.StopNote(note.Channel, note.Note);
            _sustainedNotes.Remove(note);
        }
    }

    private static void OnControlChange(ControlChangeEvent ev)
    {
        if (ev.ControlNumber == SustainPedalController)
        {
            // Openthesia holds the note-offs back itself, so this one is not forwarded to the synth.
            if (ev.ControlValue > 63)
            {
                _sustainingChannels.Add(ev.Channel);
            }
            else
            {
                OnSustainPedalOff(ev.Channel);
            }
            return;
        }

        // Volume, pan and expression are what make a multi-track file sound like a mix.
        MidiPlayer.SoundFontEngine?.ProcessMidiMessage(ev.Channel, ControlChangeCommand, ev.ControlNumber, ev.ControlValue);
    }

    /// <summary>
    /// Routes an event to the synthesizer on its own channel, so every track of a file keeps the
    /// instrument it was written for instead of coming out as one patch.
    /// </summary>
    private static void HandleMidiEvent(MidiEvent midiEvent)
    {
        switch (midiEvent)
        {
            case NoteOnEvent noteOn:
                OnNoteOn(noteOn);
                break;
            case NoteOffEvent noteOff:
                OnNoteOff(noteOff);
                break;
            case ControlChangeEvent controlChange:
                OnControlChange(controlChange);
                break;
            case ProgramChangeEvent programChange:
                MidiPlayer.SoundFontEngine?.ProcessMidiMessage(programChange.Channel, ProgramChangeCommand,
                    programChange.ProgramNumber, 0);
                break;
            case PitchBendEvent pitchBend:
                MidiPlayer.SoundFontEngine?.ProcessMidiMessage(pitchBend.Channel, PitchBendCommand,
                    pitchBend.PitchValue & 0x7F, (pitchBend.PitchValue >> 7) & 0x7F);
                break;
        }
    }

    public static void OnEventReceived(object sender, MidiEventReceivedEventArgs e)
    {
#if OT_WINDOWS
        if (CoreSettings.SoundEngine == Enums.SoundEngine.Plugins)
        {
            VstPlayer.PluginsChain?.PluginInstrument?.ReceiveMidiEvent(e.Event);
        }
#endif

        HandleMidiEvent(e.Event);
    }

    public static void OnEventReceived(object sender, MidiEventPlayedEventArgs e)
    {
        // return in learning mode to prevent key presses
        if (ScreenCanvasControls.IsLearningMode)
            return;

#if OT_WINDOWS
        if (CoreSettings.SoundEngine == Enums.SoundEngine.Plugins)
        {
            VstPlayer.PluginsChain?.PluginInstrument?.ReceiveMidiEvent(e.Event);
        }
#endif

        HandleMidiEvent(e.Event);
    }

    /// <summary>Silences everything the synthesizer is holding, on every channel.</summary>
    public static void ReleaseHeldNotes()
    {
        _sustainedNotes.Clear();
        _sustainingChannels.Clear();
        PressedKeys.Clear();
        _spentKeys.Clear();
        MidiPlayer.SoundFontEngine?.StopAllNotes();
    }

    public static void OnEventSent(object sender, MidiEventSentEventArgs e)
    {
        var midiDevice = (MidiDevice)sender;
        //Console.WriteLine($"Event sent to '{midiDevice.Name}' at {DateTime.Now}: {e.Event}");
    }
}
