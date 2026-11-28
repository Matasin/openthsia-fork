using Openthesia.Core;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

/// <summary>Saved hands and fingers belong to one file on disk, not to every file with the same name.</summary>
[Collection(MidiFileDataCollection.Name)]
public sealed class MidiEditingHandsFileTests : IDisposable
{
    private readonly string _originalHandsDataPath = ProgramData.HandsDataPath;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "openthesia-hands-" + Guid.NewGuid().ToString("N"));

    public MidiEditingHandsFileTests()
    {
        Directory.CreateDirectory(_folder);
        ProgramData.HandsDataPath = _folder;
    }

    public void Dispose()
    {
        ProgramData.HandsDataPath = _originalHandsDataPath;
        MidiFileData.ReleaseMidiFile();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Keeps_the_hands_of_two_files_with_the_same_name_apart()
    {
        Open("/music/classical/song.mid", 3);
        LeftRightData.S_IsRightNote = [false, false, false];
        MidiEditing.SaveData();

        Open("/music/pop/song.mid", 3);
        MidiEditing.ReadData();

        Assert.False(MidiEditing.HasSavedData());
        Assert.Equal([true, true, true], LeftRightData.S_IsRightNote);
    }

    [Theory]
    [InlineData("Song.MID")]
    [InlineData("Song.midi")]
    public void Names_the_hands_file_without_the_midi_extension_whatever_its_case(string fileName)
    {
        Open("/music/" + fileName, 2);

        MidiEditing.SaveData();

        string saved = Path.GetFileName(Assert.Single(Directory.GetFiles(_folder)));
        Assert.StartsWith("Song-", saved);
        Assert.EndsWith(".xml", saved);
        Assert.DoesNotContain(".mid", saved, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Reads_hands_saved_under_the_bare_file_name_once_when_the_notes_still_match()
    {
        Open("/music/song.mid", 3);
        LeftRightData.S_IsRightNote = [false, true, false];
        MidiEditing.SaveData();
        File.Move(Assert.Single(Directory.GetFiles(_folder)), Path.Combine(_folder, "song.xml"));

        Open("/music/song.mid", 3);
        MidiEditing.ReadData();

        Assert.True(MidiEditing.HasSavedData());
        Assert.Equal([false, true, false], LeftRightData.S_IsRightNote);
    }

    [Fact]
    public void Ignores_hands_saved_under_the_bare_file_name_for_a_different_piece()
    {
        Open("/music/song.mid", 3);
        LeftRightData.S_IsRightNote = [false, true, false];
        MidiEditing.SaveData();
        File.Move(Assert.Single(Directory.GetFiles(_folder)), Path.Combine(_folder, "song.xml"));

        Open("/other/song.mid", 4);
        MidiEditing.ReadData();

        Assert.False(MidiEditing.HasSavedData());
        Assert.Equal([true, true, true, true], LeftRightData.S_IsRightNote);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not xml at all <<<")]
    public void Treats_an_unreadable_legacy_hands_file_as_absent(string content)
    {
        Open("/music/song.mid", 3);
        File.WriteAllText(Path.Combine(_folder, "song.xml"), content);

        Assert.False(MidiEditing.HasSavedData());
        MidiEditing.ReadData();
        Assert.Equal([true, true, true], LeftRightData.S_IsRightNote);
    }

    [Fact]
    public void Finishing_hand_edits_commits_and_saves_pending_edits_once()
    {
        Open("/music/song.mid", 3);
        MidiEditing.SetRightHand(1, false);

        Assert.True(MidiEditing.FinishHandEdits());
        string saved = Assert.Single(Directory.GetFiles(_folder));
        File.Delete(saved);

        Assert.False(MidiEditing.FinishHandEdits());
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public void Leaving_arrange_saves_a_hand_edit_that_was_not_committed_yet()
    {
        // A drag released over the progress bar skips the canvas's commit; leaving Arrange must not lose it.
        Open("/music/song.mid", 3);
        ScreenCanvasControls.SetEditMode(true);
        MidiEditing.SetRightHand(1, false);

        ScreenCanvasControls.SetEditMode(false);

        Open("/music/song.mid", 3);
        MidiEditing.ReadData();
        Assert.Equal([true, false, true], LeftRightData.S_IsRightNote);
    }

    private static void Open(string path, int noteCount)
    {
        MidiFileData.ReleaseMidiFile();
        var notes = Enumerable.Range(0, noteCount)
            .Select(index => MidiBuilder.Note(60 + index, index * MidiBuilder.TicksPerQuarterNote))
            .ToList();
        MidiFileData.MidiFile = MidiBuilder.FileOf(notes);
        MidiFileData.Notes = notes;
        MidiFileData.FilePath = path;
        MidiFileData.FileName = Path.GetFileName(path);
        LeftRightData.S_IsRightNote = Enumerable.Repeat(true, noteCount).ToList();
        LeftRightData.S_Fingers = Enumerable.Repeat(0, noteCount).ToList();
        LeftRightData.S_AutoFingers = Enumerable.Repeat(0, noteCount).ToList();
    }
}
