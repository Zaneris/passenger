namespace Passenger.Win32;

/// <summary>What a press on the frame of a window within another does until the button goes up: a button of its title is held, its title moves
/// it, an edge sizes it; and the same moving and sizing begun by the window's own commands.</summary>
internal static unsafe class ChildPress
{
    /// <summary>How far an arrow moves a window or an edge of it; one pixel with Control.</summary>
    private const int Step = 11;

    /// <summary>Whether a part of a frame is one of these, not a scroll bar or a plain edge. An edge is only one's that can be sized: a status bar's grip
    /// means the main window's.</summary>
    public static bool Takes(Window window, int part) =>
        window.Parent is not null && (part is Hit.Title or Hit.OwnMenu or Hit.Smallest or Hit.Largest or Hit.Close || (part is >= Hit.Left and <= Hit.FootRight && window.Has(Style.SizeFrame)));

    public static void Press(Window window, int part, Point at, bool twice)
    {
        WindowKeeper.Put(window, Place.Top, default, Place.NoMove | Place.NoSize | (MdiClient.Of(window) is null ? Place.NoZOrder | Place.NoActivate : 0));
        nint where = WindowKeeper.Pair(at.X, at.Y);
        switch (part)
        {
            case Hit.OwnMenu:
                Desk.Send(window, Wm.SystemCommand, SystemCommand.MouseMenu + Hit.OwnMenu, where);
                break;
            case Hit.Title when twice:
                bool back = window.Has(Style.Minimize) || window.Has(Style.Maximize);
                if (back || window.Has(Style.MaximizeBox))
                {
                    Desk.Send(window, Wm.SystemCommand, back ? SystemCommand.Restore : SystemCommand.Maximize, where);
                }
                break;
            case Hit.Title:
                Desk.Send(window, Wm.SystemCommand, SystemCommand.Move + Hit.Title, where);
                break;
            case Hit.Smallest or Hit.Largest or Hit.Close when ChildFrame.IsOn(window, part) && IsHeld(window, part, ChildFrame.PartAt):
                uint stands = part == Hit.Largest ? Style.Maximize : Style.Minimize;
                Desk.Send(window, Wm.SystemCommand, part == Hit.Close ? SystemCommand.Close : window.Has(stands) ? SystemCommand.Restore : part == Hit.Largest ? SystemCommand.Maximize : SystemCommand.Minimize, where);
                break;
            case >= Hit.Left and <= Hit.FootRight:
                Desk.Send(window, Wm.SystemCommand, SystemCommand.Size + part - Hit.Left + 1, where);
                break;
        }
    }

    /// <summary>Keeps the mouse for a window and gives each message of it and of the keys to a call, until that says it is done or the mouse is taken
    /// away; any other message goes its way.</summary>
    private static void Hold(Window window, Func<Message, bool> isDone)
    {
        Desk.CaptureBy(window.Handle);
        while (Desk.Capture == window.Handle && !window.Destroyed)
        {
            Message message;
            if (MessageCalls.GetMessageW(&message, 0, 0, 0) == 0)
            {
                Desk.Mine.Quit((int)message.W);
                break;
            }
            if (message.Number is (>= Wm.MouseMove and <= Wm.LastOfMouse) or (>= Wm.NcMouseMove and <= Wm.NcLastOfMouse) or (>= Wm.KeyDown and <= Wm.LastKey))
            {
                if (isDone(message))
                {
                    break;
                }
                continue;
            }
            MessageCalls.TranslateMessage(&message);
            MessageCalls.DispatchMessageW(&message);
        }
        if (Desk.Capture == window.Handle)
        {
            Desk.CaptureBy(0);
        }
    }

    /// <summary>Holds a button of a title, or of the bar under it, which shows so while the mouse is on it; whether it was let go of there.</summary>
    public static bool IsHeld(Window window, int part, Func<Window, Point, int?> partAt)
    {
        Show(part);
        Hold(window, message =>
        {
            Show(partAt(window, new Point(message.At.X - window.Corner.X, message.At.Y - window.Corner.Y)) == part ? part : null);
            return message.Number == Wm.LeftButtonUp;
        });
        bool isOn = window.PressedPart == part;
        Show(null);
        return isOn && !window.Destroyed;

        void Show(int? pressed)
        {
            window.FrameWaits |= window.PressedPart != pressed && window.IsShown;
            window.PressedPart = pressed;
        }
    }

