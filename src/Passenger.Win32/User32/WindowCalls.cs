using SkiaSharp;

namespace Passenger.Win32;

/// <summary>user32's windows: their classes, making and destroying them, placing them, and what they say of themselves.</summary>
[Answers]
internal static unsafe class WindowCalls
{
    /// <summary>The highest number a class's name may stand for (an atom) in place of its text.</summary>
    private const nint MostAtom = 0xFFFF;

    /// <summary>GetWindowLong's places: a window's procedure, program, holder, id, styles and own data.</summary>
    private const int ProcedureAt = -4, InstanceAt = -6, ParentAt = -8, IdAt = -12, StyleAt = -16, ExtendedStyleAt = -20, UserDataAt = -21;

    private static string NameOf(char* name) => (nint)name is > 0 and <= MostAtom ? ClassOf((int)(nint)name)?.Name ?? string.Empty : new string(name);

    private static WindowClass? ClassOf(int atom) => Desk.Classes.Values.Concat(Builtin.Classes.Values).FirstOrDefault(each => each.Atom == atom);

    private static WindowClass? ClassOf(char* name) => Desk.Classes.TryGetValue(NameOf(name), out WindowClass? own) || Builtin.Classes.TryGetValue(NameOf(name), out own) ? own : null;

    public static ushort RegisterClassW(ClassDescribed* described)
    {
        WindowClass made = new(NameOf(described->ClassName), described->Procedure, described->Background, described->Style, described->Cursor, described->Instance, Desk.Atom());
        return Desk.Classes.TryAdd(made.Name, made) ? (ushort)made.Atom : (ushort)0;
    }

    /// <summary>A class let go of, while no window of it is left.</summary>
    public static int UnregisterClassW(char* name, nint instance) => Desk.Classes.TryGetValue(NameOf(name), out WindowClass? held) && held.Windows == 0 && Desk.Classes.TryRemove(held.Name, out _) ? 1 : 0;

    public static int GetClassInfoW(nint instance, char* name, ClassDescribed* into)
    {
        if (ClassOf(name) is not { } found)
        {
            return 0;
        }
        *into = new ClassDescribed { Procedure = found.Procedure, Style = found.Style, Background = found.Background, Cursor = found.Cursor, Instance = instance, ClassName = name };
        return found.Atom;
    }

    public static nint CreateWindowExW(uint extended, char* className, char* name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter)
    {
        if (ClassOf(className) is not { } found)
        {
            return 0;
        }
        Creating asked = new() { Parameter = parameter, Instance = instance, Menu = menu, Parent = parent, Width = width, Height = height, X = x, Y = y, Style = style, Name = name, Class = className, ExtendedStyle = extended };
        return WindowKeeper.Create(found, name == null ? string.Empty : new string(name), asked)?.Handle ?? 0;
    }

    public static int DestroyWindow(nint handle)
    {
        if (Desk.Of(handle) is not { } window || window == Desk.Desktop)
        {
            return 0;
        }
        if (window.Thread != Desk.Mine.Thread)
        {
            // Windows Forms then asks the window to close itself, and doesn't wait for it, as its thread may wait for this one.
            return LastError.Is(LastError.AccessDenied);
        }
        if (!window.IsEnding && !HookCalls.May(HookCalls.Ends, handle))
        {
            return 0;
        }
        WindowKeeper.Destroy(window);
        return 1;
    }

    public static int AdjustWindowRectEx(Rect* area, uint style, int menu, uint extended)
    {
        *area = Frames.Outer(*area, style, menu != 0, extended);
        return 1;
    }

    public static int AdjustWindowRectExForDpi(Rect* area, uint style, int menu, uint extended, uint dpi) => AdjustWindowRectEx(area, style, menu, extended);

