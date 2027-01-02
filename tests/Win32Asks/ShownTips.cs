using System.Diagnostics;
using static Win32Asks.Lists;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>When a Windows Forms program's tool tips come up and go, where they stand from the mouse and how large they are, as the system's own mouse rests on what
/// has one and moves on (SetCursorPos, SendInput).</summary>
internal static unsafe class ShownTips
{
    /// <summary>Well before a tip comes, and well after, in milliseconds; how long one stays here; and how long one is waited for that a control has of its own parts.</summary>
    private const int Before = 250, After = 900, Stays = 1500, Long = 1300;

    public static void Ask()
    {
        using Form form = new() { Text = "Tips", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(420, 300), TopMost = true };
        Button one = Put(form, "one", 20, 20), two = Put(form, "two", 160, 20), plain = Put(form, "plain", 300, 20);
        using ToolTip tips = new() { AutoPopDelay = Stays };
        tips.SetToolTip(one, "Saves the file");
        tips.SetToolTip(two, "The second one");
        tips.Popup += (_, told) => Log.Add($"popup:{told.AssociatedControl?.Name}:{told.ToolTipSize.Width}x{told.ToolTipSize.Height}");
        DataGridView grid = new() { Name = "grid", Bounds = new Rectangle(20, 200, 200, 80), RowHeadersVisible = false, AllowUserToAddRows = false };
        grid.Columns.Add("a", "A");
        grid.Rows.Add("one");
        grid.Rows[0].Cells[0].ToolTipText = "A cell's own";
        TreeView tree = new() { Name = "tree", Bounds = new Rectangle(240, 200, 60, 80) };
        tree.Nodes.Add("A node wider than its tree");
        form.Controls.AddRange([grid, tree]);
        form.Show();
        form.Activate();
        Rested(form, tips, one, two, plain);
        Sized(form, tips, one);
        Programs(form, tips, one, plain);
        Others(form, grid, tree);
    }

    private static Button Put(Form form, string name, int x, int y)
    {
        Button made = new() { Name = name, Text = name, Bounds = new Rectangle(x, y, 100, 30) };
        made.Click += (_, _) => Log.Add($"pressed:{name}");
        form.Controls.Add(made);
        return made;
    }

    private static void Wait(int milliseconds)
    {
        for (Stopwatch passed = Stopwatch.StartNew(); passed.ElapsedMilliseconds < milliseconds;)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
    }

    /// <summary>The colors of the tip that shows: at its edge, in it, and of what is written.</summary>
    private static string Drawn(Form form)
    {
        nint top = Shows(form);
        RECT at;
        if (top == 0 || GetWindowRect(top, &at) == 0)
        {
            return "none";
        }
        using Bitmap seen = new(at.Right - at.Left, at.Bottom - at.Top);
        using (Graphics graphics = Graphics.FromImage(seen))
        {
            const int All = 0x3E;
            const uint Prints = 0x317;
            nint context = graphics.GetHdc();
            SendMessageW(top, Prints, context, All);
            graphics.ReleaseHdc(context);
        }
        const int Edge = 3;
        Color darkest = Color.White;
        for (int y = Edge; y < seen.Height - Edge; y++)
        {
            for (int x = Edge; x < seen.Width - Edge; x++)
            {
                Color color = seen.GetPixel(x, y);
                darkest = color.GetBrightness() < darkest.GetBrightness() ? color : darkest;
            }
        }
        return $"edge {seen.GetPixel(seen.Width / 2, 0).Name} in it {seen.GetPixel(Edge, Edge).Name} darkest {darkest.Name}";
    }

    private static nint Shows(Form form)
    {
        const int Letters = 64;
        char* name = stackalloc char[Letters];
        for (nint top = GetWindow(form.Handle, 0); top != 0; top = GetWindow(top, 2))
        {
            RECT at;
            int length = GetClassNameW(top, name, Letters);
            if (new string(name, 0, length).Contains("tooltips_class32", StringComparison.OrdinalIgnoreCase) && IsWindowVisible(top) != 0 && GetWindowRect(top, &at) != 0 && at.Right - at.Left > 1)
            {
                return top;
            }
        }
        return 0;
    }

    /// <summary>The tip that shows: where it is from the mouse, or from a place, and how large, and whether it took the front.</summary>
    private static string Tip(Form form, Point? from = null)
    {
        nint top = Shows(form);
        RECT at;
        if (top == 0 || GetWindowRect(top, &at) == 0)
        {
            return "none";
        }
        Point mouse = from ?? Cursor.Position;
        return $"{at.Left - mouse.X},{at.Top - mouse.Y} {at.Right - at.Left}x{at.Bottom - at.Top}{(Form.ActiveForm == form ? "" : " in front")}";
    }

