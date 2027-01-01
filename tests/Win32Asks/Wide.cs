using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Windows as wide and as far off as a number can be, which Windows Forms itself asks for: a tree is that wide while it puts its first nodes in, so that no bar comes (#3880).</summary>
internal static unsafe class Wide
{
    private sealed class HeardTree : TreeView
    {
        public List<string> Heard { get; } = [];

        protected override void WndProc(ref Message m)
        {
            const int Sized = 0x5;
            if (m.Msg == Sized)
            {
                Heard.Add($"{(int)m.LParam & 0xFFFF},{(int)m.LParam >> 16}");
            }
            base.WndProc(ref m);
        }
    }

    /// <summary>One that says what it is asked to become (WM_WINDOWPOSCHANGING), and became.</summary>
    private sealed class HeardPanel : Panel
    {
        public List<string> Heard { get; } = [];

        protected override void WndProc(ref Message m)
        {
            const int Changing = 0x46, Changed = 0x47, Across = 4, Wide = 6;
            if (m.Msg is Changing or Changed)
            {
                // WINDOWPOS: two handles, the place and the lengths.
                int* asked = (int*)m.LParam;
                Heard.Add($"{(m.Msg == Changing ? "to be" : "is")} {asked[Across]},{asked[Across + 1]} of {asked[Wide]},{asked[Wide + 1]}");
            }
            base.WndProc(ref m);
        }
    }

    public static void Ask()
    {
        using Form form = new() { Text = "Wide", StartPosition = FormStartPosition.Manual, Location = new Point(200, 60), ClientSize = new Size(620, 400) };
        foreach (bool isShown in new[] { false, true })
        {
            foreach (int left in new[] { 0, 3, 12, 19, 300 })
            {
                foreach (int count in new[] { 3, 40 })
                {
                    Filled(form, left, count, isShown);
                }
            }
            form.Show();
            Typing.Pump();
        }
        Asked(form);
        Made(form);
        foreach ((string name, Func<Control> made) in Kinds)
        {
            Sized(form, name, made);
        }
        Scrolled(form);
    }

    /// <summary>A tree with its nodes in before it is there, in a form that is shown after it or was before.</summary>
    private static void Filled(Form form, int left, int count, bool isShown)
    {
        using HeardTree tree = new() { Bounds = new Rectangle(left, 10, 120, 120) };
        tree.Nodes.AddRange([.. Enumerable.Range(1, count).Select(each => new TreeNode($"{each}"))]);
        form.Controls.Add(tree);
        _ = form.Handle;
        _ = tree.Handle;
        Typing.Pump();
        Program.Tell($"{count} nodes at {left}{(isShown ? " in a form that is up" : string.Empty)}", $"client {tree.ClientSize.Width},{tree.ClientSize.Height} shows {tree.VisibleCount}, sized {string.Join(' ', tree.Heard)}");
    }

    /// <summary>A window asked to be somewhere and so large: where it is and how large then.</summary>
    private static void Asked(Form form)
    {
        using HeardPanel panel = new() { Bounds = new Rectangle(10, 10, 100, 50), BorderStyle = BorderStyle.Fixed3D };
        form.Controls.Add(panel);
        foreach ((int x, int width, int height) in new[] { (12, int.MaxValue, 50), (0, int.MaxValue, 50), (12, 100_000, 50), (-20, int.MaxValue, int.MaxValue), (int.MaxValue, 50, 50), (int.MinValue, 50, 50), (12, 40_000, 40_000), (12, -5, -5), (40_000, 65_535, 65_536), (-40_000, 50, 50) })
        {
            panel.Heard.Clear();
            const uint Keeps = 0x14;
            int taken = SetWindowPos(panel.Handle, 0, x, 10, width, height, Keeps);
            Program.Tell($"a window asked to be at {x} of {width},{height}", $"{taken}: {Stands(panel, form)}, heard {string.Join("; ", panel.Heard)}");
        }
    }

    /// <summary>A window made so large and so far off.</summary>
    private static void Made(Form form)
    {
        foreach ((int x, int width) in new[] { (12, int.MaxValue), (0, 100_000), (40_000, 50), (-40_000, 50), (int.MaxValue, 50) })
        {
            using Panel panel = new() { Bounds = new Rectangle(x, 10, width, 50) };
            form.Controls.Add(panel);
            Program.Tell($"a window made at {x} of {width}", $"{Stands(panel, form)}, {panel.Bounds}");
        }
    }

    private static readonly (string Name, Func<Control> Made)[] Kinds =
    [
        ("panel", () => new Panel { BorderStyle = BorderStyle.FixedSingle }), ("button", () => new Button { Text = "Words" }), ("text", () => new TextBox { Text = "Words" }),
        ("lines", () => new TextBox { Multiline = true, WordWrap = true, ScrollBars = ScrollBars.Both, Text = "Words of some length, and more of them" }), ("rich", () => new RichTextBox { Text = "Words of some length, and more of them" }),
        ("label", () => new Label { Text = "Words" }), ("list", () => With(new ListBox(), list => list.Items.AddRange([.. Enumerable.Range(0, 40).Select(each => $"{each}")]))),
        ("columns", () => With(new ListBox { MultiColumn = true }, list => list.Items.AddRange([.. Enumerable.Range(0, 40).Select(each => $"{each}")]))),
        ("combo", () => With(new ComboBox(), combo => combo.Items.Add("One"))), ("rows", () => Views.Made("rows", default, View.Details)), ("icons", () => Views.Made("icons", default, View.LargeIcon)),
        ("names", () => Views.Made("names", default, View.List)), ("tree", () => With(new TreeView(), tree => tree.Nodes.AddRange([.. Enumerable.Range(0, 40).Select(each => new TreeNode($"{each}"))]))),
        ("across", () => new HScrollBar()), ("track", () => new TrackBar()), ("progress", () => new ProgressBar { Value = 40 }), ("pages", () => With(new TabControl(), tabs => tabs.TabPages.AddRange([new TabPage("One"), new TabPage("Two")]))),
        ("dates", () => new DateTimePicker()), ("strip", () => With(new ToolStrip { Dock = DockStyle.None, AutoSize = false }, strip => strip.Items.Add("One"))),
        ("grid", () => With(new DataGridView(), grid => { grid.Columns.Add("one", "One"); grid.Rows.Add(5); })),
    ];

    private static T With<T>(T made, Action<T> does)
    {
        does(made);
        return made;
    }

    /// <summary>A control of a kind made as wide as a number can be, there before the form knows it and made so after, and back to what it was.</summary>
    private static void Sized(Form form, string name, Func<Control> made)
    {
        using Control control = made();
        control.Bounds = new Rectangle(12, 12, 150, 90);
        form.Controls.Add(control);
        Typing.Pump();
        string before = Stands(control, form);
        foreach (int width in new[] { int.MaxValue, int.MaxValue - 12, 1_000_000, 150 })
        {
            const uint Keeps = 0x14;
            _ = SetWindowPos(control.Handle, 0, 12, 12, width, 90, Keeps);
            control.Invalidate();
            Typing.Pump();
            string now = Stands(control, form);
            Program.Tell($"{name} of {width}", width == 150 ? now == before ? "as before" : $"{now}, before {before}" : now);
        }
    }

    /// <summary>The largest ranges to scroll in.</summary>
    private static void Scrolled(Form form)
    {
        using HScrollBar bar = new() { Bounds = new Rectangle(12, 12, 200, 20), Maximum = int.MaxValue, LargeChange = int.MaxValue / 2 };
        form.Controls.Add(bar);
        bar.Value = int.MaxValue / 3;
        Typing.Pump();
        Program.Tell("a bar to the largest number", $"{bar.Value} of {bar.Maximum} by {bar.LargeChange}");
        using Panel panel = new() { Bounds = new Rectangle(12, 50, 200, 100), AutoScroll = true, AutoScrollMinSize = new Size(int.MaxValue, int.MaxValue) };
        panel.Controls.Add(new Button { Bounds = new Rectangle(12, 12, 50, 20) });
        form.Controls.Add(panel);
        Typing.Pump();
        panel.AutoScrollPosition = new Point(1000, 1000);
        Typing.Pump();
        Program.Tell("a panel to the largest number", $"{panel.AutoScrollPosition} client {panel.ClientSize}");
        using ListBox list = new() { Bounds = new Rectangle(12, 160, 120, 100), HorizontalScrollbar = true, HorizontalExtent = int.MaxValue };
        list.Items.Add("One");
        form.Controls.Add(list);
        Typing.Pump();
        Program.Tell("a list as wide inside", $"client {list.ClientSize}");
        using ListView view = Views.Made("view", new Rectangle(150, 160, 200, 120), View.Details);
        form.Controls.Add(view);
        view.Columns[0].Width = 1_000_000;
        Typing.Pump();
        Program.Tell("a column as wide as a million", $"{view.Columns[0].Width} client {view.ClientSize}");
    }

    private static string Stands(Control control, Form form)
    {
        RECT whole, client;
        GetWindowRect(control.Handle, &whole);
        GetClientRect(control.Handle, &client);
        Point corner = form.PointToScreen(Point.Empty);
        return $"{(long)whole.Left - corner.X},{(long)whole.Top - corner.Y} of {(long)whole.Right - whole.Left},{(long)whole.Bottom - whole.Top}, client {client.Right},{client.Bottom}";
    }
}
