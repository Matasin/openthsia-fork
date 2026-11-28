using IconFonts;
using ImGuiNET;
using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core;
using Openthesia.Core.Midi;
using Openthesia.Settings;
using Openthesia.Ui.Helpers;
using Openthesia.Ui.Windows;
using System.Numerics;
using Veldrid;

namespace Openthesia.Ui;

/// <summary>
/// Everything around the falling notes on the practice screen: a rail across the top, the piece cut
/// into sections under it, and read-outs floating over the canvas where they cover nothing.
///
/// Drawn outside the canvas child so the rail is not clipped by it and the notes are.
/// </summary>
public static class PracticeChrome
{
    public const float RailHeight = 60f;
    public const float RibbonHeight = 44f;
    public const float KeyboardHeight = 240f;

    private const float DesignHeight = 1080f;

    private static float _unit = 1f;

    /// <summary>Layout unit for this frame: a scaled pixel, shrunk again if the window is short.</summary>
    public static float Unit => _unit;

    public static void BeginFrame()
    {
        _unit = Math.Min(FontController.DSF, ImGui.GetIO().DisplaySize.Y / DesignHeight);
    }

    public static float U(float value) => value * _unit;

    public static void DrawTopRail()
    {
        var io = ImGui.GetIO();
        float height = U(RailHeight);
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(Vector2.Zero, new Vector2(io.DisplaySize.X, height), Palette.U32(Palette.Rail));
        drawList.AddLine(new Vector2(0, height), new Vector2(io.DisplaySize.X, height), Palette.U32(Palette.Hairline));

        float padding = U(20);
        float square = U(38);
        float middle = height / 2;

        if (IconButton(FontAwesome6.ChevronLeft, new Vector2(padding, middle - square / 2), square, false)
            || ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            ScreenCanvas.Stop();

            if (WindowsManager.Window == Enums.Windows.MidiPlayback)
            {
                WindowsManager.SetWindow(Enums.Windows.MidiBrowser);
            }
            return;
        }

        DrawTitle(new Vector2(padding + square + U(20), middle));
        DrawTransport(io.DisplaySize.X / 2, middle, square);
        DrawRailTools(io.DisplaySize.X - padding, middle, square);
    }

    private static void DrawTitle(Vector2 origin, float middle = 0)
    {
        using (AutoFont title = new(FontController.GetFontOfSize(17)))
        {
            Cards.Text(new Vector2(origin.X, origin.Y - U(17)),
                Path.GetFileNameWithoutExtension(MidiFileData.FileName), Palette.Text);
        }

        int sections = MidiFileData.SectionTimes.Count + 1;
        int bars = Math.Max(1, MidiFileData.BeatTimes.Count / BeatGrid.BeatsPerBar);

        using (AutoFont mono = new(FontController.Mono(11)))
        {
            Cards.Text(new Vector2(origin.X, origin.Y + U(2)),
                $"{sections} SECTIONS · {bars} BARS · {MidiFileData.Notes.Count} NOTES", Palette.Tertiary);
        }
    }

    private static void DrawTransport(float centre, float middle, float square)
    {
        float play = U(46);
        float gap = U(10);

        // Back to the top as a fresh attempt: the run that just happened is banked on the way.
        if (IconButton(FontAwesome6.RotateLeft,
            new Vector2(centre - play / 2 - (gap + square) * 2, middle - square / 2), square, false))
        {
            ScreenCanvas.Restart();
            return;
        }
        ImGui.SetItemTooltip("Start the piece again from the top");

        if (IconButton(FontAwesome6.BackwardStep, new Vector2(centre - play / 2 - gap - square, middle - square / 2),
            square, false))
        {
            ScreenCanvas.JumpTo(PracticeLoop.PreviousSectionStart(MidiPlayer.Seconds, ScreenCanvas.Duration));
        }

        var playAt = new Vector2(centre - play / 2, middle - play / 2);
        bool running = MidiPlayer.IsPlaybackRequested;

        ImGui.SetCursorScreenPos(playAt);
        ImGui.PushStyleColor(ImGuiCol.Button, Palette.Clean);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGuiUtils.DarkenColor(Palette.Clean, 0.15f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, ImGuiUtils.DarkenColor(Palette.Clean, 0.3f));
        ImGui.PushStyleColor(ImGuiCol.Text, Palette.OnClean);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, play / 2);

