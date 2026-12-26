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

    public static void Ask()
    {
        foreach (string sign in Signs)
        {
            string name = string.Join('+', sign.EnumerateRunes().Select(rune => rune.Value.ToString("X", CultureInfo.InvariantCulture)));
            Program.Tell($"emoji {name}: GDI", Each(font => Gdi(sign, font)));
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
        }
        Program.Tell("emoji's width by size", string.Join(' ', Enumerable.Range(8, 41).Select(pixels =>
        {
            using Font font = new("Segoe UI", pixels, GraphicsUnit.Pixel);
            return Gdi("\U0001F504", font);
        })));
        using Button button = new() { Text = "\U0001F504 Opdater", Font = bold, AutoSize = true };
        Program.Tell("emoji on a button", button.GetPreferredSize(Size.Empty));
    }

    private static int Gdi(string text, Font font) => TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;

    /// <summary>The characters between two that are as wide as an emoji is at a hundred pixels, first and last of each run.</summary>
    private static string Ranges(int first, int last, Font font)
    {
        const int Picture = 137;
        List<string> runs = [];
        int from = -1;
        for (int point = first; point <= last + 1; point++)
        {
            // Two signs of others' faces chance to be as wide.
            bool isPicture = point <= last && point is not (0x2A76 or 0x2DB9) && Gdi(char.ConvertFromUtf32(point), font) == Picture;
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
