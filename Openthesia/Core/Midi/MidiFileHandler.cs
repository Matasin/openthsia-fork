using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Melanchall.DryWetMidi.Multimedia;
using Openthesia.Core.FileDialogs;
#if OT_WINDOWS
using Openthesia.Core.Plugins;
#endif
using Openthesia.Settings;

namespace Openthesia.Core.Midi;

public static class MidiFileHandler
{
    public static void LoadMidiFile(string filePath)
    {
        var midiFile = MidiFile.Read(filePath);
        MidiFileData.FileName = Path.GetFileName(filePath);
        MidiFileData.FilePath = Path.GetFullPath(filePath);
        LoadMidiFile(midiFile);
        RecentFilesManager.Add(filePath);
        Program._window.Title = $"Openthesia ({MidiFileData.FileName})";
    }

    public static void LoadMidiFile(MidiFile midi)
    {
        var midiFile = midi;

        MidiFileData.MidiFile = midiFile;
        MidiFileData.TempoMap = midiFile.GetTempoMap();
        MidiPlayer.SoundFontEngine?.ResetChannels(); // instruments the previous file selected must not stick

        /* Built per track instead of MidiFile.GetNotes() so every note keeps the track it came from;
           the rest of the app indexes into this exact order. */
        var tracked = midiFile.GetTrackChunks()
            .SelectMany((chunk, trackIndex) => chunk.GetNotes().Select(note => (note, trackIndex)))
            .OrderBy(entry => entry.note.Time)
            .ThenBy(entry => entry.note.NoteNumber)
            .ToList();

        // A key written twice at the same moment is one key struck once, however the file says it.
        var kept = DoubledNotes.KeptIndices(tracked.Select(entry => entry.note).ToList());

        MidiFileData.Notes = kept.Select(index => tracked[index].note).ToList();
        MidiFileData.NoteTracks = kept.Select(index => tracked[index].trackIndex).ToList();
        PedalHolds.TrimRetriggeredKeys(MidiFileData.Notes);
        PedalHolds.Trim(MidiFileData.Notes, MidiFileData.TempoMap);
        MidiFileData.RefreshRetriggeredNoteEnds();
        MidiChannels.Analyze(midiFile, MidiFileData.Notes);

        var practicePart = MidiFileData.Notes
            .Where(note => MidiChannels.IsPractice(note.Channel))
            .ToList();
        MidiFileData.SectionTimes = SectionDetector.Detect(midiFile, practicePart, MidiFileData.TempoMap);
        MidiFileData.BeatTimes = BeatGrid.Build(midiFile, MidiFileData.TempoMap);
        PracticeLoop.Clear();

        if (MidiPlayer.Playback != null)
        {
            MidiPlayer.Playback.Stop();
            MidiPlayer.Playback.EventPlayed -= IOHandle.OnEventReceived;

            PlaybackCurrentTimeWatcher.Instance.Stop();
            PlaybackCurrentTimeWatcher.Instance.CurrentTimeChanged -= MidiPlayer.OnCurrentTimeChanged;
            PlaybackCurrentTimeWatcher.Instance.RemovePlayback(MidiPlayer.Playback);
        }

        var playbackMidi = PlaybackMidi.Create(midiFile);
        MidiPlayer.Playback = DevicesManager.ODevice != null
            ? playbackMidi.GetPlayback(DevicesManager.ODevice) : playbackMidi.GetPlayback();

        MidiPlayer.Playback.TrackNotes = true;
        MidiPlayer.Playback.TrackProgram = true;
        MidiPlayer.Playback.EventPlayed += IOHandle.OnEventReceived;
        MidiPlayer.Playback.Finished += MidiPlayer.Playback_Finished;
        MidiPlayer.Playback.NoteCallback = NoteCallback.HandMutingNoteCallback;

        PlaybackCurrentTimeWatcher.Instance.AddPlayback(MidiPlayer.Playback, TimeSpanType.Midi);
        PlaybackCurrentTimeWatcher.Instance.CurrentTimeChanged += MidiPlayer.OnCurrentTimeChanged;
        PlaybackCurrentTimeWatcher.Instance.Start();
    }

    public static bool OpenMidiDialog()
    {
        var dialog = new OpenFileDialog()
        {
            Title = "Select a midi file",
            Filter = "midi files (*.mid)|*.mid"
        };
        dialog.ShowOpenFileDialog();

        if (dialog.Success && dialog.Files != null)
        {
            var file = new FileInfo(dialog.Files.First());
            //MidiFileData.FileName = file.Name;
            LoadMidiFile(file.FullName);
            return true;
        }
        return false;
    }
}
