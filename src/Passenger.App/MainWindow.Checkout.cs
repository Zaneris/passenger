using Avalonia.Controls;
using Passenger.App.Settings;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>The person's checkouts (a branch's Checkout, Checkout Revision, a new branch made where another is) with
/// changes not yet committed: brought along as git carries them, stashed, or discarded once the person agrees, as Settings
/// says or the person answers, the question saying where git cannot bring them; a stash a checkout made, as the person
/// asked, unstashed as the branch it left is checked out again; and a cherry-pick, a revert or a merge with changes in its
/// way, stashed or discarded as the person answers. Where nobody can be asked, changes in the way are said by their files.</summary>
public partial class MainWindow
{
    /// <summary>The ways the question of a checkout's uncommitted changes offers, by their buttons' words in English.</summary>
    public const string BringChanges = "Bring";
    public const string StashChanges = "Stash";
    public const string DiscardUncommitted = "Discard…";

    /// <summary>The question of a checkout's uncommitted changes, while it is asked.</summary>
    public ChoiceDialog? ChangesQuestion { get; private set; }

    /// <summary>A branch's or tag's Checkout, from the branches panel or a branch menu.</summary>
    public Task<VcsOutcome?> CheckoutAsync(BranchInfo branch, IReadOnlyList<BranchInfo> all) =>
        SwitchWithChangesAsync(branch.Kind == RefKind.Remote && VcsController.LocalOf(branch, all) is { } local ? local : branch.Name,
            VcsController.TargetOf(branch, all), () => session.Vcs.CheckoutRefAsync(branch, all));

    /// <summary>A commit of the Git log checked out on its own (a detached head).</summary>
    public Task<VcsOutcome?> CheckoutRevisionAsync(CommitInfo commit) =>
        SwitchWithChangesAsync(commit.Short, commit.Hash, () => session.Vcs.CheckoutRevisionAsync(commit.Hash));

    /// <summary>Cherry-Pick from the Git log: the commit's change made again on the head, refused where the head has it.</summary>
    public async Task<VcsOutcome?> CherryPickAsync(CommitInfo commit) =>
        await session.Vcs.WhyNotCherryPickAsync(commit.Hash) is { } had ? RefusedChange(had)
        : await MergeWithChangesAsync(MergeOperation.CherryPick, commit.Hash, VcsWords.CherryPickOf(Words.Verbatim(commit.Short)), () => session.Vcs.CherryPickAsync(commit.Hash));

    /// <summary>Revert Commit from the Git log: the commit's change undone by a new one.</summary>
    public Task<VcsOutcome?> RevertCommitAsync(CommitInfo commit) =>
        MergeWithChangesAsync(MergeOperation.Revert, commit.Hash, VcsWords.RevertOf(Words.Verbatim(commit.Short)), () => session.Vcs.RevertAsync(commit.Hash));

    /// <summary>Merge into Current from a branch's menu.</summary>
    public Task<VcsOutcome?> MergeBranchAsync(BranchInfo branch) =>
        MergeWithChangesAsync(MergeOperation.Merge, branch.Ref.FullName, VcsWords.MergeOf(Words.Verbatim(branch.Name), Words.Verbatim(session.Vcs.Branch ?? "HEAD")), () => session.Vcs.MergeAsync(branch));

    /// <summary>Rebase Current onto Selected from a branch's menu.</summary>
    public Task<VcsOutcome?> RebaseOntoAsync(BranchInfo onto) =>
        MergeWithChangesAsync(MergeOperation.Rebase, onto.Ref.FullName, VcsWords.RebaseOf(Words.Verbatim(session.Vcs.Branch ?? "HEAD"), Words.Verbatim(onto.Name)), () => session.Vcs.RebaseOntoAsync(onto));

    /// <summary>Checkout and Rebase onto Current from a branch's menu.</summary>
    public Task<VcsOutcome?> CheckoutAndRebaseAsync(BranchInfo branch) =>
        MergeWithChangesAsync(MergeOperation.Rebase, branch.Ref.FullName, VcsWords.RebaseOf(Words.Verbatim(branch.Name), Words.Verbatim(session.Vcs.Branch ?? "HEAD")), () => session.Vcs.CheckoutAndRebaseAsync(branch));

