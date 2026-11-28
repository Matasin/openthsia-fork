using Openthesia.Core.Midi;
using Openthesia.Ui.Helpers;
using System.Globalization;
using Xunit;

namespace Openthesia.Tests;

/// <summary>The readable rules behind Home, Library, Piece setup and the session summary.</summary>
public class BrowseScreensTests
{
    [Fact]
    public void Micro_labels_are_at_least_twelve_pixels_with_tight_tracking()
    {
        // ImGui bakes ascent+descent at the asked size; the em is what reads as "12px".
        Assert.True(LabelStyle.EmPixels(LabelStyle.Size) >= 12f);
        Assert.True(LabelStyle.EmPixels(LabelStyle.SmallSize) >= 11f);
        Assert.True(LabelStyle.TrackingEm <= 0.09f, "about 1px at 12px, not the old 0.16em");
    }

    [Fact]
    public void A_twelve_pixel_imgui_mono_font_has_a_nine_pixel_em()
    {
        Assert.Equal(9.09f, LabelStyle.EmPixels(12), precision: 2);
    }

    [Theory]
    [InlineData("Canvas")]
    [InlineData("Rail")]
    [InlineData("Panel")]
    [InlineData("Inset")]
    public void Label_colour_reads_at_four_and_a_half_to_one_on_every_surface(string surface)
    {
        var background = surface switch
        {
            "Canvas" => Palette.Canvas,
            "Rail" => Palette.Rail,
            "Panel" => Palette.Panel,
            _ => Palette.Inset,
        };

        Assert.True(Palette.Contrast(Palette.Label, background) >= 4.5f);
        Assert.True(Palette.Contrast(Palette.Warning, background) >= 4.5f);
    }

    [Fact]
    public void Contrast_of_white_on_black_is_twenty_one()
    {
        Assert.Equal(21f, Palette.Contrast(new(1, 1, 1, 1), new(0, 0, 0, 1)), precision: 2);
    }

    [Fact]
    public void A_rough_section_is_a_warning_not_the_left_hand_colour()
    {
        Assert.Equal(Palette.Warning, Cards.GradeColor(0.5f));
        Assert.NotEqual(Palette.Rough, Cards.GradeColor(0.5f));
        Assert.Equal(Palette.Clean, Cards.GradeColor(1f));
    }

    [Fact]
    public void Library_states_keep_crimson_for_the_left_hand()
    {
        Assert.Equal(("Not started", Palette.Tertiary), PieceState.Of(null));
        Assert.Equal(("In progress", Palette.Warning), PieceState.Of(0.6f));
        Assert.Equal(("Nearly there", Palette.Clean), PieceState.Of(0.97f));
    }

    [Theory]
    [InlineData(1f, "100%")]
    [InlineData(0.5f, "50%")]
    [InlineData(0.75f, "75%")]
    public void Tempo_reads_as_a_percentage_in_any_culture(float speed, string expected)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pl-PL");
        try
        {
            Assert.Equal(expected, ScreenText.Tempo(speed));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData(1f, 0.05f, 1f)]
    [InlineData(0.52f, -0.05f, 0.5f)]
    [InlineData(0.8f, 0.05f, 0.85f)]
    public void Tempo_steps_by_five_percent_inside_the_range(float speed, float step, float expected)
    {
        Assert.Equal(expected, ScreenText.StepTempo(speed, step, 0.5f, 1f), precision: 3);
    }

    [Fact]
    public void Week_days_use_two_letters_so_the_two_s_and_t_differ()
    {
        var sunday = new DateTime(2026, 11, 29);
        var days = Enumerable.Range(0, 7).Select(day => ScreenText.DayShort(sunday.AddDays(day)));

        Assert.Equal(["Su", "Mo", "Tu", "We", "Th", "Fr", "Sa"], days);
    }

    [Theory]
    [InlineData(11, 20, "9 min to go")]
    [InlineData(19.2, 20, "1 min to go")]
    [InlineData(10.5, 20, "10 min to go")]
    [InlineData(10.7, 20, "10 min to go")]
    [InlineData(20, 20, "Goal met.")]
    public void The_goal_line_gives_a_number_to_act_on(double minutes, int goal, string expected)
    {
        Assert.Equal(expected, ScreenText.GoalLine(minutes, goal));
    }

