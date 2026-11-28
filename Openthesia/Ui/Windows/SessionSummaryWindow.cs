using IconFonts;
using ImGuiNET;
using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core;
using Openthesia.Core.Midi;
using Openthesia.Settings;
using Openthesia.Ui.Helpers;
using System.Numerics;

namespace Openthesia.Ui.Windows;

/// <summary>
/// What the run that just ended was actually like. A percentage on its own tells a player nothing
/// they had not already felt; the bars and the sections say where the next twenty minutes should go.
/// </summary>
public class SessionSummaryWindow : ImGuiWindow
{
    private const float DesignHeight = 1080f;

    private static RunRecord? _run;
    private static string _filePath = string.Empty;
    private static string _pieceName = string.Empty;
    private static IReadOnlyList<WeakSpot> _weakSpots = [];

    private static float _bestToday;
    private static int _runsToday;
    private static double _minutesToday;
    private static float? _bestBeforeToday;
    private static float? _lastSessionBest;
    private static int _streakDays;

    private float _unit = 1f;

    public SessionSummaryWindow()
    {
        _id = Enums.Windows.SessionSummary.ToString();
        _active = false;
    }

    /// <summary>Shows the run that just ended. Called once, when it ends.</summary>
    public static void Show(string filePath, RunRecord run)
    {
        _run = run;
        _filePath = filePath;
        _pieceName = Path.GetFileNameWithoutExtension(filePath);
        _weakSpots = WeakSpots.From(run, MidiFileData.BeatTimes, PieceDuration, limit: 4);

        ReadHistory(filePath, run);
        WindowsManager.SetWindow(Enums.Windows.SessionSummary);
    }

    private static double PieceDuration =>
        MidiFileData.MidiFile?.GetDuration<MetricTimeSpan>().TotalSeconds ?? 0;

    /// <summary>
    /// Today against what came before it. The run just ended is already in the book, so today's
    /// figures include it.
    /// </summary>
    private static void ReadHistory(string filePath, RunRecord run)
    {
        var runs = ScoreBook.RunsFor(filePath);
        var today = DateTime.Now.Date;

        var todays = runs.Where(r => r.StartedUtc.ToLocalTime().Date == today).ToList();

        // The run that just ended is part of today whether or not the book kept it.
        if (!todays.Contains(run))
        {
            todays.Add(run);
        }

        _runsToday = todays.Count;
        _bestToday = todays.Max(r => r.Accuracy);
        _minutesToday = todays.Sum(r => r.Seconds) / 60;
        _streakDays = PracticeHistory.StreakDays();

        var earlier = runs.Where(r => r.StartedUtc.ToLocalTime().Date < today).ToList();
        if (earlier.Count == 0)
        {
            _bestBeforeToday = null;
            _lastSessionBest = null;
            return;
        }

        _bestBeforeToday = earlier.Max(r => r.Accuracy);

        var lastDay = earlier.Max(r => r.StartedUtc.ToLocalTime().Date);
        _lastSessionBest = earlier
            .Where(r => r.StartedUtc.ToLocalTime().Date == lastDay)
            .Max(r => r.Accuracy);
    }

    private float U(float value) => value * _unit;

