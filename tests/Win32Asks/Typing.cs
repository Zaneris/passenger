using System.Globalization;
using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What Windows Forms' text boxes hold and tell their program of as a person types, chooses, copies and takes back in them: each step by
/// the system's own keys and mouse (SendInput), so on Windows it takes a desktop nobody else is using. After each, the text, what is
/// chosen, where the caret stands, the first line shown, whether there is something to take back, and the events in their order.</summary>
internal static unsafe class Typing
{
    private const ushort Back = 0x08, Tab = 0x09, Enter = 0x0D, Shift = 0x10, Control = 0x11, Alt = 0x12, Escape = 0x1B, PageUp = 0x21, PageDown = 0x22, End = 0x23, Home = 0x24, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28,
        Insert = 0x2D, Delete = 0x2E;

    private const uint ComposingBegins = 0x10D, ComposingEnds = 0x10E;

    private static readonly List<string> Log = [];

    private static readonly List<Asked> Heard = [];

    private static TextBoxBase box = null!;
    private static nint handle;
    private static string about = string.Empty;

    /// <summary>Whether the clipboard is asked about, and whether the keys are given to the box itself, as on a desktop that takes none.</summary>
    private static bool clips;
    private static bool posts;

    public static void Ask()
    {
        using Form form = new() { Text = "Typing", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(420, 330), TopMost = true };
        TextBox line = new() { Name = "line", Bounds = new Rectangle(10, 10, 120, 23) };
        TextBox lines = new() { Name = "lines", Bounds = new Rectangle(10, 40, 150, 70), Multiline = true, ScrollBars = ScrollBars.Vertical };
        TextBox wide = new() { Name = "wide", Bounds = new Rectangle(170, 40, 150, 70), Multiline = true, WordWrap = false, ScrollBars = ScrollBars.Both, AcceptsReturn = true, AcceptsTab = true };
        TextBox secret = new() { Name = "secret", Bounds = new Rectangle(10, 120, 120, 23), UseSystemPasswordChar = true };
        TextBox read = new() { Name = "read", Bounds = new Rectangle(140, 120, 120, 23), ReadOnly = true, Text = "only read" };
        TextBox few = new() { Name = "few", Bounds = new Rectangle(270, 120, 120, 23), MaxLength = 5 };
        MaskedTextBox mask = new() { Name = "mask", Bounds = new Rectangle(10, 150, 120, 23), Mask = "(999) 000-0000" };
        TextBox upper = new() { Name = "upper", Bounds = new Rectangle(140, 150, 120, 23), CharacterCasing = CharacterCasing.Upper };
        TextBox middle = new() { Name = "middle", Bounds = new Rectangle(270, 150, 120, 23), TextAlign = HorizontalAlignment.Center };
        TextBoxBase[] all = [line, lines, wide, secret, read, few, mask, upper, middle];
        foreach (TextBoxBase each in all)
        {
            each.KeyDown += (_, key) => Log.Add($"down:{key.KeyData}");
            each.KeyPress += (_, key) => Log.Add($"press:{(int)key.KeyChar:X}");
            each.KeyUp += (_, key) => Log.Add($"up:{key.KeyCode}");
            each.TextChanged += (_, _) => Log.Add("changed");
            if (!clips)
            {
                each.Enter += (_, _) => Log.Add($"enter:{each.Name}");
                each.Leave += (_, _) => Log.Add($"leave:{each.Name}");
            }
            each.Click += (_, _) => Log.Add("click");
            each.DoubleClick += (_, _) => Log.Add("doubleclick");
        }
        form.Controls.AddRange(all);
        form.Show();
        form.Activate();
        if (clips)
        {
            Clips(line, lines, secret, read, few, mask, upper);
            return;
        }
        Line(line);
        Lines(lines);
        Wide(wide);
        Kinds(secret, read, few, mask, upper, middle);
    }

    /// <summary>The clipboard belongs to whoever sits at the desktop, whose words it may hold and who may miss them: on Windows this part runs on a
    /// window station of its own, which has its own clipboard and takes no system's keys, so they are given to the box itself with the keys held said.</summary>
    public static void AskClips()
    {
        clips = true;
        posts = OperatingSystem.IsWindows();
        Apart(Ask);
    }

