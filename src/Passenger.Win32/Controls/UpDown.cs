namespace Passenger.Win32;

/// <summary>Two arrows a person steps something by, one over the other or side by side: what they stand by is told of each step, and again and again
/// while one is held.</summary>
internal sealed class UpDown(Window window) : SystemControl(window)
{
    /// <summary>UDS_HORZ: side by side.</summary>
    public const uint AcrossStyle = 0x40;

    /// <summary>How long until an arrow held steps again, at first and then each time, in milliseconds, and the timer's number.</summary>
    private const int First = 400, Then = 50, HoldTimer = 0x7FF3;

    private int? held;

    /// <summary>What a step is told to: 1 for the upper arrow and the right one, -1 for the others.</summary>
    public Action<int>? Steps { get; set; }

    protected override bool TakesKeys => false;

    private bool IsAcross => Window.Has(AcrossStyle);

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.LeftButtonDown or Wm.LeftButtonDoubleClick when Window.IsEnabled:
                held = IsAcross ? ((short)l < Client.Width / 2 ? -1 : 1) : (short)(l >> 16) < Client.Height / 2 ? 1 : -1;
                Desk.CaptureBy(Window.Handle);
                Desk.Mine.Start(Window.Handle, HoldTimer, First, 0);
                Repaint();
                Steps?.Invoke(held.Value);
                return 0;
            case Wm.Timer when w == HoldTimer && held is { } by:
                Desk.Mine.Start(Window.Handle, HoldTimer, Then, 0);
                Steps?.Invoke(by);
                return 0;
            case Wm.LeftButtonUp when held is not null:
                Desk.CaptureBy(0);
                return 0;
            case Wm.CaptureChanged:
                held = null;
                Desk.Mine.Stop(Window.Handle, HoldTimer);
                Repaint();
                return 0;
            default:
                return null;
        }
    }

    protected override void Draw(DeviceContext context)
    {
        const int Up = 1, Below = 2, Next = 3, Before = 4, Normal = 1, Pressed = 3, Disabled = 4;
        (int wide, int high) = (Client.Width, Client.Height);
        context.Draw(canvas =>
        {
            foreach ((int part, int by, Rect at) in IsAcross
                ? new[] { (Before, -1, new Rect(0, 0, wide / 2, high)), (Next, 1, new Rect(wide / 2, 0, wide, high)) } : [(Up, 1, new Rect(0, 0, wide, (high - 1) / 2)), (Below, -1, new Rect(0, ((high - 1) / 2) + 1, wide, high))])
            {
                PartDrawing.Draw(canvas, "SPIN", part, !Window.IsEnabled ? Disabled : held == by ? Pressed : Normal, at, Window.HasDarkTheme);
            }
        });
    }
}
