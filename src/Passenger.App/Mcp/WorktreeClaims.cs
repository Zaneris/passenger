using System.Diagnostics;
using System.Globalization;
using System.Text;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>The Passengers that answer agents about other worktrees now (<see cref="WorktreePassengers"/>), whichever
/// agent's they are, each claimed in a file of the sockets' folder (<see cref="McpHost.OwnSocketFolder"/>) by the process
/// that starts it, before it does: so as many run on the machine as it has room for, one at rest is asked to make room, an
/// update knows what runs from the app goes with an agent's Passenger or relay, and a worktree the person removes is let go.
/// A file is named for the process that wrote it, and says nothing once that has ended. Any thread.</summary>
internal sealed class WorktreeClaims : IDisposable
{
    private const string Extension = ".worktree";

    /// <summary>The extension of a file that says a worktree is being removed, which nothing is started on meanwhile.</summary>
    private const string RemovingExtension = ".removing";

    /// <summary>The extension of a file beside a claim's that asks who claimed it to make room for another agent's.</summary>
    private const string AskedExtension = ".asked";

    /// <summary>How far apart two processes read the start of a third at most: Linux gives it from a boot each reads anew.</summary>
    private static readonly TimeSpan StartsAlike = TimeSpan.FromSeconds(1);

    private static int numbered;

    private readonly Lock saying = new();
    private readonly string worktree;

    /// <summary>When it was claimed, by the machine's one clock (<see cref="Stopwatch"/>), which puts all claims in one order.</summary>
    private readonly long claimed = Stopwatch.GetTimestamp();

    private int child;
    private long childStarted;
    private long unusedSince;
    private bool disposed;

    private WorktreeClaims(string file, string worktree)
    {
        FilePath = file;
        this.worktree = worktree;
    }

    /// <summary>Its file, which names it to every process.</summary>
    public string FilePath { get; }

    /// <summary>One that runs, or is about to: its file, when it was claimed, its process (0 before that has started, or once
    /// it has ended), how long it has gone with no call (null while one is under way) and its worktree.</summary>
    internal sealed record Claimed(string File, long At, int ProcessId, TimeSpan? Unused, string Worktree);

    /// <summary>A claim to answer about a worktree, or, where <paramref name="most"/> were claimed before it, none and those.
    /// Throws where the folder takes no file.</summary>
    public static (WorktreeClaims? Taken, IReadOnlyList<Claimed> Running) Take(string worktree, int most)
    {
        WorktreeClaims claim = new(Named(Extension), worktree);
        claim.Say();
        // Those claimed before it alone, so of two made at once one stays.
        Claimed[] running = [.. All().Where(each => each.At < claim.claimed || each.At == claim.claimed && string.CompareOrdinal(each.File, claim.FilePath) < 0)];
        if (running.Length < most)
        {
            return (claim, running);
        }
        claim.Dispose();
        return (null, running);
    }

    /// <summary>Says the Passenger claimed has started, as this process.</summary>
    public void Started(Process process)
    {
        long began;
        try
        {
            began = process.StartTime.ToUniversalTime().Ticks;
        }
        catch (Exception gone) when (gone is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return;
        }
        lock (saying)
        {
            (child, childStarted) = (process.Id, began);
            Say();
        }
    }

    /// <summary>Says since when it has gone with no call (a <see cref="Stopwatch"/>'s moment), 0 while one is under way.</summary>
    public void Used(long since)
    {
        lock (saying)
        {
            if (since != unusedSince)
            {
                unusedSince = since;
                Say();
            }
        }
    }

    /// <summary>Whether another agent's Passenger or relay asks for its room (<see cref="Ask"/>).</summary>
    public bool Asked => File.Exists(AskedOf(FilePath));

    /// <summary>Asks who claimed one to let it go for another agent's, where it is still at rest as they look; they answer by
    /// ending it, its file going, or by taking the question away (<see cref="Keep"/>).</summary>
    public static void Ask(Claimed one) => AtomicFile.Write(AskedOf(one.File), []);

    /// <summary>Whether one is still asked for its room.</summary>
    public static bool IsAsked(Claimed one) => File.Exists(AskedOf(one.File));

    /// <summary>The question for a claim's room taken away: it is in use, or nobody waits for it any more.</summary>
    public static void Keep(string file) => Remove(AskedOf(file));