    /// <summary>Asks on a window station of its own, on Windows, which is the thread's desktop too; here every program's clipboard is its own already.</summary>
    internal static void Apart(Action asks)
    {
        if (!OperatingSystem.IsWindows())
        {
            asks();
            return;
        }
        const uint All = 0x10000000;
        nint station = CreateWindowStationW(0, 0, All, 0);
        if (station == 0 || SetProcessWindowStation(station) == 0)
        {
            throw new InvalidOperationException($"no window station of its own: {Marshal.GetLastPInvokeError()}");
        }
        Program.Tell("# a station of its own", "yes");
        nint desktop = CreateDesktopW("Typing", 0, 0, 0, All, 0);
        Exception? failed = null;
        Thread apart = new(() =>
        {
            try
            {
                if (desktop == 0 || SetThreadDesktop(desktop) == 0)
                {
                    throw new InvalidOperationException($"no desktop of its own: {Marshal.GetLastPInvokeError()}");
                }
                asks();
            }
            catch (Exception e)
            {
                failed = e;
            }
        });
        apart.SetApartmentState(ApartmentState.STA);
        apart.Start();
        apart.Join();
        if (failed is not null)
        {
            Program.Tell("failed", failed);
        }
    }

    private static void Clips(TextBox line, TextBox lines, TextBox secret, TextBox read, TextBox few, MaskedTextBox mask, TextBox upper)
    {
        Clipboard.Clear();
        On(line, "line");
        Take(line);
        Step("type", () => Type("hello big world"));
        Step("choose all", () => Key('A', Control));
        Step("copy", () => Key('C', Control));
        Step("type over it", () => Type("x"));
        Step("paste", () => Key('V', Control));
        Step("take the paste back", () => Key('Z', Control));
        Step("paste by Shift+Insert", () => Key(Insert, Shift));
        Step("choose two back", () => { Key(Left, Shift); Key(Left, Shift); });
        Step("cut", () => Key('X', Control));
        Step("choose two back again", () => { Key(Left, Shift); Key(Left, Shift); });
        Step("copy by Control+Insert", () => Key(Insert, Control));
        Step("cut by Shift+Delete", () => Key(Delete, Shift));
        Step("take the cut back", () => Key('Z', Control));
        Step("copy with nothing chosen", () => { Key(End); Key('C', Control); });
        Step("cut with nothing chosen", () => Key('X', Control));
        Step("a line break pasted", () => { line.Clear(); Clipboard.SetText("a\r\nb"); Key('V', Control); });
        Step("a tab pasted", () => { line.Clear(); Clipboard.SetText("a\tb"); Key('V', Control); });
        Step("nothing on it to paste", () => { Clipboard.Clear(); Key('V', Control); });
        Step("copied by the program", () => { line.SelectAll(); line.Copy(); });
        Step("cut by the program", line.Cut);
        Step("pasted by the program", line.Paste);
        Step("composing begins over two", () => { Key(Left, Shift); Key(Left, Shift); SendMessageW(line.Handle, ComposingBegins, 0, 0); });
        Step("composing ends with nothing", () => SendMessageW(line.Handle, ComposingEnds, 0, 0));
        On(lines, "lines");
        Take(lines);
        Step("lines pasted", () => { Clipboard.SetText("one\r\ntwo\nthree"); Key('V', Control); });
        Step("lines copied", () => { Key('A', Control); Key('C', Control); });
        On(secret, "password");
        Take(secret);
        Clipboard.SetText("before");
        Step("type", () => Type("one two"));
        Step("copy", () => { Key('A', Control); Key('C', Control); });
        Step("cut", () => Key('X', Control));
        Step("copied by the program", secret.Copy);
        Step("paste", () => Key('V', Control));
        On(read, "read only");
        Take(read);
        Step("copy", () => { Key('A', Control); Key('C', Control); });
        Step("cut", () => Key('X', Control));
        Step("paste", () => Key('V', Control));
        On(few, "five at most");
        Take(few);
        Step("paste longer", () => { Clipboard.SetText("123456789"); Key('V', Control); });
        Step("paste over two", () => { Key(Left, Shift); Key(Left, Shift); Key('V', Control); });
        On(mask, "masked");
        Take(mask);
        Step("paste", () => { Key(Home); Clipboard.SetText("5551234567"); Key('V', Control); });
        Step("copy", () => { Key('A', Control); Key('C', Control); });
        On(upper, "upper case");
        Take(upper);
        Step("paste", () => { Clipboard.SetText("def"); Key('V', Control); });
        Clipboard.Clear();
    }

