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

        float chartHeight = U(300);
        DrawChart(run, new Vector2(left, y), new Vector2(width, chartHeight));
        y += chartHeight + U(30);

        float gap = U(26);
        float sectionsWidth = (width - gap) * 0.55f;
        float bottom = _io.DisplaySize.Y - U(56) - y;

        DrawSections(run, new Vector2(left, y), new Vector2(sectionsWidth, bottom));
        DrawRightColumn(new Vector2(left + sectionsWidth + gap, y), new Vector2(width - sectionsWidth - gap, bottom));
    }

    private void DrawHeadline(Vector2 origin, float width)
    {
        string runs = _runsToday == 1 ? "1 RUN" : $"{_runsToday} RUNS";
        Cards.Label(origin, $"session ended · {_minutesToday:0} minutes · {runs}");

        using (AutoFont title = new(FontController.GetFontOfSize(48)))
        {
            Cards.Text(new Vector2(origin.X, origin.Y + U(26)), _pieceName, Palette.Text);
        }

        float right = origin.X + width;

        DrawDelta(right, origin.Y, "vs. last session", _lastSessionBest);
        DrawDelta(right - U(230), origin.Y, "vs. your best", _bestBeforeToday);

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
            Cards.Text(new Vector2(right - U(200), top + U(28)), "first time", Palette.Tertiary);
            return;
        }

        float delta = (_bestToday - previous) * 100;
        var color = delta > 0.5f ? Palette.Clean : delta < -0.5f ? Palette.RoughText : Palette.Secondary;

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

        int count = BarCount(run);
        var drawList = ImGui.GetWindowDrawList();

        var chart = new Vector2(origin.X + padding.X, origin.Y + U(60));
        var chartSize = new Vector2(size.X - padding.X * 2, size.Y - U(60) - padding.Y - U(26));

        if (count == 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(chart, "Nothing played.", Palette.Tertiary);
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
            var color = PracticeGrade.IsClean(tally.Accuracy) ? Palette.Clean : Palette.Rough;
            drawList.AddRectFilled(new Vector2(x, floor - barHeight), new Vector2(x + barWidth, floor),
                Palette.U32(color), U(3));
        }

        DrawChartTooltip(byBar, chart, chartSize, slot, count);
        DrawChartScale(chart, chartSize, floor, count);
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

            Cards.Text(new Vector2(x, floor + U(8)), text, Palette.Tertiary);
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

    private void DrawSections(RunRecord run, Vector2 origin, Vector2 size)
    {
        Cards.Panel(origin, size);
        var padding = new Vector2(U(30), U(26));
        Cards.Label(origin + padding, "by section");

        float y = origin.Y + U(60);
        float rowHeight = U(34);
        float right = origin.X + size.X - padding.X;

        if (run.Sections.Count == 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(new Vector2(origin.X + padding.X, y), "Nothing played.", Palette.Tertiary);
            return;
        }

        foreach (var section in run.Sections)
        {
            if (y + rowHeight > origin.Y + size.Y - U(90))
            {
                break;
            }

            var color = Cards.GradeColor(section.Accuracy);

            using (AutoFont body = new(FontController.GetFontOfSize(17)))
            {
                Cards.Text(new Vector2(origin.X + padding.X, y), $"Section {section.Index}", Palette.Text);
            }

            using (AutoFont mono = new(FontController.Mono(12)))
            {
                Cards.Text(new Vector2(origin.X + padding.X + U(110), y + U(2)),
                    $"{section.TotalNotes} NOTES", Palette.Tertiary);
            }

            float barLeft = origin.X + padding.X + U(230);
            float barRight = right - U(190);
            Cards.Meter(new Vector2(barLeft, y + U(6)), new Vector2(barRight - barLeft, U(10)),
                section.Accuracy, color);

            using (AutoFont mono = new(FontController.Mono(15)))
            {
                Cards.TextRight(right - U(110), y, $"{section.Accuracy * 100:0}%", Palette.Text);
            }

            using (AutoFont mono = new(FontController.Mono(11)))
            {
                Cards.TextRight(right, y + U(3),
                    PracticeGrade.IsClean(section.Accuracy) ? "CLEAN" : "ROUGH", color);
            }

            y += rowHeight;
        }

        DrawDrillFooter(origin, size, padding);
    }

    private void DrawDrillFooter(Vector2 origin, Vector2 size, Vector2 padding)
    {
        float footer = origin.Y + size.Y - U(76);
        ImGui.GetWindowDrawList().AddLine(new Vector2(origin.X + padding.X, footer),
            new Vector2(origin.X + size.X - padding.X, footer), Palette.U32(Palette.Hairline));

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            Cards.Text(new Vector2(origin.X + padding.X, footer + U(22)),
                _weakSpots.Count == 0
                    ? "Nothing went into the weak-spot queue."
                    : $"{_weakSpots.Count} stretches went into your weak-spot queue.",
                Palette.Secondary);

            if (_weakSpots.Count == 0)
            {
                return;
            }

            string drill = $"{FontAwesome6.Repeat}  Drill them now";
            float drillWidth = ImGui.CalcTextSize(drill).X + U(44);

            if (Cards.Button(drill, new Vector2(origin.X + size.X - padding.X - drillWidth, footer + U(16)),
                new Vector2(drillWidth, U(44)), primary: true))
            {
                DrillQueue.Set(_weakSpots);
                ScreenCanvas.Drill(_weakSpots[0].StartSeconds, _weakSpots[0].EndSeconds);
                WindowsManager.SetWindow(Enums.Windows.MidiPlayback);
            }
        }
    }

    private void DrawRightColumn(Vector2 origin, Vector2 size)
    {
        float gap = U(26);
        float goalHeight = U(150);
        float actionsHeight = U(54);

        DrawGoalCard(origin, new Vector2(size.X, goalHeight));

        float worstTop = origin.Y + goalHeight + gap;
        float worstHeight = size.Y - goalHeight - gap * 2 - actionsHeight;
        DrawWorstBars(new Vector2(origin.X, worstTop), new Vector2(size.X, worstHeight));

        DrawActions(new Vector2(origin.X, worstTop + worstHeight + gap), size.X, actionsHeight);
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
            Cards.Text(origin + padding + new Vector2(0, U(24)), $"{_minutesToday:0}",
                met ? Palette.Clean : Palette.Text);
        }

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            Cards.Text(origin + padding + new Vector2(U(76), U(46)), $"/ {goal} min", Palette.Tertiary);
            Cards.Text(origin + padding + new Vector2(0, U(84)), met ? "Goal met." : "Not there yet.",
                met ? Palette.Clean : Palette.Secondary);
        }

        float divide = origin.X + size.X * 0.5f;
        ImGui.GetWindowDrawList().AddLine(new Vector2(divide, origin.Y + padding.Y),
            new Vector2(divide, origin.Y + size.Y - padding.Y), Palette.U32(Palette.Hairline));

        Cards.Label(new Vector2(divide + U(28), origin.Y + padding.Y), "streak");

        using (AutoFont figure = new(FontController.GetFontOfSize(48)))
        {
            Cards.Text(new Vector2(divide + U(28), origin.Y + padding.Y + U(24)), $"{_streakDays}", Palette.Text);
        }

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            Cards.Text(new Vector2(divide + U(100), origin.Y + padding.Y + U(46)), "days", Palette.Tertiary);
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

        float rowHeight = U(52);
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

            if (ImGui.IsItemHovered())
            {
                ImGui.GetWindowDrawList().AddRect(at, at + new Vector2(inner, rowHeight),
                    Palette.U32(Palette.Clean with { W = 0.35f }), ImGuiUtils.Scaled(Cards.InsetRadius));
            }

            using (AutoFont mono = new(FontController.Mono(11)))
            {
                Cards.Text(at + new Vector2(U(16), U(19)), $"BARS {spot.FirstBar}-{spot.LastBar}", Palette.RoughText);
            }

            using (AutoFont body = new(FontController.GetFontOfSize(15)))
            {
                Cards.Text(at + new Vector2(U(120), U(17)), $"{spot.WrongNotes} wrong", Palette.Secondary);
            }

            using (AutoFont mono = new(FontController.Mono(15)))
            {
                Cards.TextRight(at.X + inner - U(16), at.Y + U(16), $"{spot.Accuracy * 100:0}%", Palette.RoughText);
            }

            y += rowHeight + U(10);
        }
    }

    private void DrawActions(Vector2 origin, float width, float height)
    {
        using AutoFont body = new(FontController.GetFontOfSize(17));

        float gap = U(12);
        float half = (width - gap) / 2;

        if (Cards.Button("Play it again", origin, new Vector2(half, height), primary: false))
        {
            ScreenCanvas.PlayAgain();
            WindowsManager.SetWindow(Enums.Windows.MidiPlayback);
            return;
        }

        if (Cards.Button("Back to library", new Vector2(origin.X + half + gap, origin.Y),
            new Vector2(half, height), primary: false))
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
