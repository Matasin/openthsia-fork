using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>
/// Creates a practical first-pass fingering for the notes one hand is asked to play. Each hand is read as a
/// chain of moments (the keys struck together); every moment has a few possible fingerings, and the chain
/// with the lowest total cost wins (Viterbi search). Costs follow Parncutt et al. (1997): stretches beyond a
/// finger pair's comfortable span, thumb passes, jumps, crossings that do not pass the thumb, one finger on
/// two nearby keys in a row, the thumb on black keys and the weak fourth finger. On top of that the hand
/// keeps a position (it costs to move it), and a finger holding a key cannot play another one.
/// </summary>
public static class FingeringAssignments
{
    /// <summary>Raised whenever the suggestions change, so fingerings saved by an older version are redone.</summary>
    public const int Version = 2;

    private const int MaxFinger = 5;

    /// <summary>Moving the whole hand: always possible, never free.</summary>
    private const double ShiftCost = 5;

    /// <summary>A jump that also passes the thumb is harder than a plain jump.</summary>
    private const double ThumbPassShiftCost = ShiftCost + 1;

    /// <summary>A crossing that skips the thumb, e.g. the little finger over the middle finger.</summary>
    private const double WrongOrderShiftCost = ShiftCost + 4;

    /// <summary>One finger on two nearby keys in a row breaks a melody's legato.</summary>
    private const double SameFingerCost = WrongOrderShiftCost;

    /// <summary>
    /// When a key was let go before a leap, the hand repositions in the gap (a bass on 5 every beat, a thumb
    /// starting a new position), so every jump, the same finger included, costs this much less.
    /// </summary>
    private const double ReleasedJumpDiscount = ShiftCost - 1;

    /// <summary>A step of less than a fourth is still a line, however short the notes are written.</summary>
    private const int ReleasedLeap = 5;

    /// <summary>Beyond an octave the hand jumps anyway, so the same finger may land the next key.</summary>
    private const int SameFingerReach = 12;

    /// <summary>Thumb passes reach about a fifth; a wider "pass" is a jump landing on the wrong side.</summary>
    private const int WidestThumbPass = 7;

    private const double RepeatedKeyChangeCost = 3;

    /// <summary>
    /// A left hand dropping a fifth or more to a single key below the last two moments (a bass under its
    /// chords) takes it with the little finger. A pivot inside a figure (G3 D4 B4 D4) is not a bass.
    /// </summary>
    private const int BassDrop = 7;

    private const double BassFingerCost = 1.5;

    /// <summary>A key played two moments ago (the pivot of a broken chord) keeps its finger.</summary>
    private const double PivotChangeCost = 4;
    private const double ThumbPassCost = 3;

    /// <summary>The index finger crosses the thumb much less easily than the middle finger.</summary>
    private const double IndexThumbPassCost = 2.5;

    /// <summary>The ring finger crosses the thumb a little less easily than the middle finger.</summary>
    private const double RingThumbPassCost = 1;

    /// <summary>A finger on a black key crosses a thumb on a white key easily (F major's B flat on 4).</summary>
    private const double BlackOverWhitePassDiscount = 1.5;

    /// <summary>Per semitone a chord's intervals differ from the gaps between its fingers at rest.</summary>
    private const double ChordShapeCost = 0.5;

    private const double WeakFingerCost = 0.5;
    private const double ThumbOnBlackCost = 1;

    /// <summary>Per semitone the hand's resting position moves between two moments.</summary>
    private const double PositionMoveCost = 0.3;

    private const double HeldFingerCost = 50;
    private const double Unplayable = 100;

    /// <summary>How many moments back a key can still be held and constrain the next fingering.</summary>
    private const int HeldLookback = 8;

    /// <summary>Semitones from the thumb each finger rests over in a five-finger position.</summary>
    private static readonly double[] RestingOffsets = [0, 2, 3.5, 5, 7];

    /// <summary>
    /// Spans in semitones from the lower-numbered to the higher-numbered finger of a pair, measured towards
    /// the little finger (up for the right hand, down for the left): MinPrac, MinComf, MinRel, MaxRel,
    /// MaxComf, MaxPrac. Negative spans are the thumb passing under or a finger crossing over it.
    /// </summary>
    private static readonly int[,][] Spans = BuildSpans();

    private static readonly bool[] IsBlackPitchClass = [false, true, false, true, false, false, true, false, true, false, true, false];

    /// <summary>The distinct keys struck together, low to high, with the notes that strike each.</summary>
    private sealed record Moment(long Time, int[] Pitches, long[] Ends, List<int>[] Notes);

