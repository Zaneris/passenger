using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>Moves of files and folders told to the repository each side lies in, among those a folder holds: within one, its own
/// Git takes the move (<see cref="VcsController.Moved"/>); from one to another, the file is gone in the first and new in the second,
/// where it was tracked; and within a submodule, or into or out of one, which has no Git of the window's, the submodule's own
/// index takes it. The moves made together go to each index together. Of the window's thread.</summary>
internal sealed class RepositoryMoves(Func<IReadOnlyList<VcsController>> repositories, VcsController own)
{
    /// <summary>The moves between trees made since the last batch of them was taken, which the next takes with it.</summary>
    private Batch? gathering;

    public void Moved(string from, string to)
    {
        (VcsController was, string? wasIn) = HolderOf(from);
        (VcsController now, string? nowIn) = HolderOf(to);
        if (was == now && wasIn is null && nowIn is null)
        {
            gathering = null;
            was.Moved(from, to);
            return;
        }
        if (gathering is not { } batch)
        {
            gathering = batch = new Batch();
            batch.Done = MoveAsync(batch);
        }
        batch.Moves.Add(new Crossing(from, to, (was, wasIn), (now, nowIn)));
        foreach (VcsController side in (VcsController[])[was, now])
        {
            if (batch.Sides.Add(side))
            {
                batch.Before.Add(side.MovesIndexed);
                side.MovesWith(batch.Done);
            }
        }
    }

    /// <summary>The Git a file or folder is one of the files of, the innermost whose top is over it, and the submodule of that
    /// one's holding it, if any: a repository's or submodule's own top is a file of the one over it.</summary>
    private (VcsController Git, string? Submodule) HolderOf(string path)
    {
        VcsController git = repositories().Where(r => PathNames.IsUnder(path, r.Repository!.Root)).MaxBy(r => r.Repository!.Root.Length) ?? own;
        return (git, git.Submodules.Where(s => PathNames.IsUnder(path, s)).MaxBy(s => s.Length));
    }

    /// <summary>One batch of moves made in the indexes after those before it; it never fails, so the reads waiting on it go on.</summary>
    private async Task MoveAsync(Batch batch)
    {
        await Task.Yield();
        if (gathering == batch)
        {
            gathering = null;
        }
        await Task.WhenAll(batch.Before);
        for (int i = 0; i < batch.Moves.Count;)
        {
            // Those in a row between the same two trees at once, the order of the rest kept.
            Crossing first = batch.Moves[i];
            (string From, string To)[] moves = [.. batch.Moves.Skip(i).TakeWhile(m => m.Was == first.Was && m.Now == first.Now).Select(m => (m.From, m.To))];
            i += moves.Length;
            try
            {
                Git? was = await TreeAsync(first.Was, first.From);
                Git? now = await TreeAsync(first.Now, first.To);
                GitResult? refused = was is null ? null
                    : now is not null && PathNames.Same(was.Root, now.Root) ? await was.MoveInIndexAsync(moves)
                    : await CrossAsync(was, now, moves, first.Now.Git);
                if (refused is { Succeeded: false })
                {
                    first.Was.Git.SayNotTaken(moves, refused.Said);
                }
            }
            catch (GitUnreadException unread)
            {
                first.Was.Git.SayNotTaken(moves, RefusedException.Of(unread));
            }
            catch (Exception error)
            {
                IdeErrors.Report(error);
            }
        }
    }

    private static async Task<GitResult?> CrossAsync(Git was, Git? now, IReadOnlyCollection<(string From, string To)> moves, VcsController told)
    {
        IReadOnlyList<(string From, string To)> tracked = await was.TrackedOfAsync(moves);
        if (tracked.Count == 0)
        {
            return null;
        }
        GitResult left = await was.ForgetAddedAsync([.. tracked.Select(t => t.From)]);
        if (!left.Succeeded || now is null)
        {
            return left;
        }
        (GitResult taken, IReadOnlyDictionary<string, string> staged) = await now.TakeNewAsync([.. tracked.Select(t => t.To)]);
        told.CameFromElsewhere(staged);
        return taken;
    }

    /// <summary>The working tree a side of a move lies in; a submodule's, or one of its own submodules', as git finds it there.</summary>
    private static async Task<Git?> TreeAsync((VcsController Git, string? Submodule) side, string path)
    {
        if (side.Submodule is not { } top)
        {
            return side.Git.Repository;
        }
        string there = await BackgroundWork.Run(() =>
        {
            string at = Path.GetDirectoryName(path) ?? top;
            while (!Directory.Exists(at) && PathNames.IsUnder(at, top))
            {
                at = Path.GetDirectoryName(at) ?? top;
            }
            return at;
        });
        return (await Git.OpenAsync(there)).Tree;
    }

    private sealed record Crossing(string From, string To, (VcsController Git, string? Submodule) Was, (VcsController Git, string? Submodule) Now);

    private sealed class Batch
    {
        public List<Crossing> Moves { get; } = [];

        /// <summary>The Gits it has moves of, and what each had still to move in its index as it joined.</summary>
        public HashSet<VcsController> Sides { get; } = [];

        public List<Task> Before { get; } = [];

        public Task Done { get; set; } = Task.CompletedTask;
    }
}
