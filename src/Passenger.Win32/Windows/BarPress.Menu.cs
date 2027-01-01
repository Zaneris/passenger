namespace Passenger.Win32;

/// <summary>The menu the right button opens on a scroll bar, by which it goes where it was pressed, to either end, and on by a page or a line.</summary>
internal static unsafe partial class BarPress
{
    /// <summary>The items by their numbers on Windows: each but the first is asked for as the bar's own parts ask for it.</summary>
    private const int Here = 0x1004, Codes = 0x1000;

    /// <summary>The bar of its frame a window has at a point of the screen; null where there is none, or the point is none as for the keys (-1).</summary>
    public static bool? OwnAt(Window window, nint point) =>
        (int)point == -1 ? null : Frames.HitAt(window, new Point((short)point, (short)(point >> 16))) switch { Hit.Down => true, Hit.Across => false, _ => null };

    /// <summary>Opens it at the point pressed and has done what is taken of it. One that has nowhere to go has none. What it is given is as <see cref="Take"/> is.</summary>
    public static void Offer(Window window, ScrollBar bar, bool upright, Rect place, Window told, nint own, Point press)
    {
        int length = upright ? place.Height : place.Width, along = upright ? press.Y - place.Top : press.X - place.Left;
        if (BarParts.Of(bar, length, drawn: own == 0) is not { } parts)
        {
            return;
        }
        SystemMenu menu = new();
        menu.Items.AddRange([Item(Here, BoxWords.ScrollHere), Line(), Item(Codes + ToFirst, upright ? BoxWords.ScrollTop : BoxWords.ScrollLeftEdge),
            Item(Codes + ToLast, upright ? BoxWords.ScrollBottom : BoxWords.ScrollRightEdge), Line(), Item(Codes + PageBack, upright ? BoxWords.ScrollPageUp : BoxWords.ScrollPageLeft),
            Item(Codes + PageOn, upright ? BoxWords.ScrollPageDown : BoxWords.ScrollPageRight), Line(), Item(Codes + LineBack, upright ? BoxWords.ScrollUp : BoxWords.ScrollLeft),
            Item(Codes + LineOn, upright ? BoxWords.ScrollDown : BoxWords.ScrollRight)]);
        int taken = WindowMenu.Take(window, menu, press, byKeys: false);
        if (taken == 0 || window.Destroyed)
        {
            return;
        }
        if (taken == Here)
        {
            // As the thumb held and brought there, its middle where it was pressed.
            int free = Math.Max(1, parts.Room - parts.Thumb), from = Math.Clamp(along - parts.Arrow - (parts.Thumb / 2), 0, free);
            int to = (int)(bar.Least + (((from * ((long)bar.Last - bar.Least)) + (free / 2)) / free));
            foreach (int each in new[] { bar.Position, to })
            {
                bar.Dragged = each;
                Tell(told, upright, own, Dragged, each);
            }
            Tell(told, upright, own, Placed, to);
            bar.Dragged = null;
            Again(window, own);
        }
        else
        {
            Tell(told, upright, own, taken - Codes, 0);
        }
        Tell(told, upright, own, Ends, 0);

        static SystemMenu.Item Item(int id, string words) => new(0, id, BoxWords.Of(words));

        static SystemMenu.Item Line() => new(SystemMenu.Line | SystemMenu.Gray | SystemMenu.Off, 0, string.Empty);
    }
}
