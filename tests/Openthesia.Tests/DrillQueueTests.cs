using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

public class DrillQueueTests : IDisposable
{
    private static readonly WeakSpot[] _spots =
    [
        new(1, 4, 0, 8, 6, 0.4f),
        new(9, 12, 16, 24, 4, 0.6f),
        new(17, 20, 32, 40, 2, 0.8f),
    ];

    public DrillQueueTests() => DrillQueue.Clear();

    public void Dispose() => DrillQueue.Clear();

    [Fact]
    public void Starts_on_the_worst_spot()
    {
        DrillQueue.Set(_spots);

        Assert.Equal(0, DrillQueue.Position);
        Assert.Equal(_spots[0], DrillQueue.Current);
    }

    /// <summary>
    /// Wrapping past the end would send the player back to a passage they just finished with no sign
    /// that the queue had run out.
    /// </summary>
    [Fact]
    public void Stops_at_either_end_rather_than_wrapping()
    {
        DrillQueue.Set(_spots);

        Assert.Equal(_spots[2], DrillQueue.Step(5));
        Assert.Equal(2, DrillQueue.Position);

        Assert.Equal(_spots[0], DrillQueue.Step(-5));
        Assert.Equal(0, DrillQueue.Position);
    }

    [Fact]
    public void An_empty_queue_is_not_active_and_has_nothing_to_step_to()
    {
        Assert.False(DrillQueue.IsActive);
        Assert.Null(DrillQueue.Current);
        Assert.Null(DrillQueue.Step(1));
    }

    [Fact]
    public void Setting_a_new_queue_starts_it_over()
    {
        DrillQueue.Set(_spots);
        DrillQueue.Step(2);
        DrillQueue.Set(_spots);

        Assert.Equal(0, DrillQueue.Position);
    }
}
