using System.Collections.Concurrent;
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

    /// <summary>
    /// Guards the keyboard state below. Note ons arrive on the input device's thread while the render
    /// thread reads them, and a collection cannot be walked while another thread is writing it.
    /// </summary>
    private static readonly object _keyboardLock = new();

    private static readonly HashSet<int> _pressedKeys = new();

    /// <summary>How many times each key has been struck, for practice mode to spend one per note.</summary>
    private static readonly Dictionary<int, int> _strikeCounts = new();

    /// <summary>Strikes that have not been shown to the render thread yet.</summary>
    private static readonly List<int> _newStrikes = new();

    /// <summary>
    /// The keyboard as of this frame. Read by everything on the render thread; replaced once a frame
    /// by <see cref="CaptureKeyboard"/>.
    /// </summary>
    public static KeyboardSnapshot Keyboard { get; private set; } = KeyboardSnapshot.Empty;

    /// <summary>
    /// Takes the keyboard state for the frame about to be drawn. Called once, at the top of the
    /// frame, so that what is drawn and what practice mode is scored against cannot disagree.
    /// </summary>
    public static void CaptureKeyboard()
    {
        lock (_keyboardLock)
        {
            Keyboard = new KeyboardSnapshot([.. _pressedKeys], new Dictionary<int, int>(_strikeCounts), [.. _newStrikes]);
            _newStrikes.Clear();
        }
    }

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

    /// <summary>
    /// Blocks rising up the play-mode canvas. Owned by the render thread: input arrives on another
    /// one and is handed over through <see cref="_playModeInput"/>.
    /// </summary>
    public static List<NoteRect> NoteRects = new();

    private static readonly ConcurrentQueue<(int NoteNumber, bool IsBlack, bool IsOn)> _playModeInput = new();

    /// <summary>
    /// Turns the input queued since the last frame into blocks. Render thread only — the block's
    /// starting position is the keyboard's position on screen, which only the render thread knows.
    /// </summary>
    public static void ApplyPlayModeInput()
    {
        while (_playModeInput.TryDequeue(out var input))
        {
            if (input.IsOn)
            {
                NoteRects.Add(new NoteRect
                {
                    KeyNum = input.NoteNumber,
                    IsBlack = input.IsBlack,
                    PY1 = PianoRenderer.P.Y,
                    PY2 = PianoRenderer.P.Y,
                    Time = 0f,
                });
                continue;
            }

            int index = NoteRects.FindIndex(rect => rect.KeyNum == input.NoteNumber && !rect.WasReleased);
            if (index >= 0)
            {
                var rect = NoteRects[index];
                rect.WasReleased = true;
                rect.FinalTime = rect.Time;
                NoteRects[index] = rect;
            }
        }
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
            _playModeInput.Enqueue((noteNumber, isBlack, true));
        }

        MidiPlayer.SoundFontEngine?.PlayNote(channel, noteNumber, velocity);

        lock (_keyboardLock)
        {
            _pressedKeys.Add(noteNumber);
            _strikeCounts[noteNumber] = _strikeCounts.GetValueOrDefault(noteNumber) + 1;
            _newStrikes.Add(noteNumber);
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
            _playModeInput.Enqueue((noteNumber, false, false));
        }

        lock (_keyboardLock)
        {
            _pressedKeys.Remove(noteNumber);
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

    public static void OnEventReceived(object? sender, MidiEventReceivedEventArgs e)
    {
#if OT_WINDOWS
        if (CoreSettings.SoundEngine == Enums.SoundEngine.Plugins)
        {
            VstPlayer.PluginsChain?.PluginInstrument?.ReceiveMidiEvent(e.Event);
        }
#endif

        HandleMidiEvent(e.Event);
    }

    public static void OnEventReceived(object? sender, MidiEventPlayedEventArgs e)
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

        lock (_keyboardLock)
        {
            _pressedKeys.Clear();
            _newStrikes.Clear();
        }

        MidiPlayer.SoundFontEngine?.StopAllNotes();
    }

    public static void OnEventSent(object sender, MidiEventSentEventArgs e)
    {
        var midiDevice = (MidiDevice)sender;
        //Console.WriteLine($"Event sent to '{midiDevice.Name}' at {DateTime.Now}: {e.Event}");
    }
}
