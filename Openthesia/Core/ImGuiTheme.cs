using ImGuiNET;
using Openthesia.Settings;
using System.Numerics;
using Openthesia.Ui.Helpers;

namespace Openthesia.Core;

public static class ImGuiTheme
{
    public static ImGuiStylePtr Style;
    public static Vector4 Button = new Vector4(0.29f, 0.29f, 0.29f, .9f);
    public static Vector4 ButtonHovered = new Vector4(0.29f, 0.29f, 0.29f, .9f) * 1.2f;
    public static Vector4 ButtonActive = new Vector4(0.29f, 0.29f, 0.29f, .9f) * 1.5f;
    public static Vector4 DarkButton = ImGuiUtils.DarkenColor(Button, 0.5f);

    public static Vector4 HtmlToVec4(string htmlColor, float alpha = 1f)
    {
        if (htmlColor == null || htmlColor.Length != 7 || htmlColor[0] != '#')
            throw new ArgumentException("Invalid HTML color code");

        int r = Convert.ToInt32(htmlColor.Substring(1, 2), 16);
        int g = Convert.ToInt32(htmlColor.Substring(3, 2), 16);
        int b = Convert.ToInt32(htmlColor.Substring(5, 2), 16);

        return new Vector4(r / 255f, g / 255f, b / 255f, alpha);
    }

    public static void PushTheme()
    {
        Style = ImGui.GetStyle();
        Style.FrameRounding = 4;
        Style.FramePadding = new Vector2(5, 7);
        Style.WindowPadding = Vector2.Zero;
        Style.Colors[(int)ImGuiCol.Text] = Vector4.One;

        /* ImGui's default disabled text sits near 2.5:1 against this background, below the 4.5:1
           WCAG AA asks for. Secondary text carries file paths and note counts, so it has to be
           readable rather than merely present. */
        Style.Colors[(int)ImGuiCol.TextDisabled] = HtmlToVec4("#8A93A1");
        Style.Colors[(int)ImGuiCol.MenuBarBg] = HtmlToVec4("#101217");
        Style.Colors[(int)ImGuiCol.WindowBg] = HtmlToVec4("#0A0B0D");
        Style.Colors[(int)ImGuiCol.ChildBg] = Vector4.Zero;
        Style.Colors[(int)ImGuiCol.Border] = new Vector4(1, 1, 1, 0.07f);
        Style.Colors[(int)ImGuiCol.Button] = new Vector4(1, 1, 1, 0.06f);
        Style.Colors[(int)ImGuiCol.ButtonHovered] = new Vector4(1, 1, 1, 0.11f);
        Style.Colors[(int)ImGuiCol.ButtonActive] = new Vector4(1, 1, 1, 0.16f);
        Style.Colors[(int)ImGuiCol.TitleBgActive] = HtmlToVec4("#14171C");
        Style.Colors[(int)ImGuiCol.FrameBg] = new Vector4(1, 1, 1, 0.06f);
        Style.Colors[(int)ImGuiCol.FrameBgHovered] = new Vector4(1, 1, 1, 0.1f);
        Style.Colors[(int)ImGuiCol.FrameBgActive] = new Vector4(1, 1, 1, 0.14f);
        Style.Colors[(int)ImGuiCol.Header] = new Vector4(1, 1, 1, 0.08f);
        Style.Colors[(int)ImGuiCol.HeaderHovered] = new Vector4(1, 1, 1, 0.11f);
        Style.Colors[(int)ImGuiCol.HeaderActive] = new Vector4(1, 1, 1, 0.14f);
        Style.Colors[(int)ImGuiCol.CheckMark] = HtmlToVec4("#15CB44");
        Style.Colors[(int)ImGuiCol.SliderGrab] = HtmlToVec4("#E8EBF0");
        Style.Colors[(int)ImGuiCol.SliderGrabActive] = HtmlToVec4("#FFFFFF");
        Style.Colors[(int)ImGuiCol.Separator] = new Vector4(1, 1, 1, 0.07f);
        Style.Colors[(int)ImGuiCol.PopupBg] = HtmlToVec4("#14171C");
        Style.Colors[(int)ImGuiCol.TableRowBg] = HtmlToVec4("#0F1216");
        Style.Colors[(int)ImGuiCol.TableRowBgAlt] = HtmlToVec4("#14171C");
        Style.Colors[(int)ImGuiCol.ScrollbarBg] = Vector4.Zero;
        Style.Colors[(int)ImGuiCol.ScrollbarGrab] = new Vector4(1, 1, 1, 0.12f);
        Style.Colors[(int)ImGuiCol.ScrollbarGrabHovered] = new Vector4(1, 1, 1, 0.18f);
        Style.FrameRounding = 9;
        Style.PopupRounding = 10;
        Style.GrabRounding = 8;
        Style.CellPadding = new(10);
        Style.ScrollbarRounding = 6;
        Style.ScrollbarSize = 10;
    }

    public static void PushButton(Vector4 col, Vector4 hCol, Vector4 aCol)
    {
        Style.Colors[(int)ImGuiCol.Button] = col;
        Style.Colors[(int)ImGuiCol.ButtonHovered] = hCol;
        Style.Colors[(int)ImGuiCol.ButtonActive] = aCol;
    }

    public static void PopButton()
    {
        Style.Colors[(int)ImGuiCol.Button] = Button;
        Style.Colors[(int)ImGuiCol.ButtonHovered] = ButtonHovered;
        Style.Colors[(int)ImGuiCol.ButtonActive] = ButtonActive;
    }
}