    private static void Line(TextBox line)
    {
        On(line, "line");
        Step("enter by the keys", () => Key(Tab));
        Step("focus", () => line.Focus());
        Step("type", () => Type("hello big world"));
        Step("Left", () => Key(Left));
        Step("Left with Shift twice", () => { Key(Left, Shift); Key(Left, Shift); });
        Step("Left from what is chosen", () => Key(Left));
        Step("Right with Shift twice", () => { Key(Right, Shift); Key(Right, Shift); });
        Step("Right from what is chosen", () => Key(Right));
        Step("Home", () => Key(Home));
        Step("a word on", () => Key(Right, Control));
        Step("a word on, chosen", () => Key(Right, Control, Shift));
        Step("End", () => Key(End));
        Step("a word back", () => Key(Left, Control));
        Step("a word back, chosen", () => Key(Left, Control, Shift));
        Step("Home with Shift", () => Key(Home, Shift));
        Step("End with Shift", () => Key(End, Shift));
        Step("Up", () => Key(Up));
        Step("Down", () => Key(Down));
        Step("PageUp", () => Key(PageUp));
        Step("PageDown", () => Key(PageDown));
        Step("Home again", () => Key(Home));
        Step("Down from the start", () => Key(Down));
        Step("Up after it", () => Key(Up));
        Step("Delete", () => Key(Delete));
        Step("End again", () => Key(End));
        Step("Backspace", () => Key(Back));
        Step("take back", () => Key('Z', Control));
        Step("take back again", () => Key('Z', Control));
        Step("Control+Y", () => Key('Y', Control));
        Step("type on", () => Type("ab"));
        Step("Backspace after typing", () => Key(Back));
        Step("take that back", () => Key('Z', Control));
        Step("choose all", () => Key('A', Control));
        Step("type over it", () => Type("x"));
        Step("take back by Alt+Backspace", () => Key(Back, Alt));
        Step("a word deleted back", () => Key(Back, Control));
        Step("deleted to the end", () => { Key(Home); Key(Delete, Control); });
        Step("Insert", () => Key(Insert));
        Step("Escape", () => Key(Escape));
        Step("Enter", () => Key(Enter));
        Step("Control+Enter", () => Key(Enter, Control));
        Step("Backspace with Shift", () => { Key(End); Key(Back, Shift); });
        line.Text = "one two three";
        Step("deleted twice", () => { Key(End); Key(Back); Key(Back); });
        Step("take both back", () => Key('Z', Control));
        Step("Delete twice", () => { Key(Home); Key(Delete); Key(Delete); });
        Step("take those back", () => Key('Z', Control));
        Step("deleted to its end", () => { Key(Home); Key(Right, Control); Key(Delete, Control); });
        Step("typed, gone on elsewhere", () => { Type("a"); Key(Home); Type("b"); });
        Step("take the last back", () => Key('Z', Control));
        Step("the text set", () => line.Text = "one two three four five six seven");
        Step("End of a long one", () => Key(End));
        Step("ten back", () => { for (int i = 0; i < 10; i++) { Key(Left); } });
        Step("ten more back", () => { for (int i = 0; i < 10; i++) { Key(Left); } });
        Step("Home of a long one", () => Key(Home));
        for (int i = 0; i < 26; i++)
        {
            Step($"{i + 1} on", () => Key(Right));
        }
        Key(End);
        for (int i = 0; i < 28; i++)
        {
            Step($"{i + 1} back", () => Key(Left));
        }
        Step("End with Shift of a long one", () => Key(End, Shift));
        Step("Backspace at the end of a long one", () => { Key(End); Key(Back); });
        Step("chosen by the program", () => line.Select(4, 3));
        Step("its selected text set", () => line.SelectedText = "2");
        Step("appended", () => line.AppendText(" and more"));
        Step("taken back by the program", () => line.Undo());
        Step("nothing left to take back", () => line.ClearUndo());
        Step("cleared", () => line.Clear());
        line.Text = "hello big world";
        Step("press", () => Press(4));
        Step("press twice", () => { Press(7); Press(7); });
        Thread.Sleep(700);
        Step("press with Shift", () => { Send(Shift, up: false); Press(2); Send(Shift, up: true); });
        Thread.Sleep(700);
        Step("press three times", () => { Press(7); Press(7); Press(7); });
        Thread.Sleep(700);
        Step("drag", () => Drag(1, 9));
        Thread.Sleep(700);
        Step("drag back", () => Drag(9, 1));
        Thread.Sleep(700);
        Step("press twice and drag", () => { Press(1); Drag(1, 8); });
        Thread.Sleep(700);
        Step("press right of it", () => Mouse(110, 10, Press));
        Step("the keys go", () => box.FindForm()!.ActiveControl = null);
    }

