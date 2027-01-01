using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>A file's history and the versions it compares with: Show History (a file's commits, renames followed, or a
/// folder's) and Show History for Selection (the commits that changed some lines) as tabs of the Git window, and
/// Compare with Branch or Tag and Compare with Revision, each a version's text beside the file's. They act on the file
/// shown, or on the Explorer's chosen row while it has the keys.</summary>
public partial class MainWindow
{
    private void AddHistoryActions()
    {
        Add(AppActions.ShowDiff, ActionTitles.ShowDiff, context => ObserveGit(ShowDiffAsync(Target(context, fileOnly: true)!)), 0, fileOnly: true, anywhere: true);
        Add(AppActions.CompareWithRevision, ActionTitles.CompareWithRevision, context => ObserveGit(ShowCompareWithRevisionAsync(Target(context, fileOnly: true)!)), 5, fileOnly: true);
        Add(AppActions.CompareWithBranch, ActionTitles.CompareWithBranch, context => ObserveGit(ShowCompareWithBranchAsync(Target(context, fileOnly: true)!)), 6, fileOnly: true);
        Add(AppActions.GetFromBranch, ActionTitles.GetFromBranch, context => ObserveGit(ShowGetFromBranchAsync(Target(context, fileOnly: true)!)), 7, fileOnly: true);
        Add(AppActions.ShowHistory, ActionTitles.ShowHistory, context => IdeErrors.Observe(ShowHistoryAsync(Target(context, fileOnly: false)!)), 8, fileOnly: false);
        AddGitIgnoreActions();
        actions!.Add(new IdeAction(AppActions.ShowHistoryForSelection, ActionTitles.ShowHistoryForSelection, ActionGroups.Git, context =>
        {
            (int first, int last) = SelectedLines(context.Editor);
            IdeErrors.Observe(ShowSelectionHistoryAsync(context.File!.Path, first, last));
        })
        {
            WhyNot = context => NeedsFolder(context) ?? (session.Vcs.Repository is null ? session.Vcs.NoRepository : Refusals.NeedsFile(context)),
            Menus = [new MenuPlace("Git", 2, 9)],
        });

        void Add(string id, Words title, Action<ActionContext> run, int order, bool fileOnly, bool anywhere = false) =>
            actions!.Add(new IdeAction(id, title, ActionGroups.Git, run)
            {
                // What reads a history, a revision or a branch knows the folder's own repository alone.
                WhyNot = context => (anywhere ? WhyNoRepository(context, Target(context, fileOnly)) : NeedsFolder(context) ?? (session.Vcs.Repository is null ? session.Vcs.NoRepository : null))
                    ?? WhyNoTarget(context, fileOnly),
                Menus = [new MenuPlace("Git", 2, order)],
            });
    }

    /// <summary>What a file action runs on: the Explorer's row its menu opened on, or its one chosen row while the Explorer
    /// has the keys (a project's or the solution's folder for theirs), the one file the rows of another list with them name, else the file shown.</summary>
    private static string? Target(ActionContext context, bool fileOnly)
    {
        if (context.ExplorerRow is { } row)
        {
            return Target(row, fileOnly);
        }
        if (context.ToolWindow?.Id != ToolWindowIds.Explorer)
        {
            return context.Files is { } named ? named.Count == 1 ? named[0] : null : context.File?.Path;
        }
        return context.Row is IReadOnlyList<ExplorerNode> { Count: 1 } chosen ? Target(chosen[0], fileOnly) : null;
    }

    private static string? Target(ExplorerNode node, bool fileOnly) => node switch
    {
        { Kind: NodeKind.File, Path: { } file } => file,
        { Kind: NodeKind.Folder, Path: { } folder } when !fileOnly => folder,
        { Kind: NodeKind.Project or NodeKind.Solution, Path: { } file } when !fileOnly => Path.GetDirectoryName(file),
        _ => null,
    };

    /// <summary>Why an action on one file has none of those its list's rows name: no row naming one is chosen, or several are;
    /// null where no such list has the keys.</summary>
    private static Words? NoneNamed(ActionContext context) => context.Files is not { } named ? null : named.Count > 1 ? Refusals.OneRowAlone : Refusals.NoRowChosen;