    /// <summary>Update Project of a repository: changes the upstream's commits change too are asked of once these are fetched;
    /// where nobody can be asked, and for any others, they are set aside and put back.</summary>
    public async Task<VcsOutcome?> UpdateProjectAsync(VcsController vcs)
    {
        VcsOutcome updated = await vcs.UpdateAsync(stopsForChanges: !AsksNobodyOfChanges);
        return updated.InTheWay is not { } inTheWay ? updated
            : await PutBackAfterAsync(vcs, "update", VcsWords.UpdateOf(Words.Verbatim(vcs.Branch ?? "HEAD")), inTheWay, () => vcs.UpdateAsync(fetches: false));
    }

    /// <summary>Whether a question of uncommitted changes asks nobody here: no one sees the window, or an agent's work or input
    /// runs it.</summary>
    private bool AsksNobodyOfChanges => Unseen || AgentsOwn || AgentAsks.Beside || AgentAsks.Inputting;

    /// <summary>A checkout to <paramref name="target"/> (shown as <paramref name="to"/>) by <paramref name="checkout"/>, what
    /// is open saved first: with nothing uncommitted but new files git can bring along, it runs as it is; else they go as
    /// Settings says or the person answers (<see cref="AskChangesAsync"/>, or <see cref="PutBackAfterAsync"/> where git cannot
    /// bring them), never asked where nobody is or an agent's input ran it. What it came to; null where the person cancelled.</summary>
    private async Task<VcsOutcome?> SwitchWithChangesAsync(string to, string target, Func<Task<VcsOutcome>> checkout)
    {
        VcsController vcs = session.Vcs;
        if (vcs.Repository is null)
        {
            return await checkout();
        }
        (IReadOnlyList<FileChange> changes, Words? unsaved) = await vcs.ChangesSavedAsync();
        if (unsaved is not null)
        {
            return RefusedChange(unsaved);
        }
        ChangesInTheWay? inTheWay = changes.Count == 0 ? null : await vcs.InTheWayAsync(target);
        CheckoutChanges way = changes.All(c => c.Kind is ChangeKind.Unversioned) && inTheWay is null ? CheckoutChanges.Bring : settings.ChangesAtCheckout;
        if (way == CheckoutChanges.Bring && inTheWay is not null)
        {
            way = CheckoutChanges.Ask;
        }
        if (way == CheckoutChanges.Ask && AsksNobodyOfChanges)
        {
            if (inTheWay is not null)
            {
                return RefusedChange(Refusals.InTheWay(VcsWords.CheckoutOf(Words.Verbatim(to)), inTheWay));
            }
            way = CheckoutChanges.Bring;
        }
        string? from = vcs.Branch;
        if (way == CheckoutChanges.Ask && inTheWay is not null)
        {
            return await PutBackAfterAsync(vcs, "checkout", VcsWords.CheckoutOf(Words.Verbatim(to)), inTheWay, checkout,
                VcsWords.DiscardAsked(changes.Count, changes[0].Name, to)) is { } made ? await ReturnedAsync(made) : null;
        }
        if (way == CheckoutChanges.Ask)
        {
            (Words? answer, bool back) = await AskChangesAsync(to, from, changes);
            if (answer is null)
            {
                return null;
            }
            if (answer == VcsWords.DiscardAnswer)
            {
                return await DiscardThenAsync(VcsWords.DiscardAsked(changes.Count, changes[0].Name, to), changes, checkout) is { } made ? await ReturnedAsync(made) : null;
            }
            way = answer == VcsWords.Bring ? CheckoutChanges.Bring : back ? CheckoutChanges.StashAndReturn : CheckoutChanges.Stash;
        }
        if (way == CheckoutChanges.Bring)
        {
            return await ReturnedAsync(await checkout());
        }
        (VcsOutcome switched, StashInfo? stash) = await vcs.StashedCheckoutAsync(to, checkout);
        if (stash is not null && from is not null && way == CheckoutChanges.StashAndReturn)
        {
            vcs.ReturnOnCheckout(from, stash);
        }
        return await ReturnedAsync(switched);
    }

