using System.Globalization;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>The files and changes unticked in the Commit window, kept for each repository the folder holds by its top
/// folder, each file by its path from there as git names it: left out of the Commit window's commits and of an agent's
/// that names no file, until ticked again or until the file no longer makes them. Each read of a repository's status
/// follows them: a file it no longer lists as changed is held back no more, and a file it lists as moved keeps the hold
/// of where it came from. Kept in the folder's state while the window keeps it, else for the window's life, a change by
/// its hash alone, so the state keeps none of the file's text; never in the repository. A UI-thread object.</summary>
public sealed class HeldBack
{
    /// <summary>How many hex digits of a change's hash are kept.</summary>
    public const int ChangeLength = 32;

    private readonly Dictionary<string, Dictionary<string, HeldFile>> held = new(PathNames.Comparer);
    private StateDocument<CommitState>? kept;

    /// <summary>The repositories whose holds changed while holds are made together, each written once they are.</summary>
    private HashSet<string>? unwritten;

    /// <summary>The folder's documents from now on: what they kept taken first.</summary>
    public void Keep(StateDocument<CommitState> state)
    {
        UiThread.Check();
        kept = state;
        foreach ((string repository, List<HeldFile> files) in state.Value.Held)
        {
            held[repository] = files.ToDictionary(f => f.Path, StringComparer.Ordinal);
        }
    }

    /// <summary>What is held back of a file, by its path from the repository's top: null where nothing is.</summary>
    public HeldFile? Of(string repository, string path) => held.GetValueOrDefault(repository)?.GetValueOrDefault(path);

    /// <summary>What is held back of a changed file a commit can take: its changes only while it is a text modified or
    /// moved, as they were held; null where nothing is.</summary>
    public HeldFile? Of(Git repository, FileChange change) =>
        change.Uncommittable is null && change.Kind is not (ChangeKind.Unversioned or ChangeKind.Conflicted)
        && Of(repository.Root, repository.Relative(change.Path)) is { } file
        && (file.Changes is null || change.ChangesApart) ? file : null;

    /// <summary>The file held back whole, or the changes of it given by their hashes (none: the file goes in whole again).</summary>
    public void Hold(string repository, string path, IReadOnlyList<string>? changes = null)
    {
        UiThread.Check();
        if (changes is { Count: 0 })
        {
            Release(repository, path);
            return;
        }
        HeldFile file = new(path, changes is null ? null : [.. changes]);
        Dictionary<string, HeldFile> files = held.GetValueOrDefault(repository) ?? [];
        if (files.GetValueOrDefault(path) is { } was && Alike(was, file) || files.Count >= CommitState.MostHeld && !files.ContainsKey(path))
        {
            return;
        }
        files[path] = file;
        held[repository] = files;
        Write(repository);
    }

    /// <summary>The file goes in whole again.</summary>
    public void Release(string repository, string path)
    {
        UiThread.Check();
        if (held.GetValueOrDefault(repository) is { } files && files.Remove(path))
        {
            Write(repository);
        }
    }

    /// <summary>Holds made and released by <paramref name="act"/> (a group's box set), each repository written once after it.</summary>
    public void Together(Action act)
    {
        UiThread.Check();
        if (unwritten is not null)
        {
            act();
            return;
        }
        unwritten = new HashSet<string>(PathNames.Comparer);
        try
        {
            act();
        }
        finally
        {
            HashSet<string> touched = unwritten;
            unwritten = null;
            foreach (string repository in touched)
            {
                Write(repository);
            }
        }
    }

    /// <summary>A repository's status read whole: a file it no longer lists as changed, committed elsewhere or put back, is
    /// held back no more, and one it lists as moved from a file held back is held as that file was.</summary>
    public void Follow(VcsController vcs)
    {
        UiThread.Check();
        if (vcs.Repository is not { } repository || vcs.ChangesOf is not { } of || !PathNames.Same(of, repository.Root)
            || held.GetValueOrDefault(repository.Root) is not { Count: > 0 } files)
        {
            return;
        }
        Dictionary<string, HeldFile> now = new(StringComparer.Ordinal);
        foreach (FileChange change in vcs.Changes.Where(c => c.Kind is not ChangeKind.Unversioned))
        {
            string path = repository.Relative(change.Path);
            if ((files.GetValueOrDefault(path) ?? (change.From is { } from ? files.GetValueOrDefault(repository.Relative(from)) : null)) is { } file)
            {
                now[path] = file with { Path = path };
            }
        }
        if (now.Count == files.Count && now.Keys.All(files.ContainsKey))
        {
            return;
        }
        held[repository.Root] = now;
        Write(repository.Root);
    }

    /// <summary>The hashes of the changes <paramref name="hunks"/> of <paramref name="diff"/> make, as they are held: each of
    /// the lines it replaces and the lines it puts there.</summary>
    public static IReadOnlyList<string> ChangesOf(FileDiff diff, IEnumerable<DiffHunk> hunks)
    {
        string[] was = LineDiff.Lines(diff.Head);
        string[] now = LineDiff.Lines(diff.Text.ToString());
        return [.. hunks.Select(h => ChangeOf(was, now, h))];
    }

    /// <summary>The changes of <paramref name="diff"/> that some of <paramref name="changes"/> still are, each the same lines
    /// replaced by the same lines, and the hashes of those it still makes.</summary>
    public static (IReadOnlyList<DiffHunk> Hunks, IReadOnlyList<string> Changes) Matching(FileDiff diff, IReadOnlyCollection<string> changes)
    {
        IReadOnlyList<string> made = ChangesOf(diff, diff.Hunks);
        int[] still = [.. Enumerable.Range(0, made.Count).Where(i => changes.Contains(made[i]))];
        return ([.. still.Select(i => diff.Hunks[i])], [.. still.Select(i => made[i]).Distinct(StringComparer.Ordinal)]);
    }

    /// <summary>A change's hash: its sides' line counts, then its lines, which hold no line feed, each after one.</summary>
    private static string ChangeOf(string[] was, string[] now, DiffHunk hunk)
    {
        string[] parts = [string.Create(CultureInfo.InvariantCulture, $"{hunk.OldCount} {hunk.NewCount}"), .. was.AsSpan(hunk.OldStart, hunk.OldCount), .. now.AsSpan(hunk.NewStart, hunk.NewCount)];
        return FileNames.Hash(string.Join('\n', parts), ChangeLength);
    }

    private static bool Alike(HeldFile one, HeldFile other) =>
        one.Changes is null ? other.Changes is null : other.Changes is not null && one.Changes.SequenceEqual(other.Changes);

    private void Write(string repository)
    {
        if (kept is null)
        {
            return;
        }
        if (unwritten is not null)
        {
            unwritten.Add(repository);
            return;
        }
        CommitState now = kept.Value;
        Dictionary<string, List<HeldFile>> all = new(now.Held);
        if (held.GetValueOrDefault(repository) is { Count: > 0 } files)
        {
            all[repository] = [.. files.Values.OrderBy(f => f.Path, StringComparer.Ordinal)];
        }
        else
        {
            all.Remove(repository);
        }
        kept.Set(now with { Held = all });
    }
}
