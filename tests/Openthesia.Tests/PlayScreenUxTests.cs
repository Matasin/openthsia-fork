using Openthesia.Core;
using Openthesia.Enums;
using Openthesia.Ui;
using Xunit;

namespace Openthesia.Tests;

public class FingerBadgePlacementTests
{
    private const float Radius = 11f;
    private const float CanvasTop = 100f;
    private const float CanvasBottom = 800f;

    [Fact]
    public void Sits_at_the_bottom_edge_of_a_falling_block()
    {
        var badge = PlaybackNoteLayout.PlaceFingerBadge(300f, 500f, CanvasTop, CanvasBottom, Radius, 0f, false);

        Assert.Equal(500f - 4f - Radius, badge.CenterY);
        Assert.False(badge.IsOutsideBlock);
    }

    [Fact]
    public void Sits_at_the_top_edge_of_a_rising_block()
    {
        var badge = PlaybackNoteLayout.PlaceFingerBadge(300f, 500f, CanvasTop, CanvasBottom, Radius, 0f, true);

        Assert.Equal(300f + 4f + Radius, badge.CenterY);
    }

    [Fact]
    public void Stays_inside_the_canvas_while_a_long_block_enters_from_the_top()
    {
        var badge = PlaybackNoteLayout.PlaceFingerBadge(-400f, CanvasTop + 20f, CanvasTop, CanvasBottom, Radius, 0f, false);

        Assert.True(badge.CenterY - Radius >= CanvasTop);
    }

    [Fact]
    public void Stays_above_the_keyboard_while_the_block_is_held_past_the_line()
    {
        var badge = PlaybackNoteLayout.PlaceFingerBadge(600f, 950f, CanvasTop, CanvasBottom, Radius, 0f, false);

        Assert.True(badge.CenterY + Radius <= CanvasBottom);
        Assert.True(badge.CenterY - Radius >= 600f);
    }

    [Fact]
    public void Moves_above_a_block_too_short_to_hold_it()
    {
        var badge = PlaybackNoteLayout.PlaceFingerBadge(400f, 415f, CanvasTop, CanvasBottom, Radius, 12f, false);

        Assert.True(badge.IsOutsideBlock);
        Assert.Equal(400f - 2f - Radius, badge.CenterY);
        Assert.Null(badge.NoteTextTop);
    }

    [Fact]
    public void Puts_the_note_text_above_the_badge_when_there_is_room()
    {
        var badge = PlaybackNoteLayout.PlaceFingerBadge(300f, 500f, CanvasTop, CanvasBottom, Radius, 12f, false);

        Assert.NotNull(badge.NoteTextTop);
        Assert.True(badge.NoteTextTop + 12f <= badge.CenterY - Radius);
    }

    [Fact]
    public void Drops_the_note_text_first_on_a_block_with_room_for_the_badge_only()
    {
        var badge = PlaybackNoteLayout.PlaceFingerBadge(470f, 500f, CanvasTop, CanvasBottom, Radius, 12f, false);

        Assert.False(badge.IsOutsideBlock);
        Assert.Null(badge.NoteTextTop);
    }

    [Theory]
    [InlineData(20f, 40f, false)]
    [InlineData(20f, 90f, false)]
    [InlineData(820f, 900f, false)]
    [InlineData(90f, 110f, true)]
    public void Hides_the_badge_of_a_block_not_on_the_canvas_yet(float top, float bottom, bool expected)
    {
        var badge = PlaybackNoteLayout.PlaceFingerBadge(top, bottom, CanvasTop, CanvasBottom, Radius, 0f, false);

        Assert.Equal(expected, badge.IsVisible);
    }

    [Theory]
    [InlineData(false, 1f, 36f, 11f)]
    [InlineData(true, 1f, 18f, 8f)]
    [InlineData(false, 2f, 72f, 22f)]
    public void Is_22_px_on_white_keys_and_16_px_on_black_keys(bool isBlackKey, float scale, float blockWidth, float expected)
    {
        Assert.Equal(expected, PlaybackNoteLayout.FingerBadgeRadius(isBlackKey, scale, blockWidth));
    }

    [Fact]
    public void Overflows_a_narrow_block_by_two_pixels_at_most()
    {
        Assert.Equal(8f, PlaybackNoteLayout.FingerBadgeRadius(true, 1f, 14f));
        Assert.Equal(5f + 2f, PlaybackNoteLayout.FingerBadgeRadius(true, 1f, 10f));
    }
}

public class NoteTextTests
{
    [Theory]
    [InlineData(60, "C")]
    [InlineData(61, "C#")]
    [InlineData(66, "F#")]
    [InlineData(71, "B")]
    public void Names_the_note_without_an_octave(int noteNumber, string expected)
    {
        Assert.Equal(expected, PlayScreenText.NoteText(TextTypes.NoteName, noteNumber, 80));
    }

    [Fact]
    public void Shows_velocity_and_octave_only_when_asked()
    {
        Assert.Equal("80", PlayScreenText.NoteText(TextTypes.Velocity, 60, 80));
        Assert.Equal("4", PlayScreenText.NoteText(TextTypes.Octave, 60, 80));
    }

    [Fact]
    public void Defaults_to_note_names()
    {
        Assert.Equal(TextTypes.NoteName, ScreenCanvasControls.TextType);
    }

    [Theory]
    [InlineData(62, "D4")]
    [InlineData(66, "F#4")]
    [InlineData(48, "C3")]
    public void Names_a_key_with_its_octave(int noteNumber, string expected)
    {
        Assert.Equal(expected, PlayScreenText.KeyName(noteNumber));
    }

