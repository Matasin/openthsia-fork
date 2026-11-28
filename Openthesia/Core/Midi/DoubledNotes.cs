using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>
/// Drops the second copy of a note a file writes twice.
///
/// A transcription routinely writes the same key twice at the same moment: once for the voice it
/// belongs to and once for the chord underneath, usually with two different lengths. On screen that
/// is two blocks stacked on one key, which reads as a note laid over another and, when the two land
/// in different hands, as a note that changes colour halfway down. Played, it is one key struck
/// once, so counting it twice flatters the accuracy as well.
///
/// The longest copy is the one kept: it is the one that says how long the key is really wanted.
/// </summary>
public static class DoubledNotes
{
    /// <summary>Indices of the notes worth keeping, in the order they were given.</summary>
    public static List<int> KeptIndices(IReadOnlyList<Note> notes)
    {
        var longest = new Dictionary<(int Channel, int Pitch, long Time), int>();

        for (int index = 0; index < notes.Count; index++)
        {
            var note = notes[index];
            var key = ((int)note.Channel, (int)note.NoteNumber, note.Time);

            if (!longest.TryGetValue(key, out int kept) || note.Length > notes[kept].Length)
            {
                longest[key] = index;
            }
        }

        return longest.Values.Order().ToList();
    }
}
