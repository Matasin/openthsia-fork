using System.Globalization;
using Openthesia.Enums;

namespace Openthesia.Ui;

public readonly record struct PlaybackNoteBounds(float Top, float Bottom);

/// <summary>Keeps consecutive strikes visually separate without changing their MIDI timing.</summary>
public static class PlaybackNoteLayout
{
    private const float RetriggerGapPixels = 2f;

    public static PlaybackNoteBounds WithRetriggerGap(
        float top,
        float bottom,
        bool isRising,
        bool hasRetriggerAtEnd)
    {
        if (!hasRetriggerAtEnd || bottom <= top)
        {
            return new PlaybackNoteBounds(top, bottom);
        }

        float gap = MathF.Min(RetriggerGapPixels, (bottom - top) / 4f);
        return isRising
            ? new PlaybackNoteBounds(top, bottom - gap)
            : new PlaybackNoteBounds(top + gap, bottom);
    }

    private const float BadgeInset = 4f;
    private const float BadgeGapOutside = 2f;
    private const float NoteTextGap = 3f;

    /// <summary>
    /// The finger is needed at the moment the key is struck, so the badge rides the edge of the block
    /// that reaches the keys first and is kept inside the canvas. A block too short to hold it gets
    /// the badge just outside, on the side it came from, because the finger matters most in fast runs.
    /// The note text goes on the far side of the badge and is the first thing dropped.
    /// </summary>
    public static FingerBadgePlacement PlaceFingerBadge(
        float blockTop,
        float blockBottom,
        float canvasTop,
        float canvasBottom,
        float radius,
        float noteTextHeight,
        bool isRising)
    {
        // A block not on the canvas yet has nothing for the badge to belong to.
        if (blockBottom <= canvasTop || blockTop >= canvasBottom)
        {
            return new FingerBadgePlacement(0, false, null, false);
        }

        float minCenter = canvasTop + radius + BadgeInset;
        float maxCenter = canvasBottom - radius - BadgeInset;
        bool isShortBlock = blockBottom - blockTop < radius * 2 + BadgeInset;

        if (isShortBlock)
        {
            float outside = isRising
                ? blockBottom + BadgeGapOutside + radius
                : blockTop - BadgeGapOutside - radius;
            return new FingerBadgePlacement(Math.Clamp(outside, minCenter, Math.Max(minCenter, maxCenter)), true, null);
        }

        float anchored = isRising
            ? blockTop + BadgeInset + radius
            : blockBottom - BadgeInset - radius;
        float center = Math.Clamp(anchored, minCenter, Math.Max(minCenter, maxCenter));

        if (noteTextHeight <= 0)
        {
            return new FingerBadgePlacement(center, false, null);
        }

        float visibleTop = Math.Max(blockTop, canvasTop);
        float visibleBottom = Math.Min(blockBottom, canvasBottom);
        float textTop = isRising
            ? center + radius + NoteTextGap
            : center - radius - NoteTextGap - noteTextHeight;
        bool fits = textTop >= visibleTop + 2 && textTop + noteTextHeight <= visibleBottom - 2;

        return new FingerBadgePlacement(center, false, fits ? textTop : null);
    }

    /// <summary>22 px on a white-key block, 16 px on a black-key one, overflowing a narrow block by 2 px at most.</summary>
    public static float FingerBadgeRadius(bool isBlackKey, float scale, float blockWidth)
    {
        float design = (isBlackKey ? 8f : 11f) * scale;
        return Math.Min(design, blockWidth / 2 + 2);
    }

    /// <summary>Left edges of controls laid side by side against a right edge, in left-to-right order.</summary>
    public static float[] RightAlignedRow(float right, float gap, params float[] widths)
    {
        var xs = new float[widths.Length];
        float x = right;

        for (int i = widths.Length - 1; i >= 0; i--)
        {
            x -= widths[i];
            xs[i] = x;
            x -= gap;
        }

        return xs;
    }
}

public enum PlayMode
{
    Listen,
    Practice,
    Drill,
    Arrange,
}

