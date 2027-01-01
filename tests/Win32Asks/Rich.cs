using System.Globalization;

namespace Win32Asks;

/// <summary>What Windows Forms' rich text box holds and tells its program of as a program writes in it, colored line after colored line, and as a person types,
/// by the system's own keys and mouse (SendInput): after each step the text, what is chosen and how that looks, and the events in their order.</summary>
internal static unsafe partial class Rich
{
    private const ushort Back = 0x08, Tab = 0x09, Enter = 0x0D, Shift = 0x10, Control = 0x11, End = 0x23, Home = 0x24, Right = 0x27, Down = 0x28, Delete = 0x2E;
    private const uint LeftDown = 0x2, LeftUp = 0x4;

    private static readonly List<string> Log = [];

    private static RichTextBox box = null!;

    public static void Ask() => Asked(form =>
    {
        Written();
        Looks();
        Typed();
        Links();
        Keys();
        Files();
        Long(form);
    });

    /// <summary>The box in its form, told of by <see cref="Step"/>.</summary>
    private static void Asked(Action<Form> asks)
    {
        using Form form = new() { Text = "Rich", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(420, 330), TopMost = true };
        box = new RichTextBox { Name = "rich", Bounds = new Rectangle(10, 10, 220, 100), Font = new Font("Segoe UI", 9) };
        box.TextChanged += (_, _) => Log.Add("changed");
        box.SelectionChanged += (_, _) => Log.Add("selection");
        box.ContentsResized += (_, told) => Log.Add($"needs:{told.NewRectangle.Height}");
        box.LinkClicked += (_, link) => Log.Add($"link:{link.LinkText}");
        box.VScroll += (_, _) => Log.Add("scrolled");
        box.KeyPress += (_, key) => Log.Add($"press:{(int)key.KeyChar:X}");
        box.Protected += (_, _) => Log.Add("protected");
        form.Controls.Add(box);
        form.Show();
        form.Activate();
        asks(form);
    }

