using System.Buffers.Binary;
using System.Globalization;
using Passenger.Win32;
using SkiaSharp;

namespace Passenger.UnitTests.Forms;

/// <summary>Faces of signs, where a Windows Forms program types a letter and means a picture: Webdings and Wingdings, and one a program brings.</summary>
public sealed class SignsTests
{
    private const char First = ' ', Last = '~';

    [Theory]
    [InlineData("Webdings", 'a')]
    [InlineData("Webdings", '3')]
    [InlineData("Wingdings", 'l')]
    [InlineData("Wingdings", 'ü')]
    [InlineData("Wingdings", 'à')]
    public void A_letter_in_a_face_of_signs_is_drawn_as_its_sign(string family, char letter)
    {
        Assert.False(Ink(family, letter).SequenceEqual(Ink("Segoe UI", letter)), $"{family} draws {letter} as a letter");
        Assert.True(Ink(family, letter).Any(each => each), $"{family} draws nothing for {letter}");
        Assert.Equal(Ink(family, letter), Ink(family, (char)(0xF000 + letter)));
    }

    /// <summary>Whichever fonts a machine has: colored pictures alone, as a Mac's emoji are, draw nothing in a text's one color, and what goes along has the rest.</summary>
    [Fact]
    public void Every_picture_windows_draws_in_a_text_is_drawn_on_every_machine()
    {
        const int First = 0x2100, Last = 0x1FAFF;
        int[] pictures = [.. Enumerable.Range(First, Last - First).Where(Pictures.Has)];
        Assert.True(pictures.Length > 1000, "the pictures Windows draws aren't there to be asked of");
        int[] here = [.. pictures.Where(point => Shaped.Lender(point, bold: false, language: null) is not { } face || Lenders.OutlineOf(face, point) == 0)];
        int[] bare = [.. pictures.Where(point => Lenders.For(point, named: null) is not { } face || Lenders.OutlineOf(face, point) == 0)];
        Assert.True(here.Length + bare.Length == 0, $"nothing draws {string.Join(' ', here.Concat(bare).Distinct().Select(point => point.ToString("X", CultureInfo.InvariantCulture)))}");
    }

    /// <summary>Such a face keeps its signs from U+F020 on and has none at the letters' own codes, where Windows finds them all the same.</summary>
    [Fact]
    public void A_letter_finds_its_sign_in_a_face_that_keeps_them_apart()
    {
        using SKTypeface letters = Selawik(), kept = KeptApart(letters);
        Assert.Null(Signs.Of("Letters", letters));
        // Some systems find them at the letters' codes too, where there is nothing left to look up.
        Signs? signs = Signs.Of("Mine", kept);
        foreach (char letter in "AN~")
        {
            Assert.Equal(GlyphOf(letters, letter), signs?[letter].Glyph ?? GlyphOf(kept, letter));
        }
    }

    private static ushort GlyphOf(SKTypeface typeface, int point)
    {
        using SKFont font = new(typeface);
        return font.GetGlyph(point);
    }

    private static SKTypeface Selawik() => SKTypeface.FromStream(typeof(Signs).Assembly.GetManifestResourceStream("selawk.ttf")!)!;

    /// <summary>The same face, its characters' table one of signs: each letter's glyph at U+F000 and its code alone.</summary>
    private static SKTypeface KeptApart(SKTypeface letters)
    {
        const int Tables = 4, Directory = 12, Entry = 16, Kept = 0xF000, Header = 12, Count = Last - First + 1;
        using SKStreamAsset stream = letters.OpenStream(out _);
        byte[] font = new byte[stream.Length];
        stream.Read(font, font.Length);
        int entry = Enumerable.Range(0, Word(Tables)).Select(at => Directory + (at * Entry)).First(at => font.AsSpan(at, 4).SequenceEqual("cmap"u8));
        int table = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(entry + 8));
        // One table of Windows' signs (3, 0) in format 4: the letters' segment, and the last that every one ends with.
        ushort[] glyphs = [.. Enumerable.Range(First, Count).Select(code => GlyphOf(letters, code))];
        ushort[] words =
        [
            0, 1, 3, 0, 0, Header,
            4, (ushort)(32 + (Count * 2)), 0, 4, 4, 1, 0, Kept + Last, 0xFFFF, 0, Kept + First, 0xFFFF, 0, 1, 4, 0, .. glyphs,
        ];
        for (int i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(table + (i * 2)), words[i]);
        }
        return SKTypeface.FromStream(new MemoryStream(font)) ?? throw new InvalidDataException("The face made here does not read as a font");

        int Word(int at) => BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(at));
    }

    private static bool[] Ink(string family, char letter)
    {
        const int Side = 60, Left = 10, Base = 45, Pixels = 32;
        using Surface surface = Surface.Of(Side, Side, scale: 1, opaque: true);
        using SKPaint paint = new() { Color = SKColors.Black };
        surface.Canvas.Clear(SKColors.White);
        Face.Of(family, -Pixels, 400, italic: false).Draw(surface.Canvas, [letter], Left, Base, paint, kerned: false, SKFontEdging.Antialias);
        return [.. surface.Bitmap.Pixels.Select(pixel => pixel != SKColors.White)];
    }
}
