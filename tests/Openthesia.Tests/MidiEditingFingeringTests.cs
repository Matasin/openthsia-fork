using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

[Collection(MidiFileDataCollection.Name)]
public class MidiEditingFingeringTests
{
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
    public void Generates_fingers_when_a_piece_has_no_saved_suggestions()
    {
        SetPiece(60, 62, 64);

        MidiEditing.EnsureAutoFingerings();

        Assert.Equal([1, 2, 3], Enumerable.Range(0, MidiFileData.Notes.Count).Select(MidiEditing.GetFinger));
    }

    private static void SetPiece(params int[] pitches)
    {
        MidiFileData.Notes = pitches
            .Select((pitch, index) => MidiBuilder.Note(pitch, index * MidiBuilder.TicksPerQuarterNote))
            .Cast<Note>()
            .ToList();
        MidiFileData.IsAssistedNote = Enumerable.Repeat(false, pitches.Length).ToList();
        LeftRightData.S_IsRightNote = Enumerable.Repeat(true, pitches.Length).ToList();
        LeftRightData.S_Fingers = Enumerable.Repeat(0, pitches.Length).ToList();
    }
}
