using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

/// <summary>
/// Hand separation is a guess, so these pin the guesses that matter rather than every note: which
/// notes end up in the left hand decides what practice mode waits for on each hand toggle.
/// </summary>
[Collection(MidiFileDataCollection.Name)]
public class HandSplitterTests
{
    private const int MiddleC = 60;

    public HandSplitterTests()
    {
        // The splitter only touches the part being practised.
        MidiChannels.Reset();
        MidiChannels.SetPractice(0, true);
        MidiChannels.UnmuteAll();
    }

    private static List<bool> Split(List<Note> notes, List<int>? tracks = null) =>
        HandSplitter.Split(notes, tracks ?? []);

    private static void AssertHandsStayWithinReach(IReadOnlyList<Note> notes, HandSplitResult split)
    {
        foreach (long time in notes.Select(note => note.Time).Distinct())
        {
            var sounding = Enumerable.Range(0, notes.Count)
                .Where(index => !split.IsAssisted[index] && notes[index].Time <= time &&
                                notes[index].EndTime > time)
                .ToList();

            foreach (bool isRightHand in new[] { false, true })
            {
                var pitches = sounding
                    .Where(index => split.IsRightHand[index] == isRightHand)
                    .Select(index => (int)notes[index].NoteNumber)
                    .ToList();

                if (pitches.Count < 2)
                {
                    continue;
                }

                Assert.True(pitches.Max() - pitches.Min() <= HandSplitter.MaxHandSpan,
                    $"{(isRightHand ? "right" : "left")} hand exceeds its reach at tick {time}: " +
                    $"{string.Join(',', pitches.Order())}");
            }
        }
    }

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
    public void Splits_selected_piano_channels_as_one_pair_of_hands()
    {
        MidiChannels.SetPractice(1, true);

        var notes = new List<Note>();
        var tracks = new List<int>();
        for (int beat = 0; beat < 8; beat++)
        {
            long time = beat * MidiBuilder.TicksPerQuarterNote;
            notes.Add(MidiBuilder.Note(MiddleC - 24 + beat % 3, time, channel: 0));
            tracks.Add(0);
            notes.Add(MidiBuilder.Note(MiddleC + 12 + beat % 5, time, channel: 1));
            tracks.Add(1);
        }

        var hands = Split(notes, tracks);

        for (int index = 0; index < notes.Count; index++)
        {
            Assert.Equal(notes[index].Channel == 1, hands[index]);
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

    /// <summary>
    /// The middle note is closer to the right hand when it is struck, but keeping it there forces
    /// the next, higher chord into the left hand. A whole-piece split can put the middle note in the
    /// left hand and leave the right hand free for what follows.
    /// </summary>
    [Fact]
    public void Looks_ahead_to_avoid_crossing_hands_around_a_held_note()
    {
        long beat = MidiBuilder.TicksPerQuarterNote;
        var notes = new List<Note>
        {
            MidiBuilder.Note(40, 0, beat),
            MidiBuilder.Note(76, 0, beat),
            MidiBuilder.Note(60, beat, beat * 2),
            MidiBuilder.Note(76, beat * 2, beat),
            MidiBuilder.Note(79, beat * 2, beat),
        };

        var hands = Split(notes);

        Assert.False(hands[2], "the held middle note must leave the right hand free");
        Assert.True(hands[3], "the higher chord belongs to the right hand");
        Assert.True(hands[4], "the higher chord belongs to the right hand");
    }

    [Fact]
    public void Keeps_a_pedal_arpeggio_within_two_hands()
    {
        long beat = MidiBuilder.TicksPerQuarterNote;
        var notes = new List<Note>
        {
            MidiBuilder.Note(36, 0, beat),
            MidiBuilder.Note(48, 0, beat),
            MidiBuilder.Note(81, 0, beat),
            MidiBuilder.Note(55, beat, beat * 5),
            MidiBuilder.Note(60, beat * 2, beat * 5),
            MidiBuilder.Note(64, beat * 2, beat * 5),
            MidiBuilder.Note(62, beat * 3, beat * 5),
            MidiBuilder.Note(48, beat * 5, beat),
        };

        var hands = Split(notes);

        Assert.True(hands[5], "the upper note must move to the right hand before the left returns to the bass");
    }

    [Fact]
    public void Assisted_notes_and_trimmed_pedal_tails_keep_the_following_arpeggio_playable()
    {
        long beat = MidiBuilder.TicksPerQuarterNote;
        var notes = new List<Note>
        {
            MidiBuilder.Note(36, 0, beat),
            MidiBuilder.Note(48, 0, beat),
            MidiBuilder.Note(55, 0, beat),
            MidiBuilder.Note(60, 0, beat),
            MidiBuilder.Note(64, 0, beat),
            MidiBuilder.Note(81, 0, beat * 7),
            MidiBuilder.Note(55, beat, beat * 6),
            MidiBuilder.Note(60, beat * 2, beat * 6),
            MidiBuilder.Note(64, beat * 2, beat * 6),
            MidiBuilder.Note(62, beat * 3, beat),
            MidiBuilder.Note(60, beat * 4, beat * 6),
            MidiBuilder.Note(52, beat * 5, beat),
            MidiBuilder.Note(48, beat * 6, beat),
            MidiBuilder.Note(38, beat * 7, beat),
            MidiBuilder.Note(50, beat * 7, beat),
            MidiBuilder.Note(57, beat * 7, beat),
            MidiBuilder.Note(62, beat * 7, beat),
            MidiBuilder.Note(67, beat * 7, beat * 4),
            MidiBuilder.Note(79, beat * 7, beat * 3),
        };

        PedalHolds.TrimRetriggeredKeys(notes);

        HandSplitResult split;
        do
        {
            split = HandSplitter.SplitPlayable(notes, []);
        } while (PedalHolds.TrimHandConflicts(notes, split.IsRightHand, split.IsAssisted,
                     beat / 8) > 0);

        Assert.True(split.IsAssisted[2]);
        Assert.True(split.IsAssisted[3]);
        Assert.True(split.IsAssisted[4]);
        AssertHandsStayWithinReach(notes, split);
    }

    [Fact]
    public void Minimizes_the_worst_reach_when_no_playable_chord_split_exists()
    {
        int[] pitches = [36, 55, 63, 79, 84];
        var notes = pitches.Select(pitch => MidiBuilder.Note(pitch, 0)).ToList();

        var hands = Split(notes);

        for (int index = 0; index < pitches.Length; index++)
        {
            Assert.Equal(index >= 2, hands[index]);
        }
    }

    /// <summary>
    /// Future movement used to make the search accept a 24-semitone half here even though the
    /// opening chord has a 21-semitone minimax cut. Physical chord shape wins before path cost.
    /// </summary>
    [Fact]
    public void Does_not_trade_a_worse_chord_reach_for_cheaper_future_moves()
    {
        long beat = MidiBuilder.TicksPerQuarterNote;
        var notes = new List<Note>
        {
            MidiBuilder.Note(36, 0, beat),
            MidiBuilder.Note(48, 0, beat),
            MidiBuilder.Note(55, 0, beat),
            MidiBuilder.Note(60, 0, beat * 2),
            MidiBuilder.Note(64, 0, beat),
            MidiBuilder.Note(81, 0, beat * 3),
            MidiBuilder.Note(64, beat, beat * 2),
            MidiBuilder.Note(84, beat, beat),
            MidiBuilder.Note(50, beat * 2, beat * 3),
            MidiBuilder.Note(43, beat * 3, beat),
            MidiBuilder.Note(36, beat * 4, beat * 2),
            MidiBuilder.Note(39, beat * 4, beat),
            MidiBuilder.Note(75, beat * 4, beat * 3),
            MidiBuilder.Note(81, beat * 4, beat * 3),
            MidiBuilder.Note(82, beat * 5, beat * 3),
        };

        var hands = Split(notes);

        Assert.All(hands.Take(3), isRightHand => Assert.False(isRightHand));
        Assert.All(hands.Skip(3).Take(3), isRightHand => Assert.True(isRightHand));
    }

    [Fact]
    public void Assists_inner_harmony_so_each_hand_stays_within_an_octave()
    {
        var notes = new List<Note>
        {
            MidiBuilder.Note(40, 0), // E2, bass
            MidiBuilder.Note(52, 0), // E3, bass octave
            MidiBuilder.Note(55, 0), // G3, inner harmony
            MidiBuilder.Note(59, 0), // B3, inner harmony
            MidiBuilder.Note(64, 0), // E4, upper harmony
            MidiBuilder.Note(78, 0), // F#5, melody
        };

        var split = HandSplitter.SplitPlayable(notes, []);

        Assert.Equal([false, false, true, true, true, false], split.IsAssisted);
        Assert.False(split.IsRightHand[0]);
        Assert.False(split.IsRightHand[1]);
        Assert.True(split.IsRightHand[5]);
    }

    [Fact]
    public void Splits_the_hands_as_if_the_assisted_notes_were_not_there()
    {
        // Assisted notes are left to the MIDI; they must not pull either hand towards them.
        long beat = MidiBuilder.TicksPerQuarterNote;
        // Found by a randomized search: with the assisted G#3 and A#3 in the input, F#3 of the first chord
        // went to the left hand.
        int[][] onsets = [[42, 43, 54, 56], [39, 50, 56, 58, 74, 86], [48, 81]];
        var notes = onsets.SelectMany((pitches, onset) =>
            pitches.Select(pitch => MidiBuilder.Note(pitch, onset * beat, beat))).ToList();

        var split = HandSplitter.SplitPlayable(notes, []);

        Assert.Equal([6, 7], Enumerable.Range(0, notes.Count).Where(index => split.IsAssisted[index]));
        var played = Enumerable.Range(0, notes.Count).Where(index => !split.IsAssisted[index]).ToList();
        var alone = HandSplitter.SplitPlayable(played.Select(index => notes[index]).ToList(), []);
        Assert.Equal(alone.IsRightHand, played.Select(index => split.IsRightHand[index]));
    }

    [Fact]
    public void Draws_an_assisted_note_in_the_hand_nearer_to_it()
    {
        var notes = new List<Note>
        {
            MidiBuilder.Note(36, 0), MidiBuilder.Note(48, 0), MidiBuilder.Note(58, 0),
            MidiBuilder.Note(72, 0), MidiBuilder.Note(84, 0),
        };

        var split = HandSplitter.SplitPlayable(notes, []);

        Assert.True(split.IsAssisted[2]);
        Assert.False(split.IsRightHand[2]);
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
