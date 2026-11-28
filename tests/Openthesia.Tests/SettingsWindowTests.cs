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
    [InlineData("/Users/me/Music/Pieces", "/Users/me", "Pieces", "~/Music")]
    [InlineData("/Users/me/Music/Pieces/", "/Users/me", "Pieces", "~/Music")]
    [InlineData("/Volumes/Disk/midi", "/Users/me", "midi", "/Volumes/Disk")]
    public void Folder_shows_name_first_and_parent_second(string path, string home, string name, string parent)
    {
        var parts = SettingsWindow.FolderParts(path, home);

        Assert.Equal(name, parts.Name);
        Assert.Equal(parent, parts.Parent);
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
        Assert.Equal("None (the app's own sound)", SettingsWindow.OutputDeviceLabel(null));
        Assert.Equal("CASIO USB-MIDI", SettingsWindow.OutputDeviceLabel("CASIO USB-MIDI"));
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
}