    public static int ShowWindow(nint handle, int command)
    {
        const int Hide = 0, ShowMaximized = 3, ShowNoActivate = 4, Minimize = 6, ShowMinNoActive = 7, ShowNA = 8, Restore = 9, ShowNormal = 1, ShowMinimized = 2;
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        bool before = window.IsVisible;
        if (window.Parent is not null && ChildStand.Is(command))
        {
            ChildStand.Show(window, command);
        }
        uint stood = window.Style & (Style.Minimize | Style.Maximize);
        if (window.Parent is null && command is ShowMaximized or ShowMinimized or Minimize or ShowMinNoActive or Restore or ShowNormal)
        {
            if (command is ShowMaximized or Minimize or ShowMinimized or ShowMinNoActive or Restore && window.IsVisible && !HookCalls.May(HookCalls.Stands, handle, command))
            {
                return 1;
            }
            ShownState state = command switch { ShowMaximized => ShownState.Maximized, ShowMinimized or Minimize or ShowMinNoActive => ShownState.Minimized, _ => ShownState.Normal };
            // A window nobody sees keeps its size whatever it is asked: its form is drawn as it was designed.
            if (WindowSystem.It is not null)
            {
                WindowKeeper.Stand(window, state);
            }
            else
            {
                window.Style = (window.Style & ~(Style.Maximize | Style.Minimize)) | (state == ShownState.Maximized ? Style.Maximize : state == ShownState.Minimized ? Style.Minimize : 0);
            }
        }
        WindowKeeper.Show(window, command != Hide, quietly: command is ShowNoActivate or ShowNA or ShowMinNoActive);
        if (command is not (Hide or ShowNoActivate or ShowNA or ShowMinNoActive or Minimize) && window.Parent is null && (!before || (window.Style & (Style.Minimize | Style.Maximize)) != stood))
        {
            Desk.Activate(window);
            window.IsRefused = !before && window.Thread == Environment.CurrentManagedThreadId && Desk.Active != handle;
            if (Desk.Active == handle)
            {
                Shown.Front(window);
            }
        }
        return before ? 1 : 0;
    }

