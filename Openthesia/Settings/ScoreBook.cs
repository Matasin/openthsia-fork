using Newtonsoft.Json;
using Openthesia.Core;
using Openthesia.Core.Platform;

namespace Openthesia.Settings;

public sealed class SongScore
{
    public float BestAccuracy;
    public int Attempts;
    public int FewestWrongNotes = int.MaxValue;
}

/// <summary>
/// Best run per file. Practising the same piece over days is the point of the app, and without a
/// record of it every session starts from nothing.
/// </summary>
public static class ScoreBook
{
    /// <summary>A handful of notes is a false start, not an attempt.</summary>
    private const int MinimumNotesForAttempt = 8;

    private static readonly Dictionary<string, SongScore> _scores = new(StringComparer.OrdinalIgnoreCase);

    private static string ScoresPath =>
        Path.Combine(UserFolders.ApplicationData, "Openthesia", "Scores.json");

    public static SongScore? Best(string fileName) =>
        string.IsNullOrEmpty(fileName) ? null : _scores.GetValueOrDefault(fileName);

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

            foreach (var (fileName, score) in stored)
            {
                _scores[fileName] = score;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // A damaged score file is not worth interrupting practice for.
        }
    }

    /// <summary>Records the run that just ended, keeping only the best figures.</summary>
    public static void RecordRun(string fileName, int correctNotes, int wrongNotes)
    {
        int total = correctNotes + wrongNotes;
        if (string.IsNullOrEmpty(fileName) || total < MinimumNotesForAttempt)
        {
            return;
        }

        if (!_scores.TryGetValue(fileName, out var score))
        {
            _scores[fileName] = score = new SongScore();
        }

        score.Attempts++;
        score.BestAccuracy = Math.Max(score.BestAccuracy, correctNotes / (float)total);
        score.FewestWrongNotes = Math.Min(score.FewestWrongNotes, wrongNotes);

        Save();
    }

    public static void Forget(string fileName)
    {
        if (_scores.Remove(fileName))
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
