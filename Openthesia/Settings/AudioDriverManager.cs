using NAudio.Wave;
using Openthesia.Enums;

namespace Openthesia.Settings;

public static class AudioDriverManager
{
    /// <summary>ASIO is a Windows-only driver model; NAudio's AsioOut talks to the Windows registry.</summary>
    public static bool IsAsioSupported => OperatingSystem.IsWindows();

    public static string[] AsioDriverNames => IsAsioSupported ? AsioOut.GetDriverNames() : [];

    public static string SelectedAsioDriverName { get; private set; } = string.Empty;
    public static AudioDriverTypes AudioDriverType { get; private set; } = AudioDriverTypes.WaveOut;

    public static void SetAudioDriverType(AudioDriverTypes driverType)
    {
        if (driverType == AudioDriverTypes.ASIO && !IsAsioSupported)
        {
            return;
        }

        AudioDriverType = driverType;
    }

    public static void SetAsioDriverDevice(string deviceName)
    {
        if (!IsAsioSupported)
        {
            return;
        }

        var drivers = AsioDriverNames;
        if (drivers.Length > 0)
        {
            // on startup: if last device is still present select it
            if (drivers.Contains(deviceName))
            {
                SelectedAsioDriverName = deviceName;
            }
            // else select the first available
            else
                SelectedAsioDriverName = drivers[0];
        }
    }
}
