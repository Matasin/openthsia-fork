namespace Openthesia.Core.Platform;

/// <summary>
/// Features whose backing implementation only exists on one platform.
/// </summary>
public static class PlatformFeatures
{
    /// <summary>VST2 hosting loads Windows plugin DLLs through VST.NET's mixed-mode interop.</summary>
    public static bool VstPluginsSupported => OperatingSystem.IsWindows();

    /// <summary>ScreenRecorderLib is built on Windows Media Foundation.</summary>
    public static bool ScreenRecordingSupported => OperatingSystem.IsWindows();
}
