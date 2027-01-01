using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>One change of a window's place, size, order or showing, in the steps the system makes it: asked of the window
/// (WM_WINDOWPOSCHANGING), done, its client area asked for where its size changed (WM_NCCALCSIZE), and told
/// (WM_WINDOWPOSCHANGED). Several made together are each asked, then each done, then each told.</summary>
internal sealed unsafe class Move
{
    private readonly Window window;
    private readonly Rect before;
    private readonly Rect clientBefore;
    private readonly bool shownBefore;
    private Placing asked;
    private bool changes;

    /// <summary>What WM_NCCALCSIZE is given of a window that changes: its new place, its old, its old client area, and the change.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Calculated
    {
        public Rect Now, Before, ClientBefore;
        public Placing* Change;
    }

    public Move(Window window, nint after, Rect place, uint flags)
    {
        this.window = window;
        (before, clientBefore, shownBefore) = (window.Bounds, window.Client, window.IsShown);
        asked = new Placing { Window = window.Handle, After = after, X = Held(place.Left), Y = Held(place.Top), Width = HeldLong(place.Width), Height = HeldLong(place.Height), Flags = flags };
        if (!Asks(Place.NoSendChanging))
        {
            Placing change = asked;
            Desk.Send(window, Wm.WindowPosChanging, 0, (nint)(&change));
            asked = change;
        }
    }

    private bool Asks(uint flag) => (asked.Flags & flag) != 0;

    /// <summary>Where a window may be asked to stand, and how long it may be asked to be: what is past that comes to the nearest, as on Windows. Windows Forms makes a tree as wide as a
    /// number can be while it puts its first nodes in, and nothing may be added to that.</summary>
    public static int Held(int place) => Math.Clamp(place, short.MinValue, short.MaxValue);

    public static int HeldLong(int length) => Math.Clamp(length, 0, ushort.MaxValue);

    public void Make()
    {
        Do();
        if (!Asks(Place.NoActivate) && MdiClient.Of(window) is not null)
        {
            Desk.Send(window, Wm.ChildActivate);
        }
        Tell();
    }

    public void Do()
    {
        (int x, int y) = Asks(Place.NoMove) ? (before.Left, before.Top) : (Held(asked.X), Held(asked.Y));
        (int width, int height) = Asks(Place.NoSize) ? (before.Width, before.Height) : (HeldLong(asked.Width), HeldLong(asked.Height));
        (bool moved, bool sized) = ((x, y) != (before.Left, before.Top), (width, height) != (before.Width, before.Height));
        bool restacked = !Asks(Place.NoZOrder) && Restack();
        bool shows = Asks(Place.ShowWindow) && !window.IsVisible;
        bool hides = Asks(Place.HideWindow) && window.IsVisible;
        changes = moved || sized || restacked || shows || hides || Asks(Place.FrameChanged);
        (asked.X, asked.Y, asked.Width, asked.Height) = (x, y, width, height);
        window.Bounds = new Rect(x, y, x + width, y + height);
        if (sized || Asks(Place.FrameChanged))
        {
            Placing change = asked;
            Calculated given = new() { Now = window.Bounds, Before = before, ClientBefore = clientBefore.Offset(before.Left, before.Top), Change = &change };
            Desk.Send(window, Wm.NcCalcSize, 1, (nint)(&given));
            window.Client = given.Now.Offset(-x, -y);
        }
        window.Style = shows ? window.Style | Style.Visible : hides ? window.Style & ~Style.Visible : window.Style;
        bool clientSized = (clientBefore.Width, clientBefore.Height) != (window.Client.Width, window.Client.Height);
        bool clientMoved = moved || (clientBefore.Left, clientBefore.Top) != (window.Client.Left, window.Client.Top);
        asked.Flags = (asked.Flags & ~(Place.NoSize | Place.NoMove)) | (sized ? 0 : Place.NoSize) | (moved ? 0 : Place.NoMove) | (clientSized ? 0 : Place.NoClientSize) | (clientMoved ? 0 : Place.NoClientMove)
            | (restacked ? 0 : Place.NoZOrder) | (shownBefore || window.IsShown ? 0 : Place.NoRedraw);
        if (changes && !Asks(Place.NoRedraw))
        {
            Repaint(shows, sized, restacked);
        }
        Shown.Follow(window);
    }

    public void Tell()
    {
        if (changes)
        {
            Placing change = asked;
            Desk.Send(window, Wm.WindowPosChanged, 0, (nint)(&change));
        }
    }

    /// <summary>Puts the window in its place among its siblings; whether it moved there.</summary>
    private bool Restack()
    {
        if (window.Parent is null && asked.After is Place.Topmost or Place.NotTopmost)
        {
            window.ExtendedStyle = asked.After == Place.Topmost ? window.ExtendedStyle | ExtendedStyle.Topmost : window.ExtendedStyle & ~ExtendedStyle.Topmost;
        }
        Window[] order = [.. Desk.SiblingsOf(window)];
        if (window.Parent is null && asked.After == Place.Top)
        {
            Desk.Raise(window);
        }
        else
        {
            Desk.Stand(window, asked.After);
        }
        return !order.SequenceEqual(Desk.SiblingsOf(window));
    }

    /// <summary>What shows of the change is painted again: the window, and the part of the one it stands in that it leaves or comes
    /// over, whose ground is erased at once, as a top window's frame and ground are as it is first shown.</summary>
    private void Repaint(bool shows, bool sized, bool restacked)
    {
        Painter.Invalidate(window, children: true, frame: true);
        if (window.Parent is { } holder)
        {
            // What it comes to cover is drawn by the holder too where that is not cut round what it holds.
            bool under = !holder.Has(Style.ClipChildren) && (shows || sized);
            using SKRegion left = new(shownBefore ? before : default(SKRectI));
            left.Op(window.Bounds, under ? SKRegionOperation.Union : window.IsShown ? SKRegionOperation.Difference : SKRegionOperation.Union);
            if (!left.IsEmpty && (shownBefore || under))
            {
                Painter.Invalidate(holder, left, children: true);
                Painter.EraseNow(holder, frame: false);
            }
            if (restacked && shownBefore && MdiClient.Of(window) is not null)
            {
                // One that goes behind others uncovers them.
                foreach (Window over in holder.Children.TakeWhile(each => each != window).Where(each => each.IsVisible).ToArray())
                {
                    Painter.Invalidate(over, children: true, frame: true);
                }
            }
        }
        else if (shows)
        {
            Painter.EraseNow(window, frame: true);
        }
    }
}
