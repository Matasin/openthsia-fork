using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

public sealed record MidiChannelInfo(int Channel, string Name, int NoteCount);

/// <summary>
/// The channels the currently loaded file plays on, which are selected for practice, and which are
/// silenced.
/// A midi file is rarely piano only — drums, bass and pads all end up on the same synth,
/// so being able to drop them is what makes an arbitrary file usable for practice.
/// </summary>
public static class MidiChannels
{
    private static readonly HashSet<int> _muted = new();
    private static readonly HashSet<int> _practiceChannels = new();

    public static IReadOnlyList<MidiChannelInfo> Channels { get; private set; } = [];

    /// <summary>
    /// Parts the user is playing. Everything else in the file is backing: it is heard and drawn
    /// faintly, its notes are not coloured by hand and practice mode does not wait for them.
    /// </summary>
    public static int PracticeChannelsMask => _practiceChannels.Aggregate(0,
        (mask, channel) => mask | 1 << channel);

    public static bool IsPractice(int channel) => _practiceChannels.Contains(channel);

    public static void SetPractice(int channel, bool isPractice)
    {
        if (isPractice)
        {
            _practiceChannels.Add(channel);
            return;
        }

        _practiceChannels.Remove(channel);
    }

    public static bool HasMultipleChannels => Channels.Count > 1;

    public static bool IsMuted(int channel) => _muted.Contains(channel);

    /// <summary>A part selected for practice remains visible when its automatic music is muted.</summary>
    public static bool ShouldShowNotes(int channel) => IsPractice(channel) || !IsMuted(channel);

    public static int MutedCount => _muted.Count;

    public static void SetMuted(int channel, bool muted)
    {
        if (muted)
        {
            _muted.Add(channel);
        }
        else
        {
            _muted.Remove(channel);
        }
    }

    public static void UnmuteAll() => _muted.Clear();

    /// <summary>Keeps only the given channel audible. No-op when it is the only one.</summary>
    public static void Solo(int channel)
    {
        _muted.Clear();
        foreach (var info in Channels)
        {
            if (info.Channel != channel)
            {
                _muted.Add(info.Channel);
            }
        }
    }

    public static void Analyze(MidiFile midiFile, IEnumerable<Note> notes)
    {
        _muted.Clear();
        _practiceChannels.Clear();

        var counts = new Dictionary<int, int>();
        foreach (var note in notes)
        {
            counts.TryGetValue(note.Channel, out int count);
            counts[note.Channel] = count + 1;
        }

        // The first program change on a channel is what the listener actually hears at the start.
        var programs = new Dictionary<int, SevenBitNumber>();
        foreach (var programChange in midiFile.GetTimedEvents()
                     .Select(timedEvent => timedEvent.Event)
                     .OfType<ProgramChangeEvent>())
        {
            programs.TryAdd(programChange.Channel, programChange.ProgramNumber);
        }

        Channels = counts.Keys
            .OrderBy(channel => channel)
            .Select(channel => new MidiChannelInfo(channel, NameOf(channel, programs), counts[channel]))
            .ToList();

        /* Prefer the busiest piano for the audible default. A melodic part is still a better
           fallback than percussion when a file has no piano program. */
        var defaultAudibleChannel = Channels
            .OrderByDescending(info => PracticePriority(info.Channel, programs))
            .ThenByDescending(info => info.NoteCount)
            .FirstOrDefault();

        /* A piano score often places its hands on separate MIDI channels. They all belong to the
           player by default, while a score without piano metadata keeps the best melodic fallback. */
        foreach (var pianoChannel in Channels.Where(info => IsPianoChannel(info.Channel, programs)))
        {
            _practiceChannels.Add(pianoChannel.Channel);
        }

        if (_practiceChannels.Count == 0 && defaultAudibleChannel != null)
        {
            _practiceChannels.Add(defaultAudibleChannel.Channel);
        }

        /* Selecting notes does not mean the file should play them automatically. Keep its former
           single-part audio default; each channel can still be heard from the music column. */
        foreach (var info in Channels)
        {
            if (info.Channel != defaultAudibleChannel?.Channel)
            {
                _muted.Add(info.Channel);
            }
        }
    }

    public static void Reset()
    {
        Channels = [];
        _practiceChannels.Clear();
        _muted.Clear();
    }

    private static string NameOf(int channel, Dictionary<int, SevenBitNumber> programs)
    {
        if (channel == GeneralMidi.PercussionChannel)
        {
            return "Drums";
        }

        return programs.TryGetValue(channel, out var program)
            ? GeneralMidi.ProgramName(program)
            : "No instrument set";
    }

    private static int PracticePriority(int channel, IReadOnlyDictionary<int, SevenBitNumber> programs)
    {
        if (channel == GeneralMidi.PercussionChannel)
        {
            return 0;
        }

        return programs.TryGetValue(channel, out var program) && GeneralMidi.IsPianoProgram(program)
            ? 2
            : 1;
    }

    private static bool IsPianoChannel(int channel, IReadOnlyDictionary<int, SevenBitNumber> programs) =>
        channel != GeneralMidi.PercussionChannel && programs.TryGetValue(channel, out var program) &&
        GeneralMidi.IsPianoProgram(program);
}
