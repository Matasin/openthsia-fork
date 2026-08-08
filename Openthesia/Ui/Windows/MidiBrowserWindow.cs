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

public class MidiBrowserWindow : ImGuiWindow
{
    /// <summary>The scanned folders are re-read on this interval instead of once per frame.</summary>
    private const float RescanIntervalSeconds = 2f;

    private static readonly string _homeFolder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private string _searchBuffer = string.Empty;
    private bool _alphabeticOrder = true;
    private float _timeSinceScan = float.MaxValue;
    private List<string> _midiFiles = new();
    private List<string> _recentFiles = new();

    public MidiBrowserWindow()
    {
        _id = Enums.Windows.MidiBrowser.ToString();
        _active = false;
    }

    private void RescanIfStale()
    {
        _timeSinceScan += _io.DeltaTime;
        if (_timeSinceScan < RescanIntervalSeconds)
            return;

        _timeSinceScan = 0;

        _midiFiles = SortFiles(MidiPathsManager.MidiPaths
            .SelectMany(midiPath => SafeDirectory.GetFiles(midiPath, "*.mid")));

        _recentFiles = RecentFilesManager.RecentFiles.Where(File.Exists).ToList();
    }

    private void RenderSearchBar()
    {
        string orderIcon = _alphabeticOrder ? FontAwesome6.ArrowDownAZ : FontAwesome6.ArrowUpAZ;
        if (ImGui.Button(orderIcon, ImGuiUtils.FixedSize(new Vector2(45, 32))))
        {
            _alphabeticOrder = !_alphabeticOrder;
            _midiFiles = SortFiles(_midiFiles);
        }
        ImGui.SetItemTooltip("Sort order");

        ImGui.SameLine();
        if (ImGui.Button(FontAwesome6.ArrowsRotate, ImGuiUtils.FixedSize(new Vector2(45, 32))))
        {
            _timeSinceScan = float.MaxValue;
        }
        ImGui.SetItemTooltip("Rescan the folders listed under Settings, Midi paths");

        ImGui.SameLine();
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        ImGui.InputTextWithHint("##search", $"{FontAwesome6.MagnifyingGlass}  Search midi file...", ref _searchBuffer, 1000);
    }

    /// <summary>Returns true when the row was clicked.</summary>
    private static bool RenderFileRow(string filePath, string idSuffix)
    {
        float rowWidth = ImGui.GetContentRegionAvail().X;
        string name = Path.GetFileNameWithoutExtension(filePath);
        string folder = CompactPath(Path.GetDirectoryName(filePath));

        bool clicked = ImGui.Selectable($"{FontAwesome6.Music}   {name}##{idSuffix}");

        var best = ScoreBook.Best(Path.GetFileName(filePath));
        if (best != null)
        {
            ImGui.SameLine();
            ImGui.TextDisabled($"{best.BestAccuracy * 100:0}%");
        }

        float folderWidth = ImGui.CalcTextSize(folder).X;
        if (folderWidth > 0 && folderWidth < rowWidth / 2)
        {
            ImGui.SameLine(rowWidth - folderWidth);
            ImGui.TextDisabled(folder);
        }

        return clicked;
    }

    private static string CompactPath(string path)
    {
        if (string.IsNullOrEmpty(path))
            return string.Empty;

        return path.StartsWith(_homeFolder, StringComparison.Ordinal) ? "~" + path[_homeFolder.Length..] : path;
    }

    private static void OpenFile(string filePath)
    {
        MidiFileHandler.LoadMidiFile(filePath);
        /* we start and stop the playback so we can change the time before playing the song,
           else falling notes and keypresses are mismatched */
        MidiPlayer.Playback.Start();
        MidiPlayer.Playback.Stop();
        WindowsManager.SetWindow(Enums.Windows.ModeSelection);
    }

    private void RenderBrowser()
    {
        Drawings.RenderMatrixBackground();
        RescanIfStale();

        // browser theme
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemeManager.MainBgCol * 0.8f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, ImGuiUtils.FixedSize(new Vector2(20)));

