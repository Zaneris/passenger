using Passenger.Packages;
using Passenger.Roslyn.Extension;

namespace Passenger.App.Workspace;

/// <summary>One restore of a folder's projects at a time, whoever asks (#3849): Passenger's builds, its package changes and the
/// C# language server, which restores what it loads. NuGet writes a project's files in obj/ with nothing to keep a second
/// restore out, and one of the two fails. Asked on any thread, in the order they came.</summary>
public sealed class RestoreTurns
{
    private readonly SemaphoreSlim turn = new(1, 1);
    private int waiting;
    private readonly CancellationTokenSource ending = new();

    /// <summary>Canceled once the folder is let go of, for a restore nothing else waits for.</summary>
    public CancellationToken Ended => ending.Token;

    /// <summary>Whether the projects wait for the restore made before they are first built (<see cref="FirstRestore"/>).</summary>
    public bool Opening
    {
        get => Volatile.Read(ref opening);
        set
        {
            Volatile.Write(ref opening, value);
            OpeningChanged?.Invoke();
        }
    }

    private bool opening;

    /// <summary>The feed a restore left out the look for known vulnerabilities for, as it couldn't be reached; null once that is made up for
    /// (<see cref="Packages.UncheckedPackages"/>). On any thread.</summary>
    public string? Unchecked
    {
        get => Volatile.Read(ref left);
        set
        {
            if (Interlocked.Exchange(ref left, value) != value)
            {
                UncheckedChanged?.Invoke();
            }
        }
    }

    private string? left;

    /// <summary><see cref="Unchecked"/> changed, on any thread.</summary>
    public event Action? UncheckedChanged;

    /// <summary><see cref="Opening"/> changed, on any thread.</summary>
    public event Action? OpeningChanged;

    /// <summary>The folder is let go of: a restore made for its opening ends.</summary>
    public void End() => ending.Cancel();

    /// <summary>The server's turn, given what it is told of the feeds as they can be reached now.</summary>
    public async Task<RestoreTurn> ReachedAsync(RestoreTurn turn, string root)
    {
        FeedsReached reached = await FeedReach.OfAsync(root, Ended).ConfigureAwait(false);
        if (reached is { Away: true, Unchecked: { } feed })
        {
            Unchecked = feed;
        }
        return turn with { Away = reached.Away, Unchecked = reached.Unchecked is not null };
    }

    /// <summary>How many wait for the one restoring now.</summary>
    public int Waiting => Volatile.Read(ref waiting);

    /// <summary>Whether somebody restores now.</summary>
    public bool IsTaken => turn.CurrentCount == 0;

    /// <summary>The turn, once whoever has it lets go: the caller's until it is disposed, by any thread, as its restore has
    /// ended or never began.</summary>
    /// <param name="waits">Told once where it has to wait.</param>
    public async Task<IDisposable> TakeAsync(Action? waits, CancellationToken cancel)
    {
        Task mine = turn.WaitAsync(cancel);
        if (!mine.IsCompleted)
        {
            Interlocked.Increment(ref waiting);
            try
            {
                waits?.Invoke();
                await mine;
            }
            finally
            {
                Interlocked.Decrement(ref waiting);
            }
        }
        else
        {
            await mine;
        }
        return new Turn(turn);
    }

    private sealed class Turn(SemaphoreSlim turn) : IDisposable
    {
        private SemaphoreSlim? held = turn;

        public void Dispose() => Interlocked.Exchange(ref held, null)?.Release();
    }
}
