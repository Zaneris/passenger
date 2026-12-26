using System.Globalization;

namespace Win32Asks;

/// <summary>How wide Windows draws emoji and other signs its text fonts lack, by GDI, as buttons and labels have them before a word, and where a text with
/// one is broken into lines.</summary>
internal static class Emoji
{
    private static readonly string[] Signs =
    [
        "\U0001F504", "\U0001F4DD", "\U0001F465", "\U0001F4BE", "\U0001F600", "\U0001F50D", "❌", "✔", "✅", "⚙", "⚙️", "❤️", "✏️", "⚠", "ℹ", "\U0001F44D\U0001F3FD",
    ];

    /// <summary>What is written with several characters and drawn as one sign, or isn't: people joined, a tone of skin, a flag's two letters, a digit in its key; and the same
    /// marks after what does not take them.</summary>
    private static readonly string[] Joined =
    [
        "\U0001F468\u200D\U0001F469\u200D\U0001F467", "\U0001F469\u200D\U0001F4BB", "\U0001F468\U0001F3FD\u200D\U0001F4BB", "❤\uFE0F\u200D\U0001F525", "\U0001F3F3\uFE0F\u200D\U0001F308",
        "\U0001F1E9\U0001F1F0", "\U0001F1E9", "\U0001F1E9\U0001F1F0\U0001F1F8\U0001F1EA", "1\uFE0F\u20E3", "1\u20E3", "#\uFE0F\u20E3", "\U0001F3FD", "\U0001F4BE\U0001F3FD", "A\U0001F3FD",
        "\U0001F44D\U0001F3FD\U0001F3FD", "\U0001F4BE\u200D\U0001F50D", "\U0001F4BE\u200D", "\U0001F44D\U0001F44D", "\u261D\U0001F3FD", "\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F",
    ];

    /// <summary>Signs joined to another that are no person's: a flag, animals, faces, a heart, an eye.</summary>
    private static readonly string[] Pairs =
    [
        "\U0001F3F4\u200D☠\uFE0F", "\U0001F3F3\uFE0F\u200D⚧\uFE0F", "\U0001F415\u200D\U0001F9BA", "\U0001F408\u200D⬛", "\U0001F43B\u200D❄\uFE0F", "\U0001F426\u200D⬛", "\U0001F426\u200D\U0001F525",
        "\U0001F441\uFE0F\u200D\U0001F5E8\uFE0F", "\U0001F62E\u200D\U0001F4A8", "\U0001F635\u200D\U0001F4AB", "\U0001F636\u200D\U0001F32B\uFE0F", "❤\uFE0F\u200D\U0001FA79", "⛓\uFE0F\u200D\U0001F4A5",
        "\U0001F34B\u200D\U0001F7E9", "\U0001F344\u200D\U0001F7EB", "\U0001F46F\u200D♀\uFE0F", "\U0001F93C\u200D♂\uFE0F", "\U0001F9DE\u200D♀\uFE0F", "\U0001F9DF\u200D♂\uFE0F", "\U0001F6B4\u200D♀\uFE0F",
        "\U0001F9D1\u200D⚕\uFE0F", "\U0001F469\u200D❤\uFE0F\u200D\U0001F468", "\U0001F468\u200D\U0001F466", "\U0001F468\u200D\U0001F50D", "\U0001F600\u200D\U0001F525", "\U0001F9D1\u200D\U0001F91D\u200D\U0001F9D1",
    ];

    /// <summary>People, and what one is joined with to be somebody who works with it, has such hair or goes so.</summary>
    private static readonly string[] People = ["\U0001F468", "\U0001F469", "\U0001F9D1"];

    private const string Things = "♀♂⚕⚖✈❤\U0001F33E\U0001F373\U0001F37C\U0001F384\U0001F393\U0001F3A4\U0001F3A8\U0001F3EB\U0001F3ED\U0001F4BB\U0001F4BC\U0001F527\U0001F52C\U0001F680\U0001F692" +
        "\U0001F91D\U0001F9AF\U0001F9B0\U0001F9B1\U0001F9B2\U0001F9B3\U0001F9BC\U0001F9BD\U0001F4BE\U0001F525";

    public static void Ask()
    {
        foreach (string sign in Signs.Concat(Joined))
        {
            Program.Tell($"emoji {Named(sign)}: GDI", Each(font => Gdi(sign, font)));
        }
        using Font bold = new("Segoe UI", 10, FontStyle.Bold);
        foreach (int room in new[] { 60, 70, 74, 78, 82, 86, 90, 100 })
        {
            Size size = TextRenderer.MeasureText("\U0001F504 Opdater", bold, new Size(room, 100), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
            Program.Tell($"emoji and a word in {room}", $"{size} in {size.Height / bold.Height} lines");
        }
        using (Font large = new("Segoe UI", 100, GraphicsUnit.Pixel))
        {
            Program.Tell("emoji as wide as a picture", Ranges(0x2000, 0x33FF, large) + " " + Ranges(0x1F000, 0x1FBFF, large));
            const string Tone = "\U0001F3FD";
            Program.Tell("emoji that take a tone of skin", Ranges(0x2000, 0x33FF, large, Tone) + " " + Ranges(0x1F000, 0x1FBFF, large, Tone));
            Program.Tell("emoji that take a woman's sign", Ranges(0x2000, 0x33FF, large, "\u200D♀") + " " + Ranges(0x1F000, 0x1FBFF, large, "\u200D♀"));
            foreach (string pair in Pairs.Concat(People.SelectMany(who => Things.EnumerateRunes().Select(what => $"{who}\u200D{what}"))))
            {
                Program.Tell($"emoji joined {Named(pair)}", Gdi(pair, large));
            }
        }
        Program.Tell("emoji's width by size", string.Join(' ', Enumerable.Range(8, 41).Select(pixels =>
        {
            using Font font = new("Segoe UI", pixels, GraphicsUnit.Pixel);
            return Gdi("\U0001F504", font);
        })));
        using Button button = new() { Text = "\U0001F504 Opdater", Font = bold, AutoSize = true };
        Program.Tell("emoji on a button", button.GetPreferredSize(Size.Empty));
    }

    private static string Named(string sign) => string.Join('+', sign.EnumerateRunes().Select(rune => rune.Value.ToString("X", CultureInfo.InvariantCulture)));

    private static int Gdi(string text, Font font) => TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;

    /// <summary>The characters between two that are as wide as an emoji is at a hundred pixels, with what may come after each, first and last of each run.</summary>
    private static string Ranges(int first, int last, Font font, string after = "")
    {
        const int Picture = 137;
        List<string> runs = [];
        int from = -1;
        for (int point = first; point <= last + 1; point++)
        {
            // Signs of others' faces that chance to be as wide, there or here.
            bool isPicture = point <= last && point is not (0x2152 or 0x2A76 or 0x2DB9) && Gdi(char.ConvertFromUtf32(point), font) == Picture && (after.Length == 0 || Gdi(char.ConvertFromUtf32(point) + after, font) == Picture);
            from = isPicture && from < 0 ? point : from;
            if (!isPicture && from >= 0)
            {
                runs.Add($"{from:X}-{point - 1:X}");
                from = -1;
            }
        }
        return string.Join(' ', runs);
    }

    private static string Each(Func<Font, int> measure) => string.Join(' ', new[] { 12, 13, 16, 24, 48, 100 }.Select(pixels =>
    {
        using Font font = new("Segoe UI", pixels, GraphicsUnit.Pixel);
        return measure(font);
    }));
}
