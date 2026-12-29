namespace FormsApp;

/// <summary>A form with a rich text box, a button that makes what is chosen in it red and a check box the system draws, which says what the box holds, how what is chosen looks, which
/// address was pressed, and what is marked for who uses the keys.</summary>
internal sealed class Notes : Form
{
    public Notes()
    {
        (Text, StartPosition, Location, ClientSize) = ("Notes", FormStartPosition.Manual, new Point(600, 200), new Size(300, 200));
        RichTextBox rich = new() { Name = "rich", Bounds = new Rectangle(10, 10, 280, 130), Font = new Font("Segoe UI", 9) };
        Button red = new() { Name = "red", Text = "R&ed", Bounds = new Rectangle(10, 160, 75, 25) };
        CheckBox systems = new() { Name = "systems", Text = "S&ystem", Bounds = new Rectangle(100, 160, 120, 25), FlatStyle = FlatStyle.System };
        Controls.AddRange([rich, red, systems]);
        ChangeUICues += (_, e) => Program.Say($"marks{(e.ShowFocus ? " focus" : string.Empty)}{(e.ShowKeyboard ? " letters" : string.Empty)}");
        red.Click += (_, _) =>
        {
            rich.SelectionColor = Color.Red;
            rich.Focus();
            Says(rich);
        };
        rich.TextChanged += (_, _) =>
        {
            Program.Say($"rich holds [{rich.Text.Replace("\n", "|", StringComparison.Ordinal)}]");
            if (rich.Text.IndexOf("www.", StringComparison.Ordinal) is >= 0 and int address)
            {
                Point at = rich.PointToScreen(rich.GetPositionFromCharIndex(address));
                Program.Say($"address at {at.X},{at.Y},40,15");
            }
        };
        rich.SelectionChanged += (_, _) => Says(rich);
        rich.LinkClicked += (_, e) => Program.Say($"pressed {e.LinkText}");
    }

    private static void Says(RichTextBox rich) => Program.Say($"rich has {rich.SelectionStart}+{rich.SelectionLength} {(rich.SelectionColor.ToArgb() == Color.Red.ToArgb() ? "red" : "plain")}");

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        foreach (Control each in Controls)
        {
            Rectangle at = RectangleToScreen(each.Bounds);
            Program.Say($"{each.Name} at {at.X},{at.Y},{at.Width},{at.Height}");
        }
        Program.Say("notes there");
    }
}
