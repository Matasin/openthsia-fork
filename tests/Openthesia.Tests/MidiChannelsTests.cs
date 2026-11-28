using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

[Collection(MidiFileDataCollection.Name)]
public class MidiChannelsTests
{
    [Fact]
    public void Selects_every_piano_channel_for_practice_by_default()
    {
        var midiFile = new MidiFile(
            Track(channel: 0, program: 0, notes: 2),
            Track(channel: 2, program: 0, notes: 3),
            Track(channel: GeneralMidi.PercussionChannel, program: 0, notes: 6));

        MidiChannels.Analyze(midiFile, midiFile.GetNotes());

        Assert.True(MidiChannels.IsPractice(0));
        Assert.True(MidiChannels.IsPractice(2));
        Assert.False(MidiChannels.IsPractice(GeneralMidi.PercussionChannel));
        Assert.False(MidiChannels.IsMuted(2));
        Assert.True(MidiChannels.IsMuted(0));
        Assert.True(MidiChannels.IsMuted(GeneralMidi.PercussionChannel));
    }

    [Fact]
    public void Keeps_practice_notes_visible_when_their_music_is_muted()
    {
        var midiFile = new MidiFile(Track(channel: 0, program: 0, notes: 2));

        MidiChannels.Analyze(midiFile, midiFile.GetNotes());
        MidiChannels.SetMuted(0, true);

        Assert.True(MidiChannels.IsPractice(0));
        Assert.True(MidiChannels.ShouldShowNotes(0));
    }

    [Fact]
    public void Prefers_a_melodic_channel_over_busier_drums_when_there_is_no_piano()
    {
        var midiFile = new MidiFile(
            Track(channel: 3, program: 35, notes: 3),
            Track(channel: GeneralMidi.PercussionChannel, program: 0, notes: 6));

        MidiChannels.Analyze(midiFile, midiFile.GetNotes());

        Assert.True(MidiChannels.IsPractice(3));
        Assert.False(MidiChannels.IsMuted(3));
        Assert.True(MidiChannels.IsMuted(GeneralMidi.PercussionChannel));
    }

    private static TrackChunk Track(int channel, int program, int notes)
    {
        var track = new TrackChunk(new ProgramChangeEvent((SevenBitNumber)program)
        {
            Channel = (FourBitNumber)channel,
        });
        track.AddObjects(Enumerable.Range(0, notes)
            .Select(index => MidiBuilder.Note(48 + index, index * 120, channel: channel)));
        return track;
    }
}
