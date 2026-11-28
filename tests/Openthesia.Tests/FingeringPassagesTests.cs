using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

/// <summary>
/// Fingering of passages quoted by the round-2 critic review, with the rhythm of the real files
/// (scaled to 480 ticks per quarter note), plus a snapshot that pins the whole cost model.
/// </summary>
public class FingeringPassagesTests
{
    private const int Tpq = MidiBuilder.TicksPerQuarterNote;
    private const int Eighth = Tpq / 2, Sixteenth = Tpq / 4;

    [Fact]
    public void Does_not_slide_the_left_little_finger_from_a_bass_into_the_chord_above()
    {
        // Sadness and Sorrow (Hard), left hand bar 18: was C2:5 G3:5 C4:5/E4:3/G4:1, D2/D3 A3:5 D4:5/F#4:3/A4:1.
        var notes = new List<Note>
        {
            N(36, 0, 235), N(55, 240, 235), N(60, 480, 235), N(64, 480, 235), N(67, 480, 235),
            N(38, 960, 235), N(50, 960, 235), N(57, 1200, 235), N(62, 1440, 235), N(66, 1440, 235), N(69, 1440, 235),
        };

        var fingers = Left(notes);

        Assert.Equal([5, 5, 4, 2, 1], fingers.Take(5));
        Assert.Equal([4, 2, 1], fingers.Skip(8));
    }

    [Fact]
    public void Does_not_slide_one_finger_from_a_held_octave_to_the_next_sixteenth()
    {
        // Children (Long), left hand bar 49: F4 + held F5, then G4 G#4 C5 in 16ths; was 5/1 5 4 2.
        var notes = new List<Note>();
        for (int beat = 0; beat < 2; beat++)
        {
            long t = beat * Tpq;
            notes.AddRange([N(65, t, 120), N(77, t, beat == 0 ? 2880 : 480), N(67, t + 112, 120), N(68, t + 240, 120), N(72, t + 360, 120)]);
        }

        var fingers = Left(notes);

        Assert.Equal([5, 1, 4, 3, 2], fingers.Take(5));
    }

    [Fact]
    public void Does_not_step_down_on_the_little_finger_into_a_right_hand_chord()
    {
        // Sadness and Sorrow (Easy), right hand bars 33-34: A5:5, then A4/D5/G5 with G5 on 5 again.
        var notes = new List<Note>
        {
            N(72, 0, 475), N(76, 0, 475), N(81, 0, 475), N(72, 480, 680), N(76, 480, 680),
            N(72, 1200, 235), N(76, 1440, 235), N(81, 1680, 235),
            N(69, 1920, 835), N(74, 1920, 835), N(79, 1920, 835),
            N(78, 2880, 235), N(79, 3120, 235), N(81, 3360, 235), N(74, 3600, 235),
        };

        var fingers = Right(notes);

        Assert.Equal(5, fingers[7]);
        Assert.Equal([1, 2, 4], fingers.Skip(8).Take(3));
    }

    [Fact]
    public void Does_not_step_off_a_chord_on_the_same_finger_a_sixteenth_later()
    {
        // Sadness and Sorrow (Hard), right hand bar 13: G4 held + B4 + F#5, then E5 a 16th later; was F#5:5 E5:5.
        var notes = new List<Note> { N(67, 0, 1320), N(71, 0, 115), N(78, 0, 115), N(76, 120, 115), N(71, 240, 1080) };

        var fingers = Right(notes);

        Assert.Equal(5, fingers[2]);
        Assert.Equal(4, fingers[3]);
    }

    [Fact]
    public void Starts_a_repeated_key_after_a_rest_in_the_position_that_follows()
    {
        // Sadness and Sorrow (Easy), right hand bars 18-22: the chorus entry after a held E5 and a rest.
        int[] pitches = [79, 78, 79, 81, 74, 76, 76, 78, 79, 81, 83, 76, 79, 78, 76];
        int[] starts = [0, 192, 240, 288, 336, 384, 1008, 1056, 1104, 1152, 1200, 1248, 1296, 1392, 1536];
        int[] lengths = [191, 47, 47, 47, 47, 196, 47, 47, 47, 47, 47, 47, 95, 143, 172];
        var notes = pitches.Select((pitch, i) => N(pitch, starts[i] * 5, lengths[i] * 5)).ToList();

        var fingers = Right(notes);

        Assert.Equal([1, 2, 3, 4, 5, 1, 3, 2, 1], fingers.Skip(6));
    }

