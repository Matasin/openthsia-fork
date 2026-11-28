namespace Openthesia.Core.Midi;

/// <summary>
/// How far one hand is asked to reach, shared by the hand split, the assisted notes, the pedal trimming and
/// the fingering so they never disagree about what one hand can cover.
/// </summary>
public static class HandReach
{
    /// <summary>Widest interval, in semitones, one hand covers without assistance: an octave.</summary>
    public const int Widest = 12;
}
