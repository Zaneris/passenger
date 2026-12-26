using static Win32Asks.Lists;

namespace Win32Asks;

/// <summary>What a link, a bar that sizes what it is docked beside and the buttons that go through a table's rows do and tell their program of, by the system's own keys and mouse (SendInput).</summary>
internal static class Links
{
    private const int Apart = 700;

    public static void Ask()
    {
        using Form form = new() { Text = "Links", StartPosition = FormStartPosition.Manual, Location = new Point(200, 120), ClientSize = new Size(600, 360), TopMost = true };
        TextBox text = new() { Name = "text", Bounds = new Rectangle(10, 60, 150, 23) };
        LinkLabel link = new() { Name = "link", Text = "Read the first page or the second one", Bounds = new Rectangle(10, 100, 300, 20) };
        (int first, int second) = (link.Text.IndexOf("first", StringComparison.Ordinal), link.Text.IndexOf("second", StringComparison.Ordinal));
        link.Links.Clear();
        link.Links.Add(first, 5, "one");
        link.Links.Add(second, 6, "two");
        LinkLabel whole = new() { Name = "whole", Text = "&Whole", Bounds = new Rectangle(10, 130, 100, 20) }, off = new() { Name = "off", Text = "Off", Bounds = new Rectangle(120, 130, 100, 20) };
        off.Links[0].Enabled = false;
        Panel holds = new() { Name = "holds", Bounds = new Rectangle(10, 160, 300, 100) };
        Panel left = new() { Name = "left", Dock = DockStyle.Left, Width = 100, BackColor = Color.White }, rest = new() { Name = "rest", Dock = DockStyle.Fill, BackColor = Color.Gainsboro };
        Splitter bar = new() { Name = "bar", Dock = DockStyle.Left, Width = 4, MinSize = 40, MinExtra = 60 };
        holds.Controls.AddRange([rest, bar, left]);
        BindingSource rows = new() { DataSource = new List<string>(["One", "Two", "Three"]) };
        BindingNavigator goes = new(addStandardItems: true) { Name = "goes", BindingSource = rows, GripStyle = ToolStripGripStyle.Hidden };
        form.Controls.AddRange([text, link, whole, off, holds, goes]);
        Hears(text);
        Hears(link);
        Hears(whole);
        link.LinkClicked += (_, told) => Log.Add($"link:{told.Link?.LinkData}:{told.Button}");
        whole.LinkClicked += (_, _) => Log.Add("link:whole");
        off.LinkClicked += (_, _) => Log.Add("link:off");
        bar.SplitterMoving += (_, _) => Log.Add("moving");
        bar.SplitterMoved += (_, _) => Log.Add($"moved:{left.Width}");
        rows.PositionChanged += (_, _) => Log.Add($"row:{rows.Position}");
        form.Show();
        form.Activate();
        OnLinks(form, link, whole, off, first, second);
        On(text, () => $"left {left.Width}");
        OnBar(bar);
        On(text, () => $"row {rows.Position} of {rows.Count} '{goes.PositionItem?.Text}' {goes.CountItem?.Text} {string.Join("", new[] { goes.MoveFirstItem, goes.MovePreviousItem, goes.MoveNextItem, goes.MoveLastItem }.Select(each => each?.Enabled == true ? '+' : '-'))}");
        Through(goes);
    }

    private static void Alone(string asked, Action does)
    {
        Thread.Sleep(Apart);
        Step(asked, does);
    }

    private static void OnLinks(Form form, LinkLabel link, LinkLabel whole, LinkLabel off, int first, int second)
    {
        int Across(int letter) => TextRenderer.MeasureText(link.Text[..letter], link.Font, Size.Empty, TextFormatFlags.NoPadding).Width + 12;
        On(link, () => $"keys {form.ActiveControl?.Name} hand {Cursor.Current == Cursors.Hand} seen {string.Join("", link.Links.Cast<LinkLabel.Link>().Select(each => each.Visited ? '+' : '-'))}");
        Step("Enter", Enter);
        Step("Tab", Tab);
        Step("Enter on the second", Enter);
        Step("Space", Space);
        Step("Left", Left);
        Step("Right", Right);
        Step("Tab past the last", Tab);
        Step("Tab with Shift", () => Typing.Key(Tab, Shift));
        Alone("over the first link", () => Typing.MoveOver(link.Handle, Across(first), 8));
        Alone("a press on it", () => Press());
        Alone("a press between the links", () => { Typing.MoveOver(link.Handle, Across(first + 7), 8); Press(); });
        Alone("a press on the second", () => { Typing.MoveOver(link.Handle, Across(second), 8); Press(); });
        Alone("the right button on it", () => Press(RightDown, RightUp));
        Alone("pressed, and let go beside it", () => { Typing.Button(LeftDown); Typing.MoveOver(link.Handle, Across(first + 7), 8); Typing.Button(LeftUp); });
        Alone("a press on a whole one", () => { Typing.MoveOver(whole.Handle, 12, 8); Press(); });
        Alone("its letter with Alt", () => Typing.Key('W', Alt));
        Alone("a press on one that is off", () => { Typing.MoveOver(off.Handle, 12, 8); Press(); });
    }

    private static void OnBar(Splitter bar)
    {
        void Drag(int by, Action? before = null)
        {
            Typing.MoveOver(bar.Handle, 2, 40);
            Typing.Button(LeftDown);
            Typing.Pump();
            Typing.MoveOver(bar.Handle, 2 + by, 40);
            Typing.Pump();
            before?.Invoke();
            Typing.Button(LeftUp);
        }
        Alone("the bar dragged", () => Drag(50));
        Alone("dragged back past its least", () => Drag(-140));
        Alone("dragged past what must stay beside it", () => Drag(250));
        Alone("dragged, and Escape before it is let go", () => Drag(-60, () => Typing.Key(Escape)));
    }

    private static void Through(BindingNavigator goes)
    {
        void On(ToolStripItem? item)
        {
            Typing.MoveOver(goes.Handle, item!.Bounds.X + (item.Width / 2), item.Bounds.Y + (item.Height / 2));
            Press();
        }
        Alone("a press on the next row's button", () => On(goes.MoveNextItem));
        Alone("on the last one's", () => On(goes.MoveLastItem));
        Alone("on the next one's at the end", () => On(goes.MoveNextItem));
        Alone("on the one before's", () => On(goes.MovePreviousItem));
        Alone("a number typed and Enter", () => { On(goes.PositionItem); Typing.Key('A', ControlKey); Typing.Type("1"); Typing.Key(Enter); });
        Alone("a number too large", () => { On(goes.PositionItem); Typing.Key('A', ControlKey); Typing.Type("9"); Typing.Key(Enter); });
        Alone("on the button that deletes", () => On(goes.DeleteItem));
    }
}
