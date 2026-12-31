using System.Globalization;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What Windows Forms' list boxes choose, show and tell their program of as a person uses them by the system's own keys and mouse (SendInput): after
/// each step the rows chosen, the one the keys are at, the first shown, and the events in their order.</summary>
internal static unsafe class Lists
{
    internal const ushort Enter = 0x0D, Shift = 0x10, ControlKey = 0x11, Alt = 0x12, Escape = 0x1B, Space = 0x20, PageUp = 0x21, PageDown = 0x22, End = 0x23, Home = 0x24, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, Tab = 0x09,
        Back = 0x08, F4 = 0x73;

    internal const uint LeftDown = 0x2, LeftUp = 0x4, RightDown = 0x8, RightUp = 0x10;

    /// <summary>Longer than two presses may be apart to be one, and than the letters typed one after another are looked for together.</summary>
    private const int Apart = 700, LongApart = 3000;

    /// <summary>Until a list the mouse is held beside has come to its end.</summary>
    private const int Long = 200;

    internal static readonly string[] Fruits =
    [
        "Apple", "Apricot", "Banana", "Blackberry", "Blueberry", "Cherry", "Cranberry", "Date", "Fig", "Grape", "Guava", "Kiwi", "Lemon", "Lime", "Mango", "Melon", "Nectarine", "Orange", "Papaya", "Peach",
    ];

    internal static readonly List<string> Log = [];

    private static string about = string.Empty;
    private static Func<string> stands = () => string.Empty;

    public static void Ask()
    {
        using Form form = new() { Text = "Lists", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(560, 470), TopMost = true };
        ListBox one = new() { Name = "one", Bounds = new Rectangle(10, 10, 120, 94) };
        ListBox many = new() { Name = "many", Bounds = new Rectangle(140, 10, 120, 94), SelectionMode = SelectionMode.MultiExtended };
        ListBox each = new() { Name = "each", Bounds = new Rectangle(270, 10, 120, 94), SelectionMode = SelectionMode.MultiSimple };
        ListBox none = new() { Name = "none", Bounds = new Rectangle(400, 10, 120, 94), SelectionMode = SelectionMode.None };
        ListBox columns = new() { Name = "columns", Bounds = new Rectangle(10, 120, 200, 77), MultiColumn = true, ColumnWidth = 60 };
        ListBox wide = new() { Name = "wide", Bounds = new Rectangle(220, 120, 120, 94), HorizontalScrollbar = true };
        ListBox drawn = new() { Name = "drawn", Bounds = new Rectangle(350, 120, 120, 94), DrawMode = DrawMode.OwnerDrawVariable };
        CheckedListBox checks = new() { Name = "checks", Bounds = new Rectangle(10, 230, 120, 94) };
        CheckedListBox once = new() { Name = "once", Bounds = new Rectangle(140, 230, 120, 94), CheckOnClick = true };
        ListBox few = new() { Name = "few", Bounds = new Rectangle(270, 230, 120, 94) };
        ListBox sorted = new() { Name = "sorted", Bounds = new Rectangle(400, 230, 120, 94), Sorted = true };
        Dictionary<int, DrawItemState> states = [];
        drawn.MeasureItem += (_, asked) => asked.ItemHeight = asked.Index % 2 == 0 ? 15 : 30;
        drawn.DrawItem += (_, asked) => states[asked.Index] = asked.State;
        form.Controls.AddRange([one, many, each, none, columns, wide, drawn, checks, once, few, sorted]);
        foreach (ListBox list in form.Controls)
        {
            Hears(list);
            list.SelectedIndexChanged += (_, _) => Log.Add($"index:{list.SelectedIndex}");
            list.Items.AddRange(list == few ? ["One", "Two", "Three"] : list == wide ? [.. Fruits.Select(fruit => $"{fruit}, one of the many fruits there are")] : list == sorted ? [.. Fruits.Reverse()] : Fruits);
        }
        foreach (CheckedListBox list in new[] { checks, once })
        {
            list.ItemCheck += (_, told) => Log.Add($"check:{told.Index}:{told.NewValue}");
        }
        form.Show();
        form.Activate();
        One(one, sorted);
        Few(few);
        Many(many);
        Each(each);
        None(none);
        Columns(columns);
        Wide(wide);
        Drawn(drawn, states);
        Checks(checks);
        Once(once);
        one.Focus();
        On(one, () => Chosen(one));
        Step("the keys go", () => form.ActiveControl = null);
    }

