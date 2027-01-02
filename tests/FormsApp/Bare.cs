using System.Runtime.InteropServices;

namespace FormsApp;

/// <summary>A window without a title bar, as programs draw their own: a bar of its own that moves it, once by the command a title bar gives and once by its message, a corner it
/// is sized by, its own or a status bar's grip, and all of the screen where it is asked to be large.</summary>
internal sealed partial class Bare : Form
{
    private const int Command = 0x112, MoveByMouse = 0xF012, TitlePressed = 0xA1, Title = 2, Asks = 0x84, Client = 1, FootRight = 17, Corner = 16;

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern nint SendMessage(nint window, int message, nint what, nint where);

    public Bare(bool isSized)
    {
        ResizeEnd += (_, _) => Program.Say("bare let go of");
        // Its text is set once it is there, as a title makes a title bar of one with a frame to size it by.
        (StartPosition, Location, ClientSize) = (FormStartPosition.Manual, new Point(120, 90), new Size(320, 200));
        (FormBorderStyle, ControlBox) = (isSized ? FormBorderStyle.Sizable : FormBorderStyle.None, false);
        if (isSized)
        {
            // Its grip lies over the corner, and is a part's that has no edges itself.
            Controls.Add(new StatusStrip { SizingGrip = true });
        }
        foreach ((string name, int message, int what, int across) in new[] { ("command", Command, MoveByMouse, 0), ("title", TitlePressed, Title, 100) })
        {
            Label bar = new() { Text = name, Location = new Point(across + 10, 10), Size = new Size(90, 40), BackColor = Color.SteelBlue };
            bar.MouseDown += (_, _) =>
            {
                Program.Say($"bar {name} pressed");
                ReleaseCapture();
                SendMessage(Handle, message, what, 0);
                Program.Say($"bar {name} taken");
            };
            bar.MouseUp += (_, _) => Program.Say($"bar {name} up");
            Controls.Add(bar);
        }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == Asks && m.Result == Client && PointToClient(new Point((short)m.LParam, (short)(m.LParam >> 16))) is var at && at.X >= ClientSize.Width - Corner && at.Y >= ClientSize.Height - Corner)
        {
            m.Result = FootRight;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Tell("there");
    }

    /// <summary>Makes it large or itself again, and says where it then is.</summary>
    public void Stand(FormWindowState state)
    {
        WindowState = state;
        Tell($"{state}");
    }

    private static string Told(Rectangle area) => $"{area.X},{area.Y},{area.Width},{area.Height}";

    private void Tell(string what) => Program.Say($"bare {what} {Told(Bounds)} client {Told(RectangleToScreen(ClientRectangle))} of {string.Join(',', Screen.FromControl(this).Bounds is var all ? new[] { all.X, all.Y, all.Width, all.Height } : [])}");
}
