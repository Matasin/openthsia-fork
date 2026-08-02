using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

var path = args[0];
var midi = MidiFile.Read(path);
var tempoMap = midi.GetTempoMap();

Console.WriteLine($"File     : {Path.GetFileName(path)}");
Console.WriteLine($"Format   : {midi.OriginalFormat}, division {midi.TimeDivision}, duration {midi.GetDuration<MetricTimeSpan>()}");
Console.WriteLine();

var tracked = midi.GetTrackChunks()
    .SelectMany((chunk, trackIndex) => chunk.GetNotes().Select(note => (note, trackIndex)))
    .OrderBy(e => e.note.Time).ThenBy(e => e.note.NoteNumber)
    .ToList();

var trackNames = midi.GetTrackChunks()
    .Select(c => c.Events.OfType<SequenceTrackNameEvent>().FirstOrDefault()?.Text ?? "(unnamed)")
    .ToList();

Console.WriteLine("Tracks:");
foreach (var group in tracked.GroupBy(e => e.trackIndex).OrderBy(g => g.Key))
{
    var notes = group.Select(e => e.note).ToList();
    Console.WriteLine($"  [{group.Key}] {trackNames[group.Key],-22} ch {(int)notes[0].Channel + 1,2}  {notes.Count,5} notes  " +
        $"range {notes.Min(n => (int)n.NoteNumber)}-{notes.Max(n => (int)n.NoteNumber)}  mean {notes.Average(n => (int)n.NoteNumber):F1}");
}

// --- the piano track on its own, which is what the user practises ---
int pianoTrack = tracked.GroupBy(e => e.trackIndex)
    .OrderByDescending(g => g.Count()).First().Key;
var piano = tracked.Where(e => e.trackIndex == pianoTrack).Select(e => e.note).ToList();
Console.WriteLine();
Console.WriteLine($"Piano track [{pianoTrack}] {trackNames[pianoTrack]}: {piano.Count} notes");

var chords = piano.GroupBy(n => n.Time).OrderBy(g => g.Key).ToList();
Console.WriteLine($"  onsets: {chords.Count}, largest simultaneous group: {chords.Max(c => c.Count())} notes");
var wide = chords.Where(c => c.Max(n => (int)n.NoteNumber) - c.Min(n => (int)n.NoteNumber) > 14).ToList();
Console.WriteLine($"  onsets spanning more than 14 semitones (two hands): {wide.Count} of {chords.Count}");
if (wide.Count > 0)
{
    var worst = wide.OrderByDescending(c => c.Max(n => (int)n.NoteNumber) - c.Min(n => (int)n.NoteNumber)).First();
    Console.WriteLine($"  widest: {worst.Max(n => (int)n.NoteNumber) - worst.Min(n => (int)n.NoteNumber)} semitones at " +
        $"{TimeConverter.ConvertTo<MetricTimeSpan>(worst.Key, tempoMap)}");
}

// --- how Openthesia splits the hands with only this track audible ---
var hands = Openthesia.Core.Midi.HandSplitter.Split(piano, Enumerable.Repeat(0, piano.Count).ToList());
int right = hands.Count(h => h), left = hands.Count - hands.Count(h => h);
Console.WriteLine();
Console.WriteLine($"Auto hand split on the piano track alone: right {right}, left {left}");

int Stretch(IEnumerable<Note> notes) => notes.Any()
    ? notes.Max(n => (int)n.NoteNumber) - notes.Min(n => (int)n.NoteNumber) : 0;

var pianoWithHand = piano.Select((n, i) => (Note: n, IsRight: hands[i])).ToList();
foreach (var isRight in new[] { true, false })
{
    var handChords = pianoWithHand.Where(x => x.IsRight == isRight)
        .GroupBy(x => x.Note.Time)
        .Select(g => g.Select(x => x.Note).ToList())
        .ToList();
    if (handChords.Count == 0) { Console.WriteLine($"  {(isRight ? "right" : "left"),-5}: no notes"); continue; }
    int over12 = handChords.Count(c => Stretch(c) > 12);
    Console.WriteLine($"  {(isRight ? "right" : "left"),-5}: {handChords.Sum(c => c.Count),5} notes, {handChords.Count,4} onsets, " +
        $"max stretch {handChords.Max(Stretch),2} semitones, {over12} onsets wider than an octave");
}
