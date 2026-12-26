namespace Win32Asks;

/// <summary>A form of the controls most apps are made of, with a menu, a strip of tools and a status bar, one with the keys and some
/// that are off: how a whole app looks light, and dark by its own word (Application.SetColorMode).</summary>
internal static class Common
{
    /// <summary>The form's client area as its window draws it, in a folder.</summary>
    public static void Picture(string into, bool dark)
    {
        using Form form = Made();
        Picture(form, Path.Combine(into, dark ? "dark-common.png" : "common.png"));
    }

    /// <summary>The same form read from right to left, its controls where they were or mirrored with it.</summary>
    public static void Turned(string into, bool mirrored)
    {
        using Form form = Made();
        (form.RightToLeft, form.RightToLeftLayout) = (RightToLeft.Yes, mirrored);
        Picture(form, Path.Combine(into, mirrored ? "mirrored.png" : "turned.png"));
    }

    /// <summary>A tree, lists and a grid, each with what is chosen in it, while the keys are elsewhere and as they are in each.</summary>
    public static void Lists(string into, bool dark)
    {
        using Form form = new() { Text = "Lists", StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ClientSize = new Size(700, 460), AutoScaleMode = AutoScaleMode.None };
        TreeView tree = new() { HideSelection = false, Bounds = new Rectangle(10, 10, 200, 210) };
        TreeNode opened = tree.Nodes.Add("Opened");
        opened.Nodes.AddRange([new TreeNode("Chosen"), new TreeNode("Another"), new TreeNode("Closed", [new TreeNode("Inside")])]);
        opened.Expand();
        tree.SelectedNode = opened.Nodes[0];
        ListView grouped = Filled(View.Details, new Rectangle(220, 10, 230, 210)), whole = Filled(View.Details, new Rectangle(460, 10, 230, 210)), icons = Filled(View.LargeIcon, new Rectangle(10, 230, 200, 100));
        grouped.Groups.AddRange([new ListViewGroup("First"), new ListViewGroup("Second")]);
        for (int i = 0; i < grouped.Items.Count; i++)
        {
            grouped.Items[i].Group = grouped.Groups[i % 2];
        }
        whole.FullRowSelect = true;
        DataGridView grid = new() { Bounds = new Rectangle(220, 230, 470, 210), AllowUserToAddRows = false };
        grid.Columns.Add("Name", "Name");
        grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Sold", Width = 60 });
        grid.Columns.Add(new DataGridViewButtonColumn { HeaderText = "More", Width = 70 });
        DataGridViewComboBoxColumn kinds = new() { HeaderText = "Kind", Width = 90 };
        kinds.Items.AddRange("Fresh", "Dried");
        grid.Columns.Add(kinds);
        for (int i = 0; i < 5; i++)
        {
            grid.Rows.Add($"Row {i + 1}", i % 2 == 0, "Open", i % 2 == 0 ? "Fresh" : "Dried");
        }
        Button keys = new() { Text = "Keys", Bounds = new Rectangle(10, 340, 90, 25), TabIndex = 0 };
        form.Controls.AddRange([keys, tree, grouped, whole, icons, grid]);
        foreach ((string name, Control held) in new (string, Control)[] { ("", keys), ("-tree", tree), ("-grouped", grouped), ("-whole", whole), ("-icons", icons) })
        {
            held.Focus();
            Picture(form, Path.Combine(into, $"{(dark ? "dark-" : "")}lists{name}.png"));
        }
    }

    private static ListView Filled(View view, Rectangle at)
    {
        ListView list = new() { View = view, HideSelection = false, Bounds = at };
        list.Columns.Add("Name", 110);
        list.Columns.Add("Size", 70, HorizontalAlignment.Right);
        for (int i = 0; i < 5; i++)
        {
            list.Items.Add(new ListViewItem([$"Item {i + 1}", $"{i * 10}"]));
        }
        list.Items[2].Selected = true;
        return list;
    }

    private static void Picture(Form form, string into)
    {
        const int Settled = 1500, Step = 50;
        form.Show();
        form.Activate();
        for (int waited = 0; waited < (OperatingSystem.IsWindows() ? Settled : Step); waited += Step)
        {
            Application.DoEvents();
            Thread.Sleep(Step);
        }
        using Bitmap inside = Boxes.Inside(form.Handle);
        inside.Save(into);
    }