    /// <param name="isAssisted">Notes no hand plays (assisted or backing); they get 0.</param>
    /// <param name="ticksPerQuarterNote">When known, onsets within a 32nd note form one moment.</param>
    public static List<int> Assign(IReadOnlyList<Note> notes, IReadOnlyList<bool> isRightHand,
        IReadOnlyList<bool>? isAssisted = null, int ticksPerQuarterNote = 0)
    {
        if (notes.Count != isRightHand.Count)
        {
            throw new ArgumentException("Every note needs a hand assignment.", nameof(isRightHand));
        }

        if (isAssisted != null && notes.Count != isAssisted.Count)
        {
            throw new ArgumentException("Every note needs an assisted-note assignment.", nameof(isAssisted));
        }

        var fingers = Enumerable.Repeat(0, notes.Count).ToList();
        long window = ticksPerQuarterNote / 8;

        foreach (bool isRight in new[] { false, true })
        {
            var hand = Enumerable.Range(0, notes.Count)
                .Where(index => isRightHand[index] == isRight && (isAssisted == null || !isAssisted[index]))
                .OrderBy(index => notes[index].Time)
                .ThenBy(index => notes[index].NoteNumber)
                .ToList();
            AssignHand(fingers, Moments(notes, hand, window), isRight, window);
        }

        return fingers;
    }

    private static List<Moment> Moments(IReadOnlyList<Note> notes, List<int> hand, long window)
    {
        var moments = new List<Moment>();
        for (int start = 0; start < hand.Count;)
        {
            long time = notes[hand[start]].Time;
            int end = start;
            while (end < hand.Count && notes[hand[end]].Time - time <= window)
            {
                end++;
            }

            var keys = hand.GetRange(start, end - start)
                .GroupBy(index => (int)notes[index].NoteNumber)
                .OrderBy(key => key.Key)
                .ToList();
            moments.Add(new Moment(time, keys.Select(key => key.Key).ToArray(),
                keys.Select(key => key.Max(index => notes[index].EndTime)).ToArray(),
                keys.Select(key => key.ToList()).ToArray()));
            start = end;
        }

        return moments;
    }

    private static void AssignHand(List<int> fingers, List<Moment> moments, bool isRightHand, long window)
    {
        // A moment with more keys than fingers cannot be fingered; it stays blank and splits the chain.
        int start = 0;
        for (int i = 0; i <= moments.Count; i++)
        {
            if (i < moments.Count && moments[i].Pitches.Length <= MaxFinger)
            {
                continue;
            }

            AssignChain(fingers, moments.GetRange(start, i - start), isRightHand, window);
            start = i + 1;
        }
    }

    private static void AssignChain(List<int> fingers, List<Moment> moments, bool isRightHand, long window)
    {
        if (moments.Count == 0)
        {
            return;
        }

        var states = moments.Select(moment => Fingerings(moment.Pitches.Length, isRightHand)).ToList();
        var totals = new double[moments.Count][];
        var previousState = new int[moments.Count][];

        totals[0] = states[0].Select(state => ShapeCost(moments[0].Pitches, state, isRightHand)).ToArray();
        previousState[0] = new int[states[0].Count];

        for (int m = 1; m < moments.Count; m++)
        {
            var from = moments[m - 1];
            var to = moments[m];
            var isHeld = from.Ends.Select(end => end > to.Time + window).ToArray();
            var isReleased = from.Ends.Select(end => to.Time - end >= Math.Max(1, 2 * window)).ToArray();
            var olderHeld = OlderHeldKeys(moments, m, window);

            totals[m] = new double[states[m].Count];
            previousState[m] = new int[states[m].Count];
            for (int s = 0; s < states[m].Count; s++)
            {
                var toFingers = states[m][s];
                double shape = ShapeCost(to.Pitches, toFingers, isRightHand) +
                               (!isRightHand && IsBassDrop(moments, m) && toFingers[0] != MaxFinger ? BassFingerCost : 0);
                double best = double.MaxValue;
                for (int p = 0; p < states[m - 1].Count; p++)
                {
                    var fromFingers = states[m - 1][p];
                    double total = totals[m - 1][p] +
                                   MoveCost(from.Pitches, fromFingers, isHeld, isReleased, to.Pitches, toFingers,
                                       isRightHand) +
                                   PivotCost(moments, states, previousState, m, p, toFingers) +
                                   PositionCost(from.Pitches, fromFingers, to.Pitches, toFingers, isRightHand) +
                                   OlderHeldCost(moments, states, previousState, olderHeld, m, p, to.Pitches,
                                       toFingers, isRightHand);
                    if (total < best)
                    {
                        best = total;
                        previousState[m][s] = p;
                    }
                }

                totals[m][s] = best + shape;
            }
        }

        int state = Array.IndexOf(totals[^1], totals[^1].Min());
        for (int m = moments.Count - 1; m >= 0; m--)
        {
            for (int k = 0; k < moments[m].Pitches.Length; k++)
            {
                foreach (int note in moments[m].Notes[k])
                {
                    fingers[note] = states[m][state][k];
                }
            }

            state = previousState[m][state];
        }
    }

