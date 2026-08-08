using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>
/// Keeps the practice session in step with the part the player has selected. Which notes are owed
/// depends on the practice channel, the silenced channels and the two hand toggles, and all three
/// change while a piece is open, so the session is rebuilt whenever the selection behind it moves.
/// </summary>
public static class PracticePlan
{
    private readonly record struct Selection(
        int PracticeChannel, int MutedChannels, bool LeftHand, bool RightHand, int NoteCount);

    private static PracticeSession? _session;
    private static Selection _builtFor;

    /// <summary>Drops the session so the next tick builds it again, after a file or the hands change.</summary>
    public static void Invalidate() => _session = null;

    /// <summary>The session for the current selection, positioned at <paramref name="nowSeconds"/>.</summary>
    public static PracticeSession Current(double nowSeconds)
    {
        var selection = CurrentSelection();
        if (_session != null && selection == _builtFor)
        {
            return _session;
        }

        _session = PracticeSession.Build(NotesOwed());
        _session.MoveTo(nowSeconds);
        _builtFor = selection;
        return _session;
    }

    private static Selection CurrentSelection()
    {
        int mutedChannels = 0;
        foreach (var channel in MidiChannels.Channels)
        {
            if (MidiChannels.IsMuted(channel.Channel))
            {
                mutedChannels |= 1 << channel.Channel;
            }
        }

        return new Selection(MidiChannels.PracticeChannel, mutedChannels,
            ScreenCanvasControls.LeftHandActive, ScreenCanvasControls.RightHandActive,
            MidiFileData.Notes.Count);
    }

    /// <summary>
    /// The notes the player is answering for: the practice part, audible, on a hand that is switched
    /// on. Everything else in the file is backing, which is heard but never waited for.
    /// </summary>
    private static IEnumerable<PracticeNote> NotesOwed()
    {
        var notes = MidiFileData.Notes;
        var isRightNote = LeftRightData.S_IsRightNote;

        for (int index = 0; index < notes.Count; index++)
        {
            var note = notes[index];
            if (!MidiChannels.IsPractice(note.Channel) || MidiChannels.IsMuted(note.Channel))
            {
                continue;
            }

            bool isRight = index < isRightNote.Count && isRightNote[index];
            bool isActive = isRight ? ScreenCanvasControls.RightHandActive : ScreenCanvasControls.LeftHandActive;
            if (!isActive)
            {
                continue;
            }

            yield return new PracticeNote(note.NoteNumber,
                note.TimeAs<MetricTimeSpan>(MidiFileData.TempoMap).TotalSeconds,
                note.LengthAs<MetricTimeSpan>(MidiFileData.TempoMap).TotalSeconds);
        }
    }
}
