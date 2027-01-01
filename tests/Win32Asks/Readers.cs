using System.Reflection;

namespace Win32Asks;

/// <summary>What Windows Forms' standard controls say of themselves to who reads the screen: by their accessible objects, as a program asks them, and by the elements
/// UI Automation walks, which a reader hears. Those are Windows Forms' own, and take what they lack from what the system says of its controls
/// (CreateStdAccessibleObject), so what differs is that.</summary>
internal static class Readers
{
    private const int NextSibling = 1, FirstChild = 3, ControlType = 30003, Name = 30005, HasKeys = 30008, TakesKeys = 30009, IsOn = 30010, IsSecret = 30019, Value = 30045, ReadOnly = 30046, Toggled = 30086;
    private const BindingFlags Within = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    /// <summary>The most of a list's parts that are asked, and how deep.</summary>
    private const int Most = 14, Deepest = 4;

    private static Form shown = null!;

    /// <summary>A control an app draws itself, which says no more of itself than it must.</summary>
    private sealed class Drawn : Control;

    /// <summary>What a control says of itself that nobody sees, by itself or by what it lies in.</summary>
    private static void OfUnseen()
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(200, 200) };
        Panel hidden = new() { Visible = false }, shown = new();
        form.Controls.Add(hidden);
        form.Controls.Add(shown);
        form.Show();
        foreach ((string kind, Func<Control> made) in new (string, Func<Control>)[] { ("a button", () => new Button()), ("an edit box", () => new TextBox()), ("a list", () => new ListBox()), ("a panel", () => new Panel()) })
        {
            List<string> told = [];
            foreach ((string where, Control? holder, bool isSeen) in new (string, Control?, bool)[] { ("of no form", null, true), ("in a hidden panel", hidden, true), ("hidden in a panel", shown, false), ("in a panel", shown, true) })
            {
                using Control one = made();
                (one.Parent, one.Visible) = (holder, isSeen);
                _ = one.Handle;
                told.Add($"{where}: {one.AccessibilityObject.State}");
            }
            Program.Tell($"{kind} that nobody sees", string.Join("; ", told));
        }
    }

    public static void Ask()
    {
        OfUnseen();
        using Form form = new() { Text = "Readers", Name = "form", StartPosition = FormStartPosition.Manual, Location = new Point(60, 40), ClientSize = new Size(860, 620), AutoScaleMode = AutoScaleMode.None };
        shown = form;
        form.Controls.AddRange([.. Simple(), .. Boxes(), .. Lists(), .. Rest()]);
        form.Show();
        form.Activate();
        Application.DoEvents();
        Tell("form", form.AccessibilityObject);
        foreach (Control control in form.Controls.Cast<Control>().OrderBy(control => control.TabIndex))
        {
            Tell(control.Name, control.AccessibilityObject);
        }
        TextBox line = (TextBox)form.Controls["line"]!;
        line.Focus();
        line.Select(2, 3);
        Tell("line with the keys", line.AccessibilityObject);
        ListBox list = (ListBox)form.Controls["list"]!;
        list.Focus();
        Tell("list with the keys", list.AccessibilityObject);
        ToolStripMenuItem file = (ToolStripMenuItem)((MenuStrip)form.Controls["menu"]!).Items[0];
        file.ShowDropDown();
        Application.DoEvents();
        Tell("menu opened", file.DropDown.AccessibilityObject);
        file.HideDropDown();
        ComboBox combo = (ComboBox)form.Controls["choice"]!;
        combo.Focus();
        combo.DroppedDown = true;
        Application.DoEvents();
        Tell("choice opened", combo.AccessibilityObject);
        combo.DroppedDown = false;
    }

    private static Control[] Simple() =>
    [
        new Button { Name = "ok", Text = "&OK", Bounds = new Rectangle(10, 40, 80, 25) },
        new Button { Name = "off", Text = "Off", Enabled = false, Bounds = new Rectangle(100, 40, 80, 25) },
        new Button { Name = "named", Text = "…", AccessibleName = "Choose a folder", AccessibleDescription = "Where the files go", Bounds = new Rectangle(190, 40, 30, 25) },
        new CheckBox { Name = "ticked", Text = "&Ticked", Checked = true, Bounds = new Rectangle(10, 70, 80, 22) },
        new CheckBox { Name = "unticked", Text = "Not ticked", Bounds = new Rectangle(100, 70, 90, 22) },
        new CheckBox { Name = "half", Text = "Half", ThreeState = true, CheckState = CheckState.Indeterminate, Bounds = new Rectangle(200, 70, 80, 22) },
        new RadioButton { Name = "this", Text = "This", Checked = true, Bounds = new Rectangle(10, 95, 80, 22) },
        new RadioButton { Name = "that", Text = "That", Bounds = new Rectangle(100, 95, 80, 22) },
        new Label { Name = "words", Text = "Words &alone", Bounds = new Rectangle(10, 120, 120, 20) },
        new LinkLabel { Name = "link", Text = "Read more here", LinkArea = new LinkArea(10, 4), Bounds = new Rectangle(140, 120, 120, 20) },
        new Drawn { Name = "own", Text = "A control of the app's own", Bounds = new Rectangle(190, 95, 90, 20) },
    ];

    private static Control[] Boxes()
    {
        ComboBox choice = new() { Name = "choice", DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(100, 260, 120, 23) };
        choice.Items.AddRange(["Red", "Green", "Blue"]);
        choice.SelectedIndex = 1;
        ComboBox typed = new() { Name = "typed", Text = "Amber", Bounds = new Rectangle(100, 290, 120, 23) };
        typed.Items.AddRange(["Red", "Green"]);
        return
        [
            new Label { Name = "name-of-line", Text = "&Name:", Bounds = new Rectangle(10, 150, 80, 20) },
            new TextBox { Name = "line", Text = "Ada Lovelace", Bounds = new Rectangle(100, 150, 120, 23) },
            new Label { Name = "name-of-secret", Text = "Password:", Bounds = new Rectangle(10, 180, 80, 20) },
            new TextBox { Name = "secret", Text = "hidden", UseSystemPasswordChar = true, Bounds = new Rectangle(100, 180, 120, 23) },
            new TextBox { Name = "fixed", Text = "Only read", ReadOnly = true, Bounds = new Rectangle(230, 150, 70, 23) },
            new TextBox { Name = "hinted", PlaceholderText = "Search", Bounds = new Rectangle(230, 180, 70, 23) },
            new TextBox { Name = "lines", Multiline = true, Text = "First\r\nSecond", Bounds = new Rectangle(100, 210, 120, 45) },
            new Label { Name = "name-of-choice", Text = "Color:", Bounds = new Rectangle(10, 260, 80, 20) },
            choice, typed,
            new NumericUpDown { Name = "number", Value = 7, Bounds = new Rectangle(230, 260, 70, 23) },
            new DateTimePicker { Name = "date", Value = new DateTime(2026, 12, 24), Format = DateTimePickerFormat.Short, Bounds = new Rectangle(230, 290, 90, 23) },
        ];
    }

    private static Control[] Lists()
    {
        ListBox list = new() { Name = "list", Bounds = new Rectangle(330, 40, 120, 70), IntegralHeight = false };
        list.Items.AddRange(["Apple", "Pear", "Plum", "Cherry", "Quince", "Medlar"]);
        list.SelectedIndex = 2;
        CheckedListBox boxes = new() { Name = "boxes", Bounds = new Rectangle(460, 40, 120, 70) };
        boxes.Items.Add("Milk", isChecked: true);
        boxes.Items.Add("Bread", isChecked: false);
        TreeView tree = new() { Name = "tree", Bounds = new Rectangle(330, 120, 120, 120) };
        TreeNode opened = tree.Nodes.Add("Opened");
        opened.Nodes.AddRange([new TreeNode("Chosen"), new TreeNode("Closed", [new TreeNode("Inside")])]);
        opened.Expand();
        tree.SelectedNode = opened.Nodes[0];
        ListView details = new() { Name = "details", View = View.Details, Bounds = new Rectangle(460, 120, 200, 120) };
        details.Columns.Add("Name", 90);
        details.Columns.Add("Size", 60);
        details.Items.AddRange([new ListViewItem(["One", "1 KB"]), new ListViewItem(["Two", "2 KB"]) { Selected = true }]);
        DataGridView grid = new() { Name = "grid", Bounds = new Rectangle(330, 250, 330, 110), AllowUserToAddRows = false };
        grid.Columns.Add("Name", "Name");
        grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Sold" });
        grid.Rows.Add("First", true);
        grid.Rows.Add("Second", false);
        return [list, boxes, tree, details, grid];
    }

    private static Control[] Rest()
    {
        TabControl tabs = new() { Name = "tabs", Bounds = new Rectangle(10, 330, 210, 100) };
        tabs.TabPages.AddRange([new TabPage("General") { Name = "general" }, new TabPage("Advanced") { Name = "advanced" }]);
        tabs.TabPages[0].Controls.Add(new Button { Name = "inside", Text = "Inside", Bounds = new Rectangle(5, 5, 80, 25) });
        GroupBox group = new() { Name = "group", Text = "Sizes", Bounds = new Rectangle(230, 330, 90, 90) };
        group.Controls.Add(new RadioButton { Name = "small", Text = "Small", Checked = true, Bounds = new Rectangle(5, 20, 70, 22) });
        MenuStrip menu = new() { Name = "menu" };
        ToolStripMenuItem file = new("&File"), open = new("&Open…", null, null, System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.O), done = new("Done") { Checked = true };
        file.DropDownItems.AddRange([open, new ToolStripSeparator(), done, new ToolStripMenuItem("Gone") { Enabled = false }]);
        menu.Items.AddRange([file, new ToolStripMenuItem("&Edit")]);
        ToolStrip tools = new() { Name = "tools", Dock = DockStyle.None, Bounds = new Rectangle(10, 440, 300, 25) };
        tools.Items.AddRange([new ToolStripButton("Save") { ToolTipText = "Saves the file" }, new ToolStripButton("Bold") { CheckOnClick = true, Checked = true }, new ToolStripTextBox { Name = "find", Text = "looked for" }]);
        StatusStrip status = new() { Name = "status" };
        status.Items.Add(new ToolStripStatusLabel("Ready"));
        return
        [
            tabs, group, menu, tools, status,
            new ProgressBar { Name = "progress", Value = 40, Bounds = new Rectangle(330, 370, 150, 20) },
            new TrackBar { Name = "slider", Value = 3, Bounds = new Rectangle(490, 370, 150, 40) },
            new VScrollBar { Name = "bar", Value = 20, Bounds = new Rectangle(650, 370, 20, 80) },
            new RichTextBox { Name = "rich", Text = "Rich words", Bounds = new Rectangle(330, 420, 150, 40) },
        ];
    }

    private static void Tell(string of, AccessibleObject said)
    {
        Tell(of, said, 0, isWalked: false);
        Tell($"{of}, walked", said, 0, isWalked: true);
    }

    /// <summary>Tells one and what is in it, as a program finds that by number or as UI Automation walks it.</summary>
    private static void Tell(string of, AccessibleObject said, int depth, bool isWalked)
    {
        AccessibleObject[] inside = [.. (isWalked ? Walked(said) : Numbered(said)).Take(Most + 1)];
        Program.Tell(of, $"{Tried(() => isWalked ? Element(said) : Public(said))}, holds {(inside.Length > Most ? "more" : inside.Length)}");
        for (int i = 0; i < Math.Min(inside.Length, Most) && depth < Deepest; i++)
        {
            Tell($"{of}/{i}", inside[i], depth + 1, isWalked);
        }
    }

    private static string Public(AccessibleObject said) =>
        $"{said.Role} {Quoted(said.Name)} value {Quoted(said.Value)} is {said.State} at {At(said.Bounds)} keys {Quoted(said.KeyboardShortcut)} does {Quoted(said.DefaultAction)} help {Quoted(said.Help)} {Quoted(said.Description)}";

    private static string Element(AccessibleObject said) =>
        $"type {Asked(said, ControlType)} {Quoted(Asked(said, Name))} value {Quoted(Asked(said, Value))} on {Asked(said, IsOn)} takes keys {Asked(said, TakesKeys)} has them {Asked(said, HasKeys)} secret {Asked(said, IsSecret)} read only {Asked(said, ReadOnly)} toggled {Asked(said, Toggled)}";

    private static IEnumerable<AccessibleObject> Numbered(AccessibleObject said)
    {
        int count = said.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            if (said.GetChild(i) is { } child)
            {
                yield return child;
            }
        }
    }

    private static IEnumerable<AccessibleObject> Walked(AccessibleObject said)
    {
        for (AccessibleObject? next = Goes(said, FirstChild); next is not null; next = Goes(next, NextSibling))
        {
            yield return next;
        }
    }

    private static AccessibleObject? Goes(AccessibleObject from, int way)
    {
        MethodInfo goes = typeof(AccessibleObject).GetMethod("FragmentNavigate", Within)!;
        return goes.Invoke(from, [Enum.ToObject(goes.GetParameters()[0].ParameterType, way)]) as AccessibleObject;
    }

    /// <summary>What an element answers for one of UI Automation's properties.</summary>
    private static string? Asked(AccessibleObject said, int property)
    {
        MethodInfo asks = typeof(AccessibleObject).GetMethod("GetPropertyValue", Within)!;
        object answer = asks.Invoke(said, [Enum.ToObject(asks.GetParameters()[0].ParameterType, property)])!;
        return answer.GetType().GetMethod("ToObject", Within)!.Invoke(answer, null)?.ToString();
    }

    private static string At(Rectangle place)
    {
        Point corner = shown.PointToScreen(Point.Empty);
        return place.IsEmpty ? "nowhere" : $"{place.X - corner.X},{place.Y - corner.Y} {place.Width}x{place.Height}";
    }

    private static string Quoted(string? text) => text is null ? "none" : $"\"{text.ReplaceLineEndings("|")}\"";

    private static string Tried(Func<string> asks)
    {
        try
        {
            return asks();
        }
        catch (Exception failed) when ((failed.InnerException ?? failed) is not OutOfMemoryException)
        {
            return $"throws {(failed.InnerException ?? failed).GetType().Name}";
        }
    }
}