    protected override void OnImGui()
    {
        ImGui.GetWindowDrawList().AddRectFilled(Vector2.Zero, _io.DisplaySize, Palette.U32(Palette.Canvas));
        _unit = Math.Min(FontController.DSF, _io.DisplaySize.Y / DesignHeight);

        if (_run is not { } run)
        {
            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(new Vector2(U(80), U(60)), "No session to show yet.", Palette.Secondary);

            if (Cards.Button("Back to library", new Vector2(U(80), U(100)), new Vector2(U(220), U(48)), false)
                || ImGui.IsKeyPressed(ImGuiKey.Escape, false))
            {
                WindowsManager.SetWindow(Enums.Windows.MidiBrowser);
            }
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            WindowsManager.SetWindow(Enums.Windows.MidiBrowser);
            return;
        }

        float padding = U(80);
        float left = padding;
        float width = _io.DisplaySize.X - padding * 2;
        float y = U(56);

        DrawHeadline(new Vector2(left, y), width);
        y += U(130);

        float chartHeight = U(260);
        DrawChart(run, new Vector2(left, y), new Vector2(width, chartHeight));
        y += chartHeight + U(30);

        float gap = U(26);
        float sectionsWidth = (width - gap) * 0.55f;
        float actionsHeight = U(52);
        float room = _io.DisplaySize.Y - U(56) - actionsHeight - gap - y;

        // Both columns hug their content; the actions follow whichever ends lower.
        // The two columns end on one line: the sections card stretches to the right column's height.
        float rightHeight = DrawRightColumn(new Vector2(left + sectionsWidth + gap, y),
            new Vector2(width - sectionsWidth - gap, room));
        float sectionsHeight = DrawSections(run, new Vector2(left, y), new Vector2(sectionsWidth, room), rightHeight);

        DrawActions(new Vector2(left, y + MathF.Max(sectionsHeight, rightHeight) + gap), width, actionsHeight);
    }

    private void DrawHeadline(Vector2 origin, float width)
    {
        string runs = _runsToday == 1 ? "1 RUN" : $"{_runsToday} RUNS";
        Cards.Label(origin, $"session ended · {ScreenText.MinutesShown(_minutesToday)} minutes · {runs}");

        using (AutoFont title = new(FontController.GetFontOfSize(48)))
        {
            Cards.Text(new Vector2(origin.X, origin.Y + U(26)), _pieceName, Palette.Text);
        }

        float right = origin.X + width;

        if (_lastSessionBest == null && _bestBeforeToday == null)
        {
            // Two empty comparisons said "first time" twice; one line says it once.
            Cards.Label(new Vector2(right - U(200), origin.Y), "compared");
            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(new Vector2(right - U(200), origin.Y + U(28)), "First run of this piece", Palette.Secondary);
        }
        else
        {
            DrawDelta(right, origin.Y, "vs. last session", _lastSessionBest);
            DrawDelta(right - U(230), origin.Y, "vs. your best", _bestBeforeToday);
        }

        Cards.Label(new Vector2(right - U(560), origin.Y), "best run today");

        using (AutoFont figure = new(FontController.GetFontOfSize(64)))
        {
            Cards.Text(new Vector2(right - U(560), origin.Y + U(24)), $"{_bestToday * 100:0}%",
                PracticeGrade.IsClean(_bestToday) ? Palette.Clean : Palette.Text);
        }
    }

    private void DrawDelta(float right, float top, string label, float? against)
    {
        Cards.Label(new Vector2(right - U(200), top), label);

        if (against is not { } previous)
        {
            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(new Vector2(right - U(200), top + U(28)), "first time", Palette.Secondary);
            return;
        }

        float delta = (_bestToday - previous) * 100;
        var color = delta > 0.5f ? Palette.Clean : delta < -0.5f ? Palette.Warning : Palette.Secondary;

        using (AutoFont figure = new(FontController.GetFontOfSize(30)))
        {
            Cards.Text(new Vector2(right - U(200), top + U(24)), $"{delta:+0;-0;0}%", color);
        }
    }

