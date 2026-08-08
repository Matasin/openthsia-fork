namespace Openthesia.Core.Midi;

/// <summary>
/// How the current run is going: every key struck in practice mode is either one the app was asking
/// for or one it was not.
/// </summary>
public static class PracticeStats
{
    public static int CorrectNotes { get; private set; }

    public static int WrongNotes { get; private set; }

    public static int TotalNotes => CorrectNotes + WrongNotes;

    public static float Accuracy => TotalNotes == 0 ? 1f : CorrectNotes / (float)TotalNotes;

    public static void Count(int correct, int wrong)
    {
        CorrectNotes += correct;
        WrongNotes += wrong;
    }

    public static void Reset()
    {
        CorrectNotes = 0;
        WrongNotes = 0;
    }
}
