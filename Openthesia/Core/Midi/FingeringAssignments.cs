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
    public const int Version = 7;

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
    /// One finger cannot be on two keys at once: with no gap between them (a written legato), moving it to the
    /// next key is close to unplayable, and so is a crossing that is not a thumb pass.
    /// </summary>
    private const double LegatoSameFingerCost = SameFingerCost + 3;

    /// <summary>
    /// When a key was let go before a leap, the hand repositions in the gap (a bass on 5 every beat, a thumb
    /// starting a new position), so every jump, the same finger included, costs this much less.
    /// </summary>
    private const double ReleasedJumpDiscount = ShiftCost - 1;

    /// <summary>
    /// The right thumb may hop to the next chord position (a chord, or the root under a broken chord every
    /// bar) when its key is already up and the next onset comes no sooner than a dotted 16th (this many
    /// 32nds) later. In a melody or a running 16th figure the same move would break the line.
    /// </summary>
    private const int HopTime = 3;

    private const double ThumbHopCost = 1;

    /// <summary>A hop reaches the neighbouring position (up to a fourth); further is a jump.</summary>
    private const int HopReach = 5;

    /// <summary>A step of less than a fourth is still a line, however short the notes are written.</summary>
    private const int ReleasedLeap = 5;

    /// <summary>A step up to a fourth between a single key and a chord, taken by one finger, is a slide.</summary>
    private const int SlideReach = 5;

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

    /// <summary>How many moments in a row must come back unchanged to count as a repeated passage.</summary>
    private const int RepeatLength = 4;

    /// <summary>Per moment a repeat is fingered differently from most of its occurrences.</summary>
    private const double RepeatDeviationCost = 2;

    /// <summary>A figure heard three times or more (an ostinato) is what the learner memorises; keep it firmer.</summary>
    private const double OstinatoDeviationCost = 3;

    /// <summary>A key played two moments ago (the pivot of a broken chord) keeps its finger.</summary>
    private const double PivotChangeCost = 4;
    private const double ThumbPassCost = 3;

    /// <summary>The index finger crosses the thumb much less easily than the middle finger.</summary>
    private const double IndexThumbPassCost = 2.5;

    /// <summary>The index finger passes the thumb easily up to a major third; per semitone wider it costs this much.</summary>
    private const int WidestEasyIndexPass = 4;
    private const double WideIndexPassCost = 2;

    /// <summary>The ring finger crosses the thumb a little less easily than the middle finger.</summary>
    private const double RingThumbPassCost = 1;

    /// <summary>A finger on a black key crosses a thumb on a white key easily (F major's B flat on 4).</summary>
    private const double BlackOverWhitePassDiscount = 1.5;

    /// <summary>Per semitone a chord's intervals differ from the gaps between its fingers at rest.</summary>
    private const double ChordShapeCost = 0.5;

    private const double WeakFingerCost = 0.5;
    /// <summary>The thumb on a black key in a line; in a chord of black keys it is often unavoidable.</summary>
    private const double ThumbOnBlackCost = 3;

    /// <summary>In a chord, or on a long key the hand is placed on after a rest.</summary>
    private const double ThumbOnBlackInChordCost = 1;

    /// <summary>An octave on two white keys needs a large hand on 1-4; 4 is for black-key octaves.</summary>
    private const double WhiteOctaveRingCost = 2;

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
    /// <param name="manualFingers">Fingers the learner wrote (0 = none); they are kept and the rest fit around them.</param>
    public static List<int> Assign(IReadOnlyList<Note> notes, IReadOnlyList<bool> isRightHand,
        IReadOnlyList<bool>? isAssisted = null, int ticksPerQuarterNote = 0, IReadOnlyList<int>? manualFingers = null)
    {
        if (notes.Count != isRightHand.Count)
        {
            throw new ArgumentException("Every note needs a hand assignment.", nameof(isRightHand));
        }

        if (isAssisted != null && notes.Count != isAssisted.Count)
        {
            throw new ArgumentException("Every note needs an assisted-note assignment.", nameof(isAssisted));
        }

        if (manualFingers != null && notes.Count != manualFingers.Count)
        {
            throw new ArgumentException("Every note needs a manual finger or 0.", nameof(manualFingers));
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
            AssignHand(fingers, Moments(notes, hand, window), isRight, window, manualFingers);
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

    private static void AssignHand(List<int> fingers, List<Moment> moments, bool isRightHand, long window,
        IReadOnlyList<int>? manualFingers)
    {
        // A moment with more keys than fingers cannot be fingered; it stays blank and splits the chain.
        int start = 0;
        for (int i = 0; i <= moments.Count; i++)
        {
            if (i < moments.Count && moments[i].Pitches.Length <= MaxFinger)
            {
                continue;
            }

            AssignChain(fingers, moments.GetRange(start, i - start), isRightHand, window, manualFingers);
            start = i + 1;
        }
    }

    private static void AssignChain(List<int> fingers, List<Moment> moments, bool isRightHand, long window,
        IReadOnlyList<int>? manualFingers)
    {
        if (moments.Count == 0)
        {
            return;
        }

        var states = moments
            .Select(moment => WithManualFingers(Fingerings(moment.Pitches.Length, isRightHand), moment, manualFingers))
            .ToList();
        var (path, _) = Search(moments, states, isRightHand, window, templates: null);
        var earlierWins = RepeatTemplates(moments, path, window, isLaterPreferred: false);
        if (earlierWins != null)
        {
            // On a tie the earlier occurrence (entered from outside) or the later one (entered from the
            // repeat itself) sets the pattern; keep whichever plays more easily overall.
            var earlier = Search(moments, states, isRightHand, window, earlierWins);
            var later = Search(moments, states, isRightHand, window,
                RepeatTemplates(moments, path, window, isLaterPreferred: true));
            path = later.Total < earlier.Total ? later.Path : earlier.Path;
        }

        for (int m = 0; m < moments.Count; m++)
        {
            for (int k = 0; k < moments[m].Pitches.Length; k++)
            {
                foreach (int note in moments[m].Notes[k])
                {
                    fingers[note] = states[m][path[m]][k];
                }
            }
        }
    }

    /// <summary>The cheapest chain of fingerings; <paramref name="templates"/> pulls repeats towards one fingering.</summary>
    private static (int[] Path, double Total) Search(List<Moment> moments, List<List<int[]>> states, bool isRightHand, long window,
        Templates? templates)
    {
        var totals = new double[moments.Count][];
        var previousState = new int[moments.Count][];

        totals[0] = states[0].Select((state, s) => ShapeCost(moments[0].Pitches, state, isRightHand,
                                                       isPlacedFreely: IsLong(moments[0], window)) +
                                                   TemplateCost(templates, 0, s)).ToArray();
        previousState[0] = new int[states[0].Count];

        for (int m = 1; m < moments.Count; m++)
        {
            var from = moments[m - 1];
            var to = moments[m];
            var isHeld = from.Ends.Select(end => end > to.Time + window).ToArray();
            var isReleased = from.Ends.Select(end => to.Time - end >= Math.Max(1, 2 * window)).ToArray();
            var isLegato = from.Ends.Select(end => window > 0 && to.Time - end < window).ToArray();
            bool isUnhurried = window > 0 && to.Time - from.Time >= HopTime * window;

            // A chord or octave let go as a block by the next onset, with time to move, is not legato.
            bool isBlockLifted = from.Pitches.Length > 1 && isUnhurried && from.Ends.All(end => end <= to.Time);
            var isLifted = from.Ends
                .Select(end => isRightHand && isUnhurried && StartsChordPosition(moments, m) && end <= to.Time)
                .ToArray();
            var olderHeld = OlderHeldKeys(moments, m, window);

            totals[m] = new double[states[m].Count];
            previousState[m] = new int[states[m].Count];
            for (int s = 0; s < states[m].Count; s++)
            {
                var toFingers = states[m][s];
                bool isPlacedFreely = isReleased.All(isFree => isFree) && IsLong(to, window);
                double shape = ShapeCost(to.Pitches, toFingers, isRightHand, isPlacedFreely) +
                               TemplateCost(templates, m, s) +
                               (!isRightHand && IsBassDrop(moments, m) && toFingers[0] != MaxFinger ? BassFingerCost : 0);
                double best = double.MaxValue;
                for (int p = 0; p < states[m - 1].Count; p++)
                {
                    var fromFingers = states[m - 1][p];
                    double total = totals[m - 1][p] +
                                   MoveCost(from.Pitches, fromFingers, isHeld, isReleased, isBlockLifted, isLifted,
                                       isLegato, to.Pitches, toFingers, isRightHand) +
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

        var path = new int[moments.Count];
        double cheapest = totals[^1].Min();
        path[^1] = Array.IndexOf(totals[^1], cheapest);
        for (int m = moments.Count - 1; m > 0; m--)
        {
            path[m - 1] = previousState[m][path[m]];
        }

        return (path, cheapest);
    }

    /// <summary>
    /// Only the fingerings that keep the learner's fingers in this moment; all of them when the written fingers
    /// cannot stand together (two keys on one finger, or out of order), so the moment is still fingered.
    /// </summary>
    private static List<int[]> WithManualFingers(List<int[]> fingerings, Moment moment, IReadOnlyList<int>? manualFingers)
    {
        if (manualFingers == null)
        {
            return fingerings;
        }

        var written = moment.Notes
            .Select(key => key.Select(note => manualFingers[note]).FirstOrDefault(finger => finger > 0))
            .ToArray();
        if (written.All(finger => finger == 0))
        {
            return fingerings;
        }

        var kept = fingerings
            .Where(fingering => written.Select((finger, k) => finger == 0 || fingering[k] == finger).All(isKept => isKept))
            .ToList();
        return kept.Count > 0 ? kept : fingerings;
    }

    /// <summary>Whether a key of moment <paramref name="m"/> is still down when the next moment starts.</summary>
    private static bool IsHeldIntoNext(List<Moment> moments, int m, long end, long window) =>
        m + 1 < moments.Count && end > moments[m + 1].Time + window;

    /// <summary>The fingering a repeated moment should get, and what not getting it costs; -1 and 0 elsewhere.</summary>
    private sealed record Templates(int[] State, double[] Cost);

    private static double TemplateCost(Templates? templates, int m, int state) =>
        templates != null && templates.State[m] >= 0 && templates.State[m] != state ? templates.Cost[m] : 0;

    /// <summary>
    /// For every moment inside a passage that comes back (the same keys in the same rhythm for
    /// <see cref="RepeatLength"/> moments), the fingering most of its occurrences got; null when nothing
    /// repeats. A learner who memorised bar 9 should be told the same in bars 13 and 49.
    /// </summary>
    private static Templates? RepeatTemplates(List<Moment> moments, int[] path, long window, bool isLaterPreferred)
    {
        var group = Enumerable.Range(0, moments.Count).ToArray();
        var firstStart = new Dictionary<string, int>();
        for (int m = 0; m + RepeatLength <= moments.Count; m++)
        {
            string signature = string.Join(";", Enumerable.Range(m, RepeatLength).Select(t =>
                $"{string.Join(",", moments[t].Pitches)}@{moments[t].Time - moments[m].Time}" +
                $"~{string.Join("", moments[t].Ends.Select(end => IsHeldIntoNext(moments, t, end, window) ? 1 : 0))}"));
            if (!firstStart.TryGetValue(signature, out int first))
            {
                firstStart[signature] = m;
                continue;
            }

            // The last moment of a repeat stays free: how it is left depends on what follows.
            for (int t = 0; t < RepeatLength - 1; t++)
            {
                group[m + t] = group[first + t];
            }
        }

        var templates = new Templates(Enumerable.Repeat(-1, moments.Count).ToArray(), new double[moments.Count]);
        bool hasRepeats = false;
        foreach (var occurrences in Enumerable.Range(0, moments.Count).GroupBy(m => group[m]).Where(g => g.Count() > 1))
        {
            hasRepeats = true;
            int common = occurrences.GroupBy(m => path[m])
                .OrderByDescending(votes => votes.Count())
                .ThenBy(votes => isLaterPreferred ? -votes.Max() : votes.Min())
                .First().Key;
            double cost = occurrences.Count() > 2 ? OstinatoDeviationCost : RepeatDeviationCost;
            foreach (int m in occurrences)
            {
                templates.State[m] = common;
                templates.Cost[m] = cost;
            }
        }

        return hasRepeats ? templates : null;
    }

    /// <summary>A chord, or a single key under the chord that follows (the root of a broken chord).</summary>
    private static bool StartsChordPosition(List<Moment> moments, int m) =>
        moments[m].Pitches.Length > 1 ||
        (m + 1 < moments.Count && moments[m + 1].Pitches.Length > 1 && moments[m + 1].Pitches[0] > moments[m].Pitches[0]);

    /// <summary>Held a quarter note (eight 32nds) or longer.</summary>
    private static bool IsLong(Moment moment, long window) =>
        window > 0 && moment.Ends.Max() - moment.Time >= 8 * window;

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
    /// <param name="isPlacedFreely">
    /// A long key struck after every key before was let go: the hand places itself, the thumb on a black key too.
    /// </param>
    private static double ShapeCost(int[] pitches, int[] fingers, bool isRightHand, bool isPlacedFreely)
    {
        double cost = 0;
        for (int k = 0; k < pitches.Length; k++)
        {
            cost += FingerCost(pitches[k], fingers[k], pitches.Length > 1 || isPlacedFreely);
            if (k > 0)
            {
                double restingGap = Math.Abs(RestingOffsets[fingers[k] - 1] - RestingOffsets[fingers[k - 1] - 1]);
                cost += ChordShapeCost * Math.Abs(pitches[k] - pitches[k - 1] - restingGap);
            }

            for (int j = k + 1; j < pitches.Length; j++)
            {
                cost += SpanCost(fingers[k], pitches[k], fingers[j], pitches[j], isRightHand);
                cost += IsWhiteOctaveOnRing(pitches[k], fingers[k], pitches[j], fingers[j]) ? WhiteOctaveRingCost : 0;
            }
        }

        return cost;
    }

    /// <summary>
    /// The cost of going from one moment to the next: the mean over every pair of a key just played and a
    /// key now struck, so a chord is judged by how well the whole hand position follows on. A key still held
    /// pins the hand: it allows no jump and its finger is not free.
    /// </summary>
    /// <param name="isBlockLifted">The previous chord was let go as a whole: the next keys are not legato.</param>
    private static double MoveCost(int[] fromPitches, int[] fromFingers, bool[] isHeld, bool[] isReleased,
        bool isBlockLifted, bool[] isLifted, bool[] isLegato, int[] toPitches, int[] toFingers, bool isRightHand)
    {
        bool isChordMove = fromPitches.Length > 1 || toPitches.Length > 1;
        bool isParallelBlock = isChordMove && IsSameShape(fromPitches, toPitches);
        // The left hand's bass-and-chord figures have their own rules (bass on 5, oom-pah).
        bool isBrokenChord = isRightHand && isChordMove && (fromPitches.Length == 1 || toPitches.Length == 1);
        double cost = 0, slideCost = 0, shapeCost = 0;
        for (int i = 0; i < fromPitches.Length; i++)
        {
            for (int j = 0; j < toPitches.Length; j++)
            {
                bool isThumbHop = fromFingers[i] == 1 && isLifted[i];
                // A key the block repeats keeps its finger whether or not the block was lifted. A lifted block
                // frees the hand, not one finger: the same finger on the next key still breaks a line written
                // legato into the single key after it, unless it is the thumb leaving the hand to start a new
                // position (RH down, LH up). A leap, or a new chord struck as a block, may take the same finger.
                bool isSameFingerOnNewKey = toPitches.Length == 1 && fromFingers[i] == toFingers[j] &&
                                            fromPitches[i] != toPitches[j] &&
                                            Math.Abs(toPitches[j] - fromPitches[i]) <= SameFingerReach;
                bool isThumbLeavingHand = fromFingers[i] == 1 && isSameFingerOnNewKey &&
                                          (isRightHand ? toPitches[j] < fromPitches[i] : toPitches[j] > fromPitches[i]);
                bool isLetGo = isReleased[i] || (isBlockLifted && fromPitches[i] != toPitches[j] &&
                                                 (!isSameFingerOnNewKey || isThumbLeavingHand));
                if (isChordMove && !isParallelBlock && !isHeld[i] && !isLetGo && !isThumbHop &&
                    IsSlide(fromFingers[i], fromPitches[i], toFingers[j], toPitches[j]))
                {
                    // One finger stepping into or out of a chord breaks the legato like it does in a melody,
                    // so it is charged in full rather than averaged away over the chord's other keys.
                    slideCost += SameFingerCost;
                    continue;
                }

                // A root and the chord after it (or a chord and the key after it) are one hand position:
                // the fingers should sit as far apart as the keys, as in a chord. One finger on two keys
                // is a jump or a slide, charged as such.
                int interval = Math.Abs(toPitches[j] - fromPitches[i]);
                if (isBrokenChord && !isHeld[i] && interval is > 0 and <= 12 && fromFingers[i] != toFingers[j])
                {
                    double restingGap = Math.Abs(RestingOffsets[toFingers[j] - 1] - RestingOffsets[fromFingers[i] - 1]);
                    shapeCost += ChordShapeCost * Math.Abs(interval - restingGap);
                }

                cost += isHeld[i]
                    ? HeldCost(fromFingers[i], fromPitches[i], toFingers[j], toPitches[j], isRightHand)
                    : StepCost(fromFingers[i], fromPitches[i], toFingers[j], toPitches[j], isRightHand, isChordMove,
                        isLetGo, isLifted[i], isLegato[i] && !isLetGo);
            }
        }

        return cost / (fromPitches.Length * toPitches.Length) + slideCost + shapeCost;
    }

    private static bool IsSlide(int fromFinger, int fromPitch, int toFinger, int toPitch) =>
        fromFinger == toFinger && fromPitch != toPitch && Math.Abs(toPitch - fromPitch) <= SlideReach;

    /// <summary>Chords with the same intervals move as a block (parallel octaves, sixths, triads).</summary>
    private static bool IsSameShape(int[] fromPitches, int[] toPitches) =>
        fromPitches.Length == toPitches.Length &&
        fromPitches.Select(pitch => pitch - fromPitches[0]).SequenceEqual(toPitches.Select(pitch => pitch - toPitches[0]));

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
    /// <param name="isLifted">The key is let go by the time the next is struck, and there is time to move.</param>
    /// <param name="isLegato">The key sounds until (within a 32nd of) the next one is struck.</param>
    private static double StepCost(int fromFinger, int fromPitch, int toFinger, int toPitch, bool isRightHand,
        bool isChordMove, bool isReleased, bool isLifted, bool isLegato)
    {
        if (fromPitch == toPitch)
        {
            // After a release the key is struck afresh, by whichever finger the next position needs.
            return fromFinger == toFinger || isReleased ? 0 : RepeatedKeyChangeCost;
        }

        int distance = Math.Abs(toPitch - fromPitch);
        double discount = isReleased && distance >= ReleasedLeap ? ReleasedJumpDiscount : 0;
        if (fromFinger == toFinger)
        {
            if (fromFinger == 1 && isLifted && distance <= HopReach)
            {
                return ThumbHopCost;
            }

            // After a rest there is no legato to break: the finger only has to move.
            bool breaksLegato = !isReleased && !isChordMove && distance <= SameFingerReach;
            double sameFinger = isLegato ? LegatoSameFingerCost : SameFingerCost;
            return (breaksLegato ? sameFinger : ShiftCost) - discount;
        }

        double cost = BlackKeyContextCost(fromFinger, fromPitch, toPitch) + BlackKeyContextCost(toFinger, toPitch, fromPitch) +
                      (IsWhiteOctaveOnRing(fromPitch, fromFinger, toPitch, toFinger) ? WhiteOctaveRingCost : 0);
        double inHand = SpanCost(fromFinger, fromPitch, toFinger, toPitch, isRightHand);
        return cost + Math.Min(inHand, JumpCost(fromFinger, fromPitch, toFinger, toPitch, isRightHand, isLegato) - discount);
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
        // The index finger passes a third easily; wider, a 2-3 or 2-4 stretch is the better shape.
        cost += ThumbPassCost + PassingFingerCost(highFinger, highPitch);
        cost += WideIndexPass(highFinger, -span);
        return IsBlack(highPitch) && !IsBlack(lowPitch) ? cost - BlackOverWhitePassDiscount : cost;
    }

    /// <summary>The ring finger crosses onto a black key as easily as the middle finger (B flat and E flat on 4).</summary>
    private static double PassingFingerCost(int finger, int pitch) =>
        finger switch { 2 => IndexThumbPassCost, 4 when !IsBlack(pitch) => RingThumbPassCost, _ => 0 };

    /// <summary>Only the index, middle and ring fingers pass over the thumb; the little finger never does.</summary>
    private static bool CanPassThumb(int lowFinger, int highFinger) => lowFinger == 1 && highFinger is 2 or 3 or 4;

    /// <summary>
    /// Moving the hand to the next key. Beyond an octave any finger order works; within it, a finger order
    /// that runs against the pitch is only fine when the thumb passes, and only over a distance it can pass.
    /// </summary>
    private static double JumpCost(int fromFinger, int fromPitch, int toFinger, int toPitch, bool isRightHand,
        bool isLegato)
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
        int otherPitch = handStep > 0 ? fromPitch : toPitch;
        return isThumbPass
            ? ThumbPassShiftCost + PassingFingerCost(other, otherPitch) + WideIndexPass(other, distance)
            : WrongOrderShiftCost + (isLegato ? LegatoSameFingerCost - SameFingerCost : 0);
    }

    private static double WideIndexPass(int passingFinger, int distance) =>
        passingFinger == 2 ? WideIndexPassCost * Math.Max(0, distance - WidestEasyIndexPass) : 0;

    private static double FingerCost(int pitch, int finger, bool isPlacedFreely) =>
        (finger == 4 ? WeakFingerCost : 0) +
        (finger == 1 && IsBlack(pitch) ? (isPlacedFreely ? ThumbOnBlackInChordCost : ThumbOnBlackCost) : 0);

    /// <summary>The thumb or little finger on a black key is worse when the neighbouring key is white.</summary>
    private static double BlackKeyContextCost(int finger, int pitch, int neighbourPitch) =>
        (finger == 1 || finger == MaxFinger) && IsBlack(pitch) && !IsBlack(neighbourPitch) ? 1 : 0;

    /// <summary>An octave or more between two white keys on thumb and ring finger, played together or broken.</summary>
    private static bool IsWhiteOctaveOnRing(int pitchA, int fingerA, int pitchB, int fingerB) =>
        Math.Abs(pitchB - pitchA) >= 12 && !IsBlack(pitchA) && !IsBlack(pitchB) && fingerA * fingerB == 4;

    private static bool IsBlack(int pitch) => IsBlackPitchClass[pitch % 12];

    private static int[,][] BuildSpans()
    {
        var spans = new int[MaxFinger, MaxFinger][];
        void Set(int low, int high, params int[] limits) => spans[low - 1, high - 1] = limits;

        Set(1, 2, -5, -3, 1, 5, 8, 10);
        Set(1, 3, -4, -2, 3, 7, 10, 12);
        Set(1, 4, -3, -2, 5, 9, 12, 14); // Parncutt's MinComf is -1; 4 crosses a whole tone (B flat to C) easily.
        Set(1, 5, -1, 1, 7, 10, 13, 15);
        Set(2, 3, 1, 1, 1, 3, 3, 5); // Parncutt's MaxRel is 2; a minor third on 2-3 is a relaxed shape.
        Set(2, 4, 1, 1, 3, 4, 5, 7);
        Set(2, 5, 2, 2, 5, 7, 8, 10); // Parncutt's MaxRel is 6; a fifth on 5-2 is the relaxed bass shape.
        Set(3, 4, 1, 1, 1, 2, 2, 4);
        Set(3, 5, 1, 1, 3, 4, 5, 7);
        Set(4, 5, 1, 1, 1, 2, 3, 5);

        // Parncutt allows the thumb and little finger up to 15 semitones; the hand split never gives one
        // hand more than an octave, so a wider stretch is beyond reach here too.
        foreach (var limits in spans)
        {
            if (limits != null)
            {
                limits[4] = Math.Min(limits[4], HandReach.Widest);
                limits[5] = Math.Min(limits[5], HandReach.Widest);
            }
        }

        return spans;
    }

    /// <summary>The widest stretch the fingering allows between any two fingers of one hand.</summary>
    public static int WidestStretch => Spans.Cast<int[]?>().Where(limits => limits != null).Max(limits => limits![5]);
}
