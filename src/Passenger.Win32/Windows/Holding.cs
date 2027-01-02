namespace Passenger.Win32;

/// <summary>How a press ended: the button went up, the mouse went far enough with it to drag something, or another window took the mouse.</summary>
internal enum Held
{
    Up, Dragged, Lost,
}

/// <summary>The mouse's button held on a list view, a tree view or a heading: they wait in a loop of their own until it goes up, as Windows' do, so the going up is
/// told by them and is no message of the window's.</summary>
internal static unsafe class Holding
{
    private const int Far = 4;

    /// <summary>Waits from a press at a point of the screen. What <paramref name="moved"/> does with each move is given it there; without it a move past a few pixels
    /// ends the waiting where something is to be dragged, the button still down.</summary>
    public static Held Wait(Window window, Point press, bool right, bool drags, Action<Point>? moved = null)
    {
        Desk.CaptureBy(window.Handle);
        uint up = right ? Wm.RightButtonUp : Wm.LeftButtonUp;
        while (Desk.Capture == window.Handle && !window.Destroyed)
        {
            Message message;
            if (MessageCalls.PeekMessageW(&message, 0, 0, 0, 1) == 0)
            {
                MessageCalls.WaitMessage();
                continue;
            }
            if (message.Number == Wm.Quit)
            {
                Desk.Mine.Quit((int)message.W);
                break;
            }
            if (message.Number == up)
            {
                Desk.CaptureBy(0);
                return Held.Up;
            }
            if (message.Number is Wm.MouseMove or Wm.NcMouseMove)
            {
                moved?.Invoke(message.At);
                if (drags && (Math.Abs(message.At.X - press.X) > Far || Math.Abs(message.At.Y - press.Y) > Far))
                {
                    Desk.CaptureBy(0);
                    return Held.Dragged;
                }
                continue;
            }
            MessageCalls.TranslateMessage(&message);
            MessageCalls.DispatchMessageW(&message);
        }
        if (Desk.Capture == window.Handle)
        {
            Desk.CaptureBy(0);
        }
        return Held.Lost;
    }
}