    private static void Lines(TextBox lines)
    {
        On(lines, "lines");
        lines.Text = "The quick brown fox jumps over the lazy dog.\r\nSecond line\r\n\r\nFourth, a longer one that wraps too\r\nLast";
        lines.Focus();
        Step("Control+End", () => Key(End, Control));
        Step("Control+Home", () => Key(Home, Control));
        Step("End", () => Key(End));
        Step("Right over the wrap", () => Key(Right));
        Step("Left over it again", () => Key(Left));
        Step("Home", () => Key(Home));
        Step("Home at a line's start", () => { Key(Down); Key(Down); Key(Down); Key(Home); });
        Step("Home there again", () => Key(Home));
        Step("Home in a wrapped line", () => { Key(Home, Control); Key(Down); Key(Right); Key(Right); Key(Home); });
        Step("Home again there", () => Key(Home));
        Step("End, then Down", () => { Key(Home, Control); Key(End); Key(Down); });
        Step("End, then End", () => { Key(Home, Control); Key(End); Key(End); });
        Step("End, then Home", () => Key(Home));
        Step("End, then a letter", () => { Key(End); Type("x"); });
        Step("take that back", () => Key('Z', Control));
        Step("Control+Delete in a line", () => { Key(Home, Control); Key(Right, Control); Key(Delete, Control); });
        Step("take the line back", () => Key('Z', Control));
        Step("Control+Backspace in a line", () => { Key(Home, Control); Key(End); Key(Back, Control); });
        Step("take the word back", () => { Key('Z', Control); Key(Home, Control); });
        Step("five on", () => { for (int i = 0; i < 5; i++) { Key(Right); } });
        Step("Down", () => Key(Down));
        Step("Down 2", () => Key(Down));
        Step("Down 3", () => Key(Down));
        Step("Down 4", () => Key(Down));
        Step("Down 5", () => Key(Down));
        Step("Up", () => Key(Up));
        Step("Down with Shift", () => Key(Down, Shift));
        Step("PageUp", () => Key(PageUp));
        Step("PageDown", () => Key(PageDown));
        Step("PageDown again", () => Key(PageDown));
        Step("a paragraph up", () => Key(Up, Control));
        Step("a paragraph down", () => Key(Down, Control));
        Step("End with Control and Shift", () => { Key(Home, Control); Key(End, Control, Shift); });
        Step("Enter in one that takes it", () => { lines.AcceptsReturn = true; Key(End, Control); Key(Enter); });
        Step("type", () => Type("and on"));
        Step("take back", () => Key('Z', Control));
        Step("Backspace over a line break", () => { Key(Home, Control); Key(Down); Key(Down); Key(Down); Key(Home); Key(Back); });
        Step("Delete over a line break", () => { Key(End); Key(Delete); });
        Step("a word on over a line break", () => { Key(Home, Control); Key(Down); Key(Down); Key(End); Key(Right, Control); });
        Step("a word back over it", () => Key(Left, Control));
        Step("chosen over lines", () => { Key(Home, Control); Key(Right); Key(Down, Shift); Key(Down, Shift); });
        Step("typed over lines", () => Type("z"));
        Step("the wheel", () => { lines.Text = string.Join("\r\n", Enumerable.Range(1, 30)); Mouse(20, 20, () => Turn(-120)); });
        Step("the wheel back", () => Mouse(20, 20, () => Turn(120)));
        Step("a key after the wheel", () => { Mouse(20, 20, () => Turn(-240)); Key(Right); });
        Step("scrolled by the program", () => { lines.Select(lines.TextLength, 0); lines.ScrollToCaret(); });
        Step("dragged below its foot", () => { lines.Select(0, 0); lines.ScrollToCaret(); Mouse(10, 10, () => { Button(0x2); Move(20, 90); Pump(40); Button(0x4); }); });
        Step("held below its foot for longer", () => { lines.Select(0, 0); lines.ScrollToCaret(); Mouse(10, 10, () => { Button(0x2); Move(20, 90); Pump(200); Button(0x4); }); });
        Step("held far below its foot", () => { lines.Select(0, 0); lines.ScrollToCaret(); Mouse(10, 10, () => { Button(0x2); Move(20, 190); Pump(200); Button(0x4); }); });
        Step("a press on its bar's arrow", () => { lines.Select(0, 0); lines.ScrollToCaret(); Clicks.Hand(() => Mouse(141, 60, Press)); });
        Step("a press below its bar's thumb", () => Clicks.Hand(() => Mouse(141, 48, Press)));
        Step("its thumb dragged", () => { lines.Select(0, 0); lines.ScrollToCaret(); Clicks.Hand(() => Mouse(141, 20, () => { Button(0x2); Move(141, 40); Pump(4); Button(0x4); })); });
        foreach (int by in new[] { 2, 4, 6, 8, 11, 14, 17 })
        {
            Step($"its thumb dragged by {by}", () => { lines.Select(0, 0); lines.ScrollToCaret(); Clicks.Hand(() => Mouse(141, 20, () => { Button(0x2); Move(141, 20 + by); Pump(4); Button(0x4); })); });
        }
        Step("the parts of its bar", () => Log.Add(Parts(lines.Handle)));
    }

