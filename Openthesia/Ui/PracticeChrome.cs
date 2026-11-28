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
        string name = Path.GetFileNameWithoutExtension(MidiFileData.FileName);
        float titleWidth;

        using (AutoFont title = new(FontController.GetFontOfSize(17)))
        {
            Cards.Text(new Vector2(origin.X, origin.Y - U(17)), name, Palette.Text);
            titleWidth = ImGui.CalcTextSize(name).X;
        }

        int sections = MidiFileData.SectionTimes.Count + 1;
        int bars = Math.Max(1, MidiFileData.BeatTimes.Count / BeatGrid.BeatsPerBar);

        using (AutoFont mono = new(FontController.Mono(11)))
        {
            Cards.Text(new Vector2(origin.X, origin.Y + U(2)),
                $"{sections} SECTIONS · {bars} BARS · {MidiFileData.Notes.Count} NOTES", Palette.Tertiary);
        }

        DrawModeChip(new Vector2(origin.X + titleWidth + U(12), origin.Y - U(19)));
    }

    /// <summary>The mode the piece is open in, so whether it waits for the player is never a guess.</summary>
    public static PlayMode CurrentMode =>
        PlayScreenText.ModeOf(ScreenCanvasControls.IsLearningMode, ScreenCanvasControls.IsEditMode, DrillQueue.IsActive);

    /// <summary>Crimson is the left hand's colour, so a drill (rough spots) is marked in the warning amber.</summary>
    public static Vector4 ModeChipAccent(PlayMode mode) =>
        mode == PlayMode.Drill ? Palette.Warning : new Vector4(1, 1, 1, 0.22f);

    public static Vector4 StreakColor(int streak) => streak == 0 ? Palette.Tertiary : Palette.Warning;

    /// <summary>Legend under the ribbon, coloured exactly as the ribbon colours its sections.</summary>
    public static (Vector4 Color, string Text)[] LegendEntries(int clean, int rough, int blank) =>
    [
        (Cards.GradeColor(1f), $"CLEAN {clean}"),
        (Cards.GradeColor(0f), $"ROUGH {rough}"),
        (Cards.GradeColor(null), $"NEW {blank}"),
    ];

    private static void DrawModeChip(Vector2 origin)
    {
        var mode = CurrentMode;
        (int, int, int, int)? drill = DrillQueue.Current is { } spot
            ? (spot.FirstBar, spot.LastBar, DrillQueue.Position, DrillQueue.Count)
            : null;
        string text = PlayScreenText.ModeChip(mode, drill);

        using AutoFont label = new(FontController.Label);
        float height = U(22);
        var size = new Vector2(ImGui.CalcTextSize(text).X + U(16), height);
        var drawList = ImGui.GetWindowDrawList();

        ImGui.SetCursorScreenPos(origin);
        bool clicked = ImGui.InvisibleButton("##mode chip", size);
        bool hovered = ImGui.IsItemHovered();
        ImGui.SetItemTooltip("Change mode");

        var accent = ModeChipAccent(mode);
        drawList.AddRectFilled(origin, origin + size, Palette.U32(new Vector4(1, 1, 1, hovered ? 0.12f : 0.06f)), U(6));
        drawList.AddRect(origin, origin + size, Palette.U32(accent), U(6));
        Cards.Text(origin + new Vector2(U(8), (height - ImGui.GetTextLineHeight()) / 2), text, Palette.Text);

        if (clicked)
        {
            ScreenCanvas.Stop();
            WindowsManager.SetWindow(Enums.Windows.ModeSelection);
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

        // Arrange's two automatic tools sit, labelled, on its edit bar under the ribbon.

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
            string tempo = $"TEMPO {PlayScreenText.Tempo(MidiPlayer.Speed)}";
            float width = ImGui.CalcTextSize(tempo).X + U(24);
            x -= width;

            var at = new Vector2(x, middle - square / 2);
            ImGui.GetWindowDrawList().AddRectFilled(at, at + new Vector2(width, square),
                Palette.U32(new Vector4(1, 1, 1, 0.06f)), U(8));
            Cards.Text(at + new Vector2(U(12), (square - ImGui.GetTextLineHeight()) / 2), tempo, Palette.Secondary);

            DrawTracksChip(x - gap, middle, square);
        }
    }

    /// <summary>
    /// With part of the file silenced the screen looked the same as with all of it, so the choice is
    /// named in the header. Clicking it opens the panel where it is made.
    /// </summary>
    private static void DrawTracksChip(float right, float middle, float square)
    {
        var tracks = MidiChannels.Channels
            .Select(channel => (channel.Name, !MidiChannels.IsMuted(channel.Channel)))
            .ToList();
        string text = PlayScreenText.TracksChip(tracks);
        if (text.Length == 0)
        {
            return;
        }

        float width = ImGui.CalcTextSize(text).X + U(24);
        var at = new Vector2(right - width, middle - square / 2);
        ImGui.SetCursorScreenPos(at);
        bool clicked = ImGui.InvisibleButton("##tracks chip", new Vector2(width, square));
        bool hovered = ImGui.IsItemHovered();
        ImGui.SetItemTooltip("Choose which tracks play");

        ImGui.GetWindowDrawList().AddRectFilled(at, at + new Vector2(width, square),
            Palette.U32(new Vector4(1, 1, 1, hovered ? 0.12f : 0.06f)), U(8));
        Cards.Text(at + new Vector2(U(12), (square - ImGui.GetTextLineHeight()) / 2), text, Palette.Text);

        if (clicked && !ScreenCanvas.IsPracticePanelOpen)
        {
            ScreenCanvas.TogglePracticePanel();
        }
    }

    private static readonly Vector4 InactiveHandLabel = ImGuiTheme.HtmlToVec4("#9AA0A6");

    /// <summary>
    /// One style for both halves: near-black on the hand colour when on, grey on dark when off. White
    /// "L" next to dark "R" read as two different controls.
    /// </summary>
    public static Vector4 HandLabelColor(bool isLeft, bool isActive) =>
        isActive ? Palette.Canvas : InactiveHandLabel;

    private static void DrawHandSwitch(Vector2 origin, float width, float height)
    {
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRect(origin, origin + new Vector2(width * 2, height),
            Palette.U32(new Vector4(1, 1, 1, 0.09f)), U(8));

        // The UI face at 15 px: the 12 px mono "R" in dark green on green read as faint.
        using AutoFont letters = new(FontController.GetFontOfSize(15));

        DrawHandHalf(origin, width, height, "L", Palette.Rough,
            ScreenCanvasControls.LeftHandActive, () => ScreenCanvasControls.LeftHandActive =
                !ScreenCanvasControls.LeftHandActive);

        DrawHandHalf(origin + new Vector2(width, 0), width, height, "R", Palette.Clean,
            ScreenCanvasControls.RightHandActive, () => ScreenCanvasControls.RightHandActive =
                !ScreenCanvasControls.RightHandActive);
    }

    private static void DrawHandHalf(
        Vector2 origin, float width, float height, string label, Vector4 fill, bool active, Action toggle)
    {
        var size = new Vector2(width, height);

        // The active hand is filled solid, so on and off can be told apart at a glance.
        ImGui.GetWindowDrawList().AddRectFilled(origin, origin + size,
            Palette.U32(active ? fill : ImGuiTheme.HtmlToVec4("#1C1E22")), U(6));

        ImGui.SetCursorScreenPos(origin);
        if (ImGui.InvisibleButton($"##hand{label}", size))
        {
            toggle();
            PracticePlan.Invalidate();
        }
        ImGui.SetItemTooltip(label == "L" ? "Left hand on or off" : "Right hand on or off");

        var textSize = ImGui.CalcTextSize(label);
        Cards.Text(origin + size / 2 - textSize / 2, label, HandLabelColor(label == "L", active));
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

        // Letters in the 13 px UI face: at 6 px mono they vanished on the filled segments.
        using (AutoFont label = new(FontController.GetFontOfSize(13)))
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
                bool isCurrent = MidiPlayer.Seconds >= edges[section - 1] && MidiPlayer.Seconds < edges[section];
                var color = Cards.GradeColor(accuracy);

                drawList.AddRectFilled(min, max, Palette.U32(color * (hovered ? 1.35f : 1f)), U(3));

                // The section the playhead is in is outlined, so a jump can be confirmed at a glance. While a
                // stretch repeats, its own white outline already marks where the playhead is.
                if (isCurrent && !PracticeLoop.IsActive)
                {
                    drawList.AddRect(min - new Vector2(U(1)), max + new Vector2(U(1)), Palette.U32(Palette.Text), U(4),
                        ImDrawFlags.None, U(1.5f));
                }

                string letter = ((char)('A' + section - 1)).ToString();
                var letterSize = ImGui.CalcTextSize(letter);
                drawList.AddText((min + max) / 2 - letterSize / 2,
                    Palette.U32(accuracy == null ? (isCurrent ? Palette.Text : Palette.Secondary) : Palette.Canvas), letter);

                if (!hovered)
                {
                    continue;
                }

                ImGui.SetTooltip(accuracy is { } shown
                    ? $"section {letter}  ·  {Clock(cursorSeconds)}  ·  {shown * 100:0}% last pass"
                    : $"section {letter}  ·  {Clock(cursorSeconds)}  ·  not played yet");
            }
        }

        // The stretch on repeat (a drill or a loop), outlined in white: amber vanished on rough (amber) segments.
        if (PracticeLoop.IsActive)
        {
            var (loopFrom, loopTo) = PlaybackNoteLayout.SpanX(PracticeLoop.StartSeconds, PracticeLoop.EndSeconds,
                duration, left, width);
            drawList.AddRect(new Vector2(loopFrom - U(2), barTop - U(3)), new Vector2(loopTo + U(2), barTop + bar + U(3)),
                Palette.U32(Vector4.One), U(4), ImDrawFlags.None, U(2));
        }

        float playhead = left + Math.Clamp(MidiPlayer.Seconds / duration, 0, 1) * width;
        drawList.AddRectFilled(new Vector2(playhead - U(1), barTop - U(6)),
            new Vector2(playhead + U(1), barTop + bar + U(6)), Palette.U32(Palette.Text));

        DrawLegend(io.DisplaySize.X - padding, middle, clean, rough, blank);
    }

    private static void DrawLegend(float right, float middle, int clean, int rough, int blank)
    {
        using AutoFont label = new(FontController.LabelSmall);

        var entries = LegendEntries(clean, rough, blank);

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

        if (PracticeLoop.IsActive)
        {
            DrawLoopPill(at);
            return;
        }

        string waiting = ScreenCanvasControls.IsLearningMode ? PlayScreenText.WaitingFor(ScreenCanvas.AwaitedKeys) : "";
        if (waiting.Length > 0)
        {
            using AutoFont mono = new(FontController.Mono(11));
            Cards.Text(at, waiting.ToUpperInvariant(), Palette.Text);
        }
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
            string best = PlayScreenText.RunCaption(score?.BestAccuracy, score?.Attempts ?? 0);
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
        double minutes = PlayScreenText.TodayMinutes(PracticeHistory.MinutesToday(), PracticeStats.Seconds);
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
                StreakColor(streak));
        }
    }

    /// <summary>Height of the Arrange edit bar along the top of the canvas, or 0 outside Arrange.</summary>
    /// <summary>
    /// Sized from the buttons it holds: a fixed 34 px cut the buttons off at 1440x900, where the layout
    /// unit shrinks with the window but the font does not.
    /// </summary>
    public static float ArrangeBarHeight =>
        ScreenCanvasControls.IsEditMode ? PlaybackNoteLayout.BandHeight(BarButtonHeight, U(6)) : 0;

    private static float BarButtonHeight =>
        FontController.Font16_Icon12.FontSize + ImGui.GetStyle().FramePadding.Y * 2;

    /// <summary>Height of the shortcut band under the Arrange bar, or 0 while the hints are hidden.</summary>
    public static float HintsBandHeight =>
        CoreSettings.ShowShortcutHints ? PlaybackNoteLayout.BandHeight(KeycapHeight, U(6)) : 0;

    /// <summary>The 12 px mono read as about 8 px at 1440; 15 is the next mono size loaded.</summary>
    public const int KeycapFontSize = 15;

    private static float KeycapHeight => Math.Max(U(22), FontController.Mono(KeycapFontSize).FontSize + U(6));

    public static readonly IReadOnlyList<(string Keys, string Action)> ArrangeHints =
    [
        ("1-5", "finger"),
        ("0", "clear"),
        ("Click", "left hand"),
        ("Right-click", "right hand"),
        ("Ctrl+drag", "set hand for many"),
    ];

    /// <summary>
    /// Arrange looked like Listen with two extra icons. The bar says what can be edited and how, and
    /// carries the two automatic tools with their names on them.
    /// </summary>
    public static void DrawArrangeBar(Vector2 canvasOrigin, float width)
    {
        float height = ArrangeBarHeight;
        if (height <= 0)
        {
            return;
        }

        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(canvasOrigin, canvasOrigin + new Vector2(width, height),
            Palette.U32(ImGuiTheme.HtmlToVec4("#16181C")));
        drawList.AddLine(canvasOrigin + new Vector2(0, height), canvasOrigin + new Vector2(width, height),
            Palette.U32(Palette.Hairline));

        float middle = canvasOrigin.Y + height / 2;
        float x = canvasOrigin.X + U(20);

        using (AutoFont small = new(FontController.Font16_Icon12))
        {
            Cards.Text(new Vector2(x, middle - ImGui.GetTextLineHeight() / 2), "Hover a note:", Palette.Secondary);
            x += ImGui.CalcTextSize("Hover a note:").X + U(12);
        }

        DrawKeycaps(drawList, new Vector2(x, middle), ArrangeHints);

        float button = BarButtonHeight;
        float right = canvasOrigin.X + width - U(20);

        using (AutoFont small = new(FontController.Font16_Icon12))
        {
            string handsLabel = $"{FontAwesome6.Hands}  Auto hands";
            string fingersLabel = $"{FontAwesome6.WandMagicSparkles}  Auto fingers";
            string doneLabel = $"{FontAwesome6.Check}  Done";
            float pad = U(24);
            float fingersWidth = ImGui.CalcTextSize(fingersLabel).X + pad;
            float handsWidth = ImGui.CalcTextSize(handsLabel).X + pad;
            float doneWidth = ImGui.CalcTextSize(doneLabel).X + pad;
            var xs = PlaybackNoteLayout.RightAlignedRow(right, U(8), fingersWidth, handsWidth, doneWidth);
            float top = middle - button / 2;

            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, U(6));
            ImGui.SetCursorScreenPos(new Vector2(xs[0], top));
            if (ImGui.Button($"{fingersLabel}##arrange fingers", new Vector2(fingersWidth, button)))
            {
                MidiEditing.GenerateAutoFingerings();
                MidiEditing.SaveData();
            }
            ImGui.SetItemTooltip("Generate fingering suggestions, keeping manual fingers");

            ImGui.SetCursorScreenPos(new Vector2(xs[1], top));
            if (ImGui.Button($"{handsLabel}##arrange hands", new Vector2(handsWidth, button)))
            {
                if (PlayScreenText.ShouldConfirmAutoHands(MidiEditing.HasSavedData()))
                {
                    ImGui.OpenPopup("Replace hand edits");
                }
                else
                {
                    ApplyAutoHands();
                }
            }
            ImGui.SetItemTooltip("Separate the hands automatically again, discarding manual edits");

            // The way out of Arrange, back to listening with the edits saved.
            ImGui.SetCursorScreenPos(new Vector2(xs[2], top));
            ImGui.PushStyleColor(ImGuiCol.Button, Palette.Clean);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGuiUtils.DarkenColor(Palette.Clean, 0.15f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, ImGuiUtils.DarkenColor(Palette.Clean, 0.3f));
            ImGui.PushStyleColor(ImGuiCol.Text, Palette.Canvas);
            if (ImGui.Button($"{doneLabel}##arrange done", new Vector2(doneWidth, button)))
            {
                MidiEditing.SaveData();
                ScreenCanvasControls.SetEditMode(false);
            }
            ImGui.PopStyleColor(4);
            ImGui.SetItemTooltip("Leave Arrange and listen to the piece");
            ImGui.PopStyleVar();

            DrawAutoHandsConfirm();

            string edited = PlayScreenText.EditedFingers(LeftRightData.S_Fingers.Count(finger => finger > 0));
            if (edited.Length > 0)
            {
                Cards.TextRight(xs[0] - U(16), middle - ImGui.GetTextLineHeight() / 2, edited, Palette.Secondary);
            }
        }
    }

    /// <summary>Auto hands and Auto fingers look alike but only one throws edits away, so that one asks.</summary>
    private static void DrawAutoHandsConfirm()
    {
        bool isOpen = true;
        if (!ImGui.BeginPopupModal("Replace hand edits", ref isOpen, ImGuiWindowFlags.AlwaysAutoResize))
        {
            return;
        }

        ImGui.TextUnformatted("Separate the hands automatically again?");
        ImGui.TextDisabled("Your saved hand edits for this piece will be replaced.");
        ImGui.Spacing();

        if (ImGui.Button("Cancel", new Vector2(U(110), 0)))
        {
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (ImGui.Button("Replace", new Vector2(U(110), 0)))
        {
            ApplyAutoHands();
            ImGui.CloseCurrentPopup();
        }

        ImGui.EndPopup();
    }

    private static void ApplyAutoHands()
    {
        HandAssignments.ApplyAutoSplit();
        MidiEditing.SaveData();
    }

    /// <summary>Keys drawn as keycaps, each followed by what it does, so keys and actions do not run together.</summary>
    public static float DrawKeycaps(ImDrawListPtr drawList, Vector2 leftMiddle, IReadOnlyList<(string Keys, string Action)> hints,
        bool isMeasureOnly = false)
    {
        float x = leftMiddle.X;
        float capHeight = KeycapHeight;

        foreach (var (keys, action) in hints)
        {
            float capWidth;
            using (AutoFont mono = new(FontController.Mono(KeycapFontSize)))
            {
                capWidth = ImGui.CalcTextSize(keys).X + U(10);
            }

            if (!isMeasureOnly)
            {
                using AutoFont mono = new(FontController.Mono(KeycapFontSize));
                var capMin = new Vector2(x, leftMiddle.Y - capHeight / 2);
                drawList.AddRectFilled(capMin, capMin + new Vector2(capWidth, capHeight),
                    Palette.U32(ImGuiTheme.HtmlToVec4("#1C1E22")), U(4));
                drawList.AddRect(capMin, capMin + new Vector2(capWidth, capHeight),
                    Palette.U32(ImGuiTheme.HtmlToVec4("#3A3D42")), U(4));
                Cards.Text(new Vector2(x + U(5), leftMiddle.Y - ImGui.GetTextLineHeight() / 2), keys, Palette.Text);
            }

            x += capWidth + U(6);

            using (AutoFont small = new(FontController.Font16_Icon12))
            {
                if (!isMeasureOnly)
                {
                    Cards.Text(new Vector2(x, leftMiddle.Y - ImGui.GetTextLineHeight() / 2), action, Palette.Secondary);
                }
                x += ImGui.CalcTextSize(action).X + U(16);
            }
        }

        return x - leftMiddle.X - U(16);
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

    public static bool IconButton(string icon, Vector2 origin, float size, bool lit)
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
