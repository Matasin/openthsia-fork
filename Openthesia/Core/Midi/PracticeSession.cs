namespace Openthesia.Core.Midi;

/// <summary>A note of the part being practised, as the file wrote it.</summary>
public readonly record struct PracticeNote(int NoteNumber, double StartSeconds, double LengthSeconds);

/// <summary>What one tick of practice concluded: whether the piece may run on, and how it was played.</summary>
public readonly record struct PracticeVerdict(bool IsBlocked, int Correct, int Wrong);

/// <summary>
/// Decides, from the clock alone, which keys the player owes and whether the piece may run on.
///
/// This used to be read off the screen: a note counted as arriving when its block overlapped the
/// keyboard line, within a tolerance widened to a frame's worth of pixels so that a note could not
/// be jumped over between two frames. A wait that only happens when a rectangle lands in a window
/// fails differently at every frame rate, and every fix widened the window a little further. A note
/// is due when the playback clock reaches it, which is true whatever the renderer is doing, so that
/// is what this asks. Nothing here knows about pixels, ImGui or the loaded file, which is also what
/// makes it testable.
/// </summary>
public sealed class PracticeSession
{
    /// <summary>
    /// How early a key may be struck and still answer its note. Playing exactly on the moment a note
    /// is due is not a thing hands do, and a note struck a breath early is played well, not wrongly.
    /// </summary>
    private const double AnticipationSeconds = 0.12;

    /// <summary>
    /// Notes starting within this of each other are one chord, answered as a whole. Arrangements are
    /// routinely written with the notes of a chord a few ticks apart, and waiting for each in turn
    /// asks the player to roll every chord in the piece.
    /// </summary>
    private const double ChordSpreadSeconds = 0.03;

    /// <summary>
    /// How far from the present a note may be and still count as belonging here. A key struck well
    /// before the piece asks for it is early, not wrong; a key that appears nowhere near the present
    /// is a wrong note.
    /// </summary>
    private const double ScoringWindowSeconds = 0.4;

    private readonly record struct SessionNote(
        int NoteNumber, double StartSeconds, double LengthSeconds, double NextStartOnSameKey)
    {
        /// <summary>
        /// When the key may be let go. Never held past the next time the piece asks for that same
        /// key, or a long note would want the key down while its successor wants it struck again.
        /// </summary>
        public double HoldDeadline(double share) =>
            Math.Min(StartSeconds + LengthSeconds * share, NextStartOnSameKey);
    }

    private sealed record Chord(double StartSeconds, SessionNote[] Notes);

    private readonly Chord[] _chords;

    /// <summary>The chord the piece is currently on. Everything before it has been played.</summary>
    private int _cursor;

    /// <summary>Keys of the current chord that have been answered, so releasing them does not undo it.</summary>
    private readonly HashSet<int> _answered = new();

    /// <summary>
    /// The strike each key was last spent on. A key held down from the note before has not been
    /// struck again, so it cannot answer the next note on that key.
    /// </summary>
    private readonly Dictionary<int, int> _spentStrike = new();

    /// <summary>
    /// When each key's current strike landed. Without it, a key pressed at any point beforehand
    /// answers its note the moment the note comes due, so holding a handful of keys plays those
    /// notes for you and holding all of them plays the piece.
    /// </summary>
    private readonly Dictionary<int, (int Strike, double At)> _struckAt = new();

    /// <summary>Notes already answered whose keys are still owed a hold.</summary>
    private readonly List<SessionNote> _holding = new();

    private readonly HashSet<int> _awaited = new();
    private readonly HashSet<int> _restrike = new();

    /// <summary>Where the clock stood last tick, so a jump can be told from a frame going by.</summary>
    private double _lastTickSeconds = double.NegativeInfinity;

    private PracticeSession(Chord[] chords) => _chords = chords;

    /// <summary>Keys the piece is waiting for right now.</summary>
    public IReadOnlySet<int> KeysAwaited => _awaited;

