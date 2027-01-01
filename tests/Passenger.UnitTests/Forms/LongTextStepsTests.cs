using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>A very long text in a Windows Forms program, as a log or a file pasted into a box, is pressed, cut short and broken for about what its length costs: how many letters are measured
/// is counted, in a long one and in one four times as long. Measured from its beginning for each letter, 16,000 of them held the program for half a minute.</summary>
[Collection(nameof(WindowInputTests))]
public sealed unsafe class LongTextStepsTests
{
    private const int Short = 2_000, Long = 4 * Short;

    /// <summary>What four times as long may cost: four times as much, and a little for each halving.</summary>
    private const int Most = 7;

    [Fact]
    public void A_long_text_costs_what_its_length_does_not_the_square_of_it() => Cases.All(
        ("A press finds its letter", () => HoldsToLength("finding the letter pressed in a box", PressedIn(Short), PressedIn(Long))),
        ("One is cut short with dots", () => HoldsToLength("cutting it short with dots", Laid(Short, TextFormat.SingleLine | TextFormat.EndEllipsis), Laid(Long, TextFormat.SingleLine | TextFormat.EndEllipsis))),
        ("A path is cut in its middle", () => HoldsToLength("cutting a path in its middle", Laid(Short, TextFormat.SingleLine | TextFormat.PathEllipsis), Laid(Long, TextFormat.SingleLine | TextFormat.PathEllipsis))),
        ("One is broken into lines", () => HoldsToLength("breaking it into lines", Laid(Short, TextFormat.WordBreak), Laid(Long, TextFormat.WordBreak))),
        ("One with other signs among its letters is broken into lines", () => HoldsToLength("breaking one with emoji into lines", Wrapped(Short), Wrapped(Long))),
        ("A line of Hebrew, its letters shaped together", () => HoldsToLength("finding where the letters of a line of Hebrew stand", Hebrew(Short), Hebrew(Long))),
        ("The letter found is the one under the mouse", The_letter_found_is_the_one_under_the_mouse));

    private static void HoldsToLength(string what, long few, long many) =>
        Assert.True(many <= few * Most, $"{what}: {few} letters measured for {Short}, {many} for {Long}, so a text of a file's length freezes the program");

    private static string Text(int length) => string.Concat(Enumerable.Range(0, length).Select(each => each % 9 == 8 ? ' ' : (char)('a' + (each % 23))));

    private static long Laid(int length, uint format)
    {
        Face face = Face.Of("Segoe UI", -12, 400, italic: false);
        string text = format == (TextFormat.SingleLine | TextFormat.PathEllipsis) ? $"{Text(length)}\\name.txt" : Text(length);
        long before = face.Steps;
        // As wide as half of it, so that where it is cut is far from either end.
        Lines laid = new(face, text, new Rect(0, 0, face.Width(text.AsSpan(0, length / 2), kerned: true), 400), format);
        Assert.True(laid.WordsWidth > 0, "Nothing of the text is laid out");
        return face.Steps - before;
    }

    /// <summary>What a paragraph of many short lines takes, an emoji in each, for which a line is shaped and not summed up by its letters.</summary>
    private static long Wrapped(int length)
    {
        Face face = Face.Of("Segoe UI", -12, 400, italic: false);
        string text = string.Concat(Enumerable.Repeat("some words and \uD83D\uDE00 among them, ", length / 36));
        Assert.True(face.Shapes(text), "An emoji is summed up like a letter, so nothing is held here");
        long before = face.Steps;
        Assert.True(new Lines(face, text, new Rect(0, 0, 300, 400), TextFormat.WordBreak).Height > face.Height * 10, "Nothing of the paragraph is broken");
        return face.Steps - before;
    }

    /// <summary>Every fifth letter with a mark on it, which has no place of its own.</summary>
    private static long Hebrew(int length)
    {
        string text = string.Concat(Enumerable.Range(0, length).Select(each => each % 5 == 4 ? '\u05B8' : (char)('\u05D0' + (each % 27))));
        Shaped line = Shaped.Of(text, Face.Of("Segoe UI", -12, 400, italic: false));
        for (int i = 1; i < text.Length; i++)
        {
            Assert.True(i % 5 == 4 ? line.Reaches[i] == line.Reaches[i - 1] : line.Reaches[i].Right <= line.Reaches[i - 1].Left + 0.5f, $"Letter {i} of a line of Hebrew doesn't stand to the left of the one before it");
        }
        return line.Steps;
    }

    private static long PressedIn(int length)
    {
        (nint box, Face face) = Box(Text(length));
        try
        {
            Press(box, 250);
            // Half its letters past the left side, as somebody reading on in it has.
            Desk.Send(Desk.Of(box)!, Selects, length / 2, length / 2);
            long before = face.Steps;
            Press(box, 250);
            return face.Steps - before;
        }
        finally
        {
            WindowCalls.DestroyWindow(box);
        }
    }

    private static void The_letter_found_is_the_one_under_the_mouse()
    {
        string text = Text(60);
        (nint box, Face face) = Box(text);
        try
        {
            Window window = Desk.Of(box)!;
            for (int at = 0; at < 30; at++)
            {
                (int from, int to) = (Left(window, at), Left(window, at + 1));
                Assert.Equal(at, Found(window, from + 1));
                Assert.Equal(at + 1, Found(window, to));
            }
        }
        finally
        {
            WindowCalls.DestroyWindow(box);
        }

        static int Left(Window window, int at) => (short)(Desk.Send(window, PlaceOfLetter, at) & 0xFFFF);
        static int Found(Window window, int x) => (int)(Desk.Send(window, LetterAt, 0, (4 << 16) | x) & 0xFFFF);
    }

    private const uint Selects = 0xB1, PlaceOfLetter = 0xD6, LetterAt = 0xD7, Down = 0x201, Up = 0x202;

    private static void Press(nint box, int x)
    {
        Desk.Send(Desk.Of(box)!, Down, 1, (6 << 16) | x);
        Desk.Send(Desk.Of(box)!, Up, 0, (6 << 16) | x);
    }

    private static (nint Box, Face Face) Box(string text)
    {
        const uint Popup = 0x80000000, Visible = 0x10000000, ScrollsAcross = 0x80;
        fixed (char* name = "Edit", words = text)
        {
            nint box = WindowCalls.CreateWindowExW(0, name, words, Popup | Visible | ScrollsAcross, 100, 100, 300, 24, 0, 0, 0, 0);
            return (box, Stock.System.Face);
        }
    }
}
