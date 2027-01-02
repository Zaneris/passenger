using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Editors;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>What the Push dialog opens on: the local branch, the remote and branch there it tracks (null for none), the
/// remotes, and whether it opens on another remote than the one tracked (Push to…) or where Push… sends the branch.</summary>
public sealed record PushStart(string Branch, string? UpstreamRemote, string? UpstreamBranch, IReadOnlyList<string> Remotes, bool Elsewhere = false)
{
    /// <summary>Whether it is the branch checked out, which Update brings up to what it tracks.</summary>
    public bool IsCurrent { get; init; }

    /// <summary>What it tracks, as remote/branch; null for none.</summary>
    public string? Upstream => UpstreamRemote is null || UpstreamBranch is null ? null : $"{UpstreamRemote}/{UpstreamBranch}";

    /// <summary>The remote it opens on: for Push to…, another than the one tracked where there is one; for Push…, the one
    /// tracked, else origin, else the first; null where there is none.</summary>
    public string? Remote => Remotes.Count == 0 ? null
        : Elsewhere ? (Remotes.Count > 1 && UpstreamRemote is { } tracked ? Remotes.First(r => r != tracked) : Remotes[0])
        : UpstreamRemote is { } own && Remotes.Contains(own) ? own
        : Remotes.Contains("origin") ? "origin" : Remotes[0];

    /// <summary>The branch there it opens on: Push…'s the one tracked, else one of the branch's own name.</summary>
    public string RemoteBranch => !Elsewhere && Remote == UpstreamRemote && UpstreamBranch is { } tracked ? tracked : Branch;
}

/// <summary>What the Push dialog asks of the window for a commit it lists: the folder's Git, the files the commit changed, a file's
/// diff over the dialog, a file as it is now, and an IDE action by its id.</summary>
public sealed record PushedCommits(Func<VcsController> Vcs, Func<CommitInfo, Task<IReadOnlyList<FileChange>>> Files, Action<CommitInfo, FileChange> Diff, Action<string> Open, Action<string> Request);

/// <summary>The Push dialog, of Push… and Push to…: a local branch pushed to any remote, under its own name or another, and
/// whether it tracks that branch from then on; under them what it will do before anything runs, read from the remote as
/// last fetched: the commits it sends, listed, a branch it makes there, commits the remote has that git would refuse to
/// push over, listed with who made them, others' first, and what the branch tracks after, in words and in git's; a commit chosen opens to its files, each
/// to its diff. Push
/// closes it with the plan; where git would refuse it, it is Update and Push for the branch checked out and what it tracks,
/// the default where others' commits come in, else greyed with why; Force Push, apart at the footer's left, closes it with the plan forced under a lease, greyed
/// with why while there is nothing of the remote's to replace.</summary>
public sealed class PushDialog : IdeWindow
{
    /// <summary>How many of the commits it sends show at once; the list scrolls to the rest.</summary>
    private const int RowsShown = 8;

    /// <summary>How many of those a force push would replace.</summary>
    private const int ReplacedShown = 4;

    /// <summary>How many of the opened commit's files show at once.</summary>
    private const int FilesShown = 6;

    private readonly PushStart start;
    private readonly Func<string, string, string, Task<PushPreview?>> previewOf;
    private readonly FormDropDown remote;
    private readonly TextBox remoteBranch;
    private readonly CheckBox track;
    private readonly TextBlock sendsTitle = new() { Classes = { StyleClasses.PaneTitle } };
    private readonly ListBox sends = new() { Classes = { StyleClasses.Tree }, MaxHeight = ListRow.Height * RowsShown };
    private readonly StackPanel sendsPane;
    private readonly TextBlock replacesTitle = new() { Classes = { StyleClasses.PaneTitle } };
    private readonly ListBox replaces = new() { Classes = { StyleClasses.Tree }, MaxHeight = ListRow.Height * ReplacedShown };
    private readonly StackPanel replacesPane;

    /// <summary>The files of the commit opened, under the commits.</summary>
    private readonly PushedCommits commits;
    private readonly TextBlock filesTitle = new() { Classes = { StyleClasses.PaneTitle } };
    private readonly ChangedFileList files;
    private readonly StackPanel filesPane;
    private CommitInfo? opened;
    private readonly Button cancel;
    private readonly GitPreview whatItDoes = new();

