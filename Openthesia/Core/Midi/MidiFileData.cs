using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

public static class MidiFileData
{
    public static MidiFile MidiFile = null!;
    public static string FileName = "No midi file opened";
    public static string FilePath = string.Empty;
    public static TempoMap TempoMap = null!;
    public static IReadOnlyList<Note> Notes = [];

    /// <summary>
    /// Track chunk each entry of <see cref="Notes"/> came from, same indexing. Piano files usually
    /// carry one hand per track, which is the best hand-split hint a file offers.
    /// </summary>
    public static IReadOnlyList<int> NoteTracks = [];

    /// <summary>Seconds at which the piece changes character, for the marks on the progress bar.</summary>
    public static IReadOnlyList<double> SectionTimes = [];

    /// <summary>Seconds at which each beat falls, for the metronome and the count-in.</summary>
    public static IReadOnlyList<double> BeatTimes = [];

    public static void ReleaseMidiFile()
    {
        MidiFile = null!;
        FileName = "No midi file opened";
        FilePath = string.Empty;
        TempoMap = null!;
        Notes = [];
        NoteTracks = [];
        SectionTimes = [];
        BeatTimes = [];
        MidiChannels.Reset();
    }
}
