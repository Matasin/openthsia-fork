using Openthesia.Core.Midi;

namespace Openthesia.Tests;

/// <summary>
/// Stands in for the player's keyboard, keeping the same strike bookkeeping the real one does: a key
/// held down is still pressed but has not been struck again.
/// </summary>
internal sealed class FakeKeyboard
{
    private readonly HashSet<int> _pressed = new();
    private readonly Dictionary<int, int> _strikeCounts = new();
    private readonly List<int> _newStrikes = new();

    public FakeKeyboard Strike(params int[] keys)
    {
        foreach (int key in keys)
        {
            _pressed.Add(key);
            _strikeCounts[key] = _strikeCounts.GetValueOrDefault(key) + 1;
            _newStrikes.Add(key);
        }

        return this;
    }

    public FakeKeyboard Release(params int[] keys)
    {
        foreach (int key in keys)
        {
            _pressed.Remove(key);
        }

        return this;
    }

    /// <summary>The snapshot the render thread would take, clearing the strikes it has been shown.</summary>
    public KeyboardSnapshot Take()
    {
        var snapshot = new KeyboardSnapshot(_pressed, _strikeCounts, _newStrikes);
        _newStrikes.Clear();
        return snapshot;
    }
}
