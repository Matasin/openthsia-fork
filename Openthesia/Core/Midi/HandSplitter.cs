using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>
/// Guesses which notes belong to the right hand so a file is usable without hand-editing it first.
/// Whatever it produces is only a starting point — edit mode still overrides it, and a saved
/// hands file always wins.
/// </summary>
public static class HandSplitter
{
    /// <summary>Two voices whose registers overlap this closely are not a hand separation.</summary>
    private const float MinimumMeanPitchGap = 4f;

    public static List<bool> Split(IReadOnlyList<Note> notes, IReadOnlyList<int> noteTracks)
    {
        var hands = Enumerable.Repeat(true, notes.Count).ToList();

        /* Muted channels are neither heard nor drawn, and letting drums or a bass line take part
           would drag the split away from the voices that are actually being played. */
        var audible = new List<int>();
        for (int i = 0; i < notes.Count; i++)
        {
            if (!MidiChannels.IsMuted(notes[i].Channel))
            {
                audible.Add(i);
            }
        }

        if (audible.Count == 0)
        {
            return hands;
        }

        var playedNotes = audible.Select(i => notes[i]).ToList();
        var playedTracks = noteTracks.Count == notes.Count
            ? audible.Select(i => noteTracks[i]).ToList()
            : [];

        var split = SplitByGroup(playedNotes, playedTracks)
                    ?? SplitByGroup(playedNotes, playedNotes.Select(note => (int)note.Channel).ToList())
                    ?? SplitByPitch(playedNotes);

        for (int i = 0; i < audible.Count; i++)
        {
            hands[audible[i]] = split[i];
        }

        return hands;
    }

    /// <summary>
    /// Piano files are usually written as two voices — one track or channel per hand.
    /// Only trust that when there are exactly two and their registers are far enough apart.
    /// </summary>
    private static List<bool>? SplitByGroup(IReadOnlyList<Note> notes, IReadOnlyList<int> groups)
    {
        if (groups.Count != notes.Count)
        {
            return null;
        }

        var meanPitch = new Dictionary<int, (long Sum, int Count)>();
        for (int i = 0; i < notes.Count; i++)
        {
            meanPitch.TryGetValue(groups[i], out var acc);
            meanPitch[groups[i]] = (acc.Sum + notes[i].NoteNumber, acc.Count + 1);
        }

        if (meanPitch.Count != 2)
        {
            return null;
        }

        var ordered = meanPitch
            .Select(entry => (Group: entry.Key, Mean: entry.Value.Sum / (float)entry.Value.Count))
            .OrderBy(entry => entry.Mean)
            .ToList();

        if (ordered[1].Mean - ordered[0].Mean < MinimumMeanPitchGap)
        {
            return null;
        }

        int rightGroup = ordered[1].Group;
        return groups.Select(group => group == rightGroup).ToList();
    }

    /// <summary>
    /// Falls back to splitting the register in two. The boundary is the midpoint between the two
    /// pitch clusters rather than a fixed middle C, so pieces written high or low still separate.
    /// </summary>
    private static List<bool> SplitByPitch(IReadOnlyList<Note> notes)
    {
        var pitches = notes.Select(note => (float)note.NoteNumber).ToList();
        float min = pitches.Min();
        float max = pitches.Max();

        if (max - min < MinimumMeanPitchGap)
        {
            return notes.Select(_ => true).ToList();
        }

        // 1D k-means with two centroids seeded at the extremes.
        float low = min;
        float high = max;
        for (int iteration = 0; iteration < 20; iteration++)
        {
            float lowSum = 0, highSum = 0;
            int lowCount = 0, highCount = 0;

            foreach (var pitch in pitches)
            {
                if (Math.Abs(pitch - low) <= Math.Abs(pitch - high))
                {
                    lowSum += pitch;
                    lowCount++;
                }
                else
                {
                    highSum += pitch;
                    highCount++;
                }
            }

            if (lowCount == 0 || highCount == 0)
            {
                break;
            }

            float newLow = lowSum / lowCount;
            float newHigh = highSum / highCount;

            if (Math.Abs(newLow - low) < 0.01f && Math.Abs(newHigh - high) < 0.01f)
            {
                low = newLow;
                high = newHigh;
                break;
            }

            low = newLow;
            high = newHigh;
        }

        float boundary = (low + high) / 2f;
        return pitches.Select(pitch => pitch >= boundary).ToList();
    }
}
