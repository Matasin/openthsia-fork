using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Melanchall.DryWetMidi.Multimedia;
using Openthesia.Core.FileDialogs;
using Openthesia.Settings;
using Openthesia.Core.Platform;

namespace Openthesia.Core.Midi;

public static class MidiRecording
{
    /// <summary>Only exists while a recording is running.</summary>
    private static Recording? _recInstance;

    public static void StartRecording()
    {
        if (DevicesManager.IDevice == null)
        {
            NativeUi.MessageBox("To start recording select an input device from the settings window", "No input device enabled", MessageBoxIcon.Warning);
            return;
        }

        if (IsRecording())
        {
            return;
        }

        _recInstance = new Recording(TempoMap.Default, DevicesManager.IDevice);
        _recInstance.Start();
    }

    public static void StopRecording()
    {
        _recInstance?.Stop();
        _recInstance?.Dispose();
    }

    public static bool IsRecording()
    {
        if (_recInstance == null)
        {
            return false;
        }
        return _recInstance.IsRunning;
    }

    public static MidiFile? GetRecordedMidi()
    {
        return _recInstance?.ToFile();
    }

    public static void SaveRecordingToFile()
    {
        if (_recInstance == null)
        {
            NativeUi.MessageBox("No midi recording to save", "Warning", MessageBoxIcon.Warning);
            return;
        }

        StopRecording();

        var saveFileDialog = new SaveFileDialog();
        bool result = saveFileDialog.ShowDialog(filter: "Midi file (*.mid)\0*.mid", title: "Save recorded midi file");

        if (result)
        {
            var recordedMidi = GetRecordedMidi();
            recordedMidi?.Write(saveFileDialog.FileName, true);
        }
        else
        {
            NativeUi.MessageBox("Couldn't save recorded midi file at location", "Error saving midi file", MessageBoxIcon.Error);
        }
    }
}
