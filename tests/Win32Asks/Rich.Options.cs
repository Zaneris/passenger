using System.Globalization;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What the rich text box keeps of how it is set up: how large it shows its text, its options and its language's, how far in its paragraphs may stand, how long its text may be, and what its
/// answers count.</summary>
internal static unsafe partial class Rich
{
    private const uint GetZoom = 0x4E0, SetZoom = 0x4E1;

    public static void AskOptions() => Asked(_ =>
    {
        Zoomed();
        Optioned();
        Indented();
        IndentedAsForms();
        ZoomedIn();
        Tabbed();
        Measured();
        Sought();
        Lined();
    });

    private static nint Send(uint message, nint w, nint l) => SendMessageW(box.Handle, message, w, l);

    private static string ZoomNow()
    {
        int over, under;
        nint told = Send(GetZoom, (nint)(&over), (nint)(&under));
        return $"{over}/{under} ({told})";
    }

    private static void Zoomed()
    {
        const int Wheel = 0x20A, WithControl = 8, Turn = 120;
        box.Text = "one two three four five six seven eight nine ten eleven twelve\nlast";
        Program.Tell("zoom at first", ZoomNow());
        foreach ((int over, int under) in new[] { (1, 2), (2, 1), (5, 4), (3, 2), (63, 1), (64, 1), (65, 1), (1, 63), (1, 64), (1, 65), (0, 1), (1, 0), (-1, 2), (1000, 999), (0, 0) })
        {
            Program.Tell($"zoom set to {over}/{under}", $"{Send(SetZoom, over, under)}, then {ZoomNow()}");
        }
        foreach ((int over, int under) in new[] { (1, 1), (1, 2), (3, 4), (5, 4), (3, 2), (2, 1), (4, 1) })
        {
            Send(SetZoom, over, under);
            box.Update();
            Program.Tell($"where the letters stand at {over}/{under}", $"{string.Join(' ', new[] { 0, 4, 20, 40, box.TextLength - 2 }.Select(at => $"{box.GetPositionFromCharIndex(at).X},{box.GetPositionFromCharIndex(at).Y}"))}, lines {box.GetLineFromCharIndex(box.TextLength) + 1}, font {FontOf(box.SelectionFont)}");
        }
        box.Text = "another";
        Program.Tell("zoom after another text", ZoomNow());
        box.Rtf = @"{\rtf1 rich}";
        Program.Tell("zoom after rich text", ZoomNow());
        Send(SetZoom, 0, 0);
        int turned = 0;
        foreach (int turns in new[] { 1, 1, -1, -1, -1, 3 })
        {
            Send(Wheel, (nint)((uint)(turns * Turn) << 16 | WithControl), 0);
            Program.Tell($"zoom after the wheel with Control, {++turned}. by {turns}", ZoomNow());
        }
        Send(SetZoom, 0, 0);
        foreach (float factor in new[] { 0.2f, 0.7f, 1.1f, 1.25f, 2f, 2.5f, 33.3f, 63.9f, 1f })
        {
            box.ZoomFactor = factor;
            Program.Tell($"zoom factor {factor.ToString(CultureInfo.InvariantCulture)}", $"{box.ZoomFactor.ToString(CultureInfo.InvariantCulture)} as {ZoomNow()}");
        }
        Send(SetZoom, 0, 0);
    }