    [Fact]
    public void Plays_a_white_key_octave_line_on_1_5_and_keeps_4_for_the_black_key()
    {
        // Sadness and Sorrow (Hard), right hand bars 11 and 15: was G 1-4, F# 1-4, G 1-4.
        var notes = new[] { 67, 66, 67, 69, 62 }
            .SelectMany((low, i) => new[] { N(low, i * Eighth, Eighth - 5), N(low + 12, i * Eighth, Eighth - 5) })
            .ToList();

        var fingers = Right(notes);

        Assert.All([0, 2, 4, 6, 8], i => Assert.Equal(1, fingers[i]));
        Assert.All([1, 5, 7, 9], i => Assert.Equal(5, fingers[i]));
        Assert.Contains(fingers[3], new[] { 4, 5 });
    }

    [Fact]
    public void Plays_a_held_white_key_octave_on_1_5()
    {
        // Love Story x Golden Brown, right hand bar 25: A4/A5 on 1-4.
        Assert.Equal([1, 5], Right([N(69, 0, 1900), N(81, 0, 1900)]));
    }

    [Fact]
    public void Starts_a_d_flat_major_scale_on_the_second_finger()
    {
        Assert.Equal([2, 3, 1, 2, 3, 4, 1, 2], Right(Line(61, 63, 65, 66, 68, 70, 72, 73)));
    }

    [Fact]
    public void Starts_an_e_flat_major_scale_on_the_third_finger()
    {
        Assert.Equal([3, 1, 2, 3, 4, 1, 2, 3], Right(Line(63, 65, 67, 68, 70, 72, 74, 75)));
    }

    [Fact]
    public void Starts_a_left_hand_b_flat_major_scale_on_the_third_finger()
    {
        Assert.Equal([3, 2, 1, 4, 3, 2, 1, 3], Left(Line(46, 48, 50, 51, 53, 55, 57, 58)));
    }

    [Fact]
    public void Keeps_the_thumb_off_black_keys_between_white_ones()
    {
        // Love Story x Golden Brown (Easy) RH bar 14, Children (Long) RH bars 12-13, an F minor line.
        AssertNoThumbOnBlack(Line(75, 70, 70, 72, 73));
        AssertNoThumbOnBlack(Line(79, 79, 79, 79, 73, 72));
        AssertNoThumbOnBlack(Line(72, 73, 72, 70, 68, 67, 65));
    }

    [Fact]
    public void Fingers_two_identical_bars_alike_whatever_comes_before()
    {
        // Love Story x Golden Brown, right hand bars 9 and 13: was 1 3 5 1 3 5 2, then 2 3 5 2 3 5 2.
        var bar = new List<(int Pitch, long Start, long Length)>
        {
            (69, 0, 287), (72, 288, 479), (76, 288, 479), (69, 768, 191), (72, 960, 287), (76, 960, 287), (69, 1248, 191),
        };
        var notes = bar.Select(n => N(n.Pitch, n.Start, n.Length)).ToList();
        notes.AddRange(new[] { 79, 77, 76, 74 }.Select((pitch, i) => N(pitch, 1920 + i * Tpq, Tpq)));
        notes.AddRange(bar.Select(n => N(n.Pitch, 3840 + n.Start, n.Length)));

        var fingers = Right(notes);

        Assert.Equal([1, 3, 5, 1, 3, 5, 1], fingers.Take(7));
        Assert.Equal(fingers.Take(7), fingers.Skip(11));
    }