    private static void At(string asked, Form form, Action does, params int[] waits)
    {
        Log.Clear();
        Program.At = asked;
        does();
        List<string> seen = [];
        foreach (int wait in waits)
        {
            Wait(wait);
            seen.Add(Tip(form));
        }
        Program.Tell(asked, $"{string.Join(" then ", seen)}{(Log.Count > 0 ? ": " : "")}{string.Join(' ', Log.Where((each, at) => at == 0 || each != Log[at - 1]))}");
    }

    /// <summary>The mouse on nothing, until every tip is gone and none comes at once any more.</summary>
    private static void Off(Form form)
    {
        Typing.MoveOver(form.Handle, 350, 150);
        Wait(After);
    }

    private static void Rested(Form form, ToolTip tips, Button one, Button two, Button plain)
    {
        Off(form);
        At("the mouse rests", form, () => Typing.MoveOver(one.Handle, 40, 10), Before, After);
        At("it moves a little on it", form, () => Typing.MoveOver(one.Handle, 50, 12), 100);
        At("it moves on to another", form, () => Typing.MoveOver(two.Handle, 40, 10), After);
        At("it moves on to one with none", form, () => Typing.MoveOver(plain.Handle, 40, 10), After);
        At("it rests again, for longer than a tip stays", form, () => Typing.MoveOver(one.Handle, 40, 10), After, Stays + After);
        At("it moves on that one", form, () => Typing.MoveOver(one.Handle, 44, 12), After);
        Off(form);
        At("pressed while the tip shows", form, () => { Typing.MoveOver(one.Handle, 40, 10); Wait(After); Press(); }, Before, After);
        Off(form);
        At("a key while the tip shows", form, () => { Typing.MoveOver(one.Handle, 40, 10); Wait(After); Typing.Key(Shift); }, Before);
        Off(form);
        At("the wheel while the tip shows", form, () => { Typing.MoveOver(one.Handle, 40, 10); Wait(After); Typing.Turn(-120); }, Before);
        Off(form);
        At("turned off", form, () => { tips.Active = false; Typing.MoveOver(one.Handle, 40, 10); }, After);
        tips.Active = true;
        Off(form);
        At("near the foot of what it is of", form, () => Typing.MoveOver(one.Handle, 40, 28), After);
        Off(form);
        Point stood = form.Location;
        Rectangle whole = Screen.FromControl(form).Bounds;
        form.Location = new Point(whole.Right - form.Width, whole.Bottom - 75);
        At("at the screen's foot", form, () => Typing.MoveOver(one.Handle, 40, 20), After);
        Off(form);
        form.Location = new Point(whole.Right - 240, 200);
        At("at the screen's right side", form, () => Typing.MoveOver(two.Handle, 30, 10), After);
        form.Location = stood;
        Off(form);
    }

    private static void Sized(Form form, ToolTip tips, Button one)
    {
        foreach ((string how, string words, string title, ToolTipIcon picture) in new[]
        {
            ("two lines", "The first line\nand another", "", ToolTipIcon.None),
            ("a long one", "A tip with many words in it, all in one line, as the program gave it no other, however long that comes to be on the screen", "", ToolTipIcon.None),
            ("one letter", "i", "", ToolTipIcon.None), ("an ampersand", "Save && &close", "", ToolTipIcon.None), ("nothing", "", "", ToolTipIcon.None), ("a title", "Saves the file", "Title", ToolTipIcon.None),
            ("a title and a picture", "Saves the file", "Title", ToolTipIcon.Info),
        })
        {
            tips.SetToolTip(one, words);
            (tips.ToolTipTitle, tips.ToolTipIcon) = (title, picture);
            At(how, form, () => Typing.MoveOver(one.Handle, 40, 10), After);
            if (how == "two lines")
            {
                Program.Tell($"{how}, their colors", Drawn(form));
            }
            (tips.ToolTipTitle, tips.ToolTipIcon) = (string.Empty, ToolTipIcon.None);
            Off(form);
        }
        tips.IsBalloon = true;
        tips.SetToolTip(one, "Saves the file");
        At("a balloon", form, () => Typing.MoveOver(one.Handle, 40, 10), After);
        tips.IsBalloon = false;
        Off(form);
    }

    private static void Programs(Form form, ToolTip tips, Button one, Button plain)
    {
        At("shown by the program at a place", form, () => tips.Show("Here", plain, 10, 40), 100, Stays + After);
        Program.Tell("where that is from the corner of what it is of", Tip(form, plain.PointToScreen(Point.Empty)));
        At("hidden by the program", form, () => tips.Hide(plain), 100);
        At("shown for a time", form, () => tips.Show("Here", plain, 10, 40, 600), 100, After);
        At("shown with no place", form, () => tips.Show("Here", plain), 100);
        tips.Hide(plain);
        DrawToolTipEventHandler draws = (_, told) => Log.Add($"draws:{told.Bounds.Width}x{told.Bounds.Height}:{told.ToolTipText}");
        PopupEventHandler sizes = (_, told) => told.ToolTipSize = new Size(90, 40);
        tips.OwnerDraw = true;
        tips.Draw += draws;
        tips.Popup += sizes;
        At("drawn and sized by the program", form, () => Typing.MoveOver(one.Handle, 40, 10), After);
        tips.Draw -= draws;
        tips.Popup -= sizes;
        tips.OwnerDraw = false;
        Off(form);
    }

