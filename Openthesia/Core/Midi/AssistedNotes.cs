using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>
/// Finds notes that a MIDI arrangement asks a third hand to play. They remain audible, but practice
/// mode treats them as accompaniment so the player only receives a voicing two hands can cover.
/// </summary>
public static class AssistedNotes
{
    public static List<bool> Find(IReadOnlyList<Note> notes)
    {
        var isAssisted = Enumerable.Repeat(false, notes.Count).ToList();

        var practiceNotes = Enumerable.Range(0, notes.Count)
            .Where(index => MidiChannels.IsPractice(notes[index].Channel));

        foreach (var onset in practiceNotes.GroupBy(index => notes[index].Time))
        {
            MarkUnreachableInnerNotes(notes, onset.ToList(), isAssisted);
        }

        return isAssisted;
    }

    private static void MarkUnreachableInnerNotes(IReadOnlyList<Note> notes, List<int> onset,
        List<bool> isAssisted)
    {
        var ordered = onset.OrderBy(index => notes[index].NoteNumber).ToList();
        if (CanCover(notes, ordered))
        {
            return;
        }

        var kept = KeepOuterVoices(notes, ordered);
        foreach (int index in ordered)
        {
            if (!kept.Contains(index))
            {
                isAssisted[index] = true;
            }
        }
    }

    private static bool CanCover(IReadOnlyList<Note> notes, List<int> ordered)
    {
        for (int cut = 0; cut <= ordered.Count; cut++)
        {
            if (Span(notes, ordered, 0, cut) <= HandSplitter.MaxHandSpan &&
                Span(notes, ordered, cut, ordered.Count) <= HandSplitter.MaxHandSpan)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// When all notes cannot fit, protect the bass and top voice first. The remaining notes are kept
    /// whenever either hand can reach them without moving away from its protected outer voice.
    /// </summary>
    private static HashSet<int> KeepOuterVoices(IReadOnlyList<Note> notes, List<int> ordered)
    {
        int low = notes[ordered[0]].NoteNumber;
        int high = notes[ordered[^1]].NoteNumber;
        HashSet<int>? best = null;

        for (int cut = 1; cut < ordered.Count; cut++)
        {
            var kept = new HashSet<int>();

            for (int index = 0; index < cut; index++)
            {
                int noteIndex = ordered[index];
                if (notes[noteIndex].NoteNumber - low <= HandSplitter.MaxHandSpan)
                {
                    kept.Add(noteIndex);
                }
            }

            for (int index = cut; index < ordered.Count; index++)
            {
                int noteIndex = ordered[index];
                if (high - notes[noteIndex].NoteNumber <= HandSplitter.MaxHandSpan)
                {
                    kept.Add(noteIndex);
                }
            }

            if (best == null || kept.Count > best.Count)
            {
                best = kept;
            }
        }

        return best ?? [];
    }

    private static int Span(IReadOnlyList<Note> notes, List<int> ordered, int start, int end)
    {
        if (end - start < 2)
        {
            return 0;
        }

        return notes[ordered[end - 1]].NoteNumber - notes[ordered[start]].NoteNumber;
    }
}
