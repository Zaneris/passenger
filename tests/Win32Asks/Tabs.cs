using System.Globalization;
using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>Where what stands behind a tab begins: in a text drawn and measured by DrawText at stops of each kind, in a list box with its own stops and its program's, and how far apart
/// ExtTextOut puts letters that are given their distances.</summary>
internal static unsafe class Tabs
{
    private const int ExpandTabs = 0x40, TabStop = 0x80, CalculateOnly = 0x400, SingleLine = 0x20, WordBreak = 0x10, NoPrefix = 0x800, Right = 2, Center = 1, EndEllipsis = 0x8000;

    private static readonly string[] Rows = ["\t|", "i\t|", "iiii\t|", "WWW\t|", "WWWWWWWWWW\t|", "\t\t|", "a\tb\t|", "iiiiiiiiiiiiiiii\tb\t|", "a b\t c\t|"];

    public static void Ask()
    {
        foreach ((string name, float size) in new[] { ("Segoe UI", 9f), ("Tahoma", 8.25f), ("Courier New", 10f) })
        {
            using Font font = new(name, size);
            Drawn(font, $"{name} {size.ToString(CultureInfo.InvariantCulture)}");
            Listed(font, $"{name} {size.ToString(CultureInfo.InvariantCulture)}");
        }
        Spaced();
    }

    private static void Drawn(Font font, string name)
    {
        nint made = font.ToHfont();
        Measure(made);
        foreach ((string how, int format, int length) in new[]
        {
            ("tabs", ExpandTabs, 0), ("no tabs", 0, 0), ("tabs of 4 given", ExpandTabs, 4), ("tabs of 4 given and asked", ExpandTabs | TabStop, 4), ("tabs of 4 asked alone", TabStop, 4), ("stops of 4", ExpandTabs | TabStop | (4 << 8), 0), ("stops of 12", ExpandTabs | TabStop | (12 << 8), 0),
            ("stops of 4 alone", TabStop | (4 << 8), 0), ("stops of 0", ExpandTabs | TabStop, 0), ("tabs on one line", ExpandTabs | SingleLine, 0), ("tabs in the middle", ExpandTabs | Center, 0),
            ("tabs at the right", ExpandTabs | Right, 0), ("tabs in words", ExpandTabs | WordBreak, 0), ("tabs cut", ExpandTabs | SingleLine | EndEllipsis, 0),
        })
        {
            Program.Tell($"{name}, {how}", string.Join("; ", Rows.Select(row => On(made, (context, _) =>
            {
                Params given = new() { Size = (uint)sizeof(Params), Tab = length };
                Area area = new() { Right = how is "tabs cut" or "tabs in words" ? 60 : 400, Bottom = 100 };
                Area measured = area;
                if ((format & TabStop) == 0)
                {
                    DrawTextExW(context, row, row.Length, &measured, (uint)(format | NoPrefix | CalculateOnly), length == 0 ? null : &given);
                }
                int high = DrawTextExW(context, row, row.Length, &area, (uint)(format | NoPrefix), length == 0 ? null : &given);
                return $"{measured.Right - measured.Left}x{measured.Bottom - measured.Top} high {high}";
            }))));
        }
        // The older function takes the length of a tab from the format itself.
        foreach ((string how, int format) in new[] { ("stops of 4", ExpandTabs | TabStop | (4 << 8)), ("stops of 12", ExpandTabs | TabStop | (12 << 8)), ("stops of 4 alone", TabStop | (4 << 8)), ("stops of 0", ExpandTabs | TabStop), ("stops of 200", ExpandTabs | TabStop | (200 << 8)) })
        {
            Program.Tell($"{name}, DrawText's {how}", string.Join("; ", Rows.Select(row => On(made, (context, _) =>
            {
                Area area = new() { Right = 400, Bottom = 100 };
                return $"high {DrawTextW(context, row, row.Length, &area, (uint)(format | NoPrefix))} in {area.Right - area.Left}x{area.Bottom - area.Top}";
            }))));
        }
        // A mnemonic behind a tab, and a word that breaks there.
        Program.Tell($"{name}, a mnemonic behind a tab", On(made, (context, _) =>
        {
            Area area = new() { Right = 400, Bottom = 100 };
            return $"{DrawTextExW(context, "a&b\t&|", 6, &area, ExpandTabs, null)}";
        }));
        DeleteObject(made);
    }