    /// <summary>How long an arrow of a window's scroll bar down is, and where its thumb begins and ends (SCROLLBARINFO).</summary>
    private static string Parts(nint window)
    {
        const int Numbers = 15, Line = 5, ThumbAt = 6, ThumbEnds = 7, OfWindow = -5;
        int* told = stackalloc int[Numbers];
        told[0] = Numbers * sizeof(int);
        SCROLLINFO held = new() { Size = (uint)sizeof(SCROLLINFO), Mask = 7 };
        GetScrollInfo(window, 1, &held);
        return GetScrollBarInfo(window, OfWindow, told) == 0 ? "none" : $"arrow {told[Line]} thumb {told[ThumbAt]}-{told[ThumbEnds]} of {held.Min}-{held.Max}, {held.Page} shown";
    }

    private static void Wide(TextBox wide)
    {
        On(wide, "wide");
        wide.Focus();
        Step("type lines", () => Type("a line much longer than its box is wide\nshort"));
        Step("Up", () => Key(Up));
        Step("End", () => Key(End));
        Step("Down", () => Key(Down));
        Step("Up again", () => Key(Up));
        Step("Home", () => Key(Home));
        Step("Tab in one that takes it", () => Key(Tab));
        Step("Control+Tab", () => { Key(Tab, Control); wide.Focus(); });
        Step("a press on the bar at its foot", () => Clicks.Hand(() => Mouse(124, 61, Press)));
    }