    [Fact]
    public void Fingers_a_repeated_four_bar_loop_alike_with_every_root_on_the_thumb()
    {
        // Love Story x Golden Brown, right hand bars 9-17 in 9/8: was A4:1 ... in bar 9 but A4:2 ... in bar 13
        // (after G4:1). The thumb hops from root to root, the A4/A5 octave of bar 17 included.
        const int unit = Eighth;
        var notes = new List<Note>();
        long bar = 0;
        void Arpeggio(int root, int third, int fifth)
        {
            notes.AddRange([N(root, bar, 2 * unit - 5), N(third, bar + 2 * unit, 3 * unit - 5), N(fifth, bar + 2 * unit, 3 * unit - 5),
                N(root, bar + 5 * unit, unit - 5), N(third, bar + 6 * unit, 2 * unit - 5), N(fifth, bar + 6 * unit, 2 * unit - 5),
                N(root, bar + 8 * unit, unit - 5)]);
            bar += 9 * unit;
        }

        void Chords(int root, int third, int fifth)
        {
            notes.AddRange([N(root, bar, 3 * unit - 5), N(third, bar + 3 * unit, 3 * unit - 5), N(fifth, bar + 3 * unit, 3 * unit - 5),
                N(third, bar + 6 * unit, 3 * unit - 5), N(fifth, bar + 6 * unit, 3 * unit - 5)]);
            bar += 9 * unit;
        }

        for (int loop = 0; loop < 2; loop++)
        {
            Arpeggio(69, 72, 76);
            Chords(64, 67, 71);
            Arpeggio(65, 69, 72);
            Arpeggio(67, 71, 74);
        }

        notes.AddRange([N(69, bar, 11 * unit), N(81, bar, 11 * unit)]);

        var fingers = Right(notes);

        int loopLength = (notes.Count - 2) / 2;
        Assert.True(fingers.Take(loopLength).SequenceEqual(fingers.Skip(loopLength).Take(loopLength)),
            $"Loops differ: [{string.Join(",", fingers)}].");
        Assert.Equal([1, 3, 5, 1, 3, 5, 1], fingers.Take(7));
        Assert.Equal([1, 5], fingers.TakeLast(2));
    }

    [Fact]
    public void Puts_every_root_of_the_ostinato_on_the_thumb_however_the_loop_is_entered()
    {
        // Love Story x Golden Brown, right hand: the A-E-F-G loop (one unit = 192 ticks) entered after broken
        // octaves (bars 48-49) and after itself (bars 12-13). Was A4:2 in bars 9/13 but A4:1 in bar 49,
        // and G4:2 ... G4:1 inside bar 12.
        const int unit = 192;
        var notes = new List<Note>();
        var roots = new List<int>();
        long bar = 0;
        void Root(int pitch, long at, long length)
        {
            roots.Add(notes.Count);
            notes.Add(N(pitch, at, length));
        }

        void Arpeggio(int root, int third, int fifth)
        {
            Root(root, bar, 2 * unit - 1);
            notes.AddRange([N(third, bar + 2 * unit, 3 * unit - 1), N(fifth, bar + 2 * unit, 3 * unit - 1)]);
            Root(root, bar + 5 * unit, unit - 1);
            notes.AddRange([N(third, bar + 6 * unit, 2 * unit - 1), N(fifth, bar + 6 * unit, 2 * unit - 1)]);
            Root(root, bar + 8 * unit, unit - 1);
            bar += 9 * unit;
        }

        void Chords(int root, int third, int fifth)
        {
            Root(root, bar, 3 * unit - 1);
            notes.AddRange([N(third, bar + 3 * unit, 3 * unit - 1), N(fifth, bar + 3 * unit, 3 * unit - 1),
                N(third, bar + 6 * unit, 3 * unit - 1), N(fifth, bar + 6 * unit, 3 * unit - 1)]);
            bar += 9 * unit;
        }

        foreach (int pitch in new[] { 95, 83, 95, 83, 95, 71 })
        {
            notes.Add(N(pitch, bar, unit + unit / 2 - 1));
            bar += unit + unit / 2;
        }

        int loopStart = notes.Count;
        for (int loop = 0; loop < 3; loop++)
        {
            Arpeggio(69, 72, 76);
            Chords(64, 67, 71);
            Arpeggio(65, 69, 72);
            Arpeggio(67, 71, 74);
        }

        var fingers = Right(notes);

        Assert.All(roots, i => Assert.True(fingers[i] == 1,
            $"Root {notes[i].NoteNumber} at {notes[i].Time} on {fingers[i]} in [{string.Join(",", fingers.Skip(loopStart))}]."));
    }

