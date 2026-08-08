using IconFonts;
using ImGuiNET;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Openthesia.Core;
using Openthesia.Core.Midi;
using Openthesia.Core.SoundFonts;
using Openthesia.Enums;
using Openthesia.Settings;
using Openthesia.Ui.Helpers;
using System.Numerics;
using Veldrid;
#if OT_WINDOWS
using ScreenRecorderLib;
#endif
using Note = Melanchall.DryWetMidi.Interaction.Note;
using static Openthesia.Core.ScreenCanvasControls;
#if OT_WINDOWS
using Openthesia.Core.Plugins;
#endif
using Openthesia.Core.FileDialogs;
using Openthesia.Core.Platform;

namespace Openthesia.Ui;

public class ScreenCanvas
{
    public static Vector2 CanvasPos { get; private set; }

    // controls state to handle top bar hiding
    private static bool _leftHandColorPicker;
    private static bool _rightHandColorPicker;
    private static bool _comboFallSpeed;
    private static bool _comboPlaybackSpeed;
    private static bool _comboChannels;
    private static bool _practicePanelOpen = true;

    private const float MinPlaybackSpeed = 0.25f;
    private const float MaxPlaybackSpeed = 2f;
    private const float PlaybackSpeedStep = 0.05f;
    private static bool _comboSoundFont;
    private static bool _comboPlugins;

    private static Vector2 _rectStart;
    private static Vector2 _rectEnd;
    private static bool _isRectMode;
    private static bool _isRightRect;
    private static bool _isHoveringTextBtn;
    private static bool _isProgressBarHovered;
    private static float _panVelocity;
    private static bool _isProgressBarActive;

    private static void RenderGrid()
    {
        var drawList = ImGui.GetWindowDrawList();
        for (int key = 0; key < 52; key++)
        {
            if (key % 7 == 2)
            {
                drawList.AddLine(CanvasPos + new Vector2(key * PianoRenderer.Width, 0),
                    new(PianoRenderer.P.X + key * PianoRenderer.Width, PianoRenderer.P.Y), ImGui.GetColorU32(new Vector4(Vector3.One, 0.08f)), 2);
            }
            else if (key % 7 == 5)
            {
                drawList.AddLine(CanvasPos + new Vector2(key * PianoRenderer.Width, 0),
                    new(PianoRenderer.P.X + key * PianoRenderer.Width, PianoRenderer.P.Y), ImGui.GetColorU32(new Vector4(Vector3.One, 0.06f)));
            }
        }
    }

    private static bool IsRectInside(Vector2 aMin, Vector2 aMax, Vector2 bMin, Vector2 bMax)
    {
        return aMin.X >= bMin.X && aMax.X <= bMax.X && aMin.Y >= bMin.Y && aMax.Y <= bMax.Y;
    }