    /// <summary>Every claim whose process still runs, and started before it was written (a dead one's id taken again).</summary>
    public static IReadOnlyList<Claimed> All() => [.. Files(Extension).Select(each =>
        each.Said.Split('\n', 5) is [{ } at, { } id, { } began, { } since, { } worktree] && Number(at) is long claimed && Number(id) is long child && Number(began) is long started
            && Number(since) is long unused
            ? new Claimed(each.File, claimed, Is((int)child, started) ? (int)child : 0, unused == 0 ? null : Stopwatch.GetElapsedTime(unused), worktree)
            : null).OfType<Claimed>()];

    /// <summary>Whether a process is one of them: it ends with the agent's Passenger or relay that claimed it.</summary>
    public static bool Holds(int processId) => All().Any(each => each.ProcessId == processId);

    /// <summary>Whether the person removes a worktree now.</summary>
    public static bool IsRemoving(string worktree) => Files(RemovingExtension).Any(each => PathNames.Same(each.Said, worktree));

    /// <summary>A worktree the person removes let go: nothing is started on it until what this gives is disposed, and each
    /// Passenger that answers about it ends now, with all it started. Off the window's thread.</summary>
    public static async Task<IDisposable> RemovingAsync(string worktree)
    {
        string file = Named(RemovingExtension);
        AtomicFile.Write(file, Encoding.UTF8.GetBytes(worktree));
        // Said first, so one claimed before is found here, and one after finds this.
        foreach (Claimed each in All().Where(each => each.ProcessId > 0 && PathNames.Same(each.Worktree, worktree)))
        {
            try
            {
                using Process answering = Process.GetProcessById(each.ProcessId);
                IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"Agents: Passenger {each.ProcessId}, which answered about the worktree {worktree}, ends, as the person removes it"));
                ChildProcesses.Kill(answering);
                await answering.WaitForExitAsync().EndedWithin(TimeSpan.FromSeconds(5));
            }
            catch (Exception gone) when (gone is ArgumentException or InvalidOperationException)
            {
                // It ended meanwhile.
            }
        }
        return new Removing(file);
    }

    private sealed class Removing(string file) : IDisposable
    {
        public void Dispose() => Remove(file);
    }

    public void Dispose()
    {
        lock (saying)
        {
            disposed = true;
            Remove(FilePath);
            Remove(AskedOf(FilePath));
        }
    }

    private static string AskedOf(string file) => Path.ChangeExtension(file, AskedExtension);

    private static string Named(string extension) =>
        Path.Combine(McpHost.OwnSocketFolder(), string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}-{Interlocked.Increment(ref numbered)}{extension}"));

    /// <summary>Its file written as it stands, unless it was let go. Under <see cref="saying"/>, but as it is made.</summary>
    private void Say()
    {
        if (!disposed)
        {
            AtomicFile.Write(FilePath, Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{claimed}\n{child}\n{childStarted}\n{unusedSince}\n{worktree}")));
        }
    }

    private static long? Number(string said) => long.TryParse(said, NumberStyles.None, CultureInfo.InvariantCulture, out long number) ? number : null;

    /// <summary>Whether a process is the one that started at <paramref name="began"/> (UTC ticks), not another given its id since.</summary>
    private static bool Is(int process, long began)
    {
        if (process == 0)
        {
            return false;
        }
        try
        {
            using Process found = Process.GetProcessById(process);
            return (found.StartTime.ToUniversalTime() - new DateTime(began, DateTimeKind.Utc)).Duration() < StartsAlike;
        }
        catch (Exception gone) when (gone is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static IEnumerable<(string File, string Said)> Files(string extension)
    {
        foreach (string file in McpHost.FoundSocketFolder() is { } sockets ? Directory.GetFiles(sockets, "*" + extension) : [])
        {
            (string, string)? read = null;
            try
            {
                if (McpHost.ProcessOf(file) is int owner)
                {
                    string said = File.ReadAllText(file);
                    using Process process = Process.GetProcessById(owner);
                    read = process.StartTime.ToUniversalTime() <= File.GetLastWriteTimeUtc(file) ? (file, said) : null;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException
                or System.ComponentModel.Win32Exception)
            {
                // Let go meanwhile, or its process has ended.
            }
            if (read is { } found)
            {
                yield return found;
            }
        }
    }

    private static void Remove(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Left, it says nothing once this process has ended.
        }
    }
}