/// <summary>
/// Every string the playing screen shows. The fonts load Latin-1 only, so no en dash or arrows.
/// </summary>
/// <remarks>Every string the playing screen shows, kept apart from drawing so each can be checked.</remarks>
public static class PlayScreenText
{
    private static readonly string[] _names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    /// <summary>Text on a block. Names carry no octave, so "G" over a "3" badge cannot read as G3.</summary>
    public static string NoteText(TextTypes type, int noteNumber, int velocity) => type switch
    {
        TextTypes.Velocity => velocity.ToString(CultureInfo.InvariantCulture),
        TextTypes.Octave => Octave(noteNumber).ToString(CultureInfo.InvariantCulture),
        _ => _names[noteNumber % 12],
    };

    public static string KeyName(int noteNumber) =>
        $"{_names[noteNumber % 12]}{Octave(noteNumber).ToString(CultureInfo.InvariantCulture)}";

    private static int Octave(int noteNumber) => noteNumber / 12 - 1;

    public static string WaitingFor(IEnumerable<int> noteNumbers)
    {
        var keys = noteNumbers.Distinct().Order().Select(KeyName).ToList();
        return keys.Count == 0 ? "" : $"Waiting for {string.Join(" + ", keys)}";
    }

    public static PlayMode ModeOf(bool isLearning, bool isEdit, bool isDrill)
    {
        if (isEdit)
        {
            return PlayMode.Arrange;
        }

        if (!isLearning)
        {
            return PlayMode.Listen;
        }

        return isDrill ? PlayMode.Drill : PlayMode.Practice;
    }

    /// <param name="drill">First and last bar of the stretch, its zero-based position and the queue length.</param>
    public static string ModeChip(PlayMode mode, (int FirstBar, int LastBar, int Position, int Count)? drill) => mode switch
    {
        PlayMode.Listen => "LISTEN",
        PlayMode.Arrange => "ARRANGE",
        PlayMode.Drill when drill is { } d =>
            $"DRILL · BARS {d.FirstBar}-{d.LastBar} · {d.Position + 1} OF {d.Count}",
        PlayMode.Drill => "DRILL",
        _ => "PRACTICE",
    };

    /// <summary>Listening and arranging keep no score, so their counters would only cover notes.</summary>
    public static bool ShowsRunStats(PlayMode mode) => mode is PlayMode.Practice or PlayMode.Drill;

    public static string Tempo(double speed) => speed.ToString("0.00", CultureInfo.InvariantCulture) + "×";

    public static string Accuracy(int correct, int wrong)
    {
        int total = correct + wrong;
        if (total == 0)
        {
            return "-";
        }

        int percent = (int)Math.Round(correct * 100.0 / total);
        return $"{percent}% · {wrong} wrong of {total}";
    }

    public static string HoldValue(int percent) => $"{percent}% of note";

    public static string Tracks(IReadOnlyList<(string Name, bool IsAudible)> tracks)
    {
        int total = tracks.Count;
        if (total == 1)
        {
            return tracks[0].Name;
        }

        var audible = tracks.Where(track => track.IsAudible).ToList();
        if (audible.Count == total)
        {
            return $"All tracks ({total})";
        }

        if (audible.Count == 0)
        {
            return $"All muted (0 of {total})";
        }

        return audible.Count == 1
            ? $"{audible[0].Name} only (1 of {total})"
            : $"{audible.Count} of {total} tracks";
    }

    public static string EditedFingers(int count) => count switch
    {
        0 => "",
        1 => "1 finger edited",
        _ => $"{count} fingers edited",
    };

    /// <summary>Keys and what they do, kept apart so the keys can be drawn as keycaps.</summary>
    public static readonly IReadOnlyList<(string Keys, string Action)> ShortcutHints =
    [
        ("Space", "play"),
        ("Left/Right", "seek"),
        ("Up/Down", "speed"),
        ("T", "note names"),
        ("G", "glow"),
        ("Backspace", "stop"),
        ("Esc", "back"),
    ];
}

/// <summary>Where a finger badge goes on a block, and where the note text above it goes, if anywhere.</summary>
public readonly record struct FingerBadgePlacement(float CenterY, bool IsOutsideBlock, float? NoteTextTop, bool IsVisible = true);
