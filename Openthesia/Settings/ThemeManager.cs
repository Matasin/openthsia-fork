using System.Numerics;
using Openthesia.Core;
using Openthesia.Enums;

namespace Openthesia.Settings;

public static class ThemeManager
{
    public static Themes Theme { get; private set; } = Themes.Sky;
    public static Vector4 MainBgCol = ImGuiTheme.HtmlToVec4("#1F2937");
    public static Vector4 RightHandCol = ImGuiTheme.HtmlToVec4("#15CB44");
    public static Vector4 LeftHandCol = ImGuiTheme.HtmlToVec4("#D4084A");

    /// <summary>
    /// Ready-made pairs for the hands. Red against green is the pairing eight percent of men cannot
    /// tell apart, and it is the one every piano app reaches for first.
    /// </summary>
    public static readonly (string Name, string Left, string Right)[] HandColorPresets =
    [
        ("Classic", "#D4084A", "#15CB44"),
        ("Colourblind safe", "#0C7BDC", "#FFAA33"),
        ("High contrast", "#8E7CC3", "#FFE066"),
        ("Ink", "#5B6B7F", "#E8EDF2"),
    ];

    public static void ApplyHandColorPreset(int index)
    {
        if (index < 0 || index >= HandColorPresets.Length)
        {
            return;
        }

        LeftHandCol = ImGuiTheme.HtmlToVec4(HandColorPresets[index].Left);
        RightHandCol = ImGuiTheme.HtmlToVec4(HandColorPresets[index].Right);
    }

    public static void SetTheme(Themes theme)
    {
        switch (theme)
        {
            case Themes.Sky:
                MainBgCol = ImGuiTheme.HtmlToVec4("#1F2937");
                RightHandCol = ImGuiTheme.HtmlToVec4("#15CB44");
                LeftHandCol = ImGuiTheme.HtmlToVec4("#D4084A");
                break;

            case Themes.Volcano:
                MainBgCol = ImGuiTheme.HtmlToVec4("#151617");
                RightHandCol = ImGuiTheme.HtmlToVec4("#E51C1C");
                LeftHandCol = ImGuiTheme.HtmlToVec4("#D4084A");
                break;
            case Themes.Synthesia:
                MainBgCol = ImGuiTheme.HtmlToVec4("#313131");
                RightHandCol = ImGuiTheme.HtmlToVec4("#87C853");
                LeftHandCol = ImGuiTheme.HtmlToVec4("#D4084A");
                break;
        }
        Theme = theme;
        ImGuiTheme.PushTheme();
    }
}
