using System.Numerics;
using Openthesia.Core;
using Openthesia.Enums;
using Openthesia.Settings;
using Openthesia.Ui.Windows;
using Xunit;

namespace Openthesia.Tests;

public class SettingsWindowTests
{
    [Fact]
    public void Blurbs_promise_only_what_the_page_holds()
    {
        Assert.Equal("The folders Openthesia scans for pieces.", SettingsWindow.Blurb(1));
        Assert.Equal("What Openthesia plays sound through.", SettingsWindow.Blurb(2));
        Assert.DoesNotContain("run", SettingsWindow.Blurb(1));
        Assert.DoesNotContain("behind the keys", SettingsWindow.Blurb(2));
    }

    [Fact]
    public void Silence_notice_shows_when_no_engine_and_no_keyboard_output()
    {
        string? notice = SettingsWindow.SilenceNotice(SoundEngine.None, soundFontCount: 0, hasOutputDevice: false);

        Assert.NotNull(notice);
        Assert.Contains("no sound", notice);
        Assert.Contains("Devices", notice);
    }

    [Theory]
    [InlineData(SoundEngine.None, 0)]
    [InlineData(SoundEngine.SoundFonts, 0)]
    public void Silence_notice_uses_only_glyphs_the_app_font_has(SoundEngine engine, int fonts)
    {
        string notice = SettingsWindow.SilenceNotice(engine, fonts, hasOutputDevice: false)!;

        Assert.All(notice, character => Assert.True(character < 128, $"'{character}' renders as '?'"));
    }

    [Fact]
    public void Silence_notice_without_engine_or_fonts_asks_for_a_folder_with_an_sf2_file()
    {
        string? notice = SettingsWindow.SilenceNotice(SoundEngine.None, soundFontCount: 0, hasOutputDevice: false);

        Assert.Contains("Choose SoundFonts above and add a folder with an .sf2 file", notice);
    }

    [Fact]
    public void Silence_notice_without_engine_but_with_fonts_only_asks_for_the_engine()
    {
        string? notice = SettingsWindow.SilenceNotice(SoundEngine.None, soundFontCount: 2, hasOutputDevice: false);

        Assert.Contains("Choose SoundFonts above", notice);
        Assert.DoesNotContain(".sf2", notice);
    }

    [Fact]
    public void Silence_notice_shows_when_sound_fonts_engine_has_no_fonts()
    {
        string? notice = SettingsWindow.SilenceNotice(SoundEngine.SoundFonts, soundFontCount: 0, hasOutputDevice: false);

        Assert.NotNull(notice);
        Assert.Contains(".sf2", notice);
    }

    [Theory]
    [InlineData(SoundEngine.SoundFonts, 2, false)]
    [InlineData(SoundEngine.None, 0, true)]
    [InlineData(SoundEngine.SoundFonts, 0, true)]
    public void Silence_notice_hides_when_something_plays(SoundEngine engine, int fonts, bool hasOutput)
    {
        Assert.Null(SettingsWindow.SilenceNotice(engine, fonts, hasOutput));
    }

    [Theory]
    [InlineData(0, "No MIDI files")]
    [InlineData(1, "1 piece")]
    [InlineData(12, "12 pieces")]
    public void Piece_count_reads_as_words(int count, string expected)
    {
        Assert.Equal(expected, SettingsWindow.PieceCountText(count));
    }

    [Theory]
    [InlineData(0, "No .sf2 files")]
    [InlineData(1, "1 sound font")]
    [InlineData(3, "3 sound fonts")]
    public void Sound_font_count_reads_as_words(int count, string expected)
    {
        Assert.Equal(expected, SettingsWindow.SoundFontCountText(count));
    }

    [Theory]
    [InlineData("/Users/me/Music/Pieces", "/Users/me", "Pieces", "~/Music/Pieces")]
    [InlineData("/Users/me/Music/Pieces/", "/Users/me", "Pieces", "~/Music/Pieces")]
    [InlineData("/Users/me/Downloads", "/Users/me", "Downloads", "~/Downloads")]
    [InlineData("/Volumes/Disk/midi", "/Users/me", "midi", "/Volumes/Disk/midi")]
    public void Folder_shows_name_first_and_full_path_second(string path, string home, string name, string location)
    {
        var lines = SettingsWindow.FolderLines(path, home);

        Assert.Equal(name, lines.Name);
        Assert.Equal(location, lines.Location);
    }

