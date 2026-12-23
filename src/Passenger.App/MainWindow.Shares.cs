using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App;

/// <summary>The files on a share the person opened by hand in the open folder (<see cref="ShareFilesState"/>), whose tabs come
/// back with it and whose breakpoints' code is read, where a share only the folder's .passenger names is never asked.</summary>
public partial class MainWindow
{
    private readonly HashSet<string> sharesOpened = new(PathNames.Comparer);

    private void AddShares()
    {
        Editors.Opened += (_, document) =>
        {
            if (!AgentActs && ShareFiles.Is(document.Path))
            {
                sharesOpened.Add(document.Path);
            }
        };
        Editors.ShareUnreached += (share, tabs) => Say(WindowWords.ShareUnreached(count: tabs, share: share));
    }

    /// <summary>Takes what the state folder keeps of them for a folder opening; where it keeps the tabs and breakpoints too,
    /// those are the person's own, each of them.</summary>
    private void TakeShares(ProjectState opening, WorkspaceState kept)
    {
        sharesOpened.Clear();
        sharesOpened.UnionWith((opening.InFolder ? opening.ShareFiles.Value : ShareFilesState.Of(kept, opening.Breakpoints.Value)).Files);
    }

    /// <summary>Keeps those a tab still shows or a breakpoint still stands in.</summary>
    private void KeepShares(ProjectState kept, WorkspaceState now)
    {
        IEnumerable<string> named = ShareFilesState.Of(now, null).Files.Concat(session.Debug.Breakpoints.All.Select(b => b.Path));
        ShareFilesState shares = new ShareFilesState { Files = [.. named.Where(sharesOpened.Contains)] }.Clamped();
        if (!shares.Files.SequenceEqual(kept.ShareFiles.Value.Files))
        {
            kept.ShareFiles.Set(shares);
        }
    }
}
