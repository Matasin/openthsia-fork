using Openthesia.Core.Midi;
using Xunit;

namespace Openthesia.Tests;

/// <summary>
/// The constraints practice mode has to keep. Every one of these was a bug at some point, and most
/// of them were only reachable at a particular frame rate while the wait was decided from pixels.
/// </summary>
public class PracticeSessionTests
{
    private const double HalfHold = 0.5;
    private const double NoHold = 0;

    private static PracticeSession SessionOf(params PracticeNote[] notes) => PracticeSession.Build(notes);

    private static PracticeNote Note(int key, double start, double length = 1) => new(key, start, length);

    [Fact]
    public void Waits_for_a_note_that_is_due()
    {
        var session = SessionOf(Note(60, 1));
        var keyboard = new FakeKeyboard();

        Assert.False(session.Tick(0.5, keyboard.Take(), NoHold).IsBlocked);
        Assert.True(session.Tick(1.0, keyboard.Take(), NoHold).IsBlocked);
        Assert.Equal([60], session.KeysAwaited);
    }

    [Fact]
    public void Runs_on_once_the_note_is_struck()
    {
        var session = SessionOf(Note(60, 1));
        var keyboard = new FakeKeyboard();

        Assert.True(session.Tick(1.0, keyboard.Take(), NoHold).IsBlocked);

        keyboard.Strike(60);
        Assert.False(session.Tick(1.0, keyboard.Take(), NoHold).IsBlocked);
        Assert.Empty(session.KeysAwaited);
    }

    /// <summary>
    /// The reason this class exists. The wait used to happen when a note's block overlapped the
    /// keyboard line, so a slow frame stepped the block straight past the window and the note played
    /// itself. Time cannot be stepped over: a note that is behind the clock is still owed.
    /// </summary>
    [Fact]
    public void Does_not_let_a_note_through_when_the_clock_jumps_over_it()
    {
        var session = SessionOf(Note(60, 1), Note(62, 2));
        var keyboard = new FakeKeyboard();

        // One tick at nought, the next a full five seconds later: both notes are long past.
        Assert.False(session.Tick(0, keyboard.Take(), NoHold).IsBlocked);
        Assert.True(session.Tick(5, keyboard.Take(), NoHold).IsBlocked);
        Assert.Equal([60], session.KeysAwaited);
    }

    [Fact]
    public void Asks_for_the_whole_chord_before_moving_on()
    {
        var session = SessionOf(Note(60, 1), Note(64, 1), Note(67, 1));
        var keyboard = new FakeKeyboard();

        keyboard.Strike(60, 64);
        Assert.True(session.Tick(1, keyboard.Take(), NoHold).IsBlocked);
        Assert.Equal([67], session.KeysAwaited);

        keyboard.Strike(67);
        Assert.False(session.Tick(1, keyboard.Take(), NoHold).IsBlocked);
    }

    /// <summary>Chords are rarely written perfectly square, and rolling every one of them is not the exercise.</summary>
    [Fact]
    public void Treats_notes_a_few_ticks_apart_as_one_chord()
    {
        var session = SessionOf(Note(60, 1), Note(64, 1.01), Note(67, 1.02));
        var keyboard = new FakeKeyboard();

        keyboard.Strike(60, 64, 67);
        Assert.False(session.Tick(1.02, keyboard.Take(), NoHold).IsBlocked);
        Assert.True(session.IsFinished);
    }

    [Fact]
    public void A_key_held_from_the_note_before_does_not_answer_the_repeat()
    {
        var session = SessionOf(Note(60, 1), Note(60, 2));
        var keyboard = new FakeKeyboard();

        keyboard.Strike(60);
        Assert.False(session.Tick(1, keyboard.Take(), NoHold).IsBlocked);

        // Key never let go, so the second note has not been played.
        Assert.True(session.Tick(2, keyboard.Take(), NoHold).IsBlocked);
        Assert.Equal([60], session.KeysAwaited);
        Assert.Equal([60], session.KeysNeedingRestrike);

        keyboard.Release(60).Strike(60);
        Assert.False(session.Tick(2, keyboard.Take(), NoHold).IsBlocked);
    }