    private static bool IsBassDrop(List<Moment> moments, int m)
    {
        var to = moments[m];
        return to.Pitches.Length == 1 && moments[m - 1].Pitches[0] - to.Pitches[0] >= BassDrop &&
               (m < 2 || moments[m - 2].Pitches[0] > to.Pitches[0]);
    }

    /// <summary>Keys struck two or more moments ago that are still down when moment <paramref name="m"/> starts.</summary>
    private static List<(int Moment, int Key)> OlderHeldKeys(List<Moment> moments, int m, long window)
    {
        var held = new List<(int, int)>();
        for (int j = m - 2; j >= Math.Max(0, m - HeldLookback); j--)
        {
            for (int k = 0; k < moments[j].Pitches.Length; k++)
            {
                if (moments[j].Ends[k] > moments[m].Time + window)
                {
                    held.Add((j, k));
                }
            }
        }

        return held;
    }

    /// <summary>
    /// The cost of the keys still held from older moments, read along the best path that ends in state
    /// <paramref name="p"/> of the previous moment. This keeps the search first-order and fast.
    /// </summary>
    private static double OlderHeldCost(List<Moment> moments, List<List<int[]>> states, int[][] previousState,
        List<(int Moment, int Key)> olderHeld, int m, int p, int[] toPitches, int[] toFingers, bool isRightHand)
    {
        if (olderHeld.Count == 0)
        {
            return 0;
        }

        double cost = 0;
        int j = m - 1, state = p;
        foreach (var (moment, key) in olderHeld)
        {
            while (j > moment)
            {
                state = previousState[j][state];
                j--;
            }

            int heldFinger = states[moment][state][key];
            int heldPitch = moments[moment].Pitches[key];
            for (int n = 0; n < toPitches.Length; n++)
            {
                cost += HeldCost(heldFinger, heldPitch, toFingers[n], toPitches[n], isRightHand);
            }
        }

        return cost;
    }

    /// <summary>A key struck again one moment later (C G E G, G D B D) should stay under the same finger.</summary>
    private static double PivotCost(List<Moment> moments, List<List<int[]>> states, int[][] previousState, int m,
        int p, int[] toFingers)
    {
        if (m < 2)
        {
            return 0;
        }

        var pivot = moments[m - 2];
        var pivotFingers = states[m - 2][previousState[m - 1][p]];
        var to = moments[m];
        double cost = 0;
        for (int k = 0; k < pivot.Pitches.Length; k++)
        {
            int n = Array.IndexOf(to.Pitches, pivot.Pitches[k]);
            if (n >= 0 && toFingers[n] != pivotFingers[k])
            {
                cost += PivotChangeCost;
            }
        }

        return cost;
    }

    /// <summary>
    /// Every way to finger a moment of <paramref name="count"/> keys (ordered low to high) with distinct
    /// fingers in hand order: the right hand's fingers rise with pitch, the left hand's fall.
    /// </summary>
    private static List<int[]> Fingerings(int count, bool isRightHand)
    {
        var result = new List<int[]>();
        for (int mask = 1; mask < 1 << MaxFinger; mask++)
        {
            if (System.Numerics.BitOperations.PopCount((uint)mask) != count)
            {
                continue;
            }

            var chosen = Enumerable.Range(1, MaxFinger).Where(finger => (mask & (1 << (finger - 1))) != 0);
            result.Add((isRightHand ? chosen : chosen.Reverse()).ToArray());
        }

        return result;
    }

