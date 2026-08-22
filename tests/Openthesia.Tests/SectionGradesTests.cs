using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

public class SectionGradesTests : IDisposable
{
    public SectionGradesTests() => SectionGrades.LoadFrom([]);

    public void Dispose() => SectionGrades.LoadFrom([]);

    private static RunRecord RunOf(params (int Section, int Correct, int Wrong)[] sections) => new()
    {
        Sections = sections
            .Select(s => new RunTally { Index = s.Section, Correct = s.Correct, Wrong = s.Wrong })
            .ToList(),
    };

    [Fact]
    public void A_piece_never_played_has_no_grades()
    {
        Assert.Null(SectionGrades.For(1));
    }

    [Fact]
    public void The_newest_pass_of_a_section_wins()
    {
        SectionGrades.LoadFrom([RunOf((1, 5, 5)), RunOf((1, 19, 1))]);

        Assert.Equal(0.95f, SectionGrades.For(1)!.Value, precision: 4);
    }

    /// <summary>
    /// A drill covers four bars of one section. Grading from it alone would report every other
    /// section as never played, which is the opposite of what just happened.
    /// </summary>
    [Fact]
    public void A_drill_leaves_the_sections_it_did_not_touch_alone()
    {
        SectionGrades.LoadFrom([RunOf((1, 90, 10), (2, 95, 5))]);

        SectionGrades.Update(RunOf((2, 100, 0)));

        Assert.Equal(0.90f, SectionGrades.For(1)!.Value, precision: 4);
        Assert.Equal(1.00f, SectionGrades.For(2)!.Value, precision: 4);
    }

    [Fact]
    public void A_section_barely_touched_is_not_graded()
    {
        SectionGrades.LoadFrom([RunOf((1, 1, 1))]);

        Assert.Null(SectionGrades.For(1));
    }
}
