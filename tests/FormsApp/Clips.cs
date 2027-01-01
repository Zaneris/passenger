using System.Globalization;
using System.Text;

namespace FormsApp;

/// <summary>An order as an app of one's own copies it, in a format of its own name.</summary>
public sealed record Order(int Number, string Customer);

/// <summary>Rows as an app copies them for itself alone: an object no other program could be given.</summary>
public sealed class Rows
{
    public int Count { get; init; }
}

/// <summary>What the app copies and pastes besides text, pictures and files: rich text, HTML and formats of its own.</summary>
internal static class Clips
{
    private const string Own = "FormsApp drawing, 2nd", Sound = "a sound", OwnRows = "FormsApp rows";

    public static void Do(string[] asked)
    {
        switch (asked[1])
        {
            case "rich":
                using (RichTextBox box = new() { Text = "a bold word" })
                {
                    box.Select(2, 4);
                    box.SelectionFont = new Font(box.Font, FontStyle.Bold);
                    box.SelectAll();
                    box.Copy();
                }
                Program.Say("copied");
                break;
            case "rich-pasted-plain":
                using (RichTextBox box = new() { Text = "[]" })
                {
                    box.Select(1, 0);
                    box.Paste(DataFormats.GetFormat(DataFormats.Text));
                    box.Select(box.TextLength - 2, 1);
                    Program.Say($"clips pasted '{Written(box.Text)}' {(box.SelectionFont?.Bold == true ? "bold" : "plain")}");
                }
                break;
            case "grid":
                using (Form shown = new())
                using (DataGridView grid = new() { ColumnCount = 2, ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText })
                {
                    shown.Controls.Add(grid);
                    shown.CreateControl();
                    grid.CreateControl();
                    grid.Rows.Add("Größe", "42");
                    grid.SelectAll();
                    Clipboard.SetDataObject(grid.GetClipboardContent()!);
                }
                Program.Say("copied");
                break;
            case "own":
                DataObject own = new();
                own.SetText("an order");
                own.SetData(Own, new MemoryStream([1, 2, 3, 0]));
                own.SetDataAsJson(new Order(12, "Añez"));
                Clipboard.SetDataObject(own, copy: true);
                Program.Say("copied");
                break;
            case "rows":
                Clipboard.SetDataObject(new DataObject(OwnRows, new Rows { Count = 3 }));
                Program.Say("copied");
                break;
            case "narrow":
                DataObject narrow = new();
                narrow.SetData(DataFormats.Text, false, "Grüße");
                Clipboard.SetDataObject(narrow);
                Program.Say("copied");
                break;
            case "rows-said":
                Program.Say($"clips rows {(Clipboard.GetDataObject()?.GetData(OwnRows) as Rows)?.Count.ToString(CultureInfo.InvariantCulture) ?? "none"} text '{Written(Clipboard.GetText())}' in one byte a letter '{Written(Clipboard.GetText(TextDataFormat.Text))}'");
                break;
            case "sound":
                Clipboard.SetAudio(Encoding.ASCII.GetBytes(Sound));
                Program.Say("copied");
                break;
            case "said":
                string rich = Clipboard.GetText(TextDataFormat.Rtf), html = Clipboard.GetText(TextDataFormat.Html);
                Program.Say($"clips text '{Written(Clipboard.GetText())}' rich {(rich.StartsWith(@"{\rtf1", StringComparison.Ordinal) ? $"with{(rich.Contains(@"\b ", StringComparison.Ordinal) || rich.Contains(@"\b\", StringComparison.Ordinal) ? "" : "out")} bold" : "none")} html '{Written(Part(html))}'");
                break;
            case "own-said":
                using (Stream? drawing = Clipboard.TryGetData(Own, out MemoryStream? given) ? given : null)
                {
                    byte[] bytes = new byte[drawing?.Length ?? 0];
                    drawing?.ReadExactly(bytes);
                    Order? order = Clipboard.TryGetData(out Order? found) ? found : null;
                    using Stream? heard = Clipboard.GetAudioStream();
                    Program.Say($"clips own {Convert.ToHexString(bytes)} order {order?.Number.ToString(CultureInfo.InvariantCulture) ?? "none"} {order?.Customer} sound {heard is not null}");
                }
                break;
            default:
                Program.Say($"no such clip: {asked[1]}");
                break;
        }
    }

    private static string Written(string text) => text.Replace("\r", "\\r").Replace("\n", "\\n");

    /// <summary>What lies between the marks of the copied part, by the numbers the lines before the page give, as a program of Windows' reads it.</summary>
    private static string Part(string html)
    {
        byte[] all = Encoding.UTF8.GetBytes(html);
        return At("StartFragment:") is int from && At("EndFragment:") is int to && from <= to && to <= all.Length ? Encoding.UTF8.GetString(all[from..to]) : html;

        int? At(string line)
        {
            int found = html.IndexOf(line, StringComparison.Ordinal);
            return found >= 0 && int.TryParse(html.AsSpan(found + line.Length, 10), CultureInfo.InvariantCulture, out int at) ? at : null;
        }
    }
}
