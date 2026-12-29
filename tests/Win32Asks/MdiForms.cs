using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Windows Forms' own windows inside a window (IsMdiContainer, MdiParent): what an app's code is told and in which order, how
/// all stands after, by its calls and by a person's hands, and how it looks.</summary>
internal static class MdiForms
{
    private static readonly List<string> Log = [];
    private static Form parent = new();

    private static void Hear(Form form, string what) => Log.Add($"{form.Name}.{what}");

    private static Form Heard(Form form)
    {
        form.Load += (_, _) => Hear(form, "Load");
        form.Shown += (_, _) => Hear(form, "Shown");
        form.Activated += (_, _) => Hear(form, "Activated");
        form.Deactivate += (_, _) => Hear(form, "Deactivate");
        form.Enter += (_, _) => Hear(form, "Enter");
        form.Leave += (_, _) => Hear(form, "Leave");
        form.GotFocus += (_, _) => Hear(form, "GotFocus");
        form.LostFocus += (_, _) => Hear(form, "LostFocus");
        form.VisibleChanged += (_, _) => Hear(form, $"VisibleChanged({form.Visible})");
        form.SizeChanged += (_, _) => Hear(form, form.WindowState == FormWindowState.Minimized ? "SizeChanged(Minimized)" : $"SizeChanged({form.WindowState} {form.Width},{form.Height})");
        form.LocationChanged += (_, _) => Hear(form, form.WindowState == FormWindowState.Minimized ? "LocationChanged(Minimized)" : $"LocationChanged({form.Left},{form.Top})");
        form.FormClosing += (_, asked) => Hear(form, $"FormClosing({asked.CloseReason})");
        form.FormClosed += (_, asked) => Hear(form, $"FormClosed({asked.CloseReason})");
        return form;
    }

    private static void Open(bool menu = true)
    {
        parent.Dispose();
        parent = Heard(new Form { Name = "parent", Text = "Parent", IsMdiContainer = true, StartPosition = FormStartPosition.Manual, Location = new Point(60, 60), ClientSize = new Size(700, 460), AutoScaleMode = AutoScaleMode.None });
        parent.MdiChildActivate += (_, _) => Hear(parent, $"MdiChildActivate({parent.ActiveMdiChild?.Name ?? "none"})");
        if (menu)
        {
            MenuStrip strip = new() { Name = "strip" };
            ToolStripMenuItem windows = new("&Window") { MergeIndex = 5 };
            strip.Items.AddRange([new ToolStripMenuItem("&File", null, new ToolStripMenuItem("Open"), new ToolStripMenuItem("Exit")) { MergeIndex = 0 }, windows]);
            strip.MdiWindowListItem = windows;
            parent.MainMenuStrip = strip;
            parent.Controls.Add(strip);
        }
        parent.Show();
        parent.Activate();
        Settle();
    }

    /// <summary>A child with two boxes to type in, and a menu of its own that joins its parent's.</summary>
    private static Form Made(string name, bool menu = false, Action<Form>? before = null)
    {
        Form made = Heard(new Form { Name = name, Text = $"Child {name}", ClientSize = new Size(260, 120), AutoScaleMode = AutoScaleMode.None });
        foreach (int i in new[] { 1, 2 })
        {
            TextBox box = new() { Name = $"{name}{i}", Text = $"{name}{i}", Bounds = new Rectangle(10, (30 * i) + 6, 120, 23) };
            box.Enter += (_, _) => Log.Add($"{box.Name}.Enter");
            box.GotFocus += (_, _) => Log.Add($"{box.Name}.GotFocus");
            made.Controls.Add(box);
        }
        if (menu)
        {
            MenuStrip strip = new() { Visible = false };
            strip.Items.Add(new ToolStripMenuItem("&Edit") { MergeAction = MergeAction.Insert, MergeIndex = 1 });
            made.MainMenuStrip = strip;
            made.Controls.Add(strip);
        }
        before?.Invoke(made);
        made.MdiParent = parent;
        return made;
    }