    private static void Kinds(TextBox secret, TextBox read, TextBox few, MaskedTextBox mask, TextBox upper, TextBox middle)
    {
        On(secret, "password");
        secret.Focus();
        Step("type", () => Type("one two"));
        Step("a word back", () => Key(Left, Control));
        Step("press twice", () => { Press(2); Press(2); });
        Thread.Sleep(700);
        On(read, "read only");
        read.Focus();
        Step("type", () => Type("x"));
        Step("Backspace", () => { Key(End); Key(Back); });
        Step("Left", () => Key(Left));
        On(few, "five at most");
        few.Focus();
        Step("type", () => Type("abcdefg"));
        Step("set longer", () => few.Text = "longer than five");
        Step("type into it", () => Type("x"));
        On(mask, "masked");
        mask.Focus();
        Step("Home", () => Key(Home));
        Step("type", () => Type("55512"));
        Step("Backspace", () => Key(Back));
        Step("a letter", () => Type("a"));
        Step("Left", () => Key(Left));
        Step("Delete", () => Key(Delete));
        Step("choose and type", () => { Key(Home); Key(Right, Shift); Key(Right, Shift); Type("9"); });
        On(upper, "upper case");
        upper.Focus();
        Step("type", () => Type("abc"));
        On(middle, "centered");
        middle.Focus();
        Step("type", () => Type("abc"));
        Step("Left", () => Key(Left));
    }

    /// <summary>Gives a box the keys; where they are given to it alone they go there without, as no desktop gives its windows any there.</summary>
    private static void Take(Control given)
    {
        Asked asked = new();
        asked.AssignHandle(given.Handle);
        Heard.Add(asked);
        if (!posts)
        {
            given.Focus();
            Pump();
            Log.Clear();
        }
    }

    /// <summary>Tells of the messages about the clipboard that reach a box, its own to itself among them.</summary>
    private sealed class Asked : NativeWindow
    {
        protected override void WndProc(ref Message m)
        {
            string? name = m.Msg switch { 0x300 => "cut", 0x301 => "copy", 0x302 => "paste", 0x303 => "clear", 0x304 or 0xC7 => "undo", _ => null };
            if (name is not null)
            {
                Log.Add("asked:" + name);
            }
            base.WndProc(ref m);
        }
    }

    private static void On(TextBoxBase given, string name)
    {
        (box, handle, about) = (given, given.Handle, name);
        Pump();
        Log.Clear();
    }

