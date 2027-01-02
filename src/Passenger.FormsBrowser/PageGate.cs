using Passenger.Win32;

namespace Passenger.FormsBrowser;

/// <summary>Whether a page may go where it asks to: the web view waits for the program's word on a thread of its own, and no longer than a moment.</summary>
/// <param name="thread">The program's thread, which is asked.</param>
internal sealed class PageGate(int thread)
{
    private Uri? allowed;

    /// <summary>A page the program was asked about already, by where it goes: the web view asks of each once more as it starts.</summary>
    public Uri? Allowed { set => allowed = value; }

    /// <param name="asks">Asks the program, on its thread.</param>
    /// <param name="goes">Sends the page there after all, for a program whose yes came when nobody waited for it any more.</param>
    public bool MayGo(Uri to, bool isNew, Func<bool> asks, Action goes)
    {
        if (!isNew && Interlocked.Exchange(ref allowed, null) is { } own && own == to)
        {
            return true;
        }
        const int Asked = 0, Answered = 1, Late = 2;
        TimeSpan most = TimeSpan.FromSeconds(2);
        int stands = Asked;
        bool may = false;
        using ManualResetEventSlim done = new();
        Desk.Queue(thread).Tell(() =>
        {
            bool does = asks();
            may = does;
            if (Interlocked.CompareExchange(ref stands, Answered, Asked) == Asked)
            {
                done.Set();
            }
            else if (does)
            {
                // The web view was kept from it meanwhile: it goes there now, by its address.
                allowed = to;
                goes();
            }
        });
        return done.Wait(most) || Interlocked.CompareExchange(ref stands, Late, Asked) != Asked ? may : false;
    }

    /// <summary>What the program's thread answers in time.</summary>
    public Task<bool> SaysAsync(Func<bool> says)
    {
        TaskCompletionSource<bool> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Desk.Queue(thread).Tell(() => answer.TrySetResult(says()));
        return answer.Task;
    }
}
