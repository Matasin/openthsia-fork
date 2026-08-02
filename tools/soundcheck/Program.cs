using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Multimedia;
using Openthesia.Core;
using Openthesia.Core.Midi;
using Openthesia.Core.SoundFonts;
using Openthesia.Enums;
using Openthesia.Settings;

// Verifies that a midi event reaches the synthesizer on its own channel, so a track keeps the
// instrument it was written for instead of everything coming out as the same patch.
var soundFont = args.Length > 0
    ? args[0]
    : "/Applications/Openthesia.app/Contents/MacOS/SoundFonts/GeneralUserGS.sf2";

CoreSettings.SetSoundEngine(SoundEngine.SoundFonts);
SoundFontPlayer.LoadSoundFont(soundFont);
var engine = MidiPlayer.SoundFontEngine;
engine.WaveOut.Stop(); // read the samples here instead of letting the output device consume them
Console.WriteLine($"SoundFont loaded: {Path.GetFileName(soundFont)}");

void Send(MidiEvent midiEvent) => IOHandle.OnEventReceived(null, new MidiEventReceivedEventArgs(midiEvent));

float[] Render(int channel, int? program, int note)
{
    engine.ResetChannels();
    if (program.HasValue)
        Send(new ProgramChangeEvent((SevenBitNumber)program.Value) { Channel = (FourBitNumber)channel });
    Send(new NoteOnEvent((SevenBitNumber)note, (SevenBitNumber)110) { Channel = (FourBitNumber)channel });

    var buffer = new float[44100 * 2]; // one second, stereo interleaved
    engine.MidiSampleProvider.Read(buffer, 0, buffer.Length);
    Send(new NoteOffEvent((SevenBitNumber)note, (SevenBitNumber)0) { Channel = (FourBitNumber)channel });
    return buffer;
}

static double Rms(float[] b) => Math.Sqrt(b.Sum(s => (double)s * s) / b.Length);

// Zero crossings are a cheap stand-in for brightness: a violin and a piano differ clearly.
static double ZeroCrossingRate(float[] b)
{
    int crossings = 0;
    for (int i = 2; i < b.Length; i += 2)
        if ((b[i] >= 0) != (b[i - 2] >= 0)) crossings++;
    return crossings / (b.Length / 2.0);
}

static double Difference(float[] a, float[] b)
{
    double scaleA = a.Max(Math.Abs), scaleB = b.Max(Math.Abs);
    if (scaleA == 0 || scaleB == 0) return 1;
    double sum = 0;
    for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] / scaleA - b[i] / scaleB);
    return sum / a.Length;
}

var cases = new (string Label, int Channel, int? Program, int Note)[]
{
    ("ch3 default (no program change)", 2, null, 60),
    ("ch3 program 40 Violin",           2, 40,   60),
    ("ch3 program 48 Strings",          2, 48,   60),
    ("ch1 program 0 Grand Piano",       0, 0,    60),
    ("ch10 drums (kick)",               9, null, 36),
};

var rendered = new Dictionary<string, float[]>();
foreach (var (label, channel, program, note) in cases)
{
    var buffer = Render(channel, program, note);
    rendered[label] = buffer;
    Console.WriteLine($"  {label,-34} rms={Rms(buffer):F5}  zcr={ZeroCrossingRate(buffer):F4}");
}

Console.WriteLine();
bool allAudible = rendered.Values.All(b => Rms(b) > 1e-4);
double pianoVsViolin = Difference(rendered["ch3 default (no program change)"], rendered["ch3 program 40 Violin"]);
double violinVsStrings = Difference(rendered["ch3 program 40 Violin"], rendered["ch3 program 48 Strings"]);

Console.WriteLine($"waveform difference, same channel + note, piano vs violin : {pianoVsViolin:F4}");
Console.WriteLine($"waveform difference, same channel + note, violin vs strings: {violinVsStrings:F4}");
Console.WriteLine();
Console.WriteLine(allAudible && pianoVsViolin > 0.05 && violinVsStrings > 0.05
    ? "CHANNEL ROUTING OK: program changes reach the synthesizer per channel, drums included"
    : "FAILED: channels are not routed independently");
