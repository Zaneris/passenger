namespace Passenger.Win32;

/// <summary>A scroll bar that is a window of its own.</summary>
internal sealed class ScrollBarControl(Window window) : SystemControl(window)
{
    /// <summary>One that goes down (SBS_VERT).</summary>
    private const uint Upright = 1;

    public ScrollBar Bar { get; } = new();

    protected override nint? Answer(uint message, nint w, nint l) => null;

    protected override void Draw(DeviceContext context)
    {
        Bar.Disabled = !Window.IsEnabled;
        context.Draw(canvas => Frames.DrawBar(canvas, Bar, Client, Window.Has(Upright), Window.HasDarkTheme));
    }

    /// <summary>Draws it again, its range or its place set.</summary>
    public void Set() => Repaint();
}
