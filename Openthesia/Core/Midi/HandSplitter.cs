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

    /// <summary>
    /// Smallest gap inside a chord that can be two voices rather than one hand's harmony. Thirds,
    /// fourths and fifths are shapes a hand plays; a fifth or more of empty space between two groups
    /// of notes, with a hand already sitting either side of it, is two hands meeting in the middle.
    /// </summary>
    private const int TwoVoiceGap = 7;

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

        /* Where each hand last actually played. The anchors are seeded from the whole piece, so a
           piece that opens far from its own average starts with both of them in the wrong place —
           this one opens with the left hand a fifth above its seeded centre. What a hand has just
           played is better evidence of where it is than an average of the page. */
        float? leftLast = null;
        float? rightLast = null;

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
            else if (TrySplitTwoVoices(notes, chord, hands, leftHeld, rightHeld,
                         leftLast ?? leftAnchor, rightLast ?? rightAnchor))
            {
                // Two voices meeting inside one hand's reach, each already assigned to its own hand.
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
                    isRight = IsNearerRight(centre, leftLast ?? leftAnchor, rightLast ?? rightAnchor);
                }
                else if (lastHandOfFigure.TryGetValue(lowest, out bool previousHand))
                {
                    isRight = previousHand;
                }
                else
                {
                    isRight = IsNearerRight(centre, leftLast ?? leftAnchor, rightLast ?? rightAnchor);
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
            UpdateLast(notes, chord, hands, isRightHand: true, ref rightLast);
            UpdateLast(notes, chord, hands, isRightHand: false, ref leftLast);
        }

        return hands.ToList();
    }

    /// <summary>
    /// Splits a chord narrow enough for one hand when it is really two voices meeting in the middle.
    ///
    /// Without this, a chord inside one hand's reach went to one hand whole, so an accompaniment note
    /// and a melody note a sixth apart were played by the same hand while the notes either side of
    /// them stayed in different ones. On a piece written as a single track that is most of the piece:
    /// the file the check was tuned against had the left hand asked to span three octaves at once.
    ///
    /// Only two things make it a split: a gap inside the chord too wide to be one hand's harmony, and
    /// the two hands already sitting either side of that gap.
    /// </summary>
    private static bool TrySplitTwoVoices(IReadOnlyList<Note> notes, List<int> chord, bool[] hands,
        List<(int Pitch, long End)> leftHeld, List<(int Pitch, long End)> rightHeld,
        float leftAnchor, float rightAnchor)
    {
        if (chord.Count < 2)
        {
            return false;
        }

        int cut = -1;
        int widestGap = 0;
        for (int i = 0; i < chord.Count - 1; i++)
        {
            int gap = notes[chord[i + 1]].NoteNumber - notes[chord[i]].NoteNumber;
            if (gap > widestGap)
            {
                widestGap = gap;
                cut = i;
            }
        }

        if (widestGap < TwoVoiceGap)
        {
            return false; // a shape one hand plays, not two voices
        }

        float lowerCentre = (float)chord.Take(cut + 1).Average(i => (int)notes[i].NoteNumber);
        float upperCentre = (float)chord.Skip(cut + 1).Average(i => (int)notes[i].NoteNumber);

        bool eachBelongsToItsOwnHand =
            Math.Abs(lowerCentre - leftAnchor) < Math.Abs(lowerCentre - rightAnchor) &&
            Math.Abs(upperCentre - rightAnchor) < Math.Abs(upperCentre - leftAnchor);
        if (!eachBelongsToItsOwnHand)
        {
            return false;
        }

        int lowest = notes[chord[0]].NoteNumber;
        int highest = notes[chord[^1]].NoteNumber;
        if (SpanWith(leftHeld, lowest, notes[chord[cut]].NoteNumber) > MaxHandSpan ||
            SpanWith(rightHeld, notes[chord[cut + 1]].NoteNumber, highest) > MaxHandSpan)
        {
            return false; // one of the hands could not hold its half along with what it already has
        }

        for (int i = 0; i < chord.Count; i++)
        {
            hands[chord[i]] = i > cut;
        }

        return true;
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

    private static bool IsNearerRight(float pitch, float leftAt, float rightAt) =>
        Math.Abs(pitch - rightAt) <= Math.Abs(pitch - leftAt);

    /// <summary>Where a hand played this onset, kept only if it played at all.</summary>
    private static void UpdateLast(IReadOnlyList<Note> notes, List<int> chord, bool[] hands,
        bool isRightHand, ref float? last)
    {
        var assigned = chord.Where(i => hands[i] == isRightHand).ToList();
        if (assigned.Count > 0)
        {
            last = (float)assigned.Average(i => (int)notes[i].NoteNumber);
        }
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
