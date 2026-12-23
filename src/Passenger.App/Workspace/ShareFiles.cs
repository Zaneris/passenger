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

    public ShareFilesState Clamped() => this with { Files = [.. (Files ?? []).Where(f => f is { Length: > 0 } && ShareFiles.Is(f)).Distinct(PathNames.Comparer).Take(Most)] };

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
    /// <summary>What answers in the hosts' place, for a test of one that is slow or away; null for the hosts themselves.</summary>
    public static Func<string, ShareAnswer>? StandIn { get; set; }

    /// <summary>Whether a path lies on a share, or under a root the system mounts by itself, outside the folders the IDE works in.</summary>
    public static bool Is(string path) => !FoundPaths.Askable(path) && FoundPaths.WhyNotAsked(path) is FoundPathRefusal.Share or FoundPathRefusal.Automounted;

    /// <summary>The share a path lies on, its host and the first name under it, as its files are asked for together.</summary>
    public static string ShareOf(string path)
    {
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
            // Off Windows a host that is away is a folder missing under the root that would mount it.
            return OperatingSystem.IsWindows() || Directory.Exists(ShareOf(path)) ? ShareAnswer.Gone : ShareAnswer.Unreached;
        }
        catch (Exception away) when (away is IOException or UnauthorizedAccessException)
        {
            return ShareAnswer.Unreached;
        }
    }
}
