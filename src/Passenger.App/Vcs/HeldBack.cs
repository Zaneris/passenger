using System.Globalization;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>The files and changes unticked in the Commit window, kept for each repository the folder holds by its top
/// folder, each file by its path from there as git names it: left out of the Commit window's commits and of an agent's
/// that names no file, until ticked again. Each status read follows them: a file listed as moved keeps the hold of where it
/// came from, and one no longer listed as changed (stashed, checked out over, committed or put back) keeps its hold for
/// <see cref="KeptUnchanged"/>, holding again only where its change comes back (<see cref="NowAsync"/>). Kept in the folder's
/// state while the window keeps it, else read from there (an agent's own Passenger), a change by its hash alone, so the
/// state keeps none of the file's text; never in the repository. A UI-thread object.</summary>
public sealed class HeldBack
{
    /// <summary>How many hex digits of a change's hash are kept.</summary>
    public const int ChangeLength = 32;

    /// <summary>The most changes a file held whole is known by.</summary>
    public const int MostMade = 100;

    /// <summary>How long a hold lasts once its file is no longer changed, for its change to come back (a stash popped, a
    /// branch checked out again): past it, its change is taken as gone for good.</summary>
    public static readonly TimeSpan KeptUnchanged = TimeSpan.FromDays(30);

    private readonly Dictionary<string, Dictionary<string, HeldFile>> held = new(PathNames.Comparer);
    private StateDocument<CommitState>? kept;

    /// <summary>The repositories whose holds changed while holds are made together, each written once they are.</summary>
    private HashSet<string>? unwritten;

    /// <summary>For a window keeping none of the folder's state, the store and the folder whose holds it reads
    /// (<see cref="ProjectState.CommitOf"/>), and the file they were last taken from with its stamp then
    /// (<see cref="ReadAgainAsync"/>); null for none taken yet.</summary>
    private (string Root, string Folder)? keptElsewhere;
    private (string File, FileStamp? Stamp)? takenElsewhere;

    /// <summary>The folder's documents from now on: what they kept taken first.</summary>
    public void Keep(StateDocument<CommitState> state)
    {
        UiThread.Check();
        kept = state;
        Take(state.Value);
    }

    /// <summary>For a window keeping none of the folder's state (an agent's own Passenger): the holds the store at
    /// <paramref name="root"/> keeps for the folder, read now and again by <see cref="ReadAgainAsync"/>, nothing written there.</summary>
    public void ReadFrom(string root, string folder)
    {
        UiThread.Check();
        keptElsewhere = (root, folder);
        takenElsewhere = null;
        IdeErrors.Observe(ReadAgainAsync());
    }

    /// <summary>The holds kept where <see cref="ReadFrom"/> named, taken again where the file changed since it was last
    /// taken, as the window keeping them changed them; nothing where this window keeps the folder's state itself.</summary>
    public async Task ReadAgainAsync()
    {
        UiThread.Check();
        if (kept is not null || keptElsewhere is not { } elsewhere)
        {
            return;
        }
        ((string File, FileStamp? Stamp) read, CommitState? state) = await BackgroundWork.Run(() =>
        {
            (string file, KeptPaths? paths) = ProjectState.CommitOf(elsewhere.Root, elsewhere.Folder);
            return ((file, FileStamp.Of(file)), StateDocument<CommitState>.KeptUnwritten(file, paths));
        });
        if (kept is not null || keptElsewhere != elsewhere || takenElsewhere == read)
        {
            return;
        }
        takenElsewhere = read;
        held.Clear();
        Take(state ?? new CommitState());
    }

    private void Take(CommitState state)
    {
        foreach ((string repository, List<HeldFile> files) in state.Held)
        {
            held[repository] = files.Where(Lasts).ToDictionary(f => f.Path, StringComparer.Ordinal);
        }
    }

    /// <summary>Whether a hold lasts: its file changed, or unchanged for less than <see cref="KeptUnchanged"/>.</summary>
    private static bool Lasts(HeldFile file) => file.Gone is not { } gone || DateTimeOffset.UtcNow - gone < KeptUnchanged;

    /// <summary>What is held back of a file, by its path from the repository's top: null where nothing is, or where the file
    /// is no longer changed, or changed again but not yet seen to make the change held.</summary>
    public HeldFile? Of(string repository, string path) => Kept(repository, path) is { Gone: null } file ? file : null;

    private HeldFile? Kept(string repository, string path) => held.GetValueOrDefault(repository)?.GetValueOrDefault(path);

