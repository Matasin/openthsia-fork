using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

/// <summary>
/// The run totals were never in doubt. What the breakdown has to get right is which section and
/// which bar a note is charged to, because that is what a drill is picked from.
/// </summary>
[Collection(MidiFileDataCollection.Name)]
public class PracticeStatsTests : IDisposable
{
    /// <summary>Four beats to a bar at 120bpm, so bar 1 is 0-2s, bar 2 is 2-4s, bar 3 is 4-6s.</summary>
    public PracticeStatsTests()
    {
        MidiFileData.BeatTimes = Enumerable.Range(0, 16).Select(beat => beat * 0.5).ToList();
        MidiFileData.SectionTimes = [4.0];
        PracticeStats.Reset();
    }

    public void Dispose()
    {
        MidiFileData.BeatTimes = [];
        MidiFileData.SectionTimes = [];
        PracticeStats.Reset();
    }

    [Fact]
    public void Charges_a_note_to_the_bar_it_was_due_in()
    {
        PracticeStats.Count(atSeconds: 0.1, correct: 1, wrong: 0);
        PracticeStats.Count(atSeconds: 2.4, correct: 0, wrong: 1);
        PracticeStats.Count(atSeconds: 2.9, correct: 1, wrong: 0);

        var run = PracticeStats.Snapshot();

        Assert.Equal([1, 2], run.Bars.Select(bar => bar.Index));
        Assert.Equal(1, run.Bars[0].Correct);
        Assert.Equal(1, run.Bars[1].Correct);
        Assert.Equal(1, run.Bars[1].Wrong);
    }

    [Fact]
    public void Charges_a_note_to_the_section_it_was_due_in()
    {
        PracticeStats.Count(atSeconds: 1.0, correct: 2, wrong: 0);
        PracticeStats.Count(atSeconds: 5.0, correct: 0, wrong: 3);

        var run = PracticeStats.Snapshot();

        Assert.Equal([1, 2], run.Sections.Select(section => section.Index));
        Assert.Equal(2, run.Sections[0].Correct);
        Assert.Equal(3, run.Sections[1].Wrong);
    }

    [Fact]
    public void Ignores_a_frame_where_nothing_was_played()
    {
        PracticeStats.Count(atSeconds: 1.0, correct: 0, wrong: 0);

        var run = PracticeStats.Snapshot();

        Assert.Empty(run.Bars);
        Assert.Empty(run.Sections);
    }

    /// <summary>A file with no beat grid still has to produce a run, not divide by nothing.</summary>
    [Fact]
    public void Puts_everything_in_the_first_bar_when_a_file_has_no_beats()
    {
        MidiFileData.BeatTimes = [];

        PracticeStats.Count(atSeconds: 30, correct: 1, wrong: 0);

        Assert.Equal(1, PracticeStats.Snapshot().Bars.Single().Index);
    }

    [Fact]
    public void Snapshot_does_not_move_once_the_next_run_starts()
    {
        PracticeStats.Count(atSeconds: 1.0, correct: 1, wrong: 0);
        var run = PracticeStats.Snapshot();

        PracticeStats.Reset();
        PracticeStats.Count(atSeconds: 1.0, correct: 5, wrong: 5);

        Assert.Equal(1, run.Correct);
        Assert.Equal(1, run.Bars.Single().Correct);
    }

    [Fact]
    public void Dates_the_run_from_the_moment_the_piece_was_asked_to_run()
    {
        Assert.Null(PracticeStats.StartedUtc);

        PracticeStats.AddPracticeTime(0.5);
        PracticeStats.AddPracticeTime(0.5);

        Assert.NotNull(PracticeStats.StartedUtc);
        Assert.Equal(1.0, PracticeStats.Snapshot().Seconds, precision: 6);
    }
}
