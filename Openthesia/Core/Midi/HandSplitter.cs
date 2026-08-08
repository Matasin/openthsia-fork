using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>
/// Guesses which notes belong to the right hand so a file is usable without hand-editing it first.
/// Whatever it produces is only a starting point — edit mode still overrides it, and a saved
/// hands file always wins.
/// </summary>
public static class HandSplitter
{
    /// <summary>Two voices whose registers overlap this closely are not a hand separation.</summary>
    private const float MinimumMeanPitchGap = 4f;

    /// <summary>Widest interval one hand is asked to cover, an octave plus a major second.</summary>
    private const int MaxHandSpan = 14;

    /// <summary>How fast a hand's centre follows what it has just played.</summary>
    private const float AnchorFollow = 0.4f;

    /// <summary>A hand has five fingers, so only the last five notes it took can still pin it.</summary>
    private const int MaxHeldPerHand = 5;

    public static List<bool> Split(IReadOnlyList<Note> notes, IReadOnlyList<int> noteTracks)
    {
        var hands = Enumerable.Repeat(true, notes.Count).ToList();

        /* Hands only mean anything inside one instrument. Splitting a bass line, a violin and a
           piano part together drags the boundary somewhere none of them is actually played, and
           the piano's own left hand ends up coloured as the right. Muted channels take no part
           either, since they are neither heard nor drawn. */
        var byChannel = new Dictionary<int, List<int>>();
        for (int i = 0; i < notes.Count; i++)
        {
            /* Only the part being practised gets hands. Backing instruments are drawn as backing,
               and splitting them would drag the hand centres somewhere the piano is never played. */
            if (MidiChannels.IsMuted(notes[i].Channel) || !MidiChannels.IsPractice(notes[i].Channel))
            {
                continue;
            }

            int channel = notes[i].Channel;
            if (!byChannel.TryGetValue(channel, out var indices))
            {
                byChannel[channel] = indices = new List<int>();
            }
            indices.Add(i);
        }

        foreach (var indices in byChannel.Values)
        {
            var channelNotes = indices.Select(i => notes[i]).ToList();

            // A part that fits under one hand is one hand, however its notes happen to cluster.
            int range = channelNotes.Max(note => (int)note.NoteNumber)
                        - channelNotes.Min(note => (int)note.NoteNumber);
            if (range <= MaxHandSpan)
            {
                continue;
            }

            var channelTracks = noteTracks.Count == notes.Count
                ? indices.Select(i => noteTracks[i]).ToList()
                : [];

            var split = SplitByGroup(channelNotes, channelTracks)
                        ?? SplitByVoiceLeading(channelNotes);

            for (int i = 0; i < indices.Count; i++)
            {
                hands[indices[i]] = split[i];
            }
        }

        return hands;
    }

    /// <summary>
    /// Piano files are usually written as two voices — one track or channel per hand.
    /// Only trust that when there are exactly two and their registers are far enough apart.
    /// </summary>
    private static List<bool>? SplitByGroup(IReadOnlyList<Note> notes, IReadOnlyList<int> groups)
    {
        if (groups.Count != notes.Count)
        {
            return null;
        }

        var meanPitch = new Dictionary<int, (long Sum, int Count)>();
        for (int i = 0; i < notes.Count; i++)
        {
            meanPitch.TryGetValue(groups[i], out var acc);
            meanPitch[groups[i]] = (acc.Sum + notes[i].NoteNumber, acc.Count + 1);
        }

        if (meanPitch.Count != 2)
        {
            return null;
        }

        var ordered = meanPitch
            .Select(entry => (Group: entry.Key, Mean: entry.Value.Sum / (float)entry.Value.Count))
            .OrderBy(entry => entry.Mean)
            .ToList();

        if (ordered[1].Mean - ordered[0].Mean < MinimumMeanPitchGap)
        {
            return null;
        }

        int rightGroup = ordered[1].Group;
        return groups.Select(group => group == rightGroup).ToList();
    }

