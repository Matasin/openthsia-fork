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


// --- moments where one hand must hold notes wider than it can reach ---
Console.WriteLine();
Console.WriteLine("Overlap check (notes actually sounding together, not just shared onsets):");

var handed = piano.Select((n, i) => (Note: n, IsRight: hands[i])).ToList();
foreach (var isRight in new[] { true, false })
{
    var side = handed.Where(x => x.IsRight == isRight).Select(x => x.Note).OrderBy(n => n.Time).ToList();
    int worst = 0;
    long worstAt = 0;
    int bad = 0;
    for (int i = 0; i < side.Count; i++)
    {
        var sounding = side.Where(o => o.Time <= side[i].Time && o.EndTime > side[i].Time).ToList();
        int span = sounding.Max(n => (int)n.NoteNumber) - sounding.Min(n => (int)n.NoteNumber);
        if (span > 14) bad++;
        if (span > worst) { worst = span; worstAt = side[i].Time; }
    }
    Console.WriteLine($"  {(isRight ? "right" : "left"),-5}: worst simultaneous span {worst} semitones at " +
        $"{TimeConverter.ConvertTo<MetricTimeSpan>(worstAt, tempoMap)}, {bad} notes land in a span over 14");
}

// what does the file look like around the reported moment
Console.WriteLine();
Console.WriteLine("Onsets carrying F3 (53) with something 15+ semitones away sounding:");
int shown = 0;
foreach (var n in piano.Where(n => n.NoteNumber == 53).OrderBy(n => n.Time))
{
    var together = piano.Where(o => o.Time < n.EndTime && o.EndTime > n.Time && Math.Abs((int)o.NoteNumber - 53) >= 15).ToList();
    if (together.Count == 0 || shown++ >= 4) continue;
    Console.WriteLine($"  F3 at tick {n.Time} (len {n.Length}) with " +
        string.Join(", ", together.Select(o => $"{(int)o.NoteNumber} at tick {o.Time} (dt {o.Time - n.Time})")));
}
