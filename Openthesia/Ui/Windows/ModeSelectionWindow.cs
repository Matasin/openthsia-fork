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
/// What this run is going to be, before it starts. The old screen had three buttons and a caption;
/// starting in the middle of a piece, slowed down, one hand at a time is what practice actually is.
/// </summary>
public class ModeSelectionWindow : ImGuiWindow
{
    private enum Mode { Practice, Listen, Arrange }

    private enum StartAt { Beginning, WhereYouLeftOff, WeakSpots }

    private const float DesignHeight = 1080f;
    private const float MinimumTempo = 0.5f;
    private const float TempoStep = 0.05f;

    /// <summary>The choices column when the history panel is hidden. Wider than this, rows read as gaps.</summary>
    private const float MaxColumnWidth = 1100f;

    /// <summary>An unselected choice, the same in every group on this screen.</summary>
    private static readonly Vector4 Unselected = ImGuiTheme.HtmlToVec4("#1A1D22");

    private Mode _mode = Mode.Practice;
    private StartAt _startAt = StartAt.Beginning;
    private float _tempo = 1f;
    private float _unit = 1f;

    private static IReadOnlyList<WeakSpot> _weakSpots = [];
    private static IReadOnlyList<float?> _ribbon = [];
    private static RunRecord? _lastRun;
    private static SongScore? _score;

    public ModeSelectionWindow()
    {
        _id = Enums.Windows.ModeSelection.ToString();
        _active = false;
    }

    public override void SetActive(bool active)
    {
        base.SetActive(active);

        if (!active)
        {
            return;
        }

        var runs = ScoreBook.RunsFor(MidiFileData.FilePath);
        _score = ScoreBook.Best(MidiFileData.FilePath);
        _lastRun = runs.Count == 0 ? null : runs[^1];
        _ribbon = SectionGrades.Ribbon(runs);
        _weakSpots = _lastRun == null
            ? []
            : WeakSpots.From(_lastRun, MidiFileData.BeatTimes, PieceDuration, 4);

        _startAt = _weakSpots.Count > 0 ? StartAt.WeakSpots : StartAt.Beginning;
        _mode = Mode.Practice;
        _tempo = 1f;
    }

    private static double PieceDuration =>
        MidiFileData.MidiFile?.GetDuration<MetricTimeSpan>().TotalSeconds ?? 0;

    private float U(float value) => value * _unit;

    /// <summary>
    /// Opens a piece straight into practice. The home screen picks up where the player left off, and
    /// that is one decision, not a file browser and a mode dialog.
    /// </summary>
    public static bool OpenForPractice(string filePath) => OpenIn(filePath, learningMode: true, editMode: false);

    /// <summary>Opens a piece in a chosen mode, skipping the setup screen.</summary>
    public static bool OpenIn(string filePath, bool learningMode, bool editMode)
    {
        if (!Open(filePath))
        {
            return false;
        }

        SetupMode(learningMode, editMode);
        return true;
    }

    /// <summary>Loads a piece and shows the setup screen, for when the run wants deciding first.</summary>
    public static bool Open(string filePath)
    {
        if (!File.Exists(filePath))
        {
            return false;
        }

        MidiFileHandler.LoadMidiFile(filePath);
        MidiPlayer.Prime();
        WindowsManager.SetWindow(Enums.Windows.ModeSelection);
        return true;
    }

    protected override void OnImGui()
    {
        ImGui.GetWindowDrawList().AddRectFilled(Vector2.Zero, _io.DisplaySize, Palette.U32(Palette.Canvas));
        _unit = Math.Min(FontController.DSF, _io.DisplaySize.Y / DesignHeight);

        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            WindowsManager.SetWindow(Enums.Windows.MidiBrowser);
            return;
        }