    private static Form Shown(string name, bool menu = false, Action<Form>? before = null)
    {
        Form made = Made(name, menu, before);
        made.Show();
        return made;
    }

    private static void Settle(int rounds = 3)
    {
        for (int i = 0; i < rounds; i++)
        {
            Application.DoEvents();
            Thread.Sleep(OperatingSystem.IsWindows() ? 20 : 1);
        }
    }

    private static string Items(ToolStripItemCollection items) => string.Join(' ', items.Cast<ToolStripItem>().Where(each => each.Available).Select(each =>
        $"{(each is ToolStripSeparator ? "-" : each.Text is { Length: > 0 } text ? text : "sign")}{(each.Alignment == ToolStripItemAlignment.Right ? ">" : "")}{(each.Enabled ? "" : " off")}{(each is ToolStripMenuItem { Checked: true } ? " checked" : "")}"));

    private static string Now()
    {
        MdiClient client = parent.Controls.OfType<MdiClient>().First();
        List<string> children = [.. client.Controls.OfType<Form>().Select(each => $"{each.Name} {each.WindowState} {Stands(each, client)}{(each.Visible ? "" : " hidden")}")];
        long bars = GetWindowLongPtrW(client.Handle, -16) >> 20 & 3;
        Form? active = parent.ActiveMdiChild;
        return $"active {active?.Name ?? "none"} keys {(Control.FromHandle(GetFocus()) is { } keys ? keys.Name.Length > 0 ? keys.Name : keys.GetType().Name : "none")} title '{parent.Text}' client {client.Left},{client.Top},{client.Width},{client.Height} bars {bars} "
            + $"menu [{(parent.MainMenuStrip is { } strip ? Items(strip.Items) : "none")}] [{string.Join("; ", children)}]";
    }

    /// <summary>A form's place and size; a small one's in units of its own from the foot, as Windows gives it the size of a screen's that has a scale.</summary>
    private static string Stands(Form form, MdiClient client) => form.WindowState == FormWindowState.Minimized
        ? $"column {form.Left / form.Width} aside {form.Left % form.Width} row {(client.ClientSize.Height - form.Bottom) / form.Height} above {(client.ClientSize.Height - form.Bottom) % form.Height}"
        : $"{form.Left},{form.Top},{form.Width},{form.Height} in {form.ClientSize.Width},{form.ClientSize.Height}";

    private static void Each(string asked, Action does)
    {
        Program.At = asked;
        Settle();
        Log.Clear();
        does();
        Settle();
        Program.Tell(asked + ", told", string.Join(' ', Log));
        Program.Tell(asked, Now());
    }

    public static void Ask() => Of(Opened, LargeOnes);

    /// <summary>The children small, and laid out together.</summary>
    public static void AskStands() => Of(SmallOnes, Arranged);

    /// <summary>The children by their borders, and closed.</summary>
    public static void AskBorders() => Of(Borders, Closed);

    private static void Of(params Action[] all)
    {
        Array.ForEach(all, each => each());
        parent.Dispose();
    }

    private static void Opened()
    {
        Open();
        Each("a parent with none", () => { });
        Form a = new(), b = new(), c = new();
        Each("the first shown", () => a = Shown("a"));
        Each("the second shown", () => b = Shown("b"));
        Each("a third, with a menu of its own", () => c = Shown("c", menu: true));
        Each("the first activated", () => a.Activate());
        Each("the second brought to the front", () => b.BringToFront());
        Each("the third by Select", () => c.Select());
        Each("a box of the first given the keys", () => a.Controls[1].Focus());
        Program.Tell("its list of windows opened", Listed());
        Each("the active one hidden", () => a.Hide());
        Each("it shown again", () => a.Show());
        Each("one moved past the edge", () => b.Location = new Point(560, 380));
        Each("it moved back", () => b.Location = new Point(20, 20));
        Each("one given its parent once shown", () =>
        {
            Form late = Heard(new Form { Name = "late", Text = "Late", ClientSize = new Size(200, 100), StartPosition = FormStartPosition.Manual, Location = new Point(300, 300) });
            late.Show();
            late.MdiParent = parent;
        });
        foreach (FormStartPosition where in Enum.GetValues<FormStartPosition>())
        {
            Open();
            Each($"started at {where}", () => Shown("a", before: made => (made.StartPosition, made.Location) = (where, new Point(33, 44))));
        }
        Open(menu: false);
        Each("with no menu", () => Shown("a"));
    }

