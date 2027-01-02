namespace Passenger.Win32;

/// <summary>The scroll bars of the window an app's windows stand in, there only while one of them reaches past an edge, and the
/// ways the windows are laid out together.</summary>
internal sealed partial class MdiClient
{
    /// <summary>How many pixels a bar counts as one, and how many of those a press on its arrow goes.</summary>
    private const int Unit = 8, Line = 3;

    private const uint BothBars = Style.HorizontalScroll | Style.VerticalScroll;

    /// <summary>Whether it was made with bars, to be shown where they are needed; and whether they wait to be counted anew.</summary>
    private bool hasBars, barsWait;

    public bool ShowsBars => (Window.Style & BothBars) != 0;

    private void TakeBars()
    {
        hasBars = (Window.Style & BothBars) != 0;
        Window.Style &= ~BothBars;
    }

    /// <summary>A child moved: once all that is under way is done, the bars are counted.</summary>
    public void BarsLater()
    {
        if (hasBars && !barsWait)
        {
            barsWait = true;
            MessageCalls.PostMessageW(Window.Handle, MdiMessage.CountBars, 0, 0);
        }
    }

    private void CountBars()
    {
        barsWait = false;
        Rect whole = Frames.Inner(new Rect(0, 0, Window.Bounds.Width, Window.Bounds.Height), Window.Style & ~BothBars, Window.ExtendedStyle);
        Window[] shown = Desk.Of(large) is null ? [.. Window.Children.Where(child => child.IsVisible)] : [];
        (int left, int top) = (Math.Min(0, shown.Select(child => child.Bounds.Left).DefaultIfEmpty().Min()), Math.Min(0, shown.Select(child => child.Bounds.Top).DefaultIfEmpty().Min()));
        (int right, int foot) = (shown.Select(child => child.Bounds.Right).DefaultIfEmpty().Max(), shown.Select(child => child.Bounds.Bottom).DefaultIfEmpty().Max());
        (bool across, bool down) = (false, false);
        // Twice, as one bar takes room from the other's side.
        for (int i = 0; i < 2; i++)
        {
            across |= left < 0 || right > whole.Width - (down ? Frames.ScrollBar : 0);
            down |= top < 0 || foot > whole.Height - (across ? Frames.ScrollBar : 0);
        }
        Set(Window.Bars[0], across || down, left, right, whole.Width - (down ? Frames.ScrollBar : 0));
        Set(Window.Bars[1], across || down, top, foot, whole.Height - (across ? Frames.ScrollBar : 0));
        uint style = (Window.Style & ~BothBars) | (across ? Style.HorizontalScroll : 0) | (down ? Style.VerticalScroll : 0);
        if (style != Window.Style)
        {
            Window.Style = style;
            WindowKeeper.Reframe(Window);
        }
        Window.FrameWaits |= Window.IsShown && (across || down);

        static void Set(ScrollBar bar, bool shown, int least, int most, int room)
        {
            int page = shown ? Up(room) : 0;
            (bar.Least, bar.Most, bar.Page, bar.Position) = shown ? (-Up(-least), Math.Max(Up(most), page - 1), page, 0) : (0, 0, 0, 0);
        }

        static int Up(int pixels) => (pixels + Unit - 1) / Unit;
    }

    private void Scroll(bool upright, int asked, int place)
    {
        const int LineBack = 0, LineOn = 1, PageBack = 2, PageOn = 3, Placed = 4, ToStart = 6, ToEnd = 7;
        ScrollBar bar = Window.Bars[upright ? 1 : 0];
        if (!ShowsBars)
        {
            return;
        }
        int to = asked switch
        {
            LineBack => bar.Position - Line, LineOn => bar.Position + Line, PageBack => bar.Position - bar.Page, PageOn => bar.Position + bar.Page, Placed => (short)place, ToStart => bar.Least, ToEnd => bar.Last, _ => bar.Position,
        };
        to = Math.Clamp(to, bar.Least, bar.Last);
        int by = (bar.Position - to) * Unit;
        bar.Position = to;
        if (by == 0)
        {
            return;
        }
        Window[] all = [.. Window.Children];
        Array.ForEach(all, child => child.Bounds = child.Bounds.Offset(upright ? 0 : by, upright ? by : 0));
        Painter.Invalidate(Window, children: true, frame: true);
        foreach (Window child in all)
        {
            Desk.Send(child, Wm.Move, 0, WindowKeeper.Pair(child.Bounds.Left + child.Client.Left, child.Bounds.Top + child.Client.Top));
        }
    }

    /// <summary>Lays the children out over each other, a title bar's height apart, or beside each other; the small ones in rows at the foot.</summary>
    private int Arrange(bool beside, uint how)
    {
        if (Desk.Of(large) is { } filling)
        {
            ChildStand.Show(filling, ChildStand.Restored);
        }
        int rows = ChildStand.ArrangeSmall(Window);
        Rect within = new(0, 0, Window.Client.Width, Window.Client.Height - (rows * ChildStand.SmallHeight));
        Window[] all = [.. Window.Children];
        return beside ? Arranging.Tile(all, how, within) : Arranging.Cascade(all, how, within);
    }
}