    [Fact]
    public void Starts_an_arpeggio_on_the_thumb_right_after_an_octave_that_ends_at_its_first_note()
    {
        // Love Story x Golden Brown, right hand bar 32: B4/B5 ends one tick before G4; was 3 1 3 1 2 4.
        var notes = new List<Note> { N(71, 0, 479), N(83, 0, 479) };
        notes.AddRange(new[] { 67, 71, 74, 79, 83, 86 }.Select((pitch, i) => N(pitch, 480 + i * 160, 159)));
        notes.Add(N(81, 1440, 1439));

        var fingers = Right(notes);

        // 1 2 3 1, then 2 3 / 2 4 / 3 5: one thumb pass, no second one.
        Assert.Equal([1, 2, 3, 1], fingers.Skip(2).Take(4));
        Assert.True(fingers[5] < fingers[6] && fingers[6] < fingers[7], $"[{string.Join(",", fingers)}]");
    }

    [Fact]
    public void Does_not_slide_one_finger_from_a_chord_into_the_next_key_written_legato()
    {
        // Sadness and Sorrow (Easy), right hand bars 47-50 as in the file (96 ticks per quarter). F#5 ends one tick
        // before D5: the dyad was let go, but the line is legato; was A4:1+F#5:4 -> D5:4.
        var notes = SadnessEasyRightBars47To50;
        int fSharp = notes.FindIndex(note => note.NoteNumber == 78 && note.Time == 960);

        var fingers = FingeringAssignments.Assign(notes, Enumerable.Repeat(true, notes.Count).ToList(),
            ticksPerQuarterNote: 96);

        Assert.NotEqual(fingers[fSharp], fingers[fSharp + 1]);
    }

    [Fact]
    public void Does_not_slide_the_thumb_from_a_dyad_into_the_next_key_written_legato()
    {
        // Sadness and Sorrow (Hard), left hand bars 9-14 as in the file (192 ticks per quarter). Bars 10 and 14
        // were C4:2+E4:1 -> D4:1 -> C4:2 -> E3:3 -> C3:5; E4 ends two ticks before D4.
        var notes = SadnessHardLeftBars9To14;

        var fingers = FingeringAssignments.Assign(notes, Enumerable.Repeat(false, notes.Count).ToList(),
            ticksPerQuarterNote: 192);

        foreach (long start in new long[] { 1056, 4128 })
        {
            int d4 = notes.FindIndex(note => note.NoteNumber == 62 && note.Time == start);
            Assert.NotEqual(fingers[d4 - 1], fingers[d4]);
        }
    }

    [Fact]
    public void Plays_a_first_inversion_arpeggio_without_passing_the_index_finger_over_a_fourth()
    {
        // Sadness and Sorrow (Easy), right hand bar 50 (96 ticks per quarter scaled by 5): was 1 2 1 2 4. In the
        // piece the E minor chord that follows keeps 1 2 1 2 4 (G5 and B5 then stay on 2 and 4 into it).
        var notes = new List<Note> { N(67, 0, 595), N(71, 0, 595), N(76, 0, 595) };
        notes.AddRange(new[] { 67, 71, 76, 79, 83 }.Select((pitch, i) => N(pitch, 720 + i * 240, 235)));

        var fingers = Right(notes);

        // 1 2 4 1 2 / 1 2 3 1 2 / 1 2 4 1 3: the thumb passes once, under 3 or 4, never under 2 across a fourth.
        string where = $"[{string.Join(",", fingers)}]";
        Assert.True(fingers[3] == 1 && fingers[4] == 2 && fingers[5] is 3 or 4 && fingers[6] == 1 && fingers[7] is 2 or 3, where);
    }

    [Fact]
    public void Plays_broken_white_key_octaves_on_1_5_and_black_key_ones_alike()
    {
        // Love Story x Golden Brown, right hand bars 46-47: was B6:4 B5:1 x3, then A6:5 A5:1.
        // Entered from an E6/E7 octave that ends one tick before the first high key, as in bar 45.
        List<Note> Broken(int low) => new[] { N(88, 0, 479), N(100, 0, 479) }.Concat(Enumerable.Range(0, 3)
            .SelectMany(i => new[] { N(low + 12, 480 + i * 480, 287), N(low, 480 + i * 480 + 288, 191) })).ToList();

        var white = Right(Broken(83));
        var black = Right(Broken(82));

        Assert.All([2, 4, 6], i => Assert.Equal(5, white[i]));
        Assert.All([3, 5, 7], i => Assert.Equal(1, white[i]));
        Assert.Single(new[] { 2, 4, 6 }.Select(i => black[i]).Distinct());
        Assert.Contains(black[2], new[] { 4, 5 });
    }

