using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

/// <summary>
/// Note lengths in a transcription carry the pedal as well as the fingers, so a file can ask for a
/// note to be held while the hand that struck it is somewhere else. These pin what gets shortened.
/// </summary>
[Collection(MidiFileDataCollection.Name)]
public class PedalHoldsTests
{
    private const long Beat = MidiBuilder.TicksPerQuarterNote;

    /// <summary>The shortest a note is taken to be a hold rather than part of the grab after it.</summary>
    private const long ShortestHold = Beat / 8;

    [Fact]
    public void Shortens_a_bass_note_held_through_a_figure_no_third_hand_can_cover()
    {
        var bass = MidiBuilder.Note(36, 0, Beat * 4);   // C2, written as if the pedal were a finger
        var melody = MidiBuilder.Note(88, 0, Beat * 4); // E6, the other hand, held just as long

        var notes = new List<Note>
        {
            bass,
            melody,
            MidiBuilder.Note(64, Beat * 2, Beat / 2),   // the inner voice the left hand climbs into
            MidiBuilder.Note(66, Beat * 2, Beat / 2),
            MidiBuilder.Note(71, Beat * 2, Beat / 2),
        };

        Assert.Equal(1, PedalHolds.Trim(notes, ShortestHold));
        Assert.Equal(Beat * 2, bass.Length);
        Assert.Equal(Beat * 4, melody.Length);
    }

    [Fact]
    public void Leaves_a_bass_note_under_a_melody_two_hands_can_hold()
    {
        var bass = MidiBuilder.Note(36, 0, Beat * 4);

        var notes = new List<Note>
        {
            bass,
            MidiBuilder.Note(72, Beat, Beat / 2),
            MidiBuilder.Note(74, Beat * 2, Beat / 2),
            MidiBuilder.Note(76, Beat * 3, Beat / 2),
        };

        Assert.Equal(0, PedalHolds.Trim(notes, ShortestHold));
        Assert.Equal(Beat * 4, bass.Length);
    }

    [Fact]
    public void Leaves_a_chord_one_hand_holds_while_the_rest_of_it_is_played()
    {
        var held = MidiBuilder.Note(48, 0, Beat * 4);

        var notes = new List<Note>
        {
            held,
            MidiBuilder.Note(52, Beat, Beat),
            MidiBuilder.Note(55, Beat * 2, Beat),
        };

        Assert.Equal(0, PedalHolds.Trim(notes, ShortestHold));
        Assert.Equal(Beat * 4, held.Length);
    }

    /// <summary>
    /// A rolled chord is written a few ticks apart. Reading its notes as separate strikes would cut
    /// the one underneath down to a flicker, which is neither what was written nor what is played.
    /// </summary>
    [Fact]
    public void Leaves_a_rolled_chord_whole()
    {
        var bass = MidiBuilder.Note(36, 0, Beat * 4);

        var notes = new List<Note>
        {
            bass,
            MidiBuilder.Note(64, 0, Beat),
            MidiBuilder.Note(66, ShortestHold / 4, Beat),
            MidiBuilder.Note(71, ShortestHold / 2, Beat),
            MidiBuilder.Note(88, ShortestHold * 3 / 4, Beat),
        };

        Assert.Equal(0, PedalHolds.Trim(notes, ShortestHold));
        Assert.Equal(Beat * 4, bass.Length);
    }

    [Fact]
    public void Shortens_a_pedal_hold_when_the_assigned_hand_has_to_move()
    {
        MidiChannels.Reset();
        MidiChannels.SetPractice(0, true);
        MidiChannels.UnmuteAll();

        var highPedal = MidiBuilder.Note(81, 0, Beat * 7);
        var notes = new List<Note>
        {
            MidiBuilder.Note(55, 0, Beat * 6),
            highPedal,
            MidiBuilder.Note(60, Beat, Beat * 5),
            MidiBuilder.Note(64, Beat * 2, Beat * 5),
            MidiBuilder.Note(48, Beat * 3, Beat),
        };
        List<bool> hands = [false, true, false, true, false];

        Assert.Equal(1, PedalHolds.TrimHandConflicts(notes, hands, [], ShortestHold));
        Assert.Equal(Beat * 2, highPedal.Length);
    }

    [Fact]
    public void Releases_a_rolled_note_when_keeping_it_would_need_a_third_hand()
    {
        MidiChannels.Reset();
        MidiChannels.SetPractice(0, true);
        MidiChannels.UnmuteAll();

        var rolledLow = MidiBuilder.Note(59, 0, Beat * 2);
        var notes = new List<Note>
        {
            rolledLow,
            MidiBuilder.Note(74, ShortestHold / 4, Beat),
        };

        Assert.Equal(1, PedalHolds.TrimHandConflicts(notes, [true, true], [], ShortestHold));
        Assert.Equal(ShortestHold / 4, rolledLow.Length);
    }

    [Fact]
    public void Ends_a_pedal_tail_when_the_same_key_is_struck_again()
    {
        var firstStrike = MidiBuilder.Note(59, 0, Beat * 4);
        var notes = new List<Note>
        {
            firstStrike,
            MidiBuilder.Note(59, Beat, Beat),
        };

        Assert.Equal(1, PedalHolds.TrimRetriggeredKeys(notes));
        Assert.Equal(Beat, firstStrike.Length);
    }

    [Fact]
    public void Shortens_a_pedal_hold_that_conflicts_across_selected_channels()
    {
        MidiChannels.Reset();
        MidiChannels.SetPractice(0, true);
        MidiChannels.SetPractice(1, true);

        var heldBass = MidiBuilder.Note(48, 0, Beat * 4, channel: 0);
        var notes = new List<Note>
        {
            heldBass,
            MidiBuilder.Note(65, Beat * 2, Beat, channel: 1),
        };

        Assert.Equal(1, PedalHolds.TrimHandConflicts(notes, [false, false], [], ShortestHold));
        Assert.Equal(Beat * 2, heldBass.Length);
    }

    /// <summary>Two instruments are two players, and neither is asked to reach into the other.</summary>
    [Fact]
    public void Keeps_the_parts_of_two_channels_apart()
    {
        var bass = MidiBuilder.Note(36, 0, Beat * 4, channel: 1);

        var notes = new List<Note>
        {
            bass,
            MidiBuilder.Note(64, Beat * 2, Beat / 2),
            MidiBuilder.Note(66, Beat * 2, Beat / 2),
            MidiBuilder.Note(88, Beat * 2, Beat / 2),
        };

        Assert.Equal(0, PedalHolds.Trim(notes, ShortestHold));
        Assert.Equal(Beat * 4, bass.Length);
    }
}
