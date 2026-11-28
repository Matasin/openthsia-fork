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

        float sidebar = Math.Min(U(560), _io.DisplaySize.X * 0.32f);
        float padding = U(56);
        float left = padding;
        float width = _io.DisplaySize.X - sidebar - padding * 2;

        DrawLastTime(new Vector2(_io.DisplaySize.X - sidebar, 0), sidebar);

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

        DrawModeCards(new Vector2(left, y), width);
        y += U(230);

        DrawRunOptions(new Vector2(left, y), width);
        y += U(120);

        DrawPieceMap(new Vector2(left, y), width);
        y += U(190);

        DrawStartButton(new Vector2(left, _io.DisplaySize.Y - U(64) - U(62)), width);
    }

    private void DrawPieceMeta(Vector2 origin)
    {
        var meta = new List<(string, Vector4)>();

        double duration = PieceDuration;
        if (duration > 0)
        {
            meta.Add(($"{TimeSpan.FromSeconds(duration):m\\:ss}", Palette.Tertiary));
        }

        int bars = MidiFileData.BeatTimes.Count / BeatGrid.BeatsPerBar;
        if (bars > 0)
        {
            meta.Add(($"{bars} BARS", Palette.Tertiary));
        }

        meta.Add(($"{MidiFileData.SectionTimes.Count + 1} SECTIONS", Palette.Tertiary));
        meta.Add(($"{MidiFileData.Notes.Count} NOTES", Palette.Tertiary));

        Cards.MetaRow(origin, meta, 12);
    }

    private void DrawModeCards(Vector2 origin, float width)
    {
        float gap = U(20);
        float cardWidth = (width - gap * 2) / 3;
        float height = U(210);

        var cards = new (Mode Mode, string Icon, string Title, string Body)[]
        {
            (Mode.Practice, FontAwesome6.Gamepad, "Practice",
                "The piece waits for the right note before it moves on. Scores every bar so the summary knows what to drill."),
            (Mode.Listen, FontAwesome6.Music, "Listen",
                "Plays straight through. Useful for hearing a section at tempo before you try to play it."),
            (Mode.Arrange, FontAwesome6.HandPointer, "Arrange",
                "Fix which hand plays what and set fingerings. Saved with the piece."),
        };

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
                DrawWrapped(new Vector2(inner.X, inner.Y + badge + U(52)), cardWidth - U(52), body, Palette.Secondary);
            }

            if (!selected)
            {
                continue;
            }

            using (AutoFont mono = new(FontController.Mono(11)))
            {
                Cards.Text(new Vector2(inner.X, at.Y + height - U(34)), "SELECTED", Palette.Clean);
            }
        }
    }

    private void DrawRunOptions(Vector2 origin, float width)
    {
        Cards.Label(origin, "start at");

        float y = origin.Y + U(26);
        float x = origin.X;

        var options = new (StartAt Option, string Label, bool Enabled)[]
        {
            (StartAt.Beginning, "The beginning", true),
            (StartAt.WhereYouLeftOff, "Where you left off", _lastRun != null),
            (StartAt.WeakSpots, "Weak spots only", _weakSpots.Count > 0),
        };

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            foreach (var (option, label, enabled) in options)
            {
                float chip = ImGui.CalcTextSize(label).X + U(36);
                bool selected = _startAt == option;

                var at = new Vector2(x, y);
                var size = new Vector2(chip, U(42));
                var drawList = ImGui.GetWindowDrawList();

                drawList.AddRectFilled(at, at + size,
                    Palette.U32(selected ? Palette.Clean with { W = 0.13f } : new Vector4(1, 1, 1, 0.05f)), U(9));

                if (selected)
                {
                    drawList.AddRect(at, at + size, Palette.U32(Palette.Clean with { W = 0.3f }), U(9));
                }

                ImGui.SetCursorScreenPos(at);
                if (ImGui.InvisibleButton($"##start{option}", size) && enabled)
                {
                    _startAt = option;
                }

                Cards.Text(at + new Vector2(U(18), (size.Y - ImGui.GetTextLineHeight()) / 2), label,
                    !enabled ? Palette.Tertiary : selected ? Palette.Clean : Palette.Secondary);

                x += chip + U(8);
            }
        }

        // Tempo and hands sit to the right of the chips, as one row of decisions.
        float tempoLeft = origin.X + width - U(600);
        Cards.Label(new Vector2(tempoLeft, origin.Y), "starting tempo");

        using (AutoFont mono = new(FontController.Mono(15)))
        {
            Cards.TextRight(tempoLeft + U(300), origin.Y - U(2), $"{_tempo:0.00}x", Palette.Text);
        }

        ImGui.SetCursorScreenPos(new Vector2(tempoLeft, origin.Y + U(38)));
        ImGui.SetNextItemWidth(U(300));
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

        float handsLeft = origin.X + width - U(280);
        Cards.Label(new Vector2(handsLeft, origin.Y), "hands");

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            DrawHandToggle(new Vector2(handsLeft, origin.Y + U(26)), U(134), "Left", Palette.RoughText,
                ref ScreenCanvasControls.LeftHandActiveRef());
            DrawHandToggle(new Vector2(handsLeft + U(142), origin.Y + U(26)), U(134), "Right", Palette.Clean,
                ref ScreenCanvasControls.RightHandActiveRef());
        }
    }

    private void DrawHandToggle(Vector2 origin, float width, string label, Vector4 color, ref bool active)
    {
        var size = new Vector2(width, U(42));
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(origin, origin + size,
            Palette.U32(active ? color with { W = 0.13f } : new Vector4(1, 1, 1, 0.05f)), U(9));

        if (active)
        {
            drawList.AddRect(origin, origin + size, Palette.U32(color with { W = 0.3f }), U(9));
        }

        ImGui.SetCursorScreenPos(origin);
        if (ImGui.InvisibleButton($"##hand{label}", size))
        {
            active = !active;
        }

        var textSize = ImGui.CalcTextSize(label);
        Cards.Text(origin + size / 2 - textSize / 2, label, active ? color : Palette.Tertiary);
    }

    /// <summary>
    /// The whole piece at a glance, with the stretch about to be played lit. A piece is a shape
    /// before it is a list of bars, and starting in the middle is easier to aim when you can see it.
    /// </summary>
    private void DrawPieceMap(Vector2 origin, float width)
    {
        Cards.Label(origin, "the whole piece");

        var at = new Vector2(origin.X, origin.Y + U(26));
        var size = new Vector2(width, U(140));

        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(at, at + size, Palette.U32(Palette.Rail), U(12));
        drawList.AddRect(at, at + size, Palette.U32(Palette.Hairline), U(12));

        double duration = PieceDuration;
        if (duration <= 0 || MidiFileData.Notes.Count == 0)
        {
            return;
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

        foreach (double boundary in MidiFileData.SectionTimes)
        {
            float x = at.X + (float)(boundary / duration) * size.X;
            drawList.AddLine(new Vector2(x, at.Y), new Vector2(x, at.Y + size.Y),
                Palette.U32(new Vector4(1, 1, 1, 0.13f)));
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

            using AutoFont small = new(FontController.GetFontOfSize(15));
            Cards.Text(new Vector2(origin.X + buttonWidth + U(20), origin.Y + U(20)),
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

        DrawLegend(new Vector2(left, y), [(Palette.Clean, $"CLEAN {clean}"), (Palette.Rough, $"ROUGH {rough}"),
            (Palette.Unplayed, $"NEVER PLAYED {never}")]);
        y += U(44);

        Cards.Label(new Vector2(left, y), "what tripped you up");
        y += U(28);

        if (_weakSpots.Count == 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(15));
            Cards.Text(new Vector2(left, y), "Nothing — the last pass was clean.", Palette.Secondary);
            return;
        }

        foreach (var spot in _weakSpots)
        {
            var at = new Vector2(left, y);
            var size = new Vector2(inner, U(56));
            Cards.Panel(at, size);

            using (AutoFont mono = new(FontController.Mono(11)))
            {
                Cards.Text(at + new Vector2(U(16), U(20)), $"BARS {spot.FirstBar}-{spot.LastBar}", Palette.RoughText);
            }

            using (AutoFont body = new(FontController.GetFontOfSize(15)))
            {
                Cards.Text(at + new Vector2(U(120), U(18)), $"{spot.WrongNotes} wrong", Palette.Secondary);
            }

            using (AutoFont mono = new(FontController.Mono(15)))
            {
                Cards.TextRight(at.X + inner - U(16), at.Y + U(18), $"{spot.Accuracy * 100:0}%", Palette.RoughText);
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

            Cards.Text(new Vector2(x + dot + U(6), origin.Y), text, Palette.Tertiary);
            x += dot + U(6) + ImGui.CalcTextSize(text).X + U(18);
        }
    }

    private static void DrawWrapped(Vector2 origin, float width, string text, Vector4 color)
    {
        float lineHeight = ImGui.GetTextLineHeight() * 1.35f;
        var line = string.Empty;
        float y = origin.Y;

        foreach (var word in text.Split(' '))
        {
            var candidate = line == string.Empty ? word : $"{line} {word}";
            if (ImGui.CalcTextSize(candidate).X > width && line != string.Empty)
            {
                Cards.Text(new Vector2(origin.X, y), line, color);
                y += lineHeight;
                line = word;
                continue;
            }

            line = candidate;
        }

        if (line != string.Empty)
        {
            Cards.Text(new Vector2(origin.X, y), line, color);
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
