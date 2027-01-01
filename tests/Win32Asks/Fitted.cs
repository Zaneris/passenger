namespace Win32Asks;

/// <summary>How far into a text of several lines GDI+ says it came, as programs that print over several pages go on from there, and where it says a part of such a text lies: by each kind of
/// line break, wrapped and not, and with the letters that Alt goes by marked.</summary>
internal static class Fitted
{
    private static readonly (string Name, string Break)[] Breaks = [("CR LF", "\r\n"), ("LF", "\n"), ("CR", "\r"), ("LF CR", "\n\r"), ("CR CR LF", "\r\r\n")];

    public static void Ask()
    {
        using Bitmap onto = new(400, 400);
        using Graphics g = Graphics.FromImage(onto);
        using Font font = new("Arial", 20, FontStyle.Regular, GraphicsUnit.Pixel);
        foreach ((string name, string each) in Breaks)
        {
            string text = string.Join(each, "one", "two three", "", "four", "five six seven", "eight") + each;
            foreach ((string how, StringFormat format) in Formats())
            {
                using (format)
                {
                    foreach (int width in new[] { 300, 75 })
                    {
                        foreach (int high in new[] { 10, 24, 50, 75, 120, 400 })
                        {
                            g.MeasureString(text, font, new SizeF(width, high), format, out int letters, out int lines);
                            Program.Tell($"{name}, {how}, in {width} by {high}", $"{letters} letters, {lines} lines");
                        }
                    }
                }
            }
            Pages(g, font, name, text);
            Places(g, font, name, $"ab{each}&cd{each}ef gh");
        }
        Lines(g);
        Bounds(g, font);
        Highs(g);
        Cut(g, font);
    }

    /// <summary>How many lines there are in each height, by a digit for each from 1 pixel on.</summary>
    private static void Lines(Graphics g)
    {
        foreach ((string family, int size) in new[] { ("Arial", 20), ("Segoe UI", 12), ("Times New Roman", 33) })
        {
            using Font font = new(family, size, FontStyle.Regular, GraphicsUnit.Pixel);
            foreach ((string how, StringFormat format) in Formats())
            {
                using (format)
                {
                    Program.Tell($"{family} {size}, {how}, lines by height", string.Concat(Enumerable.Range(1, 110).Select(high =>
                    {
                        g.MeasureString("a\nb\nc\nd\ne\nf\ng\nh\ni", font, new SizeF(300, high), format, out _, out int lines);
                        return lines.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    })));
                }
            }
        }
    }

    private static void Bounds(Graphics g, Font font)
    {
        foreach (string text in new[] { "one", "one\r\n", "one\r\n\r\n", "\r\n", "\n\n", "\r\ntwo", "on\re", "on\r", "\r", "o&ne", "one\n two", "one \ntwo " })
        {
            string named = text.Replace("\r", "<", StringComparison.Ordinal).Replace("\n", ">", StringComparison.Ordinal);
            foreach ((string how, StringFormat format) in Formats())
            {
                using (format)
                {
                    SizeF measured = g.MeasureString(text, font, new SizeF(300, 300), format, out int letters, out int lines), free = g.MeasureString(text, font, PointF.Empty, format);
                    Program.Tell($"{how}, '{named}'", FormattableString.Invariant($"{measured.Width:0.#}x{measured.Height:0.#}, {letters} letters, {lines} lines, free {free.Width:0.#}x{free.Height:0.#}"));
                }
            }
        }
    }

