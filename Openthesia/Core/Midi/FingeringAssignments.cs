using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>
/// Creates a practical first-pass fingering for the notes one hand is asked to play. Each hand is read as a
/// chain of moments (the notes struck together); every moment has a few possible fingerings, and the chain
/// with the lowest total cost wins (Viterbi search). Costs follow Parncutt et al. (1997): stretches beyond a
/// finger pair's comfortable span, crossings that do not pass the thumb, one finger on two keys in a row,
/// the thumb on black keys and the weak fourth finger.
/// </summary>
public static class FingeringAssignments
{
    private const int MaxFinger = 5;

    /// <summary>Moving the whole hand: always possible, never free.</summary>
    private const double ShiftCost = 5;

    /// <summary>A jump that also passes the thumb is harder than a plain jump.</summary>
    private const double ThumbPassShiftCost = ShiftCost + 1;

    /// <summary>A crossing that skips the thumb, e.g. the little finger over the middle finger.</summary>
    private const double WrongOrderShiftCost = ShiftCost + 4;

    /// <summary>One finger on two different keys in a row is a jump that also breaks the legato.</summary>
    private const double SameFingerCost = WrongOrderShiftCost;

    /// <summary>Thumb passes reach about a fifth; a wider "pass" is a jump landing on the wrong side.</summary>
    private const int WidestThumbPass = 7;

    private const double RepeatedKeyChangeCost = 3;
    private const double ThumbPassCost = 3;

    /// <summary>The index finger crossing the thumb is weaker than the middle finger doing it.</summary>
    private const double IndexThumbPassCost = 1;
    private const double WeakFingerCost = 0.5;
    private const double ThumbOnBlackCost = 1;
    private const double Unplayable = 100;

    /// <summary>
    /// Spans in semitones from the lower-numbered to the higher-numbered finger of a pair, measured towards
    /// the little finger (up for the right hand, down for the left): MinPrac, MinComf, MinRel, MaxRel,
    /// MaxComf, MaxPrac. Negative spans are the thumb passing under or a finger crossing over it.
    /// </summary>
    private static readonly int[,][] Spans = BuildSpans();

    private static readonly bool[] IsBlackPitchClass = [false, true, false, true, false, false, true, false, true, false, true, false];

    public static List<int> Assign(IReadOnlyList<Note> notes, IReadOnlyList<bool> isRightHand,
        IReadOnlyList<bool>? isAssisted = null)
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

        AssignHand(notes, fingers, isRightHand, isAssisted, isRightHand: false);
        AssignHand(notes, fingers, isRightHand, isAssisted, isRightHand: true);