    /// <summary>Why what a push would send could not be read, as last looked up; null where it was.</summary>
    private Words? unread;
    private readonly TextBlock problem = new WrappingWords { Classes = { StyleClasses.Error } };
    private readonly Debounce looking;
    private bool touched;

    /// <summary>The remote and branch last looked up, and what a push there would send.</summary>
    private (string Remote, string Branch, PushPreview? Preview) looked = (string.Empty, string.Empty, null);

    /// <param name="previewOf">What pushing the branch to a remote's branch would send, as last fetched.</param>
    /// <param name="commits">What it asks of the window for a commit listed.</param>
    /// <param name="first">What a push to the remote and branch it opens on sends, read before it opened; null to read it
    /// as it opens.</param>
    public PushDialog(PushStart start, Func<string, string, string, Task<PushPreview?>> previewOf, PushedCommits commits, PushPreview? first = null)
    {
        this.start = start;
        this.commits = commits;
        this.previewOf = previewOf;
        FormRows.Scope(this);
        Words title = VcsWords.PushTitle(Words.Verbatim(start.Branch));
        this[ShownWords.TitleProperty] = title;
        DialogWidths.Fix(this, DialogWidths.Form);
        looking = new Debounce(TypingPauses.GitNames, LookAsync);
        remote = new FormDropDown { ItemsSource = start.Remotes, SelectedIndex = start.Remote is { } named ? start.Remotes.ToList().IndexOf(named) : -1 };
        remoteBranch = new TextBox { Text = start.RemoteBranch };
        track = new CheckBox { [ShownWords.ContentProperty] = VcsWords.TrackFromNow, IsChecked = start.UpstreamRemote is null };
        if (first is not null && start.Remote is { } read)
        {
            looked = (read, start.RemoteBranch, first);
        }
        remote.SelectionChanged += (_, _) =>
        {
            touched = true;
            looking.Restart();
            Lay();
        };
        TypedText.Hear(remoteBranch, () =>
        {
            touched = true;
            looking.Restart();
            Lay();
        });
        track.IsCheckedChanged += (_, _) => Lay();
        StackPanel fields = new()
        {
            Spacing = FormRows.Between,
            Children = { FormRows.Of(VcsWords.ToLabel, remote), FormRows.Of(VcsWords.AsLabel, remoteBranch), FormRows.Of(null, track) },
        };
        sendsPane = Commits(sendsTitle, sends);
        replacesPane = Commits(replacesTitle, replaces);
        files = new ChangedFileList(commits.Vcs) { List = { MaxHeight = ListRow.Height * FilesShown } };
        files.DiffRequested += (_, file) => commits.Diff(opened!, file);
        files.ActionRequested += (_, action) => commits.Request(action);
        files.OpenRequested += (_, path) =>
        {
            Close(null);
            commits.Open(path);
        };
        // The title stands over its list as the other two do, a bar's own padding left out.
        filesTitle.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(files.GroupBy.Button, Dock.Right);
        DockPanel filesBar = new() { Children = { files.GroupBy.Button, filesTitle } };
        filesPane = new StackPanel
        {
            Spacing = Gaps.Tight,
            IsVisible = false,
            Children = { filesBar, new Border { Classes = { StyleClasses.Framed }, ClipToBounds = true, Child = files.List } },
        };
        cancel = DialogFooter.Cancel(() => Close(null));
        PushButton = DialogFooter.Default(VcsWords.PushButton);
        PushButton.Click += (_, _) => IdeErrors.Observe(StartAsync());
        ForceButton = new Button { [ShownWords.ContentProperty] = VcsWords.ForcePushButton };
        ForceButton.Click += (_, _) => IdeErrors.Observe(StartAsync(force: true));
        DockPanel left = new() { Children = { new StackPanel { Classes = { StyleClasses.Footer }, Children = { ForceButton }, [DockPanel.DockProperty] = Dock.Left }, problem } };
        problem.Margin = new Thickness(Gaps.Group, 0, 0, 0);
        problem.VerticalAlignment = VerticalAlignment.Center;
        Words pushed = Words.Verbatim(start.Branch);
        Content = DialogFooter.Headed(title,
            new WrappingWords
            {
                Classes = { StyleClasses.Muted },
                [ShownWords.TextProperty] = start.Upstream is { } upstream ? VcsWords.PushAboutTracks(pushed, Words.Verbatim(upstream)) : VcsWords.PushAboutUntracked(pushed),
            },
            new StackPanel { Spacing = Gaps.Group, Children = { fields, sendsPane, replacesPane, filesPane, whatItDoes.Framed() } },
            DialogFooter.Bar(DialogFooter.Of(PushButton, cancel), left));
        Lay();
        // Where it pushes is filled in and seldom changed: the keys on Push, so Enter is seen to push, where it is the default.
        FirstKeys = PushButton.IsDefault && PushButton.IsEnabled ? PushButton : cancel;
        Opened += (_, _) =>
        {
            if (!Current)
            {
                looking.Restart();
            }
        };
    }

