using System.Diagnostics;
using System.Globalization;
using Passenger.App.Containers;
using Passenger.App.Mcp;
using Passenger.App.Templates;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;
using Passenger.Workspace;

namespace Passenger.App.Vcs;

/// <summary>The open folder's Git working tree as the window shows it: the branch, the changed files, each open file's
/// change bars against the last commit, and committing, pushing, switching branches and rolling back, after which the
/// open files take what is on disk again. Its folder's session's: disposed with it, it lets go of the open files. A
/// UI-thread object.</summary>
public sealed class VcsController : IDisposable
{
    /// <summary>How long typing pauses before an annotated file is blamed again: a git each time, so longer.</summary>
    private static readonly TimeSpan BlameDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>What a commit's work is held under, which the Commit window's button starts and no action names.</summary>
    public const string Committing = "vcs.commit";

    /// <summary>The window's work under way, which a push, update, fetch or commit shows itself in from its first moment
    /// until it ends: null with no window to show it in.</summary>
    public ActionWork? Work { get; set; }

    private readonly Dictionary<OpenDocument, Tracked> documents = [];

    /// <summary>Files' bytes in the commit <see cref="textsOf"/> (null before the first commit), which a read sets once
    /// it has found HEAD since the folder opened (<see cref="textsRead"/>). They are kept until HEAD names another, so a
    /// refresh that finds it where it was reads none of them again.</summary>
    private readonly Dictionary<string, HeadBytes> heads = [];
    private string? textsOf;
    private bool textsRead;
    private readonly List<(string From, string To)> moves = [];

    /// <summary>Where each file the last status lists as renamed came from, by its path now: a rename git was told of
    /// wherever it was made (git mv in a terminal, a move here in an earlier session), which its bars, diff and rollback
    /// compare with.</summary>
    private Dictionary<string, string> renamed = new(PathNames.Comparer);

    /// <summary>The files the last status lists as untracked, which the last commit has nowhere, whatever was moved here.</summary>
    private HashSet<string> untracked = new(PathNames.Comparer);

    private Git? git;
    private int opened;
    private TaskCompletionSource? opening;

    /// <summary>Canceled as the folder is left, ending the git of a lookup of its working tree still under way: one that
    /// went on would keep the folder in use, which Windows then neither deletes nor moves.</summary>
    private readonly CancellationTokenSource leaving = new();

    /// <summary>Reads go one at a time, so an older read never lands after a newer one (a save's status after the
    /// commit's); those asked for while one runs are one read when it ends, answered together, reading the history
    /// too when any of them asked for it.</summary>
    private bool reading;
    private TaskCompletionSource? asked;
    private bool historyAsked;

    /// <summary>How long a read asked by a change in the folder waits after the last read ended, at least, as long as that
    /// read took where it took longer: a program writing in the folder without pause has the status read about once a
    /// second, git working half the time at most in a repository whose status takes longer, where each read began as the
    /// last ended. The first after a quiet spell goes at once, as does one the window asks for itself.</summary>
    private static readonly TimeSpan ReadPause = TimeSpan.FromSeconds(1);

    /// <summary>When the last read ended (<see cref="Stopwatch.GetTimestamp"/>'s), and how long it took.</summary>
    private long lastReadEnded;
    private TimeSpan lastReadTook;

    /// <summary>Whether a read waiting is asked for by the window itself (a save, a refresh, Git's own state moved), so it
    /// goes at once; and what ends a pause under way for one asked so.</summary>
    private bool askedAtOnce;
    private TaskCompletionSource? hurry;

    /// <summary>What git ignored at the last status read, below the working tree's top in forward slashes, a folder ignored
    /// whole named alone: a change there alone asks no read.</summary>
    private HashSet<string> ignored = new(PathNames.Comparer);

    /// <summary>The working tree the open folder is in, or null when it is in none.</summary>
    public Git? Repository => git;

    /// <summary>The tops of other repositories under this one's, whose files its status leaves to them: a repository the
    /// open folder holds beside its own.</summary>
    public IReadOnlyList<string> LeftOut { get; set; } = [];

    /// <summary>A repository as the window names it: its top folder's name.</summary>
    public static string NameOf(Git repository) => Path.GetFileName(Path.TrimEndingDirectorySeparator(repository.Root));

    /// <summary>The signatures of the commits the window shows, read as they are shown.</summary>
    public CommitSignatures Signatures { get; } = new();