    /// <summary>How high a text is that is wrapped, whose break is beyond its room, or that has no room at all, by the font and where it is set.</summary>
    private static void Highs(Graphics g)
    {
        using (Font font = new("Arial", 20, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            foreach ((string how, StringFormat format) in Formats())
            {
                using (format)
                {
                    foreach ((int width, int high) in new[] { (300, 3), (300, 10), (300, 24), (30, 10), (30, 24), (30, 50) })
                    {
                        SizeF plain = g.MeasureString("one", font, new SizeF(width, high), format, out int letters, out int lines);
                        Program.Tell($"{how}, one word in {width} by {high}", FormattableString.Invariant($"{plain.Width:0.#}x{plain.Height:0.##}, {letters} letters, {lines} lines"));
                    }
                }
            }
        }
        foreach (string family in new[] { "Arial", "Segoe UI", "Times New Roman", "Courier New" })
        {
            using Font font = new(family, 20, FontStyle.Regular, GraphicsUnit.Pixel);
            foreach ((string named, string text, int width, int high) in new[] { ("one line", "one", 300, 300), ("wrapped", "one two three", 75, 300), ("with a tab", "one\ttwo", 300, 300), ("of Hebrew", "\u05D0\u05D1", 300, 300),
                ("with a mark", "o&ne", 300, 300), ("with a break", "one\ntwo", 300, 300), ("with a break, one line shown", "one\ntwo", 300, 24), ("in too little", "one", 300, 3), ("cut", "one two three", 75, 24), ("in too little, with a break", "one\ntwo", 300, 3) })
            {
                using StringFormat middle = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                SizeF plain = g.MeasureString(text, font, new SizeF(width, high), null, out int letters, out int lines);
                middle.SetMeasurableCharacterRanges([new CharacterRange(0, 1)]);
                using Region first = g.MeasureCharacterRanges(text, font, new RectangleF(0, 0, width, high), middle)[0];
                RectangleF at = first.GetBounds(g);
                Program.Tell($"{family}, {named}", FormattableString.Invariant($"{plain.Width:0.#}x{plain.Height:0.##}, {letters} letters, {lines} lines, its first in the middle at {at.Y:0.#} high {at.Height:0.#}"));
            }
        }
    }

    /// <summary>Which letters are shown where a text has too little room, by where each lies.</summary>
    private static void Cut(Graphics g, Font font)
    {
        const string Text = "one\r\nt&wo three four five\r\nsix seven eight";
        foreach ((string how, StringFormat format) in Formats())
        {
            using (format)
            {
                foreach ((int width, int high) in new[] { (75, 50), (75, 100), (90, 75), (300, 50), (120, 24), (20, 100) })
                {
                    g.MeasureString(Text, font, new SizeF(width, high), format, out int letters, out int lines);
                    Program.Tell($"{how}, shown in {width} by {high}", $"{letters} letters, {lines} lines: {string.Concat(Enumerable.Range(0, Text.Length).Select(at =>
                    {
                        format.SetMeasurableCharacterRanges([new CharacterRange(at, 1)]);
                        using Region found = g.MeasureCharacterRanges(Text, font, new RectangleF(0, 0, width, high), format)[0];
                        RectangleF bounds = found.GetBounds(g);
                        return bounds.Width < 0.5 ? "." : ((int)Math.Round(bounds.Y / 23)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }))}");
                }
            }
        }
    }

    private static IEnumerable<(string, StringFormat)> Formats()
    {
        yield return ("as it is", new StringFormat());
        yield return ("close", new StringFormat(StringFormat.GenericTypographic));
        yield return ("whole lines", new StringFormat(StringFormatFlags.LineLimit));
        yield return ("not wrapped", new StringFormat(StringFormatFlags.NoWrap));
        yield return ("cut with dots", new StringFormat { Trimming = StringTrimming.EllipsisCharacter });
        yield return ("cut at words", new StringFormat { Trimming = StringTrimming.EllipsisWord });
        yield return ("letters marked", new StringFormat { HotkeyPrefix = System.Drawing.Text.HotkeyPrefix.Show });
    }

    /// <summary>A text over pages, as Microsoft's own example prints it: each page's letters are taken off, and it goes on with the rest.</summary>
    private static void Pages(Graphics g, Font font, string name, string text)
    {
        List<int> pages = [];
        for (string rest = string.Concat(Enumerable.Repeat(text, 3)); rest.Length > 0 && pages.Count < 30;)
        {
            g.MeasureString(rest, font, new SizeF(120, 100), StringFormat.GenericTypographic, out int letters, out _);
            pages.Add(letters);
            rest = rest[Math.Max(1, letters)..];
        }
        Program.Tell($"{name}, over pages", string.Join(' ', pages));
    }

    /// <summary>On which line each letter is, and in which order they stand there: their edges go by the face, by a pixel or two.</summary>
    private static void Places(Graphics g, Font font, string name, string text)
    {
        foreach (bool marked in new[] { false, true })
        {
            using StringFormat format = new() { HotkeyPrefix = marked ? System.Drawing.Text.HotkeyPrefix.Show : System.Drawing.Text.HotkeyPrefix.None };
            List<(int At, RectangleF Place)> places = [];
            for (int at = 0; at < text.Length; at++)
            {
                format.SetMeasurableCharacterRanges([new CharacterRange(at, 1)]);
                Region[] found = g.MeasureCharacterRanges(text, font, new RectangleF(0, 0, 300, 300), format);
                RectangleF bounds = found[0].GetBounds(g);
                places.Add((at, bounds));
                found[0].Dispose();
            }
            string shown = string.Join(" / ", places.Where(each => each.Place.Width > 0).GroupBy(each => (int)Math.Round(each.Place.Y / 23)).OrderBy(line => line.Key)
                .Select(line => $"{line.Key}: {string.Join(' ', line.OrderBy(each => each.Place.X).Select(each => each.At))}"));
            Program.Tell($"{name}{(marked ? ", letters marked" : string.Empty)}, places of its letters", $"{shown}, none: {string.Join(' ', places.Where(each => each.Place.Width <= 0).Select(each => each.At))}");
        }
    }
}