    /// <summary>What a person finds in the list of windows of the parent's menu.</summary>
    private static string Listed()
    {
        ToolStripMenuItem list = parent.MainMenuStrip!.MdiWindowListItem!;
        list.ShowDropDown();
        Settle();
        string told = Items(list.DropDownItems);
        list.HideDropDown();
        Settle();
        return told;
    }

    private static void LargeOnes()
    {
        Open();
        Form a = new(), b = new(), c = new();
        Each("one large as it is made", () => a = Shown("a", before: made => made.WindowState = FormWindowState.Maximized));
        Each("a second beside a large one", () => b = Shown("b", menu: true));
        Each("the first activated while large", () => a.Activate());
        Each("itself again", () => a.WindowState = FormWindowState.Normal);
        Each("large", () => a.WindowState = FormWindowState.Maximized);
        Each("the parent sized while one is large", () => parent.ClientSize = new Size(620, 400));
        Each("a large one's title changed", () => a.Text = "Renamed");
        Each("the parent's title changed", () => parent.Text = "Parent two");
        Each("a large one hidden", () => a.Hide());
        Each("a large one closed", () => b.Close());
        Open(menu: false);
        Each("large with no menu", () => a = Shown("a", before: made => made.WindowState = FormWindowState.Maximized));
        Each("itself again with no menu", () => a.WindowState = FormWindowState.Normal);
        Each("large later with no menu", () => a.WindowState = FormWindowState.Maximized);
        Open();
        Each("large with no boxes", () => a = Shown("a", before: made => (made.WindowState, made.ControlBox) = (FormWindowState.Maximized, false)));
        Each("large with no icon", () => b = Shown("b", before: made => (made.WindowState, made.ShowIcon) = (FormWindowState.Maximized, false)));
        Each("large that can't be made small", () => c = Shown("c", before: made => (made.WindowState, made.MinimizeBox) = (FormWindowState.Maximized, false)));
        Open();
        Each("large by dock", () => a = Shown("a", before: made => (made.FormBorderStyle, made.Dock) = (FormBorderStyle.None, DockStyle.Fill)));
        Each("another by dock", () => b = Shown("b", before: made => (made.FormBorderStyle, made.Dock) = (FormBorderStyle.None, DockStyle.Fill)));
        Each("the first by dock activated", () => a.Activate());
        Each("the parent sized with docked ones", () => parent.ClientSize = new Size(620, 400));
    }

    private static void SmallOnes()
    {
        Open();
        parent.ClientSize = new Size(1100, 460);
        Form a = Shown("a"), b = Shown("b"), c = Shown("c");
        Each("made small", () => c.WindowState = FormWindowState.Minimized);
        Each("a second made small", () => a.WindowState = FormWindowState.Minimized);
        Each("the parent sized with small ones", () => parent.ClientSize = new Size(1000, 400));
        Each("a small one activated", () => c.Activate());
        Each("a small one itself again", () => c.WindowState = FormWindowState.Normal);
        Each("a small one large", () => a.WindowState = FormWindowState.Maximized);
        Each("another activated then", () => b.Activate());
        Each("one shown small", () => Shown("d", before: made => made.WindowState = FormWindowState.Minimized));
    }

    private static void Arranged()
    {
        foreach (MdiLayout layout in Enum.GetValues<MdiLayout>())
        {
            Open();
            Form a = Shown("a"), b = Shown("b"), c = Shown("c", before: made => made.FormBorderStyle = FormBorderStyle.FixedSingle);
            Each($"{layout}", () => parent.LayoutMdi(layout));
            a.WindowState = FormWindowState.Minimized;
            Each($"{layout} with a small one", () => parent.LayoutMdi(layout));
            b.WindowState = FormWindowState.Maximized;
            Each($"{layout} with a large one", () => parent.LayoutMdi(layout));
            c.Close();
            Each($"{layout} after one closed", () => parent.LayoutMdi(layout));
        }
    }

