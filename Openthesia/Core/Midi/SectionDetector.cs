using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>
/// Finds where a piece changes character — verse to chorus, a new section — so the progress bar can
/// show it. Files written by arrangers almost never carry marker events, so the structure has to be
/// read out of the notes: each bar is reduced to which pitch classes it uses and how busy it is, and
/// a boundary is a bar whose neighbourhood stops resembling the one before it.
/// </summary>
public static class SectionDetector
{
    /// <summary>Bars either side of a boundary that are compared with each other.</summary>
    private const int ComparisonWindowBars = 4;

    /// <summary>A section shorter than this is a variation, not a new part.</summary>
    private const int MinimumSectionBars = 6;

    /// <summary>
    /// How far above the average a bar's novelty has to stand to be a boundary, in standard
    /// deviations. An absolute figure does not travel between pieces: everything written in one key
    /// scores high similarity throughout, so what matters is standing out from the rest of the piece.
    /// </summary>
    private const float NoveltyStandardDeviations = 1.0f;

    /// <summary>
    /// How much a bar has to differ from its neighbours at all to be a boundary. A threshold made
    /// only of the mean and the deviation degenerates on a piece that repeats itself: an ostinato
    /// scores the same novelty in every bar, so the mean and the deviation are both nought and every
    /// bar clears the bar. Marks every six bars through a piece that never changes are worse than no
    /// marks at all.
    /// </summary>
    private const float MinimumNovelty = 0.02f;

    /// <summary>Bars the last run looked at, for tuning the detector against real files.</summary>
    public static int LastBarCount { get; private set; }

    /// <summary>Novelty per bar from the last run, same purpose.</summary>
    public static IReadOnlyList<float> LastNovelty { get; private set; } = [];

    public static IReadOnlyList<double> Detect(MidiFile midiFile, IReadOnlyList<Note> notes, TempoMap tempoMap,
        float standardDeviations = NoveltyStandardDeviations)
    {
        if (notes.Count == 0)
        {
            return [];
        }

        /* A bar is taken as four quarter notes rather than from the time signature: arrangements
           routinely carry a signature that has nothing to do with how they are played. */
        long ticksPerBar = TicksPerQuarterNote(midiFile) * 4;
        if (ticksPerBar <= 0)
        {
            return [];
        }

        long lastTick = notes.Max(note => note.EndTime);
        int barCount = (int)(lastTick / ticksPerBar) + 1;
        int minimumSection = Math.Max(4, Math.Min(MinimumSectionBars, barCount / 5));
        if (barCount < minimumSection * 2 + ComparisonWindowBars * 2)
        {
            return [];
        }

        LastBarCount = barCount;
        var bars = BuildBarProfiles(notes, ticksPerBar, barCount);
        var novelty = new float[barCount];

        for (int bar = ComparisonWindowBars; bar < barCount - ComparisonWindowBars; bar++)
        {
            var before = AverageProfile(bars, bar - ComparisonWindowBars, ComparisonWindowBars);
            var after = AverageProfile(bars, bar, ComparisonWindowBars);
            novelty[bar] = Distance(before, after);
        }

        LastNovelty = novelty;

        var scored = novelty.Skip(ComparisonWindowBars).Take(barCount - ComparisonWindowBars * 2).ToList();
        float mean = scored.Average();
        float deviation = MathF.Sqrt(scored.Sum(value => (value - mean) * (value - mean)) / scored.Count);
        float threshold = Math.Max(mean + deviation * standardDeviations, MinimumNovelty);

        var boundaries = new List<double>();
        int lastBoundaryBar = 0;

        for (int bar = ComparisonWindowBars; bar < barCount - ComparisonWindowBars; bar++)
        {
            if (novelty[bar] <= threshold || bar - lastBoundaryBar < minimumSection)
            {
                continue;
            }

            // only the peak of a run of high novelty is the boundary
            if (novelty[bar] < novelty[bar - 1] || novelty[bar] < novelty[bar + 1])
            {
                continue;
            }

            var time = TimeConverter.ConvertTo<MetricTimeSpan>(bar * ticksPerBar, tempoMap);
            boundaries.Add(time.TotalSeconds);
            lastBoundaryBar = bar;
        }

        return boundaries;
    }

    private static long TicksPerQuarterNote(MidiFile midiFile) =>
        midiFile.TimeDivision is TicksPerQuarterNoteTimeDivision division ? division.TicksPerQuarterNote : 0;

    /// <summary>Twelve pitch classes plus how busy and how high the bar is.</summary>
    private static float[][] BuildBarProfiles(IReadOnlyList<Note> notes, long ticksPerBar, int barCount)
    {
        var bars = new float[barCount][];
        for (int i = 0; i < barCount; i++)
        {
            bars[i] = new float[14];
        }

        foreach (var note in notes)
        {
            int bar = (int)(note.Time / ticksPerBar);
            if (bar < 0 || bar >= barCount)
            {
                continue;
            }

            bars[bar][note.NoteNumber % 12] += 1;
            bars[bar][12] += 1;
            bars[bar][13] += note.NoteNumber / 127f;
        }

        foreach (var bar in bars)
        {
            if (bar[12] > 0)
            {
                bar[13] /= bar[12];
                bar[12] = Math.Min(1f, bar[12] / 16f);
            }

            Normalise(bar, 0, 12);
        }

        return bars;
    }

    private static void Normalise(float[] values, int from, int count)
    {
        float sum = 0;
        for (int i = from; i < from + count; i++)
        {
            sum += values[i];
        }

        if (sum <= 0)
        {
            return;
        }

        for (int i = from; i < from + count; i++)
        {
            values[i] /= sum;
        }
    }

    private static float[] AverageProfile(float[][] bars, int from, int count)
    {
        var average = new float[bars[0].Length];
        for (int bar = from; bar < from + count; bar++)
        {
            for (int i = 0; i < average.Length; i++)
            {
                average[i] += bars[bar][i] / count;
            }
        }

        return average;
    }

    /// <summary>
    /// Harmony, density and register weighed separately. Folding them into one cosine lets the two
    /// large scalars drown out the pitch classes, which is where a change of section shows.
    /// </summary>
    private static float Distance(float[] a, float[] b)
    {
        float dot = 0, normA = 0, normB = 0;
        for (int i = 0; i < 12; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        float harmony = normA <= 0 || normB <= 0
            ? 1f
            : 1f - dot / (MathF.Sqrt(normA) * MathF.Sqrt(normB));

        float density = Math.Abs(a[12] - b[12]);
        float register = Math.Abs(a[13] - b[13]) * 4f; // a semitone or two is a small fraction of 127

        return harmony * 0.5f + density * 0.25f + Math.Min(1f, register) * 0.25f;
    }
}
