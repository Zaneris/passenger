namespace Win32Asks;

/// <summary>What Windows Forms' number boxes, sliders and tabs come to and tell their program of as a person steps through them, by the system's own
/// keys and mouse (SendInput): after each step the value or the tab, and the events in their order.</summary>
internal static class Stepping
{
    private const ushort Tab = 0x09, Enter = 0x0D, Shift = 0x10, Control = 0x11, Space = 0x20, PageUp = 0x21, PageDown = 0x22, End = 0x23, Home = 0x24, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28;
    private const uint LeftDown = 0x2, LeftUp = 0x4;

    private static readonly List<string> Log = [];

    private static string about = string.Empty;
    private static Func<string> stands = () => string.Empty;

    public static void Ask()
    {
        using Form form = new() { Text = "Stepping", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(780, 400), TopMost = true };
        NumericUpDown number = new() { Name = "number", Bounds = new Rectangle(10, 10, 100, 23), Minimum = -5, Maximum = 20, Value = 3 };
        NumericUpDown money = new() { Name = "money", Bounds = new Rectangle(120, 10, 100, 23), DecimalPlaces = 2, Increment = 0.25m, ThousandsSeparator = true, Maximum = 5000, Value = 999.5m };
        DomainUpDown words = new() { Name = "words", Bounds = new Rectangle(230, 10, 100, 23), Wrap = true };
        words.Items.AddRange(new[] { "one", "two", "three" });
        TrackBar slider = new() { Name = "slider", Bounds = new Rectangle(10, 50, 200, 45), Maximum = 20, Value = 5 };
        TrackBar upright = new() { Name = "upright", Bounds = new Rectangle(400, 50, 45, 150), Maximum = 100, SmallChange = 2, LargeChange = 10, TickFrequency = 10, Orientation = Orientation.Vertical };
        TabControl tabs = Tabs("tabs", new Rectangle(10, 110, 180, 80), "First", "Second", "Third", "Fourth", "Fifth");
        TabControl rows = Tabs("rows", new Rectangle(200, 110, 180, 120), "First", "Second", "Third", "Fourth", "Fifth");
        rows.Multiline = true;
        TabControl left = Tabs("left", new Rectangle(10, 240, 180, 140), "First", "Second", "Third");
        left.Alignment = TabAlignment.Left;
        TabControl refuses = Tabs("refuses", new Rectangle(200, 240, 180, 80), "First", "Second", "Third");
        refuses.Selecting += (_, asked) => asked.Cancel = asked.TabPageIndex == 1;
        TabControl right = Tabs("right", new Rectangle(390, 240, 180, 140), "First", "Second", "Third");
        right.Alignment = TabAlignment.Right;
        TabControl foot = Tabs("foot", new Rectangle(580, 240, 180, 140), "First", "Second", "Third", "Fourth", "Fifth");
        (foot.Alignment, foot.Multiline) = (TabAlignment.Bottom, true);
        TabControl buttons = Tabs("buttons", new Rectangle(460, 10, 180, 100), "First", "Second", "Third", "Fourth", "Fifth");
        buttons.Appearance = TabAppearance.Buttons;
        form.Controls.AddRange([number, money, words, slider, upright, tabs, rows, left, refuses, right, foot, buttons]);
        foreach (Control each in form.Controls)
        {
            each.KeyDown += (_, key) => Log.Add($"down:{key.KeyData}");
            each.KeyUp += (_, key) => Log.Add($"up:{key.KeyCode}");
            each.Enter += (_, _) => Log.Add($"enter:{each.Name}");
            each.Leave += (_, _) => Log.Add($"leave:{each.Name}");
            each.TextChanged += (_, _) => Log.Add("text");
            each.MouseDown += (_, _) => Log.Add("pressed");
            each.MouseUp += (_, _) => Log.Add("let go");
        }
        number.ValueChanged += (_, _) => Log.Add($"value:{number.Value}");
        money.ValueChanged += (_, _) => Log.Add($"value:{money.Value}");
        words.SelectedItemChanged += (_, _) => Log.Add($"item:{words.SelectedIndex}");
        foreach (TrackBar each in new[] { slider, upright })
        {
            each.Scroll += (_, _) => Log.Add($"scroll:{each.Value}");
            each.ValueChanged += (_, _) => Log.Add($"value:{each.Value}");
        }
        form.Show();
        form.Activate();
        Numbers(number, money, words);
        Slides(slider, upright);
        foreach (TabControl each in new[] { tabs, rows, left, refuses, right, foot, buttons })
        {
            Turns(each);
        }
    }

