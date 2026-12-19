using Passenger.App.State;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>The files and changes unticked in the Commit window, kept for each repository the folder holds by its top
/// folder, each file by its path from there as git names it: left out of the Commit window's commits and of an agent's
/// that names no file, until ticked again or until the file no longer makes them. Kept in the folder's state while the
/// window keeps it, else for the window's life; never in the repository. A UI-thread object.</summary>
public sealed class HeldBack
{
    private readonly Dictionary<string, Dictionary<string, HeldFile>> held = new(PathNames.Comparer);
    private StateDocument<CommitState>? kept;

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

    /// <summary>The file held back whole, or the changes of it given (none: the file goes in whole again).</summary>
    public void Hold(string repository, string path, IReadOnlyList<HeldChange>? changes = null)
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

    /// <summary>A repository's status read: a file it no longer lists as changed, its changes committed elsewhere or put back,
    /// is held back no more.</summary>
    public void Changed(string repository, IEnumerable<string> changed)
    {
        UiThread.Check();
        if (held.GetValueOrDefault(repository) is not { Count: > 0 } files)
        {
            return;
        }
        HashSet<string> still = new(changed, StringComparer.Ordinal);
        string[] gone = [.. files.Keys.Where(path => !still.Contains(path))];
        foreach (string path in gone)
        {
            files.Remove(path);
        }
        if (gone.Length > 0)
        {
            Write(repository);
        }
    }

    /// <summary>The changes of <paramref name="diff"/> as they are held: what each replaces and puts. Null where one is too
    /// long to keep.</summary>
    public static IReadOnlyList<HeldChange>? ChangesOf(FileDiff diff, IEnumerable<DiffHunk> hunks)
    {
        string[] was = LineDiff.Lines(diff.Head);
        string[] now = LineDiff.Lines(diff.Text.ToString());
        List<HeldChange> changes = [];
        foreach (DiffHunk hunk in hunks)
        {
            HeldChange change = new(string.Join('\n', was.AsSpan(hunk.OldStart, hunk.OldCount).ToArray()), string.Join('\n', now.AsSpan(hunk.NewStart, hunk.NewCount).ToArray()));
            if (change.Was.Length > CommitState.LongestHeldChange || change.Is.Length > CommitState.LongestHeldChange)
            {
                return null;
            }
            changes.Add(change);
        }
        return changes;
    }

    /// <summary>The changes of <paramref name="diff"/> that some of <paramref name="changes"/> still are: each the same
    /// lines replaced by the same lines.</summary>
    public static IReadOnlyList<DiffHunk> Matching(FileDiff diff, IReadOnlyList<HeldChange> changes)
    {
        IReadOnlyList<HeldChange> made = ChangesOf(diff, diff.Hunks) ?? [];
        return made.Count != diff.Hunks.Count ? [] : [.. diff.Hunks.Where((_, i) => changes.Contains(made[i]))];
    }

    private static bool Alike(HeldFile one, HeldFile other) =>
        one.Changes is null ? other.Changes is null : other.Changes is not null && one.Changes.SequenceEqual(other.Changes);

    private void Write(string repository)
    {
        if (kept is null)
        {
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