    /// <summary>
    /// The cost of holding one moment's keys under one fingering. A chord also pays when its fingers sit
    /// closer or wider than its keys, so a triad spreads over 1-3-5 rather than bunching on 1-2-3.
    /// </summary>
    private static double ShapeCost(int[] pitches, int[] fingers, bool isRightHand)
    {
        double cost = 0;
        for (int k = 0; k < pitches.Length; k++)
        {
            cost += FingerCost(pitches[k], fingers[k]);
            if (k > 0)
            {
                double restingGap = Math.Abs(RestingOffsets[fingers[k] - 1] - RestingOffsets[fingers[k - 1] - 1]);
                cost += ChordShapeCost * Math.Abs(pitches[k] - pitches[k - 1] - restingGap);
            }

            for (int j = k + 1; j < pitches.Length; j++)
            {
                cost += SpanCost(fingers[k], pitches[k], fingers[j], pitches[j], isRightHand);
            }
        }

        return cost;
    }

    /// <summary>
    /// The cost of going from one moment to the next: the mean over every pair of a key just played and a
    /// key now struck, so a chord is judged by how well the whole hand position follows on. A key still held
    /// pins the hand: it allows no jump and its finger is not free.
    /// </summary>
    private static double MoveCost(int[] fromPitches, int[] fromFingers, bool[] isHeld, bool[] isReleased,
        int[] toPitches, int[] toFingers, bool isRightHand)
    {
        bool isChordMove = fromPitches.Length > 1 || toPitches.Length > 1;
        double cost = 0;
        for (int i = 0; i < fromPitches.Length; i++)
        {
            for (int j = 0; j < toPitches.Length; j++)
            {
                cost += isHeld[i]
                    ? HeldCost(fromFingers[i], fromPitches[i], toFingers[j], toPitches[j], isRightHand)
                    : StepCost(fromFingers[i], fromPitches[i], toFingers[j], toPitches[j], isRightHand, isChordMove,
                        isReleased[i]);
            }
        }

        return cost / (fromPitches.Length * toPitches.Length);
    }

    /// <summary>The hand rests where its thumb would sit; moving that spot costs per semitone.</summary>
    private static double PositionCost(int[] fromPitches, int[] fromFingers, int[] toPitches, int[] toFingers,
        bool isRightHand) =>
        PositionMoveCost * Math.Abs(ThumbPosition(toPitches, toFingers, isRightHand) -
                                    ThumbPosition(fromPitches, fromFingers, isRightHand));

    private static double ThumbPosition(int[] pitches, int[] fingers, bool isRightHand)
    {
        double sum = 0;
        for (int k = 0; k < pitches.Length; k++)
        {
            double offset = RestingOffsets[fingers[k] - 1];
            sum += isRightHand ? pitches[k] - offset : pitches[k] + offset;
        }

        return sum / pitches.Length;
    }

    private static double HeldCost(int heldFinger, int heldPitch, int toFinger, int toPitch, bool isRightHand)
    {
        if (heldPitch == toPitch)
        {
            return heldFinger == toFinger ? 0 : RepeatedKeyChangeCost;
        }

        return heldFinger == toFinger
            ? HeldFingerCost
            : SpanCost(heldFinger, heldPitch, toFinger, toPitch, isRightHand);
    }

    /// <param name="isChordMove">Chords move as a block and cannot be legato: the same finger is only a jump.</param>
    /// <param name="isReleased">The key was let go a 16th note or more before the next one is struck.</param>
    private static double StepCost(int fromFinger, int fromPitch, int toFinger, int toPitch, bool isRightHand,
        bool isChordMove, bool isReleased)
    {
        if (fromPitch == toPitch)
        {
            return fromFinger == toFinger ? 0 : RepeatedKeyChangeCost;
        }

        int distance = Math.Abs(toPitch - fromPitch);
        double discount = isReleased && distance >= ReleasedLeap ? ReleasedJumpDiscount : 0;
        if (fromFinger == toFinger)
        {
            bool breaksLegato = discount == 0 && !isChordMove && distance <= SameFingerReach;
            return (breaksLegato ? SameFingerCost : ShiftCost) - discount;
        }

        double cost = BlackKeyContextCost(fromFinger, fromPitch, toPitch) + BlackKeyContextCost(toFinger, toPitch, fromPitch);
        double inHand = SpanCost(fromFinger, fromPitch, toFinger, toPitch, isRightHand);
        return cost + Math.Min(inHand, JumpCost(fromFinger, fromPitch, toFinger, toPitch, isRightHand) - discount);
    }

