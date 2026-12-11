using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Vcs;

/// <summary>A Git folder outside the open folder watched for Git's own state moving: a linked worktree's or a submodule's,
/// the repository's above a folder opened below its top, and the common folder of a worktree's refs. A change to HEAD, the
/// index or the refs (files, or a reftable repository's tables), or a linked worktree's (<see cref="WorktreeMoves"/>), is handed over
/// on the UI thread, whatever made it (a terminal's commit or git worktree add, a branch switched by an agent); what else
/// Git writes there (its objects and logs) is passed over, and only the folder itself, the folders of its refs and the
/// folders of its worktrees are kept.</summary>
public sealed class GitWatcher : WatchedTree
{
    private bool moved;

    public GitWatcher(string folder, FolderWatching watching)
        : base(folder, watching, watching.EachFolder) => Begin();

    protected override string Shown => $"The watcher of Git's folder {Top}";

    /// <summary>Raised on the UI thread when HEAD, the index or the refs changed.</summary>
    public event EventHandler? Moved;

    /// <summary>Whether a name in Git's folder is that of a folder its refs are kept in: refs, or a reftable repository's
    /// tables (Git 2.45's reftable, which writes nothing else as a commit or a checkout moves a ref).</summary>
    public static bool HoldsRefs(ReadOnlySpan<char> name) => name is "refs" or "reftable";

    /// <summary>Whether a name in Git's folder says Git's state moved when what it names changes: HEAD, the index, packed
    /// refs, or a folder its refs are kept in (<see cref="HoldsRefs"/>).</summary>
    public static bool Moves(ReadOnlySpan<char> name) => name is "HEAD" or "index" or "packed-refs" || HoldsRefs(name);

    /// <summary>Whether a path below Git's (common) folder is the folder git keeps linked worktrees in, or one worktree's own
    /// there: each is watched where every folder is watched on its own.</summary>
    public static bool HoldsWorktrees(ReadOnlySpan<char> below) => WorktreeParts(below, out _) is 0 or 1;

    /// <summary>Whether a path below Git's (common) folder says a linked worktree moved, though no ref did: the folder of them
    /// or one's own come or gone (git worktree add, remove or prune), or what one's own says of it (HEAD, locked, gitdir:
    /// what it has checked out, a lock, which git worktree add takes off once its checkout is done, and where its folder is);
    /// its index, written as it is worked in, is passed over.</summary>
    public static bool WorktreeMoves(ReadOnlySpan<char> below) => WorktreeParts(below, out ReadOnlySpan<char> name) switch
    {
        0 or 1 => true,
        2 => name is "HEAD" or "locked" or "gitdir",
        _ => false,
    };

    /// <summary>How many names stand below the folder of linked worktrees in a path below Git's (common) folder, the last of
    /// them <paramref name="last"/>; -1 for a path outside it.</summary>
    private static int WorktreeParts(ReadOnlySpan<char> below, out ReadOnlySpan<char> last)
    {
        last = default;
        if (!below.StartsWith("worktrees", StringComparison.Ordinal))
        {
            return -1;
        }
        ReadOnlySpan<char> rest = below["worktrees".Length..];
        int count = 0;
        while (!rest.IsEmpty)
        {
            if (rest.IndexOfAny(PathNames.Separators) != 0)
            {
                return -1;
            }
            rest = rest[1..];
            int end = rest.IndexOfAny(PathNames.Separators);
            last = end < 0 ? rest : rest[..end];
            rest = end < 0 ? [] : rest[end..];
            count++;
        }
        return count;
    }

    protected override bool Kept(string path)
    {
        ReadOnlySpan<char> parts = PathNames.Below(path, Top);
        return parts.IsEmpty ? path == Top : HoldsRefs(First(parts)) || HoldsWorktrees(parts);
    }

    /// <summary>A change to what says Git's state moved (<see cref="Moves"/>), or to the folder itself, where changes lost or a
    /// failed watch are noted: anything may have moved then.</summary>
    protected override Notice Noticed(string path, bool created) =>
        path == Top || Moves(First(PathNames.Below(path, Top))) || WorktreeMoves(PathNames.Below(path, Top))
            ? new Notice(Takes: true, Counts: false, Canonical: null) : default;

    protected override void Take(string path, bool created, Notice notice) => moved = true;

    protected override FolderChanges? Gathered(bool lost, bool overflowed)
    {
        bool any = moved || lost || overflowed;
        moved = false;
        return any ? new FolderChanges(new HashSet<string>(), Structure: false, Projects: false, Git: true) : null;
    }

    protected override void Hand(FolderChanges changes) => UiThread.Post(() =>
    {
        if (!IsDisposed)
        {
            Moved?.Invoke(this, EventArgs.Empty);
        }
    });

    /// <summary>A path's first name.</summary>
    private static ReadOnlySpan<char> First(ReadOnlySpan<char> parts)
    {
        int at = parts.IndexOfAny(PathNames.Separators);
        return at < 0 ? parts : parts[..at];
    }
}