    private static void Borders()
    {
        foreach (FormBorderStyle border in Enum.GetValues<FormBorderStyle>())
        {
            Open();
            Each($"with {border}", () => Shown("a", before: made => made.FormBorderStyle = border));
        }
        Open();
        Each("held to a least size", () => Shown("a", before: made => made.MinimumSize = new Size(400, 300)));
        Each("held to a most size, large", () => Shown("b", before: made => (made.MaximumSize, made.WindowState) = (new Size(300, 200), FormWindowState.Maximized)));
    }

    private static void Closed()
    {
        Open();
        Form a = Shown("a"), b = Shown("b"), c = Shown("c");
        Each("the active one closed", () => c.Close());
        Each("one behind closed", () => a.Close());
        Each("the last closed", () => b.Close());
        Shown("a");
        Form stays = Shown("b");
        void Refuse(object? sender, FormClosingEventArgs asked) => asked.Cancel = true;
        stays.FormClosing += Refuse;
        Each("a parent closed that a child refuses", () => parent.Close());
        stays.FormClosing -= Refuse;
        Log.Clear();
        parent.Close();
        Settle();
        Program.Tell("the parent closed, told", string.Join(' ', Log));
    }

    /// <summary>The same by a person's hands: the title bar, the buttons, the edges and the keys. On Windows it takes a desktop nobody else uses.</summary>
    public static void AskHands()
    {
        const ushort Control = 0x11, Shift = 0x10, Alt = 0x12, F4 = 0x73, F6 = 0x75, Tab = 0x9, Escape = 0x1B, Enter = 0xD, Minus = 0xBD, Right = 0x27, Down = 0x28;
        const int LeftDown = 0x2, LeftUp = 0x4, Between = 700;
        void Hand(string asked, Action does) => Each(asked, () =>
        {
            Clicks.Hand(does, Application.DoEvents);
            Thread.Sleep(OperatingSystem.IsWindows() ? Between : 1);
        });
        void At(Form form, int x, int y)
        {
            Rectangle place = Placed(form);
            SetCursorPos(place.Left + x, place.Top + y);
            Clicks.Pump(1);
        }
        void Press(Form form, int x, int y)
        {
            At(form, x, y);
            Clicks.Press();
        }
        void Drag(Form form, int x, int y, int across, int down)
        {
            Rectangle place = Placed(form);
            At(form, x, y);
            Clicks.Mouse(LeftDown);
            Clicks.Pump(1);
            foreach (int part in new[] { 1, 2, 3 })
            {
                Clicks.Step(() => SetCursorPos(place.Left + x + (across * part / 3), place.Top + y + (down * part / 3)), () => Placed(form));
            }
            Clicks.Mouse(LeftUp);
        }

        // A menu waits for the keys: more of them than it needs, and Alt let go, so that nothing is left open.
        void Leave()
        {
            foreach (int _ in new[] { 1, 2, 3 })
            {
                Clicks.Pump(2);
                Typing.Key(Escape);
            }
        }

        Open();
        parent.TopMost = true;
        Form a = Shown("a", before: From(20, 20)), b = Shown("b", before: From(20, 220)), c = Shown("c", menu: true, before: From(360, 40));
        Hand("a press on the title of one behind", () => Press(a, 130, 14));
        Program.Tell("in front", (GetActiveWindow() == parent.Handle, Form.ModifierKeys));
        Hand("Control+F6", () => Typing.Key(F6, Control));
        Hand("Control+Shift+F6", () => Typing.Key(F6, Control, Shift));
        Hand("Control+Tab", () => Typing.Key(Tab, Control));
        Hand("Control+Shift+Tab", () => Typing.Key(Tab, Control, Shift));
        Hand("a press on a box of one behind", () => Press(b, 60, 80));
        Hand("a press on the ground of one behind", () => Press(c, 220, 140));
        Hand("a press on the client", () => { SetCursorPos(parent.Left + 8 + 330, parent.Top + 31 + 24 + 400); Clicks.Press(); });
        Hand("a title dragged", () => Drag(b, 130, 14, 40, 30));
        Hand("a title dragged past the edge", () => Drag(b, 130, 14, 400, 30));
        Hand("a title dragged back", () => Drag(b, 60, 14, -440, -60));
        Hand("the corner dragged", () => Drag(b, b.Width - 3, b.Height - 3, 50, 30));
        Hand("the left edge dragged", () => Drag(b, 3, 60, 20, 0));
        Hand("the top edge dragged", () => Drag(b, 130, 2, 0, 15));
        Hand("made as small as it goes", () => Drag(b, b.Width - 3, b.Height - 3, -400, -300));
        Hand("a title dragged, then Escape", () =>
        {
            Rectangle place = Placed(c);
            At(c, 130, 14);
            Clicks.Mouse(LeftDown);
            Clicks.Pump(1);
            Clicks.Step(() => SetCursorPos(place.Left + 160, place.Top + 44), () => Placed(c));
            Typing.Key(Escape);
            Clicks.Pump(1);
            Clicks.Mouse(LeftUp);
        });
        Hand("the title pressed twice", () => { Press(c, 130, 14); Clicks.Press(); });
        Hand("Control+F6 while large", () => Typing.Key(F6, Control));
        Hand("the parent's button to be itself again", () => Press(parent, parent.Width - 8 - 30, 31 + 12));
        c.Activate();
        Hand("the button to be large", () => Press(c, c.Width - 8 - 46 - 5, 14));
        Hand("Control+F4 while large", () => Typing.Key(F4, Control));
        parent.ActiveMdiChild!.WindowState = FormWindowState.Normal;
        c = Shown("d", before: From(360, 40));
        Hand("the button to be small", () => Press(c, c.Width - 8 - 81, 14));
        Hand("a small one pressed twice", () => { Press(c, 60, 14); Clicks.Press(); });
        Hand("a press on the icon twice", () => { Press(a, 16, 14); Clicks.Press(); });
        Hand("Control+F4", () => Typing.Key(F4, Control));
        Hand("the button to close", () => { Form active = parent.ActiveMdiChild!; Press(active, active.Width - 8 - 20, 14); });
        c = Shown("e", before: From(360, 40));
        Hand("a button let go of beside it", () => { At(c, c.Width - 8 - 20, 14); Clicks.Mouse(LeftDown); Clicks.Pump(1); At(c, 130, 80); Clicks.Mouse(LeftUp); });
        Hand("Alt+F", () => { Typing.Key((ushort)'F', Alt); Leave(); });
        Hand("Alt+Minus, then Escape", () => { Typing.Key(Minus, Alt); Leave(); });
        Hand("Alt+Minus, moved by the arrows", () => { Typing.Key(Minus, Alt); Clicks.Pump(2); Typing.Key((ushort)'M'); Clicks.Pump(2); Typing.Key(Right); Typing.Key(Down); Typing.Key(Enter); Leave(); });
        Hand("a press on the icon, then Escape", () => { Press(c, 16, 14); Leave(); });
        Open(menu: false);
        parent.TopMost = true;
        c = Shown("a", before: made => made.WindowState = FormWindowState.Maximized);
        Hand("with no menu, the bar's button to be itself again", () => Press(parent, parent.Width - 8 - 30, 31 + 10));

        static Action<Form> From(int x, int y) => made => (made.StartPosition, made.Location) = (FormStartPosition.Manual, new Point(x, y));
    }

