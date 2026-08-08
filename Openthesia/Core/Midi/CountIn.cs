namespace Openthesia.Core.Midi;

/// <summary>
/// A bar counted in before the piece moves. Starting a section cold means the first note is always
/// late, and looping a section without one turns the repeat into a stumble.
/// </summary>
public static class CountIn
{
    private static int _clicksLeft;
    private static double _beatSeconds;
    private static double _untilNextClick;

    /// <summary>True until the bar has been counted and the beat the piece starts on has come round.</summary>
    public static bool IsCounting => _clicksLeft > 0 || _untilNextClick > 0;

    /// <summary>The beat of the bar that has just been clicked, 1 upwards, for showing the count.</summary>
    public static int BeatNumber => BeatGrid.BeatsPerBar - _clicksLeft;

    public static void Begin(double beatSeconds)
    {
        _beatSeconds = beatSeconds > 0 ? beatSeconds : 0.5;
        _clicksLeft = BeatGrid.BeatsPerBar;
        _untilNextClick = 0;
    }

    public static void Cancel()
    {
        _clicksLeft = 0;
        _untilNextClick = 0;
    }

    /// <summary>
    /// Advances the count by the time the frame took. Paced by real time rather than the playback
    /// clock, since the whole point is that the piece is not moving yet.
    /// </summary>
    public static void Advance(double deltaSeconds)
    {
        if (!IsCounting)
        {
            return;
        }

        _untilNextClick -= deltaSeconds;
        if (_untilNextClick > 0)
        {
            return;
        }

        if (_clicksLeft <= 0)
        {
            return; // the last beat has been waited out, so the piece may start
        }

        Metronome.Click(_clicksLeft == BeatGrid.BeatsPerBar);
        _clicksLeft--;
        _untilNextClick += _beatSeconds;
    }
}
