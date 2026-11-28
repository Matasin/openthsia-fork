using Openthesia.Ui;
using Xunit;

namespace Openthesia.Tests;

public class PlaybackNoteLayoutTests
{
    [Theory]
    [InlineData(false, 12f, 110f)]
    [InlineData(true, 10f, 108f)]
    public void Leaves_a_gap_at_the_retriggered_end(bool isRising, float expectedTop, float expectedBottom)
    {
        var bounds = PlaybackNoteLayout.WithRetriggerGap(10f, 110f, isRising, true);

        Assert.Equal(expectedTop, bounds.Top);
        Assert.Equal(expectedBottom, bounds.Bottom);
    }

    [Fact]
    public void Keeps_at_least_three_quarters_of_a_short_note()
    {
        var bounds = PlaybackNoteLayout.WithRetriggerGap(0f, 4f, false, true);

        Assert.Equal(1f, bounds.Top);
        Assert.Equal(4f, bounds.Bottom);
    }

    [Fact]
    public void Leaves_an_unrelated_note_unchanged()
    {
        var bounds = PlaybackNoteLayout.WithRetriggerGap(10f, 110f, false, false);

        Assert.Equal(10f, bounds.Top);
        Assert.Equal(110f, bounds.Bottom);
    }
}
