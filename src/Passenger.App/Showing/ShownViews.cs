using Passenger.Core;

namespace Passenger.App.Showing;

/// <summary>The views a window draws apart from what it shows, for whoever asks by a file (<see cref="IShownView"/>): one at
/// a time, the last kept a while with its program, so the next look at it after a change comes at once; let go of as another
/// is asked, as a build begins, which writes what it runs on, and as the folder or the window goes. A UI-thread object.</summary>
internal sealed class ShownViews : IDisposable
{
    /// <summary>How long the last view's program is kept with nobody asking.</summary>
    private static readonly TimeSpan Kept = TimeSpan.FromMinutes(2);

    /// <summary>Who draws now; the next waits.</summary>
    private readonly SemaphoreSlim turn = new(1, 1);

    private (object Key, IShownView View, IDisposable Hold)? last;

    /// <summary>Ends a drawing under way as its view is let go of.</summary>
    private CancellationTokenSource? drawing;

    /// <summary>Ends the wait for nobody asking, as somebody does.</summary>
    private CancellationTokenSource? idle;

    /// <summary>A view drawn as it stands now: the last one where it is the one asked for (<paramref name="key"/>), else
    /// one made, with what holds its file open while it is kept.</summary>
    public Task<ShownPicture> DrawAsync(object key, Func<(IShownView View, IDisposable Hold)> make, CancellationToken cancel) =>
        UseAsync(key, make, (view, ending) => view.DrawAsync(ending), cancel);

    /// <summary>As <see cref="DrawAsync"/>, what is done with the view said by <paramref name="use"/>.</summary>
    public async Task<ShownPicture> UseAsync(object key, Func<(IShownView View, IDisposable Hold)> make, Func<IShownView, CancellationToken, Task<ShownPicture>> use, CancellationToken cancel)
    {
        UiThread.Check();
        await turn.WaitAsync(cancel);
        try
        {
            idle?.Cancel();
            if (last is not { } kept || !kept.Key.Equals(key))
            {
                LetGo();
                (IShownView made, IDisposable hold) = make();
                kept = (key, made, hold);
                last = kept;
            }
            using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            drawing = ending;
            bool drawn = false;
            try
            {
                ShownPicture picture = await use(kept.View, ending.Token);
                drawn = true;
                return picture;
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
                throw Ended();
            }
            finally
            {
                drawing = null;
                if (!drawn)
                {
                    // Its program may have died on the page as it stood, so the next look starts one of its own.
                    LetGo();
                }
            }
        }
        finally
        {
            LetGoLater();
            turn.Release();
        }
    }

    /// <summary>Why the refusals here are written in English alone.</summary>
    internal const string AgentsWords = "an agent alone asks for a view drawn apart and reads why it was not";

    [VerbatimWords(AgentsWords)]
    private static InvalidOperationException Ended() => new("A build began, the folder was closed or its trust changed while it was drawn: ask again");

    /// <summary>App.xaml, which has nothing of its own to draw.</summary>
    [VerbatimWords(AgentsWords)]
    internal static InvalidOperationException OfTheApplication(string name) => new($"{name} defines the application: its resources are what its pages are drawn with, so name one of them");

    /// <summary>A page no previewer can draw, as its framework draws one only in its running app (WinUI).</summary>
    [VerbatimWords(AgentsWords)]
    internal static InvalidOperationException OnlyRunning(string name) =>
        new($"{name} is drawn only inside its running app: {Mcp.McpTools.RunStart} runs it, then {Mcp.McpTools.UiShow} without path shows its window");

    /// <summary>A view whose program did not answer in time, with the last it said.</summary>
    [VerbatimWords(AgentsWords)]
    internal static TimeoutException Late(string name, TimeSpan limit, Words status) => new($"{name} was not drawn in {Durations.Said(limit)}: {status.English}");

    /// <summary>Lets the last view's program go, a drawing under way ending with it.</summary>
    public void LetGo()
    {
        UiThread.Check();
        drawing?.Cancel();
        if (last is not var (_, view, hold))
        {
            return;
        }
        last = null;
        view.Dispose();
        hold.Dispose();
    }

    private void LetGoLater()
    {
        CancellationTokenSource waiting = idle = new();
        // Apart from the call that asked, whose files and window its flow would carry along, and held by nothing that waits for the window's work.
        using (ExecutionContext.SuppressFlow())
        {
            IdeErrors.Observe(BackgroundWork.Unheld(async () =>
            {
                try
                {
                    await Task.Delay(Kept, waiting.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                UiThread.Post(() =>
                {
                    if (!waiting.IsCancellationRequested)
                    {
                        LetGo();
                    }
                });
            }));
        }
    }

    public void Dispose()
    {
        idle?.Cancel();
        LetGo();
    }

    /// <summary>Waits until something holds or the time is up, looked at again as what can change it says so: the caller
    /// reads the condition again.</summary>
    public static async Task Until(Func<bool> condition, TimeSpan limit, CancellationToken cancel, Action<EventHandler> hear, Action<EventHandler> unhear)
    {
        if (condition())
        {
            return;
        }
        TaskCompletionSource held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler look = (_, _) =>
        {
            if (condition())
            {
                held.TrySetResult();
            }
        };
        hear(look);
        try
        {
            look(null, EventArgs.Empty);
            await held.Task.WaitAsync(limit, cancel);
        }
        catch (TimeoutException)
        {
            // The caller says what never came.
        }
        finally
        {
            unhear(look);
        }
    }
}
