namespace Openthesia.Core.Platform;

/// <summary>
/// Directory listing that tolerates folders the process may not read.
/// macOS gates Desktop, Documents and Downloads behind TCC, and the browser and settings
/// screens scan those folders every frame — a denied folder must render as empty, not crash.
/// </summary>
public static class SafeDirectory
{
    /// <summary>
    /// How far down a scanned folder is followed. Piano files arrive nested — a folder per source,
    /// a folder per piece — and a top-level listing finds none of them. Four is deep enough for
    /// that and shallow enough not to walk an entire home directory.
    /// </summary>
    public const int DefaultDepth = 4;

    /// <summary>A scan that finds this many files has found the wrong folder, not a library.</summary>
    private const int MaximumFiles = 20000;

    /// <summary>
    /// Folders macOS puts behind the media-library consent prompt. Walking into one asks the player
    /// for access to Apple Music, which has nothing to do with finding a midi file.
    /// </summary>
    private static readonly string[] _mediaLibraries =
        ["Music", "iTunes", "Photos Library", "TV", "GarageBand", "Logic"];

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

    /// <summary>
    /// Files in a folder and in the folders under it, to a fixed depth. Walked a directory at a
    /// time rather than with AllDirectories: one folder the process cannot read would otherwise
    /// throw away the whole scan.
    /// </summary>
    public static List<string> GetFilesRecursive(string path, string searchPattern, int maxDepth = DefaultDepth)
    {
        var found = new List<string>();

        if (!Directory.Exists(path))
        {
            return found;
        }

        var queue = new Queue<(string Path, int Depth)>();
        queue.Enqueue((path, 0));

        while (queue.Count > 0 && found.Count < MaximumFiles)
        {
            var (folder, depth) = queue.Dequeue();
            found.AddRange(GetFiles(folder, searchPattern));

            if (depth >= maxDepth)
            {
                continue;
            }

            foreach (var child in GetDirectories(folder))
            {
                queue.Enqueue((child, depth + 1));
            }
        }

        return found;
    }

    /// <summary>
    /// Folders worth descending into: not hidden, not a symlink round in a circle, and not one of
    /// the bundles macOS presents as a single file.
    /// </summary>
    private static IEnumerable<string> GetDirectories(string path)
    {
        string[] children;

        try
        {
            children = Directory.GetDirectories(path);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return [];
        }

        return children.Where(child =>
        {
            var name = Path.GetFileName(child);

            if (name.StartsWith('.') || Path.GetExtension(child) != string.Empty)
            {
                return false;
            }

            if (_mediaLibraries.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }

            try
            {
                return new DirectoryInfo(child).LinkTarget == null;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                return false;
            }
        });
    }
}
