using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>Remotes, managed in the Remotes dialog (Manage Remotes… in the Git menu) and from a remote's menu in the Git
/// log's branches panel: added and edited in the Add Remote dialog, which says what each does before it runs, and removed
/// once the person agrees; and a branch pushed in the Push dialog (Push… and Push to…, the Git menu and a branch's menu)
/// to where it tracks or any remote, forced under a lease once the person agrees.</summary>
public partial class MainWindow
{
    private RemotesDialog? remotesDialog;
    private RemoteDialog? remoteDialog;
    private PushDialog? pushDialog;

    /// <summary>The Remotes dialog while it is open.</summary>
    public RemotesDialog? RemotesWindow => remotesDialog;

    /// <summary>The Add Remote or Edit Remote dialog while it is open.</summary>
    public RemoteDialog? RemoteWindow => remoteDialog;

    /// <summary>The Push dialog while it is open.</summary>
    public PushDialog? PushWindow => pushDialog;

    private void AddRemoteActions()
    {
        actions!.Add(new IdeAction(AppActions.PushTo, ActionTitles.PushTo, ActionGroups.Git, _ => ObserveGit(ShowPushAsync(null, elsewhere: true)))
        {
            WhyNot = context => NeedsFolder(context) ?? (session.Vcs.Repository is null ? session.Vcs.NoRepository
                : session.Vcs.WhyNotRemote ?? (session.Vcs.Branch is null ? Refusals.Detached : null)),
            Menus = [new MenuPlace("Git", 0, 3)],
        });
        actions.Add(new IdeAction(AppActions.ManageRemotes, ActionTitles.ManageRemotes, ActionGroups.Git, _ => ShowRemotes())
        {
            WhyNot = context => NeedsFolder(context) ?? (session.Vcs.Repository is null ? session.Vcs.NoRepository : null),
            Menus = [new MenuPlace("Git", 0, 7)],
        });
    }

    /// <summary>Manage Remotes…: the Remotes dialog over the window, each change made through it read again as it lands.</summary>
    public RemotesDialog ShowRemotes()
    {
        RemotesDialog dialog = new(session.Vcs.RemoteUrlsAsync, EditRemoteAsync, AskRemoveRemoteAsync);
        remotesDialog = dialog;
        dialog.Closed += (_, _) => remotesDialog = remotesDialog == dialog ? null : remotesDialog;
        dialog.Show(this);
        return dialog;
    }

    /// <summary>Add Remote… (<paramref name="editing"/> null) or Edit Remote…: the dialog over the window in front, then the
    /// plan it closes with carried out.</summary>
    public async Task EditRemoteAsync(RemoteInfo? editing)
    {
        VcsController vcs = session.Vcs;
        RemoteStart start;
        using (Working? reading = BeginWork(AppActions.ManageRemotes, VcsWords.ReadingRemotes))
        {
            if (reading is null)
            {
                return;
            }
            IReadOnlyList<string> remotes = await vcs.RemotesAsync();
            IReadOnlyList<string> branches = editing is null ? [] : [.. (await vcs.BranchTreeAsync()).Branches
                .Where(b => b.Kind == RefKind.Remote && b.Name.StartsWith(editing.Name + "/", StringComparison.Ordinal)).Select(b => b.Name)];
            start = new RemoteStart(editing, remotes, branches, editing is null ? [] : await vcs.TrackingAsync(editing.Name), vcs.WhyNotRemote);
        }
        RemoteDialog dialog = new(start);
        remoteDialog = dialog;
        dialog.Closed += (_, _) => remoteDialog = remoteDialog == dialog ? null : remoteDialog;
        if (await dialog.ShowDialog<RemotePlan?>(Frontmost) is { } plan && vcs == session.Vcs)
        {
            await vcs.SaveRemoteAsync(plan);
        }
    }

    /// <summary>A remote of the branches panel, by its name, given to <paramref name="act"/> with its URLs as git has them
    /// now; one gone since the panel was read is said so.</summary>
    private async Task EditRemoteNamedAsync(string name, Func<RemoteInfo, Task> act)
    {
        if ((await session.Vcs.RemoteUrlsAsync()).FirstOrDefault(r => r.Name == name) is { } remote)
        {
            await act(remote);
        }
        else
        {
            status.Text = VcsWords.NoRemoteNow(name);
        }
    }

