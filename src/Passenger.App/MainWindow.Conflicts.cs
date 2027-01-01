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
        Add(AppActions.ResolveConflicts, ActionTitles.ResolveConflicts, context => ShowConflicts(GitOf(context)), 14,
            context => GitOf(context).Conflicts.Count == 0 ? VcsWords.NoConflictsFound : null);
        Add(AppActions.ReopenConflict, ActionTitles.ReopenConflict, context => IdeErrors.Observe(ReopenConflictAsync(SolvedOf(context)!)), 15, WhyNotReopen);
        Add(AppActions.ContinueRebase, ActionTitles.ContinueRebase, context => IdeErrors.Observe(GitOf(context).ContinueRebaseAsync()), 16,
            context => NoRebase(context) ?? (GitOf(context).Conflicts.Count > 0 ? VcsWords.ResolveToContinue : GitOf(context).WhyNotUntrusted));
        Add(AppActions.SkipRebase, ActionTitles.SkipRebase, context => IdeErrors.Observe(SkipAsync(GitOf(context))), 17, context => GitOf(context).WhyNotSkip);
        Add(AppActions.AbortRebase, ActionTitles.AbortRebase, context => IdeErrors.Observe(AbortAsync(GitOf(context), AppActions.AbortRebase, VcsWords.AbortRebaseTitle, VcsWords.AbortRebaseAsked(Path.GetFileName(GitOf(context).Repository?.Root) ?? string.Empty))), 18, context => NoRebase(context));
        Add(AppActions.AbortMerge, ActionTitles.AbortMerge, context => IdeErrors.Observe(AbortAsync(GitOf(context), AppActions.AbortMerge, VcsWords.AbortMergeTitle, VcsWords.AbortMergeAsked)), 19,
            context => GitOf(context).Merge.Operation is MergeOperation.Merge ? null : VcsWords.NoMergeInProgress);
        Add(AppActions.AbortCherryPick, ActionTitles.AbortCherryPick, context => IdeErrors.Observe(AbortAsync(GitOf(context), AppActions.AbortCherryPick, VcsWords.AbortCherryPickTitle, VcsWords.AbortCherryPickAsked)), 20,
            context => GitOf(context).Merge.Operation is MergeOperation.CherryPick ? null : VcsWords.NoCherryPickInProgress);
        Add(AppActions.AbortRevert, ActionTitles.AbortRevert, context => IdeErrors.Observe(AbortAsync(GitOf(context), AppActions.AbortRevert, VcsWords.AbortRevertTitle, VcsWords.AbortRevertAsked)), 21,
            context => GitOf(context).Merge.Operation is MergeOperation.Revert ? null : VcsWords.NoRevertInProgress);

        // The file shown or chosen; in none of them, the only one there is.
        string? SolvedOf(ActionContext context) => GitOf(context).SolvedConflicts.FirstOrDefault(path => context.File is { } file && PathNames.Same(path, file.Path))
            ?? (GitOf(context).SolvedConflicts is [var only] ? only : null);

        Words? WhyNotReopen(ActionContext context) => GitOf(context).SolvedConflicts.Count == 0 ? VcsWords.NoSolvedConflicts
            : SolvedOf(context) is null ? VcsWords.ChooseSolvedConflict : null;

        Words? NoRebase(ActionContext context) => GitOf(context).Merge.Operation is MergeOperation.Rebase ? null : VcsWords.NoRebaseInProgressNow;

        Editors.Opened += (_, document) =>
        {
            FollowConflict(document, Conflicted());
            FollowBranches(document);
        };
        Editors.MergeRequested += (_, document) => IdeErrors.Observe(MergeAsync(document.Path));

        void Add(string id, Words title, Action<ActionContext> run, int order, Func<ActionContext, Words?> whyNot) =>
            actions!.Add(new IdeAction(id, title, ActionGroups.Git, run)
            {
                WhyNot = context => NeedsFolder(context) ?? (GitOf(context) is { Repository: null } none ? none.NoRepository : whyNot(context)),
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

    /// <summary>The files in conflict in any repository of the folder.</summary>
    private HashSet<string> Conflicted() => new(session.Repositories.SelectMany(r => r.Conflicts).Select(c => c.Path), PathNames.Comparer);

    /// <summary>A file's banner says it is in conflict, with its Merge…; a tab of no file is none.</summary>
    private static void FollowConflict(OpenDocument document, HashSet<string> conflicted) =>
        document.InConflict = !document.OfNoFile && conflicted.Contains(document.Path);

    /// <summary>The Conflicts dialog over the window, or the one open already; null when nothing is in conflict. Once
    /// it closes with every conflict of a rebase resolved, the rebase is offered to go on. Of the folder's own repository, or <paramref name="of"/> another it holds.</summary>
    public ConflictsDialog? ShowConflicts(VcsController? of = null)
    {
        VcsController vcs = of ?? session.Vcs;
        if (vcs.Repository is null || vcs.Conflicts.Count == 0)
        {
            status.Text = vcs.Repository is null ? vcs.NoRepository : VcsWords.NoConflictsFound;
            return null;
        }
        if (conflictsDialog is { } open)
        {
            open.Activate();
            return open;
        }
        ConflictsDialog dialog = null!;
        dialog = new ConflictsDialog(vcs, conflict => MergeAsync(conflict.Path, dialog));
        conflictsDialog = dialog;
        dialog.Closed += (_, _) =>
        {
            conflictsDialog = null;
            IdeErrors.Observe(OfferToContinueRebaseAsync(vcs));
        };
        IdeErrors.Observe(dialog.ShowDialog(this));
        return dialog;
    }

    /// <summary>Once the Conflicts dialog closes with a rebase's last conflict resolved, whether to continue the rebase.</summary>
    private async Task OfferToContinueRebaseAsync(VcsController vcs)
    {
        // Closed as the last file was resolved, while that is still being read.
        await vcs.Idle;
        if (IsOfFolder(vcs) && vcs.Merge.Operation is MergeOperation.Rebase && vcs.Conflicts.Count == 0 && vcs.WhyNotUntrusted is null
            && await ConfirmAsync(VcsWords.ResolveConflictsTitle, VcsWords.ContinueRebaseAsked, VcsWords.ContinueRebaseAnswer, null, lasting: false))
        {
            await vcs.ContinueRebaseAsync();
        }
    }

    /// <summary>The merge window on a conflicted file, over the Conflicts dialog (or this window), done once it closes:
    /// whether the file was resolved there. A file a side lacks, or a binary one, has nothing to merge line by line, and
    /// never becomes an empty file: the Conflicts dialog shows it chosen instead, its Accept Yours and Accept Theirs
    /// keeping a side's bytes or deleting it. One with a side git could not read opens nothing, saying so.</summary>
    public async Task<bool> MergeAsync(string path, Window? over = null)
    {
        VcsController vcs = session.VcsFor(path);
        if (vcs.Repository is not { } repository || vcs.Conflicts.FirstOrDefault(c => c.Path == path) is not { } conflict)
        {
            return false;
        }
        if (!conflict.CanMerge)
        {
            Unmergeable(vcs, conflict);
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
            read = await vcs.MergeTextsAsync(path);
        }
        catch (GitUnreadException unread)
        {
            NotMerged(VcsWords.MergeSideUnread(Path.GetFileName(path), unread.Why));
            return false;
        }
        if (read is not { } texts)
        {
            // A side binary as checked out (an LFS file's), which git keeps as text.
            if (vcs.Repository is not null)
            {
                Unmergeable(vcs, conflict with { IsBinary = true });
            }
            return false;
        }
        MergeView view = Diffs.ForMerge(texts, path, FilePlace(path));
        MergeWindow window = null!;
        window = new MergeWindow(VcsWords.MergeRevisionsFor(repository.Relative(path)), view, async text => (await vcs.ResolveAsync(path, text)).Succeeded,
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
        VcsController vcs = session.VcsFor(path);
        Task<bool> merging;
        using (Working? reopening = BeginWork(AppActions.ReopenConflict, VcsWords.ReopeningConflict(Words.Verbatim(Path.GetFileName(path)))))
        {
            if (reopening is null || !(await vcs.ReopenConflictAsync(path)).Succeeded)
            {
                return;
            }
            merging = MergeAsync(vcs.Conflicts.FirstOrDefault(c => PathNames.Same(c.Path, path))?.Path ?? path);
        }
        await merging;
    }

    /// <summary>The Conflicts dialog with a file one side lacks (or a binary one) chosen, and the status bar saying how
    /// it is resolved.</summary>
    private void Unmergeable(VcsController vcs, GitConflict conflict)
    {
        ConflictSides sides = vcs.Sides;
        bool yours = sides.YoursHas(conflict);
        bool theirs = sides.TheirsHas(conflict);
        Words why = conflict.IsBinary && yours && theirs ? VcsWords.BinaryNoLinesToMerge(conflict.Name)
            : yours ? VcsWords.OnlyInYours(conflict.Name)
            : theirs ? VcsWords.OnlyInTheirs(conflict.Name)
            : VcsWords.InNeitherSide(conflict.Name);
        if (ShowConflicts(vcs) is { } dialog)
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

    /// <summary>The question before an abort with what goes with it: the conflicts solved, and what was changed besides that it
    /// takes (<see cref="VcsController.AbortTakesAsync"/>), saved or not, and what keeps it (<see cref="KeptAsync"/>).</summary>
    private async Task<Words> AbortLosesAsync(VcsController vcs, Words question)
    {
        (string[] solved, string[] edited) = await TakenAsync(vcs);
        string operation = vcs.Merge.Operation.ToString();
        if (solved.Length + edited.Length == 0)
        {
            return question;
        }
        return Clauses.Apart(solved.Length > 0 ? VcsWords.AbortLosesSolved(question, solved.Length, Few(solved), operation, edited.Length, Few(edited))
            : VcsWords.AbortLosesEdits(question, Few(edited), operation), await KeptAsync([.. solved, .. edited]) ?? VcsWords.CannotBeUndone);
    }

    /// <summary>The person's files an abort, and a skip of a rebase's commit, puts back: those whose conflicts are solved, and the others changed.</summary>
    private async Task<(string[] Solved, string[] Edited)> TakenAsync(VcsController vcs)
    {
        string[] solved = [.. vcs.SolvedConflicts];
        string[] unsaved = [.. Editors.Documents.Where(d => d.IsModified && !d.OfNoFile && session.VcsFor(d.Path) == vcs).Select(d => d.Path)];
        return (solved, [.. (await vcs.AbortTakesAsync(unsaved)).Except(solved, PathNames.Comparer)]);
    }

    private static Words Few(string[] paths) => paths.Length == 0 ? Words.Verbatim(string.Empty) : FewNames.Of([.. paths.Select(p => Path.GetFileName(p))]);

    /// <summary>Skip Commit, asked first as Abort Rebase is where the commit takes solved conflicts or changes of the person's with it, each named.</summary>
    private Task SkipAsync(VcsController vcs) => OnceAgreedAsync(AppActions.SkipRebase, VcsWords.SkippingCommit, async () =>
    {
        (string[] solved, string[] edited) = await TakenAsync(vcs);
        if (solved.Length + edited.Length == 0)
        {
            return null;
        }
        string commit = $"{vcs.Merge.Commit} {vcs.Merge.Subject}".Trim();
        Words said = VcsWords.SkipLoses(named: commit.Length > 0 ? "true" : "false", commit: Words.Verbatim(commit), solved: solved.Length, files: Few(solved), edited: Few(edited),
            both: solved.Length > 0 && edited.Length > 0 ? "true" : "false");
        said = Clauses.Apart(said, await KeptAsync([.. solved, .. edited]) ?? VcsWords.CannotBeUndone);
        return () => ConfirmAsync(ActionTitles.SkipRebase, said, ActionTitles.SkipRebase, null, lasting: true, loses: true);
    }, vcs.SkipRebaseAsync);

    /// <summary>What a question of changes about to go says of files whose changes Local History keeps, read by it now as they
    /// stand on disk; null where it does not keep each of them, so they are gone for good.</summary>
    private async Task<Words?> KeptAsync(IReadOnlyList<string> paths) =>
        session.LocalHistory is { } history && await history.LookBeforeAsync(paths) ? VcsWords.LocalHistoryKeeps : null;

    private Task AbortAsync(VcsController vcs, string id, Words title, Words question) => OnceAgreedAsync(id, VcsWords.Aborting(vcs.Merge.Operation.ToString()), async () =>
    {
        Words said = await AbortLosesAsync(vcs, question);
        bool loses = !ReferenceEquals(said, question);
        // Which of the folder's repositories, where the question doesn't say it itself.
        said = session.Repositories.Count > 1 && vcs.Repository is { } repository && vcs.Merge.Operation is not MergeOperation.Rebase
            ? Words.Joined("\n\n", [said, VcsWords.AbortIsIn(VcsController.NameOf(repository))]) : said;
        return () => ConfirmAsync(title, said, VcsWords.AbortAnswer, null, lasting: true, loses: loses);
    }, vcs.AbortAsync);

    /// <summary>Runs an operation once its question is agreed to, <paramref name="read"/> giving how to ask it, or null to go on unasked: its action's work
    /// from the press until the question is open. An agent's ide_action that ran it answers then, or, with nothing left open, once the operation has ended.</summary>
    private async Task OnceAgreedAsync(string id, Words stage, Func<Task<Func<Task<bool>>?>> read, Func<Task<VcsOutcome>> run)
    {
        using Working heard = actions!.Work.Unseen(id);
        Task<bool>? agreed;
        using (Working? reading = actions.Work.Begin(id, stage, stoppable: false))
        {
            if (reading is null)
            {
                status.Text = actions.Work.Busy(id);
                return;
            }
            agreed = (await read())?.Invoke();
        }
        if (agreed is { IsCompleted: false })
        {
            heard.Dispose();
        }
        if (agreed is null || await agreed)
        {
            await run();
        }
    }
}
