namespace FormsApp;

/// <summary>A form with words to drag and a panel that takes words and files, which says what becomes of each.</summary>
internal sealed class Drops : Form
{
    public Drops()
    {
        (Text, StartPosition, Location, ClientSize) = ("Drops", FormStartPosition.Manual, new Point(600, 200), new Size(300, 200));
        Label gives = new() { Name = "gives", Text = "Words", BackColor = Color.LightBlue, Bounds = new Rectangle(10, 10, 100, 60) };
        Panel takes = new() { Name = "takes", AllowDrop = true, BackColor = Color.LightGreen, Bounds = new Rectangle(140, 10, 150, 170) };
        Controls.AddRange([gives, takes]);
        gives.MouseMove += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                Program.Say("drags");
                Program.Say($"dragged {gives.DoDragDrop("from the app", DragDropEffects.Copy | DragDropEffects.Move)}");
            }
        };
        takes.DragEnter += (_, e) => Program.Say($"entered with {Of(e)}");
        takes.DragOver += (_, e) => e.Effect = Of(e) == "nothing" ? DragDropEffects.None : DragDropEffects.Copy;
        takes.DragLeave += (_, _) => Program.Say("left");
        takes.DragDrop += (_, e) => Program.Say($"given {Of(e)}");
    }

    private static string Of(DragEventArgs e) => e.Data?.GetData(DataFormats.FileDrop) is string[] files ? $"files {string.Join('|', files)}" : e.Data?.GetData(DataFormats.UnicodeText) is string words ? $"words '{words}'" : "nothing";

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        foreach (Control each in Controls)
        {
            Rectangle at = RectangleToScreen(each.Bounds);
            Program.Say($"{each.Name} at {at.X},{at.Y},{at.Width},{at.Height}");
        }
        Program.Say("drops there");
    }
}
