using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

public sealed record MidiChannelInfo(int Channel, string Name, int NoteCount);

/// <summary>
/// The channels the currently loaded file plays on, and which of them are silenced.
/// A midi file is rarely piano only — drums, bass and pads all end up on the same synth,
/// so being able to drop them is what makes an arbitrary file usable for practice.
/// </summary>
public static class MidiChannels
{
    private static readonly HashSet<int> _muted = new();

    public static IReadOnlyList<MidiChannelInfo> Channels { get; private set; } = [];

    public static bool HasMultipleChannels => Channels.Count > 1;

    public static bool IsMuted(int channel) => _muted.Contains(channel);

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
    }

    public static void Reset()
    {
        Channels = [];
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
}