    /// <summary>What every control tells of the keys and the mouse.</summary>
    internal static void Hears(Control each)
    {
        each.KeyDown += (_, key) => Log.Add($"down:{key.KeyData}");
        each.KeyPress += (_, key) => Log.Add($"press:{(int)key.KeyChar:X}");
        each.KeyUp += (_, key) => Log.Add($"up:{key.KeyCode}");
        each.Enter += (_, _) => Log.Add($"enter:{each.Name}");
        each.Leave += (_, _) => Log.Add($"leave:{each.Name}");
        each.MouseDown += (_, _) => Log.Add("mousedown");
        each.MouseUp += (_, _) => Log.Add("mouseup");
        each.Click += (_, _) => Log.Add("click");
        each.DoubleClick += (_, _) => Log.Add("doubleclick");
    }

    internal static void On(Control given, Func<string> say)
    {
        (about, stands) = (given.Name, say);
        given.Focus();
        Typing.Pump();
    }

    internal static void Step(string asked, params ushort[] keys) => Step(asked, () => Array.ForEach(keys, key => Typing.Key(key)));

    /// <summary>What is taken out of what was heard before it is told, as it comes at one time and not at another.</summary>
    internal static Action Tidies { get; set; } = () => { };

    internal static void Step(string asked, Action does)
    {
        Typing.Pump();
        Log.Clear();
        Program.At = $"{about}: {asked}";
        does();
        Typing.Pump();
        Tidies();
        Program.Tell($"{about}: {asked}", $"{stands()}: {string.Join(' ', Log)}");
    }

    internal static void Press(uint down = LeftDown, uint up = LeftUp)
    {
        Typing.Button(down);
        Typing.Button(up);
    }

    internal static void Held(ushort key, Action does)
    {
        Typing.Send(key, up: false);
        does();
        Typing.Send(key, up: true);
        Typing.Pump(1);
    }

    private static string Chosen(ListBox list)
    {
        const uint CaretIndex = 0x19F;
        return string.Create(CultureInfo.InvariantCulture, $"chosen {string.Join(',', list.SelectedIndices.Cast<int>())} at {SendMessageW(list.Handle, CaretIndex, 0, 0)} top {list.TopIndex}{(list is CheckedListBox marked ? $" checked {string.Join(',', marked.CheckedIndices.Cast<int>())}" : "")}{(list.Focused ? "" : " no keys")}");
    }

    /// <summary>The mouse on a row, by the left of its words.</summary>
    private static void Over(ListBox list, int row, int across = 30)
    {
        Rectangle at = list.GetItemRectangle(row);
        Typing.MoveOver(list.Handle, at.X + across, at.Y + 7);
    }

    private static void PressOn(ListBox list, int row, int across = 30)
    {
        Over(list, row, across);
        Press();
    }

    /// <summary>A step by itself: what was pressed or typed before it is too long ago to go with it.</summary>
    private static void Alone(string asked, Action does)
    {
        Thread.Sleep(Apart);
        Step(asked, does);
    }

