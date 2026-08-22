using Newtonsoft.Json;
using Openthesia.Core;
using Openthesia.Core.Midi;
using Openthesia.Core.Platform;

namespace Openthesia.Settings;

public sealed class SongScore
{
    public float BestAccuracy;
    public int Attempts;
    public int FewestWrongNotes = int.MaxValue;

    /// <summary>Every attempt worth counting, oldest first.</summary>
    public List<RunRecord> Runs = [];
}

/// <summary>
/// Best run per file. Practising the same piece over days is the point of the app, and without a
/// record of it every session starts from nothing.
///
/// Keyed by the file's full path. Two arrangements of the same piece tend to be filed under the
/// same name, and keying by name alone had them sharing one record and one best.
/// </summary>
public static class ScoreBook
{
    /// <summary>A handful of notes is a false start, not an attempt.</summary>
    private const int MinimumNotesForAttempt = 8;

    /// <summary>
    /// Runs kept per piece. Months of daily practice fit, and the whole file is read at startup, so
    /// it cannot be left to grow without an end.
    /// </summary>
    private const int MaxRunsPerSong = 250;

    private static readonly Dictionary<string, SongScore> _scores = new(StringComparer.OrdinalIgnoreCase);

    private static string ScoresPath =>
        Path.Combine(UserFolders.ApplicationData, "Openthesia", "Scores.json");

    public static SongScore? Best(string filePath) =>
        string.IsNullOrEmpty(filePath) ? null : _scores.GetValueOrDefault(filePath);

    /// <summary>Every recorded attempt at a piece, oldest first.</summary>
    public static IReadOnlyList<RunRecord> RunsFor(string filePath) => Best(filePath)?.Runs ?? [];

    /// <summary>Every piece with a record, keyed by its full path.</summary>
    public static IReadOnlyDictionary<string, SongScore> All => _scores;

    public static void Load()
    {
        _scores.Clear();

        try
        {
            if (!File.Exists(ScoresPath))
            {
                return;
            }

            var stored = JsonConvert.DeserializeObject<Dictionary<string, SongScore>>(File.ReadAllText(ScoresPath));
            if (stored == null)
            {
                return;
            }

            foreach (var (filePath, score) in stored)
            {
                _scores[filePath] = score;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A damaged score file is not worth interrupting practice for.
        }
    }

    /// <summary>
    /// Records the run that just ended: the best figures, and the run itself. False when the run was
    /// too short to count, which is also when there is nothing worth showing the player.
    /// </summary>
    public static bool RecordRun(string filePath, RunRecord run)
    {
        if (string.IsNullOrEmpty(filePath) || run.TotalNotes < MinimumNotesForAttempt)
        {
            return false;
        }

        if (!_scores.TryGetValue(filePath, out var score))
        {
            _scores[filePath] = score = new SongScore();
        }

        score.Attempts++;
        score.BestAccuracy = Math.Max(score.BestAccuracy, run.Accuracy);
        score.FewestWrongNotes = Math.Min(score.FewestWrongNotes, run.Wrong);

        score.Runs.Add(run);
        if (score.Runs.Count > MaxRunsPerSong)
        {
            score.Runs.RemoveRange(0, score.Runs.Count - MaxRunsPerSong);
        }

        Save();
        return true;
    }

    public static void Forget(string filePath)
    {
        if (_scores.Remove(filePath))
        {
            Save();
        }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScoresPath)!);
            File.WriteAllText(ScoresPath, JsonConvert.SerializeObject(_scores, Formatting.Indented));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Losing a score is not worth an error dialog mid practice.
        }
    }
}
