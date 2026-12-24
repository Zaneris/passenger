namespace Win32Asks;

/// <summary>A form of the controls most apps are made of, with a menu, a strip of tools and a status bar, one with the keys and some
/// that are off: how a whole app looks light, and dark by its own word (Application.SetColorMode).</summary>
internal static class Common
{
    /// <summary>The form's client area as its window draws it, in a folder.</summary>
    public static void Picture(string into, bool dark)
    {
        const int Settled = 1500, Step = 50;
        using Form form = Made();
        form.Show();
        form.Activate();
        for (int waited = 0; waited < (OperatingSystem.IsWindows() ? Settled : Step); waited += Step)
        {
            Application.DoEvents();
            Thread.Sleep(Step);
        }
        using Bitmap inside = Boxes.Inside(form.Handle);
        inside.Save(Path.Combine(into, dark ? "dark-common.png" : "common.png"));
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