    /// <summary>Parncutt's stretch, small-span and large-span rules plus the thumb passing under or over.</summary>
    private static double SpanCost(int fingerA, int pitchA, int fingerB, int pitchB, bool isRightHand)
    {
        var (lowFinger, lowPitch, highFinger, highPitch) = fingerA < fingerB
            ? (fingerA, pitchA, fingerB, pitchB)
            : (fingerB, pitchB, fingerA, pitchA);
        int span = isRightHand ? highPitch - lowPitch : lowPitch - highPitch;
        var limits = Spans[lowFinger - 1, highFinger - 1];
        int minPrac = limits[0], minComf = limits[1], minRel = limits[2], maxRel = limits[3], maxComf = limits[4], maxPrac = limits[5];

        bool isPass = span < 0;
        if (span < minPrac || span > maxPrac || (isPass && !CanPassThumb(lowFinger, highFinger)))
        {
            return Unplayable;
        }

        bool hasThumb = lowFinger == 1;
        double cost = 2 * (Math.Max(0, minComf - span) + Math.Max(0, span - maxComf));
        cost += (hasThumb ? 1 : 2) * Math.Max(0, span - maxRel);
        if (!isPass)
        {
            return cost + (hasThumb ? 2 : 1) * Math.Max(0, minRel - span);
        }

        // A thumb pass is judged by its own comfort limit, not by how cramped an uncrossed pair would be.
        cost += ThumbPassCost + PassingFingerCost(highFinger);
        return IsBlack(highPitch) && !IsBlack(lowPitch) ? cost - BlackOverWhitePassDiscount : cost;
    }

    private static double PassingFingerCost(int finger) =>
        finger switch { 2 => IndexThumbPassCost, 4 => RingThumbPassCost, _ => 0 };

    /// <summary>Only the index, middle and ring fingers pass over the thumb; the little finger never does.</summary>
    private static bool CanPassThumb(int lowFinger, int highFinger) => lowFinger == 1 && highFinger is 2 or 3 or 4;

    /// <summary>
    /// Moving the hand to the next key. Beyond an octave any finger order works; within it, a finger order
    /// that runs against the pitch is only fine when the thumb passes, and only over a distance it can pass.
    /// </summary>
    private static double JumpCost(int fromFinger, int fromPitch, int toFinger, int toPitch, bool isRightHand)
    {
        int distance = Math.Abs(toPitch - fromPitch);
        int handStep = isRightHand ? toPitch - fromPitch : fromPitch - toPitch;
        bool isCrossing = Math.Sign(handStep) != Math.Sign(toFinger - fromFinger);
        if (distance > 12 || !isCrossing)
        {
            return ShiftCost;
        }

        var (thumb, other) = handStep > 0 ? (toFinger, fromFinger) : (fromFinger, toFinger);
        bool isThumbPass = CanPassThumb(thumb, other) && distance <= WidestThumbPass;
        return isThumbPass ? ThumbPassShiftCost + PassingFingerCost(other) : WrongOrderShiftCost;
    }

    private static double FingerCost(int pitch, int finger) =>
        (finger == 4 ? WeakFingerCost : 0) + (finger == 1 && IsBlack(pitch) ? ThumbOnBlackCost : 0);

    /// <summary>The thumb or little finger on a black key is worse when the neighbouring key is white.</summary>
    private static double BlackKeyContextCost(int finger, int pitch, int neighbourPitch) =>
        (finger == 1 || finger == MaxFinger) && IsBlack(pitch) && !IsBlack(neighbourPitch) ? 1 : 0;

    private static bool IsBlack(int pitch) => IsBlackPitchClass[pitch % 12];

    private static int[,][] BuildSpans()
    {
        var spans = new int[MaxFinger, MaxFinger][];
        void Set(int low, int high, params int[] limits) => spans[low - 1, high - 1] = limits;

        Set(1, 2, -5, -3, 1, 5, 8, 10);
        Set(1, 3, -4, -2, 3, 7, 10, 12);
        Set(1, 4, -3, -1, 5, 9, 12, 14);
        Set(1, 5, -1, 1, 7, 10, 13, 15);
        Set(2, 3, 1, 1, 1, 3, 3, 5); // Parncutt's MaxRel is 2; a minor third on 2-3 is a relaxed shape.
        Set(2, 4, 1, 1, 3, 4, 5, 7);
        Set(2, 5, 2, 2, 5, 7, 8, 10); // Parncutt's MaxRel is 6; a fifth on 5-2 is the relaxed bass shape.
        Set(3, 4, 1, 1, 1, 2, 2, 4);
        Set(3, 5, 1, 1, 3, 4, 5, 7);
        Set(4, 5, 1, 1, 1, 2, 3, 5);
        return spans;
    }
}