    private static Words? WhyNoTarget(ActionContext context, bool fileOnly) =>
        Target(context, fileOnly) is not null ? null
        : context.ToolWindow?.Id != ToolWindowIds.Explorer ? NoneNamed(context) ?? Refusals.NoFile
        : fileOnly ? VcsWords.ChooseFileInExplorer : VcsWords.ChooseFileOrFolderInExplorer;

    /// <summary>The lines a selection covers (the caret's alone with none), less the line it ends at the start of.</summary>
    private static (int First, int Last) SelectedLines(CodeEditor editor)
    {
        Selection primary = editor.Selections.Primary;
        TextSnapshot text = editor.Document.Snapshot;
        TextPosition start = text.GetPosition(primary.Start);
        TextPosition end = text.GetPosition(primary.End);
        return (start.Line, end.Line > start.Line && end.Column == 0 ? end.Line - 1 : end.Line);
    }

    /// <summary>Show History: a file's commits from HEAD, followed through its renames, or a folder's, in a tab of the Git
    /// window (the one already open for it, if any).</summary>
    public async Task<ToolWindows.GitLogView?> ShowHistoryAsync(string path)
    {
        if (await ScopeOrSayAsync(path, null) is not { } scope)
        {
            return null;
        }
        // Its commits are read as its tab is first shown.
        ShowToolWindow(ToolWindowIds.Git);
        return GitWindow.ShowHistory(scope, Path.GetFileName(Path.TrimEndingDirectorySeparator(scope.Path)));
    }

