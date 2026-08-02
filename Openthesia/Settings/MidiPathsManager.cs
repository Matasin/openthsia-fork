using Openthesia.Core.Platform;

namespace Openthesia.Settings;

public static class MidiPathsManager
{
    /// <summary>
    /// Downloads only: it is where midi files are collected in practice, and it keeps the app from
    /// asking for the other folders macOS gates behind a consent prompt. Add more under Settings.
    /// </summary>
    public static List<string> MidiPaths { get; private set; } = new()
    {
        UserFolders.Downloads,
    };

    public static void LoadValidPaths(List<string> paths)
    {
        foreach (var folderPath in paths)
        {
            if (Directory.Exists(folderPath) && !MidiPaths.Contains(folderPath))
                MidiPaths.Add(folderPath);
        }
    }
}
