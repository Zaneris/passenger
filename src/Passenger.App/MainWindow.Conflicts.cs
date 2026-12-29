using Avalonia.Controls;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>The window's merge conflicts: the Conflicts dialog (from Git | Resolve Conflicts..., the Commit window's
/// Merge Conflicts, and by itself when an update, an unstash or a cherry-pick stops for them), the three-way merge
/// window over it (from the dialog, the Commit window, and the banner over a file in conflict), Continue Rebase, Skip
/// Commit and the Abort of what is under way (a rebase, a merge, a cherry-pick, a revert).</summary>
public partial class MainWindow
{
    private ConflictsDialog? conflictsDialog;

    /// <summary>The Conflicts dialog while it is open.</summary>
    public ConflictsDialog? ConflictsWindow => conflictsDialog;

    private void AddMergeConflicts()
    {
        Add(AppActions.ResolveConflicts, ActionTitles.ResolveConflicts, _ => ShowConflicts(), 14,
            _ => session.Vcs.Conflicts.Count == 0 ? VcsWords.NoConflictsFound : null);
        Add(AppActions.ReopenConflict, ActionTitles.ReopenConflict, context => IdeErrors.Observe(ReopenConflictAsync(SolvedOf(context)!)), 15, WhyNotReopen);
        Add(AppActions.ContinueRebase, ActionTitles.ContinueRebase, context => IdeErrors.Observe(session.Vcs.ContinueRebaseAsync()), 16,
            _ => NoRebase() ?? (session.Vcs.Conflicts.Count > 0 ? VcsWords.ResolveToContinue : session.Vcs.WhyNotUntrusted));
        Add(AppActions.SkipRebase, ActionTitles.SkipRebase, context => IdeErrors.Observe(session.Vcs.SkipRebaseAsync()), 17, _ => session.Vcs.WhyNotSkip);
        Add(AppActions.AbortRebase, ActionTitles.AbortRebase, context => IdeErrors.Observe(AbortAsync(AppActions.AbortRebase, VcsWords.AbortRebaseTitle, VcsWords.AbortRebaseAsked(Path.GetFileName(session.Vcs.Repository?.Root) ?? string.Empty))), 18, _ => NoRebase());
        Add(AppActions.AbortMerge, ActionTitles.AbortMerge, context => IdeErrors.Observe(AbortAsync(AppActions.AbortMerge, VcsWords.AbortMergeTitle, VcsWords.AbortMergeAsked)), 19,
            _ => session.Vcs.Merge.Operation is MergeOperation.Merge ? null : VcsWords.NoMergeInProgress);
        Add(AppActions.AbortCherryPick, ActionTitles.AbortCherryPick, context => IdeErrors.Observe(AbortAsync(AppActions.AbortCherryPick, VcsWords.AbortCherryPickTitle, VcsWords.AbortCherryPickAsked)), 20,
            _ => session.Vcs.Merge.Operation is MergeOperation.CherryPick ? null : VcsWords.NoCherryPickInProgress);
        Add(AppActions.AbortRevert, ActionTitles.AbortRevert, context => IdeErrors.Observe(AbortAsync(AppActions.AbortRevert, VcsWords.AbortRevertTitle, VcsWords.AbortRevertAsked)), 21,
            _ => session.Vcs.Merge.Operation is MergeOperation.Revert ? null : VcsWords.NoRevertInProgress);

        // The file shown or chosen; in none of them, the only one there is.
        string? SolvedOf(ActionContext context) => session.Vcs.SolvedConflicts.FirstOrDefault(path => context.File is { } file && PathNames.Same(path, file.Path))
            ?? (session.Vcs.SolvedConflicts is [var only] ? only : null);

        Words? WhyNotReopen(ActionContext context) => session.Vcs.SolvedConflicts.Count == 0 ? VcsWords.NoSolvedConflicts
            : SolvedOf(context) is null ? VcsWords.ChooseSolvedConflict : null;

        Words? NoRebase() => session.Vcs.Merge.Operation is MergeOperation.Rebase ? null : VcsWords.NoRebaseInProgressNow;

        Editors.Opened += (_, document) =>
        {
            FollowConflict(document, Conflicted());
            FollowBranches(document);
        };
        Editors.MergeRequested += (_, document) => IdeErrors.Observe(MergeAsync(document.Path));

        void Add(string id, Words title, Action<ActionContext> run, int order, Func<ActionContext, Words?> whyNot) =>
            actions!.Add(new IdeAction(id, title, ActionGroups.Git, run)
            {
                WhyNot = context => NeedsFolder(context) ?? (session.Vcs.Repository is null ? session.Vcs.NoRepository : whyNot(context)),
                Menus = [new MenuPlace("Git", 0, order)],
            });
    }

