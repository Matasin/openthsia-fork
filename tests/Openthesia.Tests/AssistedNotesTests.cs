using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

[Collection(MidiFileDataCollection.Name)]
public class AssistedNotesTests
{
    [Fact]
    public void Assists_an_unplayable_chord_across_selected_piano_channels()
    {
        MidiChannels.Reset();
        MidiChannels.SetPractice(0, true);
        MidiChannels.SetPractice(1, true);
        MidiChannels.SetPractice(2, true);

        var notes = new List<Note>
        {
            MidiBuilder.Note(36, 0, channel: 0),
            MidiBuilder.Note(48, 0, channel: 0),
            MidiBuilder.Note(60, 0, channel: 1),
            MidiBuilder.Note(72, 0, channel: 1),
            MidiBuilder.Note(84, 0, channel: 2),
            MidiBuilder.Note(96, 0, channel: 2),
        };

        Assert.Equal([false, false, true, true, false, false], AssistedNotes.Find(notes));
    }
}
