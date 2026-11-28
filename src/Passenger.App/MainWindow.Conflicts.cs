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
        Add(AppActions.ResolveConflicts, ActionTitles.ResolveConflicts, _ => ShowConflicts(), 7,
            () => session.Vcs.Conflicts.Count == 0 ? "No conflicts found" : null);
        Add(AppActions.ContinueRebase, ActionTitles.ContinueRebase, context => IdeErrors.Observe(session.Vcs.ContinueRebaseAsync()), 8,
            () => NoRebase() ?? (session.Vcs.Conflicts.Count > 0 ? VcsWords.ResolveToContinue : null));
        Add(AppActions.SkipRebase, ActionTitles.SkipRebase, context => IdeErrors.Observe(session.Vcs.SkipRebaseAsync()), 9, () => session.Vcs.WhyNotSkip);
        Add(AppActions.AbortRebase, ActionTitles.AbortRebase, context => IdeErrors.Observe(AbortAsync("Abort Rebase", $"Abort rebase in {Path.GetFileName(session.Vcs.Repository?.Root)}?")), 10, NoRebase);
        Add(AppActions.AbortMerge, ActionTitles.AbortMerge, context => IdeErrors.Observe(AbortAsync("Abort Merge", "Abort merge?")), 11,
            () => session.Vcs.Merge.Operation is MergeOperation.Merge ? null : "No merge in progress");
        Add(AppActions.AbortCherryPick, ActionTitles.AbortCherryPick, context => IdeErrors.Observe(AbortAsync("Abort Cherry-Pick", "Abort cherry-pick?")), 12,
            () => session.Vcs.Merge.Operation is MergeOperation.CherryPick ? null : "No cherry-pick in progress");
        Add(AppActions.AbortRevert, ActionTitles.AbortRevert, context => IdeErrors.Observe(AbortAsync("Abort Revert", "Abort revert?")), 13,
            () => session.Vcs.Merge.Operation is MergeOperation.Revert ? null : "No revert in progress");

        Words? NoRebase() => session.Vcs.Merge.Operation is MergeOperation.Rebase ? null : "No rebase in progress";

        Editors.Opened += (_, document) => FollowConflict(document, Conflicted());
        Editors.MergeRequested += (_, document) => IdeErrors.Observe(MergeAsync(document.Path));

        void Add(string id, Words title, Action<ActionContext> run, int order, Func<Words?> whyNot) =>
            actions!.Add(new IdeAction(id, title, ActionGroups.Git, run)
            {
                WhyNot = context => NeedsFolder(context) ?? (session.Vcs.Repository is null ? session.Vcs.NoRepository : whyNot()),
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
    }

    private HashSet<string> Conflicted() => new(session.Vcs.Conflicts.Select(c => c.Path), PathNames.Comparer);

    /// <summary>A file's banner says it is in conflict, with its Merge…; a diff's tab and a tool window's are no file.</summary>
    private static void FollowConflict(OpenDocument document, HashSet<string> conflicted) =>
        document.InConflict = document is { Diff: null, Tool: null } && conflicted.Contains(document.Path);

    /// <summary>The Conflicts dialog over the window, or the one open already; null when nothing is in conflict. Once
    /// it closes with every conflict of a rebase resolved, the rebase is offered to go on.</summary>
    public ConflictsDialog? ShowConflicts()
    {
        if (session.Vcs.Repository is null || session.Vcs.Conflicts.Count == 0)
        {
            status.Text = session.Vcs.Repository is null ? session.Vcs.NoRepository.Shown : "No conflicts found";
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
        if (session.Vcs.Merge.Operation is MergeOperation.Rebase && session.Vcs.Conflicts.Count == 0
            && await Confirm("Resolve Conflicts", "All conflicts have been resolved. Do you want to continue rebase?", "Continue Rebase"))
        {
            await session.Vcs.ContinueRebaseAsync();
        }
    }

    /// <summary>The merge window on a conflicted file, over the Conflicts dialog (or this window), done once it closes:
    /// whether the file was resolved there. A file a side lacks, or a binary one, has nothing to merge line by line, and
    /// never becomes an empty file: the Conflicts dialog shows it chosen instead, its Accept Yours and Accept Theirs
    /// keeping a side's bytes or deleting it.</summary>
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
            status.Text = unsaved.Shown;
            return false;
        }
        if (await session.Vcs.MergeTextsAsync(path) is not { } texts)
        {
            // A side binary as checked out (an LFS file's), which git keeps as text.
            if (session.Vcs.Repository is not null)
            {
                Unmergeable(conflict with { IsBinary = true });
            }
            return false;
        }
        MergeView view = DiffPanes.ForMerge(texts, path);
        MergeWindow window = null!;
        window = new MergeWindow($"Merge Revisions for {repository.Relative(path)}", view, async text => (await session.Vcs.ResolveAsync(path, text)).Succeeded,
            (title, text, yes, no) => AskAsync(window, title.Shown, text.Shown, yes.Shown, no.Shown));
        // A dialog, yet an editor of the IDE's: its keymap runs there as in a diff's window.
        windowKeys.Attach(window);
        Window owner = over is { IsVisible: true } ? over : this;
        await window.ShowDialog<bool?>(owner);
        return window.Resolved;
    }

    /// <summary>The Conflicts dialog with a file one side lacks (or a binary one) chosen, and the status bar saying how
    /// it is resolved.</summary>
    private void Unmergeable(GitConflict conflict)
    {
        ConflictSides sides = session.Vcs.Sides;
        bool yours = sides.YoursHas(conflict);
        bool theirs = sides.TheirsHas(conflict);
        string why = conflict.IsBinary && yours && theirs
            ? $"{conflict.Name} is binary, so it has no lines to merge: Accept Yours or Accept Theirs keeps that side's file whole"
            : yours || theirs
            ? $"{conflict.Name} is only in {(yours ? "yours" : "theirs")}, so there is nothing to merge: Accept {(yours ? "Yours" : "Theirs")} keeps it, Accept {(yours ? "Theirs" : "Yours")} deletes it"
            : $"{conflict.Name} is in neither side, so there is nothing to merge: Accept Yours or Accept Theirs deletes it";
        if (ShowConflicts() is { } dialog)
        {
            dialog.Chosen = [.. dialog.Rows.Where(r => r.Conflict.Path == conflict.Path)];
        }
        status.Text = why;
    }

    /// <summary>Asks as <see cref="Confirm"/> does, over the window asking, with its own answer for no.</summary>
    private Task<bool> AskAsync(Window over, string title, string text, string yes, string no) =>
        confirm is { } answer ? answer(title, text, yes) : new ConfirmDialog(title, text, yes, no).ShowDialog<bool>(over);

    private async Task AbortAsync(string title, string question)
    {
        if (await Confirm(title, question, "Abort"))
        {
            await session.Vcs.AbortAsync();
        }
    }
}
