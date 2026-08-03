using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Multimedia;
using Openthesia.Core;
using Openthesia.Ui;

int failures = 0;
void Check(string what, bool actual, bool expected)
{
    bool ok = actual == expected;
    if (!ok) failures++;
    Console.WriteLine($"  [{(ok ? "ok  " : "FAIL")}] {what}: expected {expected}, got {actual}");
}

void Send(MidiEvent e) => IOHandle.OnEventReceived(null, new MidiEventReceivedEventArgs(e));
void KeyDown(int n) => Send(new NoteOnEvent((SevenBitNumber)n, (SevenBitNumber)100));
void KeyUp(int n) => Send(new NoteOffEvent((SevenBitNumber)n, (SevenBitNumber)0));

// note 0 and note 1 are the same key one after the other, note 2 and 3 are a chord
const int NoteA = 0, NoteRepeat = 1, ChordLeft = 2, ChordRight = 3;

Console.WriteLine("One strike answers one note, and keeps answering it:");
IOHandle.ReleaseHeldNotes();
ScreenCanvas.ForgetStrikeClaims();
KeyDown(60);
Check("the note is answered", ScreenCanvas.IsAnsweredByStrike(NoteA, 60), true);
Check("still answered on the next frame", ScreenCanvas.IsAnsweredByStrike(NoteA, 60), true);
Check("and the frame after that", ScreenCanvas.IsAnsweredByStrike(NoteA, 60), true);

Console.WriteLine();
Console.WriteLine("The next note on that key needs the key struck again:");
Check("held key does not answer the repeat", ScreenCanvas.IsAnsweredByStrike(NoteRepeat, 60), false);
Check("the first note is still answered", ScreenCanvas.IsAnsweredByStrike(NoteA, 60), true);
KeyUp(60);
Check("with the key up nothing is answered", ScreenCanvas.IsAnsweredByStrike(NoteRepeat, 60), false);
KeyDown(60);
Check("struck again it answers the repeat", ScreenCanvas.IsAnsweredByStrike(NoteRepeat, 60), true);
Check("and holds that answer", ScreenCanvas.IsAnsweredByStrike(NoteRepeat, 60), true);
Check("the old note no longer owns the strike", ScreenCanvas.IsAnsweredByStrike(NoteA, 60), false);

Console.WriteLine();
Console.WriteLine("A chord is answered by one strike per key:");
IOHandle.ReleaseHeldNotes();
ScreenCanvas.ForgetStrikeClaims();
KeyDown(64);
KeyDown(67);
Check("both notes of the chord answered",
    ScreenCanvas.IsAnsweredByStrike(ChordLeft, 64) && ScreenCanvas.IsAnsweredByStrike(ChordRight, 67), true);
Check("and again on the next frame",
    ScreenCanvas.IsAnsweredByStrike(ChordLeft, 64) && ScreenCanvas.IsAnsweredByStrike(ChordRight, 67), true);

Console.WriteLine();
Console.WriteLine(failures == 0 ? "PRACTICE GATE OK" : $"{failures} CHECK(S) FAILED");
return failures == 0 ? 0 : 1;
