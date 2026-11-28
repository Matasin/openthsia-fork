using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

var path = args[0];
var midi = MidiFile.Read(path);

if (args.Length == 3 && args[1] == "--extract-piano")
{
    var extracted = Openthesia.Core.Midi.PianoPartExtractor.Extract(midi);
    extracted.Write(args[2], true);
    Console.WriteLine($"Wrote {extracted.GetNotes().Count()} piano notes to {args[2]}");
    return;
}

var tempoMap = midi.GetTempoMap();

Console.WriteLine($"File     : {Path.GetFileName(path)}");
Console.WriteLine($"Format   : {midi.OriginalFormat}, division {midi.TimeDivision}, duration {midi.GetDuration<MetricTimeSpan>()}");
Console.WriteLine();

var tracked = midi.GetTrackChunks()
    .SelectMany((chunk, trackIndex) => chunk.GetNotes().Select(note => (note, trackIndex)))
    .OrderBy(e => e.note.Time).ThenBy(e => e.note.NoteNumber)
    .ToList();

if (args.Length > 1)
{
    var comparisonMidi = MidiFile.Read(args[1]);
    var comparison = comparisonMidi.GetTrackChunks()
        .SelectMany(chunk => chunk.GetNotes())
        .OrderBy(note => note.Time)
        .ThenBy(note => note.NoteNumber)
        .ToList();
    int compared = Math.Min(tracked.Count, comparison.Count);
    int sameOrderedPitches = Enumerable.Range(0, compared)
        .Count(index => tracked[index].note.NoteNumber == comparison[index].NoteNumber);

    var sourceDivision = (TicksPerQuarterNoteTimeDivision)midi.TimeDivision;
    var comparisonDivision = (TicksPerQuarterNoteTimeDivision)comparisonMidi.TimeDivision;
    int sameMusicalStarts = Enumerable.Range(0, compared)
        .Count(index => tracked[index].note.Time * comparisonDivision.TicksPerQuarterNote ==
                        comparison[index].Time * sourceDivision.TicksPerQuarterNote);
    int sameMusicalLengths = Enumerable.Range(0, compared)
        .Count(index => tracked[index].note.Length * comparisonDivision.TicksPerQuarterNote ==
                        comparison[index].Length * sourceDivision.TicksPerQuarterNote);

    Console.WriteLine("Comparison:");
    Console.WriteLine($"  notes: {tracked.Count} vs {comparison.Count}");
    Console.WriteLine($"  same ordered pitches: {sameOrderedPitches}/{compared}");
    Console.WriteLine($"  same musical start positions: {sameMusicalStarts}/{compared}");
    Console.WriteLine($"  same written lengths: {sameMusicalLengths}/{compared}");
    Console.WriteLine();
}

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

/* The app drops a note the file writes twice and shortens a hold no two hands can keep as it loads,
   so every number below is measured against what it actually draws. */
var keptIndices = Openthesia.Core.Midi.DoubledNotes.KeptIndices(tracked.Select(e => e.note).ToList());
Console.WriteLine();
Console.WriteLine($"Notes written twice, dropped: {tracked.Count - keptIndices.Count}");
tracked = keptIndices.Select(i => tracked[i]).ToList();

Console.WriteLine();
Console.WriteLine($"Repeated-key tails shortened: {Openthesia.Core.Midi.PedalHolds.TrimRetriggeredKeys(tracked.Select(e => e.note).ToList())}");
Console.WriteLine($"Pedal-baked holds shortened: {Openthesia.Core.Midi.PedalHolds.Trim(tracked.Select(e => e.note).ToList(), tempoMap)}");

{
    var lengths = tracked.Select(e => e.note.LengthAs<MetricTimeSpan>(tempoMap).TotalSeconds).OrderBy(s => s).ToList();
    Console.WriteLine($"  shortest note now {lengths[0]:F3}s, under 0.15s: {lengths.Count(s => s < 0.15)}");
}

// The app analyses channels before splitting; the selected practice channel is the exact set of
// notes it asks the player to perform.
Openthesia.Core.Midi.MidiChannels.Analyze(midi, tracked.Select(e => e.note).ToList());
var practice = tracked
    .Where(entry => Openthesia.Core.Midi.MidiChannels.IsPractice(entry.note.Channel))
    .ToList();
var piano = practice.Select(entry => entry.note).ToList();
var pianoTracks = practice.Select(entry => entry.trackIndex).ToList();
Console.WriteLine();
Console.WriteLine($"App practice part, channel {Openthesia.Core.Midi.MidiChannels.PracticeChannel + 1}: " +
    $"{piano.Count} notes across {pianoTracks.Distinct().Count()} track(s)");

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