    [Fact]
    public void Plays_the_real_bar_50_cadence_without_one_finger_on_two_legato_keys()
    {
        // Children (Long), left hand bars 34-51 as in the file: the cadence of bar 34 comes back in bar 50, where
        // F5 is doubled and held over bars 49-50 and D#5 is doubled and repeated. Bar 50 was G#4:3 C5:3 D#5:2.
        var notes = ChildrenLeftBars34To51;
        int lastC5 = notes.FindLastIndex(note => note.NoteNumber == 72);

        var fingers = FingeringAssignments.Assign(notes, Enumerable.Repeat(false, notes.Count).ToList(),
            ticksPerQuarterNote: 120);

        Assert.Equal(68, notes[lastC5 - 1].NoteNumber);
        Assert.NotEqual(fingers[lastC5 - 1], fingers[lastC5]);
    }

    [Fact]
    public void Keeps_the_last_cell_of_a_left_hand_16th_loop_on_4_3_2_before_a_long_note()
    {
        // Children (Long), left hand bar 50 (120 ticks per quarter scaled by 4): was G4:4 G#4:3 C5:3, D#5:2.
        // The loop runs six cells (bars 49-50) before the long D#5.
        var notes = new List<Note>();
        for (int cell = 0; cell < 6; cell++)
        {
            long t = cell * 480;
            notes.AddRange([N(65, t, 120), N(77, t, cell == 0 ? 2880 : 480), N(67, t + 112, 120), N(68, t + 240, 120),
                N(72, t + 360, 120)]);
        }

        notes.Add(N(75, 3600, 3120));

        var fingers = Left(notes);

        Assert.Equal([4, 3, 2], fingers.Skip(27).Take(3));
        Assert.Equal(1, fingers[30]);
    }

    [Fact]
    public void Pins_the_fingering_of_real_excerpts_to_the_version()
    {
        // A cost change shows up here: when it changes this output on purpose, bump
        // FingeringAssignments.Version (saved suggestions are then redone) and add the new snapshot.
        var snapshots = new Dictionary<int, string>
        {
            [3] = "434512123451321|55421515421|123123412312345|543214321321321",
            [4] = "434512123451321|55421515421|123123412312345|543214321321321|13513511351351",
            [5] = "434512123451321|55421515421|123123412312345|543214321321321|13513511351351|15123135",
            [6] = "434512123451321|55421515421|123123412312345|543214321321321|13513511351351|15123135|" +
                  "1515151515123524123515312512413|51312551312135513131351522135221452211312515312135",
            [7] = "434512123451321|55421515421|123123412312345|543214321321321|13513511351351|15123135|" +
                  "1515151515123524123515312512413|51312551312135513131351522135221452211312515312135|" +
                  "54315431222222222333355555535555555555453434343434343122222222233333333133333333355432511432" +
                  "5143251432514325143251432222222",
        };

        Assert.True(snapshots.ContainsKey(FingeringAssignments.Version),
            $"No snapshot for version {FingeringAssignments.Version}; output: {Snapshot()}");
        Assert.Equal(snapshots[FingeringAssignments.Version], Snapshot());
        Assert.Equal(snapshots.Count, snapshots.Values.Distinct().Count());
    }

