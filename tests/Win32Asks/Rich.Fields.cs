namespace Win32Asks;

/// <summary>What the rich text box makes of the fields of a rich text, a link's address under other words above all: what its text holds and what of it shows, which characters
/// are chosen and pressed, what the program hears, and what is written back.</summary>
internal static unsafe partial class Rich
{
    public static void AskFields() => Asked(_ =>
    {
        foreach ((string what, string field) in new[]
                 {
                     ("a link", @"{\field{\*\fldinst HYPERLINK ""https://example.com/a""}{\fldrslt our page}}"), ("a link in Word's way", @"{\field{\*\fldinst {\rtlch HYPERLINK ""https://example.com/b"" }}{\fldrslt {\ul\cf1 our page}}}"),
                     ("a link without quotes", @"{\field{\*\fldinst HYPERLINK https://example.com/c}{\fldrslt our page}}"), ("a link to write to", @"{\field{\*\fldinst HYPERLINK ""mailto:a@example.com""}{\fldrslt write}}"),
                     ("a link said twice", @"{\field{\*\fldinst HYPERLINK ""https://example.com/d""}{\fldrslt https://example.com/d}}"), ("a link to a place", @"{\field{\*\fldinst HYPERLINK \\l ""there""}{\fldrslt there}}"),
                     ("a link with no words", @"{\field{\*\fldinst HYPERLINK ""https://example.com/e""}{\fldrslt }}"), ("a page's number", @"{\field{\*\fldinst PAGE}{\fldrslt 7}}"),
                     ("a date", @"{\field{\*\fldinst DATE \\@ ""d MMMM yyyy""}{\fldrslt 1 May 2026}}"), ("one never worked out", @"{\field{\*\fldinst AUTHOR}}"), ("a field of words", @"{\field\fldedit{\*\fldinst QUOTE ""said""}{\fldrslt said}}"),
                     ("hidden words", @"{\v unseen}"), ("words marked as a link", @"{\v\*\unheard no}{\ul underlined}"),
                 })
        {
            box.Clear();
            Step($"{what} read", () => box.Rtf = @"{\rtf1\ansi{\colortbl;\red0\green0\blue255;}see " + field + " now}");
            Program.Tell($"{what}, as it shows", string.Join(' ', Places()));
            Program.Tell($"{what}, its words' looks", Looked());
            Program.Tell($"written back: {what}", Shown(Body(box.Rtf ?? "none")));
            int shown = box.Text.IndexOf(" now", StringComparison.Ordinal) - 2;
            Step($"{what}, pressed", () => { Point at = box.GetPositionFromCharIndex(shown); Press(at.X + 2, at.Y + 5); });
            Step($"{what}, Right from before it", () => { box.Select(3, 0); Typing.Key(Right); Typing.Key(Right); Typing.Key(Right); });
            Step($"{what}, and Shift+End", () => Typing.Key(End, Shift));
            Program.Tell($"chosen, as rich text: {what}", Shown(box.SelectedRtf.Length > 0 ? Body(box.SelectedRtf) : "none"));
            Step($"{what}, Backspace behind it", () => { box.Select(box.Text.IndexOf(" now", StringComparison.Ordinal), 0); Typing.Key(Back); });
            Step($"{what}, a letter typed in it", () => { box.Select(Math.Max(0, box.Text.IndexOf(" now", StringComparison.Ordinal) - 1), 0); Typing.Type("x"); });
            Program.Tell($"{what}, found", $"{box.Find("HYPERLINK")} {box.Find("example")} {box.Find("now")} of {box.TextLength}");
        }
    });

    /// <summary>Where each run of characters stands across, those with no room of their own together.</summary>
    private static IEnumerable<string> Places()
    {
        int from = 0, last = int.MinValue;
        for (int i = 0; i <= box.TextLength; i++)
        {
            int at = i < box.TextLength ? box.GetPositionFromCharIndex(i).X : int.MaxValue;
            if (at != last && i - from > 1)
            {
                yield return $"{from}-{i - 1} take no room";
            }
            (from, last) = at != last ? (i, at) : (from, last);
        }
    }

    /// <summary>Which characters are a link, hidden or protected (CHARFORMAT2's effects), run by run.</summary>
    private static string Looked()
    {
        const uint GetLook = 0x43A, OfChoice = 1, Underlined = 0x4, Protected = 0x10, Link = 0x20, Hidden = 0x100;
        const int Size = 116;
        List<string> runs = [];
        string before = string.Empty;
        byte* look = stackalloc byte[Size];
        (int start, int length) = (box.SelectionStart, box.SelectionLength);
        for (int i = 0; i < box.TextLength; i++)
        {
            box.Select(i, 1);
            new Span<byte>(look, Size).Clear();
            *(uint*)look = Size;
            Native.SendMessageW(box.Handle, GetLook, (nint)OfChoice, (nint)look);
            uint effects = *(uint*)(look + 8);
            string now = $"{((effects & Link) != 0 ? "link " : "")}{((effects & Hidden) != 0 ? "hidden " : "")}{((effects & Protected) != 0 ? "protected " : "")}{((effects & Underlined) != 0 ? "underlined" : "")}".Trim();
            if (now != before || i == 0)
            {
                runs.Add($"{i}:{(now.Length == 0 ? "plain" : now)}");
            }
            before = now;
        }
        box.Select(start, length);
        return string.Join(' ', runs);
    }

    /// <summary>What of a rich text comes after its tables.</summary>
    private static string Body(string rich) => rich.LastIndexOf("\\uc1", StringComparison.Ordinal) is > 0 and int at ? rich[at..] : rich;
}
