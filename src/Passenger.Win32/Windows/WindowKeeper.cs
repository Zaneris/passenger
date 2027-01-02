namespace Passenger.Win32;

/// <summary>What becomes of a window: made, shown, placed, enabled, given to another, destroyed, each change said to its procedure in
/// the order Windows says it.</summary>
internal static unsafe class WindowKeeper
{
    /// <summary>CW_USEDEFAULT: a place or a size left to the system.</summary>
    public const int Default = int.MinValue;

    /// <summary>The least a window with a title bar is sized to.</summary>
    public const int LeastWidth = 136, LeastHeight = 39;

    public static nint Pair(int low, int high) => (nint)(uint)((low & 0xFFFF) | (high << 16));

    /// <summary>Makes a window of a class and asks its procedure for it; null where the procedure refuses.</summary>
    public static Window? Create(WindowClass made, string text, Creating asked)
    {
        Window? holder = Desk.Of(asked.Parent);
        bool child = (asked.Style & Style.Child) != 0;
        MdiClient? among = (asked.ExtendedStyle & ExtendedStyle.OfMdi) != 0 ? Builtin.Of<MdiClient>(holder) : null;
        among?.Ready(ref asked);
        child |= among is not null;
        Point left = asked.X == Default && !child ? Screen.Next() : default;
        (asked.X, asked.Y) = asked.X == Default ? (left.X, left.Y) : (asked.X, asked.Y == Default ? 0 : asked.Y);
        asked.Width = asked.Width == Default ? Screen.Width * 3 / 4 : Move.HeldLong(asked.Width);
        asked.Height = asked.Height == Default ? Screen.Height * 3 / 4 : Move.HeldLong(asked.Height);
        // As it is made, Windows holds its place on the screen, and not that in the window it stands in.
        Point corner = child && holder is not null ? holder.ClientCorner : default;
        (asked.X, asked.Y) = (Move.Held(asked.X + corner.X) - corner.X, Move.Held(asked.Y + corner.Y) - corner.Y);
        uint stands = among is null ? 0 : asked.Style & (Style.Maximize | Style.Minimize);
        uint style = child ? asked.Style & ~stands : asked.Style | Style.ClipSiblings | ((asked.Style & Style.Popup) == 0 ? Style.Caption : 0);
        Window window = new()
        {
            Class = made, Procedure = made.Procedure, Style = style & ~Style.Visible, ExtendedStyle = Edged(style, asked.ExtendedStyle), Id = asked.Menu, Instance = asked.Instance, Thread = Desk.Mine.Thread,
            Parent = child ? holder : null, Owner = child ? 0 : holder?.Top.Handle ?? 0, Bounds = new Rect(asked.X, asked.Y, asked.X + asked.Width, asked.Y + asked.Height), Text = text,
            Unmarked = child ? holder?.Unmarked ?? 0 : 0,
            Awareness = child && holder is { IsMixed: false } ? holder.Awareness : Desk.Mine.Awareness, IsMixed = Desk.Mine.IsMixed,
        };
        Interlocked.Increment(ref made.Windows);
        Desk.Mine.HasMade = true;
        TellMirrored(asked.ExtendedStyle);
        window.Client = Frames.Inner(new Rect(0, 0, window.Bounds.Width, window.Bounds.Height), window.Style, window.ExtendedStyle);
        window.Handle = Handles.Add(window);
        Desk.Stand(window, child ? Place.Bottom : Place.Top);
        if (IsHeldToLimits(window))
        {
            Limit(window, ref asked.Width, ref asked.Height);
            window.Bounds = new Rect(asked.X, asked.Y, asked.X + asked.Width, asked.Y + asked.Height);
        }
        if (!HookCalls.MayMake(window, &asked) || Desk.Send(window, Wm.NcCreate, 0, (nint)(&asked)) == 0)
        {
            Destroy(window);
            return null;
        }
        Measure(window);
        if (Desk.Send(window, Wm.Create, 0, (nint)(&asked)) == -1)
        {
            Destroy(window);
            return null;
        }
        window.IsPlaced = (window.Style & (Style.Child | Style.Popup)) != 0;
        if (window.IsPlaced)
        {
            TellPlace(window);
        }
        if (stands != 0)
        {
            ChildStand.Begin(window, (stands & Style.Maximize) != 0 ? ShownState.Maximized : ShownState.Minimized);
        }
        if (child)
        {
            TellParent(window, Wm.Create);
        }
        else if (window.Has(Style.Maximize) && WindowSystem.It is not null)
        {
            // Before it is shown: a form lays itself out as it loads.
            Stand(window, ShownState.Maximized);
        }
        if ((asked.Style & Style.Visible) != 0)
        {
            Show(window, true);
        }
        among?.Came(window);
        return window;
    }

