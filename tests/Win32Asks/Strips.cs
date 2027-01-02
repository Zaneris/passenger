using static Win32Asks.Lists;

namespace Win32Asks;

/// <summary>What Windows Forms' menus, toolbars, status bars and split containers do and tell their program of as a person uses them by the system's own keys and mouse
/// (SendInput). Windows Forms draws and works the strips itself, so this holds what the system gives it: which window hears a key or a press while a menu is open.</summary>
internal static class Strips
{
    private const ushort F10 = 0x79, Menu = 0x5D;
    private const int Apart = 700;

    /// <summary>Until a menu under the mouse has opened by itself.</summary>
    private const int Opens = 120;

    public static void Ask()
    {
        using Form form = new() { Text = "Strips", StartPosition = FormStartPosition.Manual, Location = new Point(200, 120), ClientSize = new Size(600, 360), TopMost = true };
        MenuStrip menu = new() { Name = "menu" };
        ToolStripMenuItem file = Item("file", "&File"), edit = Item("edit", "&Edit"), off = Item("off", "O&ff"), fresh = Item("fresh", "&New"), recent = Item("recent", "&Recent"), gone = Item("gone", "&Gone"), marks = Item("marks", "&Marked");
        ToolStripMenuItem one = Item("one", "&One"), two = Item("two", "&Two"), copy = Item("copy", "&Copy"), paste = Item("paste", "&Paste");
        (off.Enabled, gone.Enabled, marks.CheckOnClick, copy.ShortcutKeys) = (false, false, true, System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Shift | System.Windows.Forms.Keys.K);
        recent.DropDownItems.AddRange([one, two]);
        file.DropDownItems.AddRange([fresh, recent, new ToolStripSeparator(), gone, marks]);
        edit.DropDownItems.AddRange([copy, paste]);
        menu.Items.AddRange([file, edit, off]);
        ToolStrip tools = new() { Name = "tools", GripStyle = ToolStripGripStyle.Hidden };
        ToolStripButton push = new("Push") { Name = "push" }, toggle = new("Toggle") { Name = "toggle", CheckOnClick = true };
        ToolStripDropDownButton drops = new("Drops") { Name = "drops" };
        ToolStripSplitButton split = new("Split") { Name = "split" };
        ToolStripTextBox find = new() { Name = "find" };
        ToolStripMenuItem dropped = Item("dropped", "Dropped"), under = Item("under", "Under");
        drops.DropDownItems.Add(dropped);
        split.DropDownItems.Add(under);
        tools.Items.AddRange([push, toggle, new ToolStripSeparator(), drops, split, find]);
        StatusStrip status = new() { Name = "status" };
        ToolStripStatusLabel ready = new("Ready") { Name = "ready", IsLink = true };
        status.Items.Add(ready);
        TextBox text = new() { Name = "text", Bounds = new Rectangle(10, 60, 150, 23) };
        ContextMenuStrip more = new() { Name = "more" };
        ToolStripMenuItem first = Item("first", "F&irst"), second = Item("second", "&Second");
        more.Items.AddRange([first, second]);
        Panel holds = new() { Name = "holds", BackColor = Color.White, Bounds = new Rectangle(180, 60, 150, 60), ContextMenuStrip = more };
        SplitContainer parts = new() { Name = "parts", Bounds = new Rectangle(10, 140, 400, 120), SplitterDistance = 150, Panel1MinSize = 40, Panel2MinSize = 60, SplitterIncrement = 5 };
        parts.Panel1.Controls.Add(new Button { Name = "inside", Text = "Inside", Bounds = new Rectangle(5, 5, 70, 25) });
        form.Controls.AddRange([text, holds, parts, tools, menu, status]);
        form.MainMenuStrip = menu;
        Hears(text);
        ToolStripItem[] items = [file, edit, off, fresh, recent, gone, marks, one, two, copy, paste, push, toggle, drops, split, dropped, under, ready, first, second];
        foreach (ToolStripItem each in items)
        {
            each.Click += (_, _) => Log.Add($"does:{each.Name}");
            if (each is ToolStripDropDownItem holder)
            {
                holder.DropDownOpened += (_, _) => Log.Add($"opens:{each.Name}");
                holder.DropDownClosed += (_, _) => Log.Add($"closes:{each.Name}");
            }
        }
        split.ButtonClick += (_, _) => Log.Add("button:split");
        marks.CheckedChanged += (_, _) => Log.Add($"checked:{marks.Checked}");
        toggle.CheckedChanged += (_, _) => Log.Add($"checked:{toggle.Checked}");
        more.Opened += (_, _) => Log.Add("opens:more");
        more.Closed += (_, told) => Log.Add($"closes:more:{told.CloseReason}");
        menu.MenuActivate += (_, _) => Log.Add("menu begins");
        menu.MenuDeactivate += (_, _) => Log.Add("menu ends");
        parts.SplitterMoving += (_, _) => Log.Add("moving");
        parts.SplitterMoved += (_, _) => Log.Add($"moved:{parts.SplitterDistance}");
        form.Show();
        form.Activate();
        string Stands() => $"at {string.Join(',', items.Where(each => each.Selected).Select(each => each.Name))} open {string.Join(',', items.OfType<ToolStripDropDownItem>().Where(each => each.DropDown.Visible).Select(each => each.Name))} keys {form.ActiveControl?.Name}";
        On(text, Stands);
        ByKeys();
        On(text, Stands);
        ByMouse(menu, text, file, edit, recent);
        On(text, Stands);
        Tools(tools, push, toggle, drops, split, status, ready);
        On(text, Stands);
        Context(holds, text);
        Parts(parts);
    }

