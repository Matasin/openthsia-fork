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

        // An empty weak-spots panel is one row, not a full panel holding one line.
        float weakHeight = _weakSpots.Count == 0 ? U(64) : U(184);
        DrawWeakSpots(new Vector2(left, y), new Vector2(width, weakHeight));
        y += weakHeight + U(28);

        DrawRecent(new Vector2(left, y), width);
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
            Cards.Text(new Vector2(origin.X, origin.Y + U(38)), streak.ToUpperInvariant(), Palette.Label);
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
        var (input, output) = ScreenText.Devices(DevicesManager.IDevice?.Name, DevicesManager.ODevice?.Name);
        string arrow = FontAwesome6.ArrowRight;
        string chevron = FontAwesome6.ChevronRight;

        using AutoFont body = new(FontController.GetFontOfSize(15));

        float dot = U(7);
        float gap = U(8);
        float contentWidth = ImGui.CalcTextSize(input).X + gap + ImGui.CalcTextSize(arrow).X + gap
            + ImGui.CalcTextSize(output).X + U(12) + ImGui.CalcTextSize(chevron).X;
        float width = U(16) + dot + U(10) + contentWidth + U(16);
        var origin = new Vector2(rightEdge.X - width, rightEdge.Y);
        var max = origin + new Vector2(width, height);

        bool hovered = ImGui.IsMouseHoveringRect(origin, max);
        var drawList = ImGui.GetWindowDrawList();
        float radius = U(10);
        drawList.AddRectFilled(origin, max, Palette.U32(hovered ? ImGuiTheme.HtmlToVec4("#1A1D22") : Palette.Panel), radius);
        drawList.AddRect(origin, max, Palette.U32(Palette.Hairline), radius);

        drawList.AddCircleFilled(new Vector2(origin.X + U(16) + dot / 2, origin.Y + height / 2), dot / 2,
            Palette.U32(DevicesManager.IDevice == null ? Palette.Warning : Palette.Clean));

        float x = origin.X + U(16) + dot + U(10);
        float textY = origin.Y + (height - ImGui.GetTextLineHeight()) / 2;

        void Part(string text, Vector4 color, float after)
        {
            drawList.AddText(new Vector2(x, textY), Palette.U32(color), text);
            x += ImGui.CalcTextSize(text).X + after;
        }

        Part(input, DevicesManager.IDevice == null ? Palette.Warning : Palette.Secondary, gap);
        Part(arrow, Palette.Tertiary, gap);
        Part(output, DevicesManager.ODevice == null ? Palette.Tertiary : Palette.Secondary, U(12));
        Part(chevron, Palette.Tertiary, 0);

        if (!hovered)
        {
            return;
        }

        ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        ImGui.SetTooltip("Keyboard and sound output. Click to change them in Settings.");
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            WindowsManager.SetWindow(Enums.Windows.Settings);
        }
    }

    private void DrawContinueCard(Vector2 origin, Vector2 size)
    {
        Cards.Panel(origin, size);
        var padding = new Vector2(U(30), U(28));
        Cards.Label(origin + padding, ScreenText.ResumeTitle(_continue != null));

        if (_continue is not { } piece)
        {
            DrawFirstSteps(origin, size, padding);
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
            ($"{sections} SECTION{(sections == 1 ? "" : "S")}", Palette.Label),
            ($"BEST {piece.BestAccuracy * 100:0}%", Palette.Text),
            ($"{piece.Attempts} TRIES", Palette.Label),
        };

        if (rough > 0)
        {
            meta.Add(($"{rough} STILL ROUGH", Palette.Warning));
        }

        Cards.MetaRow(new Vector2(origin.X + padding.X, origin.Y + U(122)), meta, 15);

        Cards.Ribbon(new Vector2(origin.X + padding.X, origin.Y + U(158)),
            new Vector2(size.X - padding.X * 2, U(14)), piece.SectionRibbon, U(4));

        int bars = piece.LastRun.Bars.Count == 0 ? 0 : piece.LastRun.Bars[^1].Index;
        using (AutoFont small = new(FontController.Label))
        {
            float labelY = origin.Y + U(180);
            Cards.Text(new Vector2(origin.X + padding.X, labelY), "BAR 1", Palette.Label);
            Cards.TextRight(origin.X + size.X - padding.X, labelY, $"BAR {Math.Max(bars, 1)}", Palette.Label);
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

    /// <summary>
    /// First launch: the two things that have to happen before practice can, in order. A piece opened
    /// with no keyboard connected never moves in practice mode.
    /// </summary>
    private void DrawFirstSteps(Vector2 origin, Vector2 size, Vector2 padding)
    {
        using (AutoFont body = new(FontController.GetFontOfSize(17)))
        {
            Cards.Text(origin + padding + new Vector2(0, U(32)),
                "Everything here is built from your runs.", Palette.Secondary);
        }

        bool hasKeyboard = DevicesManager.IDevice != null;
        float stepY = origin.Y + padding.Y + U(82);
        float rowHeight = U(84);

        DrawStep(new Vector2(origin.X + padding.X, stepY), size.X - padding.X * 2, 1, "Connect your keyboard",
            hasKeyboard ? $"{FontAwesome6.Check}  Connected" : $"{FontAwesome6.Keyboard}  Choose device",
            primary: !hasKeyboard, done: hasKeyboard, () => WindowsManager.SetWindow(Enums.Windows.Settings));

        DrawStep(new Vector2(origin.X + padding.X, stepY + rowHeight), size.X - padding.X * 2, 2, "Pick a piece",
            $"{FontAwesome6.FolderOpen}  Open the library", primary: hasKeyboard, done: false,
            () => WindowsManager.SetWindow(Enums.Windows.MidiBrowser));
    }

    private void DrawStep(Vector2 origin, float width, int number, string title, string action, bool primary,
        bool done, Action onClick)
    {
        var drawList = ImGui.GetWindowDrawList();
        float badge = U(32);
        var centre = origin + new Vector2(badge / 2, U(26));
        drawList.AddCircleFilled(centre, badge / 2, Palette.U32(done ? Palette.Clean : Palette.Hairline));

        using (AutoFont mono = new(FontController.Mono(15)))
        {
            string text = done ? string.Empty : $"{number}";
            var textSize = ImGui.CalcTextSize(text);
            drawList.AddText(centre - textSize / 2, Palette.U32(Palette.Text), text);
        }

        if (done)
        {
            using AutoFont icons = new(FontController.GetFontOfSize(15));
            var tick = ImGui.CalcTextSize(FontAwesome6.Check);
            drawList.AddText(centre - tick / 2, Palette.U32(Palette.OnClean), FontAwesome6.Check);
        }

        using (AutoFont body = new(FontController.GetFontOfSize(20)))
        {
            Cards.Text(new Vector2(origin.X + badge + U(16), centre.Y - ImGui.GetTextLineHeight() / 2), title,
                done ? Palette.Secondary : Palette.Text);
        }

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            float buttonWidth = ImGui.CalcTextSize(action).X + U(48);
            var at = new Vector2(origin.X + width - buttonWidth, centre.Y - U(26));
            if (Cards.Button($"{action}##step{number}", at, new Vector2(buttonWidth, U(52)), primary))
            {
                onClick();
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
            Cards.Text(new Vector2(origin.X + padding.X, origin.Y + U(38)), $"{ScreenText.MinutesShown(_minutesToday)}",
                met ? Palette.Clean : Palette.Text);
        }

        float figureWidth;
        using (AutoFont figure = new(FontController.GetFontOfSize(64)))
        {
            figureWidth = ImGui.CalcTextSize($"{ScreenText.MinutesShown(_minutesToday)}").X;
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
            int left = Math.Max(1, goal - ScreenText.MinutesShown(_minutesToday));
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
            Cards.Text(new Vector2(streakX, streakY - U(2)), FontAwesome6.Fire, Palette.Warning);
            streakX += ImGui.CalcTextSize(FontAwesome6.Fire).X + U(9);
        }

        using (AutoFont mono = new(FontController.Label))
        {
            Cards.Text(new Vector2(streakX, streakY),
                _streakDays == 0 ? "NO STREAK YET" : $"{_streakDays} DAY STREAK",
                _streakDays == 0 ? Palette.Label : Palette.Text);
        }
    }

    private void DrawWeekDots(Vector2 origin, float width)
    {
        float gap = U(9);
        float slot = (width - gap * (StreakDaysShown - 1)) / StreakDaysShown;
        float height = U(38);
        var drawList = ImGui.GetWindowDrawList();

        for (int day = 0; day < _week.Count; day++)
        {
            var (date, practised) = _week[day];
            bool isToday = date == DateTime.Now.Date;
            var min = new Vector2(origin.X + day * (slot + gap), origin.Y);
            var max = min + new Vector2(slot, height);

            drawList.AddRectFilled(min, max, Palette.U32(practised ? Palette.Clean : Palette.Hairline), U(9));

            if (isToday)
            {
                drawList.AddRect(min - new Vector2(U(2)), max + new Vector2(U(2)), Palette.U32(Palette.Text), U(11),
                    ImDrawFlags.None, U(1.5f));
            }

            // A practised day says so with a tick as well as the fill.
            string text = practised ? $"{FontAwesome6.Check} {ScreenText.DayShort(date)}" : ScreenText.DayShort(date);
            using AutoFont label = new(FontController.GetFontOfSize(isToday ? 17 : 15));
            var textSize = ImGui.CalcTextSize(text);
            drawList.AddText(min + (max - min) / 2 - textSize / 2,
                Palette.U32(practised ? Palette.OnClean : Palette.Secondary), text);
        }
    }

    private void DrawWeakSpots(Vector2 origin, Vector2 size)
    {
        Cards.Panel(origin, size);
        var padding = new Vector2(U(30), U(24));

        float labelWidth;
        using (AutoFont label = new(FontController.Label))
        {
            labelWidth = ImGui.CalcTextSize("WEAK SPOTS").X;
        }

        if (_continue is not { } piece || _weakSpots.Count == 0)
        {
            // One row: the label, what the panel is for, and why it is empty on the right.
            float rowY = origin.Y + (size.Y - ImGui.GetTextLineHeight()) / 2;
            Cards.Label(new Vector2(origin.X + padding.X, rowY), "weak spots");

            using AutoFont body = new(FontController.GetFontOfSize(15));
            float textY = origin.Y + (size.Y - ImGui.GetTextLineHeight()) / 2;
            Cards.Text(new Vector2(origin.X + padding.X + labelWidth + U(14), textY),
                "The bars you keep losing show up here.", Palette.Tertiary);
            Cards.TextRight(origin.X + size.X - padding.X, textY,
                _continue == null ? "Nothing to fix yet." : "The last run was clean all the way through.",
                Palette.Secondary);
            return;
        }

        Cards.Label(origin + padding, "weak spots");

        // Every spot here comes from the same piece, so it is named once, in the header.
        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            Cards.Text(origin + padding + new Vector2(labelWidth + U(14), -U(2)),
                ScreenText.WeakSpotsIntro(Trim(piece.Name, size.X * 0.4f)),
                Palette.Tertiary);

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
        float cardHeight = U(88);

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

            bool hovered = ImGui.IsItemHovered();
            if (hovered)
            {
                ImGui.GetWindowDrawList().AddRect(at, at + cardSize, Palette.U32(ImGuiTheme.HtmlToVec4("#2F3540")),
                    ImGuiUtils.Scaled(Cards.InsetRadius));
                ImGui.SetItemTooltip($"Drill bars {spot.FirstBar}-{spot.LastBar}");
            }

            var inner = at + new Vector2(U(18), U(16));

            using (AutoFont mono = new(FontController.Label))
            {
                Cards.Text(inner, $"BARS {spot.FirstBar}-{spot.LastBar}", Palette.Warning);
            }

            // The figure says what it measures: "50% right", then the wrong notes beside it.
            float figureRight;
            using (AutoFont mono = new(FontController.Mono(19)))
            {
                string figure = ScreenText.AccuracyRight(spot.Accuracy);
                Cards.Text(new Vector2(inner.X, inner.Y + U(24)), figure, Palette.Text);
                figureRight = inner.X + ImGui.CalcTextSize(figure).X;
            }

            using (AutoFont small = new(FontController.GetFontOfSize(15)))
            {
                Cards.Text(new Vector2(figureRight + U(12), inner.Y + U(28)),
                    Trim($"· {spot.WrongNotes} wrong last pass", at.X + cardWidth - U(60) - figureRight),
                    Palette.Secondary);
            }

            // The per-card drill, visible rather than only on hover.
            float button = U(32);
            var buttonMin = new Vector2(at.X + cardWidth - U(14) - button, at.Y + (cardHeight - button) / 2);
            var drawList = ImGui.GetWindowDrawList();
            drawList.AddRectFilled(buttonMin, buttonMin + new Vector2(button),
                Palette.U32(hovered ? Palette.Clean : Palette.Hairline), U(9));

            using (AutoFont icons = new(FontController.Font16_Icon12))
            {
                var iconSize = ImGui.CalcTextSize(FontAwesome6.RotateRight);
                drawList.AddText(buttonMin + new Vector2(button) / 2 - iconSize / 2,
                    Palette.U32(hovered ? Palette.OnClean : Palette.Secondary), FontAwesome6.RotateRight);
            }
        }
    }

    private void DrawRecent(Vector2 origin, float width)
    {
        Cards.Label(origin, "recent");

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            string all = $"See every piece  {FontAwesome6.ChevronRight}";
            float allWidth = ImGui.CalcTextSize(all).X;
            var hover = new Vector2(origin.X + width - allWidth, origin.Y - U(4));
            bool hovered = ImGui.IsMouseHoveringRect(hover, hover + new Vector2(allWidth, U(22)));
            Cards.Text(new Vector2(origin.X + width - allWidth, origin.Y - U(2)), all,
                hovered ? Palette.Text : Palette.Secondary);

            if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                WindowsManager.SetWindow(Enums.Windows.MidiBrowser);
                return;
            }
        }

        float top = origin.Y + U(30);
        float cardHeight = U(120);

        if (_recent.Count == 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(new Vector2(origin.X, top + U(10)), "Pieces you practise show up here.", Palette.Secondary);
            return;
        }

        float gap = U(24);
        float cardWidth = (width - gap * (RecentPiecesShown - 1)) / RecentPiecesShown;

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

            bool hovered = ImGui.IsItemHovered();
            if (hovered)
            {
                ImGui.GetWindowDrawList().AddRect(at, at + cardSize, Palette.U32(Palette.Clean with { W = 0.35f }),
                    ImGuiUtils.Scaled(Cards.Radius));
                ImGui.SetItemTooltip(File.Exists(piece.FilePath) ? $"Practise {piece.FilePath}" : "This file has moved or gone");
            }

            var inner = at + new Vector2(U(20), U(18));
            float button = U(32);
            float textWidth = cardWidth - U(40) - button - U(10);

            using (AutoFont title = new(FontController.GetFontOfSize(15)))
            {
                Cards.Text(inner, Trim(piece.Name, textWidth), Palette.Text);
            }

            // Practise, as a visible button: the whole card starts it, the button says so.
            var buttonMin = new Vector2(at.X + cardWidth - U(20) - button, inner.Y - U(6));
            var drawList = ImGui.GetWindowDrawList();
            drawList.AddRectFilled(buttonMin, buttonMin + new Vector2(button),
                Palette.U32(hovered ? Palette.Clean : Palette.Hairline), U(9));
            using (AutoFont icons = new(FontController.Font16_Icon12))
            {
                var iconSize = ImGui.CalcTextSize(FontAwesome6.Play);
                drawList.AddText(buttonMin + new Vector2(button) / 2 - iconSize / 2,
                    Palette.U32(hovered ? Palette.OnClean : Palette.Secondary), FontAwesome6.Play);
            }

            Cards.Ribbon(new Vector2(inner.X, at.Y + U(56)), new Vector2(cardWidth - U(40), U(8)),
                piece.SectionRibbon, U(3));

            using (AutoFont small = new(FontController.GetFontOfSize(15)))
            {
                Cards.Text(new Vector2(inner.X, at.Y + cardHeight - U(36)),
                    ScreenText.RecentLine(piece.BestAccuracy, piece.LastPlayedLocal, DateTime.Now), Palette.Secondary);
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
