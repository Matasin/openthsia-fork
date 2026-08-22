using ImGuiNET;

namespace Openthesia.Core;

/// <summary>
/// The baked fonts. Two families: Space Grotesk for anything that reads as language, JetBrains Mono
/// for anything that is a number or a machine label. Every size is baked at load, so the ladder is
/// short on purpose — an atlas is not free.
/// </summary>
public static class FontController
{
    /// <summary>
    /// dpi scale factor to handle ui size and position
    /// </summary>
    public static float DSF = 1f;

    /// <summary>Sizes Space Grotesk is baked at, ascending. Anything asked for snaps to one of them.</summary>
    public static readonly int[] UiSizes = [13, 15, 17, 20, 22, 25, 30, 48, 64];

    /// <summary>Sizes JetBrains Mono is baked at, ascending.</summary>
    public static readonly int[] MonoSizes = [11, 12, 15, 19];

    public static ImFontPtr Title;
    public static ImFontPtr BigIcon;
    public static ImFontPtr Font16_Icon12;
    public static ImFontPtr Font16_Icon16;

    public static readonly List<ImFontPtr> FontSizes = new();
    public static readonly List<ImFontPtr> MonoFonts = new();

    /// <summary>Mono at label size with the letters tracked apart, for the small caps headings.</summary>
    public static ImFontPtr Label;

    public static ImFontPtr LabelSmall;

    /// <summary>Space Grotesk at the baked size nearest the one asked for.</summary>
    public static ImFontPtr GetFontOfSize(int size) => FontSizes[NearestIndex(UiSizes, size)];

    /// <summary>JetBrains Mono at the baked size nearest the one asked for.</summary>
    public static ImFontPtr Mono(int size) => MonoFonts[NearestIndex(MonoSizes, size)];

    private static int NearestIndex(int[] sizes, int wanted)
    {
        int best = 0;

        for (int index = 1; index < sizes.Length; index++)
        {
            if (Math.Abs(sizes[index] - wanted) < Math.Abs(sizes[best] - wanted))
            {
                best = index;
            }
        }

        return best;
    }
}
