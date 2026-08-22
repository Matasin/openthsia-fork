using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>
/// Shortens notes a file holds down longer than two hands can.
///
/// A transcription made from a performance usually writes the sustain pedal into the note lengths:
/// the bass of a bar is written four beats long because the pedal held it, not because a finger did.
/// Drawn as written, the piece asks for that note to still be down while the same hand is two octaves
/// away — the picture asks for a third hand, and practice mode waits for a hold nobody can give it.
///
/// The sound is left alone. Playback reads the file's own events, so a note still rings for as long
/// as it was written to; only the block on screen, and the hold asked of the player, end where the
/// hands have to move on.
/// </summary>
public static class PedalHolds
{
    /// <summary>
    /// A note struck more recently than this belongs to the same gesture as the strike after it —
    /// a rolled chord is spread over a few dozen milliseconds — so it is never cut down to a flicker.
    /// </summary>
    private static readonly MetricTimeSpan ShortestHold = new(0, 0, 0, 120);

    /// <summary>Shortens the holds of a file, reading its strikes through its own tempo.</summary>
    public static int Trim(IReadOnlyList<Note> notes, TempoMap tempoMap) =>
        Trim(notes, TimeConverter.ConvertFrom(ShortestHold, tempoMap));

    /// <summary>
    /// Shortens every note still sounding at a strike its own part cannot cover with two hands,
    /// held longest first, until what is left is playable. Returns how many notes were shortened.
    /// </summary>
    public static int Trim(IReadOnlyList<Note> notes, long shortestHoldTicks)
    {
        int trimmed = 0;

        // Hands belong to one player at one instrument. Two channels are two players.
        foreach (var part in notes.GroupBy(note => note.Channel))
        {
            trimmed += TrimPart(part.OrderBy(note => note.Time).ToList(), shortestHoldTicks);
        }

        return trimmed;
    }

    private static int TrimPart(List<Note> notes, long shortestHoldTicks)
    {
        int trimmed = 0;
        var sounding = new List<Note>();

        for (int index = 0; index < notes.Count;)
        {
            long time = notes[index].Time;
            sounding.RemoveAll(note => note.EndTime <= time);

            while (index < notes.Count && notes[index].Time == time)
            {
                sounding.Add(notes[index]);
                index++;
            }

            /* Nothing may stay down through a strike that would need a third hand. What has been
               down longest is what a pianist has already let the pedal take over — and what has only
               just been struck is this same grab, so it is left alone and the file keeps its word. */
            while (!TwoHandsCover(sounding))
            {
                var released = sounding
                    .Where(note => time - note.Time >= shortestHoldTicks)
                    .OrderBy(note => note.Time)
                    .FirstOrDefault();

                if (released == null)
                {
                    break; // one grab, and the file wrote it wider than two hands. Its own doing.
                }

                released.Length = time - released.Time;
                sounding.Remove(released);
                trimmed++;
            }
        }

        return trimmed;
    }

    /// <summary>Whether what is sounding can be shared between two hands, each within its reach.</summary>
    private static bool TwoHandsCover(List<Note> sounding)
    {
        if (sounding.Count == 0)
        {
            return true;
        }

        var pitches = sounding.Select(note => (int)note.NoteNumber).OrderBy(pitch => pitch).ToList();

        if (pitches[^1] - pitches[0] <= HandSplitter.MaxHandSpan)
        {
            return true;
        }

        for (int cut = 0; cut < pitches.Count - 1; cut++)
        {
            if (pitches[cut] - pitches[0] <= HandSplitter.MaxHandSpan &&
                pitches[^1] - pitches[cut + 1] <= HandSplitter.MaxHandSpan)
            {
                return true;
            }
        }

        return false;
    }
}