    private static void One(ListBox one, ListBox sorted)
    {
        On(one, () => Chosen(one));
        Step("the keys come", () => { });
        Step("Down with none chosen", Down);
        Step("Down", Down);
        Step("Up", Up);
        Step("Up at the first", Up);
        Step("Right", Right);
        Step("Left", Left);
        Step("PageDown", PageDown);
        Step("PageDown again", PageDown);
        Step("PageUp", PageUp);
        Step("End", End);
        Step("Down at the last", Down);
        Step("PageUp from the last", PageUp);
        Step("Home", Home);
        Step("Down with Shift", () => Typing.Key(Down, Shift));
        Step("Down with Control", () => Typing.Key(Down, ControlKey));
        Step("Space", Space);
        Step("Enter", Enter);
        Step("Escape", Escape);
        Letters(one);
        Letters(sorted);
        On(one, () => Chosen(one));
        Alone("Home before the mouse", () => Typing.Key(Home));
        Step("a press held on the fourth", () => { Over(one, 3); Typing.Button(LeftDown); });
        Step("let go", () => Typing.Button(LeftUp));
        Alone("a press on it again", () => PressOn(one, 3));
        Alone("two presses on the second", () => { PressOn(one, 1); Press(); });
        Alone("the right button on the third", () => { Over(one, 2); Press(RightDown, RightUp); });
        Alone("pressed on the first and held", () => { Over(one, 0); Typing.Button(LeftDown); });
        Step("dragged to the third", () => Over(one, 2));
        Step("dragged beside it", () => Typing.MoveOver(one.Handle, -30, 60));
        Step("let go there", () => Typing.Button(LeftUp));
        Alone("dragged below its foot for long", () => { Over(one, 4); Typing.Button(LeftDown); Typing.MoveOver(one.Handle, 30, 120); Typing.Pump(Long); });
        Step("back in it, and let go", () => { Typing.MoveOver(one.Handle, 30, 20); Typing.Button(LeftUp); });
        Alone("the wheel", () => { one.TopIndex = 0; Typing.MoveOver(one.Handle, 30, 20); Typing.Turn(-120); });
        Step("the wheel back", () => Typing.Turn(120));
        Step("the wheel three times", () => { Typing.Turn(-120); Typing.Turn(-120); Typing.Turn(-120); });
        Step("a key after it", Down);
        Step("its bar's lower arrow", () => { one.TopIndex = 0; Clicks.Hand(() => { Typing.MoveOver(one.Handle, one.ClientSize.Width + 8, one.ClientSize.Height - 5); Press(); }); });
        Step("a press below its bar's thumb", () => Clicks.Hand(() => { Typing.MoveOver(one.Handle, one.ClientSize.Width + 8, one.ClientSize.Height - 22); Press(); }));
        Step("chosen by the program", () => one.SelectedIndex = 19);
        Step("chosen by the program above", () => one.SelectedIndex = 3);
        Step("none chosen by the program", () => one.SelectedIndex = -1);
        Step("Down after that", Down);
        Step("the row chosen removed", () => one.Items.RemoveAt(one.SelectedIndex));
        Step("Down after its row went", Down);
        Step("a row put before it", () => one.Items.Insert(0, "Aardvark"));
        Step("Down after that", Down);
        Step("Up after that", Up);
        ListBox fresh = new() { Name = "fresh", Bounds = new Rectangle(0, 0, 40, 40) };
        fresh.Items.AddRange(["One", "Two", "Three"]);
        one.Parent!.Controls.Add(fresh);
        fresh.SelectedIndexChanged += (_, _) => Log.Add($"index:{fresh.SelectedIndex}");
        On(fresh, () => Chosen(fresh));
        Step("Left in one never chosen in", Left);
        one.Parent.Controls.Remove(fresh);
        PutAbove(one.Parent);
        On(one, () => Chosen(one));
        foreach ((string key, ushort number) in new[] { ("Up", Up), ("Left", Left), ("Right", Right), ("PageUp", PageUp), ("PageDown", PageDown), ("End", End), ("Home", Home) })
        {
            one.SelectedIndex = 2;
            one.SelectedIndex = -1;
            Step($"{key} with none chosen", number);
        }
        Step("a row added by its letters among those put anywhere", () => Log.Add(Letters(sorted, 0x181, 0x180, 0x189)));
        nint handle = one.Handle;
        Alone("held below its foot for long, while its thread only waits", () => { one.TopIndex = 0; Clicks.Hand(() => { Typing.MoveOver(handle, 30, 20); Typing.Button(LeftDown); Typing.MoveOver(handle, 30, 120); Typing.Pump(Long); Typing.Button(LeftUp); }); });
    }

    /// <summary>Where a key goes from a chosen row that others were put in above, by which its caret stays behind: as many each time as tells one rule from another.</summary>
    private static void PutAbove(Control holder)
    {
        foreach (SelectionMode mode in new[] { SelectionMode.One, SelectionMode.MultiExtended })
        {
            using ListBox gains = new() { Name = $"gains-{mode}", Bounds = new Rectangle(0, 0, 40, 40), SelectionMode = mode };
            holder.Controls.Add(gains);
            gains.SelectedIndexChanged += (_, _) => Log.Add($"index:{gains.SelectedIndex}");
            foreach (int above in new[] { 1, 2, 3 })
            {
                foreach ((string key, ushort number) in new[] { ("Down", Down), ("Up", Up), ("Right", Right), ("PageDown", PageDown) })
                {
                    gains.Items.Clear();
                    gains.Items.AddRange([.. Enumerable.Range(0, 12).Select(i => $"Row {i}")]);
                    gains.SelectedIndex = 5;
                    for (int i = 0; i < above; i++)
                    {
                        gains.Items.Insert(0, "Above");
                    }
                    On(gains, () => Chosen(gains));
                    Step($"{key} after {above} put above", number);
                    Step($"{key} once more", number);
                }
            }
            holder.Controls.Remove(gains);
        }
    }

