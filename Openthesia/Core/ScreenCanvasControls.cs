using Openthesia.Core.Midi;
using Openthesia.Enums;

namespace Openthesia.Core;

public static class ScreenCanvasControls
{
    private static bool _upDirection;
    private static bool _showTextNotes;
    private static bool _showFingerings = true;
    private static bool _isLearningMode;
    private static bool _isEditMode;

    public static bool UpDirection => _upDirection;
    public static bool ShowTextNotes => _showTextNotes;
    public static bool ShowFingerings => _showFingerings;
    public static bool IsLearningMode => _isLearningMode;
    public static bool IsEditMode => _isEditMode;
    private static bool _leftHandActive = true;
    private static bool _rightHandActive = true;

    public static bool LeftHandActive { get => _leftHandActive; set => _leftHandActive = value; }

    public static bool RightHandActive { get => _rightHandActive; set => _rightHandActive = value; }

    /// <summary>For a toggle that writes straight into the flag, the way ImGui widgets want it.</summary>
    public static ref bool LeftHandActiveRef() => ref _leftHandActive;

    public static ref bool RightHandActiveRef() => ref _rightHandActive;


    private static float _fallSpeedVal = 2f;
    public static float FallSpeedVal => _fallSpeedVal;
    public static FallSpeeds FallSpeed { get; private set; } = FallSpeeds.Default;
    public static TextTypes TextType { get; private set; } = TextTypes.NoteName;

    public static void SetLearningMode(bool onoff)
    {
        _isLearningMode = onoff;
    }

    public static void SetEditMode(bool onoff)
    {
        if (_isEditMode && !onoff)
        {
            MidiEditing.FinishHandEdits();
        }

        _isEditMode = onoff;
    }

    public static void SetUpDirection(bool onoff)
    {
        _upDirection = onoff;
    }

    public static void SetTextNotes(bool onoff)
    {
        _showTextNotes = onoff;
    }

    public static void SetShowFingerings(bool onoff)
    {
        _showFingerings = onoff;
    }

    public static void SetFallSpeed(FallSpeeds speed)
    {
        switch (speed)
        {
            case FallSpeeds.Slow:
                _fallSpeedVal = 1;
                break;
            case FallSpeeds.Default:
                _fallSpeedVal = 2;
                break;
            case FallSpeeds.Fast:
                _fallSpeedVal = 3;
                break;
            case FallSpeeds.Faster:
                _fallSpeedVal = 4;
                break;
        }
        FallSpeed = speed;
        MidiPlayer.Timer = MidiPlayer.Seconds * 100 * _fallSpeedVal; // keeps in sync when changing speed
    }

    public static void SetTextType(TextTypes type)
    {
        TextType = type;
    }
}