    /// <summary>The edge a window's style gives it whatever it asks: a title bar's, or a dialog's.</summary>
    private static uint Edged(uint style, uint extended)
    {
        const uint WindowEdge = 0x100;
        bool raised = (style & (Style.DialogFrame | Style.SizeFrame)) != 0 && (extended & ExtendedStyle.StaticEdge) == 0;
        return raised ? extended | WindowEdge : extended & ~WindowEdge;
    }

    /// <summary>WM_PARENTNOTIFY: a child made or destroyed, said to each window it stands in.</summary>
    private static void TellParent(Window window, uint what)
    {
        if (!window.HasExtended(ExtendedStyle.NoParentNotify))
        {
            for (Window? holder = window.Parent; holder is not null; holder = holder.State is MdiClient ? null : holder.Parent)
            {
                Desk.Send(holder, Wm.ParentNotify, Pair((int)what, (int)window.Id), window.Handle);
            }
        }
    }

    /// <summary>Asks a new window's procedure for its client area (WM_NCCALCSIZE), its whole given as the screen has it.</summary>
    private static void Measure(Window window)
    {
        Rect inner = new Rect(0, 0, window.Bounds.Width, window.Bounds.Height).Offset(window.Corner.X, window.Corner.Y);
        Desk.Send(window, Wm.NcCalcSize, 0, (nint)(&inner));
        window.Client = inner.Offset(-window.Corner.X, -window.Corner.Y);
    }

    /// <summary>Ends a window: those it owns first, then it and all in it told, parents first, and let go of, children first.</summary>
    public static void Destroy(Window window)
    {
        if (window.IsEnding)
        {
            return;
        }
        window.IsEnding = true;
        if (window.IsChild)
        {
            TellParent(window, Wm.Destroy);
        }
        if (window.IsShown)
        {
            if (window.IsChild)
            {
                Desk.Send(window, Wm.ShowWindow);
            }
            new Move(window, 0, default, Hiding).Make();
            if (window.Parent is { } holder && Desk.Of(Desk.Focus)?.IsUnder(window) == true)
            {
                Desk.FocusOn(holder.Handle);
            }
            Desk.PassOn(window);
        }
        foreach (Window owned in Desk.Tops.Where(top => top.Owner == window.Handle))
        {
            Destroy(owned);
        }
        Tell(window);
        LetGo(window);

        static void Tell(Window window)
        {
            Desk.Send(window, Wm.Destroy);
            foreach (Window child in window.Children.ToArray())
            {
                Tell(child);
            }
        }

        static void LetGo(Window window)
        {
            foreach (Window child in window.Children.ToArray())
            {
                LetGo(child);
            }
            Desk.Send(window, Wm.NcDestroy);
            window.Destroyed = true;
            Desk.Forget(window);
        }
    }

    private const uint Hiding = Place.NoSize | Place.NoMove | Place.NoZOrder | Place.NoActivate | Place.HideWindow;

    /// <summary>Shows a window or hides it: one in a window not shown itself changes its style alone.</summary>
    public static void Show(Window window, bool shown, bool quietly = false)
    {
        if (window.IsVisible == shown)
        {
            return;
        }
        window.IsQuiet = shown && quietly;
        Desk.Send(window, Wm.ShowWindow, shown ? 1 : 0);
        if (window.Parent is { IsShown: false })
        {
            window.Style ^= Style.Visible;
            return;
        }
        new Move(window, Place.Top, default, shown ? Place.NoSize | Place.NoMove | Place.NoActivate | Place.ShowWindow | (window.IsChild ? Place.NoZOrder : 0) : Hiding).Make();
        if (shown && !window.IsPlaced)
        {
            window.IsPlaced = true;
            TellPlace(window);
        }
        if (!shown)
        {
            Desk.PassOn(window);
        }
    }

