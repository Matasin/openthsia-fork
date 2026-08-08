using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>
/// Where the beats of a piece fall, in seconds. Built once per file: a tempo map lookup per beat is
/// cheap in one pass and not something to do inside a frame.
/// </summary>
public static class BeatGrid
{
    /// <summary>
    /// Beats to a bar. Taken as four, the same assumption the section detector makes, because
    /// arrangements routinely carry a time signature that has nothing to do with how they are played.
    /// </summary>
    public const int BeatsPerBar = 4;

    /// <summary>Fallback beat length when a file has no usable tempo, at 120bpm.</summary>
    private const double DefaultBeatSeconds = 0.5;

    public static IReadOnlyList<double> Build(MidiFile midiFile, TempoMap tempoMap)
    {
        if (midiFile.TimeDivision is not TicksPerQuarterNoteTimeDivision division
            || division.TicksPerQuarterNote <= 0)
        {
            return [];
        }

        long lastTick = midiFile.GetTimedEvents().LastOrDefault()?.Time ?? 0;
        var beats = new List<double>();

        for (long tick = 0; tick <= lastTick; tick += division.TicksPerQuarterNote)
        {
            beats.Add(TimeConverter.ConvertTo<MetricTimeSpan>(tick, tempoMap).TotalSeconds);
        }

        return beats;
    }

    /// <summary>The last beat at or before <paramref name="seconds"/>, or -1 before the first one.</summary>
    public static int IndexAt(IReadOnlyList<double> beats, double seconds)
    {
        int low = 0;
        int high = beats.Count - 1;
        int found = -1;

        while (low <= high)
        {
            int middle = (low + high) / 2;
            if (beats[middle] <= seconds)
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return found;
    }

    /// <summary>How long a beat lasts around a point, which is what a count-in is paced by.</summary>
    public static double BeatSecondsAt(IReadOnlyList<double> beats, double seconds)
    {
        int index = Math.Max(0, IndexAt(beats, seconds));
        if (index + 1 >= beats.Count)
        {
            return index > 0 ? beats[index] - beats[index - 1] : DefaultBeatSeconds;
        }

        return beats[index + 1] - beats[index];
    }
}
