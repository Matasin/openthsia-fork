using NAudio.Wave;
using Openthesia.Core.Audio;
using Openthesia.Core.Platform;

// SDL needs its video/event subsystem alive the way the app has it; audio-only init is enough here.
var sine = new Sine();
var output = AudioOutput.Create(75);
Console.WriteLine($"Output device type: {output.GetType().Name}");
output.Init(sine);
output.Play();
Console.WriteLine($"State after Play(): {output.PlaybackState}, format={output.OutputWaveFormat}");
Thread.Sleep(1500);
Console.WriteLine($"Samples pushed through the provider after 1.5 s: {sine.Rendered}");
AudioOutput.SetLatency(output, 120);
Thread.Sleep(300);
output.Stop();
output.Dispose();
Console.WriteLine(sine.Rendered > 44100 ? "AUDIO OK: SDL device opened and consumed audio in real time" : "AUDIO FAILED: no audio consumed");

class Sine : ISampleProvider
{
    private double _phase;
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
    public long Rendered;
    public int Read(float[] buffer, int offset, int count)
    {
        for (int i = 0; i < count; i += 2)
        {
            float s = (float)(Math.Sin(_phase) * 0.2);
            buffer[offset + i] = s;
            buffer[offset + i + 1] = s;
            _phase += 2 * Math.PI * 440.0 / 44100.0;
        }
        Rendered += count;
        return count;
    }
}
