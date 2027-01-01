namespace FormsApp;

/// <summary>A form as large as the screen from its start, as its designer has it, with a part that fills it.</summary>
internal sealed class Large : Form
{
    private static Large? last;
    private readonly Label fills = new() { Dock = DockStyle.Fill, BackColor = Color.SteelBlue };

    private Large()
    {
        (Text, StartPosition, Location, ClientSize, WindowState) = ("Large", FormStartPosition.Manual, new Point(60, 50), new Size(400, 300), FormWindowState.Maximized);
        Controls.Add(fills);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Tell("loads");
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Tell("shown");
    }

    /// <summary>large: opens it; large Normal, or another state: has it stand so; large placed: has it be large by hand, and stand elsewhere once it isn't.</summary>
    public static void Do(string[] asked)
    {
        if (asked is [_, "placed"])
        {
            ByHand.PlaceLarge(last!.Handle, new Rectangle(80, 70, 500, 400));
            last.Tell("placed");
            return;
        }
        if (asked is [_, { } state])
        {
            last!.WindowState = Enum.Parse<FormWindowState>(state);
            last.Tell(state);
            return;
        }
        last = new Large();
        last.Show();
    }

    private void Tell(string when) => Program.Say($"large {when} {WindowState} {ClientSize.Width},{ClientSize.Height} filled {fills.Width},{fills.Height} of {Screen.PrimaryScreen!.WorkingArea.Width} at {ByHand.NormallyAt(Handle)}");
}
