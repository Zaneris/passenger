namespace Win32Asks;

/// <summary>Text dragged out of a RichTextBox and into one (EnableAutoDragDrop), by the system's own mouse and keys: where it comes to stand, what is chosen after, what the
/// program hears, and what another control is given.</summary>
internal static class RichDrags
{
    private const ushort Escape = 0x1B, Control = 0x11;
    private const uint LeftDown = 0x2, LeftUp = 0x4;
    private const string Words = "one two three\nfour five six";

    /// <summary>Where "two" begins in the words, and "five".</summary>
    private const int Two = 4, Five = 19;

    private static readonly List<string> Log = [];

    private static readonly RichTextBox From = Box("from", 10), To = Box("to", 90);
    private static readonly Label Gives = new() { Name = "gives", Text = "gives", Bounds = new Rectangle(10, 170, 100, 40), BackColor = Color.LightBlue };
    private static readonly Panel Takes = new() { Name = "takes", Bounds = new Rectangle(140, 170, 100, 40), BackColor = Color.LightGreen, AllowDrop = true };

    private static readonly Dictionary<Control, nint> Handles = [];

    /// <summary>Where each character begins, as the box says before the hand takes the mouse: while something is dragged it answers nobody.</summary>
    private static readonly Dictionary<Control, Point[]> Places = [];

    private static object given = "given";
    private static DragDropEffects? answers;

    /// <summary>What the program does as the dragged text comes to a box.</summary>
    private static Action? meanwhile;

    private static RichTextBox Box(string name, int down) => new() { Name = name, Font = new Font("Segoe UI", 9), Bounds = new Rectangle(10, down, 230, 70), HideSelection = false, EnableAutoDragDrop = true };