    /// <summary>Each open file says over its text whether Git has it in conflict, as the last status read it.</summary>
    private void FollowConflicts()
    {
        HashSet<string> conflicted = Conflicted();
        foreach (OpenDocument document in Editors.Documents)
        {
            FollowConflict(document, conflicted);
        }
        migrations?.FollowConflicts([.. session.Vcs.Conflicts.Select(c => c.Path)]);
    }

    private HashSet<string> Conflicted() => new(session.Vcs.Conflicts.Select(c => c.Path), PathNames.Comparer);

    /// <summary>A file's banner says it is in conflict, with its Merge…; a tab of no file is none.</summary>
    private static void FollowConflict(OpenDocument document, HashSet<string> conflicted) =>
        document.InConflict = !document.OfNoFile && conflicted.Contains(document.Path);

    /// <summary>The Conflicts dialog over the window, or the one open already; null when nothing is in conflict. Once
    /// it closes with every conflict of a rebase resolved, the rebase is offered to go on.</summary>
    public ConflictsDialog? ShowConflicts()
    {
        if (session.Vcs.Repository is null || session.Vcs.Conflicts.Count == 0)
        {
            status.Text = (session.Vcs.Repository is null ? session.Vcs.NoRepository : VcsWords.NoConflictsFound);
            return null;
        }
        if (conflictsDialog is { } open)
        {
            open.Activate();
            return open;
        }
        ConflictsDialog dialog = null!;
        dialog = new ConflictsDialog(session.Vcs, conflict => MergeAsync(conflict.Path, dialog));
        conflictsDialog = dialog;
        dialog.Closed += (_, _) =>
        {
            conflictsDialog = null;
            IdeErrors.Observe(OfferToContinueRebaseAsync());
        };
        IdeErrors.Observe(dialog.ShowDialog(this));
        return dialog;
    }

    /// <summary>Once the Conflicts dialog closes with a rebase's last conflict resolved, whether to continue the rebase.</summary>
    private async Task OfferToContinueRebaseAsync()
    {
        // Closed as the last file was resolved, while that is still being read.
        await session.Vcs.Idle;
        if (session.Vcs.Merge.Operation is MergeOperation.Rebase && session.Vcs.Conflicts.Count == 0 && session.Vcs.WhyNotUntrusted is null
            && await ConfirmAsync(VcsWords.ResolveConflictsTitle, VcsWords.ContinueRebaseAsked, VcsWords.ContinueRebaseAnswer, null, lasting: false))
        {
            await session.Vcs.ContinueRebaseAsync();
        }
    }

    /// <summary>The merge window on a conflicted file, over the Conflicts dialog (or this window), done once it closes:
    /// whether the file was resolved there. A file a side lacks, or a binary one, has nothing to merge line by line, and
    /// never becomes an empty file: the Conflicts dialog shows it chosen instead, its Accept Yours and Accept Theirs
    /// keeping a side's bytes or deleting it. One with a side git could not read opens nothing, saying so.</summary>
    public async Task<bool> MergeAsync(string path, Window? over = null)
    {
        if (session.Vcs.Repository is not { } repository || session.Vcs.Conflicts.FirstOrDefault(c => c.Path == path) is not { } conflict)
        {
            return false;
        }
        if (!conflict.CanMerge)
        {
            Unmergeable(conflict);
            return false;
        }
        // What the editors show is on disk before the merge reads and writes it.
        if (await Editors.SaveAllLandedAsync(null, CancellationToken.None) is { } unsaved)
        {
            NotMerged(unsaved);
            return false;
        }
        MergeTexts? read;
        try
        {
            read = await session.Vcs.MergeTextsAsync(path);
        }
        catch (GitUnreadException unread)
        {
            NotMerged(VcsWords.MergeSideUnread(Path.GetFileName(path), unread.Why));
            return false;
        }
        if (read is not { } texts)
        {
            // A side binary as checked out (an LFS file's), which git keeps as text.
            if (session.Vcs.Repository is not null)
            {
                Unmergeable(conflict with { IsBinary = true });
            }
            return false;
        }
        MergeView view = Diffs.ForMerge(texts, path, FilePlace(path));
        MergeWindow window = null!;
        window = new MergeWindow(VcsWords.MergeRevisionsFor(repository.Relative(path)), view, async text => (await session.Vcs.ResolveAsync(path, text)).Succeeded,
            (title, text, yes, no, lasting) => AskAsync(window, title, text, yes, no, lasting));
        // A dialog, yet an editor of the IDE's: its keymap runs there as in a diff's window.
        windowKeys.Attach(window);
        Window owner = over is { IsVisible: true } ? over : this;
        await window.ShowDialog<bool?>(owner);
        return window.Resolved;

        void NotMerged(Words why)
        {
            if (over is ConflictsDialog { IsVisible: true } dialog)
            {
                dialog.Say(why);
                status.Text = why;
                return;
            }
            Refuse(why);
        }
    }