    private static TabControl Tabs(string name, Rectangle bounds, params string[] titles)
    {
        TabControl made = new() { Name = name, Bounds = bounds };
        made.TabPages.AddRange([.. titles.Select(title => new TabPage(title) { Controls = { new Button { Text = title, Bounds = new Rectangle(5, 5, 70, 23) } } })]);
        made.Deselecting += (_, asked) => Log.Add($"leaving:{asked.TabPageIndex}");
        made.Deselected += (_, told) => Log.Add($"left:{told.TabPageIndex}");
        made.Selecting += (_, asked) => Log.Add($"choosing:{asked.TabPageIndex}");
        made.Selected += (_, told) => Log.Add($"chosen:{told.TabPageIndex}");
        made.SelectedIndexChanged += (_, _) => Log.Add($"tab:{made.SelectedIndex}");
        return made;
    }

    private static void On(Control given, Func<string> say)
    {
        (about, stands) = (given.Name, say);
        given.Focus();
        Typing.Pump();
    }

    private static void Step(string asked, Action does)
    {
        Typing.Pump();
        Log.Clear();
        does();
        Typing.Pump();
        Program.Tell($"{about}: {asked}", $"{stands()}: {string.Join(' ', Log)}");
    }

    private static void Press(Control on, int x, int y, int holds = 0)
    {
        Typing.MoveOver(on.Handle, x, y);
        Typing.Button(LeftDown);
        if (holds > 0)
        {
            Typing.Pump(holds);
        }
        Typing.Button(LeftUp);
    }

    private static void Numbers(NumericUpDown number, NumericUpDown money, DomainUpDown words)
    {
        On(number, () => $"{number.Value} '{number.Text}'");
        Control arrows = number.Controls[0];
        Step("Up", () => Typing.Key(Up));
        Step("Down twice", () => { Typing.Key(Down); Typing.Key(Down); });
        Step("its upper arrow", () => Press(arrows, arrows.Width / 2, 3));
        Step("its lower arrow", () => Press(arrows, arrows.Width / 2, arrows.Height - 3));
        Step("the wheel up", () => { Typing.MoveOver(number.Handle, 10, 10); Typing.Turn(120); });
        Step("the wheel down", () => Typing.Turn(-120));
        Step("typed", () => { Typing.Key('A', Control); Typing.Type("17"); });
        Step("Enter", () => Typing.Key(Enter));
        Step("typed too much", () => { Typing.Key('A', Control); Typing.Type("99"); });
        Step("left", () => Typing.Key(Tab));
        Step("back", () => Typing.Key(Tab, Shift));
        Step("Up at its most", () => Typing.Key(Up));
        Step("letters", () => Typing.Type("ab"));
        Step("nothing typed and left", () => { Typing.Key('A', Control); Typing.Key(0x2E); Typing.Key(Tab); });
        On(money, () => $"{money.Value} '{money.Text}'");
        Step("Up", () => Typing.Key(Up));
        Step("Up again", () => Typing.Key(Up));
        Step("typed", () => { Typing.Key('A', Control); Typing.Type("1234.5"); Typing.Key(Enter); });
        On(words, () => $"{words.SelectedIndex} '{words.Text}'");
        Step("Down", () => Typing.Key(Down));
        Step("Down again", () => Typing.Key(Down));
        Step("Down thrice", () => { Typing.Key(Down); Typing.Key(Down); Typing.Key(Down); });
        Step("Up", () => Typing.Key(Up));
    }

    private static void Slides(TrackBar slider, TrackBar upright)
    {
        foreach (TrackBar each in new[] { slider, upright })
        {
            On(each, () => $"{each.Value}");
            foreach ((string name, ushort key) in new[] { ("Right", Right), ("Left", Left), ("Up", Up), ("Down", Down), ("PageUp", PageUp), ("PageDown", PageDown), ("End", End), ("Home", Home) })
            {
                Step(name, () => Typing.Key(key));
            }
            Step("Right by the program and the key", () => { each.Value = 10; Typing.Key(Right); });
            Step("a press beside its thumb", () => Press(each, each.Width - 15, each.Height - 15));
            Step("a press before its thumb", () => Press(each, 15, 15));
            Step("the wheel up", () => { Typing.MoveOver(each.Handle, 20, 15); Typing.Turn(120); });
            Step("the wheel down", () => Typing.Turn(-120));
            Step("a press beside its thumb held", () => Press(each, each.Orientation == Orientation.Vertical ? 15 : each.Width - 15, each.Orientation == Orientation.Vertical ? each.Height - 15 : 15, holds: 100));
            Step("a press on its thumb", () => Pressed(each));
            Step("its thumb dragged", () => Drag(each));
        }
    }

