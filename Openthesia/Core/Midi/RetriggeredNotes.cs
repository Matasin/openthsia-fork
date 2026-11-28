using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>Finds visual note ends that are immediately followed by another strike of the key.</summary>
public static class RetriggeredNotes
{
    public static List<int> EndsBeforeNextStrike(IReadOnlyList<Note> notes)
    {
        var result = new List<int>();

        foreach (var key in Enumerable.Range(0, notes.Count)
                     .GroupBy(index => (notes[index].Channel, notes[index].NoteNumber)))
        {
            var ordered = key.OrderBy(index => notes[index].Time).ToList();
            for (int index = 0; index < ordered.Count - 1; index++)
            {
                int current = ordered[index];
                int next = ordered[index + 1];
                if (notes[current].EndTime == notes[next].Time)
                {
                    result.Add(current);
                }
            }
        }

        result.Sort();
        return result;
    }
}
