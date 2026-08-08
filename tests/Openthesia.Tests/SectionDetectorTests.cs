using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

public class SectionDetectorTests
{
    /// <summary>Four quarter notes to a bar, and the default tempo map is 120bpm, so a bar is two seconds.</summary>
    private const double BarSeconds = 2;

    private const int BeatsPerBar = 4;

    [Fact]
    public void Finds_the_bar_where_the_piece_changes_character()
    {
        const int barsPerSection = 20;
        var notes = new List<Note>();

        for (int bar = 0; bar < barsPerSection * 2; bar++)
        {
            // The second half moves an octave up and into a different set of pitch classes.
            int root = bar < barsPerSection ? 60 : 73;
            int[] shape = bar < barsPerSection ? [0, 4, 7, 4] : [0, 3, 6, 10];

            for (int beat = 0; beat < BeatsPerBar; beat++)
            {
                long time = (bar * BeatsPerBar + beat) * MidiBuilder.TicksPerQuarterNote;
                notes.Add(MidiBuilder.Note(root + shape[beat], time));
            }
        }

        var file = MidiBuilder.FileOf(notes);
        var boundaries = SectionDetector.Detect(file, notes, file.GetTempoMap());

        double changeAt = barsPerSection * BarSeconds;
        Assert.Contains(boundaries, seconds => Math.Abs(seconds - changeAt) <= BarSeconds * 2);
    }

    [Fact]
    public void Finds_nothing_in_a_piece_too_short_to_have_sections()
    {
        var notes = Enumerable.Range(0, 8)
            .Select(beat => MidiBuilder.Note(60 + beat % 5, beat * MidiBuilder.TicksPerQuarterNote))
            .ToList();

        var file = MidiBuilder.FileOf(notes);

        Assert.Empty(SectionDetector.Detect(file, notes, file.GetTempoMap()));
    }

    /// <summary>
    /// An ostinato scores the same novelty in every bar, so the mean and the deviation are both
    /// nought and a threshold built from them alone lets every bar through. Marks every six bars
    /// through a piece that never changes are worse than no marks at all.
    /// </summary>
    [Fact]
    public void Finds_nothing_in_a_piece_that_never_changes()
    {
        var notes = new List<Note>();
        for (int beat = 0; beat < 40 * BeatsPerBar; beat++)
        {
            notes.Add(MidiBuilder.Note(60 + beat % 4, beat * MidiBuilder.TicksPerQuarterNote));
        }

        var file = MidiBuilder.FileOf(notes);

        Assert.Empty(SectionDetector.Detect(file, notes, file.GetTempoMap()));
    }
}
