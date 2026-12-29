namespace FormsApp;

/// <summary>A form a person types in, which says what each of its boxes holds as it changes, and where they stand.</summary>
internal sealed class Texts : Form
{
    public Texts()
    {
        (Text, StartPosition, Location, ClientSize) = ("Texts", FormStartPosition.Manual, new Point(600, 200), new Size(300, 200));
        TextBox line = new() { Name = "line", Bounds = new Rectangle(10, 10, 200, 23) };
        TextBox lines = new() { Name = "lines", Bounds = new Rectangle(10, 40, 200, 80), Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical };
        TextBox secret = new() { Name = "secret", Bounds = new Rectangle(10, 130, 200, 23), UseSystemPasswordChar = true };
        // Takes figures alone, as apps have it: a letter's key is suppressed before it types.
        TextBox figures = new() { Name = "figures", Bounds = new Rectangle(10, 160, 200, 23) };
        figures.KeyDown += (_, key) => key.SuppressKeyPress = key.KeyCode is >= Keys.A and <= Keys.Z;
        TextBox word = new() { Name = "word", Bounds = new Rectangle(220, 10, 70, 23), AutoCompleteCustomSource = ["apple"], AutoCompleteSource = AutoCompleteSource.CustomSource, AutoCompleteMode = AutoCompleteMode.Append };
        word.KeyPress += (_, key) => Program.Say($"word typed {(int)key.KeyChar}");
        Controls.AddRange([line, lines, secret, figures, word]);
        foreach (TextBox box in Controls)
        {
            box.TextChanged += (_, _) => Say(box, "holds");
            box.KeyUp += (_, _) => Say(box, "stands");
            box.MouseUp += (_, _) => Program.Say($"{box.Name} pressed, {(box.Focused ? "with" : "without")} the keys");
        }
    }

    private static void Say(TextBox box, string what) => Program.Say($"{box.Name} {what} [{box.Text.ReplaceLineEndings("|")}] {box.SelectionStart}+{box.SelectionLength}");

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        foreach (Control box in Controls)
        {
            Rectangle at = RectangleToScreen(box.Bounds);
            Program.Say($"{box.Name} at {at.X},{at.Y},{at.Width},{at.Height}");
        }
        Program.Say("texts there");
    }
}