        // A piece never played has nothing to show beside the choices, so they get the room instead.
        bool hasHistory = _lastRun != null;
        float sidebar = hasHistory ? Math.Min(U(560), _io.DisplaySize.X * 0.32f) : 0;
        float padding = U(56);
        float left = padding;
        float width = _io.DisplaySize.X - sidebar - padding * 2;
        if (!hasHistory)
        {
            // Without the history panel the column is centred, so the window is not 40% empty on one side.
            width = Math.Min(width, U(MaxColumnWidth));
            left = RowLayout.CentredLeft(_io.DisplaySize.X, width, padding);
        }

        if (hasHistory)
        {
            DrawLastTime(new Vector2(_io.DisplaySize.X - sidebar, 0), sidebar);
        }

        float y = U(64);

        using (AutoFont icons = new(FontController.Font16_Icon12))
        {
            if (Cards.Button($"{FontAwesome6.ChevronLeft}   Library", new Vector2(left, y),
                new Vector2(U(140), U(38)), primary: false))
            {
                WindowsManager.SetWindow(Enums.Windows.MidiBrowser);
                return;
            }
        }
        y += U(74);

        using (AutoFont title = new(FontController.GetFontOfSize(48)))
        {
            Cards.Text(new Vector2(left, y),
                Trim(Path.GetFileNameWithoutExtension(MidiFileData.FilePath), width), Palette.Text);
        }
        y += U(72);

        DrawPieceMeta(new Vector2(left, y));
        y += U(52);

        y += DrawModeCards(new Vector2(left, y), width) + U(28);

        y += DrawRunOptions(new Vector2(left, y), width) + U(32);

        y += DrawPieceMap(new Vector2(left, y), width) + U(32);