    /// <summary>One bar per bar of music, as tall as it was accurate.</summary>
    private void DrawChart(RunRecord run, Vector2 origin, Vector2 size)
    {
        Cards.Panel(origin, size);
        var padding = new Vector2(U(30), U(26));
        Cards.Label(origin + padding, "accuracy across the piece");
        DrawChartLegend(new Vector2(origin.X + size.X - padding.X, origin.Y + padding.Y));

        int count = BarCount(run);
        var drawList = ImGui.GetWindowDrawList();

        var chart = new Vector2(origin.X + padding.X, origin.Y + U(60));
        // Room on the right for the clean line's label, outside the bars.
        float guideLabel = U(76);
        var chartSize = new Vector2(size.X - padding.X * 2 - guideLabel, size.Y - U(60) - padding.Y - U(26));

        if (count == 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(chart, "Nothing played.", Palette.Secondary);
            return;
        }

        var byBar = run.Bars.ToDictionary(bar => bar.Index);
        float slot = chartSize.X / count;
        float barWidth = MathF.Max(1f, slot - MathF.Min(U(3), slot * 0.3f));
        float floor = chart.Y + chartSize.Y;

        for (int bar = 1; bar <= count; bar++)
        {
            float x = chart.X + (bar - 1) * slot;

            if (!byBar.TryGetValue(bar, out var tally) || tally.TotalNotes == 0)
            {
                drawList.AddRectFilled(new Vector2(x, floor - U(3)), new Vector2(x + barWidth, floor),
                    Palette.U32(Palette.Unplayed));
                continue;
            }

            float barHeight = MathF.Max(chartSize.Y * tally.Accuracy, U(4));
            bool clean = PracticeGrade.IsClean(tally.Accuracy);
            var barMin = new Vector2(x, floor - barHeight);
            var barMax = new Vector2(x + barWidth, floor);
            drawList.AddRectFilled(barMin, barMax, Palette.U32(clean ? Palette.Clean : Palette.Warning), U(3));

            if (!clean)
            {
                DrawHatch(barMin, barMax);
            }
        }

        // The line a bar has to reach to count as clean.
        float guide = floor - chartSize.Y * PracticeGrade.CleanAccuracy;
        drawList.AddLine(new Vector2(chart.X, guide), new Vector2(chart.X + chartSize.X, guide),
            Palette.U32(Palette.Clean with { W = 0.35f }), U(1));
        using (AutoFont small = new(FontController.LabelSmall))
        {
            Cards.Text(new Vector2(chart.X + chartSize.X + U(10), guide - ImGui.GetTextLineHeight() / 2), "CLEAN 95%",
                Palette.Clean);
        }

        DrawChartTooltip(byBar, chart, chartSize, slot, count);
        DrawChartScale(chart, chartSize, floor, count);
    }

    /// <summary>45-degree stripes over a rough bar, so rough reads without telling amber from green.</summary>
    private void DrawHatch(Vector2 min, Vector2 max)
    {
        var drawList = ImGui.GetWindowDrawList();
        drawList.PushClipRect(min, max, true);
        float step = U(6);
        float height = max.Y - min.Y;

        for (float x = min.X - height; x < max.X; x += step)
        {
            drawList.AddLine(new Vector2(x, max.Y), new Vector2(x + height, min.Y),
                Palette.U32(Palette.Canvas with { W = 0.45f }), U(1.5f));
        }

        drawList.PopClipRect();
    }

    /// <summary>What the three kinds of bar mean, right-aligned at <paramref name="topRight"/>.</summary>
    private void DrawChartLegend(Vector2 topRight)
    {
        var entries = new (Vector4 Color, bool Hatched, string Text)[]
        {
            (Palette.Clean, false, "CLEAN 95%+"),
            (Palette.Warning, true, "ROUGH"),
            (Palette.Unplayed, false, "NOT PLAYED"),
        };

        using AutoFont label = new(FontController.Label);
        float swatch = U(12);
        float gap = U(8);
        float spacing = U(20);
        float x = topRight.X - entries.Sum(entry => swatch + gap + ImGui.CalcTextSize(entry.Text).X) - spacing * (entries.Length - 1);
        var drawList = ImGui.GetWindowDrawList();

        foreach (var (color, hatched, text) in entries)
        {
            var min = new Vector2(x, topRight.Y + U(1));
            drawList.AddRectFilled(min, min + new Vector2(swatch), Palette.U32(color), U(2));
            if (hatched)
            {
                DrawHatch(min, min + new Vector2(swatch));
            }

            Cards.Text(new Vector2(x + swatch + gap, topRight.Y), text, Palette.Label);
            x += swatch + gap + ImGui.CalcTextSize(text).X + spacing;
        }
    }