    /// <summary>What is drawn of a list's rows, each with a sign behind its tabs, by where that sign stands.</summary>
    private static void Listed(Font font, string name)
    {
        foreach ((string how, int[] stops, bool uses) in new (string, int[], bool)[] { ("its own stops", [], true), ("no stops", [], false), ("one stop of 20", [20], true), ("one stop of 50", [50], true), ("stops of 10, 60, 90", [10, 60, 90], true), ("stops out of order", [60, 10], true) })
        {
            using Form form = new() { Text = "Tabs", ClientSize = new Size(420, 320), StartPosition = FormStartPosition.Manual, Location = new Point(200, 200) };
            ListBox list = new() { Font = font, Bounds = new Rectangle(0, 0, 400, 300), BorderStyle = BorderStyle.None, UseTabStops = uses, UseCustomTabOffsets = stops.Length > 0, IntegralHeight = false };
            list.Items.AddRange([.. Rows]);
            Array.ForEach(stops, stop => list.CustomTabOffsets.Add(stop));
            // What has the keys is marked or not by what the person used last.
            form.Controls.AddRange([new Button { Bounds = new Rectangle(405, 0, 10, 10) }, list]);
            form.Show();
            Application.DoEvents();
            using Bitmap shown = new(400, 300);
            list.DrawToBitmap(shown, new Rectangle(0, 0, 400, 300));
            Program.Tell($"{name}, a list with {how}", string.Join(' ', Enumerable.Range(0, Rows.Length).Select(list.GetItemRectangle).Select(at => Last(shown, at))));
            if (stops.Length > 0)
            {
                Program.Tell($"{name}, {how} told", string.Join(' ', ((int[][])[[], [32], stops, [-4, 8]]).Select(given =>
                {
                    fixed (int* each = given)
                    {
                        return SendMessageW(list.Handle, 0x192, given.Length, (nint)each);
                    }
                })));
            }
        }
    }

    /// <summary>How far into its own place the sign ends, which another face draws otherwise: every place told is one of the letter's and not of its ink.</summary>
    private static int inked;

    private static void Measure(nint font)
    {
        inked = 0;
        inked = int.Parse(On(font, (context, _) =>
        {
            Area area = new() { Right = 400, Bottom = 100 };
            DrawTextExW(context, "|", 1, &area, NoPrefix, null);
            return string.Empty;
        })[" at ".Length..], CultureInfo.InvariantCulture);
    }

    private static void Spaced()
    {
        using Font font = new("Segoe UI", 9);
        nint made = font.ToHfont();
        Measure(made);
        foreach ((string how, int[]? apart, uint align, uint options) in new (string, int[]?, uint, uint)[]
                 {
                     ("as they are", null, 0, 0), ("20 apart", [20, 20, 20, 20], 0, 0), ("each another", [5, 30, 12, 50], 0, 0), ("20 apart from the right", [20, 20, 20, 20], 2, 0), ("20 apart in the middle", [20, 20, 20, 20], 6, 0),
                     ("none", [0, 0, 0, 0], 0, 0), ("in pairs", [20, 0, 10, 3, 30, 0, 5, 1], 0, 0x2000),
                 })
        {
            Program.Tell($"letters {how}", On(made, (context, _) =>
            {
                SetTextAlign(context, align);
                fixed (int* given = apart)
                {
                    return $"{ExtTextOutW(context, 200, 0, options, null, "||||", 4, given)}";
                }
            }, all: true));
        }
        DeleteObject(made);
    }

    /// <summary>Draws in black on white, and tells what that answered and the last column anything stands in, or each that is followed by an empty one.</summary>
    private static string On(nint font, Func<nint, Bitmap, string> does, bool all = false)
    {
        using Bitmap page = new(400, 120);
        string answered;
        using (Graphics g = Graphics.FromImage(page))
        {
            g.Clear(Color.White);
            nint context = g.GetHdc();
            SelectObject(context, font);
            SetBkMode(context, 1);
            answered = does(context, page);
            g.ReleaseHdc(context);
        }
        return $"{answered} at {(all ? string.Join(',', Columns(page, new Rectangle(0, 0, 400, 120))) : Last(page, new Rectangle(0, 0, 400, 120)))}";
    }

    private static string Last(Bitmap page, Rectangle within) => Columns(page, within).LastOrDefault("none");

    private static IEnumerable<string> Columns(Bitmap page, Rectangle within)
    {
        const int Dark = 200;
        bool[] marked = [.. Enumerable.Range(0, page.Width).Select(x => Enumerable.Range(Math.Max(0, within.Top), Math.Min(within.Bottom, page.Height) - Math.Max(0, within.Top)).Any(y => page.GetPixel(x, y) is var at && Math.Min(at.R, Math.Min(at.G, at.B)) < Dark)), false];
        return Enumerable.Range(0, page.Width).Where(x => marked[x] && !marked[x + 1]).Select(x => $"{x - inked}");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Params
    {
        public uint Size;
        public int Tab, Left, Right;
        public uint Drawn;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Area
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int DrawTextExW(nint context, string text, int count, Area* area, uint format, Params* given);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int DrawTextW(nint context, string text, int count, Area* area, uint format);

    [DllImport("user32.dll")]
    private static extern nint SendMessageW(nint window, uint message, nint w, nint l);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern int ExtTextOutW(nint context, int x, int y, uint options, Area* area, string text, uint count, int* apart);

    [DllImport("gdi32.dll")]
    private static extern uint SetTextAlign(nint context, uint align);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint context, nint made);

    [DllImport("gdi32.dll")]
    private static extern int SetBkMode(nint context, int mode);

    [DllImport("gdi32.dll")]
    private static extern int DeleteObject(nint made);
}