    [Fact]
    public void A_note_struck_a_breath_early_still_answers_it()
    {
        var session = SessionOf(Note(60, 1));
        var keyboard = new FakeKeyboard();

        keyboard.Strike(60);
        Assert.False(session.Tick(0.95, keyboard.Take(), NoHold).IsBlocked);

        // Answered before it was due, so the piece never stops for it.
        Assert.False(session.Tick(1.0, keyboard.Take(), NoHold).IsBlocked);
        Assert.True(session.IsFinished);
    }

    [Fact]
    public void Waits_for_a_long_note_to_be_held_out()
    {
        var session = SessionOf(Note(60, 1, length: 2));
        var keyboard = new FakeKeyboard();

        keyboard.Strike(60);
        Assert.False(session.Tick(1, keyboard.Take(), HalfHold).IsBlocked);

        keyboard.Release(60);
        Assert.True(session.Tick(1.2, keyboard.Take(), HalfHold).IsBlocked);

        keyboard.Strike(60);
        Assert.False(session.Tick(1.2, keyboard.Take(), HalfHold).IsBlocked);

        // Half of two seconds is up, so the key is free again.
        keyboard.Release(60);
        Assert.False(session.Tick(2.1, keyboard.Take(), HalfHold).IsBlocked);
    }

    /// <summary>
    /// A note is never held past the next note on its own key, or the old note wants the key down
    /// while the new one wants it struck again and neither can be answered.
    /// </summary>
    [Fact]
    public void Stops_asking_for_a_hold_once_the_key_is_needed_again()
    {
        var session = SessionOf(Note(60, 1, length: 4), Note(60, 2, length: 1));
        var keyboard = new FakeKeyboard();

        keyboard.Strike(60);
        Assert.False(session.Tick(1, keyboard.Take(), holdShare: 1).IsBlocked);

        keyboard.Release(60).Strike(60);
        Assert.False(session.Tick(2, keyboard.Take(), holdShare: 1).IsBlocked);
        Assert.True(session.IsFinished);
    }

    [Fact]
    public void Scores_a_key_the_piece_does_not_have_here_as_wrong()
    {
        var session = SessionOf(Note(60, 1));
        var keyboard = new FakeKeyboard();

        keyboard.Strike(61);
        var verdict = session.Tick(1, keyboard.Take(), NoHold);

        Assert.Equal(0, verdict.Correct);
        Assert.Equal(1, verdict.Wrong);
        Assert.True(verdict.IsBlocked);
    }

    [Fact]
    public void Scores_the_answer_as_correct_once_each()
    {
        var session = SessionOf(Note(60, 1), Note(62, 2));
        var keyboard = new FakeKeyboard();

        keyboard.Strike(60);
        var first = session.Tick(1, keyboard.Take(), NoHold);

        keyboard.Release(60).Strike(62);
        var second = session.Tick(2, keyboard.Take(), NoHold);

        Assert.Equal(1, first.Correct);
        Assert.Equal(0, first.Wrong);
        Assert.Equal(1, second.Correct);
        Assert.Equal(0, second.Wrong);
    }

    /// <summary>
    /// A strike that goes on to answer a note must not also be counted against the player. Scoring
    /// used to run on the midi thread against a set the render thread was rebuilding, so a note
    /// played well was as likely to be counted wrong as right.
    /// </summary>
    [Fact]
    public void Does_not_count_an_early_answer_as_a_wrong_note()
    {
        var session = SessionOf(Note(60, 1));
        var keyboard = new FakeKeyboard();

        keyboard.Strike(60);
        var verdict = session.Tick(0.7, keyboard.Take(), NoHold);

        Assert.Equal(1, verdict.Correct);
        Assert.Equal(0, verdict.Wrong);
    }

