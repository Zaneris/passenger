using System.Runtime.InteropServices;
using System.Text;

namespace Win32Asks;

/// <summary>What an app finds on the clipboard of what it put there itself, where other programs could take little or nothing of it: an object of its own, a text in one kind of letters alone, a sound
/// of no length. Asked on a window station of its own.</summary>
internal static unsafe partial class Copies
{
    private const uint Text = 1, OemText = 7, Wide = 13, Wave = 12;

    [LibraryImport("user32", SetLastError = true)] private static partial int OpenClipboard(nint window);
    [LibraryImport("user32", SetLastError = true)] private static partial int CloseClipboard();
    [LibraryImport("user32", SetLastError = true)] private static partial int EmptyClipboard();
    [LibraryImport("user32", SetLastError = true)] private static partial nint SetClipboardData(uint format, nint memory);
    [LibraryImport("user32", SetLastError = true)] private static partial nint GetClipboardData(uint format);
    [LibraryImport("user32", SetLastError = true)] private static partial uint EnumClipboardFormats(uint after);
    [LibraryImport("user32", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)] private static partial uint RegisterClipboardFormatW(string name);
    [LibraryImport("kernel32", SetLastError = true)] private static partial nint GlobalAlloc(uint flags, nuint size);
    [LibraryImport("kernel32", SetLastError = true)] private static partial nint GlobalReAlloc(nint memory, nuint size, uint flags);
    [LibraryImport("kernel32", SetLastError = true)] private static partial nint GlobalLock(nint memory);
    [LibraryImport("kernel32", SetLastError = true)] private static partial int GlobalUnlock(nint memory);
    [LibraryImport("kernel32", SetLastError = true)] private static partial nuint GlobalSize(nint memory);
    [LibraryImport("kernel32", SetLastError = true)] private static partial nint GlobalFree(nint memory);

    /// <summary>What no other program can be given, as it can't be written down.</summary>
    private sealed class Rows
    {
        public int Count { get; init; }
    }

    public static void Ask() => Typing.Apart(Asked);

    private static void Asked()
    {
        const string Own = "MyRows", Words = "Gr\u00FC\u00DFe \u20AC";
        Rows rows = new() { Count = 3 };
        DataObject Of(Action<DataObject> puts)
        {
            DataObject made = new();
            puts(made);
            return made;
        }
        foreach ((string what, Action puts) in new (string, Action)[]
        {
            ("an object of its own", () => Clipboard.SetDataObject(new DataObject(Own, rows))),
            ("the same said to be no copy", () => Clipboard.SetDataObject(new DataObject(Own, rows), copy: false)),
            ("the same, copied for good", () => Clipboard.SetDataObject(new DataObject(Own, rows), copy: true)),
            ("one with a text", () => Clipboard.SetDataObject(Of(made => { made.SetData(Own, rows); made.SetText(Words); }))),
            ("a data object with nothing in it", () => Clipboard.SetDataObject(new DataObject())),
            ("a text in the older letters", () => Clipboard.SetDataObject(Of(made => made.SetText(Words, TextDataFormat.Text)))),
            ("the same, copied", () => Clipboard.SetDataObject(Of(made => made.SetText(Words, TextDataFormat.Text)), copy: true)),
            ("a text in the older letters alone", () => Clipboard.SetDataObject(Of(made => made.SetData(DataFormats.Text, false, Words)))),
            ("a text in a console's letters alone", () => Clipboard.SetDataObject(Of(made => made.SetData(DataFormats.OemText, false, Words)))),
            ("a text", () => Clipboard.SetText(Words)),
            ("by hand, a text in the older letters", () => ByHand(Text, [0x47, 0x72, 0xFC, 0xDF, 0x65, 0])),
            ("by hand, a text in a console's letters", () => ByHand(OemText, [0x47, 0x72, 0x81, 0xE1, 0x65, 0])),
            ("by hand, a text in two bytes a letter", () => ByHand(Wide, Encoding.Unicode.GetBytes(Words + '\0'))),
            ("by hand, a format of its own", () => ByHand(RegisterClipboardFormatW(Own), [1, 2, 3])),
            ("a sound of no length", () => Clipboard.SetAudio(new MemoryStream())),
            ("a text there is none of, copied", () => Clipboard.SetDataObject(Of(made => made.SetData(DataFormats.UnicodeText, null)), copy: true)),
            ("a sound", () => Clipboard.SetAudio([1, 2, 3])),
            ("nothing any more", Clipboard.Clear),
        })
        {
            string answered = Saves.Tried(puts);
            IDataObject? there = Clipboard.GetDataObject();
            Program.Tell($"{what}, put there", answered);
            Program.Tell($"{what}: its formats", there is null ? "no object" : $"{string.Join(", ", there.GetFormats(false))}; with those made of it {string.Join(", ", there.GetFormats())}");
            Program.Tell($"{what}: what is there of it", $"own {(there?.GetData(Own) is { } back ? ReferenceEquals(back, rows) ? "the very object" : back is Stream ? "a stream" : back.GetType().Name : there?.GetDataPresent(Own) == true ? "said, and nothing given" : "none")}, a text {Clipboard.ContainsText()} {Clipboard.ContainsText(TextDataFormat.Text)} '{Clipboard.GetText()}' '{Clipboard.GetText(TextDataFormat.Text)}', by name {Clipboard.ContainsData(DataFormats.Text)} {Clipboard.ContainsData(DataFormats.OemText)}, a sound {Clipboard.ContainsAudio()} {Clipboard.GetAudioStream()?.Length.ToString() ?? "none"}");
            Program.Tell($"{what}: by hand", Raw());
        }
        Pasted();
        string said = string.Empty;
        Thread other = new(() => said = $"{Apartment(() => Clipboard.SetText("x"))} {Apartment(() => Clipboard.GetText())}");
        if (OperatingSystem.IsWindows())
        {
            other.SetApartmentState(ApartmentState.MTA);
        }
        other.Start();
        other.Join();
        Program.Tell("by a thread of no apartment", said);
        nint memory = GlobalAlloc(0x42, 1), at = GlobalLock(memory);
        GlobalUnlock(memory);
        bool leads = *(nint*)memory == at;
        nint longer = GlobalReAlloc(memory, 4000, 0x42);
        Program.Tell("memory that moves", $"its handle leads to it {leads}, made longer by the same handle {longer == memory}, which leads to it {*(nint*)longer == GlobalLock(longer)}, of {GlobalSize(longer)}");
        GlobalFree(longer);
        nint empty = GlobalAlloc(2, 0);
        Program.Tell("memory of no length", $"{empty != 0}, of {GlobalSize(empty)}, locked {GlobalLock(empty) != 0}");
    }