    private static Rectangle Placed(Form form) => form.Parent is { } holder ? new Rectangle(holder.PointToScreen(form.Location), form.Size) : form.Bounds;

    /// <summary>The theme's own parts of a frame, each state of them beside the next: what a child's title bar and buttons are drawn from.</summary>
    public static void Parts(string into)
    {
        const int Column = 80, Row = 40, States = 8;
        (int Part, int Width, int Height)[] parts = [(1, 70, 31), (2, 70, 25), (3, 70, 31), (5, 70, 31), (7, 8, 36), (8, 8, 36), (9, 70, 8), (10, 8, 36), (11, 8, 36), (12, 70, 8), (15, 31, 17), (17, 31, 17), (18, 31, 17), (19, 17, 17), (21, 31, 17), (16, 20, 20), (20, 20, 20), (22, 20, 20)];
        using Bitmap picture = new(Column * States, Row * parts.Length);
        using (Graphics g = Graphics.FromImage(picture))
        {
            g.Clear(Color.Magenta);
            for (int row = 0; row < parts.Length; row++)
            {
                for (int state = 1; state <= States; state++)
                {
                    if (System.Windows.Forms.VisualStyles.VisualStyleRenderer.IsElementDefined(System.Windows.Forms.VisualStyles.VisualStyleElement.CreateElement("WINDOW", parts[row].Part, state)))
                    {
                        new System.Windows.Forms.VisualStyles.VisualStyleRenderer("WINDOW", parts[row].Part, state).DrawBackground(g, new Rectangle(((state - 1) * Column) + 2, (row * Row) + 2, parts[row].Width, parts[row].Height));
                    }
                }
            }
        }
        picture.Save(Path.Combine(into, "mdi-parts.png"));
    }

