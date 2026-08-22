using ImGuiNET;
using Openthesia.Core;
using Openthesia.Core.Midi;
using System.Numerics;

namespace Openthesia.Ui.Helpers;

/// <summary>
/// The pieces every redesigned screen is built from — a bordered panel, a tracked small caps label,
/// a progress ribbon, a meter. Drawn straight onto the draw list: there is no layout engine, and
/// every screen here places its own boxes anyway.
/// </summary>
public static class Cards
{
    /// <summary>Card corner radius, unscaled.</summary>
    public const float Radius = 14f;

    /// <summary>Inset card corner radius, unscaled.</summary>
    public const float InsetRadius = 11f;

    public static void Panel(Vector2 origin, Vector2 size)
    {
        var drawList = ImGui.GetWindowDrawList();
        float radius = ImGuiUtils.Scaled(Radius);
        drawList.AddRectFilled(origin, origin + size, Palette.U32(Palette.Panel), radius);
        drawList.AddRect(origin, origin + size, Palette.U32(Palette.Hairline), radius);
    }

    public static void Inset(Vector2 origin, Vector2 size)
    {
        var drawList = ImGui.GetWindowDrawList();
        float radius = ImGuiUtils.Scaled(InsetRadius);
        drawList.AddRectFilled(origin, origin + size, Palette.U32(Palette.Inset), radius);
        drawList.AddRect(origin, origin + size, Palette.U32(Palette.InsetLine), radius);
    }

    /// <summary>A heading set in tracked mono small caps, the way every panel is titled.</summary>
    public static void Label(Vector2 position, string text)
    {
        using AutoFont label = new(FontController.Label);
        ImGui.GetWindowDrawList().AddText(position, Palette.U32(Palette.Tertiary), text.ToUpperInvariant());
    }

    public static void Text(Vector2 position, string text, Vector4 color) =>
        ImGui.GetWindowDrawList().AddText(position, Palette.U32(color), text);

    public static void TextRight(float right, float top, string text, Vector4 color) =>
        Text(new Vector2(right - ImGui.CalcTextSize(text).X, top), text, color);

    public static void Mono(Vector2 position, string text, Vector4 color, int size = 12)
    {
        using AutoFont mono = new(FontController.Mono(size));
        ImGui.GetWindowDrawList().AddText(position, Palette.U32(color), text);
    }

    /// <summary>
    /// A meta row: figures in mono with a dot between them. Everything the design writes under a
    /// title reads this way, so it is one call rather than a dozen cursor positions.
    /// </summary>
    public static void MetaRow(Vector2 position, IReadOnlyList<(string Text, Vector4 Color)> parts, int size = 12)
    {
        using AutoFont mono = new(FontController.Mono(size));
        var drawList = ImGui.GetWindowDrawList();
        float gap = ImGuiUtils.Scaled(10);
        float x = position.X;

        for (int part = 0; part < parts.Count; part++)
        {
            if (part > 0)
            {
                drawList.AddText(new Vector2(x, position.Y), Palette.U32(Palette.Divider), "·");
                x += ImGui.CalcTextSize("·").X + gap;
            }

            drawList.AddText(new Vector2(x, position.Y), Palette.U32(parts[part].Color), parts[part].Text);
            x += ImGui.CalcTextSize(parts[part].Text).X + gap;
        }
    }

    /// <summary>The colour a stretch of music is drawn in, given how it last went.</summary>
    public static Vector4 GradeColor(float? accuracy) => accuracy is not { } graded
        ? Palette.Unplayed
        : PracticeGrade.IsClean(graded) ? Palette.Clean : Palette.Rough;

    /// <summary>
    /// A piece's sections as one strip, so how far in it is and where the rough parts are read at a
    /// glance from a list.
    /// </summary>
    public static void Ribbon(Vector2 origin, Vector2 size, IReadOnlyList<float?> sections, float gap)
    {
        var drawList = ImGui.GetWindowDrawList();
        float radius = MathF.Min(ImGuiUtils.Scaled(4), size.Y / 2);

        if (sections.Count == 0)
        {
            drawList.AddRectFilled(origin, origin + size, Palette.U32(Palette.Unplayed), radius);
            return;
        }

        float slot = size.X / sections.Count;

        for (int section = 0; section < sections.Count; section++)
        {
            float from = origin.X + section * slot;
            drawList.AddRectFilled(
                new Vector2(from, origin.Y),
                new Vector2(from + MathF.Max(1f, slot - gap), origin.Y + size.Y),
                Palette.U32(GradeColor(sections[section])),
                radius);
        }
    }

    /// <summary>A bar filled to a fraction of itself, for a goal that is part met.</summary>
    public static void Meter(Vector2 origin, Vector2 size, float fraction, Vector4 color)
    {
        var drawList = ImGui.GetWindowDrawList();
        float radius = size.Y / 2;
        drawList.AddRectFilled(origin, origin + size, Palette.U32(Palette.Hairline), radius);

        float filled = size.X * Math.Clamp(fraction, 0f, 1f);
        if (filled > 0)
        {
            drawList.AddRectFilled(origin, new Vector2(origin.X + filled, origin.Y + size.Y),
                Palette.U32(color), radius);
        }
    }

    /// <summary>
    /// A button drawn as the design draws them: a filled pill for the one thing to do next, an
    /// outlined one for everything beside it.
    /// </summary>
    public static bool Button(string label, Vector2 origin, Vector2 size, bool primary)
    {
        ImGui.SetCursorScreenPos(origin);

        if (primary)
        {
            ImGuiTheme.PushButton(Palette.Clean, ImGuiUtils.DarkenColor(Palette.Clean, 0.2f),
                ImGuiUtils.DarkenColor(Palette.Clean, 0.35f));
            ImGui.PushStyleColor(ImGuiCol.Text, Palette.OnClean);
        }
        else
        {
            ImGuiTheme.PushButton(Vector4.Zero, Palette.Hairline, Palette.InsetLine);
            ImGui.PushStyleColor(ImGuiCol.Text, Palette.Secondary);
        }

        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, ImGuiUtils.Scaled(11));
        bool clicked = ImGui.Button(label, size);
        ImGui.PopStyleVar();
        ImGui.PopStyleColor();
        ImGuiTheme.PopButton();

        if (!primary)
        {
            ImGui.GetWindowDrawList().AddRect(origin, origin + size, Palette.U32(Palette.Hairline),
                ImGuiUtils.Scaled(11));
        }

        return clicked;
    }
}