    /// <summary>The question of a checkout's uncommitted changes git can bring along: Bring, Stash, Discard or Cancel, the files
    /// listed, a box asking that a stash be unstashed on returning to
    /// <paramref name="from"/>, and Don't ask again, which keeps Bring or Stash in Settings. The answer's words, null for
    /// Cancel, and whether the box was ticked.</summary>
    private async Task<(Words? Answer, bool Back)> AskChangesAsync(string to, string? from, IReadOnlyList<FileChange> changes)
    {
        CheckBox back = new() { [ShownWords.ContentProperty] = VcsWords.UnstashOnReturn(from ?? string.Empty), IsChecked = settings.ChangesAtCheckout != CheckoutChanges.Stash, IsVisible = from is not null };
        ChoiceDialog question = new(VcsWords.UncommittedChanges, VcsWords.UncommittedAsked(changes.Count, changes[0].Name, to),
            [VcsWords.Bring, VcsWords.StashAnswer, VcsWords.DiscardAnswer], VcsWords.Bring, offersNotAgain: true, [ToolWindows.CommitView.FileList(changes, session.Vcs.Repository), back]);
        Words? answer = await AskedAsync(question);
        bool returning = from is not null && back.IsChecked == true;
        if (question.NotAgain && (answer == VcsWords.Bring || answer == VcsWords.StashAnswer))
        {
            ApplySettings(settings with
            {
                ChangesAtCheckout = answer == VcsWords.Bring ? CheckoutChanges.Bring : returning ? CheckoutChanges.StashAndReturn : CheckoutChanges.Stash,
            });
        }
        return (answer, returning);
    }

    /// <summary>A question of uncommitted changes, held as <see cref="ChangesQuestion"/> while it is asked: its answer.</summary>
    private async Task<Words?> AskedAsync(ChoiceDialog question)
    {
        ChangesQuestion = question;
        try
        {
            return await question.ShowDialog<Words?>(this);
        }
        finally
        {
            if (ChangesQuestion == question)
            {
                ChangesQuestion = null;
            }
        }
    }

    /// <summary>A change merged into the head by <paramref name="change"/> (a cherry-pick, a revert, a merge, a rebase, said as
    /// <paramref name="what"/>), what is open saved first: run as it is where git carries the uncommitted changes along; else
    /// the person asked of them (<see cref="PutBackAfterAsync"/>); where nobody can be asked, refused naming the files in its
    /// way. What it came to; null where the person cancelled.</summary>
    private async Task<VcsOutcome?> MergeWithChangesAsync(MergeOperation operation, string revision, Words what, Func<Task<VcsOutcome>> change)
    {
        VcsController vcs = session.Vcs;
        if (vcs.Repository is null)
        {
            return await change();
        }
        (IReadOnlyList<FileChange> changes, Words? unsaved) = await vcs.ChangesSavedAsync();
        if (unsaved is not null)
        {
            return RefusedChange(unsaved);
        }
        if (changes.Count == 0 || await vcs.InTheWayOfAsync(operation, revision) is not { } inTheWay)
        {
            return await change();
        }
        if (AsksNobodyOfChanges)
        {
            return RefusedChange(Refusals.InTheWay(what, inTheWay));
        }
        string kind = operation switch { MergeOperation.CherryPick => "pick", MergeOperation.Revert => "revert", MergeOperation.Rebase => "rebase", _ => "merge" };
        return await PutBackAfterAsync(vcs, kind, what, inTheWay, change, operation is MergeOperation.Rebase ? null : VcsWords.DiscardBefore(changes.Count, changes[0].Name, what));
    }

