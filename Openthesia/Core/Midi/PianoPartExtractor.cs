using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>Restores the playable piano arrangement from a multitrack orchestral MIDI.</summary>
public static class PianoPartExtractor
{
    public static MidiFile Extract(MidiFile source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var pianoTracks = source.GetTrackChunks()
            .Where(IsNamedPianoPart)
            .ToList();

        if (pianoTracks.Count < 2)
        {
            throw new InvalidOperationException("The MIDI must contain at least two piano tracks.");
        }

        var extracted = new MidiFile(pianoTracks.Select(track => track.Clone()))
        {
            TimeDivision = source.TimeDivision,
        };

        foreach (var channelEvent in extracted.GetTrackChunks()
                     .SelectMany(track => track.Events)
                     .OfType<ChannelEvent>())
        {
            channelEvent.Channel = (FourBitNumber)0;
        }

        extracted.ReplaceTempoMap(source.GetTempoMap());
        return extracted;
    }

    private static bool IsNamedPianoPart(TrackChunk track)
    {
        if (!track.GetNotes().Any())
        {
            return false;
        }

        return track.Events
            .OfType<SequenceTrackNameEvent>()
            .Any(trackName => trackName.Text.Contains("piano", StringComparison.OrdinalIgnoreCase));
    }
}
