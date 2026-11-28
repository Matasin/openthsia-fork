namespace Openthesia.Ui.Helpers;

/// <summary>
/// The tracked mono small caps every panel is titled in, sized so they read from the piano bench.
/// </summary>
/// <remarks>
/// ImGui bakes a font so that ascent + descent equals the size asked for. JetBrains Mono's ascent +
/// descent is 1.32 em, so a "12px" ImGui mono font has a 9px em and a 6.6px cap height. These sizes
/// are ImGui sizes chosen for a 12px (and 11px) em.
/// </remarks>
public static class LabelStyle
{
    /// <summary>JetBrains Mono's ascent + descent (1020 + 300 units) over its 1000-unit em.</summary>
    public const float MonoHeightPerEm = 1.32f;

    /// <summary>Panel titles, stat names, column headings. Unscaled ImGui size: a 12px em.</summary>
    public const float Size = 16f;

    /// <summary>Scale ticks and legends under a figure: an 11.4px em. Never smaller than this.</summary>
    public const float SmallSize = 15f;

    /// <summary>Extra advance per glyph, as a fraction of the font size.</summary>
    public const float TrackingEm = 0.08f;

    /// <summary>The em, in pixels, of mono baked at an ImGui size.</summary>
    public static float EmPixels(float imGuiSize) => imGuiSize / MonoHeightPerEm;
}
