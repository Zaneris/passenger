using Passenger.Win32;

namespace Passenger.FormsBrowser;

/// <summary>On which thread a browser hears of its page: the one that made it. A thread of the pool takes no messages, so what one made there is told of would never come: all those hear of it on a thread
/// that is there for them alone, as COM has one on Windows for what it makes for such a thread.</summary>
internal static class Hearing
{
    private static readonly Lazy<int> Host = new(() =>
    {
        using ManualResetEventSlim begun = new();
        Thread host = new(() =>
        {
            _ = Desk.Mine;
            begun.Set();
            Take();
        })
        { IsBackground = true, Name = "Browsers of the thread pool" };
        host.Start();
        begun.Wait();
        return host.ManagedThreadId;
    });

    /// <summary>The thread that a browser made now hears on.</summary>
    public static int Now => Thread.CurrentThread.IsThreadPoolThread ? Host.Value : Environment.CurrentManagedThreadId;

    private static unsafe void Take()
    {
        Message message;
        while (MessageCalls.GetMessageW(&message, 0, 0, 0) > 0)
        {
            MessageCalls.DispatchMessageW(&message);
        }
    }
}