    private static void Optioned()
    {
        const uint GetOptions = 0x44E, SetOptions = 0x44D, GetLanguage = 0x479, SetLanguage = 0x478, DetectsLinks = 0x45C, Detect = 0x45B, GetLimit = 0xD5, Limit = 0x435, EditLimit = 0xC5, GetMargins = 0xD4;
        Program.Tell("options at first", $"{Send(GetOptions, 0, 0):X}");
        int step = 0;
        foreach ((string what, int does, int value) in new[] { ("set as", 1, 0x41), ("added to", 2, 0x1000000), ("kept of", 3, 0x40), ("turned over in", 4, 0x1), ("set as", 1, 0), ("added to", 2, 0x2000), ("set as", 1, 0x7FFFFFFF), ("set as", 1, 0x40) })
        {
            Program.Tell($"{++step}. {value:X} {what} the options", $"{Send(SetOptions, does, value):X}, then {Send(GetOptions, 0, 0):X}");
        }
        box.ReadOnly = true;
        Program.Tell("options where it is only to be read", $"{Send(GetOptions, 0, 0):X}");
        box.ReadOnly = false;
        Program.Tell("its language's at first", $"{Send(GetLanguage, 0, 0):X}");
        foreach (int value in new[] { 0, 1, 2, 4, 8, 16, 32, 128, 0x96, -1, 0x82 })
        {
            Program.Tell($"its language's set to {value:X}", $"{Send(SetLanguage, 0, value)}, then {Send(GetLanguage, 0, 0):X}");
        }
        foreach (int value in new[] { 1, 0, 2, 4 })
        {
            Program.Tell($"links looked for by {value}", $"{Send(Detect, value, 0)}, then {Send(DetectsLinks, 0, 0)}");
        }
        foreach ((uint message, nint w, nint l) in new (uint, nint, nint)[] { (Limit, 0, 0), (Limit, 0, 100), (EditLimit, 0, 0), (EditLimit, 50, 0), (Limit, 0, int.MaxValue) })
        {
            Program.Tell($"at most {(message == Limit ? l : w)} letters by {message:X}", $"{Send(message, w, l)}, then {Send(GetLimit, 0, 0)}");
        }
        Program.Tell("its margins", $"{Send(GetMargins, 0, 0):X}");
        foreach ((string what, Control one) in new (string, Control)[] { ("an edit box", new TextBox()), ("one of several lines", new TextBox { Multiline = true }) })
        {
            using (one)
            {
                one.Font = new Font("Segoe UI", 9);
                Program.Tell($"the margins of {what}", $"{SendMessageW(one.Handle, GetMargins, 0, 0):X}");
                foreach (int most in new[] { 0, 100, int.MaxValue })
                {
                    SendMessageW(one.Handle, EditLimit, most, 0);
                    Program.Tell($"at most {most} letters in {what}", $"{SendMessageW(one.Handle, GetLimit, 0, 0)}");
                }
            }
        }
    }

    private static void Indented()
    {
        const int StartMask = 1, EndMask = 2, OffsetMask = 4, FieldStart = 3, FieldEnd = 4, FieldOffset = 5, Size = 188;
        const uint Get = 0x43D, Set = 0x447;
        int* format = stackalloc int[Size / sizeof(int)];
        box.Text = "one\ntwo";
        box.SelectAll();
        foreach ((string what, int mask, int field) in new[] { ("start", StartMask, FieldStart), ("right", EndMask, FieldEnd), ("hanging", OffsetMask, FieldOffset) })
        {
            foreach (int twips in new[] { 0, 15, 30000, 31680, 31681, 32767, 32768, 65536, 100000, 1000000, 7864320, 7864321, 100000000, int.MaxValue, -1, -15, -150, -32768, int.MinValue })
            {
                foreach (int given in new[] { 150, twips })
                {
                    new Span<byte>(format, Size).Clear();
                    (format[0], format[1], format[field]) = (Size, mask, given);
                    Send(Set, 0, (nint)format);
                }
                format[0] = Size;
                Send(Get, 0, (nint)format);
                Program.Tell($"a {what} indent of {twips} twips after one of 150", $"{format[field]}");
            }
            new Span<byte>(format, Size).Clear();
            (format[0], format[1]) = (Size, mask);
            Send(Set, 0, (nint)format);
        }
        foreach ((int start, int hanging) in new[] { (300, -150), (300, -300), (300, -450), (0, -15), (150, 450) })
        {
            new Span<byte>(format, Size).Clear();
            (format[0], format[1], format[FieldStart], format[FieldOffset]) = (Size, StartMask | OffsetMask, start, hanging);
            Send(Set, 0, (nint)format);
            format[0] = Size;
            Send(Get, 0, (nint)format);
            Program.Tell($"a start of {start} and a hanging indent of {hanging} together", $"{format[FieldStart]} and {format[FieldOffset]}");
        }
    }

