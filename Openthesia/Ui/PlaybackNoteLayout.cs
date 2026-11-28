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
}
