using Passenger.Win32;
using SkiaSharp;

namespace Passenger.UnitTests.Forms;

/// <summary>Letters a Windows Forms program's font hasn't got, as Chinese and Japanese ones in Windows' own: another font draws them, and
/// they stand beside each other as any do.</summary>
public sealed class LentLettersTests
{
    private const int Wide = 400, High = 60, Left = 4, Base = 45;

    [Theory]
    [InlineData("日本語")]
    [InlineData("中文字")]
    [InlineData("한국어")]
    [InlineData("Ab日本cd語")]
    public void Letters_another_font_draws_stand_beside_each_other(string text)
    {
        string[] lenders = [.. text.Where(letter => letter > 'z').Select(letter => Shaped.Lender(letter, bold: false, Shaped.LanguageOf(text))?.FamilyName ?? string.Empty).Distinct()];
        Assert.SkipWhen(lenders.Contains(string.Empty), $"No font here has all of {text}");
        TestContext.Current.TestOutputHelper?.WriteLine($"{text} is drawn by {string.Join(", ", lenders)}");
        foreach (int pixels in new[] { 12, 15, 32 })
        {
            Face face = Face.Of("Segoe UI", -pixels, 400, italic: false);
            Assert.True(face.Lacks(text), "the font has these letters itself, so nothing is lent");
            Assert.Equal(text.Sum(letter => face.Advance(letter)), face.Width(text, kerned: false));
            Apart("GDI", text, drawn => InkOf((surface, paint) => face.Draw(surface.Canvas, drawn, Left, Base, paint, kerned: false, SKFontEdging.Antialias)));
            GpFont font = new(new GpFamily("Segoe UI"), pixels, 0, Unit: 2);
            Apart("GDI+", text, drawn => InkOf((surface, paint) => new Words(font, drawn, new RectF(Left, 0, 0, 0), new GpFormat(), pixels).Draw(new GpGraphics(surface, 0, 0, null), paint)));
        }
    }

    /// <summary>A letter no font of this machine has, as on a Linux with few, is the face's own empty box: measuring one ended the program.</summary>
    [Fact]
    public void A_letter_no_font_has_takes_room_and_is_drawn_as_a_box()
    {
        Face face = Face.Of("Segoe UI", -15, 400, italic: false);
        char[] rare = [.. "\u0378\u0530\u2FE0\uE123\uF8D0\uFFFE日ก✓☃".Where(letter => face.Lacks([letter]) && Shaped.Lender(letter, bold: false, Shaped.LanguageOf([letter])) is null)];
        Assert.SkipWhen(rare.Length == 0, "The system names a font for each of these");
        foreach (char letter in rare)
        {
            string text = $"a{letter}b";
            Assert.True(face.Advance(letter) > 0, $"U+{(int)letter:X4} takes no room");
            Assert.True(Shaped.Of(text, face).Width > Shaped.Of("ab", face).Width, $"U+{(int)letter:X4} takes no room in a text");
            Assert.Contains(true, InkOf((surface, paint) => face.Draw(surface.Canvas, text, Left, Base, paint, kerned: false, SKFontEdging.Antialias)));
        }
    }

    /// <summary>A sign Windows draws as one takes one room, however many characters it is written with and whether a font of this machine joins them or none has any.</summary>
    [Theory]
    [InlineData("👍🏽", 1)]
    [InlineData("👨‍👩‍👧", 1)]
    [InlineData("👨🏽‍💻", 1)]
    [InlineData("❤️‍🔥", 1)]
    [InlineData("🏴\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F", 1)]
    [InlineData("⚙️", 1)]
    [InlineData("🏽", 1)]
    [InlineData("💾🏽", 2)]
    [InlineData("👍🏽🏽", 2)]
    [InlineData("💾‍🔍", 2)]
    [InlineData("👨‍🔍", 2)]
    [InlineData("👍👍", 2)]
    public void A_sign_of_several_characters_takes_one_room(string sign, int rooms)
    {
        const string Nowhere = "x-nowhere";
        Face face = Face.Of("Segoe UI", -16, 400, italic: false);
        foreach (int point in sign.EnumerateRunes().Select(rune => rune.Value))
        {
            Shaped.Lent[(point, false, Nowhere)] = null;
        }
        int wide = rooms * Pictures.WidthAt(face.Pixels, isBold: false);
        Assert.Equal(wide, Shaped.Of(sign, face).Width);
        Assert.Equal(wide, Shaped.Of(sign, face, hinted: true, Nowhere).Width);
        Assert.Equal(Shaped.Of("a", face).Width + wide + Shaped.Of("b", face).Width, Shaped.Of($"a{sign}b", face, hinted: true, Nowhere).Width, 1.0f);
    }

