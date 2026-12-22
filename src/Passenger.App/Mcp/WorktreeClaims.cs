using System.Diagnostics;
using System.Globalization;
using System.Text;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>The Passengers that answer agents about other worktrees now (<see cref="WorktreePassengers"/>), whichever
/// agent's they are, each claimed in a file of the sockets' folder (<see cref="McpHost.OwnSocketFolder"/>) by the process
/// that starts it, before it does: so as many run on the machine as it has room for, an update knows what runs from the app
/// goes with an agent's Passenger or relay, and a worktree the person removes is let go. A file is named for the process
/// that wrote it, and says nothing once that has ended. Any thread.</summary>
internal sealed class WorktreeClaims : IDisposable
{
    private const string Extension = ".worktree";

    /// <summary>The extension of a file that says a worktree is being removed, which nothing is started on meanwhile.</summary>
    private const string RemovingExtension = ".removing";

    private static int numbered;

    private readonly string file;
    private readonly string worktree;

    private WorktreeClaims(string file, string worktree)
    {
        this.file = file;
        this.worktree = worktree;
    }

    /// <summary>One that runs, or is about to: the process that claimed it, its own (0 before it has started) and its worktree.</summary>
    internal sealed record Claimed(string File, DateTime At, int Agent, int ProcessId, string Worktree);

    /// <summary>A claim to answer about a worktree, or, where <paramref name="most"/> were claimed before it, none and the
    /// worktrees those answer about. Throws where the folder takes no file.</summary>
    public static (WorktreeClaims? Taken, IReadOnlyList<string> Running) Take(string worktree, int most)
    {
        WorktreeClaims claim = new(Named(Extension), worktree);
        claim.Say(0);
        // Those claimed before it alone, so of two made at once one stays.
        Claimed[] before = [.. All()];
        DateTime at = before.FirstOrDefault(each => PathNames.Same(each.File, claim.file))?.At ?? DateTime.MaxValue;
        string[] running = [.. before.Where(each => each.At < at || each.At == at && string.CompareOrdinal(each.File, claim.file) < 0).Select(each => each.Worktree)];
        if (running.Length < most)
        {
            return (claim, running);
        }
        claim.Dispose();
        return (null, running);
    }

    /// <summary>Says the Passenger claimed has started, as this process.</summary>
    public void Started(int processId) => Say(processId);

    /// <summary>Every claim whose process still runs, and started before it was written (a dead one's id taken again).</summary>
    public static IReadOnlyList<Claimed> All() => [.. Files(Extension).Select(each =>
        each.Said.Split('\n', 2) is [{ } id, { } worktree] && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out int child)
            ? new Claimed(each.File, each.At, each.Owner, child, worktree)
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

    public void Dispose() => Remove(file);

    private static string Named(string extension) =>
        Path.Combine(McpHost.OwnSocketFolder(), string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}-{Interlocked.Increment(ref numbered)}{extension}"));

    private void Say(int processId) => AtomicFile.Write(file, Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{processId}\n{worktree}")));

    private static IEnumerable<(string File, DateTime At, int Owner, string Said)> Files(string extension)
    {
        foreach (string file in McpHost.FoundSocketFolder() is { } sockets ? Directory.GetFiles(sockets, "*" + extension) : [])
        {
            (string, DateTime, int, string)? read = null;
            try
            {
                if (McpHost.ProcessOf(file) is int owner)
                {
                    string said = File.ReadAllText(file);
                    DateTime at = File.GetLastWriteTimeUtc(file);
                    using Process process = Process.GetProcessById(owner);
                    read = process.StartTime.ToUniversalTime() <= at ? (file, at, owner, said) : null;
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
