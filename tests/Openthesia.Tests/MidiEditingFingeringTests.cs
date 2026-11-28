using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

[Collection(MidiFileDataCollection.Name)]
public class MidiEditingFingeringTests
{
    private const int PianoChannel = 0;
    private const int BackingChannel = 1;

    [Fact]
    public void Uses_generated_fingers_when_no_manual_override_exists()
    {
        SetPiece(60, 62, 64);

        MidiEditing.GenerateAutoFingerings();

        Assert.Equal([1, 2, 3], Enumerable.Range(0, MidiFileData.Notes.Count).Select(MidiEditing.GetFinger));
    }

    [Fact]
    public void Regenerating_keeps_a_manual_finger_override()
    {
        SetPiece(60, 62, 64);
        MidiEditing.SetFinger(1, 5);

        MidiEditing.GenerateAutoFingerings();

        Assert.Equal(5, MidiEditing.GetFinger(1));

        MidiEditing.SetFinger(1, 0);

        Assert.Equal(2, MidiEditing.GetFinger(1));
    }

    [Fact]
    public void Setting_a_manual_finger_refits_the_suggestions_around_it()
    {
        SetPiece(60, 62, 64);
        MidiEditing.GenerateAutoFingerings();

        MidiEditing.SetFinger(1, 3);

        Assert.Equal([2, 3, 4], Enumerable.Range(0, MidiFileData.Notes.Count).Select(MidiEditing.GetFinger));
    }

    [Fact]
    public void Clearing_a_manual_finger_refits_the_suggestions_without_it()
    {
        SetPiece(60, 62, 64);
        MidiEditing.SetFinger(1, 3);

        MidiEditing.SetFinger(1, 0);

        Assert.Equal([1, 2, 3], Enumerable.Range(0, MidiFileData.Notes.Count).Select(MidiEditing.GetFinger));
    }

    [Fact]
    public void Generates_fingers_when_a_piece_has_no_saved_suggestions()
    {
        SetPiece(60, 62, 64);

        MidiEditing.EnsureAutoFingerings();

        Assert.Equal([1, 2, 3], Enumerable.Range(0, MidiFileData.Notes.Count).Select(MidiEditing.GetFinger));
    }

    [Fact]
    public void Replaces_suggestions_saved_by_an_older_fingering_version()
    {
        SetPiece(60, 62, 64);
        LeftRightData.S_AutoFingers = [3, 3, 5];
        LeftRightData.S_AutoFingersVersion = 0;

        MidiEditing.EnsureAutoFingerings();

        Assert.Equal([1, 2, 3], LeftRightData.S_AutoFingers);
        Assert.Equal(FingeringAssignments.Version, LeftRightData.S_AutoFingersVersion);
    }

    [Fact]
    public void Keeps_suggestions_saved_by_the_current_fingering_version()
    {
        SetPiece(60, 62, 64);
        LeftRightData.S_AutoFingers = [3, 4, 5];
        LeftRightData.S_AutoFingersVersion = FingeringAssignments.Version;

        MidiEditing.EnsureAutoFingerings();

        Assert.Equal([3, 4, 5], LeftRightData.S_AutoFingers);
    }

    [Fact]
    public void Backing_notes_get_no_finger_and_do_not_change_the_piano_fingers()
    {
        // Children (Long) bar 2: bass and pads joined the right hand's chain and turned F5 F5 into 5 1.
        var piano = new[] { 65, 65, 68, 67, 67 }
            .Select((pitch, index) => MidiBuilder.Note(pitch, index * MidiBuilder.TicksPerQuarterNote, channel: PianoChannel));
        var backing = new[] { 34, 53, 46, 51, 43 }
            .Select((pitch, index) => MidiBuilder.Note(pitch, index * MidiBuilder.TicksPerQuarterNote, channel: BackingChannel));
        SetNotes(piano.Concat(backing).OrderBy(note => note.Time).ThenBy(note => note.NoteNumber).ToList());

        MidiEditing.GenerateAutoFingerings();

        var pianoIndices = Enumerable.Range(0, MidiFileData.Notes.Count)
            .Where(index => MidiFileData.Notes[index].Channel == PianoChannel).ToList();
        var pianoAlone = FingeringAssignments.Assign(pianoIndices.Select(index => MidiFileData.Notes[index]).ToList(),
            Enumerable.Repeat(true, pianoIndices.Count).ToList(), ticksPerQuarterNote: MidiBuilder.TicksPerQuarterNote);
        Assert.Equal(pianoAlone, pianoIndices.Select(index => LeftRightData.S_AutoFingers[index]));
        Assert.All(Enumerable.Range(0, MidiFileData.Notes.Count).Except(pianoIndices),
            index => Assert.Equal(0, LeftRightData.S_AutoFingers[index]));
    }