        using (AutoFont icons = new(FontController.Font16_Icon16))
        {
            // Space is answered by the canvas, which also cancels a count-in. Twice would cancel out.
            if (ImGui.Button($"{(running ? FontAwesome6.Pause : FontAwesome6.Play)}##transport", new Vector2(play)))
            {
                if (running)
                {
                    MidiPlayer.PausePlayback();
                }
                else
                {
                    MidiPlayer.RequestPlayback();
                }
            }
        }

        ImGui.PopStyleVar();
        ImGui.PopStyleColor(4);

        if (IconButton(FontAwesome6.ForwardStep, new Vector2(centre + play / 2 + gap, middle - square / 2),
            square, false))
        {
            ScreenCanvas.JumpTo(PracticeLoop.NextSectionStart(MidiPlayer.Seconds, ScreenCanvas.Duration));
        }

        using (AutoFont mono = new(FontController.Mono(15)))
        {
            float x = centre + play / 2 + gap + square + U(18);
            string now = Clock(MidiPlayer.Seconds);
            Cards.Text(new Vector2(x, middle - ImGui.GetTextLineHeight() / 2), now, Palette.Text);
            Cards.Text(new Vector2(x + ImGui.CalcTextSize(now).X, middle - ImGui.GetTextLineHeight() / 2),
                $" / {Clock(ScreenCanvas.Duration)}", Palette.Tertiary);
        }
    }

    private static void DrawRailTools(float right, float middle, float square)
    {
        float gap = U(8);
        float x = right - square;

        if (IconButton(FontAwesome6.Expand, new Vector2(x, middle - square / 2), square, false))
        {
            Program._window.WindowState = Program._window.WindowState == WindowState.BorderlessFullScreen
                ? WindowState.Normal
                : WindowState.BorderlessFullScreen;
        }
        x -= square + gap;

        if (IconButton(FontAwesome6.Sliders, new Vector2(x, middle - square / 2), square,
            ScreenCanvas.IsPracticePanelOpen))
        {
            ScreenCanvas.TogglePracticePanel();
        }
        ImGui.SetItemTooltip("Tempo, tracks, accuracy and hold");
        x -= square + gap;

        if (IconButton(ScreenCanvasControls.ShowFingerings ? FontAwesome6.Eye : FontAwesome6.EyeSlash,
            new Vector2(x, middle - square / 2), square, ScreenCanvasControls.ShowFingerings))
        {
            ScreenCanvasControls.SetShowFingerings(!ScreenCanvasControls.ShowFingerings);
        }
        ImGui.SetItemTooltip(ScreenCanvasControls.ShowFingerings ? "Hide finger numbers" : "Show finger numbers");
        x -= square + gap;

        if (ScreenCanvasControls.IsLearningMode &&
            IconButton(FontAwesome6.Clock, new Vector2(x, middle - square / 2), square, CoreSettings.CountIn))
        {
            CoreSettings.SetCountIn(!CoreSettings.CountIn);
        }
        if (ScreenCanvasControls.IsLearningMode)
        {
            ImGui.SetItemTooltip("Count a bar in before a run or a repeat starts");
            x -= square + gap;
        }

        if (ScreenCanvasControls.IsEditMode)
        {
            if (IconButton(FontAwesome6.WandMagicSparkles, new Vector2(x, middle - square / 2), square, false))
            {
                MidiEditing.GenerateAutoFingerings();
                MidiEditing.SaveData();
            }
            ImGui.SetItemTooltip("Generate fingering suggestions, keeping manual fingers");
            x -= square + gap;

            if (IconButton(FontAwesome6.WandMagic, new Vector2(x, middle - square / 2), square, false))
            {
                HandAssignments.ApplyAutoSplit();
                MidiEditing.SaveData();
            }
            ImGui.SetItemTooltip("Separate the hands automatically again, discarding manual edits");
            x -= square + gap;
        }

        if (IconButton(FontAwesome6.Stopwatch, new Vector2(x, middle - square / 2), square, CoreSettings.Metronome))
        {
            CoreSettings.SetMetronome(!CoreSettings.Metronome);
        }
        ImGui.SetItemTooltip("Click on the beat");
        x -= square + gap;

        if (IconButton(CoreSettings.MutedOutput ? FontAwesome6.VolumeXmark : FontAwesome6.VolumeHigh,
            new Vector2(x, middle - square / 2), square, false))
        {
            CoreSettings.SetMutedOutput(!CoreSettings.MutedOutput);
            MidiPlayer.SoundFontEngine?.ApplyOutputMute();

            if (CoreSettings.MutedOutput)
            {
                IOHandle.ReleaseHeldNotes();
            }
        }
        ImGui.SetItemTooltip("Silence Openthesia and play on your own piano");
        x -= square + gap;

        float hands = U(40);
        x -= hands * 2;
        DrawHandSwitch(new Vector2(x, middle - square / 2), hands, square);
        x -= gap;

        using (AutoFont mono = new(FontController.Mono(13)))
        {
            string tempo = $"TEMPO {MidiPlayer.Speed:0.00}x";
            float width = ImGui.CalcTextSize(tempo).X + U(24);
            x -= width;

            var at = new Vector2(x, middle - square / 2);
            ImGui.GetWindowDrawList().AddRectFilled(at, at + new Vector2(width, square),
                Palette.U32(new Vector4(1, 1, 1, 0.06f)), U(8));
            Cards.Text(at + new Vector2(U(12), (square - ImGui.GetTextLineHeight()) / 2), tempo, Palette.Secondary);
        }
    }

    private static void DrawHandSwitch(Vector2 origin, float width, float height)
    {
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRect(origin, origin + new Vector2(width * 2, height),
            Palette.U32(new Vector4(1, 1, 1, 0.09f)), U(8));

        using AutoFont mono = new(FontController.Mono(12));

        DrawHandHalf(origin, width, height, "L", Palette.RoughText, Palette.Rough,
            ScreenCanvasControls.LeftHandActive, () => ScreenCanvasControls.LeftHandActive =
                !ScreenCanvasControls.LeftHandActive);

        DrawHandHalf(origin + new Vector2(width, 0), width, height, "R", Palette.Clean, Palette.Clean,
            ScreenCanvasControls.RightHandActive, () => ScreenCanvasControls.RightHandActive =
                !ScreenCanvasControls.RightHandActive);
    }

    private static void DrawHandHalf(
        Vector2 origin, float width, float height, string label, Vector4 text, Vector4 fill, bool active, Action toggle)
    {
        var size = new Vector2(width, height);

        if (active)
        {
            ImGui.GetWindowDrawList().AddRectFilled(origin, origin + size, Palette.U32(fill with { W = 0.16f }));
        }

        ImGui.SetCursorScreenPos(origin);
        if (ImGui.InvisibleButton($"##hand{label}", size))
        {
            toggle();
            PracticePlan.Invalidate();
        }

        var textSize = ImGui.CalcTextSize(label);
        Cards.Text(origin + size / 2 - textSize / 2, label, active ? text : Palette.Tertiary);
    }

    /// <summary>
    /// The piece cut into its sections, coloured by how each went last pass, with the playhead
    /// riding over it. It is the progress bar and the map of the work at the same time.
    /// </summary>
    public static void DrawSectionRibbon()
    {
        var io = ImGui.GetIO();
        float top = U(RailHeight);
        float height = U(RibbonHeight);
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(new Vector2(0, top), new Vector2(io.DisplaySize.X, top + height),
            Palette.U32(ImGuiTheme.HtmlToVec4("#0D0F13")));
        drawList.AddLine(new Vector2(0, top + height), new Vector2(io.DisplaySize.X, top + height),
            Palette.U32(Palette.Hairline));

        float padding = U(20);
        float middle = top + height / 2;

        using (AutoFont label = new(FontController.LabelSmall))
        {
            Cards.Text(new Vector2(padding, middle - ImGui.GetTextLineHeight() / 2), "SECTIONS", Palette.Tertiary);
        }

        float legendWidth = U(300);
        float left = padding + U(90);
        float width = io.DisplaySize.X - left - padding - legendWidth;
        float duration = ScreenCanvas.Duration;

        // A window too narrow to hold the strip has nothing to draw and no button to place in it.
        if (duration <= 0 || width <= 0)
        {
            return;
        }

        var edges = new List<double> { 0 };
        edges.AddRange(MidiFileData.SectionTimes);
        edges.Add(duration);

        float bar = U(22);
        float barTop = middle - bar / 2;
        float gap = U(3);
        int clean = 0, rough = 0, blank = 0;

        /* The ribbon is the progress bar, so it has to answer a click the way one does: at the moment
           under the cursor, not at the start of the section that moment falls in. A real button takes
           the drag with it, which is what makes it scrub. */
        ImGui.SetCursorScreenPos(new Vector2(left, barTop));
        ImGui.InvisibleButton("##ribbon", new Vector2(width, bar));
        bool onRibbon = ImGui.IsItemHovered();
        double cursorSeconds = duration * Math.Clamp((io.MousePos.X - left) / width, 0, 1);

        if (ImGui.IsItemActive())
        {
            PracticeLoop.Clear();
            DrillQueue.Clear();
            ScreenCanvas.ScrubTo(cursorSeconds);
        }
        else if (ImGui.IsItemDeactivated())
        {
            // Counting in once the drag is over. Every frame of it would restart the count.
            ScreenCanvas.JumpTo(cursorSeconds);
        }

        using (AutoFont label = new(FontController.LabelSmall))
        {
            for (int section = 1; section < edges.Count; section++)
            {
                float from = left + (float)(edges[section - 1] / duration) * width;
                float to = left + (float)(edges[section] / duration) * width;

                float? accuracy = SectionGrades.For(section);
                if (accuracy is { } graded)
                {
                    if (PracticeGrade.IsClean(graded)) clean++; else rough++;
                }
                else
                {
                    blank++;
                }

                if (to - from < gap)
                {
                    continue;
                }

                var min = new Vector2(from, barTop);
                var max = new Vector2(to - gap, barTop + bar);
                bool hovered = onRibbon && io.MousePos.X >= from && io.MousePos.X < to;
                var color = Cards.GradeColor(accuracy);

                drawList.AddRectFilled(min, max, Palette.U32(color * (hovered ? 1.35f : 1f)), U(3));

                string letter = ((char)('A' + section - 1)).ToString();
                var letterSize = ImGui.CalcTextSize(letter);
                drawList.AddText((min + max) / 2 - letterSize / 2,
                    Palette.U32(accuracy == null ? Palette.Tertiary : Palette.Canvas), letter);

                if (!hovered)
                {
                    continue;
                }

                ImGui.SetTooltip(accuracy is { } shown
                    ? $"section {letter}  ·  {Clock(cursorSeconds)}  ·  {shown * 100:0}% last pass"
                    : $"section {letter}  ·  {Clock(cursorSeconds)}  ·  not played yet");
            }
        }

        float playhead = left + Math.Clamp(MidiPlayer.Seconds / duration, 0, 1) * width;
        drawList.AddRectFilled(new Vector2(playhead - U(1), barTop - U(6)),
            new Vector2(playhead + U(1), barTop + bar + U(6)), Palette.U32(Palette.Text));

        DrawLegend(io.DisplaySize.X - padding, middle, clean, rough, blank);
    }

    private static void DrawLegend(float right, float middle, int clean, int rough, int blank)
    {
        using AutoFont label = new(FontController.LabelSmall);

        var entries = new (Vector4 Color, string Text)[]
        {
            (Palette.Clean, $"CLEAN {clean}"),
            (Palette.Rough, $"ROUGH {rough}"),
            (Palette.Unplayed, $"NEW {blank}"),
        };

        float dot = U(8);
        float x = right;

        for (int entry = entries.Length - 1; entry >= 0; entry--)
        {
            var (color, text) = entries[entry];
            float width = dot + U(6) + ImGui.CalcTextSize(text).X;
            x -= width;

            ImGui.GetWindowDrawList().AddRectFilled(new Vector2(x, middle - dot / 2),
                new Vector2(x + dot, middle + dot / 2), Palette.U32(color), U(2));
            Cards.Text(new Vector2(x + dot + U(6), middle - ImGui.GetTextLineHeight() / 2), text, Palette.Tertiary);

            x -= U(16);
        }
    }

    /// <summary>Where in the piece the playhead is, and whether a stretch is on repeat.</summary>
    public static void DrawSectionBadge(Vector2 canvasOrigin)
    {
        var (number, count) = PracticeLoop.SectionNumberAt(MidiPlayer.Seconds);
        int firstBar = BarAt(MidiPlayer.Seconds);

        var at = canvasOrigin + new Vector2(U(24), U(38));

        using (AutoFont mono = new(FontController.Mono(11)))
        {
            string text = $"SECTION {number} / {count} · BAR {firstBar}";
            Cards.Text(at, text, Palette.Tertiary);
            at.X += ImGui.CalcTextSize(text).X + U(10);
        }

        if (!PracticeLoop.IsActive)
        {
            return;
        }

        DrawLoopPill(at);
    }

    private static void DrawLoopPill(Vector2 origin)
    {
        using AutoFont mono = new(FontController.Mono(11));

        string text = DrillQueue.IsActive
            ? $"DRILL {DrillQueue.Position + 1}/{DrillQueue.Count}"
            : "LOOPING";

        float height = U(26);
        float width = ImGui.CalcTextSize(text).X + U(24);
        var at = new Vector2(origin.X, origin.Y - U(6));

        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(at, at + new Vector2(width, height), Palette.U32(Palette.Clean with { W = 0.14f }),
            height / 2);
        drawList.AddRect(at, at + new Vector2(width, height), Palette.U32(Palette.Clean with { W = 0.3f }),
            height / 2);
        Cards.Text(at + new Vector2(U(12), (height - ImGui.GetTextLineHeight()) / 2), text, Palette.Clean);

        if (!DrillQueue.IsActive)
        {
            return;
        }

        float square = U(26);
        float x = at.X + width + U(8);

        if (IconButton(FontAwesome6.AngleLeft, new Vector2(x, at.Y), square, false))
        {
            GoTo(DrillQueue.Step(-1));
        }

        if (IconButton(FontAwesome6.AngleRight, new Vector2(x + square + U(6), at.Y), square, false))
        {
            GoTo(DrillQueue.Step(1));
        }

        if (IconButton(FontAwesome6.Xmark, new Vector2(x + (square + U(6)) * 2, at.Y), square, false))
        {
            DrillQueue.Clear();
            PracticeLoop.Clear();
        }
        ImGui.SetItemTooltip("Stop drilling and play the whole piece");
    }

    private static void GoTo(WeakSpot? spot)
    {
        if (spot is { } target)
        {
            ScreenCanvas.Drill(target.StartSeconds, target.EndSeconds);
        }
    }

    /// <summary>How this run is going, and how the day is going, out of the way of the notes.</summary>
    public static void DrawRunStats(Vector2 canvasOrigin, Vector2 canvasSize)
    {
        float right = canvasOrigin.X + canvasSize.X - U(24);
        float bottom = canvasOrigin.Y + canvasSize.Y - U(26);
        var score = ScoreBook.Best(MidiFileData.FilePath);

        using (AutoFont mono = new(FontController.Mono(11)))
        {
            string best = score == null
                ? "FIRST TIME"
                : $"BEST {score.BestAccuracy * 100:0}% · {score.Attempts} TRIES";
            Cards.TextRight(right, bottom - U(12), best, Palette.Tertiary);
        }

        using (AutoFont figure = new(FontController.GetFontOfSize(30)))
        {
            string accuracy = PracticeStats.TotalNotes == 0 ? "--" : $"{PracticeStats.Accuracy * 100:0}%";
            Cards.TextRight(right, bottom - U(56),
                accuracy, PracticeStats.TotalNotes == 0 ? Palette.Tertiary
                    : PracticeGrade.IsClean(PracticeStats.Accuracy) ? Palette.Clean : Palette.Text);
        }

        using (AutoFont label = new(FontController.LabelSmall))
        {
            Cards.TextRight(right, bottom - U(76), "THIS RUN", Palette.Tertiary);
        }

        DrawTodayStat(right - U(200), bottom);
    }

    private static void DrawTodayStat(float right, float bottom)
    {
        ImGui.GetWindowDrawList().AddLine(new Vector2(right + U(30), bottom - U(72)),
            new Vector2(right + U(30), bottom - U(20)), Palette.U32(new Vector4(1, 1, 1, 0.09f)));

        int goal = CoreSettings.DailyPracticeMinutes;
        double minutes = PracticeHistory.MinutesToday();
        int streak = PracticeHistory.StreakDays();

        using (AutoFont label = new(FontController.LabelSmall))
        {
            Cards.TextRight(right, bottom - U(76), "TODAY", Palette.Tertiary);
        }

        using (AutoFont figure = new(FontController.GetFontOfSize(30)))
        {
            Cards.TextRight(right, bottom - U(56), $"{minutes:0}",
                minutes >= goal ? Palette.Clean : Palette.Text);
        }

        using (AutoFont mono = new(FontController.Mono(11)))
        {
            Cards.TextRight(right, bottom - U(12),
                streak == 0 ? $"/ {goal} MIN" : $"/ {goal} MIN · {streak} DAY STREAK",
                streak == 0 ? Palette.Tertiary : Palette.RoughText);
        }
    }

    private static int BarAt(double seconds)
    {
        int beat = Math.Max(0, BeatGrid.IndexAt(MidiFileData.BeatTimes, seconds));
        return beat / BeatGrid.BeatsPerBar + 1;
    }

    /// <summary>The finger written against the next note with this number, or none.</summary>
    private static int FingerFor(int noteNumber)
    {
        double now = MidiPlayer.CurrentSeconds;

        for (int index = 0; index < MidiFileData.Notes.Count; index++)
        {
            var note = MidiFileData.Notes[index];
            if (note.NoteNumber != noteNumber)
            {
                continue;
            }

            double start = note.TimeAs<MetricTimeSpan>(MidiFileData.TempoMap).TotalSeconds;

            if (start >= now - 0.1)
            {
                return MidiEditing.GetFinger(index);
            }
        }

        return 0;
    }

    private static string Clock(double seconds) =>
        TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"mm\:ss");

    private static bool IconButton(string icon, Vector2 origin, float size, bool lit)
    {
        ImGui.SetCursorScreenPos(origin);
        ImGui.PushStyleColor(ImGuiCol.Button, lit ? Palette.Clean with { W = 0.16f } : new Vector4(1, 1, 1, 0.06f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1, 1, 1, 0.12f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(1, 1, 1, 0.18f));
        ImGui.PushStyleColor(ImGuiCol.Text, lit ? Palette.Clean : Palette.Secondary);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, U(8));

        using AutoFont icons = new(FontController.Font16_Icon12);
        bool clicked = ImGui.Button($"{icon}##rail {origin.X}", new Vector2(size));

        ImGui.PopStyleVar();
        ImGui.PopStyleColor(4);
        return clicked;
    }
}