    /// <summary>Remove Remote…: what goes said first (its branches here, the local branches tracking it, the repository it
    /// names kept whole), then removed once the person agrees.</summary>
    public async Task AskRemoveRemoteAsync(RemoteInfo remote)
    {
        VcsController vcs = session.Vcs;
        int branches = (await vcs.BranchTreeAsync()).Branches.Count(b => b.Kind == RefKind.Remote && b.Name.StartsWith(remote.Name + "/", StringComparison.Ordinal));
        IReadOnlyList<string> tracking = await vcs.TrackingAsync(remote.Name);
        Words text = VcsWords.RemoveRemoteAsks(remote.Name, branches, tracking.Count, Plural.Listed(Words.Names(tracking)), VcsController.UrlShown(remote.Url));
        if (await ConfirmAsync(VcsWords.RemoveRemoteTitle, text, VcsWords.RemoveRemoteAnswer, null, lasting: true) && vcs == session.Vcs)
        {
            await vcs.RemoveRemoteAsync(remote.Name);
        }
    }

    /// <summary>Push… (where the branch goes as it tracks, or for a branch tracking none, to origin or the first remote) or
    /// Push to… (<paramref name="elsewhere"/>: to another remote than the one tracked): the Push dialog for a local branch of
    /// <paramref name="of"/>'s repository (the window's where none is given), the one checked out where none is given, what a
    /// push there sends read first; then the plan it closes with pushed, a force push only once the person agrees.</summary>
    public async Task ShowPushAsync(BranchInfo? branch, bool elsewhere, VcsController? of = null)
    {
        VcsController vcs = of ?? session.Vcs;
        PushStart start;
        PushPreview? first;
        using (Working? reading = BeginWork(elsewhere ? AppActions.PushTo : AppActions.Push, VcsWords.ReadingPush))
        {
            if (reading is null)
            {
                return;
            }
            BranchInfo? pushed = branch ?? (await vcs.LocalBranchesAsync()).FirstOrDefault(b => b.IsCurrent);
            if (pushed is null)
            {
                Refuse(Refusals.Detached);
                reading.Tell(false, Refusals.Detached);
                return;
            }
            string? tracked = pushed.UpstreamBranch is { } full && full.StartsWith("refs/heads/", StringComparison.Ordinal) ? full["refs/heads/".Length..] : pushed.UpstreamBranch;
            start = new PushStart(pushed.Name, pushed.UpstreamRemote, tracked, await vcs.RemotesAsync(), elsewhere) { IsCurrent = pushed.IsCurrent };
            first = start.Remote is { } remote && RefNames.WhyNot(start.RemoteBranch, "branch") is null ? await vcs.PushPreviewAsync(start.Branch, remote, start.RemoteBranch) : null;
        }
        PushDialog dialog = null!;
        dialog = new PushDialog(start, vcs.PushPreviewAsync, new PushedCommits(() => vcs, async commit => vcs.Repository is { } repository ? await repository.CommitFilesAsync(commit) : [],
            (commit, file) => ObserveGit(ShowCommitDiffAsync(commit, file, over: dialog)), path => OpenFile(path), action => Request(action)), first);
        pushDialog = dialog;
        dialog.Closed += (_, _) => pushDialog = pushDialog == dialog ? null : pushDialog;
        if (await dialog.ShowDialog<PushPlan?>(Frontmost) is not { } plan || (vcs != session.Vcs && !session.Others.Contains(vcs)))
        {
            return;
        }
        string there = $"{plan.Remote}/{plan.RemoteBranch}";
        if (plan.Force && !await ConfirmAsync(VcsWords.ForcePushTitle, VcsWords.ForcePushAsked(plan.Branch, there), VcsWords.ForcePushTitle, null, lasting: true))
        {
            return;
        }
        if (dialog.UpdatesFirst && await UpdateProjectAsync(vcs) is not { Succeeded: true })
        {
            return;
        }
        VcsOutcome pushedTo = await vcs.PushToAsync(plan);
        if (pushedTo.UpdateFirst)
        {
            // Update brings in what the branch checked out tracks, so it is the way on for a push of that alone.
            bool updates = vcs == session.Vcs && start.IsCurrent && start.UpstreamRemote == plan.Remote && start.UpstreamBranch == plan.RemoteBranch;
            status.Say(pushedTo.Said, Run.ProblemSeverity.Error, updates ? new StatusPlace(ActionTitles.UpdateProject.TrimmedEnd('…'), () => Request(AppActions.UpdateProject)) : null);
        }
    }
}