// The exact practice pipeline: assist unreachable inner harmony, split the remaining voices, then
// release pedal-written tails until the chosen hands can move. Re-splitting mirrors the app.
Openthesia.Core.Midi.HandSplitResult practiceSplit;
int handConflictTails = 0;
int trimmedInPass;
do
{
    practiceSplit = Openthesia.Core.Midi.HandSplitter.SplitPlayable(
        piano, pianoTracks);
    trimmedInPass = Openthesia.Core.Midi.PedalHolds.TrimHandConflicts(
        piano, practiceSplit.IsRightHand, practiceSplit.IsAssisted, tempoMap);
    handConflictTails += trimmedInPass;
} while (trimmedInPass > 0);

var requiredIndices = Enumerable.Range(0, piano.Count)
    .Where(index => !practiceSplit.IsAssisted[index])
    .ToList();
int overReach = 0;
int worstRequiredSpan = 0;
foreach (long time in piano.Select(note => note.Time).Distinct())
{
    var sounding = requiredIndices
        .Where(index => piano[index].Time <= time && piano[index].EndTime > time)
        .ToList();

    foreach (bool isRightHand in new[] { false, true })
    {
        var pitches = sounding
            .Where(index => practiceSplit.IsRightHand[index] == isRightHand)
            .Select(index => (int)piano[index].NoteNumber)
            .ToList();
        int span = pitches.Count > 1 ? pitches.Max() - pitches.Min() : 0;
        worstRequiredSpan = Math.Max(worstRequiredSpan, span);
        if (span > Openthesia.Core.Midi.HandSplitter.MaxHandSpan)
        {
            overReach++;
        }
    }
}

string NoteName(int pitch)
{
    string[] names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    return $"{names[pitch % 12]}{pitch / 12 - 1}";
}

var reportedOnset = piano
    .Select((note, index) => (Note: note, Index: index))
    .GroupBy(entry => entry.Note.Time)
    .OrderBy(onset => Math.Abs(
        TimeConverter.ConvertTo<MetricTimeSpan>(onset.Key, tempoMap).TotalSeconds - 24.935))
    .First();

Console.WriteLine();
Console.WriteLine("Practice pipeline:");
Console.WriteLine($"  assisted notes: {practiceSplit.IsAssisted.Count(value => value)}");
Console.WriteLine($"  hand-conflicting pedal tails shortened: {handConflictTails}");
Console.WriteLine($"  worst required hand span: {worstRequiredSpan} semitones");
Console.WriteLine($"  required hand spans over {Openthesia.Core.Midi.HandSplitter.MaxHandSpan}: {overReach}");
Console.WriteLine($"  around 00:24.935: {string.Join(", ", reportedOnset
    .Where(entry => !practiceSplit.IsAssisted[entry.Index])
    .Select(entry => $"{NoteName(entry.Note.NoteNumber)} {(practiceSplit.IsRightHand[entry.Index] ? "R" : "L")}"))}");

// --- how Openthesia splits the hands with only this track audible ---
var hands = Openthesia.Core.Midi.HandSplitter.Split(piano, pianoTracks);
int right = hands.Count(h => h), left = hands.Count - hands.Count(h => h);
Console.WriteLine();
Console.WriteLine($"Auto hand split on the app practice part: right {right}, left {left}");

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


// --- does the same figure keep changing hands? ---
Console.WriteLine();
Console.WriteLine("Hand flapping (identical pitch set at a later onset assigned to the other hand):");

var onsetGroups = piano.Select((n, i) => (Note: n, IsRight: hands[i]))
    .GroupBy(x => x.Note.Time)
    .OrderBy(g => g.Key)
    .Select(g => (Time: g.Key,
                  Key: string.Join(",", g.Select(x => (int)x.Note.NoteNumber).OrderBy(p => p)),
                  IsRight: g.First().IsRight,
                  Mixed: g.Select(x => x.IsRight).Distinct().Count() > 1))
    .ToList();

var lastHand = new Dictionary<string, bool>();
int flips = 0;
int shownFlips = 0;
foreach (var onset in onsetGroups)
{
    if (onset.Mixed) continue;
    if (lastHand.TryGetValue(onset.Key, out bool previous) && previous != onset.IsRight)
    {
        flips++;
        if (shownFlips++ < 6)
            Console.WriteLine($"  [{onset.Key}] at {TimeConverter.ConvertTo<MetricTimeSpan>(onset.Time, tempoMap)} " +
                $"switched to {(onset.IsRight ? "right" : "left")}");
    }
    lastHand[onset.Key] = onset.IsRight;
}
Console.WriteLine($"  total: {flips} of {onsetGroups.Count} onsets change the hand of a figure played before");