    private void DrawChartScale(Vector2 chart, Vector2 chartSize, float floor, int count)
    {
        using AutoFont label = new(FontController.LabelSmall);

        const int Ticks = 5;
        for (int tick = 0; tick < Ticks; tick++)
        {
            int bar = 1 + (int)MathF.Round((count - 1) * tick / (float)(Ticks - 1));
            string text = $"BAR {bar}";
            float x = chart.X + chartSize.X * tick / (Ticks - 1);

            if (tick == Ticks - 1)
            {
                x -= ImGui.CalcTextSize(text).X;
            }
            else if (tick > 0)
            {
                x -= ImGui.CalcTextSize(text).X / 2;
            }

            Cards.Text(new Vector2(x, floor + U(8)), text, Palette.Label);
        }
    }

    private static void DrawChartTooltip(
        Dictionary<int, RunTally> byBar, Vector2 chart, Vector2 chartSize, float slot, int count)
    {
        if (!ImGui.IsMouseHoveringRect(chart, chart + chartSize))
        {
            return;
        }

        int bar = Math.Clamp((int)((ImGui.GetMousePos().X - chart.X) / slot) + 1, 1, count);
        ImGui.SetTooltip(byBar.TryGetValue(bar, out var tally) && tally.TotalNotes > 0
            ? $"bar {bar}  ·  {tally.Accuracy * 100:0}%  ·  {tally.Wrong} wrong"
            : $"bar {bar}  ·  not played");
    }

    /// <summary>One row per section, the card as tall as its rows. Returns the height drawn.</summary>
    private float DrawSections(RunRecord run, Vector2 origin, Vector2 room, float minimumHeight)
    {
        var padding = new Vector2(U(30), U(26));
        float rowHeight = U(34);
        int rows = Math.Max(1, Math.Min(run.Sections.Count, (int)((room.Y - U(60) - padding.Y) / rowHeight)));
        var size = new Vector2(room.X, MathF.Max(minimumHeight, U(60) + rows * rowHeight + padding.Y - U(8)));

        Cards.Panel(origin, size);
        Cards.Label(origin + padding, "by section");

        float y = origin.Y + U(60);
        float right = origin.X + size.X - padding.X;

        if (run.Sections.Count == 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(new Vector2(origin.X + padding.X, y), "Nothing played.", Palette.Secondary);
            return size.Y;
        }

        foreach (var section in run.Sections.Take(rows))
        {
            var color = Cards.GradeColor(section.Accuracy);
            bool clean = PracticeGrade.IsClean(section.Accuracy);

            using (AutoFont body = new(FontController.GetFontOfSize(17)))
            {
                Cards.Text(new Vector2(origin.X + padding.X, y), $"Section {section.Index}", Palette.Text);
            }

            using (AutoFont mono = new(FontController.Mono(12)))
            {
                Cards.Text(new Vector2(origin.X + padding.X + U(110), y + U(2)),
                    $"{section.TotalNotes} NOTES", Palette.Label);
            }

            float barLeft = origin.X + padding.X + U(230);
            float barRight = right - U(200);
            Cards.Meter(new Vector2(barLeft, y + U(6)), new Vector2(barRight - barLeft, U(10)),
                section.Accuracy, color);

            using (AutoFont mono = new(FontController.Mono(15)))
            {
                Cards.TextRight(right - U(100), y, $"{section.Accuracy * 100:0}%", Palette.Text);
            }

            DrawStatusPill(right, y - U(1), clean ? "CLEAN" : "ROUGH", color);

            y += rowHeight;
        }

        return size.Y;
    }

    /// <summary>A status as a pill: the colour at 18% behind the word in full colour.</summary>
    private void DrawStatusPill(float right, float top, string text, Vector4 color)
    {
        using AutoFont label = new(FontController.Label);
        var textSize = ImGui.CalcTextSize(text);
        var size = new Vector2(textSize.X + U(16), U(22));
        var min = new Vector2(right - size.X, top);
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(min, min + size, Palette.U32(color with { W = 0.18f }), U(6));
        drawList.AddText(min + (size - textSize) / 2, Palette.U32(color), text);
    }

