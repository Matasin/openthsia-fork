using IconFonts;
using ImGuiNET;
using Openthesia.Core;
using Openthesia.Core.Midi;
using Openthesia.Core.FileDialogs;
using Openthesia.Core.Platform;
using Openthesia.Settings;
using Openthesia.Ui.Helpers;
using System.Numerics;

namespace Openthesia.Ui.Windows;

/// <summary>
/// Every piece, and how far into each one you actually are. The old browser listed file names and a
/// folder path, which told you nothing you could act on.
/// </summary>
public class MidiBrowserWindow : ImGuiWindow
{
    private enum Shelf { All, Recent, InProgress, NearlyThere, NotStarted }

    /// <summary>
    /// The scanned folders are re-read on this interval instead of once per frame. The scan walks
    /// subfolders now, so it is slower and worth doing less often — arriving on the screen and the
    /// refresh button both force one anyway.
    /// </summary>
    private const float RescanIntervalSeconds = 10f;

    private const float DesignHeight = 1080f;
    private const int RunsCharted = 8;

    private static readonly string _homeFolder = UserFolders.Home;

    private string _searchBuffer = string.Empty;
    private bool _alphabeticOrder = true;
    private float _timeSinceScan = float.MaxValue;
    private Shelf _shelf = Shelf.All;
    private string _selected = string.Empty;

    private List<string> _midiFiles = new();
    private List<string> _recentFiles = new();

    /// <summary>
    /// One ribbon per file, rebuilt with the scan. Folding a piece's whole history down to its
    /// sections is cheap once and wasteful forty times a frame.
    /// </summary>
    private Dictionary<string, IReadOnlyList<float?>> _ribbons = new(StringComparer.OrdinalIgnoreCase);

    private float _unit = 1f;

    public MidiBrowserWindow()
    {
        _id = Enums.Windows.MidiBrowser.ToString();
        _active = false;
    }

    /// <summary>A run just ended is the most likely reason to be here, so the scan is redone on arrival.</summary>
    public override void SetActive(bool active)
    {
        base.SetActive(active);

        if (active)
        {
            _timeSinceScan = float.MaxValue;
        }
    }

    private float U(float value) => value * _unit;