        DrawStartButton(new Vector2(left, y), width);
    }

    private void DrawPieceMeta(Vector2 origin)
    {
        var meta = new List<(string, Vector4)>();

        double duration = PieceDuration;
        if (duration > 0)
        {
            meta.Add(($"{TimeSpan.FromSeconds(duration):m\\:ss}", Palette.Label));
        }

        int bars = MidiFileData.BeatTimes.Count / BeatGrid.BeatsPerBar;
        if (bars > 0)
        {
            meta.Add(($"{bars} BARS", Palette.Label));
        }

        meta.Add(($"{MidiFileData.SectionTimes.Count + 1} SECTIONS", Palette.Label));
        meta.Add(($"{MidiFileData.Notes.Count} NOTES", Palette.Label));

        Cards.MetaRow(origin, meta, 12);
    }

    /// <summary>The three mode cards. Returns their height, which grows with the longest description.</summary>
    private float DrawModeCards(Vector2 origin, float width)
    {
        float gap = U(20);
        float cardWidth = (width - gap * 2) / 3;
        float textWidth = cardWidth - U(52);

        var cards = new (Mode Mode, string Icon, string Title, string Body)[]
        {
            (Mode.Practice, FontAwesome6.Keyboard, "Practice",
                "The piece waits for the right note before it moves on. Scores every bar so the summary knows what to drill."),
            (Mode.Listen, FontAwesome6.Headphones, "Listen",
                "Plays straight through. Useful for hearing a section at tempo before you try to play it."),
            (Mode.Arrange, FontAwesome6.Hands, "Arrange",
                "Fix which hand plays what and set fingerings. Saved with the piece."),
        };

        // Sized from the wrapped text, so the longest description never runs past the card's edge.
        float bodyLine;
        int mostLines;
        using (AutoFont small = new(FontController.GetFontOfSize(15)))
        {
            bodyLine = ImGui.GetTextLineHeight() * 1.35f;
            mostLines = cards.Max(card => TextWrap.Lines(card.Body, textWidth, text => ImGui.CalcTextSize(text).X).Count);
        }

        float height = U(28) + U(46) + U(52) + mostLines * bodyLine + U(24);

        foreach (var (mode, icon, title, body) in cards)
        {
            int index = (int)mode;
            var at = new Vector2(origin.X + index * (cardWidth + gap), origin.Y);
            var size = new Vector2(cardWidth, height);
            bool selected = _mode == mode;

            Cards.Panel(at, size);
            if (selected)
            {
                ImGui.GetWindowDrawList().AddRect(at, at + size, Palette.U32(Palette.Clean),
                    ImGuiUtils.Scaled(Cards.Radius), ImDrawFlags.None, U(2));
            }

            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton($"##mode{mode}", size))
            {
                _mode = mode;
            }

            var inner = at + new Vector2(U(26), U(28));
            float badge = U(46);
            ImGui.GetWindowDrawList().AddRectFilled(inner, inner + new Vector2(badge),
                Palette.U32(selected ? Palette.Clean with { W = 0.16f } : Palette.Hairline), U(12));

            using (AutoFont icons = new(FontController.Font16_Icon16))
            {
                var iconSize = ImGui.CalcTextSize(icon);
                Cards.Text(inner + new Vector2(badge / 2, badge / 2) - iconSize / 2, icon,
                    selected ? Palette.Clean : Palette.Secondary);
            }

            using (AutoFont name = new(FontController.GetFontOfSize(25)))
            {
                Cards.Text(new Vector2(inner.X, inner.Y + badge + U(16)), title, Palette.Text);
            }

            using (AutoFont small = new(FontController.GetFontOfSize(15)))
            {
                DrawWrapped(new Vector2(inner.X, inner.Y + badge + U(52)), textWidth, body, Palette.Secondary);
            }

            if (!selected)
            {
                continue;
            }

            // The tick sits in the corner the text never reaches, beside the badge.
            using (AutoFont icons = new(FontController.GetFontOfSize(20)))
            {
                var tick = ImGui.CalcTextSize(FontAwesome6.CircleCheck);
                Cards.Text(new Vector2(at.X + cardWidth - U(24) - tick.X, inner.Y + (badge - tick.Y) / 2),
                    FontAwesome6.CircleCheck, Palette.Clean);
            }
        }

        return height;
    }

    /// <summary>
    /// Where to start, how fast and with which hands. One row when it fits; tempo and hands take a
    /// second row when the window is too narrow for the chips beside them. Returns the height used.
    /// </summary>
    private float DrawRunOptions(Vector2 origin, float width)
    {
        Cards.Label(origin, "start at");

        float y = origin.Y + U(26);
        float x = origin.X;
        float chipGap = U(8);

        var options = new (StartAt Option, string Label, bool Enabled, string Why)[]
        {
            (StartAt.Beginning, "The beginning", true, string.Empty),
            (StartAt.WhereYouLeftOff, "Where you left off", _lastRun != null,
                "Play the piece once to have a place to pick up from."),
            (StartAt.WeakSpots, "Weak spots only", _weakSpots.Count > 0,
                "Play the piece once to find weak spots."),
        };

        float chipsWidth;
        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            chipsWidth = options.Sum(option => ImGui.CalcTextSize(option.Label).X + U(36)) + chipGap * (options.Length - 1);

            foreach (var (option, label, enabled, why) in options)
            {
                float chip = ImGui.CalcTextSize(label).X + U(36);
                bool selected = _startAt == option;

                var at = new Vector2(x, y);
                var size = new Vector2(chip, U(42));
                var drawList = ImGui.GetWindowDrawList();
                float alpha = enabled ? 1f : 0.4f;

                // The same selected style as the hands control beside it: solid green, dark type.
                drawList.AddRectFilled(at, at + size,
                    Palette.U32(selected ? Palette.Clean : Unselected with { W = alpha }), U(9));

                ImGui.SetCursorScreenPos(at);
                if (ImGui.InvisibleButton($"##start{option}", size) && enabled)
                {
                    _startAt = option;
                }

                if (!enabled)
                {
                    ImGui.SetItemTooltip(why);
                }

                var textColor = selected ? Palette.OnClean : Palette.Secondary;
                Cards.Text(at + new Vector2(U(18), (size.Y - ImGui.GetTextLineHeight()) / 2), label,
                    textColor with { W = alpha });

                x += chip + chipGap;
            }
        }

        // Disabled chips say why without a hover.
        float hintHeight = 0;
        if (options.Any(option => !option.Enabled))
        {
            using AutoFont hint = new(FontController.GetFontOfSize(13));
            Cards.Text(new Vector2(origin.X, y + U(42) + U(10)), "Play the piece once to unlock these.", Palette.Label);
            hintHeight = U(26);
        }

        float tempoWidth = U(300);
        float handsWidth = U(300);
        float groupGap = U(32);
        bool stacked = RowLayout.ShouldStack(width, groupGap, chipsWidth, tempoWidth, handsWidth);

        float rowTop = stacked ? origin.Y + U(98) + hintHeight : origin.Y;
        float tempoLeft = stacked ? origin.X : origin.X + width - handsWidth - groupGap - tempoWidth;
        float handsLeft = tempoLeft + tempoWidth + groupGap;

        DrawTempo(new Vector2(tempoLeft, rowTop), tempoWidth);
        DrawHands(new Vector2(handsLeft, rowTop), handsWidth);

        float height = rowTop - origin.Y + U(26) + U(42) + U(22);
        return stacked ? height : MathF.Max(height, U(26) + U(42) + hintHeight + U(10));
    }

    /// <summary>Starting tempo: the value, the range it can go to, and a step either way.</summary>
    private void DrawTempo(Vector2 origin, float width)
    {
        Cards.Label(origin, "starting tempo");

        using (AutoFont mono = new(FontController.Mono(15)))
        {
            Cards.TextRight(origin.X + width, origin.Y - U(2), ScreenText.Tempo(_tempo), Palette.Text);
        }

        float step = U(36);
        float top = origin.Y + U(26);
        float trackLeft = origin.X + step + U(10);
        float trackWidth = width - (step + U(10)) * 2;

        using (AutoFont icons = new(FontController.GetFontOfSize(15)))
        {
            bool slower = Cards.Button($"{FontAwesome6.Minus}##tempo down", new Vector2(origin.X, top + U(3)), new Vector2(step),
                primary: false);
            if (slower)
            {
                _tempo = ScreenText.StepTempo(_tempo, -TempoStep, MinimumTempo, 1f);
            }
            ImGui.SetItemTooltip("5% slower");

            bool faster = Cards.Button($"{FontAwesome6.Plus}##tempo up", new Vector2(origin.X + width - step, top + U(3)),
                new Vector2(step), primary: false);
            if (faster)
            {
                _tempo = ScreenText.StepTempo(_tempo, TempoStep, MinimumTempo, 1f);
            }
            ImGui.SetItemTooltip("5% faster");
        }

        ImGui.SetCursorScreenPos(new Vector2(trackLeft, top + U(12)));
        ImGui.SetNextItemWidth(trackWidth);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, Palette.Hairline);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, Palette.Hairline);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, Palette.Hairline);
        ImGui.PushStyleColor(ImGuiCol.SliderGrab, Palette.Text);
        ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, Palette.Text);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(0, U(2)));
        ImGui.PushStyleVar(ImGuiStyleVar.GrabRounding, U(8));
        ImGui.PushStyleVar(ImGuiStyleVar.GrabMinSize, U(16));
        ImGui.SliderFloat("##tempo", ref _tempo, MinimumTempo, 1f, string.Empty);
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor(5);

        using AutoFont small = new(FontController.LabelSmall);
        float endsY = top + U(44);
        Cards.Text(new Vector2(trackLeft, endsY), ScreenText.Tempo(MinimumTempo), Palette.Label);
        Cards.TextRight(trackLeft + trackWidth, endsY, ScreenText.Tempo(1f), Palette.Label);
    }

    /// <summary>
    /// Which hands play, as one choice. Two tinted toggles left it unclear whether both were on, and the
    /// green one read as selected. The hand colours stay, as a dot beside the name.
    /// </summary>
    private void DrawHands(Vector2 origin, float width)
    {
        Cards.Label(origin, "hands");

        ref bool left = ref ScreenCanvasControls.LeftHandActiveRef();
        ref bool right = ref ScreenCanvasControls.RightHandActiveRef();
        var current = HandChoices.From(left, right);

        var segments = new (HandChoice Choice, string Label, Vector4? Dot)[]
        {
            (HandChoice.Both, "Both", null),
            (HandChoice.Left, "Left", Palette.Rough),
            (HandChoice.Right, "Right", Palette.Clean),
        };

        float gap = U(4);
        float segment = (width - gap * (segments.Length - 1)) / segments.Length;
        float top = origin.Y + U(26);
        var drawList = ImGui.GetWindowDrawList();

        using AutoFont body = new(FontController.GetFontOfSize(15));

        for (int index = 0; index < segments.Length; index++)
        {
            var (choice, label, dot) = segments[index];
            bool selected = current == choice;
            var at = new Vector2(origin.X + index * (segment + gap), top);
            var size = new Vector2(segment, U(42));

            drawList.AddRectFilled(at, at + size,
                Palette.U32(selected ? Palette.Clean : Unselected), U(9));

            ImGui.SetCursorScreenPos(at);
            if (ImGui.InvisibleButton($"##hands{choice}", size))
            {
                (left, right) = HandChoices.Apply(choice);
            }

            if (ImGui.IsItemHovered() && !selected)
            {
                drawList.AddRect(at, at + size, Palette.U32(Palette.Hairline), U(9));
            }

            float dotSize = dot == null ? 0 : U(8) + U(8);
            var textSize = ImGui.CalcTextSize(label);
            float textLeft = at.X + (size.X - textSize.X - dotSize) / 2;

            if (dot is { } color)
            {
                float radius = U(4);
                var centre = new Vector2(textLeft + radius, at.Y + size.Y / 2);
                drawList.AddCircleFilled(centre, radius, Palette.U32(color));
                if (selected)
                {
                    // Green on the green fill would vanish; the ring keeps the right hand's dot visible.
                    drawList.AddCircle(centre, radius + U(1), Palette.U32(Palette.OnClean), 0, U(1.5f));
                }
                textLeft += dotSize;
            }

            Cards.Text(new Vector2(textLeft, at.Y + (size.Y - textSize.Y) / 2), label,
                selected ? Palette.OnClean : Palette.Secondary);
        }
    }

    /// <summary>
    /// The whole piece at a glance, with the stretch about to be played lit. A piece is a shape
    /// before it is a list of bars, and starting in the middle is easier to aim when you can see it.
    /// </summary>
    private float DrawPieceMap(Vector2 origin, float width)
    {
        Cards.Label(origin, "the whole piece");
        float height = U(26) + U(140) + U(24);

        var at = new Vector2(origin.X, origin.Y + U(26));
        var size = new Vector2(width, U(140));

        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(at, at + size, Palette.U32(Palette.Rail), U(12));
        drawList.AddRect(at, at + size, Palette.U32(Palette.Hairline), U(12));

        double duration = PieceDuration;
        if (duration <= 0 || MidiFileData.Notes.Count == 0)
        {
            return height;
        }

        int lowest = MidiFileData.Notes.Min(note => (int)note.NoteNumber);
        int highest = Math.Max(lowest + 1, MidiFileData.Notes.Max(note => (int)note.NoteNumber));
        float inner = size.Y - U(16);

        foreach (var note in MidiFileData.Notes)
        {
            double start = note.TimeAs<MetricTimeSpan>(MidiFileData.TempoMap).TotalSeconds;
            double length = note.LengthAs<MetricTimeSpan>(MidiFileData.TempoMap).TotalSeconds;

            float x = at.X + (float)(start / duration) * size.X;
            float noteWidth = MathF.Max(U(2), (float)(length / duration) * size.X);
            float y = at.Y + U(8) + inner * (1 - (note.NoteNumber - lowest) / (float)(highest - lowest));

            drawList.AddRectFilled(new Vector2(x, y), new Vector2(x + noteWidth, y + U(3)),
                Palette.U32(Palette.Secondary with { W = 0.45f }), U(2));
        }

        float barsY = at.Y + size.Y + U(6);

        using (AutoFont small = new(FontController.LabelSmall))
        {
            // Where each section starts, as a bar number under its divider.
            Cards.Text(new Vector2(at.X, barsY), "1", Palette.Label);

            foreach (double boundary in MidiFileData.SectionTimes)
            {
                float x = at.X + (float)(boundary / duration) * size.X;
                drawList.AddLine(new Vector2(x, at.Y), new Vector2(x, at.Y + size.Y),
                    Palette.U32(new Vector4(1, 1, 1, 0.13f)));
                Cards.Text(new Vector2(x + U(4), barsY), $"{ScreenText.BarAt(boundary, MidiFileData.BeatTimes)}",
                    Palette.Label);
            }
        }

        var (from, to) = StartSpan(duration);
        float bandFrom = at.X + (float)(from / duration) * size.X;
        float bandTo = at.X + (float)(to / duration) * size.X;

        drawList.AddRectFilled(new Vector2(bandFrom, at.Y), new Vector2(bandTo, at.Y + size.Y),
            Palette.U32(Palette.Clean with { W = 0.13f }));
        drawList.AddLine(new Vector2(bandFrom, at.Y), new Vector2(bandFrom, at.Y + size.Y),
            Palette.U32(Palette.Clean), U(2));
        drawList.AddLine(new Vector2(bandTo, at.Y), new Vector2(bandTo, at.Y + size.Y),
            Palette.U32(Palette.Clean), U(2));

        using (AutoFont small = new(FontController.LabelSmall))
        {
            Cards.Text(new Vector2(bandFrom + U(8), at.Y + U(8)), "STARTS HERE", Palette.Clean);
        }

        return height;
    }

    private (double From, double To) StartSpan(double duration) => _startAt switch
    {
        StartAt.WeakSpots when _weakSpots.Count > 0 => (_weakSpots[0].StartSeconds, _weakSpots[0].EndSeconds),
        StartAt.WhereYouLeftOff => PracticeLoop.SectionAt(FirstRoughSecond(duration), duration),
        _ => (0, Math.Min(duration, PracticeLoop.NextSectionStart(0, duration))),
    };

    /// <summary>Where the last pass first went wrong, which is where picking up again makes sense.</summary>
    private double FirstRoughSecond(double duration)
    {
        for (int section = 0; section < _ribbon.Count; section++)
        {
            if (_ribbon[section] is { } graded && !PracticeGrade.IsClean(graded))
            {
                return section == 0 ? 0 : MidiFileData.SectionTimes.ElementAtOrDefault(section - 1);
            }
        }

        return 0;
    }

    private void DrawStartButton(Vector2 origin, float width)
    {
        string label = _mode switch
        {
            Mode.Listen => $"{FontAwesome6.Play}  Listen",
            Mode.Arrange => $"{FontAwesome6.Play}  Open the arranger",
            _ => $"{FontAwesome6.Play}  Start practising",
        };

        using (AutoFont body = new(FontController.GetFontOfSize(20)))
        {
            float buttonWidth = ImGui.CalcTextSize(label).X + U(68);

            if (Cards.Button(label, origin, new Vector2(buttonWidth, U(62)), primary: true)
                || ImGui.IsKeyPressed(ImGuiKey.Space, false))
            {
                Start();
                return;
            }

            // What the button is about to do, read back beside it.
            var hands = HandChoices.From(ScreenCanvasControls.LeftHandActiveRef(), ScreenCanvasControls.RightHandActiveRef());
            string summary = _mode switch
            {
                Mode.Practice => ScreenText.StartSummary(
                    ScreenText.BarAt(StartSpan(PieceDuration).From, MidiFileData.BeatTimes), _tempo, hands),
                Mode.Listen => $"Plays through at {ScreenText.Tempo(_tempo)}",
                _ => "Hands and fingerings",
            };

            using AutoFont small = new(FontController.GetFontOfSize(15));
            Cards.Text(new Vector2(origin.X + buttonWidth + U(24), origin.Y + U(10)), summary, Palette.Secondary);
            Cards.Text(new Vector2(origin.X + buttonWidth + U(24), origin.Y + U(34)),
                "SPACE to start  ·  ESC to go back", Palette.Tertiary);
        }
    }

    private void Start()
    {
        SetupMode(_mode == Mode.Practice, _mode == Mode.Arrange);
        MidiPlayer.Speed = _tempo;

        if (_mode != Mode.Practice)
        {
            return;
        }

        if (_startAt == StartAt.WeakSpots && _weakSpots.Count > 0)
        {
            DrillQueue.Set(_weakSpots);
            ScreenCanvas.Drill(_weakSpots[0].StartSeconds, _weakSpots[0].EndSeconds);
            return;
        }

        if (_startAt == StartAt.WhereYouLeftOff)
        {
            ScreenCanvas.StartAt(FirstRoughSecond(PieceDuration));
        }
    }

    /// <summary>How the piece went last time, which is the only reason to change anything above.</summary>
    private void DrawLastTime(Vector2 origin, float width)
    {
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(origin, new Vector2(origin.X + width, _io.DisplaySize.Y), Palette.U32(Palette.Rail));
        drawList.AddLine(origin, new Vector2(origin.X, _io.DisplaySize.Y), Palette.U32(Palette.Hairline));

        float padding = U(44);
        float left = origin.X + padding;
        float inner = width - padding * 2;
        float y = U(64);

        if (_lastRun is not { } last)
        {
            Cards.Label(new Vector2(left, y), "first time out");

            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(new Vector2(left, y + U(34)),
                "Nothing recorded for this piece yet.", Palette.Secondary);
            return;
        }

        int daysAgo = (DateTime.Now.Date - last.StartedUtc.ToLocalTime().Date).Days;
        string when = daysAgo switch { 0 => "TODAY", 1 => "YESTERDAY", _ => $"{daysAgo} DAYS AGO" };
        Cards.Label(new Vector2(left, y), $"last time · {when}");
        y += U(40);

        using (AutoFont figure = new(FontController.GetFontOfSize(64)))
        {
            Cards.Text(new Vector2(left, y), $"{last.Accuracy * 100:0}%",
                PracticeGrade.IsClean(last.Accuracy) ? Palette.Clean : Palette.Text);
        }

        if (_score != null)
        {
            Cards.Label(new Vector2(left + inner - U(90), y + U(6)), "best");

            using AutoFont figure = new(FontController.GetFontOfSize(30));
            Cards.TextRight(left + inner, y + U(26), $"{_score.BestAccuracy * 100:0}%", Palette.Text);
        }
        y += U(96);

        Cards.Ribbon(new Vector2(left, y), new Vector2(inner, U(14)), _ribbon, U(4));
        y += U(30);

        int clean = _ribbon.Count(section => section is { } graded && PracticeGrade.IsClean(graded));
        int rough = _ribbon.Count(section => section is { } graded && !PracticeGrade.IsClean(graded));
        int never = _ribbon.Count - clean - rough;

        DrawLegend(new Vector2(left, y), [(Palette.Clean, $"CLEAN {clean}"), (Palette.Warning, $"ROUGH {rough}"),
            (Palette.Unplayed, $"NEVER PLAYED {never}")]);
        y += U(44);

        Cards.Label(new Vector2(left, y), "what tripped you up");
        y += U(28);

        if (_weakSpots.Count == 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(15));
            Cards.Text(new Vector2(left, y), "Nothing. The last pass was clean.", Palette.Secondary);
            return;
        }

        foreach (var spot in _weakSpots)
        {
            var at = new Vector2(left, y);
            var size = new Vector2(inner, U(56));
            Cards.Panel(at, size);

            using (AutoFont mono = new(FontController.Mono(12)))
            {
                Cards.Text(at + new Vector2(U(16), U(20)), $"BARS {spot.FirstBar}-{spot.LastBar}", Palette.Warning);
            }

            using (AutoFont body = new(FontController.GetFontOfSize(15)))
            {
                Cards.Text(at + new Vector2(U(120), U(18)), $"{spot.WrongNotes} wrong", Palette.Secondary);
            }

            using (AutoFont mono = new(FontController.Mono(15)))
            {
                Cards.TextRight(at.X + inner - U(16), at.Y + U(18), $"{spot.Accuracy * 100:0}%", Palette.Warning);
            }

            y += U(64);
        }
    }

    private void DrawLegend(Vector2 origin, IReadOnlyList<(Vector4 Color, string Text)> entries)
    {
        using AutoFont mono = new(FontController.LabelSmall);

        float x = origin.X;
        float dot = U(8);

        foreach (var (color, text) in entries)
        {
            ImGui.GetWindowDrawList().AddRectFilled(new Vector2(x, origin.Y + U(3)),
                new Vector2(x + dot, origin.Y + U(3) + dot), Palette.U32(color), U(2));

            Cards.Text(new Vector2(x + dot + U(6), origin.Y), text, Palette.Label);
            x += dot + U(6) + ImGui.CalcTextSize(text).X + U(18);
        }
    }

    private static void DrawWrapped(Vector2 origin, float width, string text, Vector4 color)
    {
        float lineHeight = ImGui.GetTextLineHeight() * 1.35f;
        float y = origin.Y;

        foreach (var line in TextWrap.Lines(text, width, part => ImGui.CalcTextSize(part).X))
        {
            Cards.Text(new Vector2(origin.X, y), line, color);
            y += lineHeight;
        }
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

    private static void SetupMode(bool learningMode, bool editMode)
    {
        ScreenCanvasControls.SetLearningMode(learningMode);
        ScreenCanvasControls.SetEditMode(editMode);

        if (CoreSettings.AutoHandSplit)
        {
            HandAssignments.ApplyAutoSplit();
        }
        else
        {
            LeftRightData.S_IsRightNote = Enumerable.Repeat(true, MidiFileData.Notes.Count).ToList();
            HandAssignments.ClearAssists();
        }

        MidiEditing.ReadData(); // a hands file the user saved overrides the guess
        MidiEditing.EnsureFingers();
        MidiEditing.EnsureAutoFingerings();
        PracticeStats.Reset();
        PracticePlan.Invalidate();
        SectionGrades.LoadFrom(ScoreBook.RunsFor(MidiFileData.FilePath));
        DrillQueue.Clear();

        /* Practice follows the player: it runs from the moment the screen opens and stops itself at
           the first note it is waiting for, rather than asking for play to be pressed first. */
        if (learningMode)
        {
            MidiPlayer.RequestPlayback();

            if (CoreSettings.CountIn)
            {
                CountIn.Begin(BeatGrid.BeatSecondsAt(MidiFileData.BeatTimes, 0));
            }
        }

        // Map each note (possibly multiple at the same time/number) to its indices in the MIDI file
        LeftRightData.S_NoteIndexMap = new Dictionary<string, List<int>>();

        foreach (var (note, i) in MidiFileData.Notes.Select((note, i) => (note, i)))
        {
            var key = $"{note.NoteNumber}_{note.Time}";

            if (!LeftRightData.S_NoteIndexMap.TryGetValue(key, out var indexList))
            {
                indexList = new List<int>();
                LeftRightData.S_NoteIndexMap[key] = indexList;
            }

            indexList.Add(i);
        }

        WindowsManager.SetWindow(Enums.Windows.MidiPlayback);
    }
}
