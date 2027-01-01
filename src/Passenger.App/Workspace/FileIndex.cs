using System.IO.Enumeration;
using Passenger.App.Navigation;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>Every file under the open folder, by relative path, for Go to File and Find in Files. Built off the UI
/// thread when the folder opens, by the walk every look at the open folder's files takes (<see cref="FolderWalk"/>): build
/// output, dependencies, version control, the system's own files and what is there for a moment alone, a save's temporary
/// file or a build's (gone once the work is done, which walks nothing again) left out, a linked folder never walked twice or out of the folder. What comes or goes after
/// is put in or taken out in place (<see cref="Apply"/>), only a folder made walked, so a file made costs the same in a
/// folder of any size. Files are kept in the walk's order (<see cref="WalkOrder"/>), which a search reads them in.</summary>
public sealed class FileIndex
{
    /// <summary>The most files indexed, so a folder that is really a disk does not hold the IDE up.</summary>
    private const int Limit = 200_000;

    /// <summary>The most files this index holds: <see cref="Limit"/>, or fewer for a test (<see cref="LimitTo"/>).</summary>
    private int limit = Limit;

    /// <summary>The first <see cref="count"/> are every file, by its path from the root in the walk's order, changed in place
    /// on the UI thread; <see cref="letters"/> holds each one's letters at the same place.</summary>
    private string[] files = [];

    private PathLetters[] letters = [];
    private int count;

    /// <summary>The most separators in a file's path, which bounds the look for what was under a folder gone.</summary>
    private int deepest;

    /// <summary>Whether the walk stopped at <see cref="Limit"/>, so a file come may sort among those it never listed.</summary>
    private bool cut;

    /// <summary>What <see cref="Files"/> handed out since the files last changed.</summary>
    private string[]? shown;

    /// <summary>Walks begun (and closes), by which a landing finds itself overtaken.</summary>
    private int walks;

    /// <summary>Whether a walk of the folder has landed, which alone gives it files.</summary>
    private bool listed;

    /// <summary>What the next walk waits for before it begins (<see cref="HoldNextWalk"/>); null when nothing.</summary>
    private (Task Until, TaskCompletionSource Reached)? held;

    /// <summary>How many of the newest walk's walk and changes have not landed.</summary>
    private int waiting;

    /// <summary>Done once the last walk or change asked for has landed, which the next change lands after.</summary>
    private Task landed = Task.CompletedTask;

    public string? Root { get; private set; }

    public int Count => count;

    /// <summary>Every file indexed, by its path from the root, as it stands now.</summary>
    public IReadOnlyList<string> Files => shown ??= files.AsSpan(0, count).ToArray();

    /// <summary>Whether a walk or a change is under way that has not landed: an agent's search waits for it, as the folder
    /// opens or after a file came.</summary>
    public bool IsWalking => waiting > 0;

    /// <summary>Whether it lists every file now: its walk landed with none since under way, and stopped at no limit.</summary>
    public bool IsWhole => Root is not null && waiting == 0 && !cut;

    /// <summary>What a search over its files says while the folder's first walk is under way, which has yet to give it any: <see cref="Walked"/>
    /// tells of its end; null once it has landed.</summary>
    public Words? NotYetListed => Root is not null && !listed && IsWalking ? NavigationWords.FilesStillListed : null;

    /// <summary>Done once no walk or change is under way, so its files are the folder's; at once where none is.</summary>
    public async Task LandedAsync(CancellationToken cancel)
    {
        while (IsWalking)
        {
            await landed.WaitAsync(cancel);
        }
    }

    /// <summary>The newest walk landed (its list, or the one before when it failed), on the UI thread: what else looks for files
    /// among the folder's (its single-file AppHosts) takes them from it rather than walking the folder again.</summary>
    public event EventHandler? Walked;

    /// <summary>Files put in and taken out since a walk landed, by their paths from the root, on the UI thread; past the limit,
    /// those come and those gone of the files it lists, before the folder is walked again whole.</summary>
    public event EventHandler<(IReadOnlyList<string> Came, IReadOnlyList<string> Gone)>? Changed;