    [Theory]
    [InlineData(0, 20, "Starts at 20 min")]
    [InlineData(1, 20, "1 day")]
    [InlineData(5, 20, "5 days")]
    public void A_zero_streak_says_how_it_starts(int streak, int goal, string expected)
    {
        Assert.Equal(expected, ScreenText.StreakLine(streak, goal));
    }

    [Theory]
    [InlineData(0, "Nothing went into the weak-spot queue.")]
    [InlineData(1, "1 stretch queued for drilling.")]
    [InlineData(4, "4 stretches queued for drilling.")]
    public void The_queue_line_counts_what_the_list_shows(int count, string expected)
    {
        Assert.Equal(expected, ScreenText.QueueLine(count));
    }

    [Theory]
    [InlineData(true, true, HandChoice.Both)]
    [InlineData(true, false, HandChoice.Left)]
    [InlineData(false, true, HandChoice.Right)]
    [InlineData(false, false, HandChoice.None)]
    public void Hands_read_as_one_choice(bool left, bool right, HandChoice expected)
    {
        Assert.Equal(expected, HandChoices.From(left, right));
    }

    [Theory]
    [InlineData(HandChoice.Both, true, true)]
    [InlineData(HandChoice.Left, true, false)]
    [InlineData(HandChoice.Right, false, true)]
    public void A_hand_choice_sets_both_toggles(HandChoice choice, bool left, bool right)
    {
        Assert.Equal((left, right), HandChoices.Apply(choice));
    }

    [Fact]
    public void The_start_summary_says_where_how_fast_and_which_hands()
    {
        Assert.Equal("From bar 1 · 100% · both hands", ScreenText.StartSummary(1, 1f, HandChoice.Both));
        Assert.Equal("From bar 17 · 60% · left hand", ScreenText.StartSummary(17, 0.6f, HandChoice.Left));
        Assert.Equal("From bar 3 · 75% · no hands", ScreenText.StartSummary(3, 0.75f, HandChoice.None));
    }

    [Fact]
    public void A_bar_number_comes_from_the_beat_grid()
    {
        double[] beats = Enumerable.Range(0, 64).Select(beat => beat * 0.5).ToArray();

        Assert.Equal(1, ScreenText.BarAt(0, beats));
        Assert.Equal(2, ScreenText.BarAt(2.0, beats));
        Assert.Equal(5, ScreenText.BarAt(8.4, beats));
        Assert.Equal(1, ScreenText.BarAt(3, []));
    }

    [Theory]
    [InlineData("/Users/me/Music/midi", "midi")]
    [InlineData("/Users/me/Music/midi/", "midi")]
    [InlineData("/", "/")]
    public void A_folder_shows_its_own_name(string path, string expected)
    {
        Assert.Equal(expected, ScreenText.FolderName(path));
    }

    [Fact]
    public void Words_wrap_at_the_width_and_never_lose_a_word()
    {
        static float Measure(string text) => text.Length;

        var lines = TextWrap.Lines("one two three four five", 9, Measure);

        Assert.Equal(["one two", "three", "four five"], lines);
    }

    [Fact]
    public void A_word_longer_than_the_line_still_gets_its_own_line()
    {
        var lines = TextWrap.Lines("a extraordinarily b", 5, text => text.Length);

        Assert.Equal(["a", "extraordinarily", "b"], lines);
    }

    [Theory]
    [InlineData(390, 300, 280, 868, true)]
    [InlineData(390, 300, 280, 1328, false)]
    public void Tempo_and_hands_drop_to_a_second_row_when_the_chips_would_touch_them(
        float chips, float tempo, float hands, float available, bool expected)
    {
        Assert.Equal(expected, RowLayout.ShouldStack(available, 24, chips, tempo, hands));
    }

    [Fact]
    public void Every_rail_destination_has_a_visible_name()
    {
        Assert.Equal(["Home", "Library", "Free play", "Last session", "Settings"], AppRail.Labels);
    }

    [Fact]
    public void The_rail_is_wide_enough_for_its_longest_name_at_thirteen_pixels()
    {
        Assert.True(AppRail.Width >= 88);
    }

