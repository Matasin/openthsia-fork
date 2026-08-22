using IconFonts;
using ImGuiNET;
using Openthesia.Core;
using Openthesia.Settings;
using System.Numerics;

namespace Openthesia.Ui.Helpers;

/// <summary>
/// The column down the left of every screen outside a piece. Four screens reached from a splash
/// meant going home to get anywhere; the rail means every screen is one click from every other.
/// </summary>
public static class AppRail
{
    /// <summary>Rail width, unscaled. Everything else on a screen is laid out to the right of it.</summary>
    public const float Width = 84f;

    private static readonly (string Icon, Enums.Windows Window, string Tooltip)[] _destinations =
    [
        (FontAwesome6.House, Enums.Windows.Home, "Home"),
        (FontAwesome6.ListUl, Enums.Windows.MidiBrowser, "Library"),
        (FontAwesome6.CircleDot, Enums.Windows.PlayMode, "Play mode"),
        (FontAwesome6.ChartSimple, Enums.Windows.SessionSummary, "Last session"),
    ];

    public static float Scaled => ImGuiUtils.Scaled(Width);

    public static void Draw(Enums.Windows current)
    {
        var io = ImGui.GetIO();
        float width = Scaled;
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(Vector2.Zero, new Vector2(width, io.DisplaySize.Y), Palette.U32(Palette.Rail));
        drawList.AddLine(new Vector2(width, 0), new Vector2(width, io.DisplaySize.Y), Palette.U32(Palette.Hairline));

        float button = ImGuiUtils.Scaled(48);
        float left = (width - button) / 2;
        float y = ImGuiUtils.Scaled(22);

        // The mark, which is the app saying which app it is and nothing else.
        float mark = ImGuiUtils.Scaled(34);
        drawList.AddRectFilled(new Vector2((width - mark) / 2, y), new Vector2((width + mark) / 2, y + mark),
            Palette.U32(Palette.Clean), ImGuiUtils.Scaled(9));
        y += mark + ImGuiUtils.Scaled(16);

        using (AutoFont icons = new(FontController.Font16_Icon16))
        {
            foreach (var (icon, window, tooltip) in _destinations)
            {
                DrawDestination(icon, window, tooltip, current, new Vector2(left, y), button);
                y += button + ImGuiUtils.Scaled(8);
            }

            float bottom = io.DisplaySize.Y - ImGuiUtils.Scaled(22) - button - ImGuiUtils.Scaled(26);
            DrawDestination(FontAwesome6.Gear, Enums.Windows.Settings, "Settings", current,
                new Vector2(left, bottom), button);

            // Whether a keyboard is actually plugged in, which is worth a glance from anywhere.
            float dot = ImGuiUtils.Scaled(8);
            drawList.AddCircleFilled(new Vector2(width / 2, bottom + button + ImGuiUtils.Scaled(18)), dot / 2,
                Palette.U32(DevicesManager.IDevice == null ? Palette.Unplayed : Palette.Clean));
        }
    }

    private static void DrawDestination(
        string icon, Enums.Windows window, string tooltip, Enums.Windows current, Vector2 origin, float size)
    {
        bool selected = window == current;

        ImGui.SetCursorScreenPos(origin);
        ImGui.PushStyleColor(ImGuiCol.Button, selected ? Palette.Clean with { W = 0.14f } : Vector4.Zero);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Palette.Hairline);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Palette.InsetLine);
        ImGui.PushStyleColor(ImGuiCol.Text, selected ? Palette.Clean : Palette.Tertiary);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, ImGuiUtils.Scaled(12));

        if (ImGui.Button($"{icon}##rail {window}", new Vector2(size)) && !selected)
        {
            WindowsManager.SetWindow(window);
        }

        ImGui.PopStyleVar();
        ImGui.PopStyleColor(4);
        ImGui.SetItemTooltip(tooltip);
    }
}
