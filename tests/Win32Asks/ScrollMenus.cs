using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>The menu the right button opens on a scroll bar, a control's own and one at a window's edge: what is in it, where it stands, and what its items do. Windows holds a thread in a
/// loop of its own while a menu is up, so the mouse and the keys come from another.</summary>
internal static unsafe partial class ScrollMenus
{
    private const int RightDown = 0x8, RightUp = 0x10;
    private const ushort Escape = 0x1B, Enter = 0x0D, Down = 0x28;
    private const uint Across = 0x114, Upright = 0x115;

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial nint FindWindowW(string? name, string? title);
    [LibraryImport("user32")] private static partial int GetMenuItemCount(nint menu);
    [LibraryImport("user32")] private static partial uint GetMenuItemID(nint menu, int at);
    [LibraryImport("user32")] private static partial uint GetMenuState(nint menu, uint at, uint by);
    [LibraryImport("user32")] private static partial int GetMenuStringW(nint menu, uint at, char* into, int most, uint by);

    /// <summary>What was asked to scroll, by the codes of WM_HSCROLL and WM_VSCROLL.</summary>
    private static readonly List<string> Log = [];

    private static readonly string[] Codes = ["a line back", "a line on", "a page back", "a page on", "let go at", "dragged to", "to the first", "to the last", "ended"];

    private sealed class HeardForm : Form
    {
        protected override void WndProc(ref Message m)
        {
            Hear("holder", m);
            base.WndProc(ref m);
        }
    }

    private sealed class HeardPanel : Panel
    {
        protected override void WndProc(ref Message m)
        {
            Hear("panel", m);
            base.WndProc(ref m);
        }
    }

    private static void Hear(string who, Message m)
    {
        if (m.Msg is (int)Across or (int)Upright)
        {
            int code = (int)m.WParam & 0xFFFF;
            Log.Add($"{who} {(m.Msg == Across ? "across" : "upright")} {(code < Codes.Length ? Codes[code] : $"{code}")}{(code is 4 or 5 ? $" {(int)m.WParam >> 16}" : string.Empty)}");
        }
    }

    public static void Ask()
    {
        using HeardForm form = new() { Text = "Scroll menus", StartPosition = FormStartPosition.Manual, Location = new Point(200, 60), ClientSize = new Size(620, 500), TopMost = true };
        VScrollBar upright = new() { Name = "upright", Bounds = new Rectangle(10, 10, 20, 220), Value = 40 };
        HScrollBar across = new() { Name = "across", Bounds = new Rectangle(50, 10, 220, 20), Value = 40 };
        HScrollBar turned = new() { Name = "turned", Bounds = new Rectangle(50, 40, 220, 20), Value = 40, RightToLeft = RightToLeft.Yes };
        VScrollBar off = new() { Name = "off", Bounds = new Rectangle(290, 10, 20, 100), Enabled = false };
        VScrollBar own = new() { Name = "own", Bounds = new Rectangle(330, 10, 20, 100), ContextMenuStrip = new ContextMenuStrip() };
        own.ContextMenuStrip.Items.Add("Its own");
        own.ContextMenuStrip.Opened += (_, _) => Log.Add("its own menu");
        HeardPanel panel = new() { Name = "panel", Bounds = new Rectangle(10, 240, 200, 120), AutoScroll = true, AutoScrollMinSize = new Size(600, 500), ContextMenuStrip = own.ContextMenuStrip };
        ListBox list = new() { Name = "list", Bounds = new Rectangle(220, 240, 120, 120) };
        TextBox text = new() { Name = "text", Bounds = new Rectangle(350, 240, 120, 120), Multiline = true, ScrollBars = ScrollBars.Vertical, Text = string.Join("\r\n", Enumerable.Range(0, 40)) };
        RichTextBox rich = new() { Name = "rich", Bounds = new Rectangle(480, 240, 120, 120), Text = string.Join("\n", Enumerable.Range(0, 40)) };
        TreeView tree = new() { Name = "tree", Bounds = new Rectangle(10, 370, 120, 120) };
        ListView view = Views.Made("view", new Rectangle(140, 370, 190, 120), View.Details);
        for (int i = 0; i < 40; i++)
        {
            list.Items.Add($"{i}");
            tree.Nodes.Add($"{i}");
        }
        form.Controls.AddRange([upright, across, turned, off, own, panel, list, text, rich, tree, view]);
        foreach (ScrollBar bar in new ScrollBar[] { upright, across, turned, off, own })
        {
            bar.Scroll += (_, told) => Log.Add($"{told.Type}:{told.OldValue}>{told.NewValue}");
        }
        form.Show();
        form.Activate();
        Typing.Pump();
        const int Items = 7;
        foreach (ScrollBar bar in new ScrollBar[] { upright, across, turned })
        {
            Point near = bar is VScrollBar ? new(10, 170) : new(170, 10);
            for (int downs = 0; downs <= Items; downs++)
            {
                bar.Value = 40;
                Opened($"{bar.Name}: item {downs}", bar, near, () => $"at {bar.Value}", downs);
            }
            Opened($"{bar.Name}: on its first button", bar, new Point(5, 5), () => $"at {bar.Value}", 1);
        }
        Opened("off", off, new Point(10, 60), () => $"at {off.Value}", 0);
        Opened("own", own, new Point(10, 60), () => $"at {own.Value}", 0);
        for (int downs = 0; downs <= Items; downs++)
        {
            panel.AutoScrollPosition = new Point(100, 100);
            Opened($"panel's upright: item {downs}", panel, new Point(190, 80), () => $"{panel.AutoScrollPosition}", downs);
            panel.AutoScrollPosition = new Point(100, 100);
            Opened($"panel's across: item {downs}", panel, new Point(130, 110), () => $"{panel.AutoScrollPosition}", downs);
        }
        Opened("list", list, new Point(list.Width - 10, 70), () => $"top {list.TopIndex}", 3);
        Opened("list, to the place", list, new Point(list.Width - 10, 70), () => $"top {(list.TopIndex > 3 ? "further" : "as before")}", 1);
        Opened("text", text, new Point(text.Width - 10, 70), () => $"first {SendMessageW(text.Handle, 0xCE, 0, 0)}", 3);
        Opened("rich", rich, new Point(rich.Width - 10, 70), () => $"first {SendMessageW(rich.Handle, 0xCE, 0, 0)}", 3);
        Opened("tree", tree, new Point(tree.Width - 10, 70), () => $"top {tree.TopNode?.Index}", 3);
        Opened("view", view, new Point(view.Width - 10, 60), () => $"top {view.TopItem?.Index}", 3);
    }

