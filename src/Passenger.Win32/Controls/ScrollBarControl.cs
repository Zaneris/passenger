namespace Passenger.Win32;

/// <summary>A scroll bar that is a window of its own.</summary>
internal sealed class ScrollBarControl(Window window) : SystemControl(window)
{
    /// <summary>One that goes down (SBS_VERT).</summary>
    private const uint Upright = 1;

    public ScrollBar Bar { get; } = new();

    protected override bool TakesKeys => false;

    public static bool IsUpright(Window window) => window.Has(Upright);

    protected override nint? Answer(uint message, nint w, nint l)
    {
        if (message is not (Wm.LeftButtonDown or Wm.LeftButtonDoubleClick))
        {
            return null;
        }
        Point corner = Window.ClientCorner;
        BarPress.Take(Window, Bar, Window.Has(Upright), () => Client.Offset(Window.ClientCorner.X, Window.ClientCorner.Y), Window.Parent ?? Window, Window.Handle, new Point(corner.X + (short)l, corner.Y + (short)(l >> 16)));
        return 0;
    }

    protected override void Draw(DeviceContext context)
    {
        Bar.Disabled = !Window.IsEnabled;
        context.Draw(canvas => Frames.DrawBar(canvas, Bar, Client, Window.Has(Upright), Window.HasDarkTheme));
    }

    /// <summary>Draws it again, its range or its place set.</summary>
    public void Set() => Repaint();
}
