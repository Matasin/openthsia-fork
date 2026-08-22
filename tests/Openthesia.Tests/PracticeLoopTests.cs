using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

[Collection(MidiFileDataCollection.Name)]
public class PracticeLoopTests
{
    private const double Duration = 100;

    public PracticeLoopTests()
    {
        MidiFileData.SectionTimes = [20, 50, 80];
        PracticeLoop.Clear();
    }

    [Theory]
    [InlineData(0, 0, 20)]
    [InlineData(10, 0, 20)]
    [InlineData(20, 20, 50)]
    [InlineData(65, 50, 80)]
    [InlineData(95, 80, Duration)]
    public void Cuts_a_section_at_the_boundaries_either_side(double at, double start, double end)
    {
        Assert.Equal((start, end), PracticeLoop.SectionAt(at, Duration));
    }

    [Fact]
    public void Numbers_the_sections_from_one()
    {
        Assert.Equal((1, 4), PracticeLoop.SectionNumberAt(5));
        Assert.Equal((2, 4), PracticeLoop.SectionNumberAt(20));
        Assert.Equal((4, 4), PracticeLoop.SectionNumberAt(99));
    }

    /// <summary>
    /// Reaching back from part way through a section means the start of that section, the same way
    /// every other transport does it. Only from the top of a section does it step back a section.
    /// </summary>
    [Fact]
    public void Reaches_back_to_the_top_of_this_section_first()
    {
        Assert.Equal(50, PracticeLoop.PreviousSectionStart(65, Duration));
        Assert.Equal(20, PracticeLoop.PreviousSectionStart(50, Duration));
        Assert.Equal(0, PracticeLoop.PreviousSectionStart(20, Duration));
        Assert.Equal(0, PracticeLoop.PreviousSectionStart(0, Duration));
    }

    [Fact]
    public void Steps_on_to_the_next_section()
    {
        Assert.Equal(20, PracticeLoop.NextSectionStart(5, Duration));
        Assert.Equal(80, PracticeLoop.NextSectionStart(65, Duration));
        Assert.Equal(Duration, PracticeLoop.NextSectionStart(95, Duration));
    }

    [Fact]
    public void A_piece_with_no_sections_is_one_section()
    {
        MidiFileData.SectionTimes = [];

        Assert.Equal((0, Duration), PracticeLoop.SectionAt(40, Duration));
        Assert.Equal((1, 1), PracticeLoop.SectionNumberAt(40));
    }

    [Fact]
    public void Looping_takes_the_section_the_playhead_is_in()
    {
        PracticeLoop.LoopSectionAt(65, Duration);

        Assert.True(PracticeLoop.IsActive);
        Assert.Equal(50, PracticeLoop.StartSeconds);
        Assert.Equal(80, PracticeLoop.EndSeconds);
    }
}
