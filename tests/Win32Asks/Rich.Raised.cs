using System.Globalization;

namespace Win32Asks;

/// <summary>What the rich text box makes of letters above and below the line: of each of the ways a rich text says so and a program does, where they stand and how large, and what is written of
/// them and comes of that read again.</summary>
internal static unsafe partial class Rich
{
    private const uint Subscript = 0x10000, Superscript = 0x20000;

    public static void AskRaised() => Asked(_ =>
    {
        foreach ((string what, string marks) in new[]
                 {
                     ("raised by 3 points", @"a{\up6 b}c"), ("lowered by 2", @"a{\dn4 b}c"), ("raised by no number", @"a{\up b}c"), ("lowered by no number", @"a{\dn b}c"), ("raised and back", @"a\up6 b\up0 c"), ("raised and lowered", @"a\up6 b\dn6 c\dn0 d"),
                     ("superscript", @"a{\super b}c"), ("subscript", @"a{\sub b}c"), ("superscript and back", @"a\super b\nosupersub c"), ("superscript turned off", @"a\super b\super0 c"), ("superscript and plain", @"a\super b\plain c"),
                     ("larger, bold and plain", @"\fs30 a\b b\plain c"), ("raised superscript", @"a{\super\up6 b}c"), ("superscript then subscript", @"a{\super b\sub c}d"), ("raised and larger", @"a{\up10\fs40 b}c"), ("raised bold", @"a{\up6\b b}c"),
                 })
        {
            box.Clear();
            box.Rtf = @"{\rtf1\ansi{\fonttbl{\f0 Segoe UI;}}\f0\fs24 " + marks + "}";
            Told(what);
        }
        foreach ((string what, Action does) in new (string, Action)[]
                 {
                     ("raised by the program", () => { box.Select(1, 1); box.SelectionCharOffset = 7; }), ("lowered by it", () => { box.Select(1, 1); box.SelectionCharOffset = -5; }),
                     ("raised far", () => { box.Select(1, 1); box.SelectionCharOffset = 60; }), ("made superscript by it", () => { box.Select(1, 1); Mark(Superscript, Superscript); }), ("made subscript", () => { box.Select(1, 1); Mark(Subscript, Subscript); }),
                     ("made superscript and given back", () => { box.Select(1, 1); Mark(Superscript, Superscript); Mark(Superscript, 0); }), ("raised, then made superscript", () => { box.Select(1, 1); box.SelectionCharOffset = 7; Mark(Superscript, Superscript); }),
                 })
        {
            box.Clear();
            box.Rtf = @"{\rtf1\ansi{\fonttbl{\f0 Segoe UI;}}\f0\fs24 abc}";
            does();
            Told(what);
        }
    });

    private static void Told(string what)
    {
        string body = Body(box.Rtf ?? "none");
        Program.Tell(what, Raised());
        Program.Tell($"written back: {what}", Shown(body));
        box.Select(1, 1);
        Program.Tell($"chosen, as rich text: {what}", Shown(Body(box.SelectedRtf)));
        box.Rtf = box.Rtf;
        Program.Tell($"{what}, read again", Raised());
    }

    private static void Mark(uint mask, uint effects)
    {
        const int Size = 116;
        byte* look = stackalloc byte[Size];
        new Span<byte>(look, Size).Clear();
        (*(uint*)look, *(uint*)(look + 4), *(uint*)(look + 8)) = (Size, mask, effects);
        Native.SendMessageW(box.Handle, 0x444, 1, (nint)look);
    }

    /// <summary>Each letter with how far up it is set, its size, its marks, and how wide it is.</summary>
    private static string Raised()
    {
        const int Size = 116;
        List<string> letters = [];
        byte* look = stackalloc byte[Size];
        for (int i = 0; i < box.TextLength; i++)
        {
            box.Select(i, 1);
            new Span<byte>(look, Size).Clear();
            *(uint*)look = Size;
            Native.SendMessageW(box.Handle, 0x43A, 1, (nint)look);
            uint effects = *(uint*)(look + 8);
            letters.Add(string.Create(CultureInfo.InvariantCulture, $"{box.Text[i]} up {*(int*)(look + 16)} size {*(int*)(look + 12)}{((effects & Superscript) != 0 ? " super" : "")}{((effects & Subscript) != 0 ? " sub" : "")} offset {box.SelectionCharOffset} wide {box.GetPositionFromCharIndex(i + 1).X - box.GetPositionFromCharIndex(i).X}"));
        }
        return string.Join("; ", letters);
    }
}
