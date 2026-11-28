using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

public sealed record HandSplitResult(List<bool> IsRightHand, List<bool> IsAssisted);

/// <summary>
/// Guesses which notes belong to the right hand so a file is usable without hand-editing it first.
/// Whatever it produces is only a starting point — edit mode still overrides it, and a saved
/// hands file always wins.
/// </summary>
public static class HandSplitter
{
    /// <summary>Two voices whose registers overlap this closely are not a hand separation.</summary>
    private const float MinimumMeanPitchGap = 4f;

    /// <summary>Widest interval one hand is asked to cover without assistance.</summary>
    public const int MaxHandSpan = 12;

    /// <summary>
    /// Smallest gap inside a chord that can be two voices rather than one hand's harmony. Thirds,
    /// fourths and fifths are shapes a hand plays; a fifth or more of empty space between two groups
    /// of notes, with a hand already sitting either side of it, is two hands meeting in the middle.
    /// </summary>
    private const int TwoVoiceGap = 7;

    /// <summary>Paths retained after every onset, enough to look ahead without exponential growth.</summary>
    private const int BeamWidth = 96;

    /// <summary>Physical impossibility must dominate movement and colour-stability preferences.</summary>
    private const double InvalidHandPositionCost = 1_000_000;

    private const double FigureHandChangeCost = 24;
    private const double SmallGapSplitCost = 30;

    private readonly record struct HeldNote(int Pitch, long End, bool IsRightHand);

    private sealed record SplitState(
        double Cost,
        IReadOnlyList<HeldNote> HeldNotes,
        float LeftPosition,
        float RightPosition,
        sbyte[] LastHandByPitch,
        SplitState Previous,
        int LeftNoteCount);

    public static List<bool> Split(IReadOnlyList<Note> notes, IReadOnlyList<int> noteTracks) =>
        SplitPracticedNotes(notes, noteTracks, isLeftOut: null);

    /// <summary>
    /// Separates the playable notes and marks the few inner notes a two-hand arrangement cannot
    /// physically cover. Assisted notes keep sounding as the MIDI's accompaniment.
    /// </summary>
    public static HandSplitResult SplitPlayable(IReadOnlyList<Note> notes, IReadOnlyList<int> noteTracks)
    {
        // Nobody plays the assisted notes, so they must not pull a hand towards them.
        var isAssisted = AssistedNotes.Find(notes);
        var hands = SplitPracticedNotes(notes, noteTracks, isAssisted);
        DrawWithNearerHand(notes, hands, isAssisted);
        return new HandSplitResult(hands, isAssisted);
    }

    /// <summary>An assisted note is still drawn in a hand's colour: the hand with the nearer key at that onset.</summary>
    private static void DrawWithNearerHand(IReadOnlyList<Note> notes, List<bool> hands, IReadOnlyList<bool> isAssisted)
    {
        foreach (var onset in Enumerable.Range(0, notes.Count).GroupBy(index => notes[index].Time))
        {
            var played = onset.Where(index => !isAssisted[index] && MidiChannels.IsPractice(notes[index].Channel)).ToList();
            foreach (int index in onset.Where(index => isAssisted[index]))
            {
                int pitch = notes[index].NoteNumber;
                int Distance(bool isRight) => played.Where(other => hands[other] == isRight)
                    .Select(other => Math.Abs(notes[other].NoteNumber - pitch))
                    .DefaultIfEmpty(int.MaxValue).Min();
                hands[index] = Distance(isRight: true) < Distance(isRight: false);
            }
        }
    }

