using System.Xml.Serialization;
using Openthesia.Core.Platform;

namespace Openthesia.Core.Midi;

public static class MidiEditing
{
    public static void SetRightHand(int noteIndex, bool isRightHand)
    {
        LeftRightData.S_IsRightNote[noteIndex] = isRightHand;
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
                LeftRightData leftRightData = (LeftRightData)xmlSerializer.Deserialize(fileStream);

                // A file edited since the hands data was saved would desync every note index.
                if (leftRightData.IsRightNote.Count == MidiFileData.Notes.Count)
                {
                    LeftRightData.S_IsRightNote = leftRightData.IsRightNote;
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
        LeftRightData leftRightData = new()
        {
            IsRightNote = LeftRightData.S_IsRightNote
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