    private static void Others(Form form, DataGridView grid, TreeView tree)
    {
        At("a grid's cell", form, () => Come(grid.Handle, 40, 34), Long);
        Off(form);
        grid.CurrentCell = null;
        Rectangle place = form.RectangleToScreen(grid.Bounds);
        Program.Tell("where a grid says it is, from where it is", $"{Beside(grid.AccessibilityObject.Bounds, place)}");
        Program.Tell("where its cell says it is", $"{Beside(grid.Rows[0].Cells[0].AccessibilityObject.Bounds, place)}");
        At("a node wider than its tree", form, () => Come(tree.Handle, 30, 8), Long);
        Off(form);
        (int x, int y) = (240, 100);
        ListView list = new() { Name = "list", Bounds = new Rectangle(20, 100, 200, 90), View = View.Details, ShowItemToolTips = true, FullRowSelect = true };
        list.Columns.Add("A", 90);
        list.Columns.Add("B", 90);
        list.Items.Add(new ListViewItem(["one", "two"]) { ToolTipText = "What the row is" });
        list.Items.Add(new ListViewItem(["three", "four"]) { ToolTipText = "Another row" });
        list.Items.Add(new ListViewItem(["A name wider than what it is in", "four"]));
        TabControl tabs = new() { Name = "tabs", Bounds = new Rectangle(x, y, 160, 60), ShowToolTips = true };
        tabs.TabPages.Add("One");
        tabs.TabPages.Add("Two");
        (tabs.TabPages[0].ToolTipText, tabs.TabPages[1].ToolTipText) = ("The first page", "The second page");
        form.Controls.AddRange([list, tabs]);
        Off(form);
        At("a list's row", form, () => Over(list, 0, 0), Long);
        At("the same row's other cell", form, () => Over(list, 0, 1), Long);
        Off(form);
        At("the next row", form, () => Over(list, 1, 0), Long);
        Off(form);
        At("a row with none, wider than its column", form, () => Over(list, 2, 0), Long);
        Off(form);
        list.Items[1].ToolTipText = "Another row,\nin two lines";
        At("a row's of two lines", form, () => Over(list, 1, 0), Long);
        Off(form);
        list.Items[1].ToolTipText = string.Join(' ', Enumerable.Repeat("Another row of many words", 12));
        At("a row's of many words", form, () => Over(list, 1, 0), Long);
        Off(form);
        for (int more = 0; more < 30; more++)
        {
            list.Items.Add(new ListViewItem([$"row {more}", "more"]) { ToolTipText = $"What row {more} is, by its number" });
        }
        At("a row's while the wheel takes it away", form, () => { Over(list, 0, 0); Wait(Long); Typing.Turn(-120); }, Before, Long);
        list.EnsureVisible(0);
        Off(form);
        At("a tab", form, () => Come(tabs.Handle, 12, 10), Long);
        At("the next tab", form, () => Come(tabs.Handle, tabs.GetTabRect(1).X + 8, 10), Long);
        Off(form);
        list.Hide();
        ToolStrip strip = new() { Name = "strip", Dock = DockStyle.None, Location = new Point(20, 100), GripStyle = ToolStripGripStyle.Hidden };
        strip.Items.Add(new ToolStripButton("Open") { ToolTipText = "Opens a file" });
        strip.Items.Add(new ToolStripButton("Close"));
        TextBox asked = new() { Name = "asked", Bounds = new Rectangle(20, 150, 100, 23) };
        using ErrorProvider errors = new() { BlinkStyle = ErrorBlinkStyle.NeverBlink };
        form.Controls.AddRange([strip, asked]);
        errors.SetError(asked, "Something is wrong here");
        Off(form);
        At("a strip's button", form, () => Come(strip.Handle, 10, 10), Long);
        At("the next button", form, () => Come(strip.Handle, strip.Items[1].Bounds.X + 8, 10), Long);
        Off(form);
        At("a sign that something is wrong", form, () => Come(form.Handle, 128, 161), Long);
        Off(form);
    }

    private static string Beside(Rectangle at, Rectangle from) => $"{at.X - from.X},{at.Y - from.Y} {at.Width}x{at.Height}";

    /// <summary>The mouse comes to a place in two steps, as a person's does in many.</summary>
    private static void Come(nint window, int x, int y)
    {
        const int Step = 5, Between = 30;
        Typing.MoveOver(window, x - Step, y);
        Wait(Between);
        Typing.MoveOver(window, x, y);
    }

    private static void Over(ListView list, int row, int cell)
    {
        Rectangle at = list.Items[row].SubItems[cell].Bounds;
        Come(list.Handle, at.X + 20, at.Y + (at.Height / 2));
    }
}
