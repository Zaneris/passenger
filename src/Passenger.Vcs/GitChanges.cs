using System.Collections.Concurrent;
using System.Diagnostics;
using Passenger.Core;

namespace Passenger.Vcs;

/// <summary>Passenger's gits that change a repository while they run, each holding a lock of its (index.lock, a ref's): asked
/// to end before Passenger's process goes (<see cref="EndAsync"/>), as killed with it they would leave the lock behind, over
/// which no git runs until somebody deletes it.</summary>
public static class GitChanges
{
    /// <summary>git's commands that take a lock.</summary>
    private static readonly HashSet<string> Locking = new(StringComparer.Ordinal)
    {
        "add", "am", "apply", "branch", "checkout", "checkout-index", "cherry-pick", "clean", "commit", "config", "fetch", "merge", "mv", "pull", "read-tree", "rebase",
        "remote", "reset", "restore", "revert", "rm", "stash", "submodule", "switch", "tag", "update-index", "update-ref", "worktree",
    };

    /// <summary>How long one is left to end by itself, as one whose question was refused does, before it is asked.</summary>
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(1);

    private static readonly ConcurrentDictionary<Process, (ProcessStartInfo Start, Task Ended)> Running = new();

    /// <summary>The working trees where no change starts any more, as those there are being ended.</summary>
    private static readonly ConcurrentDictionary<string, bool> Ending = new(PathNames.Comparer);

    /// <summary>How many gits are about to start, each past the question whether it may.</summary>
    private static int starting;

    internal static bool Locks(string command) => Locking.Contains(command);

    /// <summary>Begins the start of a git that holds a lock, until what this gives is disposed; null where none starts any more, an
    /// operation's next git among them, which would outlive the ones ended.</summary>
    internal static IDisposable? Starts(string tree)
    {
        Interlocked.Increment(ref starting);
        Started start = new();
        if (!Ending.ContainsKey(tree))
        {
            return start;
        }
        start.Dispose();
        return null;
    }

    private sealed class Started : IDisposable
    {
        private int done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref done, 1) == 0)
            {
                Interlocked.Decrement(ref starting);
            }
        }
    }

    /// <summary>A working tree opened, where changes start again.</summary>
    internal static void Opened(string tree) => Ending.TryRemove(tree, out _);

    /// <summary>A git started that holds a lock, made askable (<see cref="ChildProcesses.TakesAsking"/>).</summary>
    internal static void Runs(Process process, ProcessStartInfo start)
    {
        Running[process] = (start, EndedAsync());

        async Task EndedAsync()
        {
            await process.WaitForExitAsync().Ended();
            Running.TryRemove(process, out _);
        }
    }

    /// <summary>Has each git that changes a repository now end, and none start in <paramref name="trees"/>: by itself, else asked as Ctrl+C does, on which it takes its locks
    /// away, done once all have, or at <paramref name="limit"/> killed those still there. Windows has no asking that git hears
    /// as such, so there it is killed, and an index.lock that is surely its own taken away (<see cref="GitLock"/>).</summary>
    public static Task EndAsync(IEnumerable<string> trees, TimeSpan limit)
    {
        foreach (string tree in trees)
        {
            Ending[tree] = true;
        }
        if (Running.IsEmpty && Volatile.Read(ref starting) == 0)
        {
            return Task.CompletedTask;
        }
        // Not held, and off the caller's thread, whose loop may stop before git ends: nothing it does is drawn.
        return BackgroundWork.Unheld(async () =>
        {
            Deadline limited = Deadline.In(limit);
            while (Volatile.Read(ref starting) > 0 && !limited.Passed)
            {
                await Task.Delay(10);
            }
            await Task.WhenAll(Running.ToArray().Select(g => EndingAsync(g.Key, g.Value.Start, g.Value.Ended, limit)));
        });
    }

    private static async Task EndingAsync(Process git, ProcessStartInfo start, Task ended, TimeSpan limit)
    {
        if (OperatingSystem.IsWindows())
        {
            GitLock? held = GitLock.Of(start.WorkingDirectory);
            held?.Look(git);
            if (!await EndsWithinAsync(limit))
            {
                // With no Git folder to be found there is no lock to tell of.
                if (held is null || !held.TakenAwayAfter(git))
                {
                    ChildProcesses.Kill(git);
                }
            }
            return;
        }
        if (!await EndsWithinAsync(Grace) && !(ChildProcesses.AskToEnd(git, start) && await EndsWithinAsync(limit - Grace)))
        {
            ChildProcesses.Kill(git);
        }

        async Task<bool> EndsWithinAsync(TimeSpan time)
        {
            await Task.WhenAny(ended, Task.Delay(time));
            return ended.IsCompleted;
        }
    }
}