    /// <summary>Rows put first whatever their words, and then one that goes by its letters (LB_INSERTSTRING, LB_ADDSTRING): what stands before and behind it.</summary>
    private static unsafe string Letters(ListBox list, uint puts, uint adds, uint reads)
    {
        List<string> told = [];
        char* read = stackalloc char[16];
        foreach (string[] words in new string[][] { ["zz", "aa", "yy"], ["cc", "aa", "zz", "bb"], ["zz"], [] })
        {
            SendMessageW(list.Handle, 0x184, 0, 0);
            for (int i = 0; i < words.Length; i++)
            {
                fixed (char* text = words[i]) { SendMessageW(list.Handle, puts, i, (nint)text); }
            }
            fixed (char* text = "mm") { SendMessageW(list.Handle, adds, 0, (nint)text); }
            told.Add(string.Concat(Enumerable.Range(0, words.Length + 1).Select(i => { SendMessageW(list.Handle, reads, i, (nint)read); return read[0]; })));
        }
        return string.Join(' ', told);
    }

    /// <summary>Letters typed at once are looked for together, or not, and in a sorted list otherwise or not.</summary>
    private static void Letters(ListBox list)
    {
        On(list, () => Chosen(list));
        Step("Home before letters", Home);
        Thread.Sleep(LongApart);
        Step("b", () => Typing.Type("b"));
        Step("b again at once", () => Typing.Type("b"));
        Thread.Sleep(LongApart);
        Step("b l u typed", () => Typing.Type("blu"));
        Thread.Sleep(LongApart);
        Step("c", () => Typing.Type("c"));
        Step("r right behind it", () => Typing.Type("r"));
        Thread.Sleep(LongApart / 2);
        Step("a letter after half as long", () => Typing.Type("a"));
        Step("a letter none begins with", () => Typing.Type("z"));
        Thread.Sleep(LongApart);
        Step("a large letter", () => Typing.Type("M"));
        Step("Backspace after letters", Back);
    }

    private static void Few(ListBox few)
    {
        On(few, () => Chosen(few));
        Step("a press below its last row", () => { Typing.MoveOver(few.Handle, 30, 70); Press(); });
        Alone("a press on its second", () => PressOn(few, 1));
        Alone("a press below its last row again", () => { Typing.MoveOver(few.Handle, 30, 70); Press(); });
        Step("PageDown", PageDown);
        Step("PageUp", PageUp);
        Step("the wheel", () => Typing.Turn(-120));
        Step("emptied", () => few.Items.Clear());
        Step("Down with no rows", Down);
        Step("a press with no rows", () => { Typing.MoveOver(few.Handle, 30, 20); Press(); });
    }

