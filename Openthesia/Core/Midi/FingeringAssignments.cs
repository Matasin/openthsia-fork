using Melanchall.DryWetMidi.Interaction;

namespace Openthesia.Core.Midi;

/// <summary>Creates a practical first-pass fingering for the notes one hand is asked to play.</summary>
public static class FingeringAssignments
{
    private const int MaxFinger = 5;
    private const int LargestStepInPosition = 2;

    private static readonly int[] DiatonicPitchClasses = [0, 0, 1, 1, 2, 3, 3, 4, 4, 5, 5, 6];

    public static List<int> Assign(IReadOnlyList<Note> notes, IReadOnlyList<bool> isRightHand,
        IReadOnlyList<bool>? isAssisted = null)
    {
        if (notes.Count != isRightHand.Count)
        {
            throw new ArgumentException("Every note needs a hand assignment.", nameof(isRightHand));
        }

        if (isAssisted != null && notes.Count != isAssisted.Count)
        {
            throw new ArgumentException("Every note needs an assisted-note assignment.", nameof(isAssisted));
        }

        var fingers = Enumerable.Repeat(0, notes.Count).ToList();

        AssignHand(notes, fingers, isRightHand, isAssisted, isRightHand: false);
        AssignHand(notes, fingers, isRightHand, isAssisted, isRightHand: true);

        return fingers;
    }

    private static void AssignHand(IReadOnlyList<Note> notes, List<int> fingers, IReadOnlyList<bool> hands,
        IReadOnlyList<bool>? isAssisted, bool isRightHand)
    {
        var events = Enumerable.Range(0, notes.Count)
            .Where(index => hands[index] == isRightHand && (isAssisted == null || !isAssisted[index]))
            .GroupBy(index => notes[index].Time)
            .OrderBy(group => group.Key)
            .Select(group => group.OrderBy(index => notes[index].NoteNumber).ToList())
            .ToList();

        for (int eventIndex = 0; eventIndex < events.Count;)
        {
            var chord = events[eventIndex];
            if (chord.Count > 1)
            {
                AssignChord(fingers, chord, isRightHand);
                eventIndex++;
                continue;
            }

            eventIndex = AssignPhrase(notes, fingers, events, eventIndex, isRightHand);
        }
    }

    private static int AssignPhrase(IReadOnlyList<Note> notes, List<int> fingers,
        IReadOnlyList<List<int>> events, int firstEventIndex, bool isRightHand)
    {
        var first = events[firstEventIndex];
        int direction = firstEventIndex + 1 < events.Count
            ? Direction(notes, first[0], events[firstEventIndex + 1][0])
            : 0;

        if (!CanStayInPosition(notes, first, firstEventIndex + 1 < events.Count ? events[firstEventIndex + 1] : [], direction))
        {
            fingers[first[0]] = 3;
            return firstEventIndex + 1;
        }

        int finger = FirstFinger(isRightHand, direction);
        fingers[first[0]] = finger;

        int eventIndex = firstEventIndex;
        while (eventIndex + 1 < events.Count)
        {
            var next = events[eventIndex + 1];
            if (!CanStayInPosition(notes, events[eventIndex], next, direction))
            {
                break;
            }

            int step = FingerStep(notes, events[eventIndex][0], next[0]);
            int nextFinger = finger + direction * (isRightHand ? step : -step);
            if (nextFinger is < 1 or > MaxFinger)
            {
                break;
            }

            fingers[next[0]] = nextFinger;
            finger = nextFinger;
            eventIndex++;
        }

        return eventIndex + 1;
    }

    private static bool CanStayInPosition(IReadOnlyList<Note> notes, IReadOnlyList<int> current,
        IReadOnlyList<int> next, int direction)
    {
        if (direction == 0 || current.Count != 1 || next.Count != 1)
        {
            return false;
        }

        int distance = FingerStep(notes, current[0], next[0]);
        return distance is > 0 and <= LargestStepInPosition && Direction(notes, current[0], next[0]) == direction;
    }

    private static void AssignChord(List<int> fingers, IReadOnlyList<int> chord, bool isRightHand)
    {
        if (chord.Count > MaxFinger)
        {
            return;
        }

        for (int rank = 0; rank < chord.Count; rank++)
        {
            int spread = chord.Count == 1 ? 2 : rank * (MaxFinger - 1) / (chord.Count - 1);
            fingers[chord[rank]] = isRightHand ? spread + 1 : MaxFinger - spread;
        }
    }

    private static int FirstFinger(bool isRightHand, int direction)
    {
        bool fingerMovesUp = (isRightHand && direction > 0) || (!isRightHand && direction < 0);
        return fingerMovesUp ? 1 : MaxFinger;
    }

    private static int Direction(IReadOnlyList<Note> notes, int currentIndex, int nextIndex)
    {
        int diatonicDistance = DiatonicPosition(notes[nextIndex]) - DiatonicPosition(notes[currentIndex]);
        return diatonicDistance != 0
            ? Math.Sign(diatonicDistance)
            : Math.Sign(notes[nextIndex].NoteNumber - notes[currentIndex].NoteNumber);
    }

    private static int FingerStep(IReadOnlyList<Note> notes, int currentIndex, int nextIndex)
    {
        int diatonicDistance = Math.Abs(DiatonicPosition(notes[nextIndex]) - DiatonicPosition(notes[currentIndex]));
        return diatonicDistance > 0 ? diatonicDistance : Math.Abs(notes[nextIndex].NoteNumber - notes[currentIndex].NoteNumber);
    }

    private static int DiatonicPosition(Note note)
    {
        int pitch = note.NoteNumber;
        return pitch / 12 * 7 + DiatonicPitchClasses[pitch % 12];
    }
}
