namespace Openthesia.Core.Platform;

/// <summary>
/// Directory listing that tolerates folders the process may not read.
/// macOS gates Desktop, Documents and Downloads behind TCC, and the browser and settings
/// screens scan those folders every frame — a denied folder must render as empty, not crash.
/// </summary>
public static class SafeDirectory
{
    public static string[] GetFiles(string path, string searchPattern = "*")
    {
        try
        {
            return Directory.GetFiles(path, searchPattern);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return [];
        }
    }
}