    [Theory]
    [InlineData("CASIO USB-MIDI", null, "CASIO USB-MIDI", "no sound out")]
    [InlineData(null, "IAC Bus", "no keyboard", "IAC Bus")]
    public void The_device_pill_says_what_is_missing_in_plain_words(
        string? input, string? output, string expectedIn, string expectedOut)
    {
        Assert.Equal((expectedIn, expectedOut), ScreenText.Devices(input, output));
    }

    [Theory]
    [InlineData(true, "pick up where you left off")]
    [InlineData(false, "start here")]
    public void First_launch_titles_the_resume_card_as_a_start(bool hasHistory, string expected)
    {
        Assert.Equal(expected, ScreenText.ResumeTitle(hasHistory));
    }

    [Theory]
    [InlineData(0.94f, 0, "Best 94% · today")]
    [InlineData(0.84f, 1, "Best 84% · yesterday")]
    [InlineData(0.5f, 3, "Best 50% · 3 days ago")]
    public void A_recent_card_puts_best_and_when_on_one_line(float best, int daysAgo, string expected)
    {
        var now = new DateTime(2026, 11, 28, 15, 0, 0);
        Assert.Equal(expected, ScreenText.RecentLine(best, now.AddDays(-daysAgo), now));
    }

    [Fact]
    public void An_unplayed_piece_says_so_once_with_its_length()
    {
        Assert.Equal("Not played yet · 4:03", ScreenText.UnplayedLine(TimeSpan.FromSeconds(243)));
        Assert.Equal("Not played yet", ScreenText.UnplayedLine(null));
    }

    [Fact]
    public void The_library_keeps_a_selection_that_is_still_listed()
    {
        string[] files = ["/a.mid", "/b.mid"];

        Assert.Equal("/b.mid", LibraryPick.Default("/b.mid", files, _ => null));
    }

    [Fact]
    public void The_library_preselects_the_last_played_piece_then_the_first_row()
    {
        string[] files = ["/a.mid", "/b.mid", "/c.mid"];
        var played = new Dictionary<string, DateTime>
        {
            ["/a.mid"] = new(2026, 11, 1),
            ["/c.mid"] = new(2026, 11, 20),
        };

        Assert.Equal("/c.mid", LibraryPick.Default("", files, path => played.TryGetValue(path, out var when) ? when : null));
        Assert.Equal("/a.mid", LibraryPick.Default("/gone.mid", files, _ => null));
        Assert.Equal("", LibraryPick.Default("", [], _ => null));
    }

    [Theory]
    [InlineData(10.5, 20)]
    [InlineData(10.7, 20)]
    [InlineData(0.4, 20)]
    [InlineData(19.9, 20)]
    public void The_shown_minutes_and_the_minutes_to_go_add_up_to_the_goal(double minutes, int goal)
    {
        int shown = ScreenText.MinutesShown(minutes);
        string line = ScreenText.GoalLine(minutes, goal);

        Assert.Equal($"{goal - shown} min to go", line);
    }

    [Theory]
    [InlineData(1920, 1100, 56, 410)]
    [InlineData(1100, 1100, 56, 56)]
    [InlineData(800, 1100, 56, 56)]
    public void A_narrow_column_is_centred_in_the_window(float window, float column, float margin, float expected)
    {
        Assert.Equal(expected, RowLayout.CentredLeft(window, column, margin));
    }

    [Theory]
    [InlineData("Sadness and Sorrow (Easy)", "Bars you keep losing in Sadness and Sorrow (Easy). Drilling loops them with a count-in.")]
    public void The_weak_spots_header_explains_itself_in_one_sentence(string piece, string expected)
    {
        Assert.Equal(expected, ScreenText.WeakSpotsIntro(piece));
    }

    [Theory]
    [InlineData("/Users/me/Music/midi", "/Users/me", "~/Music")]
    [InlineData("/Volumes/usb/midi", "/Users/me", "/Volumes/usb")]
    [InlineData("/Users/me/Downloads", "/Users/me", "Home folder")]
    public void A_folder_shows_where_it_lives_under_its_name(string path, string home, string expected)
    {
        Assert.Equal(expected, ScreenText.FolderParent(path, home));
    }

    [Theory]
    [InlineData(0.5f, "50% right")]
    [InlineData(0.8f, "80% right")]
    public void A_weak_spot_figure_says_it_is_accuracy(float accuracy, string expected)
    {
        Assert.Equal(expected, ScreenText.AccuracyRight(accuracy));
    }
}
