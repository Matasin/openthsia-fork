namespace Openthesia.Core.Platform;

/// <summary>
/// Replacement for Syroot.Windows.IO.KnownFolders, which resolves Windows shell folders only.
/// </summary>
public static class UserFolders
{
    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static string Documents =>
        OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            : Path.Combine(Home, "Documents");

    public static string Downloads => Path.Combine(Home, "Downloads");

    public static string Music =>
        OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)
            : Path.Combine(Home, "Music");

    /// <summary>macOS keeps videos in ~/Movies, not ~/Videos.</summary>
    public static string Videos =>
        OperatingSystem.IsWindows()
            ? Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)
            : Path.Combine(Home, OperatingSystem.IsMacOS() ? "Movies" : "Videos");

    /// <summary>Per-user, roaming application data (%APPDATA% / ~/Library/Application Support).</summary>
    public static string ApplicationData =>
        OperatingSystem.IsMacOS()
            ? Path.Combine(Home, "Library", "Application Support")
            : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    /// <summary>
    /// Where the running program lives, which is where its bundled SoundFonts sit. The process path
    /// is unset for a single-file host with no extraction, so the working directory stands in.
    /// </summary>
    public static string AppDirectory =>
        Path.GetDirectoryName(Environment.ProcessPath) ?? Directory.GetCurrentDirectory();
}
