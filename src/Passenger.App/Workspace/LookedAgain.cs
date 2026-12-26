using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Workspace;

/// <summary>Something the folder's projects and the disk say together, looked at again off the window's thread a moment
/// after what may change it. A window's-thread object.</summary>
/// <typeparam name="T">What a look finds, each item once.</typeparam>
public abstract class LookedAgain<T>
{
    /// <summary>How long a look waits for more of what set it off (a checkout's many writes) before it reads the disk.</summary>
    private static readonly TimeSpan Settling = TimeSpan.FromMilliseconds(250);

    private readonly Debounce looking;

    /// <summary>Done once the look asked for last has landed; null while none is asked for.</summary>
    private TaskCompletionSource? asked;

    protected LookedAgain() => looking = new Debounce(Settling, LookAsync);

    /// <summary>What was found as last looked at.</summary>
    public IReadOnlyList<T> Now { get; private set; } = [];

    /// <summary><see cref="Now"/> changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Looks again a moment from now, at what the folder's projects and the disk say then.</summary>
    public void LookAgain()
    {
        UiThread.Check();
        asked ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        looking.Restart();
    }

    /// <summary>Done once the look last asked for has landed in <see cref="Now"/>, for an answer that reads it.</summary>
    public Task Looked => asked?.Task ?? Task.CompletedTask;

    /// <summary>Looks: begun on the window's thread, the disk read off it.</summary>
    protected abstract Task<IReadOnlyList<T>> FindAsync();

    /// <summary>Whether two looks found the same.</summary>
    protected abstract bool Same(IReadOnlyList<T> one, IReadOnlyList<T> other);

    /// <summary>Takes what is found now.</summary>
    protected void Take(IReadOnlyList<T> found)
    {
        if (!Same(found, Now))
        {
            Now = found;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task LookAsync()
    {
        Take(await FindAsync());
        // A look asked for meanwhile lands later.
        if (!looking.IsWaiting)
        {
            asked?.TrySetResult();
            asked = null;
        }
    }
}
