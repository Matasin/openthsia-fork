using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Multimedia;
using Openthesia.Core;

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

Console.WriteLine("A note repeated on the same key, with the key held down:");
IOHandle.ReleaseHeldNotes();
KeyDown(60);
Check("first note answered by the strike", IOHandle.IsKeyStruck(60), true);
IOHandle.SpendStruckKeys();                       // playback moves past that note
Check("second note still asks for the key", IOHandle.IsKeyStruck(60), false);
Check("the key is still physically down", IOHandle.PressedKeys.Contains(60), true);
KeyUp(60);
KeyDown(60);                                      // struck again
Check("second note answered after re-striking", IOHandle.IsKeyStruck(60), true);
IOHandle.SpendStruckKeys();
Check("third note asks again", IOHandle.IsKeyStruck(60), false);

Console.WriteLine();
Console.WriteLine("A chord, where one key is held over from the note before:");
IOHandle.ReleaseHeldNotes();
KeyDown(60);
IOHandle.SpendStruckKeys();                       // 60 has already answered something
KeyDown(64);
KeyDown(67);
Check("the held key does not answer", IOHandle.IsKeyStruck(60), false);
Check("the freshly struck keys do", IOHandle.IsKeyStruck(64) && IOHandle.IsKeyStruck(67), true);

Console.WriteLine();
Console.WriteLine("Releasing a key clears it, so the next note is answerable:");
IOHandle.ReleaseHeldNotes();
KeyDown(72);
IOHandle.SpendStruckKeys();
KeyUp(72);
Check("released key is not struck", IOHandle.IsKeyStruck(72), false);
KeyDown(72);
Check("pressed again it is", IOHandle.IsKeyStruck(72), true);

Console.WriteLine();
Console.WriteLine(failures == 0 ? "REPEATED NOTES OK" : $"{failures} CHECK(S) FAILED");
return failures == 0 ? 0 : 1;
