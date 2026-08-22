using ImGuiNET;
using Openthesia.Core;
using Openthesia.Ui.Helpers;
using System.Numerics;

namespace Openthesia.Ui.Windows;

/// <summary>
/// The screen a piece is played on: a rail across the top, the sections under it, the notes falling
/// over the keyboard. The chrome is drawn outside the canvas child so it is never clipped by it.
/// </summary>
public class MidiPlaybackWindow : ImGuiWindow
{
    public MidiPlaybackWindow()
    {
        _id = Enums.Windows.MidiPlayback.ToString();
        _active = false;
    }

    protected override void OnImGui()
    {
        ImGui.GetWindowDrawList().AddRectFilled(Vector2.Zero, _io.DisplaySize, Palette.U32(Palette.Canvas));

        PracticeChrome.BeginFrame();
        float top = PracticeChrome.U(PracticeChrome.RailHeight + PracticeChrome.RibbonHeight);
        float keyboard = PracticeChrome.U(PracticeChrome.KeyboardHeight);

        var canvasSize = new Vector2(_io.DisplaySize.X, _io.DisplaySize.Y - top - keyboard);

        ImGui.SetCursorPos(new Vector2(0, top));
        if (ImGui.BeginChild("Screen", canvasSize))
        {
            ScreenCanvas.RenderCanvas();
            ImGui.EndChild();
        }

        DrawKeyboardLine(top + canvasSize.Y);

        ImGui.SetCursorPos(new Vector2(0, top + canvasSize.Y));
        if (ImGui.BeginChild("Keyboard", new Vector2(_io.DisplaySize.X, keyboard)))
        {
            PianoRenderer.RenderKeyboard();
            ImGui.EndChild();
        }

        // Last, so the rail sits over anything the canvas drew up against it.
        PracticeChrome.DrawTopRail();
        PracticeChrome.DrawSectionRibbon();
        ScreenCanvas.DrawPracticePanelIfOpen();
    }

    /// <summary>The line a note is answered on, faded out at both ends so it reads as light.</summary>
    private void DrawKeyboardLine(float y)
    {
        var drawList = ImGui.GetForegroundDrawList();
        float width = _io.DisplaySize.X;
        uint lit = Palette.U32(Settings.ThemeManager.RightHandCol);
        uint clear = Palette.U32(Settings.ThemeManager.RightHandCol with { W = 0 });
        float thickness = PracticeChrome.U(3);

        drawList.AddRectFilledMultiColor(new Vector2(0, y), new Vector2(width * 0.12f, y + thickness),
            clear, lit, lit, clear);
        drawList.AddRectFilled(new Vector2(width * 0.12f, y), new Vector2(width * 0.88f, y + thickness), lit);
        drawList.AddRectFilledMultiColor(new Vector2(width * 0.88f, y), new Vector2(width, y + thickness),
            lit, clear, clear, lit);
    }
}