    private static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * t;
    }
    
    /// <summary>Everything outside the part being practised: heard, shown faintly, never waited for.</summary>
    private static readonly Vector4 _backingNoteCol = new(0.42f, 0.47f, 0.56f, 0.55f);

    /// <summary>Keys practice mode is waiting for right now, so a wrong key can be shown as wrong.</summary>
    private static readonly HashSet<int> _keysAskedFor = new();

    /// <summary>
    /// Keys the app is waiting for that are already held down. A repeated note needs the key struck
    /// again, and without saying so the app looks stuck: the key is down and nothing happens.
    /// </summary>
    private static readonly HashSet<int> _keysNeedingRestrike = new();

    /// <summary>Keys whose next note is due this frame, and keys let go before a note was held out.</summary>
    private static readonly HashSet<int> _keysArrived = new();
    private static readonly HashSet<int> _keysReleasedEarly = new();

    public static bool NeedsRestrike(int noteNumber) => _keysNeedingRestrike.Contains(noteNumber);

    /// <summary>
    /// Which moment of the piece each key's current strike was spent on. Keyed by the onset rather
    /// than the note, because files routinely carry the same key twice at the same instant and one
    /// press of a key is what plays all of them.
    /// </summary>
    private static readonly Dictionary<int, (int Strike, long Onset)> _strikeClaims = new();

    public static void ForgetStrikeClaims() => _strikeClaims.Clear();

    /// <summary>
    /// True when the key is down and its current strike either already answered this note or has not
    /// answered any note yet. A note held over from the note before cannot answer again.
    /// </summary>
    public static bool IsAnsweredByStrike(long onset, int noteNumber)
    {
        if (!IOHandle.Keyboard.IsPressed(noteNumber))
        {
            return false;
        }

        int strike = IOHandle.Keyboard.StrikeCount(noteNumber);
        if (_strikeClaims.TryGetValue(noteNumber, out var claim) && claim.Strike == strike)
        {
            return claim.Onset == onset;
        }

        _strikeClaims[noteNumber] = (strike, onset);
        return true;
    }

    public static bool IsKeyAskedFor(int noteNumber) => _keysAskedFor.Contains(noteNumber);

    public static bool IsWrongKey(int noteNumber) =>
        IsLearningMode && _keysAskedFor.Count > 0 && !_keysAskedFor.Contains(noteNumber);

    /// <summary>
    /// Scores the strikes that arrived since the last frame against the keys practice mode is asking
    /// for. Both halves belong on the render thread: the asked-for set is emptied and refilled every
    /// frame, so a strike scored the instant it arrives is scored against whatever the set happened
    /// to hold at that moment — as easily nothing at all as the answer the player just gave.
    /// </summary>
    private static void ScoreStrikes()
    {
        // Nothing was being asked for, so nothing the player did was either an answer or a mistake.
        if (_keysAskedFor.Count == 0)
        {
            return;
        }

        foreach (int noteNumber in IOHandle.Keyboard.NewStrikes)
        {
            if (_keysAskedFor.Contains(noteNumber))
            {
                PracticeStats.CountCorrect();
            }
            else
            {
                PracticeStats.CountWrong();
            }
        }
    }

    private static bool IsBackingNote(int index) =>
        !MidiChannels.IsPractice(MidiFileData.Notes[index].Channel);

    private static bool IsNoteEnabled(int index)
    {
        if (IsBackingNote(index))
        {
            return false;
        }

        return LeftRightData.S_IsRightNote[index] && RightHandActive ||
               !LeftRightData.S_IsRightNote[index] && LeftHandActive;
    }

    private static Vector4 GetNoteColor(int index)
    {
        if (IsBackingNote(index))
        {
            return _backingNoteCol;
        }

        if (LeftRightData.S_IsRightNote[index])
        {
            return RightHandActive ? ThemeManager.RightHandCol : ThemeManager.MainBgCol;
        }
        return LeftHandActive ? ThemeManager.LeftHandCol : ThemeManager.MainBgCol;
    }

    private static uint GetSharpColor(int index)
    {
        var color = IsBackingNote(index) || IsNoteEnabled(index)
            ? ImGuiUtils.DarkenColor(GetNoteColor(index), 0.4f)
            : ThemeManager.MainBgCol;
        return ImGui.GetColorU32(color);
    }

    private static void DrawInputNotes()
    {
        IOHandle.ApplyPlayModeInput();

        var speed = 100f * ImGui.GetIO().DeltaTime * FallSpeedVal;
        var drawList = ImGui.GetWindowDrawList();

        int index = 0;
        List<IOHandle.NoteRect> toRemove = new();
        foreach (var note in IOHandle.NoteRects.ToArray())
        {
            float py1;
            float py2;

            //int idx = IOHandle.NoteRects.IndexOf(note);

            var n = IOHandle.NoteRects[index];
            n.Time += speed;
            IOHandle.NoteRects[index] = n;

            var length = note.WasReleased ? note.FinalTime : note.Time;

            py1 = note.PY1 - note.Time;
            py2 = note.PY2 + length - note.Time;

            if (py2 < 0)
            {
                toRemove.Add(note);
                //IOHandle.NoteRects.Remove(note);
                index++;
                continue;
            }

            if (note.IsBlack)
            {
                if (CoreSettings.NeonFx)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float thickness = i * 2;
                        float alpha = 0.2f + (3 - i) * 0.2f;
                        uint color = ImGui.GetColorU32(new Vector4(ThemeManager.RightHandCol.X, ThemeManager.RightHandCol.Y, ThemeManager.RightHandCol.Z, alpha) * 0.5f * 0.7f);
                        drawList.AddRect(
                            new(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault((SevenBitNumber)note.KeyNum, 0) * PianoRenderer.Width + PianoRenderer.Width * 3 / 4 - 1, py1 - 1),
                            new(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault((SevenBitNumber)note.KeyNum, 0) * PianoRenderer.Width + PianoRenderer.Width * 5 / 4 + 1, py2 + 1),
                            color,
                            CoreSettings.NoteRoundness,
                            0,
                            thickness
                        );
                    }
                }
                else
                {
                    uint color = ImGui.GetColorU32(new Vector4(Vector3.Zero, 1f) * 0.5f);
                    drawList.AddRect(
                        new Vector2(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault((SevenBitNumber)note.KeyNum, 0) * PianoRenderer.Width + PianoRenderer.Width * 3 / 4 - 1, py1 - 1),
                        new Vector2(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault((SevenBitNumber)note.KeyNum, 0) * PianoRenderer.Width + PianoRenderer.Width * 5 / 4 + 1, py2 + 1),
                        color,
                        CoreSettings.NoteRoundness,
                        0,
                        1f
                    );
                }

                drawList.AddRectFilled(new(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault((SevenBitNumber)note.KeyNum, 0) * PianoRenderer.Width + PianoRenderer.Width * 3 / 4, py1),
                  new(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault((SevenBitNumber)note.KeyNum, 0) * PianoRenderer.Width + PianoRenderer.Width * 5 / 4, py2),
                  ImGui.GetColorU32(ThemeManager.RightHandCol * 0.7f), CoreSettings.NoteRoundness, ImDrawFlags.RoundCornersAll);
            }
            else
            {
                if (CoreSettings.NeonFx)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float thickness = i * 2;
                        float alpha = 0.2f + (3 - i) * 0.2f;
                        uint color = ImGui.GetColorU32(new Vector4(ThemeManager.RightHandCol.X, ThemeManager.RightHandCol.Y, ThemeManager.RightHandCol.Z, alpha) * 0.5f);
                        drawList.AddRect(
                            new(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault((SevenBitNumber)note.KeyNum, 0) * PianoRenderer.Width - 1, py1 - 1),
                            new(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault((SevenBitNumber)note.KeyNum, 0) * PianoRenderer.Width + PianoRenderer.Width + 1, py2 + 1),
                            color,
                            CoreSettings.NoteRoundness,
                            0,
                            thickness
                        );
                    }
                }
                else
                {
                    uint color = ImGui.GetColorU32(new Vector4(Vector3.Zero, 1f) * 0.5f);
                    drawList.AddRect(
                        new Vector2(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault((SevenBitNumber)note.KeyNum, 0) * PianoRenderer.Width - 1, py1 - 1),
                        new Vector2(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault((SevenBitNumber)note.KeyNum, 0) * PianoRenderer.Width + PianoRenderer.Width + 1, py2 + 1),
                        color,
                        CoreSettings.NoteRoundness,
                        0,
                        1f
                    );
                }

                drawList.AddRectFilled(new(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault((SevenBitNumber)note.KeyNum, 0) * PianoRenderer.Width, py1),
                    new(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault((SevenBitNumber)note.KeyNum, 0) * PianoRenderer.Width + PianoRenderer.Width, py2),
                    ImGui.GetColorU32(ThemeManager.RightHandCol), CoreSettings.NoteRoundness, ImDrawFlags.RoundCornersAll);
            }
            index++;
        }

        if (toRemove.Count > 0)
        {
            IOHandle.NoteRects.RemoveRange(0, toRemove.Count - 1);
            IOHandle.NoteRects.RemoveAt(0);
        }
    }

    private static void DrawPlaybackNotes()
    {
        var drawList = ImGui.GetWindowDrawList();

        if (MidiPlayer.IsTimerRunning)
        {
            MidiPlayer.Timer += ImGui.GetIO().DeltaTime * 100f * (float)MidiPlayer.Playback.Speed * FallSpeedVal;
        }

        int index = 0;
        var notes = MidiFileData.Notes;
        bool missingNote = false;
        _keysAskedFor.Clear();
        _keysNeedingRestrike.Clear();
        _keysArrived.Clear();
        _keysReleasedEarly.Clear();
        foreach (Note note in notes)
        {
            if (MidiChannels.IsMuted(note.Channel))
            {
                index++;
                continue;
            }

            var time = (float)note.TimeAs<MetricTimeSpan>(MidiFileData.TempoMap).TotalSeconds * FallSpeedVal;
            var length = (float)note.LengthAs<MetricTimeSpan>(MidiFileData.TempoMap).TotalSeconds * FallSpeedVal;
            var col = GetNoteColor(index);
            
            // color opacity based on note velocity
            if (CoreSettings.UseVelocityAsNoteOpacity)
            {
                col.W = note.Velocity * 1.27f / 161.29f;
                col.W = Math.Clamp(col.W, 0.3f, 1f); // we clamp it so they don't disappear with lower velocities
            }

            float py1;
            float py2;
            if (UpDirection && !IsLearningMode && !IsEditMode)
            {
                py1 = PianoRenderer.P.Y + time * 100 - MidiPlayer.Timer;
                py2 = PianoRenderer.P.Y + time * 100 + length * 100 - MidiPlayer.Timer;

                // skip notes outside of screen to save performance
                if (py1 > PianoRenderer.P.Y || py2 < 0)
                {
                    index++;
                    continue;
                }
            }
            else
            {
                py1 = PianoRenderer.P.Y - time * 100 + MidiPlayer.Timer;
                py2 = PianoRenderer.P.Y - time * 100 + length * 100 + MidiPlayer.Timer;

                py1 -= length * 100;
                py2 -= length * 100;

                if (IsLearningMode)
                {
                    /* Notes are only checked while they overlap the keyboard line, but they move a
                       whole frame's worth of pixels between checks. A window narrower than that step
                       is jumped over, and the note then plays without ever waiting for the key. */
                    float frameStep = ImGui.GetIO().DeltaTime * 100f * (float)MidiPlayer.Playback.Speed * FallSpeedVal;
                    float triggerWindow = Math.Max(1.5f, frameStep) + 0.01f;

                    /* One frame's worth on either side of the line. A note is checked at most a
                       frame after it arrives, and a note starting at time zero is already past the
                       line by the first check, so a window that stops at the line never catches it. */
                    bool hasArrived = py2 >= PianoRenderer.P.Y - triggerWindow && py2 <= PianoRenderer.P.Y + triggerWindow;

                    /* A tap is not playing a long note. The key has to stay down for the share of
                       the note's length set in Settings, measured as the block crossing the line. */
                    float requiredHold = length * 100f * (CoreSettings.HoldStrictness / 100f);
                    bool mustStillHold = requiredHold > triggerWindow
                                         && py2 > PianoRenderer.P.Y + triggerWindow
                                         && py2 <= PianoRenderer.P.Y + requiredHold;

                    if ((hasArrived || mustStillHold) && IsNoteEnabled(index))
                    {
                        _keysAskedFor.Add(note.NoteNumber);
                    }

                    if (hasArrived)
                    {
                        /* Once the next note on this key is due, the one before it stops being held
                           against the player: otherwise the old note wants the key down while the new
                           one wants it struck again, and neither can be answered. */
                        _keysArrived.Add(note.NoteNumber);
                    }
                    else if (mustStillHold && IsNoteEnabled(index)
                             && !IOHandle.Keyboard.IsPressed(note.NoteNumber))
                    {
                        _keysReleasedEarly.Add(note.NoteNumber);
                    }

                    if (hasArrived)
                    {
                        if (IsNoteEnabled(index) && !IsAnsweredByStrike(note.Time, note.NoteNumber))
                        {
                            if (IOHandle.Keyboard.IsPressed(note.NoteNumber))
                            {
                                _keysNeedingRestrike.Add(note.NoteNumber);
                            }

                            missingNote = true;
                            MidiPlayer.StopTimer();
                            MidiPlayer.Playback.Stop();

                            if (note.NoteName.ToString().EndsWith("Sharp"))
                            {
                                var v3 = new Vector3(col.X, col.Y, col.Z);
                                ImGui.GetForegroundDrawList().AddCircleFilled(new(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width * 3 / 4 + 10,
                                    py2 + PianoRenderer.Height / 1.7f), 7, ImGui.GetColorU32(new Vector4(v3, 1)));
                            }
                            else
                            {
                                ImGui.GetForegroundDrawList().AddCircleFilled(new(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width / 2,
                                    py2 + PianoRenderer.Height / 1.2f), 7, ImGui.GetColorU32(col));
                            }
                        }
                    }
                }

                if (IsEditMode && !_isProgressBarHovered && !_isProgressBarActive)
                {
                    if (ImGui.GetIO().KeyCtrl && ImGui.IsMouseDown(ImGuiMouseButton.Left) && !_isRectMode)
                    {
                        _rectStart = ImGui.GetMousePos();
                        _isRightRect = false;
                        _isRectMode = true;
                    }

                    if (ImGui.GetIO().KeyCtrl && ImGui.IsMouseDown(ImGuiMouseButton.Right) && !_isRectMode)
                    {
                        _rectStart = ImGui.GetMousePos();
                        _isRightRect = true;
                        _isRectMode = true;
                    }

                    if (_isRectMode)
                    {
                        // only allow rect going top-left
                        if (ImGui.GetMousePos().Y > _rectStart.Y || ImGui.GetMousePos().X > _rectStart.X)
                        {
                            _isRectMode = false;
                        }

                        Vector4 rectCol = _isRightRect ? ThemeManager.RightHandCol : ThemeManager.LeftHandCol;
                        var v3 = new Vector3(rectCol.X, rectCol.Y, rectCol.Z);
                        ImGui.GetWindowDrawList().AddRectFilled(_rectStart, ImGui.GetMousePos(), ImGui.GetColorU32(new Vector4(v3, .005f)));

                        float rpx1;
                        float rpx2;
                        if (note.NoteName.ToString().EndsWith("Sharp"))
                        {
                            rpx1 = PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width * 3 / 4;
                            rpx2 = PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width * 5 / 4;
                        }
                        else
                        {
                            rpx1 = PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width;
                            rpx2 = PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width;
                        }

                        bool isInside = IsRectInside(_rectStart, ImGui.GetMousePos(), new(rpx1, py1), new(rpx2, py2));
                        if (isInside)
                        {
                            MidiEditing.SetRightHand(index, _isRightRect);
                        }
                    }

                    if ((ImGui.IsMouseReleased(ImGuiMouseButton.Left) || ImGui.IsMouseReleased(ImGuiMouseButton.Right)) && _isRectMode)
                    {
                        MidiEditing.SaveData();
                        _rectEnd = ImGui.GetMousePos();
                        _isRectMode = false;
                    }

                    if (note.NoteName.ToString().EndsWith("Sharp"))
                    {
                        if (ImGui.IsMouseHoveringRect(new(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width * 3 / 4, py1),
                            new(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width * 5 / 4, py2)))
                        {
                            if (ShowTextNotes)
                            {
                                Drawings.NoteTooltip($"Note: {note.NoteName}\nOctave: {note.Octave}\nVelocity: {note.Velocity}" +
                                    $"\nNumber: {note.NoteNumber}\nRight Hand: {LeftRightData.S_IsRightNote[index]}");
                            }

                            HandleFingerInput(index);

                            if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && !_isRectMode)
                            {
                                // set left
                                MidiEditing.SetRightHand(index, false);
                                MidiEditing.SaveData();
                            }
                            else if (ImGui.IsMouseDown(ImGuiMouseButton.Right) && !_isRectMode)
                            {
                                // set right
                                MidiEditing.SetRightHand(index, true);
                                MidiEditing.SaveData();
                            }
                        }
                    }
                    else
                    {
                        if (ImGui.IsMouseHoveringRect(new(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width, py1),
                            new(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width, py2)))
                        {
                            if (ShowTextNotes)
                            {
                                Drawings.NoteTooltip($"Note: {note.NoteName}\nOctave: {note.Octave}\nVelocity: {note.Velocity}" +
                                    $"\nNumber: {note.NoteNumber}\nRight Hand: {LeftRightData.S_IsRightNote[index]}");
                            }

                            HandleFingerInput(index);

                            if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && !_isRectMode)
                            {
                                // set left
                                MidiEditing.SetRightHand(index, false);
                                MidiEditing.SaveData();
                            }
                            else if (ImGui.IsMouseDown(ImGuiMouseButton.Right) && !_isRectMode)
                            {
                                // set right
                                MidiEditing.SetRightHand(index, true);
                                MidiEditing.SaveData();
                            }
                        }
                    }
                }
                else
                {
                    // Disable rect mode when the progress bar is hovered or active
                    _isRectMode = false;
                }

                // skip notes outside of screen to save performance
                if (py2 < 0 || py1 > PianoRenderer.P.Y)
                {
                    index++;
                    continue;
                }
            }

            if (note.NoteName.ToString().EndsWith("Sharp"))
            {
                if (CoreSettings.NeonFx)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float thickness = i * 2;
                        float alpha = 0.2f + (3 - i) * 0.2f;
                        uint color = ImGui.GetColorU32(new Vector4(col.X, col.Y, col.Z, alpha) * 0.5f * 0.7f);
                        drawList.AddRect(
                            new(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width * 3 / 4 - 1, py1 - 1),
                            new(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width * 5 / 4 + 1, py2 + 1),
                            color,
                            CoreSettings.NoteRoundness,
                            0,
                            thickness
                        );
                    }
                }
                else
                {
                    uint color = ImGui.GetColorU32(new Vector4(Vector3.Zero, 1f) * 0.5f);
                    drawList.AddRect(
                        new Vector2(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width * 3 / 4 - 1, py1 - 1),
                        new Vector2(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width * 5 / 4 + 1, py2 + 1),
                        color,
                        CoreSettings.NoteRoundness,
                        0,
                        1f
                    );
                }

                drawList.AddRectFilled(new(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width * 3 / 4, py1),
                      new(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width * 5 / 4, py2),
                      GetSharpColor(index), CoreSettings.NoteRoundness, ImDrawFlags.RoundCornersAll);

                if (MidiEditing.GetFinger(index) > 0)
                {
                    DrawFingerLabel(drawList, index,
                        PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width,
                        py1, py2);
                }

                if (ShowTextNotes)
                {
                    ImGui.PushFont(FontController.Font16_Icon12);
                    string noteInfo = Drawings.GetNoteTextAs(TextType, note);
                    
                    if (TextType == TextTypes.NoteName)
                        noteInfo = noteInfo.Replace("Sharp", "#");
                    var textSize = ImGui.CalcTextSize(noteInfo) / 2;
                    var pos = new Vector2(PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width - textSize.X + 1,
                        py2 - length * 100 / 2 - textSize.Y);

                    drawList.AddText(pos + new Vector2(1), ImGui.GetColorU32(new Vector4(0, 0, 0, 1)), noteInfo);
                    drawList.AddText(pos, ImGui.GetColorU32(Vector4.One), noteInfo);
                    ImGui.PopFont();
                }
            }
            else
            {
                if (CoreSettings.NeonFx)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float thickness = i * 2;
                        float alpha = 0.2f + (3 - i) * 0.2f;
                        uint color = ImGui.GetColorU32(new Vector4(col.X, col.Y, col.Z, alpha) * 0.5f);
                        drawList.AddRect(
                            new(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width - 1, py1 - 1),
                            new(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width + 1, py2 + 1),
                            color,
                            CoreSettings.NoteRoundness,
                            0,
                            thickness
                        );
                    }
                }
                else
                {
                    uint color = ImGui.GetColorU32(new Vector4(Vector3.Zero, 1f) * 0.5f);
                    drawList.AddRect(
                        new Vector2(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width - 1, py1 - 1),
                        new Vector2(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width + 1, py2 + 1),
                        color,
                        CoreSettings.NoteRoundness,
                        0,
                        1f
                    );
                }

                drawList.AddRectFilled(new(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width, py1),
                    new(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width, py2),
                    ImGui.GetColorU32(col), CoreSettings.NoteRoundness, ImDrawFlags.RoundCornersAll);

                if (MidiEditing.GetFinger(index) > 0)
                {
                    DrawFingerLabel(drawList, index,
                        PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width / 2,
                        py1, py2);
                }

                if (ShowTextNotes)
                {
                    ImGui.PushFont(FontController.Font16_Icon12);
                    string noteInfo = Drawings.GetNoteTextAs(TextType, note);
                    var pos = new Vector2(PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width / 2 - ImGui.CalcTextSize(noteInfo).X / 2,
                        py2 - length * 100 / 2 - ImGui.CalcTextSize(noteInfo).Y / 2);
                    drawList.AddText(pos + new Vector2(1), ImGui.GetColorU32(new Vector4(0, 0, 0, 1)), noteInfo);
                    drawList.AddText(pos, ImGui.GetColorU32(Vector4.One), noteInfo);
                    ImGui.PopFont();
                }
            }
            index++;
        }
        if (IsLearningMode)
        {
            ScoreStrikes();
        }

        // letting a note go too early only counts while nothing new is asking for that key
        if (IsLearningMode && !missingNote && _keysReleasedEarly.Except(_keysArrived).Any())
        {
            missingNote = true;
            MidiPlayer.StopTimer();
            MidiPlayer.Playback.Stop();
        }

        if (IsLearningMode && !MidiPlayer.IsTimerRunning && !missingNote)
        {
            MidiPlayer.StartTimer();
            MidiPlayer.Playback.Start();
        }
    }

    private static void GetPlaybackInputs()
    {
        if (!IsLearningMode && !_isHoveringTextBtn)
        {
            if (ImGui.GetIO().MouseWheel < 0)
            {
                float speed = (float)(MidiPlayer.Playback.Speed - 0.25f);
                float cValue = Math.Clamp(speed, 0.25f, 4);
                MidiPlayer.Playback.Speed = cValue;
            }
            else if (ImGui.GetIO().MouseWheel > 0)
            {
                float speed = (float)(MidiPlayer.Playback.Speed + 0.25f);
                float cValue = Math.Clamp(speed, 0.25f, 4);
                MidiPlayer.Playback.Speed = cValue;
            }
        }

        var panButton = IsEditMode ? ImGuiMouseButton.Middle : ImGuiMouseButton.Right;
        if (ImGui.IsMouseHoveringRect(Vector2.Zero, new(ImGui.GetIO().DisplaySize.X, PianoRenderer.P.Y)) && ImGui.IsMouseDown(panButton))
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNS);
            const float interpolationFactor = 0.05f;
            const float decelerationFactor = 0.75f;
            float mouseDeltaY = ImGui.GetIO().MouseDelta.Y;
            if (UpDirection) mouseDeltaY = -mouseDeltaY;
            _panVelocity = Lerp(_panVelocity, mouseDeltaY, interpolationFactor);
            _panVelocity *= decelerationFactor;
            float targetTime = Math.Clamp(MidiPlayer.Seconds + _panVelocity, 0, (float)MidiPlayer.Playback.GetDuration<MetricTimeSpan>().TotalSeconds);
            var newTime = Lerp(MidiPlayer.Seconds, targetTime, interpolationFactor);
            long ms = (long)(newTime * 1000000);
            MidiPlayer.Playback.MoveToTime(new MetricTimeSpan(ms));
            MidiPlayer.Seconds = newTime;
            MidiPlayer.Timer = MidiPlayer.Seconds * 100 * FallSpeedVal;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Space, false))
        {
            MidiPlayer.IsTimerRunning = !MidiPlayer.IsTimerRunning;
            if (MidiPlayer.IsTimerRunning)
            {
                MidiPlayer.Playback.Start();
            }
            else
            {
                MidiPlayer.Playback.Stop();
            }
        }

        if (ImGui.IsKeyPressed(ImGuiKey.R, false) && !CoreSettings.KeyboardInput && !IsLearningMode && !IsEditMode)
        {
            SetUpDirection(!UpDirection);
        }

        if (ImGui.IsKeyPressed(ImGuiKey.T, false) && !CoreSettings.KeyboardInput)
        {
            SetTextNotes(!ShowTextNotes);
        }

        if (ImGui.IsKeyPressed(ImGuiKey.RightArrow))
        {
            float n = ImGui.GetIO().KeyCtrl ? 0.1f : 1f;
            var newTime = Math.Clamp(MidiPlayer.Seconds + n, 0, (float)MidiFileData.MidiFile.GetDuration<MetricTimeSpan>().TotalSeconds);
            long ms = (long)(newTime * 1000000);
            MidiPlayer.Playback.MoveToTime(new MetricTimeSpan(ms));
            MidiPlayer.Timer = newTime * 100 * FallSpeedVal;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.LeftArrow))
        {
            float n = ImGui.GetIO().KeyCtrl ? 0.1f : 1f;
            var newTime = Math.Clamp(MidiPlayer.Seconds - n, 0, (float)MidiFileData.MidiFile.GetDuration<MetricTimeSpan>().TotalSeconds);
            long ms = (long)(newTime * 1000000);
            MidiPlayer.Playback.MoveToTime(new MetricTimeSpan(ms));
            MidiPlayer.Timer = newTime * 100 * FallSpeedVal;
        }
    }

    private static void GetInputs()
    {
        if (CoreSettings.KeyboardInput)
        {
            VirtualKeyboard.ListenForKeyPresses();
        }

        if (ImGui.IsKeyPressed(ImGuiKey.G, false) && !CoreSettings.KeyboardInput)
        {
            CoreSettings.SetNeonFx(!CoreSettings.NeonFx);
        }

        if (!IsLearningMode)
        {
            if (ImGui.IsKeyPressed(ImGuiKey.UpArrow, false))
            {
                switch (FallSpeed)
                {
                    case FallSpeeds.Slow:
                        SetFallSpeed(FallSpeeds.Default);
                        break;
                    case FallSpeeds.Default:
                        SetFallSpeed(FallSpeeds.Fast);
                        break;
                    case FallSpeeds.Fast:
                        SetFallSpeed(FallSpeeds.Faster);
                        break;
                }
            }

            if (ImGui.IsKeyPressed(ImGuiKey.DownArrow, false))
            {
                switch (FallSpeed)
                {
                    case FallSpeeds.Faster:
                        SetFallSpeed(FallSpeeds.Fast);
                        break;
                    case FallSpeeds.Fast:
                        SetFallSpeed(FallSpeeds.Default);
                        break;
                    case FallSpeeds.Default:
                        SetFallSpeed(FallSpeeds.Slow);
                        break;
                }
            }
        }
    }

    public static void RenderCanvas(bool playMode = false)
    {
        using (AutoFont font22 = new(FontController.GetFontOfSize(22)))
        {
            CanvasPos = ImGui.GetWindowPos();
            RenderGrid();

            if (CoreSettings.FpsCounter)
            {
                var fps = $"{ImGui.GetIO().Framerate:0 FPS}";
                ImGui.GetWindowDrawList().AddText(new(ImGui.GetIO().DisplaySize.X - ImGui.CalcTextSize(fps).X - 5, ImGui.GetContentRegionAvail().Y - 25),
                    ImGui.GetColorU32(Vector4.One), fps);
            }

            if (playMode)
                DrawInputNotes();
            else
                DrawPlaybackNotes();

            GetInputs();

            var showTopBar = ImGui.IsMouseHoveringRect(Vector2.Zero, new(ImGui.GetIO().DisplaySize.X, 300));
            if (_comboFallSpeed || _comboPlaybackSpeed || _comboChannels || _leftHandColorPicker || _rightHandColorPicker || _comboSoundFont || _comboPlugins)
                showTopBar = true;

            if (playMode)
            {
                if (showTopBar || LockTopBar)
                {
                    DrawPlayModeControls();
                    DrawPlayModeRightControls();
                }
            }

            if (!playMode)
            {
                GetPlaybackInputs();

                if (showTopBar || LockTopBar)
                {
                    DrawProgressBar();
                    DrawPlaybackControls();
                    DrawPlaybackRightControls();
                }
            }

            DrawSharedControls(showTopBar, playMode);
        }
    }

    /// <summary>
    /// Ticks where the piece changes character, so a section can be found without scrubbing for it.
    /// </summary>
    private static void DrawSectionMarks(float barHeight)
    {
        if (MidiFileData.SectionTimes.Count == 0)
            return;

        float duration = (float)MidiFileData.MidiFile.GetDuration<MetricTimeSpan>().TotalSeconds;
        if (duration <= 0)
            return;

        var drawList = ImGui.GetWindowDrawList();
        uint markColor = ImGui.GetColorU32(new Vector4(1, 1, 1, 0.45f));

        foreach (var seconds in MidiFileData.SectionTimes)
        {
            float x = (float)(seconds / duration) * ImGui.GetIO().DisplaySize.X;
            drawList.AddRectFilled(new Vector2(x - 1, 0), new Vector2(x + 1, barHeight), markColor);
        }
    }

    /// <summary>
    /// The shortcuts are worth more than the screen space they take until they are learned, so the
    /// line stays until it is dismissed and never comes back on its own.
    /// </summary>
    private static void DrawShortcutHints()
    {
        if (!CoreSettings.ShowShortcutHints)
            return;

        const string hints = "space  play    left right  seek    up down  speed    T  note names    G  glow    backspace  restart    esc  back";

        using (AutoFont small = new(FontController.Font16_Icon12))
        {
            var size = ImGui.CalcTextSize(hints);
            var position = new Vector2((ImGui.GetIO().DisplaySize.X - size.X) / 2,
                CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(122)).Y);

            ImGui.SetCursorScreenPos(position);
            ImGui.TextDisabled(hints);

            ImGui.SameLine();
            ImGui.SetCursorScreenPos(position + new Vector2(size.X + ImGuiUtils.FixedSize(new Vector2(12)).X, 0));
            if (ImGui.SmallButton($"{FontAwesome6.Xmark}##hide hints"))
            {
                CoreSettings.SetShowShortcutHints(false);
            }
            ImGui.SetItemTooltip("Hide these. Settings can bring them back.");
        }
    }

    private static void DrawProgressBar()
    {
        ImGui.SetNextItemWidth(ImGui.GetIO().DisplaySize.X);

        var pBarBg = new Vector3(ThemeManager.MainBgCol.X, ThemeManager.MainBgCol.Y, ThemeManager.MainBgCol.Z);
        var oldFrameBg = ImGuiTheme.Style.Colors[(int)ImGuiCol.FrameBg];
        var oldFrameBgHovered = ImGuiTheme.Style.Colors[(int)ImGuiCol.FrameBgHovered];
        var oldFrameBgActive = ImGuiTheme.Style.Colors[(int)ImGuiCol.FrameBgActive];
        var oldSliderGrab = ImGuiTheme.Style.Colors[(int)ImGuiCol.SliderGrab];
        var oldSliderGrabActive = ImGuiTheme.Style.Colors[(int)ImGuiCol.SliderGrabActive];

        ImGuiTheme.Style.Colors[(int)ImGuiCol.FrameBg] = new Vector4(pBarBg, 0.8f);
        ImGuiTheme.Style.Colors[(int)ImGuiCol.FrameBgHovered] = new Vector4(pBarBg, 0.8f);
        ImGuiTheme.Style.Colors[(int)ImGuiCol.FrameBgActive] = new Vector4(pBarBg, 0.8f);
        ImGuiTheme.Style.Colors[(int)ImGuiCol.SliderGrab] = ThemeManager.RightHandCol;
        ImGuiTheme.Style.Colors[(int)ImGuiCol.SliderGrabActive] = ThemeManager.RightHandCol;

        if (ImGui.SliderFloat("##Progress slider", ref MidiPlayer.Seconds, 0, (float)MidiFileData.MidiFile.GetDuration<MetricTimeSpan>().TotalSeconds, "%.1f",
            ImGuiSliderFlags.NoRoundToFormat | ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput))
        {
            long ms = (long)(MidiPlayer.Seconds * 1000000);
            MidiPlayer.Playback.MoveToTime(new MetricTimeSpan(ms));
            MidiPlayer.Timer = MidiPlayer.Seconds * 100 * FallSpeedVal;
        }
        _isProgressBarActive = ImGui.IsItemActive();
        _isProgressBarHovered = ImGui.IsItemHovered();
        if (_isProgressBarActive && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEW);
        }

        var pBarHeight = ImGui.GetItemRectSize().Y;
        var playbackPercentage = MidiPlayer.Seconds * 100 / (float)MidiFileData.MidiFile.GetDuration<MetricTimeSpan>().TotalSeconds;
        var pBarWidth = ImGui.GetIO().DisplaySize.X * playbackPercentage / 100;
        var v3 = new Vector3(ThemeManager.RightHandCol.X, ThemeManager.RightHandCol.Y, ThemeManager.RightHandCol.Z);
        ImGui.GetWindowDrawList().AddRectFilled(Vector2.Zero, new Vector2(pBarWidth, pBarHeight), ImGui.GetColorU32(new Vector4(v3, 0.2f)));

        DrawSectionMarks(pBarHeight);
        DrawShortcutHints();

        ImGuiTheme.Style.Colors[(int)ImGuiCol.FrameBg] = oldFrameBg;
        ImGuiTheme.Style.Colors[(int)ImGuiCol.FrameBgHovered] = oldFrameBgHovered;
        ImGuiTheme.Style.Colors[(int)ImGuiCol.FrameBgActive] = oldFrameBgActive;
        ImGuiTheme.Style.Colors[(int)ImGuiCol.SliderGrab] = oldSliderGrab;
        ImGuiTheme.Style.Colors[(int)ImGuiCol.SliderGrabActive] = oldSliderGrabActive;
    }

    private static void DrawPlaybackControls()
    {
        ImGui.SetNextWindowPos(new Vector2(ImGui.GetIO().DisplaySize.X / 2 - ImGuiUtils.FixedSize(new Vector2(110)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(50)).Y));
        if (ImGui.BeginChild("Player controls", ImGuiUtils.FixedSize(new Vector2(220, 50)), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            var playColor = !MidiPlayer.IsTimerRunning ? Vector4.One : ThemeManager.RightHandCol;

            // PLAY BUTTON
            ImGui.PushFont(FontController.Font16_Icon16);
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = playColor;
            if (ImGui.Button($"{FontAwesome6.Play}", new(ImGuiUtils.FixedSize(new Vector2(50)).X, ImGui.GetWindowSize().Y)))
            {
                MidiPlayer.Playback.Start();
                MidiPlayer.StartTimer();
            }
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = Vector4.One;
            var pauseColor = MidiPlayer.IsTimerRunning ? Vector4.One : new(0.70f, 0.22f, 0.22f, 1);
            ImGui.SameLine();
            // PAUSE BUTTON
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = pauseColor;
            if (ImGui.Button($"{FontAwesome6.Pause}", new(ImGuiUtils.FixedSize(new Vector2(50)).X, ImGui.GetWindowSize().Y)))
            {
                MidiPlayer.Playback.Stop();
                MidiPlayer.IsTimerRunning = false;
            }
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = Vector4.One;
            ImGui.SameLine();
            // STOP BUTTON
            if (ImGui.Button($"{FontAwesome6.Stop}", new(ImGuiUtils.FixedSize(new Vector2(50)).X, ImGui.GetWindowSize().Y)) || ImGui.IsKeyPressed(ImGuiKey.Backspace, false))
            {
                IOHandle.ReleaseHeldNotes();
                MidiPlayer.Playback.Stop();
                MidiPlayer.Playback.MoveToStart();
                MidiPlayer.IsTimerRunning = false;
                MidiPlayer.Timer = 0;

                // back to the top is a new attempt: bank the run, then start counting again
                ScoreBook.RecordRun(MidiFileData.FileName, PracticeStats.CorrectNotes, PracticeStats.WrongNotes);
                PracticeStats.Reset();
                ForgetStrikeClaims();
            }
#if OT_WINDOWS
            ImGui.SameLine();
            // RECORD SCREEN BUTTON
            ImGui.PushStyleColor(ImGuiCol.Text, ScreenRecorder.Status == RecorderStatus.Recording ? new Vector4(0.08f, 0.80f, 0.27f, 1) : Vector4.One);
            if (ImGui.Button($"{FontAwesome6.Video}", new(ImGuiUtils.FixedSize(new Vector2(50)).X, ImGui.GetWindowSize().Y))
                || (ImGui.IsKeyDown(ImGuiKey.ModCtrl) && ImGui.IsKeyPressed(ImGuiKey.R)))
            {
                switch (ScreenRecorder.Status)
                {
                    case RecorderStatus.Idle:
                        ScreenRecorder.StartRecording();
                        if (CoreSettings.VideoRecStartsPlayback)
                        {
                            MidiPlayer.Playback.Start();
                            MidiPlayer.StartTimer();
                        }
                        break;
                    case RecorderStatus.Recording:
                        ScreenRecorder.EndRecording();
                        IOHandle.ReleaseHeldNotes();
                        MidiPlayer.Playback.Stop();
                        MidiPlayer.Playback.MoveToStart();
                        MidiPlayer.IsTimerRunning = false;
                        MidiPlayer.Timer = 0;
                        break;
                }
            }
            ImGui.PopStyleColor();
#endif

            ImGui.PopFont();
            ImGui.EndChild();
        }
    }

    /// <summary>
    /// The icon row was placed at hand-picked offsets, so hiding a button left a hole and the last
    /// one was a different size. Slots are counted from the right edge instead.
    /// </summary>
    private static Vector2 IconSlot(int slotFromRight)
    {
        float size = ImGuiUtils.FixedSize(new Vector2(50)).X;
        float gap = ImGuiUtils.FixedSize(new Vector2(8)).X;
        float margin = ImGuiUtils.FixedSize(new Vector2(20)).X;

        return new Vector2(
            ImGui.GetIO().DisplaySize.X - margin - (slotFromRight + 1) * size - slotFromRight * gap,
            CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(50)).Y);
    }

    private static void DrawPlaybackRightControls()
    {
        bool hasSideButton = !IsLearningMode;
        int muteSlot = hasSideButton ? 4 : 3;

        var directionIcon = UpDirection ? FontAwesome6.ArrowUp : FontAwesome6.ArrowDown;
        var icon = LockTopBar ? FontAwesome6.Lock : FontAwesome6.LockOpen;
        var showTextIcon = ShowTextNotes ? FontAwesome6.TextHeight : FontAwesome6.TextSlash;

        if (!IsLearningMode && !IsEditMode)
        {
            // NOTES DIRECTION BUTTON
            ImGui.PushFont(FontController.Font16_Icon16);
            ImGui.SetCursorScreenPos(IconSlot(3));
            if (ImGui.Button(directionIcon, ImGuiUtils.FixedSize(new Vector2(50))))
            {
                SetUpDirection(!UpDirection);
            }
            ImGui.PopFont();
        }

        if (IsEditMode)
        {
            // AUTO HAND SPLIT BUTTON
            ImGui.PushFont(FontController.Font16_Icon16);
            ImGui.SetCursorScreenPos(IconSlot(3));
            if (ImGui.Button(FontAwesome6.WandMagic, ImGuiUtils.FixedSize(new Vector2(50))))
            {
                LeftRightData.S_IsRightNote = HandSplitter.Split(MidiFileData.Notes, MidiFileData.NoteTracks);
                MidiEditing.SaveData();
            }
            ImGui.PopFont();
            ImGui.SetItemTooltip("Separate the hands automatically again, discarding manual edits");
        }

        // NOTES NOTATION BUTTON
        ImGui.PushFont(FontController.Font16_Icon16);
        ImGui.SetCursorScreenPos(IconSlot(2));
        if (ImGui.Button(showTextIcon, ImGuiUtils.FixedSize(new Vector2(50))))
        {
            SetTextNotes(!ShowTextNotes);
        }
        ImGui.PopFont();
        _isHoveringTextBtn = ImGui.IsItemHovered();
        if (_isHoveringTextBtn)
        {
            if (ImGui.GetIO().MouseWheel > 0)
            {
                switch (TextType)
                {
                    case TextTypes.Octave:
                        SetTextType(TextTypes.Velocity);
                        break;
                    case TextTypes.Velocity:
                        SetTextType(TextTypes.NoteName);
                        break;
                }
            }
            else if (ImGui.GetIO().MouseWheel < 0)
            {
                switch (TextType)
                {
                    case TextTypes.NoteName:
                        SetTextType(TextTypes.Velocity);
                        break;
                    case TextTypes.Velocity:
                        SetTextType(TextTypes.Octave);
                        break;
                }
            }

            ImGui.SetCursorScreenPos(IconSlot(2) + new Vector2(0, ImGuiUtils.FixedSize(new Vector2(60)).Y));
            ImGui.BeginGroup();
            foreach (var textType in Enum.GetValues<TextTypes>())
            {
                var selected = textType == TextType;
                ImGui.Selectable(textType.ToString(), selected);
            }
            ImGui.EndGroup();
        }

        // PRACTICE PANEL TOGGLE
        ImGui.PushFont(FontController.Font16_Icon16);
        ImGui.SetCursorScreenPos(IconSlot(muteSlot + 1));
        if (ImGui.Button(_practicePanelOpen ? FontAwesome6.AngleRight : FontAwesome6.Sliders, ImGuiUtils.FixedSize(new Vector2(50))))
        {
            _practicePanelOpen = !_practicePanelOpen;
        }
        ImGui.PopFont();
        ImGui.SetItemTooltip(_practicePanelOpen ? "Hide the practice panel" : "Show the practice panel");

        // MUTE BUTTON
        ImGui.PushFont(FontController.Font16_Icon16);
        ImGui.SetCursorScreenPos(IconSlot(muteSlot));
        var muteIcon = CoreSettings.MutedOutput ? FontAwesome6.VolumeXmark : FontAwesome6.VolumeHigh;
        if (ImGui.Button(muteIcon, ImGuiUtils.FixedSize(new Vector2(50))))
        {
            CoreSettings.SetMutedOutput(!CoreSettings.MutedOutput);
            MidiPlayer.SoundFontEngine?.ApplyOutputMute();
            if (CoreSettings.MutedOutput)
            {
                IOHandle.ReleaseHeldNotes();
            }
        }
        ImGui.PopFont();
        ImGui.SetItemTooltip("Silence Openthesia and play on your own piano");

        // LOCK BUTTON
        ImGui.PushFont(FontController.Font16_Icon16);
        ImGui.SetCursorScreenPos(IconSlot(1));
        if (ImGui.Button(icon, ImGuiUtils.FixedSize(new Vector2(50))))
        {
            SetLockTopBar(!LockTopBar);
        }
        ImGui.PopFont();

        var fullScreenIcon = Program._window.WindowState == WindowState.BorderlessFullScreen ? FontAwesome6.Minimize : FontAwesome6.Expand;

        // FULLSCREEN BUTTON
        ImGui.PushFont(FontController.Font16_Icon16);
        ImGui.SetCursorScreenPos(new(ImGui.GetIO().DisplaySize.X - ImGuiUtils.FixedSize(new Vector2(40)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(50)).Y));
        if (ImGui.Button(fullScreenIcon, ImGuiUtils.FixedSize(new Vector2(25))))
        {
            var windowsState = Program._window.WindowState == WindowState.BorderlessFullScreen ? WindowState.Normal : WindowState.BorderlessFullScreen;
            Program._window.WindowState = windowsState;
        }
        ImGui.PopFont();

        DrawPracticePanel();
    }

    private static void DrawSpeedDropdowns()
    {
        ImGui.TextDisabled("fall speed");
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##Fall speed", $"{FallSpeed}", ImGuiComboFlags.HeightLarge))
        {
            _comboFallSpeed = true;
            foreach (var speed in Enum.GetValues(typeof(FallSpeeds)))
            {
                if (ImGui.Selectable(speed.ToString()))
                {
                    SetFallSpeed((FallSpeeds)speed);
                }
            }
            ImGui.EndCombo();
        }
        else
            _comboFallSpeed = false;

        ImGui.TextDisabled("tempo");
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##Playback speed", $"{MidiPlayer.Playback.Speed}x", ImGuiComboFlags.HeightLarge))
        {
            _comboPlaybackSpeed = true;
            for (float i = 0.25f; i <= 4; i += 0.25f)
            {
                if (ImGui.Selectable($"{i}x"))
                {
                    MidiPlayer.Playback.Speed = i;
                }
            }
            ImGui.EndCombo();
        }
        else
            _comboPlaybackSpeed = false;
    }

    /// <summary>
    /// Tempo, tracks, accuracy and hold were four loose controls stacked down the corner. Together
    /// they are one thing, how this run is set up, so they live in one panel that folds away.
    /// </summary>
    private static void DrawPracticePanel()
    {
        if (!_practicePanelOpen)
            return;

        float width = ImGuiUtils.FixedSize(new Vector2(210)).X;
        ImGui.SetCursorScreenPos(new(ImGui.GetIO().DisplaySize.X - width - ImGuiUtils.FixedSize(new Vector2(20)).X,
            CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(112)).Y));

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemeManager.MainBgCol * 0.92f);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 8f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, ImGuiUtils.FixedSize(new Vector2(10)));

        if (ImGui.BeginChild("Practice panel", new Vector2(width, 0),
            ImGuiChildFlags.AlwaysUseWindowPadding | ImGuiChildFlags.Border | ImGuiChildFlags.AutoResizeY))
        {
            if (IsLearningMode)
            {
                DrawLearningTempoSlider();
            }
            else
            {
                DrawSpeedDropdowns();
            }

            DrawChannelsDropdown();

            if (IsLearningMode)
            {
                DrawAccuracy();
            }
        }

        ImGui.EndChild();
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor();
    }

    /// <summary>
    /// Learning mode hides both speed dropdowns, but slowing a piece down is exactly what practising
    /// it needs, so it gets a finer grained control of its own.
    /// </summary>
    private static void DrawLearningTempoSlider()
    {
        ImGui.TextDisabled("tempo");
        float speed = (float)MidiPlayer.Playback.Speed;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.SliderFloat("##Learning tempo", ref speed, MinPlaybackSpeed, MaxPlaybackSpeed, "%.2fx",
                ImGuiSliderFlags.AlwaysClamp))
        {
            MidiPlayer.Playback.Speed = MathF.Round(speed / PlaybackSpeedStep) * PlaybackSpeedStep;
        }
        Drawings.Tooltip("Tempo of the piece while practising");

        DrawHoldStrictness();
    }

    /// <summary>How much of a note has to be held before practice mode moves on.</summary>
    private static void DrawHoldStrictness()
    {
        ImGui.TextDisabled("hold");
        ImGui.SetNextItemWidth(-1);
        ImGui.SliderInt("##Hold notes", ref CoreSettings.HoldStrictness, 0, 100, "hold %d%%",
            ImGuiSliderFlags.AlwaysClamp);
        Drawings.Tooltip("How much of a note's written length has to be held before the piece moves on. " +
            "0% lets a tap through, 100% holds you to the whole note.");
    }

    /// <summary>How the run is going: notes struck when asked, against notes struck when not.</summary>
    private static void DrawFingerLabel(ImDrawListPtr drawList, int index, float centerX, float py1, float py2)
    {
        string finger = MidiEditing.GetFinger(index).ToString();
        ImGui.PushFont(FontController.Font16_Icon12);
        var size = ImGui.CalcTextSize(finger);
        var pos = new Vector2(centerX - size.X / 2, (py1 + py2) / 2 - size.Y / 2);
        drawList.AddText(pos + new Vector2(1), ImGui.GetColorU32(new Vector4(0, 0, 0, 1)), finger);
        drawList.AddText(pos, ImGui.GetColorU32(Vector4.One), finger);
        ImGui.PopFont();
    }

    /// <summary>Digits 1 to 5 set a fingering on the hovered note, 0 clears it.</summary>
    private static void HandleFingerInput(int index)
    {
        for (int finger = 1; finger <= 5; finger++)
        {
            if (ImGui.IsKeyPressed((ImGuiKey)((int)ImGuiKey._1 + finger - 1), false))
            {
                MidiEditing.SetFinger(index, finger);
                MidiEditing.SaveData();
            }
        }

        if (ImGui.IsKeyPressed(ImGuiKey._0, false) || ImGui.IsKeyPressed(ImGuiKey.Backspace, false))
        {
            MidiEditing.SetFinger(index, 0);
            MidiEditing.SaveData();
        }
    }

    private static void DrawAccuracy()
    {
        ImGui.TextDisabled("accuracy");
        int total = PracticeStats.TotalNotes;
        float accuracy = PracticeStats.Accuracy;
        var barColor = accuracy >= 0.95f ? ThemeManager.RightHandCol
            : accuracy >= 0.8f ? new Vector4(0.95f, 0.75f, 0.2f, 1f)
            : ThemeManager.LeftHandCol;

        ImGui.PushStyleColor(ImGuiCol.PlotHistogram, barColor);
        ImGui.ProgressBar(total == 0 ? 0f : accuracy, new Vector2(-1, ImGuiUtils.FixedSize(new Vector2(22)).Y),
            total == 0 ? "no notes yet" : $"{accuracy * 100:0}%  ·  {PracticeStats.WrongNotes} wrong");
        ImGui.PopStyleColor();
        Drawings.Tooltip("Notes struck when Openthesia asked for them, against notes struck when it did not.\n" +
            "Stop banks the run and starts a new one.");

        var best = ScoreBook.Best(MidiFileData.FileName);
        if (best != null)
        {
            ImGui.TextDisabled($"best {best.BestAccuracy * 100:0}%  ·  {best.Attempts} tries");
        }
    }

    /// <summary>
    /// Every channel of a midi file lands on the same synth, so drums and backing instruments have
    /// to be droppable for an arbitrary file to be practisable.
    /// </summary>
    private static void DrawChannelsDropdown()
    {
        if (!MidiChannels.HasMultipleChannels)
            return;

        ImGui.TextDisabled("tracks");
        ImGui.SetNextItemWidth(-1);

        int total = MidiChannels.Channels.Count;
        int audible = total - MidiChannels.MutedCount;
        string label = MidiChannels.MutedCount == 0
            ? $"{FontAwesome6.Sliders} All tracks"
            : $"{FontAwesome6.Sliders} {audible}/{total} tracks";

        if (!ImGui.BeginCombo("##Channels", label, ImGuiComboFlags.WidthFitPreview | ImGuiComboFlags.HeightLarge))
        {
            _comboChannels = false;
            return;
        }

        _comboChannels = true;

        if (ImGui.BeginTable("Channel parts", 3, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.PadOuterX))
        {
            ImGui.TableSetupColumn("Part");
            ImGui.TableSetupColumn("notes");
            ImGui.TableSetupColumn("music");
            ImGui.TableHeadersRow();

            foreach (var channel in MidiChannels.Channels)
            {
                ImGui.TableNextRow();

                ImGui.TableSetColumnIndex(0);
                ImGui.Text($"{channel.Channel + 1}. {channel.Name}");
                ImGui.SameLine();
                ImGui.TextDisabled($"{channel.NoteCount}");

                // notes: the one part you are playing yourself
                ImGui.TableSetColumnIndex(1);
                bool isPractice = MidiChannels.IsPractice(channel.Channel);
                if (ImGui.Checkbox($"##notes{channel.Channel}", ref isPractice) && isPractice)
                {
                    MidiChannels.SetPracticeChannel(channel.Channel);
                    ReapplyAutoHandSplit();
                }

                // music: whether Openthesia plays it
                ImGui.TableSetColumnIndex(2);
                bool isAudible = !MidiChannels.IsMuted(channel.Channel);
                if (ImGui.Checkbox($"##music{channel.Channel}", ref isAudible))
                {
                    MidiChannels.SetMuted(channel.Channel, !isAudible);
                    IOHandle.ReleaseHeldNotes(); // a note sounding when its part goes quiet would hang
                    ReapplyAutoHandSplit();
                }
            }

            ImGui.EndTable();
        }

        ImGui.Separator();
        if (ImGui.SmallButton("Play all"))
        {
            MidiChannels.UnmuteAll();
            ReapplyAutoHandSplit();
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("Play none"))
        {
            foreach (var channel in MidiChannels.Channels)
            {
                MidiChannels.SetMuted(channel.Channel, true);
            }
            IOHandle.ReleaseHeldNotes();
        }

        ImGui.EndCombo();
    }

    /// <summary>
    /// Silencing the drums or the bass changes which voices are left, so the guessed hands are
    /// worth redoing. Hands the user saved themselves are never touched.
    /// </summary>
    private static void ReapplyAutoHandSplit()
    {
        if (!CoreSettings.AutoHandSplit || MidiEditing.HasSavedData())
            return;

        LeftRightData.S_IsRightNote = HandSplitter.Split(MidiFileData.Notes, MidiFileData.NoteTracks);
    }

    private static void DrawHandToggleButtons()
    {
        ImGui.PushFont(FontController.Font16_Icon16);
        ImGui.SetCursorScreenPos(new(ImGuiUtils.FixedSize(new Vector2(160)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(110)).Y));
        ImGui.PushStyleColor(ImGuiCol.Button, LeftHandActive ? ImGuiTheme.Button : ImGuiTheme.DarkButton);
        if (ImGui.Button("L", ImGuiUtils.FixedSize(new Vector2(25, 35))))
        {
            LeftHandActive = !LeftHandActive;
        }
        ImGui.PopStyleColor();
        ImGui.SetCursorScreenPos(new(ImGuiUtils.FixedSize(new Vector2(190)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(110)).Y));
        ImGui.PushStyleColor(ImGuiCol.Button, RightHandActive ? ImGuiTheme.Button : ImGuiTheme.DarkButton);
        if (ImGui.Button("R", ImGuiUtils.FixedSize(new Vector2(25, 35))))
        {
            RightHandActive = !RightHandActive;
        }
        ImGui.PopStyleColor();
        ImGui.PopFont();
    }

    private static void DrawSharedControls(bool showTopBar, bool playMode)
    {
        if (!showTopBar && !LockTopBar)
            return;

        // BACK BUTTON
        ImGui.PushFont(FontController.Font16_Icon16);
        ImGui.BeginDisabled(ScreenRecorder.Status == RecorderStatus.Recording);
        ImGui.SetCursorScreenPos(new(ImGuiUtils.FixedSize(new Vector2(25)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(50)).Y));
        if (ImGui.Button(FontAwesome6.ArrowLeftLong, ImGuiUtils.FixedSize(new Vector2(100, 50))) || ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            MidiPlayer.Playback?.Stop();
            MidiPlayer.Playback?.MoveToStart();
            MidiPlayer.IsTimerRunning = false;
            MidiPlayer.Timer = 0;
            ScoreBook.RecordRun(MidiFileData.FileName, PracticeStats.CorrectNotes, PracticeStats.WrongNotes);
            SetLearningMode(false);
            var route = playMode ? Enums.Windows.Home : Enums.Windows.MidiBrowser;
            WindowsManager.SetWindow(route);
        }
        ImGui.EndDisabled();
        ImGui.PopFont();

        var neonIcon = CoreSettings.NeonFx ? FontAwesome6.Lightbulb : FontAwesome6.PowerOff;

        // GLOW BUTTON
        ImGui.PushFont(FontController.Font16_Icon16);
        ImGui.SetCursorScreenPos(new(ImGuiUtils.FixedSize(new Vector2(25)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(110)).Y));
        if (ImGui.Button(neonIcon, ImGuiUtils.FixedSize(new Vector2(35))))
        {
            CoreSettings.SetNeonFx(!CoreSettings.NeonFx);
        }
        ImGui.PopFont();

        // LEFT HAND COLOR PICKER
        ImGui.SetCursorScreenPos(new(ImGuiUtils.FixedSize(new Vector2(70)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(110)).Y));
        ImGui.ColorEdit4("Left Hand Color", ref ThemeManager.LeftHandCol, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoLabel
            | ImGuiColorEditFlags.NoDragDrop | ImGuiColorEditFlags.NoOptions | ImGuiColorEditFlags.NoAlpha);

        _leftHandColorPicker = ImGui.IsPopupOpen("Left Hand Colorpicker");

        // RIGHT HAND COLOR PICKER
        ImGui.SetCursorScreenPos(new(ImGuiUtils.FixedSize(new Vector2(115)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(110)).Y));
        ImGui.ColorEdit4("Right Hand Color", ref ThemeManager.RightHandCol, ImGuiColorEditFlags.NoInputs | ImGuiColorEditFlags.NoLabel
            | ImGuiColorEditFlags.NoDragDrop | ImGuiColorEditFlags.NoOptions | ImGuiColorEditFlags.NoAlpha);

        _rightHandColorPicker = ImGui.IsPopupOpen("Right Hand Colorpicker");

        if (!playMode)
        {
            DrawHandToggleButtons();
        }

        if (CoreSettings.SoundEngine == SoundEngine.SoundFonts)
        {
            // SOUNDFONTS DROPDOWN LIST
            ImGui.SetCursorScreenPos(new(ImGuiUtils.FixedSize(new Vector2(140)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(50)).Y));
            if (ImGui.BeginCombo("##SoundFont", SoundFontPlayer.ActiveSoundFont, ImGuiComboFlags.HeightLargest | ImGuiComboFlags.WidthFitPreview))
            {
                _comboSoundFont = true;
                foreach (var folderPath in SoundFontsPathsManager.SoundFontsPaths)
                {
                    foreach (var soundFontPath in SafeDirectory.GetFiles(folderPath).Where(f => Path.GetExtension(f) == ".sf2"))
                    {
                        if (ImGui.Selectable(Path.GetFileNameWithoutExtension(soundFontPath)))
                        {
                            IOHandle.ReleaseHeldNotes();
                            SoundFontPlayer.LoadSoundFont(soundFontPath);
                        }
                    }
                }
                ImGui.EndCombo();
            }
            else
                _comboSoundFont = false;
        }
#if OT_WINDOWS
        else if (CoreSettings.SoundEngine == SoundEngine.Plugins)
        {
            var instrument = VstPlayer.PluginsChain?.PluginInstrument;
            var name = instrument == null ? "No Plugin Instrument" : instrument.PluginName;

            // PLUGINS DROPDOWN LIST
            ImGui.SetCursorScreenPos(new(ImGuiUtils.FixedSize(new Vector2(140)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(50)).Y));
            if (ImGui.BeginCombo("##Plugins", name, ImGuiComboFlags.HeightLargest | ImGuiComboFlags.WidthFitPreview))
            {
                _comboPlugins = true;

                ImGui.SeparatorText("Instrument");

                ImGui.Text(name);
                ImGui.SameLine();
                if (ImGui.SmallButton($"{FontAwesome6.ScrewdriverWrench}##tweak_instrument") && instrument is VstPlugin vstInstrument)
                {
                    vstInstrument.OpenPluginWindow();
                }
                ImGui.SameLine();
                if (ImGui.SmallButton($"{FontAwesome6.FolderOpen}##change_instrument"))
                {
                    var dialog = new OpenFileDialog()
                    {
                        Title = "Select a VST2 plugin instrument",
                        Filter = "vst plugin (*.dll)|*.dll"
                    };
                    dialog.ShowOpenFileDialog();

                    if (dialog.Success)
                    {
                        var file = new FileInfo(dialog.Files.First());
                        var plugin = new VstPlugin(file.FullName);
                        if (plugin.PluginType != PluginType.Instrument)
                        {
                            plugin.Dispose();
                            NativeUi.MessageBox("Plugin is not an instrument.", "Error Loading Plugin", MessageBoxIcon.Error);
                        }
                        else
                        {
                            VstPlayer.PluginsChain.AddPlugin(plugin);
                            PluginsPathManager.LoadValidInstrumentPath(file.FullName);
                        }
                    }
                }

                ImGui.Spacing();
                ImGui.SeparatorText("Effects");

                foreach (var effect in VstPlayer.PluginsChain.FxPlugins.ToList())
                {
                    ImGui.AlignTextToFramePadding();
                    ImGui.Text(effect.PluginName);
                    ImGui.SameLine();
                    if (ImGui.SmallButton($"{FontAwesome6.ScrewdriverWrench}##tweak_effect{effect.PluginId}") && effect is VstPlugin vstEffect)
                    {
                        vstEffect.OpenPluginWindow();
                    }
                    bool enabled = effect.Enabled;
                    string state = enabled ? "ON" : "OFF";
                    ImGui.SameLine();
                    if (ImGui.SmallButton($"{state}##{effect.PluginId}"))
                    {
                        effect.Enabled = !effect.Enabled;
                    }
                }

                ImGui.EndCombo();
            }
            else
                _comboPlugins = false;
        }
#endif

        // SUSTAIN PEDAL BUTTON
        // ImageButton padding according to https://github.com/ocornut/imgui/issues/6901#issuecomment-1749178625
        var imagePadding = ImGui.GetStyle().FramePadding * 2.0f;
        ImGui.SetCursorPos(ImGui.GetWindowSize() - ImGuiUtils.FixedSize(new Vector2(65) + imagePadding));
        if (ImGui.ImageButton("SustainBtn", IOHandle.SustainPedalActive ? Drawings.SustainPedalOn : Drawings.SustainPedalOff, 
                ImGuiUtils.FixedSize(new Vector2(50))))
        {
            IOHandle.OnEventReceived(null, new Melanchall.DryWetMidi.Multimedia.MidiEventReceivedEventArgs(
                new ControlChangeEvent(ControlUtilities.AsSevenBitNumber(ControlName.DamperPedal),
                new SevenBitNumber((byte)(IOHandle.SustainPedalActive ? 0 : 100)))));
            DevicesManager.ODevice?.SendEvent(new ControlChangeEvent(new SevenBitNumber(64), new SevenBitNumber((byte)(IOHandle.SustainPedalActive ? 0 : 100))));
        }
    }

    private static void DrawPlayModeControls()
    {
        ImGui.SetNextWindowPos(new Vector2(ImGui.GetIO().DisplaySize.X / 2 - ImGuiUtils.FixedSize(new Vector2(110)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(50)).Y));
        if (ImGui.BeginChild("Player controls", ImGuiUtils.FixedSize(new Vector2(220, 50)), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            var recordColor = MidiRecording.IsRecording() ? new Vector4(1, 0, 0, 1) : Vector4.One;

            // RECORD BUTTON
            ImGui.PushFont(FontController.Font16_Icon16);
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = recordColor;
            if (ImGui.Button($"{FontAwesome6.CircleDot}", new(ImGuiUtils.FixedSize(new Vector2(50)).X, ImGui.GetWindowSize().Y)))
            {
                MidiRecording.StartRecording();
            }
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = Vector4.One;
            ImGui.SameLine();
            // STOP BUTTON
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = new(0.70f, 0.22f, 0.22f, 1);
            if (ImGui.Button($"{FontAwesome6.Stop}", new(ImGuiUtils.FixedSize(new Vector2(50)).X, ImGui.GetWindowSize().Y)))
            {
                MidiRecording.StopRecording();
            }
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = Vector4.One;
            ImGui.SameLine();
            // SAVE RECORDING BUTTON
            if (ImGui.Button($"{FontAwesome6.SdCard}", new(ImGuiUtils.FixedSize(new Vector2(50)).X, ImGui.GetWindowSize().Y)))
            {
                MidiRecording.SaveRecordingToFile();
            }
#if OT_WINDOWS
            ImGui.SameLine();
            // RECORD SCREEN BUTTON
            ImGui.PushStyleColor(ImGuiCol.Text, ScreenRecorder.Status == RecorderStatus.Recording ? new Vector4(0.08f, 0.80f, 0.27f, 1) : Vector4.One);
            if (ImGui.Button($"{FontAwesome6.Video}", new(ImGuiUtils.FixedSize(new Vector2(50)).X, ImGui.GetWindowSize().Y))
                || (ImGui.IsKeyDown(ImGuiKey.ModCtrl) && ImGui.IsKeyPressed(ImGuiKey.R)))
            {
                switch (ScreenRecorder.Status)
                {
                    case RecorderStatus.Idle:
                        MidiPlayer.ClearPlayback();
                        ScreenRecorder.StartRecording();
                        break;
                    case RecorderStatus.Recording:
                        ScreenRecorder.EndRecording();
                        break;
                }
            }
            ImGui.PopStyleColor();
#endif
            ImGui.PopFont();
            ImGui.EndChild();
        }      
    }

    private static void DrawPlayModeRightControls()
    {
        var icon = LockTopBar ? FontAwesome6.Lock : FontAwesome6.LockOpen;

        // LOCK BUTTON
        ImGui.PushFont(FontController.Font16_Icon16);
        ImGui.SetCursorScreenPos(new(ImGui.GetIO().DisplaySize.X - ImGuiUtils.FixedSize(new Vector2(280)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(50)).Y));
        if (ImGui.Button(icon, ImGuiUtils.FixedSize(new Vector2(50))))
        {
            SetLockTopBar(!LockTopBar);
        }
        ImGui.PopFont();

        if (!MidiRecording.IsRecording())
        {
            // VIEW LAST RECORDING BUTTON
            ImGui.SetCursorScreenPos(new(ImGui.GetIO().DisplaySize.X - ImGuiUtils.FixedSize(new Vector2(220)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(50)).Y));
            if (ImGui.Button("View last recording", ImGuiUtils.FixedSize(new Vector2(180, 50))))
            {
                var recordedMidi = MidiRecording.GetRecordedMidi();
                if (recordedMidi != null)
                {
                    LeftRightData.S_IsRightNote.Clear();
                    foreach (var n in recordedMidi.GetNotes())
                    {
                        LeftRightData.S_IsRightNote.Add(true);
                    }
                    MidiFileHandler.LoadMidiFile(recordedMidi);
                    WindowsManager.SetWindow(Enums.Windows.MidiPlayback);
                }
            }

            // FALLSPEED DROPDOWN LIST
            ImGui.SetCursorScreenPos(new(ImGui.GetIO().DisplaySize.X - ImGuiUtils.FixedSize(new Vector2(220)).X, CanvasPos.Y + ImGuiUtils.FixedSize(new Vector2(110)).Y));
            if (ImGui.BeginCombo("##Fall speed", $"{FallSpeed}",
                ImGuiComboFlags.WidthFitPreview | ImGuiComboFlags.HeightLarge))
            {
                foreach (var speed in Enum.GetValues(typeof(FallSpeeds)))
                {
                    if (ImGui.Selectable(speed.ToString()))
                    {
                        SetFallSpeed((FallSpeeds)speed);
                    }
                }
                ImGui.EndCombo();
            }

            var fullScreenIcon = Program._window.WindowState == WindowState.BorderlessFullScreen ? FontAwesome6.Minimize : FontAwesome6.Expand;

            // FULLSCREEN BUTTON
            ImGui.PushFont(FontController.Font16_Icon16);
            ImGui.SetCursorScreenPos(IconSlot(0));
            if (ImGui.Button(fullScreenIcon, ImGuiUtils.FixedSize(new Vector2(50))))
            {
                var windowsState = Program._window.WindowState == WindowState.BorderlessFullScreen ? WindowState.Normal : WindowState.BorderlessFullScreen;
                Program._window.WindowState = windowsState;
            }
            ImGui.PopFont();
        }
    }
}