    /// <summary>Signs between words read from the right are read from the right too, each in a room of its own, where the first had no glyph and the last had all: by this
    /// machine's fonts and by none. Asked of places, as a font of colored pictures alone has no outline to draw.</summary>
    [Theory]
    [InlineData("😀😀", 2)]
    [InlineData("👍🏽💾", 2)]
    [InlineData("💾👍🏽😀", 3)]
    public void Each_sign_among_right_to_left_words_stands_in_its_room(string signs, int count)
    {
        const string Word = "\u05D0", Nowhere = "x-nowhere";
        Face face = Face.Of("Segoe UI", -16, 400, italic: false);
        foreach (int point in signs.EnumerateRunes().Select(rune => rune.Value))
        {
            Shaped.Lent[(point, false, Nowhere)] = null;
        }
        int room = Pictures.WidthAt(face.Pixels, isBold: false);
        foreach (string? language in new[] { null, Nowhere })
        {
            Shaped shaped = Shaped.Of(Word + signs + Word, face, hinted: true, language);
            float word = Shaped.Of(Word, face, hinted: true, language).Width;
            Assert.Equal((2 * word) + (count * room), shaped.Width, 1.0f);
            int[] each = [.. Enumerable.Range(0, count).Select(i => shaped.Places.Count(at => at >= word + (i * room) - 1 && at < word + ((i + 1) * room) - 1))];
            Assert.True(each.All(glyphs => language is null ? glyphs > 0 : glyphs == 1), $"with {language ?? "this machine's fonts"} the rooms have {string.Join(", ", each)} glyphs");
        }
    }

    /// <summary>A digit in its key is one sign too, narrower than a picture, and a digit with none after it stays a letter of its text.</summary>
    [Fact]
    public void A_digit_in_its_key_takes_the_room_of_the_key()
    {
        Face face = Face.Of("Segoe UI", -16, 400, italic: false);
        Assert.Equal(Pictures.KeyWidthAt(face.Pixels, isBold: false), Shaped.Of("1\uFE0F\u20E3", face).Width);
        Assert.Equal(Pictures.KeyWidthAt(face.Pixels, isBold: false), Shaped.Of("#\u20E3", face).Width);
        Assert.Equal(0, Pictures.LengthAt("12", 0));
    }

    /// <summary>A narrow space is as wide as Windows has it in each face, whatever the fonts of this machine have for it.</summary>
    [Theory]
    [InlineData("Microsoft Sans Serif", 11, '\u200A', 1)]
    [InlineData("Microsoft Sans Serif", 11, '\u202F', 1)]
    [InlineData("Tahoma", 100, '\u200A', 8)]
    [InlineData("Segoe UI", 100, '\u200A', 13)]
    [InlineData("Arial", 100, '\u202F', 20)]
    public void A_space_takes_the_room_windows_gives_it_in_a_face(string family, int pixels, char space, int width) =>
        Assert.Equal(width, Face.Of(family, -pixels, 400, italic: false).Advance(space));

    /// <summary>Many letters have a form in each of these languages, and a person's own is what the person's system asks for.</summary>
    [Theory]
    [InlineData("語", "en-US,zh-Hant-TW,ja", "zh-Hant-TW")]
    [InlineData("語", "ja-JP,zh-CN", "ja-JP")]
    [InlineData("語", "en-US,de", null)]
    [InlineData("日本語です", "zh-CN", "ja")]
    [InlineData("カ", "en-US", "ja")]
    [InlineData("漢字 한자", "ja", "ko")]
    [InlineData("Ab ✓", "ja", null)]
    public void A_text_is_drawn_in_the_forms_of_the_language_it_says_itself_else_of_the_systems(string text, string system, string? language) =>
        Assert.Equal(language, Shaped.LanguageOf(text, system.Split(',')));

    /// <summary>Each letter is one of its own, no empty box for all, and together they have the ink they have alone: over each other it is
    /// less, but for a column two that touch share.</summary>
    private static void Apart(string by, string text, Func<string, bool[]> ink)
    {
        bool[][] alone = [.. text.Select(letter => ink(letter.ToString()))];
        Assert.False(alone[0].SequenceEqual(alone[1]) || alone[0].All(each => !each), $"{by} draws no letter, or the same for each");
        int apart = alone.Sum(Columns), together = Columns(ink(text));
        Assert.True(together > apart - text.Length, $"{by} draws letters over each other: {together} columns of ink, {apart} alone");
    }

    private static int Columns(bool[] ink) => Enumerable.Range(0, Wide).Count(x => Enumerable.Range(0, High).Any(y => ink[(y * Wide) + x]));

    private static bool[] InkOf(Action<Surface, SKPaint> draw)
    {
        using Surface surface = Surface.Of(Wide, High, scale: 1, opaque: true);
        using SKPaint paint = new() { Color = SKColors.Black };
        surface.Canvas.Clear(SKColors.White);
        draw(surface, paint);
        return [.. surface.Bitmap.Pixels.Select(pixel => pixel != SKColors.White)];
    }
}
