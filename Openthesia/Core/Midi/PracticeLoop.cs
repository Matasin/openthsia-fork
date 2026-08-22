namespace Openthesia.Core.Midi;

/// <summary>
/// The stretch of the piece being repeated. Sections were detected and drawn on the progress bar but
/// could only be scrubbed to; playing a hard eight bars over and over is what practising a piece
/// actually consists of, so the sections are what the repeat is cut from.
/// </summary>
public static class PracticeLoop
{
    public static bool IsActive { get; private set; }

    public static double StartSeconds { get; private set; }

    public static double EndSeconds { get; private set; }

    public static void Clear() => IsActive = false;

    /// <summary>Repeats the section the given point falls in.</summary>
    public static void LoopSectionAt(double seconds, double duration)
    {
        (StartSeconds, EndSeconds) = SectionAt(seconds, duration);
        IsActive = true;
    }

    /// <summary>
    /// Repeats an arbitrary stretch. Sections are where a piece changes character, which is rarely
    /// where it gets hard: a drill is four bars, and those four bars sit in the middle of a section.
    /// </summary>
    public static void LoopSpan(double start, double end)
    {
        StartSeconds = Math.Max(0, start);
        EndSeconds = Math.Max(StartSeconds, end);
        IsActive = true;
    }

    /// <summary>Where the section containing a point starts and ends.</summary>
    public static (double Start, double End) SectionAt(double seconds, double duration)
    {
        double start = 0;
        double end = duration;

        foreach (double boundary in MidiFileData.SectionTimes)
        {
            if (boundary <= seconds)
            {
                start = boundary;
            }
            else
            {
                end = boundary;
                break;
            }
        }

        return (start, Math.Max(end, start));
    }

    /// <summary>Which section a point is in and how many there are, for the label on the panel.</summary>
    public static (int Number, int Count) SectionNumberAt(double seconds)
    {
        var boundaries = MidiFileData.SectionTimes;
        int number = 1;

        foreach (double boundary in boundaries)
        {
            if (boundary > seconds)
            {
                break;
            }
            number++;
        }

        return (number, boundaries.Count + 1);
    }

    /// <summary>
    /// Start of the section before the one a point is in. Called from part way through a section it
    /// returns to the start of that section, which is what a player reaching for it expects.
    /// </summary>
    public static double PreviousSectionStart(double seconds, double duration)
    {
        var (start, _) = SectionAt(seconds, duration);

        // Already at the top of a section, so step to the one before it.
        const double Grace = 0.25;
        if (seconds - start > Grace)
        {
            return start;
        }

        double previous = 0;
        foreach (double boundary in MidiFileData.SectionTimes)
        {
            if (boundary >= start)
            {
                break;
            }
            previous = boundary;
        }

        return previous;
    }

    public static double NextSectionStart(double seconds, double duration)
    {
        var (_, end) = SectionAt(seconds, duration);
        return Math.Min(end, duration);
    }
}
