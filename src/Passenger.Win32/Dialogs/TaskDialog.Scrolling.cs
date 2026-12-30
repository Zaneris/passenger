namespace Passenger.Win32;

/// <summary>A dialog of tasks with more in it than the screen is high, as with a long report behind its details: it is as high as the screen, and a bar at its right scrolls all of
/// it, its buttons too.</summary>
internal sealed unsafe partial class TaskDialog
{
    private const int BarWidth = 17, LineHeight = 16;

    private const uint IsUpright = 1;

    private Window? scroller;
    private bool isCut;
    private int scrolled;

    private Size ClientSize => isCut ? new Size(layout.Size.Width + BarWidth, Roof) : layout.Size;

    private Rect Work => Screen.All[Screen.IndexOf((Window.IsVisible ? Window : owner?.Top ?? Window).Bounds)].Work;

    /// <summary>How high its client area may be on its screen.</summary>
    private int Roof
    {
        get
        {
            Rect frame = default;
            WindowCalls.AdjustWindowRectEx(&frame, Window.Style, 0, Window.ExtendedStyle);
            return Work.Height - frame.Height;
        }
    }

    /// <summary>The layout of its page as it is now, beside a bar where it is higher than its screen.</summary>
    private TaskLayout LayOut(int least = 0)
    {
        TaskLayout whole = TaskLayout.Of(page, least);
        isCut = whole.Size.Height > Roof;
        return isCut ? TaskLayout.Of(page, least, beside: BarWidth) : whole;
    }

    /// <summary>Has the bar stand and say how far it is, or takes it away.</summary>
    private void PlaceBar(int height)
    {
        const uint All = 0x17;
        if (!isCut)
        {
            scrolled = 0;
            if (scroller is not null)
            {
                WindowKeeper.Show(scroller, false);
            }
            return;
        }
        scroller ??= Part("ScrollBar", string.Empty, IsUpright, Unnamed);
        int roof = Roof;
        scrolled = Math.Clamp(scrolled, 0, height - roof);
        Scrolling told = new() { Size = (uint)sizeof(Scrolling), Asked = All, Most = height - 1, Page = (uint)roof, Position = scrolled };
        Desk.Send(scroller, Common.BarSetInfo, 1, (nint)(&told));
        WindowKeeper.Put(scroller, 0, new Rect(layout.Size.Width, 0, layout.Size.Width + BarWidth, roof), Passenger.Win32.Place.NoZOrder | Passenger.Win32.Place.NoActivate);
        WindowKeeper.Show(scroller, true);
    }

    private void ScrollTo(int place)
    {
        int to = isCut ? Math.Clamp(place, 0, layout.Size.Height - Roof) : 0;
        if (to != scrolled)
        {
            scrolled = to;
            Place(layout);
        }
    }

    private void ScrollBy(int what, int where)
    {
        const int Notches = 3;
        int page = Roof - LineHeight;
        ScrollTo(what switch
        {
            0 => scrolled - (Notches * LineHeight), 1 => scrolled + (Notches * LineHeight), 2 => scrolled - page, 3 => scrolled + page, 4 or 5 => (scroller?.State as ScrollBarControl)?.Bar.Dragged ?? where, 6 => 0, 7 => int.MaxValue,
            _ => scrolled,
        });
    }

    private void Turn(int by)
    {
        const int Notch = 120, Lines = 3;
        ScrollTo(scrolled - (by * Lines * LineHeight / Notch));
    }

    /// <summary>Has a part the keys go to be in sight.</summary>
    public void Show(Window part)
    {
        if (isCut)
        {
            int over = part.Bounds.Top - TaskLayout.Edge, under = part.Bounds.Bottom + TaskLayout.Edge - Roof;
            ScrollTo(over < 0 ? scrolled + over : under > 0 ? scrolled + under : scrolled);
        }
    }
}
