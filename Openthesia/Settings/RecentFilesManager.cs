namespace Openthesia.Settings;

public static class RecentFilesManager
{
    private const int MaxEntries = 12;

    private static readonly List<string> _recentFiles = new();

    public static IReadOnlyList<string> RecentFiles => _recentFiles;

    public static void Add(string filePath)
    {
        if (string.IsNullOrEmpty(filePath))
        {
            return;
        }

        string fullPath = Path.GetFullPath(filePath);

        _recentFiles.RemoveAll(path => string.Equals(path, fullPath, StringComparison.OrdinalIgnoreCase));
        _recentFiles.Insert(0, fullPath);

        if (_recentFiles.Count > MaxEntries)
        {
            _recentFiles.RemoveRange(MaxEntries, _recentFiles.Count - MaxEntries);
        }
    }

    public static void Remove(string filePath) => _recentFiles.Remove(filePath);

    public static void Clear() => _recentFiles.Clear();

    public static void LoadStoredFiles(List<string> filePaths)
    {
        if (filePaths == null)
        {
            return;
        }

        _recentFiles.Clear();
        _recentFiles.AddRange(filePaths.Where(File.Exists).Take(MaxEntries));
    }
}
