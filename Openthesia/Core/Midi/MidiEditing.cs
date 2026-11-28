using Melanchall.DryWetMidi.Core;
using System.Xml.Serialization;
using Openthesia.Core.Platform;

namespace Openthesia.Core.Midi;

public static class MidiEditing
{
    private static bool _hasUncommittedHandEdits;

    public static void SetRightHand(int noteIndex, bool isRightHand)
    {
        if (LeftRightData.S_IsRightNote[noteIndex] == isRightHand)
        {
            return;
        }

        LeftRightData.S_IsRightNote[noteIndex] = isRightHand;
        _hasUncommittedHandEdits = true;
    }

    /// <summary>
    /// Ends a hand edit (a click or a drag): the suggestions are redone for the new hands. Cheap when
    /// nothing changed, so a held click may commit every frame.
    /// </summary>
    public static void CommitHandEdits()
    {
        if (!_hasUncommittedHandEdits)
        {
            return;
        }

        GenerateAutoFingerings();
    }

    public static void SetFinger(int noteIndex, int finger)
    {
        EnsureFingers();
        LeftRightData.S_Fingers[noteIndex] = finger;

        // The suggestions around a written finger must lead into and out of it.
        GenerateAutoFingerings();
    }

    public static int GetFinger(int noteIndex)
    {
        if (noteIndex < 0 || noteIndex >= LeftRightData.S_Fingers.Count)
        {
            return 0;
        }

        int manualFinger = LeftRightData.S_Fingers[noteIndex];
        if (manualFinger > 0)
        {
            return manualFinger;
        }

        return noteIndex < LeftRightData.S_AutoFingers.Count ? LeftRightData.S_AutoFingers[noteIndex] : 0;
    }

    /// <summary>Fills in a first-pass fingering while leaving each hand-written value untouched.</summary>
    public static void GenerateAutoFingerings()
    {
        EnsureFingers();
        _hasUncommittedHandEdits = false;

        // Backing parts are not played by either hand; fingering them would drag the hands' chains apart.
        var isNotPlayed = MidiFileData.Notes
            .Select((note, index) => MidiFileData.IsAssisted(index) || !MidiChannels.IsPractice(note.Channel))
            .ToList();
        int ticksPerQuarterNote = MidiFileData.MidiFile.TimeDivision is TicksPerQuarterNoteTimeDivision division
            ? division.TicksPerQuarterNote
            : 0;
        LeftRightData.S_AutoFingers = FingeringAssignments.Assign(MidiFileData.Notes,
            LeftRightData.S_IsRightNote, isNotPlayed, ticksPerQuarterNote, LeftRightData.S_Fingers);
        LeftRightData.S_AutoFingersVersion = FingeringAssignments.Version;
    }

    /// <summary>Supplies suggestions as soon as a piece opens, without replacing saved suggestions.</summary>
    public static void EnsureAutoFingerings()
    {
        EnsureFingers();
        if (LeftRightData.S_AutoFingersVersion == FingeringAssignments.Version &&
            LeftRightData.S_AutoFingers.Any(finger => finger > 0))
        {
            return;
        }

        GenerateAutoFingerings();
    }

    /// <summary>Fingerings are optional, so their lists grow to match the file when first used.</summary>
    public static void EnsureFingers()
    {
        int expected = MidiFileData.Notes.Count;
        if (LeftRightData.S_Fingers.Count != expected)
        {
            LeftRightData.S_Fingers = Enumerable.Repeat(0, expected).ToList();
        }

        if (LeftRightData.S_AutoFingers.Count != expected)
        {
            LeftRightData.S_AutoFingers = Enumerable.Repeat(0, expected).ToList();
        }
    }

    private static string HandsDataFilePath =>
        Path.Combine(ProgramData.HandsDataPath, MidiFileData.FileName.Replace(".mid", string.Empty) + ".xml");

    public static bool HasSavedData() => File.Exists(HandsDataFilePath);

    public static void ReadData()
    {
        string filePath = HandsDataFilePath;
        if (!File.Exists(filePath))
        {
            LeftRightData.S_Fingers = Enumerable.Repeat(0, MidiFileData.Notes.Count).ToList();
            LeftRightData.S_AutoFingers = Enumerable.Repeat(0, MidiFileData.Notes.Count).ToList();
            LeftRightData.S_AutoFingersVersion = 0;
            return;
        }

        try
        {
            using (FileStream fileStream = new(filePath, FileMode.Open))
            {
                XmlSerializer xmlSerializer = new(typeof(LeftRightData));
                if (xmlSerializer.Deserialize(fileStream) is not LeftRightData leftRightData)
                {
                    return;
                }

                // A file edited since the hands data was saved would desync every note index.
                if (leftRightData.IsRightNote.Count == MidiFileData.Notes.Count)
                {
                    LeftRightData.S_IsRightNote = leftRightData.IsRightNote;
                }

                if (leftRightData.Fingers.Count == MidiFileData.Notes.Count)
                {
                    LeftRightData.S_Fingers = leftRightData.Fingers;
                }
                else
                {
                    EnsureFingers();
                }

                if (leftRightData.AutoFingers.Count == MidiFileData.Notes.Count)
                {
                    LeftRightData.S_AutoFingers = leftRightData.AutoFingers;
                    LeftRightData.S_AutoFingersVersion = leftRightData.AutoFingersVersion;
                }
                else
                {
                    LeftRightData.S_AutoFingers = Enumerable.Repeat(0, MidiFileData.Notes.Count).ToList();
                }
            }
        }
        catch (Exception ex)
        {
            NativeUi.MessageBox($"{ex.Message}", "Couldn't read hands data", MessageBoxIcon.Error);
        }
    }

    public static void SaveData()
    {
        string filePath = HandsDataFilePath;
        EnsureFingers();
        LeftRightData leftRightData = new()
        {
            IsRightNote = LeftRightData.S_IsRightNote,
            Fingers = LeftRightData.S_Fingers,
            AutoFingers = LeftRightData.S_AutoFingers,
            AutoFingersVersion = LeftRightData.S_AutoFingersVersion
        };

        try
        {
            using (FileStream fileStream = new FileStream(filePath, FileMode.Create))
            {
                XmlSerializer xmlSerializer = new XmlSerializer(typeof(LeftRightData));
                xmlSerializer.Serialize(fileStream, leftRightData);
            }
        }
        catch (Exception ex)
        {
            NativeUi.MessageBox($"{ex.Message}", "Couldn't save hands data", MessageBoxIcon.Error);
        }
    }
}
