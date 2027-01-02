namespace Passenger.Win32;

/// <summary>How a window within another stands: large, over all of that one's client area with its own frame past the edges, small, in a row
/// at the foot, or as itself.</summary>
internal static class ChildStand
{
    /// <summary>What a window is asked to be shown as (SW_).</summary>
    public const int Normal = 1, Small = 2, Large = 3, Minimized = 6, SmallBehind = 7, Restored = 9;

    public const int SmallWidth = 160, SmallHeight = 31;

    private const uint States = Style.Minimize | Style.Maximize;

    /// <summary>Whether a command says how a window stands, where others show it or hide it alone.</summary>
    public static bool Is(int command) => command is Normal or Small or Large or Minimized or SmallBehind or Restored;

    public static void Show(Window window, int command)
    {
        switch (command)
        {
            case Large:
                Stand(window, ShownState.Maximized, Place.Top, 0);
                break;
            case Small or Minimized or SmallBehind when !window.Has(Style.Minimize):
                (nint after, uint flags) = command == Small ? (Place.Top, 0) : command == Minimized ? (Place.Bottom, Place.NoActivate) : (0, Place.NoActivate | Place.NoZOrder);
                Stand(window, ShownState.Minimized, after, flags);
                if (command != SmallBehind && MdiClient.Of(window) is not null && window.Parent!.Children.FirstOrDefault(child => child is { IsVisible: true, IsEnabled: true }) is { } front)
                {
                    Desk.Send(front, Wm.ChildActivate);
                }
                break;
            case Normal or Restored:
                Stand(window, command == Restored && window.Has(Style.Minimize) && window.WasLarge ? ShownState.Maximized : ShownState.Normal, Place.Top, 0);
                break;
        }
    }

    /// <summary>One that was large is itself, or small, again as another takes its place, neither shown before others nor active for it.</summary>
    public static void PutBack(Window window) => Stand(window, window.WasSmall ? ShownState.Minimized : ShownState.Normal, 0, Place.NoActivate | Place.NoZOrder | Place.ShowWindow);

    /// <summary>As it is made: large or small from the start.</summary>
    public static void Begin(Window window, ShownState state) => Stand(window, state, 0, Place.NoActivate | Place.NoZOrder);

    private static void Stand(Window window, ShownState state, nint after, uint flags)
    {
        uint style = state switch { ShownState.Minimized => Style.Minimize, ShownState.Maximized => Style.Maximize, _ => 0 };
        if ((window.Style & States) == style || window.Parent is not { } holder)
        {
            return;
        }
        if (state == ShownState.Minimized && Desk.Of(Desk.Focus) is { } keys && (keys == window || keys.IsUnder(window)))
        {
            Desk.FocusOn(holder.Handle);
        }
        window.Normal = (window.Style & States) == 0 ? window.Bounds : window.Normal;
        window.WasSmall = state == ShownState.Maximized && window.Has(Style.Minimize);
        window.WasLarge = state == ShownState.Minimized ? window.Has(Style.Maximize) : window.WasLarge;
        window.Style = (window.Style & ~States) | style;
        MenuCalls.Stands(window);
        Rect place = state switch { ShownState.Maximized => LargeIn(window), ShownState.Minimized => SmallIn(window), _ => window.Normal ?? window.Bounds };
        Size before = new(window.Client.Width, window.Client.Height);
        WindowKeeper.Put(window, after, place, flags | Place.FrameChanged);
        if ((window.Client.Width, window.Client.Height) == (before.Width, before.Height))
        {
            Desk.Send(window, Wm.Size, DefaultProcedure.SizedAs(window), WindowKeeper.Pair(before.Width, before.Height));
        }
    }

    /// <summary>A large window's place with its client area over all of its holder's, its own frame past the edges.</summary>
    public static Rect Over(Window holder, Window window) => Frames.Outer(new Rect(0, 0, holder.Client.Width, holder.Client.Height), window.Style, menu: false, window.ExtendedStyle);

    /// <summary>Where a large window stands in the one that holds it, as its own procedure has the last word on (WM_GETMINMAXINFO).</summary>
    public static Rect LargeIn(Window window)
    {
        SizeLimits limits = WindowKeeper.LimitsOf(window);
        (Point at, Point size) = (limits.MaximizedAt, limits.MaximizedSize);
        window.LargeAt = at;
        return new Rect(at.X, at.Y, at.X + size.X, at.Y + size.Y);
    }