    /// <summary>A top window made small, large or itself again: it stands on its screen's free part while large, and goes back to where
    /// it stood before.</summary>
    public static void Stand(Window window, ShownState state)
    {
        uint style = state switch { ShownState.Minimized => Style.Minimize, ShownState.Maximized => Style.Maximize, _ => 0 };
        uint before = window.Style & (Style.Minimize | Style.Maximize);
        // One made large from the start (WS_MAXIMIZE) stands nowhere yet as such.
        if (before == style && (state != ShownState.Maximized || window.Normal is not null))
        {
            return;
        }
        Rect stood = window.Bounds;
        window.Normal = before == 0 || window.Normal is null ? stood : window.Normal;
        window.Style = (window.Style & ~(Style.Minimize | Style.Maximize)) | style;
        Rect place = state switch
        {
            ShownState.Maximized => Around(window, Screen.All[Screen.IndexOf(stood)]), ShownState.Normal => window.Normal ?? stood, _ => stood,
        };
        bool sized = (place.Width, place.Height) != (stood.Width, stood.Height);
        Put(window, 0, place, Place.NoZOrder | Place.NoActivate | Place.FrameChanged);
        if (!sized)
        {
            (int width, int height) = state == ShownState.Minimized ? (0, 0) : (window.Client.Width, window.Client.Height);
            Desk.Send(window, Wm.Size, DefaultProcedure.SizedAs(window), Pair(width, height));
        }
        if (state == ShownState.Minimized)
        {
            Desk.PassOn(window);
        }
    }

    /// <summary>Where a large window stands on its screen's free part: its frame's sides and foot past the edges. One without a title bar has all of the screen, its frame
    /// past every edge.</summary>
    private static Rect Around(Window window, ShownScreen screen)
    {
        Rect work = screen.Work;
        Rect frame = Frames.Around(window.Style, window.ExtendedStyle);
        return window.Has(Style.Caption) ? new Rect(work.Left - frame.Left, work.Top, work.Right + frame.Right, work.Bottom + frame.Bottom) : window.Has(Style.SizeFrame)
            ? new Rect(screen.Whole.Left - frame.Left, screen.Whole.Top - frame.Top, screen.Whole.Right + frame.Right, screen.Whole.Bottom + frame.Bottom) : screen.Whole;
    }

    /// <summary>A window's size and place as it is first known by them (WM_SIZE, WM_MOVE).</summary>
    private static void TellPlace(Window window)
    {
        Desk.Send(window, Wm.Size, DefaultProcedure.SizedAs(window), Pair(window.Client.Width, window.Client.Height));
        Desk.Send(window, Wm.Move, 0, Pair(window.Bounds.Left + window.Client.Left, window.Bounds.Top + window.Client.Top));
    }

    /// <summary>Whether a window is held to the sizes it is asked for: one that stands over others, or may be sized by its edge.</summary>
    public static bool IsHeldToLimits(Window window) => (window.Style & Style.SizeFrame) != 0 || (window.Style & (Style.Child | Style.Popup)) == 0;

    /// <summary>What a window's procedure lets its size be (WM_GETMINMAXINFO), from what the system does.</summary>
    public static SizeLimits LimitsOf(Window window)
    {
        const int Over = 8;
        SizeLimits limits = new()
        {
            MaximizedSize = new Point(Screen.Width + (2 * Over), Screen.Height + (2 * Over)), MaximizedAt = new Point(-Over, -Over), Least = new Point(LeastWidth, LeastHeight),
            Most = new Point(Screen.MostWidth, Screen.MostHeight),
        };
        if (window.Parent is { } holder)
        {
            // Large, a window within another has its client area over all of that one's.
            Rect large = Frames.Outer(new Rect(0, 0, holder.Client.Width, holder.Client.Height), window.Style, menu: false, window.ExtendedStyle);
            (limits.MaximizedAt, limits.MaximizedSize) = (new Point(large.Left, large.Top), new Point(large.Width, large.Height));
        }
        Desk.Send(window, Wm.GetMinMaxInfo, 0, (nint)(&limits));
        return limits;
    }

