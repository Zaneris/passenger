using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The window under a box that a list or a calendar of its comes up in, held by the box while it is open: over every other window, never in front as
/// they are. A press beside it closes it and does nothing else. It stands under the box, or over it where there is no room.
/// GNOME tells no program of a press on its empty desktop, and leaves the keys where they are: there it stays open, where Windows closes it.</summary>
internal sealed class DropWindow : SystemControl
{
    public const string ClassName = "DropDown";

    /// <summary>The class of one that a menu is in, by which programs find it.</summary>
    public const string OfMenu = "#32768";

    /// <summary>What a thread's box has open.</summary>
    private static DropWindow? Open => Desk.Mine.Input.Dropped;

    private Action? closed;

    public DropWindow(Window window) : base(window)
    {
    }

    /// <summary>The window in it that has the keys while it is open; none where the box keeps them.</summary>
    public Window? KeysTo { get; private set; }

    /// <summary>What is told in it goes to the box, as if it stood in that (WM_NOTIFY, WM_COMMAND), and so does what a list asks of its holder.</summary>
    public Func<uint, nint, nint, nint>? Told { get; set; }

    /// <summary>Whether its box shows it again and again, as a combo box does its list, which is there while nobody sees it; else it goes as it closes.</summary>
    public bool IsKept { get; set; }

    /// <summary>Its ground and the line round it, where they aren't a list's.</summary>
    public (uint Ground, uint Line)? Look { get; set; }

    protected override bool TakesKeys => false;

    /// <summary>Makes one for a box, not shown yet: what comes up in it is made in it first.</summary>
    public static unsafe DropWindow? Of(Window box, string className = ClassName)
    {
        fixed (char* name = className)
        {
            return Builtin.Of<DropWindow>(WindowKeeper.Create(Builtin.Classes[className], string.Empty, new Creating
            {
                Class = name, Style = Style.Popup, ExtendedStyle = ExtendedStyle.ToolWindow | ExtendedStyle.Topmost | ExtendedStyle.NoActivate, Parent = box.Top.Handle,
            }));
        }
    }

    /// <summary>Stands under a box, or over it, with room for so much in it and <paramref name="around"/> of its own on each side, its line in that.</summary>
    public void Fit(Window box, int width, int height, int around)
    {
        Point corner = box.ClientCorner;
        FitAt(corner with { Y = corner.Y + box.Client.Height }, corner.Y, width, height, around);
    }

    /// <summary>Stands at a point, or with its foot at <paramref name="over"/> where there is no room below.</summary>
    public void FitAt(Point corner, int over, int width, int height, int around)
    {
        ShownScreen screen = Screen.All[Screen.IndexOf(new Rect(corner.X, corner.Y, corner.X + 1, corner.Y + 1))];
        (int wide, int high) = (width + (2 * around), height + (2 * around));
        int top = corner.Y + high <= screen.Work.Bottom || over - high < screen.Work.Top ? corner.Y : over - high;
        int left = Math.Max(screen.Work.Left, Math.Min(corner.X, screen.Work.Right - wide));
        WindowKeeper.Put(Window, 0, new Rect(left, top, left + wide, top + high), Place.NoZOrder | Place.NoActivate);
    }

    public void Show(Window? keysTo, Action whenClosed)
    {
        Open?.Close();
        (KeysTo, closed, Desk.Mine.Input.Dropped) = (keysTo, whenClosed, this);
        WindowKeeper.Show(Window, true, quietly: true);
    }

    public void Close()
    {
        if (Open != this)
        {
            return;
        }
        Desk.Mine.Input.Dropped = null;
        WindowKeeper.Show(Window, false);
        if (!IsKept)
        {
            WindowKeeper.Destroy(Window);
        }
        closed?.Invoke();
    }

    protected override nint? Answer(uint message, nint w, nint l)
    {
        const int WithoutFront = 3;
        if (message == Wm.Destroy && Open == this)
        {
            // Its box is gone, and it with it: there is nothing to press beside.
            Desk.Mine.Input.Dropped = null;
        }
        return message switch { Wm.Notify or Wm.Command or Wm.DrawItem or Wm.MeasureItem or Wm.ColorListBox => Told?.Invoke(message, w, l) ?? 0, Wm.MouseActivate => WithoutFront, _ => null };
    }

    protected override void Draw(DeviceContext context)
    {
        const uint Line = 0xFF979797;
        context.Fill(Client, Look is { } look ? new SKColor(look.Ground) : SystemColors.Of(SystemColor.Window));
        context.Draw(canvas => Shapes.Box(canvas, Client, 0, Look?.Line ?? Line));
    }
}
