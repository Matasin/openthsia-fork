using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>Builds the independent MIDI copy used by the audio player.</summary>
public static class PlaybackMidi
{
    public static MidiFile Create(MidiFile source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var playback = new MidiFile(source.Chunks.Select(chunk => chunk.Clone()))
        {
            TimeDivision = source.TimeDivision,
        };

        var notes = playback.GetTrackChunks()
            .SelectMany(chunk => chunk.GetNotes())
            .OrderBy(note => note.Time)
            .ThenBy(note => note.NoteNumber)
            .ToList();
        var kept = DoubledNotes.KeptIndices(notes).ToHashSet();
        var removals = notes
            .Select((note, index) => (note, index))
            .Where(entry => !kept.Contains(entry.index))
            .GroupBy(entry => NoteIdentity.From(entry.note))
            .ToDictionary(group => group.Key, group => group.Count());

        if (removals.Count == 0)
        {
            return playback;
        }

        playback.RemoveNotes(note => ShouldRemove(note, removals));
        return playback;
    }

    private static bool ShouldRemove(Note note, Dictionary<NoteIdentity, int> removals)
    {
        var identity = NoteIdentity.From(note);
        if (!removals.TryGetValue(identity, out int remaining) || remaining == 0)
        {
            return false;
        }

        removals[identity] = remaining - 1;
        return true;
    }

    private readonly record struct NoteIdentity(
        int Channel,
        int NoteNumber,
        long Time,
        long Length,
        int Velocity,
        int OffVelocity)
    {
        public static NoteIdentity From(Note note) => new(
            note.Channel,
            note.NoteNumber,
            note.Time,
            note.Length,
            note.Velocity,
            note.OffVelocity);
    }
}
