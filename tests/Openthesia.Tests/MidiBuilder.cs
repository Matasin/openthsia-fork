using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Tests;

/// <summary>Builds the small midi files the detector and splitter tests need.</summary>
internal static class MidiBuilder
{
    public const short TicksPerQuarterNote = 480;

    public static Note Note(int noteNumber, long time, long length = TicksPerQuarterNote, int channel = 0) =>
        new((SevenBitNumber)noteNumber, length, time) { Channel = (FourBitNumber)channel };

    /// <summary>A file whose notes carry the given tracks, so the splitter can read them as voices.</summary>
    public static MidiFile FileOf(params IEnumerable<Note>[] tracks)
    {
        var file = new MidiFile { TimeDivision = new TicksPerQuarterNoteTimeDivision(TicksPerQuarterNote) };

        foreach (var track in tracks)
        {
            var chunk = new TrackChunk();
            chunk.AddObjects(track);
            file.Chunks.Add(chunk);
        }

        return file;
    }
}
