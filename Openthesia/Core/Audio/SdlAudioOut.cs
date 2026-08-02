#if OT_MACOS
using System.Runtime.InteropServices;
using NAudio.Wave;
using Openthesia.Core.Platform;

namespace Openthesia.Core.Audio;

/// <summary>
/// NAudio output device backed by SDL2's queued audio API. NAudio only ships Windows
/// backends (WinMM / WASAPI / ASIO), so macOS needs its own <see cref="IWavePlayer"/>.
/// A feeder thread keeps roughly <see cref="DesiredLatency"/> milliseconds of audio queued,
/// which avoids marshalling a callback onto SDL's realtime audio thread.
/// </summary>
public sealed class SdlAudioOut : IWavePlayer
{
    private const int MinLatencyMs = 15;

    private readonly object _lock = new();

    private uint _device;
    private IWaveProvider? _source;
    private byte[] _readBuffer = Array.Empty<byte>();
    private Thread? _feeder;
    private volatile bool _disposed;
    private volatile PlaybackState _state = PlaybackState.Stopped;
    private int _bytesPerMs;
    private float _volume = 1f;

    public SdlAudioOut(int desiredLatencyMs)
    {
        DesiredLatency = Math.Max(MinLatencyMs, desiredLatencyMs);
    }

    public int DesiredLatency { get; set; }

    public PlaybackState PlaybackState => _state;

    public WaveFormat OutputWaveFormat { get; private set; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);

    public event EventHandler<StoppedEventArgs>? PlaybackStopped;

    public float Volume
    {
        get => _volume;
        set => _volume = Math.Clamp(value, 0f, 1f);
    }

    public void Init(IWaveProvider waveProvider)
    {
        ArgumentNullException.ThrowIfNull(waveProvider);

        if (waveProvider.WaveFormat.Encoding != WaveFormatEncoding.IeeeFloat)
        {
            throw new NotSupportedException($"{nameof(SdlAudioOut)} only accepts 32 bit float audio.");
        }

        StopDevice();

        _source = waveProvider;
        OutputWaveFormat = waveProvider.WaveFormat;
        _bytesPerMs = Math.Max(1, OutputWaveFormat.AverageBytesPerSecond / 1000);

        OpenDevice();
    }

    public void Play()
    {
        if (_source == null || _device == 0)
        {
            return;
        }

        _state = PlaybackState.Playing;
        Sdl2Interop.PauseAudioDevice(_device, 0);
        StartFeeder();
    }

    public void Pause()
    {
        if (_state != PlaybackState.Playing)
        {
            return;
        }

        _state = PlaybackState.Paused;
        Sdl2Interop.PauseAudioDevice(_device, 1);
    }

    public void Stop()
    {
        if (_state == PlaybackState.Stopped)
        {
            return;
        }

        _state = PlaybackState.Stopped;

        if (_device != 0)
        {
            Sdl2Interop.PauseAudioDevice(_device, 1);
            Sdl2Interop.ClearQueuedAudio(_device);
        }

        PlaybackStopped?.Invoke(this, new StoppedEventArgs());
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopDevice();
    }

    private void OpenDevice()
    {
        if (Sdl2Interop.InitSubSystem(Sdl2Interop.InitAudio) != 0)
        {
            throw new InvalidOperationException($"SDL_InitSubSystem(SDL_INIT_AUDIO) failed: {Sdl2Interop.GetError()}");
        }

        var desired = new Sdl2Interop.AudioSpec
        {
            Freq = OutputWaveFormat.SampleRate,
            Format = Sdl2Interop.AudioFormatFloat32,
            Channels = (byte)OutputWaveFormat.Channels,
            Samples = 1024
        };

        _device = Sdl2Interop.OpenAudioDevice(IntPtr.Zero, 0, ref desired, out _, 0);
        if (_device == 0)
        {
            throw new InvalidOperationException($"SDL_OpenAudioDevice failed: {Sdl2Interop.GetError()}");
        }

        _readBuffer = new byte[_bytesPerMs * 20];
    }

    private void StopDevice()
    {
        _state = PlaybackState.Stopped;

        var feeder = _feeder;
        _feeder = null;
        feeder?.Join(500);

        lock (_lock)
        {
            if (_device != 0)
            {
                Sdl2Interop.PauseAudioDevice(_device, 1);
                Sdl2Interop.ClearQueuedAudio(_device);
                Sdl2Interop.CloseAudioDevice(_device);
                _device = 0;
            }
        }
    }

    private void StartFeeder()
    {
        if (_feeder != null)
        {
            return;
        }

        _feeder = new Thread(FeedLoop)
        {
            IsBackground = true,
            Name = "SDL audio feeder",
            Priority = ThreadPriority.AboveNormal
        };
        _feeder.Start();
    }

    private void FeedLoop()
    {
        while (!_disposed && _feeder == Thread.CurrentThread)
        {
            if (_state != PlaybackState.Playing)
            {
                Thread.Sleep(5);
                continue;
            }

            uint target = (uint)(DesiredLatency * _bytesPerMs);

            lock (_lock)
            {
                if (_device == 0 || _source == null)
                {
                    continue;
                }

                while (Sdl2Interop.GetQueuedAudioSize(_device) < target)
                {
                    int read = _source.Read(_readBuffer, 0, _readBuffer.Length);
                    if (read <= 0)
                    {
                        break;
                    }

                    ApplyVolume(_readBuffer, read);
                    Enqueue(_readBuffer, read);
                }
            }

            Thread.Sleep(2);
        }
    }

    private void ApplyVolume(byte[] buffer, int count)
    {
        if (_volume >= 1f)
        {
            return;
        }

        var samples = MemoryMarshal.Cast<byte, float>(buffer.AsSpan(0, count));
        for (int i = 0; i < samples.Length; i++)
        {
            samples[i] *= _volume;
        }
    }

    private void Enqueue(byte[] buffer, int count)
    {
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            Sdl2Interop.QueueAudio(_device, handle.AddrOfPinnedObject(), (uint)count);
        }
        finally
        {
            handle.Free();
        }
    }
}
#endif