    /// <summary>Moves a window with the mouse, or sizes it by an edge (SC_MOVE, SC_SIZE), told of each step first (WM_MOVING, WM_SIZING); Escape
    /// puts it back. Begun from its menu it goes by the arrows too, the first of them the edge that is sized, until Enter or a press.</summary>
    public static void Drag(Window window, int command)
    {
        const int Kind = 0xF, Whole = 9;
        int edge = command & Kind;
        bool moves = (command & SystemCommand.Mask) == SystemCommand.Move, byKeys = edge == 0;
        if (window.Parent is not { } holder || window.Has(Style.Maximize))
        {
            return;
        }
        Rect start = window.Bounds, within = new Rect(0, 0, holder.Client.Width, holder.Client.Height).Offset(holder.ClientCorner.X, holder.ClientCorner.Y);
        Point from = Desk.Mine.Input.At, gone = default, stepped = default;
        SizeLimits limits = moves ? default : WindowKeeper.LimitsOf(window);
        Desk.Send(window, Wm.EnterSizeMove);
        Hold(window, message =>
        {
            if (message.Number == Wm.KeyDown && (int)message.W == VirtualKey.Escape)
            {
                Put(start);
                return true;
            }
            if (byKeys && message.Number is Wm.KeyDown or Wm.SystemKeyDown)
            {
                (int across, int down) = (int)message.W switch { VirtualKey.Left => (-1, 0), VirtualKey.Right => (1, 0), VirtualKey.Up => (0, -1), VirtualKey.Down => (0, 1), _ => (0, 0) };
                int before = edge, step = InputCalls.GetKeyState(VirtualKey.Control) < 0 ? 1 : Step;
                edge = moves ? edge : EdgeFor(edge, across, down);
                if ((across, down) != (0, 0))
                {
                    stepped = edge != before ? stepped : new Point(stepped.X + (across * step), stepped.Y + (down * step));
                    GoOn();
                }
                return (int)message.W == VirtualKey.Enter;
            }
            if (message.Number is Wm.MouseMove or Wm.LeftButtonUp)
            {
                Point at = new(Math.Clamp(message.At.X, within.Left, Math.Max(within.Left, within.Right - 1)), Math.Clamp(message.At.Y, within.Top, Math.Max(within.Top, within.Bottom - 1)));
                if (byKeys && !moves && edge == 0)
                {
                    // The mouse takes the edge it leaves the window by.
                    Rect shown = start.Offset(holder.ClientCorner.X, holder.ClientCorner.Y);
                    edge = EdgeFor(edge, at.X < shown.Left ? -1 : at.X >= shown.Right ? 1 : 0, at.Y < shown.Top ? -1 : at.Y >= shown.Bottom ? 1 : 0);
                    from = at;
                }
                gone = new Point(at.X - from.X, at.Y - from.Y);
                GoOn();
            }
            return message.Number == Wm.LeftButtonUp;
        });
        Desk.Send(window, Wm.ExitSizeMove);

        void GoOn()
        {
            if (!moves && edge == 0)
            {
                return;
            }
            (int across, int down) = (gone.X + stepped.X, gone.Y + stepped.Y);
            Go(moves ? start.Offset(across, down) : Sized(start, edge, across, down, limits));
        }

        void Go(Rect place)
        {
            (int x, int y) = (holder.ClientCorner.X, holder.ClientCorner.Y);
            Rect asked = place.Offset(x, y);
            Desk.Send(window, moves ? Wm.Moving : Wm.Sizing, moves ? Whole : edge, (nint)(&asked));
            Put(asked.Offset(-x, -y));
        }

        void Put(Rect place)
        {
            if (((place.Left, place.Top), (place.Right, place.Bottom)) != ((window.Bounds.Left, window.Bounds.Top), (window.Bounds.Right, window.Bounds.Bottom)))
            {
                WindowKeeper.Put(window, 0, place, Place.NoZOrder | Place.NoActivate);
            }
        }
    }

    /// <summary>The edge an arrow asks for, or the corner it makes of one along the other way.</summary>
    private static int EdgeFor(int edge, int across, int down)
    {
        const int Left = 1, Right = 2, Top = 3, Foot = 6;
        int side = edge % Top, end = edge - side;
        return (side == 0 && across != 0 ? across < 0 ? Left : Right : side) + (end == 0 && down != 0 ? down < 0 ? Top : Foot : end);
    }

    /// <summary>A place with an edge or a corner of it moved on (WMSZ_), the other side staying where it is, no smaller or larger than the window lets itself be.</summary>
    private static Rect Sized(Rect start, int edge, int across, int down, SizeLimits limits)
    {
        const int Left = 1, Right = 2, Top = 3, TopLeft = 4, TopRight = 5, Foot = 6, FootLeft = 7, FootRight = 8;
        int width = Math.Clamp(start.Width + (edge is Left or TopLeft or FootLeft ? -across : edge is Right or TopRight or FootRight ? across : 0), limits.Least.X, Math.Max(limits.Least.X, limits.Most.X));
        int height = Math.Clamp(start.Height + (edge is Top or TopLeft or TopRight ? -down : edge is Foot or FootLeft or FootRight ? down : 0), limits.Least.Y, Math.Max(limits.Least.Y, limits.Most.Y));
        int left = edge is Left or TopLeft or FootLeft ? start.Right - width : start.Left, top = edge is Top or TopLeft or TopRight ? start.Bottom - height : start.Top;
        return new Rect(left, top, left + width, top + height);
    }
}