    /// <summary>
    /// Walks the piece in time and keeps a moving centre for each hand. A single register boundary
    /// for the whole piece cannot follow an accompaniment that climbs into the melody's range, and
    /// it cannot split an octave doubling, which is what leaves four notes stacked in one hand.
    /// </summary>
    private static List<bool> SplitByVoiceLeading(IReadOnlyList<Note> notes)
    {
        var seed = SplitByPitch(notes);
        var hands = new bool[notes.Count];

        var rightSeed = notes.Where((_, i) => seed[i]).Select(n => (float)n.NoteNumber).ToList();
        var leftSeed = notes.Where((_, i) => !seed[i]).Select(n => (float)n.NoteNumber).ToList();

        // A piece that never needs two hands keeps the register split, which already answered that.
        if (leftSeed.Count == 0 || rightSeed.Count == 0)
        {
            return seed;
        }

        float rightAnchor = rightSeed.Average();
        float leftAnchor = leftSeed.Average();

        var byOnset = Enumerable.Range(0, notes.Count)
            .GroupBy(i => notes[i].Time)
            .OrderBy(group => group.Key);

        // What each hand is still holding down, which is what limits where it can reach next.
        var rightHeld = new List<(int Pitch, long End)>();
        var leftHeld = new List<(int Pitch, long End)>();

        // The hand a figure was played with last time, so repeats of a bar keep their colour.
        var lastHandOfFigure = new Dictionary<int, bool>();

        foreach (var onset in byOnset)
        {
            long time = onset.Key;
            rightHeld.RemoveAll(held => held.End <= time);
            leftHeld.RemoveAll(held => held.End <= time);

            var chord = onset.OrderBy(i => notes[i].NoteNumber).ToList();
            int lowest = notes[chord[0]].NoteNumber;
            int highest = notes[chord[^1]].NoteNumber;

            if (highest - lowest > MaxHandSpan)
            {
                // Too wide for one hand, so it has to be two, cut where the harder half is easiest.
                int cut = BestSplitPoint(notes, chord);
                for (int i = 0; i < chord.Count; i++)
                {
                    hands[chord[i]] = i > cut;
                }
            }
            else
            {
                /* A note starting while the other hand still holds something far away is the common
                   case here — a bass note under a melody that enters half a beat later. Judging it
                   by pitch alone hands both to the same hand and asks for a reach nobody has. */
                int spanIfRight = SpanWith(rightHeld, lowest, highest);
                int spanIfLeft = SpanWith(leftHeld, lowest, highest);
                bool rightReaches = spanIfRight <= MaxHandSpan;
                bool leftReaches = spanIfLeft <= MaxHandSpan;

                float centre = (lowest + highest) / 2f;
                bool isRight;

                if (rightReaches != leftReaches)
                {
                    isRight = rightReaches;
                }
                else if (!rightReaches)
                {
                    /* Neither hand reaches, which happens under a pedalled chord. Comparing the
                       resulting spans just follows whichever hand happens to hold less and makes the
                       colours flicker, so fall back to which hand this register belongs to. */
                    isRight = Math.Abs(centre - rightAnchor) <= Math.Abs(centre - leftAnchor);
                }
                else if (lastHandOfFigure.TryGetValue(lowest, out bool previousHand))
                {
                    isRight = previousHand;
                }
                else
                {
                    isRight = Math.Abs(centre - rightAnchor) <= Math.Abs(centre - leftAnchor);
                }

                lastHandOfFigure[lowest] = isRight;

                foreach (var i in chord)
                {
                    hands[i] = isRight;
                }
            }

            foreach (var i in chord)
            {
                var held = hands[i] ? rightHeld : leftHeld;
                held.Add((notes[i].NoteNumber, notes[i].EndTime));

                // Keeping every ringing note would let one pedalled bass pin a hand for a whole page.
                if (held.Count > MaxHeldPerHand)
                {
                    held.RemoveAt(0);
                }
            }

            UpdateAnchor(notes, chord, hands, isRightHand: true, ref rightAnchor);
            UpdateAnchor(notes, chord, hands, isRightHand: false, ref leftAnchor);
        }

        return hands.ToList();
    }

