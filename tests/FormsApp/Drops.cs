namespace FormsApp;

/// <summary>A form with words to drag and a panel that takes words and files, which says what becomes of each.</summary>
internal sealed class Drops : Form
{
    /// <summary>The words there are to drag.</summary>
    private readonly string words;

    public Drops(string? file, Point? at = null, int letters = 0)
    {
        words = letters > 0 ? new string('w', letters) : "from the app";
        (Text, StartPosition, Location, ClientSize) = ("Drops", FormStartPosition.Manual, at ?? new Point(600, 200), new Size(300, 200));
        Label gives = new() { Name = "gives", Text = "Words", BackColor = Color.LightBlue, Bounds = new Rectangle(10, 10, 100, 60) };
        Panel takes = new() { Name = "takes", AllowDrop = true, BackColor = Color.LightGreen, Bounds = new Rectangle(140, 10, 150, 170) };
        Controls.AddRange([gives, takes]);
        if (file is not null)
        {
            Label files = new() { Name = "file", Text = "A file", BackColor = Color.LightYellow, Bounds = new Rectangle(10, 100, 100, 60) };
            Feeds(files);
            files.MouseMove += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    Program.Say("drags");
                    Program.Say($"dragged the file {files.DoDragDrop(new DataObject(DataFormats.FileDrop, new[] { file }), DragDropEffects.Copy)}");
                }
            };
            Controls.Add(files);
            // In the order they are told of below.
            Controls.SetChildIndex(files, 1);
        }
        Feeds(gives);
        gives.MouseMove += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                Program.Say("drags");
                Program.Say($"dragged {gives.DoDragDrop(words, DragDropEffects.Copy | DragDropEffects.Move)}");
            }
        };
        takes.DragEnter += (_, e) => Program.Say($"entered with {Of(e)}");
        takes.DragOver += (_, e) => e.Effect = Of(e) == "nothing" ? DragDropEffects.None : DragDropEffects.Copy;
        takes.DragLeave += (_, _) => Program.Say("left");
        takes.DragDrop += (_, e) => Program.Say($"given {Of(e)}");
    }

    /// <summary>Says what may be done with what is dragged from a part of it, as often as that becomes something else.</summary>
    private static void Feeds(Control gives)
    {
        DragDropEffects may = DragDropEffects.None;
        gives.MouseDown += (_, _) => may = DragDropEffects.None;
        gives.GiveFeedback += (_, e) =>
        {
            if (e.Effect != may)
            {
                Program.Say($"may {may = e.Effect}");
            }
        };
    }

    private static string Of(DragEventArgs e) => e.Data?.GetData(DataFormats.FileDrop) is string[] files ? $"files {string.Join('|', files)}" : e.Data?.GetData(DataFormats.UnicodeText) is string words ? words.Length > Most ? $"{words.Length} letters" : $"words '{words}'" : "nothing";

    /// <summary>Longer words are told by how many letters they have.</summary>
    private const int Most = 100;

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
