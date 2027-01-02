namespace Passenger.Win32;

/// <summary>A wait for an answer from elsewhere, as the system's own dialogs wait: the thread's messages are handled meanwhile, and the
/// window the question stands over takes nothing.</summary>
internal static unsafe class Modal
{
    /// <summary>The answer <paramref name="begin"/> gives, on any thread, once it is given the window it is asked over; null where the wait
    /// ended before, by a quit, which is left for the program's own loop, or as <paramref name="ends"/> says. That window takes nothing meanwhile, unless
    /// it is to take input all the same.</summary>
    public static T? Until<T>(nint owner, Action<nint, Action<T>> begin, Func<bool>? ends = null, bool takesInput = false) where T : class
    {
        T? answer = null;
        MessageQueue mine = Desk.Mine;
        Window? over = takesInput ? null : Desk.Of(owner) ?? Desk.Of(Desk.Active);
        bool wasEnabled = over is { IsEnabled: true };
        if (over is not null)
        {
            WindowCalls.EnableWindow(over.Handle, 0);
        }
        begin(over?.Handle ?? 0, given =>
        {
            Volatile.Write(ref answer, given);
            mine.Wake();
        });
        bool quits = false;
        while (Volatile.Read(ref answer) is null && !quits && ends?.Invoke() != true)
        {
            Message message;
            if (MessageCalls.PeekMessageW(&message, 0, 0, 0, 1) == 0)
            {
                MessageCalls.WaitMessage();
            }
            else if (message.Number == Wm.Quit)
            {
                mine.Quit((int)message.W);
                quits = true;
            }
            else
            {
                MessageCalls.TranslateMessage(&message);
                MessageCalls.DispatchMessageW(&message);
            }
        }
        if (over is not null && wasEnabled)
        {
            WindowCalls.EnableWindow(over.Handle, 1);
            WindowCalls.SetForegroundWindow(over.Handle);
        }
        return Volatile.Read(ref answer);
    }
}