    /// <summary>Interval a hand would have to cover to add this chord to what it already holds.</summary>
    private static int SpanWith(List<(int Pitch, long End)> held, int lowest, int highest)
    {
        foreach (var (pitch, _) in held)
        {
            lowest = Math.Min(lowest, pitch);
            highest = Math.Max(highest, pitch);
        }

        return highest - lowest;
    }

    /// <summary>
    /// Index after which the chord is handed to the right hand. A rolled or pedalled chord can be
    /// too wide for any clean cut, so the cut that leaves the harder half smallest is taken rather
    /// than giving up and dropping everything but the bottom note into one hand.
    /// </summary>
    private static int BestSplitPoint(IReadOnlyList<Note> notes, List<int> chord)
    {
        int best = 0;
        int bestWorstHalf = int.MaxValue;
        int bestGap = -1;

        for (int i = 0; i < chord.Count - 1; i++)
        {
            int lowSpan = notes[chord[i]].NoteNumber - notes[chord[0]].NoteNumber;
            int highSpan = notes[chord[^1]].NoteNumber - notes[chord[i + 1]].NoteNumber;
            int worstHalf = Math.Max(lowSpan, highSpan);
            int gap = notes[chord[i + 1]].NoteNumber - notes[chord[i]].NoteNumber;

            if (worstHalf < bestWorstHalf || (worstHalf == bestWorstHalf && gap > bestGap))
            {
                bestWorstHalf = worstHalf;
                bestGap = gap;
                best = i;
            }
        }

        return best;
    }

    private static void UpdateAnchor(IReadOnlyList<Note> notes, List<int> chord, bool[] hands,
        bool isRightHand, ref float anchor)
    {
        var assigned = chord.Where(i => hands[i] == isRightHand).ToList();
        if (assigned.Count == 0)
        {
            return;
        }

        float mean = (float)assigned.Average(i => (int)notes[i].NoteNumber);
        anchor = anchor * (1 - AnchorFollow) + mean * AnchorFollow;
    }

    /// <summary>
    /// Falls back to splitting the register in two. The boundary is the midpoint between the two
    /// pitch clusters rather than a fixed middle C, so pieces written high or low still separate.
    /// </summary>
    private static List<bool> SplitByPitch(IReadOnlyList<Note> notes)
    {
        var pitches = notes.Select(note => (float)note.NoteNumber).ToList();
        float min = pitches.Min();
        float max = pitches.Max();

        if (max - min < MinimumMeanPitchGap)
        {
            return notes.Select(_ => true).ToList();
        }

        // 1D k-means with two centroids seeded at the extremes.
        float low = min;
        float high = max;
        for (int iteration = 0; iteration < 20; iteration++)
        {
            float lowSum = 0, highSum = 0;
            int lowCount = 0, highCount = 0;

            foreach (var pitch in pitches)
            {
                if (Math.Abs(pitch - low) <= Math.Abs(pitch - high))
                {
                    lowSum += pitch;
                    lowCount++;
                }
                else
                {
                    highSum += pitch;
                    highCount++;
                }
            }

            if (lowCount == 0 || highCount == 0)
            {
                break;
            }

            float newLow = lowSum / lowCount;
            float newHigh = highSum / highCount;

            if (Math.Abs(newLow - low) < 0.01f && Math.Abs(newHigh - high) < 0.01f)
            {
                low = newLow;
                high = newHigh;
                break;
            }

            low = newLow;
            high = newHigh;
        }

        float boundary = (low + high) / 2f;
        return pitches.Select(pitch => pitch >= boundary).ToList();
    }
}