    /// <summary>Reopen Conflict: a conflict solved earlier in the merge put back in conflict, and the merge window on it, the
    /// file as it was saved until Apply Changes there.</summary>
    private async Task ReopenConflictAsync(string path)
    {
        Task<bool> merging;
        using (Working? reopening = BeginWork(AppActions.ReopenConflict, VcsWords.ReopeningConflict(Words.Verbatim(Path.GetFileName(path)))))
        {
            if (reopening is null || !(await session.Vcs.ReopenConflictAsync(path)).Succeeded)
            {
                return;
            }
            merging = MergeAsync(session.Vcs.Conflicts.FirstOrDefault(c => PathNames.Same(c.Path, path))?.Path ?? path);
        }
        await merging;
    }

    /// <summary>The Conflicts dialog with a file one side lacks (or a binary one) chosen, and the status bar saying how
    /// it is resolved.</summary>
    private void Unmergeable(GitConflict conflict)
    {
        ConflictSides sides = session.Vcs.Sides;
        bool yours = sides.YoursHas(conflict);
        bool theirs = sides.TheirsHas(conflict);
        Words why = conflict.IsBinary && yours && theirs ? VcsWords.BinaryNoLinesToMerge(conflict.Name)
            : yours ? VcsWords.OnlyInYours(conflict.Name)
            : theirs ? VcsWords.OnlyInTheirs(conflict.Name)
            : VcsWords.InNeitherSide(conflict.Name);
        if (ShowConflicts() is { } dialog)
        {
            dialog.Chosen = [.. dialog.Rows.Where(r => r.Conflict.Path == conflict.Path)];
            dialog.Say(why);
        }
        status.Text = why;
    }

    /// <summary>Asks as <see cref="Confirm"/> does, over the window asking, with its own answer for no, its default as
    /// <paramref name="lasting"/> says (<see cref="ConfirmDialog.Lasting"/>).</summary>
    private Task<bool> AskAsync(Window over, Words title, Words text, Words yes, Words no, bool lasting) =>
        confirm is { } answer ? answer(title.Shown, text.Shown, yes.Shown) : new ConfirmDialog(title, text, yes, no) { Lasting = lasting }.AskAsync(over);

    /// <summary>The question before an abort with what goes with it: the conflicts solved, and what was changed since of the files
    /// the operation staged, saved or not, and what keeps it (<see cref="KeptAsync"/>).</summary>
    private async Task<Words> AbortLosesAsync(Words question)
    {
        VcsController vcs = session.Vcs;
        string[] solved = [.. vcs.SolvedConflicts];
        HashSet<string> unsaved = new(Editors.Documents.Where(d => d.IsModified && !d.OfNoFile).Select(d => d.Path), PathNames.Comparer);
        string[] edited = [.. vcs.Changes.Where(c => c.Staged is StagedState.Part || (c.Staged is StagedState.Whole && unsaved.Contains(c.Path)))
            .Select(c => c.Path).Except(solved, PathNames.Comparer)];
        string operation = vcs.Merge.Operation.ToString();
        if (solved.Length + edited.Length == 0)
        {
            return question;
        }
        return Clauses.Apart(solved.Length > 0 ? VcsWords.AbortLosesSolved(question, solved.Length, Few(solved), operation, edited.Length, Few(edited))
            : VcsWords.AbortLosesEdits(question, Few(edited), operation), await KeptAsync([.. solved, .. edited]) ?? VcsWords.CannotBeUndone);

        static Words Few(string[] paths) => paths.Length == 0 ? Words.Verbatim(string.Empty) : FewNames.Of([.. paths.Select(p => Path.GetFileName(p))]);
    }

    /// <summary>What a question of changes about to go says of files whose changes Local History keeps, read by it now as they
    /// stand on disk; null where it does not keep each of them, so they are gone for good.</summary>
    private async Task<Words?> KeptAsync(IReadOnlyList<string> paths) =>
        session.LocalHistory is { } history && await history.LookBeforeAsync(paths) ? VcsWords.LocalHistoryKeeps : null;

    private async Task AbortAsync(string id, Words title, Words question)
    {
        Task<bool> asked;
        // Held until the question is open, so an agent's ide_action hears it asked.
        using (actions!.Work.Unseen(id))
        {
            Words said = await AbortLosesAsync(question);
            asked = ConfirmAsync(title, said, VcsWords.AbortAnswer, null, lasting: true, loses: !ReferenceEquals(said, question));
        }
        if (await asked)
        {
            await session.Vcs.AbortAsync();
        }
    }
}