    /// <summary>As Windows Forms asks it, in the shorter of the two shapes, and how far each may go.</summary>
    private static void IndentedAsForms()
    {
        const int StartMask = 1, EndMask = 2, OffsetMask = 4, Short = 156, Size = 188;
        const uint Get = 0x43D, Set = 0x447;
        int* format = stackalloc int[Size / sizeof(int)];
        foreach ((string what, int mask, int field) in new[] { ("start", StartMask, 3), ("right", EndMask, 4), ("hanging", OffsetMask, 5) })
        {
            foreach (int size in new[] { Short, Size })
            {
                foreach (int before in new[] { 0, 150 })
                {
                    Program.Tell($"a {what} indent of -15 twips after one of {before} by {size} bytes", $"{Kept(size, mask, field, before, -15)}");
                }
                (int taken, int refused) = (7864321, 100000000);
                while (refused - taken > 1)
                {
                    int tried = taken + ((refused - taken) / 2);
                    (taken, refused) = Kept(size, mask, field, 150, tried) == tried ? (tried, refused) : (taken, tried);
                }
                Program.Tell($"the largest {what} indent by {size} bytes", $"{taken}");
                (taken, refused) = (-32768, int.MinValue / 2);
                while (taken - refused > 1)
                {
                    int tried = taken - ((taken - refused) / 2);
                    (taken, refused) = Kept(size, mask, field, 150, tried) == tried ? (tried, refused) : (taken, tried);
                }
                Program.Tell($"the least {what} indent by {size} bytes", $"{taken}");
                Kept(size, mask, field, 0, 0);
            }
        }

        int Kept(int size, int mask, int field, int before, int twips)
        {
            foreach (int given in new[] { before, twips })
            {
                new Span<byte>(format, Size).Clear();
                (format[0], format[1], format[field]) = (size, mask, given);
                Send(Set, 0, (nint)format);
            }
            format[0] = size;
            Send(Get, 0, (nint)format);
            return format[field];
        }
    }

    /// <summary>How far in the text stands where it is shown larger, and how far the wheel goes.</summary>
    private static void ZoomedIn()
    {
        const int Wheel = 0x20A, WithControl = 8, Turn = 120;
        box.Text = "start\na\tb\tc\nbullet\nlast of all that wraps around in here";
        box.Select(0, 1);
        box.SelectionIndent = 20;
        box.Select(6, 1);
        box.SelectionTabs = [30];
        box.Select(12, 1);
        box.SelectionBullet = true;
        box.Select(20, 1);
        (box.SelectionRightIndent, box.SelectionHangingIndent) = (30, 10);
        foreach ((int over, int under) in new[] { (0, 0), (1, 2), (3, 2), (2, 1), (3, 1) })
        {
            Send(SetZoom, over, under);
            box.Update();
            Program.Tell($"where indented letters stand at {over}/{under}", string.Join(' ', new[] { 0, 6, 8, 10, 12, 19, 30, 44 }.Select(at => $"{box.GetPositionFromCharIndex(at).X},{box.GetPositionFromCharIndex(at).Y}")));
        }
        foreach ((int over, int under, int turns) in new[] { (3, 2, 1), (1, 2, -1), (2, 1, 40), (1, 1, -40), (1000, 999, 1), (63, 1, 1), (1, 63, -1), (1, 63, 1) })
        {
            Send(SetZoom, over, under);
            Send(Wheel, (nint)((uint)(turns * Turn) << 16 | WithControl), 0);
            Program.Tell($"zoom of {over}/{under} after the wheel with Control by {turns}", ZoomNow());
        }
        Send(SetZoom, 0, 0);
        foreach (int part in new[] { 40, 40, 40 })
        {
            Send(Wheel, (nint)((uint)part << 16 | WithControl), 0);
        }
        Program.Tell("zoom after three thirds of a turn with Control", ZoomNow());
        Send(SetZoom, 0, 0);
    }

    private static void Tabbed()
    {
        foreach (int[] tabs in (int[][])[[1, -1, 3], [1, 0, 3], [30, 10, 20], [10, 10], [5000], [100000], [.. Enumerable.Range(1, 32)], []])
        {
            box.Text = "a\tb";
            box.SelectAll();
            box.SelectionTabs = [2, 4];
            box.SelectionTabs = tabs;
            Program.Tell($"tabs {string.Join(' ', tabs)} after 2 4", string.Join(' ', box.SelectionTabs));
        }
    }

