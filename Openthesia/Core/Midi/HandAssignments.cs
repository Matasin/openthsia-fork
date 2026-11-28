namespace Openthesia.Core.Midi;

/// <summary>Applies the automatic hand reading and its assisted accompaniment to the open file.</summary>
public static class HandAssignments
{
    public static void ApplyAutoSplit()
    {
        HandSplitResult split;
        do
        {
            split = HandSplitter.SplitPlayable(MidiFileData.Notes, MidiFileData.NoteTracks);
        } while (PedalHolds.TrimHandConflicts(MidiFileData.Notes, split.IsRightHand,
                     split.IsAssisted, MidiFileData.TempoMap) > 0);

        LeftRightData.S_IsRightNote = split.IsRightHand;
        MidiFileData.IsAssistedNote = split.IsAssisted;
        MidiFileData.RefreshRetriggeredNoteEnds();
        PracticePlan.Invalidate();

        // The suggestions belong to the split they were made for; a re-split (a part switched on or off)
        // would otherwise show the old hand's fingers or none at all.
        MidiEditing.GenerateAutoFingerings();
    }

    public static void ClearAssists()
    {
        MidiFileData.IsAssistedNote = Enumerable.Repeat(false, MidiFileData.Notes.Count).ToList();
        PracticePlan.Invalidate();
    }
}
