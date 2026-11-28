using Melanchall.DryWetMidi.Interaction;
using Melanchall.DryWetMidi.Multimedia;
using Openthesia.Core.SoundFonts;

namespace Openthesia.Core.Midi;

public static class MidiPlayer
{
    public static SoundFontPlayer? SoundFontEngine;
    public static Playback? Playback;
    public static MetricTimeSpan Time = new();
    public static float Seconds;
    public static float Milliseconds;
    public static long Microseconds;

    /// <summary>Whether the piece is running right now, which is what the falling notes follow.</summary>
    public static bool IsTimerRunning;

    /// <summary>
    /// Whether the player has asked for the piece to run. Practice mode stops the playback at every
    /// note it is waiting for, so a stopped playback on its own cannot tell a wait from a pause.
    /// </summary>
    public static bool IsPlaybackRequested { get; private set; }

    public static float Timer = 0;

    public static void OnCurrentTimeChanged(object? sender, PlaybackCurrentTimeChangedEventArgs e)
    {
        foreach (var playbackTime in e.Times)
        {
            var s = (MidiTimeSpan)playbackTime.Time;
            Time = TimeConverter.ConvertTo<MetricTimeSpan>((ITimeSpan)s, MidiFileData.TempoMap);
            Seconds = (float)Time.TotalSeconds;
            Milliseconds = (float)Time.TotalMilliseconds;
            Microseconds = Time.TotalMicroseconds;
        }
    }

    public static void Playback_Finished(object? sender, EventArgs e)
    {
        IsPlaybackRequested = false;
        StopTimer();
    }

    public static void StopTimer()
    {
        IsTimerRunning = false;
    }

    public static void StartTimer()
    {
        IsTimerRunning = true;
    }

    /// <summary>Starts the piece, or asks practice mode to let it run once the current note is answered.</summary>
    public static void RequestPlayback()
    {
        IsPlaybackRequested = true;
        Playback?.Start();
        IsTimerRunning = true;
    }

    public static void PausePlayback()
    {
        IsPlaybackRequested = false;
        Playback?.Stop();
        IsTimerRunning = false;
    }

    /// <summary>
    /// Stops the piece where it stands without giving up on running it: practice mode is waiting for
    /// a key. <see cref="ResumeIfRequested"/> picks it back up.
    /// </summary>
    public static void HoldPlayback()
    {
        if (!IsTimerRunning)
        {
            return;
        }

        Playback?.Stop();
        IsTimerRunning = false;
    }

    public static void ResumeIfRequested()
    {
        if (!IsPlaybackRequested || IsTimerRunning)
        {
            return;
        }

        Playback?.Start();
        IsTimerRunning = true;
    }

    /// <summary>Playback speed, 1 being the tempo the file was written at.</summary>
    public static double Speed
    {
        get => Playback?.Speed ?? 1;
        set
        {
            if (Playback != null)
            {
                Playback.Speed = value;
            }
        }
    }

    /// <summary>
    /// Runs the playback and stops it again, which is what makes it accept a time before it has
    /// played anything. Without it the falling notes and the sound start out of step.
    /// </summary>
    public static void Prime()
    {
        Playback?.Start();
        Playback?.Stop();
    }

    /// <summary>The playback's own clock, which is what decides when a note is due.</summary>
    public static double CurrentSeconds =>
        Playback?.GetCurrentTime<MetricTimeSpan>().TotalSeconds ?? 0;

    public static void MoveTo(double seconds)
    {
        Playback?.MoveToTime(new MetricTimeSpan((long)(seconds * 1_000_000)));
        Seconds = (float)seconds;
    }

    public static void ClearPlayback()
    {
        if (Playback == null)
            return;

        Playback.Stop();
        Playback.EventPlayed -= IOHandle.OnEventReceived;

        PlaybackCurrentTimeWatcher.Instance.Stop();
        PlaybackCurrentTimeWatcher.Instance.CurrentTimeChanged -= OnCurrentTimeChanged;
        PlaybackCurrentTimeWatcher.Instance.RemovePlayback(Playback);
        Playback = null;
        IsPlaybackRequested = false;
        IsTimerRunning = false;

        // Saved under this piece's name, so it must happen before the piece is let go.
        MidiEditing.FinishHandEdits();
        MidiFileData.ReleaseMidiFile();
    }
}
