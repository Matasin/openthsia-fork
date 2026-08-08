using System.Xml.Serialization;
using Openthesia.Core.Platform;

namespace Openthesia.Core.Midi;

public static class MidiEditing
{
    public static void SetRightHand(int noteIndex, bool isRightHand)
    {
        LeftRightData.S_IsRightNote[noteIndex] = isRightHand;
    }

    public static void SetFinger(int noteIndex, int finger)
    {
        EnsureFingers();
        LeftRightData.S_Fingers[noteIndex] = finger;
    }

    public static int GetFinger(int noteIndex)
    {
        var fingers = LeftRightData.S_Fingers;
        return noteIndex >= 0 && noteIndex < fingers.Count ? fingers[noteIndex] : 0;
    }

    /// <summary>Fingerings are optional, so the list is grown to match the file when first used.</summary>
    public static void EnsureFingers()
    {
        int expected = MidiFileData.Notes.Count;
        if (LeftRightData.S_Fingers.Count == expected)
        {
            return;
        }

        LeftRightData.S_Fingers = Enumerable.Repeat(0, expected).ToList();
    }

    private static string HandsDataFilePath =>
        Path.Combine(ProgramData.HandsDataPath, MidiFileData.FileName.Replace(".mid", string.Empty) + ".xml");

    public static bool HasSavedData() => File.Exists(HandsDataFilePath);

    public static void ReadData()
    {
        string filePath = HandsDataFilePath;
        if (!File.Exists(filePath))
            return;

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
            Fingers = LeftRightData.S_Fingers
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
