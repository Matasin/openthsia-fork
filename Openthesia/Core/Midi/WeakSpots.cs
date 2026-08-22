namespace Openthesia.Core.Midi;

/// <summary>A stretch of the piece worth playing again, in bars and in seconds.</summary>
public readonly record struct WeakSpot(
    int FirstBar,
    int LastBar,
    double StartSeconds,
    double EndSeconds,
    int WrongNotes,
    float Accuracy);

/// <summary>
/// Turns a finished run into the short list of places to play again. Ranking whole sections is too
/// coarse — a section is a minute of music and the trouble is usually eight bars of it.
/// </summary>
public static class WeakSpots
{
    /// <summary>Bars drilled at a time. A single bar gives no run-up and no context to land in.</summary>
    public const int BarsPerDrill = 4;

    /// <summary>
    /// The worst stretches of a run, worst first, none of them overlapping.
    /// </summary>
    public static IReadOnlyList<WeakSpot> From(
        RunRecord run, IReadOnlyList<double> beats, double duration, int limit = 5)
    {
        var candidates = run.Bars
            .Where(bar => bar.Wrong > 0 && bar.TotalNotes >= PracticeGrade.MinimumNotesToJudge)
            .Where(bar => !PracticeGrade.IsClean(bar.Accuracy))
            .OrderBy(bar => bar.Accuracy)
            .ThenByDescending(bar => bar.Wrong);

        var spots = new List<WeakSpot>();

        foreach (var bar in candidates)
        {
            if (spots.Count == limit)
            {
                break;
            }

            // A bar already inside a chosen drill is that drill, not another one.
            if (spots.Any(spot => bar.Index >= spot.FirstBar && bar.Index <= spot.LastBar))
            {
                continue;
            }

            int lastBar = bar.Index + BarsPerDrill - 1;
            spots.Add(new WeakSpot(
                bar.Index,
                lastBar,
                BarStart(beats, bar.Index, duration),
                Math.Min(BarStart(beats, lastBar + 1, duration), duration),
                bar.Wrong,
                bar.Accuracy));
        }

        return spots;
    }

    /// <summary>Where a bar begins, counting bars from one. Past the end of the piece is its end.</summary>
    public static double BarStart(IReadOnlyList<double> beats, int bar, double duration)
    {
        int beat = (bar - 1) * BeatGrid.BeatsPerBar;

        if (beats.Count == 0 || beat >= beats.Count)
        {
            return beat <= 0 ? 0 : duration;
        }

        return beats[Math.Max(0, beat)];
    }
}
