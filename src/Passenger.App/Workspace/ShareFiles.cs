using System.Text.Json.Nodes;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.App.Workspace;

/// <summary>What became of a file on a share as it was looked for: there, gone from a host that answered, or neither, its
/// host not answering or not letting the person in now.</summary>
public enum ShareAnswer
{
    There,
    Gone,
    Unreached,
}

/// <summary>A folder's files on a share the person opened by hand there (<see cref="FoundPaths"/>), kept in the state folder:
/// its .passenger names its tabs and breakpoints, but others write that too, so only one kept here is asked of its host as
/// the folder opens. One is kept while a tab shows it or a breakpoint stands in it.</summary>
public sealed record ShareFilesState : IStateDocument<ShareFilesState>
{
    /// <summary>The most files kept for a folder.</summary>
    public const int Most = 100;

    public List<string> Files { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    public ShareFilesState Clamped() => this with { Files = [.. (Files ?? []).Where(f => f is { Length: > 0 } && FoundPaths.IsShares(f)).Distinct(PathNames.Comparer).Take(Most)] };

    /// <summary>The files on a share a folder's editors and breakpoints name.</summary>
    public static ShareFilesState Of(WorkspaceState? workspace, BreakpointsState? breakpoints) => new ShareFilesState
    {
        Files = [.. Tabs(workspace?.Editors), .. (workspace?.EditorWindows ?? []).SelectMany(w => Tabs(w.Editors)), .. (breakpoints?.Breakpoints ?? []).Select(b => b.Path)],
    }.Clamped();

    private static IEnumerable<string> Tabs(EditorLayout? layout) =>
        layout is null ? [] : [.. (layout.Tabs ?? []).Select(t => t.Path), .. Tabs(layout.First), .. Tabs(layout.Second)];
}

/// <summary>Files on another machine's share, looked for off the window's thread alone: a host that is away keeps who asks
/// waiting for as long as the system tries it.</summary>
public static class ShareFiles
{
    /// <summary>How long the window's thread waits for a share's host before it goes on without: one that is there answers well
    /// within it, so its files open here and now as any, and no person notices it.</summary>
    public static readonly TimeSpan AtOnce = TimeSpan.FromMilliseconds(100);

    /// <summary>How long a host has to answer before anything says that it is waited for.</summary>
    public static readonly TimeSpan Moment = TimeSpan.FromSeconds(1);

    /// <summary>What answers in the hosts' place, for a test of one that is slow or away; null for the hosts themselves.</summary>
    public static Func<string, ShareAnswer>? StandIn { get; set; }

    /// <summary>Whether another machine holds a path's file, outside the folders the IDE works in (<see cref="FoundPaths.IsRemote"/>):
    /// on a share, or on a drive mapped to one or a share's mount.</summary>
    public static bool Is(string path) => FoundPaths.IsRemote(path);

    /// <summary>What the file's share is known by, as its files are asked for together: its host and the first name under it, a
    /// mapped drive with its share, or a mount's folder.</summary>
    public static string ShareOf(string path)
    {
        if (FoundPaths.StandInShare is { } standIn && PathNames.Within(path, standIn))
        {
            return standIn;
        }
        if (RemoteVolumes.Of(path) is { } volume)
        {
            return volume;
        }
        string[] names = path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        return OperatingSystem.IsWindows() ? @"\\" + string.Join('\\', names.Take(2)) : "/" + string.Join('/', names.Take(2));
    }

    /// <summary>Looks for a file on its share, for as long as its host takes to answer.</summary>
    public static ShareAnswer Look(string path)
    {
        if (StandIn is { } answer)
        {
            return answer(path);
        }
        try
        {
            return File.GetAttributes(path).HasFlag(FileAttributes.Directory) ? ShareAnswer.Gone : ShareAnswer.There;
        }
        catch (Exception missing) when (missing is FileNotFoundException or DirectoryNotFoundException)
        {
            // A share's path says so itself; behind a drive or a mount, a host that is away is its root missing.
            return OperatingSystem.IsWindows() && FoundPaths.IsShares(path) || Directory.Exists(RootOf(path)) ? ShareAnswer.Gone : ShareAnswer.Unreached;
        }
        catch (Exception away) when (away is IOException or UnauthorizedAccessException)
        {
            return ShareAnswer.Unreached;
        }
    }

    /// <summary>The folder a file's volume begins at: its drive's, its mount's, or the share's under the root that mounts it.</summary>
    private static string RootOf(string path) => OperatingSystem.IsWindows() ? Path.GetPathRoot(path) ?? path : ShareOf(path);

    /// <summary>Looks for a file on its share and, where it is there, reads what opening it asks of the disk, for as long as its
    /// host takes to answer.</summary>
    public static ShareFound Find(string path)
    {
        ShareAnswer answer = Look(path);
        if (answer == ShareAnswer.Unreached)
        {
            return new(answer, path);
        }
        try
        {
            string full = PathNames.Canonical(path);
            return Directory.Exists(full) ? new(ShareAnswer.There, full) { IsFolder = true }
                : answer == ShareAnswer.Gone ? new(answer, path)
                : new(answer, full) { Read = OpenDocument.OpensAsText(full) ? OpenDocument.Read(full) with { Conventions = Text.EditorConfig.For(full) } : null };
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return IsAway(path, refused) ? new(ShareAnswer.Unreached, path) : new(answer, path) { Refused = RefusedException.Of(refused) };
        }
    }

    /// <summary>The codes a system gives a network path or a connection to one gone: Windows' own (ERROR_BAD_NETPATH and its
    /// kind), else the errno of a host down, unreachable or not answering, macOS's and Linux's.</summary>
    public static IReadOnlyList<int> AwayCodes { get; } = OperatingSystem.IsWindows() ? [51, 53, 55, 59, 64, 67, 121, 1203, 1222, 1231, 1232, 1236]
        : OperatingSystem.IsMacOS() ? [51, 60, 64, 65] : [101, 110, 112, 113];

    /// <summary>Whether a file of a share could not be read or written as its host was not reached.</summary>
    public static bool IsAway(string path, Exception refused) => Is(path) && refused is IOException and not IWordedFailure && AwayCodes.Contains(refused.HResult & 0xFFFF);
}

/// <summary>A file on a share as it was found: there, its path as the disk names it, with its text read ahead where it opens
/// as that, or a folder; or why it could not be read.</summary>
public sealed record ShareFound(ShareAnswer Answer, string Path)
{
    public bool IsFolder { get; init; }

    public OpenDocument.FileRead? Read { get; init; }

    public Words? Refused { get; init; }
}
