namespace Openthesia.Core.Midi;

public static class PracticeGrade
{
    /// <summary>
    /// Above this a pass counts as clean. Below it the stretch is worth playing again. One threshold,
    /// so a bar on the chart and a section on the ribbon never disagree about the same playing.
    /// </summary>
    public const float CleanAccuracy = 0.95f;

    /// <summary>Too few notes to judge a stretch on. A single slip in three notes is not a weak spot.</summary>
    public const int MinimumNotesToJudge = 3;

    public static bool IsClean(float accuracy) => accuracy >= CleanAccuracy;
}