    private static void Many(ListBox many)
    {
        On(many, () => Chosen(many));
        Step("Down with none chosen", Down);
        Step("Down", Down);
        Step("Down twice with Shift", () => { Typing.Key(Down, Shift); Typing.Key(Down, Shift); });
        Step("Up with Shift", () => Typing.Key(Up, Shift));
        Step("Down with Control", () => Typing.Key(Down, ControlKey));
        Step("Down with Control again", () => Typing.Key(Down, ControlKey));
        Step("Space with Control", () => Typing.Key(Space, ControlKey));
        Step("Space with Control again", () => Typing.Key(Space, ControlKey));
        Step("Space", Space);
        Step("Up twice with Shift", () => { Typing.Key(Up, Shift); Typing.Key(Up, Shift); });
        Step("End with Shift", () => Typing.Key(End, Shift));
        Step("Home", Home);
        Step("PageDown with Shift", () => Typing.Key(PageDown, Shift));
        Step("Control+A", () => Typing.Key('A', ControlKey));
        Step("Down after all", Down);
        Step("a letter", () => Typing.Type("a"));
        Alone("Home before the mouse", () => Typing.Key(Home));
        Alone("a press on the second", () => PressOn(many, 1));
        Alone("a press on the fourth with Control", () => Held(ControlKey, () => PressOn(many, 3)));
        Alone("a press on the second with Control", () => Held(ControlKey, () => PressOn(many, 1)));
        Alone("a press on the sixth with Shift", () => Held(Shift, () => PressOn(many, 5)));
        Alone("a press on the first with Shift", () => Held(Shift, () => PressOn(many, 0)));
        Alone("a press on the third", () => PressOn(many, 2));
        Alone("a press on the fifth with Control and Shift", () => Held(ControlKey, () => Held(Shift, () => PressOn(many, 4))));
        Alone("a press on one of the chosen, held", () => { Over(many, 3); Typing.Button(LeftDown); });
        Step("let go", () => Typing.Button(LeftUp));
        Alone("dragged from the second to the fifth, held", () => { Over(many, 1); Typing.Button(LeftDown); Over(many, 4); });
        Step("back to the third", () => Over(many, 2));
        Step("let go there", () => Typing.Button(LeftUp));
        Alone("dragged with Control from the fifth to the sixth", () => Held(ControlKey, () => { Over(many, 4); Typing.Button(LeftDown); Over(many, 5); Typing.Button(LeftUp); }));
        Alone("a press below nothing with Control on one chosen", () => Held(ControlKey, () => PressOn(many, 2)));
        Alone("the right button on the first", () => { Over(many, 0); Press(RightDown, RightUp); });
        Step("chosen by the program", () => { many.ClearSelected(); many.SetSelected(6, true); many.SetSelected(8, true); });
        Step("Down with Shift after that", () => Typing.Key(Down, Shift));
        Step("dragged below its foot for long", () => { many.TopIndex = 0; Over(many, 4); Typing.Button(LeftDown); Typing.MoveOver(many.Handle, 30, 120); Typing.Pump(Long); Typing.Button(LeftUp); });
        Step("End, and Down at the last", End, Down);
        Step("Down at the last with others chosen", () => { many.SetSelected(17, true); many.SetSelected(19, true); Log.Clear(); Typing.Key(Down); });
        Step("one let go of by the program", () => { many.SetSelected(3, true); Log.Clear(); many.SetSelected(17, true); many.SetSelected(3, false); });
        Step("Down with Shift after it", () => Typing.Key(Down, Shift));
    }

    private static void Each(ListBox each)
    {
        On(each, () => Chosen(each));
        Step("Down", Down);
        Step("Space", Space);
        Step("Down twice and Space", Down, Down, Space);
        Step("Space again", Space);
        Step("Down with Shift", () => Typing.Key(Down, Shift));
        Step("Enter", Enter);
        Step("a press on the second", () => PressOn(each, 1));
        Alone("a press on it again", () => PressOn(each, 1));
        Alone("two presses on the fifth", () => { PressOn(each, 4); Press(); });
        Alone("a press on the fourth with Shift", () => Held(Shift, () => PressOn(each, 3)));
        Alone("a press on the first with Control", () => Held(ControlKey, () => PressOn(each, 0)));
        Alone("dragged from the second to the fourth", () => { Over(each, 1); Typing.Button(LeftDown); Over(each, 3); Typing.Button(LeftUp); });
        Step("a letter", () => Typing.Type("c"));
        Step("End", End);
    }

    private static void None(ListBox none)
    {
        On(none, () => Chosen(none));
        Step("Down", Down);
        Step("Space", Space);
        Step("a press on the second", () => PressOn(none, 1));
        Step("the wheel", () => Typing.Turn(-120));
        Step("a letter", () => Typing.Type("c"));
        Step("End", End);
        Step("PageUp", PageUp);
        Step("Up", Up);
    }

    private static void Columns(ListBox columns)
    {
        On(columns, () => $"{Chosen(columns)} fourth {columns.GetItemRectangle(3)}");
        Step("Down with none chosen", Down);
        Step("Down five times", Down, Down, Down, Down, Down);
        Step("Right", Right);
        Step("Left", Left);
        Step("Up", Up);
        Step("PageDown", PageDown);
        Step("PageUp", PageUp);
        Step("End", End);
        Step("Left from the last", Left);
        Step("Right to where there is no row", Right);
        Step("Home", Home);
        Step("Left from the first column", Left);
        Step("a press in the second column", () => { Typing.MoveOver(columns.Handle, 80, 22); Press(); });
        Alone("the wheel", () => Typing.Turn(-120));
        Step("the wheel back", () => Typing.Turn(120));
        Step("its bar's arrow on", () => Clicks.Hand(() => { Typing.MoveOver(columns.Handle, columns.ClientSize.Width - 5, columns.ClientSize.Height + 8); Press(); }));
        Step("Right beside the last row", () => { columns.Items.RemoveAt(19); columns.SelectedIndex = 17; Log.Clear(); Typing.Key(Right); });
        Step("PageDown at the last", () => { Typing.Key(End); Log.Clear(); Typing.Key(PageDown); });
    }