    private static Form Made()
    {
        const int Column = 200, Row = 30, Wide = 180, Left = 12, Top = 60;
        Form form = new() { Text = "Common", StartPosition = FormStartPosition.Manual, Location = new Point(40, 40), ClientSize = new Size(820, 560), AutoScaleMode = AutoScaleMode.None };
        int column = 0, row = 0;
        void Put(Control control, int rows = 1)
        {
            control.Bounds = new Rectangle(Left + (column * Column), Top + (row * Row), Wide, (rows * Row) - 6);
            control.TabIndex = form.Controls.Count;
            form.Controls.Add(control);
            row += rows;
        }
        void Next() => (column, row) = (column + 1, 0);

        Put(new Button { Text = "With the keys" });
        Put(new Button { Text = "Button" });
        Put(new Button { Text = "Off", Enabled = false });
        Put(new Button { Text = "Flat", FlatStyle = FlatStyle.Flat });
        Put(new CheckBox { Text = "Checked", Checked = true });
        Put(new CheckBox { Text = "Not checked" });
        Put(new CheckBox { Text = "Off", Checked = true, Enabled = false });
        Put(new RadioButton { Text = "Chosen", Checked = true });
        Put(new RadioButton { Text = "Not chosen" });
        Put(new Label { Text = "A label" });
        Put(new Label { Text = "A label that is off", Enabled = false });
        Put(new LinkLabel { Text = "A link" });
        Put(new ProgressBar { Value = 60 });
        Put(new TrackBar { Value = 4, AutoSize = false });
        Next();
        Put(new TextBox { Text = "Text" });
        Put(new TextBox { Text = "Off", Enabled = false });
        Put(new TextBox { Text = "Read only", ReadOnly = true });
        Put(new TextBox { PlaceholderText = "A hint" });
        Put(new TextBox { Text = string.Join("\r\n", Enumerable.Range(1, 9)), Multiline = true, ScrollBars = ScrollBars.Vertical }, 2);
        ComboBox typed = new() { Text = "Typed" }, chosen = new() { DropDownStyle = ComboBoxStyle.DropDownList }, off = new() { DropDownStyle = ComboBoxStyle.DropDownList, Enabled = false };
        foreach (ComboBox each in new[] { typed, chosen, off })
        {
            each.Items.AddRange(["One", "Two"]);
            Put(each);
        }
        (chosen.SelectedIndex, off.SelectedIndex) = (0, 1);
        Put(new NumericUpDown { Value = 7 });
        Put(new DateTimePicker { Value = new DateTime(2026, 5, 4), Format = DateTimePickerFormat.Short });
        Put(new RichTextBox { Text = "Rich text" }, 2);
        Next();
        ListBox list = new() { IntegralHeight = false };
        list.Items.AddRange([.. Enumerable.Range(1, 12).Select(each => $"Item {each}")]);
        list.SelectedIndex = 1;
        Put(list, 3);
        CheckedListBox marks = new() { IntegralHeight = false };
        marks.Items.Add("Marked", isChecked: true);
        marks.Items.Add("Not marked");
        Put(marks, 2);
        TreeView tree = new();
        tree.Nodes.Add("Root").Nodes.Add("Child");
        tree.Nodes.Add("Second");
        tree.ExpandAll();
        Put(tree, 3);
        ListView view = new() { View = View.Details, GridLines = true };
        view.Columns.Add("Name", 90);
        view.Columns.Add("Kind", 70);
        view.Items.Add(new ListViewItem(["One", "first"]));
        view.Items.Add(new ListViewItem(["Two", "second"]));
        Put(view, 3);
        Next();
        GroupBox group = new() { Text = "Group" };
        group.Controls.Add(new RadioButton { Text = "Inside", Bounds = new Rectangle(10, 18, 100, 24) });
        Put(group, 2);
        TabControl tabs = new();
        tabs.TabPages.Add("First");
        tabs.TabPages.Add("Second");
        tabs.TabPages[0].Controls.Add(new Label { Text = "On a page", Location = new Point(8, 8) });
        Put(tabs, 4);
        DataGridView grid = new() { AllowUserToAddRows = false, RowHeadersWidth = 30 };
        grid.Columns.Add("name", "Name");
        grid.Columns.Add("kind", "Kind");
        grid.Columns[0].Width = grid.Columns[1].Width = 65;
        grid.Rows.Add("One", "first");
        grid.Rows.Add("Two", "second");
        Put(grid, 4);
        Put(new Panel { BorderStyle = BorderStyle.FixedSingle }, 2);

        ToolStrip tools = new();
        tools.Items.AddRange([new ToolStripButton("New"), new ToolStripButton("Pressed") { Checked = true }, new ToolStripButton("Off") { Enabled = false }, new ToolStripSeparator(), new ToolStripComboBox { Text = "Tool" }, new ToolStripDropDownButton("More")]);
        StatusStrip status = new();
        status.Items.AddRange([new ToolStripStatusLabel("Ready"), new ToolStripProgressBar { Value = 40 }]);
        MenuStrip menu = new();
        menu.Items.AddRange([new ToolStripMenuItem("&File"), new ToolStripMenuItem("&Edit"), new ToolStripMenuItem("Off") { Enabled = false }]);
        form.Controls.Add(tools);
        form.Controls.Add(menu);
        form.Controls.Add(status);
        form.MainMenuStrip = menu;
        return form;
    }
}
