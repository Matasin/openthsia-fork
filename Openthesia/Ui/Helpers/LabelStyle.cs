namespace Openthesia.Ui.Helpers;

/// <summary>
/// The tracked mono small caps every panel is titled in. At 11px with 0.16em tracking they could
/// not be read from the piano bench; 12px with about 1px of tracking can.
/// </summary>
public static class LabelStyle
{
    /// <summary>Panel titles, stat names, column headings. Unscaled pixels.</summary>
    public const float Size = 12f;

    /// <summary>Scale ticks and legends, where a label sits under a figure. Never smaller than this.</summary>
    public const float SmallSize = 11f;

    /// <summary>Extra advance per glyph, as a fraction of the font size.</summary>
    public const float TrackingEm = 0.08f;
}