    public Button PushButton { get; }

    /// <summary>Force Push: the remote's branch replaced by this one, only while it stands as last fetched.</summary>
    public Button ForceButton { get; }

    /// <summary>The remote it goes to.</summary>
    public ComboBox RemoteBox => remote;

    /// <summary>The branch it goes to there.</summary>
    public TextBox BranchBox => remoteBranch;

    public CheckBox TrackBox => track;

    /// <summary>The commits it sends as listed, newest first; none while it sends none or is still reading.</summary>
    public IReadOnlyList<CommitInfo> Sends => Current && looked.Preview is { } preview ? preview.Sends : [];

    /// <summary>The remote's commits a force push would replace as listed, others' first.</summary>
    public IReadOnlyList<CommitInfo> Replaces => Current && looked.Preview is { } preview ? preview.Replaces : [];

    /// <summary>The files of the commit opened, as listed; none while none is.</summary>
    public ChangedFileList Files => files;

    /// <summary>Whether the plan it closed with is for once the branch has been updated from what it tracks (Update and Push).</summary>
    public bool UpdatesFirst { get; private set; }

    /// <summary>What it will do, a sentence each, as the preview says it.</summary>
    public IReadOnlyList<string> WhatItDoes => whatItDoes.Sentences;

    /// <summary>What it does in git's words.</summary>
    public string GitWords => whatItDoes.GitWords;

    /// <summary>Why Push will not push, once the person has had a hand in it; empty while it will.</summary>
    public string Problem => problem.Text ?? string.Empty;

    /// <summary>The plan it closed with; null until then, and when given up.</summary>
    public PushPlan? Plan { get; private set; }

    /// <summary>Push, or Force Push where <paramref name="force"/>: the remote's branch looked up as it stands, then the plan
    /// taken where git would push, else why not said.</summary>
    public async Task StartAsync(bool force = false)
    {
        touched = true;
        if (!Current)
        {
            looking.Stop();
            await LookAsync();
        }
        if (Planned() is { } plan && (force ? WhyNotForce() : WhyNotPush()) is null)
        {
            UpdatesFirst = !force && Updates;
            Plan = plan with { Force = force };
            Close(Plan);
        }
    }

    private string Remote => remote.SelectedIndex >= 0 && remote.SelectedIndex < start.Remotes.Count ? start.Remotes[remote.SelectedIndex] : string.Empty;

    private string RemoteBranch => (remoteBranch.Text ?? string.Empty).Trim();

    private bool Current => looked.Remote == Remote && looked.Branch == RemoteBranch;

    private bool Tracks => track.IsChecked == true;

    /// <summary>Whether the plan's branch is the one the local branch tracks already.</summary>
    private bool TrackedAlready => start.UpstreamRemote == Remote && start.UpstreamBranch == RemoteBranch;

    /// <summary>What a push to the remote's branch named now sends, then the preview again; a newer lookup's answer stands.</summary>
    private async Task LookAsync()
    {
        string asked = Remote;
        string branch = RemoteBranch;
        PushPreview? preview = null;
        unread = null;
        try
        {
            preview = asked.Length > 0 && RefNames.WhyNot(branch, "branch") is null ? await previewOf(start.Branch, asked, branch) : null;
        }
        catch (Passenger.Vcs.GitUnreadException failed)
        {
            unread = failed.Why;
        }
        if (asked != Remote || branch != RemoteBranch)
        {
            return;
        }
        looked = (asked, branch, preview);
        Lay();
    }