    /// <summary>Show History for Selection: the commits from HEAD that changed a file's lines (from 0, as the editor has
    /// them), in a tab of the Git window.</summary>
    public async Task<ToolWindows.GitLogView?> ShowSelectionHistoryAsync(string path, int first, int last)
    {
        if (await ScopeOrSayAsync(path, (first, last)) is not { } scope)
        {
            return null;
        }
        ShowToolWindow(ToolWindowIds.Git);
        string file = Path.GetFileName(path);
        string Line(int line) => (line + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return GitWindow.ShowHistory(scope, first == last ? VcsWords.HistoryOfLine(file, Line(first)) : VcsWords.HistoryOfLines(file, Line(first), Line(last)));
    }

    /// <summary>The history to read for a path, or null with the reason why there is none in the status bar.</summary>
    private async Task<HistoryScope?> ScopeOrSayAsync(string path, (int First, int Last)? lines)
    {
        try
        {
            await RefuseElsewhereAsync(path);
            return await HistoryScopeAsync(session.Vcs, path, lines);
        }
        catch (InvalidOperationException none)
        {
            status.Text = RefusedException.Of(none);
            return null;
        }
    }

    /// <summary>Refuses, with a <see cref="RefusedException"/> saying so, a path that lies in another repository than the
    /// folder's own, or in none: the Git window's history and the branches and revisions a file is compared with are the
    /// folder's repository's, which has nothing of it.</summary>
    private async Task RefuseElsewhereAsync(string path)
    {
        if (session.Vcs.Repository is null)
        {
            throw new RefusedException(session.Vcs.NoRepository);
        }
        path = PathNames.Canonical(path);
        if (!await session.InOwnRepositoryAsync(path))
        {
            throw new RefusedException(VcsWords.NotInRepository(Path.GetFileName(path)));
        }
    }

    /// <summary>What Show History reads for a path, the window's and an agent's alike: a file or a folder, or a file's
    /// lines (from 0, in its text as the editor has it, unsaved changes and all) as the last commit numbers them. Where
    /// Git has no history to show, an <see cref="InvalidOperationException"/> says why.</summary>
    public async Task<HistoryScope> HistoryScopeAsync(VcsController vcs, string path, (int First, int Last)? lines = null)
    {
        if (vcs.Repository is not { } repository)
        {
            throw new RefusedException(vcs.NoRepository);
        }
        path = PathNames.Canonical(path);
        if (!repository.IsInside(path))
        {
            throw new RefusedException(VcsWords.NotInRepository(Path.GetFileName(path)));
        }
        bool folder = Directory.Exists(path);
        // A file renamed or moved since the last commit has its history where that commit has it.
        string? from = !folder && vcs.Origin(path) is { } origin && !PathNames.Same(origin, path) ? origin : null;
        if (lines is not { } chosen)
        {
            return new HistoryScope(path, IsFolder: folder, From: from);
        }
        if (folder)
        {
            throw new RefusedException(VcsWords.SelectionHistoryNeedsFile);
        }
        // The editor's lines are the last commit's once the changes above them are taken back.
        OpenDocument? open = Editors.Find(path) is { HoldsText: true } held ? held : null;
        FileDiff? diff = open is not null ? await vcs.DiffAsync(open) : null;
        if (diff is null && open is null && await vcs.HeadTextAsync(path) is { } head && EditorArea.ReadText(path) is { } saved)
        {
            TextSnapshot text = new TextDocument(saved).Snapshot;
            diff = await BackgroundWork.Run(() => FileDiff.Compare(head, text));
        }
        (int First, int Last)? committed = diff is null ? (Math.Min(chosen.First, chosen.Last), Math.Max(chosen.First, chosen.Last)) : diff.HeadLines(chosen.First, chosen.Last);
        if (committed is not { } range)
        {
            throw new RefusedException(VcsWords.LinesNotCommitted);
        }
        return new HistoryScope(path, FirstLine: range.First, LastLine: range.Last, From: from);
    }

    /// <summary>Compare with Branch or Tag: the branches and tags to choose from, in every list's order (<see cref="BranchLists"/>); the one chosen
    /// opens its text of the file beside the file's.</summary>
    public Task<ChoicePopup?> ShowCompareWithBranchAsync(string path) =>
        ShowBranchesAndTagsAsync(path, AppActions.CompareWithBranch, VcsWords.CompareWithBranchTitle(Path.GetFileName(path)), current: true,
            named => ObserveGit(CompareWithAsync(path, named.FullName, named.Name, path, session.Vcs.Origin(PathNames.Canonical(path)))));

    /// <summary>Get from Branch or Tag: the branches and tags to choose from, as Compare with Branch or Tag lists them; the
    /// file takes the one chosen's version (<see cref="GetFromAsync"/>).</summary>
    public Task<ChoicePopup?> ShowGetFromBranchAsync(string path) =>
        ShowBranchesAndTagsAsync(path, AppActions.GetFromBranch, VcsWords.GetFromBranchTitle(Path.GetFileName(path)), current: false,
            named => ObserveGit(GetFromAsync(named.FullName, named.Name, [(path, path, session.Vcs.Origin(PathNames.Canonical(path)))])));

    /// <summary>The repository's branches and tags to choose from in a popup titled <paramref name="title"/>, each by its kind,
    /// the current branch named so, or left out without <paramref name="current"/>; the one chosen given to
    /// <paramref name="take"/>. Null, said, where the file is not in the repository or with the action under way.</summary>
    private async Task<ChoicePopup?> ShowBranchesAndTagsAsync(string path, string action, Words title, bool current, Action<GitRef> take)
    {
        if (session.Vcs.Repository is not { } repository)
        {
            status.Text = session.Vcs.NoRepository;
            return null;
        }
        using Working? reading = BeginWork(action, VcsWords.ReadingBranchesAndTags);
        if (reading is null)
        {
            return null;
        }
        if (!await session.InOwnRepositoryAsync(PathNames.Canonical(path)))
        {
            Words elsewhere = VcsWords.NotInRepository(Path.GetFileName(path));
            status.Text = elsewhere;
            reading.Tell(false, elsewhere);
            return null;
        }
        IReadOnlyList<BranchInfo> branches = BranchLists.Ordered((await repository.RecentBranchesAsync()).Branches, BranchFavorites);
        ChoicePopup popup = new(title, VcsWords.SearchBranchesAndTags,
            [.. branches.Where(b => current || !b.IsCurrent).Select(b => new Choice(b.Name, b.Kind switch
            {
                RefKind.Local when b.IsCurrent => VcsWords.CurrentBranch,
                RefKind.Local => VcsWords.LocalBranch,
                RefKind.Remote => VcsWords.RemoteBranch,
                _ => VcsWords.TagKind,
            }, b.Ref))],
            VcsWords.NoBranchOrTagMatches, (choices, typed) => BranchLists.Found(choices, typed, c => c.Label.Shown));
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is GitRef named)
            {
                take(named);
            }
        });
        return popup;
    }

    /// <summary>Compare with Revision: the file's commits (its history, renames followed) to choose from; the one chosen
    /// opens its text of the file, under the name it had then, beside the file's.</summary>
    public async Task<ChoicePopup?> ShowCompareWithRevisionAsync(string path)
    {
        using Working? reading = BeginWork(AppActions.CompareWithRevision, VcsWords.ReadingHistoryOf(Path.GetFileName(path)));
        if (reading is null || await ScopeOrSayAsync(path, null) is not { IsFolder: false } scope)
        {
            return null;
        }
        IReadOnlyList<HistoryCommit> history = await session.Vcs.Repository!.HistoryAsync(scope);
        ChoicePopup popup = new(VcsWords.CompareWithRevisionTitle(Path.GetFileName(path)), VcsWords.SearchRevisions,
            [.. history.Select(h => new Choice(h.Commit.Subject, VcsWords.RevisionDetail(h.Commit.Short, h.Commit.Author, Moments.Words(h.Commit.Time, MomentParts.Recent)), h))],
            history.Count == 0 ? VcsWords.NoHistoryOf(Path.GetFileName(path)) : VcsWords.NoRevisionMatches);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is HistoryCommit revision)
            {
                ObserveGit(CompareWithAsync(path, revision.Commit.Hash, revision.Commit.Short, revision.Changes.FirstOrDefault()?.Path ?? path));
            }
        });
        return popup;
    }

    /// <summary>A version of a file beside the file as it is now: <paramref name="revision"/>'s text of it at
    /// <paramref name="then"/> (where it was in that version), else at <paramref name="origin"/> (where the last commit has a
    /// file renamed since), the right side the open file's own text when it is open. A file <paramref name="added"/> since
    /// that version, which has none of it, is beside an empty side.</summary>
    public async Task<IDiffHost?> CompareWithAsync(string path, string revision, string version, string then, string? origin = null, bool added = false)
    {
        if (session.Vcs.Repository is null)
        {
            status.Text = session.Vcs.NoRepository;
            return null;
        }
        VcsController vcs = session.Vcs;
        Func<Task<IDiffHost?>> again = () => CompareWithAsync(path, revision, version, then, origin, added);
        DiffContent waiting = DiffContent.Waiting(VcsWords.VersionAndYours(Path.GetFileName(path), version), DiffKey(version, path, path), path, again);
        return await ReadDiffAsync(waiting, follows: false, async show =>
        {
            string at = then;
            FileVersion? was = await vcs.VersionAsync(revision, at, path);
            if (was is null && origin is not null && !PathNames.Same(origin, at))
            {
                at = origin;
                was = await vcs.VersionAsync(revision, at, path);
            }
            if ((was is null && added ? string.Empty : was?.Text) is not { } theirs)
            {
                show(waiting.Saying(was is null ? VcsWords.NotInVersion(Path.GetFileName(at), version) : VcsWords.BinaryInVersion(Path.GetFileName(at), version)));
                return;
            }
            (OpenDocument? open, IDisposable? lent) = WorkingFile(path);
            using IDisposable? lending = lent;
            TextDocument mine = open?.Text ?? new TextDocument(EditorArea.ReadText(path) ?? string.Empty);
            FileDiff diff = await ComparedAsync(theirs, mine.Snapshot);
            MergeSide? noFile = was is null ? MergeSide.Left : open is null && !File.Exists(path) ? MergeSide.Right : null;
            show(LocalDiff(path, open, mine, diff, version, again: again, noFile: noFile, leftPlace: was is null ? null : VersionPlace(version, at),
                breaksAlike: was is null ? null : () => vcs.BreaksStoredAlikeAsync(revision, at, was, path)));
        });
    }
}
