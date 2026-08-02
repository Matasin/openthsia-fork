using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Interaction;
using Melanchall.DryWetMidi.Multimedia;

Console.WriteLine($"RuntimeIdentifier: {System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier}");
Console.WriteLine($"Process arch     : {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");

var target = args.Length > 0
    ? args[0]
    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "openthesia-test.mid");

if (!File.Exists(target) || Environment.GetEnvironmentVariable("REGEN") == "1")
{
    // Two piano voices on separate tracks plus a bass and a drum track, so hand separation
    // and channel muting both have something real to work with.
    TrackChunk Voice(byte channel, byte program, int[] pitches, int step, int length, int repeats)
    {
        var chunk = new TrackChunk();
        using var manager = chunk.ManageTimedEvents();
        manager.Objects.Add(new TimedEvent(new ProgramChangeEvent((SevenBitNumber)program) { Channel = (FourBitNumber)channel }, 0));
        long time = 0;
        for (int r = 0; r < repeats; r++)
        {
            foreach (var pitch in pitches)
            {
                manager.Objects.Add(new TimedEvent(new NoteOnEvent((SevenBitNumber)pitch, (SevenBitNumber)90) { Channel = (FourBitNumber)channel }, time));
                manager.Objects.Add(new TimedEvent(new NoteOffEvent((SevenBitNumber)pitch, (SevenBitNumber)0) { Channel = (FourBitNumber)channel }, time + length));
                time += step;
            }
        }
        return chunk;
    }

    var file = new MidiFile(
        Voice(0, 0, [72, 74, 76, 77, 79, 81, 83, 84], 240, 220, 6),   // right hand melody
        Voice(1, 0, [48, 52, 55, 52], 480, 440, 6),                    // left hand accompaniment
        Voice(2, 33, [36, 36, 38, 36], 480, 300, 6),                   // bass guitar
        Voice(9, 0, [36, 42, 38, 42], 240, 120, 12));                  // drums
    file.ReplaceTempoMap(TempoMap.Create(new TicksPerQuarterNoteTimeDivision(480)));
    file.Write(target, true);
    Console.WriteLine($"Wrote test file: {target}");
}

var midi = MidiFile.Read(target);
var notes = midi.GetNotes().ToList();
Console.WriteLine($"MIDI READ OK     : {target}");
Console.WriteLine($"  format={midi.OriginalFormat} tracks={midi.GetTrackChunks().Count()} notes={notes.Count} duration={midi.GetDuration<MetricTimeSpan>()}");
foreach (var group in notes.GroupBy(n => (int)n.Channel).OrderBy(g => g.Key))
    Console.WriteLine($"  channel {group.Key + 1,2}: {group.Count(),4} notes, mean pitch {group.Average(n => (int)n.NoteNumber):0.0}");

Console.WriteLine();
Console.WriteLine("CoreMIDI input devices:");
foreach (var d in InputDevice.GetAll()) Console.WriteLine($"  - {d.Name}");
if (!InputDevice.GetAll().Any()) Console.WriteLine("  (none online)");
Console.WriteLine("CoreMIDI output devices:");
foreach (var d in OutputDevice.GetAll()) Console.WriteLine($"  - {d.Name}");
if (!OutputDevice.GetAll().Any()) Console.WriteLine("  (none online)");
