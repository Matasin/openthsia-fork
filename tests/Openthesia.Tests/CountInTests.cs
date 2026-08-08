using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

public class CountInTests
{
    private const double Beat = 0.5;

    public CountInTests() => CountIn.Cancel();

    [Fact]
    public void Counts_a_bar_and_then_lets_the_piece_go()
    {
        CountIn.Begin(Beat);
        Assert.True(CountIn.IsCounting);

        // A bar of four, then the beat the piece starts on has to come round as well.
        for (int beat = 1; beat <= BeatGrid.BeatsPerBar; beat++)
        {
            CountIn.Advance(0);
            Assert.Equal(beat, CountIn.BeatNumber);
            Assert.True(CountIn.IsCounting);
            CountIn.Advance(Beat);
        }

        Assert.False(CountIn.IsCounting);
    }

    [Fact]
    public void Does_not_run_ahead_of_the_beat()
    {
        CountIn.Begin(Beat);
        CountIn.Advance(0);

        CountIn.Advance(Beat / 4);
        Assert.Equal(1, CountIn.BeatNumber);

        CountIn.Advance(Beat);
        Assert.Equal(2, CountIn.BeatNumber);
    }

    [Fact]
    public void Cancelling_stops_the_count_at_once()
    {
        CountIn.Begin(Beat);
        CountIn.Cancel();

        Assert.False(CountIn.IsCounting);
    }
}
