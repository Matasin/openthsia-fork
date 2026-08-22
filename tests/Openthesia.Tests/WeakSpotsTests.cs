using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

public class WeakSpotsTests
{
    /// <summary>Four beats to a bar at 120bpm: bar 1 starts at 0s, bar 2 at 2s, bar 3 at 4s.</summary>
    private static readonly double[] _beats = Enumerable.Range(0, 64).Select(beat => beat * 0.5).ToArray();

    private const double Duration = 32;

    private static RunRecord RunOf(params (int Bar, int Correct, int Wrong)[] bars) => new()
    {
        Bars = bars
            .Select(bar => new RunTally { Index = bar.Bar, Correct = bar.Correct, Wrong = bar.Wrong })
            .ToList(),
    };

    [Fact]
    public void Puts_the_least_accurate_bar_first()
    {
        var run = RunOf((2, 8, 2), (9, 2, 8), (5, 6, 4));

        var spots = WeakSpots.From(run, _beats, Duration);

        Assert.Equal([9, 5, 2], spots.Select(spot => spot.FirstBar));
    }

    [Fact]
    public void A_drill_covers_four_bars_from_the_one_that_went_wrong()
    {
        var spots = WeakSpots.From(RunOf((3, 1, 9)), _beats, Duration);

        var spot = Assert.Single(spots);
        Assert.Equal(3, spot.FirstBar);
        Assert.Equal(6, spot.LastBar);
        Assert.Equal(4, spot.StartSeconds, precision: 6);
        Assert.Equal(12, spot.EndSeconds, precision: 6);
    }

    /// <summary>
    /// Two bad bars a beat apart are one hard passage, not two drills. Listing both would send the
    /// player through the same music twice.
    /// </summary>
    [Fact]
    public void Folds_a_neighbouring_bad_bar_into_the_drill_it_already_falls_in()
    {
        var spots = WeakSpots.From(RunOf((4, 1, 9), (6, 2, 8)), _beats, Duration);

        Assert.Equal([4], spots.Select(spot => spot.FirstBar));
    }

    [Fact]
    public void Ignores_a_bar_that_went_well_enough()
    {
        var spots = WeakSpots.From(RunOf((2, 20, 0), (3, 39, 1)), _beats, Duration);

        Assert.Empty(spots);
    }

    /// <summary>One slip in two notes is bad luck, not a passage that needs work.</summary>
    [Fact]
    public void Ignores_a_bar_with_too_few_notes_to_judge()
    {
        var spots = WeakSpots.From(RunOf((2, 0, 1)), _beats, Duration);

        Assert.Empty(spots);
    }

    [Fact]
    public void A_drill_running_past_the_end_stops_at_the_end()
    {
        var spots = WeakSpots.From(RunOf((15, 1, 9)), _beats, Duration);

        Assert.Equal(Duration, Assert.Single(spots).EndSeconds, precision: 6);
    }

    [Fact]
    public void Returns_no_more_than_it_was_asked_for()
    {
        var run = RunOf((1, 1, 9), (6, 1, 9), (11, 1, 9), (16, 1, 9));

        Assert.Equal(2, WeakSpots.From(run, _beats, Duration, limit: 2).Count);
    }
}