    /// <summary>The place of a number among the small ones: from the foot's left end on, then in rows over it.</summary>
    private static Rect SmallPlace(Window holder, int number)
    {
        Size room = Room(holder);
        int columns = Math.Max(1, room.Width / SmallWidth);
        (int left, int foot) = (number % columns * SmallWidth, room.Height - (number / columns * SmallHeight));
        return new Rect(left, foot - SmallHeight, left + SmallWidth, foot);
    }

    /// <summary>The room for small ones, scroll bars or not.</summary>
    private static Size Room(Window holder)
    {
        Rect inner = Frames.Inner(new Rect(0, 0, holder.Bounds.Width, holder.Bounds.Height), holder.Style & ~(Style.HorizontalScroll | Style.VerticalScroll), holder.ExtendedStyle);
        return new Size(inner.Width, inner.Height);
    }

    private static IEnumerable<Window> SmallOnes(Window holder) => holder.Children.Where(child => child.IsVisible && child.Has(Style.Minimize));

    /// <summary>Where a window goes that is made small: the first place no other small one stands on, or the one it was given.</summary>
    private static Rect SmallIn(Window window)
    {
        if (window.SmallAt is { } given)
        {
            return new Rect(given.X, given.Y, given.X + SmallWidth, given.Y + SmallHeight);
        }
        Window holder = window.Parent!;
        // One that was given its place keeps it while it is not small.
        Rect[] taken = [.. holder.Children.Where(other => other != window && other.IsVisible).Select(other => other.Has(Style.Minimize) ? other.Bounds : other.SmallAt is { } kept ? new Rect(kept.X, kept.Y, kept.X + SmallWidth, kept.Y + SmallHeight) : default)];
        return Enumerable.Range(0, taken.Length + 1).Select(number => SmallPlace(holder, number)).FirstOrDefault(place => !Array.Exists(taken, other => Meet(place, other)), SmallPlace(holder, taken.Length));

        static bool Meet(Rect one, Rect other) => one.Left < other.Right && other.Left < one.Right && one.Top < other.Bottom && other.Top < one.Bottom;
    }

    /// <summary>What GetWindowPlacement tells of a window within another.</summary>
    public static void Tell(Window window, ref Placement into)
    {
        const uint SmallGiven = 1, BackToLarge = 2;
        bool isSmall = window.Has(Style.Minimize);
        into.Flags = window.Has(Style.Maximize) || (isSmall && window.WasLarge) ? BackToLarge : 0;
        into.Flags |= window.SmallAt is null ? 0 : SmallGiven;
        into.Minimized = isSmall ? new Point(window.Bounds.Left, window.Bounds.Top) : window.SmallAt ?? into.Minimized;
        into.Maximized = window.LargeAt ?? into.Maximized;
    }

    /// <summary>A window within another put as SetWindowPlacement is asked to: where it stands as itself, and small.</summary>
    public static void Take(Window window, in Placement asked)
    {
        const uint SmallGiven = 1;
        Rect normal = asked.Normal;
        if ((asked.Flags & SmallGiven) != 0)
        {
            window.SmallAt = asked.Minimized;
        }
        if ((window.Style & States) != 0)
        {
            window.Normal = normal;
        }
        else
        {
            WindowKeeper.Put(window, 0, normal, Place.NoZOrder | Place.NoActivate);
        }
        if (window.Has(Style.Minimize) && window.SmallAt is { } at)
        {
            WindowKeeper.Put(window, 0, new Rect(at.X, at.Y, at.X + SmallWidth, at.Y + SmallHeight), Place.NoZOrder | Place.NoActivate);
        }
    }

    /// <summary>Puts the small ones in their rows (ArrangeIconicWindows), the one behind all others first; how many rows they take.</summary>
    public static int ArrangeSmall(Window holder)
    {
        Window[] all = [.. SmallOnes(holder).Reverse()];
        Move[] moves = [.. all.Select((each, number) => new Move(each, 0, SmallPlace(holder, number), Place.NoZOrder | Place.NoActivate))];
        Array.ForEach(moves, move => move.Do());
        Array.ForEach(moves, move => move.Tell());
        int columns = Math.Max(1, Room(holder).Width / SmallWidth);
        return (all.Length + columns - 1) / columns;
    }
}
