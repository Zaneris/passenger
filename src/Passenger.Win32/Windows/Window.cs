using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A window class: its procedure and what a window of it starts with.</summary>
internal sealed record WindowClass(string Name, nint Procedure, nint Background, uint Style, nint Cursor, nint Instance, int Atom)
{
    /// <summary>One of the system's own, known to every program.</summary>
    public bool System { get; init; }

    public int Windows;
}

/// <summary>A window as Win32 has one: its class, styles, place among its siblings (the front one first), and what of it waits
/// to be painted. A top window holds the pixels it and its children draw on.</summary>
internal sealed class Window
{
    public required WindowClass Class { get; init; }
    public nint Handle { get; set; }
    public int Thread { get; init; }
    public string Text { get; set; } = string.Empty;
    public uint Style { get; set; }
    public uint ExtendedStyle { get; set; }
    public nint Id { get; set; }
    public nint Instance { get; init; }
    public nint UserData { get; set; }
    public nint Procedure { get; set; }
    public Window? Parent { get; set; }
    public nint Owner { get; set; }
    public List<Window> Children { get; } = [];

    /// <summary>Where it stands: in its parent's client area, a top window on the screen.</summary>
    public Rect Bounds { get; set; }

    /// <summary>Where the system has put what it shows of the window, until the window's thread has heard of it.</summary>
    public PlaceHeard? Heard;

    /// <summary>Its client area, from its bounds' corner.</summary>
    public Rect Client { get; set; }

    /// <summary>What of its client area waits to be painted.</summary>
    public Unpainted Unpainted { get; } = new();

    /// <summary>Whether its frame waits to be drawn.</summary>
    public bool FrameWaits { get; set; }

    /// <summary>Whether it was told its size and place: one with a title bar is as it is first shown, any other as it is made.</summary>
    public bool IsPlaced { get; set; }

    /// <summary>Whether it is being destroyed, which asking again leaves as it is; and whether it is.</summary>
    public bool IsEnding { get; set; }

    public bool Destroyed { get; set; }

    /// <summary>The region it is cut to (SetWindowRgn), its own from its bounds' corner; null where it is its whole.</summary>
    public SKRegion? Shape { get; set; }

    /// <summary>How a top window is seen through besides that; null where it is as it is drawn.</summary>
    public SeenThrough? Through { get; set; }

    public bool IsSeenThrough => Parent is null && (Shape is not null || Through is { Clear: not null } or { Given: not null });

    public Surface? Pixels { get; set; }

    /// <summary>How many pixels a top window draws for each of its units, across and down.</summary>
    public float Scale { get => scale ?? Screen.Scale; set => scale = value; }

    private float? scale;

    /// <summary>How much of a top window hides what is behind it (SetLayeredWindowAttributes), from 0 to 1.</summary>
    public double Opacity { get; set; } = 1;

    /// <summary>Whether the program has asked for a dark title bar, as Windows Forms does for a form in dark mode.</summary>
    public bool IsDark { get; set; }

    /// <summary>The theme its program has given it by name (SetWindowTheme): a dark one's, or one that is none, by which a control is
    /// drawn as before there were themes.</summary>
    public string? Theme { get; set; }

    public bool HasDarkTheme => Theme?.StartsWith("DarkMode", StringComparison.OrdinalIgnoreCase) == true;

    public bool HasNoTheme => Theme is not null && string.IsNullOrWhiteSpace(Theme);

    /// <summary>Whether a top window was shown without being brought to the front, as a menu or a tip is.</summary>
    public bool IsQuiet { get; set; }

    /// <summary>Whether a hook of the program's refused it the front as it was shown.</summary>
    public bool IsRefused { get; set; }

    /// <summary>Where a top window stood before it was made small or large, and goes back to.</summary>
    public Rect? Normal { get; set; }

    /// <summary>A window within another: where it stands small and large once it did or was told to, and whether it was large before it was made small.</summary>
    public Point? SmallAt { get; set; }

    public Point? LargeAt { get; set; }

    public bool WasLarge { get; set; }

    /// <summary>Whether a large one was small before, which it is again once another is large in its place.</summary>
    public bool WasSmall { get; set; }

    /// <summary>Whether the window it stands in has heard that it is small, and not yet that it no longer is.</summary>
    public bool IsTakenSmall { get; set; }