    private static ToolStripMenuItem Item(string name, string text) => new(text) { Name = name };

    private static void Alone(string asked, Action does)
    {
        Thread.Sleep(Apart);
        Step(asked, does);
    }

    private static void Over(ToolStripItem item, int across = 8)
    {
        Rectangle at = item.Bounds;
        Typing.MoveOver(item.Owner!.Handle, at.X + across, at.Y + (at.Height / 2));
    }

    private static void ByKeys()
    {
        Step("Alt", () => Typing.Key(Alt));
        Step("Down", Down);
        Step("Down again", Down);
        Step("Right into what it holds", Right);
        Step("Down there", Down);
        Step("Left out of it", Left);
        Step("Escape", Escape);
        Step("Escape again", Escape);
        Step("Escape a third time", Escape);
        Step("F10", F10);
        Step("Right", Right);
        Step("Right to a disabled one", Right);
        Step("Right past the end", Right);
        Step("Up", Up);
        Step("Enter", Enter);
        Step("its letter with Alt", () => Typing.Key('F', Alt));
        Step("a letter in it", () => Typing.Type("r"));
        Step("a letter in that", () => Typing.Type("t"));
        Step("its letter with Alt again", () => Typing.Key('F', Alt));
        Step("a letter no item has", () => Typing.Type("q"));
        Step("a disabled one's letter", () => Typing.Type("g"));
        Step("End", End);
        Step("Space", Space);
        Step("Alt twice", () => { Typing.Key(Alt); Typing.Pump(); Typing.Key(Alt); });
        Step("a shortcut", () => Typing.Key('K', ControlKey, Shift));
        Step("a letter after all that", () => Typing.Type("z"));
        Step("Alt with a letter no menu has", () => Typing.Key('Q', Alt));
        Step("Escape after it", Escape);
    }

    private static void ByMouse(MenuStrip menu, TextBox text, ToolStripMenuItem file, ToolStripMenuItem edit, ToolStripMenuItem recent)
    {
        Alone("a press on the menu", () => { Over(file); Press(); });
        Step("over the next one", () => { Over(edit); Typing.Pump(Opens); });
        Step("and back", () => { Over(file); Typing.Pump(Opens); });
        Step("over one that holds more", () => { Over(recent, 30); Typing.Pump(Opens); });
        Step("a press on what that holds", () => { Over(recent.DropDownItems[1], 30); Press(); });
        Alone("a press on the menu again", () => { Over(file); Press(); });
        Alone("a press on it while it is open", () => { Over(file); Press(); });
        Alone("opened, and a press beside it", () => { Over(edit); Press(); Typing.Pump(Opens); Typing.MoveOver(text.Handle, 120, 10); Press(); });
        Alone("pressed, dragged to an item and let go", () => { Over(file); Typing.Button(LeftDown); Typing.Pump(Opens); Over(file.DropDownItems[0], 30); Typing.Button(LeftUp); });
        Alone("a press where the menu holds nothing", () => { Typing.MoveOver(menu.Handle, 400, 10); Press(); });
    }

