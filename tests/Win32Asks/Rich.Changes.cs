using System.Text;

namespace Win32Asks;

/// <summary>What the rich text box takes back once its program changed the text in between, which letters it keeps in plain text and beside groups it passes over, and how the
/// paragraphs at a text's end stand.</summary>
internal static unsafe partial class Rich
{
    public static void AskChanges() => Asked(_ =>
    {
        TakenBack();
        Letters();
        Groups();
        Ends();
    });

    private static void TakenBack()
    {
        const uint ReplaceChosen = 0xC2;
        (string What, Action Does)[] changes =
        [
            ("a line put in above", () => { box.Select(0, 0); box.SelectedText = "HEADER\n"; }), ("the first letters taken out", () => { box.Select(0, 8); box.SelectedText = ""; }),
            ("all but a letter taken out", () => { box.Select(0, box.TextLength - 1); box.SelectedText = ""; }), ("a line appended", () => box.AppendText("\nappended")),
            ("a word made red", () => { box.Select(0, 3); box.SelectionColor = Color.Red; }), ("all of it set", () => box.Text = "set"), ("rich text put in above", () => { box.Select(0, 0); box.SelectedRtf = @"{\rtf1 RICH }"; }),
            ("a line put in above for good", () => { box.Select(0, 0); Silently("HEADER\n"); }), ("the first letters taken out for good", () => { box.Select(0, 8); Silently(""); }),
            ("all but a letter taken out for good", () => { box.Select(0, box.TextLength - 1); Silently(""); }), ("a line put in below for good", () => { box.Select(box.TextLength, 0); Silently("\nlast"); }),
        ];
        foreach ((string what, Action does) in changes)
        {
            Begun();
            Step($"typed, and {what}", does);
            Could($"what can be taken back after {what}");
            Step($"Control+Z after {what}", () => Typing.Key('Z', Control));
            Step($"again after {what}", () => Typing.Key('Z', Control));
            Step($"Control+Y after {what}", () => Typing.Key('Y', Control));
            Step($"typed on after {what}", () => Typing.Type("x"));
            Step($"Control+Z after that and {what}", () => Typing.Key('Z', Control));
            Begun();
            Typing.Key('Z', Control);
            does();
            Could($"what can be done again after {what}");
            Step($"Control+Y after one taken back and {what}", () => Typing.Key('Y', Control));
            Begun();
            box.Select(6, 5);
            Typing.Key('B', Control);
            does();
            Step($"Control+Z after a word made bold and {what}", () => Typing.Key('Z', Control));
            Runs($"how it looks after a word made bold and {what}");
        }

        static void Silently(string words)
        {
            fixed (char* given = words)
            {
                Native.SendMessageW(box.Handle, ReplaceChosen, 0, (nint)given);
            }
        }

        static void Begun()
        {
            box.Clear();
            box.ClearUndo();
            box.Focus();
            Typing.Type("hello world");
            Typing.Key(Enter);
            Typing.Type("second");
            Typing.Pump();
        }

        static void Could(string asked) => Program.Tell(asked, $"{(box.CanUndo ? box.UndoActionName : "nothing")} back, {(box.CanRedo ? box.RedoActionName : "nothing")} again");
    }

    private static void Letters()
    {
        string given = "\u20AC \u201Cquoted\u201D \u2013 \u2014 \u2026 \u0152 \u017D caf\u00E9 \u4F60 \u0416 |";
        Step("letters beyond the first 256", () => box.Text = given);
        using MemoryStream written = new();
        box.SaveFile(written, RichTextBoxStreamType.PlainText);
        Program.Tell("their bytes as plain text", Convert.ToHexString(written.ToArray()));
        foreach ((string what, byte[] bytes) in new (string, byte[])[]
                 {
                     ("bytes of Windows-1252", [0x80, 0x20, 0x93, 0x71, 0x94, 0x20, 0x96, 0x85, 0x8C, 0x8E, 0xE9, 0x81, 0x9D]), ("UTF-8 with its mark", [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("caf\u00E9 \u20AC")]),
                     ("UTF-8 without one", Encoding.UTF8.GetBytes("caf\u00E9 \u20AC")),
                 })
        {
            using MemoryStream read = new(bytes);
            Step($"{what} read as plain text", () => box.LoadFile(read, RichTextBoxStreamType.PlainText));
            Program.Tell($"{what}, the letters", string.Join(' ', box.Text.Select(each => $"{(int)each:X}")));
        }
        box.Clear();
    }

    private static void Groups()
    {
        foreach ((string what, string rich) in new[]
                 {
                     ("a bookmark", @"{\rtf1\ansi caf\'e9{\*\bkmkstart here}{\*\bkmkend here} on}"), ("a header", @"{\rtf1\ansi caf\'e9{\header above\par} on}"), ("a picture of nothing", @"{\rtf1\ansi caf\'e9{\pict\wmetafile8 } on}"),
                     ("a bold word", @"{\rtf1\ansi caf\'e9{\b bold\'e9} on}"), ("a footnote", @"{\rtf1\ansi caf\'e9{\footnote below} on}"), ("a footnote Word marks", @"{\rtf1\ansi caf\'e9{\super\chftn{\footnote\pard\plain {\super\chftn} below}} on}"),
                     ("a passed-over word ending in one", @"{\rtf1\ansi one{\*\unheard caf\'e9}two\'e9}"), ("a field", @"{\rtf1\ansi caf\'e9{\field{\*\fldinst HYPERLINK ""https://example.com""}{\fldrslt shown\'e9}} on}"),
                     ("a comment", @"{\rtf1\ansi caf\'e9{\*\annotation said} on}"), ("a footer", @"{\rtf1\ansi caf\'e9{\footer below\par} on}"),
                 })
        {
            Step($"{what} beside a letter", () => box.Rtf = rich);
        }
        box.Clear();
    }

    private static void Ends()
    {
        foreach ((string what, string rich) in new[]
                 {
                     ("a bullet last", @"{\rtf1\ansi Items:\par\par{\pntext\f0\'B7\tab}{\*\pn\pnlvlblt\pnf0\pnindent0{\pntxtb\'B7}}\fi-200\li200 last\par}"), ("the middle last", @"{\rtf1\ansi Items:\par\par\pard\qc last\par}"),
                     ("the middle last without an end", @"{\rtf1\ansi Items:\par\par\pard\qc last}"), ("an empty one in the middle last", @"{\rtf1\ansi Items:\par\pard\qc\par\pard last\par}"),
                     ("two empty ones last", @"{\rtf1\ansi Items:\par\pard\qc last\par\par\pard\par}"), ("only an end", @"{\rtf1\ansi\qc\par}"),
                 })
        {
            Step($"{what}", () => box.Rtf = rich);
            List<string> stands = [];
            for (int i = 0; i <= box.TextLength; i++)
            {
                if (i == 0 || box.Text[i - 1] == '\n')
                {
                    box.Select(i, 0);
                    stands.Add($"{i}:{box.SelectionAlignment}{(box.SelectionBullet ? " bullet" : "")}");
                }
            }
            Program.Tell($"{what}, how each paragraph stands", string.Join(' ', stands));
        }
    }
}