    /// <summary>The plan as the dialog stands where git would push it; null, with why said, where not.</summary>
    private PushPlan? Planned()
    {
        Words? why = WhyNot();
        // With no remote nothing in the dialog can clear the way, so it is said from the first.
        problem[ShownWords.TextProperty] = touched || start.Remotes.Count == 0 ? why : null;
        ToolButtons.Grey(PushButton, why ?? WhyNotPush());
        ToolButtons.Grey(ForceButton, why ?? WhyNotForce());
        return why is null ? new PushPlan(start.Branch, Remote, RemoteBranch, Tracks && !TrackedAlready) : null;
    }

    private Words? WhyNot() =>
        start.Remotes.Count == 0 ? VcsWords.NoRemoteManage
        : RefNames.WhyNot(RemoteBranch, "branch") is { } badName ? badName
        : !Current ? VcsWords.ReadingRemoteLastFetched
        : null;

    /// <summary>Whether the remote's branch has commits the branch lacks, as last fetched, over which git refuses a push.</summary>
    private bool Behind => Current && looked.Preview is { RemoteAhead: > 0 };

    /// <summary>Whether Update brings those in: it updates the branch checked out from what it tracks.</summary>
    private bool Updates => Behind && start.IsCurrent && TrackedAlready;

    private Words? WhyNotPush() => Behind && !Updates ? VcsWords.RemoteHasNewer(Words.Verbatim($"{Remote}/{RemoteBranch}"), looked.Preview!.RemoteAhead) : null;

    /// <summary>Why Force Push has nothing to do where Push would push: nothing of the remote's branch is replaced, as last
    /// fetched, so it would push as Push does.</summary>
    private Words? WhyNotForce() =>
        looked.Preview is not { } preview ? null
        : !preview.RemoteHasBranch ? VcsWords.NoBranchToReplace(Words.Verbatim(Remote), Words.Verbatim(RemoteBranch))
        : preview.RemoteAhead == 0 ? VcsWords.NoCommitLacking(Words.Verbatim($"{Remote}/{RemoteBranch}"), Words.Verbatim(start.Branch))
        : null;

    /// <summary>The track box said for the remote's branch chosen, then the commits it sends and what it will do said again.</summary>
    private void Lay()
    {
        bool trackedAlready = TrackedAlready;
        track.IsEnabled = !trackedAlready && start.Remotes.Count > 0;
        Words there = Words.Verbatim(Remote.Length == 0 ? RemoteBranch : $"{Remote}/{RemoteBranch}");
        track[ShownWords.ContentProperty] = trackedAlready ? VcsWords.TracksAlready(Words.Verbatim(start.Branch), there) : VcsWords.TrackThere(there);
        PushPlan? plan = Planned();
        PushPreview? preview = plan is null ? null : looked.Preview;
        // The files listed are of a commit of the push looked up before.
        filesPane.IsVisible = filesPane.IsVisible && opened is not null && preview is not null && (preview.Sends.Contains(opened) || preview.Replaces.Contains(opened));
        sends.ItemsSource = preview?.Sends ?? [];
        sendsPane.IsVisible = preview is { Sends.Count: > 0 };
        sendsTitle[ShownWords.TextProperty] = preview is null ? null : preview.Sends.Count < preview.SendsCount
            ? VcsWords.NewestSent(preview.Sends.Count, preview.SendsCount) : VcsWords.AllSent(preview.SendsCount);
        replaces.ItemsSource = preview?.Replaces ?? [];
        replacesPane.IsVisible = preview is { Replaces.Count: > 0 };
        replacesTitle[ShownWords.TextProperty] = preview is null ? null : VcsWords.ReplacedByForce(preview.RemoteAhead, there, preview.Others);
        PushButton[ShownWords.ContentProperty] = Updates ? VcsWords.UpdateAndPushButton : VcsWords.PushButton;
        // The person's own rewritten (an amend) is no reason to bring the old ones back, so nothing is the default there.
        bool chosen = !Behind || looked.Preview!.Others > 0;
        PushButton.IsDefault = chosen;
        PushButton.Classes.Set(StyleClasses.Primary, chosen);
        whatItDoes.Show(Sentences(plan), plan is null ? null : Words.Verbatim(GitSaid(plan)));
    }