    private static void Tools(ToolStrip tools, ToolStripButton push, ToolStripButton toggle, ToolStripDropDownButton drops, ToolStripSplitButton split, StatusStrip status, ToolStripStatusLabel ready)
    {
        Alone("a press on a button", () => { Over(push); Press(); });
        Alone("two presses on it", () => { Over(push); Press(); Press(); });
        Alone("pressed, and let go beside it", () => { Over(push); Typing.Button(LeftDown); Typing.MoveOver(tools.Handle, 500, 10); Typing.Button(LeftUp); });
        Alone("a press on one that stays", () => { Over(toggle); Press(); });
        Alone("a press on one that drops", () => { Over(drops); Press(); });
        Step("Down and Enter in it", () => { Typing.Key(Down); Typing.Key(Enter); });
        Alone("a press on a split one", () => { Over(split); Press(); });
        Alone("a press on its arrow", () => { Over(split, split.Width - 4); Press(); });
        Step("Escape", Escape);
        Alone("a press on a link in the status bar", () => { Over(ready, 6); Press(); });
        Alone("the mouse away", () => Typing.MoveOver(status.Handle, 300, 10));
    }

    private static void Context(Panel holds, TextBox text)
    {
        Alone("the right button where a menu is held", () => { Typing.MoveOver(holds.Handle, 20, 20); Press(RightDown, RightUp); Typing.Pump(Opens); });
        Step("Down and Enter", () => { Typing.Key(Down); Typing.Key(Enter); });
        Alone("the right button there again, and its letter", () => { Typing.MoveOver(holds.Handle, 30, 20); Press(RightDown, RightUp); Typing.Pump(Opens); Typing.Type("s"); });
        Alone("the right button, and a press beside it", () => { Typing.MoveOver(holds.Handle, 20, 20); Press(RightDown, RightUp); Typing.Pump(Opens); Typing.MoveOver(text.Handle, 100, 10); Press(); });
        text.ContextMenuStrip = holds.ContextMenuStrip;
        Step("the menu key", () => { Typing.Key(Menu); Typing.Pump(Opens); });
        Step("Escape in it", Escape);
        Step("F10 with Shift", () => { Typing.Key(F10, Shift); Typing.Pump(Opens); });
        Step("Escape in that", Escape);
    }

    private static void Parts(SplitContainer parts)
    {
        On(parts, () => $"at {parts.SplitterDistance} {(parts.ContainsFocus ? "with the keys" : "")}");
        Step("Tab until on its splitter", () => { });
        Step("Right", Right);
        Step("Right again, and Left", () => { Typing.Key(Right); Typing.Key(Left); });
        Step("Down", Down);
        Step("Left ten times", () => { for (int i = 0; i < 10; i++) { Typing.Key(Left); } });
        Step("Home", Home);
        Step("Escape", Escape);
        Alone("dragged", () => { Typing.MoveOver(parts.Handle, parts.SplitterDistance + 2, 50); Typing.Button(LeftDown); Typing.Pump(); Typing.MoveOver(parts.Handle, 200, 50); Typing.Pump(); Typing.Button(LeftUp); });
        Alone("dragged past its least", () => { Typing.MoveOver(parts.Handle, parts.SplitterDistance + 2, 50); Typing.Button(LeftDown); Typing.Pump(); Typing.MoveOver(parts.Handle, 3, 50); Typing.Pump(); Typing.Button(LeftUp); });
        Alone("dragged, and Escape before it is let go", () => { Typing.MoveOver(parts.Handle, parts.SplitterDistance + 2, 50); Typing.Button(LeftDown); Typing.Pump(); Typing.MoveOver(parts.Handle, 250, 50); Typing.Pump(); Typing.Key(Escape); Typing.Button(LeftUp); });
        parts.IsSplitterFixed = true;
        Alone("dragged while it is fixed", () => { Typing.MoveOver(parts.Handle, parts.SplitterDistance + 2, 50); Typing.Button(LeftDown); Typing.Pump(); Typing.MoveOver(parts.Handle, 120, 50); Typing.Button(LeftUp); });
    }
}