    /// <summary>Whether commits made here are signed off (--signoff), as the folder keeps it: the Commit window's Sign-off,
    /// which git_commit follows too.</summary>
    public bool SignOff
    {
        get => signOff;
        set
        {
            if (signOff != value)
            {
                signOff = value;
                KeptChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private bool signOff;

    /// <summary>Whether the Commit window and the Git window's lists of changed files list them under their folders, as the
    /// folder keeps it (Group by Directory).</summary>
    public bool GroupsByDirectory
    {
        get => groupsByDirectory;
        set
        {
            if (groupsByDirectory != value)
            {
                groupsByDirectory = value;
                KeptChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private bool groupsByDirectory;

    /// <summary>Raised when <see cref="SignOff"/>, <see cref="GroupsByDirectory"/> or <see cref="Returning"/> changes, for the
    /// folder to keep them.</summary>
    public event EventHandler? KeptChanged;

    /// <summary>Why git cannot read the folder's repository: it refused the one the folder is in (one another user owns,
    /// until safe.directory names it), in git's words, or it is not installed (<see cref="GitMissing"/>); null when it
    /// took one or found none. Each read looks again, so the window follows once git lets it in or is installed.</summary>
    public Words? Refused { get; private set; }

    /// <summary>Whether git is not installed, so whether the folder is in a repository is not known.</summary>
    public bool GitMissing { get; private set; }

    /// <summary>What is said where Git is asked for and the window has none: why git cannot read one, where it cannot.</summary>
    public Words NoRepository => Refused ?? Refusals.NoRepository;

    /// <summary>Why nothing goes to a remote or comes from one (Push, Fetch, Update Project, a branch's Update and Push…, a
    /// remote's branch deleted): the repository is in a folder not trusted, where git reaches no remote, as it could not
    /// be kept from running what the repository's settings for one name (<see cref="UntrustedGit"/>); null otherwise.</summary>
    public Words? WhyNotRemote => WhyNotUntrusted;

    /// <summary>Why nothing is rebased and no worktree removed: the repository is in a folder not trusted, and a rebase runs a
    /// list, and a removal a git, that settings of its own lead; null otherwise.</summary>
    public Words? WhyNotUntrusted => git is { } repository && !WorkspaceTrust.Trusts(repository.Root) ? Refusals.Untrusted : null;

    /// <summary>Why Rollback cannot put <paramref name="changes"/> back: in a folder not trusted, git would write out one it
    /// stores through a filter, which runs only once the folder is trusted (<see cref="FileChange.Unfiltered"/>), as the last
    /// status read them; null where it can. A file added or unversioned is put back without git writing it.</summary>
    public Words? WhyNotRollback(IReadOnlyList<FileChange> changes) =>
        changes.Where(c => c.Kind is not (ChangeKind.Unversioned or ChangeKind.Added)).Select(c => c.Unfiltered).FirstOrDefault(why => why is not null);

    /// <summary>Why the changes cannot be stashed: in a folder not trusted, git would store one it stores through a filter,
    /// and write it out again from the head, as the last status read them; null where they can be.</summary>
    public Words? WhyNotStash => Changes.Select(c => c.Unfiltered).FirstOrDefault(why => why is not null);

    /// <summary>Why a branch cannot be checked out by its name (a local one, or a remote's one would be made from): in a
    /// folder not trusted, git would write out a file it stores through a filter; null where it can.</summary>
    public async Task<Words?> WhyNotCheckoutAsync(string branch) => git is { } repository ? await repository.WhyNotCheckedOutAsync(branch) : null;

    /// <summary><see cref="WhyNotCheckoutAsync"/> of the branches panel's Checkout (<see cref="CheckoutRefAsync"/>).</summary>
    public async Task<Words?> WhyNotCheckoutRefAsync(BranchInfo branch, IReadOnlyList<BranchInfo> all)
    {
        if (git is not { } repository)
        {
            return null;
        }
        if (branch.CheckedOutElsewhere is { } worktree)
        {
            return Refusals.InWorktree(branch.Name, worktree);
        }
        string? local = branch.Kind == RefKind.Local ? branch.Name : branch.Kind == RefKind.Remote ? LocalOf(branch, all) : null;
        if (local is null && IsOfNoRemote(branch))
        {
            return Refusals.TrackedNowhere(branch.Name);
        }
        return local is not null ? await repository.WhyNotCheckedOutAsync(local) : await repository.WhyNotSwitchedAsync(branch.Ref.FullName);
    }

    /// <summary>Why a stash cannot be applied: in a folder not trusted, git would write out a file it stores through a
    /// filter; null where it can.</summary>
    public async Task<Words?> WhyNotUnstashAsync(StashInfo stash) => git is { } repository ? await repository.WhyNotUnstashedAsync(stash) : null;

    /// <summary>The open folder, whose working tree each read looks for again while the window has none (git refused it,
    /// is not installed, or found none: one made since, by git init in a terminal or a clone, is taken), and a read after
    /// Git's own state moved looks for again where it has one (one removed, or another put in its place, is let go).</summary>
    private string? lookIn;

    /// <summary>Whether the next read looks for the working tree again though the window has one: Git's state moved.</summary>
    private bool lookAgain;

    /// <summary>Whether the open folder was trusted as its working tree was looked for: a read once that changed looks for
    /// it again, as git takes the tree a repository's settings name only in a folder trusted (<see cref="UntrustedGit"/>).</summary>
    private bool foundTrusted;

    /// <summary>The branch checked out, or null on a detached head or outside a working tree.</summary>
    public string? Branch { get; private set; }

    /// <summary>What the window calls what is checked out: the branch; while one is rebased, on a detached head, that branch
    /// and that it is; else that the head is detached.</summary>
    public Words BranchNamed => Branch is { } branch ? Words.Verbatim(branch)
        : Merge is { Operation: MergeOperation.Rebase, Theirs: { } rebased } && rebased != MergeState.DetachedHead ? VcsWords.BranchRebasing(Words.Verbatim(rebased))
        : VcsWords.DetachedHead;

    /// <summary>The upstream the branch tracks as git shortens it (origin/main), as the last status read it; null where it
    /// tracks none.</summary>
    public string? Upstream { get; private set; }

    /// <summary>How many commits the branch has that its upstream lacks, and the upstream has that it lacks, as the remote's
    /// branch was last fetched; null where it tracks none or its upstream is gone. Counted again only once the history
    /// moved (<see cref="DivergenceCounts"/>), never for a save.</summary>
    public (int Ahead, int Behind)? Divergence { get; private set; }

    /// <summary>How many times git has counted the commits between the branch and its upstream.</summary>
    public int DivergenceCounts { get; private set; }

    /// <summary>What the last count was of, and what it found.</summary>
    private ((Git Tree, string? Branch, string Upstream, UInt128? Refs) Of, (int Ahead, int Behind)? Found)? counted;

    /// <summary>The changed and new files, as the last status read them, but the unversioned files a test framework wrote
    /// as its own output (<see cref="IgnoredFolders.InToolOutput"/>).</summary>
    public IReadOnlyList<FileChange> Changes { get; private set; } = [];

    /// <summary>Why git could not say what changed as it was last asked, the changes then those it said before; null once it has.</summary>
    public Words? Unread { get; private set; }

    /// <summary>The top of the working tree whose status <see cref="Changes"/> are, read whole; null before one is read.</summary>
    public string? ChangesOf { get; private set; }

    /// <summary>The submodules the repository declares, by their full paths, as the last status read them.</summary>
    public IReadOnlyList<string> Submodules { get; private set; } = [];

    /// <summary>The files in conflict, as the last status read them (each also among <see cref="Changes"/>).</summary>
    public IReadOnlyList<GitConflict> Conflicts { get; private set; } = [];

    /// <summary>The files whose conflicts were solved in the merge, or the like, under way, which can be opened again until it
    /// is committed.</summary>
    public IReadOnlyList<string> SolvedConflicts { get; private set; } = [];

    /// <summary>What the tree is in the middle of (a merge, a rebase), as the last status found it.</summary>
    public MergeState Merge { get; private set; } = MergeState.Idle;

    /// <summary>The files Abort would take a person's uncommitted changes of, but for the conflicts themselves: of a rebase, whose abort puts every tracked file
    /// back, each changed one but those the commit under way staged itself (named too where git can't tell which); else those changed since they were staged.</summary>
    /// <param name="unsaved">The files open with changes not saved yet.</param>
    public async Task<IReadOnlyList<string>> AbortTakesAsync(IReadOnlyCollection<string> unsaved)
    {
        HashSet<string> open = new(unsaved, PathNames.Comparer);
        if (Merge.Operation is not MergeOperation.Rebase || git is not { } repository)
        {
            return [.. Changes.Where(c => c.Staged is StagedState.Part || c.Staged is StagedState.Whole && open.Contains(c.Path)).Select(c => c.Path)];
        }
        HashSet<string> staged = new(PathNames.Comparer);
        string[] tracked = [];
        try
        {
            staged.UnionWith((await BackgroundWork.Run(repository.PickedAsync)).Select(f => Path.Combine(repository.Root, f.Replace('/', Path.DirectorySeparatorChar))));
            tracked = [.. (await IndexEntriesAsync([.. open.Where(path => !Changes.Any(c => PathNames.Same(c.Path, path)))])).Where(e => e.Entry is not null).Select(e => e.Path)];
        }
        catch (GitUnreadException unread)
        {
            IdeErrors.Write($"What a rebase's abort takes could not be read whole: {unread.Message}");
        }
        HashSet<string> conflicts = new(Conflicts.Select(c => c.Path), PathNames.Comparer);
        return [.. Changes.Where(c => c.Kind is not ChangeKind.Unversioned && !conflicts.Contains(c.Path)
            && (c.Staged is not StagedState.Whole || open.Contains(c.Path) || !staged.Contains(c.Path))).Select(c => c.Path).Concat(tracked).Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The conflicts' two sides in their words, for what the tree is in the middle of.</summary>
    public ConflictSides Sides => Merge.Sides(unstashed, putBack);

    /// <summary>The stash an unstash with conflicts applied, which names the sides until they are resolved.</summary>
    private string? unstashed;

    /// <summary>Git's name of the stash of changes set aside for a merge or rebase that finished, whose putting back is in conflict.</summary>
    private string? putBack;

    /// <summary>How many reads of the status have begun.</summary>
    private long readsBegun;

    /// <summary>The reads begun when the last unstash's git ended (all of them while it runs): only a read begun after
    /// it can find its conflicts resolved, as one begun before may have read the tree before git wrote them.</summary>
    private long readsBeforeUnstash;

    /// <summary>Raised when an operation (an update, an unstash, a cherry-pick, a rebase continued) stopped for
    /// conflicts.</summary>
    public event EventHandler? ConflictsFound;

    /// <summary>Raised when the branch or the changed files have been read again.</summary>
    public event EventHandler? Changed;

    /// <summary>How many reads of the status have begun, and how many of them waited for <see cref="ReadPause"/> first.</summary>
    public long StatusReads => readsBegun;

    public long PausedReads { get; private set; }

    /// <summary>How many times git has been asked for last-commit texts: once for all the open files together when HEAD
    /// moves, once for each file looked at since, and never by a refresh that finds HEAD where it was.</summary>
    public int HeadReads { get; private set; }

    /// <summary>How many times an open file's text has been compared with its last commit's: once after each pause in
    /// typing and each new last-commit text, never again for a popup, a rollback or a diff of the text its bars are of.</summary>
    public int Comparisons { get; private set; }

    /// <summary>The most memory one comparison has taken, in bytes allocated on its thread: a few times the file's text,
    /// however much of it differs.</summary>
    public long LargestComparison { get; private set; }

    /// <summary>The memory the latest comparison took, in bytes allocated on its thread: after the first of a text, a
    /// reference a line and the lines changed since the one before.</summary>
    public long LastComparison { get; private set; }

    /// <summary>Raised after the whole tree was read again, as after a commit, a checkout or an update, when the
    /// history may have moved too (a save alone changes only the files).</summary>
    public event EventHandler? Refreshed;

    /// <summary>The history moved (a commit, a checkout, a fetch, a reset), so the log is read again; raised after Refreshed
    /// when it did, never for a save.</summary>
    public event EventHandler? HistoryChanged;

    /// <summary>The refs' hash, HEAD's commit and the linked worktrees (<see cref="Git.LinkedWorktreesStamp"/>) as the
    /// history was last read: a worktree made, removed or checked out anew moves no ref, yet the branches and the log list it.</summary>
    private (UInt128 Refs, string? Head, string Worktrees)? knownHistory;

    /// <summary>The repository, and what says its state moved as every read since the last of the history found it
    /// (<see cref="Git.StateHeld"/>, written when <see cref="Git.StateWritten"/> says): what is heard of it later says nothing
    /// new while it is the same, whoever moved it. Null once it moved as it was read, or before a read of the status alone,
    /// so what is shown may be of a state between.</summary>
    private (Git Repository, UInt128 Written, UInt128 State)? historyState;

    /// <summary>The read under way, done once it has ended; null with none.</summary>
    private Task? underWay;

    /// <summary>Whether Git's own state moving is heard, by the folder watcher where Git's folder is the open folder's .git
    /// and by <see cref="gitWatchers"/> where it is elsewhere, so files changed alone leave the history unread.</summary>
    private bool historyHeard;

    /// <summary>Git's folders outside the open folder (a linked worktree's and its common folder, a submodule's, the
    /// repository's above a folder opened below its top), watched for Git's own state moving.</summary>
    private readonly List<GitWatcher> gitWatchers = [];

    /// <summary>The watchers of Git's folders outside the open folder.</summary>
    public IReadOnlyList<GitWatcher> GitWatchers => gitWatchers;

    /// <summary>Has each watcher of Git's folders outside the open folder look again, off the window's thread, for what the
    /// system dropped without a word (<see cref="WatchedTree.LookAgainAsync"/>), as the window comes in front: done once
    /// what they found is handed over.</summary>
    public Task WatchersLookAgainAsync()
    {
        UiThread.Check();
        return Task.WhenAll(gitWatchers.Select(watcher => watcher.LookAgainAsync()));
    }

    /// <summary>How Git's folders outside the open folder are watched: the session's way.</summary>
    public FolderWatching Watching { get; set; } = FolderWatching.Platform;

    /// <summary>What happened, for the status bar: what is under way (a push), and each operation's outcome in the words
    /// it returns them in (a commit made, a push refused and git's reason).</summary>
    public event EventHandler<Words>? Message;

    /// <summary>A commit, an update, a rollback, a stash or a change of branch is running. Another is refused until it
    /// ends, since git's index lock would fail it halfway (a double-click on Commit).</summary>
    public bool IsBusy { get; private set; }

    /// <summary>Raised when <see cref="IsBusy"/> changes, for the buttons that start one.</summary>
    public event EventHandler? BusyChanged;

    /// <summary>Done once nothing runs: what follows from an operation's end (the rebase offered to go on once the last
    /// conflict is resolved) waits for it, rather than being refused as busy.</summary>
    public Task Idle => IsBusy ? (idle ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task : Task.CompletedTask;

    private TaskCompletionSource? idle;

    /// <summary>Saves every open file and waits for the saves still landing, run before anything git does to the files (a
    /// commit, a checkout, a stash, a rollback, an update): what is committed is what the editor shows, and nothing unsaved
    /// is left behind for the next save to write over what git put there. Null once all are on disk, else why not, and git
    /// is not run.</summary>
    public Func<Working?, CancellationToken, Task<Words?>>? SaveFirst { get; set; }

    private async Task<Words?> SavedFirstAsync(Working? work = null) =>
        SaveFirst is { } save ? await save(work, work?.Stopping ?? CancellationToken.None) : null;

    /// <summary>Names what an operation does to the files, for Local History, by its activity's name (Git checkout,
    /// Rollback, Update from VCS): what it changes is kept under that name until the hold is disposed.</summary>
    public Func<Words, IDisposable?>? Activity { get; set; }

    /// <summary>Names what is done to the files given alone in Local History until disposed, however late the folder's watcher hears of
    /// it: what is known to write just those.</summary>
    public Func<Words, IReadOnlyList<string>, IDisposable?>? ActivityOver { get; set; }

    /// <summary>Has Local History read the files a Git operation is about to write (a checkout's, an update's, a stash's, a
    /// resolution's, a rollback's: <see cref="Git.Writing"/>) as they stand, so what it writes over each is kept as a change
    /// from that, under its activity's name.</summary>
    public Func<IReadOnlyList<string>, Task>? LookFirst { get; set; }

    private Task LookedFirstAsync(IReadOnlyList<string> paths) => LookFirst?.Invoke(paths) ?? Task.CompletedTask;

    /// <summary>Moves the files an operation takes away that git has nothing of (a rollback's unversioned files) to the
    /// Trash, as one command of Undo named as the operation, which brings them back: each that stayed, saying why. With
    /// none, they stay, said so.</summary>
    public Func<Words, IReadOnlyList<string>, Task<IReadOnlyList<Words>>>? MoveToTrash { get; set; }

    /// <summary>Done once the folder last opened is known to be in a working tree or not, so a question asked straight
    /// after a folder opens waits for that rather than hearing there is none.</summary>
    public Task Opened => opening?.Task ?? Task.CompletedTask;

    /// <summary>Finds the folder's working tree and reads it; a folder in none leaves the window without Git.</summary>
    public async Task OpenAsync(string folder)
    {
        UiThread.Check();
        int generation = ++opened;
        TaskCompletionSource lookup = new(TaskCreationOptions.RunContinuationsAsynchronously);
        opening = lookup;
        GitLookup found;
        try
        {
            bool trusted = WorkspaceTrust.Trusts(folder);
            found = await Git.OpenAsync(folder, leaving.Token);
            if (generation != opened)
            {
                return;
            }
            foundTrusted = trusted;
            await LearnAsync(found);
            if (generation != opened)
            {
                return;
            }
            Take(folder, found);
        }
        catch (OperationCanceledException) when (leaving.IsCancellationRequested)
        {
            return;
        }
        finally
        {
            lookup.TrySetResult();
        }
        await RefreshAsync();
        if (generation == opened && Refused is { } refused)
        {
            Message?.Invoke(this, refused);
        }
        else if (generation == opened && found.WorkTreeNamed is { } named && git is { } repository)
        {
            Message?.Invoke(this, VcsWords.WorksAloneUntrusted(Words.Verbatim(repository.Root), Words.Verbatim(named)));
        }
    }

    /// <summary>What a lookup found becomes the window's working tree, read from the start.</summary>
    private void Take(string folder, GitLookup found)
    {
        git = found.Tree;
        if (git is not null)
        {
            git.Writing = LookedFirstAsync;
        }
        Refused = found.Refused;
        GitMissing = found.Missing;
        lookIn = folder;
        WatchGit(folder);
        historyHeard = git is not null;
        heads.Clear();
        textsOf = null;
        textsRead = false;
        moves.Clear();
        renamed = new(PathNames.Comparer);
        untracked = new(PathNames.Comparer);
    }

    /// <summary>Watches Git's folders the folder watcher does not: Git's folder and its common folder, wherever they are but
    /// the open folder's .git.</summary>
    private void WatchGit(string folder)
    {
        Unwatch();
        if (git is not { } repository)
        {
            return;
        }
        string own = Path.Join(folder, ".git");
        foreach (string state in new[] { repository.GitDir, repository.CommonDir }.Distinct(PathNames.Comparer).Where(d => !PathNames.Same(d, own)))
        {
            GitWatcher watcher = new(state, Watching);
            watcher.Moved += (_, _) =>
            {
                if (git == repository)
                {
                    IdeErrors.Observe(FolderChangedAsync(gitMoved: true));
                }
            };
            gitWatchers.Add(watcher);
        }
    }

    private void Unwatch()
    {
        foreach (GitWatcher watcher in gitWatchers)
        {
            watcher.Dispose();
        }
        gitWatchers.Clear();
    }

    /// <summary>The folder closed: the window is in no working tree, as with a folder outside one, until another opens;
    /// a lookup still under way for the folder is dropped.</summary>
    public Task CloseAsync()
    {
        UiThread.Check();
        opened++;
        Unwatch();
        git = null;
        Refused = null;
        GitMissing = false;
        lookIn = null;
        lookAgain = false;
        heads.Clear();
        textsOf = null;
        textsRead = false;
        moves.Clear();
        renamed = new(PathNames.Comparer);
        untracked = new(PathNames.Comparer);
        return RefreshAsync();
    }

    /// <summary>Its folder left, it follows the open files no more (their change bars and blame), and a lookup still under
    /// way is dropped, its git ended; the views that showed it take the next folder's.</summary>
    public void Dispose()
    {
        UiThread.Check();
        opened++;
        leaving.Cancel();
        Unwatch();
        foreach (OpenDocument document in documents.Keys.ToList())
        {
            Detach(document);
        }
    }

    /// <summary>Why Create Git Repository cannot run, or null where it can: no folder is open, the folder is in a working
    /// tree already, or git refuses the one it is in or is not installed.</summary>
    public Words? WhyNotCreate => lookIn is null ? Refusals.NoFolder : git is not null ? Refusals.InRepository : Refused;

    /// <summary>Create Git Repository: the open folder made a working tree and read as it is when a folder opens, given
    /// first the .gitignore every repository Passenger makes is given where it has none (<see cref="RepositoryFiles.GitIgnoreAsync"/>),
    /// so build output is never offered for its first commit. A .gitignore that could not be written is said with the
    /// repository made; one written for a repository git then could not make is taken away again.</summary>
    public async Task<VcsOutcome> InitAsync()
    {
        UiThread.Check();
        if (WhyNotCreate is { } why)
        {
            return Report(false, why);
        }
        string folder = lookIn!;
        string ignore = Path.Join(folder, ".gitignore");
        bool ignoring = Path.Exists(ignore);
        if (Busy(AppActions.CreateRepository, ignoring ? VcsWords.CreatingRepository : VcsWords.WritingGitIgnore, out Working? work) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        using IDisposable busy = BackgroundWork.Scope();
        bool wrote = false;
        Words? unwritten = null;
        if (!ignoring)
        {
            (string? text, Words? unmade) = await RepositoryFiles.GitIgnoreAsync(folder);
            (IReadOnlyList<string> written, Words? refused) = text is null ? ((IReadOnlyList<string>)[], unmade) : await RepositoryFiles.WriteAsync(folder, [(RepositoryFile.GitIgnore, text)]);
            wrote = written.Count > 0;
            unwritten = refused;
        }
        work?.Say(VcsWords.CreatingRepository);
        GitResult init = await Git.InitAsync(folder);
        if (!init.Succeeded)
        {
            if (wrote)
            {
                Unwrite(ignore);
            }
            return Report(false, VcsWords.NoRepositoryCreated(init.Said));
        }
        await OpenAsync(folder);
        Words named = Words.Verbatim(Path.GetFileName(folder));
        return git is null ? Report(false, NoRepository)
            : Report(true, unwritten is null ? VcsWords.CreatedRepository(named) : VcsWords.CreatedRepositoryNoIgnore(named, unwritten));
    }

    /// <summary>Takes away the .gitignore Create Git Repository wrote for a repository git could not make.</summary>
    private static void Unwrite(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"Git: the .gitignore written for a repository not made is kept: {kept.Message}");
        }
    }

    /// <summary>Reads the branch, the changed files and the history again, and when HEAD has moved every open file's
    /// last-commit text and change bars; done once a read begun after the call has landed.</summary>
    public Task RefreshAsync()
    {
        UiThread.Check();
        historyAsked = true;
        return ReadAsync();
    }

    /// <summary>The folder's files heard to change (<paramref name="paths"/>, where known), or Git's own state with
    /// <paramref name="gitMoved"/>: what they ask is read again (<see cref="ChangedAsync"/>). Git's state heard to move that
    /// is as last read asks nothing, as a commit of Passenger's own told of seconds late on a busy machine, unless changes
    /// were <paramref name="lost"/>, when anything may have moved.</summary>
    public Task FolderChangedAsync(bool gitMoved, IReadOnlyCollection<string>? paths = null, bool lost = false)
    {
        UiThread.Check();
        return gitMoved && !lost && git is { } moved ? HeardMovedAsync(moved, paths) : ChangedAsync(gitMoved, paths);
    }

    /// <summary>Git's state heard to move: the change is what it is without it where the state is as last read, which a read
    /// under way says once it has ended.</summary>
    private async Task HeardMovedAsync(Git repository, IReadOnlyCollection<string>? paths)
    {
        using (BackgroundWork.Scope())
        {
            while (underWay is { } running)
            {
                await running.Ended();
            }
        }
        string from = lookIn ?? repository.Root;
        UInt128? state = historyState is null ? null : await BackgroundWork.Run(() => repository.StateHeld(from));
        if (git != repository)
        {
            // Another folder was opened meanwhile: this is the last one's.
            return;
        }
        bool read = historyState is { } last && last.Repository == repository && last.State == state;
        if (!read || paths is { Count: > 0 })
        {
            await ChangedAsync(gitMoved: !read, paths);
        }
    }

    /// <summary>The status read again, paced while changes keep coming (<see cref="ReadPause"/>), and the history too where
    /// Git's state moved or the folder watcher cannot hear it move; where it moved, the working tree is looked for again
    /// first, as a repository made, removed or replaced moves it. A change of what git ignores alone asks nothing.</summary>
    private Task ChangedAsync(bool gitMoved, IReadOnlyCollection<string>? paths)
    {
        if (!gitMoved && paths is { Count: > 0 } && git is { } repository && paths.All(path => Ignores(repository, path)))
        {
            return Task.CompletedTask;
        }
        historyAsked |= gitMoved || !historyHeard;
        lookAgain |= gitMoved;
        return ReadAsync(atOnce: gitMoved);
    }

    /// <summary>Whether git ignored the path, or a folder over it, at the last status read.</summary>
    private bool Ignores(Git repository, string path)
    {
        if (PathNames.Relative(path, repository.Root) is not { } below || below == ".")
        {
            return false;
        }
        for (int end = below.IndexOf('/'); end >= 0; end = below.IndexOf('/', end + 1))
        {
            if (ignored.Contains(below[..end]))
            {
                return true;
            }
        }
        return ignored.Contains(below);
    }

    /// <summary>Asks for a read: the next one to start, which starts now unless one is running, or, asked by a change in the
    /// folder rather than <paramref name="atOnce"/>, waits for <see cref="ReadPause"/> after the last.</summary>
    private Task ReadAsync(bool atOnce = true)
    {
        TaskCompletionSource next = asked ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (atOnce)
        {
            askedAtOnce = true;
            hurry?.TrySetResult();
        }
        if (!reading)
        {
            IdeErrors.Observe(ReadInTurnAsync());
        }
        return next.Task;
    }

    /// <summary>Runs the reads asked for, one after another, until none is, each asked by a change in the folder alone
    /// waiting out the pause after the last (background work meanwhile, so a test or a screenshot settles on it).</summary>
    private async Task ReadInTurnAsync()
    {
        reading = true;
        try
        {
            while (asked is { } answered)
            {
                TimeSpan gap = lastReadTook > ReadPause ? lastReadTook : ReadPause;
                TimeSpan since = Stopwatch.GetElapsedTime(lastReadEnded);
                if (!askedAtOnce && lastReadEnded != 0 && since < gap)
                {
                    PausedReads++;
                    using (BackgroundWork.Scope())
                    {
                        TaskCompletionSource hurried = hurry = new(TaskCreationOptions.RunContinuationsAsynchronously);
                        await Task.WhenAny(Task.Delay(gap - since), hurried.Task);
                        hurry = null;
                    }
                }
                asked = null;
                askedAtOnce = false;
                bool history = historyAsked;
                bool again = lookAgain;
                historyAsked = false;
                lookAgain = false;
                long began = Stopwatch.GetTimestamp();
                underWay = answered.Task;
                try
                {
                    await ReadOnceAsync(history, again);
                    answered.SetResult();
                }
                catch (Exception failed)
                {
                    answered.SetException(failed);
                }
                finally
                {
                    underWay = null;
                    lastReadEnded = Stopwatch.GetTimestamp();
                    lastReadTook = Stopwatch.GetElapsedTime(began, lastReadEnded);
                }
            }
        }
        finally
        {
            reading = false;
        }
    }

    /// <summary>One read: the status (the branch, HEAD and the files), with the refs when the history is wanted too. The
    /// working tree is looked for again first where the window has none, or <paramref name="again"/>, and after a status
    /// git could not read, unless it was just <paramref name="looked"/> for; another found is read whole.</summary>
    private async Task ReadOnceAsync(bool history, bool again, bool looked = false)
    {
        if (lookIn is { } place && RemoteVolume.Of(place)?.IsAway == true)
        {
            // Kept as last read: the folder is read again once its share is back.
            return;
        }
        if (!looked && (git is null || again || (lookIn is { } folder && WorkspaceTrust.Trusts(folder) != foundTrusted)))
        {
            looked = true;
            history |= await LookAgainAsync();
        }
        if (git is not { } repository)
        {
            Branch = null;
            Upstream = null;
            Divergence = null;
            Changes = [];
            ChangesOf = null;
            Unread = null;
            Submodules = [];
            Conflicts = [];
            Merge = MergeState.Idle;
            SolvedConflicts = [];
            unstashed = null;
            putBack = null;
            bool taken = !textsRead;
            if (taken)
            {
                ReadTexts(null, null);
            }
            Changed?.Invoke(this, EventArgs.Empty);
            if (history)
            {
                Refreshed?.Invoke(this, EventArgs.Empty);
                // The log shows a folder just found in no working tree, as it shows a working tree's first read.
                if (knownHistory is not null || taken)
                {
                    knownHistory = null;
                    HistoryChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            return;
        }
        GitStatus? status = null;
        IReadOnlyList<string>? submodules = null;
        MergeState? merge = null;
        StashInfo? keeping = null;
        IReadOnlyList<string> solved = [];
        UInt128? refs = null;
        string? worktrees = null;
        (int Ahead, int Behind)? divergence = null;
        Words? failure = null;
        long begun = 0;
        try
        {
            await indexed;
            if (history)
            {
                // Before git is asked, so what moves meanwhile is heard as new.
                string from = lookIn ?? repository.Root;
                historyState = await BackgroundWork.Run(() => (repository, repository.StateWritten(), repository.StateHeld(from)));
            }
            if (readHeld is { } held)
            {
                readHeld = null;
                held.Begun.SetResult();
                await held.Until;
            }
            begun = ++readsBegun;
            status = await repository.StatusAsync();
            submodules = await repository.SubmodulesAsync();
            merge = await repository.MergeStateAsync(status.Branch, status.Head);
            keeping = merge.Operation is MergeOperation.None && status.Conflicts.Count > 0 ? await repository.PutBackInConflictAsync() : null;
            solved = merge.Operation is MergeOperation.None ? [] : await repository.SolvedConflictsAsync();
            refs = history ? await repository.RefsAsync() : null;
            worktrees = history ? repository.LinkedWorktreesStamp : null;
            divergence = await DivergenceAsync(repository, status, refs ?? knownHistory?.Refs);
            if (historyState is { } before && before.Written != await BackgroundWork.Run(repository.StateWritten))
            {
                historyState = null;
            }
        }
        catch (InvalidOperationException failed)
        {
            failure = RefusedException.Of(failed);
            historyState = null;
        }
        if (!await AnsweredAsync(repository.Root))
        {
            historyState = null;
            return;
        }
        if (git != repository)
        {
            // Another folder was opened meanwhile: this is the last one's.
            return;
        }
        if (failure is not null && !looked && await LookAgainAsync())
        {
            // The working tree went, or another took its place, as it was read.
            await ReadOnceAsync(history: true, again: false, looked: true);
            return;
        }
        Unread = failure;
        if (failure is not null)
        {
            Message?.Invoke(this, failure);
        }
        if (status is not null)
        {
            Branch = status.Branch;
            Upstream = status.Upstream;
            Divergence = divergence;
            IReadOnlyList<string> leftOut = LeftOut;
            // Another repository's top is listed as a folder git does not track, its name ending in a separator.
            bool Others(FileChange c) => leftOut.Count > 0 && leftOut.Any(o => PathNames.Within(Path.TrimEndingDirectorySeparator(c.Path), o));
            Changes = status.Changes.Any(c => c.Kind is ChangeKind.Unversioned && IgnoredFolders.InToolOutput(c.Path) || Others(c))
                ? [.. status.Changes.Where(c => (c.Kind is not ChangeKind.Unversioned || !IgnoredFolders.InToolOutput(c.Path)) && !Others(c))]
                : status.Changes;
            if (cameAs.Count > 0)
            {
                Changes = [.. Changes.Select(c => c.AddedAs is { } staged && cameAs.GetValueOrDefault(c.Path) == staged ? c with { MovedOnlyInIndex = true } : c)];
            }
            ChangesOf = repository.Root;
            Conflicts = status.Conflicts;
            ignored = new HashSet<string>(status.Ignored.Select(path => PathNames.Relative(path, repository.Root)).OfType<string>(), PathNames.Comparer);
            Submodules = submodules ?? [];
            Merge = merge ?? MergeState.Idle;
            putBack = keeping is null ? null : string.Create(CultureInfo.InvariantCulture, $"stash@{{{keeping.Index}}}");
            SolvedConflicts = [.. solved.Where(path => !Conflicts.Any(c => PathNames.Same(c.Path, path)))];
            if (Conflicts.Count == 0 && begun > readsBeforeUnstash)
            {
                unstashed = null;
            }
            if (!textsRead || status.Head != textsOf)
            {
                renamed = Renames(status.Changes);
                untracked = Untracked(status.Changes);
                ReadTexts(repository, status.Head);
            }
            else
            {
                TakeRenames(Renames(status.Changes), Untracked(status.Changes));
            }
        }
        Changed?.Invoke(this, EventArgs.Empty);
        if (!history)
        {
            return;
        }
        Refreshed?.Invoke(this, EventArgs.Empty);
        if (status is not null && refs is { } read && worktrees is not null && (read, status.Head, worktrees) != knownHistory)
        {
            knownHistory = (read, status.Head, worktrees);
            HistoryChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The commits between the branch and its upstream: none to count where it tracks none or its upstream is gone,
    /// none apart where the status found the two at one commit, else as last counted while the branch, its upstream and the
    /// refs as the history last read them (<paramref name="refs"/>, which hold both commits) stay as they were, so a save or
    /// the window coming to the front counts none, and HEAD moving counts once its history is read.</summary>
    private async Task<(int Ahead, int Behind)?> DivergenceAsync(Git repository, GitStatus status, UInt128? refs)
    {
        if (status.Upstream is not { } upstream || status.Even is not { } even)
        {
            return null;
        }
        if (even)
        {
            return (0, 0);
        }
        (Git, string?, string, UInt128?) of = (repository, status.Branch, upstream, refs);
        if (counted is { } last && last.Of == of)
        {
            return last.Found;
        }
        DivergenceCounts++;
        (int Ahead, int Behind)? found = await repository.DivergenceAsync();
        counted = (of, found);
        return found;
    }

    /// <summary>What the next worktree's move to the Trash waits for, and done once it waits (<see cref="HoldNextTrash"/>).</summary>
    private (Task Until, TaskCompletionSource Holding)? trashHeld;

    /// <summary>Holds the next worktree's move to the Trash, on its worker before the folder moves, until
    /// <paramref name="until"/> ends, for a test of what the window does meanwhile: done once it is held.</summary>
    public Task HoldNextTrash(Task until)
    {
        TaskCompletionSource holding = new(TaskCreationOptions.RunContinuationsAsynchronously);
        trashHeld = (until, holding);
        return holding.Task;
    }

    /// <summary>What the next read of the status waits for before git is asked (<see cref="HoldNextRead"/>).</summary>
    private (Task Until, TaskCompletionSource Begun)? readHeld;

    /// <summary>Holds the next read of the status, once begun, from asking git until <paramref name="until"/> ends, for a test
    /// of what the tree does meanwhile: done once it has begun.</summary>
    public Task HoldNextRead(Task until)
    {
        TaskCompletionSource begun = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readHeld = (until, begun);
        return begun.Task;
    }

    /// <summary>What the next file's text in the last commit waits for (<see cref="HoldNextHead"/>).</summary>
    private Task? headHeld;

    /// <summary>Holds what git answers the next time it is asked for one file as the last commit has it until
    /// <paramref name="until"/> ends, for a test of what a diff shows meanwhile.</summary>
    public void HoldNextHead(Task until) => headHeld = until;

    private static async Task<StoredBytes?> HeldAsync(Task<StoredBytes?> answer, Task until)
    {
        await until;
        return await answer;
    }

    /// <summary>Looks for the open folder's working tree again, taking what is found where it is not what the window holds (a
    /// repository made, removed or put in another's place by another program): whether it took another.</summary>
    private async Task<bool> LookAgainAsync()
    {
        if (lookIn is not { } folder)
        {
            return false;
        }
        int generation = opened;
        Git? held = git;
        bool trusted = WorkspaceTrust.Trusts(folder);
        GitLookup found;
        try
        {
            found = await Git.OpenAsync(folder, leaving.Token);
        }
        catch (OperationCanceledException) when (leaving.IsCancellationRequested)
        {
            return false;
        }
        if (generation != opened || git != held)
        {
            return false;
        }
        foundTrusted = trusted;
        await LearnAsync(found);
        if (Holds(found) || found.Tree is null && !await AnsweredAsync(folder) || generation != opened || git != held)
        {
            return false;
        }
        Take(folder, found);
        return true;
    }

    /// <summary>Has a working tree on a share learn off the window's thread what it reads of Git's folder once.</summary>
    private static Task LearnAsync(GitLookup found) => found.Tree is { } tree && RemoteVolume.Of(tree.GitDir) is not null ? BackgroundWork.Run(() => tree.CommonDir) : Task.CompletedTask;

    /// <summary>Whether what git and the disk have just said of a folder says anything: a share whose host is away has every
    /// file said gone, and is read again once it is back (<see cref="RemoteVolume"/>).</summary>
    private static async Task<bool> AnsweredAsync(string folder) => RemoteVolume.Of(folder) is not { } volume || await BackgroundWork.Run(volume.Answers);

    /// <summary>Whether a lookup found what the window holds: the same working tree, or none for the same reason.</summary>
    private bool Holds(GitLookup found) => found.Tree is { } tree
        ? git is { } held && PathNames.Same(tree.Root, held.Root) && PathNames.Same(tree.GitDir, held.GitDir)
        : git is null && found.Refused == Refused && found.Missing == GitMissing;

    /// <summary>HEAD names another commit (or the tree is another): every open file's text in it, read by one git, and
    /// their change bars against it. A file open as its bytes (binary) has no bars, so its version is never read.</summary>
    private void ReadTexts(Git? repository, string? head)
    {
        textsRead = true;
        textsOf = head;
        heads.Clear();
        if (repository is not null && head is not null)
        {
            string[] paths = [.. documents.Keys.Where(d => d.HoldsText).Select(d => d.Path).Distinct().Where(repository.IsInside)];
            if (paths.Length > 0)
            {
                HeadReads++;
                Task<IReadOnlyDictionary<string, GitBytes>> read = repository.BytesAtAsync(head, [.. paths.SelectMany(p => new[] { p, Origin(p) })]);
                foreach (string path in paths)
                {
                    heads[path] = new HeadBytes(BytesOfAsync(read, path, Origin(path)));
                }
            }
        }
        foreach ((OpenDocument document, Tracked tracked) in documents)
        {
            IdeErrors.Observe(MarkAsync(document));
            // Its lines' commits moved with HEAD.
            if (tracked.Annotated || tracked.Wanted)
            {
                IdeErrors.Observe(BlameAsync(document));
            }
        }

        static async Task<StoredBytes?> BytesOfAsync(Task<IReadOnlyDictionary<string, GitBytes>> bytes, string path, string origin)
        {
            IReadOnlyDictionary<string, GitBytes> read = await bytes;
            return (read[path].Known ?? read[origin].Known) is { } stored ? StoredBytes.Of(stored) : null;
        }
    }

    /// <summary>Starts showing a file's change bars, worked out again as it is edited.</summary>
    public void Attach(OpenDocument document)
    {
        UiThread.Check();
        if (documents.ContainsKey(document))
        {
            return;
        }
        Tracked tracked = new(new Debounce(Editors.TypingPauses.ChangeBars, () => MarkAsync(document)), new Debounce(BlameDelay, () =>
        {
            Relabel(document);
            return Task.CompletedTask;
        }));
        tracked.OnChanged = (_, change) =>
        {
            // Outside a working tree a file has no bars to move; once one is found, every open file's are worked out.
            if (git is not null)
            {
                tracked.Marks.Restart();
            }
            tracked.Blame?.Follow(change);
            tracked.Collecting?.Add(change);
            if (tracked.Annotated)
            {
                tracked.Reblame.Restart();
            }
        };
        tracked.OnSaved = (_, _) =>
        {
            IdeErrors.Observe(ReadAsync());
            if (tracked.Annotated || tracked.Wanted)
            {
                IdeErrors.Observe(BlameAsync(document));
            }
        };
        document.Text.Changed += tracked.OnChanged;
        document.Saved += tracked.OnSaved;
        documents[document] = tracked;
        IdeErrors.Observe(MarkAsync(document));
    }

    public void Detach(OpenDocument document)
    {
        UiThread.Check();
        if (documents.Remove(document, out Tracked? tracked))
        {
            tracked.Marks.Stop();
            tracked.Reblame.Stop();
            // A blame still running lands nowhere.
            tracked.Blaming++;
            document.Text.Changed -= tracked.OnChanged;
            document.Saved -= tracked.OnSaved;
        }
    }

    /// <summary>A file's one blame, which its annotations and its signposts' authors read, line by line as its text stands
    /// (<see cref="CarriedBlame"/>), or null while it has none: blamed while annotated or wanted, again as it is saved or
    /// HEAD moves.</summary>
    public IReadOnlyList<BlameLine>? BlameOf(OpenDocument document) => documents.GetValueOrDefault(document)?.Blame?.Now(document.Text.Snapshot);

    /// <summary>Raised on the window's thread as a file's blame lands.</summary>
    public event EventHandler<OpenDocument>? Blamed;

    /// <summary>Whether a file's signposts want its authors (<see cref="WantBlame"/>).</summary>
    public bool IsBlameWanted(OpenDocument document) => documents.GetValueOrDefault(document)?.Wanted == true;

    /// <summary>Has a file blamed and kept so while its signposts want its authors, or lets go of that.</summary>
    public void WantBlame(OpenDocument document, bool wanted)
    {
        UiThread.Check();
        if (!documents.TryGetValue(document, out Tracked? tracked) || tracked.Wanted == wanted)
        {
            return;
        }
        tracked.Wanted = wanted;
        if (wanted && tracked.Blame is null)
        {
            IdeErrors.Observe(BlameAsync(document));
        }
        else if (!wanted && !tracked.Annotated)
        {
            tracked.Blame = null;
            tracked.Blaming++;
        }
    }

    /// <summary>Whether a file's annotations are open, its blame shown or on its way.</summary>
    public bool IsAnnotated(OpenDocument document) => documents.GetValueOrDefault(document)?.Annotated == true;

    /// <summary>Annotate with Git Blame: each line named in the gutter by the commit that last changed it, blamed again
    /// after each pause in typing until <see cref="CloseAnnotations"/>. False, with nothing shown, when Git does not
    /// track the file; where it could not say, that is told (<see cref="Message"/>).</summary>
    public async Task<bool> AnnotateAsync(OpenDocument document)
    {
        UiThread.Check();
        if (!documents.TryGetValue(document, out Tracked? tracked))
        {
            return false;
        }
        tracked.Annotated = true;
        return await BlameAsync(document);
    }

    /// <summary>Close Annotations: the gutter's column goes, and a blame still running lands nowhere.</summary>
    public void CloseAnnotations(OpenDocument document)
    {
        UiThread.Check();
        if (documents.TryGetValue(document, out Tracked? tracked))
        {
            Unannotate(document, tracked);
        }
    }

    private static void Unannotate(OpenDocument document, Tracked tracked)
    {
        tracked.Annotated = false;
        tracked.Reblame.Stop();
        document.GutterAnnotations = BlameLabels.None;
        if (!tracked.Wanted)
        {
            tracked.Blame = null;
            tracked.Blaming++;
        }
    }

    /// <summary>Blames the file's text as it is now, kept and carried through its edits from then on (annotations shown from
    /// it), unless neither its annotations nor its signposts want it any more or another blame began. False only when git
    /// said it does not track the file, which closes its annotations.</summary>
    private async Task<bool> BlameAsync(OpenDocument document)
    {
        if (!documents.TryGetValue(document, out Tracked? tracked) || !(tracked.Annotated || tracked.Wanted))
        {
            return true;
        }
        int blaming = ++tracked.Blaming;
        TextSnapshot text = document.Text.Snapshot;
        List<DocumentChangedEventArgs> collecting = tracked.Collecting = [];
        IReadOnlyList<BlameLine>? lines = null;
        Words? unread = null;
        try
        {
            lines = git is { } repository ? await repository.BlameAsync(document.Path, await StoredAsync(document, text)) : null;
        }
        catch (GitUnreadException failed)
        {
            unread = failed.Why;
        }
        if (blaming != tracked.Blaming)
        {
            return true;
        }
        tracked.Collecting = null;
        if (lines is null)
        {
            tracked.Blame = null;
            if (tracked.Annotated)
            {
                Unannotate(document, tracked);
                if (unread is not null)
                {
                    Message?.Invoke(this, unread);
                }
                return unread is not null;
            }
            return true;
        }
        // The edits made while git blamed are carried from the text it read.
        CarriedBlame carried = new(lines, text);
        foreach (DocumentChangedEventArgs change in collecting)
        {
            carried.Follow(change);
        }
        tracked.Blame = carried;
        Relabel(document);
        Blamed?.Invoke(this, document);
        return true;
    }

    /// <summary>An annotated file's labels from its blame carried to its text as it stands, read as its rows are drawn.</summary>
    private void Relabel(OpenDocument document)
    {
        if (documents.TryGetValue(document, out Tracked? tracked) && tracked.Annotated && tracked.Blame?.Labels(document.Text.Snapshot, Label) is { } labels)
        {
            document.GutterAnnotations = labels;
        }
    }

    /// <summary>Every annotated file's labels made again in the language put in force: each names its commit's day.</summary>
    public void FollowLanguage()
    {
        UiThread.Check();
        foreach ((OpenDocument document, Tracked tracked) in documents)
        {
            tracked.Blame?.ForgetLabels();
            Relabel(document);
        }
    }

    /// <summary>A file's text as its save would write it (its encoding, byte order mark and CR breaks), off the window's
    /// thread.</summary>
    private static Task<byte[]> StoredAsync(OpenDocument document, TextSnapshot text)
    {
        System.Text.Encoding encoding = document.Encoding;
        bool bom = document.HasBom;
        bool cr = document.Separator == LineSeparator.CR;
        return BackgroundWork.Run(() => FileText.Encoded(text.ToString(), encoding, bom, cr));
    }

    /// <summary>A commit's label, at the first line of each of its blocks: its day and author; a change not committed yet
    /// says so.</summary>
    private static string Label(BlameLine line) =>
        line.IsCommitted ? $"{Moments.Words(line.Time, MomentParts.Day).Shown} {TextCuts.To(line.Author, 14)}"
        : VcsWords.NotCommittedYet.Shown;

    /// <summary>Why the last commit cannot be amended now: git amends none while a merge or a cherry-pick is under way, until
    /// it is committed or aborted; null where it can be.</summary>
    public Words? WhyNotAmend => Merge.Operation is MergeOperation.Merge or MergeOperation.CherryPick ? VcsWords.AmendDuring(Merge.UnderWay ?? Words.Verbatim(string.Empty)) : null;

    /// <summary>Why a commit cannot be made of what is chosen (<paramref name="anyChosen"/>) with a message, in the order a
    /// commit refuses: files in conflict, a rebase stopped for them, an amend git refuses, nothing chosen, a chosen file no
    /// commit takes, the message empty; null when one can be made.</summary>
    public Words? WhyNotCommit(bool anyChosen, string message, bool amend, IReadOnlyList<FileChange>? chosen = null) =>
        Conflicts.Count > 0 ? Refusals.CommitWithConflicts
        // Stopped for conflicts, a commit of its own would go beside the rebase's; a step that stops it (an edit) asks for one.
        : Merge.Operation is MergeOperation.Rebase && Merge.Stop is null ? VcsWords.CommitDuringRebase(Merge.UnderWay ?? Words.Verbatim(string.Empty))
        : amend && WhyNotAmend is { } noAmend ? noAmend
        // A merge's commit finishes it even when it changed no file (every conflict resolved as HEAD had it).
        : !anyChosen && !amend && !Merge.CommitsWhole ? Refusals.NoFilesChosenToCommit
        : chosen?.Select(c => c.Uncommittable).FirstOrDefault(why => why is not null) is { } uncommittable ? uncommittable
        : message.Trim().Length == 0 ? Refusals.EmptyCommitMessage
        : null;

    /// <summary>Commits the chosen files with a message, each as the disk has it but a staged one (<see cref="GoesInAsStaged"/>),
    /// signed as <paramref name="signing"/> says (null: as git's config says), then pushes when asked (<see cref="PushAsync"/>): the
    /// commit's outcome with the commit made, and the push's. Given <paramref name="movesFirst"/>, the moves of the files chosen whole
    /// are a commit of their own first, with that message (<see cref="Git.CommitMovesAsync"/>), unless amending or finishing a merge.
    /// Its work is <paramref name="begun"/> where the caller began it (<see cref="BeginCommit"/>), ended before the push, as <paramref name="committed"/> is told.</summary>
    public async Task<CommitResult> CommitAsync(IReadOnlyList<FileChange> chosen, string message, bool amend, bool push, bool ask = true, CommitSigning? signing = null,
        IReadOnlyDictionary<string, PartialCommit>? partial = null, string? movesFirst = null, Working? begun = null,
        Action? committed = null)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return new CommitResult(Report(false, NoRepository), null, null);
        }
        if (((push ? WhyNotRemote : null) ?? WhyNotCommit(chosen.Count > 0, message, amend, chosen)) is { } refused)
        {
            return new CommitResult(Report(false, refused), null, null);
        }
        Working? work = begun;
        if (work is null && BeginCommit(chosen.Count, out work) is { } underWay)
        {
            return new CommitResult(underWay, null, null);
        }
        using Working? held = work;
        begun?.Say(VcsWords.CommittingFiles(chosen.Count));
        // With nowhere to push, nothing is committed: the commit and its push go together or not at all.
        if (push && Upstream is null && Branch is { } pushed && await WhyNoRemoteAsync(repository, pushed) is { } nowhere)
        {
            return new CommitResult(Report(false, nowhere), null, null);
        }
        bool merging = Merge.CommitsWhole && !amend;
        CommitResult result = await OneAtATimeAsync(async () =>
        {
            if (await SavedFirstAsync(work) is { } unsaved)
            {
                return new CommitResult(Report(false, unsaved), null, null);
            }
            string[] paths = [.. Paths(chosen)];
            string[] excluded = merging ? [.. Paths(Changes.Where(c => c.Kind is not ChangeKind.Unversioned && !chosen.Contains(c)))] : [];
            (Signer signer, SigningSetup setup) = await SignerAsync(repository, signing ?? CommitSigning.AsConfigured);
            CommitSigning given = signer.Signing;
            List<(string From, string To)> moved = movesFirst is null || amend || merging ? [] : [.. Moves(chosen, partial)];
            CommitInfo? first = null;
            if (moved.Count > 0)
            {
                if (Failed(await repository.CommitMovesAsync(moved, movesFirst!, given, signer.Asker), given, setup) is { } unmoved)
                {
                    VcsOutcome refused = Report(false, unmoved);
                    await RefreshAsync();
                    return new CommitResult(refused, null, null);
                }
                first = await MadeAsync(repository);
                // The last commit has them where they went now, and their old names no more.
                paths = [.. paths.Except(moved.Select(m => m.From), PathNames.Comparer)];
            }
            string[] staged = [.. Paths(chosen.Where(c => GoesInAsStaged(c, partial))).Intersect(paths, PathNames.Comparer)];
            Dictionary<string, PartialCommit>? parts = partial?.ToDictionary(p => p.Key, p => InItsEncoding(p.Key, p.Value), PathNames.Comparer);
            GitResult commit = await repository.CommitAsync(paths, message, amend, merging, excluded, given, signer.Asker, parts, staged);
            if (Failed(commit, given, setup) is { } unmade)
            {
                VcsOutcome failed = Report(false, first is null ? unmade : VcsWords.MovesCommittedNotRest(Words.Verbatim(first.Short), unmade));
                await RefreshAsync();
                return new CommitResult(failed, null, null);
            }
            CommitInfo? made = await MadeAsync(repository);
            Words firstLine = Words.Verbatim(ChildResult.FirstLineOf(message));
            VcsOutcome done = Report(true, moved.Count > 0 ? VcsWords.CommittedMovesFirst(moved.Count, chosen.Count, firstLine) : VcsWords.Committed(chosen.Count, firstLine));
            await RefreshAsync();
            return new CommitResult(done, made, null) { Moves = first };
        }, refused => new CommitResult(refused, null, null));
        // Pushed once the commit has let go of the tree and ended its work, so a remote that does not answer holds neither.
        held?.Dispose();
        if (result.Commit.Succeeded)
        {
            committed?.Invoke();
        }
        return push && result.Commit.Succeeded ? result with { Push = await PushAsync(ask) } : result;

        static IEnumerable<string> Paths(IEnumerable<FileChange> changes) => changes.SelectMany(c => c.From is { } from ? new[] { c.Path, from } : [c.Path]);
    }

    /// <summary>Why a branch that tracks none can't be pushed anywhere, or null where the repository has a remote.</summary>
    private static async Task<Words?> WhyNoRemoteAsync(Git repository, string branch)
    {
        try
        {
            return (await repository.RemotesAsync()).Count == 0 ? VcsWords.NoRemoteToPush(Words.Verbatim(branch)) : null;
        }
        catch (GitUnreadException unread)
        {
            return unread.Why;
        }
    }

    /// <summary>The commit just made, null where git could not read it back: made all the same.</summary>
    private static async Task<CommitInfo?> MadeAsync(Git repository)
    {
        try
        {
            return await repository.HeadAsync();
        }
        catch (GitUnreadException)
        {
            return null;
        }
    }

    /// <summary>Begins a commit's work, for a caller that waits for something before <see cref="CommitAsync"/> takes it: null
    /// once begun, else, a commit under way already, the outcome told.</summary>
    public VcsOutcome? BeginCommit(int files, out Working? work) => Busy(Committing, VcsWords.CommittingFiles(files), out work);

    /// <summary>Whether a chosen file goes into a commit as git's index holds it, as git commit takes it: one whose index
    /// holds some of what changed in it, its changes not chosen one by one (<paramref name="partial"/>), outside a merge's
    /// commit, which takes files whole. The rest of a file staged in part stays a change.</summary>
    public bool GoesInAsStaged(FileChange change, IReadOnlyDictionary<string, PartialCommit>? partial = null) =>
        change.HoldsStaged && !Merge.CommitsWhole && partial?.ContainsKey(change.Path) != true;

    /// <summary>Why a commit failed in the person's words (its signing's, where it was to be signed); null once it was made.</summary>
    private static Words? Failed(GitResult commit, CommitSigning given, SigningSetup setup)
    {
        commit = commit with { Output = ContainerSecrets.InSaid(commit.Output), Error = ContainerSecrets.InSaid(commit.Error) };
        if (commit.Succeeded)
        {
            return null;
        }
        bool signs = given.Sign ?? setup.Signs;
        return !signs ? commit.Said
            : commit.Unanswered is { } unanswered ? SigningFailure.Unsigned(commit.Why ?? Words.Verbatim(unanswered))
            : SigningFailure.Of(commit.Error, setup) ?? commit.Said;
    }

    /// <summary>The chosen files' moves, each where it was and where it is: those of renamed files chosen whole.</summary>
    private static IEnumerable<(string From, string To)> Moves(IEnumerable<FileChange> chosen, IReadOnlyDictionary<string, PartialCommit>? partial) =>
        chosen.Where(c => c is { Kind: ChangeKind.Renamed, From: not null } && partial?.ContainsKey(c.Path) != true).Select(c => (c.From!, c.Path));

    /// <summary>The chosen files moved whose content changed so far since that git, comparing the last commit with them as
    /// the disk has them, would find them no longer moved once committed (<see cref="Git.LostMovesAsync"/>): those a commit
    /// of the moves first keeps as renames. None where it takes none (an amend, a merge's commit).</summary>
    public async Task<IReadOnlyList<FileChange>> LostMovesAsync(IReadOnlyList<FileChange> chosen, IReadOnlyDictionary<string, PartialCommit>? partial = null)
    {
        UiThread.Check();
        List<(string From, string To)> moved = [.. Moves(chosen, partial)];
        if (git is not { } repository || moved.Count == 0 || Merge.CommitsWhole)
        {
            return [];
        }
        IReadOnlyList<(string From, string To)> lost = await repository.LostMovesAsync(moved);
        return [.. chosen.Where(c => lost.Any(l => l.To == c.Path && l.From == c.From))];
    }

    /// <summary>Push: the branch to the one it tracks, or where it tracks none, to the only remote or the one of several
    /// the person chooses (<see cref="ChooseRemote"/>, never asked of an agent: <paramref name="ask"/> false). Its work
    /// begins before anything is asked of git, so an agent's action hears where it went or why it did not.</summary>
    public async Task<VcsOutcome> PushAsync(bool ask = true)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        if (WhyNotRemote is { } untrusted)
        {
            return Report(false, untrusted);
        }
        if (Busy(AppActions.Push, VcsWords.PushingBranch(Words.Verbatim(Branch ?? string.Empty)), out Working? work, stoppable: true) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        string? remote = null;
        try
        {
            if (!await repository.TracksAsync())
            {
                if (await repository.BranchAsync() is not { } branch)
                {
                    return Report(false, VcsWords.DetachedNoPush);
                }
                (remote, Words? refused) = await RemoteForAsync(repository, branch, ask);
                if (refused is not null)
                {
                    return Report(false, refused);
                }
            }
        }
        catch (GitUnreadException unread)
        {
            return Report(false, VcsWords.PushFailed(unread.Why));
        }
        if (await RemoteAsync(work, (stopping, asker) => repository.PushAsync(remote, stopping, asker)) is not { } pushed)
        {
            return Report(false, VcsWords.PushStopped);
        }
        if (pushed.RefusedAsBehind && (await LocalBranchesAsync()).FirstOrDefault(b => b.IsCurrent) is { UpstreamRemote: { } tracked, UpstreamBranch: { } full } current)
        {
            return await BehindAsync(repository, work, new PushPlan(current.Name, tracked, full.StartsWith("refs/heads/", StringComparison.Ordinal) ? full["refs/heads/".Length..] : full, Track: false));
        }
        return Report(pushed.Succeeded, pushed.Succeeded ? VcsWords.PushedBranch(Words.Verbatim(Branch ?? string.Empty)) : VcsWords.PushFailed(pushed.PushRefused));
    }

    /// <summary>Asks which of several remotes to take, given the question's words ("Push feature to") and the remotes; null
    /// once the person gives up. The window's, unset with none to ask in.</summary>
    public Func<Words, IReadOnlyList<string>, Task<string?>>? ChooseRemote { get; set; }

    /// <summary>Where a branch that tracks no remote's branch is pushed: the only remote, or the one the person chooses of
    /// several; else why it is not pushed.</summary>
    private async Task<(string? Remote, Words? Refused)> RemoteForAsync(Git repository, string branch, bool ask)
    {
        IReadOnlyList<string> remotes = await repository.RemotesAsync();
        if (remotes is [string only])
        {
            return (only, null);
        }
        if (remotes.Count == 0)
        {
            return (null, VcsWords.NoRemoteToPush(Words.Verbatim(branch)));
        }
        if (!ask || ChooseRemote is not { } choose)
        {
            return (null, VcsWords.SeveralRemotesToPush(Words.Verbatim(branch), remotes.Count, Words.Verbatim(string.Join(", ", remotes))));
        }
        return await choose(VcsWords.PushBranchTo(Words.Verbatim(branch)), remotes) is { } chosen ? (chosen, null) : (null, VcsWords.NotPushedNoRemote(Words.Verbatim(branch)));
    }

    /// <summary>Update Project: the upstream fetched, then its commits brought in as the person's git config says (merged
    /// where it says nothing), the uncommitted changes set aside and put back, then the open files and Git read again; one
    /// of Git's changes to the tree, refused while another runs and refusing others until it ends. With
    /// <paramref name="stopsForChanges"/> it ends once fetched where those commits change files changed here, saying which
    /// (<see cref="VcsOutcome.InTheWay"/>).</summary>
    public async Task<VcsOutcome> UpdateAsync(bool stopsForChanges = false, bool fetches = true)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        if (WhyNotRemote is { } untrusted)
        {
            return Report(false, untrusted);
        }
        if (Conflicts.Count > 0)
        {
            return Report(false, VcsWords.UnmergedBeforeUpdate);
        }
        if (Busy(AppActions.UpdateProject, VcsWords.UpdatingBranch(Words.Verbatim(Branch ?? string.Empty)), out Working? work, stoppable: true) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        return await OneAtATimeAsync(async () =>
        {
            if (await repository.BranchAsync() is not { } branch)
            {
                return Report(false, VcsWords.DetachedNoUpdate);
            }
            if (await repository.UpstreamAsync() is not { } upstream)
            {
                return Report(false, Refusals.Untracked(Words.Verbatim(branch)));
            }
            // Stop ends the fetch alone: the merge or rebase after it is the tree's own, never left halfway.
            if (fetches)
            {
                if (await RemoteAsync(work, repository.FetchUpstreamAsync) is not { } fetched)
                {
                    return Report(false, VcsWords.UpdateStopped);
                }
                if (!fetched.Succeeded)
                {
                    return Report(false, VcsWords.UpdateFailed(fetched.Said));
                }
            }
            if (await SavedFirstAsync(work) is { } unsaved)
            {
                return Report(false, unsaved);
            }
            UpdatePlan plan = await repository.UpdatePlanAsync(branch);
            (int ahead, int behind) = await repository.DivergenceAsync() ?? throw new GitUnreadException(GitWords.UnreadUnsaid);
            if (stopsForChanges && behind > 0 && await repository.InTheWayOfAsync(MergeOperation.Merge, "@{upstream}", setsAside: true) is { } inTheWay)
            {
                await RefreshAsync();
                return new VcsOutcome(false, Refusals.InTheWay(VcsWords.UpdateOf(Words.Verbatim(branch)), inTheWay)) { InTheWay = inTheWay };
            }
            bool setAside = behind > 0 && await repository.HasTrackedChangesAsync();
            work?.Say(plan.Rebase && ahead > 0 ? VcsWords.RebasingOnto(Words.Verbatim(branch), Words.Verbatim(upstream)) : VcsWords.MergingInto(Words.Verbatim(upstream), Words.Verbatim(branch)));
            // Named until Git is read again, so the folder watcher has heard of what it changed.
            using IDisposable? named = Activity?.Invoke(VcsWords.UpdateFromVcs);
            (Signer signer, SigningSetup setup) = await SignerAsync(repository, CommitSigning.AsConfigured);
            GitResult integrated = Unsigned(await repository.IntegrateAsync(plan, signer), setup);
            ReloadOpenFiles();
            await RefreshAsync();
            if (Conflicted(Merge.Operation is MergeOperation.Rebase ? VcsWords.RebaseStoppedConflicts : VcsWords.MergedWithConflicts,
                Updated(branch, upstream, plan, ahead, behind, setAside: false)) is { } stopped)
            {
                return stopped;
            }
            return Report(integrated.Succeeded, integrated.Succeeded ? Updated(branch, upstream, plan, ahead, behind, setAside) : VcsWords.UpdateFailed(integrated.Said));
        }, refused => refused);
    }

    /// <summary>What an update did, in its words: the commits brought in, merged or rebased onto where the branch had its
    /// own too (merged, saying why, where git's config says neither), and the uncommitted changes set aside and put back.</summary>
    private static Words Updated(string branch, string upstream, UpdatePlan plan, int ahead, int behind, bool setAside)
    {
        (Words named, Words from, string aside) = (Words.Verbatim(branch), Words.Verbatim(upstream), setAside ? "true" : "false");
        return behind == 0 ? VcsWords.UpToDate(named, from)
            : ahead == 0 ? VcsWords.UpdatedFastForward(named, behind, from, aside)
            : plan.Rebase ? VcsWords.UpdatedRebased(named, behind, from, aside)
            : plan.Configured ? VcsWords.UpdatedMerged(named, behind, from, aside)
            : VcsWords.UpdatedMergedUnset(named, behind, from, aside);
    }

    /// <summary>After an operation that can stop for conflicts: when it did, what it came to, told to the status bar
    /// with the files, and the Conflicts dialog asked for; null when it left none. One that is <paramref name="done"/>, the conflicts being
    /// of the changes set aside for it, is said so.</summary>
    private VcsOutcome? Conflicted(Words what, Words done)
    {
        if (Conflicts.Count == 0)
        {
            return null;
        }
        Words files = Words.Verbatim(string.Join(", ", Conflicts.Select(c => git?.Relative(c.Path) ?? c.Name)));
        VcsOutcome stopped = Report(false, putBack is { } stash ? VcsWords.PutBackConflicts(done: done, files: files, stash: Words.Verbatim(stash)) : VcsWords.ConflictedFiles(what, files));
        ConflictsFound?.Invoke(this, EventArgs.Empty);
        return stopped;
    }

    public async Task<VcsOutcome> FetchAsync()
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        if (WhyNotRemote is { } untrusted)
        {
            return Report(false, untrusted);
        }
        if (Busy(AppActions.Fetch, VcsWords.FetchingAll, out Working? work, stoppable: true) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        GitResult? fetched = await RemoteAsync(work, repository.FetchAsync);
        await RefreshAsync();
        return fetched is null ? Report(false, VcsWords.FetchStopped)
            : Report(fetched.Succeeded, fetched.Succeeded ? VcsWords.FetchedAll : VcsWords.FetchFailed(fetched.Said));
    }

    /// <summary>Why Update Submodules cannot run: no repository, a folder not trusted (it reaches remotes and checks out
    /// what they hold), or no submodule declared; null where it can.</summary>
    public Words? WhyNotUpdateSubmodules => git is null ? NoRepository : WhyNotRemote ?? (Submodules.Count == 0 ? Refusals.NoSubmodules : null);

    /// <summary>Update Submodules: each submodule checked out at the commit the repository records, one not yet set up
    /// cloned first, and theirs in turn, the open files saved first and read again after.</summary>
    public async Task<VcsOutcome> UpdateSubmodulesAsync()
    {
        UiThread.Check();
        if (WhyNotUpdateSubmodules is { } refused)
        {
            return Report(false, refused);
        }
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        if (Busy(AppActions.UpdateSubmodules, VcsWords.UpdatingSubmodules, out Working? work, stoppable: true) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        if (await SavedFirstAsync(work) is { } unsaved)
        {
            return Report(false, unsaved);
        }
        GitResult? updated;
        // Named until Git is read again, so the folder watcher has heard of what it changed.
        using (Activity?.Invoke(VcsWords.UpdateSubmodulesActivity))
        {
            updated = await RemoteAsync(work, repository.UpdateSubmodulesAsync);
            ReloadOpenFiles();
            await RefreshAsync();
        }
        return updated is null ? Report(false, VcsWords.SubmodulesUpdateStopped)
            : Report(updated.Succeeded, updated.Succeeded ? VcsWords.SubmodulesUpdated : VcsWords.SubmodulesUpdateFailed(updated.Said));
    }

    /// <summary>One remote's branches fetched, from its menu in the branches panel.</summary>
    public async Task<VcsOutcome> FetchRemoteAsync(string remote)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        if (WhyNotRemote is { } untrusted)
        {
            return Report(false, untrusted);
        }
        if (Busy(AppActions.Fetch, VcsWords.FetchingRemote(Words.Verbatim(remote)), out Working? work, stoppable: true) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        GitResult? fetched = await RemoteAsync(work, (stopping, asker) => repository.FetchRemoteAsync(remote, stopping, asker));
        await RefreshAsync();
        return fetched is null ? Report(false, VcsWords.FetchStopped)
            : Report(fetched.Succeeded, fetched.Succeeded ? VcsWords.FetchedRemote(Words.Verbatim(remote)) : VcsWords.FetchFailed(fetched.Said));
    }

    /// <summary>Begins an operation's work in the window, saying its first stage: null once begun, else, one of its kind under
    /// way already, the outcome told (<see cref="UnderWay"/>). Only what goes to a remote is <paramref name="stoppable"/>:
    /// Stop ends git there, which leaves the tree as it was, where ending a change to the tree could leave it halfway.</summary>
    private VcsOutcome? Busy(string id, Words stage, out Working? work, bool stoppable = false)
    {
        work = Work?.Begin(id, stage, stoppable);
        return Work is null || work is not null ? null : Report(false, UnderWay(id));
    }

    /// <summary>What git said of a remote, its words masked as every secret is (a password the person typed among them),
    /// or null once Stop ended it with all it started (a remote that stopped answering). What git asks on the way (a login,
    /// a key's passphrase) goes to the window, for the person or the agent's call this flow serves (<see cref="AskGit"/>).</summary>
    private async Task<GitResult?> RemoteAsync(Working? work, Func<CancellationToken, GitAsker?, Task<GitResult>> run)
    {
        CancellationToken stopping = work?.Stopping ?? CancellationToken.None;
        GitAsker? asker = Asker();
        try
        {
            GitResult said = await run(stopping, asker);
            return said with { Output = ContainerSecrets.InSaid(said.Output), Error = ContainerSecrets.InSaid(said.Error) };
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>Asks the person what git asks while it reaches a remote (a login, a key's passphrase), given the agent's
    /// call the operation serves, if any: the window's, unset with none to ask in, when git asks nobody.</summary>
    public Func<GitQuestion, AgentCall?, CancellationToken, Task<GitAnswer>>? AskGit { get; set; }

    /// <summary>How many questions git's operations put to the person now.</summary>
    private int asking;

    /// <summary>Whether a git waits for the person's answer, without which it goes no further.</summary>
    public bool AsksPerson => Volatile.Read(ref asking) > 0;

    /// <summary>Who answers what an operation's git asks, through the window (<see cref="AskGit"/>), for the agent's call
    /// the operation serves, taken now in the call's own flow (git's questions come on the socket's); null with no window.</summary>
    private GitAsker? Asker()
    {
        if (AskGit is not { } ask)
        {
            return null;
        }
        AgentCall? call = AgentCall.Current;
        GitHold? held = changing;
        return AskerOf(async (question, cancel) =>
        {
            // The change's own hold let go too while the person answers, as its git's is.
            using IDisposable? away = held?.Apart();
            Interlocked.Increment(ref asking);
            try
            {
                return await UiThread.InvokeAsync(() => ask(question, call, cancel));
            }
            finally
            {
                Interlocked.Decrement(ref asking);
            }
        }) is { } asker ? asker with { Questions = questions } : null;
    }

    /// <summary>The gits this folder's operations run that may ask the person something, which end with it.</summary>
    private readonly GitQuestions questions = new();

    /// <summary>How long a git that may ask is let end on its own as the folder closes, within the window's end
    /// (<see cref="MainWindow.EndLimit"/>), before it is ended with all it started.</summary>
    public static readonly TimeSpan GitEndLimit = TimeSpan.FromSeconds(3);

    /// <summary>How long a git changing the repository has as Passenger ends: less than one that may ask, whose end at its limit
    /// leaves the lock.</summary>
    public static readonly TimeSpan GitChangesEndLimit = GitEndLimit - TimeSpan.FromSeconds(0.5);

    /// <summary>As the folder closes: every question its gits ask from now on answered as refused, and done once each git
    /// that may ask has ended on its own, taking away its lock (index.lock), or at <see cref="GitEndLimit"/> been ended; at
    /// once where none runs, so leaving the folder waits for nothing more.</summary>
    public Task EndGitAsync()
    {
        UiThread.Check();
        return questions.EndAsync(GitEndLimit);
    }

    /// <summary>The hold of the change to the tree under way (<see cref="OneAtATimeAsync"/>), let go while git asks the
    /// person something for it.</summary>
    private volatile GitHold? changing;

    /// <summary>How a change to the tree's commits are signed (the Commit window's as <paramref name="signing"/> says, any
    /// other's as git's config does): a key's passphrase asked in the window, a GPG key's through Passenger's own gpg; with
    /// the config read for what a failure says. Taken in the change's own flow, whose hold it lets go while it asks.</summary>
    private async Task<(Signer Signer, SigningSetup Setup)> SignerAsync(Git repository, CommitSigning signing)
    {
        SigningSetup setup = await repository.SigningAsync();
        GitAsker? asker = Asker();
        if (asker is not null && (signing.Sign ?? setup.Signs) && setup.Format is SigningFormat.OpenPgp && GpgPrograms.Gpg(setup.Program) is { } gpg)
        {
            signing = signing with { Config = [$"{GitConfigKeys.GpgProgram}={asker.Helper}"], Environment = new Dictionary<string, string> { [GpgLoopback.Variable] = gpg } };
        }
        else if (asker is not null && (signing.Sign ?? setup.Signs) && setup.Format is SigningFormat.X509 && GpgPrograms.Gpgsm(setup.X509Program) is { } gpgsm)
        {
            signing = signing with { Config = [$"{GitConfigKeys.GpgX509Program}={asker.Helper}"], Environment = new Dictionary<string, string> { [GpgLoopback.X509Variable] = gpgsm } };
        }
        return (new Signer(signing, asker), setup);
    }

    /// <summary>A change to the tree that may make commits (a merge, a cherry-pick, a revert, a rebase), run as
    /// <see cref="SwitchAsync"/> runs one, each commit signed as git's config has it, a key's passphrase asked in the window,
    /// and one not signed saying why and how to mend it.</summary>
    private Task<VcsOutcome> SignedSwitchAsync(Func<Git, Signer, Task<GitResult>> change, Words done, Words activity, Words? conflicted = null) =>
        SwitchAsync(async repository =>
        {
            (Signer signer, SigningSetup setup) = await SignerAsync(repository, CommitSigning.AsConfigured);
            return Unsigned(await change(repository, signer), setup);
        }, done, activity, conflicted);

    /// <summary>Where a rebase stopped at a step of its list (an edit), in the words the Commit window says it in; null
    /// where none is under way, or it stopped for conflicts.</summary>
    private Words? RebaseStopped() => Merge is { Operation: MergeOperation.Rebase, Stop: not null } ? Merge.UnderWay : null;

    /// <summary>A git that was to sign, its words masked as every secret is, and where it failed for its signing, what the
    /// person is told in place of git's words.</summary>
    private static GitResult Unsigned(GitResult said, SigningSetup setup)
    {
        said = said with { Output = ContainerSecrets.InSaid(said.Output), Error = ContainerSecrets.InSaid(said.Error) };
        if (said.Succeeded || !setup.Signs)
        {
            return said;
        }
        Words? why = said.Unanswered is { } unanswered ? SigningFailure.Unsigned(said.Why ?? Words.Verbatim(unanswered)) : SigningFailure.Of(said.Error, setup);
        return why is null ? said : said with { Error = why.English, Unanswered = null, Why = why };
    }

    /// <summary>How the tree's git config has a commit signed; none outside a working tree.</summary>
    public async Task<SigningSetup> SigningAsync()
    {
        UiThread.Check();
        return git is { } repository ? await repository.SigningAsync() : SigningSetup.None;
    }

    /// <summary>Raised when the signing set-up changed what git signs with, for the Commit window to say it again.</summary>
    public event EventHandler? SigningChanged;

    /// <summary>Commit Signing…'s choice set in git's config (<see cref="Git.SetSigningAsync"/>), an SSH key's public half
    /// read from its file (or taken from the key given whole) to list it as the person's; then the Commit window says it
    /// again and every signature is read again, as what git trusts may have changed.</summary>
    public async Task<VcsOutcome> SetUpSigningAsync(SigningChoice choice)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        string? publicKey = choice.Format is SigningFormat.Ssh && choice.Key is { } key ? await BackgroundWork.Run(() => PublicKeyOf(key, repository.Root)) : null;
        if (choice.Format is SigningFormat.Ssh && publicKey is null)
        {
            return Report(false, choice.Key is null ? VcsWords.SshNeedsKey : VcsWords.NotSshKey(Words.Verbatim(choice.Key)));
        }
        GitResult set = await repository.SetSigningAsync(choice with { PublicKey = publicKey });
        Signatures.Forget();
        SigningChanged?.Invoke(this, EventArgs.Empty);
        return Report(set.Succeeded, set.Succeeded
            ? VcsWords.SigningSetUp(choice.Global ? "true" : "false", (await repository.SigningAsync()).KeyShown, choice.SignEvery ? "true" : "false")
            : VcsWords.SigningNotSetUp(set.Said));
    }

    /// <summary>An SSH key's public half: given whole (key::), its file's first line, or the .pub beside its private half.</summary>
    private static string? PublicKeyOf(string key, string root)
    {
        if (key.StartsWith("key::", StringComparison.Ordinal))
        {
            return key[5..];
        }
        if (key.StartsWith("ssh-", StringComparison.Ordinal))
        {
            return key;
        }
        string file = Path.GetFullPath(PathNames.Expanded(key) ?? key, root);
        foreach (string candidate in file.EndsWith(".pub", StringComparison.Ordinal) ? [file] : new[] { file + ".pub", file })
        {
            try
            {
                if (File.Exists(candidate) && File.ReadLines(candidate).FirstOrDefault()?.Trim() is { } line && line.Contains(' ', StringComparison.Ordinal)
                    && !line.Contains("PRIVATE KEY", StringComparison.Ordinal))
                {
                    return line;
                }
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                IdeErrors.Write($"Commit Signing: {candidate} could not be read: {unread.Message}");
            }
        }
        return null;
    }

    /// <summary>The global git config git config --global writes: GIT_CONFIG_GLOBAL's, else ~/.gitconfig, but where only
    /// XDG's git/config is there.</summary>
    public static string GlobalConfigFile
    {
        get
        {
            if (Environment.GetEnvironmentVariable(GitVariables.ConfigGlobal) is { Length: > 0 } named)
            {
                return named;
            }
            string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gitconfig");
            return !File.Exists(home) && XdgFolders.Config(XdgFolders.Own) is { } config && File.Exists(Path.Combine(config, "git", "config"))
                ? Path.Combine(config, "git", "config") : home;
        }
    }

    /// <summary>The allowed signers file Commit Signing… lists the person's key in where it sets signing up for all their
    /// repositories: git's own folder in the person's config folder (XDG_CONFIG_HOME, else ~/.config); null where the person
    /// has no home to find it in.</summary>
    public static string? GlobalAllowedSigners =>
        XdgFolders.Config(XdgFolders.Own) is { } config ? Path.Combine(config, "git", "allowed_signers") : null;

    /// <summary>Who answers git through <paramref name="ask"/>: this build's own executable, run by git as its helper, asking
    /// over a socket in the state's socket folder; null where that folder cannot be had, when git asks nobody.</summary>
    public static GitAsker? AskerOf(Func<GitQuestion, CancellationToken, Task<GitAnswer>> ask)
    {
        try
        {
            return new GitAsker(Product.Program, SocketFolders.Own(State.StateStore.DefaultRoot), ask);
        }
        catch (Exception unowned) when (unowned is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"Git: asks nobody for a login, as the socket folder cannot be had: {unowned.Message}");
            return null;
        }
    }

    /// <summary>What an operation asked for again while it works says.</summary>
    private Words UnderWay(string id) => Work?.Of(id) is { } under ? ActionWork.Busy(under) : VcsWords.AlreadyUnderWay;

    /// <summary>An operation's outcome, told to the status bar in the words it is returned in.</summary>
    private VcsOutcome Report(bool succeeded, Words message)
    {
        ActionWork.Tell(succeeded, message);
        Message?.Invoke(this, message);
        return new VcsOutcome(succeeded, message);
    }

    /// <summary>An operation refused before it begins, told as one that failed is.</summary>
    public VcsOutcome Refuse(Words why) => Report(false, why);

    /// <summary>The last commit's message, which Amend starts from.</summary>
    public async Task<string?> LastMessageAsync()
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return null;
        }
        Task<string?> read = repository.LastMessageAsync();
        if (lastMessageHeld is { } held)
        {
            lastMessageHeld = null;
            await held;
        }
        return await read;
    }

    /// <summary>What the next read of the last commit's message waits for before it answers (<see cref="HoldNextLastMessage"/>).</summary>
    private Task? lastMessageHeld;

    /// <summary>Holds the next answer of <see cref="LastMessageAsync"/> until <paramref name="until"/> ends, for a test of
    /// what is typed meanwhile.</summary>
    public void HoldNextLastMessage(Task until) => lastMessageHeld = until;

    public Task<VcsOutcome> CheckoutAsync(string branch) =>
        SwitchAsync(repository => repository.CheckoutAsync(branch), VcsWords.CheckedOut(Words.Verbatim(branch)), VcsWords.GitCheckout);

    /// <summary>The Git log's commit actions: each saves first, and the open files follow what it did.</summary>
    public Task<VcsOutcome> CheckoutRevisionAsync(string hash) =>
        SwitchAsync(repository => repository.CheckoutRevisionAsync(hash), VcsWords.CheckedOut(Words.Verbatim(GitHashes.Short(hash))), VcsWords.GitCheckout);

    public Task<VcsOutcome> NewBranchAtAsync(string name, string hash) =>
        BranchMadeAsync(name, repository => repository.NewBranchAtAsync(name, hash), VcsWords.CreatedCheckedOutAt(Words.Verbatim(name), Words.Verbatim(GitHashes.Short(hash))));

    /// <summary>Why Cherry-Pick cannot make a commit's change again on the head: the head's history holds it already;
    /// null where it can.</summary>
    public async Task<Words?> WhyNotCherryPickAsync(string hash) => git is { } repository && await repository.IsMergedAsync(hash) ? HasAlready(hash) : null;

    /// <summary>What Cherry-Pick says of a commit the head's history holds, greyed or refused.</summary>
    public Words HasAlready(string hash) => VcsWords.HasCommitAlready(Words.Verbatim(Branch ?? "HEAD"), Words.Verbatim(GitHashes.Short(hash)));

    public Task<VcsOutcome> CherryPickAsync(string hash) =>
        SignedSwitchAsync((repository, signer) => repository.CherryPickAsync(hash, signer), VcsWords.CherryPicked(Words.Verbatim(GitHashes.Short(hash))), VcsWords.GitCherryPick, VcsWords.CherryPickConflicts);

    public Task<VcsOutcome> RevertAsync(string hash) =>
        SignedSwitchAsync((repository, signer) => repository.RevertAsync(hash, signer), VcsWords.Reverted(Words.Verbatim(GitHashes.Short(hash))), VcsWords.GitRevert, VcsWords.RevertConflicts);

    public Task<VcsOutcome> ResetAsync(string hash, ResetMode mode) =>
        SwitchAsync(repository => repository.ResetAsync(hash, mode), VcsWords.ResetTo(Words.Verbatim(Branch ?? "HEAD"), Words.Verbatim(GitHashes.Short(hash)), Words.Verbatim(mode.ToString().ToLowerInvariant())), VcsWords.GitReset);

    /// <summary>The Git log's branches, as its branches panel lists them, with the remotes; none outside a working tree.</summary>
    public async Task<(IReadOnlyList<BranchInfo> Branches, IReadOnlyList<string> Remotes)> BranchTreeAsync() =>
        git is { } repository ? await repository.BranchTreeAsync() : ([], []);

    /// <summary>The local branches, the remotes' and the tags, the one committed to last first, with the remotes; none outside a
    /// working tree.</summary>
    public async Task<(IReadOnlyList<BranchInfo> Branches, IReadOnlyList<string> Remotes)> RecentBranchesAsync() =>
        git is { } repository ? await repository.RecentBranchesAsync() : ([], []);

    /// <summary>The remote a remote's branch is of: the longest of <paramref name="remotes"/> its name begins with, else what
    /// comes before its first slash; empty for one with no slash, of no remote.</summary>
    public static string RemoteOf(BranchInfo branch, IReadOnlyList<string> remotes) =>
        remotes.Where(r => branch.Name.StartsWith(r + "/", StringComparison.Ordinal)).MaxBy(r => r.Length)
        ?? branch.Name[..Math.Max(0, branch.Name.IndexOf('/', StringComparison.Ordinal))];

    /// <summary>Whether a remote-tracking branch is of no remote, as git svn names one with no prefix (<see cref="RemoteOf"/>): there is
    /// nowhere to delete it, and git makes no local branch that tracks it.</summary>
    public static bool IsOfNoRemote(BranchInfo branch) => branch.Kind == RefKind.Remote && !branch.Name.Contains('/', StringComparison.Ordinal);

    /// <summary>The local branches, the one committed to last first; none outside a working tree.</summary>
    public async Task<IReadOnlyList<BranchInfo>> LocalBranchesAsync() => git is { } repository ? await repository.LocalBranchesAsync() : [];

    /// <summary>Checkout from the branches panel: a local branch checked out; a remote's as a local branch of the same name
    /// tracking it, or that local branch where there is one already; a tag on its own (a detached head).</summary>
    public Task<VcsOutcome> CheckoutRefAsync(BranchInfo branch, IReadOnlyList<BranchInfo> all)
    {
        if (branch.Kind == RefKind.Local)
        {
            return CheckoutAsync(branch.Name);
        }
        if (branch.Kind == RefKind.Tag)
        {
            return SwitchAsync(repository => repository.CheckoutRevisionAsync(branch.Ref.FullName), VcsWords.CheckedOut(Words.Verbatim(branch.Name)), VcsWords.GitCheckout);
        }
        return LocalOf(branch, all) is { } local ? CheckoutAsync(local)
            : IsOfNoRemote(branch) ? Task.FromResult(Refuse(Refusals.TrackedNowhere(branch.Name)))
            : SwitchAsync(repository => repository.CheckoutTrackingAsync(branch.Name), VcsWords.CheckedOutNewBranch(Words.Verbatim(LocalNameOf(branch)), Words.Verbatim(branch.Name)), VcsWords.GitCheckout);
    }

    /// <summary>The local branch a remote's branch is checked out as: its name past the remote's.</summary>
    private static string LocalNameOf(BranchInfo branch) => branch.Name[(branch.Name.IndexOf('/', StringComparison.Ordinal) + 1)..];

    /// <summary>The local branch Checkout of a remote's branch checks out where there is one: the one tracking it, else the
    /// one of its name; null where it makes one.</summary>
    public static string? LocalOf(BranchInfo remote, IReadOnlyList<BranchInfo> all) =>
        all.FirstOrDefault(b => b.Kind == RefKind.Local && b.Upstream == remote.Name)?.Name
        ?? all.FirstOrDefault(b => b.Kind == RefKind.Local && b.Name == LocalNameOf(remote))?.Name;

    /// <summary>What Checkout of a branch or tag moves the working tree to, as git names it: the local branch it checks
    /// out, the remote's branch it makes one from, or the tag.</summary>
    public static string TargetOf(BranchInfo branch, IReadOnlyList<BranchInfo> all) =>
        branch.Kind == RefKind.Remote && LocalOf(branch, all) is { } local ? $"refs/heads/{local}" : branch.Ref.FullName;

    /// <summary>The uncommitted changes git would have to write over to move the working tree to <paramref name="target"/>
    /// (<see cref="Git.InTheWayAsync"/>); null where it would carry them along, or there is no working tree.</summary>
    public async Task<ChangesInTheWay?> InTheWayAsync(string target) => git is { } repository ? await repository.InTheWayAsync(target) : null;

    /// <summary>The uncommitted changes git would have to write over to merge a change into the head: a cherry-pick's or a
    /// revert's of a commit, a merge's or a rebase's of a branch (<see cref="Git.InTheWayOfAsync"/>); null where it would carry
    /// them along, or there is no working tree.</summary>
    public async Task<ChangesInTheWay?> InTheWayOfAsync(MergeOperation operation, string revision) =>
        git is { } repository ? await repository.InTheWayOfAsync(operation, revision) : null;

    /// <summary>The uncommitted changes as they stand once what is open is saved and the status read again, which a checkout
    /// would take along; none, and why, where the saves were refused.</summary>
    public async Task<(IReadOnlyList<FileChange> Changes, Words? Unsaved)> ChangesSavedAsync()
    {
        UiThread.Check();
        if (await SavedFirstAsync() is { } unsaved)
        {
            return ([], unsaved);
        }
        await RefreshAsync();
        return (Changes, null);
    }

    /// <summary>A checkout (<paramref name="checkout"/>, to <paramref name="to"/>) with the uncommitted changes stashed
    /// first, new files too, under words saying where the checkout went, and unstashed again where it fails: what came of
    /// it, and the stash it left where it went.</summary>
    public async Task<(VcsOutcome Outcome, StashInfo? Stash)> StashedCheckoutAsync(string to, Func<Task<VcsOutcome>> checkout)
    {
        VcsOutcome stashed = await StashAsync(StashedFor(to));
        if (!stashed.Succeeded)
        {
            return (stashed, null);
        }
        (StashInfo? stash, VcsOutcome? lost) = await StashMadeAsync(stashed);
        if (lost is not null)
        {
            return (lost, null);
        }
        VcsOutcome switched = await checkout();
        if (switched.Succeeded || stash is null)
        {
            return (switched, switched.Succeeded ? stash : null);
        }
        VcsOutcome back = await UnstashAsync(stash, pop: true);
        return (Report(false, back.Succeeded ? VcsWords.UnstashedAgain(switched.Said) : VcsWords.NotUnstashedAgain(switched.Said, back.Said)), null);
    }

    /// <summary>A change of the tree (<paramref name="change"/>: a checkout, a merge, a rebase, an update and the like, said as
    /// <paramref name="what"/>) with the uncommitted changes stashed first, new files too, and put back after it, or where it
    /// failed; left in the stash list, and said so, where it stopped for conflicts or they meet one. What came of it.</summary>
    public async Task<VcsOutcome> StashedChangeAsync(Words what, Func<Task<VcsOutcome>> change)
    {
        VcsOutcome stashed = await StashAsync($"Changes stashed for {what.English}");
        if (!stashed.Succeeded)
        {
            return stashed;
        }
        (StashInfo? stash, VcsOutcome? lost) = await StashMadeAsync(stashed);
        if (lost is not null)
        {
            return lost;
        }
        VcsOutcome changed = await change();
        if (stash is null)
        {
            return changed;
        }
        if (Merge.Operation is not MergeOperation.None)
        {
            return Report(changed.Succeeded, VcsWords.LeftStashed(changed.Said));
        }
        VcsOutcome unstashed = await UnstashAsync(stash, pop: true);
        return !changed.Succeeded ? Report(false, unstashed.Succeeded ? VcsWords.UnstashedAgain(changed.Said) : VcsWords.NotUnstashedAgain(changed.Said, unstashed.Said))
            : unstashed.Succeeded ? Report(true, VcsWords.UnstashedAfter(changed.Said))
            : Report(false, VcsWords.PutBackKept(changed.Said, unstashed.Said));
    }

    /// <summary>The stash just made (<paramref name="stashed"/>); or, where git can't list it, so nothing could put it back,
    /// what stops there, saying where the changes are.</summary>
    private async Task<(StashInfo? Stash, VcsOutcome? Lost)> StashMadeAsync(VcsOutcome stashed)
    {
        try
        {
            return ((await StashesAsync()).FirstOrDefault(), null);
        }
        catch (GitUnreadException unread)
        {
            return (null, Report(false, Clauses.Then(VcsWords.LeftStashed(stashed.Said), unread.Why)));
        }
    }

    /// <summary>What a stash a checkout made says, beside the branch git names it was made on.</summary>
    public static string StashedFor(string to) => $"Changes left as {to} was checked out";

    /// <summary>The stashes a checkout made that are unstashed as the branch they were made on is checked out again, by the
    /// folder's repositories' tops, as the folder keeps them.</summary>
    public IReadOnlyList<ReturningStash> Returning
    {
        get => returning;
        set
        {
            if (!returning.SequenceEqual(value))
            {
                returning = value;
                KeptChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private IReadOnlyList<ReturningStash> returning = [];

    /// <summary>Has <paramref name="stash"/> unstashed as <paramref name="branch"/> is checked out again here.</summary>
    public void ReturnOnCheckout(string branch, StashInfo stash)
    {
        if (git is { } repository)
        {
            Returning = [.. returning.Where(r => !(r.Repository == repository.Root && r.Branch == branch)), new ReturningStash(repository.Root, branch, stash.Commit)];
        }
    }

    /// <summary>What was to be unstashed as <paramref name="branch"/> is checked out again here waits for the branch's new name, or for none.</summary>
    private void ReturnTo(string branch, string? now)
    {
        if (git is { } repository)
        {
            IEnumerable<ReturningStash> waiting = returning.Where(r => r.Repository == repository.Root && r.Branch == branch);
            Returning = [.. returning.Where(r => r.Repository != repository.Root || (r.Branch != branch && r.Branch != now)),
                .. now is null ? [] : waiting.Select(r => r with { Branch = now })];
        }
    }

    /// <summary>The stash to unstash now that <paramref name="branch"/> is checked out again, taken from those kept, where it
    /// is listed still; null where none is.</summary>
    public async Task<StashInfo?> TakeReturningAsync(string branch)
    {
        if (git is not { } repository || returning.FirstOrDefault(r => r.Repository == repository.Root && r.Branch == branch) is not { } kept)
        {
            return null;
        }
        IReadOnlyList<StashInfo> stashes;
        try
        {
            stashes = await StashesAsync();
        }
        catch (GitUnreadException)
        {
            // Kept, for the next checkout of the branch.
            return null;
        }
        Returning = [.. returning.Where(r => r != kept)];
        return stashes.FirstOrDefault(s => s.Commit == kept.Stash);
    }

    /// <summary>New Branch from: a branch made where another (or a tag) is, checked out.</summary>
    public Task<VcsOutcome> NewBranchFromAsync(string name, BranchInfo from) =>
        BranchMadeAsync(name, repository => repository.NewBranchAtAsync(name, from.Ref.FullName), VcsWords.CheckedOutNewBranch(Words.Verbatim(name), Words.Verbatim(from.Name)));

    /// <summary>Merge into Current: another branch merged into the one checked out; one that stops for conflicts opens the
    /// Conflicts dialog. Named to git by git's own short name, which its message and conflict markers say ("Merge branch
    /// 'feature'"), never the full name's "refs/heads/feature".</summary>
    public Task<VcsOutcome> MergeAsync(BranchInfo branch)
    {
        string into = Branch ?? "HEAD";
        return SignedSwitchAsync((repository, signer) => repository.MergeAsync(branch.Ref.GitName ?? branch.Ref.FullName, signer), VcsWords.MergedTo(Words.Verbatim(branch.Name), Words.Verbatim(into)), VcsWords.GitMerge, VcsWords.MergedWithConflictsNamed(Words.Verbatim(branch.Name)));
    }

    /// <summary>Rebase Current onto Selected; one that stops for conflicts opens the Conflicts dialog.</summary>
    public Task<VcsOutcome> RebaseOntoAsync(BranchInfo onto)
    {
        if (Branch is not { } current)
        {
            return Task.FromResult(Report(false, VcsWords.RebaseDetached));
        }
        if (WhyNotUntrusted is { } untrusted)
        {
            return Task.FromResult(Report(false, untrusted));
        }
        return SignedSwitchAsync((repository, signer) => repository.RebaseAsync(onto.Ref.FullName, signer: signer), VcsWords.RebasedOn(Words.Verbatim(current), Words.Verbatim(onto.Name)), VcsWords.GitRebase, VcsWords.RebaseStoppedConflicts);
    }

    /// <summary>Checkout and Rebase onto Current: a local branch checked out and rebased onto the branch that was.</summary>
    public Task<VcsOutcome> CheckoutAndRebaseAsync(BranchInfo branch)
    {
        if (Branch is not { } current)
        {
            return Task.FromResult(Report(false, VcsWords.RebaseDetached));
        }
        if (WhyNotUntrusted is { } untrusted)
        {
            return Task.FromResult(Report(false, untrusted));
        }
        return SignedSwitchAsync((repository, signer) => repository.RebaseAsync($"refs/heads/{current}", branch.Name, signer), VcsWords.CheckedOutAndRebased(Words.Verbatim(branch.Name), Words.Verbatim(current)), VcsWords.GitRebase, VcsWords.RebaseStoppedConflicts);
    }

    /// <summary>Why Interactively Rebase from Here cannot plan a rebase now: no working tree, or git in the middle of
    /// something; null where it can.</summary>
    public Words? WhyNotInteractiveRebase => git is null ? NoRepository
        : WhyNotUntrusted is { } untrusted ? untrusted
        : Merge.UnderWay is { } underWay ? VcsWords.FinishOrAbortFirst(underWay)
        : IsBusy ? VcsWords.GitBusy
        : null;

    /// <summary>Interactively Rebase from Here's plan: <paramref name="from"/> and the commits after it up to HEAD, each
    /// picked, or why there is none.</summary>
    public async Task<(RebasePlan? Plan, Words? WhyNot)> RebasePlanAsync(CommitInfo from)
    {
        UiThread.Check();
        if (WhyNotInteractiveRebase is { } refused)
        {
            return (null, refused);
        }
        return await git!.RebasePlanAsync(from.Hash);
    }

    /// <summary>Where a planned rebase will stop for conflicts, foreseen off the window's thread by replaying it
    /// (<see cref="Git.ConflictsAheadAsync"/>); null where git cannot say, or there is no repository.</summary>
    public Task<IReadOnlyList<ForeseenConflict>?> ConflictsAheadAsync(RebasePlan plan, CancellationToken cancel)
    {
        UiThread.Check();
        return git is { } repository ? BackgroundWork.Run(() => repository.ConflictsAheadAsync(plan, cancel), cancel) : Task.FromResult<IReadOnlyList<ForeseenConflict>?>(null);
    }

    /// <summary>An interactive rebase as planned, held as its action's work: one change in Local History, stopping where git
    /// does, at an edit (said as the Commit window says it) or for conflicts (the Conflicts dialog).</summary>
    public async Task<VcsOutcome> InteractiveRebaseAsync(RebasePlan plan)
    {
        if ((WhyNotInteractiveRebase ?? plan.WhyNot) is { } refused)
        {
            return Report(false, refused);
        }
        if (Busy(AppActions.InteractiveRebase, VcsWords.Rebasing, out Working? work) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        string branch = Branch ?? "HEAD";
        int made = plan.Outcome().Count;
        return await SignedSwitchAsync((repository, signer) => repository.InteractiveRebaseAsync(plan, Product.Program, signer),
            VcsWords.RebasedAsPlanned(Words.Verbatim(branch), made, plan.Commits.Count), VcsWords.GitRebase, VcsWords.RebaseStoppedConflicts);
    }

    /// <summary>Skip Commit, where a rebase stopped for its conflicts: that commit left out and the rest replayed, held as
    /// its action's work.</summary>
    public async Task<VcsOutcome> SkipRebaseAsync()
    {
        if (WhyNotSkip is { } refused)
        {
            return Report(false, refused);
        }
        return await RebaseOnAsync(AppActions.SkipRebase, VcsWords.SkippingCommit, (repository, signer) => repository.SkipRebaseAsync(signer));
    }

    /// <summary>A rebase stopped for its conflicts taken on (<paramref name="step"/>: Skip Commit, Continue Rebase), held as the
    /// action's work, signing as the person's git config says.</summary>
    private async Task<VcsOutcome> RebaseOnAsync(string id, Words stage, Func<Git, Signer, Task<GitResult>> step)
    {
        if (Busy(id, stage, out Working? work) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        return await SignedSwitchAsync(step, VcsWords.RebaseSuccessful, VcsWords.GitRebase, VcsWords.RebaseStoppedConflicts);
    }

    /// <summary>Why Skip Commit cannot leave a commit out now: no rebase under way, or one stopped at a step of its list,
    /// whose commit is made already; null where it stopped for conflicts.</summary>
    public Words? WhyNotSkip => Merge.Operation is not MergeOperation.Rebase ? VcsWords.NoRebaseInProgress
        : Merge.Stop is not null ? VcsWords.StoppedCommitMade(Merge.UnderWay ?? Words.Verbatim(string.Empty))
        : WhyNotUntrusted;

    /// <summary>Rename of a local branch.</summary>
    public async Task<VcsOutcome> RenameBranchAsync(BranchInfo branch, string name)
    {
        VcsOutcome renamed = await SwitchAsync(repository => repository.RenameBranchAsync(branch.Name, name), VcsWords.BranchRenamed(Words.Verbatim(branch.Name), Words.Verbatim(name)),
            VcsWords.GitBranch);
        if (renamed.Succeeded)
        {
            ReturnTo(branch.Name, name);
        }
        return renamed;
    }

    /// <summary>Those of some local branches with commits nothing else holds, by their full names (<see cref="Git.WithOwnCommitsAsync"/>).</summary>
    public async Task<IReadOnlySet<string>> WithOwnCommitsAsync(IReadOnlyList<BranchInfo> branches) =>
        git is { } repository ? await repository.WithOwnCommitsAsync(branches) : new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Local branches deleted one after another, whatever they hold, until git refuses one: what came of it, and those
    /// that went, as <see cref="RestoreBranchesAsync"/> brings them back.</summary>
    public async Task<(VcsOutcome Outcome, IReadOnlyList<DeletedBranch> Deleted)> DeleteBranchesAsync(IReadOnlyList<BranchInfo> branches)
    {
        List<DeletedBranch> gone = [];
        VcsOutcome outcome = await SwitchAsync(async repository =>
        {
            GitResult last = new(0, string.Empty, string.Empty);
            foreach (BranchInfo branch in branches)
            {
                (last, DeletedBranch? was) = await repository.DeleteBranchAsync(branch.Name, branch.Hash);
                if (was is null)
                {
                    Words why = VcsWords.BranchesNotDeleted(why: last.Said, count: gone.Count);
                    return gone.Count == 0 ? last : last with { Why = why, Error = why.English };
                }
                gone.Add(was);
            }
            return last;
        }, branches is [var only] ? VcsWords.DeletedBranch(Words.Verbatim(only.Name)) : VcsWords.DeletedBranches(branches.Count), VcsWords.GitBranch);
        return (outcome, gone);
    }

    /// <summary>Deleted branches brought back, those there still passed over: null once each is, else why the first that could
    /// not be was not.</summary>
    public async Task<Words?> RestoreBranchesAsync(IReadOnlyList<DeletedBranch> deleted)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return NoRepository;
        }
        Words? why = null;
        foreach (DeletedBranch was in deleted)
        {
            GitResult made = await repository.RestoreBranchAsync(was);
            why ??= made.Succeeded ? null : VcsWords.BranchNotPutBack(Words.Verbatim(was.Name), made.Said);
        }
        await RefreshAsync();
        return why;
    }

    /// <summary>Delete of a remote's branch, on the remote, or of a tag.</summary>
    public Task<VcsOutcome> DeleteRefAsync(BranchInfo branch, IReadOnlyList<string>? remotes = null)
    {
        switch (branch.Kind)
        {
            case RefKind.Tag:
                return SwitchAsync(repository => repository.DeleteTagAsync(branch.Name),
                    VcsWords.DeletedTagHere(Words.Verbatim(branch.Name)), VcsWords.GitTag);
            default:
                if (IsOfNoRemote(branch))
                {
                    return Task.FromResult(Refuse(Refusals.DeletedNowhere(branch.Name)));
                }
                string remote = RemoteOf(branch, remotes ?? []);
                return RemoteSwitchAsync(AppActions.Push, VcsWords.Deleting(Words.Verbatim(branch.Name)), VcsWords.DeleteStopped, (repository, stopping, asker) => repository.DeleteRemoteBranchAsync(remote, branch.Name[(remote.Length + 1)..], stopping, asker),
                    VcsWords.DeletedRemoteBranch(Words.Verbatim(branch.Name)), VcsWords.GitPush);
        }
    }

    /// <summary>The tag of this name as it stands, or null where there is none or no working tree.</summary>
    public async Task<TagInfo?> TagOfAsync(string name) => git is { } repository ? await repository.TagOfAsync(name) : null;

    /// <summary>The commit a revision names as the log lists it, or null where it names none or there is no working tree.</summary>
    public async Task<CommitInfo?> CommitAtAsync(string revision) => git is { } repository ? await repository.CommitAtAsync(revision) : null;

    /// <summary>The remotes' names; none outside a working tree.</summary>
    public async Task<IReadOnlyList<string>> RemotesAsync() => git is { } repository ? await repository.RemotesAsync() : [];

    /// <summary>New Tag…'s plan carried out, held as its action's work: the tag made, or moved from the commit it named, an
    /// annotated one signed as planned (a key's passphrase asked in the window, one not signed saying why and how to mend
    /// it), then pushed where planned, in place of the remote's own of the name where it moves one; told in words that say
    /// what it means for others.</summary>
    public async Task<VcsOutcome> MakeTagAsync(TagPlan plan)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        if (plan.PushTo is not null && WhyNotRemote is { } untrusted)
        {
            return Report(false, untrusted);
        }
        (Words name, Words commit) = (Words.Verbatim(plan.Name), Words.Verbatim(plan.Commit.Short));
        Words making = plan.Moving is null ? VcsWords.TaggingAs(commit, name) : VcsWords.MovingTag(name, commit);
        if (Busy(AppActions.NewTag, making, out Working? work, stoppable: plan.PushTo is not null) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        return await OneAtATimeAsync(async () =>
        {
            GitResult made;
            if (plan.Sign)
            {
                (Signer signer, SigningSetup setup) = await SignerAsync(repository, CommitSigning.AsConfigured with { Sign = true });
                made = Unsigned(await repository.MakeTagAsync(plan, signer), setup with { Signs = true });
            }
            else
            {
                made = await repository.MakeTagAsync(plan);
            }
            if (!made.Succeeded)
            {
                return Report(false, plan.Moving is null ? VcsWords.TagNotMade(name, made.Said) : VcsWords.TagNotMoved(name, made.Said));
            }
            Words done = plan.Moving is null
                ? VcsWords.TagMade(commit, name, plan.IsAnnotated ? plan.Sign ? "signed" : "annotated" : "plain")
                : VcsWords.TagMoved(name, Words.Verbatim(GitHashes.Short(plan.Moving.Commit)), commit);
            if (plan.PushTo is not { } remote)
            {
                await RefreshAsync();
                return Report(true, plan.Moving is null ? VcsWords.TagAlone(done) : VcsWords.TagMovedAlone(done));
            }
            work?.Say(VcsWords.PushingTagName(name, Words.Verbatim(remote)));
            GitResult? pushed = await RemoteAsync(work, (stopping, asker) => repository.PushTagAsync(remote, plan.Name, replace: plan.Moving is not null, stopping, asker));
            await RefreshAsync();
            Words to = Words.Verbatim(remote);
            return pushed is null ? Report(false, VcsWords.TagPushStopped(done, to))
                : !pushed.Succeeded ? Report(false, VcsWords.TagPushFailed(done, to, pushed.Said))
                : Report(true, plan.Moving is null ? VcsWords.TagPushed(done, to) : VcsWords.TagMovedPushed(done, to));
        }, refused => refused);
    }

    /// <summary>The remote a tag goes to or is deleted on: the only one, or the one of several the person chooses, asked
    /// as <paramref name="asking"/> ("Push tag v1.0 to"); null where there is none, said as every outcome is.</summary>
    public async Task<string?> TagRemoteAsync(string tag, Words asking)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return Refused(NoRepository);
        }
        if (WhyNotRemote is { } untrusted)
        {
            return Refused(untrusted);
        }
        IReadOnlyList<string> remotes;
        try
        {
            remotes = await repository.RemotesAsync();
        }
        catch (GitUnreadException unread)
        {
            return Refused(unread.Why);
        }
        return remotes switch
        {
            [string only] => only,
            [] => Refused(VcsWords.NoRemoteForTag(Words.Verbatim(tag))),
            _ when ChooseRemote is { } choose => await choose(asking, remotes) ?? Refused(VcsWords.NoRemoteChosenForTag(Words.Verbatim(tag))),
            _ => Refused(VcsWords.RemotesNoneToAsk(remotes.Count, Words.Verbatim(string.Join(", ", remotes)))),
        };

        string? Refused(Words why)
        {
            Report(false, why);
            return null;
        }
    }

    /// <summary>A tag's Push…: the tag pushed to <paramref name="remote"/>, in place of the remote's own of the name where
    /// <paramref name="replace"/>; one the remote refused for having its own says so, which the window asks to replace.</summary>
    public async Task<TagPush> PushTagAsync(string tag, string remote, bool replace = false)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return new TagPush(Report(false, NoRepository), false);
        }
        if (WhyNotRemote is { } untrusted)
        {
            return new TagPush(Report(false, untrusted), false);
        }
        (Words named, Words to) = (Words.Verbatim(tag), Words.Verbatim(remote));
        if (Busy(AppActions.Push, VcsWords.PushingTag(named, to), out Working? work, stoppable: true) is { } underWay)
        {
            return new TagPush(underWay, false);
        }
        using Working? held = work;
        GitResult? pushed = await RemoteAsync(work, (stopping, asker) => repository.PushTagAsync(remote, tag, replace, stopping, asker));
        await RefreshAsync();
        if (pushed is null)
        {
            return new TagPush(Report(false, VcsWords.PushStopped), false);
        }
        if (!pushed.Succeeded && TagNames.RemoteHasAnother(pushed))
        {
            return new TagPush(Report(false, VcsWords.RemoteHasOwnTag(to, named)), true);
        }
        return new TagPush(pushed.Succeeded
            ? Report(true, replace ? VcsWords.PushedTagReplacing(named, to) : VcsWords.PushedTag(named, to))
            : Report(false, VcsWords.TagNotPushed(named, to, pushed.Said)), false);
    }

    /// <summary>A tag's Delete on Remote…: the tag deleted on <paramref name="remote"/>, this repository's own kept.</summary>
    public async Task<VcsOutcome> DeleteRemoteTagAsync(string tag, string remote)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        if (WhyNotRemote is { } untrusted)
        {
            return Report(false, untrusted);
        }
        (Words named, Words on) = (Words.Verbatim(tag), Words.Verbatim(remote));
        if (Busy(AppActions.Push, VcsWords.DeletingTagOn(named, on), out Working? work, stoppable: true) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        GitResult? deleted = await RemoteAsync(work, (stopping, asker) => repository.DeleteRemoteTagAsync(remote, tag, stopping, asker));
        await RefreshAsync();
        return deleted is null ? Report(false, VcsWords.DeleteStopped)
            : deleted.Succeeded ? Report(true, VcsWords.DeletedTagOn(named, on))
            : Report(false, VcsWords.TagNotDeletedOn(named, on, deleted.Said));
    }

    /// <summary>The repository's working trees, the main one first; none outside a working tree. Where they are not those the
    /// branches and the log list, these follow at once, not as the system tells of the change.</summary>
    public async Task<IReadOnlyList<WorktreeInfo>> WorktreesAsync()
    {
        if (git is not { } repository)
        {
            return [];
        }
        IReadOnlyList<WorktreeInfo> read = await repository.WorktreesAsync();
        string stamp = await BackgroundWork.Run(() => repository.LinkedWorktreesStamp);
        if (git == repository && knownHistory is { } known && known.Worktrees != stamp)
        {
            IdeErrors.Observe(RefreshAsync());
        }
        return read;
    }

    /// <summary>Whether a working tree is the one the window shows.</summary>
    public bool Shows(WorktreeInfo worktree) => git is { } repository && PathNames.Same(PathNames.Canonical(worktree.Folder), repository.Root);

    /// <summary>Why Open Worktree… has nothing to offer: no working tree, or none but this one.</summary>
    public Words? WhyNotOpenWorktree => git is not { } repository ? NoRepository : repository.HasLinkedWorktrees ? null : Refusals.NoOtherWorktree;

    /// <summary>Why New Worktree… cannot add one: no working tree, or a folder not trusted, where checking a branch out
    /// would run the repository's filters and hooks.</summary>
    public Words? WhyNotNewWorktree => git is null ? NoRepository : WhyNotRemote;

    /// <summary>New Worktree…'s plan carried out, held as its action's work: a branch checked out in a folder of its own,
    /// made first where it is new; told in words that say what a worktree is.</summary>
    public async Task<VcsOutcome> AddWorktreeAsync(WorktreePlan plan)
    {
        UiThread.Check();
        if (WhyNotNewWorktree is { } refused)
        {
            return Report(false, refused);
        }
        if (Busy(AppActions.NewWorktree, VcsWords.CheckingOutIn(Words.Verbatim(plan.Branch), Words.Verbatim(Path.GetFileName(plan.Folder))), out Working? work) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        GitResult added = await git!.AddWorktreeAsync(plan);
        await RefreshAsync();
        return added.Succeeded
            ? Report(true, VcsWords.CheckedOutInWorktree(Words.Verbatim(plan.Branch), Words.Verbatim(PathNames.Shown(plan.Folder, null))))
            : Report(false, VcsWords.NoWorktreeMade(Words.Verbatim(plan.Branch), added.Said));
    }

    /// <summary>How many files a working tree has changed or new; null with git's reason where it could not say, and with none
    /// where the folder is gone.</summary>
    public async Task<(int? Count, Words? Unsaid)> WorktreeChangesAsync(WorktreeInfo worktree) =>
        git is { } repository && worktree.Gone is null ? await repository.WorktreeChangesAsync(worktree.Folder) : (null, null);

    /// <summary>The removals of working trees under way, and those that left one there, by its folder.</summary>
    private readonly Dictionary<string, WorktreeRemoval> removals = new(PathNames.Comparer);

    /// <summary>A working tree's removal, under way or, until it was seen (<see cref="ForgetStayed"/>), why the last left it
    /// there; null with none.</summary>
    public WorktreeRemoval? RemovalOf(WorktreeInfo worktree) => removals.GetValueOrDefault(PathNames.Canonical(worktree.Folder));

    /// <summary>Raised as a working tree's removal begins, once it is gone from the working trees git lists, as it stays, and as
    /// that is forgotten.</summary>
    public event EventHandler? RemovalsChanged;

    /// <summary>Why the last removal left these working trees there was seen: said no more.</summary>
    public void ForgetStayed(IEnumerable<WorktreeInfo> seen)
    {
        UiThread.Check();
        int forgotten = 0;
        foreach (WorktreeInfo worktree in seen.Where(w => RemovalOf(w) is { Stayed: not null }).ToList())
        {
            removals.Remove(PathNames.Canonical(worktree.Folder));
            forgotten++;
        }
        if (forgotten > 0)
        {
            RemovalsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A working tree removed (<see cref="TrashWorktreeAsync"/>), its row wherever it is listed saying so until it
    /// has gone, or why it stayed; one going already is refused, another beside it is not.</summary>
    public async Task<VcsOutcome> RemoveWorktreeAsync(WorktreeInfo worktree)
    {
        UiThread.Check();
        if (WhyNotUntrusted is { } untrusted)
        {
            return Report(false, untrusted);
        }
        string folder = PathNames.Canonical(worktree.Folder);
        // A work of its own, so Open Worktree… opens meanwhile.
        if (Busy($"{AppActions.Worktrees} {folder}", VcsWords.RemovingWorktree(Words.Verbatim(worktree.Name)), out Working? work, stoppable: false) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        VcsOutcome? came = null;
        // The next one asked for: what is said of the last is over.
        foreach (string stayed in removals.Where(each => !each.Value.IsUnderWay).Select(each => each.Key).ToList())
        {
            removals.Remove(stayed);
        }
        removals[folder] = new WorktreeRemoval();
        RemovalsChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            return came = await TrashWorktreeAsync(worktree);
        }
        finally
        {
            if (came is { Succeeded: false, Said: { } stayed })
            {
                removals[folder] = new WorktreeRemoval(stayed);
            }
            else
            {
                removals.Remove(folder);
            }
            RemovalsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A working tree's folder gone: what answers agents about it ended, and its folder moved to the Trash off the
    /// window's thread, as a large one takes a while (the Recycle Bin reads every file), its changes no commit holds with
    /// it (none where the folder is gone already), then forgotten by git; told where the folder went. Its branch and
    /// commits stay.</summary>
    private async Task<VcsOutcome> TrashWorktreeAsync(WorktreeInfo worktree)
    {
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        Trashed? went = null;
        if (worktree.Gone is null)
        {
            (Task Until, TaskCompletionSource Holding)? hold = trashHeld;
            trashHeld = null;
            try
            {
                went = await BackgroundWork.Run(async () =>
                {
                    if (hold is { } holding)
                    {
                        holding.Holding.SetResult();
                        await holding.Until;
                    }
                    // A Passenger that answers an agent about it goes first: what works in the folder keeps Windows from moving it.
                    using IDisposable removing = await Mcp.WorktreeClaims.RemovingAsync(PathNames.Canonical(worktree.Folder));
                    return Trash.Move(worktree.Folder);
                });
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                return Report(false, VcsWords.WorktreeNotTrashed(Words.Verbatim(worktree.Name), RefusedException.Of(refused)));
            }
        }
        GitResult forgot = await repository.ForgetWorktreeAsync(worktree.Folder);
        await RefreshAsync();
        Words gone = VcsWords.WorktreeGone(worktree.Gone is not null ? "forgot" : went is null ? "trashed" : "trashedAt",
            Words.Verbatim(went is null ? string.Empty : PathNames.Shown(went.At, null)), Words.Verbatim(worktree.Name));
        return !forgot.Succeeded ? Report(false, VcsWords.WorktreeNotForgotten(gone, forgot.Said))
            : Report(true, worktree.BranchName is { } branch ? VcsWords.WorktreeGoneBranchStays(gone, Words.Verbatim(branch)) : gone);
    }

    /// <summary>Update of a local branch: the one checked out updated as Update Project does, another brought
    /// forward to the branch it tracks.</summary>
    public Task<VcsOutcome> UpdateBranchAsync(BranchInfo branch)
    {
        if (branch.IsCurrent)
        {
            return UpdateAsync();
        }
        if (branch.UpstreamRemote is not { } remote || branch.UpstreamBranch is not { } tracked)
        {
            return Task.FromResult(Report(false, Refusals.Untracked(branch.Name)));
        }
        return RemoteSwitchAsync(AppActions.UpdateProject, VcsWords.UpdatingBranch(Words.Verbatim(branch.Name)), VcsWords.UpdateStopped, (repository, stopping, asker) => repository.FetchIntoAsync(remote, tracked, branch.Name, stopping, asker),
            VcsWords.UpdatedBranch(Words.Verbatim(branch.Name)), VcsWords.GitUpdate);
    }

    /// <summary>The remotes with their URLs, in git's order; none outside a working tree.</summary>
    public async Task<IReadOnlyList<RemoteInfo>> RemoteUrlsAsync() => git is { } repository ? await repository.RemoteUrlsAsync() : [];

    /// <summary>A URL as Passenger shows it anywhere: a password or token it holds masked (<see cref="ContainerSecrets"/>).</summary>
    public static string UrlShown(string url) => ContainerSecrets.InSaid(url);

    /// <summary>Add Remote… and Edit Remote…'s plan carried out, held as Manage Remotes…'s work: a new remote added, then its
    /// branches fetched where planned; one there renamed (its branches here and those tracking them following) and given
    /// its new URL, each only where it changed; told in words that say what it means here.</summary>
    public async Task<VcsOutcome> SaveRemoteAsync(RemotePlan plan)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        if (plan.Fetch && WhyNotRemote is { } untrusted)
        {
            return Report(false, untrusted);
        }
        if (Busy(AppActions.ManageRemotes, plan.Was is null ? VcsWords.AddingRemote(Words.Verbatim(plan.Name)) : VcsWords.ChangingRemote(Words.Verbatim(plan.Was)), out Working? work, stoppable: plan.Fetch) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        return await OneAtATimeAsync(async () =>
        {
            Words url = Words.Verbatim(UrlShown(plan.Url));
            Words named = Words.Verbatim(plan.Name);
            if (plan.Was is null)
            {
                GitResult added = await repository.AddRemoteAsync(plan.Name, plan.Url);
                if (!added.Succeeded)
                {
                    await RemotesMovedAsync();
                    return Report(false, VcsWords.RemoteNotAdded(named, added.Said));
                }
                if (!plan.Fetch)
                {
                    await RemotesMovedAsync();
                    return Report(true, VcsWords.RemoteAdded(named, url));
                }
                work?.Say(VcsWords.FetchingRemote(named));
                GitResult? fetched = await RemoteAsync(work, (stopping, asker) => repository.FetchRemoteAsync(plan.Name, stopping, asker));
                await RemotesMovedAsync();
                return fetched is null ? Report(false, VcsWords.RemoteAddedFetchStopped(named, url))
                    : fetched.Succeeded ? Report(true, VcsWords.RemoteAddedFetched(named, url))
                    : Report(false, VcsWords.RemoteAddedNotFetched(named, url, fetched.Said));
            }
            Words was = Words.Verbatim(plan.Was);
            bool renaming = false;
            string name = plan.Was;
            if (plan.Name != plan.Was)
            {
                GitResult renamed = await repository.RenameRemoteAsync(plan.Was, plan.Name);
                if (!renamed.Succeeded)
                {
                    await RemotesMovedAsync();
                    return Report(false, VcsWords.RemoteNotRenamed(was, renamed.Said));
                }
                name = plan.Name;
                renaming = true;
            }
            RemoteInfo? stands;
            try
            {
                stands = (await repository.RemoteUrlsAsync()).FirstOrDefault(r => r.Name == name);
            }
            catch (GitUnreadException unread)
            {
                await RemotesMovedAsync();
                return Report(false, renaming ? VcsWords.RemoteRenamedUrlUnchanged(was, named, unread.Why) : VcsWords.RemoteUrlUnchanged(Words.Verbatim(name), unread.Why));
            }
            if (stands is not null && stands.Url != plan.Url)
            {
                GitResult repointed = await repository.SetRemoteUrlAsync(name, plan.Url);
                await RemotesMovedAsync();
                return repointed.Succeeded
                    ? Report(true, renaming ? VcsWords.RemoteRenamedRepointed(was, named, url) : VcsWords.RemoteRepointed(Words.Verbatim(name), url))
                    : Report(false, renaming ? VcsWords.RemoteRenamedUrlUnchanged(was, named, repointed.Said) : VcsWords.RemoteUrlUnchanged(Words.Verbatim(name), repointed.Said));
            }
            await RemotesMovedAsync();
            return Report(true, renaming ? VcsWords.RemoteRenamed(was, named) : VcsWords.RemoteAsItWas(Words.Verbatim(name)));
        }, refused => refused);
    }

    /// <summary>The local branches that track a remote's branch.</summary>
    public async Task<IReadOnlyList<string>> TrackingAsync(string remote) =>
        [.. (await LocalBranchesAsync()).Where(b => b.UpstreamRemote == remote).Select(b => b.Name)];

    /// <summary>Remove Remote…, once the person agreed: the remote forgotten with its branches here, the local branches that
    /// tracked it tracking nothing; the repository it named keeps everything.</summary>
    public async Task<VcsOutcome> RemoveRemoteAsync(string name)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        if (Busy(AppActions.ManageRemotes, VcsWords.RemovingRemote(Words.Verbatim(name)), out Working? work) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        return await OneAtATimeAsync(async () =>
        {
            IReadOnlyList<string> tracking = await TrackingAsync(name);
            GitResult removed = await repository.RemoveRemoteAsync(name);
            await RemotesMovedAsync();
            return removed.Succeeded ? Report(true, VcsWords.RemovedRemote(name, tracking.Count, Plural.Listed(Words.Names(tracking))))
                : Report(false, VcsWords.RemoteNotRemoved(Words.Verbatim(name), removed.Said));
        }, refused => refused);
    }

    /// <summary>Git read again after the remotes were changed, the lists that show them too: one with no branch fetched moves no
    /// ref by which they would follow it.</summary>
    private Task RemotesMovedAsync()
    {
        knownHistory = null;
        return RefreshAsync();
    }

    /// <summary>What pushing a local branch to a remote's branch would send, as the remote was last fetched; none outside a
    /// working tree.</summary>
    public async Task<PushPreview?> PushPreviewAsync(string branch, string remote, string remoteBranch) =>
        git is { } repository ? await repository.PushPreviewAsync(branch, remote, remoteBranch) : null;

    /// <summary>The Push dialog's plan carried out, held as Push's work: the branch pushed to the remote's branch named,
    /// whatever it tracks, tracking that one from then on where planned, and forced under a lease where planned (Force
    /// Push), which git refuses where someone pushed there since it was last fetched.</summary>
    public async Task<VcsOutcome> PushToAsync(PushPlan plan)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        if (WhyNotRemote is { } untrusted)
        {
            return Report(false, untrusted);
        }
        (Words branch, Words there) = (Words.Verbatim(plan.Branch), Words.Verbatim($"{plan.Remote}/{plan.RemoteBranch}"));
        if (Busy(AppActions.Push, plan.Force ? VcsWords.ForcePushingBranchTo(branch, Words.Verbatim(plan.Remote)) : VcsWords.PushingBranchTo(branch, Words.Verbatim(plan.Remote)), out Working? work, stoppable: true) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        GitResult? pushed = await RemoteAsync(work, (stopping, asker) => repository.PushToAsync(plan, stopping, asker));
        if (pushed is { RefusedAsBehind: true })
        {
            return await BehindAsync(repository, work, plan);
        }
        await RefreshAsync();
        string track = plan.Track ? "true" : "false";
        return pushed is null ? Report(false, plan.Force ? VcsWords.ForcePushStopped : VcsWords.PushStopped)
            : !pushed.Succeeded ? Report(false, plan.Force ? VcsWords.NotForcePushedTo(branch, there, pushed.PushRefused) : VcsWords.NotPushedTo(branch, there, pushed.PushRefused))
            : Report(true, plan.Force ? VcsWords.ForcePushedTo(branch, there, track) : VcsWords.PushedTo(branch, there, track));
    }

    /// <summary>What a push came to that was refused as the remote's branch has commits the branch lacks: how many, once they are
    /// fetched, so the next look at it knows them, and that Update comes first.</summary>
    private async Task<VcsOutcome> BehindAsync(Git repository, Working? work, PushPlan plan)
    {
        work?.Say(VcsWords.FetchingRemote(Words.Verbatim(plan.Remote)));
        GitResult? fetched = await RemoteAsync(work, (stopping, asker) => repository.FetchRemoteAsync(plan.Remote, stopping, asker));
        int newer = fetched is { Succeeded: true } ? (await repository.PushPreviewAsync(plan.Branch, plan.Remote, plan.RemoteBranch)).RemoteAhead : 0;
        await RefreshAsync();
        return Report(false, VcsWords.RemoteHasNewer(Words.Verbatim($"{plan.Remote}/{plan.RemoteBranch}"), newer)) with { UpdateFirst = true };
    }

    /// <summary>The files a Show Diff with Working Tree tab lists: those that differ between a branch or tag and the
    /// working tree, or those a stash holds.</summary>
    public async Task<IReadOnlyList<FileChange>> ChangesSinceAsync(WorkingTreeComparison compared) => git is not { } repository ? []
        : compared.Stash is { } stash ? await repository.StashFilesAsync(stash)
        : await repository.ChangesSinceAsync(compared.Revision);

    /// <summary>The commits of one revision another lacks ("main..feature"), newest first.</summary>
    public async Task<IReadOnlyList<CommitInfo>> LogAsync(IReadOnlyList<string> revisions) =>
        git is { } repository ? await repository.LogAsync(revisions: revisions) : [];

    /// <summary>Creates a branch from the head and checks it out.</summary>
    public Task<VcsOutcome> NewBranchAsync(string name) =>
        BranchMadeAsync(name, repository => repository.NewBranchAsync(name), VcsWords.CreatedCheckedOut(Words.Verbatim(name)));

    /// <summary>A branch made and checked out. What was stashed on one gone that had its name isn't this one's to unstash, and stays in the stash list.</summary>
    private async Task<VcsOutcome> BranchMadeAsync(string name, Func<Git, Task<GitResult>> make, Words made)
    {
        VcsOutcome outcome = await SwitchAsync(make, made, VcsWords.GitCheckout);
        if (outcome.Succeeded)
        {
            ReturnTo(name, null);
        }
        return outcome;
    }

    /// <summary>Stash Changes: every uncommitted change put away under a message, new files too unless
    /// <paramref name="untracked"/> is false; the open files take the head's text again.</summary>
    public Task<VcsOutcome> StashAsync(string message, bool untracked = true) => WhyNotStash is { } unfiltered
        ? Task.FromResult(Report(false, unfiltered))
        : SwitchAsync(repository => repository.StashAsync(message.Trim(), untracked), untracked ? VcsWords.StashedChanges : VcsWords.StashedChangesNewLeft, VcsWords.GitStash);

    /// <summary>Why files cannot take a revision's text here (Get from Branch): in a folder not trusted, one git stores
    /// through a filter; null where each can.</summary>
    public async Task<Words?> WhyNotWrittenOutAsync(IReadOnlyList<string> paths) => git is { } repository ? await repository.WhyNotWrittenOutAsync(paths) : NoRepository;

    /// <summary>The files a stash holds, its new files last; none outside a working tree.</summary>
    public async Task<IReadOnlyList<FileChange>> StashFilesAsync(StashInfo stash) => git is { } repository ? await repository.StashFilesAsync(stash) : [];

    /// <summary>The stash of this one's commit where the list has it now; null where it is listed no more.</summary>
    public async Task<StashInfo?> StashNowAsync(StashInfo stash) => git is { } repository ? await repository.StashNowAsync(stash) : null;

    /// <summary>A dropped stash put back at the top of the list (a drop's Undo): null once back, else why not.</summary>
    public async Task<Words?> RestoreStashAsync(StashInfo stash)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return NoRepository;
        }
        GitResult stored = await repository.StoreStashAsync(stash.Commit, stash.Message);
        await RefreshAsync();
        return stored.Succeeded ? null : VcsWords.StashNotPutBack(Words.Verbatim(stash.Said.Message), stored.Said);
    }

    public async Task<IReadOnlyList<StashInfo>> StashesAsync() => git is { } repository ? await repository.StashesAsync() : [];

    /// <summary>Unstash Changes: a stash's changes back in the files, the stash dropped after with
    /// <paramref name="pop"/>.</summary>
    public Task<VcsOutcome> UnstashAsync(StashInfo stash, bool pop) => SwitchAsync(async repository =>
    {
        // Git keeps no record of an unstash that stopped for conflicts: the stash names their sides until they are resolved.
        if (Conflicts.Count == 0 && await repository.StashNowAsync(stash) is { } now)
        {
            unstashed = string.Create(CultureInfo.InvariantCulture, $"stash@{{{now.Index}}}");
        }
        readsBeforeUnstash = long.MaxValue;
        try
        {
            return await repository.UnstashAsync(stash, pop);
        }
        finally
        {
            readsBeforeUnstash = readsBegun;
        }
    }, pop ? VcsWords.Unstashed(Words.Verbatim(stash.Said.Message)) : VcsWords.AppliedStash(Words.Verbatim(stash.Said.Message)), VcsWords.GitUnstash, VcsWords.UnstashedWithConflicts);

    /// <summary>Drops a stash, the one of its commit wherever the list now has it.</summary>
    public Task<VcsOutcome> DropStashAsync(StashInfo stash) =>
        SwitchAsync(repository => repository.DropStashAsync(stash), VcsWords.DroppedStash(Words.Verbatim(stash.Said.Message)), VcsWords.GitStash);

    /// <summary>Why files cannot be staged or unstaged: none chosen, one in conflict (resolved first), or a folder of no
    /// repository.</summary>
    public Words? WhyNotStage(IReadOnlyList<FileChange> changes) =>
        git is null ? NoRepository
        : changes.Count == 0 ? VcsWords.NoChangedFileChosen
        : changes.FirstOrDefault(c => c.Kind is ChangeKind.Conflicted) is { } conflicted ? VcsWords.InConflictResolveFirst(Words.Verbatim(conflicted.Name))
        : null;

    /// <summary>Stages files whole (<see cref="Git.StageAsync"/>), a rename's old name with it, or unstages them (<see
    /// cref="Git.UnstageAsync"/>), a rename keeping its move in the index, every open file saved first, then reads the
    /// status again.</summary>
    public Task<VcsOutcome> StageAsync(IReadOnlyList<FileChange> changes, bool stage) =>
        IndexChangeAsync(stage, repository => stage
            ? repository.StageAsync([.. changes.SelectMany(c => c.From is { } from ? new[] { c.Path, from } : [c.Path])])
            : repository.UnstageAsync([.. changes.Where(c => c.From is null).Select(c => c.Path)], [.. changes.Where(c => c.From is not null).Select(c => (c.From!, c.Path))]),
            VcsWords.FilesCount(changes.Count));

    /// <summary>Stages files whole as the disk has them, one gone taken out of the index, for what a merge under way is to
    /// commit; then reads the status again.</summary>
    public Task<VcsOutcome> StageAsTheyStandAsync(IReadOnlyList<string> paths) =>
        IndexChangeAsync(stage: true, repository => repository.StageAsync(paths), VcsWords.FilesCount(paths.Count));

    /// <summary>Stages some of a file's changes (<see cref="Git.StageChangesAsync"/>), then reads the status again.</summary>
    public Task<VcsOutcome> StageChangesAsync(string path, PartialCommit chosen) =>
        IndexChangeAsync(stage: true, repository => repository.StageChangesAsync(path, InItsEncoding(path, chosen)), VcsWords.ChangesOf(Said(chosen.Diff, chosen.Hunks), Words.Verbatim(Path.GetFileName(path))));

    /// <summary>Unstages some of a file's changes, by their lines in the last commit (<see cref="Git.UnstageChangesAsync"/>),
    /// then reads the status again.</summary>
    public Task<VcsOutcome> UnstageChangesAsync(FileChange change, FileDiff diff, IReadOnlyList<DiffHunk> changes) =>
        IndexChangeAsync(stage: false, repository => repository.UnstageChangesAsync(change.Path, InItsEncoding(change.Path, new PartialCommit(diff, changes, change.From))), VcsWords.ChangesOf(Said(diff, changes), Words.Verbatim(change.Name)));

    /// <summary>Chosen changes with the encoding their file is read in here, as the diff they are of read both its sides.</summary>
    private PartialCommit InItsEncoding(string path, PartialCommit chosen) => chosen with { ReadAs = EncodingOf(path) };

    /// <summary>Changes of a diff as a person names them: "change 2", "2 changes", or "3 lines" where some are parts of one.</summary>
    public static Words Said(FileDiff diff, IReadOnlyList<DiffHunk> changes) =>
        changes.All(diff.Hunks.Contains) ? changes.Count == 1 ? VcsWords.ChangeNumber(diff.Hunks.ToList().IndexOf(changes[0]) + 1) : VcsWords.ChangesCount(changes.Count)
        : VcsWords.LinesCount(changes.Sum(c => Math.Max(c.OldCount, c.NewCount)));

    private async Task<VcsOutcome> IndexChangeAsync(bool stage, Func<Git, Task<GitResult>> change, Words what)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        return await OneAtATimeAsync(async () =>
        {
            // Staged as the editor shows it.
            if (await SavedFirstAsync() is { } unsaved)
            {
                return Report(false, unsaved);
            }
            GitResult changed = await change(repository);
            await RefreshAsync();
            return changed.Succeeded ? Report(true, stage ? VcsWords.Staged(what) : VcsWords.Unstaged(what))
                : Report(false, stage ? VcsWords.NotStaged(what, changed.Said) : VcsWords.NotUnstaged(what, changed.Said));
        }, refused => refused);
    }

    /// <summary>What git's index holds at each path (its mode and blob, or none), for putting it back as it was; a
    /// <see cref="GitUnreadException"/> where git could not say.</summary>
    public async Task<IReadOnlyList<(string Path, (string Mode, string Blob)? Entry)>> IndexEntriesAsync(IReadOnlyList<string> paths)
    {
        if (git is not { } repository)
        {
            return [];
        }
        string[] distinct = [.. paths.Distinct(PathNames.Comparer)];
        IReadOnlyList<(string Mode, string Blob)?> held = await repository.IndexEntriesAsync(distinct);
        return [.. distinct.Select((path, i) => (path, held[i]))];
    }

    /// <summary>Puts git's index's entries back as <paramref name="entries"/> has them, then reads the status again: null
    /// once put, else why not.</summary>
    public async Task<Words?> PutIndexEntriesAsync(IReadOnlyList<(string Path, (string Mode, string Blob)? Entry)> entries)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return NoRepository;
        }
        VcsOutcome put = await OneAtATimeAsync(async () =>
        {
            GitResult written = await repository.PutIndexEntriesAsync(entries);
            await RefreshAsync();
            return new VcsOutcome(written.Succeeded, written.Succeeded ? Words.Verbatim(string.Empty) : written.Said);
        }, refused => refused);
        return put.Problem;
    }

    /// <summary>A file's text as git's index holds it, read as checking it out would write it, or null where it holds none, or
    /// git could not say, which a diff's stage buttons take alike.</summary>
    public async Task<string?> IndexTextAsync(string path)
    {
        try
        {
            return (await VersionAsync(string.Empty, path, path))?.Text;
        }
        catch (GitUnreadException)
        {
            return null;
        }
    }

    /// <summary>Puts files back as the last commit has them, the unversioned ones moved to the Trash once git has put back
    /// the rest (<see cref="MoveToTrash"/>), what stands in the way of one before it (<see cref="Git.InTheWay"/>); the open ones
    /// take their text from disk again, once <paramref name="after"/> has taken what it will of them. <paramref name="before"/>
    /// is run with what was in the way once that is gone and what is open saved, before anything goes back, which nothing does
    /// where it says why not.</summary>
    public async Task<VcsOutcome> RollbackAsync(IReadOnlyList<FileChange> changes, Func<IReadOnlyList<string>, Task<Words?>>? before = null, Action? after = null)
    {
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        if (changes.Count == 0)
        {
            return Report(false, VcsWords.NoFilesToRollBack);
        }
        if (WhyNotRollback(changes) is { } unfiltered)
        {
            return Report(false, unfiltered);
        }
        return await OneAtATimeAsync(async () =>
        {
            if (await SavedFirstAsync() is { } unsaved)
            {
                return Report(false, unsaved);
            }
            using IDisposable? named = Activity?.Invoke(VcsWords.RollbackActivity);
            IReadOnlyList<string> inTheWay = await BackgroundWork.Run(() => repository.InTheWay(changes));
            if (await TrashedAsync(inTheWay) is { Count: > 0 } kept)
            {
                await RefreshAsync();
                return Report(false, kept.Aggregate(Clauses.Below));
            }
            if (before is not null && await before(inTheWay) is { } unkept)
            {
                await RefreshAsync();
                return Report(false, unkept);
            }
            GitResult rolled = await repository.RollbackAsync(changes);
            // A name given back is the last commit's file by now, whatever was listed there.
            HashSet<string> back = new(changes.Where(c => c.Kind is not ChangeKind.Unversioned).SelectMany(c => c.From is { } from ? new[] { from, c.Path } : [c.Path]), PathNames.Comparer);
            IReadOnlyList<Words> stayed = await TrashedAsync([.. changes.Where(c => c.Kind is ChangeKind.Unversioned && !back.Contains(c.Path)
                && !inTheWay.Any(way => PathNames.Within(c.Path, way))).Select(c => c.Path)]);
            after?.Invoke();
            ReloadOpenFiles();
            await RefreshAsync();
            Words[] said = [.. rolled.Succeeded ? [] : new[] { rolled.Said }, .. stayed];
            return said.Length == 0 ? Report(true, VcsWords.RolledBack(changes.Count)) : Report(false, said.Aggregate(Clauses.Below));
        }, refused => refused);

        async Task<IReadOnlyList<Words>> TrashedAsync(IReadOnlyList<string> paths) => paths.Count == 0 ? []
            : MoveToTrash is { } trash ? await trash(VcsWords.RollbackNamed(Plural.Listed(Words.Names([.. changes.Select(c => c.Name)]))), paths)
            : [.. paths.Select(p => VcsWords.LeftNoTrash(Words.Verbatim(Path.GetFileName(p))))];
    }

    /// <summary>Runs a change to the working tree unless another is still running, which it refuses, answering with what
    /// <paramref name="refused"/> makes of the refusal, as of one that had to know what git could not say.</summary>
    private async Task<T> OneAtATimeAsync<T>(Func<Task<T>> change, Func<VcsOutcome, T> refused)
    {
        UiThread.Check();
        if (IsBusy)
        {
            return refused(Report(false, VcsWords.GitBusy));
        }
        IsBusy = true;
        BusyChanged?.Invoke(this, EventArgs.Empty);
        // Held whole, the waits between its gits too (a rollback's retries): the files and the lists follow what it did.
        using GitHold held = new();
        changing = held;
        try
        {
            return await change();
        }
        catch (GitUnreadException unread)
        {
            return refused(Report(false, unread.Why));
        }
        finally
        {
            changing = null;
            IsBusy = false;
            BusyChanged?.Invoke(this, EventArgs.Empty);
            idle?.TrySetResult();
            idle = null;
        }
    }

    /// <summary>Back from another program, the open files take what was written to them meanwhile as
    /// <see cref="ReloadOpenFiles"/> would, but read off the window's thread and only where a file's length or time moved
    /// (<see cref="OpenDocument.TakeDiskTextAsync"/>): read on that thread, every open file would hold the window as it
    /// comes back, on Windows long enough for a click on the taskbar to restore it to be refused.</summary>
    public void TakeOpenFilesFromDisk()
    {
        UiThread.Check();
        foreach (OpenDocument document in documents.Keys.Where(d => d.HoldsText).ToList())
        {
            IdeErrors.Observe(document.TakeDiskTextAsync(CancellationToken.None));
        }
    }

    /// <summary>The open files take their text from disk again where something else changed it and they have no
    /// unsaved changes. A preview, with no text, is decoded again only when the folder watcher hears its file change.</summary>
    public void ReloadOpenFiles()
    {
        UiThread.Check();
        foreach (OpenDocument document in documents.Keys.Where(d => d.HoldsText).ToList())
        {
            document.Reload();
        }
    }

    /// <summary>Runs a change to the working tree and its files, what it changes kept in Local History under the
    /// <paramref name="activity"/>'s name; one that can stop for conflicts (an unstash, a cherry-pick) says so in
    /// <paramref name="conflicted"/>'s words when it did.</summary>
    private async Task<VcsOutcome> SwitchAsync(Func<Git, Task<GitResult>> change, Words done, Words activity, Words? conflicted = null)
    {
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        return await OneAtATimeAsync(async () =>
        {
            if (await SavedFirstAsync() is { } unsaved)
            {
                return Report(false, unsaved);
            }
            bool already = Conflicts.Count > 0;
            using IDisposable? named = Activity?.Invoke(activity);
            GitResult switched = await change(repository);
            if (switched.Succeeded)
            {
                ReloadOpenFiles();
            }
            await RefreshAsync();
            // Stopped for conflicts, the files hold them now: they are shown as they are on disk.
            if (!switched.Succeeded && !already && Conflicts.Count > 0)
            {
                ReloadOpenFiles();
            }
            if (conflicted is not null && !already && Conflicted(conflicted, done) is { } stopped)
            {
                return stopped;
            }
            return Report(switched.Succeeded, switched.Succeeded ? RebaseStopped() ?? done : switched.Said);
        }, refused => refused);
    }

    /// <summary>A change to the tree that goes to a remote (a branch brought forward from its upstream, one deleted there),
    /// run as <see cref="SwitchAsync"/> runs one but held as <paramref name="id"/>'s work, which Stop ends with git and all it
    /// started, saying <paramref name="stopped"/>.</summary>
    private async Task<VcsOutcome> RemoteSwitchAsync(string id, Words stage, Words stopped, Func<Git, CancellationToken, GitAsker?, Task<GitResult>> change, Words done, Words activity)
    {
        if (WhyNotRemote is { } untrusted)
        {
            return Report(false, untrusted);
        }
        if (Busy(id, stage, out Working? work, stoppable: true) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        return await SwitchAsync(async repository => await RemoteAsync(work, (stopping, asker) => change(repository, stopping, asker))
            ?? new GitResult(1, string.Empty, stopped.English) { Why = stopped }, done, activity);
    }

    /// <summary>Accept Yours or Accept Theirs: conflicted files take that side whole (or go, where it deleted them) and
    /// are marked resolved; the open ones show it.</summary>
    public async Task<VcsOutcome> AcceptAsync(IReadOnlyList<GitConflict> conflicts, bool yours)
    {
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        if (conflicts.Count == 0)
        {
            return Report(false, VcsWords.NoFilesToResolve);
        }
        // Rebasing, yours is the branch being rebased: git's theirs.
        bool theirs = yours == Sides.Swapped;
        return await OneAtATimeAsync(async () =>
        {
            if (await SavedFirstAsync() is { } unsaved)
            {
                return Report(false, unsaved);
            }
            using IDisposable? named = ActivityOver?.Invoke(yours ? VcsWords.AcceptYoursActivity : VcsWords.AcceptTheirsActivity, [.. conflicts.Select(c => c.Path)]);
            GitResult accepted = await repository.AcceptAsync(conflicts, theirs);
            ReloadOpenFiles();
            await RefreshAsync();
            Words names = Words.Verbatim(string.Join(", ", conflicts.Select(c => c.Name)));
            return Report(accepted.Succeeded, accepted.Succeeded ? yours ? VcsWords.AcceptedYours(names) : VcsWords.AcceptedTheirs(names) : accepted.Said);
        }, refused => refused);
    }

    /// <summary>A conflicted file's three versions as the merge window lays them out: the one both sides came from, and
    /// yours on the left and theirs on the right (empty where a side deleted it, a <see cref="GitUnreadException"/> where git
    /// could not read one), with the words for each; null where a side is binary. Each is read as checking it out would write it, in the file's encoding (<see cref="InConflict"/>),
    /// so a Windows-1252 letter is itself on every side rather than a replacement character UTF-8 makes of it.</summary>
    public async Task<MergeTexts?> MergeTextsAsync(string path)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return null;
        }
        ConflictSides sides = Sides;
        System.Text.Encoding? encoding = InConflict(path)?.Encoding;
        (byte[]? common, byte[]? ours, byte[]? theirs) = await repository.StagesAsync(path);
        if (new[] { common, ours, theirs }.Any(b => b is not null && FileText.LooksBinary(b)))
        {
            return null;
        }
        string Read(byte[]? bytes) => bytes is null ? string.Empty : FileVersion.Read(bytes, encoding, path).Text ?? string.Empty;
        return new MergeTexts(path, Read(common), Read(sides.Swapped ? theirs : ours), Read(sides.Swapped ? ours : theirs), sides);
    }

    /// <summary>The conflicted file as git left it in the working tree, read as its editor reads it (in the encoding the
    /// open file has, when that reads it): the encoding, byte order mark and line breaks the merge's result is written in.</summary>
    private FileText? InConflict(string path)
    {
        try
        {
            return File.Exists(path) ? FileText.Load(path, documents.Keys.FirstOrDefault(d => d.Path == path)?.Encoding) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The merge window's Apply: the result written to the file in the encoding, byte order mark and line breaks
    /// the working tree has it in (CRLF under core.autocrlf, as git checked it out), one gone from it made as its .editorconfig
    /// asks, and once it has landed the file marked resolved; the open files show it.</summary>
    public async Task<VcsOutcome> ResolveAsync(string path, string text)
    {
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        if (Conflicts.FirstOrDefault(c => PathNames.Same(c.Path, path)) is { IsBinary: true } binary)
        {
            return Report(false, VcsWords.BinaryNotWritten(Words.Verbatim(binary.Name)));
        }
        return await OneAtATimeAsync(async () =>
        {
            if (await SavedFirstAsync() is { } unsaved)
            {
                return Report(false, unsaved);
            }
            using IDisposable? named = ActivityOver?.Invoke(VcsWords.ResolveConflictActivity, [path]);
            if (await WrittenAsync(path, text) is { } unwritten)
            {
                return Report(false, unwritten);
            }
            GitResult marked = await repository.MarkResolvedAsync(path);
            ReloadOpenFiles();
            await RefreshAsync();
            return Report(marked.Succeeded, marked.Succeeded ? VcsWords.Resolved(Words.Verbatim(Path.GetFileName(path))) : marked.Said);
        }, refused => refused);
    }

    /// <summary>Another version's text put in a file's place, in the form the file has, and the open files showing it; nothing said
    /// to Git. Null once it is, else why not.</summary>
    public async Task<Words?> TakeTextAsync(string path, string text)
    {
        if (await SavedFirstAsync() is { } unsaved)
        {
            return unsaved;
        }
        Words? unwritten = await WrittenAsync(path, text);
        ReloadOpenFiles();
        return unwritten;
    }

    /// <summary>A text written over a file in the encoding, byte order mark and line breaks it has, one gone made as its
    /// .editorconfig asks: null once it has landed, as git stages what the disk has, else why not.</summary>
    private async Task<Words?> WrittenAsync(string path, string text)
    {
        try
        {
            if (InConflict(path) is { } before)
            {
                FileText.SaveOver(path, before, LineEndings.In(text, before.Break));
            }
            else
            {
                FileText.SaveNew(path, text);
            }
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            return RefusedException.Of(refused);
        }
        return await Editors.EditorArea.LandedAsync([path], waiting => Message?.Invoke(this, waiting)) is [(_, Exception unlanded), ..] ? RefusedException.Of(unlanded) : null;
    }

    /// <summary>What each side of the merge under way, or of the last one, added (<see cref="Git.AddedApartAsync"/>); null where
    /// there is none (a stash's conflicts are no merge's), or git could not say.</summary>
    public async Task<AddedApart?> AddedApartAsync()
    {
        try
        {
            return git is { } repository && (Merge.Operation is not MergeOperation.None || Conflicts.Count == 0) ? await repository.AddedApartAsync(Merge.Operation) : null;
        }
        catch (GitUnreadException)
        {
            return null;
        }
    }

    /// <summary>A file's text at a commit, read as its open file is; null where it has none there, or git could not say.</summary>
    public async Task<string?> TextAtAsync(string commit, string path)
    {
        try
        {
            return git is { } repository && await repository.BytesAtAsync(commit, path) is { } bytes ? FileVersion.Read(bytes, InConflict(path)?.Encoding, path).Text : null;
        }
        catch (GitUnreadException)
        {
            return null;
        }
    }

    /// <summary>A conflict solved earlier in the merge put back in conflict, the file left as it was saved.</summary>
    public async Task<VcsOutcome> ReopenConflictAsync(string path)
    {
        if (git is not { } repository)
        {
            return Report(false, NoRepository);
        }
        return await OneAtATimeAsync(async () =>
        {
            GitResult? reopened = await repository.ReopenConflictAsync(path);
            await RefreshAsync();
            return reopened is null ? Report(false, VcsWords.NoSolvedConflicts)
                : Report(reopened.Succeeded, reopened.Succeeded ? VcsWords.ConflictReopened(Words.Verbatim(Path.GetFileName(path))) : reopened.Said);
        }, refused => refused);
    }

    /// <summary>Abort Merge, Abort Rebase, Abort Cherry-Pick and Abort Revert, whichever is under way: the tree back as it
    /// was before the operation began, held as that action's work.</summary>
    public async Task<VcsOutcome> AbortAsync()
    {
        MergeOperation operation = Merge.Operation;
        if (operation.Command() is null)
        {
            return Report(false, VcsWords.NothingToAbort);
        }
        string id = operation switch
        {
            MergeOperation.Rebase => AppActions.AbortRebase,
            MergeOperation.CherryPick => AppActions.AbortCherryPick,
            MergeOperation.Revert => AppActions.AbortRevert,
            _ => AppActions.AbortMerge,
        };
        if (Busy(id, VcsWords.Aborting(operation.ToString()), out Working? work) is { } underWay)
        {
            return underWay;
        }
        using Working? held = work;
        return await SwitchAsync(repository => repository.AbortAsync(operation), VcsWords.AbortSucceeded(operation.ToString()), VcsWords.GitAbort(operation.ToString()));
    }

    /// <summary>Continue Rebase, once every conflict is resolved, held as its action's work.</summary>
    public async Task<VcsOutcome> ContinueRebaseAsync()
    {
        if (Merge.Operation is not MergeOperation.Rebase)
        {
            return Report(false, VcsWords.NoRebaseInProgress);
        }
        if (Conflicts.Count > 0)
        {
            return Report(false, VcsWords.ResolveToContinue);
        }
        if (WhyNotUntrusted is { } untrusted)
        {
            return Report(false, untrusted);
        }
        return await RebaseOnAsync(AppActions.ContinueRebase, VcsWords.ContinuingRebase, (repository, signer) => repository.ContinueRebaseAsync(signer));
    }

    /// <summary>A file's text as the last commit has it, or null when it has none (new, or outside the tree) or it is
    /// binary there (<see cref="HeadAsync"/>).</summary>
    public async Task<string?> HeadTextAsync(string path) => (await HeadAsync(path))?.Text;

    /// <summary>A file as the last commit has it, read as checking it out would write it and in the open file's encoding,
    /// or null when it has none (new, or outside the tree). A file opened since HEAD last moved is read on its own, in the
    /// commit the others were read in, a binary file's bytes only counted; its text is the same string until HEAD moves or
    /// the open file's encoding changes. For what shows it alone: none too where git could not say, asked anew the next time.</summary>
    public Task<FileVersion?> HeadAsync(string path)
    {
        UiThread.Check();
        if (git is not { } repository || !repository.IsInside(path) || (textsRead && textsOf is null))
        {
            return Task.FromResult<FileVersion?>(null);
        }
        if (!heads.TryGetValue(path, out HeadBytes? head))
        {
            HeadReads++;
            string revision = textsOf ?? "HEAD";
            // What the status found renamed is at its old name in the commit, asked for first.
            Task<StoredBytes?> stored = repository.StoredAtAsync(revision, renamed.ContainsKey(path) ? [Origin(path), path] : [path, Origin(path)]);
            head = new HeadBytes(headHeld is { } until ? HeldAsync(stored, until) : stored);
            headHeld = null;
            heads[path] = head;
        }
        System.Text.Encoding? encoding = EncodingOf(path);
        if (head.Read is not { } read || read.In?.CodePage != encoding?.CodePage)
        {
            head.Read = read = (encoding, ShownAsync(path, head, encoding));
        }
        return read.Version;
    }

    private async Task<FileVersion?> ShownAsync(string path, HeadBytes head, System.Text.Encoding? encoding)
    {
        try
        {
            return await ReadAsync(head.Bytes, encoding, path);
        }
        catch (GitUnreadException)
        {
            if (heads.GetValueOrDefault(path) == head)
            {
                heads.Remove(path);
            }
            return null;
        }
    }

    /// <summary>A file as the last commit has it (<see cref="HeadAsync"/>), for what acts on it: null only where it has none, a
    /// <see cref="GitUnreadException"/> where git could not say.</summary>
    public async Task<FileVersion?> KnownHeadAsync(string path)
    {
        Task<FileVersion?> shown = HeadAsync(path);
        if (heads.TryGetValue(path, out HeadBytes? head))
        {
            await head.Bytes;
        }
        return await shown;
    }

    /// <summary>Whether git stores a file's lines alike whichever of LF and CRLF ends them, as it stores the last commit's
    /// (<see cref="Git.BreaksStoredAlikeAsync"/>): asked once of the last commit's text as read, until HEAD moves or the
    /// open file's encoding changes, never of an edit.</summary>
    public async Task<bool> BreaksStoredAlikeAsync(string path)
    {
        UiThread.Check();
        Task<FileVersion?> version = HeadAsync(path);
        if (git is not { } repository || !heads.TryGetValue(path, out HeadBytes? head))
        {
            return false;
        }
        if (head.Breaks is not { } asked || asked.Of != version)
        {
            head.Breaks = asked = (version, BreaksStoredAlikeAsync(repository, textsOf ?? "HEAD", [path, Origin(path)], path, version));
        }
        return await asked.Alike;
    }

    /// <summary>Whether git stores a file's lines alike whichever of LF and CRLF ends them, as it stores a revision's
    /// <paramref name="version"/> of it, which it has at <paramref name="stored"/>.</summary>
    public async Task<bool> BreaksStoredAlikeAsync(string revision, string stored, FileVersion version, string path)
    {
        UiThread.Check();
        return git is { } repository && await BreaksStoredAlikeAsync(repository, revision, [stored], path, Task.FromResult<FileVersion?>(version));
    }

    private static async Task<bool> BreaksStoredAlikeAsync(Git repository, string revision, IReadOnlyList<string> paths, string path, Task<FileVersion?> version) =>
        await version is { Stored: { } text } && await repository.BreaksStoredAlikeAsync(revision, paths, path, text);

    /// <summary>How a file's bytes differ from the last commit's where either is binary, which have no lines to compare;
    /// null where both are text, or the file is in neither. The disk's are read as they come, and a binary file's in the
    /// last commit, never kept, as git writes them again: a large asset costs a probe and a buffer rather than its size.</summary>
    public async Task<BinaryChange?> BinaryChangeAsync(string path)
    {
        UiThread.Check();
        Task<FileVersion?> version = HeadAsync(path);
        (Git? repository, string revision) = (git, textsOf ?? "HEAD");
        Task<StoredBytes?> committed = repository is not null && heads.TryGetValue(path, out HeadBytes? read) ? read.Bytes : Task.FromResult<StoredBytes?>(null);
        StoredBytes? head = await version is null ? null : await committed;
        return head is { IsBinary: true } ? await repository!.BinaryChangeAsync(revision, [path, Origin(path)], path) : await Git.BinaryChangeAsync(head?.Text, path);
    }

    /// <summary>How a file's encoding or byte order mark differs from the last commit's, in words
    /// (<see cref="FileText.StoredChange"/>): the open file's as its save would write it, else the file's on disk; null
    /// where both are stored alike, or either is missing or binary.</summary>
    public async Task<Words?> EncodingChangeAsync(string path)
    {
        UiThread.Check();
        Task<FileVersion?> version = HeadAsync(path);
        OpenDocument? open = Holding(path);
        (System.Text.Encoding Encoding, bool Bom)? now = open is not null ? (open.Encoding, open.HasBom)
            : await BackgroundWork.Run(() => File.Exists(path) && FileText.Load(path) is { } disk ? (disk.Encoding, disk.HasBom) : ((System.Text.Encoding, bool)?)null);
        if (await version is not { Stored: { } head } || now is not { } stored)
        {
            return null;
        }
        return await BackgroundWork.Run(() => head.StoredChange(stored.Encoding, stored.Bom));
    }

    /// <summary>A file as a revision has it, read in the open file's encoding, or null when the revision has no such
    /// file; a <see cref="GitUnreadException"/> where git could not say.</summary>
    public async Task<FileVersion?> VersionAsync(string revision, string path, string readAs)
    {
        UiThread.Check();
        if (git is not { } repository)
        {
            return null;
        }
        System.Text.Encoding? encoding = EncodingOf(readAs);
        return await ReadAsync(repository.StoredAtAsync(revision, [path]), encoding, readAs);
    }

    /// <summary>Whether a revision holds a symbolic link at a path, which is no text of a file's (<see cref="Git.IsLinkAtAsync"/>).</summary>
    public Task<bool> IsLinkAtAsync(string revision, string path)
    {
        UiThread.Check();
        return git is { } repository ? repository.IsLinkAtAsync(revision, path) : Task.FromResult(false);
    }

    /// <summary>The encoding the open file at a path is read in, or null when none holds its text.</summary>
    private System.Text.Encoding? EncodingOf(string path) => Holding(path)?.Encoding;

    /// <summary>How many lines the changed files add and remove, as the lists of them say.</summary>
    public ChangedLines Lines => lines ??= new ChangedLines(this);

    private ChangedLines? lines;

    /// <summary>The open files' texts as the editor has them, by their paths, for the lines to be counted of.</summary>
    internal Dictionary<string, OpenText> OpenTexts()
    {
        Dictionary<string, OpenText> open = new(PathNames.Comparer);
        foreach (OpenDocument document in documents.Keys)
        {
            if (document.HoldsText)
            {
                open.TryAdd(document.Path, new OpenText(document.Text.Snapshot, document.Encoding));
            }
        }
        return open;
    }

    /// <summary>The open files edited since these texts of theirs were taken compared again, so their lines are counted of
    /// what they hold now (<see cref="ChangedLines.Edit"/>).</summary>
    internal void CompareEdited(IReadOnlyDictionary<string, OpenText> taken)
    {
        foreach (OpenDocument document in documents.Keys)
        {
            if (taken.TryGetValue(document.Path, out OpenText? then) && !ReferenceEquals(then.Text, document.Text.Snapshot))
            {
                IdeErrors.Observe(MarkAsync(document));
            }
        }
    }

    /// <summary>The commit HEAD named as the status last read it; null before the first commit.</summary>
    internal string? HeadCommit => textsOf;

    /// <summary>Canceled as the folder is left.</summary>
    internal CancellationToken Leaving => leaving.Token;

    /// <summary>What a commit takes of a changed file, against the last commit's version: the file as it is now, or as git's
    /// index holds it (<see cref="GoesInAsStaged"/>) where the two differ, staged in part or edited and not saved since;
    /// null for a change of no lines.</summary>
    public FileVersions? ToCommit(FileChange change) =>
        FileVersions.Between(change, FileVersions.Head, GoesInAsStaged(change) && (change.Staged is StagedState.Part || Holding(change.Path) is { IsModified: true })
            ? FileVersions.Index : FileVersions.WorkingTree);

    /// <summary>The open file that holds the text of a path, or null.</summary>
    private OpenDocument? Holding(string path) => documents.Keys.FirstOrDefault(d => d.HoldsText && PathNames.Same(d.Path, path));

    private static async Task<FileVersion?> ReadAsync(Task<StoredBytes?> bytes, System.Text.Encoding? encoding, string path) =>
        await bytes is { } read ? await BackgroundWork.Run(() => FileVersion.Read(read, encoding, path)) : null;

    /// <summary>A file or folder moved here (a rename, a code fix): until a commit has its files at their new paths,
    /// their change bars, diff and rollback compare with what the last commit has where they were. A move back where it
    /// came from (Undo's) takes the move out, so what comes at the name it left has no origin. What the index has of it
    /// moves with it, as git mv moves it, so the status shows a rename; the next read waits for that. The moves made
    /// together (a refactoring's, an Undo's) go to the index together, in one write.</summary>
    public void Moved(string from, string to)
    {
        int brought = moves.FindLastIndex(m => PathNames.Same(m.To, from));
        if (brought >= 0 && PathNames.Same(moves[brought].From, to))
        {
            moves.RemoveAt(brought);
        }
        else
        {
            moves.Add((from, to));
        }
        heads.Clear();
        if (git is not { } repository)
        {
            return;
        }
        if (unindexed is { } gathering)
        {
            gathering.Add((from, to));
            return;
        }
        List<(string From, string To)> batch = [(from, to)];
        unindexed = batch;
        indexed = MoveInIndexAsync(indexed, repository, batch);
    }

    /// <summary>Moves between this tree and another go to their indexes by <paramref name="moving"/> (<see cref="RepositoryMoves"/>): the next
    /// read, and the moves made here after them, wait for it.</summary>
    internal void MovesWith(Task moving)
    {
        UiThread.Check();
        heads.Clear();
        unindexed = null;
        indexed = Task.WhenAll(indexed, moving);
    }

    /// <summary>The files moved here from another tree, each with the object the move staged of it: while the index holds that, a commit
    /// takes the file as it is now, as it takes a file moved within the tree (<see cref="FileChange.MovedOnlyInIndex"/>).</summary>
    private readonly Dictionary<string, string> cameAs = new(PathNames.Comparer);

    internal void CameFromElsewhere(IReadOnlyDictionary<string, string> staged)
    {
        UiThread.Check();
        foreach ((string file, string stored) in staged)
        {
            cameAs[file] = stored;
        }
    }

    /// <summary>Says that moves are not in Git's index, and why.</summary>
    internal void SayNotTaken(IReadOnlyList<(string From, string To)> moved, Words why) =>
        Message?.Invoke(this, moved.Count == 1 ? VcsWords.MoveNotTaken(Words.Verbatim(Path.GetFileName(moved[0].From)), why) : VcsWords.MovesNotTaken(moved.Count, why));

    /// <summary>The index's moves still under way, which a read waits out so it never shows a move half made.</summary>
    private Task indexed = Task.CompletedTask;

    /// <summary>Ends once every move heard so far is in the index, or Git refused it (said through <see cref="Message"/>);
    /// it never fails.</summary>
    public Task MovesIndexed
    {
        get
        {
            UiThread.Check();
            return indexed;
        }
    }

    /// <summary>The moves heard since the last batch for the index was taken, which the next takes with it.</summary>
    private List<(string From, string To)>? unindexed;

    /// <summary>One batch of moves made in the index after those before it, gathering the moves made on the window's thread
    /// until it next runs; it never fails, so the reads waiting on it go on.</summary>
    private async Task MoveInIndexAsync(Task before, Git repository, List<(string From, string To)> batch)
    {
        await Task.Yield();
        if (unindexed == batch)
        {
            unindexed = null;
        }
        await before;
        try
        {
            GitResult moved = await repository.MoveInIndexAsync(batch);
            if (!moved.Succeeded)
            {
                SayNotTaken(batch, moved.Said);
            }
        }
        catch (Exception error)
        {
            IdeErrors.Report(error);
        }
    }

    /// <summary>Where a file is in the last commit: where the status found it renamed from, else where it was before every
    /// move made here since the folder opened (or where that was renamed from, until the status reads those moves); a file
    /// the status lists as untracked is where it is, new, whatever was moved to its name before.</summary>
    public string Origin(string path)
    {
        if (renamed.TryGetValue(path, out string? from))
        {
            return from;
        }
        if (untracked.Contains(path))
        {
            return path;
        }
        for (int i = moves.Count - 1; i >= 0; i--)
        {
            path = PathNames.Moved(path, moves[i].To, moves[i].From);
        }
        return renamed.GetValueOrDefault(path) ?? path;
    }

    private static HashSet<string> Untracked(IReadOnlyList<FileChange> changes) =>
        new(changes.Where(c => c.Kind is ChangeKind.Unversioned).Select(c => c.Path), PathNames.Comparer);

    private static Dictionary<string, string> Renames(IReadOnlyList<FileChange> changes)
    {
        Dictionary<string, string> found = new(PathNames.Comparer);
        foreach (FileChange change in changes)
        {
            if (change.From is { } from)
            {
                found[change.Path] = from;
            }
        }
        return found;
    }

    /// <summary>A status's renames and untracked files taken in: each file whose place in the last commit they move is read
    /// there again, an open one's bars worked out again; none is when they move nothing (a move here the status has caught
    /// up with).</summary>
    private void TakeRenames(Dictionary<string, string> now, HashSet<string> nowUntracked)
    {
        if (now.Count == renamed.Count && now.All(r => renamed.TryGetValue(r.Key, out string? was) && PathNames.Same(was, r.Value))
            && nowUntracked.SetEquals(untracked))
        {
            return;
        }
        string[] read = [.. heads.Keys];
        string[] before = [.. read.Select(Origin)];
        renamed = now;
        untracked = nowUntracked;
        for (int i = 0; i < read.Length; i++)
        {
            if (PathNames.Same(before[i], Origin(read[i])))
            {
                continue;
            }
            heads.Remove(read[i]);
            foreach (OpenDocument document in documents.Keys.Where(d => PathNames.Same(d.Path, read[i])))
            {
                IdeErrors.Observe(MarkAsync(document));
            }
        }
    }

    /// <summary>Works out a file's change bars from the last commit's text against the editor's, off the window's
    /// thread; a newer edit's answer wins.</summary>
    private async Task MarkAsync(OpenDocument document)
    {
        if (!documents.TryGetValue(document, out Tracked? tracked))
        {
            return;
        }
        int generation = ++tracked.Generation;
        using (BackgroundWork.Scope())
        {
            FileDiff? diff = await DiffAsync(document);
            if (generation == tracked.Generation && documents.ContainsKey(document))
            {
                document.ChangeMarks = diff?.Marks ?? [];
                if (document.HoldsText)
                {
                    Lines.Edit(document.Path, diff?.Text ?? document.Text.Snapshot, diff);
                }
            }
        }
    }

    /// <summary>An open file's text as it is now compared with the last commit's, or null when that has no such file or the
    /// file is open as its bytes. The comparison its change bars came from, or are coming from, when they are of this
    /// text, so what acts on a bar costs nothing more; else a new one, off the window's thread.</summary>
    public async Task<FileDiff?> DiffAsync(OpenDocument document)
    {
        UiThread.Check();
        if (!document.HoldsText || await HeadTextAsync(document.Path) is not { } head)
        {
            return null;
        }
        TextSnapshot text = document.Text.Snapshot;
        documents.TryGetValue(document, out Tracked? tracked);
        if (tracked?.Last is { } last && ReferenceEquals(last.Text, text) && ReferenceEquals(last.Head, head))
        {
            return await last.Diff;
        }
        // The last commit's lines are split once while its text stays the same.
        FileDiff? earlier = tracked?.Last is { Diff.IsCompletedSuccessfully: true } done && ReferenceEquals(done.Head, head) ? done.Diff.Result : null;
        Task<FileDiff> diff = CompareAsync(head, earlier, text);
        if (tracked is not null)
        {
            tracked.Last = new Compared(head, text, diff);
        }
        return await diff;
    }

    /// <summary>A changed file's text compared with the last commit's: its open text where it is open, else what the disk
    /// holds, a side with no text (new, gone, binary) empty; a <see cref="GitUnreadException"/> where git could not say what
    /// the last commit has, as what is held back or committed of the file goes by it.</summary>
    public async Task<FileDiff> WorkingDiffAsync(string path)
    {
        UiThread.Check();
        string? known = (await KnownHeadAsync(path))?.Text;
        if (known is not null && Holding(path) is { } open && await DiffAsync(open) is { } diff)
        {
            return diff;
        }
        string head = known ?? string.Empty;
        TextSnapshot text = Holding(path)?.Text.Snapshot ?? await BackgroundWork.Run(() => Passenger.App.Editors.EditorArea.Read(path)) ?? TextSnapshot.From(string.Empty);
        return await BackgroundWork.Run(() => FileDiff.Compare(head, text));
    }

    private async Task<FileDiff> CompareAsync(string head, FileDiff? earlier, TextSnapshot text)
    {
        Comparisons++;
        (FileDiff diff, long bytes) = await BackgroundWork.Run(() =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            FileDiff compared = earlier?.Compare(text) ?? FileDiff.Compare(head, text);
            return (compared, GC.GetAllocatedBytesForCurrentThread() - before);
        });
        LargestComparison = Math.Max(LargestComparison, bytes);
        LastComparison = bytes;
        return diff;
    }

    /// <summary>An open file as Git follows it: one handler for its edits and one for its saves, and one wait each for its
    /// bars and its blame, all dropped with it.</summary>
    private sealed class Tracked(Debounce marks, Debounce reblame)
    {
        public Debounce Marks { get; } = marks;
        public Debounce Reblame { get; } = reblame;
        public int Generation { get; set; }
        public Compared? Last { get; set; }
        public bool Annotated { get; set; }

        /// <summary>Whether its signposts want its authors, which keeps it blamed.</summary>
        public bool Wanted { get; set; }

        /// <summary>The changes made while git blames it, carried from the text it read once the blame lands.</summary>
        public List<DocumentChangedEventArgs>? Collecting { get; set; }

        public CarriedBlame? Blame { get; set; }

        /// <summary>The newest blame's number: one that lands under another was overtaken, or annotations closed.</summary>
        public int Blaming { get; set; }

        public EventHandler<Passenger.Text.DocumentChangedEventArgs>? OnChanged { get; set; }
        public EventHandler? OnSaved { get; set; }
    }

    /// <summary>The newest comparison of a file, running or done, and the texts it is between.</summary>
    private sealed record Compared(string Head, TextSnapshot Text, Task<FileDiff> Diff);

    /// <summary>A file's bytes in the last commit, and those bytes read in the encoding last asked for.</summary>
    private sealed class HeadBytes(Task<StoredBytes?> bytes)
    {
        public Task<StoredBytes?> Bytes { get; } = bytes;
        public (System.Text.Encoding? In, Task<FileVersion?> Version)? Read { get; set; }

        /// <summary>Whether git stores the file's lines alike whichever of LF and CRLF ends them, asked of the version read.</summary>
        public (Task<FileVersion?> Of, Task<bool> Alike)? Breaks { get; set; }
    }
}

/// <summary>A conflicted file's versions as the merge window shows them: the one both sides came from, yours (left) and
/// theirs (right), and the words for its sides.</summary>
public sealed record MergeTexts(string Path, string Base, string Left, string Right, ConflictSides Sides);

/// <summary>What a tag's push came to, and whether the remote refused it for having its own tag of the name.</summary>
public sealed record TagPush(VcsOutcome Outcome, bool RemoteHasAnother);

/// <summary>What an operation on the working tree came to: whether it worked, and what the person is told of it (git's own
/// words when it did not), the words the status bar is told as it lands.</summary>
public sealed record VcsOutcome(bool Succeeded, Words Said)
{
    /// <summary>Whether a push was refused as the remote has commits the branch lacks, which an update brings in.</summary>
    public bool UpdateFirst { get; init; }

    /// <summary>The changes an update stopped for, nothing brought in; null where it stopped for none.</summary>
    public ChangesInTheWay? InTheWay { get; init; }

    /// <summary>What it came to in English, as an agent's answer and a log say it.</summary>
    public string Message => Said.English;

    /// <summary>Why it did not work, or null when it did.</summary>
    public Words? Problem => Succeeded ? null : Said;
}

/// <summary>A commit's outcome, the commit it made, and the push's outcome when one was asked for after it: a push the
/// remote refuses is a failure of its own, with the commit made all the same.</summary>
public sealed record CommitResult(VcsOutcome Commit, CommitInfo? Made, VcsOutcome? Push)
{
    public bool Succeeded => Commit.Succeeded && Push?.Succeeded != false;

    /// <summary>The commit of the moves alone made before <see cref="Made"/>, where they went first; null where they did not.</summary>
    public CommitInfo? Moves { get; init; }
}
