using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

/// <summary>
/// Hand separation is a guess, so these pin the guesses that matter rather than every note: which
/// notes end up in the left hand decides what practice mode waits for on each hand toggle.
/// </summary>
public class HandSplitterTests
{
    private const int MiddleC = 60;

    public HandSplitterTests()
    {
        // The splitter only touches the part being practised, and only while it is audible.
        MidiChannels.Reset();
        MidiChannels.SetPracticeChannel(0);
        MidiChannels.UnmuteAll();
    }

    private static List<bool> Split(List<Note> notes, List<int>? tracks = null) =>
        HandSplitter.Split(notes, tracks ?? []);

    [Fact]
    public void Reads_two_tracks_a_register_apart_as_the_two_hands()
    {
        var notes = new List<Note>();
        var tracks = new List<int>();

        for (int beat = 0; beat < 8; beat++)
        {
            long time = beat * MidiBuilder.TicksPerQuarterNote;
            notes.Add(MidiBuilder.Note(MiddleC - 24 + beat % 3, time)); // bass voice
            tracks.Add(0);
            notes.Add(MidiBuilder.Note(MiddleC + 12 + beat % 5, time)); // melody voice
            tracks.Add(1);
        }

        var hands = Split(notes, tracks);

        for (int i = 0; i < notes.Count; i++)
        {
            Assert.Equal(tracks[i] == 1, hands[i]);
        }
    }

    [Fact]
    public void Leaves_a_part_that_fits_under_one_hand_in_one_hand()
    {
        var notes = Enumerable.Range(0, 12)
            .Select(beat => MidiBuilder.Note(MiddleC + beat % 8, beat * MidiBuilder.TicksPerQuarterNote))
            .ToList();

        Assert.All(Split(notes), isRight => Assert.True(isRight));
    }

    /// <summary>
    /// A chord too wide for one hand used to be given up on and dropped into a single hand, which
    /// asked for a reach nobody has.
    /// </summary>
    [Fact]
    public void Splits_a_chord_too_wide_for_one_hand()
    {
        var notes = new List<Note>();
        for (int beat = 0; beat < 8; beat++)
        {
            long time = beat * MidiBuilder.TicksPerQuarterNote;
            notes.Add(MidiBuilder.Note(MiddleC - 24, time));
            notes.Add(MidiBuilder.Note(MiddleC - 17, time));
            notes.Add(MidiBuilder.Note(MiddleC + 4, time));
            notes.Add(MidiBuilder.Note(MiddleC + 7, time));
        }

        var hands = Split(notes);

        for (int chord = 0; chord < 8; chord++)
        {
            int first = chord * 4;
            Assert.False(hands[first], "the lowest note of a wide chord belongs to the left hand");
            Assert.True(hands[first + 3], "the highest note of a wide chord belongs to the right hand");
        }
    }

    /// <summary>
    /// A piece written as one track, accompaniment climbing under the melody until the two are a
    /// sixth apart. A chord that narrow used to go to one hand whole, and the figure memory then
    /// spread that reading through the rest of the piece.
    /// </summary>
    [Fact]
    public void Splits_two_voices_that_meet_within_one_hand_reach()
    {
        int[] accompaniment = [72, 76, 79, 74, 78, 81];
        int[] melody = [93, 95, 88, 91, 90, 88];

        var notes = new List<Note>();
        for (int step = 0; step < accompaniment.Length; step++)
        {
            long time = step * MidiBuilder.TicksPerQuarterNote;
            notes.Add(MidiBuilder.Note(accompaniment[step], time));
            notes.Add(MidiBuilder.Note(melody[step], time));
        }

        var hands = Split(notes);

        for (int step = 0; step < accompaniment.Length; step++)
        {
            Assert.False(hands[step * 2], $"{accompaniment[step]} is accompaniment and belongs to the left hand");
            Assert.True(hands[step * 2 + 1], $"{melody[step]} is melody and belongs to the right hand");
        }
    }

    [Fact]
    public void Leaves_a_backing_part_alone()
    {
        var notes = new List<Note>
        {
            MidiBuilder.Note(MiddleC - 24, 0, channel: 1),
            MidiBuilder.Note(MiddleC + 12, 0, channel: 1),
        };

        // Channel 1 is not the part being practised, so it is drawn as backing, never as hands.
        Assert.All(Split(notes), isRight => Assert.True(isRight));
    }
}