    [Fact]
    public void Middle_ellipsis_keeps_both_ends()
    {
        string fitted = SettingsWindow.MiddleEllipsis("/private/tmp/very/long/path/to/midi", 16, text => text.Length);

        Assert.True(fitted.Length <= 16);
        Assert.StartsWith("/pri", fitted);
        Assert.EndsWith("midi", fitted);
        Assert.Contains("...", fitted);
    }

    [Fact]
    public void Middle_ellipsis_leaves_short_text_alone()
    {
        Assert.Equal("~/Music", SettingsWindow.MiddleEllipsis("~/Music", 16, text => text.Length));
    }

    [Theory]
    [InlineData(null, "Press any key to test")]
    [InlineData(60, "Hearing you: C4")]
    [InlineData(61, "Hearing you: C#4")]
    [InlineData(21, "Hearing you: A0")]
    public void Input_check_names_the_last_key(int? note, string expected)
    {
        Assert.Equal(expected, SettingsWindow.InputCheckText(note));
    }

    [Fact]
    public void Output_none_says_the_app_plays_itself()
    {
        Assert.Equal("None (the app's own sound)", SettingsWindow.OutputDeviceLabel(null, isAppSounding: true));
        Assert.Equal("CASIO USB-MIDI", SettingsWindow.OutputDeviceLabel("CASIO USB-MIDI", isAppSounding: false));
    }

    [Fact]
    public void Hand_colour_combo_names_the_active_pair()
    {
        var classic = ThemeManager.HandColorPresets[0];

        Assert.Equal(classic.Name, SettingsWindow.CurrentHandPresetName(
            ImGuiTheme.HtmlToVec4(classic.Left), ImGuiTheme.HtmlToVec4(classic.Right)));
        Assert.Equal("Custom", SettingsWindow.CurrentHandPresetName(new Vector4(0.1f, 0.2f, 0.3f, 1), Vector4.One));
    }

    [Theory]
    [InlineData(1200f, 1f, 360f)]
    [InlineData(1200f, 2f, 720f)]
    [InlineData(200f, 1f, 200f)]
    public void Slider_track_stops_at_360_points(float available, float scale, float expected)
    {
        Assert.Equal(expected, SettingsWindow.SliderTrackWidth(available, scale));
    }

    [Theory]
    [InlineData(1200f, 1f, 480f)]
    [InlineData(300f, 1f, 300f)]
    public void Control_stops_at_480_points(float available, float scale, float expected)
    {
        Assert.Equal(expected, SettingsWindow.ControlWidth(available, scale));
    }