    /// <summary>
    /// Awaited keys that are already held down. The next note on that key needs it struck again, and
    /// without saying so the app looks stuck: the key is down and nothing happens.
    /// </summary>
    public IReadOnlySet<int> KeysNeedingRestrike => _restrike;

    public bool IsBlocked { get; private set; }

    public bool IsFinished => _cursor >= _chords.Length;

    /// <summary>Chords played and chords in the piece, for checking a run against the file.</summary>
    public (int Played, int Total) Progress => (_cursor, _chords.Length);

    public static PracticeSession Build(IEnumerable<PracticeNote> notes)
    {
        var ordered = notes.OrderBy(note => note.StartSeconds).ToList();
        var chords = new List<List<SessionNote>>();
        var starts = new List<double>();

        foreach (var note in ordered)
        {
            if (chords.Count == 0 || note.StartSeconds - starts[^1] > ChordSpreadSeconds)
            {
                chords.Add([]);
                starts.Add(note.StartSeconds);
            }

            chords[^1].Add(new SessionNote(note.NoteNumber, note.StartSeconds, note.LengthSeconds,
                double.PositiveInfinity));
        }

        /* Walking backwards is what makes the next onset of a key available while filling it in. */
        var nextOnKey = new Dictionary<int, double>();
        for (int chord = chords.Count - 1; chord >= 0; chord--)
        {
            var notesInChord = chords[chord];
            for (int i = 0; i < notesInChord.Count; i++)
            {
                var note = notesInChord[i];
                notesInChord[i] = note with
                {
                    NextStartOnSameKey = nextOnKey.GetValueOrDefault(note.NoteNumber, double.PositiveInfinity)
                };
            }

            foreach (var note in notesInChord)
            {
                nextOnKey[note.NoteNumber] = starts[chord];
            }
        }

        return new PracticeSession(chords
            .Select((notesInChord, index) => new Chord(starts[index], [.. notesInChord]))
            .ToArray());
    }

    /// <summary>Puts the session at a point in the piece, after a seek, a restart or a loop.</summary>
    public void MoveTo(double seconds)
    {
        _cursor = 0;
        while (_cursor < _chords.Length && _chords[_cursor].StartSeconds < seconds - AnticipationSeconds)
        {
            _cursor++;
        }

        _answered.Clear();
        _spentStrike.Clear();
        _struckAt.Clear();
        _holding.Clear();
        _awaited.Clear();
        _restrike.Clear();
        _lastTickSeconds = seconds;
        IsBlocked = false;
    }

    /// <summary>
    /// Advances the session to <paramref name="nowSeconds"/> of the piece and scores what the player
    /// has done since the last call.
    /// </summary>
    /// <param name="holdShare">Share of a note's written length its key has to be held for, 0 to 1.</param>
    public PracticeVerdict Tick(double nowSeconds, KeyboardSnapshot keyboard, double holdShare)
    {
        /* The clock is expected to move forwards a frame at a time. Anything else is the piece being
           put somewhere else — a restart, a repeat, a seek made without going through the app — and
           the chord being waited for is then the wrong one. Waiting on it anyway leaves practice a
           part of the piece behind the sound, silently, which is worse than finding the place again. */
        if (nowSeconds < _lastTickSeconds)
        {
            MoveTo(nowSeconds);
        }
        _lastTickSeconds = nowSeconds;

        _awaited.Clear();
        _restrike.Clear();
        _holding.RemoveAll(note => nowSeconds >= note.HoldDeadline(holdShare));

        foreach (int noteNumber in keyboard.NewStrikes)
        {
            _struckAt[noteNumber] = (keyboard.StrikeCount(noteNumber), nowSeconds);
        }

        var verdict = Score(keyboard.NewStrikes, nowSeconds);

        while (OpenChord(nowSeconds) is { } chord)
        {
            Answer(chord, keyboard);

            if (chord.Notes.Any(note => !_answered.Contains(note.NoteNumber)))
            {
                // Before a chord is due the player is merely early, and the piece keeps running.
                if (nowSeconds >= chord.StartSeconds)
                {
                    RecordAwaited(chord, keyboard);
                }
                break;
            }

            _holding.AddRange(chord.Notes);
            _cursor++;
            _answered.Clear();
        }

        IsBlocked = _awaited.Count > 0 || _holding.Any(note => !keyboard.IsPressed(note.NoteNumber));
        return verdict with { IsBlocked = IsBlocked };
    }

