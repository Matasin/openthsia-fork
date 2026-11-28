using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

public class FingeringAssignmentsTests
{
    [Fact]
    public void Assigns_an_ascending_right_hand_phrase_from_thumb_to_little_finger()
    {
        var notes = Phrase(60, 62, 64, 65, 67);

        Assert.Equal([1, 2, 3, 4, 5], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Assigns_a_descending_left_hand_phrase_from_thumb_to_little_finger()
    {
        var notes = Phrase(60, 59, 57, 55, 53);

        Assert.Equal([1, 2, 3, 4, 5], FingeringAssignments.Assign(notes, LeftHand(notes.Count)));
    }

    [Fact]
    public void Spreads_a_right_hand_chord_across_the_hand()
    {
        var notes = new List<Note>
        {
            MidiBuilder.Note(60, 0),
            MidiBuilder.Note(64, 0),
            MidiBuilder.Note(67, 0),
        };

        Assert.Equal([1, 3, 5], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Leaves_assisted_notes_without_a_fingering()
    {
        var notes = Phrase(60, 62, 64);

        Assert.Equal([1, 0, 3], FingeringAssignments.Assign(notes, RightHand(notes.Count), [false, true, false]));
    }

    [Fact]
    public void Starts_a_new_hand_position_after_a_large_jump()
    {
        var notes = Phrase(60, 62, 67, 69);

        Assert.Equal([1, 2, 1, 2], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Steps_through_a_chromatic_right_hand_phrase()
    {
        var notes = Phrase(60, 61, 62);

        Assert.Equal([1, 2, 3], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    private static List<Note> Phrase(params int[] pitches) =>
        pitches.Select((pitch, index) => MidiBuilder.Note(pitch, index * MidiBuilder.TicksPerQuarterNote)).ToList();

    private static List<bool> RightHand(int count) => Enumerable.Repeat(true, count).ToList();

    private static List<bool> LeftHand(int count) => Enumerable.Repeat(false, count).ToList();
}
