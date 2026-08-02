#if OT_WINDOWS
using Openthesia.Core.Midi;
using Openthesia.Settings;
using ScreenRecorderLib;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vanara.PInvoke;
using Openthesia.Core.Platform;

namespace Openthesia.Core;

public static class ScreenRecorder
{
    public static Recorder Recording { get; private set; }
    public static RecorderStatus Status { get; private set; }

    public static void StartRecording()
    {
        string fileName = MidiFileData.FileName.Replace(".mid", string.Empty);
        string date = DateTime.Now.ToString().Replace("/", "-").Replace(':', '.');
        string videoPath = Path.Combine(CoreSettings.VideoRecDestFolder, $"{fileName} {date}.mp4");

        var sources = new List<RecordingSourceBase>
        {
            new WindowRecordingSource(Program._window.Handle)
        };

        var options = new RecorderOptions
        {
            AudioOptions = new AudioOptions
            {
                IsAudioEnabled = true,
                IsOutputDeviceEnabled = true,
            },
            SourceOptions = new SourceOptions() {
                RecordingSources = sources
            },
            VideoEncoderOptions = new VideoEncoderOptions() {
                Framerate = CoreSettings.VideoRecFramerate
            },
        };

        Recording = Recorder.CreateRecorder(options);

        Recording.OnRecordingComplete += OnRecordingComplete;
        Recording.OnRecordingFailed += OnRecordingFailed;
        Recording.OnStatusChanged += OnStatusChanged;

        //Record to a file
        Recording.Record(videoPath);
    }

    public static void EndRecording()
    {
        Recording.Stop();
    }

    private static void OnRecordingComplete(object sender, RecordingCompleteEventArgs e)
    {
        if (CoreSettings.VideoRecOpenDestFolder)
        {
            Process.Start("explorer.exe", Path.GetDirectoryName(e.FilePath));
        }

        if (CoreSettings.VideoRecAutoPlay)
        {
            Process.Start("explorer.exe", e.FilePath);
        }
    }

    private static void OnRecordingFailed(object sender, RecordingFailedEventArgs e)
    {
        NativeUi.MessageBox(e.Error, "Recording Failed", MessageBoxIcon.Error);
    }

    private static void OnStatusChanged(object sender, RecordingStatusEventArgs e)
    {
        Status = e.Status;
    }
}
#else
using Openthesia.Core.Platform;

namespace Openthesia.Core;

public enum RecorderStatus
{
    Idle,
    Recording,
    Paused,
    Finishing
}

/// <summary>
/// ScreenRecorderLib is built on Windows Media Foundation, so video capture is unavailable
/// outside Windows. Everything else in Openthesia keeps working.
/// </summary>
public static class ScreenRecorder
{
    public static RecorderStatus Status => RecorderStatus.Idle;

    public static void StartRecording()
    {
        NativeUi.MessageBox("Video recording is only available on Windows.", "Not supported", MessageBoxIcon.Warning);
    }

    public static void EndRecording()
    {
    }
}
#endif