    private static string Snapshot()
    {
        int[] pitches = [79, 78, 79, 81, 74, 76, 76, 78, 79, 81, 83, 76, 79, 78, 76];
        int[] starts = [0, 192, 240, 288, 336, 384, 1008, 1056, 1104, 1152, 1200, 1248, 1296, 1392, 1536];
        var chorus = pitches.Select((pitch, i) => N(pitch, starts[i] * 5, 47 * 5)).ToList();
        var bass = new List<Note>
        {
            N(36, 0, 235), N(55, 240, 235), N(60, 480, 235), N(64, 480, 235), N(67, 480, 235),
            N(38, 960, 235), N(50, 960, 235), N(57, 1200, 235), N(62, 1440, 235), N(66, 1440, 235), N(69, 1440, 235),
        };
        var scale = Line(60, 62, 64, 65, 67, 69, 71, 72, 74, 76, 77, 79, 81, 83, 84);
        var ostinato = new[] { (67, 71, 74), (69, 72, 76) }.SelectMany((chord, bar) => new[]
        {
            N(chord.Item1, bar * 1728, 383), N(chord.Item2, bar * 1728 + 384, 575), N(chord.Item3, bar * 1728 + 384, 575),
            N(chord.Item1, bar * 1728 + 960, 191), N(chord.Item2, bar * 1728 + 1152, 383), N(chord.Item3, bar * 1728 + 1152, 383),
            N(chord.Item1, bar * 1728 + 1536, 191),
        }).ToList();
        var arpeggio = new List<Note> { N(71, 0, 479), N(83, 0, 479) };
        arpeggio.AddRange(new[] { 67, 71, 74, 79, 83, 86 }.Select((pitch, i) => N(pitch, 480 + i * 160, 159)));
        return $"{string.Join("", Right(chorus))}|{string.Join("", Left(bass))}|{string.Join("", Right(scale))}|" +
               $"{string.Join("", Left(scale))}|{string.Join("", Right(ostinato))}|{string.Join("", Right(arpeggio))}" +
               $"|{Joined(SadnessEasyRightBars47To50, true, 96)}|{Joined(SadnessHardLeftBars9To14, false, 192)}" +
               $"|{Joined(ChildrenLeftBars34To51, false, 120)}";
    }

    private static string Joined(List<Note> notes, bool isRightHand, int ticksPerQuarterNote) => string.Join("",
        FingeringAssignments.Assign(notes, Enumerable.Repeat(isRightHand, notes.Count).ToList(),
            ticksPerQuarterNote: ticksPerQuarterNote));

    private static void AssertNoThumbOnBlack(List<Note> notes)
    {
        var fingers = Right(notes);
        int[] black = [1, 3, 6, 8, 10];
        Assert.All(Enumerable.Range(0, notes.Count).Where(i => black.Contains(notes[i].NoteNumber % 12)),
            i => Assert.True(fingers[i] != 1, $"Thumb on black key {notes[i].NoteNumber} in [{string.Join(",", fingers)}]."));
    }

    private static Note N(int pitch, long start, long length) => MidiBuilder.Note(pitch, start, length);

    /// <summary>Sadness and Sorrow (Easy), right hand bars 47-50, 96 ticks per quarter.</summary>
    private static readonly List<Note> SadnessEasyRightBars47To50 = Real((79, 0, 47), (91, 0, 47), (81, 48, 47), (93, 48, 47), (79, 96, 47), (91, 96, 47),
            (78, 144, 143), (90, 144, 143), (71, 288, 91), (83, 288, 91), (76, 384, 216), (81, 384, 216),
            (84, 384, 216), (88, 384, 216), (72, 672, 45), (76, 720, 45), (69, 768, 167), (72, 768, 167),
            (76, 768, 167), (81, 768, 167), (69, 960, 95), (78, 960, 95), (74, 1056, 91), (67, 1152, 119),
            (71, 1152, 119), (76, 1152, 119), (67, 1296, 47), (71, 1344, 47), (76, 1392, 47), (79, 1440, 47),
            (83, 1488, 45));

    /// <summary>Sadness and Sorrow (Hard), left hand bars 9-14, 192 ticks per quarter.</summary>
    private static readonly List<Note> SadnessHardLeftBars9To14 = Real((52, 0, 94), (59, 96, 94), (64, 192, 94), (67, 192, 94), (66, 288, 190), (59, 480, 256),
            (48, 768, 94), (55, 864, 94), (60, 960, 94), (64, 960, 94), (62, 1056, 160), (60, 1248, 94),
            (52, 1344, 94), (48, 1440, 94), (38, 1536, 94), (50, 1536, 94), (42, 1632, 94), (45, 1728, 94),
            (50, 1824, 94), (57, 1920, 94), (54, 2016, 94), (50, 2112, 94), (57, 2208, 94), (43, 2304, 94),
            (50, 2400, 94), (62, 2496, 94), (67, 2496, 94), (59, 2592, 94), (38, 2688, 94), (45, 2784, 94),
            (57, 2880, 94), (62, 2880, 94), (54, 2976, 94), (40, 3072, 94), (47, 3168, 94), (55, 3264, 94),
            (59, 3264, 94), (64, 3360, 190), (59, 3552, 94), (52, 3648, 94), (47, 3744, 94), (36, 3840, 94),
            (48, 3840, 94), (55, 3936, 94), (60, 4032, 94), (64, 4032, 94), (62, 4128, 190), (60, 4320, 94),
            (52, 4416, 94), (48, 4512, 94));

