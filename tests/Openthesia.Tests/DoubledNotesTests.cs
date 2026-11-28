using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

/// <summary>
/// A file that writes one key twice at one moment draws two blocks on that key and asks practice
/// mode for it twice. These pin which copy survives.
/// </summary>
public class DoubledNotesTests
{
    private const long Beat = MidiBuilder.TicksPerQuarterNote;

    [Fact]
    public void Keeps_the_longer_of_two_copies_of_one_note()
    {
        var notes = new List<Note>
        {
            MidiBuilder.Note(48, 0, Beat / 4),
            MidiBuilder.Note(48, 0, Beat * 4),
            MidiBuilder.Note(52, 0, Beat),
        };

        Assert.Equal([1, 2], DoubledNotes.KeptIndices(notes));
    }

    [Fact]
    public void Keeps_the_same_key_struck_again_later()
    {
        var notes = new List<Note>
        {
            MidiBuilder.Note(60, 0, Beat),
            MidiBuilder.Note(60, Beat, Beat),
        };

        Assert.Equal([0, 1], DoubledNotes.KeptIndices(notes));
    }

    /// <summary>Two instruments playing the same note at the same moment are both heard.</summary>
    [Fact]
    public void Keeps_one_note_per_channel()
    {
        var notes = new List<Note>
        {
            MidiBuilder.Note(60, 0, Beat),
            MidiBuilder.Note(60, 0, Beat, channel: 1),
        };

        Assert.Equal([0, 1], DoubledNotes.KeptIndices(notes));
    }
}
