using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>A form mirrored for a language read from the right (RightToLeftLayout): where its controls stand as it is made, moved and sized, what a place in it is on the
/// screen, which tab a press chooses and where a menu opens.</summary>
internal static unsafe class Mirrored
{
    private const uint LeftDown = 0x2, LeftUp = 0x4, RightDown = 0x8, RightUp = 0x10;

    public static void Ask()
    {
        Stands();
        Pressed();
    }

    private static Form Made() => new()
    {
        Text = "Mirrored", RightToLeft = RightToLeft.Yes, RightToLeftLayout = true, StartPosition = FormStartPosition.Manual, Location = new Point(200, 150), ClientSize = new Size(500, 360), TopMost = true, Font = new Font("Segoe UI", 9),
    };

    private static void Tell(string asked, object? answer) => Program.Tell(asked, answer ?? "none");

    /// <summary>Where a window is on the screen, from the left side of its form's client area.</summary>
    private static string From(Form form, nint window)
    {
        RECT at, client;
        GetWindowRect(window, &at);
        GetClientRect(form.Handle, &client);
        Point corner = Corner(form);
        return $"{at.Left - corner.X},{at.Top - corner.Y} {at.Right - at.Left}x{at.Bottom - at.Top} of {client.Right}";
    }

    /// <summary>The upper left corner of a form's client area on the screen, by its frame, whichever way its places are counted.</summary>
    private static Point Corner(Form form)
    {
        RECT whole, client;
        GetWindowRect(form.Handle, &whole);
        GetClientRect(form.Handle, &client);
        int side = (whole.Right - whole.Left - client.Right) / 2;
        return new Point(whole.Left + side, whole.Bottom - side - client.Bottom);
    }

    private static void Stands()
    {
        using Form form = Made();
        Button first = new() { Name = "first", Text = "First", Bounds = new Rectangle(10, 10, 90, 25) };
        Button docked = new() { Name = "docked", Text = "Docked", Dock = DockStyle.Left, Width = 60 };
        Button anchored = new() { Name = "anchored", Text = "Anchored", Bounds = new Rectangle(380, 60, 100, 25), Anchor = AnchorStyles.Top | AnchorStyles.Right };
        Panel panel = new() { Name = "panel", Bounds = new Rectangle(100, 100, 200, 100) };
        Button inside = new() { Name = "inside", Text = "Inside", Bounds = new Rectangle(5, 5, 80, 25) };
        panel.Controls.Add(inside);
        form.Controls.AddRange([first, anchored, panel, docked]);
        form.Show();
        Typing.Pump();
        Control[] all = [first, docked, anchored, panel, inside];
        void All(string when)
        {
            foreach (Control each in all)
            {
                Tell($"{when}, {each.Name}", $"{each.Bounds} on the screen {From(form, each.Handle)}");
            }
        }
        All("made");
        first.Left = 120;
        panel.Width = 150;
        All("moved");
        form.ClientSize = new Size(600, 360);
        Typing.Pump();
        All("wider");
        form.ClientSize = new Size(420, 360);
        Typing.Pump();
        All("narrower");
        Point corner = Corner(form);
        foreach (Point at in new[] { new Point(0, 0), new Point(10, 20), new Point(419, 5), new Point(420, 5) })
        {
            Point screen = form.PointToScreen(at);
            Tell($"{at} of the form on the screen", $"{screen.X - corner.X},{screen.Y - corner.Y} back {form.PointToClient(screen)}");
            Point within = panel.PointToScreen(at);
            RECT box;
            GetWindowRect(panel.Handle, &box);
            Tell($"{at} of a panel on the screen", $"{within.X - box.Left},{within.Y - box.Top}");
        }
        Rectangle area = form.RectangleToScreen(new Rectangle(10, 20, 30, 40));
        Tell("a rectangle of the form on the screen", $"{area.X - corner.X},{area.Y - corner.Y} {area.Width}x{area.Height}");
        Tell("a child at 130,20 of it", form.GetChildAtPoint(new Point(130, 20))?.Name);
        foreach (Control each in new Control[] { form, panel, inside, first })
        {
            Tell($"{(each == form ? "form" : each.Name)} mirrored itself", $"{each.IsMirrored} {(GetWindowLongPtrW(each.Handle, -20) & 0x500000):X}");
        }
    }

    /// <summary>The tabs of a mirrored row, and on which side of the pointer a menu opens.</summary>
    private static void Pressed()
    {
        using Form form = Made();
        Button button = new() { Name = "button", Text = "Button", Bounds = new Rectangle(10, 10, 60, 25) };
        ListView list = new() { Name = "list", View = View.Details, RightToLeftLayout = true, Bounds = new Rectangle(10, 100, 220, 90) };
        list.Columns.Add("One", 80);
        TabControl tabs = new() { Name = "tabs", RightToLeftLayout = true, Bounds = new Rectangle(10, 210, 220, 80) };
        tabs.TabPages.AddRange([new TabPage("Wide first one"), new TabPage("B"), new TabPage("C")]);
        form.Controls.AddRange([button, list, tabs]);
        ContextMenuStrip menu = new();
        menu.Items.Add("One of its own");
        foreach (Control each in new Control[] { form, list, button })
        {
            each.ContextMenuStrip = menu;
        }
        form.Show();
        form.Activate();
        Typing.Pump(300);
        for (int i = 0; i < tabs.TabCount; i++)
        {
            Rectangle head = tabs.RectangleToScreen(tabs.GetTabRect(i));
            Go(new Point(head.X + (head.Width / 2), head.Y + (head.Height / 2)), LeftDown, LeftUp);
            Tell($"a press where tab {i} says it is", $"chosen {tabs.SelectedIndex}");
        }
        Tell("its tabs from the left", string.Join(' ', Enumerable.Range(0, tabs.TabCount).OrderBy(i => tabs.RectangleToScreen(tabs.GetTabRect(i)).X)));
        foreach (Control each in new Control[] { button, list, form })
        {
            RECT place;
            GetWindowRect(each.Handle, &place);
            // Low in the middle of it, where the form has no control whichever way it stands.
            Go(new Point((place.Left + place.Right) / 2, place.Bottom - (each == form ? 40 : 12)), RightDown, RightUp);
            Typing.Pump(200);
            Point pointer = Cursor.Position;
            Rectangle opened = menu.Bounds;
            bool ends = Math.Abs(opened.Right - pointer.X) <= 2, begins = Math.Abs(opened.Left - pointer.X) <= 2;
            Tell($"the menu of {(each == form ? "the form" : $"a {each.Name}")}", !menu.Visible ? "none" : ends ? "ends at the pointer" : begins ? "begins at the pointer" : "away from the pointer");
            menu.Close();
            Typing.Pump();
        }
    }

    /// <summary>A press and its end at once: a list waits by itself for the button to come up.</summary>
    private static void Go(Point screen, uint down, uint up)
    {
        Cursor.Position = screen;
        Typing.Pump();
        INPUT* both = stackalloc INPUT[2];
        (both[0].Flags, both[1].Flags) = (down, up);
        SendInput(2, both, sizeof(INPUT));
        Typing.Pump(100);
    }
}
