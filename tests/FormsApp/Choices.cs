namespace FormsApp;

/// <summary>A form a person chooses in, which says what is chosen in its boxes and its list, and where they stand.</summary>
internal sealed class Choices : Form
{
    public Choices()
    {
        (Text, StartPosition, Location, ClientSize) = ("Choices", FormStartPosition.Manual, new Point(600, 200), new Size(300, 260));
        ComboBox kind = new() { Name = "kind", Bounds = new Rectangle(10, 10, 200, 23), DropDownStyle = ComboBoxStyle.DropDownList };
        ComboBox fruit = new() { Name = "fruit", Bounds = new Rectangle(10, 40, 200, 23) };
        ListBox list = new() { Name = "list", Bounds = new Rectangle(10, 150, 200, 94), SelectionMode = SelectionMode.MultiExtended };
        Button other = new() { Name = "other", Text = "Other", Bounds = new Rectangle(220, 10, 70, 25) };
        Controls.AddRange([kind, fruit, list, other]);
        foreach (ComboBox box in new[] { kind, fruit })
        {
            box.Items.AddRange(["Fresh", "Dried", "Frozen", "Cooked"]);
            box.DropDown += (_, _) => Program.Say($"{box.Name} opens");
            box.DropDownClosed += (_, _) => Program.Say($"{box.Name} closes");
            box.SelectionChangeCommitted += (_, _) => Program.Say($"{box.Name} is taken as {box.SelectedIndex}");
            box.SelectedIndexChanged += (_, _) => Program.Say($"{box.Name} is [{box.Text}]");
            box.TextUpdate += (_, _) => Program.Say($"{box.Name} says [{box.Text}]");
        }
        list.Items.AddRange([.. Enumerable.Range(1, 12).Select(row => $"Row {row}")]);
        list.SelectedIndexChanged += (_, _) => Program.Say($"list has {string.Join(',', list.SelectedIndices.Cast<int>())}");
        other.Click += (_, _) => Program.Say("other pressed");
        Deactivate += (_, _) => Program.Say("choices behind");
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        foreach (Control each in Controls)
        {
            Rectangle at = RectangleToScreen(each.Bounds);
            Program.Say($"{each.Name} at {at.X},{at.Y},{at.Width},{at.Height}");
        }
        Program.Say("choices there");
    }
}
