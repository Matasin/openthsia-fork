using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

public class BeatGridTests
{
    private static readonly double[] _beats = [0, 0.5, 1.0, 1.5, 2.0];

    [Theory]
    [InlineData(-1, -1)]
    [InlineData(0, 0)]
    [InlineData(0.4, 0)]
    [InlineData(0.5, 1)]
    [InlineData(1.9, 3)]
    [InlineData(50, 4)]
    public void Finds_the_last_beat_at_or_before_a_point(double seconds, int expected)
    {
        Assert.Equal(expected, BeatGrid.IndexAt(_beats, seconds));
    }

    [Fact]
    public void Finds_nothing_in_a_file_with_no_beats()
    {
        Assert.Equal(-1, BeatGrid.IndexAt([], 5));
    }

    [Fact]
    public void Reads_the_beat_length_around_a_point()
    {
        Assert.Equal(0.5, BeatGrid.BeatSecondsAt(_beats, 0.7), precision: 6);
    }

    [Fact]
    public void Falls_back_to_a_sensible_beat_when_a_file_has_none()
    {
        Assert.Equal(0.5, BeatGrid.BeatSecondsAt([], 0), precision: 6);
    }

    [Fact]
    public void Builds_a_beat_for_every_quarter_note()
    {
        var notes = Enumerable.Range(0, 8)
            .Select(beat => MidiBuilder.Note(60, beat * MidiBuilder.TicksPerQuarterNote))
            .ToList();
        var file = MidiBuilder.FileOf(notes);

        var beats = BeatGrid.Build(file, file.GetTempoMap());

        // 120bpm is the default tempo, so a quarter note is half a second.
        Assert.Equal(0, beats[0]);
        Assert.Equal(0.5, beats[1], precision: 6);
        Assert.Equal(4.0, beats[8], precision: 6);
    }
}