    /// <summary>The one question of uncommitted changes in a change's way (<paramref name="kind"/>, as its answer names it, and
    /// <paramref name="what"/>), the files listed: they are stashed, <paramref name="change"/> made and they are put back; or the
    /// Commit window comes with the keys, nothing made; or every change is discarded first, where <paramref name="discard"/>, the
    /// question before that, is given; or it is cancelled, which Enter takes. What it came to; null where nothing was made.</summary>
    private async Task<VcsOutcome?> PutBackAfterAsync(VcsController vcs, string kind, Words what, ChangesInTheWay inTheWay, Func<Task<VcsOutcome>> change, Words? discard = null)
    {
        Words putBack = VcsWords.StashAndPutBack(kind);
        FileChange[] named = [.. vcs.Changes.Where(c => inTheWay.Files.Contains(c.Path, PathNames.Comparer))];
        IReadOnlyList<Words> ways = discard is null ? [putBack, VcsWords.CommitAnswer] : [putBack, VcsWords.CommitAnswer, VcsWords.DiscardAnswer];
        ChoiceDialog question = new(VcsWords.UncommittedChanges,
            inTheWay.Files.Count == 0 ? Refusals.InTheWay(what, inTheWay) : VcsWords.InTheWayAsked(Refusals.FilesNamed(Refusals.NamesOf(inTheWay)), what),
            ways, chosen: null, offersNotAgain: false, [ToolWindows.CommitView.FileList(named.Length > 0 ? named : vcs.Changes, vcs.Repository)]);
        Words? answer = await AskedAsync(question);
        if (answer == putBack)
        {
            return await vcs.StashedChangeAsync(what, change);
        }
        if (answer == VcsWords.DiscardAnswer && discard is { } asked)
        {
            return await DiscardThenAsync(asked, vcs.Changes, change);
        }
        if (answer is not null)
        {
            Request(AppActions.Commit);
        }
        return null;
    }

    /// <summary>A checkout or change refused (<see cref="Refuse"/>), and what it came to.</summary>
    private VcsOutcome RefusedChange(Words why)
    {
        Refuse(why);
        return new VcsOutcome(false, why);
    }

    /// <summary>Discard…: once the person agrees to <paramref name="asked"/> (no agent's input reaching the question), every
    /// change rolled back as Rollback does it, new files to the Trash, then the checkout or change.</summary>
    private async Task<VcsOutcome?> DiscardThenAsync(Words asked, IReadOnlyList<FileChange> changes, Func<Task<VcsOutcome>> checkout)
    {
        VcsController vcs = session.Vcs;
        if (vcs.WhyNotRollback(changes) is { } refused)
        {
            return RefusedChange(refused);
        }
        Words? kept = await KeptAsync([.. changes.Where(LostForGood).Select(c => c.Path)]);
        if (!await ConfirmAsync(VcsWords.DiscardChangesTitle, LostWords(changes, kept).Aggregate(asked, Clauses.Apart),
            VcsWords.DiscardAnswerDo, ToolWindows.CommitView.FileList(changes, vcs.Repository), lasting: changes.Any(LostForGood), Refusals.DiscardIsThePersons))
        {
            return null;
        }
        VcsOutcome rolled = await vcs.RollbackAsync(changes);
        return rolled.Succeeded ? await checkout() : rolled;
    }

    /// <summary>What a rollback of <paramref name="changes"/> loses, as its question says it: files added to Git stay on disk,
    /// new files go to the Trash, which Undo brings back, and the rest is in Local History (<paramref name="kept"/>) or cannot be undone.</summary>
    private static IEnumerable<Words> LostWords(IReadOnlyList<FileChange> changes, Words? kept)
    {
        bool unversioned = changes.Any(c => c.Kind is ChangeKind.Unversioned);
        if (changes.Any(c => c.Kind is ChangeKind.Added))
        {
            yield return VcsWords.AddedStayUnversioned;
        }
        if (unversioned)
        {
            yield return VcsWords.UnversionedToTrash;
        }
        if (changes.Any(LostForGood))
        {
            yield return kept ?? (unversioned ? VcsWords.OthersCannotBeUndone : VcsWords.CannotBeUndone);
        }
    }

    /// <summary>Whether a rollback of <paramref name="change"/> loses what no Undo brings back: a change of a file Git has,
    /// which goes back to Git's text, where a new file goes to the Trash and one added stays on disk.</summary>
    private static bool LostForGood(FileChange change) => change.Kind is not (ChangeKind.Unversioned or ChangeKind.Added);

    /// <summary>A checkout's outcome, after which a stash made as the branch now checked out was left, as the person asked,
    /// is unstashed.</summary>
    private async Task<VcsOutcome> ReturnedAsync(VcsOutcome switched)
    {
        if (!switched.Succeeded || session.Vcs.Branch is not { } now || await session.Vcs.TakeReturningAsync(now) is not { } stash)
        {
            return switched;
        }
        VcsOutcome unstashed = await session.Vcs.UnstashAsync(stash, pop: true);
        if (unstashed.Succeeded)
        {
            Words said = VcsWords.UnstashedOnReturn(switched.Said);
            status.Text = said;
            return new VcsOutcome(true, said);
        }
        return unstashed;
    }
}
