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
    /// Ends a note's visual and practice hold at the next strike of the same physical key. A pedal
    /// can keep the sound ringing, but a key cannot be held and struck again at once.
    /// </summary>
    public static int TrimRetriggeredKeys(IReadOnlyList<Note> notes)
    {
        int trimmed = 0;

        foreach (var key in notes.GroupBy(note => (note.Channel, note.NoteNumber)))
        {
            var strikes = key.OrderBy(note => note.Time).ToList();
            for (int index = 1; index < strikes.Count; index++)
            {
                var previous = strikes[index - 1];
                var current = strikes[index];
                if (current.Time <= previous.Time || previous.EndTime <= current.Time)
                {
                    continue;
                }

                previous.Length = current.Time - previous.Time;
                trimmed++;
            }
        }

        return trimmed;
    }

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

    /// <summary>
    /// Shortens pedal-written tails when the hand that struck them has to leave their range. Hand
    /// assignment is available only after the automatic split, so this complements <see cref="Trim"/>
    /// rather than replacing it. Assisted accompaniment is already played by the file and never
    /// becomes a finger hold for the player.
    /// </summary>
    public static int TrimHandConflicts(IReadOnlyList<Note> notes, IReadOnlyList<bool> isRightHand,
        IReadOnlyList<bool> isAssisted, TempoMap tempoMap) =>
        TrimHandConflicts(notes, isRightHand, isAssisted,
            TimeConverter.ConvertFrom(ShortestHold, tempoMap));

    /// <summary>Shortens hand-conflicting pedal tails using an already converted hold threshold.</summary>
    public static int TrimHandConflicts(IReadOnlyList<Note> notes, IReadOnlyList<bool> isRightHand,
        IReadOnlyList<bool> isAssisted, long shortestHoldTicks)
    {
        if (isRightHand.Count != notes.Count)
        {
            throw new ArgumentException("Every note needs a hand assignment.", nameof(isRightHand));
        }

        if (isAssisted.Count != 0 && isAssisted.Count != notes.Count)
        {
            throw new ArgumentException("Assisted notes must match the note list.", nameof(isAssisted));
        }

        var playable = Enumerable.Range(0, notes.Count)
            .Where(index => MidiChannels.IsPractice(notes[index].Channel) &&
                            !IsAssisted(index, isAssisted))
            .OrderBy(index => notes[index].Time)
            .ToList();

        return TrimHandConflictPart(notes, playable, isRightHand, shortestHoldTicks);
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

    private static int TrimHandConflictPart(IReadOnlyList<Note> notes, List<int> part,
        IReadOnlyList<bool> isRightHand, long shortestHoldTicks)
    {
        int trimmed = 0;
        var sounding = new List<int>();

        for (int index = 0; index < part.Count;)
        {
            long time = notes[part[index]].Time;
            sounding.RemoveAll(noteIndex => notes[noteIndex].EndTime <= time);

            while (index < part.Count && notes[part[index]].Time == time)
            {
                sounding.Add(part[index]);
                index++;
            }

            while (HandConflictScore(notes, sounding, isRightHand) > 0)
            {
                int? released = ReleaseCandidate(notes, sounding, isRightHand, time, shortestHoldTicks);
                if (released == null)
                {
                    break;
                }

                notes[released.Value].Length = time - notes[released.Value].Time;
                sounding.Remove(released.Value);
                trimmed++;
            }
        }

        return trimmed;
    }

    private static int? ReleaseCandidate(IReadOnlyList<Note> notes, List<int> sounding,
        IReadOnlyList<bool> isRightHand, long time, long shortestHoldTicks)
    {
        int currentScore = HandConflictScore(notes, sounding, isRightHand);

        return sounding
            // A normal rolled chord keeps its short tails. Once a chosen hand cannot span the roll,
            // though, the tail is pedal sound rather than a finger hold and must end at this strike.
            .Where(index => notes[index].Time < time)
            .Select(index => new
            {
                Index = index,
                Score = HandConflictScore(notes, sounding.Where(other => other != index), isRightHand),
                IsEstablishedHold = time - notes[index].Time >= shortestHoldTicks,
            })
            .Where(candidate => candidate.Score < currentScore)
            .OrderBy(candidate => candidate.Score)
            .ThenByDescending(candidate => candidate.IsEstablishedHold)
            .ThenBy(candidate => notes[candidate.Index].Time)
            .Select(candidate => (int?)candidate.Index)
            .FirstOrDefault();
    }

    private static int HandConflictScore(IReadOnlyList<Note> notes, IEnumerable<int> sounding,
        IReadOnlyList<bool> isRightHand)
    {
        var left = new List<int>();
        var right = new List<int>();

        foreach (int index in sounding)
        {
            var hand = isRightHand[index] ? right : left;
            hand.Add(notes[index].NoteNumber);
        }

        int score = SpanExcess(left) + SpanExcess(right);
        if (left.Count == 0 || right.Count == 0)
        {
            return score;
        }

        return score + Math.Max(0, left.Max() - right.Min());
    }

    private static int SpanExcess(List<int> pitches)
    {
        if (pitches.Count < 2)
        {
            return 0;
        }

        return Math.Max(0, pitches.Max() - pitches.Min() - HandSplitter.MaxHandSpan);
    }

    private static bool IsAssisted(int index, IReadOnlyList<bool> isAssisted) =>
        isAssisted.Count > 0 && isAssisted[index];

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
