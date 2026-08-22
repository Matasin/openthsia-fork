using Newtonsoft.Json;

namespace Openthesia.Core.Midi;

/// <summary>Right and wrong notes over one stretch of a run — a section, or a bar.</summary>
public sealed class RunTally
{
    /// <summary>Section number or bar number, both counted from one the way a musician counts them.</summary>
    public int Index;

    public int Correct;
    public int Wrong;

    [JsonIgnore]
    public int TotalNotes => Correct + Wrong;

    [JsonIgnore]
    public float Accuracy => TotalNotes == 0 ? 0f : Correct / (float)TotalNotes;
}

/// <summary>
/// One attempt at a piece, dated, with the counts broken down by section and by bar.
///
/// A run total says the piece went badly. Only the breakdown says which eight bars to play again,
/// which is the whole reason a session is worth recording.
/// </summary>
public sealed class RunRecord
{
    public DateTime StartedUtc;

    /// <summary>Time spent with the piece running or held waiting for a key.</summary>
    public double Seconds;

    public int Correct;
    public int Wrong;

    public List<RunTally> Sections = [];
    public List<RunTally> Bars = [];

    [JsonIgnore]
    public int TotalNotes => Correct + Wrong;

    [JsonIgnore]
    public float Accuracy => TotalNotes == 0 ? 0f : Correct / (float)TotalNotes;
}