        using (AutoFont font22 = new(FontController.GetFontOfSize(22)))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 2f);
            ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 10f);
            ImGui.SetNextWindowPos(new Vector2((_io.DisplaySize.X - _io.DisplaySize.X / 1.2f) / 2, ImGuiUtils.FixedSize(new Vector2(120)).Y));
            Vector2 containerSize = _io.DisplaySize / 1.2f;
            if (ImGui.BeginChild("Midi browser container", containerSize, ImGuiChildFlags.AlwaysUseWindowPadding | ImGuiChildFlags.Border))
            {
                ImGui.PopStyleVar(2);

                ImGui.Text($"{FontAwesome6.Folder}  MIDI File Browser");
                ImGui.Spacing();
                RenderSearchBar();
                ImGui.Dummy(new Vector2(0, 5));

                ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, ImGuiUtils.FixedSize(new Vector2(8, 7)));
                if (ImGui.BeginChild("Midi file list", ImGui.GetContentRegionAvail()))
                {
                    RenderRecentSection();
                    RenderAllFilesSection();
                    ImGui.EndChild();
                }
                ImGui.PopStyleVar();

                ImGui.EndChild();
            }

            ImGui.PopStyleColor(); // child bg
            ImGui.PopStyleVar(); // window padding
        }
    }

    private void RenderRecentSection()
    {
        bool isSearching = _searchBuffer != string.Empty;
        if (isSearching || _recentFiles.Count == 0)
            return;

        ImGui.SeparatorText($"{FontAwesome6.ClockRotateLeft}  Recent");

        foreach (var file in _recentFiles)
        {
            if (RenderFileRow(file, "recent" + file))
            {
                OpenFile(file);
                return;
            }
        }

        ImGui.Dummy(new Vector2(0, 12));
    }

    private void RenderAllFilesSection()
    {
        var files = _midiFiles
            .Where(file => _searchBuffer == string.Empty
                           || Path.GetFileName(file).Contains(_searchBuffer, StringComparison.OrdinalIgnoreCase))
            .ToList();

        ImGui.SeparatorText($"{FontAwesome6.Folder}  Scanned folders ({files.Count})");

        if (files.Count == 0)
        {
            ImGui.Spacing();

            if (_midiFiles.Count > 0)
            {
                ImGui.TextDisabled("No midi file matches the search.");
                return;
            }

            ImGui.TextDisabled($"No midi files in {string.Join(", ", MidiPathsManager.MidiPaths.Select(CompactPath))}.");
            ImGui.Spacing();

            // the fix is a folder, so offer the folder picker rather than a route to Settings
            if (ImGui.Button($"{FontAwesome6.FolderPlus}  Add a folder", ImGuiUtils.FixedSize(new Vector2(160, 34))))
            {
                var picker = new FolderPicker { InputPath = MidiPathsManager.MidiPaths.FirstOrDefault() };
                if (picker.ShowDialog(Program._window.Handle) == true
                    && !MidiPathsManager.MidiPaths.Contains(picker.ResultPath))
                {
                    MidiPathsManager.MidiPaths.Add(picker.ResultPath);
                    _timeSinceScan = float.MaxValue;
                }
            }

            ImGui.SameLine();
            if (ImGui.Button($"{FontAwesome6.FileImport}  Open a file", ImGuiUtils.FixedSize(new Vector2(160, 34)))
                && MidiFileHandler.OpenMidiDialog())
            {
                MidiPlayer.Playback.Start();
                MidiPlayer.Playback.Stop();
                WindowsManager.SetWindow(Enums.Windows.ModeSelection);
            }

            return;
        }

        foreach (var file in files)
        {
            if (RenderFileRow(file, "all" + file))
            {
                OpenFile(file);
                return;
            }
        }
    }

    private List<string> SortFiles(IEnumerable<string> midiFiles)
    {
        return _alphabeticOrder
            ? midiFiles.OrderBy(path => Path.GetFileName(path)).ToList()
            : midiFiles.OrderByDescending(path => Path.GetFileName(path)).ToList();
    }

    protected override void OnImGui()
    {
        using (AutoFont font16_icon16 = new(FontController.Font16_Icon16))
        {
            // back button
            ImGui.SetCursorScreenPos(ImGuiUtils.FixedSize(new Vector2(22, 50)));
            if (ImGui.Button(FontAwesome6.ArrowLeftLong, ImGuiUtils.FixedSize(new Vector2(100, 50)))
                || (ImGui.IsKeyPressed(ImGuiKey.Escape, false) && !ImGui.IsAnyItemActive()))
                WindowsManager.SetWindow(Enums.Windows.Home);

            // open file button
            ImGuiTheme.PushButton(ImGuiTheme.HtmlToVec4("#0EA5E9"), ImGuiTheme.HtmlToVec4("#096E9B"), ImGuiTheme.HtmlToVec4("#0EA5E9"));
            ImGui.SetCursorScreenPos(ImGuiUtils.FixedSize(new Vector2(132f, 50)));
            if (ImGui.Button($"Open file {FontAwesome6.FileImport}", ImGuiUtils.FixedSize(new Vector2(100, 50))))
            {
                if (MidiFileHandler.OpenMidiDialog())
                {
                    /* we start and stop the playback so we can change the time before playing the song,
                      else falling notes and keypresses are mismatched */
                    MidiPlayer.Playback.Start();
                    MidiPlayer.Playback.Stop();
                    WindowsManager.SetWindow(Enums.Windows.ModeSelection);
                }
            }
            ImGuiTheme.PopButton();

            RenderBrowser();
        }
    }
}