    [Fact]
    public void Says_which_keys_the_piece_waits_for()
    {
        Assert.Equal("", PlayScreenText.WaitingFor(Array.Empty<int>()));
        Assert.Equal("Waiting for D4", PlayScreenText.WaitingFor(new[] { 62 }));
        Assert.Equal("Waiting for C4 + E4", PlayScreenText.WaitingFor(new[] { 64, 60 }));
    }
}

public class PlayModeTextTests
{
    [Theory]
    [InlineData(false, false, false, PlayMode.Listen)]
    [InlineData(true, false, false, PlayMode.Practice)]
    [InlineData(true, false, true, PlayMode.Drill)]
    [InlineData(false, true, false, PlayMode.Arrange)]
    public void Names_the_mode(bool isLearning, bool isEdit, bool isDrill, PlayMode expected)
    {
        Assert.Equal(expected, PlayScreenText.ModeOf(isLearning, isEdit, isDrill));
    }

    [Fact]
    public void Labels_the_mode_chip()
    {
        Assert.Equal("LISTEN", PlayScreenText.ModeChip(PlayMode.Listen, null));
        Assert.Equal("PRACTICE", PlayScreenText.ModeChip(PlayMode.Practice, null));
        Assert.Equal("ARRANGE", PlayScreenText.ModeChip(PlayMode.Arrange, null));
        Assert.Equal("DRILL · BARS 17-20 · 1 OF 4", PlayScreenText.ModeChip(PlayMode.Drill, (17, 20, 0, 4)));
    }

    [Theory]
    [InlineData(PlayMode.Listen, false)]
    [InlineData(PlayMode.Arrange, false)]
    [InlineData(PlayMode.Practice, true)]
    [InlineData(PlayMode.Drill, true)]
    public void Shows_run_stats_only_where_a_score_is_kept(PlayMode mode, bool expected)
    {
        Assert.Equal(expected, PlayScreenText.ShowsRunStats(mode));
    }
}

public class PanelTextTests
{
    [Theory]
    [InlineData(1.0, "1.00×")]
    [InlineData(0.75, "0.75×")]
    [InlineData(2.5, "2.50×")]
    public void Writes_tempo_one_way_with_a_dot(double speed, string expected)
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("pl-PL");
        try
        {
            Assert.Equal(expected, PlayScreenText.Tempo(speed));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Writes_accuracy_with_its_unit_and_total()
    {
        Assert.Equal("-", PlayScreenText.Accuracy(0, 0));
        Assert.Equal("40% · 3 wrong of 5", PlayScreenText.Accuracy(2, 3));
        Assert.Equal("0% · 337 wrong of 337", PlayScreenText.Accuracy(0, 337));
    }

    [Fact]
    public void Writes_the_hold_value_as_a_share_of_the_note()
    {
        Assert.Equal("50% of note", PlayScreenText.HoldValue(50));
    }

    [Fact]
    public void Names_the_tracks_that_play()
    {
        Assert.Equal("Piano", PlayScreenText.Tracks(new[] { ("Piano", true) }));
        Assert.Equal("All tracks (2)", PlayScreenText.Tracks(new[] { ("Piano", true), ("Strings", true) }));
        Assert.Equal("Piano only (1 of 2)", PlayScreenText.Tracks(new[] { ("Piano", true), ("Strings", false) }));
        Assert.Equal("2 of 3 tracks", PlayScreenText.Tracks(new[] { ("Piano", true), ("Strings", true), ("Drums", false) }));
        Assert.Equal("All muted (0 of 2)", PlayScreenText.Tracks(new[] { ("Piano", false), ("Strings", false) }));
    }

    [Fact]
    public void Counts_fingers_the_user_set()
    {
        Assert.Equal("", PlayScreenText.EditedFingers(0));
        Assert.Equal("1 finger edited", PlayScreenText.EditedFingers(1));
        Assert.Equal("3 fingers edited", PlayScreenText.EditedFingers(3));
    }

    [Fact]
    public void Splits_shortcut_hints_into_keys_and_actions()
    {
        var hints = PlayScreenText.ShortcutHints;

        Assert.Contains(("Space", "play"), hints);
        Assert.Contains(("Esc", "back"), hints);
        Assert.All(hints, hint => Assert.DoesNotContain(" ", hint.Keys));
        Assert.All(hints, hint => Assert.True(hint.Keys.All(c => c < 256), $"{hint.Keys} needs a glyph the font lacks"));
    }

    [Fact]
    public void Keeps_the_practice_panel_closed_until_asked_for()
    {
        Assert.False(ScreenCanvas.IsPracticePanelOpen);
    }
}

public class RowLayoutTests
{
    [Fact]
    public void Lays_a_row_out_from_the_right_edge_without_overlap()
    {
        var xs = PlaybackNoteLayout.RightAlignedRow(1000f, 8f, 180f, 50f);

        Assert.Equal(new[] { 1000f - 50f - 8f - 180f, 1000f - 50f }, xs);
    }
}

public class PracticeChromeColourTests
{
    [Fact]
    public void Colours_the_rough_legend_like_the_ribbon()
    {
        var rough = PracticeChrome.LegendEntries(0, 2, 0)[1];

        Assert.Equal("ROUGH 2", rough.Text);
        Assert.Equal(Openthesia.Ui.Helpers.Cards.GradeColor(0.5f), rough.Color);
    }

    [Fact]
    public void Keeps_crimson_for_the_left_hand_only()
    {
        Assert.Equal(Openthesia.Ui.Helpers.Palette.Warning, PracticeChrome.StreakColor(5));
        Assert.Equal(Openthesia.Ui.Helpers.Palette.Warning, PracticeChrome.ModeChipAccent(PlayMode.Drill));
        Assert.NotEqual(Openthesia.Ui.Helpers.Palette.Rough, PracticeChrome.ModeChipAccent(PlayMode.Practice));
    }
}