    /// <summary>Walks the folder again off the UI thread. The files found before stay searchable until the walk is done,
    /// and only the newest walk's list lands; another folder's list goes at once.</summary>
    public void Build(string root)
    {
        if (Root != root)
        {
            Empty();
        }
        Root = root;
        int walk = ++walks;
        waiting = 1;
        int most = limit;
        Task before = Task.CompletedTask;
        if (held is { } hold)
        {
            held = null;
            hold.Reached.TrySetResult();
            before = hold.Until;
        }
        Then(walk, BackgroundWork.Unheld(() => Listing.Of(Walk(root, most), most)), before, listing =>
        {
            listed = true;
            if (listing is not null)
            {
                (files, letters, count, deepest, cut) = (listing.Files, listing.Letters, listing.Count, listing.Deepest, listing.Cut);
                shown = null;
            }
            Walked?.Invoke(this, EventArgs.Empty);
        });
    }

    /// <summary>The next walk lands once <paramref name="until"/> has ended, as a slow disk keeps it, for a test of what the searches say
    /// meanwhile: done once that walk is asked for.</summary>
    public Task HoldNextWalk(Task until)
    {
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        held = (until, reached);
        return reached.Task;
    }

    /// <summary>Files and folders the folder watcher saw come or go, by their canonical paths: each taken out with what was
    /// under it, then put back as the disk now has it, a folder made walked; read off the UI thread and landed after what was
    /// asked before. Another folder is walked again whole, as one whose walk stopped at the limit is once what came or went
    /// was told (<see cref="Changed"/>).</summary>
    public void Apply(string root, IReadOnlyCollection<string> comeOrGone)
    {
        if (Root != root)
        {
            Build(root);
            return;
        }
        if (comeOrGone.Count == 0)
        {
            return;
        }
        int walk = walks;
        waiting++;
        Then(walk, BackgroundWork.Unheld(() => Change.Read(root, comeOrGone)), landed, change =>
        {
            if (change is not { Whole: false } || !Applied(change))
            {
                Build(root);
            }
        });
    }

    /// <summary>Holds the index to <paramref name="files"/> from now on and walks the folder again, as a folder of more files
    /// than the limit is held to it: for a test of what a folder past it does.</summary>
    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    public void LimitTo(int files)
    {
        limit = files;
        Build(Root ?? throw new InvalidOperationException("No folder is indexed"));
    }

    /// <summary>No folder's files, a walk under way dropped: the folder was closed.</summary>
    public void Clear()
    {
        walks++;
        Root = null;
        Empty();
        waiting = 0;
    }

    private void Empty()
    {
        files = [];
        letters = [];
        count = deepest = 0;
        cut = listed = false;
        shown = null;
    }

    /// <summary>Lands what was read on the UI thread once <paramref name="after"/> has, unless a walk or a close came since,
    /// as background work until then; <paramref name="land"/> is given null for a read that failed.</summary>
    private void Then<T>(int walk, Task<T> read, Task after, Action<T?> land) where T : class
    {
        // Held through the read, then by the crossing, which lets go of what it can never deliver.
        IDisposable holding = BackgroundWork.Scope();
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        landed = done.Task;
        IdeErrors.Observe(read);
        IdeErrors.Observe(Task.WhenAll(after, read).ContinueWith(_ =>
        {
            UiThread.Post(() =>
            {
                try
                {
                    if (walk == walks)
                    {
                        waiting--;
                        land(read.IsCompletedSuccessfully ? read.Result : null);
                    }
                }
                finally
                {
                    Let();
                }
            }, Let);
        }, TaskScheduler.Default));

        void Let()
        {
            done.TrySetResult();
            holding.Dispose();
        }
    }

    /// <summary>The best matches for a query, best first (<see cref="GoToRank"/>, then the shortest path, then by name), as
    /// relative paths, <paramref name="beside"/> (files the walk passes over that the folder's projects hold, as
    /// <see cref="PathNames.Shown"/> gives them) ranked among them. A file without one of the query's letters is passed over
    /// unscored; only the best <paramref name="limit"/> are kept as the rest are scored, the worst of them first in line to
    /// go, since a first letter matches most of a large folder.</summary>
    public IReadOnlyList<string> Search(string query, int limit = 60, IReadOnlyList<string>? beside = null) =>
        [.. Ranked(query, limit, beside).Select(found => found.Path)];

