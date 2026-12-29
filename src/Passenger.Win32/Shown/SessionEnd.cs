namespace Passenger.Win32;

/// <summary>The person's session ends, or whoever runs the program ends it. As Windows does it, each top window is asked whether it may (WM_QUERYENDSESSION), up to the first that says no,
/// and each that was asked is told what came of it (WM_ENDSESSION): a form hears FormClosing for WindowsShutDown by that, and may refuse. What it does of
/// the two messages is Microsoft's own code, the same on Windows. The order is assumed, the front window first, the hidden ones too: it can't be asked of Windows without signing out.</summary>
internal static class SessionEnd
{
    private const nint AsOneLeaves = unchecked((int)0x80000000);

    /// <summary>How long a thread may take to look for a message at all: one that takes longer hangs, and has no say.</summary>
    private static readonly TimeSpan ToAnswer = TimeSpan.FromSeconds(5);

    private static readonly SemaphoreSlim One = new(1);

    /// <summary>Whether every window agrees, each asked on its own thread; as long as a question of the program's to the person is open, nothing yet.</summary>
    /// <param name="agreed">Done once all have said yes, before the first is told: the program goes on from that one, to its end even, while the others are still being told.</param>
    /// <param name="asks">Told, on whichever thread, once the program asks the person itself.</param>
    public static async Task<bool> AskAsync(Action? agreed, Action? asks = null)
    {
        await One.WaitAsync().ConfigureAwait(false);
        try
        {
            List<Window> asked = [];
            bool may = true;
            foreach (IGrouping<int, Window> thread in Desk.Tops.GroupBy(top => top.Thread))
            {
                may = await OnAsync(thread.Key, () => thread.All(top =>
                {
                    asked.Add(top);
                    return top.Destroyed || Desk.Send(top, Wm.QueryEndSession, 0, AsOneLeaves) != 0;
                }), asks).ConfigureAwait(false);
                if (!may)
                {
                    break;
                }
            }
            if (may)
            {
                agreed?.Invoke();
            }
            foreach (IGrouping<int, Window> thread in asked.ToArray().GroupBy(top => top.Thread))
            {
                await OnAsync(thread.Key, () =>
                {
                    Desk.Mine.IsOver = may && Desk.IsEnding;
                    foreach (Window top in thread.Where(top => !top.Destroyed))
                    {
                        Desk.Send(top, Wm.EndSession, may ? 1 : 0, AsOneLeaves);
                    }
                    return true;
                }, null).ConfigureAwait(false);
            }
            return may;
        }
        finally
        {
            One.Release();
        }
    }

    /// <summary>What a thread with windows answers. No, where the program fails as it is asked: what it couldn't save is still there, and it tells the person as of any failure. Yes, where
    /// the thread has begun nothing in time: it hangs, and the person's work in it is lost then. Windows asks the person about it; here nothing is left that could ask, and by a no the
    /// program would stay for good.</summary>
    private static async Task<bool> OnAsync(int thread, Func<bool> says, Action? asks)
    {
        TaskCompletionSource begun = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Desk.Queue(thread).Tell(() =>
        {
            begun.TrySetResult();
            MessageQueue mine = Desk.Mine;
            (Action? before, mine.Asks) = (mine.Asks, asks);
            bool said = false;
            try
            {
                said = says();
            }
            finally
            {
                mine.Asks = before;
                answer.TrySetResult(said);
            }
        });
        return await Task.WhenAny(begun.Task, Task.Delay(ToAnswer)).ConfigureAwait(false) == begun.Task ? await answer.Task.ConfigureAwait(false) : true;
    }
}