    private static void Pressed(TrackBar bar)
    {
        Rectangle thumb = ThumbOf(bar);
        Press(bar, thumb.X + 1, thumb.Y + 5);
    }

    /// <summary>The thumb as Windows says it lies (TBM_GETTHUMBRECT).</summary>
    private static unsafe Rectangle ThumbOf(TrackBar bar)
    {
        const uint ThumbPlace = 0x419;
        Native.RECT thumb;
        Native.SendMessageW(bar.Handle, ThumbPlace, 0, (nint)(&thumb));
        return Rectangle.FromLTRB(thumb.Left, thumb.Top, thumb.Right, thumb.Bottom);
    }

    private static void Drag(TrackBar bar)
    {
        const int Far = 40;
        bar.Value = bar.Maximum / 2;
        Rectangle thumb = ThumbOf(bar);
        (int x, int y) = ((thumb.Left + thumb.Right) / 2, (thumb.Top + thumb.Bottom) / 2);
        bool isUpright = bar.Orientation == Orientation.Vertical;
        Typing.MoveOver(bar.Handle, x, y);
        Typing.Button(LeftDown);
        for (int gone = Far / 4; gone <= Far; gone += Far / 4)
        {
            Typing.MoveOver(bar.Handle, isUpright ? x : x + gone, isUpright ? y + gone : y);
        }
        Typing.Button(LeftUp);
    }

    private static void Say(TabControl tabs, string asked, int x) => Step(asked, () =>
    {
        Press(tabs, x, 10);
        Log.Add(tabs.GetTabRect(0).ToString());
    });

    /// <summary>What Windows puts at the end of tabs there is no room for, and where.</summary>
    private static unsafe string Arrows(TabControl tabs)
    {
        const uint Child = 5, Next = 2;
        for (nint window = Native.GetWindow(tabs.Handle, Child); window != 0; window = Native.GetWindow(window, Next))
        {
            if (System.Windows.Forms.Control.FromHandle(window) is null)
            {
                Native.RECT at;
                Native.GetWindowRect(window, &at);
                Point corner = tabs.PointToClient(new Point(at.Left, at.Top));
                return $"{corner.X},{corner.Y} {at.Right - at.Left}x{at.Bottom - at.Top}";
            }
        }
        return "none";
    }

    private static void Turns(TabControl tabs)
    {
        On(tabs, () => $"{tabs.SelectedIndex}{(tabs.Focused ? " focus" : string.Empty)}");
        Step("Right", () => Typing.Key(Right));
        Step("Down", () => Typing.Key(Down));
        Step("Left", () => Typing.Key(Left));
        Step("Up", () => Typing.Key(Up));
        Step("End", () => Typing.Key(End));
        Step("Right at the last", () => Typing.Key(Right));
        Step("Home", () => Typing.Key(Home));
        Step("Left at the first", () => Typing.Key(Left));
        Step("Control+Tab", () => Typing.Key(Tab, Control));
        Step("Control+Shift+Tab", () => Typing.Key(Tab, Control, Shift));
        Step("Control+PageDown", () => Typing.Key(PageDown, Control));
        Step("Control+PageUp", () => Typing.Key(PageUp, Control));
        Step("Space", () => Typing.Key(Space));
        for (int i = tabs.TabCount - 1; i >= 0; i--)
        {
            Rectangle at = tabs.GetTabRect(i);
            if (at.Right < tabs.Width - 40 || tabs.Multiline)
            {
                int pressed = i;
                Step($"a press on {pressed}", () => Press(tabs, at.Left + 5, at.Top + 5));
            }
        }
        Step("a press beside them", () => Press(tabs, tabs.Width - 3, tabs.Height - 3));
        if (!tabs.Multiline)
        {
            Say(tabs, "the arrow on at its end", tabs.Width - 8);
            Say(tabs, "the arrow on again", tabs.Width - 8);
            Say(tabs, "the arrow on thrice", tabs.Width - 8);
            Say(tabs, "the arrow back", tabs.Width - 28);
            Step("End, and where the first is", () => { Typing.Key(End); Log.Add(tabs.GetTabRect(0).ToString()); });
            Step("Home, and where the first is", () => { Typing.Key(Home); Log.Add(tabs.GetTabRect(0).ToString()); });
            Step("the arrows' window", () => Log.Add(Arrows(tabs)));
        }
        Step("Tab into its page", () => Typing.Key(Tab));
        Step("Control+Tab in its page", () => Typing.Key(Tab, Control));
        Step("back on them, Right, then Space", () => { tabs.Focus(); Typing.Key(Right); Typing.Key(Space); });
        Step("Left, then Enter", () => { Typing.Key(Left); Typing.Key(Enter); });
    }
}
