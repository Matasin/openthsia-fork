using Openthesia.Core.Midi;
using System.Globalization;

namespace Openthesia.Ui.Helpers;

/// <summary>The copy the browse screens build from figures, kept apart so it can be checked.</summary>
public static class ScreenText
{
    private static readonly string[] _dayShort = ["Su", "Mo", "Tu", "We", "Th", "Fr", "Sa"];

    /// <summary>Playback speed as a percentage. A comma decimal read as a different number.</summary>
    public static string Tempo(float speed) =>
        string.Create(CultureInfo.InvariantCulture, $"{MathF.Round(speed * 100):0}%");

    /// <summary>One tempo button press, kept inside the slider's range.</summary>
    public static float StepTempo(float speed, float step, float minimum, float maximum) =>
        Math.Clamp(MathF.Round((speed + step) * 100) / 100, minimum, maximum);

    public static string DayShort(DateTime date) => _dayShort[(int)date.DayOfWeek];

    /// <summary>
    /// Minutes as the big figure shows them: whole minutes played, rounded down, so the figure and
    /// the minutes to go always add up to the goal.
    /// </summary>
    public static int MinutesShown(double minutes) => (int)Math.Floor(Math.Max(0, minutes));

    public static string GoalLine(double minutes, int goal) => minutes >= goal
        ? "Goal met."
        : $"{Math.Max(1, goal - MinutesShown(minutes))} min to go";

    public static string WeakSpotsIntro(string piece) =>
        $"Bars you keep losing in {piece}. Drilling loops them with a count-in.";

    public static string StreakLine(int streakDays, int goal) => streakDays switch
    {
        <= 0 => $"Starts at {goal} min",
        1 => "1 day",
        _ => $"{streakDays} days",
    };

    public static string QueueLine(int count) => count switch
    {
        0 => "Nothing went into the weak-spot queue.",
        1 => "1 stretch queued for drilling.",
        _ => $"{count} stretches queued for drilling.",
    };

    public static string Hands(HandChoice choice) => choice switch
    {
        HandChoice.Both => "both hands",
        HandChoice.Left => "left hand",
        HandChoice.Right => "right hand",
        _ => "no hands",
    };

    public static string StartSummary(int bar, float tempo, HandChoice hands) =>
        $"From bar {bar} · {Tempo(tempo)} · {Hands(hands)}";

    /// <summary>The bar a moment falls in, counted from 1. Without a beat grid everything is bar 1.</summary>
    public static int BarAt(double seconds, IReadOnlyList<double> beatTimes) => beatTimes.Count == 0
        ? 1
        : BeatGrid.IndexAt(beatTimes, seconds) / BeatGrid.BeatsPerBar + 1;

    /// <summary>The device pill: names when there are devices, what is missing when there are not.</summary>
    public static (string Input, string Output) Devices(string? input, string? output) =>
        (input ?? "no keyboard", output ?? "no sound out");

    public static string ResumeTitle(bool hasHistory) => hasHistory ? "pick up where you left off" : "start here";

    public static string Ago(DateTime when, DateTime now)
    {
        int days = (now.Date - when.Date).Days;

        return days switch
        {
            <= 0 => "today",
            1 => "yesterday",
            < 7 => $"{days} days ago",
            < 14 => "last week",
            _ => when.ToString("d MMM", CultureInfo.InvariantCulture),
        };
    }

    public static string RecentLine(float bestAccuracy, DateTime lastPlayed, DateTime now) =>
        $"Best {bestAccuracy * 100:0}% · {Ago(lastPlayed, now)}";

    public static string UnplayedLine(TimeSpan? length) => length is { } known
        ? string.Create(CultureInfo.InvariantCulture, $"Not played yet · {known:m\\:ss}")
        : "Not played yet";