    [Fact]
    public void Preview_shows_every_finger_of_both_hands()
    {
        var notes = SettingsWindow.PreviewNotes;

        foreach (bool isLeft in new[] { true, false })
        {
            var fingers = notes.Where(note => note.IsLeft == isLeft).Select(note => note.Finger).OrderBy(f => f);
            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, fingers);
        }
    }

    [Fact]
    public void Finger_badge_sits_four_points_above_the_block_bottom()
    {
        float center = SettingsWindow.FingerBadgeCenterY(top: 0, bottom: 100, badge: 22, scale: 1);

        Assert.Equal(100 - 4 - 11, center);
    }

    [Fact]
    public void Finger_badge_on_a_short_block_sits_above_it()
    {
        float center = SettingsWindow.FingerBadgeCenterY(top: 80, bottom: 100, badge: 22, scale: 1);

        Assert.Equal(80 - 4 - 11, center);
    }

    [Fact]
    public void Labels_use_plain_sentence_case_words()
    {
        Assert.Equal("Treat velocity 0 as key release", SettingsWindow.VelocityZeroLabel);
        Assert.Equal("Play with computer keyboard", SettingsWindow.KeyboardInputLabel);
        Assert.Equal("Hold long notes", SettingsWindow.HoldNotesLabel);
        Assert.Equal(
            new[] { "Background colour", "Right hand colour", "Left hand colour" },
            SettingsWindow.ColourLabels);
        Assert.Equal(
            new[] { "Note glow", "Coloured key presses", "Velocity as note opacity", "Animated background", "FPS counter" },
            SettingsWindow.EffectLabels);
    }

    [Theory]
    [InlineData(1460f, 1f, true)]
    [InlineData(1008f, 1f, true)]
    [InlineData(976f, 1f, false)]
    [InlineData(1460f, 2f, false)]
    public void Look_puts_groups_side_by_side_only_when_two_480_columns_fit(float available, float scale, bool expected)
    {
        Assert.Equal(expected, SettingsWindow.IsTwoColumn(available, scale));
    }

    [Fact]
    public void Preview_notes_never_cover_each_other()
    {
        static (float Left, float Right) Span(SettingsWindow.PreviewNote note) =>
            note.IsBlack ? (note.WhiteKey + 0.75f, note.WhiteKey + 1.25f) : (note.WhiteKey, note.WhiteKey + 1f);

        var notes = SettingsWindow.PreviewNotes;
        for (int a = 0; a < notes.Length; a++)
        {
            for (int b = a + 1; b < notes.Length; b++)
            {
                var (aLeft, aRight) = Span(notes[a]);
                var (bLeft, bRight) = Span(notes[b]);
                bool sideBySide = aRight <= bLeft || bRight <= aLeft;
                bool oneAfterOther = notes[a].Start + notes[a].Length <= notes[b].Start
                    || notes[b].Start + notes[b].Length <= notes[a].Start;

                Assert.True(sideBySide || oneAfterOther, $"{notes[a].Name}{notes[a].Octave} covers {notes[b].Name}{notes[b].Octave}");
            }
        }
    }

    [Fact]
    public void Preview_notes_are_tall_enough_to_hold_their_badge()
    {
        Assert.All(SettingsWindow.PreviewNotes,
            note => Assert.True(note.Length * SettingsWindow.PreviewFallHeight >= 26, $"{note.Name}{note.Octave} is too short"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Finger_badge_is_at_least_16_points(bool isBlack)
    {
        Assert.True(SettingsWindow.FingerBadgeDiameter(isBlack, scale: 1) >= 16);
    }

    [Theory]
    [InlineData(0f, 100f, true)]
    [InlineData(99.5f, 100f, false)]
    [InlineData(0f, 0f, false)]
    public void Scroll_fade_shows_only_while_more_lies_below(float scrollY, float scrollMaxY, bool expected)
    {
        Assert.Equal(expected, SettingsWindow.ShouldShowScrollFade(scrollY, scrollMaxY));
    }

    [Fact]
    public void Interface_scale_reads_with_a_point_in_every_locale()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("pl-PL");
        try
        {
            Assert.Equal("1.25x", SettingsWindow.ScaleText(1.25f));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Output_none_says_silent_when_the_app_has_no_sound()
    {
        Assert.Equal("None (silent: no sound engine)", SettingsWindow.OutputDeviceLabel(null, isAppSounding: false));
    }

    [Fact]
    public void Output_helper_asks_for_a_keyboard_when_none_is_plugged_in()
    {
        Assert.Equal("No MIDI output found. Plug in your keyboard to send it the piece.",
            SettingsWindow.OutputHelper(hasOutputs: false, isAppSounding: true));
    }

    [Fact]
    public void Output_helper_points_to_sound_when_the_app_is_silent()
    {
        Assert.Equal("Set a sound engine in Sound to hear the piece without a keyboard.",
            SettingsWindow.OutputHelper(hasOutputs: true, isAppSounding: false));
        Assert.Contains("Set a sound engine in Sound",
            SettingsWindow.OutputHelper(hasOutputs: false, isAppSounding: false));
    }

    [Fact]
    public void Output_helper_offers_the_keyboard_when_both_work()
    {
        Assert.Equal("Pick your keyboard to hear the piece through its speakers.",
            SettingsWindow.OutputHelper(hasOutputs: true, isAppSounding: true));
    }

    [Theory]
    [InlineData(true, "Turn on if notes stay lit after you let go.")]
    [InlineData(false, "Turn on if notes stay lit after you let go. (needs a MIDI keyboard)")]
    public void Velocity_helper_says_why_it_is_off_without_a_keyboard(bool hasInputs, string expected)
    {
        Assert.Equal(expected, SettingsWindow.VelocityZeroHelper(hasInputs));
    }
}
