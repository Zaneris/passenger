using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Passenger.Core;

namespace Passenger.Vcs;

/// <summary>On Windows, the index.lock of a git that Passenger has to kill, taken away after it only where it is surely that git's
/// own, as another's (a terminal's) removed would break the index it writes. Two things tell. Git, or what it started, has the
/// file open: only who made it does. Or it is a commit whose hook runs, which closes its lock and keeps it: it makes
/// next-index-ID.lock, by its own process's id, once it has index.lock, and takes it away as it lets index.lock go, so while
/// that is there, and index.lock is no newer, nobody else can have made index.lock. That is seen twice, as git ends and as it is
/// killed, the same file both times. Any other lock stays, and git's own words say then what to do about it.</summary>
[SupportedOSPlatform("windows")]
internal sealed class GitLock
{
    /// <summary>How long git and all it started have to be gone once killed, before which its lock stays.</summary>
    private static readonly TimeSpan GoneLimit = TimeSpan.FromSeconds(1);

    private readonly string folder;
    private readonly string path;

    /// <summary>The lock a commit was seen to keep as its end was asked (<see cref="Look"/>).</summary>
    private FileStamp? kept;

    private GitLock(string folder) => (this.folder, path) = (folder, Path.Combine(folder, "index.lock"));

    /// <summary>A working tree's; null where its Git folder can't be found.</summary>
    public static GitLock? Of(string tree)
    {
        try
        {
            return GitFolders.Of(tree) is { } folder ? new GitLock(folder) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Look(Process git)
    {
        using ProcessFamily? family = ProcessFamily.Of(git);
        kept = family is null ? null : KeptByCommit(family.Ids);
    }

    /// <summary>Kills git with all it started, then takes its lock away where it is its own; false, nothing done, where git has
    /// ended.</summary>
    public bool TakenAwayAfter(Process git)
    {
        using ProcessFamily? family = ProcessFamily.Of(git);
        if (family is null)
        {
            return false;
        }
        FileStamp? own = FileHolders.Of(path).Any(family.Ids.Contains) ? FileStamp.Of(path) : KeptByCommit(family.Ids) is { } now && now == kept ? now : null;
        ChildProcesses.Kill(git);
        // What is there now is the very file seen: nobody makes one where one stands.
        if (own is not null && family.EndsWithin(GoneLimit) && FileStamp.Of(path) == own)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                PassengerLog.Write($"The lock of a git killed as Passenger ended stays at {path}: {refused.Message}");
            }
        }
        else if (File.Exists(path))
        {
            PassengerLog.Write($"A git was killed as Passenger ended, and {path} stays, as it may be another git's");
        }
        return true;
    }

    private FileStamp? KeptByCommit(IReadOnlyCollection<int> ids) => FileStamp.Of(path) is { } index
        && ids.Any(id => FileStamp.Of(Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"next-index-{id}.lock"))) is { } next && index.Written <= next.Written)
        ? index : null;
}