        return fingers;
    }

    private static void AssignHand(IReadOnlyList<Note> notes, List<int> fingers, IReadOnlyList<bool> hands,
        IReadOnlyList<bool>? isAssisted, bool isRightHand)
    {
        var moments = Enumerable.Range(0, notes.Count)
            .Where(index => hands[index] == isRightHand && (isAssisted == null || !isAssisted[index]))
            .GroupBy(index => notes[index].Time)
            .OrderBy(group => group.Key)
            .Select(group => group.OrderBy(index => notes[index].NoteNumber).ToList())
            .ToList();

        // A moment with more keys than fingers cannot be fingered; it stays blank and splits the chain.
        int start = 0;
        for (int i = 0; i <= moments.Count; i++)
        {
            if (i < moments.Count && moments[i].Count <= MaxFinger)
            {
                continue;
            }

            AssignChain(notes, fingers, moments.GetRange(start, i - start), isRightHand);
            start = i + 1;
        }
    }

    private static void AssignChain(IReadOnlyList<Note> notes, List<int> fingers, List<List<int>> moments,
        bool isRightHand)
    {
        if (moments.Count == 0)
        {
            return;
        }

        var pitches = moments.Select(moment => moment.Select(index => (int)notes[index].NoteNumber).ToArray()).ToList();
        var states = pitches.Select(moment => Fingerings(moment.Length, isRightHand)).ToList();
        var totals = new double[moments.Count][];
        var previousState = new int[moments.Count][];

        totals[0] = states[0].Select(state => ShapeCost(pitches[0], state, isRightHand)).ToArray();
        previousState[0] = new int[states[0].Count];

        for (int m = 1; m < moments.Count; m++)
        {
            totals[m] = new double[states[m].Count];
            previousState[m] = new int[states[m].Count];
            for (int s = 0; s < states[m].Count; s++)
            {
                double shape = ShapeCost(pitches[m], states[m][s], isRightHand);
                double best = double.MaxValue;
                for (int p = 0; p < states[m - 1].Count; p++)
                {
                    double total = totals[m - 1][p] +
                                   MoveCost(pitches[m - 1], states[m - 1][p], pitches[m], states[m][s], isRightHand);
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
            for (int k = 0; k < moments[m].Count; k++)
            {
                fingers[moments[m][k]] = states[m][state][k];
            }

            state = previousState[m][state];
        }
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

    /// <summary>The cost of holding one moment's keys under one fingering.</summary>
    private static double ShapeCost(int[] pitches, int[] fingers, bool isRightHand)
    {
        double cost = 0;
        for (int k = 0; k < pitches.Length; k++)
        {
            cost += FingerCost(pitches[k], fingers[k]);
            for (int j = k + 1; j < pitches.Length; j++)
            {
                cost += SpanCost(fingers[k], pitches[k], fingers[j], pitches[j], isRightHand);
            }
        }

        return cost;
    }

    /// <summary>
    /// The cost of going from one moment to the next: the mean over every pair of a key just played and a
    /// key now struck, so a chord is judged by how well the whole hand position follows on.
    /// </summary>
    private static double MoveCost(int[] fromPitches, int[] fromFingers, int[] toPitches, int[] toFingers,
        bool isRightHand)
    {
        double cost = 0;
        for (int i = 0; i < fromPitches.Length; i++)
        {
            for (int j = 0; j < toPitches.Length; j++)
            {
                cost += StepCost(fromFingers[i], fromPitches[i], toFingers[j], toPitches[j], isRightHand);
            }
        }

        return cost / (fromPitches.Length * toPitches.Length);
    }

    private static double StepCost(int fromFinger, int fromPitch, int toFinger, int toPitch, bool isRightHand)
    {
        if (fromPitch == toPitch)
        {
            return fromFinger == toFinger ? 0 : RepeatedKeyChangeCost;
        }

        if (fromFinger == toFinger)
        {
            return SameFingerCost;
        }

        double cost = BlackKeyContextCost(fromFinger, fromPitch, toPitch) + BlackKeyContextCost(toFinger, toPitch, fromPitch);
        double inHand = SpanCost(fromFinger, fromPitch, toFinger, toPitch, isRightHand);
        return cost + Math.Min(inHand, JumpCost(fromFinger, fromPitch, toFinger, toPitch, isRightHand));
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

        if (span < minPrac || span > maxPrac || (span < 0 && lowFinger != 1))
        {
            return Unplayable;
        }

        bool hasThumb = lowFinger == 1;
        double cost = 2 * (Math.Max(0, minComf - span) + Math.Max(0, span - maxComf));
        cost += (hasThumb ? 1 : 2) * Math.Max(0, span - maxRel);

        // A thumb pass is judged by its own comfort limit, not by how cramped an uncrossed pair would be.
        return span < 0
            ? cost + ThumbPassCost + (highFinger == 2 ? IndexThumbPassCost : 0)
            : cost + (hasThumb ? 2 : 1) * Math.Max(0, minRel - span);
    }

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

        bool isThumbPass = (handStep > 0 ? toFinger == 1 : fromFinger == 1) && distance <= WidestThumbPass;
        return isThumbPass ? ThumbPassShiftCost : WrongOrderShiftCost;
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
        Set(2, 3, 1, 1, 1, 2, 3, 5);
        Set(2, 4, 1, 1, 3, 4, 5, 7);
        Set(2, 5, 2, 2, 5, 6, 8, 10);
        Set(3, 4, 1, 1, 1, 2, 2, 4);
        Set(3, 5, 1, 1, 3, 4, 5, 7);
        Set(4, 5, 1, 1, 1, 2, 3, 5);
        return spans;
    }
}
