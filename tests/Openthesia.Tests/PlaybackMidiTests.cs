using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

public class PlaybackMidiTests
{
    private const long Beat = MidiBuilder.TicksPerQuarterNote;

    [Fact]
    public void Creates_a_playback_copy_with_one_strike_per_key_and_onset()
    {
        var source = MidiBuilder.FileOf([
            MidiBuilder.Note(48, 0, Beat / 4),
            MidiBuilder.Note(48, 0, Beat * 4),
            MidiBuilder.Note(52, 0, Beat),
        ]);

        var playback = PlaybackMidi.Create(source);

        Assert.Equal(3, source.GetNotes().Count());
        var playbackNotes = playback.GetNotes().OrderBy(note => note.NoteNumber).ToList();
        Assert.Equal(2, playbackNotes.Count);
        Assert.Equal(Beat * 4, playbackNotes[0].Length);
    }

    [Fact]
    public void Removes_duplicates_across_tracks_but_keeps_the_source_unchanged()
    {
        var source = MidiBuilder.FileOf(
            [MidiBuilder.Note(60, 0, Beat / 2)],
            [MidiBuilder.Note(60, 0, Beat * 2)]);

        var playback = PlaybackMidi.Create(source);

        Assert.Equal(2, source.GetNotes().Count());
        var kept = Assert.Single(playback.GetNotes());
        Assert.Equal(Beat * 2, kept.Length);
    }

    [Fact]
    public void Keeps_simultaneous_strikes_on_different_channels()
    {
        var source = MidiBuilder.FileOf([
            MidiBuilder.Note(60, 0, Beat),
            MidiBuilder.Note(60, 0, Beat, channel: 1),
        ]);

        var playback = PlaybackMidi.Create(source);

        Assert.Equal(2, playback.GetNotes().Count());
    }
}