    /// <summary>Goal and streak, then every queued stretch. Returns the height drawn.</summary>
    private float DrawRightColumn(Vector2 origin, Vector2 room)
    {
        float gap = U(26);
        float goalHeight = U(150);

        DrawGoalCard(origin, new Vector2(room.X, goalHeight));

        float worstTop = origin.Y + goalHeight + gap;
        float rows = Math.Max(1, _weakSpots.Count);
        float worstHeight = MathF.Min(room.Y - goalHeight - gap, U(58) + rows * U(50) + U(26));
        DrawWorstBars(new Vector2(origin.X, worstTop), new Vector2(room.X, worstHeight));

        return goalHeight + gap + worstHeight;
    }

    private void DrawGoalCard(Vector2 origin, Vector2 size)
    {
        Cards.Panel(origin, size);
        var padding = new Vector2(U(30), U(26));

        int goal = CoreSettings.DailyPracticeMinutes;
        bool met = _minutesToday >= goal;

        Cards.Label(origin + padding, "today's goal");

        using (AutoFont figure = new(FontController.GetFontOfSize(48)))
        {
            Cards.Text(origin + padding + new Vector2(0, U(24)), $"{ScreenText.MinutesShown(_minutesToday)}",
                met ? Palette.Clean : Palette.Text);
        }

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            Cards.Text(origin + padding + new Vector2(U(76), U(46)), $"/ {goal} min", Palette.Secondary);
            Cards.Text(origin + padding + new Vector2(0, U(84)), ScreenText.GoalLine(_minutesToday, goal),
                met ? Palette.Clean : Palette.Secondary);
        }

        float divide = origin.X + size.X * 0.5f;
        ImGui.GetWindowDrawList().AddLine(new Vector2(divide, origin.Y + padding.Y),
            new Vector2(divide, origin.Y + size.Y - padding.Y), Palette.U32(Palette.Hairline));

        Cards.Label(new Vector2(divide + U(28), origin.Y + padding.Y), "streak");

        // A zero after practising read as a bug; until the goal is met it says what starts one.
        if (_streakDays == 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(new Vector2(divide + U(28), origin.Y + padding.Y + U(40)),
                ScreenText.StreakLine(_streakDays, goal), Palette.Secondary);
            return;
        }

