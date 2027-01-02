namespace Win32Asks;

/// <summary>What rich text makes of each way a line may end in what it is given: as all of its text, typed in place of what is chosen, behind it, and read from a file of plain text.</summary>
internal static class RichBreaks
{
    private static readonly string[] Texts =
    [
        "a\r\r\nb", "a\r\r\n", "\r\r\nb", "\r\r\n", "a\r\r\n\r\r\nb", "a\r\r\r\nb", "a\r\r\r\n", "a\r\n\r\r\nb", "a\r\r\n\nb", "a\r\r\n\rb", "a\n\r\nb", "a\n\rb", "a\r\rb", "a\r\n\nb", "a \r\r\n b", "a\r\n", "a\vb", "a\fb", "a\u0085b", "a\u2028b", "a\u2029b", "a\0b",
    ];

    public static void Ask()
    {
        using Form form = new() { ClientSize = new Size(300, 200) };
        form.Show();
        using RichTextBox box = new() { Size = new Size(280, 180) };
        form.Controls.Add(box);
        foreach (string text in Texts)
        {
            box.Text = text;
            Tell("as its text", text, box);
            (box.Text, box.SelectionStart) = ("xy", 1);
            box.SelectedText = text;
            Tell("in place of nothing in xy", text, box);
            box.Text = "xy";
            box.AppendText(text);
            Tell("behind xy", text, box);
            using MemoryStream file = new(System.Text.Encoding.Unicode.GetBytes(text));
            box.LoadFile(file, RichTextBoxStreamType.UnicodePlainText);
            Tell("from a file", text, box);
        }
    }

    private static void Tell(string way, string text, RichTextBox box) =>
        Program.Tell($"{way}: {Shown(text)}", $"{Shown(box.Text)} of {box.TextLength}, lines {string.Join('|', box.Lines.Select(Shown))}, last on {box.GetLineFromCharIndex(box.TextLength)}, chosen {box.SelectionStart}+{box.SelectionLength}");

    private static string Shown(string text) => string.Concat(text.Select(each => each switch { '\r' => "<r>", '\n' => "<n>", < ' ' or > '~' => $"<{(int)each:X}>", _ => each.ToString() }));
}
