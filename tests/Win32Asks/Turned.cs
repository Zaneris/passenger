using System.Globalization;
using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>What PatBlt turns over by a brush (PATINVERT), once and twice, as a splitter's bar is drawn while it is dragged and taken away again; and which of a window GetDCEx lets a
/// program draw on, as that bar lies over the panels beside it.</summary>
internal static class Turned
{
    private const uint Invert = 0x5A0049;

    public static void Ask()
    {
        // Every other pixel of each row, as Windows Forms makes its own.
        ushort[] grid = [0x5555, 0xAAAA, 0x5555, 0xAAAA, 0x5555, 0xAAAA, 0x5555, 0xAAAA];
        nint half = CreateBitmap(8, 8, 1, 1, grid), pattern = CreatePatternBrush(half);
        foreach ((string name, nint brush, uint text, uint back) in new[]
        {
            ("a pattern", pattern, 0u, 0xFFFFFFu), ("a pattern in red and blue", pattern, 0xFFu, 0xFF0000u), ("black", CreateSolidBrush(0), 0u, 0xFFFFFFu), ("white", CreateSolidBrush(0xFFFFFF), 0u, 0xFFFFFFu),
            ("red", CreateSolidBrush(0xFF), 0u, 0xFFFFFFu), ("none", GetStockObject(5), 0u, 0xFFFFFFu),
        })
        {
            using Bitmap page = new(16, 4);
            using Graphics g = Graphics.FromImage(page);
            nint context = g.GetHdc(), ground = CreateSolidBrush(0x996633), before = SelectObject(context, ground);
            PatBlt(context, 0, 0, page.Width, page.Height, 0xF00021);
            SelectObject(context, brush);
            SetTextColor(context, text);
            SetBkColor(context, back);
            string Row(int y) => string.Join(' ', Enumerable.Range(0, 10).Select(x => GetPixel(context, x, y).ToString("X6", CultureInfo.InvariantCulture)));
            int answered = PatBlt(context, 1, 0, 8, 3, Invert);
            Program.Tell($"turned by {name}", $"{answered}: {Row(0)} | {Row(1)} | {Row(3)}");
            PatBlt(context, 1, 0, 8, 3, Invert);
            Program.Tell($"turned by {name} twice", $"{Row(0)} | {Row(1)}");
            PatBlt(context, 1, 0, 8, 3, 0xF00021);
            Program.Tell($"filled with {name}", $"{Row(0)} | {Row(1)}");
            SelectObject(context, before);
            g.ReleaseHdc(context);
        }
        Over();
    }

    private static void Over()
    {
        const uint Cache = 0x2, Without = 0x8, Locked = 0x400, ByStyle = 0x10000, Apart = 0x10;
        using Form form = new() { Text = "Turned", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(200, 120), TopMost = true };
        SplitContainer parts = new() { Bounds = new Rectangle(10, 10, 160, 80), SplitterDistance = 70 };
        form.Controls.Add(parts);
        form.Show();
        Application.DoEvents();
        foreach ((string name, uint flags) in new[] { ("as a splitter does", Cache | Locked), ("but its children", Cache | Without), ("by its style", ByStyle), ("but what is beside it", Cache | Apart), ("no more", Cache) })
        {
            nint context = GetDCEx(parts.Handle, 0, flags);
            // Outside what it may draw on there is no pixel.
            Program.Tell($"drawn on {name}", string.Join(' ', new[] { 20, 71, 120 }.Select(x => GetPixel(context, x, 40) == uint.MaxValue ? "none" : "there")));
            ReleaseDC(parts.Handle, context);
        }
        Dragged(form, parts);
    }

    /// <summary>How much of each column changes as the bar between two panels is dragged, and that it is as before once Escape gives it up.</summary>
    private static void Dragged(Form form, SplitContainer parts)
    {
        const int Down = 0x2, Up = 0x4, By = 30;
        form.Activate();
        uint[][] Seen()
        {
            nint context = GetDCEx(parts.Handle, 0, 0x402);
            uint[][] seen = [.. Enumerable.Range(0, parts.Width).Select(x => Enumerable.Range(0, parts.Height).Select(y => GetPixel(context, x, y)).ToArray())];
            ReleaseDC(parts.Handle, context);
            return seen;
        }
        Typing.MoveOver(parts.Handle, parts.SplitterRectangle.X + 1, 40);
        Typing.Pump();
        uint[][] before = Seen();
        string Changed() => string.Join(' ', Seen().Select((column, x) => (Count: column.Zip(before[x]).Count(each => each.First != each.Second), x)).Where(each => each.Count > 0).Select(each => $"{each.x}:{each.Count}"));
        Typing.Button(Down);
        Typing.Pump();
        Typing.MoveOver(parts.Handle, parts.SplitterRectangle.X + 1 + By, 40);
        Typing.Pump();
        Program.Tell($"a bar at {parts.SplitterDistance} of {parts.SplitterWidth} dragged by {By}", Changed());
        Typing.MoveOver(parts.Handle, parts.SplitterRectangle.X + 1 - By, 40);
        Typing.Pump();
        Program.Tell("and back past where it was", Changed());
        Typing.Key(27);
        Typing.Pump();
        Program.Tell("given up by Escape", Changed() is { Length: > 0 } left ? left : "as before");
        Typing.Button(Up);
        Typing.Pump();
    }

    [DllImport("gdi32.dll")]
    private static extern nint CreateBitmap(int width, int height, uint planes, uint bits, ushort[] data);

    [DllImport("gdi32.dll")]
    private static extern nint CreatePatternBrush(nint bitmap);

    [DllImport("gdi32.dll")]
    private static extern nint CreateSolidBrush(uint color);

    [DllImport("gdi32.dll")]
    private static extern nint GetStockObject(int which);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint context, nint made);

    [DllImport("gdi32.dll")]
    private static extern uint SetTextColor(nint context, uint color);

    [DllImport("gdi32.dll")]
    private static extern uint SetBkColor(nint context, uint color);

    [DllImport("gdi32.dll")]
    private static extern uint GetPixel(nint context, int x, int y);

    [DllImport("gdi32.dll")]
    private static extern int PatBlt(nint context, int x, int y, int width, int height, uint operation);

    [DllImport("user32.dll")]
    private static extern nint GetDCEx(nint window, nint region, uint flags);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint context);
}
