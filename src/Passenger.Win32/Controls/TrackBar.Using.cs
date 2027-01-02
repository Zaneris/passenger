namespace Passenger.Win32;

/// <summary>What a person does with a track bar: its keys, its thumb dragged, and a press beside that, which goes a page at a time to the mouse. Its
/// holder is told as by a scroll bar (WM_HSCROLL, WM_VSCROLL), of what was asked and once more as it is let go.</summary>
internal sealed unsafe partial class TrackBar
{
    /// <summary>What its holder is told of (TB_).</summary>
    private const int LineBack = 0, LineOn = 1, PageBack = 2, PageOn = 3, Placed = 4, Dragged = 5, ToTop = 6, ToBottom = 7, Ended = 8;

    /// <summary>How long until a press beside the thumb goes on a page more, at first and then each time, in milliseconds, and the timer's number.</summary>
    private const int First = 400, Then = 50, PageTimer = 0x7FF2;

    /// <summary>Where in the thumb it is held; none while it isn't.</summary>
    private int? grip;

    /// <summary>Which way a press beside the thumb goes, and to where along the channel.</summary>
    private (int By, int To)? pages;

    private int Page => page ?? (int)Math.Max(1, ((long)most - least) / 5);

    private int Along(nint point) => IsUpright ? (short)(point >> 16) : (short)point;

    /// <summary>Whether a point is as far across as the thumb is: beside that, where its ticks stand, a press does nothing.</summary>
    private bool IsInBand(nint point) => (IsUpright ? (short)point : (short)(point >> 16)) is var across && across >= Before && across < Before + ThumbLong;

    private nint? Used(uint message, nint w, nint l)
    {
        const int WantsArrows = 0x1;
        switch (message)
        {
            case Wm.SetFocus or Wm.KillFocus:
                // The line round it shows where the keys are.
                Repaint();
                return 0;
            case Wm.GetDialogCode:
                return WantsArrows;
            case Wm.KeyDown when WhatOf((int)w) is { } what:
                Step(what);
                return 0;
            case Wm.KeyUp when WhatOf((int)w) is not null:
                Say(Ended);
                return 0;
            case Wm.LeftButtonDown or Wm.LeftButtonDoubleClick:
                if (IsInBand(l))
                {
                    Press(l);
                }
                return 0;
            case Wm.MouseMove when grip is { } held:
                if (ValueAt(Along(l) - held) is var value && value != at)
                {
                    Put(value);
                    Say(Dragged, at);
                }
                return 0;
            case Wm.MouseMove when pages is { } going:
                pages = going with { To = Along(l) };
                return 0;
            case Wm.Timer when w == PageTimer:
                Desk.Mine.Start(Window.Handle, PageTimer, Then, 0);
                Go();
                return 0;
            case Wm.LeftButtonUp when grip is not null || pages is not null:
                bool wasHeld = grip is not null;
                Desk.CaptureBy(0);
                if (wasHeld)
                {
                    Say(Placed, at);
                }
                Say(Ended);
                return 0;
            case Wm.CaptureChanged:
                (grip, pages) = (null, null);
                Desk.Mine.Stop(Window.Handle, PageTimer);
                return 0;
            default:
                return null;
        }
    }

    /// <summary>The ways beside its thumb, each a page of it, and that, as the system tells them to a program that asks; one that stands has its least below.</summary>
    public SystemPart[] Parts
    {
        get
        {
            Rect channel = ChannelPlace, thumb = ThumbPlace;
            (int from, int to) = IsUpright ? (thumb.Top, thumb.Bottom) : (thumb.Left, thumb.Right);
            (string back, string on) = IsUpright ? ("up", "down") : ("left", "right");
            return
            [
                new SystemPart(SystemParts.Named("page", back), null, Turned(channel.Left, at > least ? from : channel.Left, channel.Top, channel.Bottom), () => Pressed(PageBack)),
                new SystemPart("Position", null, thumb, null),
                new SystemPart(SystemParts.Named("page", on), null, Turned(at < most ? to : channel.Right, channel.Right, channel.Top, channel.Bottom), () => Pressed(PageOn)),
            ];
        }
    }

    private void Pressed(int what)
    {
        Step(what);
        Say(Ended);
    }

    private static int? WhatOf(int key) => key switch
    {
        VirtualKey.Left or VirtualKey.Up => LineBack, VirtualKey.Right or VirtualKey.Down => LineOn, VirtualKey.PageUp => PageBack, VirtualKey.PageDown => PageOn, VirtualKey.Home => ToTop, VirtualKey.End => ToBottom, _ => null,
    };

    private void Step(int what)
    {
        Put(what switch { LineBack => (long)at - line, LineOn => (long)at + line, PageBack => (long)at - Page, PageOn => (long)at + Page, ToTop => least, _ => most });
        Say(what);
    }

    private void Press(nint point)
    {
        int pressed = Along(point), middle = PlaceOf(at);
        Desk.CaptureBy(Window.Handle);
        if (Math.Abs(pressed - middle) <= ThumbWide / 2)
        {
            grip = pressed - middle;
            return;
        }
        pages = (pressed < middle ? -1 : 1, pressed);
        Desk.Mine.Start(Window.Handle, PageTimer, First, 0);
        Go();
    }

    /// <summary>A page more to where the mouse is, until the thumb is there.</summary>
    private void Go()
    {
        if (pages is var (by, to) && (by < 0 ? to < PlaceOf(at) - (ThumbWide / 2) : to > PlaceOf(at) + (ThumbWide / 2)))
        {
            Step(by < 0 ? PageBack : PageOn);
        }
    }

    /// <summary>The value whose place is nearest.</summary>
    private int ValueAt(int place)
    {
        int first = PlaceOf(least), span = PlaceOf(most) - first;
        return span <= 0 ? least : (int)Math.Clamp(least + Math.Round((place - first) * ((double)most - least) / span, MidpointRounding.AwayFromZero), least, most);
    }

    private void Put(long value)
    {
        at = (int)Math.Clamp(value, least, Math.Max(least, most));
        Repaint();
    }

    private void Say(int what, int where = 0) => Desk.Tell(Window, IsUpright ? Wm.VerticalScroll : Wm.HorizontalScroll, what | (where << 16), Window.Handle);
}
