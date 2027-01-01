using System.Diagnostics;
using Passenger.Core;
using Passenger.Vcs;
using Passenger.Host;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>What changed in a folder while it was watched: the files created, changed, renamed or deleted, whether
/// any of that changed which files there are, whether a project or solution file was among them, and whether Git's
/// own state moved (a commit or checkout made elsewhere, a repository made or removed); and, apart from the files, the
/// restores written (each project's <c>obj/project.assets.json</c>), whatever ran them: the language server, a
/// terminal's dotnet, a build.</summary>
public sealed record FolderChanges(IReadOnlySet<string> Paths, bool Structure, bool Projects, bool Git)
{
    public IReadOnlySet<string> Restored { get; init; } = new HashSet<string>();

    /// <summary>The files and folders among <see cref="Paths"/> that came or went (created, deleted or renamed), each also
    /// as a walk names it, its folder's canonical path and its own name: what Go to File's index puts in or takes out.</summary>
    public IReadOnlySet<string> ComeOrGone { get; init; } = new HashSet<string>();

    /// <summary>The files among <see cref="Paths"/> written in place, or saved by Passenger, neither come nor gone: a change of
    /// a file's text, which the folder's index, following what comes and goes, never hears.</summary>
    public IEnumerable<string> Written => Paths.Where(path => !ComeOrGone.Contains(path));

    /// <summary>Whether the system lost changes (too many at once, as a large checkout makes) or a watch failed: what they
    /// were is not known, so everything shown from the folder is read again (the open files, the Explorer, the solution,
    /// Go to File's index). <see cref="Paths"/> then holds the folder itself, and what its record held that is gone.</summary>
    public bool Lost { get; init; }

    /// <summary>Whether the system said it lost changes, which the folders listed again find, all but a file rewritten in
    /// place where nothing else changed: the open files are each looked at, as few as they are.</summary>
    public bool Overflowed { get; init; }

    /// <summary>Whether the folder watched was itself gone as the changes were gathered, or had been, its watch ended with it:
    /// every file in it went, and what else changed is not known (<see cref="WatchedTree.Returned"/>).</summary>
    public bool Gone { get; init; }

    /// <summary>Whether a project's launch profiles (its <c>launchSettings.json</c>, a file-based program's <c>.run.json</c>)
    /// or the solution's (<c>.slnLaunch</c>, its <c>.user</c>) were among the files: the run configurations are made of them,
    /// and nothing the solution or the Explorer shows is.</summary>
    public bool LaunchProfiles { get; init; }
}

/// <summary>Watches a folder for what other programs change in it (a terminal's <c>git pull</c>, an agent's edits,
/// <c>dotnet new</c>), handing the changes over on the UI thread. Build output, dependencies and Git's folder are passed
/// over, except Git's folder come or gone, what says its state moved (<see cref="GitState.Moves"/>), a linked
/// worktree's there (<see cref="Vcs.GitWatcher.WorktreeMoves"/>) and a restore's
/// assets; where each folder is watched on its own (Linux), they are never watched at all but for Git's and each obj
/// itself, and a folder made later is watched as it appears, what was written in it before then taken as made with it. A
/// burst's lost changes are found as <see cref="WatchedTree"/> finds them.</summary>
public sealed class FolderWatcher : WatchedTree
{
    /// <summary>How long after a save its file's events are taken for the save's own.</summary>
    private static readonly TimeSpan OwnWriteHeard = TimeSpan.FromSeconds(5);

    /// <summary>How late the system's own word of a change the IDE made itself (a save landed, a folder moved) may come
    /// behind it (<see cref="WatchLag"/>): so long a save taken in as it landed passes over it.</summary>
    public static readonly TimeSpan OwnEchoes = TimeSpan.FromMinutes(5);

    /// <summary>The file a restore writes in a project's obj (or, with UseArtifactsOutput, in artifacts/obj/Project).</summary>
    private const string Assets = "project.assets.json";

    private readonly string folder;
    private readonly HashSet<string> paths = new(StringComparer.Ordinal);
    private readonly HashSet<string> restored = new(StringComparer.Ordinal);
    private readonly HashSet<string> comeOrGone = new(StringComparer.Ordinal);
    /// <summary>Until when each file's events are taken for a save's own, by its canonical path.</summary>
    private readonly Dictionary<string, Deadline> ownWrites = new(StringComparer.Ordinal);

    /// <summary>Each file a save wrote, taken in as it landed, by its canonical path: its last write then, and until when a
    /// change of it seen is passed over while the file still stands as written.</summary>
    private readonly Dictionary<string, (DateTime Written, Deadline Until)> landed = new(StringComparer.Ordinal);
    private bool projects;
    private bool launchProfiles;
    private bool git;
    private int outOfWatches;

