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
    public void Shifts_onto_the_thumb_for_a_left_hand_reach_past_an_octave_and_a_half()
    {
        // Sadness and Sorrow (Easy), left hand bar 6: G3 D4 B4 D4 spans more than one hand.
        var notes = Phrase(55, 62, 71, 62, 54, 62, 69, 62);

        AssertPlayable(notes, FingeringAssignments.Assign(notes, LeftHand(notes.Count)), isRightHand: false);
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
    /// What a player would refuse: the same finger on two different keys in a row, or a crossing that does
    /// not go over or under the thumb, when the two keys are within an octave of each other. The thumb passes
    /// at most a fifth; further than that the "crossing" is a jump landing on the wrong side of the hand.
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

            Assert.True(previous != current, $"Same finger on two keys at {where}.");
            if (Math.Abs(step) > 12)
            {
                continue;
            }

            // Finger numbers rise towards the little finger; on the right hand that is upwards.
            int handStep = isRightHand ? step : -step;
            bool isCrossing = Math.Sign(handStep) != Math.Sign(current - previous);
            bool isOverOrUnderThumb = (handStep > 0 ? current == 1 : previous == 1) && Math.Abs(step) <= 7;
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