    /// <summary>Children (Long), left hand bars 34-51, 120 ticks per quarter (bar 34 starts at 0).</summary>
    private static readonly List<Note> ChildrenLeftBars34To51 = Real(
        (65, 0, 30), (67, 27, 30), (68, 59, 30), (72, 89, 30), (65, 120, 30), (67, 147, 30), (68, 179, 30),
        (72, 209, 30), (75, 419, 780), (75, 419, 60), (75, 539, 60), (75, 659, 60), (75, 779, 60),
        (75, 899, 60), (75, 1019, 60), (75, 1139, 60), (75, 1259, 60), (72, 1410, 30), (72, 1469, 30),
        (72, 1559, 120), (72, 1561, 60), (68, 1619, 300), (68, 1619, 60), (68, 1739, 60), (68, 1859, 60),
        (67, 1980, 180), (67, 2099, 120), (68, 2159, 120), (65, 2336, 780), (65, 2339, 60), (65, 2459, 60),
        (65, 2579, 60), (65, 2699, 60), (65, 2819, 60), (65, 2939, 60), (65, 3059, 60), (65, 3179, 60),
        (65, 3239, 30), (67, 3269, 30), (65, 3299, 60), (68, 3299, 30), (67, 3389, 30), (68, 3419, 30),
        (67, 3509, 30), (68, 3539, 30), (67, 3629, 30), (68, 3659, 30), (67, 3749, 30), (68, 3779, 30),
        (67, 3869, 30), (68, 3899, 30), (67, 3989, 30), (68, 4019, 30), (72, 4049, 30), (75, 4259, 780),
        (75, 4259, 60), (75, 4379, 60), (75, 4499, 60), (75, 4619, 60), (75, 4739, 60), (75, 4859, 60),
        (75, 4979, 60), (75, 5099, 60), (72, 5217, 780), (72, 5219, 60), (72, 5339, 60), (72, 5459, 60),
        (72, 5579, 60), (72, 5699, 60), (72, 5819, 60), (72, 5939, 60), (72, 6059, 60), (68, 6179, 60),
        (68, 6182, 780), (68, 6299, 60), (68, 6419, 60), (68, 6539, 60), (68, 6659, 60), (68, 6779, 60),
        (68, 6899, 60), (68, 7019, 60), (65, 7079, 30), (65, 7079, 60), (67, 7107, 30), (68, 7139, 30),
        (72, 7169, 30), (65, 7199, 30), (77, 7199, 720), (77, 7199, 120), (67, 7227, 30), (68, 7259, 30),
        (72, 7289, 30), (65, 7319, 30), (77, 7319, 120), (67, 7347, 30), (68, 7379, 30), (72, 7409, 30),
        (65, 7439, 30), (77, 7439, 120), (67, 7467, 30), (68, 7499, 30), (72, 7529, 30), (65, 7559, 30),
        (77, 7559, 120), (67, 7587, 30), (68, 7619, 30), (72, 7649, 30), (65, 7679, 30), (77, 7679, 120),
        (67, 7707, 30), (68, 7739, 30), (72, 7769, 30), (65, 7799, 30), (77, 7799, 120), (67, 7827, 30),
        (68, 7859, 30), (72, 7889, 30), (75, 8099, 780), (75, 8099, 60), (75, 8219, 60), (75, 8339, 60),
        (75, 8459, 60), (75, 8579, 60));

    /// <summary>Notes copied from a real file: (pitch, start, length) in that file's own ticks.</summary>
    private static List<Note> Real(params (int Pitch, long Start, long Length)[] notes) =>
        notes.Select(note => N(note.Pitch, note.Start, note.Length)).ToList();

    private static List<Note> Line(params int[] pitches) =>
        pitches.Select((pitch, i) => N(pitch, i * Tpq, Tpq)).ToList();

    private static List<int> Right(List<Note> notes) =>
        FingeringAssignments.Assign(notes, Enumerable.Repeat(true, notes.Count).ToList(), ticksPerQuarterNote: Tpq);

    private static List<int> Left(List<Note> notes) =>
        FingeringAssignments.Assign(notes, Enumerable.Repeat(false, notes.Count).ToList(), ticksPerQuarterNote: Tpq);
}