    /// <summary>A parent's client area with its children: one in front and one behind, all their kinds of frame, small ones, and one large.</summary>
    public static void Pictures(string into, bool dark)
    {
        void Take(string name)
        {
            parent.Refresh();
            Settle(OperatingSystem.IsWindows() ? 40 : 3);
            using Bitmap inside = Boxes.Inside(parent.Handle);
            inside.Save(Path.Combine(into, $"{(dark ? "dark-" : "")}{name}.png"));
        }
        Form At(string name, int x, int y, Action<Form>? also = null, bool menu = false) => Shown(name, menu, made =>
        {
            (made.StartPosition, made.Location) = (FormStartPosition.Manual, new Point(x, y));
            also?.Invoke(made);
        });
        Open();
        Take("mdi-none");
        At("behind", 20, 20);
        At("front", 140, 100, menu: true);
        Take("mdi-two");
        At("past", 520, 330);
        Take("mdi-bars");
        parent.MdiChildren[1].WindowState = FormWindowState.Maximized;
        Take("mdi-large");
        Open(menu: false);
        At("large", 10, 10).WindowState = FormWindowState.Maximized;
        Take("mdi-large-no-menu");
        using (Bitmap whole = new(parent.Width, parent.Height))
        {
            using (Graphics g = Graphics.FromImage(whole))
            {
                nint device = g.GetHdc();
                PrintWindow(parent.Handle, device, 2);
                g.ReleaseHdc(device);
            }
            using Bitmap bar = whole.Clone(new Rectangle(8, 31, parent.ClientSize.Width, 24), whole.PixelFormat);
            bar.Save(Path.Combine(into, $"{(dark ? "dark-" : "")}mdi-bar.png"));
        }
        Open();
        At("one", 10, 10).WindowState = FormWindowState.Minimized;
        At("two", 10, 10).WindowState = FormWindowState.Minimized;
        At("three", 100, 60);
        Take("mdi-small");
        Open();
        int row = 0;
        foreach (FormBorderStyle border in Enum.GetValues<FormBorderStyle>())
        {
            int at = row++;
            At(border.ToString(), 10 + (at % 3 * 225), 10 + (at / 3 * 135), made => (made.FormBorderStyle, made.ClientSize) = (border, new Size(190, 80)));
        }
        At("boxless", 235, 280, made => (made.ControlBox, made.ClientSize) = (false, new Size(190, 80)));
        At("smallless", 460, 280, made => (made.MinimizeBox, made.ShowIcon, made.ClientSize) = (false, false, new Size(190, 80)));
        Take("mdi-frames");
        parent.Dispose();
    }
}
