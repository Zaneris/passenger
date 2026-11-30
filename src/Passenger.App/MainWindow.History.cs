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
        Add(AppActions.CompareWithRevision, ActionTitles.CompareWithRevision, context => IdeErrors.Observe(ShowCompareWithRevisionAsync(Target(context, fileOnly: true)!)), 3, fileOnly: true);
        Add(AppActions.CompareWithBranch, ActionTitles.CompareWithBranch, context => IdeErrors.Observe(ShowCompareWithBranchAsync(Target(context, fileOnly: true)!)), 4, fileOnly: true);
        Add(AppActions.GetFromBranch, ActionTitles.GetFromBranch, context => IdeErrors.Observe(ShowGetFromBranchAsync(Target(context, fileOnly: true)!)), 4, fileOnly: true);
        Add(AppActions.ShowHistory, ActionTitles.ShowHistory, context => IdeErrors.Observe(ShowHistoryAsync(Target(context, fileOnly: false)!)), 5, fileOnly: false);
        AddGitIgnoreActions();
        actions!.Add(new IdeAction(AppActions.ShowHistoryForSelection, ActionTitles.ShowHistoryForSelection, ActionGroups.Git, context =>
        {
            (int first, int last) = SelectedLines(context.Editor);
            IdeErrors.Observe(ShowSelectionHistoryAsync(context.File!.Path, first, last));
        })
        {
            WhyNot = context => NeedsFolder(context) ?? (session.Vcs.Repository is null ? session.Vcs.NoRepository : Refusals.NeedsFile(context)),
            Menus = [new MenuPlace("Git", 2, 6)],
        });

        void Add(string id, Words title, Action<ActionContext> run, int order, bool fileOnly) =>
            actions!.Add(new IdeAction(id, title, ActionGroups.Git, run)
            {
                WhyNot = context => NeedsFolder(context) ?? (session.Vcs.Repository is null ? session.Vcs.NoRepository : WhyNoTarget(context, fileOnly)),
                Menus = [new MenuPlace("Git", 2, order)],
            });
    }

    /// <summary>What a file action runs on: the Explorer's row its menu opened on, or its one chosen row while the Explorer
    /// has the keys (a project's or the solution's folder for theirs), else the file shown.</summary>
    private static string? Target(ActionContext context, bool fileOnly)
    {
        if (context.ExplorerRow is { } row)
        {
            return Target(row, fileOnly);
        }
        if (context.ToolWindow?.Id != ToolWindowIds.Explorer)
        {
            return context.File?.Path;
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

    private static Words? WhyNoTarget(ActionContext context, bool fileOnly) =>
        Target(context, fileOnly) is not null ? null
        : context.ToolWindow?.Id != ToolWindowIds.Explorer ? Refusals.NoFile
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
            return await HistoryScopeAsync(path, lines);
        }
        catch (InvalidOperationException none)
        {
            status.Text = RefusedException.Of(none).Shown;
            return null;
        }
    }

    /// <summary>What Show History reads for a path, the window's and an agent's alike: a file or a folder, or a file's
    /// lines (from 0, in its text as the editor has it, unsaved changes and all) as the last commit numbers them. Where
    /// Git has no history to show, an <see cref="InvalidOperationException"/> says why.</summary>
    public async Task<HistoryScope> HistoryScopeAsync(string path, (int First, int Last)? lines = null)
    {
        if (session.Vcs.Repository is not { } repository)
        {
            throw new RefusedException(session.Vcs.NoRepository);
        }
        path = PathNames.Canonical(path);
        if (!repository.IsInside(path))
        {
            throw new RefusedException(VcsWords.NotInRepository(Path.GetFileName(path)));
        }
        bool folder = Directory.Exists(path);
        // A file renamed or moved since the last commit has its history where that commit has it.
        string? from = !folder && session.Vcs.Origin(path) is { } origin && !PathNames.Same(origin, path) ? origin : null;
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
        FileDiff? diff = open is not null ? await session.Vcs.DiffAsync(open) : null;
        if (diff is null && open is null && await session.Vcs.HeadTextAsync(path) is { } head && EditorArea.ReadText(path) is { } saved)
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

    /// <summary>Compare with Branch or Tag: the branches and tags to choose from, the current branch first; the one chosen
    /// opens its text of the file beside the file's.</summary>
    public async Task<ChoicePopup?> ShowCompareWithBranchAsync(string path)
    {
        if (session.Vcs.Repository is not { } repository)
        {
            status.Text = session.Vcs.NoRepository.Shown;
            return null;
        }
        using Working? reading = BeginWork(AppActions.CompareWithBranch, VcsWords.ReadingBranchesAndTags);
        if (reading is null)
        {
            return null;
        }
        IReadOnlyList<GitRef> refs = await repository.RefNamesAsync();
        string? current = session.Vcs.Branch;
        ChoicePopup popup = new(VcsWords.CompareWithBranchTitle(Path.GetFileName(path)), VcsWords.SearchBranchesAndTags,
            [.. refs.Select(r => new Choice(r.Name, r.Kind switch
            {
                RefKind.Local when r.Name == current => VcsWords.CurrentBranch,
                RefKind.Local => VcsWords.LocalBranch,
                RefKind.Remote => VcsWords.RemoteBranch,
                _ => VcsWords.TagKind,
            }, r))],
            VcsWords.NoBranchOrTagMatches);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is GitRef named)
            {
                IdeErrors.Observe(CompareWithAsync(path, named.FullName, named.Name, path, session.Vcs.Origin(PathNames.Canonical(path))));
            }
        });
        return popup;
    }

    /// <summary>Get from Branch or Tag: the branches and tags to choose from, as Compare with Branch or Tag lists them; the
    /// file takes the one chosen's version (<see cref="GetFromAsync"/>).</summary>
    public async Task<ChoicePopup?> ShowGetFromBranchAsync(string path)
    {
        if (session.Vcs.Repository is not { } repository)
        {
            status.Text = session.Vcs.NoRepository.Shown;
            return null;
        }
        using Working? reading = BeginWork(AppActions.GetFromBranch, VcsWords.ReadingBranchesAndTags);
        if (reading is null)
        {
            return null;
        }
        IReadOnlyList<GitRef> refs = await repository.RefNamesAsync();
        string? current = session.Vcs.Branch;
        ChoicePopup popup = new(VcsWords.GetFromBranchTitle(Path.GetFileName(path)), VcsWords.SearchBranchesAndTags,
            [.. refs.Where(r => r.Name != current).Select(r => new Choice(r.Name, r.Kind switch
            {
                RefKind.Local => VcsWords.LocalBranch,
                RefKind.Remote => VcsWords.RemoteBranch,
                _ => VcsWords.TagKind,
            }, r))],
            VcsWords.NoBranchOrTagMatches);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is GitRef named)
            {
                IdeErrors.Observe(GetFromAsync(named.FullName, named.Name, [(path, path, session.Vcs.Origin(PathNames.Canonical(path)))]));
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
            [.. history.Select(h => new Choice(h.Commit.Subject, VcsWords.RevisionDetail(h.Commit.Short, h.Commit.Author, ToolWindows.GitLogView.When(h.Commit.Time)), h))],
            history.Count == 0 ? VcsWords.NoHistoryOf(Path.GetFileName(path)) : VcsWords.NoRevisionMatches);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is HistoryCommit revision)
            {
                IdeErrors.Observe(CompareWithAsync(path, revision.Commit.Hash, revision.Commit.Short, revision.Changes.FirstOrDefault()?.Path ?? path));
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
            status.Text = session.Vcs.NoRepository.Shown;
            return null;
        }
        FileVersion? was = await session.Vcs.VersionAsync(revision, then, path);
        if (was is null && origin is not null && !PathNames.Same(origin, then))
        {
            was = await session.Vcs.VersionAsync(revision, origin, path);
            then = origin;
        }
        if ((was is null && added ? string.Empty : was?.Text) is not { } theirs)
        {
            status.Text = (was is null ? VcsWords.NotInVersion(Path.GetFileName(then), version) : VcsWords.BinaryInVersion(Path.GetFileName(then), version)).Shown;
            return null;
        }
        // A file not open is borrowed for the diff, so what is taken from the version or typed there is the file's own edit.
        (OpenDocument Document, IDisposable Hold)? lent = Editors.Find(path) is null && File.Exists(path) ? Editors.Borrow(path) : null;
        using IDisposable? lending = lent?.Hold;
        OpenDocument? open = lent?.Document ?? (Editors.Find(path) is { HoldsText: true } held ? held : null);
        TextDocument mine = open?.Text ?? new TextDocument(EditorArea.ReadText(path) ?? string.Empty);
        TextSnapshot text = mine.Snapshot;
        Task<bool> breaksAlike = was is null ? Task.FromResult(false) : session.Vcs.BreaksStoredAlikeAsync(revision, then, was, path);
        FileDiff diff = (await ComparedAsync(theirs, text)).StoringBreaksAlike(await breaksAlike);
        MergeSide? noFile = was is null ? MergeSide.Left : open is null && !File.Exists(path) ? MergeSide.Right : null;
        return OpenLocalDiff(path, open, mine, diff, version, again: () => CompareWithAsync(path, revision, version, then, origin, added), noFile: noFile);
    }
}
