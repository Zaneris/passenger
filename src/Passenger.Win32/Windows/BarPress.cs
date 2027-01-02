namespace Passenger.Win32;

/// <summary>A scroll bar's parts along it, as it is drawn and pressed: how long each of its arrows is, the room between them, and in it the thumb, which
/// is not there where it has no room: how long that is and where from the bar's near end.</summary>
internal readonly record struct BarParts(int Arrow, int Room, int Thumb, int At)
{
    /// <summary>The least a thumb is as it is told to a program that asks (GetScrollBarInfo), which is also the least room one is shown in, and dragged in a bar that is a window.
    /// Drawn, and dragged in a window's frame, it is no shorter than an arrow, where there is room.</summary>
    private const int LeastTold = 8;

    public bool HasThumb => Room >= LeastTold;

    /// <summary>None where it has nowhere to go.</summary>
    public static BarParts? Of(ScrollBar held, int length, bool drawn = false)
    {
        long span = held.Span;
        int arrow = Math.Min(Frames.ScrollBar, length / 2), room = length - (2 * arrow);
        if (held.Disabled || held.Page >= span)
        {
            return null;
        }
        int thumb = Math.Max(drawn ? Math.Min(Frames.ScrollBar, room) : LeastTold, Rounded((double)room * held.Page / span));
        return new BarParts(arrow, room, thumb, arrow + Rounded((double)(room - thumb) * ((long)(held.Dragged ?? held.Position) - held.Least) / Math.Max(1, (long)held.Last - held.Least)));

        static int Rounded(double length) => (int)Math.Round(length, MidpointRounding.AwayFromZero);
    }
}

/// <summary>A scroll bar under the mouse's button, its window's own or one that is a window: until the button goes up it holds the mouse, telling
/// the window what is asked of it (WM_HSCROLL, WM_VSCROLL), again and again while an arrow or the way beside the thumb is held.</summary>
internal static unsafe partial class BarPress
{
    private const int LineBack = 0, LineOn = 1, PageBack = 2, PageOn = 3, Placed = 4, Dragged = 5, ToFirst = 6, ToLast = 7, Ends = 8;

    /// <summary>How long until what is held is told again, at first and then each time, in milliseconds.</summary>
    private const int First = 400, Then = 50;

    /// <summary>How far aside of the bar, and past its ends, the mouse may go before a dragged thumb jumps back.</summary>
    private const int Aside = 8 * Frames.ScrollBar, Past = 2 * Frames.ScrollBar;

    /// <summary>Takes a press at a point of the screen. The <paramref name="place"/> is the bar's on the screen, <paramref name="told"/> the window that
    /// is told, with <paramref name="own"/> the bar's own window where it is one.</summary>
    public static void Take(Window window, ScrollBar bar, bool upright, Func<Rect> place, Window told, nint own, Point press)
    {
        int Along(Point at) => upright ? at.Y - place().Top : at.X - place().Left;
        int Length() => upright ? place().Height : place().Width;
        if (BarParts.Of(bar, Length(), drawn: own == 0) is not { } parts)
        {
            return;
        }
        if (PartAt(parts, Along(press), Length()) is not { } pressed)
        {
            return;
        }
        int grip = Along(press) - parts.At, started = bar.Position;
        Desk.CaptureBy(window.Handle);
        MessageQueue mine = Desk.Mine;
        long due = Ticks.Now + First;
        Point at = press;
        Say(pressed, pressed == Dragged ? bar.Position : 0);
        bool ended = false;
        while (!ended && Desk.Capture == window.Handle && !window.Destroyed)
        {
            Message message;
            if (MessageCalls.PeekMessageW(&message, 0, 0, 0, 1) == 0)
            {
                if (pressed == Dragged)
                {
                    MessageCalls.WaitMessage();
                }
                else if (due > Ticks.Now)
                {
                    mine.Wait((int)Math.Max(1, due - Ticks.Now));
                }
                if (pressed != Dragged && Ticks.Now >= due)
                {
                    due = Ticks.Now + Then;
                    if (place().Holds(at) && BarParts.Of(bar, Length(), drawn: own == 0) is { } now && PartAt(now, Along(at), Length()) == pressed)
                    {
                        Say(pressed, 0);
                    }
                }
                continue;
            }
            switch (message.Number)
            {
                case Wm.Quit:
                    mine.Quit((int)message.W);
                    ended = true;
                    break;
                case Wm.MouseMove or Wm.NcMouseMove:
                    at = message.At;
                    if (pressed == Dragged)
                    {
                        Drag();
                    }
                    break;
                case Wm.LeftButtonUp:
                    ended = true;
                    break;
                default:
                    MessageCalls.TranslateMessage(&message);
                    MessageCalls.DispatchMessageW(&message);
                    break;
            }
        }
        if (Desk.Capture == window.Handle)
        {
            Desk.CaptureBy(0);
        }
        if (pressed == Dragged)
        {
            int last = bar.Dragged ?? bar.Position;
            Say(Placed, last);
            bar.Dragged = null;
            Again();
        }
        Say(Ends, 0);

        void Drag()
        {
            Rect whole = place();
            int aside = upright ? Math.Max(whole.Left - at.X, at.X - whole.Right) : Math.Max(whole.Top - at.Y, at.Y - whole.Bottom);
            int free = Math.Max(1, parts.Room - parts.Thumb), along = Math.Clamp(Along(at) - grip - parts.Arrow, 0, free);
            int past = Math.Max(-Along(at), Along(at) - Length());
            int to = aside > Aside || past > Past ? started : (int)(bar.Least + (((along * ((long)bar.Last - bar.Least)) + (free / 2)) / free));
            if (to != (bar.Dragged ?? bar.Position))
            {
                bar.Dragged = to;
                Again();
                Say(Dragged, to);
            }
        }

        void Again() => BarPress.Again(window, own);

        void Say(int what, int where) => Tell(told, upright, own, what, where);
    }

    /// <summary>The bar drawn again, in its window or as a part of the window's frame.</summary>
    private static void Again(Window window, nint own)
    {
        if (own != 0)
        {
            Painter.Invalidate(window);
        }
        else
        {
            window.FrameWaits |= window.IsShown;
        }
    }

    /// <summary>A bar that is a window pressed once on a part of it, as a program does that has it do that part's deed.</summary>
    public static void Once(Window bar, bool upright, int what)
    {
        Tell(bar.Parent ?? bar, upright, bar.Handle, what, 0);
        Tell(bar.Parent ?? bar, upright, bar.Handle, Ends, 0);
    }

    private static void Tell(Window told, bool upright, nint own, int what, int where)
    {
        if (!told.Destroyed)
        {
            Desk.Send(told, upright ? Wm.VerticalScroll : Wm.HorizontalScroll, (nint)(uint)((ushort)what | (where << 16)), own);
        }
    }

    /// <summary>What a press there asks for; nothing between the arrows of one without a thumb.</summary>
    private static int? PartAt(BarParts parts, int along, int length) => along < parts.Arrow ? LineBack : along >= length - parts.Arrow ? LineOn : !parts.HasThumb ? null : along < parts.At ? PageBack : along >= parts.At + parts.Thumb ? PageOn : Dragged;
}
