namespace FormsApp;

/// <summary>A small form with a yes and a no, shown over another or by itself.</summary>
internal sealed class Asking : Form
{
    public Asking()
    {
        (Name, Text, FormBorderStyle, MaximizeBox, MinimizeBox, StartPosition, ClientSize) = ("dialog", "Asking", FormBorderStyle.FixedDialog, false, false, FormStartPosition.CenterParent, new Size(220, 90));
        Button yes = new() { Text = "&Yes", DialogResult = DialogResult.Yes, Bounds = new Rectangle(20, 45, 80, 28) };
        Button no = new() { Text = "&No", DialogResult = DialogResult.No, Bounds = new Rectangle(120, 45, 80, 28) };
        yes.Click += (_, _) =>
        {
            Program.Say($"{Name} yes");
            Close();
        };
        Deactivate += (_, _) => Program.Say($"{Name} left");
        yes.MouseEnter += (_, _) => Program.Say($"{Name} over yes");
        (AcceptButton, CancelButton) = (yes, no);
        Controls.AddRange([new Label { Text = "Shall it be so?", AutoSize = true, Location = new Point(20, 15) }, yes, no]);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Rectangle yes = RectangleToScreen(Controls[1].Bounds);
        Program.Say($"{Name} shown yes at {yes.X},{yes.Y},{yes.Width},{yes.Height}");
    }
}