    public FolderWatcher(string folder, FolderWatching watching)
        : base(folder, watching, watching.EachFolder)
    {
        this.folder = folder;
        FileText.Writing += OnWriting;
        FileText.Wrote += OnWrote;
        Begin();
    }

    protected override string Shown => "The folder's watcher";

    protected override bool HearsAbove => true;

    /// <summary>A file Passenger is saving: its events in the next moments are its content changing, not a new file.
    /// The saves heard of longer ago than that are let go here, so the watcher keeps only its last moments' saves.</summary>
    private void OnWriting(string path)
    {
        string canonical = PathNames.Canonical(path);
        lock (Gate)
        {
            long now = Stopwatch.GetTimestamp();
            foreach ((string written, Deadline until) in ownWrites)
            {
                if (until.PassedAt(now))
                {
                    // A dictionary's enumeration survives a removal (since .NET Core 3.0).
                    ownWrites.Remove(written);
                }
            }
            ownWrites[canonical] = Deadline.In(OwnWriteHeard, now);
        }
    }

    /// <summary>A save landed: its file under the folder is taken in at once, as written, rather than when the system's
    /// watcher says so, which may be minutes behind under load (macOS's); what it says of the file later, while the file
    /// stands as the save left it, is passed over.</summary>
    private void OnWrote(string path, byte[]? before, byte[]? bytes)
    {
        string canonical = PathNames.Canonical(path);
        if (!PathNames.IsUnder(canonical, folder) || IsDisposed)
        {
            return;
        }
        TakeWritten(canonical);
        DateTime written = Written(canonical);
        lock (Gate)
        {
            long now = Stopwatch.GetTimestamp();
            foreach ((string saved, (DateTime _, Deadline until)) in landed)
            {
                if (until.PassedAt(now))
                {
                    landed.Remove(saved);
                }
            }
            landed[canonical] = (written, Deadline.In(OwnEchoes, now));
        }
    }

    /// <summary>Whether a change seen of a file is a save's taken in already, the file standing as the save left it.</summary>
    private bool Echoes(string canonical)
    {
        DateTime written;
        lock (Gate)
        {
            if (!landed.TryGetValue(canonical, out (DateTime Written, Deadline Until) save) || save.Until.Passed)
            {
                return false;
            }
            written = save.Written;
        }
        return Written(canonical) == written;
    }

    /// <summary>Raised on the UI thread with what changed since the last time.</summary>
    public event EventHandler<FolderChanges>? Changed;

    public override void Dispose()
    {
        FileText.Writing -= OnWriting;
        FileText.Wrote -= OnWrote;
        base.Dispose();
    }

    /// <summary>The person hears once for the folder opened that its watches ran out, not once for each folder.</summary>
    protected override void Unwatched(string at, Exception error)
    {
        if (OutOfWatches(error) is { } advice && Interlocked.Exchange(ref outOfWatches, 1) == 0)
        {
            IdeErrors.Report(new IOException(advice, error));
        }
    }

    /// <summary>Whether a folder is watched where each is watched on its own: the open folder and the kept folders under
    /// it, of Git's store only its top, the folders its state is kept in (<see cref="GitState.Keeps"/>), and the
    /// folders of its linked worktrees, which say what each has checked out, and of
    /// build output only the folders a restore writes its assets in (<see cref="HoldsRestores"/>).</summary>
    protected override bool Kept(string path)
    {
        ReadOnlySpan<char> parts = PathNames.Below(path, folder);
        if (parts.IsEmpty)
        {
            return path == folder;
        }
        ReadOnlySpan<char> first = First(parts, out ReadOnlySpan<char> rest);
        return first.SequenceEqual(".git") ? First(parts, out _).Length == parts.Length || GitState.Keeps(First(rest, out _)) || Vcs.GitWatcher.HoldsWorktrees(rest)
            : !IgnoredFolders.AnyIn(folder, parts) || HoldsRestores(parts);
    }

