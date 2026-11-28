using System.Diagnostics;
using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

public class FingeringAssignmentsTests
{
    private const int C3 = 48, C4 = 60, C5 = 72;

    [Fact]
    public void Assigns_an_ascending_right_hand_phrase_from_thumb_to_little_finger()
    {
        var notes = Phrase(60, 62, 64, 65, 67);

        Assert.Equal([1, 2, 3, 4, 5], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Assigns_a_descending_right_hand_phrase_from_little_finger_to_thumb()
    {
        var notes = Phrase(67, 65, 64, 62, 60);

        Assert.Equal([5, 4, 3, 2, 1], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Assigns_a_descending_left_hand_phrase_from_thumb_to_little_finger()
    {
        var notes = Phrase(60, 59, 57, 55, 53);

        Assert.Equal([1, 2, 3, 4, 5], FingeringAssignments.Assign(notes, LeftHand(notes.Count)));
    }

    [Fact]
    public void Assigns_an_ascending_left_hand_phrase_from_little_finger_to_thumb()
    {
        var notes = Phrase(C3, C3 + 2, C3 + 4, C3 + 5, C3 + 7);

        Assert.Equal([5, 4, 3, 2, 1], FingeringAssignments.Assign(notes, LeftHand(notes.Count)));
    }

    [Fact]
    public void Passes_the_right_thumb_under_in_an_ascending_c_major_scale()
    {
        var notes = Phrase(Scale(C4));

        Assert.Equal([1, 2, 3, 1, 2, 3, 4, 5], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Crosses_the_right_hand_over_the_thumb_in_a_descending_c_major_scale()
    {
        var notes = Phrase(Scale(C4).Reverse().ToArray());

        Assert.Equal([5, 4, 3, 2, 1, 3, 2, 1], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Crosses_the_left_hand_over_the_thumb_in_an_ascending_c_major_scale()
    {
        var notes = Phrase(Scale(C3));

        Assert.Equal([5, 4, 3, 2, 1, 3, 2, 1], FingeringAssignments.Assign(notes, LeftHand(notes.Count)));
    }

    [Fact]
    public void Passes_the_left_thumb_under_in_a_descending_c_major_scale()
    {
        var notes = Phrase(Scale(C3).Reverse().ToArray());

        Assert.Equal([1, 2, 3, 1, 2, 3, 4, 5], FingeringAssignments.Assign(notes, LeftHand(notes.Count)));
    }

    [Fact]
    public void Keeps_the_thumb_off_black_keys_in_an_a_major_scale()
    {
        var notes = Phrase(57, 59, 61, 62, 64, 66, 68, 69);

        Assert.Equal([1, 2, 3, 1, 2, 3, 4, 5], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Spreads_a_right_hand_chord_across_the_hand()
    {
        var notes = Chord(0, 60, 64, 67);

        Assert.Equal([1, 3, 5], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Spreads_a_left_hand_chord_across_the_hand()
    {
        var notes = Chord(0, C3, C3 + 4, C3 + 7);

        Assert.Equal([5, 3, 1], FingeringAssignments.Assign(notes, LeftHand(notes.Count)));
    }

    [Fact]
    public void Plays_a_right_hand_sixth_with_the_thumb_and_an_outer_finger()
    {
        var fingers = FingeringAssignments.Assign(Chord(0, 64, 72), RightHand(2));

        Assert.Equal(1, fingers[0]);
        Assert.Contains(fingers[1], new[] { 4, 5 });
    }

    [Fact]
    public void Plays_a_left_hand_sixth_with_an_outer_finger_and_the_thumb()
    {
        var fingers = FingeringAssignments.Assign(Chord(0, C3 + 4, C3 + 12), LeftHand(2));

        Assert.Contains(fingers[0], new[] { 4, 5 });
        Assert.Equal(1, fingers[1]);
    }

    [Fact]
    public void Keeps_the_fingers_of_a_chord_on_the_keys_the_next_chord_repeats()
    {
        // Sadness and Sorrow: C5/E5/A5 = 1/3/5 was followed by C5/E5 = 1/5.
        var notes = Chord(0, C5, C5 + 4, C5 + 9).Concat(Chord(Beat, C5, C5 + 4)).ToList();

        var fingers = FingeringAssignments.Assign(notes, RightHand(notes.Count));

        // C/E/A is a sixth chord: 1-2-5 is the textbook shape, and the repeated keys keep their fingers.
        Assert.Equal([1, 2, 5, 1, 2], fingers);
    }

    [Fact]
    public void Keeps_one_finger_on_a_repeated_key()
    {
        var notes = Phrase(60, 60, 60, 62, 64);

        Assert.Equal([1, 1, 1, 2, 3], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Spans_a_sixth_without_moving_the_hand()
    {
        var notes = Phrase(60, 62, 67, 69);

        Assert.Equal([1, 2, 4, 5], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Leaps_past_the_hand_span_without_reusing_a_finger()
    {
        var notes = Phrase(60, 62, 74, 76, 77);

        AssertPlayable(notes, FingeringAssignments.Assign(notes, RightHand(notes.Count)), isRightHand: true);
    }

    [Fact]
    public void Does_not_repeat_a_finger_across_a_left_hand_fifth_or_cross_the_little_finger_over()
    {
        // Sadness and Sorrow (Easy), left hand bar 4: was C3:3 G3:3 C4:5 D4:4 E4:3.
        var notes = Phrase(C3, C3 + 7, C4, C4 + 2, C4 + 4);

        AssertPlayable(notes, FingeringAssignments.Assign(notes, LeftHand(notes.Count)), isRightHand: false);
    }

    [Fact]
    public void Crosses_the_middle_finger_over_the_left_thumb_after_a_fifth()
    {
        var notes = Phrase(C3, C3 + 7, C4, C4 + 2, C4 + 4);

        Assert.Equal([5, 2, 1, 3, 2], FingeringAssignments.Assign(notes, LeftHand(notes.Count)));
    }

    [Fact]
    public void Moves_the_hand_for_a_leap_instead_of_tucking_the_thumb_under()
    {
        // Sadness and Sorrow (Easy), left hand bars 1-2: the bar ends on D4 and the next starts an octave lower.
        var notes = Phrase(52, 59, 67, 66, 62, 52);

        var fingers = FingeringAssignments.Assign(notes, LeftHand(notes.Count));

        Assert.Equal([5, 2, 1, 2, 4, 5], fingers);
    }

    [Fact]
    public void Keeps_the_pivot_key_on_one_finger_in_a_wide_left_hand_figure()
    {
        // Sadness and Sorrow (Easy), left hand bar 6: was 5 4 1 3 4 3 1 3 (the pivot D4 changed finger).
        var notes = Phrase(55, 62, 71, 62, 54, 62, 69, 62);

        Assert.Equal([5, 2, 1, 2, 5, 2, 1, 2], FingeringAssignments.Assign(notes, LeftHand(notes.Count)));
    }

    [Fact]
    public void Never_crosses_the_little_finger_over_the_left_thumb()
    {
        var notes = Phrase(C3, C3 + 7, C4 + 4);

        Assert.Equal([5, 2, 1], FingeringAssignments.Assign(notes, LeftHand(notes.Count)));
    }

    [Fact]
    public void Fingers_an_open_left_hand_figure_from_the_little_finger()
    {
        // Sadness and Sorrow (Easy), left hand bar 23: was C3:1 G3:5 E4:1 G3:3 (the little finger over the thumb).
        var notes = Phrase(C3, C3 + 7, C4 + 4, C3 + 7, 50, 57, 66, 57);

        var fingers = FingeringAssignments.Assign(notes, LeftHand(notes.Count));

        Assert.Equal([5, 2, 1, 2], fingers.Take(4));
        AssertPlayable(notes, fingers, isRightHand: false);
    }

    [Fact]
    public void Passes_the_thumb_under_the_middle_finger_in_a_two_octave_right_hand_arpeggio()
    {
        var notes = Phrase(C4, C4 + 4, C4 + 7, C5, C5 + 4, C5 + 7, C5 + 12);

        Assert.Equal([1, 2, 3, 1, 2, 3, 5], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Keeps_the_hand_still_in_a_right_hand_alberti_bass()
    {
        var notes = Phrase(C4, C4 + 7, C4 + 4, C4 + 7, C4, C4 + 7, C4 + 4, C4 + 7);

        Assert.Equal([1, 5, 3, 5, 1, 5, 3, 5], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Keeps_the_hand_still_in_a_left_hand_alberti_bass()
    {
        var notes = Phrase(C3, C3 + 7, C3 + 4, C3 + 7, C3, C3 + 7, C3 + 4, C3 + 7);

        Assert.Equal([5, 1, 3, 1, 5, 1, 3, 1], FingeringAssignments.Assign(notes, LeftHand(notes.Count)));
    }

    [Fact]
    public void Starts_a_left_hand_figure_on_the_little_finger_with_at_most_two_thumb_passes()
    {
        // Sadness and Sorrow (Easy), left hand bar 5, legato 8ths (45 of 48 ticks): was 3 1 2 1 2 3 1 4,
        // three crossings and 3 on the bass.
        var notes = new[] { 50, 57, 62, 67, 66, 64, 62, 57 }
            .Select((pitch, index) => MidiBuilder.Note(pitch, index * Beat / 2, length: Beat / 2 * 15 / 16))
            .ToList();

        var fingers = FingeringAssignments.Assign(notes, LeftHand(notes.Count),
            ticksPerQuarterNote: MidiBuilder.TicksPerQuarterNote);

        Assert.Equal(5, fingers[0]);
        AssertPlayable(notes, fingers, isRightHand: false);
        int passes = Enumerable.Range(1, notes.Count - 1).Count(i =>
            Math.Sign(notes[i - 1].NoteNumber - notes[i].NoteNumber) != Math.Sign(fingers[i] - fingers[i - 1]));
        Assert.True(passes <= 2, $"{passes} thumb passes in [{string.Join(",", fingers)}].");
    }

    [Fact]
    public void Plays_every_bass_note_of_a_left_hand_oom_pah_with_the_little_finger()
    {
        // Love Story x Golden Brown (Easy), left hand bars 11-12, eighth notes on the beat: the bass went 2, 5, 3, 3.
        var notes = new List<Note>();
        long time = 0;
        foreach (var moment in new[] { new[] { 56, 60 }, [46], [41], [56, 60], [56, 60], [42], [54, 58], [54, 58], [44], [56, 60] })
        {
            notes.AddRange(moment.Select(pitch => MidiBuilder.Note(pitch, time, length: Beat / 2)));
            time += Beat;
        }

        var fingers = FingeringAssignments.Assign(notes, LeftHand(notes.Count),
            ticksPerQuarterNote: MidiBuilder.TicksPerQuarterNote);

        Assert.All(Enumerable.Range(0, notes.Count).Where(index => notes[index].NoteNumber < C3),
            index => Assert.Equal(5, fingers[index]));
    }

    [Fact]
    public void Fingers_a_left_hand_waltz_with_the_little_finger_on_the_bass_and_root_position_triads_5_3_1()
    {
        // Love Story x Golden Brown, left hand bars 1-3: every triad was 4/2/1.
        var notes = new List<Note>();
        long time = 0;
        foreach (int root in new[] { 33, 28, 29 })
        {
            int[] triad = root == 33 ? [57, 60, 64] : root == 28 ? [52, 55, 59] : [53, 57, 60];
            notes.AddRange(Chord(time, root, root + 12));
            notes.AddRange(Chord(time + Beat, triad));
            notes.AddRange(Chord(time + 2 * Beat, triad));
            time += 3 * Beat;
        }

        var fingers = FingeringAssignments.Assign(notes, LeftHand(notes.Count));

        Assert.Equal([5, 1, 5, 3, 1, 5, 3, 1, 5, 1, 5, 3, 1, 5, 3, 1, 5, 1, 5, 3, 1, 5, 3, 1], fingers);
    }

    [Fact]
    public void Plays_parallel_right_hand_octaves_on_white_keys_with_the_thumb_and_little_finger()
    {
        var notes = Chord(0, C4, C5).Concat(Chord(Beat, C4 + 2, C5 + 2)).Concat(Chord(2 * Beat, C4 + 4, C5 + 4)).ToList();

        Assert.Equal([1, 5, 1, 5, 1, 5], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Does_not_take_a_finger_off_a_key_that_is_still_held()
    {
        // Love Story x Golden Brown, right hand bar 35: C6 F6 A6 C7 all held, was 1 2 1 2.
        var notes = new[] { 84, 89, 93, 96 }
            .Select((pitch, index) => MidiBuilder.Note(pitch, index * Beat, length: (4 - index) * Beat))
            .ToList();

        var fingers = FingeringAssignments.Assign(notes, RightHand(notes.Count));

        // The held keys form one chord shape: 1 2 3 5 or 1 2 4 5, never a finger lifted off a held key.
        Assert.Equal([1, 2], fingers.Take(2));
        Assert.Contains(fingers[2], new[] { 3, 4 });
        Assert.Equal(5, fingers[3]);
    }

    [Fact]
    public void Gives_a_key_written_twice_in_one_moment_one_finger()
    {
        var notes = Chord(0, C4, C4, C4 + 4);
        var single = FingeringAssignments.Assign(Chord(0, C4, C4 + 4), RightHand(2));

        var fingers = FingeringAssignments.Assign(notes, RightHand(notes.Count));

        Assert.Equal([single[0], single[0], single[1]], fingers);
    }

    [Fact]
    public void Fingers_a_doubled_three_note_chord_like_the_chord_itself()
    {
        // Love Story x Golden Brown (Easy) bars 31-36: G#3 C#4 F4 from two channels became six keys and stayed blank.
        var notes = Chord(0, 56, 56, 61, 61, 65, 65);
        var single = FingeringAssignments.Assign(Chord(0, 56, 61, 65), RightHand(3));

        var fingers = FingeringAssignments.Assign(notes, RightHand(notes.Count));

        Assert.Equal([single[0], single[0], single[1], single[1], single[2], single[2]], fingers);
    }

    [Fact]
    public void Fingers_a_slightly_rolled_chord_like_a_block_chord()
    {
        var notes = new List<Note> { MidiBuilder.Note(C4, 0), MidiBuilder.Note(C4 + 4, 3), MidiBuilder.Note(C4 + 7, 6) };

        var fingers = FingeringAssignments.Assign(notes, RightHand(notes.Count),
            ticksPerQuarterNote: MidiBuilder.TicksPerQuarterNote);

        Assert.Equal([1, 3, 5], fingers);
    }

    [Fact]
    public void Fingers_an_f_major_scale_with_the_fourth_finger_on_b_flat()
    {
        var notes = Phrase(65, 67, 69, 70, 72, 74, 76, 77);

        Assert.Equal([1, 2, 3, 4, 1, 2, 3, 4], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Returns_no_fingers_for_no_notes()
    {
        Assert.Empty(FingeringAssignments.Assign([], []));
    }

    [Fact]
    public void Keeps_the_thumb_off_a_single_black_key()
    {
        Assert.Equal([2], FingeringAssignments.Assign(Phrase(61), RightHand(1)));
    }

    [Fact]
    public void Fingers_an_opening_left_hand_arpeggio_without_repeats()
    {
        // Sadness and Sorrow (Easy), left hand bar 1: was E3:3 B3:3 G4:1 F#4:2 D4:4.
        var notes = Phrase(52, 59, 67, 66, 62);

        AssertPlayable(notes, FingeringAssignments.Assign(notes, LeftHand(notes.Count)), isRightHand: false);
    }

    [Fact]
    public void Leaves_assisted_notes_without_a_fingering()
    {
        var notes = Phrase(60, 62, 64);
        var played = Phrase(60, 64);

        var fingers = FingeringAssignments.Assign(notes, RightHand(notes.Count), [false, true, false]);

        Assert.Equal(0, fingers[1]);
        Assert.Equal(FingeringAssignments.Assign(played, RightHand(2)), [fingers[0], fingers[2]]);
    }

    [Fact]
    public void Leaves_a_chord_with_more_keys_than_fingers_blank_and_fingers_the_rest()
    {
        var notes = Chord(0, 60, 62, 64, 65, 67, 69).Concat(Phrase(60, 62, 64).Select(note =>
            MidiBuilder.Note(note.NoteNumber, note.Time + Beat))).ToList();

        var fingers = FingeringAssignments.Assign(notes, RightHand(notes.Count));

        Assert.Equal([0, 0, 0, 0, 0, 0, 1, 2, 3], fingers);
    }

    [Fact]
    public void Steps_through_a_chromatic_right_hand_phrase()
    {
        var notes = Phrase(60, 61, 62);

        Assert.Equal([1, 2, 3], FingeringAssignments.Assign(notes, RightHand(notes.Count)));
    }

    [Fact]
    public void Fingers_each_hand_on_its_own()
    {
        var notes = new List<Note>
        {
            MidiBuilder.Note(C3, 0), MidiBuilder.Note(C4, 0),
            MidiBuilder.Note(C3 + 2, Beat), MidiBuilder.Note(C4 + 2, Beat),
            MidiBuilder.Note(C3 + 4, 2 * Beat), MidiBuilder.Note(C4 + 4, 2 * Beat),
        };

        var fingers = FingeringAssignments.Assign(notes, [false, true, false, true, false, true]);

        var left = FingeringAssignments.Assign(Phrase(C3, C3 + 2, C3 + 4), LeftHand(3));
        var right = FingeringAssignments.Assign(Phrase(C4, C4 + 2, C4 + 4), RightHand(3));
        Assert.Equal([left[0], right[0], left[1], right[1], left[2], right[2]], fingers);
    }

    [Fact]
    public void Fits_the_neighbours_around_a_manual_finger()
    {
        // A learner writes 3 on D; the auto fingers around it must lead into and out of that 3.
        var notes = Phrase(C4, C4 + 2, C4 + 4, C4 + 5, C4 + 7);

        var fingers = FingeringAssignments.Assign(notes, RightHand(notes.Count), manualFingers: [0, 3, 0, 0, 0]);

        // C on 2 leads into it; five keys after a 3 then need one thumb pass.
        Assert.Equal([2, 3], fingers.Take(2));
        AssertPlayable(notes, fingers, isRightHand: true);
    }

    [Fact]
    public void Keeps_a_manual_finger_that_leaves_no_easy_way_on()
    {
        // 5 on C with D and E above forces a crossing; the manual finger still wins.
        var notes = Phrase(C4, C4 + 2, C4 + 4);

        var fingers = FingeringAssignments.Assign(notes, RightHand(3), manualFingers: [5, 0, 0]);

        Assert.Equal(5, fingers[0]);
        Assert.All(fingers, finger => Assert.InRange(finger, 1, 5));
    }

    [Fact]
    public void Never_stretches_one_hand_wider_than_the_hand_split_allows()
    {
        // The split and the assisted notes give one hand at most an octave; the fingering must agree.
        Assert.Equal(HandReach.Widest, FingeringAssignments.WidestStretch);
    }

    [Fact]
    public void Fingers_a_five_thousand_note_piece_quickly()
    {
        var random = new Random(7);
        var notes = new List<Note>();
        var hands = new List<bool>();
        for (int beat = 0; notes.Count < 5000; beat++)
        {
            int size = random.Next(1, 4);
            foreach (bool isRight in new[] { false, true })
            {
                int root = (isRight ? C4 : C3) + random.Next(0, 12);
                foreach (int pitch in Enumerable.Range(0, size).Select(step => root + step * random.Next(2, 5)).Distinct())
                {
                    notes.Add(MidiBuilder.Note(pitch, beat * Beat));
                    hands.Add(isRight);
                }
            }
        }

        var timer = Stopwatch.StartNew();
        var fingers = FingeringAssignments.Assign(notes, hands);
        timer.Stop();

        Assert.All(fingers, finger => Assert.InRange(finger, 1, 5));
        Assert.True(timer.ElapsedMilliseconds < 1000, $"Took {timer.ElapsedMilliseconds} ms.");
    }

    private const long Beat = MidiBuilder.TicksPerQuarterNote;

    /// <summary>
    /// What a player would refuse: the same finger on two different keys within an octave, or, within an
    /// octave, a crossing that is not the thumb passing fingers 2, 3 or 4 over at most a fifth. A wider
    /// "crossing", or the little finger over the thumb, is a jump landing on the wrong side of the hand.
    /// </summary>
    private static void AssertPlayable(IReadOnlyList<Note> notes, IReadOnlyList<int> fingers, bool isRightHand)
    {
        for (int i = 1; i < notes.Count; i++)
        {
            int previous = fingers[i - 1], current = fingers[i];
            int step = notes[i].NoteNumber - notes[i - 1].NoteNumber;
            string where = $"note {i}: {notes[i - 1].NoteNumber}:{previous} -> {notes[i].NoteNumber}:{current} in [{string.Join(",", fingers)}]";

            Assert.InRange(current, 1, 5);
            if (step == 0)
            {
                continue;
            }

            Assert.True(previous != current || Math.Abs(step) > 12, $"Same finger on two keys at {where}.");
            if (Math.Abs(step) > 12)
            {
                continue;
            }

            // Finger numbers rise towards the little finger; on the right hand that is upwards.
            int handStep = isRightHand ? step : -step;
            bool isCrossing = Math.Sign(handStep) != Math.Sign(current - previous);
            int thumb = handStep > 0 ? current : previous, crossingFinger = handStep > 0 ? previous : current;
            bool isOverOrUnderThumb = thumb == 1 && crossingFinger is 2 or 3 or 4 && Math.Abs(step) <= 7;
            Assert.True(!isCrossing || isOverOrUnderThumb, $"Crossing without the thumb at {where}.");
        }
    }

    private static int[] Scale(int tonic) => [tonic, tonic + 2, tonic + 4, tonic + 5, tonic + 7, tonic + 9, tonic + 11, tonic + 12];

    private static List<Note> Phrase(params int[] pitches) =>
        pitches.Select((pitch, index) => MidiBuilder.Note(pitch, index * Beat)).ToList();

    private static List<Note> Chord(long time, params int[] pitches) =>
        pitches.Select(pitch => MidiBuilder.Note(pitch, time)).ToList();

    private static List<bool> RightHand(int count) => Enumerable.Repeat(true, count).ToList();

    private static List<bool> LeftHand(int count) => Enumerable.Repeat(false, count).ToList();
}
