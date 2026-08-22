using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

/// <summary>
/// Structure read from repeats rather than from a bar sounding different to its neighbour. A stretch
/// that comes back later is what a player calls a section, and it is what novelty alone misses.
/// </summary>
public class SectionDetectorRepeatTests
{
    private const double BarSeconds = 2;
    private const int BeatsPerBar = 4;
    private const int BarsPerPart = 8;

    /// <summary>Bars of one shape, so a part is recognisable when it comes back.</summary>
    private static void AddPart(List<Note> notes, int fromBar, int bars, int root, int[] shape)
    {
        for (int bar = fromBar; bar < fromBar + bars; bar++)
        {
            for (int beat = 0; beat < BeatsPerBar; beat++)
            {
                long time = (bar * BeatsPerBar + beat) * MidiBuilder.TicksPerQuarterNote;
                notes.Add(MidiBuilder.Note(root + shape[(bar + beat) % shape.Length], time));
            }
        }
    }

    private static IReadOnlyList<double> DetectOn(List<Note> notes)
    {
        var file = MidiBuilder.FileOf(notes);
        return SectionDetector.Detect(file, notes, file.GetTempoMap());
    }

    [Fact]
    public void Cuts_a_piece_where_a_part_comes_back()
    {
        int[] a = [0, 4, 7, 12, 7, 4];
        int[] b = [2, 5, 9, 14, 9, 5];
        var notes = new List<Note>();

        AddPart(notes, 0, BarsPerPart, 60, a);
        AddPart(notes, BarsPerPart, BarsPerPart, 72, b);
        AddPart(notes, BarsPerPart * 2, BarsPerPart, 60, a);
        AddPart(notes, BarsPerPart * 3, BarsPerPart, 72, b);

        var boundaries = DetectOn(notes);

        // The part changes at bars 8, 16 and 24; every one of those should be found.
        foreach (int bar in new[] { BarsPerPart, BarsPerPart * 2, BarsPerPart * 3 })
        {
            Assert.Contains(boundaries, seconds => Math.Abs(seconds - bar * BarSeconds) <= BarSeconds);
        }
    }

    /// <summary>
    /// A ribbon of thirty slices is a barcode. Whatever the piece does, the cut has to stay coarse
    /// enough that a section is a thing a player can decide to play.
    /// </summary>
    [Fact]
    public void Never_cuts_a_piece_into_more_than_it_can_use()
    {
        int[] shape = [0, 3, 7, 10, 7, 3];
        var notes = new List<Note>();

        for (int part = 0; part < 20; part++)
        {
            AddPart(notes, part * BarsPerPart, BarsPerPart, 48 + part * 2, shape);
        }

        Assert.True(DetectOn(notes).Count <= 7);
    }

    [Fact]
    public void A_piece_that_only_repeats_itself_is_one_section()
    {
        var notes = new List<Note>();
        AddPart(notes, 0, 40, 60, [0, 4, 7, 4]);

        Assert.Empty(DetectOn(notes));
    }
}
