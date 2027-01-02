using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>A window's own menu, as a child inside an app's window opens it: by Alt+Minus, by its icon and by its title's right button. What the child hears, where
/// the menu stands, what each key does in it, and how a window is moved and sized by the arrows after. On Windows it takes a desktop nobody else uses.</summary>
internal static unsafe partial class MdiMenus
{
    private const ushort Escape = 0x1B, Alt = 0x12, Control = 0x11, Enter = 0xD, Minus = 0xBD, Left = 0x25, Above = 0x26, Right = 0x27, Down = 0x28;
    private const int LeftDown = 0x2, LeftUp = 0x4, RightDown = 0x8, RightUp = 0x10, Settled = 6;

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] private static partial nint FindWindowW(string? type, string? title);

    private static readonly Dictionary<int, string> Names = new()
    {
        [0x112] = "SYSCOMMAND", [0x116] = "INITMENU", [0x117] = "INITMENUPOPUP", [0x11F] = "MENUSELECT", [0x120] = "MENUCHAR", [0x121] = "ENTERIDLE", [0x125] = "UNINITMENUPOPUP", [0x211] = "ENTERMENULOOP", [0x212] = "EXITMENULOOP",
        [0x231] = "ENTERSIZEMOVE", [0x232] = "EXITSIZEMOVE", [0x216] = "MOVING", [0x214] = "SIZING", [0x3] = "MOVE", [0x5] = "SIZE", [0x10] = "CLOSE", [0x313] = "POPUPSYSTEMMENU",
    };

    private const string PressedTwice = "the icon pressed twice";

    private static readonly List<string> Log = [];

    /// <summary>A child, or the window it is in, that writes down what it hears of a menu and of being moved.</summary>
    private sealed class Heard : Form
    {
        protected override void WndProc(ref Message m)
        {
            if (Names.TryGetValue(m.Msg, out string? said) && (m.Msg != 0x121 || Log.Count == 0 || !Log[^1].Contains("ENTERIDLE", StringComparison.Ordinal)))
            {
                string told = m.Msg switch
                {
                    0x112 => $"({m.WParam:X} {m.LParam:X})", 0x11F => $"({m.WParam & 0xFFFF:X},{m.WParam >> 16 & 0xFFFF:X})", 0x3 or 0x5 => $"({(short)m.LParam},{(short)(m.LParam >> 16)})", 0x211 or 0x212 => $"({m.WParam})",
                    0x216 or 0x214 => $"({m.WParam})", _ => string.Empty,
                };
                // Windows says again and again where a window goes that is moved: once is enough of each kind. Who has the mouse while a menu is up is its own affair.
                if (m.Msg is not (0x216 or 0x214) || !Log.Contains($"{Name}.{said}{told}"))
                {
                    Log.Add($"{Name}.{said}{told}");
                }
            }
            base.WndProc(ref m);
        }
    }

    private static Heard parent = new();
    private static Heard one = new(), two = new();

    private static void Open()
    {
        parent.Dispose();
        parent = new Heard { Name = "parent", Text = "Parent", IsMdiContainer = true, StartPosition = FormStartPosition.Manual, Location = new Point(60, 60), ClientSize = new Size(700, 460), TopMost = true };
        MenuStrip strip = new();
        strip.Items.Add(new ToolStripMenuItem("&File", null, new ToolStripMenuItem("Open")));
        parent.MainMenuStrip = strip;
        parent.Controls.Add(strip);
        parent.Show();
        (one, two) = (Made("one", 20, 20), Made("two", 200, 100));
        two.Activate();
        Application.DoEvents();
        SetCursorPos(parent.Left + 500, parent.Top + 420);
        Clicks.Press();
        Application.DoEvents();
    }

    private static Heard Made(string name, int x, int y)
    {
        Heard made = new() { Name = name, Text = name, MdiParent = parent, StartPosition = FormStartPosition.Manual, Location = new Point(x, y), ClientSize = new Size(260, 120) };
        made.Controls.Add(new TextBox { Bounds = new Rectangle(10, 40, 120, 23) });
        made.Show();
        return made;
    }

    /// <summary>Where the menu that is up stands from the child's corner, and how large it is; none where none is.</summary>
    private static string Up(Form child)
    {
        nint menu = FindWindowW("#32768", null);
        if (menu == 0 || IsWindowVisible(menu) == 0)
        {
            return "no menu";
        }
        RECT place;
        GetWindowRect(menu, &place);
        Point corner = child.Parent!.PointToScreen(child.Location);
        return $"a menu at {place.Left - corner.X},{place.Top - corner.Y} of {place.Right - place.Left},{place.Bottom - place.Top}";
    }

    /// <summary>Whatever is left goes, a menu that is up or the menu's keys with none up, which one Escape leaves Windows with.</summary>
    private static void Leave()
    {
        foreach (int _ in new[] { 1, 2, 3 })
        {
            Clicks.Pump(2);
            Typing.Key(Escape);
        }
    }

    /// <summary>One thing done, whether a menu is up after, and what the child stands as once all is let go of.</summary>
    private static void Each(string asked, Action does, params Action[] then)
    {
        Program.At = asked;
        // Long enough that a press is no double click's second.
        Thread.Sleep(SystemInformation.DoubleClickTime + 100);
        if (two.IsDisposed)
        {
            two = Made("two", 200, 100);
        }
        Application.DoEvents();
        Log.Clear();
        string up = string.Empty;
        Clicks.Hand(() =>
        {
            does();
            Clicks.Pump(Settled);
            up = Up(two);
            foreach (Action next in then)
            {
                next();
                Clicks.Pump(2);
            }
            Leave();
        }, Application.DoEvents);
        Application.DoEvents();
        // Whether it had a moment of rest between two quick presses is chance.
        Program.Tell($"{asked}, told", string.Join(' ', Log.Where(each => asked != PressedTwice || !each.EndsWith("ENTERIDLE", StringComparison.Ordinal))));
        Program.Tell(asked, $"{up}; two {(two.IsDisposed ? "closed" : $"{two.WindowState} {two.Bounds}")}; active {parent.ActiveMdiChild?.Name ?? "none"}");
    }

    private static Action Keys(params ushort[] keys) => () =>
    {
        foreach (ushort key in keys)
        {
            Typing.Key(key);
            Clicks.Pump(1);
        }
    };

    private static void At(Form child, int x, int y)
    {
        Point corner = child.Parent!.PointToScreen(child.Location);
        SetCursorPos(corner.X + x, corner.Y + y);
        Clicks.Pump(1);
    }

    public static void Ask()
    {
        void Opens() => Typing.Key(Minus, Alt);
        Open();
        Each("Alt+Minus, then Escape", Opens, Keys(Escape));
        Each("Alt+Minus, down and up", Opens, Keys(Down, Down, Above, Escape));
        Each("Alt+Minus, up from the first", Opens, Keys(Above, Above, Escape));
        Each("Alt+Minus, Alt again", Opens, () => Typing.Key(Alt));
        Each("moved by the arrows, then Enter", Opens, Keys('M', Right, Right, Down, Enter));
        Each("moved by the arrows, then Escape", Opens, Keys('M', Right, Down, Escape));
        Each("moved by the arrows with Control", Opens, Keys('M'), () => { Typing.Key(Right, Control); Clicks.Pump(1); Typing.Key(Down, Control); }, Keys(Enter));
        Each("sized by the arrows at the right and the foot", Opens, Keys('S', Right, Right, Down, Down, Enter));
        Each("sized by the arrows at the left", Opens, Keys('S', Left, Left, Enter));
        Each("sized by the arrows, then Escape", Opens, Keys('S', Right, Right, Escape));
        Each("large by its letter", Opens, Keys('X'));
        Each("itself again by its letter", Opens, Keys('R'));
        Each("small by its letter", Opens, Keys('N'));
        two.WindowState = FormWindowState.Normal;
        two.Activate();
        Each("on to the next by its letter", Opens, Keys('T'));
        two.Activate();
        Each("a letter of none", Opens, Keys('Z'));
        Each("an item by the mouse", Opens, () => { nint menu = FindWindowW("#32768", null); RECT place; GetWindowRect(menu, &place); SetCursorPos(place.Left + 60, place.Top + 14); Clicks.Pump(1); Clicks.Press(); }, Keys(Escape));
        Each("a press beside it", Opens, () => { At(two, 240, 100); Clicks.Press(); });
        Each("a press on the icon", () => { At(two, 16, 14); Clicks.Press(); }, Keys(Escape));
        Each("a press on the icon while its menu is up", () => { At(two, 16, 14); Clicks.Press(); }, () => { Clicks.Pump(60); Clicks.Press(); });
        Each(PressedTwice, () => { At(two, 16, 14); Clicks.Press(); Clicks.Press(); });
        two.Activate();
        Each("the right button on the title", () => { At(two, 130, 14); Clicks.Mouse(RightDown); Clicks.Mouse(RightUp); }, Keys(Escape));
        Each("the right button on the title of one behind", () => { At(one, 60, 14); Clicks.Mouse(RightDown); Clicks.Mouse(RightUp); }, Keys(Escape));
        two.Activate();
        Each("the mouse over an item, then the arrows", Opens, () => { At(two, 40, 90); }, Keys(Down, Escape));
        Each("the second item held to", () => { At(two, 16, 14); Clicks.Mouse(LeftDown); Clicks.Pump(40); At(two, 40, 60); Clicks.Pump(10); At(two, 42, 62); Clicks.Pump(10); Clicks.Mouse(LeftUp); }, Keys(Escape));
        two.WindowState = FormWindowState.Maximized;
        Each("Alt+Minus of a large one, then Escape", Opens, Keys(Escape));
        two.WindowState = FormWindowState.Normal;
        Each("closed by its letter", Opens, Keys('C'));
        parent.Dispose();
    }

    /// <summary>The menu as it opens, with a row chosen, and what it leaves of a large one.</summary>
    public static void Pictures(string into, bool dark)
    {
        Open();
        foreach ((string name, bool isLarge, ushort[] keys) in new (string, bool, ushort[])[] { ("mdi-menu", false, []), ("mdi-menu-chosen", false, [Down, Down]) })
        {
            two.WindowState = isLarge ? FormWindowState.Maximized : FormWindowState.Normal;
            Application.DoEvents();
            Clicks.Hand(() =>
            {
                Typing.Key(Minus, Alt);
                Clicks.Pump(Settled);
                Keys(keys)();
                Clicks.Pump(Settled);
                nint menu = FindWindowW("#32768", null);
                RECT place;
                GetWindowRect(menu, &place);
                using Bitmap picture = new(Math.Max(1, place.Right - place.Left), Math.Max(1, place.Bottom - place.Top));
                using (Graphics g = Graphics.FromImage(picture))
                {
                    nint device = g.GetHdc();
                    PrintWindow(menu, device, 2);
                    g.ReleaseHdc(device);
                }
                picture.Save(Path.Combine(into, $"{(dark ? "dark-" : "")}{name}.png"));
                Leave();
            }, Application.DoEvents);
        }
        parent.Dispose();
    }
}
