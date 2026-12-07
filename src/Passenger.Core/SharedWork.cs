using System.Runtime.CompilerServices;

namespace Passenger.Core;

/// <summary>Work asked for by key from any thread (a download), begun once however many ask at once: an ask takes the key's
/// task under way, or one that ended and still stands, and only where there is neither is the work begun anew, on the
/// thread pool through <see cref="BackgroundWork"/>: held, its end landing on its first asker's thread, or <c>unheld</c>
/// where that thread may never run again (asks from any window's), the caller saying why. An ask that stops waiting (its
/// own <c>WaitAsync</c>) never ends the task or lets go of it, and a fault no ask waits for any more is no one's to hear:
/// each ask hears it through its own wait. Without <c>stands</c> a task is let go once it ended; an ask <c>anew</c> begins
/// the work again whatever the key holds, the asks after it taking that one.</summary>
public sealed class SharedWork<TKey, T>(Func<Task<T>, bool>? stands = null, IEqualityComparer<TKey>? comparer = null, bool unheld = false)
    where TKey : notnull
{
    private readonly Dictionary<TKey, Task<T>> tasks = new(comparer);

    /// <summary>The key's task under way, else the one that ended and stands, else <paramref name="work"/> begun now; begun
    /// now whatever the key holds where <paramref name="anew"/>, as what the work reads has changed since the one held began.</summary>
    public Task<T> Take(TKey key, Func<Task<T>> work, bool anew = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        lock (tasks)
        {
            if (!anew && tasks.TryGetValue(key, out Task<T>? held) && (!held.IsCompleted || stands?.Invoke(held) == true))
            {
                return held;
            }
            Task<T>? begun = null;
            Func<Task<T>> body = stands is null ? () => LetGoAsync(key, work, () => begun) : work;
            begun = tasks[key] = unheld ? BackgroundWork.Unheld(body) : BackgroundWork.Run(body, file: file, line: line);
            UnawaitedWork.Dismiss(begun);
            return begun;
        }
    }

    /// <summary>Lets go of every key's task, under way or ended, so the next ask of each begins its work anew; an ask
    /// already given one keeps it.</summary>
    public void Forget()
    {
        lock (tasks)
        {
            tasks.Clear();
        }
    }

    /// <summary>The work, its task let go once it ended: its end takes the lock only after <see cref="Take"/> stored it.</summary>
    private async Task<T> LetGoAsync(TKey key, Func<Task<T>> work, Func<Task<T>?> begun)
    {
        try
        {
            return await work();
        }
        finally
        {
            lock (tasks)
            {
                if (tasks.TryGetValue(key, out Task<T>? held) && held == begun())
                {
                    tasks.Remove(key);
                }
            }
        }
    }
}
