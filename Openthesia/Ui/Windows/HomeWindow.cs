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
/// Where practice is picked back up. Four buttons to four screens said nothing about the piece being
/// learned; what is on this screen is what was being worked on and what is left to fix.
/// </summary>
public class HomeWindow : ImGuiWindow
{
    /// <summary>The screen is laid out at this height and scaled to whatever the window is.</summary>
    private const float DesignHeight = 1080f;

    /// <summary>Weak spots offered without opening the piece. More than this is a list, not a nudge.</summary>
    private const int WeakSpotsShown = 4;

    private const int RecentPiecesShown = 4;

    private const int StreakDaysShown = 7;

    /// <summary>The book only changes when a run ends, but a run can end between two visits here.</summary>
    private const float RefreshIntervalSeconds = 1f;

    private float _nextRefresh;
    private PieceProgress? _continue;
    private IReadOnlyList<PieceProgress> _recent = [];
    private IReadOnlyList<WeakSpot> _weakSpots = [];
    private IReadOnlyList<(DateTime Day, bool Practised)> _week = [];
    private double _minutesToday;
    private int _streakDays;

    private float _unit = 1f;

    public HomeWindow()
    {
        _id = Enums.Windows.Home.ToString();
        _active = true;
    }

    /// <summary>A run can have ended since the last visit, so the figures are re-read on arrival.</summary>
    public override void SetActive(bool active)
    {
        base.SetActive(active);

        if (active)
        {
            _nextRefresh = 0;
        }
    }

    private float U(float value) => value * _unit;

    private void RefreshIfStale()
    {
        if (_timer < _nextRefresh)
        {
            return;
        }

        _nextRefresh = _timer + RefreshIntervalSeconds;

        _recent = PracticeHistory.RecentPieces(RecentPiecesShown);
        _continue = _recent.FirstOrDefault();
        _minutesToday = PracticeHistory.MinutesToday();
        _streakDays = PracticeHistory.StreakDays();
        _week = PracticeHistory.RecentDays(StreakDaysShown);

        // Bars, not seconds: the beat grid arrives with the file, and the file is not open yet.
        _weakSpots = _continue == null
            ? []
            : WeakSpots.From(_continue.LastRun, [], 0, WeakSpotsShown);
    }

    protected override void OnImGui()
    {
        RefreshIfStale();

        ImGui.GetWindowDrawList().AddRectFilled(Vector2.Zero, _io.DisplaySize, Palette.U32(Palette.Canvas));
        _unit = Math.Min(FontController.DSF, _io.DisplaySize.Y / DesignHeight);

        AppRail.Draw(Enums.Windows.Home);

        float padding = U(40);
        float left = AppRail.Scaled + padding;
        float width = _io.DisplaySize.X - left - padding;
        float y = padding;

        DrawHeader(new Vector2(left, y), width);
        y += U(60) + U(28);

        float firstRow = U(312);
        float gap = U(24);
        float continueWidth = (width - gap) * 0.672f;
        DrawContinueCard(new Vector2(left, y), new Vector2(continueWidth, firstRow));
        DrawTodayCard(new Vector2(left + continueWidth + gap, y), new Vector2(width - continueWidth - gap, firstRow));
        y += firstRow + U(28);

        float weakHeight = U(236);
        DrawWeakSpots(new Vector2(left, y), new Vector2(width, weakHeight));
        y += weakHeight + U(28);

        DrawRecent(new Vector2(left, y), new Vector2(width, _io.DisplaySize.Y - y - padding));
    }