    private static string Shown(string text) => text.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal);

    private static string FontOf(Font? font) => font is null ? "mixed" : string.Create(CultureInfo.InvariantCulture, $"{font.Name} {font.SizeInPoints} {font.Style}");

    /// <summary>Tells first and looks at what is chosen after, as looking is asking too.</summary>
    private static void Step(string asked, Action does)
    {
        Typing.Pump();
        Log.Clear();
        does();
        Typing.Pump();
        string told = string.Join(' ', Log);
        Program.Tell(asked, $"'{Shown(box.Text)}' chosen {box.SelectionStart}+{box.SelectionLength} color {box.SelectionColor.ToArgb():X8} back {box.SelectionBackColor.ToArgb():X8} font {FontOf(box.SelectionFont)} undo {box.CanUndo} {box.UndoActionName} redo {box.CanRedo} {box.RedoActionName} modified {box.Modified}: {told}");
    }

    /// <summary>How each run of the text looks, asked character by character; the choice is put back.</summary>
    private static void Runs(string asked)
    {
        (int start, int length) = (box.SelectionStart, box.SelectionLength);
        List<string> runs = [];
        string last = string.Empty;
        for (int i = 0; i < box.TextLength; i++)
        {
            box.Select(i, 1);
            string look = $"{box.SelectionColor.ToArgb():X8}/{box.SelectionBackColor.ToArgb():X8}/{FontOf(box.SelectionFont)}/{box.SelectionAlignment}/{(box.SelectionBullet ? "bullet" : "plain")}/{box.SelectionIndent}";
            if (look != last)
            {
                runs.Add($"{i}:{look}");
            }
            last = look;
        }
        box.Select(start, length);
        Program.Tell(asked, string.Join(' ', runs));
    }

    private static void Written()
    {
        Step("empty", () => { });
        Step("a line appended", () => box.AppendText("first line\r\n"));
        Step("a red one", () => { box.SelectionColor = Color.Red; box.AppendText("red line\n"); });
        Step("one of the box's own color", () => { box.SelectionColor = box.ForeColor; box.AppendText("plain line\n"); });
        Runs("how they look");
        Step("one at the end, chosen first", () => { box.SelectionStart = box.TextLength; box.SelectionLength = 0; box.SelectionColor = Color.Blue; box.SelectedText = "blue"; });
        Runs("how it looks then");
        Step("many lines, scrolled to the last", () => { for (int i = 0; i < 12; i++) { box.AppendText($"\nline {i}"); } box.ScrollToCaret(); });
        Program.Tell("where its lines are", $"lines {box.Lines.Length} last at {box.GetPositionFromCharIndex(box.TextLength)} first {box.GetCharIndexFromPosition(new Point(2, 2))} line {box.GetLineFromCharIndex(box.TextLength)}");
        Step("its text set", () => box.Text = "a new text");
        using (Button beside = new() { Bounds = new Rectangle(300, 10, 60, 25) })
        {
            box.Parent!.Controls.Add(beside);
            beside.Focus();
            Step("many lines while it has not the keys", () => { for (int i = 0; i < 12; i++) { box.AppendText($"\nline {i}"); } });
            Step("scrolled then", box.ScrollToCaret);
            Step("chosen then", () => box.Select(2, 3));
            Step("chosen where it shows what is", () => { box.HideSelection = false; box.Select(0, 1); box.Select(box.TextLength, 0); });
            (box.HideSelection, box.Text) = (true, "a new text");
            box.Focus();
        }
        Runs("how that looks");
        Step("cleared", box.Clear);
    }

    private static void Looks()
    {
        Step("words to dress", () => box.Text = "one two three\nfour five six");
        Step("one made bold", () => { box.Select(4, 3); box.SelectionFont = new Font(box.Font, FontStyle.Bold); });
        Step("one larger and green on yellow", () => { box.Select(8, 5); box.SelectionFont = new Font("Arial", 14); box.SelectionColor = Color.Green; box.SelectionBackColor = Color.Yellow; });
        Step("the second line in the middle", () => { box.Select(14, 0); box.SelectionAlignment = HorizontalAlignment.Center; });
        Step("the first with a bullet", () => { box.Select(0, 0); box.SelectionBullet = true; box.SelectionIndent = 10; });
        Runs("how they look dressed");
        Step("more than one look chosen", () => box.Select(2, 10));
        Program.Tell("as rich text", Shown(box.Rtf ?? "none"));
        Program.Tell("chosen, as rich text", Shown(box.SelectedRtf));
        Step("the box's font changed", () => box.Font = new Font("Segoe UI", 12));
        Runs("how they look after that");
        Step("the box's color changed", () => box.ForeColor = Color.Navy);
        Runs("how they look then");
        Program.Tell("found", $"{box.Find("five")} {box.Find("FIVE", RichTextBoxFinds.MatchCase)} {box.Find("o", 3, RichTextBoxFinds.None)} {box.Find("o", RichTextBoxFinds.Reverse)} {box.Find("fiv", RichTextBoxFinds.WholeWord)}");
        box.ResetText();
        (box.Font, box.ForeColor) = (new Font("Segoe UI", 9), SystemColors.WindowText);
    }

    /// <summary>The keys Microsoft names for a rich edit box, over lines of a few words, and what each comes to.</summary>
    private static void Keys()
    {
        (string Name, char Key, bool Shifted)[] keys = [("A", 'A', false), ("E", 'E', false), ("J", 'J', false), ("R", 'R', false), ("L", 'L', false), ("Shift+L", 'L', true), ("Shift+A", 'A', true), ("1", '1', false), ("2", '2', false), ("5", '5', false), ("=", (char)0xBB, false), ("Shift+=", (char)0xBB, true)];
        foreach ((string name, char key, bool isShifted) in keys)
        {
            box.Clear();
            box.Text = "one two\nthree four\nfive";
            box.Focus();
            Step($"Control+{name}", () =>
            {
                box.Select(4, 3);
                Typing.Key(key, isShifted ? [Control, Shift] : [Control]);
            });
            Runs($"how it looks after Control+{name}");
        }
        Step("all of it chosen and Delete", () => { Typing.Key('A', Control); Typing.Key(Delete); });
    }

    private static void Typed()
    {
        box.Clear();
        box.Focus();
        Step("typed", () => Typing.Type("hello world"));
        Step("Control+B", () => Typing.Key('B', Control));
        Step("typed on", () => Typing.Type(" more"));
        Step("Control+Z", () => Typing.Key('Z', Control));
        Step("again", () => Typing.Key('Z', Control));
        Step("Control+Y", () => Typing.Key('Y', Control));
        Step("End, Enter and a word", () => { Typing.Key(End); Typing.Key(Enter); Typing.Type("second"); });
        Step("Tab", () => Typing.Key(Tab));
        Step("Home, Shift+End", () => { Typing.Key(Home); Typing.Key(End, Shift); });
        Step("a letter over it", () => Typing.Type("x"));
        Step("Control+Z after it", () => Typing.Key('Z', Control));
        Step("Backspace", () => Typing.Key(Back));
        Step("Control+Home", () => Typing.Key(Home, Control));
        Step("Control+Right", () => Typing.Key(Right, Control));
        Step("Control+Shift+Right", () => Typing.Key(Right, Control, Shift));
        Step("Delete", () => Typing.Key(Delete));
        Step("Control+Delete", () => Typing.Key(Delete, Control));
        Step("Down", () => Typing.Key(Down));
        Step("a double click on a word", () => { Point at = box.GetPositionFromCharIndex(2); for (int i = 0; i < 2; i++) { Press(at.X + 1, at.Y + 5); } });
        Step("a third click", () => { Point at = box.GetPositionFromCharIndex(2); Press(at.X + 1, at.Y + 5); });
        Step("a press beside the text", () => { Typing.Pump(60); Press(200, 80); });
        box.Select(0, 5);
        box.SelectionColor = Color.Red;
        Step("typed at a red word's end", () => { box.Select(5, 0); Typing.Type("a"); });
        Step("typed at its beginning", () => { box.Select(0, 0); Typing.Type("b"); });
        Runs("how that came out");
        Step("only read, typed", () => { box.ReadOnly = true; Typing.Type("c"); });
        Step("only read, written by the program", () => box.AppendText("d"));
        box.ReadOnly = false;
        Step("a protected word", () => { box.Select(0, 3); box.SelectionProtected = true; box.Select(1, 0); Typing.Type("e"); });
        box.Clear();
    }

    private static void Links()
    {
        Step("an address", () => box.Text = "see https://example.com/a?b=1 now");
        Runs("how it looks");
        Step("a press on it", () => { Point at = box.GetPositionFromCharIndex(10); Press(at.X, at.Y + 5); });
        Step("typed beside it", () => { box.Select(box.TextLength, 0); Typing.Type(" www.example.org "); });
        Runs("how they look with one typed");
        box.DetectUrls = false;
        Step("none looked for", () => box.Text = "see https://example.com/ now");
        Runs("how that looks without");
        box.DetectUrls = true;
        box.Clear();
    }

    private static void Files()
    {
        const string Made = @"{\rtf1\ansi\deff0{\fonttbl{\f0 Arial;}{\f1 Courier New;}}{\colortbl;\red255\green0\blue0;\red0\green0\blue255;}\f0\fs24 Plain \b bold\b0  \cf1 red\cf0\par \f1\fs20 fixed \ul line\ulnone\par\qc\cf2 middle\par}";
        Step("rich text of a program's own", () => box.Rtf = Made);
        Runs("how it looks as read");
        Step("a part of it copied into it", () => { box.Select(6, 4); string part = box.SelectedRtf; box.Select(box.TextLength, 0); box.SelectedRtf = part; });
        Runs("how it looks with that");
        using MemoryStream written = new();
        box.SaveFile(written, RichTextBoxStreamType.PlainText);
        Program.Tell("saved as plain text", Shown(System.Text.Encoding.UTF8.GetString(written.ToArray())));
        written.SetLength(0);
        box.SaveFile(written, RichTextBoxStreamType.UnicodePlainText);
        Program.Tell("saved in two bytes", Shown(System.Text.Encoding.Unicode.GetString(written.ToArray())));
        Step("words of other languages", () => box.Text = "Grüße, 你好, привет");
        Program.Tell("those as rich text", Shown(box.Rtf ?? "none"));
    }

    /// <summary>A text past what 16 bits count, in this box and in a plain one: a character's place, and the one at that place.</summary>
    private static void Long(Form form)
    {
        const uint ChosenIs = 0xB0;
        string text = string.Concat(Enumerable.Range(0, 2500).Select(line => $"line {line:0000} of a log, as long as this one is\r\n")) + "the last line";
        using TextBox plain = new() { Bounds = new Rectangle(10, 120, 220, 100), Multiline = true, ScrollBars = ScrollBars.Vertical, MaxLength = 0, Font = box.Font };
        form.Controls.Add(plain);
        foreach (TextBoxBase each in new TextBoxBase[] { box, plain })
        {
            each.Text = text;
            each.Focus();
            each.Select(each.TextLength - 5, 0);
            each.ScrollToCaret();
            Typing.Pump();
            Point at = each.GetPositionFromCharIndex(each.TextLength - 5);
            int there = each.GetCharIndexFromPosition(new Point(at.X, at.Y + 5));
            Program.Tell($"a long text in a {each.GetType().Name}", $"{each.TextLength} long, {each.TextLength - 5} at {at.X}, the one there {there}, its line {each.GetLineFromCharIndex(each.TextLength - 5)}, chosen as told at once {Native.SendMessageW(each.Handle, ChosenIs, 0, 0)}");
            Typing.MoveOver(each.Handle, at.X + 1, at.Y + 5);
            Typing.Button(LeftDown);
            Typing.Button(LeftUp);
            Program.Tell($"a press there in a {each.GetType().Name}", $"{each.SelectionStart}+{each.SelectionLength}");
        }
    }

    private static void Press(int x, int y)
    {
        Typing.MoveOver(box.Handle, x, y);
        Typing.Button(LeftDown);
        Typing.Button(LeftUp);
    }
}
