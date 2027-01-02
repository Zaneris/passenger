using System.Drawing.Printing;
using System.Globalization;

namespace Win32Asks;

/// <summary>What GDI+ counts of a text whose lines end in one way or another: the characters and lines that fit in a height, where ranges of it stand, and a last line cut short.</summary>
internal static class Breaks
{
    public static void Ask()
    {
        Printed("CR LF", "\r\n");
        Printed("LF", "\n");
        using Bitmap page = new(600, 400);
        using Graphics g = Graphics.FromImage(page);
        using Font font = new("Segoe UI", 12, GraphicsUnit.Pixel);
        float line = font.GetHeight(g);
        foreach ((string name, string text) in new[] { ("none", ""), ("a break", "\r\n"), ("two", "\n\n"), ("a letter and a break", "a\r\n"), ("one before a letter", "\na"), ("a return", "\r"), ("a return in words", "a\rb"), ("without it", "ab") })
        {
            SizeF took = g.MeasureString(text, font, new SizeF(500, 300), null, out int fitted, out int filled), free = g.MeasureString(text, font);
            Program.Tell($"{name} alone", string.Create(CultureInfo.InvariantCulture, $"{fitted} in {filled}, {took.Width:0.#}x{took.Height:0.#}, free {free.Width:0.#}x{free.Height:0.#}"));
        }
        using StringFormat plain = new(), stopped = new();
        stopped.SetTabStops(0, [30, 50]);
        foreach ((string name, StringFormat? format) in new (string, StringFormat?)[] { ("nothing", null), ("a new format", plain), ("the default one", StringFormat.GenericDefault), ("its copy", new StringFormat(StringFormat.GenericDefault)), ("the typographic one", StringFormat.GenericTypographic), ("stops", stopped) })
        {
            float[] stops = format?.GetTabStops(out _) ?? [];
            Program.Tell($"a tab by {name}", string.Create(CultureInfo.InvariantCulture, $"{string.Join(',', stops)}: {string.Join(' ', new[] { "ab", "a\tb", "\tb", "a\t\tb", "a long word\tb" }.Select(each => $"{g.MeasureString(each, font, new SizeF(500, 300), format).Width:0.#}"))}"));
        }
        foreach ((string face, float size) in new[] { ("Segoe UI", 12f), ("Segoe UI", 20), ("Tahoma", 11), ("Times New Roman", 40) })
        {
            using Font shown = new(face, size, GraphicsUnit.Pixel);
            const string Text = "a\nb\nc\nd\ne\nf\ng\nh";
            List<string> changes = [];
            for ((int step, int before) = (20, 0); step <= 120; step++)
            {
                g.MeasureString(Text, shown, new SizeF(500, shown.GetHeight(g) * step / 20), null, out _, out int filled);
                changes.AddRange(filled == before ? [] : [string.Create(CultureInfo.InvariantCulture, $"{filled} from {step / 20f:0.00}")]);
                before = filled;
            }
            Program.Tell(string.Create(CultureInfo.InvariantCulture, $"{face} {size}, lines by the height"), string.Join(", ", changes));
        }
        foreach ((string name, string ends) in new[] { ("CR LF", "\r\n"), ("LF", "\n"), ("CR", "\r"), ("LF CR", "\n\r"), ("two CR LF", "\r\n\r\n"), ("tabs and CR LF", "\tx\r\n") })
        {
            string text = string.Join(ends, "first", "the second line", "third", "the fourth is longer than the others", "fifth") + ends;
            foreach (StringTrimming trimming in new[] { StringTrimming.Character, StringTrimming.Word, StringTrimming.None, StringTrimming.EllipsisCharacter, StringTrimming.EllipsisWord })
            {
                foreach (StringFormatFlags flags in new StringFormatFlags[] { 0, StringFormatFlags.LineLimit })
                {
                    using StringFormat format = new(flags) { Trimming = trimming };
                    List<string> told = [];
                    foreach (float lines in new[] { 1, 1.5f, 2, 3, 4.2f, 20 })
                    {
                        foreach (float wide in new[] { 500f, 90 })
                        {
                            SizeF took = g.MeasureString(text, font, new SizeF(wide, line * lines), format, out int fitted, out int filled);
                            told.Add(string.Create(CultureInfo.InvariantCulture, $"{wide}x{lines}: {fitted} in {filled}, {took.Width:0.#}x{took.Height:0.#}"));
                        }
                    }
                    Program.Tell($"{name}, cut by {trimming}{(flags == 0 ? "" : ", whole lines")}", string.Join("; ", told));
                }
            }
            using StringFormat ranged = new() { Trimming = StringTrimming.EllipsisCharacter };
            CharacterRange[] ranges = [new(0, 5), new(text.IndexOf("second", StringComparison.Ordinal), 6), new(text.IndexOf("third", StringComparison.Ordinal), 5), new(text.IndexOf("fifth", StringComparison.Ordinal), 5), new(3, 12)];
            ranged.SetMeasurableCharacterRanges(ranges);
            foreach (float high in new[] { 400f, line * 2 })
            {
                Program.Tell(string.Create(CultureInfo.InvariantCulture, $"{name}, ranges in {(high < 400 ? "two lines" : "all")}"), string.Join("; ", g.MeasureCharacterRanges(text, font, new RectangleF(0, 0, 500, high), ranged).Select(range =>
                {
                    RectangleF at = range.GetBounds(g);
                    range.Dispose();
                    return string.Create(CultureInfo.InvariantCulture, $"{at.X:0.#},{at.Y:0.#} {at.Width:0.#}x{at.Height:0.#}");
                })));
            }
        }
    }

    /// <summary>A report printed as Microsoft's own example does: what fits is measured and drawn, and the next page goes on behind it. What each page begins and ends with, and how far down it is
    /// drawn.</summary>
    private static void Printed(string name, string ends)
    {
        foreach (bool isWhole in new[] { false, true })
        {
            string rest = string.Join(ends, Enumerable.Range(1, 90).Select(i => $"Line {i} of the report{(i % 7 == 0 ? ", which goes on for longer than the page is wide and is broken into two" : "")}."));
            using Font font = new("Segoe UI", 12, GraphicsUnit.Pixel);
            using StringFormat format = new(isWhole ? StringFormatFlags.LineLimit : 0);
            using PrintDocument report = new() { PrintController = new Recorder() };
            List<string> pages = [];
            report.PrintPage += (_, page) =>
            {
                Rectangle area = new(20, 20, 260, 400);
                page.Graphics!.MeasureString(rest, font, area.Size, format, out int fitted, out int lines);
                page.Graphics.DrawString(rest, font, Brushes.Black, area, format);
                string shown = rest[..fitted].Trim();
                pages.Add($"{fitted} in {lines}: {shown[..10]}..{shown[^10..]} down to {Recorder.LastRow}");
                rest = rest[fitted..];
                page.HasMorePages = rest.Length > 0 && pages.Count < 20;
            };
            report.Print();
            Program.Tell($"a report of {name} printed{(isWhole ? " by whole lines" : "")}", string.Join("; ", pages));
        }
    }

    /// <summary>Has a document's pages drawn into a picture.</summary>
    private sealed class Recorder : PrintController
    {
        private static Bitmap page = new(300, 460);

        /// <summary>The last row of the page with ink on it.</summary>
        public static int LastRow => Enumerable.Range(0, page.Height).LastOrDefault(y => Enumerable.Range(0, page.Width).Any(x => page.GetPixel(x, y).R < 128));

        public override Graphics OnStartPage(PrintDocument document, PrintPageEventArgs e)
        {
            page = new Bitmap(300, 460);
            Graphics drawn = Graphics.FromImage(page);
            drawn.Clear(Color.White);
            return drawn;
        }

        public override void OnEndPage(PrintDocument document, PrintPageEventArgs e) => e.Graphics?.Dispose();
    }
}