    /// <summary>Whether a folder of build output is where a restore writes its assets, or above it to see that made: a
    /// project's obj itself, an older one's folder there (<see cref="MSBuildNames.RestoredApart"/>), UseArtifactsOutput's artifacts,
    /// artifacts/obj and artifacts/obj/Project, and a Godot project's .godot/mono/temp/obj (<see cref="HoldsGodotRestores"/>).</summary>
    private bool HoldsRestores(ReadOnlySpan<char> parts)
    {
        if (HoldsGodotRestores(parts))
        {
            return true;
        }
        bool two = Last(parts, out ReadOnlySpan<char> above, out ReadOnlySpan<char> last);
        bool three = Last(above, out ReadOnlySpan<char> aboveSecond, out ReadOnlySpan<char> second);
        Last(aboveSecond, out ReadOnlySpan<char> aboveThird, out ReadOnlySpan<char> third);
        int output = three && Is(second, "obj", aboveSecond) && Is(third, "artifacts", aboveThird) ? 3
            : two && Is(last, "obj", above) && Is(second, "artifacts", aboveSecond) ? 2
            : two && Is(last, MSBuildNames.RestoredApart, above) && Is(second, "obj", aboveSecond) ? 2
            : Is(last, "artifacts", above) || Is(last, "obj", above) ? 1
            : 0;
        return output > 0 && !IgnoredFolders.AnyIn(folder, output switch { 3 => aboveThird, 2 => aboveSecond, _ => above });
    }

    /// <summary>Whether a folder is Godot.NET.Sdk's obj under a project's .godot (.godot/mono/temp/obj), or one above it down
    /// from .godot, the folders before .godot none passed over.</summary>
    private bool HoldsGodotRestores(ReadOnlySpan<char> parts)
    {
        ReadOnlySpan<char> below = parts;
        ReadOnlySpan<char> before = [];
        while (true)
        {
            ReadOnlySpan<char> name = First(below, out ReadOnlySpan<char> rest);
            if (Is(name, IgnoredFolders.GodotCache, before))
            {
                break;
            }
            if (rest.IsEmpty)
            {
                return false;
            }
            before = parts[..(parts.Length - rest.Length - 1)];
            below = rest;
        }
        ReadOnlySpan<char> above = before;
        foreach (string expected in (string[])[IgnoredFolders.GodotCache, "mono", "temp", "obj"])
        {
            ReadOnlySpan<char> name = First(below, out ReadOnlySpan<char> rest);
            if (!Is(name, expected, above))
            {
                return false;
            }
            if (rest.IsEmpty)
            {
                return before.IsEmpty || !IgnoredFolders.AnyIn(folder, before);
            }
            above = parts[..(parts.Length - rest.Length - 1)];
            below = rest;
        }
        return false;
    }

    /// <summary>Whether a path, by its names from the open folder, is a restore's assets, which the rest of build output's
    /// files are not.</summary>
    private bool IsRestore(ReadOnlySpan<char> parts)
    {
        if (!Last(parts, out ReadOnlySpan<char> above, out ReadOnlySpan<char> last) || !last.SequenceEqual(Assets))
        {
            return false;
        }
        bool three = Last(above, out ReadOnlySpan<char> aboveSecond, out ReadOnlySpan<char> second);
        Last(aboveSecond, out ReadOnlySpan<char> aboveThird, out ReadOnlySpan<char> third);
        return Is(second, "obj", aboveSecond) || three && Is(third, "obj", aboveThird);
    }

    /// <summary>Whether a name below the names <paramref name="above"/> from the open folder is <paramref name="named"/>,
    /// read as <see cref="IgnoredFolders"/> reads the folders it passes over.</summary>
    private bool Is(ReadOnlySpan<char> name, string named, ReadOnlySpan<char> above) => FolderNames.Same(name, named, folder, above);

    /// <summary>A path's first name and the names after it.</summary>
    private static ReadOnlySpan<char> First(ReadOnlySpan<char> parts, out ReadOnlySpan<char> rest)
    {
        int at = parts.IndexOfAny(PathNames.Separators);
        rest = at < 0 ? [] : parts[(at + 1)..];
        return at < 0 ? parts : parts[..at];
    }

    /// <summary>A path's last name and the names before it; false when it has one name alone.</summary>
    private static bool Last(ReadOnlySpan<char> parts, out ReadOnlySpan<char> above, out ReadOnlySpan<char> last)
    {
        int at = parts.LastIndexOfAny(PathNames.Separators);
        above = at < 0 ? [] : parts[..at];
        last = at < 0 ? parts : parts[(at + 1)..];
        return at >= 0;
    }