    private void DrawHeader(Vector2 origin, float width)
    {
        using (AutoFont greeting = new(FontController.GetFontOfSize(30)))
        {
            Cards.Text(origin, PartOfDay(), Palette.Text);
        }

        string streak = _streakDays > 0
            ? $"{DateTime.Now:d MMMM} · DAY {_streakDays} OF YOUR STREAK"
            : $"{DateTime.Now:d MMMM} · NO STREAK YET";

        using (AutoFont label = new(FontController.Label))
        {
            Cards.Text(new Vector2(origin.X, origin.Y + U(38)), streak.ToUpperInvariant(), Palette.Tertiary);
        }

        float right = origin.X + width;
        float pill = U(42);

        // Open a file, on the right of the header where the design puts it.
        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            string open = $"{FontAwesome6.FolderPlus}  Open a file";
            float openWidth = ImGui.CalcTextSize(open).X + U(36);
            var openAt = new Vector2(right - openWidth, origin.Y + U(6));

            if (Cards.Button(open, openAt, new Vector2(openWidth, pill), primary: false)
                && MidiFileHandler.OpenMidiDialog())
            {
                MidiPlayer.Prime();
                WindowsManager.SetWindow(Enums.Windows.ModeSelection);
                return;
            }

            DrawDeviceBadge(new Vector2(right - openWidth - U(12), origin.Y + U(6)), pill);
        }
    }

    /// <summary>
    /// Which keyboard Openthesia is listening to, and where it is sending. Worth a glance before
    /// starting: a keyboard plugged in after the app started is not picked up on its own.
    /// </summary>
    private void DrawDeviceBadge(Vector2 rightEdge, float height)
    {
        string input = (DevicesManager.IDevice?.Name ?? "no input").ToUpperInvariant();
        string output = (DevicesManager.ODevice?.Name ?? "no output").ToUpperInvariant();
        // Mono is baked over Latin-1 only, so the arrow is drawn rather than typed.
        string text = $"{input}  ->  {output}";

        using AutoFont mono = new(FontController.Mono(12));

        float dot = U(7);
        float width = ImGui.CalcTextSize(text).X + U(32) + dot + U(10);
        var origin = new Vector2(rightEdge.X - width, rightEdge.Y);

        var drawList = ImGui.GetWindowDrawList();
        float radius = U(10);
        drawList.AddRectFilled(origin, origin + new Vector2(width, height), Palette.U32(Palette.Panel), radius);
        drawList.AddRect(origin, origin + new Vector2(width, height), Palette.U32(Palette.Hairline), radius);

        drawList.AddCircleFilled(new Vector2(origin.X + U(16) + dot / 2, origin.Y + height / 2), dot / 2,
            Palette.U32(DevicesManager.IDevice == null ? Palette.RoughText : Palette.Clean));

        drawList.AddText(new Vector2(origin.X + U(16) + dot + U(10), origin.Y + (height - ImGui.GetTextLineHeight()) / 2),
            Palette.U32(Palette.Secondary), text);

        if (!ImGui.IsMouseHoveringRect(origin, origin + new Vector2(width, height)))
        {
            return;
        }

        ImGui.SetTooltip("Midi devices in use. Change them under Settings.");
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            WindowsManager.SetWindow(Enums.Windows.Settings);
        }
    }

    private void DrawContinueCard(Vector2 origin, Vector2 size)
    {
        Cards.Panel(origin, size);
        var padding = new Vector2(U(30), U(28));
        Cards.Label(origin + padding, "pick up where you left off");

        if (_continue is not { } piece)
        {
            using (AutoFont body = new(FontController.GetFontOfSize(20)))
            {
                Cards.Text(origin + padding + new Vector2(0, U(44)),
                    "Open a piece and play it once. Everything here is built from your runs.",
                    Palette.Secondary);
            }

            if (Cards.Button("Open the library",
                new Vector2(origin.X + padding.X, origin.Y + size.Y - padding.Y - U(52)),
                new Vector2(U(220), U(52)), primary: true))
            {
                WindowsManager.SetWindow(Enums.Windows.MidiBrowser);
            }
            return;
        }

        using (AutoFont name = new(FontController.GetFontOfSize(48)))
        {
            Cards.Text(new Vector2(origin.X + padding.X, origin.Y + U(52)),
                Trim(piece.Name, size.X - padding.X * 2), Palette.Text);
        }

        int sections = piece.SectionRibbon.Count;
        int rough = piece.SectionRibbon.Count(section => section is { } graded && !PracticeGrade.IsClean(graded));

        var meta = new List<(string, Vector4)>
        {
            ($"{sections} SECTION{(sections == 1 ? "" : "S")}", Palette.Secondary),
            ($"BEST {piece.BestAccuracy * 100:0}%", Palette.Text),
            ($"{piece.Attempts} TRIES", Palette.Secondary),
        };

        if (rough > 0)
        {
            meta.Add(($"{rough} STILL ROUGH", Palette.RoughText));
        }

        Cards.MetaRow(new Vector2(origin.X + padding.X, origin.Y + U(122)), meta);

        Cards.Ribbon(new Vector2(origin.X + padding.X, origin.Y + U(158)),
            new Vector2(size.X - padding.X * 2, U(14)), piece.SectionRibbon, U(4));

        int bars = piece.LastRun.Bars.Count == 0 ? 0 : piece.LastRun.Bars[^1].Index;
        using (AutoFont small = new(FontController.LabelSmall))
        {
            float labelY = origin.Y + U(180);
            Cards.Text(new Vector2(origin.X + padding.X, labelY), "BAR 1", Palette.Tertiary);
            Cards.TextRight(origin.X + size.X - padding.X, labelY, $"BAR {Math.Max(bars, 1)}", Palette.Tertiary);
        }

        var buttonAt = new Vector2(origin.X + padding.X, origin.Y + size.Y - padding.Y - U(52));
        using (AutoFont body = new(FontController.GetFontOfSize(17)))
        {
            string resume = $"{FontAwesome6.Play}  Practise";
            float resumeWidth = ImGui.CalcTextSize(resume).X + U(52);

            if (Cards.Button(resume, buttonAt, new Vector2(resumeWidth, U(52)), primary: true))
            {
                ModeSelectionWindow.OpenForPractice(piece.FilePath);
                return;
            }

            string setup = $"{FontAwesome6.Sliders}  Set it up first";
            float setupWidth = ImGui.CalcTextSize(setup).X + U(48);

            if (Cards.Button(setup, new Vector2(buttonAt.X + resumeWidth + U(12), buttonAt.Y),
                new Vector2(setupWidth, U(52)), primary: false)
                && ModeSelectionWindow.Open(piece.FilePath))
            {
                return;
            }
        }
    }

    private void DrawTodayCard(Vector2 origin, Vector2 size)
    {
        Cards.Panel(origin, size);
        var padding = new Vector2(U(30), U(28));
        Cards.Label(origin + padding, "today");

        int goal = CoreSettings.DailyPracticeMinutes;
        float fraction = goal <= 0 ? 1 : (float)(_minutesToday / goal);
        bool met = fraction >= 1;

        using (AutoFont figure = new(FontController.GetFontOfSize(64)))
        {
            Cards.Text(new Vector2(origin.X + padding.X, origin.Y + U(38)), $"{_minutesToday:0}",
                met ? Palette.Clean : Palette.Text);
        }

        float figureWidth;
        using (AutoFont figure = new(FontController.GetFontOfSize(64)))
        {
            figureWidth = ImGui.CalcTextSize($"{_minutesToday:0}").X;
        }

        using (AutoFont unit = new(FontController.GetFontOfSize(20)))
        {
            Cards.Text(new Vector2(origin.X + padding.X + figureWidth + U(10), origin.Y + U(80)),
                $"/ {goal} min", Palette.Tertiary);
        }

        Cards.Meter(new Vector2(origin.X + padding.X, origin.Y + U(124)),
            new Vector2(size.X - padding.X * 2, U(8)), fraction, met ? Palette.Clean : Palette.Text);

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            double left = Math.Max(0, goal - _minutesToday);
            Cards.Text(new Vector2(origin.X + padding.X, origin.Y + U(142)),
                met ? "Today's goal is met." : $"{left:0} minutes to hit today's goal.", Palette.Secondary);
        }

        DrawWeekDots(new Vector2(origin.X + padding.X, origin.Y + size.Y - padding.Y - U(76)),
            size.X - padding.X * 2);

        float streakY = origin.Y + size.Y - padding.Y - U(16);
        float streakX = origin.X + padding.X;

        if (_streakDays > 0)
        {
            using AutoFont icon = new(FontController.Font16_Icon12);
            Cards.Text(new Vector2(streakX, streakY - U(2)), FontAwesome6.Fire, Palette.RoughText);
            streakX += ImGui.CalcTextSize(FontAwesome6.Fire).X + U(9);
        }

        using (AutoFont mono = new(FontController.Mono(12)))
        {
            Cards.Text(new Vector2(streakX, streakY),
                _streakDays == 0 ? "NO STREAK YET" : $"{_streakDays} DAY STREAK",
                _streakDays == 0 ? Palette.Tertiary : Palette.RoughText);
        }
    }

    private void DrawWeekDots(Vector2 origin, float width)
    {
        float gap = U(9);
        float slot = (width - gap * (StreakDaysShown - 1)) / StreakDaysShown;
        float height = U(38);
        var drawList = ImGui.GetWindowDrawList();

        using AutoFont mono = new(FontController.Mono(11));

        for (int day = 0; day < _week.Count; day++)
        {
            var (date, practised) = _week[day];
            bool isToday = date == DateTime.Now.Date;
            var min = new Vector2(origin.X + day * (slot + gap), origin.Y);
            var max = min + new Vector2(slot, height);

            drawList.AddRectFilled(min, max,
                Palette.U32(practised ? Palette.Clean with { W = 0.18f } : Palette.Hairline), U(9));

            if (isToday)
            {
                drawList.AddRect(min, max, Palette.U32(Palette.Clean), U(9));
            }

            string initial = date.ToString("ddd")[..1].ToUpperInvariant();
            var textSize = ImGui.CalcTextSize(initial);
            drawList.AddText(min + (max - min) / 2 - textSize / 2,
                Palette.U32(practised ? Palette.Clean : Palette.Tertiary), initial);
        }
    }

    private void DrawWeakSpots(Vector2 origin, Vector2 size)
    {
        Cards.Panel(origin, size);
        var padding = new Vector2(U(30), U(24));
        Cards.Label(origin + padding, "weak spots");

        float labelWidth;
        using (AutoFont label = new(FontController.Label))
        {
            labelWidth = ImGui.CalcTextSize("WEAK SPOTS").X;
        }

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            Cards.Text(origin + padding + new Vector2(labelWidth + U(14), -U(2)),
                "The bars you keep losing. Drilling runs them on a loop with a count-in.", Palette.Tertiary);
        }

        if (_continue is not { } piece || _weakSpots.Count == 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(origin + padding + new Vector2(0, U(50)),
                _continue == null ? "Nothing to fix yet." : "The last run was clean all the way through.",
                Palette.Secondary);
            return;
        }

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            string drill = $"{FontAwesome6.Repeat}  Drill all {_weakSpots.Count}";
            float drillWidth = ImGui.CalcTextSize(drill).X + U(36);

            if (Cards.Button(drill, new Vector2(origin.X + size.X - padding.X - drillWidth, origin.Y + padding.Y - U(8)),
                new Vector2(drillWidth, U(38)), primary: false))
            {
                StartDrill(piece, 0);
                return;
            }
        }

        float gap = U(12);
        float cardWidth = (size.X - padding.X * 2 - gap * (_weakSpots.Count - 1)) / _weakSpots.Count;
        float top = origin.Y + U(72);
        float cardHeight = size.Y - (top - origin.Y) - padding.Y;

        for (int index = 0; index < _weakSpots.Count; index++)
        {
            var spot = _weakSpots[index];
            var at = new Vector2(origin.X + padding.X + index * (cardWidth + gap), top);
            var cardSize = new Vector2(cardWidth, cardHeight);

            Cards.Inset(at, cardSize);

            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton($"##weak{index}", cardSize))
            {
                StartDrill(piece, index);
                return;
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.GetWindowDrawList().AddRect(at, at + cardSize, Palette.U32(Palette.Clean with { W = 0.35f }),
                    ImGuiUtils.Scaled(Cards.InsetRadius));
                ImGui.SetItemTooltip($"Repeat bars {spot.FirstBar}-{spot.LastBar} of {piece.Name}");
            }

            var inner = at + new Vector2(U(18), U(16));

            using (AutoFont mono = new(FontController.Mono(11)))
            {
                Cards.Text(inner, $"BARS {spot.FirstBar}-{spot.LastBar}", Palette.RoughText);
            }

            using (AutoFont mono = new(FontController.Mono(15)))
            {
                Cards.TextRight(at.X + cardWidth - U(18), inner.Y - U(3), $"{spot.Accuracy * 100:0}%",
                    Palette.RoughText);
            }

            using (AutoFont body = new(FontController.GetFontOfSize(15)))
            {
                Cards.Text(new Vector2(inner.X, inner.Y + U(26)), Trim(piece.Name, cardWidth - U(36)), Palette.Text);
            }

            using (AutoFont small = new(FontController.GetFontOfSize(13)))
            {
                Cards.Text(new Vector2(inner.X, inner.Y + U(50)),
                    $"{spot.WrongNotes} wrong on the last pass", Palette.Tertiary);
            }
        }
    }

    private void DrawRecent(Vector2 origin, Vector2 size)
    {
        Cards.Label(origin, "recent");

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            string all = "See every piece";
            float allWidth = ImGui.CalcTextSize(all).X;
            Cards.Text(new Vector2(origin.X + size.X - allWidth, origin.Y - U(2)), all, Palette.Tertiary);

            var hover = new Vector2(origin.X + size.X - allWidth, origin.Y - U(4));
            if (ImGui.IsMouseHoveringRect(hover, hover + new Vector2(allWidth, U(22)))
                && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                WindowsManager.SetWindow(Enums.Windows.MidiBrowser);
                return;
            }
        }

        float top = origin.Y + U(30);
        float cardHeight = size.Y - U(30);

        if (_recent.Count == 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(new Vector2(origin.X, top + U(10)), "Pieces you practise show up here.", Palette.Secondary);
            return;
        }

        float gap = U(24);
        float cardWidth = (size.X - gap * (RecentPiecesShown - 1)) / RecentPiecesShown;

        for (int index = 0; index < _recent.Count; index++)
        {
            var piece = _recent[index];
            var at = new Vector2(origin.X + index * (cardWidth + gap), top);
            var cardSize = new Vector2(cardWidth, cardHeight);

            Cards.Panel(at, cardSize);

            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton($"##recent{index}", cardSize)
                && ModeSelectionWindow.OpenForPractice(piece.FilePath))
            {
                return;
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.GetWindowDrawList().AddRect(at, at + cardSize, Palette.U32(Palette.Clean with { W = 0.35f }),
                    ImGuiUtils.Scaled(Cards.Radius));
                ImGui.SetItemTooltip(File.Exists(piece.FilePath) ? piece.FilePath : "This file has moved or gone");
            }

            var inner = at + new Vector2(U(22), U(20));

            using (AutoFont title = new(FontController.GetFontOfSize(20)))
            {
                Cards.Text(inner, Trim(piece.Name, cardWidth - U(44)), Palette.Text);
            }

            Cards.Ribbon(new Vector2(inner.X, at.Y + cardHeight - U(46)),
                new Vector2(cardWidth - U(44), U(8)), piece.SectionRibbon, U(3));

            using (AutoFont mono = new(FontController.Mono(11)))
            {
                float labelY = at.Y + cardHeight - U(28);
                Cards.Text(new Vector2(inner.X, labelY), $"BEST {piece.BestAccuracy * 100:0}%", Palette.Tertiary);
                Cards.TextRight(at.X + cardWidth - U(22), labelY, Ago(piece.LastPlayedLocal).ToUpperInvariant(),
                    Palette.Tertiary);
            }
        }
    }

    /// <summary>
    /// Opens the piece and repeats the chosen passage. The spots are recut once the file is open,
    /// because until then there is no beat grid to turn a bar number into a time.
    /// </summary>
    private static void StartDrill(PieceProgress piece, int spotIndex)
    {
        if (!ModeSelectionWindow.OpenForPractice(piece.FilePath))
        {
            return;
        }

        double duration = MidiFileData.MidiFile?.GetDuration<MetricTimeSpan>().TotalSeconds ?? 0;
        var spots = WeakSpots.From(piece.LastRun, MidiFileData.BeatTimes, duration, WeakSpotsShown);
        if (spots.Count == 0)
        {
            return;
        }

        DrillQueue.Set(spots);
        DrillQueue.Step(spotIndex);

        if (DrillQueue.Current is { } spot)
        {
            ScreenCanvas.Drill(spot.StartSeconds, spot.EndSeconds);
        }
    }

    private static string PartOfDay() => DateTime.Now.Hour switch
    {
        < 5 => $"{DateTime.Now:dddd} night",
        < 12 => $"{DateTime.Now:dddd} morning",
        < 18 => $"{DateTime.Now:dddd} afternoon",
        _ => $"{DateTime.Now:dddd} evening",
    };

    private static string Ago(DateTime when)
    {
        int days = (DateTime.Now.Date - when.Date).Days;

        return days switch
        {
            <= 0 => "today",
            1 => "yesterday",
            < 7 => $"{days} days ago",
            < 14 => "last week",
            _ => when.ToString("d MMM"),
        };
    }

    private static string Trim(string text, float maxWidth)
    {
        if (ImGui.CalcTextSize(text).X <= maxWidth)
        {
            return text;
        }

        var trimmed = text;
        while (trimmed.Length > 1 && ImGui.CalcTextSize(trimmed + "...").X > maxWidth)
        {
            trimmed = trimmed[..^1];
        }

        return trimmed + "...";
    }
}
