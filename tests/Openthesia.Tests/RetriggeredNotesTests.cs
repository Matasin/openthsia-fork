using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

public class RetriggeredNotesTests
{
    private const long Beat = MidiBuilder.TicksPerQuarterNote;

    [Fact]
    public void Marks_the_note_that_ends_at_the_next_strike_of_the_same_key()
    {
        var notes = new[]
        {
            MidiBuilder.Note(60, 0, Beat),
            MidiBuilder.Note(60, Beat, Beat),
            MidiBuilder.Note(64, Beat, Beat),
        };

        Assert.Equal([0], RetriggeredNotes.EndsBeforeNextStrike(notes));
    }

    [Fact]
    public void Does_not_join_the_same_pitch_across_channels()
    {
        var notes = new[]
        {
            MidiBuilder.Note(60, 0, Beat, channel: 0),
            MidiBuilder.Note(60, Beat, Beat, channel: 1),
        };

        Assert.Empty(RetriggeredNotes.EndsBeforeNextStrike(notes));
    }
}