        float figureWidth;
        using (AutoFont figure = new(FontController.GetFontOfSize(48)))
        {
            Cards.Text(new Vector2(divide + U(28), origin.Y + padding.Y + U(24)), $"{_streakDays}", Palette.Text);
            figureWidth = ImGui.CalcTextSize($"{_streakDays}").X;
        }

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            Cards.Text(new Vector2(divide + U(28) + figureWidth + U(10), origin.Y + padding.Y + U(46)),
                _streakDays == 1 ? "day" : "days", Palette.Secondary);
        }
    }

    private void DrawWorstBars(Vector2 origin, Vector2 size)
    {
        Cards.Panel(origin, size);
        var padding = new Vector2(U(30), U(26));
        Cards.Label(origin + padding, "worst bars this session");

        float y = origin.Y + U(58);

        if (_weakSpots.Count == 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(new Vector2(origin.X + padding.X, y), "Nothing worth drilling.", Palette.Clean);
            return;
        }

        float rowHeight = U(44);
        float inner = size.X - padding.X * 2;

        for (int index = 0; index < _weakSpots.Count; index++)
        {
            if (y + rowHeight > origin.Y + size.Y - padding.Y)
            {
                break;
            }

            var spot = _weakSpots[index];
            var at = new Vector2(origin.X + padding.X, y);
            Cards.Inset(at, new Vector2(inner, rowHeight));

            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton($"##worst{index}", new Vector2(inner, rowHeight)))
            {
                DrillQueue.Set(_weakSpots);
                DrillQueue.Step(index);
                ScreenCanvas.Drill(spot.StartSeconds, spot.EndSeconds);
                WindowsManager.SetWindow(Enums.Windows.MidiPlayback);
                return;
            }

            bool hovered = ImGui.IsItemHovered();
            if (hovered)
            {
                ImGui.GetWindowDrawList().AddRect(at, at + new Vector2(inner, rowHeight),
                    Palette.U32(Palette.Clean with { W = 0.35f }), ImGuiUtils.Scaled(Cards.InsetRadius));
            }

            using (AutoFont mono = new(FontController.Mono(12)))
            {
                Cards.Text(at + new Vector2(U(16), U(15)), $"BARS {spot.FirstBar}-{spot.LastBar}", Palette.Warning);
            }

            using (AutoFont body = new(FontController.GetFontOfSize(15)))
            {
                Cards.Text(at + new Vector2(U(130), U(12)), $"{spot.WrongNotes} wrong", Palette.Secondary);
            }

            // The row drills this stretch alone; the button says so instead of only the hover.
            string drillOne = $"Drill  {FontAwesome6.ArrowRight}";
            float drillRight = at.X + inner - U(16);
            using (AutoFont body = new(FontController.GetFontOfSize(15)))
            {
                Cards.TextRight(drillRight, at.Y + U(12), drillOne, hovered ? Palette.Clean : Palette.Secondary);
                drillRight -= ImGui.CalcTextSize(drillOne).X + U(24);
            }

            using (AutoFont mono = new(FontController.Mono(15)))
            {
                Cards.TextRight(drillRight, at.Y + U(12), $"{spot.Accuracy * 100:0}%", Palette.Text);
            }

            y += rowHeight + U(6);
        }
    }

    /// <summary>
    /// The three ways out in one row, the recommended one first and filled, with the reason beside
    /// them. Drilling used to be the smallest button on the screen.
    /// </summary>
    private void DrawActions(Vector2 origin, float width, float height)
    {
        float gap = U(12);
        float buttonWidth = U(220);
        int buttons = _weakSpots.Count > 0 ? 3 : 2;
        float x = origin.X + width - buttons * buttonWidth - (buttons - 1) * gap;

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            Cards.Text(new Vector2(origin.X, origin.Y + (height - ImGui.GetTextLineHeight()) / 2),
                ScreenText.QueueLine(_weakSpots.Count), Palette.Secondary);
        }

        using AutoFont label = new(FontController.GetFontOfSize(17));
        var size = new Vector2(buttonWidth, height);

        if (_weakSpots.Count > 0)
        {
            if (Cards.Button($"{FontAwesome6.Repeat}  Drill weak spots", new Vector2(x, origin.Y), size, primary: true))
            {
                DrillQueue.Set(_weakSpots);
                ScreenCanvas.Drill(_weakSpots[0].StartSeconds, _weakSpots[0].EndSeconds);
                WindowsManager.SetWindow(Enums.Windows.MidiPlayback);
                return;
            }

            x += buttonWidth + gap;
        }

        if (Cards.Button($"{FontAwesome6.RotateRight}  Play again", new Vector2(x, origin.Y), size,
            primary: _weakSpots.Count == 0))
        {
            ScreenCanvas.PlayAgain();
            WindowsManager.SetWindow(Enums.Windows.MidiPlayback);
            return;
        }

        x += buttonWidth + gap;

        if (Cards.Button($"{FontAwesome6.ListUl}  Library", new Vector2(x, origin.Y), size, primary: false))
        {
            WindowsManager.SetWindow(Enums.Windows.MidiBrowser);
        }
    }

    /// <summary>Bars in the piece, or as far as the run got if the file has no beat grid.</summary>
    private static int BarCount(RunRecord run)
    {
        int beats = MidiFileData.BeatTimes.Count;
        int fromFile = beats == 0 ? 0 : (beats + BeatGrid.BeatsPerBar - 1) / BeatGrid.BeatsPerBar;
        int fromRun = run.Bars.Count == 0 ? 0 : run.Bars[^1].Index;

        return Math.Max(fromFile, fromRun);
    }
}
