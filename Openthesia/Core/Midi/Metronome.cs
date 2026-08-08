using Openthesia.Settings;

namespace Openthesia.Core.Midi;

/// <summary>
/// A click on the beat. Practice mode stops the piece at every note it waits for, which is exactly
/// what a piece has to stop doing to be played in time — without a pulse of its own there is nothing
/// left holding the tempo.
/// </summary>
public static class Metronome
{
    /// <summary>General MIDI percussion: wood blocks, which cut through a piano part.</summary>
    private const int DownbeatNote = 76;
    private const int BeatNote = 77;
    private const int ClickVelocity = 100;

    private static int _lastBeat = -1;
    private static int _soundingNote = -1;

    /// <summary>Puts the click on the beat at a point without sounding everything in between.</summary>
    public static void MoveTo(double seconds) => _lastBeat = BeatGrid.IndexAt(MidiFileData.BeatTimes, seconds);

    /// <summary>Clicks whatever beats the piece has crossed since the last call.</summary>
    public static void Follow(double nowSeconds)
    {
        StopSounding();

        int beat = BeatGrid.IndexAt(MidiFileData.BeatTimes, nowSeconds);
        if (beat < 0 || beat <= _lastBeat)
        {
            _lastBeat = beat;
            return;
        }

        if (CoreSettings.Metronome)
        {
            Click(beat % BeatGrid.BeatsPerBar == 0);
        }

        _lastBeat = beat;
    }

    public static void Click(bool isDownbeat)
    {
        StopSounding();
        _soundingNote = isDownbeat ? DownbeatNote : BeatNote;
        MidiPlayer.SoundFontEngine?.PlayNote(GeneralMidi.PercussionChannel, _soundingNote, ClickVelocity);
    }

    /// <summary>
    /// A click is released on the next frame rather than after a set time. Percussion decays on its
    /// own, so the note off only has to stop the voice being held for the rest of the piece.
    /// </summary>
    private static void StopSounding()
    {
        if (_soundingNote < 0)
        {
            return;
        }

        MidiPlayer.SoundFontEngine?.StopNote(GeneralMidi.PercussionChannel, _soundingNote);
        _soundingNote = -1;
    }
}