    /// <summary>Where a folder lives: its parent, home-relative when it is under home, "Home folder" when it is home.</summary>
    public static string FolderParent(string path, string home)
    {
        string parent = Path.GetDirectoryName(path.TrimEnd('/', '\\')) ?? string.Empty;
        if (home.Length > 0 && string.Equals(parent, home.TrimEnd('/', '\\'), StringComparison.Ordinal))
        {
            return "Home folder";
        }

        if (home.Length > 0 && parent.StartsWith(home, StringComparison.Ordinal))
        {
            return "~" + parent[home.Length..];
        }

        return parent;
    }

    public static string AccuracyRight(float accuracy) =>
        string.Create(CultureInfo.InvariantCulture, $"{accuracy * 100:0}% right");

    /// <summary>The last part of a folder path: the one part that tells two folders apart.</summary>
    public static string FolderName(string path)
    {
        string trimmed = path.TrimEnd('/', '\\');
        if (trimmed.Length == 0)
        {
            return path;
        }

        string name = Path.GetFileName(trimmed);
        return name.Length == 0 ? trimmed : name;
    }
}

public enum HandChoice { Both, Left, Right, None }

/// <summary>The two hand toggles read as one choice, the way the piece setup offers them.</summary>
public static class HandChoices
{
    public static HandChoice From(bool left, bool right) => (left, right) switch
    {
        (true, true) => HandChoice.Both,
        (true, false) => HandChoice.Left,
        (false, true) => HandChoice.Right,
        _ => HandChoice.None,
    };

    public static (bool Left, bool Right) Apply(HandChoice choice) => choice switch
    {
        HandChoice.Left => (true, false),
        HandChoice.Right => (false, true),
        HandChoice.None => (false, false),
        _ => (true, true),
    };
}

/// <summary>Where a piece stands in the library, from its best run.</summary>
public static class PieceState
{
    public static (string Text, System.Numerics.Vector4 Color) Of(float? bestAccuracy) => bestAccuracy switch
    {
        null => ("Not started", Palette.Tertiary),
        { } best when PracticeGrade.IsClean(best) => ("Nearly there", Palette.Clean),
        _ => ("In progress", Palette.Warning),
    };
}

/// <summary>Which piece the library shows on arrival, so the detail pane is never an empty column.</summary>
public static class LibraryPick
{
    /// <summary>
    /// Keeps a selection that is still listed; otherwise the most recently played listed piece;
    /// otherwise the first row; otherwise nothing.
    /// </summary>
    public static string Default(string selected, IReadOnlyList<string> files, Func<string, DateTime?> lastPlayed)
    {
        if (files.Count == 0)
        {
            return string.Empty;
        }

        if (files.Contains(selected, StringComparer.OrdinalIgnoreCase))
        {
            return selected;
        }

        var played = files
            .Select(path => (Path: path, When: lastPlayed(path)))
            .Where(entry => entry.When != null)
            .OrderByDescending(entry => entry.When)
            .FirstOrDefault();

        return played.Path ?? files[0];
    }
}

/// <summary>Word wrapping with the measuring passed in, so the line breaks can be tested without a font.</summary>
public static class TextWrap
{
    public static IReadOnlyList<string> Lines(string text, float width, Func<string, float> measure)
    {
        var lines = new List<string>();
        var line = string.Empty;

        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = line.Length == 0 ? word : $"{line} {word}";
            if (line.Length > 0 && measure(candidate) > width)
            {
                lines.Add(line);
                line = word;
                continue;
            }

            line = candidate;
        }

        if (line.Length > 0)
        {
            lines.Add(line);
        }

        return lines;
    }
}

/// <summary>Row placement for groups of controls that share one line when there is room.</summary>
public static class RowLayout
{
    /// <summary>
    /// Whether the right-hand groups need a row of their own: they do when the chips on the left,
    /// a gap, and both groups do not fit in the width.
    /// </summary>
    public static float CentredLeft(float window, float column, float minMargin) =>
        MathF.Max(minMargin, (window - column) / 2);

    public static bool ShouldStack(float available, float gap, float leftWidth, params float[] rightWidths) =>
        leftWidth + rightWidths.Sum() + gap * rightWidths.Length > available;
}
