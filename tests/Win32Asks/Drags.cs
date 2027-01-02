namespace Win32Asks;

/// <summary>What Windows Forms' controls hear as a person drags something from one to another, by the system's own mouse and keys (SendInput): the one it
/// comes from, the ones it is taken over and the one it is dropped on, each kept in its order, and what the dragging came to. What is told again and
/// again while the mouse rests is told once.</summary>
internal static class Drags
{
    private const ushort Escape = 0x1B, Control = 0x11, Shift = 0x10, Alt = 0x12;
    private const uint LeftDown = 0x2, LeftUp = 0x4, RightDown = 0x8, RightUp = 0x10;

    private static readonly List<string> Log = [];

    private static readonly Label From = new() { Name = "from", Bounds = new Rectangle(10, 10, 100, 60), BackColor = Color.LightBlue };
    private static readonly Panel To = new() { Name = "to", Bounds = new Rectangle(140, 10, 120, 120), BackColor = Color.LightGreen, AllowDrop = true };
    private static readonly Label Within = new() { Name = "within", Bounds = new Rectangle(60, 60, 50, 50), BackColor = Color.White };
    private static readonly Panel Other = new() { Name = "other", Bounds = new Rectangle(140, 150, 120, 60), BackColor = Color.Orange, AllowDrop = true };
    private static readonly Panel Closed = new() { Name = "closed", Bounds = new Rectangle(10, 150, 100, 60), BackColor = Color.Gray };

    private static object given = "some text";
    private static DragDropEffects allowed = DragDropEffects.Copy | DragDropEffects.Move;
    private static Func<DragEventArgs, DragDropEffects> takes = _ => DragDropEffects.Copy;
    private static Func<QueryContinueDragEventArgs, DragAction?> goesOn = _ => null;