    /// <summary>Whether its frame is drawn as the active one's (WM_NCACTIVATE), and which part of it the mouse is on and which it holds (HT).</summary>
    public bool IsLit { get; set; }

    public int? HotPart { get; set; }

    public int? PressedPart { get; set; }

    /// <summary>What it doesn't mark of where the keys are and of its letters (<see cref="Marks"/>).</summary>
    public int Unmarked { get; set; }

    /// <summary>The menu its app gave it, of Windows' own.</summary>
    public nint Menu { get; set; }

    /// <summary>The icons it was given (WM_SETICON).</summary>
    public nint LargeIcon { get; set; }

    public nint SmallIcon { get; set; }

    /// <summary>Whether what is typed in it may be composed by an input method (ImmAssociateContext), which a password's is not.</summary>
    public bool IsComposedIn { get; set; } = true;

    /// <summary>Whether its control takes nothing composed whatever the program says: a password, or text that is only read.</summary>
    public bool RefusesComposing { get; set; }

    /// <summary>What a class of the system's own keeps of it.</summary>
    public object? State { get; set; }

    /// <summary>The menu in its title, once the program asked for it.</summary>
    public nint OwnMenu { get; set; }

    /// <summary>Its scroll bars, the horizontal one first.</summary>
    public ScrollBar[] Bars { get; } = [new(), new()];

    public bool IsChild => (Style & Win32.Style.Child) != 0;

    /// <summary>How it takes the screen's dots an inch (DPI_AWARENESS_CONTEXT), and whether its children may take them otherwise than it does: its thread's word as it was made.</summary>
    public nint Awareness { get; init; } = DpiCalls.Unaware;

    public bool IsMixed { get; init; }

    public bool IsVisible => (Style & Win32.Style.Visible) != 0;

    public bool IsEnabled => (Style & Win32.Style.Disabled) == 0;

    /// <summary>Whether it and each window it stands in is visible.</summary>
    public bool IsShown => IsVisible && (Parent is null || Parent.IsShown);

    /// <summary>Whether nothing is drawn of it and of what is in it for now (LockWindowUpdate), visible as it is.</summary>
    public bool IsStill { get; set; }

    /// <summary>Whether it shows and what is drawn on it does too.</summary>
    public bool IsDrawn => IsVisible && !IsStill && (Parent is null || Parent.IsDrawn);

    public Window Top => Parent is null ? this : Parent.Top;

    /// <summary>Its corner on the screen.</summary>
    public Point Corner => Parent is null ? new Point(Bounds.Left, Bounds.Top) : new Point(Parent.ClientCorner.X + Bounds.Left, Parent.ClientCorner.Y + Bounds.Top);

    public Point ClientCorner => new(Corner.X + Client.Left, Corner.Y + Client.Top);

    /// <summary>Its corner on its top window's pixels.</summary>
    public Point PixelCorner => new(Corner.X - Top.Bounds.Left, Corner.Y - Top.Bounds.Top);

    /// <summary>Whether a point of the screen is on it, within the region it is cut to.</summary>
    public bool IsAt(Point at) => new Rect(0, 0, Bounds.Width, Bounds.Height).Offset(Corner.X, Corner.Y).Holds(at)
        && (Parent is null ? !SeenThrough.IsClearAt(this, at.X - Corner.X, at.Y - Corner.Y) : Shape?.Contains(at.X - Corner.X, at.Y - Corner.Y) != false);

    public bool Has(uint style) => (Style & style) == style;

    public bool HasExtended(uint style) => (ExtendedStyle & style) == style;

    public bool IsUnder(Window other)
    {
        for (Window? at = Parent; at is not null; at = at.Parent)
        {
            if (at == other)
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>A scroll bar's range, page and place (SCROLLINFO).</summary>
internal sealed class ScrollBar
{
    public int Least { get; set; }
    public int Most { get; set; } = 100;
    public int Page { get; set; }
    public int Position { get; set; }
    public bool Disabled { get; set; }

    /// <summary>Where a person has its thumb now, which its window may not have followed yet; none while nobody drags it.</summary>
    public int? Dragged { get; set; }

    /// <summary>How many places there are from its least to its most, which may be more than 32 bits count.</summary>
    public long Span => (long)Most - Least + 1;

    /// <summary>The last place it scrolls to: its most less all of its page but one.</summary>
    public int Last => Math.Max(Least, Most - Math.Max(Page - 1, 0));
}
