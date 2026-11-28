using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

public class PianoPartExtractorTests
{
    [Fact]
    public void Keeps_only_named_piano_parts_on_one_channel_without_mutating_the_source()
    {
        var conductor = new TrackChunk(new SetTempoEvent(1_000_000));
        var right = Track("piano md", MidiBuilder.Note(76, 0));
        var left = Track("piano mg", MidiBuilder.Note(48, 0, channel: 1));
        var violins = Track("violons 1", MidiBuilder.Note(67, 0, channel: 2));
        var source = new MidiFile(conductor, right, left, violins)
        {
            TimeDivision = new TicksPerQuarterNoteTimeDivision(MidiBuilder.TicksPerQuarterNote),
        };

        var extracted = PianoPartExtractor.Extract(source);

        var tracks = extracted.GetTrackChunks().ToList();
        Assert.Equal(2, tracks.Count);
        Assert.Equal(["piano md", "piano mg"], tracks.Select(TrackName));
        Assert.Equal([48, 76], extracted.GetNotes().Select(note => (int)note.NoteNumber).Order().ToArray());
        Assert.All(extracted.GetNotes(), note => Assert.Equal((FourBitNumber)0, note.Channel));
        Assert.Equal(
            TimeConverter.ConvertTo<MetricTimeSpan>(MidiBuilder.TicksPerQuarterNote, source.GetTempoMap()),
            TimeConverter.ConvertTo<MetricTimeSpan>(MidiBuilder.TicksPerQuarterNote, extracted.GetTempoMap()));

        Assert.Equal((FourBitNumber)1, Assert.Single(left.GetNotes()).Channel);
        Assert.Single(violins.GetNotes());
    }

    [Fact]
    public void Rejects_a_file_without_two_named_piano_parts()
    {
        var source = new MidiFile(Track("piano", MidiBuilder.Note(60, 0)));

        var error = Assert.Throws<InvalidOperationException>(() => PianoPartExtractor.Extract(source));

        Assert.Contains("two piano tracks", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static TrackChunk Track(string name, Note note)
    {
        var chunk = new TrackChunk(new SequenceTrackNameEvent(name));
        chunk.AddObjects([note]);
        return chunk;
    }

    private static string TrackName(TrackChunk track) =>
        track.Events.OfType<SequenceTrackNameEvent>().First().Text;
}