    public static int SetWindowPos(nint handle, nint after, int x, int y, int width, int height, uint flags)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        bool before = window.IsVisible;
        window.IsQuiet = (flags & Place.ShowWindow) != 0 && !before ? (flags & Place.NoActivate) != 0 : window.IsQuiet;
        WindowKeeper.Put(window, after, new Rect(x, y, x + width, y + height), flags);
        if ((flags & (Place.NoActivate | Place.NoZOrder | Place.HideWindow)) == 0 && window is { Parent: null, IsVisible: true })
        {
            Desk.Activate(window);
            window.IsRefused = !before && window.Thread == Environment.CurrentManagedThreadId && Desk.Active != handle;
            Shown.Front(window);
        }
        return 1;
    }

    /// <summary>Windows waiting to be placed together (HDWP).</summary>
    private sealed class Deferred
    {
        public List<(nint Window, nint After, Rect Place, uint Flags)> Moves { get; } = [];
    }

    public static nint BeginDeferWindowPos(int count) => Handles.Add(new Deferred());

    public static nint DeferWindowPos(nint held, nint window, nint after, int x, int y, int width, int height, uint flags)
    {
        if (Handles.Of<Deferred>(held) is not { } deferred || Desk.Of(window) is null)
        {
            return 0;
        }
        deferred.Moves.Add((window, after, new Rect(x, y, x + width, y + height), flags));
        return held;
    }

    public static int EndDeferWindowPos(nint held)
    {
        if (Handles.Of<Deferred>(held) is not { } deferred)
        {
            return 0;
        }
        Handles.Remove(held);
        Move[] moves = [.. deferred.Moves.Select(move => (Window: Desk.Of(move.Window), move.After, move.Place, move.Flags)).Where(move => move.Window is not null).Select(move => new Move(move.Window!, move.After, move.Place, move.Flags))];
        Array.ForEach(moves, move => move.Do());
        Array.ForEach(moves, move => move.Tell());
        return 1;
    }

    public static int MoveWindow(nint handle, int x, int y, int width, int height, int repaint) => SetWindowPos(handle, 0, x, y, width, height, Place.NoZOrder | Place.NoActivate | (repaint != 0 ? 0 : Place.NoRedraw));

    public static int IsWindow(nint handle) => Desk.Of(handle) is null ? 0 : 1;

    public static int IsWindowVisible(nint handle) => Desk.Of(handle)?.IsShown == true ? 1 : 0;

    public static int IsWindowEnabled(nint handle) => Desk.Of(handle)?.IsEnabled == true ? 1 : 0;

    public static int IsWindowUnicode(nint handle) => Desk.Of(handle) is null ? 0 : 1;

    public static int IsZoomed(nint handle) => Desk.Of(handle)?.Has(Style.Maximize) == true ? 1 : 0;

    public static int IsIconic(nint handle) => Desk.Of(handle)?.Has(Style.Minimize) == true ? 1 : 0;

    /// <summary>The window a child stands in, the desktop for one given to that, or a popup's owner; none for any other.</summary>
    public static nint GetParent(nint handle) => Desk.Of(handle) is not { } window ? 0 : window.IsChild ? window.Parent?.Handle ?? Desk.Desktop.Handle : (window.Style & Style.Popup) != 0 ? window.Owner : 0;

    public static nint GetDesktopWindow() => Desk.Desktop.Handle;

    public static nint GetActiveWindow() => Desk.Active;

    public static nint GetForegroundWindow() => Desk.Foreground;

    public static nint SetActiveWindow(nint handle)
    {
        nint before = Desk.Active;
        if (Desk.Of(handle) is not { } window || window.Thread != Environment.CurrentManagedThreadId)
        {
            return 0;
        }
        Desk.Activate(window.Top);
        Shown.Front(window.Top);
        return before;
    }

    public static int SetForegroundWindow(nint handle)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        Desk.Activate(window.Top);
        Shown.Front(window.Top);
        return 1;
    }

    public static int BringWindowToTop(nint handle) => SetWindowPos(handle, Place.Top, 0, 0, 0, 0, Place.NoMove | Place.NoSize);

    public static nint GetAncestor(nint handle, uint which)
    {
        const uint Parent = 1, Root = 2;
        if (Desk.Of(handle) is not { } window || window == Desk.Desktop)
        {
            return 0;
        }
        if (which == Parent)
        {
            return window.Parent?.Handle ?? Desk.Desktop.Handle;
        }
        Window top = window.Top;
        while (which != Root && Desk.Of(top.Owner) is { } owner)
        {
            top = owner.Top;
        }
        return top.Handle;
    }

    public static nint GetWindow(nint handle, uint which)
    {
        const uint First = 0, Last = 1, Next = 2, Previous = 3, Owner = 4, Child = 5;
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        if (which is Owner)
        {
            return window.Owner;
        }
        if (which is Child)
        {
            return (window == Desk.Desktop ? Desk.Tops : (IReadOnlyList<Window>)window.Children).FirstOrDefault()?.Handle ?? 0;
        }
        IReadOnlyList<Window> siblings = Desk.SiblingsOf(window);
        int at = siblings.ToList().IndexOf(window);
        int wanted = which switch { First => 0, Last => siblings.Count - 1, Next => at + 1, Previous => at - 1, _ => -1 };
        return at >= 0 && wanted >= 0 && wanted < siblings.Count ? siblings[wanted].Handle : 0;
    }

    public static nint SetParent(nint handle, nint parent) =>
        Desk.Of(handle) is { } window && (parent == 0 || Desk.Of(parent) is not null) ? WindowKeeper.Give(window, Desk.Of(parent)) : 0;

    public static int EnableWindow(nint handle, int enable) => Desk.Of(handle) is { } window && WindowKeeper.Enable(window, enable != 0) ? 1 : 0;

    public static int GetWindowRect(nint handle, Rect* into)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        *into = new Rect(0, 0, window.Bounds.Width, window.Bounds.Height).Offset(window.Corner.X, window.Corner.Y);
        return 1;
    }

    public static int GetClientRect(nint handle, Rect* into)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        *into = new Rect(0, 0, window.Client.Width, window.Client.Height);
        return 1;
    }

    /// <summary>Points of one window's client area as another's, the screen for none; how far they went.</summary>
    public static int MapWindowPoints(nint from, nint to, Point* points, uint count)
    {
        Point start = Desk.Of(from)?.ClientCorner ?? default;
        Point end = Desk.Of(to)?.ClientCorner ?? default;
        (int x, int y) = (start.X - end.X, start.Y - end.Y);
        for (uint i = 0; i < count; i++)
        {
            points[i] = new Point(points[i].X + x, points[i].Y + y);
        }
        return (int)WindowKeeper.Pair(x, y);
    }

    public static int ClientToScreen(nint handle, Point* point)
    {
        if (Desk.Of(handle) is null)
        {
            return 0;
        }
        MapWindowPoints(handle, 0, point, 1);
        return 1;
    }

    public static int ScreenToClient(nint handle, Point* point)
    {
        if (Desk.Of(handle) is null)
        {
            return 0;
        }
        MapWindowPoints(0, handle, point, 1);
        return 1;
    }

    /// <summary>The window a point of the screen is over, the frontmost there: none hidden, none disabled.</summary>
    public static nint WindowFromPoint(Point point)
    {
        Window? at = Desk.Tops.FirstOrDefault(Over);
        while (at is not null && at.Children.FirstOrDefault(Over) is { } child)
        {
            at = child;
        }
        return at?.Handle ?? 0;

        bool Over(Window window) => window.IsVisible && window.IsEnabled && window.IsAt(point);
    }

    /// <summary>The window right in another that a point of its client area is on, passing over those asked to be (CWP_); itself where
    /// there is none, and nothing for a point outside it.</summary>
    public static nint ChildWindowFromPointEx(nint handle, Point point, uint passes)
    {
        const uint Hidden = 1, Disabled = 2, Transparent = 4;
        if (Desk.Of(handle) is not { } holder || !new Rect(0, 0, holder.Client.Width, holder.Client.Height).Holds(point))
        {
            return 0;
        }
        return holder.Children.FirstOrDefault(child => child.Bounds.Holds(point) && ((passes & Hidden) == 0 || child.IsVisible) && ((passes & Disabled) == 0 || child.IsEnabled)
            && ((passes & Transparent) == 0 || !child.HasExtended(ExtendedStyle.Transparent)))?.Handle ?? handle;
    }

    public static nint ChildWindowFromPoint(nint handle, Point point) => ChildWindowFromPointEx(handle, point, 0);

    private static nint Long(nint handle, int index) => Desk.Of(handle) is not { } window ? LastError.Is(LastError.InvalidWindow) : index switch
    {
        ProcedureAt => window.Procedure, InstanceAt => window.Instance, ParentAt => window.Parent?.Handle ?? window.Owner, IdAt => window.Id, StyleAt => (nint)window.Style, ExtendedStyleAt => (nint)window.ExtendedStyle,
        UserDataAt => window.UserData, _ => 0,
    };

    private static nint SetLong(nint handle, int index, nint value)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return LastError.Is(LastError.InvalidWindow);
        }
        nint before = Long(handle, index);
        switch (index)
        {
            case ProcedureAt:
                window.Procedure = value;
                break;
            case ParentAt:
                if (Desk.IsInCircle(window, value))
                {
                    return LastError.Is(LastError.WrongParameter);
                }
                if (value == 0)
                {
                    // Said beside the owner it had, though it is done.
                    LastError.Is(LastError.InvalidWindow);
                }
                window.Owner = value;
                Shown.Follow(window);
                break;
            case IdAt:
                window.Id = value;
                break;
            case StyleAt or ExtendedStyleAt:
                WindowKeeper.Restyle(window, index == ExtendedStyleAt, (uint)value);
                break;
            case UserDataAt:
                window.UserData = value;
                break;
            default:
                Failures.Tell($"SetWindowLongPtr does not keep what is at {index}");
                break;
        }
        return before;
    }

    public static nint GetWindowLongPtrW(nint handle, int index) => Long(handle, index);

    public static nint GetWindowLongPtr(nint handle, int index) => Long(handle, index);

    public static nint SetWindowLongPtrW(nint handle, int index, nint value) => SetLong(handle, index, value);

    public static nint SetWindowLongPtr(nint handle, int index, nint value) => SetLong(handle, index, value);

    public static int GetWindowLongW(nint handle, int index) => (int)Long(handle, index);

    public static int GetWindowLong(nint handle, int index) => (int)Long(handle, index);

    public static int SetWindowLongW(nint handle, int index, int value) => (int)SetLong(handle, index, value);

    public static int SetWindowLong(nint handle, int index, int value) => (int)SetLong(handle, index, value);

    public static nint GetClassLongPtrW(nint handle, int index)
    {
        const int Background = -10, Cursor = -12, Procedure = -24, ClassStyle = -26, Atom = -32;
        return Desk.Of(handle)?.Class is not { } held ? 0 : index switch { Background => held.Background, Cursor => held.Cursor, Procedure => held.Procedure, ClassStyle => (nint)held.Style, Atom => held.Atom, _ => 0 };
    }

    /// <summary>A class keeps its own procedure once its windows are gone: Windows Forms sets it as it ends, for a window that outlives it.</summary>
    [Same]
    public static nint SetClassLongPtrW(nint handle, int index, nint value) => GetClassLongPtrW(handle, index);

    /// <summary>How much of what is behind a window shows through it where the system shows it; its own pixels are drawn whole.</summary>
    public static int SetLayeredWindowAttributes(nint handle, uint key, byte alpha, uint flags)
    {
        const uint Color = 0x1, Alpha = 0x2;
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        SeenThrough through = window.Through ??= new SeenThrough();
        through.Give(null);
        (through.IsByColor, through.Clear) = (true, (flags & Color) != 0 ? Contexts.ColorOf(key) : null);
        window.Opacity = (flags & Alpha) != 0 ? alpha / (double)byte.MaxValue : 1;
        Shown.SeesThrough(window);
        return 1;
    }

    /// <summary>Gives a window its picture whole, each pixel as solid as it says, in the place of what it draws; its place and size with it, of which the program is not told.</summary>
    public static int UpdateLayeredWindow(nint handle, nint screen, Point* to, Size* size, nint source, Point* from, uint key, Blending* blend, uint flags)
    {
        const uint Color = 0x1, Alpha = 0x2;
        if (Desk.Of(handle) is not { } window)
        {
            return LastError.Is(LastError.InvalidWindow);
        }
        if (!window.HasExtended(ExtendedStyle.Layered) || window.Through?.IsByColor == true || (source != 0 && DeviceContext.Of(source) is null))
        {
            return LastError.Is(LastError.WrongParameter);
        }
        (int left, int top) = to == null ? (window.Bounds.Left, window.Bounds.Top) : (to->X, to->Y);
        (int width, int height) = size == null ? (window.Bounds.Width, window.Bounds.Height) : (size->Width, size->Height);
        if (width < 0 || height < 0)
        {
            return LastError.Is(LastError.WrongParameter);
        }
        SeenThrough through = window.Through ??= new SeenThrough();
        if (width == 0 || height == 0)
        {
            // The window stays as large as it was, with nothing to be seen.
            through.GiveNone();
            Shown.SeesThrough(window);
            return LastError.Is(LastError.NotWorking);
        }
        (int x, int y) = from == null ? (0, 0) : (from->X, from->Y);
        // A part that isn't all in its bitmap leaves the picture as it was, and is no failure.
        if (DeviceContext.Of(source) is { } drawn && new Rect(x, y, x + width, y + height) is var part && SeenThrough.IsIn(drawn, part))
        {
            bool blends = (flags & Alpha) != 0 && blend != null;
            through.Give(SeenThrough.Of(drawn, part, blends && blend->IsByPixel != 0, blends ? blend->Whole : byte.MaxValue, (flags & Color) != 0 ? Contexts.ColorOf(key) : null));
        }
        window.Bounds = new Rect(left, top, left + width, top + height);
        window.Client = new Rect(0, 0, width, height);
        Shown.SeesThrough(window);
        return 1;
    }

    public static uint GetClassLongW(nint handle, int index) => (uint)GetClassLongPtrW(handle, index);

    public static int GetClassNameW(nint handle, char* into, int room) => Desk.Of(handle) is { } window ? Strings.Put(window.Class.Name, into, room) : 0;

    public static uint GetWindowThreadProcessId(nint handle, uint* process)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        if (process != null)
        {
            *process = (uint)Environment.ProcessId;
        }
        return (uint)window.Thread;
    }

    public static int GetWindowTextLengthW(nint handle) => Desk.Of(handle) is { } window ? (int)Desk.Send(window, Wm.GetTextLength) : 0;

    public static int GetWindowTextW(nint handle, char* into, int room) => Desk.Of(handle) is { } window ? (int)Desk.Send(window, Wm.GetText, room, (nint)into) : 0;

    [HandsOn]
    public static int SetWindowTextW(nint handle, char* text) => Desk.Of(handle) is { } window && Desk.Send(window, Wm.SetText, 0, (nint)text) != 0 ? 1 : 0;

    public static int GetWindowPlacement(nint handle, Placement* into)
    {
        const uint ShowNormal = 1, ShowMinimized = 2, ShowMaximized = 3;
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        *into = new Placement
        {
            Length = (uint)sizeof(Placement), Show = window.Has(Style.Minimize) ? ShowMinimized : window.Has(Style.Maximize) ? ShowMaximized : ShowNormal, Minimized = new Point(-1, -1), Maximized = new Point(-1, -1),
            Normal = window.Has(Style.Minimize) || window.Has(Style.Maximize) ? window.Normal ?? window.Bounds : window.Bounds,
        };
        if (window.Parent is not null)
        {
            ChildStand.Tell(window, ref *into);
        }
        return 1;
    }

    public static int SetWindowPlacement(nint handle, Placement* from)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        if (window.Parent is not null)
        {
            ChildStand.Take(window, *from);
        }
        else if (WindowSystem.It is not null && (window.Has(Style.Maximize) || window.Has(Style.Minimize)))
        {
            // Where it stands now it stays; this is the place it is restored to.
            window.Normal = from->Normal;
        }
        else
        {
            WindowKeeper.Put(window, 0, from->Normal, Place.NoZOrder | Place.NoActivate);
        }
        ShowWindow(handle, (int)from->Show);
        return 1;
    }

    /// <summary>Each window in another given to a call, those they hold with them, until it says to stop.</summary>
    [HandsOn]
    public static int EnumChildWindows(nint handle, delegate* unmanaged<nint, nint, int> call, nint parameter)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        foreach (Window child in Trees(window))
        {
            if (!child.Destroyed && !Told(call, child, parameter))
            {
                return 0;
            }
        }
        return 1;

        static List<Window> Trees(Window holder) => [.. holder.Children.ToArray().SelectMany(child => Trees(child).Prepend(child))];
    }

    [HandsOn]
    public static int EnumThreadWindows(uint thread, delegate* unmanaged<nint, nint, int> call, nint parameter) => Each(Desk.Tops.Where(window => window.Thread == (int)thread), call, parameter);

    [HandsOn]
    public static int EnumWindows(delegate* unmanaged<nint, nint, int> call, nint parameter) => Each(Desk.Tops, call, parameter);

    /// <summary>Whether a program's own call, given a window, asks for the next.</summary>
    private static bool Told(delegate* unmanaged<nint, nint, int> call, Window window, nint parameter)
    {
        try
        {
            return call(window.Handle, parameter) != 0;
        }
        catch (Exception thrown) when (Failures.Theirs(thrown))
        {
            throw;
        }
    }

    private static int Each(IEnumerable<Window> windows, delegate* unmanaged<nint, nint, int> call, nint parameter)
    {
        Window[] all = [.. windows];
        foreach (Window window in all)
        {
            if (!window.Destroyed && !Told(call, window, parameter))
            {
                return 0;
            }
        }
        return all.Length > 0 ? 1 : 0;
    }

    /// <summary>The frontmost top window of a class and a title, either of them any where it is not named; none of another program's.</summary>
    public static nint FindWindowW(char* type, char* title) => FindWindowExW(0, 0, type, title);

    /// <summary>The same among the windows a window holds, those behind another of them where one is named.</summary>
    public static nint FindWindowExW(nint holder, nint after, char* type, char* title)
    {
        IReadOnlyList<Window> among = Desk.Of(holder) is { } parent ? parent.Children : holder == 0 ? Desk.Tops : [];
        (string? of, string? titled) = (type == null ? null : NameOf(type), title == null ? null : new string(title));
        return among.SkipWhile(each => after != 0 && each.Handle != after).Skip(after == 0 ? 0 : 1)
            .FirstOrDefault(each => (of is null || each.Class.Name.Equals(of, StringComparison.OrdinalIgnoreCase)) && (titled is null || each.Text.Equals(titled, StringComparison.OrdinalIgnoreCase)))?.Handle ?? 0;
    }

    public static nint GetDlgItem(nint handle, int id) => Desk.Of(handle)?.Children.FirstOrDefault(child => child.Id == id)?.Handle ?? 0;

    /// <summary>Whether a window stands in another, if in one that does: a child by its style at each step.</summary>
    public static int IsChild(nint parent, nint handle)
    {
        for (Window? window = Desk.Of(handle); window is { IsChild: true, Parent: { } holder }; window = holder)
        {
            if (holder.Handle == parent)
            {
                return 1;
            }
        }
        return 0;
    }

    /// <summary>The region a window is cut to, its own from then on: the program's handle to it is the system's now.</summary>
    public static int SetWindowRgn(nint handle, nint region, int redraw)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        window.Shape = Handles.Of<GdiRegion>(region)?.Region;
        Handles.Remove(region);
        Shown.SeesThrough(window);
        WindowKeeper.Put(window, 0, default, Place.NoMove | Place.NoSize | Place.NoZOrder | Place.NoActivate | Place.FrameChanged | Place.NoClientSize | Place.NoClientMove | (redraw != 0 ? 0 : Place.NoRedraw));
        return 1;
    }

    public static int GetWindowRgn(nint handle, nint into)
    {
        if (Desk.Of(handle)?.Shape is not { } shape || Handles.Of<GdiRegion>(into) is not { } region)
        {
            return GdiRegion.Error;
        }
        region.Region = new SKRegion(shape);
        return GdiRegion.KindOf(shape);
    }
}