    private static void Step(string asked, Action does)
    {
        Pump();
        Log.Clear();
        does();
        Pump();
        POINT caret;
        GetCaretPos(&caret);
        string held = box.Text.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal);
        Program.At = $"{about} asks the clipboard after {asked}";
        string clip = !clips ? "not asked" : Clipboard.ContainsText() ? Clipboard.GetText().Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal) : "none";
        const uint FirstLine = 0xCE, PlaceOf = 0xD6;
        nint corner = SendMessageW(box.Handle, PlaceOf, 0, 0);
        Program.Tell($"{about}: {asked}", string.Create(CultureInfo.InvariantCulture,
            $"'{held}' chosen {box.SelectionStart}+{box.SelectionLength} {(clips ? "" : $"caret {caret.X},{caret.Y} ")}first {SendMessageW(box.Handle, FirstLine, 0, 0)} {(clips ? "" : $"begins {(short)corner},{(short)(corner >> 16)} ")}back {(box.CanUndo ? "yes" : "no")} modified {(box.Modified ? "yes" : "no")}{(clips ? $" clip '{clip}'" : box.Focused ? " focus yes" : " focus no")}: {string.Join(' ', Log)}"));
    }

    internal static void Pump(int quietFor = 6)
    {
        if (Clicks.IsHand)
        {
            Thread.Sleep(quietFor * 15);
            return;
        }
        for (int quiet = 0; quiet < quietFor; quiet++)
        {
            int before = Log.Count;
            Program.At = $"{about} hears";
            if (!posts)
            {
                Application.DoEvents();
            }
            quiet = Log.Count == before ? quiet : 0;
            Thread.Sleep(10);
        }
    }

    internal static void Type(string text)
    {
        foreach (char each in text)
        {
            if (char.IsUpper(each))
            {
                Key(each, Shift);
            }
            else
            {
                Key(each switch { '\n' => Enter, '.' => 0xBE, ',' => 0xBC, _ => (ushort)char.ToUpperInvariant(each) });
            }
        }
    }

    internal static void Key(ushort key, params ushort[] held)
    {
        foreach (ushort each in (ushort[])[.. held, key])
        {
            Send(each, up: false);
        }
        foreach (ushort each in (ushort[])[key, .. held.Reverse()])
        {
            Send(each, up: true);
        }
        Pump(1);
    }

    /// <summary>The keys apart from the number pad's are said to be so, or Windows takes Shift from them.</summary>
    internal static void Send(ushort key, bool up)
    {
        if (posts)
        {
            Give(key, up);
            return;
        }
        const uint Extended = 1, Up = 2;
        INPUT input = new() { Type = 1 };
        ((ushort*)&input.X)[0] = key;
        ((uint*)&input.X)[1] = (key is >= PageUp and <= Down or Insert or Delete ? Extended : 0) | (up ? Up : 0);
        SendInput(1, &input, sizeof(INPUT));
    }

    /// <summary>A key given to the box itself, where no system's keys come: what Windows Forms makes of it before the box has it, the key, and what it types.</summary>
    private static void Give(ushort key, bool up)
    {
        const uint KeyDown = 0x100, KeyUp = 0x101, Char = 0x102;
        const uint WasDown = 1u << 30, Goes = 1u << 31, Extended = 1u << 24;
        const int Keys = 256, Letters = 0x1F;
        const byte IsDown = 0x80;
        byte* held = stackalloc byte[Keys];
        GetKeyboardState(held);
        held[key] = up ? (byte)0 : IsDown;
        SetKeyboardState(held);
        nint told = (nint)(1 | (key is >= PageUp and <= Down or Insert or Delete ? Extended : 0) | (up ? WasDown | Goes : 0));
        Message asked = Message.Create(handle, (int)(up ? KeyUp : KeyDown), key, told);
        Program.At = $"{about} is given {key:X} {(up ? "up" : "down")}";
        if (System.Windows.Forms.Control.FromHandle(handle)!.PreProcessControlMessage(ref asked) == PreProcessControlState.MessageProcessed)
        {
            return;
        }
        SendMessageW(handle, up ? KeyUp : KeyDown, key, told);
        char typed = held[Control] != 0 && key is >= 'A' and <= 'Z' ? (char)(key & Letters) : key is ' ' or >= '0' and <= '9' ? (char)key : key is >= 'A' and <= 'Z' ? (char)(held[Shift] != 0 ? key : key + ('a' - 'A')) : '\0';
        if (!up && typed != '\0')
        {
            Program.At = $"{about} is typed {(int)typed:X}";
            SendMessageW(handle, Char, typed, told);
        }
    }

    internal static void Button(uint does)
    {
        INPUT input = new() { Flags = does };
        SendInput(1, &input, sizeof(INPUT));
        Pump(1);
    }

    internal static void Turn(int by)
    {
        INPUT input = new() { Flags = 0x800, MouseData = by };
        SendInput(1, &input, sizeof(INPUT));
        Pump(1);
    }

    private static void Press()
    {
        Button(0x2);
        Button(0x4);
    }

    private static void Move(int x, int y) => MoveOver(handle, x, y);

    internal static void MoveOver(nint window, int x, int y)
    {
        POINT point = new() { X = x, Y = y };
        ClientToScreen(window, &point);
        SetCursorPos(point.X, point.Y);
        Pump(1);
    }

    private static void Mouse(int x, int y, Action does)
    {
        Move(x, y);
        does();
    }

    /// <summary>Just right of where a character begins.</summary>
    private static Point At(int character)
    {
        Point at = box.GetPositionFromCharIndex(character);
        return new Point(at.X + 1, at.Y + 5);
    }

    private static void Press(int character) => Mouse(At(character).X, At(character).Y, Press);

    private static void Drag(int from, int to)
    {
        (Point begins, Point ends) = (At(from), At(to));
        Mouse(begins.X, begins.Y, () =>
        {
            Button(0x2);
            Move(ends.X, ends.Y);
            Button(0x4);
        });
    }
}