    private void RescanIfStale()
    {
        _timeSinceScan += _io.DeltaTime;
        if (_timeSinceScan < RescanIntervalSeconds)
            return;

        _timeSinceScan = 0;

        _midiFiles = SortFiles(MidiPathsManager.MidiPaths
            .SelectMany(midiPath => SafeDirectory.GetFilesRecursive(midiPath, "*.mid"))
            .Distinct(StringComparer.OrdinalIgnoreCase));

        _recentFiles = RecentFilesManager.RecentFiles.Where(File.Exists).ToList();

        _ribbons = _midiFiles.Concat(_recentFiles)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => (path, runs: ScoreBook.RunsFor(path)))
            .Where(entry => entry.runs.Count > 0)
            .ToDictionary(entry => entry.path, entry => SectionGrades.Ribbon(entry.runs),
                StringComparer.OrdinalIgnoreCase);
    }

    protected override void OnImGui()
    {
        RescanIfStale();
        MidiDurations.BeginFrame();

        ImGui.GetWindowDrawList().AddRectFilled(Vector2.Zero, _io.DisplaySize, Palette.U32(Palette.Canvas));
        _unit = Math.Min(FontController.DSF, _io.DisplaySize.Y / DesignHeight);

        AppRail.Draw(Enums.Windows.MidiBrowser);

        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false) && !ImGui.IsAnyItemActive())
        {
            WindowsManager.SetWindow(Enums.Windows.Home);
            return;
        }

        float filters = U(250);
        float detail = U(400);
        float listLeft = AppRail.Scaled + filters;
        float listWidth = _io.DisplaySize.X - listLeft - detail;

        var shown = Shown();
        _selected = LibraryPick.Default(_selected, shown, LastPlayed);

        // Enter opens the selected piece's setup, the same as the Practise button's neighbour.
        if (ImGui.IsKeyPressed(ImGuiKey.Enter, false) && !ImGui.IsAnyItemActive() && _selected != string.Empty)
        {
            ModeSelectionWindow.Open(_selected);
            return;
        }

        DrawFilters(new Vector2(AppRail.Scaled, 0), filters);
        DrawList(new Vector2(listLeft, 0), listWidth, shown);
        DrawDetail(new Vector2(_io.DisplaySize.X - detail, 0), detail);
    }

    private static DateTime? LastPlayed(string path)
    {
        var runs = ScoreBook.RunsFor(path);
        return runs.Count == 0 ? null : runs[^1].StartedUtc;
    }

    private IReadOnlyList<string> Shown()
    {
        IEnumerable<string> files = _shelf == Shelf.Recent ? _recentFiles : _midiFiles;

        files = _shelf switch
        {
            Shelf.InProgress => files.Where(path => ScoreBook.Best(path) is { } score
                                                    && !PracticeGrade.IsClean(score.BestAccuracy)),
            Shelf.NearlyThere => files.Where(path => ScoreBook.Best(path) is { } score
                                                     && PracticeGrade.IsClean(score.BestAccuracy)),
            Shelf.NotStarted => files.Where(path => ScoreBook.Best(path) == null),
            _ => files,
        };

        if (_searchBuffer != string.Empty)
        {
            files = files.Where(path =>
                Path.GetFileName(path).Contains(_searchBuffer, StringComparison.OrdinalIgnoreCase));
        }

        return files.ToList();
    }

    private void DrawFilters(Vector2 origin, float width)
    {
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddLine(new Vector2(origin.X + width, 0), new Vector2(origin.X + width, _io.DisplaySize.Y),
            Palette.U32(Palette.Hairline));

        var padding = new Vector2(U(22), U(34));
        Cards.Label(origin + padding, "library");

        float y = origin.Y + padding.Y + U(26);
        float rowWidth = width - padding.X * 2;

        int started = _midiFiles.Count(path => ScoreBook.Best(path) != null);
        int clean = _midiFiles.Count(path => ScoreBook.Best(path) is { } score && PracticeGrade.IsClean(score.BestAccuracy));

        var shelves = new (Shelf Shelf, string Icon, Vector4? Swatch, string Label, int Count)[]
        {
            (Shelf.All, FontAwesome6.LayerGroup, null, "All pieces", _midiFiles.Count),
            (Shelf.Recent, FontAwesome6.ClockRotateLeft, null, "Recently opened", _recentFiles.Count),
            (Shelf.InProgress, string.Empty, Palette.Warning, "In progress", started - clean),
            (Shelf.NearlyThere, string.Empty, Palette.Clean, "Nearly there", clean),
            (Shelf.NotStarted, string.Empty, Palette.Unplayed, "Not started", _midiFiles.Count - started),
        };

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            foreach (var (shelf, icon, swatch, label, count) in shelves)
            {
                DrawShelfRow(new Vector2(origin.X + padding.X, y), rowWidth, shelf, icon, swatch, label, count);
                y += U(48);
            }
        }

        y += U(26);
        Cards.Label(new Vector2(origin.X + padding.X, y), "folders");
        y += U(28);

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        using (AutoFont _ = new(FontController.Font16_Icon12))
        {
            // The folder's own name is what tells two folders apart; the full path is on hover.
            // Name first, where it lives under it: two folders called "midi" stay apart without a hover.
            foreach (var folder in MidiPathsManager.MidiPaths)
            {
                var at = new Vector2(origin.X + padding.X + U(14), y);
                Cards.Text(at, $"{FontAwesome6.Folder}   {Trim(ScreenText.FolderName(folder), rowWidth - U(40))}",
                    Palette.Secondary);

                float nameIndent = ImGui.CalcTextSize($"{FontAwesome6.Folder}   ").X;
                using (AutoFont small = new(FontController.GetFontOfSize(15)))
                {
                    Cards.Text(new Vector2(at.X + nameIndent, at.Y + U(22)),
                        Trim(ScreenText.FolderParent(folder, _homeFolder), rowWidth - U(40) - nameIndent), Palette.Tertiary);
                }

                if (ImGui.IsMouseHoveringRect(at - new Vector2(U(4)), at + new Vector2(rowWidth, U(42))))
                {
                    ImGui.SetTooltip(CompactPath(folder));
                }

                y += U(52);
            }
        }

        // Add a folder, dashed, at the foot of the column where the design puts it.
        var addAt = new Vector2(origin.X + padding.X, _io.DisplaySize.Y - U(34) - U(42));
        var addSize = new Vector2(rowWidth, U(42));
        drawList.AddRect(addAt, addAt + addSize, Palette.U32(new Vector4(1, 1, 1, 0.14f)), U(9));

        ImGui.SetCursorScreenPos(addAt);
        if (ImGui.InvisibleButton("##add folder", addSize))
        {
            var picker = new FolderPicker { InputPath = MidiPathsManager.MidiPaths.FirstOrDefault() };
            if (picker.ShowDialog(Program._window.Handle) == true && picker.ResultPath != null
                && !MidiPathsManager.MidiPaths.Contains(picker.ResultPath))
            {
                MidiPathsManager.MidiPaths.Add(picker.ResultPath);
                _timeSinceScan = float.MaxValue;
            }
        }

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            Cards.Text(addAt + new Vector2(U(16), (addSize.Y - ImGui.GetTextLineHeight()) / 2),
                "+   Add a folder", Palette.Tertiary);
        }
    }

    private void DrawShelfRow(
        Vector2 origin, float width, Shelf shelf, string icon, Vector4? swatch, string label, int count)
    {
        bool selected = _shelf == shelf;
        var size = new Vector2(width, U(42));

        if (selected)
        {
            ImGui.GetWindowDrawList().AddRectFilled(origin, origin + size, Palette.U32(Palette.Hairline), U(9));
        }

        ImGui.SetCursorScreenPos(origin);
        if (ImGui.InvisibleButton($"##shelf{shelf}", size))
        {
            _shelf = shelf;
        }

        float textY = origin.Y + (size.Y - ImGui.GetTextLineHeight()) / 2;
        float x = origin.X + U(14);

        if (swatch is { } color)
        {
            float dot = U(9);
            ImGui.GetWindowDrawList().AddRectFilled(
                new Vector2(x, origin.Y + size.Y / 2 - dot / 2), new Vector2(x + dot, origin.Y + size.Y / 2 + dot / 2),
                Palette.U32(color), U(3));
        }
        else
        {
            using AutoFont icons = new(FontController.Font16_Icon12);
            Cards.Text(new Vector2(x, textY + U(2)), icon, Palette.Secondary);
        }

        Cards.Text(new Vector2(x + U(21), textY), label, selected ? Palette.Text : Palette.Secondary);
        Cards.Mono(new Vector2(origin.X + width - U(14) - U(24), textY), $"{count}", Palette.Label, 15);
    }

    private void DrawList(Vector2 origin, float width, IReadOnlyList<string> files)
    {
        var drawList = ImGui.GetWindowDrawList();
        float header = U(96);

        drawList.AddLine(new Vector2(origin.X, header), new Vector2(origin.X + width, header),
            Palette.U32(Palette.Hairline));

        DrawSearchRow(origin, width, header, files.Count);

        float columns = header + U(40);
        DrawColumnHeadings(origin, width, header);

        float rowHeight = U(76);
        float y = columns + U(4);

        if (files.Count == 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(17));
            Cards.Text(new Vector2(origin.X + U(30), y + U(20)),
                _midiFiles.Count == 0
                    ? "No midi files in the scanned folders. Add one on the left."
                    : "Nothing here matches.", Palette.Secondary);
            return;
        }

        foreach (var file in files)
        {
            if (y + rowHeight > _io.DisplaySize.Y)
            {
                break;
            }

            DrawRow(new Vector2(origin.X + U(18), y), width - U(36), rowHeight, file);
            y += rowHeight + U(4);
        }
    }

    private void DrawSearchRow(Vector2 origin, float width, float height, int shown)
    {
        var padding = U(30);
        float field = U(46);
        float top = (height - field) / 2;

        float refreshWidth = U(118);
        float sortWidth = U(140);
        float openWidth = U(150);
        float searchWidth = width - padding * 2 - refreshWidth - sortWidth - openWidth - U(42);

        var searchAt = new Vector2(origin.X + padding, top);
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(searchAt, searchAt + new Vector2(searchWidth, field), Palette.U32(Palette.Panel), U(11));
        drawList.AddRect(searchAt, searchAt + new Vector2(searchWidth, field), Palette.U32(Palette.Hairline), U(11));

        using (AutoFont icons = new(FontController.Font16_Icon12))
        {
            Cards.Text(searchAt + new Vector2(U(16), (field - ImGui.GetTextLineHeight()) / 2),
                FontAwesome6.MagnifyingGlass, Palette.Tertiary);
        }

        using (AutoFont body = new(FontController.GetFontOfSize(17)))
        {
            ImGui.SetCursorScreenPos(searchAt + new Vector2(U(44), (field - ImGui.GetFrameHeight()) / 2));
            ImGui.SetNextItemWidth(searchWidth - U(58));
            ImGui.PushStyleColor(ImGuiCol.FrameBg, Vector4.Zero);
            ImGui.InputTextWithHint("##search", $"Search {shown} pieces", ref _searchBuffer, 1000);
            ImGui.PopStyleColor();
        }

        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            var sortAt = new Vector2(searchAt.X + searchWidth + U(14), top);
            string sort = $"{(_alphabeticOrder ? FontAwesome6.ArrowDownAZ : FontAwesome6.ArrowUpAZ)}  Sort: Name";

            if (Cards.Button(sort, sortAt, new Vector2(sortWidth, field), primary: false))
            {
                _alphabeticOrder = !_alphabeticOrder;
                _midiFiles = SortFiles(_midiFiles);
            }

            var refreshAt = new Vector2(sortAt.X + sortWidth + U(14), top);
            if (Cards.Button($"{FontAwesome6.ArrowsRotate}  Rescan", refreshAt, new Vector2(refreshWidth, field), primary: false))
            {
                _timeSinceScan = float.MaxValue;
            }
            ImGui.SetItemTooltip("Rescan the folders");

            // A piece that lives outside the scanned folders still has to be openable.
            var openAt = new Vector2(refreshAt.X + refreshWidth + U(14), top);
            if (Cards.Button($"{FontAwesome6.FileImport}  Open a file", openAt, new Vector2(openWidth, field),
                primary: false) && MidiFileHandler.OpenMidiDialog())
            {
                MidiPlayer.Prime();
                WindowsManager.SetWindow(Enums.Windows.ModeSelection);
            }
        }
    }

    private void DrawColumnHeadings(Vector2 origin, float width, float header)
    {
        using AutoFont label = new(FontController.Label);

        float y = header + U(14);
        float right = origin.X + width - U(30);

        Cards.Text(new Vector2(origin.X + U(30), y), "PIECE", Palette.Label);
        Cards.Text(new Vector2(origin.X + U(30) + U(400), y), "LENGTH", Palette.Label);
        Cards.Text(new Vector2(origin.X + U(30) + U(500), y), "PROGRESS", Palette.Label);
        Cards.TextRight(right - U(150), y, "BEST", Palette.Label);
        Cards.TextRight(right, y, "LAST PLAYED", Palette.Label);
    }

    private void DrawRow(Vector2 origin, float width, float height, string filePath)
    {
        bool selected = string.Equals(filePath, _selected, StringComparison.OrdinalIgnoreCase);
        var size = new Vector2(width, height);
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(origin, origin + size,
            Palette.U32(selected ? Palette.Selected : new Vector4(1, 1, 1, 0.02f)), U(11));

        if (selected)
        {
            // The row the detail pane describes, marked by more than a shade.
            drawList.AddRectFilled(origin, new Vector2(origin.X + U(3), origin.Y + size.Y), Palette.U32(Palette.Clean),
                U(2));
        }

        ImGui.SetCursorScreenPos(origin);
        if (ImGui.InvisibleButton($"##row{filePath}", size))
        {
            _selected = filePath;
        }

        if (ImGui.IsItemHovered())
        {
            drawList.AddRect(origin, origin + size, Palette.U32(Palette.Hairline), U(11));

            if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
            {
                ModeSelectionWindow.OpenForPractice(filePath);
                return;
            }
        }

        var score = ScoreBook.Best(filePath);
        float left = origin.X + U(12);
        float right = origin.X + width - U(12);
        float middle = origin.Y + height / 2;

        using (AutoFont name = new(FontController.GetFontOfSize(17)))
        {
            Cards.Text(new Vector2(left, middle - U(20)),
                Trim(Path.GetFileNameWithoutExtension(filePath), U(380)), selected ? new Vector4(1, 1, 1, 1) : Palette.Text);
        }

        var (state, stateColor) = PieceState.Of(score?.BestAccuracy);
        using (AutoFont label = new(FontController.Label))
        {
            Cards.Text(new Vector2(left, middle + U(6)), state.ToUpperInvariant(), stateColor);
        }

        if (MidiDurations.For(filePath) is { } length)
        {
            using AutoFont rowText = new(FontController.GetFontOfSize(15));
            Cards.Text(new Vector2(left + U(400), middle - ImGui.GetTextLineHeight() / 2), $"{length:m\\:ss}",
                Palette.Secondary);
        }

        // An unplayed piece has no progress to draw; a dash says so without five identical empty tracks.
        var ribbon = _ribbons.GetValueOrDefault(filePath, []);
        float ribbonLeft = left + U(500);
        float ribbonRight = right - U(190);
        if (ribbon.Count > 0)
        {
            Cards.Ribbon(new Vector2(ribbonLeft, middle - U(4)), new Vector2(MathF.Max(U(60), ribbonRight - ribbonLeft), U(8)),
                ribbon, U(3));
        }
        else
        {
            // Said once, in the progress column, instead of a dash under every figure.
            using AutoFont rowText = new(FontController.GetFontOfSize(15));
            Cards.Text(new Vector2(ribbonLeft, middle - ImGui.GetTextLineHeight() / 2), "Not played yet", Palette.Tertiary);
        }

        if (score != null)
        {
            using AutoFont mono = new(FontController.Mono(15));
            Cards.TextRight(right - U(150), middle - U(10), $"{score.BestAccuracy * 100:0}%", Palette.Text);
        }

        var runs = ScoreBook.RunsFor(filePath);
        if (runs.Count > 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(15));
            Cards.TextRight(right, middle - U(10), Ago(runs[^1].StartedUtc.ToLocalTime()), Palette.Secondary);
        }
    }

    private void DrawDetail(Vector2 origin, float width)
    {
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(origin, new Vector2(origin.X + width, _io.DisplaySize.Y), Palette.U32(Palette.Rail));
        drawList.AddLine(origin, new Vector2(origin.X, _io.DisplaySize.Y), Palette.U32(Palette.Hairline));

        var padding = new Vector2(U(28), U(34));
        float inner = width - padding.X * 2;
        float left = origin.X + padding.X;

        if (_selected == string.Empty || !File.Exists(_selected))
        {
            float centre = _io.DisplaySize.Y / 2;
            using (AutoFont icons = new(FontController.GetFontOfSize(30)))
            {
                var iconSize = ImGui.CalcTextSize(FontAwesome6.Music);
                Cards.Text(new Vector2(origin.X + (width - iconSize.X) / 2, centre - U(56)), FontAwesome6.Music,
                    Palette.Tertiary);
            }

            using AutoFont body = new(FontController.GetFontOfSize(17));
            string message = _midiFiles.Count == 0 ? "Add a folder to see your pieces." : "Pick a piece to see how it has gone.";
            Cards.Text(new Vector2(origin.X + (width - ImGui.CalcTextSize(message).X) / 2, centre), message,
                Palette.Secondary);
            return;
        }

        var score = ScoreBook.Best(_selected);
        var runs = ScoreBook.RunsFor(_selected);
        float y = padding.Y;

        using (AutoFont title = new(FontController.GetFontOfSize(30)))
        {
            Cards.Text(new Vector2(left, y), Trim(Path.GetFileNameWithoutExtension(_selected), inner), Palette.Text);
        }
        y += U(44);

        // An unplayed piece: one line instead of three empty stat boxes and two empty sections.
        if (runs.Count == 0)
        {
            using (AutoFont body = new(FontController.GetFontOfSize(15)))
            {
                Cards.Text(new Vector2(left, y), ScreenText.UnplayedLine(MidiDurations.For(_selected)), Palette.Secondary);
            }

            DrawDetailActions(new Vector2(left, y + U(44)), inner);
            return;
        }

        var meta = new List<(string, Vector4)>();
        if (MidiDurations.For(_selected) is { } length)
        {
            meta.Add(($"{length:m\\:ss}", Palette.Label));
        }
        if (runs[^1].Bars.Count > 0)
        {
            meta.Add(($"{runs[^1].Bars[^1].Index} BARS", Palette.Label));
        }
        if (score != null)
        {
            meta.Add(($"{score.Attempts} TRIES", Palette.Label));
        }

        Cards.MetaRow(new Vector2(left, y), meta, 15);
        y += U(34);

        double hours = runs.Sum(run => run.Seconds) / 3600;
        DrawStatCards(new Vector2(left, y), inner,
        [
            ("BEST", score == null ? "--" : $"{score.BestAccuracy * 100:0}%"),
            ("TRIES", $"{score?.Attempts ?? 0}"),
            ("TIME", hours >= 1 ? $"{hours:0.#}h" : $"{runs.Sum(run => run.Seconds) / 60:0}m"),
        ]);
        y += U(96);

        Cards.Label(new Vector2(left, y), "sections");
        y += U(26);

        var ribbon = _ribbons.GetValueOrDefault(_selected, []);
        for (int section = 0; section < ribbon.Count && section < 8; section++)
        {
            DrawSectionBar(new Vector2(left, y), inner, section + 1, ribbon[section]);
            y += U(26);
        }

        y += U(14);
        Cards.Label(new Vector2(left, y), $"last {Math.Min(RunsCharted, runs.Count)} runs");
        y += U(26);
        DrawRunChart(new Vector2(left, y), new Vector2(inner, U(76)), runs);
        y += U(76) + U(24);

        // The actions sit under what justifies them, not at the foot of an empty column.
        DrawDetailActions(new Vector2(left, y), inner);
    }

    private void DrawStatCards(Vector2 origin, float width, IReadOnlyList<(string Label, string Value)> stats)
    {
        float gap = U(12);
        float cardWidth = (width - gap * (stats.Count - 1)) / stats.Count;

        for (int index = 0; index < stats.Count; index++)
        {
            var at = new Vector2(origin.X + index * (cardWidth + gap), origin.Y);
            Cards.Panel(at, new Vector2(cardWidth, U(80)));
            Cards.Label(at + new Vector2(U(16), U(14)), stats[index].Label);

            using AutoFont figure = new(FontController.GetFontOfSize(25));
            Cards.Text(at + new Vector2(U(16), U(36)), stats[index].Value, Palette.Text);
        }
    }

    private void DrawSectionBar(Vector2 origin, float width, int section, float? accuracy)
    {
        using (AutoFont body = new(FontController.GetFontOfSize(15)))
        {
            Cards.Text(origin, $"Section {section}", Palette.Secondary);
        }

        float labelWidth = U(88);
        float valueWidth = U(50);
        float barWidth = width - labelWidth - valueWidth;
        var color = Cards.GradeColor(accuracy);

        Cards.Meter(new Vector2(origin.X + labelWidth, origin.Y + U(6)), new Vector2(barWidth, U(6)),
            accuracy ?? 0, color);

        using (AutoFont mono = new(FontController.Mono(15)))
        {
            Cards.TextRight(origin.X + width, origin.Y + U(1),
                accuracy is { } graded ? $"{graded * 100:0}%" : "--",
                accuracy is null ? Palette.Tertiary : color);
        }
    }

    /// <summary>The last few attempts, oldest left, so a piece getting better looks like it.</summary>
    private void DrawRunChart(Vector2 origin, Vector2 size, IReadOnlyList<RunRecord> runs)
    {
        var recent = runs.TakeLast(RunsCharted).ToList();
        if (recent.Count == 0)
        {
            using AutoFont body = new(FontController.GetFontOfSize(15));
            Cards.Text(origin, "No runs yet.", Palette.Tertiary);
            return;
        }

        var drawList = ImGui.GetWindowDrawList();
        float gap = U(7);
        float slot = (size.X - gap * (recent.Count - 1)) / recent.Count;
        float floor = origin.Y + size.Y;

        for (int index = 0; index < recent.Count; index++)
        {
            float height = MathF.Max(size.Y * recent[index].Accuracy, U(4));
            float x = origin.X + index * (slot + gap);
            drawList.AddRectFilled(new Vector2(x, floor - height), new Vector2(x + slot, floor),
                Palette.U32(PracticeGrade.IsClean(recent[index].Accuracy) ? Palette.Clean : Palette.Warning), U(4));
        }
    }

    private void DrawDetailActions(Vector2 origin, float width)
    {
        using AutoFont body = new(FontController.GetFontOfSize(17));

        if (Cards.Button($"{FontAwesome6.Play}  Practise", origin, new Vector2(width, U(54)), primary: true))
        {
            ModeSelectionWindow.OpenForPractice(_selected);
            return;
        }

        float gap = U(10);
        float half = (width - gap) / 2;

        using AutoFont small = new(FontController.GetFontOfSize(15));

        if (Cards.Button("Just listen", new Vector2(origin.X, origin.Y + U(64)), new Vector2(half, U(46)),
            primary: false))
        {
            ModeSelectionWindow.OpenIn(_selected, learningMode: false, editMode: false);
            return;
        }

        if (Cards.Button("Arrange", new Vector2(origin.X + half + gap, origin.Y + U(64)), new Vector2(half, U(46)),
            primary: false))
        {
            ModeSelectionWindow.OpenIn(_selected, learningMode: false, editMode: true);
        }
    }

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

    private static string CompactPath(string path)
    {
        if (string.IsNullOrEmpty(path))
            return string.Empty;

        return path.StartsWith(_homeFolder, StringComparison.Ordinal) ? "~" + path[_homeFolder.Length..] : path;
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

    private List<string> SortFiles(IEnumerable<string> midiFiles)
    {
        return _alphabeticOrder
            ? midiFiles.OrderBy(path => Path.GetFileName(path)).ToList()
            : midiFiles.OrderByDescending(path => Path.GetFileName(path)).ToList();
    }
}