    /// <summary>
    /// Holding a key down before its note is due must not answer it, or a handful of held keys plays
    /// their notes for you and a hand laid flat across the keyboard plays the piece.
    /// </summary>
    [Fact]
    public void Keys_held_down_in_advance_do_not_answer_the_notes_that_follow()
    {
        var session = SessionOf(Note(60, 1), Note(62, 2), Note(64, 3));
        var keyboard = new FakeKeyboard();

        // All three struck at once, just as the first of them is due.
        keyboard.Strike(60, 62, 64);
        Assert.False(session.Tick(0.95, keyboard.Take(), NoHold).IsBlocked);
        Assert.False(session.Tick(1, keyboard.Take(), NoHold).IsBlocked);

        // The other two were pressed a good while before, so they are still owed.
        Assert.True(session.Tick(2, keyboard.Take(), NoHold).IsBlocked);
        Assert.Equal([62], session.KeysAwaited);
        Assert.Equal([62], session.KeysNeedingRestrike);
    }

    /// <summary>
    /// A hand that reaches its next chord while the piece is still on the one before is prepared,
    /// not cheating. Refusing those fingers asks the player to lift the whole hand and put it back
    /// down on the same keys, which is not what playing the passage looks like.
    /// </summary>
    [Fact]
    public void A_chord_reached_for_during_the_chord_before_answers_when_it_arrives()
    {
        var session = SessionOf(Note(60, 1), Note(64, 2), Note(67, 2));
        var keyboard = new FakeKeyboard();

        keyboard.Strike(60);
        Assert.False(session.Tick(1, keyboard.Take(), NoHold).IsBlocked);

        // Fingers put down on the next chord while this one is still the present.
        keyboard.Strike(64, 67);
        Assert.False(session.Tick(1.5, keyboard.Take(), NoHold).IsBlocked);

        Assert.False(session.Tick(2, keyboard.Take(), NoHold).IsBlocked);
        Assert.True(session.IsFinished);
    }

    [Fact]
    public void Seeking_forgets_the_notes_it_skipped()
    {
        var session = SessionOf(Note(60, 1), Note(62, 10));
        var keyboard = new FakeKeyboard();

        Assert.True(session.Tick(1, keyboard.Take(), NoHold).IsBlocked);

        session.MoveTo(10);
        Assert.Empty(session.KeysAwaited);

        keyboard.Strike(62);
        Assert.False(session.Tick(10, keyboard.Take(), NoHold).IsBlocked);
        Assert.True(session.IsFinished);
    }

    /// <summary>
    /// A restart moves the playback, and not every restart goes through the app's own seek. If the
    /// session kept its place it would sit waiting for a chord the piece has not reached yet, and
    /// every chord before it would play itself.
    /// </summary>
    [Fact]
    public void Finds_its_place_again_when_the_piece_is_put_back()
    {
        var session = SessionOf(Note(60, 0), Note(62, 1), Note(64, 2));
        var keyboard = new FakeKeyboard();

        keyboard.Strike(60);
        Assert.False(session.Tick(0, keyboard.Take(), NoHold).IsBlocked);
        keyboard.Release(60).Strike(62);
        Assert.False(session.Tick(1, keyboard.Take(), NoHold).IsBlocked);

        keyboard.Release(62);
        Assert.True(session.Tick(2, keyboard.Take(), NoHold).IsBlocked);
        Assert.Equal([64], session.KeysAwaited);

        // The clock has gone back without anyone telling the session.
        Assert.True(session.Tick(0, keyboard.Take(), NoHold).IsBlocked);
        Assert.Equal([60], session.KeysAwaited);
    }

    [Fact]
    public void A_piece_with_nothing_owed_never_blocks()
    {
        var session = SessionOf();

        Assert.False(session.Tick(0, KeyboardSnapshot.Empty, HalfHold).IsBlocked);
        Assert.True(session.IsFinished);
    }
}
