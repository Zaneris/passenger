using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Passenger.AgentMode.Agents;
using Passenger.AgentMode.Gates;
using Passenger.AgentMode.Issues;
using Passenger.App.ToolWindows;

namespace Passenger.App.AgentMode;

/// <summary>Agent mode's page, over the window's rows in place of the editors and tool windows, which go on beneath it
/// unseen. Its bar chooses the milestone and the view: Work, each agent's issue, tests and files, with what the
/// orchestrator did; Board, the issues as columns; Issues, the list beside the chosen issue's page; Orchestrator, the
/// conversation beside the milestones. A plan or a change opens full width over them where the level leaves it to the
/// person. A folder with no issue opens on "What should we build?".</summary>
public sealed class AgentModePage : UserControl
{
    private readonly PaneSplit work;
    private readonly PaneSplit beside;
    private readonly Panel body;
    private readonly DockPanel orchestratorPage;
    private IssueBoard? shown;
    private Func<int, string?> doingOn = _ => null;
    private int running;
    private IReadOnlyList<AgentAsk> asks = [];
    private int? chosen;
    private double sideWidth;
    private Func<int, string?> mindOf = _ => null;
    private Func<int, IReadOnlyList<string>> logOf = _ => [];
    private Func<int, IReadOnlyList<SessionStep>> sessionOf = _ => [];
    private Func<int, string?> whoOn = _ => null;
    private Func<int, bool> heldOn = _ => false;