    /// <summary>What the system saw at a path, by its names from the open folder read in place, so the events of what is
    /// passed over (build output, dependencies, Git's objects) cost no string; only those kept are made canonical. Git's
    /// and a restore's are taken apart and count toward no burst.</summary>
    protected override Notice Noticed(string path, bool created)
    {
        if (FolderWalk.IsMomentary(path))
        {
            return default;
        }
        ReadOnlySpan<char> parts = PathNames.Below(path, folder);
        bool inGit = First(parts, out ReadOnlySpan<char> rest).SequenceEqual(".git");
        if (inGit)
        {
            // Git's folder itself come or gone is a repository made or removed (git init, a clone, its .git moved away).
            bool moved = rest.IsEmpty ? created : GitState.Moves(First(rest, out _)) || Vcs.GitWatcher.WorktreeMoves(rest);
            return moved ? new Notice(Takes: true, Counts: false, Canonical: null) : default;
        }
        if (IsRestore(parts))
        {
            return new Notice(Takes: true, Counts: false, PathNames.Canonical(path));
        }
        // A passed-over folder itself, come or gone, is its parent changing; what changes in it is never followed.
        if (IgnoredFolders.AnyIn(folder, parts) && !(created && !IgnoredFolders.AnyIn(folder, Above(parts))))
        {
            return default;
        }
        string canonical = PathNames.Canonical(path);
        if (Echoes(canonical))
        {
            return default;
        }
        return new Notice(Takes: true, Counts: true, canonical, created ? PathNames.Walked(path, canonical) : null);
    }

    /// <summary>Takes in a change under the gate: Git's state moved, a restore written, or a kept path changed, with what it
    /// changes (which files there are, the projects, the launch profiles).</summary>
    protected override void Take(string path, bool created, Notice notice)
    {
        if (notice.Canonical is not { } canonical)
        {
            git = true;
            return;
        }
        if (!notice.Counts)
        {
            restored.Add(canonical);
            return;
        }
        paths.Add(canonical);
        // A save moves its temporary file over the file: a change, not a file come or gone.
        bool saved = ownWrites.TryGetValue(canonical, out Deadline until) && !until.Passed;
        if (created && !saved)
        {
            comeOrGone.Add(canonical);
            if (notice.Named is { } named)
            {
                comeOrGone.Add(named);
            }
        }
        projects |= IsReadFor(path);
        launchProfiles |= Path.GetFileName(path.AsSpan()).Equals(Run.LaunchProfile.SettingsFile, StringComparison.OrdinalIgnoreCase)
            || path.EndsWith(".run.json", StringComparison.OrdinalIgnoreCase) || SolutionLaunch.IsFile(path) || RunsFile.IsFile(path);
    }

    /// <summary>A path's names but its last.</summary>
    private static ReadOnlySpan<char> Above(ReadOnlySpan<char> parts)
    {
        Last(parts, out ReadOnlySpan<char> above, out _);
        return above;
    }

    /// <summary>Whether a file is a solution, project, props or targets file, or a shared project's or its items file, which
    /// the folder is read again for as it is written, but a project's own file, which only its evaluation reads again; come
    /// or gone, the folder's index weighs it against what the read found (<see cref="ProjectSession.ProjectsCameOrWent"/>).</summary>
    public static bool IsReadFor(string path) =>
        WorkspaceModel.IsSolution(path) || WorkspaceModel.IsProjectFile(path) || PathNames.HasExtension(path, [".props", ".targets", SharedProjects.Extension, EvaluatedItem.SharedItemsExtension]);

    /// <summary>A file taken in as come that was written: a change of its text, which changes no folder's files.</summary>
    protected override void TakeAsWritten(Notice made)
    {
        comeOrGone.Remove(made.Canonical!);
        if (made.Named is { } named)
        {
            comeOrGone.Remove(named);
        }
    }

    protected override FolderChanges? Gathered(bool lost, bool overflowed)
    {
        FolderChanges changes = new(new HashSet<string>(paths, StringComparer.Ordinal), Structure: comeOrGone.Count > 0, projects, git)
        {
            Restored = new HashSet<string>(restored, StringComparer.Ordinal),
            ComeOrGone = new HashSet<string>(comeOrGone, StringComparer.Ordinal),
            Lost = lost,
            Overflowed = overflowed,
            Gone = TakeTopWent() | !Directory.Exists(folder),
            LaunchProfiles = launchProfiles,
        };
        paths.Clear();
        restored.Clear();
        comeOrGone.Clear();
        projects = launchProfiles = git = false;
        return changes.Paths.Count > 0 || changes.Restored.Count > 0 || changes.Git || changes.Overflowed || changes.Gone ? changes : null;
    }

    /// <summary>On the UI thread below input, as a load's writes into every project's obj make a stream of them, unless the
    /// watcher was disposed meanwhile.</summary>
    protected override void Hand(FolderChanges changes) => UiThread.Post(() =>
    {
        if (!IsDisposed)
        {
            Changed?.Invoke(this, changes);
        }
    }, Avalonia.Threading.DispatcherPriority.Background);

    /// <summary>Behind the batches, at their own priority: whoever waits on a look asks the window's thread above it, and
    /// would be answered before what the look found.</summary>
    protected override void OnceTaken(Action then) => UiThread.Post(then, Avalonia.Threading.DispatcherPriority.Background, dropped: then);
}
