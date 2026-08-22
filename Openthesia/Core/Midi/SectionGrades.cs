namespace Openthesia.Core.Midi;

/// <summary>
/// How each section went last time it was played. The ribbon over the piece is coloured from this:
/// where yesterday was rough is where today should start, and that has to be visible before a note
/// is played rather than after the run.
/// </summary>
public static class SectionGrades
{
    private static readonly Dictionary<int, float> _accuracy = new();

    /// <summary>Grades the open piece from its whole history, oldest first, so the newest pass wins.</summary>
    public static void LoadFrom(IEnumerable<RunRecord> runs)
    {
        _accuracy.Clear();

        foreach (var run in runs)
        {
            Merge(_accuracy, run);
        }
    }

    /// <summary>
    /// Folds the run that just ended in. A drill covers four bars, so replacing the grades outright
    /// would wipe every section it did not touch.
    /// </summary>
    public static void Update(RunRecord run) => Merge(_accuracy, run);

    /// <summary>What a section of the open piece scored last pass, or null if it was never played.</summary>
    public static float? For(int sectionNumber) =>
        _accuracy.TryGetValue(sectionNumber, out float accuracy) ? accuracy : null;

    /// <summary>
    /// A piece's sections in order, from the runs alone. Drawing a ribbon for a piece in a list must
    /// not mean parsing the file.
    /// </summary>
    public static IReadOnlyList<float?> Ribbon(IEnumerable<RunRecord> runs)
    {
        var graded = new Dictionary<int, float>();

        foreach (var run in runs)
        {
            Merge(graded, run);
        }

        int sections = runs.SelectMany(run => run.Sections).Select(section => section.Index).DefaultIfEmpty(0).Max();

        return Enumerable.Range(1, sections)
            .Select(section => graded.TryGetValue(section, out float accuracy) ? accuracy : (float?)null)
            .ToList();
    }

    private static void Merge(Dictionary<int, float> into, RunRecord run)
    {
        foreach (var section in run.Sections.Where(s => s.TotalNotes >= PracticeGrade.MinimumNotesToJudge))
        {
            into[section.Index] = section.Accuracy;
        }
    }
}