    private static void Measured()
    {
        const uint LengthOf = 0x45F, TextOf = 0x45E, KindOf = 0x442;
        const int Room = 100;
        int* asked = stackalloc int[8];
        char* into = stackalloc char[Room];
        foreach (string text in new[] { "", "ab", "a\nb", "\n\n", "\u00E9\n\u4F60" })
        {
            box.Text = text;
            foreach (int page in new[] { 1200, 1252 })
            {
                foreach (int how in new[] { 0, 1, 2, 3, 4, 8, 9, 16, 17 })
                {
                    (asked[0], asked[1]) = (how, page);
                    Program.Tell($"how long {Shown(text)} is by {how} in {page}", $"{(int)Send(LengthOf, (nint)asked, 0)}");
                }
            }
            foreach (int room in new[] { 0, 1, 2, 3, Room })
            {
                new Span<int>(asked, 8).Clear();
                (asked[0], asked[1], asked[2]) = (room * sizeof(char), 1, 1200);
                new Span<char>(into, Room).Fill('.');
                nint told = Send(TextOf, (nint)asked, (nint)into);
                Program.Tell($"{Shown(text)} with line feeds in room for {room}", $"{told}: {Shown(new string(into, 0, 8)).Replace("\0", "\\0", StringComparison.Ordinal)}");
            }
        }
        box.Text = "one two\nthree";
        foreach ((int from, int length) in new[] { (0, 0), (0, 1), (0, 2), (3, 1), (7, 1), (7, 2), (0, box.TextLength) })
        {
            box.Select(from, length);
            Program.Tell($"the kind of {length} chosen from {from}", $"{Send(KindOf, 0, 0)}, {box.SelectionType}; rich text {(box.SelectedRtf.Length == 0 ? "none" : "some")}");
        }
    }

    private static void Sought()
    {
        const int Kashida = 0x20000000, Marks = 0x40000000, MinAt = 4, MaxAt = 5;
        const uint Find = 0x47B, FindRange = 0x47C;
        nint* range = stackalloc nint[3];
        foreach ((string text, string words) in new[] { ("ab\u0640cd", "abcd"), ("ab\u0640cd", "bc"), ("ab\u0640\u0640cd", "bc"), ("abcd", "b\u0640c"), ("ab\u0640cd", "b\u0640c"), ("\u0645\u064F\u062D", "\u0645\u062D"), ("\u0645\u062D", "\u0645\u064F\u062D"), ("\u0623\u062D\u0645", "\u0627\u062D\u0645"), ("\u05E9\u05B8\u05DC", "\u05E9\u05DC"), ("caf\u00E9", "cafe"), ("cafe\u0301", "cafe"), ("Stra\u00DFe", "strasse") })
        {
            box.Text = text;
            foreach (int how in new[] { 1, 1 | 4, 1 | Kashida, 1 | Marks, 1 | int.MinValue, 0, 1 | 2 })
            {
                fixed (char* sought = words)
                {
                    (((int*)range)[0], ((int*)range)[1]) = how == 0 ? (text.Length, 0) : (0, -1);
                    (((int*)range)[MinAt], ((int*)range)[MaxAt]) = (-5, -5);
                    range[1] = (nint)sought;
                    nint at = Send(Find, how, (nint)range), again = Send(FindRange, how, (nint)range);
                    Program.Tell($"{Coded(words)} sought in {Coded(text)} by {how:X}", $"{at}; its range {again}: {((int*)range)[MinAt]} to {((int*)range)[MaxAt]}");
                }
            }
        }

        static string Coded(string words) => string.Concat(words.Select(each => each < 0x80 ? each.ToString() : $"<{(int)each:X}>"));
    }

    private static void Lined()
    {
        const uint LineIndex = 0xBB, LineLength = 0xC1;
        foreach ((string what, TextBoxBase one) in new (string, TextBoxBase)[] { ("an edit box", new TextBox()), ("one of several lines", new TextBox { Multiline = true }), ("a rich one", new RichTextBox()) })
        {
            using (one)
            {
                foreach (string text in new[] { "", "abc", "a\r\nbc" })
                {
                    one.Text = text;
                    Program.Tell($"where lines -1 to 3 of {Shown(text)} begin in {what}", string.Join(' ', Enumerable.Range(-1, 5).Select(line => SendMessageW(one.Handle, LineIndex, line, 0))));
                    Program.Tell($"how long the line of letters -1 to 6 of {Shown(text)} is in {what}", string.Join(' ', Enumerable.Range(-1, 8).Select(at => SendMessageW(one.Handle, LineLength, at, 0))));
                }
            }
        }
    }
}