    private static string Apartment(Action does)
    {
        try
        {
            does();
            return "fine";
        }
        catch (ThreadStateException)
        {
            return "refused";
        }
    }

    /// <summary>A rich text box told which of what is there to paste, as apps do that paste without the looks.</summary>
    private static void Pasted()
    {
        using Form form = new();
        using RichTextBox box = new();
        form.Controls.Add(box);
        box.CreateControl();
        foreach ((string there, Action puts) in new (string, Action)[]
        {
            ("looks and a text", () =>
            {
                DataObject both = new();
                both.SetText("plain words");
                both.SetText(@"{\rtf1\ansi looks \b bold\b0}", TextDataFormat.Rtf);
                Clipboard.SetDataObject(both);
            }),
            ("a text alone", () => Clipboard.SetText("plain words")),
            ("nothing", Clipboard.Clear),
        })
        {
            puts();
            foreach (string name in new[] { DataFormats.Text, DataFormats.UnicodeText, DataFormats.OemText, DataFormats.Rtf, DataFormats.Html, DataFormats.Bitmap, "MyRows" })
            {
                box.Text = "[]";
                box.Select(1, 0);
                DataFormats.Format format = DataFormats.GetFormat(name);
                bool can = box.CanPaste(format);
                box.Paste(format);
                box.Select(box.TextLength - 2, 1);
                Program.Tell($"{there}, pasted into a rich box as {name}", $"{can}: '{box.Text}' {(box.SelectionFont?.Bold == true ? "bold" : "plain")} at its end, undone {box.CanUndo} {box.UndoActionName.Length > 0}");
            }
        }
    }

    private static void ByHand(uint format, byte[] bytes)
    {
        nint memory = GlobalAlloc(2, (nuint)bytes.Length);
        bytes.CopyTo(new Span<byte>((void*)GlobalLock(memory), bytes.Length));
        GlobalUnlock(memory);
        OpenClipboard(0);
        EmptyClipboard();
        SetClipboardData(format, memory);
        CloseClipboard();
    }

    /// <summary>The formats there by their numbers, one a program named by that, and the texts' bytes.</summary>
    private static string Raw()
    {
        const uint FirstNamed = 0xC000;
        OpenClipboard(0);
        List<string> told = [];
        for (uint format = EnumClipboardFormats(0); format != 0; format = EnumClipboardFormats(format))
        {
            nint memory = format is Text or OemText or Wide or Wave ? GetClipboardData(format) : 0;
            string called = format >= FirstNamed ? DataFormats.GetFormat((int)format).Name : $"{format}";
            if (called is "DataObject" or "Ole Private Data")
            {
                // OLE's own marks, by which it finds the object again.
                continue;
            }
            told.Add(called + (memory == 0 ? string.Empty : $" {Convert.ToHexString(new ReadOnlySpan<byte>((void*)GlobalLock(memory), (int)Math.Min(GlobalSize(memory), 16)))}"));
        }
        CloseClipboard();
        return told.Count == 0 ? "nothing" : string.Join(", ", told);
    }
}
