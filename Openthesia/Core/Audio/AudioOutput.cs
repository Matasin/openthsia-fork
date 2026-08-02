using NAudio.Wave;

namespace Openthesia.Core.Audio;

/// <summary>
/// Creates the platform's default (non ASIO) NAudio output device.
/// </summary>
public static class AudioOutput
{
    public static IWavePlayer Create(int desiredLatencyMs)
    {
#if OT_MACOS
        return new SdlAudioOut(desiredLatencyMs);
#else
        return new WaveOutEvent { DesiredLatency = desiredLatencyMs };
#endif
    }

    public static void SetLatency(IWavePlayer player, int desiredLatencyMs)
    {
        switch (player)
        {
#if OT_MACOS
            case SdlAudioOut sdl:
                sdl.DesiredLatency = desiredLatencyMs;
                break;
#else
            case WaveOutEvent waveOut:
                waveOut.DesiredLatency = desiredLatencyMs;
                break;
#endif
        }
    }
}