    [Fact]
    public void Splitting_the_hands_again_redoes_the_suggestions()
    {
        // A part switched on or off re-splits the hands; the old suggestions belong to the old split.
        SetPiece(60, 62, 64);
        MidiFileData.TempoMap = MidiFileData.MidiFile.GetTempoMap();
        MidiFileData.NoteTracks = Enumerable.Repeat(0, 3).ToList();
        LeftRightData.S_AutoFingers = [3, 3, 3];
        LeftRightData.S_AutoFingersVersion = FingeringAssignments.Version;

        HandAssignments.ApplyAutoSplit();

        var expected = FingeringAssignments.Assign(MidiFileData.Notes, LeftRightData.S_IsRightNote,
            MidiFileData.IsAssistedNote, MidiBuilder.TicksPerQuarterNote);
        Assert.Equal(expected, LeftRightData.S_AutoFingers);
        Assert.DoesNotContain(0, LeftRightData.S_AutoFingers);
    }

    [Fact]
    public void Moving_a_note_to_the_other_hand_redoes_the_suggestions_when_the_edit_is_committed()
    {
        SetPiece(60, 62, 64, 65);
        MidiEditing.GenerateAutoFingerings();

        MidiEditing.SetRightHand(3, false);
        MidiEditing.CommitHandEdits();

        var expected = FingeringAssignments.Assign(MidiFileData.Notes, [true, true, true, false],
            ticksPerQuarterNote: MidiBuilder.TicksPerQuarterNote);
        Assert.Equal(expected, LeftRightData.S_AutoFingers);
    }

    [Fact]
    public void Committing_without_a_hand_change_keeps_the_suggestions()
    {
        // A held click commits every frame; only a real change may pay for a new search.
        SetPiece(60, 62, 64);
        MidiEditing.SetRightHand(1, true);
        LeftRightData.S_AutoFingers = [4, 4, 4];

        MidiEditing.CommitHandEdits();

        Assert.Equal([4, 4, 4], LeftRightData.S_AutoFingers);
    }

    [Fact]
    public void A_drag_across_notes_redoes_the_suggestions_once_on_release()
    {
        // The plain-click drag edits one note per frame; only the release may pay for the search.
        SetPiece(60, 62, 64, 65);
        LeftRightData.S_AutoFingers = [4, 4, 4, 4];

        MidiEditing.SetRightHand(2, false);
        MidiEditing.SetRightHand(3, false);
        Assert.Equal([4, 4, 4, 4], LeftRightData.S_AutoFingers);

        Assert.True(MidiEditing.CommitHandEdits());
        Assert.False(MidiEditing.CommitHandEdits());
        var expected = FingeringAssignments.Assign(MidiFileData.Notes, [true, true, false, false],
            ticksPerQuarterNote: MidiBuilder.TicksPerQuarterNote);
        Assert.Equal(expected, LeftRightData.S_AutoFingers);
    }

    private static void SetPiece(params int[] pitches) =>
        SetNotes(pitches
            .Select((pitch, index) => MidiBuilder.Note(pitch, index * MidiBuilder.TicksPerQuarterNote, channel: PianoChannel))
            .ToList());

    private static void SetNotes(List<Note> notes)
    {
        MidiFileData.ReleaseMidiFile();
        MidiFileData.MidiFile = MidiBuilder.FileOf(notes);
        MidiFileData.Notes = notes;
        MidiFileData.IsAssistedNote = Enumerable.Repeat(false, notes.Count).ToList();
        MidiChannels.SetPractice(PianoChannel, true);
        LeftRightData.S_IsRightNote = Enumerable.Repeat(true, notes.Count).ToList();
        LeftRightData.S_Fingers = Enumerable.Repeat(0, notes.Count).ToList();
        LeftRightData.S_AutoFingers = Enumerable.Repeat(0, notes.Count).ToList();
        LeftRightData.S_AutoFingersVersion = 0;
    }
}
