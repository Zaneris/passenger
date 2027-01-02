namespace Win32Asks;

/// <summary>Controls read from right to left, as an app for Arabic or Hebrew has them: that each keeps its words and what is chosen in it, however and whenever it is
/// turned round.</summary>
internal static class FromRight
{
    private const string Hebrew = "\u05E9\u05DC\u05D5\u05DD, 12 words";

    private static readonly (string Name, Func<Control> Made)[] Kinds =
    [
        ("text", () => new TextBox { Text = Hebrew }), ("lines", () => new TextBox { Multiline = true, Text = $"{Hebrew}\r\ntwo" }), ("rich", () => new RichTextBox { Text = $"{Hebrew}\ntwo" }),
        ("rich as RTF", () => new RichTextBox { Rtf = @"{\rtf1\ansi {\b bold} and plain\par two}" }), ("masked", () => new MaskedTextBox { Mask = "00-00", Text = "1234" }), ("number", () => new NumericUpDown { Value = 42 }),
        ("domain", () => { DomainUpDown made = new(); made.Items.Add("one"); made.SelectedIndex = 0; return made; }), ("label", () => new Label { Text = Hebrew }), ("button", () => new Button { Text = Hebrew }), ("check", () => new CheckBox { Text = Hebrew, Checked = true }),
        ("list", () => { ListBox made = new(); made.Items.AddRange(["one", "two"]); made.SelectedIndex = 1; return made; }), ("combo", () => { ComboBox made = new(); made.Items.AddRange(["one", "two"]); made.SelectedIndex = 1; return made; }),
        ("typed combo", () => new ComboBox { Text = "typed" }), ("tree", () => { TreeView made = new(); made.Nodes.Add("node").Nodes.Add("child"); made.SelectedNode = made.Nodes[0]; return made; }),
        ("view", () => { ListView made = new() { View = View.Details }; made.Columns.Add("Name"); made.Items.Add(new ListViewItem(["item", "beside"]) { Selected = true }); return made; }),
        ("tabs", () => { TabControl made = new(); made.TabPages.Add("one"); made.TabPages.Add("two"); made.SelectedIndex = 1; return made; }), ("date", () => new DateTimePicker { Value = new DateTime(2024, 2, 14) }),
        ("grid", () => { DataGridView made = new(); made.Columns.Add("a", "Name"); made.Rows.Add("cell"); return made; }),
    ];

    public static void Ask()
    {
        foreach ((string name, Func<Control> made) in Kinds)
        {
            Turned($"{name}, in a form that is", made, (form, control) => { form.RightToLeft = RightToLeft.Yes; form.Controls.Add(control); }, _ => { });
            Turned($"{name}, its form before it is shown", made, (form, control) => { form.Controls.Add(control); form.RightToLeft = RightToLeft.Yes; }, _ => { });
            Turned($"{name}, once shown", made, (form, control) => form.Controls.Add(control), control => control.RightToLeft = RightToLeft.Yes);
            Turned($"{name}, its form once shown", made, (form, control) => form.Controls.Add(control), control => control.FindForm()!.RightToLeft = RightToLeft.Yes);
            Turned($"{name}, there and back", made, (form, control) => form.Controls.Add(control), control => { control.RightToLeft = RightToLeft.Yes; control.RightToLeft = RightToLeft.No; });
        }
    }

    private static void Turned(string asked, Func<Control> made, Action<Form, Control> puts, Action<Control> after)
    {
        using Form form = new() { Text = "From the right", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(300, 200) };
        Control control = made();
        int told = 0;
        control.TextChanged += (_, _) => told++;
        puts(form, control);
        form.Show();
        Typing.Pump();
        after(control);
        Typing.Pump();
        Program.Tell(asked, $"'{control.Text.ReplaceLineEndings("|")}' told {told} {Chosen(control)} reads {Native.GetWindowLongPtrW(control.Handle, -20) & 0x7000:X}");
    }

    private static string Chosen(Control control) => control switch
    {
        RichTextBox rich => $"aligned {rich.SelectionAlignment} starts bold {rich.SelectionFont?.Bold}", TextBoxBase text => $"{text.SelectionStart}+{text.SelectionLength}",
        ListBox list => $"{list.SelectedIndex} of {list.Items.Count}", ComboBox combo => $"{combo.SelectedIndex} of {combo.Items.Count}", TreeView tree => $"'{tree.SelectedNode?.Text}' of {tree.GetNodeCount(true)}",
        ListView view => $"{view.SelectedIndices.Count} chosen of {view.Items.Count}", TabControl tabs => $"{tabs.SelectedIndex} of {tabs.TabCount}", CheckBox check => $"{check.Checked}", DataGridView grid => $"'{grid.Rows[0].Cells[0].Value}'", _ => string.Empty,
    };
}