    public static void Ask()
    {
        using Form form = new() { Text = "Drags", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(280, 230), TopMost = true };
        To.Controls.Add(Within);
        form.Controls.AddRange([From, To, Other, Closed]);
        From.MouseDown += (_, e) => Say($"down {e.Button}");
        From.MouseUp += (_, e) => Say($"up {e.Button}");
        From.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.None)
            {
                Say($"moves {e.Button}");
                Say($"came to {From.DoDragDrop(given, allowed)}, buttons {System.Windows.Forms.Control.MouseButtons}, holds the mouse {From.Capture}");
            }
        };
        From.QueryContinueDrag += (_, e) =>
        {
            e.Action = goesOn(e) ?? e.Action;
            Say($"goes on? {e.Action} keys {e.KeyState}{(e.EscapePressed ? " escape" : "")}");
        };
        From.GiveFeedback += (_, e) => Say($"looks {e.Effect}{(e.UseDefaultCursors ? "" : " its own")}");
        foreach (Panel panel in new[] { To, Other })
        {
            panel.DragEnter += (_, e) => { e.Effect = takes(e); Say($"{panel.Name} entered {Told(panel, e)}"); };
            panel.DragOver += (_, e) => { string before = Told(panel, e); e.Effect = takes(e); Say($"{panel.Name} over {before} takes {e.Effect}"); };
            panel.DragLeave += (_, _) => Say($"{panel.Name} left");
            panel.DragDrop += (_, e) => Say($"{panel.Name} given {Told(panel, e)}: {e.Data?.GetData(DataFormats.UnicodeText) ?? e.Data?.GetData(DataFormats.FileDrop) switch { string[] files => string.Join(' ', files), _ => "nothing" }}");
        }
        form.Show();
        form.Activate();
        for (int i = 0; i < 40; i++) { Application.DoEvents(); Thread.Sleep(15); }
        Taken();
        Refused();
        Kept();
    }

    private static string Told(Panel panel, DragEventArgs e)
    {
        Point at = panel.PointToClient(new Point(e.X, e.Y));
        return $"at {at.X},{at.Y} keys {e.KeyState} may {e.AllowedEffect} {e.Effect}";
    }

    private static void Say(string what)
    {
        if (Log.Count == 0 || Log[^1] != what)
        {
            Log.Add(what);
        }
    }

    private static void Step(string asked, Action does)
    {
        Typing.MoveOver(From.Handle, 50, 30);
        Log.Clear();
        Clicks.Hand(does);
        Once();
        Program.Tell(asked, string.Join(" | ", Log));
        (given, allowed, takes, goesOn) = ("some text", DragDropEffects.Copy | DragDropEffects.Move, _ => DragDropEffects.Copy, _ => null);
    }

    /// <summary>What comes several times in a row, one line of it or up to three, counts once: how often is a matter of time.</summary>
    private static void Once()
    {
        const int Longest = 3;
        for (int many = 1; many <= Longest; many++)
        {
            for (int at = 0; at + (2 * many) <= Log.Count;)
            {
                if (Log[at..(at + many)].SequenceEqual(Log[(at + many)..(at + (2 * many))]))
                {
                    Log.RemoveRange(at + many, many);
                }
                else
                {
                    at++;
                }
            }
        }
    }

    /// <summary>The mouse goes there and rests, as each place it goes over is to be told of: the hand's thread waits without looking at messages.</summary>
    private static void Go(Control over, int x, int y)
    {
        Typing.MoveOver(Handles[over], x, y);
        Thread.Sleep(Rest);
    }

    private const int Rest = 200;

    /// <summary>The controls' windows, as only their own thread may ask for them.</summary>
    private static readonly Dictionary<Control, nint> Handles = [];

    private static void Begin(uint button = LeftDown)
    {
        Typing.Button(button);
        Thread.Sleep(Rest);
        Go(From, 60, 30);
    }

    private static void Drop(uint button = LeftUp)
    {
        Typing.Button(button);
        Thread.Sleep(Rest);
    }

    private static void Keep(ushort key, bool up)
    {
        Typing.Send(key, up);
        Thread.Sleep(Rest);
    }

    private static void Taken()
    {
        foreach (Control each in new Control[] { From, To, Within, Other, Closed })
        {
            Handles[each] = each.Handle;
        }
        Step("dropped on a panel", () => { Begin(); Go(To, 10, 20); Go(To, 30, 20); Drop(); });
        Step("over what is in the panel", () => { Begin(); Go(To, 10, 20); Go(Within, 10, 10); Drop(); });
        Step("over one panel to the other", () => { Begin(); Go(To, 10, 20); Go(Other, 10, 20); Drop(); });
        Step("out of the panel again", () => { Begin(); Go(To, 10, 20); Go(Closed, 10, 20); Go(To, 12, 20); Drop(); });
        Step("with Control pressed over it", () =>
        {
            takes = e => (e.KeyState & 8) != 0 ? DragDropEffects.Copy : DragDropEffects.Move;
            Begin();
            Go(To, 10, 20);
            Keep(Control, up: false);
            Keep(Control, up: true);
            Drop();
        });
        Step("with Shift and Alt", () => { Begin(); Go(To, 10, 20); Keep(Shift, up: false); Keep(Shift, up: true); Keep(Alt, up: false); Keep(Alt, up: true); Drop(); });
        Step("with the right button", () => { Begin(RightDown); Go(To, 10, 20); Drop(RightUp); });
        Step("the other button pressed too", () => { Begin(); Go(To, 10, 20); Drop(RightDown); Drop(RightUp); Drop(); });
        Step("files", () => { given = new DataObject(DataFormats.FileDrop, new[] { @"C:\Windows\win.ini", @"C:\Windows" }); Begin(); Go(To, 10, 20); Drop(); });
        Step("dropped where it began", () => { Begin(); Drop(); });
    }

    private static void Refused()
    {
        Step("taken back by Escape", () => { Begin(); Go(To, 10, 20); Keep(Escape, up: false); Keep(Escape, up: true); Drop(); });
        Step("dropped on what takes nothing", () => { Begin(); Go(Closed, 10, 20); Drop(); });
        Step("dropped on a panel that wants none of it", () => { takes = _ => DragDropEffects.None; Begin(); Go(To, 10, 20); Drop(); });
        Step("dropped where only what isn't allowed is taken", () => { takes = _ => DragDropEffects.Link; Begin(); Go(To, 10, 20); Drop(); });
        Step("only moving is allowed", () => { allowed = DragDropEffects.Move; takes = e => e.AllowedEffect; Begin(); Go(To, 10, 20); Drop(); });
    }

    private static void Kept()
    {
        Step("ended by the one it comes from", () => { goesOn = e => e.KeyState == 1 && To.RectangleToScreen(To.ClientRectangle).Contains(Cursor.Position) ? DragAction.Cancel : null; Begin(); Go(To, 10, 20); Go(To, 20, 20); Drop(); });
        Step("dropped by the one it comes from", () => { goesOn = e => To.RectangleToScreen(To.ClientRectangle).Contains(Cursor.Position) ? DragAction.Drop : null; Begin(); Go(To, 10, 20); Go(To, 20, 20); Drop(); });
        Step("a press and nothing dragged", () => { Typing.Button(LeftDown); Drop(); });
        Step("and once more after all that", () => { Begin(); Go(To, 10, 20); Drop(); });
    }
}
