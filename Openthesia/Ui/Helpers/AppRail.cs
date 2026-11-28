using IconFonts;
using ImGuiNET;
using Openthesia.Core;
using Openthesia.Settings;
using System.Numerics;

namespace Openthesia.Ui.Helpers;

/// <summary>
/// The column down the left of every screen outside a piece. Four screens reached from a splash
/// meant going home to get anywhere; the rail means every screen is one click from every other.
/// Each destination carries its name: a circle and a bar chart do not say "free play" or "last session".
/// </summary>
public static class AppRail
{
    /// <summary>Rail width, unscaled. Everything else on a screen is laid out to the right of it.</summary>
    public const float Width = 88f;

    private static readonly (string Icon, Enums.Windows Window, string Label)[] _destinations =
    [
        (FontAwesome6.House, Enums.Windows.Home, "Home"),
        (FontAwesome6.ListUl, Enums.Windows.MidiBrowser, "Library"),
        (FontAwesome6.CircleDot, Enums.Windows.PlayMode, "Free play"),
        (FontAwesome6.ChartSimple, Enums.Windows.SessionSummary, "Last session"),
    ];

    private static readonly (string Icon, Enums.Windows Window, string Label) _settings =
        (FontAwesome6.Gear, Enums.Windows.Settings, "Settings");

    /// <summary>The names under the icons, top to bottom.</summary>
    public static IReadOnlyList<string> Labels =>
        _destinations.Select(destination => destination.Label).Append(_settings.Label).ToList();

    public static float Scaled => ImGuiUtils.Scaled(Width);

    public static void Draw(Enums.Windows current)
    {
        var io = ImGui.GetIO();
        float width = Scaled;
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(Vector2.Zero, new Vector2(width, io.DisplaySize.Y), Palette.U32(Palette.Rail));
        drawList.AddLine(new Vector2(width, 0), new Vector2(width, io.DisplaySize.Y), Palette.U32(Palette.Hairline));

        // Icon above, name below, one target: 48px wide at least, tall enough for both.
        var target = new Vector2(width - ImGuiUtils.Scaled(12), ImGuiUtils.Scaled(58));
        float left = (width - target.X) / 2;
        float y = ImGuiUtils.Scaled(22);

        // The mark, which is the app saying which app it is and nothing else.
        float mark = ImGuiUtils.Scaled(34);
        var markMin = new Vector2((width - mark) / 2, y);
        drawList.AddRectFilled(markMin, markMin + new Vector2(mark), Palette.U32(Palette.Clean), ImGuiUtils.Scaled(9));

        using (AutoFont glyph = new(FontController.GetFontOfSize(17)))
        {
            var size = ImGui.CalcTextSize(FontAwesome6.Music);
            drawList.AddText(markMin + new Vector2(mark) / 2 - size / 2, Palette.U32(Palette.OnClean), FontAwesome6.Music);
        }

        y += mark + ImGuiUtils.Scaled(16);

        foreach (var (icon, window, label) in _destinations)
        {
            DrawDestination(icon, window, label, current, new Vector2(left, y), target);
            y += target.Y + ImGuiUtils.Scaled(6);
        }

        float bottom = io.DisplaySize.Y - ImGuiUtils.Scaled(22) - target.Y - ImGuiUtils.Scaled(26);
        DrawDestination(_settings.Icon, _settings.Window, _settings.Label, current, new Vector2(left, bottom), target);

        // Whether a keyboard is actually plugged in, which is worth a glance from anywhere.
        float dot = ImGuiUtils.Scaled(8);
        var dotAt = new Vector2(width / 2, bottom + target.Y + ImGuiUtils.Scaled(18));
        drawList.AddCircleFilled(dotAt, dot / 2,
            Palette.U32(DevicesManager.IDevice == null ? Palette.Unplayed : Palette.Clean));

        if (ImGui.IsMouseHoveringRect(dotAt - new Vector2(dot * 2), dotAt + new Vector2(dot * 2)))
        {
            ImGui.SetTooltip(DevicesManager.IDevice == null ? "No keyboard connected" : "Keyboard connected");
        }
    }

    private static void DrawDestination(
        string icon, Enums.Windows window, string label, Enums.Windows current, Vector2 origin, Vector2 size)
    {
        bool selected = window == current;
        var drawList = ImGui.GetWindowDrawList();

        ImGui.SetCursorScreenPos(origin);
        if (ImGui.InvisibleButton($"##rail {window}", size) && !selected)
        {
            WindowsManager.SetWindow(window);
        }

        bool hovered = ImGui.IsItemHovered();
        float radius = ImGuiUtils.Scaled(12);

        if (selected)
        {
            drawList.AddRectFilled(origin, origin + size, Palette.U32(Palette.Clean with { W = 0.14f }), radius);
        }
        else if (hovered)
        {
            drawList.AddRectFilled(origin, origin + size, Palette.U32(Palette.Hairline), radius);
        }

        var color = selected ? Palette.Clean : hovered ? Palette.Text : Palette.Label;

        using (AutoFont icons = new(FontController.Font16_Icon16))
        {
            var iconSize = ImGui.CalcTextSize(icon);
            drawList.AddText(new Vector2(origin.X + (size.X - iconSize.X) / 2, origin.Y + ImGuiUtils.Scaled(10)),
                Palette.U32(color), icon);
        }

        using (AutoFont name = new(FontController.GetFontOfSize(13)))
        {
            var labelSize = ImGui.CalcTextSize(label);
            drawList.AddText(new Vector2(origin.X + (size.X - labelSize.X) / 2, origin.Y + size.Y - ImGuiUtils.Scaled(8) - labelSize.Y),
                Palette.U32(color), label);
        }
    }
}
