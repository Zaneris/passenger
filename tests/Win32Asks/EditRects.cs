using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>The rectangle a text box lays its text in (EM_GETRECT, EM_SETRECT, EM_SETRECTNP), by which programs give one of several lines a margin: what it says, where the letters stand and how the lines break then, what makes it
/// forget it, and what boxes of hardly any size say.</summary>
internal static unsafe class EditRects
{
    private const uint GetRect = 0xB2, SetRect = 0xB3, SetQuietly = 0xB4, SetMargins = 0xD3, PlaceOf = 0xD6, CharAt = 0xD7, LineCount = 0xBA, LineIndex = 0xBB;

    public static void Ask()
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = new Size(500, 400) };
        form.Show();
        foreach ((string kind, Func<TextBox> makes) in new (string, Func<TextBox>)[]
        {
            ("one line", () => new TextBox()), ("lines", () => new TextBox { Multiline = true }), ("lines with a bar", () => new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical }),
            ("lines with no edge", () => new TextBox { Multiline = true, BorderStyle = BorderStyle.None }), ("lines that don't wrap", () => new TextBox { Multiline = true, WordWrap = false }), ("lines in the middle", () => new TextBox { Multiline = true, TextAlign = HorizontalAlignment.Center }),
        })
        {
            foreach (uint message in new[] { SetRect, SetQuietly })
            {
                using TextBox box = makes();
                (box.Bounds, box.Text) = (new Rectangle(10, 10, 200, 100), "The first line of it is long enough to be broken\r\nsecond\r\nthird");
                form.Controls.Add(box);
                string called = $"{kind}{(message == SetQuietly ? " quietly" : string.Empty)}";
                Tell($"{called}: as made", box);
                Give(box, message, new RECT(20, 15, 150, 80));
                Tell($"{called}: given 20,15,150,80", box);
                Give(box, message, new RECT(-5, -5, 500, 500));
                Tell($"{called}: given more than there is", box);
                Give(box, message, new RECT(50, 40, 30, 20));
                Tell($"{called}: given one that is none", box);
                Give(box, message, new RECT(20, 15, 150, 80));
                box.Text = "Another that is long enough to be broken as well\r\nend";
                Tell($"{called}: another text", box);
                SendMessageW(box.Handle, SetMargins, 3, 10 | (15 << 16));
                Tell($"{called}: margins after", box);
                Give(box, message, new RECT(20, 15, 150, 80));
                box.Size = new Size(240, 120);
                Tell($"{called}: larger", box);
                Give(box, message, new RECT(20, 15, 150, 80));
                box.Font = new Font(box.Font.FontFamily, 14);
                Tell($"{called}: a larger font", box);
                SendMessageW(box.Handle, message, 0, 0);
                Tell($"{called}: given none", box);
                form.Controls.Remove(box);
            }
        }
        foreach (bool lines in new[] { false, true })
        {
            foreach ((int width, int height) in new[] { (0, 0), (20, 10), (50, 50) })
            {
                foreach (BorderStyle edge in new[] { BorderStyle.None, BorderStyle.FixedSingle, BorderStyle.Fixed3D })
                {
                    using TextBox box = new() { AutoSize = false, Multiline = lines, BorderStyle = edge, Size = new Size(width, height), Text = "text" };
                    form.Controls.Add(box);
                    string called = $"{(lines ? "lines" : "one line")} of {width},{height}, {edge}";
                    Tell(called, box.Handle);
                    box.Size = new Size(100, 60);
                    Tell($"{called}, sized 100,60", box.Handle);
                    form.Controls.Remove(box);
                }
            }
        }
        foreach (float points in new[] { 6f, 8, 9, 10, 12, 14, 20, 36 })
        {
            foreach (string family in new[] { "Segoe UI", "Courier New", "Times New Roman" })
            {
                using TextBox box = new() { Multiline = true, Size = new Size(200, 100), Font = new Font(family, points) };
                form.Controls.Add(box);
                Program.Tell($"lines in {family} {points}: margins", $"{SendMessageW(box.Handle, 0xD4, 0, 0):X}");
                form.Controls.Remove(box);
            }
        }
    }

    private static void Give(TextBox box, uint message, RECT given) => SendMessageW(box.Handle, message, 0, (nint)(&given));

    private static void Tell(string asked, nint edit)
    {
        RECT told, client;
        SendMessageW(edit, GetRect, 0, (nint)(&told));
        GetClientRect(edit, &client);
        Program.Tell(asked, $"{told} in {client}");
    }

    private static void Tell(string asked, TextBox box)
    {
        RECT told, client;
        nint edit = box.Handle;
        SendMessageW(edit, GetRect, 0, (nint)(&told));
        GetClientRect(edit, &client);
        int lines = (int)SendMessageW(edit, LineCount, 0, 0);
        string starts = string.Join(' ', Enumerable.Range(0, lines).Select(line => (int)SendMessageW(edit, LineIndex, line, 0)).Select(at => $"{at}@{Placed(SendMessageW(edit, PlaceOf, at, 0))}"));
        Program.Tell(asked, $"{told} in {client}, lines {starts}, at 30,30 {(ushort)SendMessageW(edit, CharAt, 0, 30 | (30 << 16))}, margins {SendMessageW(edit, 0xD4, 0, 0):X}");
    }

    private static string Placed(nint at) => at == -1 ? "none" : $"{(short)at},{(short)(at >> 16)}";
}
