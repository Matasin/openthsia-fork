namespace Openthesia.Core.Midi;

/// <summary>
/// The player's keyboard at one instant, plus the strikes that landed since the previous snapshot.
/// Midi input arrives on the input device's own thread, so the render thread must never read the
/// live collections: it takes one snapshot a frame and every decision in that frame is made from it.
/// </summary>
public sealed class KeyboardSnapshot
{
    public static readonly KeyboardSnapshot Empty = new([], new Dictionary<int, int>(), []);

    private readonly HashSet<int> _pressed;
    private readonly Dictionary<int, int> _strikeCounts;

    public KeyboardSnapshot(IEnumerable<int> pressed, IReadOnlyDictionary<int, int> strikeCounts,
        IEnumerable<int> newStrikes)
    {
        _pressed = [.. pressed];
        _strikeCounts = new Dictionary<int, int>(strikeCounts);
        NewStrikes = [.. newStrikes];
    }

    /// <summary>Keys struck since the previous snapshot, in the order they were played.</summary>
    public IReadOnlyList<int> NewStrikes { get; }

    public bool IsPressed(int noteNumber) => _pressed.Contains(noteNumber);

    /// <summary>
    /// How many times the key has been struck since the app started. Practice mode spends one strike
    /// per note, so it compares this against the strike a key was last spent on: a key held down from
    /// the note before cannot carry the next one.
    /// </summary>
    public int StrikeCount(int noteNumber) => _strikeCounts.GetValueOrDefault(noteNumber);
}