    public AgentModePage(Action<Uri> browse, Func<Task<Conversation>> converse, Func<int, Passenger.Vcs.BranchFile, Task<Control?>> diffOf,
        Func<int, Task<Control?>> planChangesOf, Func<int, Task<IReadOnlyList<Passenger.Vcs.BranchFile>>> filesOf)
    {
        Focusable = true;
        Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Editor_Background));
        Board = new BoardView();
        Bar = new WorkspaceBar(Board.MilestoneBox);
        List = new IssueList();
        Thread = new IssueThread();
        Orchestrator = new OrchestratorView(browse, converse);
        Artifacts = new ArtifactPane(browse);
        Agents = new AgentsView();
        Start = new StartView { IsVisible = false };
        PlanReview = new PlanReviewPage(browse, planChangesOf) { IsVisible = false };
        ReviewMode = new ReviewModePage(browse, diffOf) { IsVisible = false };
        Next = new NextForYou();
        DockPanel.SetDock(Next, Dock.Top);
        DockPanel middle = new() { Children = { Next, Thread } };
        Border conversation = new() { Classes = { StyleClasses.SideBar }, Child = Orchestrator, Width = OrchestratorView.Beside };
        DockPanel.SetDock(conversation, Dock.Right);
        orchestratorPage = new DockPanel { Children = { conversation, Progress } };
        Progress.IssueRequested += (_, id) => OpenIssue(id);
        Progress.DropRequested += (_, ids) => DropRequested?.Invoke(this, ids);
        List.DropRequested += (_, ids) => DropRequested?.Invoke(this, ids);
        Progress.StepRequested += (_, step) => StepRequested?.Invoke(this, step);
        Orchestrator.IssueRequested += (_, id) => OpenIssue(id);
        Thread.BackRequested += (_, _) => ShowView(WorkspaceView.Orchestrator);
        Artifacts.FileRequested += (_, asked) => IdeErrors.Observe(ShowFileAsync(asked.Issue, asked.File, diffOf));
        Orchestrator.MessagesShown += (_, _) => Progress.ShowSplitting(Orchestrator.Answering);
        beside = new PaneSplit(middle, Artifacts, "*,1,340");
        Side = new AgentSidebar(List, Board.MilestoneBox);
        // The agents' settings open over the page beside the side's card that opens them.
        Bar.HorizontalAlignment = HorizontalAlignment.Left;
        Bar.VerticalAlignment = VerticalAlignment.Bottom;
        Bar.Margin = new Thickness(Gaps.Normal, 0, 0, Gaps.Group);
        body = new Panel { Children = { beside, Board, Agents, orchestratorPage, Start, PlanReview, ReviewMode, Bar } };
        work = new PaneSplit(Side, body, "260,1,*");
        Content = work;
        Side.ViewRequested += (_, view) => ShowView(view);
        Side.SettingsRequested += (_, _) => Bar.ShowSettings();
        Start.IssueRequested += (_, id) => OpenIssue(id);
        Start.AllRequested += (_, _) => ShowView(WorkspaceView.Board);
        Start.SettingsRequested += (_, _) => Bar.ShowSettings();

        Bar.Views.Chosen += (_, view) => ShowView(view);
        Board.MilestoneChanged += (_, _) => ShowBoardRead();
        Board.CardClicked += (_, card) => OpenIssue(card.Id);
        List.Chosen += (_, entry) =>
        {
            if (entry.Card is { } card)
            {
                // The side's issue rows open the issue's page, from whichever view or full page shows.
                ClosePlan();
                CloseReview();
                if (View != WorkspaceView.List)
                {
                    ShowView(WorkspaceView.List);
                }
                Choose(card.Id);
            }
        };
        Artifacts.HideButton.Click += (_, _) => beside.Second = null;
        Artifacts.FullButton.Click += (_, _) => OpenPlan(chosen);
        Artifacts.FilesOf = async id => await filesOf(id);
        Agents.OpenRequested += (_, id) => OpenIssue(id);
        Agents.ReviewRequested += (_, id) => OpenPlan(id);
        PlanReview.BackRequested += (_, _) => ClosePlan();
        ReviewMode.BackRequested += (_, _) => CloseReview();
        Start.Asked += (_, words) =>
        {
            ShowView(WorkspaceView.Orchestrator);
            Orchestrator.Ask(words);
        };
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && Bar.IsVisible)
            {
                Bar.IsVisible = false;
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && PlanReview.IsVisible)
            {
                ClosePlan();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && ReviewMode.IsVisible && e.Source is not TextBox)
            {
                CloseReview();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        ShowView(WorkspaceView.Home);
    }

    public WorkspaceBar Bar { get; }

    /// <summary>The left side on every view: New Issue, the views, Needs you, the milestone's issues, the agents.</summary>
    public AgentSidebar Side { get; }

    public BoardView Board { get; }

    public IssueList List { get; }

    public IssueThread Thread { get; }

    /// <summary>What waits for the person elsewhere, over the middle pane.</summary>
    public NextForYou Next { get; }

    public OrchestratorView Orchestrator { get; }

    /// <summary>Where the milestone's work stands, a row per task, beside the conversation.</summary>
    public ProgressView Progress { get; } = new();

    /// <summary>A task's step asked for from Progress (Review Change, Review Plan).</summary>
    public event EventHandler<(int Issue, NextStep Step)>? StepRequested;

    /// <summary>Issues the person dropped from the task list or Progress.</summary>
    public event EventHandler<IReadOnlyList<int>>? DropRequested;

    public ArtifactPane Artifacts { get; }

    public AgentsView Agents { get; }

    public StartView Start { get; }

    public PlanReviewPage PlanReview { get; }

    /// <summary>A change read before it lands, over the views while it shows.</summary>
    public ReviewModePage ReviewMode { get; }

    /// <summary>The issue chosen in the workspace; null for the orchestrator's thread.</summary>
    public int? Chosen => chosen;

    /// <summary>The view shown.</summary>
    public WorkspaceView View { get; private set; }

    /// <summary>Shows the folder's files as read, every view following; a folder with no issue opens on "What should we build?".</summary>
    public void Show(IssueBoard board)
    {
        shown = board;
        Board.Show(board);
        ShowBoardRead();
        ShowStart();
    }

    /// <summary>Shows on each card and row what an agent does on its issue now (null for none).</summary>
    public void ShowDoing(Func<int, string?> doing, IReadOnlyList<AgentAsk> asking,
        Func<int, string?> mind, Func<int, IReadOnlyList<string>> log, Func<int, IReadOnlyList<SessionStep>> session,
        Func<int, string?>? who = null, bool paused = false, Func<int, bool>? held = null)
    {
        whoOn = who ?? (_ => null);
        heldOn = held ?? (_ => false);
        Thread.AgentsPaused = paused;
        sessionOf = session;
        mindOf = mind;
        logOf = log;
        doingOn = doing;
        running = shown is { } now ? now.Issues.Count(i => doing(i.Value.Id) is not null) : 0;
        asks = asking;
        ShowBoardRead();
    }

    /// <summary>Shows an issue's thread in the List view, its row chosen; false where the milestone shown has no such issue.</summary>
    public bool OpenIssue(int id)
    {
        ShowView(WorkspaceView.List);
        ClosePlan();
        CloseReview();
        return List.Choose(id);
    }

    /// <summary>Opens an issue's plan full width over the views; nothing where it has none.</summary>
    public void OpenPlan(int? id)
    {
        if (id is not int issue || shown?.IssueOf(issue) is not { } placed || shown.PlanOf(issue) is not { } plan)
        {
            return;
        }
        PlanReview.Show(placed.Value, plan.Value, shown.PreviousPlanOf(issue) is not null);
        PlanReview.IsVisible = true;
        PlanReview.Focus();
    }

    /// <summary>Shows Review mode over the views, as the window filled it for an issue's change.</summary>
    public void ShowReviewMode()
    {
        ClosePlan();
        ReviewMode.IsVisible = true;
        ReviewMode.Focus();
    }

    /// <summary>After the person answered a plan or a change: the next thing that waits for them, else the issue answered.</summary>
    public void GoToNext(int answered)
    {
        ClosePlan();
        CloseReview();
        int next = shown is { } board ? BoardColumns.WaitingInTurn(board).FirstOrDefault(i => i.Id != answered)?.Id ?? answered : answered;
        if (!OpenIssue(next))
        {
            OpenIssue(answered);
        }
    }

    public void CloseReview()
    {
        if (ReviewMode.IsVisible)
        {
            ReviewMode.IsVisible = false;
            List.Rows.Focus();
        }
    }

    public void ClosePlan()
    {
        if (PlanReview.IsVisible)
        {
            PlanReview.IsVisible = false;
            List.Rows.Focus();
        }
    }

    public void ShowView(WorkspaceView view)
    {
        // A plan or a change open full width lies over the views: going to a view leaves it.
        if (view != WorkspaceView.List)
        {
            ClosePlan();
            CloseReview();
        }
        View = view;
        if (view != WorkspaceView.Home && Bar.Views.Choice != view)
        {
            Bar.Views.Choice = view;
        }
        Side.Show(view == WorkspaceView.List ? null : view, shown, running, Board.Milestone);
        ShowStart();
        DrawShown();
    }

    /// <summary>An issue's page in the middle pane, its plan beside it; null opens the Orchestrator view.</summary>
    public void Choose(int? id)
    {
        if (id is null)
        {
            // The list's orchestrator row is the Orchestrator view's way in; the issue shown stays chosen.
            ShowView(WorkspaceView.Orchestrator);
            return;
        }
        chosen = id;
        ShowChosen();
    }

    private void ShowChosen()
    {
        if (shown is { } read)
        {
            Next.Show(read, chosen, asks);
        }
        Thread.IsVisible = chosen is not null;
        if (chosen is int id && shown?.IssueOf(id) is { } placed)
        {
            Thread.Who = whoOn(id);
            Thread.Held = heldOn(id);
            Thread.Show(shown, placed.Value, doingOn(id), asks, mindOf(id), logOf(id), sessionOf(id));
            Artifacts.Show(shown, placed.Value);
            if (beside.Second is null)
            {
                beside.Second = Artifacts;
                SetWidth(beside.ColumnDefinitions, 2, sideWidth);
            }
        }
        else
        {
            beside.Second = null;
        }
    }

    /// <summary>How wide the issues' list and the right pane stand now, as the person dragged them (0 for the right pane while
    /// it is hidden).</summary>
    public (double List, double Side) PaneWidths =>
        (work.ColumnDefinitions.Count > 0 ? work.ColumnDefinitions[0].ActualWidth : 0,
         beside.Second is not null && beside.ColumnDefinitions.Count > 2 ? beside.ColumnDefinitions[2].ActualWidth : sideWidth);

    /// <summary>Takes the widths the folder kept, 0 leaving a pane as it opens.</summary>
    public void TakeWidths(double list, double side)
    {
        sideWidth = side;
        SetWidth(work.ColumnDefinitions, 0, list);
        SetWidth(beside.ColumnDefinitions, 2, side);
    }

    private static void SetWidth(ColumnDefinitions columns, int at, double width)
    {
        if (width > 0 && at < columns.Count)
        {
            columns[at].Width = new GridLength(width, GridUnitType.Pixel);
        }
    }

    /// <summary>Every view as the board now reads, in the milestone shown.</summary>
    private void ShowBoardRead()
    {
        if (shown is not { } board)
        {
            return;
        }
        Bar.ShowProgress(Board.Progress);
        ControlLevel project = ControlLevels.OfProject(board) ?? ControlLevels.Default;
        Start.Switches.Show(project);
        Orchestrator.Switches.Show(project);
        Side.Show(View == WorkspaceView.List ? null : View, board, running, Board.Milestone);
        List<BoardCard> cards = [.. BoardColumns.Cards(board, Board.Milestone).Values.SelectMany(c => c)
            .Select(c => doingOn(c.Id) is { } words ? c with { Doing = words } : c)];
        List.Show(cards);
        if (chosen is int id && board.IssueOf(id) is null)
        {
            chosen = null;
        }
        if (List.Rows.SelectedIndex < 0)
        {
            List.Choose(chosen);
        }
        stale.UnionWith(Enum.GetValues<WorkspaceView>());
        DrawShown();
        if (PlanReview.IsVisible && PlanReview.Issue is { } open && board.IssueOf(open.Id) is { } now && board.PlanOf(open.Id) is { } plan)
        {
            PlanReview.Show(now.Value, plan.Value, board.PreviousPlanOf(open.Id) is not null);
        }
    }

    /// <summary>A file of an issue's branch, its diff shown on the issue's page in place of a step.</summary>
    private async Task ShowFileAsync(int id, Passenger.Vcs.BranchFile file, Func<int, Passenger.Vcs.BranchFile, Task<Control?>> diffOf)
    {
        if (await diffOf(id, file) is { } diff && Thread.Issue?.Id == id)
        {
            Thread.ShowFile(file.Path, diff);
        }
    }

    /// <summary>The views drawn before the board last changed, each drawn again only as it shows.</summary>
    private readonly HashSet<WorkspaceView> stale = [];

    /// <summary>The view shown, drawn as the board reads now where it was drawn before the board's last change; a view not
    /// shown waits until it is, so three agents' updates draw one view, not every one.</summary>
    private void DrawShown()
    {
        if (shown is not { } board || !stale.Remove(View))
        {
            return;
        }
        switch (View)
        {
            case WorkspaceView.Home:
                Start.Show(Path.GetFileName(board.Folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), board, Board.Milestone, doingOn);
                break;
            case WorkspaceView.Orchestrator:
                Orchestrator.ShowBoard(board);
                Progress.Show(board, Board.Milestone, doingOn, asks);
                break;
            case WorkspaceView.List:
                ShowChosen();
                break;
            case WorkspaceView.Board:
                Board.ShowDoing(doingOn);
                break;
            default:
                break;
        }
    }

    /// <summary>What shows: Home without the bar, or the bar over the view chosen.</summary>
    private void ShowStart()
    {
        bool start = View == WorkspaceView.Home;
        Start.IsVisible = start;
        beside.IsVisible = !start && View == WorkspaceView.List;
        Board.IsVisible = !start && View == WorkspaceView.Board;
        Agents.IsVisible = !start && View == WorkspaceView.Agents;
        orchestratorPage.IsVisible = !start && View == WorkspaceView.Orchestrator;
    }

    /// <summary>The keys given the page itself (as it opens, or a click on its empty room) go on to its list.</summary>
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (e.Source == this)
        {
            if (Start.IsVisible)
            {
                Start.Box.Focus();
            }
            else if (View == WorkspaceView.List)
            {
                List.Rows.Focus();
            }
        }
    }
}