    /// <summary>What is held back of a changed file a commit can take: its changes only while it is a text modified or
    /// moved, as they were held; null where nothing is. A file changed again after its change went is held as it was until
    /// <see cref="NowAsync"/> finds whether that change came back.</summary>
    public HeldFile? Of(Git repository, FileChange change) =>
        change.Uncommittable is null && change.Kind is not (ChangeKind.Unversioned or ChangeKind.Conflicted)
        && Kept(repository.Root, repository.Relative(change.Path)) is { } file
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
        Dictionary<string, HeldFile> files = held.GetValueOrDefault(repository) ?? [];
        HeldFile? was = files.GetValueOrDefault(path);
        if (was is { Gone: null } && Alike(was.Changes, changes) || files.Count >= CommitState.MostHeld && was is null)
        {
            return;
        }
        // Held whole again, the file is still known by the changes it made.
        Set(repository, changes is not null ? new HeldFile(path, [.. changes]) : was is { Changes: null } ? was with { Gone = null } : new HeldFile(path));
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

    /// <summary>A repository's status read whole: a file it lists as moved from a file held back is held as that file was; one
    /// it no longer lists as changed keeps its hold, marked gone from then, while it lasts; and the changes each file held
    /// whole that it lists makes are read again where it was written since (<see cref="ReadChanges"/>).</summary>
    public void Follow(VcsController vcs)
    {
        UiThread.Check();
        if (vcs.Repository is not { } repository || vcs.ChangesOf is not { } of || !PathNames.Same(of, repository.Root)
            || held.GetValueOrDefault(repository.Root) is not { Count: > 0 } files)
        {
            return;
        }
        Dictionary<string, HeldFile> now = new(StringComparer.Ordinal);
        HashSet<string> taken = new(StringComparer.Ordinal);
        List<string> written = [];
        foreach (FileChange change in vcs.Changes.Where(c => c.Kind is not ChangeKind.Unversioned))
        {
            string path = repository.Relative(change.Path);
            string? from = change.From is { } origin ? repository.Relative(origin) : null;
            string? by = files.ContainsKey(path) ? path : from is not null && files.ContainsKey(from) ? from : null;
            if (by is null)
            {
                continue;
            }
            HeldFile file = files[by];
            now[path] = file.Path == path ? file : file with { Path = path };
            taken.Add(by);
            if (file is { Changes: null, Gone: null })
            {
                written.Add(change.Path);
            }
        }
        // A file no longer changed keeps its hold a while, for its change to come back: a stash popped, a branch checked out again.
        foreach (HeldFile file in files.Values.Where(f => !taken.Contains(f.Path) && !now.ContainsKey(f.Path)))
        {
            HeldFile gone = file.Gone is null ? file with { Gone = DateTimeOffset.UtcNow } : file;
            if (Lasts(gone))
            {
                now[file.Path] = gone;
            }
        }
        if (written.Count > 0)
        {
            ReadChanges(vcs, written);
        }
        if (now.Count == files.Count && now.All(p => files.TryGetValue(p.Key, out HeldFile? was) && ReferenceEquals(was, p.Value)))
        {
            return;
        }
        held[repository.Root] = now;
        Write(repository.Root);
    }

    /// <summary>The changes of the files of <paramref name="paths"/> held back whole read again (<see cref="ReadChangesAsync"/>),
    /// as background work a test waits for.</summary>
    public void ReadChanges(VcsController vcs, IReadOnlyList<string> paths)
    {
        Task reading = ReadChangesAsync(vcs, paths);
        IdeErrors.Observe(reading);
        BackgroundWork.Track(reading);
    }

    /// <summary>The changes each file of <paramref name="paths"/> held back whole makes, read again where it was written
    /// since they were last read and kept by their hashes, which its hold knows its change by once it is gone: read before
    /// a stash takes them away. A file that makes none, put back meanwhile, keeps those it made before.</summary>
    public async Task ReadChangesAsync(VcsController vcs, IReadOnlyList<string> paths)
    {
        UiThread.Check();
        if (vcs.Repository is not { } repository)
        {
            return;
        }
        foreach (string path in paths)
        {
            string relative = repository.Relative(path);
            if (Of(repository.Root, relative) is not { Changes: null } file)
            {
                continue;
            }
            FileStamp? stamp = await BackgroundWork.Run(() => FileStamp.Of(path));
            if (file.Made is not null && file.MadeFrom == stamp)
            {
                continue;
            }
            FileDiff diff;
            try
            {
                diff = await vcs.WorkingDiffAsync(path);
            }
            catch (GitUnreadException)
            {
                // What it makes is not known: it keeps what it made as last read.
                continue;
            }
            IReadOnlyList<string> made = await BackgroundWork.Run(() => ChangesOf(diff, diff.Hunks));
            if (made.Count > 0 && Of(repository.Root, relative) is { Changes: null } still)
            {
                Set(repository.Root, still with { Made = Known(made), MadeFrom = stamp });
            }
        }
    }