    private static void Wide(ListBox wide)
    {
        On(wide, () =>
        {
            SCROLLINFO held = new() { Size = (uint)sizeof(SCROLLINFO), Mask = 0x17 };
            GetScrollInfo(wide.Handle, 0, &held);
            return $"{Chosen(wide)} across {held.Pos} of {held.Min}-{held.Max}, {held.Page} shown, first {wide.GetItemRectangle(wide.TopIndex)}";
        });
        Step("Down", Down);
        Step("Right", Right);
        Step("its bar's arrow on", () => Clicks.Hand(() => { Typing.MoveOver(wide.Handle, wide.ClientSize.Width - 5, wide.ClientSize.Height + 8); Press(); }));
        Step("a press beside its bar's thumb", () => Clicks.Hand(() => { Typing.MoveOver(wide.Handle, wide.ClientSize.Width - 22, wide.ClientSize.Height + 8); Press(); }));
        Step("Down once it is scrolled", Down);
        Step("Left", Left);
        Step("a press on the third", () => PressOn(wide, 2));
        Step("the wheel with Shift", () => Held(Shift, () => Typing.Turn(-120)));
    }

    /// <summary>The rows that show, each in the state it was drawn in last.</summary>
    private static void Drawn(ListBox drawn, Dictionary<int, DrawItemState> states)
    {
        On(drawn, () => $"{Chosen(drawn)} drawn {string.Join(" ", states.Where(state => state.Value != DrawItemState.None && drawn.GetItemRectangle(state.Key).Height > 0).OrderBy(state => state.Key).Select(state => $"{state.Key}:{state.Value.ToString().Replace(", ", "+", StringComparison.Ordinal)}"))}");
        Step("Down", Down);
        Step("Down again", Down);
        Step("PageDown", PageDown);
        Step("PageDown again", PageDown);
        Step("PageUp", PageUp);
        Step("End", End);
        Step("Home", Home);
        Step("a press on the third", () => PressOn(drawn, 2));
        Step("the wheel", () => Typing.Turn(-120));
        Step("the keys go", () => { drawn.TopIndex = 0; drawn.FindForm()!.ActiveControl = null; });
        Step("and come", () => drawn.Focus());
        Step("off", () => drawn.Enabled = false);
    }

    private static void Checks(CheckedListBox checks)
    {
        On(checks, () => Chosen(checks));
        Step("Down with none chosen", Down);
        Step("Space", Space);
        Step("Space again", Space);
        Step("Down and Space", Down, Space);
        Step("a letter", () => Typing.Type("c"));
        Step("PageDown", PageDown);
        Step("Enter", Enter);
        Step("Home", Home);
        Alone("a press on the third's words", () => PressOn(checks, 2));
        Alone("a press on them again", () => PressOn(checks, 2));
        Alone("a press on the fourth's box", () => PressOn(checks, 3, across: 7));
        Alone("a press on its box again", () => PressOn(checks, 3, across: 7));
        Alone("two presses on the first", () => { PressOn(checks, 0); Press(); });
        Alone("two presses on it once it is chosen", () => { PressOn(checks, 0); Press(); });
        Alone("pressed on the second and dragged to the fourth", () => { Over(checks, 1); Typing.Button(LeftDown); Over(checks, 3); Typing.Button(LeftUp); });
        Alone("a press below its rows", () => { while (checks.Items.Count > 3) { checks.Items.RemoveAt(3); } Log.Clear(); Typing.MoveOver(checks.Handle, 30, 80); Press(); });
    }

    private static void Once(CheckedListBox once)
    {
        On(once, () => Chosen(once));
        Step("a press on the second", () => PressOn(once, 1));
        Alone("a press on it again", () => PressOn(once, 1));
        Alone("a press on the third's box", () => PressOn(once, 2, across: 7));
        Alone("two presses on the first", () => { PressOn(once, 0); Press(); });
        Step("Down and Space", Down, Space);
        Step("the wheel", () => { Typing.MoveOver(once.Handle, 30, 20); Typing.Turn(-120); });
    }
}
