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

// onsets in ticks; the same key written twice at one instant shares an onset
const long OnsetA = 0, OnsetRepeat = 480, OnsetChord = 960;

Console.WriteLine("One strike answers one note, and keeps answering it:");
IOHandle.ReleaseHeldNotes();
ScreenCanvas.ForgetStrikeClaims();
KeyDown(60);
Check("the note is answered", ScreenCanvas.IsAnsweredByStrike(OnsetA, 60), true);
Check("still answered on the next frame", ScreenCanvas.IsAnsweredByStrike(OnsetA, 60), true);
Check("and the frame after that", ScreenCanvas.IsAnsweredByStrike(OnsetA, 60), true);

Console.WriteLine();
Console.WriteLine("The next note on that key needs the key struck again:");
Check("held key does not answer the repeat", ScreenCanvas.IsAnsweredByStrike(OnsetRepeat, 60), false);
Check("the first note is still answered", ScreenCanvas.IsAnsweredByStrike(OnsetA, 60), true);
KeyUp(60);
Check("with the key up nothing is answered", ScreenCanvas.IsAnsweredByStrike(OnsetRepeat, 60), false);
KeyDown(60);
Check("struck again it answers the repeat", ScreenCanvas.IsAnsweredByStrike(OnsetRepeat, 60), true);
Check("and holds that answer", ScreenCanvas.IsAnsweredByStrike(OnsetRepeat, 60), true);
Check("the old note no longer owns the strike", ScreenCanvas.IsAnsweredByStrike(OnsetA, 60), false);

Console.WriteLine();
Console.WriteLine("A chord is answered by one strike per key:");
IOHandle.ReleaseHeldNotes();
ScreenCanvas.ForgetStrikeClaims();
KeyDown(64);
KeyDown(67);
Check("both notes of the chord answered",
    ScreenCanvas.IsAnsweredByStrike(OnsetChord, 64) && ScreenCanvas.IsAnsweredByStrike(OnsetChord, 67), true);
Check("and again on the next frame",
    ScreenCanvas.IsAnsweredByStrike(OnsetChord, 64) && ScreenCanvas.IsAnsweredByStrike(OnsetChord, 67), true);

Console.WriteLine();
Console.WriteLine("The same key written twice at the same instant is one press:");
IOHandle.ReleaseHeldNotes();
ScreenCanvas.ForgetStrikeClaims();
KeyDown(48);
Check("first copy answered", ScreenCanvas.IsAnsweredByStrike(OnsetA, 48), true);
Check("second copy answered by the same press", ScreenCanvas.IsAnsweredByStrike(OnsetA, 48), true);
Check("a later note on that key still asks again", ScreenCanvas.IsAnsweredByStrike(OnsetRepeat, 48), false);

Console.WriteLine();
Console.WriteLine(failures == 0 ? "PRACTICE GATE OK" : $"{failures} CHECK(S) FAILED");
return failures == 0 ? 0 : 1;