    /// <summary>A size held to what a window lets it be.</summary>
    public static void Limit(Window window, ref int width, ref int height)
    {
        SizeLimits limits = LimitsOf(window);
        if (window.IsChild && window.Has(Style.Minimize))
        {
            return;
        }
        (int across, int down) = (limits.Most.X, limits.Most.Y);
        if (window.Parent is null && window.Has(Style.Maximize))
        {
            // Alone on the screen by the system's hand its title bar lies past the edge too, as no window's does on Windows, whose own most is less than that.
            Rect frame = Frames.Around(window.Style, window.ExtendedStyle), all = Screen.Together;
            across = across == Screen.MostWidth ? Math.Max(across, all.Width + frame.Left + frame.Right) : across;
            down = down == Screen.MostHeight ? Math.Max(down, all.Height + frame.Top + frame.Bottom) : down;
        }
        width = Math.Clamp(width, limits.Least.X, Math.Max(limits.Least.X, across));
        height = Math.Clamp(height, limits.Least.Y, Math.Max(limits.Least.Y, down));
    }

    /// <summary>Places, sizes, orders or shows a window as SetWindowPos is asked to.</summary>
    public static void Put(Window window, nint after, Rect place, uint flags) => new Move(window, after, place, flags).Make();

    /// <summary>Asks a window for its client area again, its style changed.</summary>
    public static void Reframe(Window window) =>
        Put(window, 0, default, Place.NoMove | Place.NoSize | Place.NoZOrder | Place.NoActivate | Place.FrameChanged);

    /// <summary>Gives a window to another to stand in, or to the desktop: one shown is hidden meanwhile and shown again.</summary>
    public static nint Give(Window window, Window? holder)
    {
        nint before = window.Parent?.Handle ?? Desk.Desktop.Handle;
        bool shown = window.IsVisible;
        if (shown)
        {
            Show(window, false);
        }
        Placing asked = new() { Window = window.Handle, X = window.Bounds.Left, Y = window.Bounds.Top, Flags = Place.NoSize | Place.NoZOrder };
        Desk.Send(window, Wm.WindowPosChanging, 0, (nint)(&asked));
        Desk.Leave(window);
        window.Parent = holder == Desk.Desktop ? null : holder;
        Desk.Stand(window, Place.Top);
        if (window.Parent is not null)
        {
            window.Pixels?.Dispose();
            window.Pixels = null;
        }
        (asked.Width, asked.Height) = (window.Bounds.Width, window.Bounds.Height);
        asked.Flags |= Place.NoClientSize | Place.NoRedraw;
        Desk.Send(window, Wm.WindowPosChanged, 0, (nint)(&asked));
        if (shown)
        {
            Show(window, true);
        }
        return before;
    }

    /// <summary>Lets a window take the mouse and the keys, or not; whether it did not before.</summary>
    public static bool Enable(Window window, bool enabled)
    {
        bool before = window.IsEnabled;
        if (!enabled)
        {
            Desk.Send(window, Wm.CancelMode);
        }
        if (before != enabled)
        {
            window.Style = enabled ? window.Style & ~Style.Disabled : window.Style | Style.Disabled;
            Desk.Send(window, Wm.Enable, enabled ? 1 : 0);
            if (!enabled && Desk.Focus == window.Handle)
            {
                Desk.FocusOn(0);
            }
            Shown.Follow(window);
        }
        return !before;
    }

    /// <summary>Neither places nor drawing are mirrored: one without the other would have a press land beside what is seen (#3759).</summary>
    private static void TellMirrored(uint extended)
    {
        if ((extended & ExtendedStyle.RightToLeftLayout) != 0)
        {
            Failures.Tell("what is mirrored for a language read from the right (RightToLeftLayout) stands from left to right here, its text from the right still");
        }
    }

    /// <summary>Changes a window's style or its extended one, said to it before and after (WM_STYLECHANGING, WM_STYLECHANGED).</summary>
    public static uint Restyle(Window window, bool extended, uint style)
    {
        const int Plain = -16, Extended = -20;
        uint before = extended ? window.ExtendedStyle : window.Style;
        (uint Before, uint After) change = (before, style);
        nint which = extended ? Extended : Plain;
        Desk.Send(window, Wm.StyleChanging, which, (nint)(&change));
        if (extended)
        {
            TellMirrored(change.After);
            window.ExtendedStyle = Edged(window.Style, change.After);
            if (window.Through is not null && !window.HasExtended(ExtendedStyle.Layered))
            {
                window.Through.Give(null);
                (window.Through, window.Opacity) = (null, 1);
                Shown.SeesThrough(window);
            }
        }
        else
        {
            window.Style = change.After;
        }
        Desk.Send(window, Wm.StyleChanged, which, (nint)(&change));
        Shown.Follow(window);
        return before;
    }
}