    /// <summary>The preview's sentences: what it sends and makes, what stands in its way, and what the branch tracks after.</summary>
    private IEnumerable<Words> Sentences(PushPlan? plan)
    {
        if (plan is null || looked.Preview is not { } preview)
        {
            yield return plan is null && start.Remotes.Count > 0 && !Current ? VcsWords.ReadingRemote : unread ?? VcsWords.NothingYet;
            yield break;
        }
        (Words there, Words branch) = (Words.Verbatim($"{plan.Remote}/{plan.RemoteBranch}"), Words.Verbatim(plan.Branch));
        (Words remote, Words remoteBranch) = (Words.Verbatim(plan.Remote), Words.Verbatim(plan.RemoteBranch));
        yield return preview.RemoteHasBranch
            ? preview.SendsCount == 0 ? VcsWords.SendsNothing(there, branch) : VcsWords.SendsTo(preview.SendsCount, there)
            : preview.SendsCount == 0 ? VcsWords.MakesBranchAt(remoteBranch, remote, branch) : VcsWords.MakesBranchSending(remoteBranch, remote, preview.SendsCount);
        if (preview.RemoteAhead > 0)
        {
            yield return VcsWords.RemoteAhead(there, preview.RemoteAhead, branch, preview.Others);
        }
        yield return plan.Track ? VcsWords.TracksFromNow(branch, there)
            : start.Upstream is { } upstream ? VcsWords.KeepsTracking(branch, Words.Verbatim(upstream))
            : VcsWords.TracksNothing(branch);
    }

    /// <summary>The plan in git's own words.</summary>
    [VerbatimWords("git's command line, as a shell takes it")]
    private static string GitSaid(PushPlan plan) =>
        $"git push{(plan.Track ? " -u" : string.Empty)} {plan.Remote} {(plan.RemoteBranch == plan.Branch ? plan.Branch : $"{plan.Branch}:{plan.RemoteBranch}")}";

    /// <summary>Lists a commit's files under the commits, the keys going on to them.</summary>
    public async Task OpenCommitAsync(CommitInfo commit)
    {
        opened = commit;
        IReadOnlyList<FileChange> changed;
        try
        {
            changed = await commits.Files(commit);
        }
        catch (GitUnreadException unreadFiles)
        {
            ShownWords.Set(problem, TextBlock.TextProperty, unreadFiles.Why);
            return;
        }
        if (opened != commit)
        {
            return;
        }
        ShownWords.Set(filesTitle, TextBlock.TextProperty, VcsWords.FilesOfCommit(commit.Short));
        files.Show(changed, file => FileVersions.In(commit, file));
        files.Choose(files.First);
        filesPane.IsVisible = true;
        ListKeys.Hold(files.List);
    }

    /// <summary>A list of commits under its title, one opened to its files by Enter or a double click.</summary>
    private StackPanel Commits(TextBlock title, ListBox list)
    {
        ReusedRows.Use(list, Row);
        ListKeys.Act(list, new ListActs { Open = Open, Copied = row => (row as CommitInfo)?.Hash, CopyTitle = ToolWindowWords.CopyRevisionNumber });
        ListMenus.Attach(list, () => list.SelectedItem is CommitInfo ? [ListMenus.Open(VcsWords.ShowCommitFiles, Open)] : []);
        Grid.SetIsSharedSizeScope(list, true);
        return new StackPanel { Spacing = Gaps.Tight, Children = { title, new Border { Classes = { StyleClasses.Framed }, ClipToBounds = true, Child = list } } };

        void Open()
        {
            if (list.SelectedItem is CommitInfo chosen)
            {
                IdeErrors.Observe(OpenCommitAsync(chosen));
            }
        }
    }

    /// <summary>A commit it sends or replaces: its short hash, subject and author (<see cref="ShownCommit"/>), the hashes and authors lined up
    /// across the rows.</summary>
    private static Control Row()
    {
        ShownCommit commit = new();
        commit.Subject[Grid.ColumnProperty] = 1;
        commit.Author[Grid.ColumnProperty] = 2;
        // Each column as wide as its widest row's, through the list's shared size scope.
        ColumnDefinitions columns = [new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "Hash" }, new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "Author" }];
        Grid line = new() { ColumnDefinitions = columns, Height = ListRow.Height, Children = { commit.Hash, commit.Subject, commit.Author } };
        return line.Showing<CommitInfo>(shown =>
        {
            commit.Show(shown);
            line[ShownWords.NameProperty] = VcsWords.CommitRowName(Words.Verbatim(shown.Short), Words.Verbatim(shown.Subject), Words.Verbatim(shown.Author));
        });
    }
}
