using System.Xml.Serialization;

namespace Openthesia.Core;

public class LeftRightData
{
    [XmlIgnore]
    public static List<bool> S_IsRightNote = new();
    
    [XmlIgnore]
    public static Dictionary<string, List<int>> S_NoteIndexMap = new();

    /// <summary>Finger 1 to 5 per note, 0 when none was chosen.</summary>
    [XmlIgnore]
    public static List<int> S_Fingers = new();

    /// <summary>Generated fingerings. A hand-written value in <see cref="S_Fingers"/> takes priority.</summary>
    [XmlIgnore]
    public static List<int> S_AutoFingers = new();

    /// <summary>The <see cref="Midi.FingeringAssignments.Version"/> that produced <see cref="S_AutoFingers"/>.</summary>
    [XmlIgnore]
    public static int S_AutoFingersVersion;

    [XmlArray("IsRightNote"), XmlArrayItem(typeof(bool))]
    public List<bool> IsRightNote = new();

    [XmlArray("Fingers"), XmlArrayItem(typeof(int))]
    public List<int> Fingers = new();

    [XmlArray("AutoFingers"), XmlArrayItem(typeof(int))]
    public List<int> AutoFingers = new();

    /// <summary>Missing in files saved before versions were stored, which reads as 0: out of date.</summary>
    [XmlElement("AutoFingersVersion")]
    public int AutoFingersVersion;
}