    /// <summary>The right button pressed on a place of a control's outside, the menu that opens looked at, and its so manieth item taken by the keys; none for 0, and it is closed.</summary>
    private static void Opened(string asked, Control on, Point at, Func<string> stands, int item)
    {
        Typing.Pump();
        Log.Clear();
        Program.At = asked;
        string menu = "no menu";
        Point place = on.Parent!.PointToScreen(new Point(on.Left + at.X, on.Top + at.Y));
        Clicks.Hand(() =>
        {
            SetCursorPos(place.X, place.Y);
            Clicks.Pump(4);
            Clicks.Mouse(RightDown);
            Clicks.Mouse(RightUp);
            Clicks.Pump(12);
            nint window = FindWindowW("#32768", null);
            bool isUp = window != 0 && IsWindowVisible(window) != 0;
            if (isUp)
            {
                menu = item == 0 ? Said(window, place) : "a menu";
                for (int i = 0; i < item; i++)
                {
                    Typing.Key(Down);
                    Clicks.Pump(1);
                }
            }
            if (isUp && item > 0)
            {
                Typing.Key(Enter);
            }
            Clicks.Pump(6);
            Typing.Key(Escape);
            Clicks.Pump(6);
        }, Application.DoEvents);
        Typing.Pump();
        Program.Tell(asked, $"{menu}, then {stands()}: {string.Join("; ", Log)}");
    }

    private static string Said(nint window, Point place)
    {
        const uint ItsMenu = 0x1E1, ByPlace = 0x400;
        const int Most = 100;
        nint menu = SendMessageW(window, ItsMenu, 0, 0);
        RECT stands;
        GetWindowRect(window, &stands);
        char* words = stackalloc char[Most];
        List<string> items = [];
        for (int i = 0; i < GetMenuItemCount(menu); i++)
        {
            int length = GetMenuStringW(menu, (uint)i, words, Most, ByPlace);
            items.Add(length == 0 ? "-" : $"{new string(words, 0, length)} ({GetMenuItemID(menu, i):X}, {GetMenuState(menu, (uint)i, ByPlace):X})");
        }
        return $"at {stands.Left - place.X},{stands.Top - place.Y}: {string.Join(" | ", items)}";
    }
}