if (args.Length >= 3 && double.TryParse(args[1], out double fromSeconds) && double.TryParse(args[2], out double toSeconds))
{
    Console.WriteLine();
    Console.WriteLine($"Onsets between {fromSeconds}s and {toSeconds}s, hand by hand:");
    foreach (var group in piano.Select((n, i) => (Note: n, IsRight: hands[i])).GroupBy(x => x.Note.Time).OrderBy(g => g.Key))
    {
        double at = TimeConverter.ConvertTo<MetricTimeSpan>(group.Key, tempoMap).TotalSeconds;
        if (at < fromSeconds || at > toSeconds) continue;
        string leftNotes = string.Join(",", group.Where(x => !x.IsRight).Select(x => (int)x.Note.NoteNumber).OrderBy(p => p));
        string rightNotes = string.Join(",", group.Where(x => x.IsRight).Select(x => (int)x.Note.NoteNumber).OrderBy(p => p));
        Console.WriteLine($"  {at,7:F3}s  L [{leftNotes,-22}]  R [{rightNotes,-22}]");
    }
}

Console.WriteLine();
Console.WriteLine("First 16 onsets as the app colours them:");
foreach (var onset in onsetGroups.Take(16))
    Console.WriteLine($"  {TimeConverter.ConvertTo<MetricTimeSpan>(onset.Time, tempoMap),-12} [{onset.Key,-14}] -> {(onset.Mixed ? "split" : onset.IsRight ? "RIGHT" : "left ")}");


// --- what the user sees when no channel is muted: the split runs over every instrument ---
Console.WriteLine();
Console.WriteLine("=== ALL TRACKS AUDIBLE (no channel muted) ===");
var allNotes = tracked.Select(e => e.note).ToList();
var allTracks = tracked.Select(e => e.trackIndex).ToList();
var allHands = Openthesia.Core.Midi.HandSplitter.Split(allNotes, allTracks);
Console.WriteLine($"  right {allHands.Count(h => h)}, left {allHands.Count - allHands.Count(h => h)}");

var allOnsets = allNotes.Select((n, i) => (Note: n, IsRight: allHands[i]))
    .GroupBy(x => x.Note.Time)
    .OrderBy(g => g.Key)
    .Take(14)
    .ToList();
foreach (var g in allOnsets)
{
    var parts = g.OrderBy(x => (int)x.Note.NoteNumber)
        .Select(x => $"{(int)x.Note.NoteNumber}{(x.IsRight ? "R" : "l")}");
    Console.WriteLine($"  {TimeConverter.ConvertTo<MetricTimeSpan>(g.Key, tempoMap),-12} {string.Join(" ", parts)}");
}


Console.WriteLine();
Console.WriteLine("Structure markers available in this file:");
var meta = midi.GetTimedEvents().Select(t => t.Event).ToList();
Console.WriteLine($"  Marker events    : {meta.OfType<MarkerEvent>().Count()}");
Console.WriteLine($"  Text events      : {meta.OfType<TextEvent>().Count()}");
Console.WriteLine($"  CuePoint events  : {meta.OfType<CuePointEvent>().Count()}");
Console.WriteLine($"  Time signatures  : {meta.OfType<TimeSignatureEvent>().Count()} " +
    string.Join(", ", meta.OfType<TimeSignatureEvent>().Select(t => $"{t.Numerator}/{1 << t.Denominator}").Distinct()));
Console.WriteLine($"  Tempo changes    : {meta.OfType<SetTempoEvent>().Count()}");


Console.WriteLine();
foreach (var threshold in new[] { 0.8f, 1.0f, 1.2f, 1.5f, 2.0f })
{
    var found = Openthesia.Core.Midi.SectionDetector.Detect(midi, piano, tempoMap, threshold);
    Console.WriteLine($"  {threshold:0.0} sd: {found.Count} sections  " +
        string.Join(", ", found.Select(t => TimeSpan.FromSeconds(t).ToString(@"m\:ss"))));
}
Console.WriteLine($"  bars analysed: {Openthesia.Core.Midi.SectionDetector.LastBarCount}, " +
    $"peak novelty {(Openthesia.Core.Midi.SectionDetector.LastNovelty.Count > 0 ? Openthesia.Core.Midi.SectionDetector.LastNovelty.Max() : 0):0.000}");


var nov = Openthesia.Core.Midi.SectionDetector.LastNovelty;
Console.WriteLine("  novelty peaks:");
foreach (var (value, bar) in nov.Select((v, i) => (v, i)).OrderByDescending(x => x.v).Take(6))
{
    var t = TimeConverter.ConvertTo<MetricTimeSpan>(bar * 384L * 4, tempoMap);
    Console.WriteLine($"    bar {bar,3} at {t.Minutes}:{t.Seconds:00}  novelty {value:0.000}");
}


Console.WriteLine();
var duplicates = piano.GroupBy(n => ((int)n.NoteNumber, n.Time)).Where(g => g.Count() > 1).ToList();
Console.WriteLine($"Notes sharing a key and an onset: {duplicates.Count} groups, " +
    $"{duplicates.Sum(g => g.Count())} notes");
foreach (var g in duplicates.OrderBy(g => g.Key.Item2).Take(5))
    Console.WriteLine($"  key {g.Key.Item1} at {TimeConverter.ConvertTo<MetricTimeSpan>(g.Key.Time, tempoMap)} x{g.Count()}");
