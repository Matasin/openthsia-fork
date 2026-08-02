using Openthesia.Core.Platform;

namespace Openthesia.Settings;

public static class MidiPathsManager
{
    public static List<string> MidiPaths { get; private set; } = new()
    {
        UserFolders.Documents,
        UserFolders.Downloads,
        UserFolders.Music,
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
