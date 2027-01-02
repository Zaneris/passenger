namespace FormsApp;

/// <summary>A form with windows of its own inside it, which says where each stands, which is active and what its menu holds. One a person has typed in
/// asks before it closes, and stays where they take that back.</summary>
internal sealed class Inside : Form
{
    private readonly MenuStrip menu = new() { Name = "menu" };

    public Inside()
    {
        (Text, IsMdiContainer, StartPosition, Location, ClientSize) = ("Inside", true, FormStartPosition.Manual, new Point(120, 100), new Size(700, 460));
        ToolStripMenuItem file = new("&File"), windows = new("&Window");
        menu.Items.AddRange([file, windows]);
        menu.MdiWindowListItem = windows;
        MainMenuStrip = menu;
        Controls.Add(menu);
        MdiChildActivate += (_, _) => Program.Say($"active {ActiveMdiChild?.Name ?? "none"}");
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        foreach ((string name, int x, int y) in new[] { ("one", 20, 20), ("two", 20, 220), ("three", 360, 40) })
        {
            Open(name, x, y);
        }
        Program.Say("inside there");
    }

    /// <summary>Opens a window in it, with a box to type in.</summary>
    private void Open(string name, int x, int y)
    {
        Form made = new() { Name = name, Text = name, MdiParent = this, StartPosition = FormStartPosition.Manual, Location = new Point(x, y), ClientSize = new Size(260, 120) };
        TextBox box = new() { Name = name + "-box", Bounds = new Rectangle(10, 40, 120, 23) };
        box.TextChanged += (_, _) => Program.Say($"{box.Name} says [{box.Text}]");
        made.Controls.Add(box);
        made.LocationChanged += (_, _) => Where(made);
        made.SizeChanged += (_, _) =>
        {
            Where(made);
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke(Buttons);
            }
        };
        made.FormClosing += (_, asked) =>
        {
            if (box.TextLength > 0)
            {
                Program.Say($"{name} asks");
                asked.Cancel = MessageBox.Show(this, $"Keep what you typed in {name}?", "Inside", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question) == DialogResult.Cancel;
                Program.Say($"{name} {(asked.Cancel ? "stays" : "goes")}");
            }
        };
        made.FormClosed += (_, _) => Program.Say($"{name} closed");
        made.Show();
        Where(made);
    }

    private void Where(Form child)
    {
        if (child.Parent is { } holder && Visible)
        {
            Rectangle at = holder.RectangleToScreen(child.Bounds);
            Program.Say($"{child.Name} {child.WindowState} at {at.X},{at.Y},{at.Width},{at.Height}");
        }
    }

    /// <summary>The buttons a large window has in this one's menu, once they stand there.</summary>
    private void Buttons()
    {
        foreach (ToolStripItem item in menu.Items.Cast<ToolStripItem>().Where(item => item.Available && item.Alignment == ToolStripItemAlignment.Right))
        {
            Rectangle at = menu.RectangleToScreen(item.Bounds);
            Program.Say($"menu has {item.Text?.Replace("&", "", StringComparison.Ordinal)} at {at.X},{at.Y},{at.Width},{at.Height}");
        }
    }
}
