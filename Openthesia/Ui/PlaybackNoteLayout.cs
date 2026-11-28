using System.Globalization;
using System.Numerics;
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

        // Held at an edge, the badge has left its spot on the block, so the text would collide with it.
        if (noteTextHeight <= 0 || center != anchored)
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

    /// <summary>The C1-C8 labels along the top of the note area. Badges and the side panel start below it.</summary>
    public static float LaneLabelRowHeight(float scale) => 24f * scale;

    /// <summary>The side panel hung under the lane labels: drawn from the top, C7 and C8 ran over its edge.</summary>
    public static float SidePanelTop(float noteAreaTop, float scale) => noteAreaTop + LaneLabelRowHeight(scale) + 8f * scale;

    /// <summary>
    /// One 20 px badge on every block. Black keys are where finger choice matters most, so their badge
    /// is not shrunk to the narrow block: it overflows it, drawn above the block.
    /// </summary>
    public static float FingerBadgeRadius(bool isBlackKey, float scale, float blockWidth) => 10f * scale;

    /// <summary>Height of a band that holds content of a given height with padding above and below.</summary>
    public static float BandHeight(float contentHeight, float padding) => contentHeight + padding * 2;

    /// <summary>Where a stretch of the piece falls on a strip drawn from left over width, clamped to it.</summary>
    public static (float From, float To) SpanX(double startSeconds, double endSeconds, double duration, float left, float width)
    {
        if (duration <= 0)
        {
            return (left, left);
        }

        float from = left + (float)Math.Clamp(startSeconds / duration, 0, 1) * width;
        float to = left + (float)Math.Clamp(endSeconds / duration, 0, 1) * width;
        return (from, to);
    }

    /// <summary>
    /// Whether text on a block of this colour should be dark. Chosen by contrast, so a note name is
    /// readable on the green hand (white there was 1.45:1) and on the crimson one alike.
    /// </summary>
    public static bool IsDarkTextOn(Vector4 color)
    {
        double background = RelativeLuminance(color);
        double againstWhite = 1.05 / (background + 0.05);
        double againstDark = (background + 0.05) / (RelativeLuminance(new Vector4(0x0B / 255f, 0x0C / 255f, 0x0E / 255f, 1)) + 0.05);
        return againstDark > againstWhite;
    }

    private static double RelativeLuminance(Vector4 color)
    {
        static double Channel(float c) => c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        return 0.2126 * Channel(color.X) + 0.7152 * Channel(color.Y) + 0.0722 * Channel(color.Z);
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

    /// <summary>
    /// The piece's best so far, under this run's figure. Empty while there is no best: "first time"
    /// stayed on after a scored run and read as if the run had not counted.
    /// </summary>
    public static string RunCaption(float? bestAccuracy, int attempts) =>
        bestAccuracy is { } best
            ? $"BEST {best * 100:0}% · {attempts} {(attempts == 1 ? "TRY" : "TRIES")}"
            : "";

    /// <summary>Runs are banked when they end, so today's minutes add the run still going.</summary>
    public static double TodayMinutes(double bankedMinutes, double currentRunSeconds) =>
        bankedMinutes + currentRunSeconds / 60;

    public static string Accuracy(int correct, int wrong)
    {
        int total = correct + wrong;
        if (total == 0)
        {
            return "no notes yet";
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

    private const int MaxChipNameLength = 12;

    /// <summary>Header chip for a partial track choice, so silent accompaniment has a visible reason.</summary>
    public static string TracksChip(IReadOnlyList<(string Name, bool IsAudible)> tracks)
    {
        int audible = tracks.Count(track => track.IsAudible);
        if (tracks.Count <= 1 || audible == tracks.Count)
        {
            return "";
        }

        if (audible == 0)
        {
            return "ALL MUTED";
        }

        // A long instrument name ran into the clock at 1440 px, so only a short one is named.
        string name = tracks.First(track => track.IsAudible).Name;
        return audible == 1 && name.Length <= MaxChipNameLength
            ? $"{name.ToUpperInvariant()} ONLY"
            : $"{audible} OF {tracks.Count} TRACKS";
    }

    public static string FreePlayHint(bool hasInput) => hasInput
        ? "Play any key. Notes rise from the keyboard."
        : "No MIDI keyboard chosen. Choose one in Devices, then play any key.";

    /// <summary>Auto hands discards saved hand edits, so it asks first when there are any.</summary>
    public static bool ShouldConfirmAutoHands(bool hasSavedEdits) => hasSavedEdits;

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