    private Chord? OpenChord(double nowSeconds) =>
        _cursor < _chords.Length && nowSeconds >= _chords[_cursor].StartSeconds - AnticipationSeconds
            ? _chords[_cursor]
            : null;

    private void Answer(Chord chord, KeyboardSnapshot keyboard)
    {
        foreach (var note in chord.Notes)
        {
            if (_answered.Contains(note.NoteNumber) || !keyboard.IsPressed(note.NoteNumber))
            {
                continue;
            }

            int strike = keyboard.StrikeCount(note.NoteNumber);
            if (_spentStrike.TryGetValue(note.NoteNumber, out int spent) && spent == strike)
            {
                continue; // held over from an earlier note, so it has already been spent
            }

            if (!_struckAt.TryGetValue(note.NoteNumber, out var struck) || struck.Strike != strike
                || struck.At < EarliestStrikeAnswering(chord))
            {
                continue; // struck before the note was anywhere near due, or before practice began
            }

            _spentStrike[note.NoteNumber] = strike;
            _answered.Add(note.NoteNumber);
        }
    }

    /// <summary>
    /// How long ago a strike may have been made and still answer this chord.
    ///
    /// A finger put on a key while the piece was still on the chord before is prepared, not early —
    /// the piece has not moved on since, and asking for that finger to be lifted and put back down
    /// is not something the music says. Anything struck before that belongs to an earlier part of
    /// the piece, so a hand laid flat across the keyboard still only ever buys itself one chord.
    ///
    /// Never narrower than the breath a note may be struck early by, which a rolled chord needs:
    /// its own notes are written only a few milliseconds apart.
    /// </summary>
    private double EarliestStrikeAnswering(Chord chord)
    {
        double breath = chord.StartSeconds - AnticipationSeconds;

        return _cursor > 0 ? Math.Min(_chords[_cursor - 1].StartSeconds, breath) : breath;
    }

    private void RecordAwaited(Chord chord, KeyboardSnapshot keyboard)
    {
        foreach (var note in chord.Notes)
        {
            if (_answered.Contains(note.NoteNumber))
            {
                continue;
            }

            _awaited.Add(note.NoteNumber);
            if (keyboard.IsPressed(note.NoteNumber))
            {
                _restrike.Add(note.NoteNumber);
            }
        }
    }

    private PracticeVerdict Score(IReadOnlyList<int> strikes, double nowSeconds)
    {
        int correct = 0;
        int wrong = 0;

        foreach (int noteNumber in strikes)
        {
            if (BelongsHere(noteNumber, nowSeconds))
            {
                correct++;
            }
            else
            {
                wrong++;
            }
        }

        return new PracticeVerdict(false, correct, wrong);
    }

    /// <summary>
    /// Whether the piece has that key anywhere near the present. Scoring a strike against the one
    /// chord being waited for would count a note struck slightly ahead of the wait as a mistake,
    /// even though the same strike goes on to answer it.
    /// </summary>
    private bool BelongsHere(int noteNumber, double nowSeconds)
    {
        if (_holding.Any(note => note.NoteNumber == noteNumber))
        {
            return true;
        }

        for (int chord = _cursor; chord < _chords.Length; chord++)
        {
            if (_chords[chord].StartSeconds > nowSeconds + ScoringWindowSeconds)
            {
                break;
            }

            if (Contains(_chords[chord], noteNumber))
            {
                return true;
            }
        }

        for (int chord = _cursor - 1; chord >= 0; chord--)
        {
            if (_chords[chord].StartSeconds < nowSeconds - ScoringWindowSeconds)
            {
                break;
            }

            if (Contains(_chords[chord], noteNumber))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Contains(Chord chord, int noteNumber) =>
        chord.Notes.Any(note => note.NoteNumber == noteNumber);
}