    /// <summary><see cref="Search"/>'s matches with their ranks, for a list that ranks them among entries of other kinds (Go
    /// to Everything's symbols): the walk's files the person's own, those beside them by where they lie
    /// (<see cref="Navigation.GoToOrigins"/>).</summary>
    public IReadOnlyList<(string Path, GoToRank Rank)> Ranked(string query, int limit = 60, IReadOnlyList<string>? beside = null)
    {
        string trimmed = query.Trim();
        if (limit <= 0)
        {
            return [];
        }
        PriorityQueue<(string Path, GoToRank Rank), (GoToRank Rank, string Path)> best = new(limit + 1, WorstFirst.Instance);
        ulong wanted = FuzzyMatch.Wanted(trimmed);
        string root = Root ?? string.Empty;
        for (int i = 0; i < count; i++)
        {
            Offer(files[i], letters[i], walked: true);
        }
        for (int i = 0; i < (beside?.Count ?? 0); i++)
        {
            Offer(beside![i], PathLetters.Of(beside[i]), walked: false);
        }
        (string Path, GoToRank Rank)[] found = new (string, GoToRank)[best.Count];
        for (int i = found.Length - 1; i >= 0; i--)
        {
            found[i] = best.Dequeue();
        }
        return found;

        void Offer(string path, PathLetters held, bool walked)
        {
            if (GoToRank.OfFile(trimmed, wanted, path, held, CodeOrigin.Own) is not { } rank)
            {
                return;
            }
            if (!walked)
            {
                rank = rank with { Origin = Navigation.GoToOrigins.Of(Path.IsPathFullyQualified(path) ? path : Path.Combine(root, path), root) };
            }
            if (best.Count < limit)
            {
                best.Enqueue((path, rank), (rank, path));
            }
            else if (best.TryPeek(out _, out (GoToRank Rank, string Path) worst) && WorstFirst.Instance.Compare((rank, path), worst) > 0)
            {
                best.DequeueEnqueue((path, rank), (rank, path));
            }
        }
    }

    /// <summary>Matches in the order they go from a list of the best: a lower rank, then the later place (<see cref="GoToPlace"/>).</summary>
    private sealed class WorstFirst : IComparer<(GoToRank Rank, string Path)>
    {
        public static readonly WorstFirst Instance = new();

        public int Compare((GoToRank Rank, string Path) x, (GoToRank Rank, string Path) y)
        {
            int byRank = x.Rank.CompareTo(y.Rank);
            return byRank != 0 ? byRank : new GoToPlace(y.Path).CompareTo(new GoToPlace(x.Path));
        }
    }

    /// <summary>Takes out what a change found gone and puts in what it found come, in place, and tells them; false when the
    /// walk stopped at the limit, where a file come may sort among those it never listed, or this would pass it, which a walk
    /// keeps to: those come and those of its files gone are told then, for the folder to be walked again whole.</summary>
    private bool Applied(Change change)
    {
        List<(int Start, int End)> runs = [];
        foreach (string gone in change.Gone)
        {
            int at = Array.BinarySearch(files, 0, count, gone, WalkOrder.Instance);
            if (at >= 0)
            {
                runs.Add((at, at + 1));
            }
            int depth = WalkOrder.Depth(gone);
            for (int level = depth + 1; level <= deepest; level++)
            {
                int start = FirstUnder(gone, level);
                int end = start;
                while (end < count && WalkOrder.Depth(files[end]) == level && WalkOrder.IsUnder(files[end], gone))
                {
                    end++;
                }
                if (end > start)
                {
                    runs.Add((start, end));
                }
            }
        }
        List<string> came = [];
        List<PathLetters> read = [];
        for (int i = 0; i < change.Came.Count; i++)
        {
            // Those already listed and not taken out stay where they are.
            if ((i == 0 || change.Came[i] != change.Came[i - 1]) && !Kept(change.Came[i], runs))
            {
                came.Add(change.Came[i]);
                read.Add(change.Letters[i]);
            }
        }
        if (cut || count - Taken(runs) + came.Count > limit)
        {
            Told(came, Covered(runs));
            return false;
        }
        List<string> removed = TakeOut(runs);
        PutIn(came, read);
        if (came.Count > 0 || removed.Count > 0)
        {
            shown = null;
        }
        Told(came, removed);
        return true;
    }

