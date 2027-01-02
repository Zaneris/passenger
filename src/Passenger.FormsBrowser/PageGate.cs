using Passenger.Win32;

namespace Passenger.FormsBrowser;

/// <summary>Whether a page may go where it asks to: the web view waits for the program's word on a thread of its own, and no longer than a moment.</summary>
/// <param name="thread">The program's thread, which is asked.</param>
internal sealed class PageGate(int thread)
{
    /// <summary>The pages the program was asked about already, by where they go: the web view asks of each once more as it starts, and of one the next took the place of it may never ask.</summary>
    private readonly Queue<Uri> allowed = new();

    public Uri Allowed
    {
        set
        {
            const int Most = 2;
            lock (allowed)
            {
                while (allowed.Count >= Most)
                {
                    allowed.Dequeue();
                }
                allowed.Enqueue(value);
            }
        }
    }

    /// <summary>Whether it is one of them, which it is for this once; those before it are asked about no more.</summary>
    private bool IsAllowed(Uri to)
    {
        lock (allowed)
        {
            bool isOne = allowed.Contains(to);
            while (isOne && allowed.Dequeue() != to)
            {
            }
            return isOne;
        }
    }

    /// <param name="asks">Asks the program, on its thread.</param>
    /// <param name="goes">Sends the page there after all, for a program whose yes came when nobody waited for it any more.</param>
    public bool MayGo(Uri to, bool isNew, Func<bool> asks, Action goes)
    {
        if (!isNew && IsAllowed(to))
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
                Allowed = to;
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
