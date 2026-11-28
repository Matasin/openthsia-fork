using ImGuiNET;
using Openthesia.Core;
using System.Numerics;

namespace Openthesia.Ui.Helpers;

/// <summary>
/// The flat palette the redesigned screens are drawn from. The hand colours stay as they were — they
/// are what the app looks like — but everything around them is one set of greys instead of a
/// different one per screen.
/// </summary>
public static class Palette
{
    public static readonly Vector4 Canvas = ImGuiTheme.HtmlToVec4("#0A0B0D");
    public static readonly Vector4 Rail = ImGuiTheme.HtmlToVec4("#101217");
    public static readonly Vector4 Panel = ImGuiTheme.HtmlToVec4("#14171C");
    public static readonly Vector4 Inset = ImGuiTheme.HtmlToVec4("#0F1216");
    public static readonly Vector4 Hairline = new(1, 1, 1, 0.07f);
    public static readonly Vector4 InsetLine = new(1, 1, 1, 0.06f);

    /// <summary>The dot between figures in a meta row — present, but not read as a character.</summary>
    public static readonly Vector4 Divider = ImGuiTheme.HtmlToVec4("#2E353F");

    public static readonly Vector4 Text = ImGuiTheme.HtmlToVec4("#E8EBF0");
    public static readonly Vector4 Secondary = ImGuiTheme.HtmlToVec4("#98A1AE");

    /// <summary>The faintest text that still reads on <see cref="Panel"/>. Do not go darker.</summary>
    public static readonly Vector4 Tertiary = ImGuiTheme.HtmlToVec4("#8A93A1");

    public static readonly Vector4 Clean = ImGuiTheme.HtmlToVec4("#15CB44");

    /// <summary>Type set on a green fill. White on #15CB44 is too weak to read at button size.</summary>
    public static readonly Vector4 OnClean = ImGuiTheme.HtmlToVec4("#06210C");
    public static readonly Vector4 Rough = ImGuiTheme.HtmlToVec4("#D4084A");
    public static readonly Vector4 Unplayed = new(1, 1, 1, 0.10f);

    /// <summary>
    /// <see cref="Rough"/> set in type. As a fill it is the left hand; at text size it sits at 3.4:1
    /// on the panel, which is below the line, so figures and labels use this instead.
    /// </summary>
    public static readonly Vector4 RoughText = ImGuiTheme.HtmlToVec4("#FF4D77");

    /// <summary>
    /// The small caps labels. #9AA1AB clears 4.5:1 on every surface here; the labels name the figures
    /// they sit over, and are read from the piano bench.
    /// </summary>
    public static readonly Vector4 Label = ImGuiTheme.HtmlToVec4("#9AA1AB");

    /// <summary>
    /// Rough, in progress, still to fix. Crimson is the left hand, so a warning cannot be crimson too.
    /// </summary>
    public static readonly Vector4 Warning = ImGuiTheme.HtmlToVec4("#F0A030");

    /// <summary>The selected row in a list: a green tint dark enough to keep white type on it.</summary>
    public static readonly Vector4 Selected = ImGuiTheme.HtmlToVec4("#16271D");

    public static uint U32(Vector4 color) => ImGui.GetColorU32(color);

    /// <summary>WCAG contrast ratio of two opaque colours, 1 to 21.</summary>
    public static float Contrast(Vector4 a, Vector4 b)
    {
        float lighter = MathF.Max(Luminance(a), Luminance(b));
        float darker = MathF.Min(Luminance(a), Luminance(b));
        return (lighter + 0.05f) / (darker + 0.05f);
    }

    private static float Luminance(Vector4 color) =>
        0.2126f * Linear(color.X) + 0.7152f * Linear(color.Y) + 0.0722f * Linear(color.Z);

    private static float Linear(float channel) => channel <= 0.04045f
        ? channel / 12.92f
        : MathF.Pow((channel + 0.055f) / 1.055f, 2.4f);
}