    /// <summary>Raises <see cref="Changed"/> for files come and gone, if any.</summary>
    private void Told(List<string> came, List<string> gone)
    {
        if (came.Count > 0 || gone.Count > 0)
        {
            Changed?.Invoke(this, (came, gone));
        }
    }

    /// <summary>The files of the runs, in order, each once.</summary>
    private List<string> Covered(List<(int Start, int End)> runs)
    {
        List<string> covered = [];
        int reached = 0;
        foreach ((int start, int end) in Sorted(runs))
        {
            for (int i = Math.Max(start, reached); i < end; i++)
            {
                covered.Add(files[i]);
            }
            reached = Math.Max(reached, end);
        }
        return covered;
    }

    /// <summary>Whether a file is listed now and stays: not in a run about to be taken out.</summary>
    private bool Kept(string file, List<(int Start, int End)> runs)
    {
        int at = Array.BinarySearch(files, 0, count, file, WalkOrder.Instance);
        if (at < 0)
        {
            return false;
        }
        foreach ((int start, int end) in runs)
        {
            if (at >= start && at < end)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>The first file at a depth that is under a folder or after it in the walk's order, as the files of each
    /// depth under one folder lie together.</summary>
    private int FirstUnder(string folder, int level) =>
        Passenger.Core.Sorted.FirstNotBefore(count, (files, folder, level), static (under, at) => WalkOrder.BeforeUnder(under.files[at], under.folder, under.level));

    private static int Taken(List<(int Start, int End)> runs)
    {
        int taken = 0;
        int reached = 0;
        foreach ((int start, int end) in Sorted(runs))
        {
            taken += Math.Max(0, end - Math.Max(start, reached));
            reached = Math.Max(reached, end);
        }
        return taken;
    }

    private static List<(int Start, int End)> Sorted(List<(int Start, int End)> runs)
    {
        runs.Sort(static (x, y) => x.Start.CompareTo(y.Start));
        return runs;
    }

    /// <summary>Takes out the files of the runs, moving the rest up in one pass; those taken out, in order.</summary>
    private List<string> TakeOut(List<(int Start, int End)> runs)
    {
        List<string> removed = [];
        int write = 0;
        int read = 0;
        foreach ((int start, int end) in Sorted(runs))
        {
            int from = Math.Max(start, read);
            if (from >= end)
            {
                continue;
            }
            Move(read, write, from - read);
            write += from - read;
            for (int i = from; i < end; i++)
            {
                removed.Add(files[i]);
            }
            read = end;
        }
        if (removed.Count == 0)
        {
            return removed;
        }
        Move(read, write, count - read);
        write += count - read;
        Array.Clear(files, write, count - write);
        count = write;
        return removed;
    }

    private void Move(int from, int to, int length)
    {
        if (length > 0 && from != to)
        {
            Array.Copy(files, from, files, to, length);
            Array.Copy(letters, from, letters, to, length);
        }
    }

    /// <summary>Puts files in their places in the walk's order, sorted already, in one pass from the end, the arrays grown
    /// with room to spare only when they are full.</summary>
    private void PutIn(List<string> came, List<PathLetters> read)
    {
        if (came.Count == 0)
        {
            return;
        }
        int total = count + came.Count;
        if (total > files.Length)
        {
            int size = Spare(total);
            Array.Resize(ref files, size);
            Array.Resize(ref letters, size);
        }
        int i = count - 1;
        int j = came.Count - 1;
        for (int write = total - 1; j >= 0; write--)
        {
            if (i >= 0 && WalkOrder.Instance.Compare(files[i], came[j]) > 0)
            {
                files[write] = files[i];
                letters[write] = letters[i];
                i--;
            }
            else
            {
                files[write] = came[j];
                letters[write] = read[j];
                deepest = Math.Max(deepest, WalkOrder.Depth(came[j]));
                j--;
            }
        }
        count = total;
    }

    /// <summary>Room for so many files and some to come.</summary>
    private static int Spare(int files) => files + files / 8 + 16;

    /// <summary>A walk's files in the walk's order with their letters, in arrays with room to spare.</summary>
    private sealed record Listing(string[] Files, PathLetters[] Letters, int Count, int Deepest, bool Cut)
    {
        public static Listing Of(List<string> walked, int most)
        {
            string[] files = new string[Spare(walked.Count)];
            walked.CopyTo(files);
            // A link reached before the folder it leads to lists that folder's files earlier than its own place.
            for (int i = 1; i < walked.Count; i++)
            {
                if (WalkOrder.Instance.Compare(files[i - 1], files[i]) > 0)
                {
                    Array.Sort(files, 0, walked.Count, WalkOrder.Instance);
                    break;
                }
            }
            PathLetters[] letters = new PathLetters[files.Length];
            int deepest = 0;
            for (int i = 0; i < walked.Count; i++)
            {
                letters[i] = PathLetters.Of(files[i]);
                deepest = Math.Max(deepest, WalkOrder.Depth(files[i]));
            }
            return new(files, letters, walked.Count, deepest, walked.Count >= most);
        }
    }

    /// <summary>What came or went, as the disk has it now: the paths named (each with what was under it), and the files
    /// there now among them and in the folders made, sorted in the walk's order with their letters; or the whole folder to
    /// walk again.</summary>
    private sealed record Change(List<string> Gone, List<string> Came, List<PathLetters> Letters, bool Whole)
    {
        private static readonly Change Again = new([], [], [], Whole: true);

        /// <summary>Lists each folder named once, keeping only the entries named, and walks each folder among them as the
        /// walk of the whole folder would. A worker's.</summary>
        public static Change Read(string root, IReadOnlyCollection<string> comeOrGone)
        {
            string top = PathNames.Canonical(root);
            StringComparer namesIn = PathNames.NamesIn(top);
            List<string> gone = [];
            Dictionary<string, HashSet<string>> named = new(PathNames.Comparer);
            foreach (string path in comeOrGone)
            {
                ReadOnlySpan<char> relative = PathNames.Below(path, top);
                // A short name on Windows may stand for a file listed by its long one.
                if (relative.IsEmpty && PathNames.Same(path, top) || OperatingSystem.IsWindows() && MayBeShort(relative))
                {
                    return Again;
                }
                if (relative.IsEmpty)
                {
                    continue;
                }
                gone.Add(relative.ToString());
                string folder = Path.GetDirectoryName(path)!;
                if (!named.TryGetValue(folder, out HashSet<string>? names))
                {
                    named[folder] = names = new(namesIn);
                }
                names.Add(Path.GetFileName(path));
            }
            List<string> came = [];
            foreach ((string folder, HashSet<string> names) in named)
            {
                if (!PathNames.Same(folder, top) && IgnoredFolders.AnyIn(top, PathNames.Below(folder, top)))
                {
                    continue;
                }
                Listed(top, folder, names, came);
            }
            came.Sort(WalkOrder.Instance);
            List<PathLetters> letters = new(came.Count);
            foreach (string file in came)
            {
                letters.Add(PathLetters.Of(file));
            }
            return new(gone, came, letters, Whole: false);
        }

        /// <summary>Whether a name along a path may be an 8.3 alias the system made, which stands for a long name: at most
        /// eight letters then three after a dot, its first part ending in '~' and digits (PROGRA~1, NOTESF~2.TXT). A '~'
        /// anywhere else is the name's own (A.cs~RF71cb1793.TMP, the name a replace sets a file aside under; ~$Book.xlsx).</summary>
        private static bool MayBeShort(ReadOnlySpan<char> relative)
        {
            foreach (Range at in relative.SplitAny(PathNames.Separators))
            {
                ReadOnlySpan<char> name = relative[at];
                int dot = name.IndexOf('.');
                ReadOnlySpan<char> stem = dot < 0 ? name : name[..dot];
                int tilde = stem.LastIndexOf('~');
                if (tilde >= 0 && tilde < stem.Length - 1 && stem.Length <= 8 && name.Length - stem.Length <= 4
                    && !stem[(tilde + 1)..].ContainsAnyExceptInRange('0', '9'))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The entries of a folder that are named, as its listing has them: a file as the walk names it, a folder
        /// (but a link, whose files the walk lists where it leads) with every file under it.</summary>
        private static void Listed(string top, string folder, HashSet<string> names, List<string> came)
        {
            HashSet<string>.AlternateLookup<ReadOnlySpan<char>> asked = names.GetAlternateLookup<ReadOnlySpan<char>>();
            try
            {
                // Made, the listing opens the folder.
                FileSystemEnumerable<(string Name, bool Folder, bool Link)> entries = new(folder,
                    static (ref FileSystemEntry entry) => (entry.FileName.ToString(), entry.IsDirectory, entry.IsDirectory && FileLinks.Is(ref entry)),
                    Options)
                {
                    ShouldIncludePredicate = (ref FileSystemEntry entry) => asked.Contains(entry.FileName),
                };
                foreach ((string name, bool isFolder, bool link) in entries)
                {
                    string path = Path.Join(folder, name);
                    if (!isFolder)
                    {
                        if (!PathNames.IsSystemFile(name) && !FolderWalk.IsMomentary(name))
                        {
                            came.Add(PathNames.Below(path, top).ToString());
                        }
                    }
                    else if (!link && !IgnoredFolders.AnyIn(top, PathNames.Below(path, top)))
                    {
                        came.AddRange(FolderWalk.Below(top, path));
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Gone or shut: nothing of it is listed.
            }
        }

        /// <summary>Every entry, as the walk lists a folder.</summary>
        private static readonly EnumerationOptions Options = new() { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false };
    }

    /// <summary>The walk's order of files by their paths from the root: the shallower first, as the walk takes a folder's
    /// folders after every folder above them, then name by name, each compared as the walk sorts names.</summary>
    private sealed class WalkOrder : IComparer<string>
    {
        public static readonly WalkOrder Instance = new();

        private static readonly char Separator = System.IO.Path.DirectorySeparatorChar;

        public int Compare(string? x, string? y)
        {
            ReadOnlySpan<char> a = x;
            ReadOnlySpan<char> b = y;
            int byDepth = a.Count(Separator).CompareTo(b.Count(Separator));
            if (byDepth != 0)
            {
                return byDepth;
            }
            while (true)
            {
                int ia = a.IndexOf(Separator);
                int ib = b.IndexOf(Separator);
                int byName = (ia < 0 ? a : a[..ia]).SequenceCompareTo(ib < 0 ? b : b[..ib]);
                if (byName != 0 || ia < 0 || ib < 0)
                {
                    return byName;
                }
                a = a[(ia + 1)..];
                b = b[(ib + 1)..];
            }
        }

        public static int Depth(string path) => path.AsSpan().Count(Separator);

        public static bool IsUnder(string path, string folder) =>
            path.Length > folder.Length && path[folder.Length] == Separator && path.StartsWith(folder, StringComparison.Ordinal);

        /// <summary>Whether a file comes before every file at a depth under a folder: shallower, or of that depth and before
        /// the folder's names along its own.</summary>
        public static bool BeforeUnder(string path, string folder, int level)
        {
            int depth = Depth(path);
            if (depth != level)
            {
                return depth < level;
            }
            ReadOnlySpan<char> a = path;
            ReadOnlySpan<char> b = folder;
            while (true)
            {
                int ia = a.IndexOf(Separator);
                int ib = b.IndexOf(Separator);
                int byName = a[..ia].SequenceCompareTo(ib < 0 ? b : b[..ib]);
                if (byName != 0 || ib < 0)
                {
                    return byName < 0;
                }
                a = a[(ia + 1)..];
                b = b[(ib + 1)..];
            }
        }
    }

    /// <summary>The files under a folder, by their paths from it, left out as the index's are, or with <paramref name="everything"/>
    /// none left out, at most <paramref name="most"/> (the index's limit): what Find in Files reads of a directory the index
    /// holds none of, outside the open folder, or in a folder it passes over, whose own such folders are searched too (a
    /// package's node_modules within node_modules).</summary>
    internal static List<string> Walk(string root, int most = Limit, bool everything = false)
    {
        string top = PathNames.Canonical(root);
        List<string> found = [];
        foreach (string file in everything ? FolderWalk.Everything(top) : FolderWalk.Below(top))
        {
            if (found.Count == most)
            {
                break;
            }
            found.Add(file);
        }
        return found;
    }
}