    public static void Ask()
    {
        using Form form = new() { Text = "Rich drags", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(250, 220), TopMost = true };
        form.Controls.AddRange([From, To, Gives, Takes]);
        foreach (RichTextBox box in new[] { From, To })
        {
            box.DragEnter += (_, e) => { e.Effect = answers ?? e.Effect; Say($"{box.Name} entered keys {e.KeyState} may {e.AllowedEffect} {e.Effect}"); meanwhile?.Invoke(); meanwhile = null; };
            box.DragOver += (_, e) => { e.Effect = answers ?? e.Effect; Say($"{box.Name} over keys {e.KeyState} {e.Effect}"); };
            box.DragLeave += (_, _) => Say($"{box.Name} left");
            box.DragDrop += (_, e) => Say($"{box.Name} given {e.Effect}: {e.Data?.GetData(DataFormats.UnicodeText) ?? "no text"}");
            box.TextChanged += (_, _) => Say($"{box.Name} changed");
        }
        Gives.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.None)
            {
                Say($"came to {Gives.DoDragDrop(given, DragDropEffects.Copy | DragDropEffects.Move)}");
            }
        };
        Takes.DragEnter += (_, e) => { e.Effect = answers ?? DragDropEffects.Copy; Say($"takes entered may {e.AllowedEffect} of {string.Join(", ", (e.Data?.GetFormats() ?? []).Order(StringComparer.Ordinal))}"); };
        Takes.DragDrop += (_, e) => Say($"takes given {e.Effect}: {e.Data?.GetData(DataFormats.UnicodeText) ?? "no text"}");
        form.Show();
        form.Activate();
        Settle();
        foreach (Control each in new Control[] { From, To, Gives, Takes })
        {
            Handles[each] = each.Handle;
        }
        Within();
        Across();
        Presses();
        Others();
        Meanwhile();
    }

    private static void Settle()
    {
        for (int i = 0; i < 30; i++)
        {
            Application.DoEvents();
            Thread.Sleep(OperatingSystem.IsWindows() ? 15 : 1);
        }
    }

    private static void Say(string what)
    {
        if (Log.Count == 0 || Log[^1] != what)
        {
            Log.Add(what);
        }
    }

    /// <summary>Both boxes as they were, "two" chosen and bold in the first, the hand's work, and how both stand after.</summary>
    private static void Step(string asked, Action does, Action? before = null)
    {
        foreach (RichTextBox box in new[] { From, To })
        {
            (box.ReadOnly, box.EnableAutoDragDrop, box.AllowDrop) = (false, true, false);
            box.Clear();
            box.Text = Words;
        }
        From.Select(Two, 3);
        From.SelectionFont = new Font(From.Font, FontStyle.Bold);
        To.Select(0, 0);
        From.Focus();
        before?.Invoke();
        foreach (RichTextBox box in new[] { From, To })
        {
            Places[box] = [.. Enumerable.Range(0, Words.Length + 1).Select(box.GetPositionFromCharIndex)];
        }
        From.ClearUndo();
        To.ClearUndo();
        Settle();
        Log.Clear();
        Clicks.Hand(does);
        Settle();
        Program.Tell(asked, $"{Stands(From)}; {Stands(To)}; keys in {(From.Focused ? "from" : To.Focused ? "to" : "neither")}; {string.Join(" | ", Log)}");
        int undone = 0;
        while (From.CanUndo && undone < 9)
        {
            From.Undo();
            undone++;
        }
        Program.Tell($"{asked}, undone", $"{undone} times: {Stands(From)}");
        (given, answers, meanwhile) = ("given", null, null);
    }

    private static string Stands(RichTextBox box)
    {
        (int start, int length) = (box.SelectionStart, box.SelectionLength);
        return $"{box.Name} [{box.Text.Replace("\n", "/", StringComparison.Ordinal)}] {start}+{length} {(box.SelectionFont is { } font ? font.Bold ? "bold" : "plain" : "mixed")}";
    }

    private const int Rest = 200;

    /// <summary>The mouse goes there and rests.</summary>
    private static void Go(Control over, Point at)
    {
        Typing.MoveOver(Handles[over], at.X, at.Y);
        Thread.Sleep(Rest);
    }

    private static Point At(RichTextBox box, int character) => Places[box][character] + new Size(1, 6);

    private static void Button(uint which)
    {
        Typing.Button(which);
        Thread.Sleep(Rest);
    }

    private static void Keep(ushort key, bool up)
    {
        Typing.Send(key, up);
        Thread.Sleep(Rest);
    }

    /// <summary>Presses on the chosen word, goes some way and on to where it is to be dropped.</summary>
    private static void Drag(Control over, Point to)
    {
        Go(From, At(From, Two + 1));
        Button(LeftDown);
        Go(From, At(From, Two + 1) + new Size(12, 0));
        Go(over, to);
    }

    private static void Within()
    {
        Step("moved within", () => { Drag(From, At(From, Five)); Button(LeftUp); });
        Step("copied within", () => { Drag(From, At(From, Five)); Keep(Control, up: false); Button(LeftUp); Keep(Control, up: true); });
        Step("copied by a key that is let go again", () => { Drag(From, At(From, Five)); Keep(Control, up: false); Keep(Control, up: true); Button(LeftUp); });
        Step("moved to before it", () => { Drag(From, At(From, 0)); Button(LeftUp); });
        Step("dropped on itself", () => { Drag(From, At(From, Two + 2)); Button(LeftUp); });
        Step("dropped at its own end", () => { Drag(From, At(From, Two + 3)); Button(LeftUp); });
        Step("dropped under the last line", () => { Drag(From, new Point(100, 60)); Button(LeftUp); });
        Step("taken back by Escape", () => { Drag(From, At(From, Five)); Keep(Escape, up: false); Keep(Escape, up: true); Button(LeftUp); });
        Step("moved within a box read only", () => { Drag(From, At(From, Five)); Button(LeftUp); }, () => From.ReadOnly = true);
        Step("moved over two lines", () => { Drag(From, At(From, Five + 5)); Button(LeftUp); }, () => From.Select(2, 14));
    }

    private static void Across()
    {
        Step("moved to the other", () => { Drag(To, At(To, Five)); Button(LeftUp); });
        Step("copied to the other", () => { Drag(To, At(To, Five)); Keep(Control, up: false); Button(LeftUp); Keep(Control, up: true); });
        Step("moved onto what is chosen in the other", () => { Drag(To, At(To, Five + 1)); Button(LeftUp); }, () => To.Select(Five, 4));
        Step("over the other and back", () => { Drag(To, At(To, Five)); Go(From, At(From, 0)); Button(LeftUp); });
        Step("to one read only", () => { Drag(To, At(To, Five)); Button(LeftUp); }, () => To.ReadOnly = true);
        Step("out of one read only", () => { Drag(To, At(To, Five)); Button(LeftUp); }, () => From.ReadOnly = true);
        Step("to one that takes drops by itself alone", () => { Drag(To, At(To, Five)); Button(LeftUp); }, () => (To.EnableAutoDragDrop, To.AllowDrop) = (false, true));
        Step("to one that takes none", () => { Drag(To, At(To, Five)); Button(LeftUp); }, () => To.EnableAutoDragDrop = false);
        Step("out of one that doesn't drag", () => { Drag(To, At(To, Five)); Button(LeftUp); }, () => From.EnableAutoDragDrop = false);
        Step("out of one that only takes drops", () => { Drag(To, At(To, Five)); Button(LeftUp); }, () => (From.EnableAutoDragDrop, From.AllowDrop) = (false, true));
        Step("to one that says no", () => { Drag(To, At(To, Five)); Button(LeftUp); }, () => answers = DragDropEffects.None);
        Step("to one that says copy", () => { Drag(To, At(To, Five)); Button(LeftUp); }, () => answers = DragDropEffects.Copy);
        Step("to a panel", () => { Drag(Takes, new Point(20, 20)); Button(LeftUp); });
        Step("to a panel that moves it", () => { Drag(Takes, new Point(20, 20)); Button(LeftUp); }, () => answers = DragDropEffects.Move);
    }

    private static void Presses()
    {
        const int Farthest = 8;
        Step("a press on it", () => { Go(From, At(From, Two + 1)); Button(LeftDown); Button(LeftUp); });
        Step("a press on it, held a while", () => { Go(From, At(From, Two + 1)); Button(LeftDown); Thread.Sleep(3 * Rest); Button(LeftUp); });
        for (int far = 1; far <= Farthest; far++)
        {
            int across = far;
            Step($"pressed and moved by {across}", () => { Go(From, At(From, Two + 1)); Button(LeftDown); Go(From, At(From, Two + 1) + new Size(across, 0)); Button(LeftUp); });
        }
        Step("pressed beside it and dragged over it", () => { Go(From, At(From, 0)); Button(LeftDown); Go(From, At(From, Two + 1)); Button(LeftUp); });
        Step("one that doesn't drag", () => { Drag(From, At(From, Five)); Button(LeftUp); }, () => From.EnableAutoDragDrop = false);
        Step("one that only takes drops", () => { Drag(From, At(From, Five)); Button(LeftUp); }, () => (From.EnableAutoDragDrop, From.AllowDrop) = (false, true));
    }

    /// <summary>The box it is dragged out of is another as it comes to the other.</summary>
    private static void Meanwhile()
    {
        foreach ((string what, Action does) in new (string, Action)[]
                 {
                     ("a line comes before it", () => Put(0, 0, "top\n")), ("a word before it goes", () => Put(0, 4, string.Empty)), ("a line before it, and it is chosen again", () => { Put(0, 0, "top\n"); From.Select(Two + 4, 3); }),
                     ("its middle goes", () => Put(Two + 1, 1, string.Empty)), ("it goes", () => Put(Two, 3, string.Empty)), ("something comes behind it", () => Put(Five, 0, "new ")), ("all is set anew", () => From.Text = "uno dos tres\ncuatro cinco"),
                     ("another word is chosen", () => From.Select(Five, 4)), ("something comes right before it", () => Put(Two, 0, "x")), ("something comes right behind it", () => Put(Two + 3, 0, "x")),
                 })
        {
            Step($"moved to the other, and {what}", () => { Drag(To, At(To, Five)); Button(LeftUp); }, () => meanwhile = does);
        }

        static void Put(int at, int length, string text)
        {
            From.Select(at, length);
            From.SelectedText = text;
        }
    }

    private static void Others()
    {
        void Give(RichTextBox to)
        {
            Go(Gives, new Point(20, 20));
            Button(LeftDown);
            Go(Gives, new Point(40, 20));
            Go(to, At(to, Five));
            Button(LeftUp);
        }

        Step("another control's text", () => Give(To));
        Step("another control's text copied", () => { Keep(Control, up: false); Give(To); Keep(Control, up: true); });
        Step("another control's file", () => Give(To), () => given = new DataObject(DataFormats.FileDrop, new[] { @"C:\Windows\win.ini" }));
        Step("another control's rich text", () => Give(To), () => given = new DataObject(DataFormats.Rtf, @"{\rtf1\ansi plain {\b bold}}"));
        Step("another control's number", () => Give(To), () => given = 5);
        Step("another control's text to one that takes drops by itself alone", () => Give(To), () => (To.EnableAutoDragDrop, To.AllowDrop) = (false, true));
    }
}
