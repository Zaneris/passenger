namespace Passenger.Win32;

/// <summary>A scroll bar that is a window of its own.</summary>
internal sealed unsafe class ScrollBarControl(Window window) : SystemControl(window)
{
    /// <summary>One that goes down (SBS_VERT).</summary>
    private const uint Upright = 1;

    /// <summary>With no range until its program gives it one, where a window's own has a hundred.</summary>
    public ScrollBar Bar { get; } = new() { Most = 0 };

    protected override bool TakesKeys => false;

    public static bool IsUpright(Window window) => window.Has(Upright);

    protected override nint? Answer(uint message, nint w, nint l)
    {
        const int Control = 2;
        const uint AsksPosition = 4;
        switch (message)
        {
            case Wm.LeftButtonDown or Wm.LeftButtonDoubleClick:
                Point corner = Window.ClientCorner;
                BarPress.Take(Window, Bar, Window.Has(Upright), () => Client.Offset(Window.ClientCorner.X, Window.ClientCorner.Y), Window.Parent ?? Window, Window.Handle, new Point(corner.X + (short)l, corner.Y + (short)(l >> 16)));
                return 0;
            case Wm.ContextMenu when (int)l != -1:
                BarPress.Offer(Window, Bar, Window.Has(Upright), Client.Offset(Window.ClientCorner.X, Window.ClientCorner.Y), Window.Parent ?? Window, Window.Handle, new Point((short)l, (short)(l >> 16)));
                return 0;
            case Common.BarGetPos:
                return Bar.Position;
            case Common.BarSetPos:
                Scrolling place = new() { Asked = AsksPosition, Position = (int)w };
                return SystemCalls.SetScrollInfo(Window.Handle, Control, &place, (int)l);
            case Common.BarGetRange:
                (*(int*)w, *(int*)l) = (Bar.Least, Bar.Most);
                return WindowKeeper.Pair(Bar.Least, Bar.Most);
            case Common.BarSetRange or Common.BarSetRangeDrawn:
                _ = SystemCalls.SetScrollRange(Window.Handle, Control, (int)w, (int)l, message == Common.BarSetRangeDrawn ? 1 : 0);
                return Bar.Position;
            case Common.BarSetInfo:
                return SystemCalls.SetScrollInfo(Window.Handle, Control, (Scrolling*)l, (int)w);
            case Common.BarGetInfo:
                return SystemCalls.GetScrollInfo(Window.Handle, Control, (Scrolling*)l);
            default:
                return null;
        }
    }

    protected override void Draw(DeviceContext context)
    {
        Bar.Disabled = !Window.IsEnabled;
        context.Draw(canvas => Frames.DrawBar(canvas, Bar, Client, Window.Has(Upright), Window.HasDarkTheme));
    }

    /// <summary>Draws it again, its range or its place set.</summary>
    public void Set() => Repaint();
}
