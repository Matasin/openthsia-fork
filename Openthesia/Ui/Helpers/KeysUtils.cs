namespace Openthesia.Ui.Helpers;

public class KeysUtils
{
    private static readonly string[] _names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    public static bool HasBlack(int key)
    {
        return !((key - 1) % 7 == 0 || (key - 1) % 7 == 3) && key != 51;
    }

    /// <summary>A midi note as a player names it, octave included: 60 is C4.</summary>
    public static string NameOf(int noteNumber)
    {
        int octave = noteNumber / 12 - 1;
        return $"{_names[noteNumber % 12]}{octave}";
    }
}
