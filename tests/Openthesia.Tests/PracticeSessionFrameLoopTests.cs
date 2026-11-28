using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

/// <summary>
/// The session as the render loop actually drives it: many small ticks, not one per note. The
/// per-frame path is where the old pixel-based gate went wrong, so it is worth exercising directly.
/// </summary>
public class PracticeSessionFrameLoopTests
{
    private const double FrameSeconds = 1.0 / 160;
    private const double NoHold = 0;

    /// <summary>
    /// A keyboard with every key held down from the start must not play the piece. One press buys
    /// the chord it lands on and the one the hand is reaching for; every chord after that stops the
    /// piece until its keys are struck again.
    /// </summary>
    [Fact]
    public void A_keyboard_held_flat_does_not_play_the_piece()
    {
        var notes = new List<PracticeNote>();
        for (int quarter = 0; quarter < 6; quarter++)
        {
            notes.Add(new PracticeNote(60 + quarter, quarter * 0.5, 0.5));
            notes.Add(new PracticeNote(40 + quarter, quarter * 0.5, 0.5));
        }

        var session = PracticeSession.Build(notes);
        var keyboard = new FakeKeyboard();

        // Every key on the instrument, held down before the piece starts.
        keyboard.Strike([.. Enumerable.Range(21, 88)]);

        var stops = new List<double>();
        double now = 0;

        for (int frame = 0; frame < 2000 && now < 3.5; frame++)
        {
            var verdict = session.Tick(now, keyboard.Take(), NoHold);

            if (!verdict.IsBlocked)
            {
                now += FrameSeconds;
                continue;
            }

            if (stops.Count == 0 || Math.Abs(stops[^1] - now) > 1e-6)
            {
                stops.Add(now);
            }

            // The piece is stopped, so the clock does not move: lift and strike again.
            keyboard.Release([.. session.KeysAwaited]).Strike([.. session.KeysAwaited]);
        }

        /* The first chord is answered by the keys already down — they were struck as it came due, so
           there is nothing to fault. The second is answered too: those keys were under the fingers
           while the piece was still on the first, which is a hand reaching for its next chord rather
           than playing ahead of itself. Every chord after that has to be struck again. */
        Assert.Equal(4, stops.Count);

        // Each stop lands on its chord, at most a frame late: a tick cannot see a note before it is due.
        foreach (var (at, index) in stops.Select((at, index) => (at, index)))
        {
            double due = (index + 2) * 0.5;
            Assert.InRange(at, due, due + FrameSeconds * 1.5);
        }
    }
}
