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
using Openthesia.Ui.Windows;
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

    /// <summary>The falling-note area, which the read-outs float inside without covering a note.</summary>
    public static Vector2 CanvasSize { get; private set; }

    private static bool _practicePanelOpen = true;

    private const float MinPlaybackSpeed = 0.25f;
    private const float MaxPlaybackSpeed = 2f;
    private const float PlaybackSpeedStep = 0.05f;

    private static Vector2 _rectStart;
    private static Vector2 _rectEnd;
    private static bool _isRectMode;
    private static bool _isRightRect;
    private static bool _isHoveringTextBtn;
    private static int _hoveredNoteIndex = -1;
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

    /// <summary>
    /// Which octave a column of the canvas belongs to. The keyboard says it at the bottom; a note
    /// falling from the top has half a screen to travel before it gets there.
    /// </summary>
    private static void DrawOctaveLabels(Vector2 origin)
    {
        using AutoFont mono = new(FontController.LabelSmall);

        var drawList = ImGui.GetWindowDrawList();
        uint color = ImGui.GetColorU32(new Vector4(1, 1, 1, 0.42f));
        int octave = 1;

        for (int key = 1; key < 52; key += 7)
        {
            drawList.AddText(new Vector2(origin.X + key * PianoRenderer.Width + ImGuiUtils.Scaled(4),
                origin.Y + ImGuiUtils.Scaled(10)), color, $"C{octave}");
            octave++;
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
    
    /// <summary>Top of the falling-note area, under the Arrange bar and the shortcut band when shown.</summary>
    private static float NoteAreaTop => CanvasPos.Y + PracticeChrome.ArrangeBarHeight + PracticeChrome.HintsBandHeight;

    /// <summary>Badges stop below the C1-C8 lane labels, so the two never collide.</summary>
    private static float BadgeAreaTop => NoteAreaTop + PlaybackNoteLayout.LaneLabelRowHeight(FontController.DSF);

    private static readonly Vector4 EditedFingerCol = new(1f, 0.82f, 0.4f, 1f);

    /// <summary>Everything outside the part being practised: heard, shown faintly, never waited for.</summary>
    private static readonly Vector4 _backingNoteCol = new(0.42f, 0.47f, 0.56f, 0.55f);

    /// <summary>
    /// What practice mode is waiting for, decided from the playback clock. Null outside practice.
    /// </summary>
    private static PracticeSession? _practice;

    /// <summary>How close to the keyboard line a block has to be to be marked as the one being waited for.</summary>
    private const float WaitMarkerTolerance = 3f;

    private static readonly HashSet<int> _noKeys = new();

    private static IReadOnlySet<int> KeysAskedFor =>
        IsLearningMode && _practice != null ? _practice.KeysAwaited : _noKeys;

    public static bool NeedsRestrike(int noteNumber) =>
        IsLearningMode && _practice != null && _practice.KeysNeedingRestrike.Contains(noteNumber);

    public static bool IsWrongKey(int noteNumber) =>
        KeysAskedFor.Count > 0 && !KeysAskedFor.Contains(noteNumber);

    /// <summary>
    /// Moves practice on to where the playback clock now stands, and scores what the player did since
    /// the last frame.
    /// </summary>
    private static void UpdatePractice()
    {
        double now = MidiPlayer.CurrentSeconds;

        // Waiting for a key is practice, so the run is timed by what the player asked for, not by the
        // playback clock, which practice mode stops at every note.
        if (MidiPlayer.IsPlaybackRequested)
        {
            PracticeStats.AddPracticeTime(ImGui.GetIO().DeltaTime);
        }

        /* The falling notes are driven by a frame accumulator, which drifts away from the playback
           clock. While practising, that clock is what decides when a note is due, so the picture is
           pinned to it and the block being waited for sits exactly on the keyboard line. */
        MidiPlayer.Seconds = (float)now;
        MidiPlayer.Timer = (float)now * 100 * FallSpeedVal;

        _practice = PracticePlan.Current(now);

        if (CountIn.IsCounting)
        {
            MidiPlayer.HoldPlayback();
            CountIn.Advance(ImGui.GetIO().DeltaTime);
            return;
        }

        if (PracticeLoop.IsActive && now >= PracticeLoop.EndSeconds)
        {
            StartFrom(PracticeLoop.StartSeconds);
            return;
        }

        var verdict = _practice.Tick(now, IOHandle.Keyboard, CoreSettings.HoldStrictness / 100f);
        PracticeStats.Count(now, verdict.Correct, verdict.Wrong);

        if (verdict.IsBlocked)
        {
            MidiPlayer.HoldPlayback();
        }
        else
        {
            MidiPlayer.ResumeIfRequested();
        }

        Metronome.Follow(now);
    }

    /// <summary>Moves to a point and counts a bar in before the piece starts moving again.</summary>
    private static void StartFrom(double seconds)
    {
        SeekTo(seconds);

        if (CoreSettings.CountIn)
        {
            CountIn.Begin(BeatGrid.BeatSecondsAt(MidiFileData.BeatTimes, seconds));
        }
    }

    /// <summary>
    /// Ends the attempt. A practice run is worth looking at, so one that counted is shown; anything
    /// else just goes back to the top of the piece.
    /// </summary>
    private static void StopRun()
    {
        IOHandle.ReleaseHeldNotes();
        MidiPlayer.PausePlayback();
        CountIn.Cancel();
        SeekTo(0);

        var run = PracticeStats.Snapshot();
        bool counted = ScoreBook.RecordRun(MidiFileData.FilePath, run);
        PracticeStats.Reset();

        if (!counted)
        {
            return;
        }

        SectionGrades.Update(run);

        if (IsLearningMode)
        {
            SessionSummaryWindow.Show(MidiFileData.FilePath, run);
        }
    }

    /// <summary>Starts the piece again from the top as a fresh attempt.</summary>
    public static void PlayAgain()
    {
        DrillQueue.Clear();
        PracticeLoop.Clear();
        PracticeStats.Reset();
        StartFrom(0);
        MidiPlayer.RequestPlayback();
    }

    /// <summary>Starts the piece from a point rather than the top, counted in.</summary>
    public static void StartAt(double seconds)
    {
        PracticeLoop.Clear();
        PracticeStats.Reset();
        StartFrom(seconds);
        MidiPlayer.RequestPlayback();
    }

    /// <summary>Repeats a stretch of the piece until it is clean, as a fresh attempt.</summary>
    public static void Drill(double startSeconds, double endSeconds)
    {
        // A drill picked from the ribbon mid-run would otherwise drop that run's notes and minutes.
        ScoreBook.RecordRun(MidiFileData.FilePath, PracticeStats.Snapshot());
        PracticeLoop.LoopSpan(startSeconds, endSeconds);
        PracticeStats.Reset();
        StartFrom(startSeconds);
        MidiPlayer.RequestPlayback();
    }

    private static bool IsBackingNote(int index) =>
        MidiFileData.IsAssisted(index) || !MidiChannels.IsPractice(MidiFileData.Notes[index].Channel);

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

        if (IsLearningMode)
        {
            UpdatePractice();
        }
        else if (MidiPlayer.IsTimerRunning)
        {
            MidiPlayer.Timer += ImGui.GetIO().DeltaTime * 100f * (float)MidiPlayer.Speed * FallSpeedVal;
        }

        _hoveredNoteIndex = -1;
        int index = 0;
        var notes = MidiFileData.Notes;
        foreach (Note note in notes)
        {
            // Assisted notes are audible accompaniment, not a third hand the player needs to read.
            if (!MidiChannels.ShouldShowNotes(note.Channel) ||
                (MidiFileData.IsAssisted(index) && !IsEditMode))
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
            bool isRising = UpDirection && !IsLearningMode && !IsEditMode;
            if (isRising)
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
                    /* Whether the note is owed was already decided from the clock. All that is left
                       is to mark the block the piece is stopped on, which is a picture, so pixels are
                       the right thing to ask: the marked block is the one sitting on the line. */
                    bool isWaitingOnThis = KeysAskedFor.Contains(note.NoteNumber)
                                           && Math.Abs(py2 - PianoRenderer.P.Y) <= WaitMarkerTolerance;

                    if (isWaitingOnThis)
                    {
                        DrawAwaitedKey(index, note, col, py1);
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
                        MidiEditing.CommitHandEdits();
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

                            _hoveredNoteIndex = index;
                            HandleFingerInput(index);

                            if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && !_isRectMode)
                            {
                                // set left; committed once on release, so a drag across notes searches once
                                MidiEditing.SetRightHand(index, false);
                            }
                            else if (ImGui.IsMouseDown(ImGuiMouseButton.Right) && !_isRectMode)
                            {
                                // set right; committed once on release, so a drag across notes searches once
                                MidiEditing.SetRightHand(index, true);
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

                            _hoveredNoteIndex = index;
                            HandleFingerInput(index);

                            if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && !_isRectMode)
                            {
                                // set left; committed once on release, so a drag across notes searches once
                                MidiEditing.SetRightHand(index, false);
                            }
                            else if (ImGui.IsMouseDown(ImGuiMouseButton.Right) && !_isRectMode)
                            {
                                // set right; committed once on release, so a drag across notes searches once
                                MidiEditing.SetRightHand(index, true);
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

            var drawBounds = PlaybackNoteLayout.WithRetriggerGap(
                py1,
                py2,
                isRising,
                MidiFileData.HasRetriggerAtEnd(index));
            py1 = drawBounds.Top;
            py2 = drawBounds.Bottom;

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

                float blackLeft = PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width * 3 / 4;
                if (index == _hoveredNoteIndex)
                {
                    drawList.AddRect(new Vector2(blackLeft - 1, py1 - 1), new Vector2(blackLeft + PianoRenderer.Width / 2 + 1, py2 + 1),
                        ImGui.GetColorU32(Vector4.One), CoreSettings.NoteRoundness, ImDrawFlags.None, 2f * FontController.DSF);
                }
                DrawNoteAnnotations(drawList, index, note, blackLeft, blackLeft + PianoRenderer.Width / 2, py1, py2, true, isRising,
                    ImGui.ColorConvertU32ToFloat4(GetSharpColor(index)));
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

                float whiteLeft = PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width;
                if (index == _hoveredNoteIndex)
                {
                    drawList.AddRect(new Vector2(whiteLeft - 1, py1 - 1), new Vector2(whiteLeft + PianoRenderer.Width + 1, py2 + 1),
                        ImGui.GetColorU32(Vector4.One), CoreSettings.NoteRoundness, ImDrawFlags.None, 2f * FontController.DSF);
                }
                DrawNoteAnnotations(drawList, index, note, whiteLeft, whiteLeft + PianoRenderer.Width, py1, py2, false, isRising, col);
            }
            index++;
        }

        // Outside the edit block: a drag released over the progress bar must still be committed and saved.
        if (ImGui.IsMouseReleased(ImGuiMouseButton.Left) || ImGui.IsMouseReleased(ImGuiMouseButton.Right))
        {
            MidiEditing.FinishHandEdits();
        }
    }

    /// <summary>Moves the piece, and practice along with it, to a point in seconds.</summary>
    private static void SeekTo(double seconds)
    {
        MidiPlayer.MoveTo(seconds);
        MidiPlayer.Timer = (float)seconds * 100 * FallSpeedVal;
        _practice?.MoveTo(seconds);
        Metronome.MoveTo(seconds);
    }

    private static float PieceDuration =>
        (float)(MidiFileData.MidiFile?.GetDuration<MetricTimeSpan>().TotalSeconds ?? 0);

    /// <summary>How long the open piece runs for, in seconds.</summary>
    public static float Duration => PieceDuration;

    /// <summary>The keys practice is waiting on right now, empty when it is not waiting.</summary>
    public static IReadOnlySet<int> AwaitedKeys => _practice?.KeysAwaited ?? new HashSet<int>();

    public static bool IsPracticePanelOpen => _practicePanelOpen;

    public static void TogglePracticePanel() => _practicePanelOpen = !_practicePanelOpen;

    /// <summary>Moves the piece to a point and counts in, without ending the run.</summary>
    public static void JumpTo(double seconds) => StartFrom(seconds);

    /// <summary>Moves the piece to a point without counting in, which is what dragging over it does.</summary>
    public static void ScrubTo(double seconds) => SeekTo(seconds);

    /// <summary>Ends the attempt from outside the canvas, the way the stop button does.</summary>
    public static void Stop() => StopRun();

    /// <summary>
    /// Banks what was played and starts the piece again from the top. Restarting without banking
    /// would quietly throw away the run.
    /// </summary>
    public static void Restart()
    {
        IOHandle.ReleaseHeldNotes();
        CountIn.Cancel();
        ScoreBook.RecordRun(MidiFileData.FilePath, PracticeStats.Snapshot());
        PlayAgain();
    }

    public static void DrawPracticePanelIfOpen() => DrawPracticePanel();

    private static void GetPlaybackInputs()
    {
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
            float targetTime = Math.Clamp(MidiPlayer.Seconds + _panVelocity, 0, PieceDuration);
            SeekTo(Lerp(MidiPlayer.Seconds, targetTime, interpolationFactor));
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Space, false))
        {
            if (MidiPlayer.IsPlaybackRequested)
            {
                MidiPlayer.PausePlayback();
                CountIn.Cancel();
            }
            else
            {
                MidiPlayer.RequestPlayback();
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
            SeekTo(Math.Clamp(MidiPlayer.Seconds + n, 0, PieceDuration));
        }

        if (ImGui.IsKeyPressed(ImGuiKey.LeftArrow))
        {
            float n = ImGui.GetIO().KeyCtrl ? 0.1f : 1f;
            SeekTo(Math.Clamp(MidiPlayer.Seconds - n, 0, PieceDuration));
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
            CanvasSize = ImGui.GetContentRegionAvail();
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

            if (playMode)
            {
                DrawFreePlayBar();
                DrawPlayModeControls();
                DrawPlayModeRightControls();
                DrawSharedControls(playMode);
                return;
            }

            GetPlaybackInputs();
            DrawCountIn();

            // The bars are opaque rows of their own: notes pass under them, badges stop below them.
            float arrangeBar = PracticeChrome.ArrangeBarHeight;
            PracticeChrome.DrawArrangeBar(CanvasPos, CanvasSize.X);
            DrawShortcutHints(CanvasPos + new Vector2(0, arrangeBar));

            var bandOrigin = new Vector2(CanvasPos.X, NoteAreaTop);
            DrawOctaveLabels(bandOrigin);

            PracticeChrome.DrawSectionBadge(bandOrigin);
            if (PlayScreenText.ShowsRunStats(PracticeChrome.CurrentMode))
            {
                PracticeChrome.DrawRunStats(CanvasPos, CanvasSize);
            }
        }
    }

    /// <summary>
    /// The piece cut into its sections, each coloured by how it went last pass, so where the work is
    /// can be seen before a note is played. Clicking one starts from there.
    /// </summary>
    private static void DrawSectionRibbon(float top, float duration)
    {
        if (duration <= 0)
            return;

        float width = ImGui.GetIO().DisplaySize.X;
        float height = ImGuiUtils.Scaled(18);
        float gap = ImGuiUtils.Scaled(2);
        var drawList = ImGui.GetWindowDrawList();

        // Boundaries either side of every section, so a piece with no marks is still one section.
        var edges = new List<double> { 0 };
        edges.AddRange(MidiFileData.SectionTimes);
        edges.Add(duration);

        for (int section = 1; section < edges.Count; section++)
        {
            float from = (float)(edges[section - 1] / duration) * width;
            float to = (float)(edges[section] / duration) * width;
            if (to - from < gap)
                continue;

            float? accuracy = SectionGrades.For(section);
            var color = accuracy is not { } graded
                ? Palette.Unplayed
                : PracticeGrade.IsClean(graded) ? Palette.Clean : Palette.Warning;

            var min = new Vector2(from, top);
            var max = new Vector2(to - gap, top + height);

            // The top-left controls are drawn over the ribbon, so they get the pointer first.
            bool hovered = ImGui.IsMouseHoveringRect(min, max) && !ImGui.IsAnyItemHovered();

            drawList.AddRectFilled(min, max, ImGui.GetColorU32(color * (hovered ? 1.35f : 1f)),
                ImGuiUtils.Scaled(3));

            if (!hovered)
                continue;

            ImGui.SetTooltip(accuracy is { } shown
                ? $"section {section}  ·  {shown * 100:0}% last pass"
                : $"section {section}  ·  not played yet");

            if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                PracticeLoop.Clear();
                StartFrom(edges[section - 1]);
            }
        }
    }

    /// <summary>Which weak spot is being repeated, and how to reach the next one.</summary>
    private static void DrawDrillStrip(float top)
    {
        if (DrillQueue.Current is not { } spot)
            return;

        using AutoFont small = new(FontController.Font16_Icon12);

        string label = $"drill {DrillQueue.Position + 1}/{DrillQueue.Count}   bars {spot.FirstBar}-{spot.LastBar}";
        var buttonSize = ImGuiUtils.FixedSize(new Vector2(34, 26));
        float gap = ImGuiUtils.Scaled(8);
        float width = ImGui.CalcTextSize(label).X + gap * 4 + buttonSize.X * 3;
        float left = (ImGui.GetIO().DisplaySize.X - width) / 2;

        ImGui.SetCursorScreenPos(new Vector2(left, top));
        ImGui.BeginDisabled(DrillQueue.Position == 0);
        if (ImGui.Button($"{FontAwesome6.AngleLeft}##drill previous", buttonSize))
        {
            GoToDrill(DrillQueue.Step(-1));
        }
        ImGui.EndDisabled();

        ImGui.GetWindowDrawList().AddText(new Vector2(left + buttonSize.X + gap, top + ImGuiUtils.Scaled(4)),
            Palette.U32(Palette.Secondary), label);

        float rightOf = left + buttonSize.X + gap * 2 + ImGui.CalcTextSize(label).X;
        ImGui.SetCursorScreenPos(new Vector2(rightOf, top));
        ImGui.BeginDisabled(DrillQueue.Position >= DrillQueue.Count - 1);
        if (ImGui.Button($"{FontAwesome6.AngleRight}##drill next", buttonSize))
        {
            GoToDrill(DrillQueue.Step(1));
        }
        ImGui.EndDisabled();

        ImGui.SetCursorScreenPos(new Vector2(rightOf + buttonSize.X + gap, top));
        if (ImGui.Button($"{FontAwesome6.Xmark}##drill end", buttonSize))
        {
            DrillQueue.Clear();
            PracticeLoop.Clear();
        }
        ImGui.SetItemTooltip("Stop drilling and play the whole piece");
    }

    private static void GoToDrill(WeakSpot? spot)
    {
        if (spot is { } target)
        {
            Drill(target.StartSeconds, target.EndSeconds);
        }
    }

    /// <summary>The stretch being repeated, so the loop is visible without opening the panel.</summary>
    private static void DrawLoopSpan(float barHeight, float duration)
    {
        if (!PracticeLoop.IsActive || duration <= 0)
            return;

        float width = ImGui.GetIO().DisplaySize.X;
        float from = (float)(PracticeLoop.StartSeconds / duration) * width;
        float to = (float)(PracticeLoop.EndSeconds / duration) * width;

        var hand = ThemeManager.RightHandCol;
        var shade = ImGui.GetColorU32(new Vector4(hand.X, hand.Y, hand.Z, 0.22f));
        ImGui.GetWindowDrawList().AddRectFilled(new Vector2(from, 0), new Vector2(to, barHeight), shade);
    }

    /// <summary>The count, in the middle of the canvas where the player is already looking.</summary>
    private static void DrawCountIn()
    {
        int beat = CountIn.BeatNumber;
        if (!CountIn.IsCounting || beat < 1)
            return;

        using (AutoFont title = new(FontController.Title))
        {
            string text = beat.ToString();
            var size = ImGui.CalcTextSize(text);
            var centre = new Vector2((ImGui.GetIO().DisplaySize.X - size.X) / 2, (PianoRenderer.P.Y - size.Y) / 2);

            var drawList = ImGui.GetForegroundDrawList();
            drawList.AddText(centre + new Vector2(2), ImGui.GetColorU32(new Vector4(0, 0, 0, 0.6f)), text);
            drawList.AddText(centre, ImGui.GetColorU32(ThemeManager.RightHandCol), text);
        }
    }

    /// <summary>
    /// The shortcuts are worth more than the screen space they take until they are learned, so the
    /// line stays until it is dismissed and never comes back on its own.
    /// </summary>
    private static void DrawShortcutHints(Vector2 bandOrigin)
    {
        float height = PracticeChrome.HintsBandHeight;
        if (height <= 0)
            return;

        /* A band of its own above the notes: as a plate over the canvas it hid the finger of every note
           entering at the top. Keys are keycaps, so "left right seek up down speed" no longer runs together. */
        var drawList = ImGui.GetWindowDrawList();
        float width = CanvasSize.X;
        drawList.AddRectFilled(bandOrigin, bandOrigin + new Vector2(width, height), Palette.U32(ImGuiTheme.HtmlToVec4("#0D0F13")));
        drawList.AddLine(bandOrigin + new Vector2(0, height), bandOrigin + new Vector2(width, height), Palette.U32(Palette.Hairline));

        var close = new Vector2(ImGuiUtils.Scaled(22));
        float gap = ImGuiUtils.Scaled(12);
        float hintsWidth = PracticeChrome.DrawKeycaps(drawList, Vector2.Zero, PlayScreenText.ShortcutHints, isMeasureOnly: true);
        float left = bandOrigin.X + (width - hintsWidth - gap - close.X) / 2;
        float middle = bandOrigin.Y + height / 2;
        PracticeChrome.DrawKeycaps(drawList, new Vector2(left, middle), PlayScreenText.ShortcutHints);

        ImGui.SetCursorScreenPos(new Vector2(left + hintsWidth + gap, middle - close.Y / 2));
        using (AutoFont small = new(FontController.Font16_Icon12))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Vector2.Zero);
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, ImGuiUtils.Scaled(4));
            if (ImGui.Button($"{FontAwesome6.Xmark}##hide hints", close))
            {
                CoreSettings.SetShowShortcutHints(false);
            }
            ImGui.PopStyleVar(2);
        }
        ImGui.SetItemTooltip("Hide these. Settings can bring them back.");
    }

    private static void DrawProgressBar()
    {
        // Reading the duration walks the file, so it is read once and handed down.
        float duration = PieceDuration;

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

        if (ImGui.SliderFloat("##Progress slider", ref MidiPlayer.Seconds, 0, duration, "%.1f",
            ImGuiSliderFlags.NoRoundToFormat | ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput))
        {
            SeekTo(MidiPlayer.Seconds);
        }
        _isProgressBarActive = ImGui.IsItemActive();
        _isProgressBarHovered = ImGui.IsItemHovered();
        if (_isProgressBarActive && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeEW);
        }

        var pBarHeight = ImGui.GetItemRectSize().Y;
        var pBarWidth = duration <= 0 ? 0 : ImGui.GetIO().DisplaySize.X * MidiPlayer.Seconds / duration;
        var v3 = new Vector3(ThemeManager.RightHandCol.X, ThemeManager.RightHandCol.Y, ThemeManager.RightHandCol.Z);
        ImGui.GetWindowDrawList().AddRectFilled(Vector2.Zero, new Vector2(pBarWidth, pBarHeight), ImGui.GetColorU32(new Vector4(v3, 0.2f)));

        DrawLoopSpan(pBarHeight, duration);
        DrawSectionRibbon(pBarHeight + ImGuiUtils.Scaled(3), duration);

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
                MidiPlayer.RequestPlayback();
            }
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = Vector4.One;
            var pauseColor = MidiPlayer.IsTimerRunning ? Vector4.One : new(0.70f, 0.22f, 0.22f, 1);
            ImGui.SameLine();
            // PAUSE BUTTON
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = pauseColor;
            if (ImGui.Button($"{FontAwesome6.Pause}", new(ImGuiUtils.FixedSize(new Vector2(50)).X, ImGui.GetWindowSize().Y)))
            {
                MidiPlayer.PausePlayback();
            }
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = Vector4.One;
            ImGui.SameLine();
            // STOP BUTTON
            if (ImGui.Button($"{FontAwesome6.Stop}", new(ImGuiUtils.FixedSize(new Vector2(50)).X, ImGui.GetWindowSize().Y)) || ImGui.IsKeyPressed(ImGuiKey.Backspace, false))
            {
                StopRun();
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
                            MidiPlayer.RequestPlayback();
                        }
                        break;
                    case RecorderStatus.Recording:
                        ScreenRecorder.EndRecording();
                        IOHandle.ReleaseHeldNotes();
                        MidiPlayer.PausePlayback();
                        SeekTo(0);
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
        int muteSlot = hasSideButton ? 3 : 2;

        var directionIcon = UpDirection ? FontAwesome6.ArrowUp : FontAwesome6.ArrowDown;
        var showTextIcon = ShowTextNotes ? FontAwesome6.TextHeight : FontAwesome6.TextSlash;

        if (!IsLearningMode && !IsEditMode)
        {
            // NOTES DIRECTION BUTTON
            ImGui.PushFont(FontController.Font16_Icon16);
            ImGui.SetCursorScreenPos(IconSlot(2));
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
            ImGui.SetCursorScreenPos(IconSlot(2));
            if (ImGui.Button(FontAwesome6.WandMagic, ImGuiUtils.FixedSize(new Vector2(50))))
            {
                HandAssignments.ApplyAutoSplit();
                MidiEditing.SaveData();
            }
            ImGui.PopFont();
            ImGui.SetItemTooltip("Separate the hands automatically again, discarding manual edits");
        }

        // NOTES NOTATION BUTTON
        ImGui.PushFont(FontController.Font16_Icon16);
        ImGui.SetCursorScreenPos(IconSlot(1));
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

            ImGui.SetCursorScreenPos(IconSlot(1) + new Vector2(0, ImGuiUtils.FixedSize(new Vector2(60)).Y));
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
            foreach (var speed in Enum.GetValues(typeof(FallSpeeds)))
            {
                if (ImGui.Selectable(speed.ToString()))
                {
                    SetFallSpeed((FallSpeeds)speed);
                }
            }
            ImGui.EndCombo();
        }

        ImGui.TextDisabled("tempo");
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##Playback speed", PlayScreenText.Tempo(MidiPlayer.Speed), ImGuiComboFlags.HeightLarge))
        {
            for (float i = 0.25f; i <= 4; i += 0.25f)
            {
                if (ImGui.Selectable(PlayScreenText.Tempo(i)))
                {
                    MidiPlayer.Speed = i;
                }
            }
            ImGui.EndCombo();
        }
    }

    /// <summary>
    /// Tempo, tracks, accuracy and hold were four loose controls stacked down the corner. Together
    /// they are one thing, how this run is set up, so they live in one panel that folds away.
    /// </summary>
    private static void DrawPracticePanel()
    {
        if (!_practicePanelOpen)
            return;

        // Under the rail on the right, where it hangs off the button that opened it.
        float width = ImGuiUtils.FixedSize(new Vector2(230)).X;
        ImGui.SetCursorScreenPos(new(ImGui.GetIO().DisplaySize.X - width - ImGuiUtils.Scaled(20),
            PlaybackNoteLayout.SidePanelTop(NoteAreaTop, FontController.DSF)));

        ImGui.PushStyleColor(ImGuiCol.ChildBg, Palette.Panel);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, ImGuiUtils.Scaled(Cards.Radius));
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
        PanelRow("tempo", PlayScreenText.Tempo(MidiPlayer.Speed));
        float speed = (float)MidiPlayer.Speed;
        ImGui.SetNextItemWidth(-1);
        if (ImGui.SliderFloat("##Learning tempo", ref speed, MinPlaybackSpeed, MaxPlaybackSpeed, "",
                ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput))
        {
            MidiPlayer.Speed = MathF.Round(speed / PlaybackSpeedStep) * PlaybackSpeedStep;
        }
        Drawings.Tooltip("Tempo of the piece while practising");

        DrawHoldStrictness();
    }

    /// <summary>How much of a note has to be held before practice mode moves on.</summary>
    private static void DrawHoldStrictness()
    {
        PanelRow("hold length", PlayScreenText.HoldValue(CoreSettings.HoldStrictness));
        ImGui.SetNextItemWidth(-1);
        ImGui.SliderInt("##Hold notes", ref CoreSettings.HoldStrictness, 0, 100, "",
            ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput);
        Drawings.Tooltip("How much of a note's written length has to be held before the piece moves on. " +
            "0% lets a tap through, 100% holds you to the whole note.");
    }

    /// <summary>
    /// A label with its value at the right end of the same row. The value is never drawn inside the
    /// slider, where the grab sat on it and turned "1.00x" into "100x".
    /// </summary>
    private static void PanelRow(string label, string value, Vector4? valueColor = null)
    {
        ImGui.TextDisabled(label);
        ImGui.SameLine();
        ImGui.SetCursorPosX(ImGui.GetWindowContentRegionMax().X - ImGui.CalcTextSize(value).X);
        ImGui.PushStyleColor(ImGuiCol.Text, valueColor ?? Palette.Text);
        ImGui.TextUnformatted(value);
        ImGui.PopStyleColor();
    }

    /// <summary>
    /// While the piece waits, the key it waits for is lit in the hand colour with its finger on the
    /// face, so the player looks at the keyboard and sees the answer, not a 10 px dot to trace up.
    /// The block on the line gets a pulsing outline for the same reason.
    /// </summary>
    private static void DrawAwaitedKey(int index, Note note, Vector4 handColor, float blockTop)
    {
        var drawList = ImGui.GetForegroundDrawList();
        bool isBlackKey = note.NoteName.ToString().EndsWith("Sharp");
        float keyTop = PianoRenderer.P.Y;
        float left;
        float right;
        float bottom;
        float fillTop;

        if (isBlackKey)
        {
            left = PianoRenderer.P.X + PianoRenderer.BlackNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width + PianoRenderer.Width * 3 / 4;
            right = left + PianoRenderer.Width / 2;
            bottom = keyTop + PianoRenderer.Height / 1.5f;
            fillTop = keyTop;
        }
        else
        {
            left = PianoRenderer.P.X + PianoRenderer.WhiteNoteToKey.GetValueOrDefault(note.NoteNumber, 0) * PianoRenderer.Width;
            right = left + PianoRenderer.Width;
            bottom = keyTop + PianoRenderer.Height;
            // Only the part below the black keys, so the neighbours are not tinted with it.
            fillTop = keyTop + PianoRenderer.Height / 1.5f;
        }

        var fill = handColor with { W = 0.55f };
        drawList.AddRectFilled(new Vector2(left + 1, fillTop), new Vector2(right - 1, bottom - 1),
            ImGui.GetColorU32(fill), ImGuiUtils.Scaled(4));

        float pulse = 1f + 2f * (0.5f + 0.5f * MathF.Sin((float)ImGui.GetTime() * MathF.Tau));
        drawList.AddRect(new Vector2(left - 1, Math.Max(blockTop, CanvasPos.Y) - 1), new Vector2(right + 1, keyTop + 1),
            ImGui.GetColorU32(handColor with { W = 1f }), ImGuiUtils.Scaled(2), ImDrawFlags.None, pulse);

        int finger = ShowFingerings ? MidiEditing.GetFinger(index) : 0;
        if (finger == 0)
            return;

        float radius = PlaybackNoteLayout.FingerBadgeRadius(isBlackKey, FontController.DSF, right - left);
        var center = new Vector2((left + right) / 2, bottom - ImGuiUtils.Scaled(24) - radius);
        DrawFingerBadge(drawList, center, radius, finger, isBlackKey,
            !LeftRightData.S_IsRightNote.ElementAtOrDefault(index), false);
    }

    /// <summary>
    /// One badge for a finger everywhere it is shown: white with a dark digit, readable on both hand
    /// colours. Hands are never told by colour alone: the right hand's badge is round, the left's square.
    /// A finger the user set is ringed in amber, so a correction can be seen to have stuck.
    /// </summary>
    private static void DrawFingerBadge(ImDrawListPtr drawList, Vector2 center, float radius, int finger,
        bool isBlackKey, bool isLeftHand, bool isUserSet)
    {
        uint shadow = ImGui.GetColorU32(new Vector4(0, 0, 0, 0.35f));
        uint paper = ImGui.GetColorU32(Vector4.One);
        float outline = 1.5f * FontController.DSF;

        if (isLeftHand)
        {
            var half = new Vector2(radius * 0.92f);
            float rounding = radius * 0.4f;
            drawList.AddRectFilled(center - half - new Vector2(outline), center + half + new Vector2(outline), shadow, rounding + outline);
            drawList.AddRectFilled(center - half, center + half, paper, rounding);
            if (isUserSet)
            {
                drawList.AddRect(center - half - new Vector2(outline), center + half + new Vector2(outline),
                    ImGui.GetColorU32(EditedFingerCol), rounding + outline, ImDrawFlags.None, 2f * FontController.DSF);
            }
        }
        else
        {
            drawList.AddCircleFilled(center, radius + outline, shadow, 24);
            drawList.AddCircleFilled(center, radius, paper, 24);
            if (isUserSet)
            {
                drawList.AddCircle(center, radius + outline, ImGui.GetColorU32(EditedFingerCol), 24, 2f * FontController.DSF);
            }
        }

        // Drawn at the font's own size: a scaled glyph goes soft, which is what made the old digit hard to read.
        // One digit size on every block, black keys included.
        var digitFont = FontController.GetFontOfSize(15);
        string digit = finger.ToString();
        var at = center - digitFont.CalcTextSizeA(digitFont.FontSize, float.MaxValue, 0, digit) / 2;
        drawList.AddText(digitFont, digitFont.FontSize, new Vector2(MathF.Round(at.X), MathF.Round(at.Y)),
            ImGui.GetColorU32(Palette.Canvas), digit);
    }

    /// <summary>
    /// The finger as a white badge with a dark digit, readable on either hand colour, at the edge of
    /// the block that reaches the keys first. The note text is smaller, lighter and on the far side of
    /// it, so "G" and "3" cannot run together into "G3".
    /// </summary>
    private static void DrawNoteAnnotations(ImDrawListPtr drawList, int index, Note note,
        float left, float right, float top, float bottom, bool isBlackKey, bool isRising, Vector4 blockColor)
    {
        int finger = ShowFingerings ? MidiEditing.GetFinger(index) : 0;
        string noteText = ShowTextNotes ? PlayScreenText.NoteText(TextType, note.NoteNumber, note.Velocity) : "";
        if (finger == 0 && noteText.Length == 0)
            return;

        var textFont = FontController.Label;
        float textSize = textFont.FontSize;
        float centerX = (left + right) / 2;
        float canvasTop = BadgeAreaTop;
        float canvasBottom = PianoRenderer.P.Y;
        // Picked per block: white at 75% measured 1.45:1 on the green hand.
        uint textColor = ImGui.GetColorU32(PlaybackNoteLayout.IsDarkTextOn(blockColor)
            ? Palette.Canvas with { W = 0.85f }
            : Vector4.One);

        if (finger == 0)
        {
            // Text on its own still rides the leading edge, where the badge would have been.
            var alone = PlaybackNoteLayout.PlaceFingerBadge(top, bottom, canvasTop, canvasBottom, 0, textSize, isRising);
            if (alone.NoteTextTop is { } y)
            {
                DrawCentredText(drawList, textFont, textSize, centerX, y, textColor, noteText);
            }
            return;
        }

        float radius = PlaybackNoteLayout.FingerBadgeRadius(isBlackKey, FontController.DSF, right - left);
        var badge = PlaybackNoteLayout.PlaceFingerBadge(top, bottom, canvasTop, canvasBottom, radius,
            noteText.Length == 0 ? 0 : textSize, isRising);
        if (!badge.IsVisible)
            return;
        var center = new Vector2(centerX, badge.CenterY);

        bool isLeftHand = !LeftRightData.S_IsRightNote.ElementAtOrDefault(index);
        bool isUserSet = IsEditMode && index < LeftRightData.S_Fingers.Count && LeftRightData.S_Fingers[index] > 0;
        DrawFingerBadge(drawList, center, radius, finger, isBlackKey, isLeftHand, isUserSet);

        if (badge.NoteTextTop is { } textTop)
        {
            DrawCentredText(drawList, textFont, textSize, centerX, textTop, textColor, noteText);
        }
    }

    private static void DrawCentredText(ImDrawListPtr drawList, ImFontPtr font, float size, float centerX, float top,
        uint color, string text)
    {
        var textSize = font.CalcTextSizeA(size, float.MaxValue, 0, text);
        drawList.AddText(font, size, new Vector2(centerX - textSize.X / 2, top), color, text);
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
        int total = PracticeStats.TotalNotes;
        float accuracy = PracticeStats.Accuracy;
        var barColor = accuracy >= 0.95f ? ThemeManager.RightHandCol
            : accuracy >= 0.8f ? new Vector4(0.95f, 0.75f, 0.2f, 1f)
            : ThemeManager.LeftHandCol;

        // TextColored reads its text as a format string, which ate "% " and printed "0· 337 wrong".
        PanelRow("accuracy", PlayScreenText.Accuracy(PracticeStats.CorrectNotes, PracticeStats.WrongNotes),
            total == 0 ? Palette.Tertiary : Palette.Text);

        ImGui.PushStyleColor(ImGuiCol.PlotHistogram, barColor);
        ImGui.ProgressBar(total == 0 ? 0f : accuracy, new Vector2(-1, ImGuiUtils.FixedSize(new Vector2(8)).Y), string.Empty);
        ImGui.PopStyleColor();
        Drawings.Tooltip("Notes struck when Openthesia asked for them, against notes struck when it did not.\n" +
            "Stop banks the run and starts a new one.");

        var best = ScoreBook.Best(MidiFileData.FilePath);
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
        if (MidiChannels.Channels.Count == 0)
            return;

        ImGui.TextDisabled("tracks");
        ImGui.SetNextItemWidth(-1);

        /* A file written on one channel still gets the row, naming the instrument it holds. Hiding it
           reads as a setting that went missing, and leaves no way to see what the file actually is.
           Counted from the file's own channels: the muted set can hold channels the file lacks, which
           printed "-1/2 tracks". */
        var tracks = MidiChannels.Channels
            .Select(channel => (channel.Name, !MidiChannels.IsMuted(channel.Channel)))
            .ToList();
        string label = $"{FontAwesome6.Sliders} {PlayScreenText.Tracks(tracks)}";

        if (!ImGui.BeginCombo("##Channels", label, ImGuiComboFlags.HeightLarge))
            return;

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

                // notes: every part you are playing yourself
                ImGui.TableSetColumnIndex(1);
                bool isPractice = MidiChannels.IsPractice(channel.Channel);
                if (ImGui.Checkbox($"##notes{channel.Channel}", ref isPractice))
                {
                    MidiChannels.SetPractice(channel.Channel, isPractice);
                    ReapplyAutoHandSplit();
                }

                // music: whether Openthesia plays it
                ImGui.TableSetColumnIndex(2);
                bool isAudible = !MidiChannels.IsMuted(channel.Channel);
                if (ImGui.Checkbox($"##music{channel.Channel}", ref isAudible))
                {
                    MidiChannels.SetMuted(channel.Channel, !isAudible);
                    IOHandle.ReleaseHeldNotes(); // a note sounding when its part goes quiet would hang
                }
            }

            ImGui.EndTable();
        }

        ImGui.Separator();
        if (ImGui.SmallButton("Unmute all"))
        {
            MidiChannels.UnmuteAll();
        }
        Drawings.Tooltip("Automatic audio only. Does not change notes.");
        ImGui.SameLine();
        if (ImGui.SmallButton("Mute all"))
        {
            foreach (var channel in MidiChannels.Channels)
            {
                MidiChannels.SetMuted(channel.Channel, true);
            }
            IOHandle.ReleaseHeldNotes();
        }
        Drawings.Tooltip("Automatic audio only. Does not change notes.");

        ImGui.EndCombo();
    }

    /// <summary>
    /// Changing the selected parts changes which voices belong to the player, so the guessed hands
    /// are worth redoing. Hands the user saved themselves are never touched.
    /// </summary>
    private static void ReapplyAutoHandSplit()
    {
        if (!CoreSettings.AutoHandSplit || MidiEditing.HasSavedData())
            return;

        HandAssignments.ApplyAutoSplit();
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

    /// <summary>The band under the free-play controls, drawn first so every control sits on top of it.</summary>
    private static void DrawFreePlayBar()
    {
        float bar = PracticeChrome.U(PracticeChrome.RailHeight);
        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(CanvasPos, CanvasPos + new Vector2(CanvasSize.X, bar), Palette.U32(Palette.Rail));
        drawList.AddLine(CanvasPos + new Vector2(0, bar), CanvasPos + new Vector2(CanvasSize.X, bar), Palette.U32(Palette.Hairline));
    }

    private static void DrawSharedControls(bool playMode)
    {
        // TOP BAR: the same band, chevron and title as the playback screen, so both read as one app.
        float bar = PracticeChrome.U(PracticeChrome.RailHeight);
        float square = PracticeChrome.U(38);
        float padding = PracticeChrome.U(20);
        float middle = CanvasPos.Y + bar / 2;

        // BACK BUTTON
        ImGui.BeginDisabled(ScreenRecorder.Status == RecorderStatus.Recording);
        if (PracticeChrome.IconButton(FontAwesome6.ChevronLeft, new Vector2(CanvasPos.X + padding, middle - square / 2), square, false)
            || ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            MidiPlayer.PausePlayback();
            MidiPlayer.Playback?.MoveToStart();
            MidiPlayer.Timer = 0;
            CountIn.Cancel();
            PracticeLoop.Clear();
            ScoreBook.RecordRun(MidiFileData.FilePath, PracticeStats.Snapshot());
            SetLearningMode(false);
            _practice = null;
            var route = playMode ? Enums.Windows.Home : Enums.Windows.MidiBrowser;
            WindowsManager.SetWindow(route);
        }
        ImGui.EndDisabled();
        ImGui.SetItemTooltip("Back");

        float titleRight;
        using (AutoFont title = new(FontController.GetFontOfSize(17)))
        {
            var titleAt = new Vector2(CanvasPos.X + padding + square + PracticeChrome.U(20), middle - ImGui.GetTextLineHeight() / 2);
            Cards.Text(titleAt, "Free play", Palette.Text);
            titleRight = titleAt.X + ImGui.CalcTextSize("Free play").X;
        }

        var neonIcon = CoreSettings.NeonFx ? FontAwesome6.Lightbulb : FontAwesome6.PowerOff;

        // GLOW BUTTON, then the note colours, on a row under the bar.
        float rowTop = CanvasPos.Y + bar + PracticeChrome.U(12);
        ImGui.PushFont(FontController.Font16_Icon12);
        ImGui.SetCursorScreenPos(new(CanvasPos.X + padding, rowTop));
        if (ImGui.Button($"{neonIcon}  Glow", new Vector2(0, square)))
        {
            CoreSettings.SetNeonFx(!CoreSettings.NeonFx);
        }
        ImGui.SetItemTooltip(CoreSettings.NeonFx ? "Turn the note glow off" : "Turn the note glow on");

        float swatchY = rowTop + (square - ImGui.GetFrameHeight()) / 2;
        ImGui.SameLine(0, PracticeChrome.U(20));
        ImGui.SetCursorScreenPos(new(ImGui.GetCursorScreenPos().X, swatchY + ImGui.GetStyle().FramePadding.Y));
        ImGui.TextDisabled("Note colours");

        // LEFT HAND COLOR PICKER
        ImGui.SameLine(0, PracticeChrome.U(10));
        ImGui.SetCursorScreenPos(new(ImGui.GetCursorScreenPos().X, swatchY));
        ImGui.ColorEdit4("Left hand##colour", ref ThemeManager.LeftHandCol, ImGuiColorEditFlags.NoInputs
            | ImGuiColorEditFlags.NoDragDrop | ImGuiColorEditFlags.NoOptions | ImGuiColorEditFlags.NoAlpha);
        ImGui.SetItemTooltip("Change the left hand's note colour");

        // RIGHT HAND COLOR PICKER
        ImGui.SameLine(0, PracticeChrome.U(16));
        ImGui.SetCursorScreenPos(new(ImGui.GetCursorScreenPos().X, swatchY));
        ImGui.ColorEdit4("Right hand##colour", ref ThemeManager.RightHandCol, ImGuiColorEditFlags.NoInputs
            | ImGuiColorEditFlags.NoDragDrop | ImGuiColorEditFlags.NoOptions | ImGuiColorEditFlags.NoAlpha);
        ImGui.SetItemTooltip("Change the right hand's note colour");
        ImGui.PopFont();

        if (!playMode)
        {
            DrawHandToggleButtons();
        }

        if (CoreSettings.SoundEngine == SoundEngine.SoundFonts)
        {
            // SOUNDFONTS DROPDOWN LIST, in the bar after the title
            using AutoFont soundFont = new(FontController.Font16_Icon12);
            ImGui.SetCursorScreenPos(new(titleRight + PracticeChrome.U(24), middle - ImGui.GetFrameHeight() / 2));
            if (ImGui.BeginCombo("##SoundFont", $"{FontAwesome6.Music}  {SoundFontPlayer.ActiveSoundFont}", ImGuiComboFlags.HeightLargest | ImGuiComboFlags.WidthFitPreview))
            {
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
            ImGui.SetItemTooltip("Sound");
        }
#if OT_WINDOWS
        else if (CoreSettings.SoundEngine == SoundEngine.Plugins)
        {
            var instrument = VstPlayer.PluginsChain?.PluginInstrument;
            var name = instrument == null ? "No Plugin Instrument" : instrument.PluginName;

            // PLUGINS DROPDOWN LIST
            ImGui.SetCursorScreenPos(new(titleRight + PracticeChrome.U(24), middle - ImGui.GetFrameHeight() / 2));
            if (ImGui.BeginCombo("##Plugins", name, ImGuiComboFlags.HeightLargest | ImGuiComboFlags.WidthFitPreview))
            {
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
        }
#endif

        // SUSTAIN PEDAL: a pill that fills green while the pedal is down, in place of the sketch image.
        using (AutoFont pedalFont = new(FontController.Font16_Icon12))
        {
            bool isDown = IOHandle.SustainPedalActive;
            var pedalSize = new Vector2(PracticeChrome.U(84), square);
            ImGui.SetCursorScreenPos(CanvasPos + CanvasSize - pedalSize - new Vector2(padding, PracticeChrome.U(16)));
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, square / 2);
            if (isDown)
            {
                ImGui.PushStyleColor(ImGuiCol.Button, Palette.Clean);
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, ImGuiUtils.DarkenColor(Palette.Clean, 0.15f));
                ImGui.PushStyleColor(ImGuiCol.Text, Palette.OnClean);
            }
            if (ImGui.Button("Pedal##sustain", pedalSize))
            {
                IOHandle.OnEventReceived(null, new Melanchall.DryWetMidi.Multimedia.MidiEventReceivedEventArgs(
                    new ControlChangeEvent(ControlUtilities.AsSevenBitNumber(ControlName.DamperPedal),
                    new SevenBitNumber((byte)(isDown ? 0 : 100)))));
                DevicesManager.ODevice?.SendEvent(new ControlChangeEvent(new SevenBitNumber(64), new SevenBitNumber((byte)(isDown ? 0 : 100))));
            }
            if (isDown)
            {
                ImGui.PopStyleColor(3);
            }
            ImGui.PopStyleVar();
            ImGui.SetItemTooltip(isDown ? "Sustain pedal is down. Click to lift it." : "Sustain pedal. Click to hold it down.");
        }
    }

    private static void DrawPlayModeControls()
    {
        // Each control says what it does: three bare icons left recording to trial and error.
        float buttonWidth = PracticeChrome.U(104);
        float controlHeight = PracticeChrome.U(38);
        float rowWidth = buttonWidth * 3 + ImGui.GetStyle().ItemSpacing.X * 2;
        float barMiddle = CanvasPos.Y + PracticeChrome.U(PracticeChrome.RailHeight) / 2;
        ImGui.SetNextWindowPos(new Vector2(ImGui.GetIO().DisplaySize.X / 2 - rowWidth / 2, barMiddle - controlHeight / 2));
        if (ImGui.BeginChild("Player controls", new Vector2(rowWidth, controlHeight), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            var recordColor = MidiRecording.IsRecording() ? new Vector4(1, 0, 0, 1) : Vector4.One;

            // RECORD BUTTON
            ImGui.PushFont(FontController.Font16_Icon12);
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = recordColor;
            if (ImGui.Button($"{FontAwesome6.CircleDot}  {(MidiRecording.IsRecording() ? "Recording" : "Record")}", new(buttonWidth, ImGui.GetWindowSize().Y)))
            {
                MidiRecording.StartRecording();
            }
            ImGuiTheme.Style.Colors[(int)ImGuiCol.Text] = Vector4.One;
            ImGui.SameLine();
            // STOP BUTTON: plain text, disabled while nothing records. Red on grey read as an error at 2.95:1.
            ImGui.BeginDisabled(!MidiRecording.IsRecording());
            if (ImGui.Button($"{FontAwesome6.Stop}  Stop", new(buttonWidth, ImGui.GetWindowSize().Y)))
            {
                MidiRecording.StopRecording();
            }
            ImGui.EndDisabled();
            ImGui.SameLine();
            // SAVE RECORDING BUTTON
            if (ImGui.Button($"{FontAwesome6.SdCard}  Save", new(buttonWidth, ImGui.GetWindowSize().Y)))
            {
                MidiRecording.SaveRecordingToFile();
            }
            ImGui.SetItemTooltip("Save the last recording as a MIDI file");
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
        DrawFreePlayHint();

        if (MidiRecording.IsRecording())
            return;

        using AutoFont controls = new(FontController.Font16_Icon12);

        // Laid out from the right edge, so the fullscreen button can no longer sit on "recording".
        float square = PracticeChrome.U(38);
        float padding = PracticeChrome.U(20);
        float bar = PracticeChrome.U(PracticeChrome.RailHeight);
        float recordingWidth = ImGui.CalcTextSize("View last recording").X + PracticeChrome.U(28);
        float right = CanvasPos.X + CanvasSize.X - padding;
        var xs = PlaybackNoteLayout.RightAlignedRow(right, PracticeChrome.U(8), recordingWidth, square);
        float top = CanvasPos.Y + (bar - square) / 2;

        // VIEW LAST RECORDING BUTTON
        ImGui.SetCursorScreenPos(new(xs[0], top));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, PracticeChrome.U(8));
        if (ImGui.Button("View last recording", new Vector2(recordingWidth, square)))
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
        ImGui.PopStyleVar();

        // FULLSCREEN BUTTON
        var fullScreenIcon = Program._window.WindowState == WindowState.BorderlessFullScreen ? FontAwesome6.Minimize : FontAwesome6.Expand;
        if (PracticeChrome.IconButton(fullScreenIcon, new Vector2(xs[1], top), square, false))
        {
            var windowsState = Program._window.WindowState == WindowState.BorderlessFullScreen ? WindowState.Normal : WindowState.BorderlessFullScreen;
            Program._window.WindowState = windowsState;
        }
        ImGui.SetItemTooltip("Full screen");

        // FALLSPEED DROPDOWN LIST, on the row under the bar, right-aligned
        float rowTop = CanvasPos.Y + bar + PracticeChrome.U(12);
        string preview = $"{FallSpeed}";
        float comboWidth = ImGui.CalcTextSize(preview).X + ImGui.GetFrameHeight() + ImGui.GetStyle().FramePadding.X * 2;
        float labelWidth = ImGui.CalcTextSize("fall speed").X;
        float comboX = right - comboWidth;
        ImGui.SetCursorScreenPos(new(comboX - PracticeChrome.U(10) - labelWidth, rowTop + (square - ImGui.GetTextLineHeight()) / 2));
        ImGui.TextDisabled("fall speed");
        ImGui.SetCursorScreenPos(new(comboX, rowTop + (square - ImGui.GetFrameHeight()) / 2));
        if (ImGui.BeginCombo("##Fall speed", preview,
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
    }

    /// <summary>An empty, silent canvas says nothing about why, so it says what to do, with the way there.</summary>
    private static void DrawFreePlayHint()
    {
        if (IOHandle.NoteRects.Count > 0)
            return;

        bool hasInput = DevicesManager.IDevice != null;
        string hint = PlayScreenText.FreePlayHint(hasInput);

        using AutoFont font = new(FontController.GetFontOfSize(17));
        var size = ImGui.CalcTextSize(hint);
        float middle = CanvasPos.Y + (PianoRenderer.P.Y - CanvasPos.Y) / 2;
        var at = new Vector2(CanvasPos.X + (CanvasSize.X - size.X) / 2, middle - size.Y);
        ImGui.GetWindowDrawList().AddText(at, ImGui.GetColorU32(ImGuiTheme.HtmlToVec4("#C9CDD2")), hint);

        if (hasInput)
            return;

        using AutoFont buttonFont = new(FontController.Font16_Icon12);
        string label = $"{FontAwesome6.Keyboard}  Open Devices";
        var buttonSize = new Vector2(ImGui.CalcTextSize(label).X + PracticeChrome.U(28), PracticeChrome.U(36));
        ImGui.SetCursorScreenPos(new Vector2(CanvasPos.X + (CanvasSize.X - buttonSize.X) / 2, middle + PracticeChrome.U(12)));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, PracticeChrome.U(8));
        if (ImGui.Button(label, buttonSize))
        {
            WindowsManager.SetWindow(Enums.Windows.Settings);
        }
        ImGui.PopStyleVar();
    }
}
