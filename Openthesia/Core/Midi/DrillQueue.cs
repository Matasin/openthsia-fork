namespace Openthesia.Core.Midi;

/// <summary>
/// The weak spots lined up to be played again, and which one is being played. Drilling one passage
/// and then hunting for the next in a table is how a practice session turns back into browsing.
/// </summary>
public static class DrillQueue
{
    private static readonly List<WeakSpot> _spots = [];

    public static int Position { get; private set; }

    public static int Count => _spots.Count;

    public static bool IsActive => _spots.Count > 0;

    public static WeakSpot? Current =>
        Position >= 0 && Position < _spots.Count ? _spots[Position] : null;

    public static void Set(IEnumerable<WeakSpot> spots)
    {
        _spots.Clear();
        _spots.AddRange(spots);
        Position = 0;
    }

    public static void Clear()
    {
        _spots.Clear();
        Position = 0;
    }

    /// <summary>Steps through the queue, stopping at either end rather than wrapping around.</summary>
    public static WeakSpot? Step(int by)
    {
        if (_spots.Count == 0)
        {
            return null;
        }

        Position = Math.Clamp(Position + by, 0, _spots.Count - 1);
        return Current;
    }
}