    /// <summary>What is held back of a changed file as it stands, null where nothing is: the file whole (in a merge's commit,
    /// one held in part too), or the changes of it still held. A hold whose file changed again after its change went holds
    /// only where that change came back, some of it, or for a file held whole one it made (none read: by its path alone); a
    /// change held that the file no longer makes, the same lines replaced by the same lines, is held no more. A
    /// <see cref="GitUnreadException"/>, every hold kept, where git could not say what the last commit has of it.</summary>
    public async Task<HeldNow?> NowAsync(VcsController vcs, FileChange change, bool whole)
    {
        UiThread.Check();
        if (vcs.Repository is not { } repository || Of(repository, change) is not { } file)
        {
            return null;
        }
        string root = repository.Root;
        string path = repository.Relative(change.Path);
        if (file.Gone is null && (file.Changes is null || whole))
        {
            return HeldNow.Whole;
        }
        if ((file.Changes ?? file.Made) is not { } sought)
        {
            Set(root, file with { Gone = null });
            return HeldNow.Whole;
        }
        FileDiff diff = await vcs.WorkingDiffAsync(change.Path);
        IReadOnlyList<string> made = await BackgroundWork.Run(() => ChangesOf(diff, diff.Hunks));
        // A box set meanwhile decides it.
        if (!ReferenceEquals(Kept(root, path), file))
        {
            return await NowAsync(vcs, change, whole);
        }
        int[] still = [.. Enumerable.Range(0, made.Count).Where(i => sought.Contains(made[i]))];
        if (still.Length == 0)
        {
            Release(root, path);
            return null;
        }
        if (file.Changes is null)
        {
            Set(root, file with { Gone = null, Made = Known(made), MadeFrom = null });
            return HeldNow.Whole;
        }
        Hold(root, path, [.. still.Select(i => made[i]).Distinct(StringComparer.Ordinal)]);
        return whole ? HeldNow.Whole : new HeldNow(diff, [.. still.Select(i => diff.Hunks[i])]);
    }

    /// <summary>The hashes of the changes <paramref name="hunks"/> of <paramref name="diff"/> make, as they are held: each of
    /// the lines it replaces and the lines it puts there.</summary>
    public static IReadOnlyList<string> ChangesOf(FileDiff diff, IEnumerable<DiffHunk> hunks)
    {
        string[] was = LineDiff.Lines(diff.Head);
        string[] now = LineDiff.Lines(diff.Text.ToString());
        return [.. hunks.Select(h => ChangeOf(was, now, h))];
    }

    /// <summary>A change's hash: its sides' line counts, then its lines, which hold no line feed, each after one.</summary>
    private static string ChangeOf(string[] was, string[] now, DiffHunk hunk)
    {
        string[] parts = [string.Create(CultureInfo.InvariantCulture, $"{hunk.OldCount} {hunk.NewCount}"), .. was.AsSpan(hunk.OldStart, hunk.OldCount), .. now.AsSpan(hunk.NewStart, hunk.NewCount)];
        return FileNames.Hash(string.Join('\n', parts), ChangeLength);
    }

    private static bool Alike(IReadOnlyList<string>? one, IReadOnlyList<string>? other) =>
        one is null ? other is null : other is not null && one.SequenceEqual(other);

    /// <summary>The changes a file held whole is known by: each once, at most <see cref="MostMade"/>.</summary>
    private static List<string> Known(IEnumerable<string> made) => [.. made.Distinct(StringComparer.Ordinal).Take(MostMade)];

    private void Set(string repository, HeldFile file)
    {
        Dictionary<string, HeldFile> files = held.GetValueOrDefault(repository) ?? [];
        files[file.Path] = file;
        held[repository] = files;
        Write(repository);
    }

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

/// <summary>What is held back of a changed file as it stands: the file whole (<see cref="Hunks"/> null), or the changes
/// <see cref="Hunks"/> of <see cref="Diff"/>, its comparison with the last commit.</summary>
public sealed record HeldNow(FileDiff? Diff = null, IReadOnlyList<DiffHunk>? Hunks = null)
{
    /// <summary>The file held back whole.</summary>
    public static HeldNow Whole { get; } = new();
}
