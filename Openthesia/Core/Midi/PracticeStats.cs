namespace Openthesia.Core.Midi;

/// <summary>
/// How the current run is going: every key struck in practice mode is either one the app was asking
/// for or one it was not.
///
/// The same counts are kept against the section and the bar the note was due in, so that when the
/// run ends there is something to point at other than a percentage.
/// </summary>
public static class PracticeStats
{
    private static readonly Dictionary<int, RunTally> _sections = new();
    private static readonly Dictionary<int, RunTally> _bars = new();

    public static int CorrectNotes { get; private set; }

    public static int WrongNotes { get; private set; }

    public static int TotalNotes => CorrectNotes + WrongNotes;

    public static float Accuracy => TotalNotes == 0 ? 1f : CorrectNotes / (float)TotalNotes;

    /// <summary>When the piece was first asked to run this attempt. Null until it was.</summary>
    public static DateTime? StartedUtc { get; private set; }

    /// <summary>Time spent with the piece running or held waiting for a key.</summary>
    public static double Seconds { get; private set; }

    /// <summary>
    /// Scores what the player did, against the point in the piece it was due at.
    /// </summary>
    public static void Count(double atSeconds, int correct, int wrong)
    {
        if (correct == 0 && wrong == 0)
        {
            return;
        }

        CorrectNotes += correct;
        WrongNotes += wrong;

        Add(_sections, PracticeLoop.SectionNumberAt(atSeconds).Number, correct, wrong);
        Add(_bars, BarNumberAt(atSeconds), correct, wrong);
    }

    /// <summary>
    /// Time the player spent on the piece. Practice mode stops the playback at every note it waits
    /// for, so the playback clock is not how long the player was at the keyboard.
    /// </summary>
    public static void AddPracticeTime(double deltaSeconds)
    {
        StartedUtc ??= DateTime.UtcNow;
        Seconds += deltaSeconds;
    }

    /// <summary>The run as it stands, detached, so recording it cannot be undone by the next reset.</summary>
    public static RunRecord Snapshot() => new()
    {
        StartedUtc = StartedUtc ?? DateTime.UtcNow,
        Seconds = Seconds,
        Correct = CorrectNotes,
        Wrong = WrongNotes,
        Sections = Detach(_sections),
        Bars = Detach(_bars),
    };

    public static void Reset()
    {
        CorrectNotes = 0;
        WrongNotes = 0;
        StartedUtc = null;
        Seconds = 0;
        _sections.Clear();
        _bars.Clear();
    }

    /// <summary>The bar a point falls in, counted from one. Bars are four beats, as everywhere else.</summary>
    private static int BarNumberAt(double seconds)
    {
        int beat = Math.Max(0, BeatGrid.IndexAt(MidiFileData.BeatTimes, seconds));
        return beat / BeatGrid.BeatsPerBar + 1;
    }

    private static void Add(Dictionary<int, RunTally> tallies, int index, int correct, int wrong)
    {
        if (!tallies.TryGetValue(index, out var tally))
        {
            tallies[index] = tally = new RunTally { Index = index };
        }

        tally.Correct += correct;
        tally.Wrong += wrong;
    }

    private static List<RunTally> Detach(Dictionary<int, RunTally> tallies) =>
        tallies.Values
            .OrderBy(tally => tally.Index)
            .Select(tally => new RunTally { Index = tally.Index, Correct = tally.Correct, Wrong = tally.Wrong })
            .ToList();
}
