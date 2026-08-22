using Openthesia.Core.Midi;

namespace Openthesia.Settings;

/// <summary>
/// One piece as the home screen sees it: where it was left, how it has gone, and what it looked
/// like last time — all of it from the run records, without opening the file.
/// </summary>
public sealed record PieceProgress(
    string FilePath,
    string Name,
    float BestAccuracy,
    int Attempts,
    DateTime LastPlayedLocal,
    RunRecord LastRun,
    IReadOnlyList<float?> SectionRibbon);

/// <summary>
/// Practice read across every piece rather than one at a time: what today amounts to, how many days
/// in a row there have been, and what was being worked on.
/// </summary>
public static class PracticeHistory
{
    public static double MinutesToday() =>
        AllRuns()
            .Where(run => run.StartedUtc.ToLocalTime().Date == DateTime.Now.Date)
            .Sum(run => run.Seconds) / 60;

    /// <summary>
    /// Days in a row with practice on them, counting back from today. A day that is not over yet
    /// does not break a streak, so an untouched today counts back from yesterday instead.
    /// </summary>
    public static int StreakDays()
    {
        var practised = AllRuns().Select(run => run.StartedUtc.ToLocalTime().Date).ToHashSet();
        if (practised.Count == 0)
        {
            return 0;
        }

        var day = practised.Contains(DateTime.Now.Date) ? DateTime.Now.Date : DateTime.Now.Date.AddDays(-1);
        int streak = 0;

        while (practised.Contains(day))
        {
            streak++;
            day = day.AddDays(-1);
        }

        return streak;
    }

    /// <summary>
    /// The last few days, oldest first, and whether each was practised on. A week of squares says
    /// more about a habit than a single number does.
    /// </summary>
    public static IReadOnlyList<(DateTime Day, bool Practised)> RecentDays(int days)
    {
        var practised = AllRuns().Select(run => run.StartedUtc.ToLocalTime().Date).ToHashSet();
        var today = DateTime.Now.Date;

        return Enumerable.Range(0, days)
            .Select(back => today.AddDays(back - days + 1))
            .Select(day => (day, practised.Contains(day)))
            .ToList();
    }

    /// <summary>Pieces with a record, most recently played first.</summary>
    public static IReadOnlyList<PieceProgress> RecentPieces(int limit) =>
        ScoreBook.All
            .Where(entry => entry.Value.Runs.Count > 0)
            .Select(entry => ToProgress(entry.Key, entry.Value))
            .OrderByDescending(piece => piece.LastPlayedLocal)
            .Take(limit)
            .ToList();

    private static PieceProgress ToProgress(string filePath, SongScore score) => new(
        filePath,
        Path.GetFileNameWithoutExtension(filePath),
        score.BestAccuracy,
        score.Attempts,
        score.Runs[^1].StartedUtc.ToLocalTime(),
        score.Runs[^1],
        SectionGrades.Ribbon(score.Runs));

    private static IEnumerable<RunRecord> AllRuns() => ScoreBook.All.Values.SelectMany(score => score.Runs);
}