    private static List<bool> SplitPracticedNotes(IReadOnlyList<Note> notes, IReadOnlyList<int> noteTracks,
        IReadOnlyList<bool>? isLeftOut)
    {
        var hands = Enumerable.Repeat(true, notes.Count).ToList();

        /* The selected parts are what one player has chosen to perform. Keeping MIDI channels apart
           would turn a left-hand channel and a right-hand channel into two separate players. */
        var practiceIndices = new List<int>();
        for (int i = 0; i < notes.Count; i++)
        {
            /* Only the part being practised gets hands. Backing instruments are drawn as backing,
               and splitting them would drag the hand centres somewhere the piano is never played. */
            if (!MidiChannels.IsPractice(notes[i].Channel) || isLeftOut?[i] == true)
            {
                continue;
            }

            practiceIndices.Add(i);
        }

        if (practiceIndices.Count == 0)
        {
            return hands;
        }

        var practiceNotes = practiceIndices.Select(i => notes[i]).ToList();

        // A part that fits under one hand is one hand, however its notes happen to cluster.
        int range = practiceNotes.Max(note => (int)note.NoteNumber)
                    - practiceNotes.Min(note => (int)note.NoteNumber);
        if (range <= MaxHandSpan)
        {
            return hands;
        }

        var practiceTracks = noteTracks.Count == notes.Count
            ? practiceIndices.Select(i => noteTracks[i]).ToList()
            : [];

        var split = SplitByGroup(practiceNotes, practiceTracks)
                    ?? SplitByVoiceLeading(practiceNotes);

        for (int i = 0; i < practiceIndices.Count; i++)
        {
            hands[practiceIndices[i]] = split[i];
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
    /// Searches through complete hand paths instead of committing at each onset. Keeping several
    /// paths lets a middle note move to the hand that leaves the other one free for what follows.
    /// Held notes, hand movement, crossings and figure stability all contribute to the path cost.
    /// </summary>
    private static List<bool> SplitByVoiceLeading(IReadOnlyList<Note> notes)
    {
        var seed = SplitByPitch(notes);

        var rightSeed = notes.Where((_, i) => seed[i]).Select(n => (float)n.NoteNumber).ToList();
        var leftSeed = notes.Where((_, i) => !seed[i]).Select(n => (float)n.NoteNumber).ToList();

        // A piece that never needs two hands keeps the register split, which already answered that.
        if (leftSeed.Count == 0 || rightSeed.Count == 0)
        {
            return seed;
        }

        var byOnset = Enumerable.Range(0, notes.Count)
            .GroupBy(i => notes[i].Time)
            .OrderBy(group => group.Key)
            .Select(group => group.OrderBy(i => notes[i].NoteNumber).ToList())
            .ToList();

        var states = new List<SplitState>
        {
            new(0, [], leftSeed.Average(), rightSeed.Average(), new sbyte[128], null!, 0),
        };

        foreach (var chord in byOnset)
        {
            long time = notes[chord[0]].Time;
            var nextStates = new List<SplitState>();
            var candidateLeftCounts = CandidateLeftCounts(notes, chord);

            foreach (var state in states)
            {
                var heldNotes = state.HeldNotes.Where(held => held.End > time).ToList();

                foreach (int leftCount in candidateLeftCounts)
                {
                    nextStates.Add(ExtendState(notes, chord, state, heldNotes, leftCount));
                }
            }

            states = nextStates
                .OrderBy(state => state.Cost)
                .Take(BeamWidth)
                .ToList();
        }

        var best = states[0];
        var hands = new bool[notes.Count];
        for (int onsetIndex = byOnset.Count - 1; onsetIndex >= 0; onsetIndex--)
        {
            var chord = byOnset[onsetIndex];
            for (int noteIndex = 0; noteIndex < chord.Count; noteIndex++)
            {
                hands[chord[noteIndex]] = noteIndex >= best.LeftNoteCount;
            }

            best = best.Previous;
        }

        return hands.ToList();
    }

    /// <summary>
    /// Hands do not cross inside one strike, so every candidate is one cut through its sorted notes.
    /// Reject a cut that over-stretches a hand when a playable one exists. If the MIDI's chord is
    /// impossible under every cut, retain only those with the smallest worst reach.
    /// </summary>
    private static List<int> CandidateLeftCounts(IReadOnlyList<Note> notes, List<int> chord)
    {
        var candidates = Enumerable.Range(0, chord.Count + 1)
            .Where(leftCount => leftCount == 0 || leftCount == chord.Count ||
                                notes[chord[leftCount - 1]].NoteNumber != notes[chord[leftCount]].NoteNumber)
            .Select(leftCount => (LeftCount: leftCount, WorstSpan: Math.Max(
                SpanOf(notes, chord.Take(leftCount)),
                SpanOf(notes, chord.Skip(leftCount)))))
            .ToList();

        int bestWorstSpan = candidates.Min(candidate => candidate.WorstSpan);
        int allowedSpan = bestWorstSpan <= MaxHandSpan ? MaxHandSpan : bestWorstSpan;

        return candidates
            .Where(candidate => candidate.WorstSpan <= allowedSpan)
            .Select(candidate => candidate.LeftCount)
            .ToList();
    }

    private static int SpanOf(IReadOnlyList<Note> notes, IEnumerable<int> indices)
    {
        var pitches = indices.Select(index => (int)notes[index].NoteNumber).ToList();
        return pitches.Count > 1 ? pitches[^1] - pitches[0] : 0;
    }

    private static SplitState ExtendState(IReadOnlyList<Note> notes, List<int> chord,
        SplitState previous, List<HeldNote> heldNotes, int leftCount)
    {
        var nextHeld = new List<HeldNote>(heldNotes);
        var leftPitches = heldNotes.Where(note => !note.IsRightHand).Select(note => note.Pitch).ToList();
        var rightPitches = heldNotes.Where(note => note.IsRightHand).Select(note => note.Pitch).ToList();
        var newLeft = new List<int>();
        var newRight = new List<int>();
        var lastHandByPitch = (sbyte[])previous.LastHandByPitch.Clone();
        double cost = previous.Cost;

        for (int noteIndex = 0; noteIndex < chord.Count; noteIndex++)
        {
            var note = notes[chord[noteIndex]];
            bool isRightHand = noteIndex >= leftCount;
            var pitches = isRightHand ? rightPitches : leftPitches;
            var newPitches = isRightHand ? newRight : newLeft;
            sbyte hand = isRightHand ? (sbyte)2 : (sbyte)1;

            pitches.Add(note.NoteNumber);
            newPitches.Add(note.NoteNumber);
            nextHeld.Add(new HeldNote(note.NoteNumber, note.EndTime, isRightHand));

            if (lastHandByPitch[note.NoteNumber] != 0 && lastHandByPitch[note.NoteNumber] != hand)
            {
                cost += FigureHandChangeCost;
            }
            lastHandByPitch[note.NoteNumber] = hand;
        }

        cost += HandSpanCost(leftPitches);
        cost += HandSpanCost(rightPitches);
        cost += CrossingCost(leftPitches, rightPitches);

        float leftPosition = previous.LeftPosition;
        if (newLeft.Count > 0)
        {
            float newPosition = (float)newLeft.Average();
            cost += Math.Pow(newPosition - previous.LeftPosition, 2);
            leftPosition = newPosition;
        }

        float rightPosition = previous.RightPosition;
        if (newRight.Count > 0)
        {
            float newPosition = (float)newRight.Average();
            cost += Math.Pow(newPosition - previous.RightPosition, 2);
            rightPosition = newPosition;
        }

        if (leftCount > 0 && leftCount < chord.Count)
        {
            int gap = notes[chord[leftCount]].NoteNumber - notes[chord[leftCount - 1]].NoteNumber;
            if (gap < TwoVoiceGap)
            {
                cost += (TwoVoiceGap - gap) * SmallGapSplitCost;
            }
        }

        return new SplitState(cost, nextHeld, leftPosition, rightPosition, lastHandByPitch,
            previous, leftCount);
    }

    private static double HandSpanCost(List<int> pitches)
    {
        if (pitches.Count < 2)
        {
            return 0;
        }

        int excess = pitches.Max() - pitches.Min() - MaxHandSpan;
        return excess > 0 ? InvalidHandPositionCost * excess * excess : 0;
    }

    private static double CrossingCost(List<int> leftPitches, List<int> rightPitches)
    {
        if (leftPitches.Count == 0 || rightPitches.Count == 0)
        {
            return 0;
        }

        int crossing = leftPitches.Max() - rightPitches.Min();
        return crossing > 0 ? InvalidHandPositionCost * crossing * crossing : 0;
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
