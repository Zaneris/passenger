using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.AgentMode.Agents;
using Passenger.AgentMode.Issues;
using Passenger.App.ToolWindows;

namespace Passenger.App.AgentMode;

/// <summary>Where the milestone's work stands, at a glance: its name, how far it has come, and what is left; every task
/// that waits for the person, each with its own button, however many; then a row per task across Plan, Build, Test,
/// Review and Land, each step a bar (done, under way, waiting for the person) and what happens now in a few words. A row
/// opens its task's session.</summary>
public sealed class ProgressView : ScrollViewer
{
    /// <summary>How wide each step's column stands.</summary>
    public const double StepWidth = 64;

    private readonly TextBlock title = new() { Classes = { StyleClasses.PageTitle }, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock summary = MutedText.Caption("");
    private readonly ColumnDefinition landedShare = new(0, GridUnitType.Star);
    private readonly ColumnDefinition workingShare = new(0, GridUnitType.Star);
    private readonly ColumnDefinition restShare = new(1, GridUnitType.Star);
    private readonly StackPanel needs = new() { Spacing = Gaps.Normal };
    private readonly StackPanel rows = new() { Spacing = Gaps.Hair };
    private readonly Border splitting;
    private bool landedOpen;
    private string? shownKey;
    private (IssueBoard Board, string? Milestone, Func<int, string?> Doing, IReadOnlyList<AgentAsk> Asks)? last;

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    public ProgressView()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Grid shares = new() { ColumnDefinitions = { landedShare, workingShare, restShare } };
        Border landed = new() { Classes = { StyleClasses.LandedShare } };
        Border working = new() { Classes = { StyleClasses.UnderWayShare } };
        Grid.SetColumn(working, 1);
        shares.Children.Add(landed);
        shares.Children.Add(working);
        Border track = new() { Classes = { StyleClasses.Track }, Width = WorkspaceBar.TrackWidth * 2, VerticalAlignment = VerticalAlignment.Center, Child = shares };
        summary.VerticalAlignment = VerticalAlignment.Center;
        StackPanel head = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Group, Children = { title, track, summary } };
        splitting = new Border
        {
            Classes = { StyleClasses.Card, StyleClasses.Now },
            IsVisible = false,
            Child = new StackPanel
            {
                Spacing = Gaps.Small,
                Children = { new TextBlock { Classes = { StyleClasses.Strong }, Text = "The orchestrator is working on what you said…" }, new ProgressBar { IsIndeterminate = true } },
            },
        };
        Content = new StackPanel
        {
            Spacing = Gaps.Page,
            Margin = new Thickness(Gaps.Page),
            Children = { head, needs, splitting, new StackPanel { Children = { Heading(), rows } }, MutedText.Caption("Click a task for its session: every step, its code changes, its commands and their output.") },
        };
    }

    /// <summary>A task asked for: its session opens.</summary>
    public event EventHandler<int>? IssueRequested;

    /// <summary>A task's step asked for from what needs the person (Review Change, Review Plan).</summary>
    public event EventHandler<(int Issue, NextStep Step)>? StepRequested;

    /// <summary>The rows' words as drawn, a task a line.</summary>
    public string Text => string.Join('\n', rows.Children.OfType<Button>().Select(b => ToolTip.GetTip(b) as string ?? ""));

    /// <summary>Whether the row saying the orchestrator works on what the person said shows.</summary>
    public void ShowSplitting(bool working) => splitting.IsVisible = working;

    /// <summary>Shows the milestone as the board reads now, with what an agent does on each task and the agents' asks.</summary>
    public void Show(IssueBoard board, string? milestone, Func<int, string?> doing, IReadOnlyList<AgentAsk> asks)
    {
        List<Issue> issues = [.. BoardColumns.Cards(board, milestone).Values.SelectMany(c => c).Select(c => board.IssueOf(c.Id)!.Value)];
        // Drawn again only where a row would read otherwise: the agents' streaming moves none.
        string key = $"{milestone}|{landedOpen}|{string.Join(';', asks.Select(a => $"{a.Issue}:{a.Words}"))}|"
            + string.Join(';', issues.Select(i => $"{i.Id}:{i.State}:{i.Title}:{doing(i.Id)}:{BoardColumns.WaitsForPerson(board, i)}:{i.Keys[IssueFile.NeedsKey]}:{string.Join(',', Dispatch.WaitsOn(board, i))}"));
        if (key == shownKey)
        {
            return;
        }
        shownKey = key;
        title.Text = milestone is null ? "No milestone" : $"Milestone {milestone}";
        int landedCount = issues.Count(i => i.State == IssueState.Landed);
        int workingCount = issues.Count(i => doing(i.Id) is not null);
        int queued = issues.Count(i => i.State is IssueState.Building or IssueState.ChangesRequested && doing(i.Id) is null && !Dispatch.Needs(i));
        int waiting = issues.Count(i => BoardColumns.WaitsForPerson(board, i));
        landedShare.Width = new GridLength(landedCount, GridUnitType.Star);
        workingShare.Width = new GridLength(workingCount, GridUnitType.Star);
        restShare.Width = new GridLength(Math.Max(0, issues.Count - landedCount - workingCount) + (issues.Count == 0 ? 1 : 0), GridUnitType.Star);
        summary.Text = issues.Count == 0 ? "No tasks yet"
            : string.Join(" · ", new[]
            {
                $"{landedCount} of {issues.Count} landed",
                workingCount > 0 ? $"{workingCount} working" : null,
                queued > 0 ? $"{queued} queued" : null,
                waiting > 0 ? $"{waiting} need you" : null,
            }.OfType<string>());
        ShowNeeds(board, issues, asks);
        last = (board, milestone, doing, asks);
        rows.Children.Clear();
        List<Issue> ordered = [.. issues.OrderBy(i => Rank(board, i, doing)).ThenBy(i => i.Id)];
        foreach (Issue issue in ordered.Where(i => i.State != IssueState.Landed))
        {
            rows.Children.Add(Row(board, issue, doing(issue.Id)));
        }
        // What landed is done: folded to one line, so what goes on now leads the page.
        List<Issue> landed = [.. ordered.Where(i => i.State == IssueState.Landed)];
        if (landed.Count > 0)
        {
            Button fold = new() { Classes = { StyleClasses.Link }, Content = $"{(landedOpen ? "▾" : "▸")} {landedCount} landed", Margin = new Thickness(Gaps.Group, Gaps.Normal) };
            fold.Click += (_, _) =>
            {
                landedOpen = !landedOpen;
                if (last is { } again)
                {
                    Show(again.Board, again.Milestone, again.Doing, again.Asks);
                }
            };
            List<int> landedIds = [.. landed.Select(i => i.Id)];
            Button clear = new() { Classes = { StyleClasses.Link }, Content = landed.Count == 1 ? "Drop it" : $"Drop all {landed.Count}", Margin = new Thickness(0, Gaps.Normal) };
            ToolTip.SetTip(clear, "Out of the board and this page; their files and commits stay, and Undo brings them back");
            clear.Click += (_, _) => DropRequested?.Invoke(this, landedIds);
            rows.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { fold, clear } });
            if (landedOpen)
            {
                foreach (Issue issue in landed)
                {
                    rows.Children.Add(Row(board, issue, null));
                }
            }
        }
    }

    /// <summary>Every task that waits for the person, a strip each with its own button: its change or plan to review, why it
    /// stopped, or its agent's question.</summary>
    private void ShowNeeds(IssueBoard board, IReadOnlyList<Issue> issues, IReadOnlyList<AgentAsk> asks)
    {
        needs.Children.Clear();
        foreach (Issue issue in issues.Where(i => BoardColumns.WaitsForPerson(board, i)))
        {
            (string why, string words, NextStep step) = issue switch
            {
                _ when Dispatch.Needs(issue) => ("it stopped: " + Plainly.Line(issue.Keys[IssueFile.NeedsKey] ?? ""), "Open", NextStep.None),
                { State: IssueState.PlanWaiting } => ("its plan waits for your approval", "Review plan", NextStep.ReviewPlan),
                _ => ("its change is ready to land", "Review change", NextStep.ReviewChange),
            };
            needs.Children.Add(Strip(issue, why, words, step));
        }
        foreach (AgentAsk ask in asks.Where(a => issues.Any(i => i.Id == a.Issue)))
        {
            Issue issue = issues.First(i => i.Id == ask.Issue);
            needs.Children.Add(Strip(issue, ask.IsCommand ? $"its agent asks to run {ask.Words}" : "its agent asks you something", "Answer", NextStep.None));
        }
        needs.IsVisible = needs.Children.Count > 0;
    }

    private Border Strip(Issue issue, string why, string words, NextStep step)
    {
        Border dot = new() { Classes = { StyleClasses.Stage, StyleClasses.Waits }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        TextBlock what = new() { Classes = { StyleClasses.Strong }, Text = $"#{issue.Id} {issue.Title} needs you", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        what.Bind(TextBlock.ForegroundProperty, what.GetResourceObservable(TokenKeys.Warning));
        TextBlock because = MutedText.Caption(" · " + why);
        because.VerticalAlignment = VerticalAlignment.Center;
        because.TextTrimming = TextTrimming.CharacterEllipsis;
        Button act = new() { Classes = { StyleClasses.Primary }, Content = words, VerticalAlignment = VerticalAlignment.Center };
        int id = issue.Id;
        act.Click += (_, _) =>
        {
            if (step == NextStep.None)
            {
                IssueRequested?.Invoke(this, id);
            }
            else
            {
                StepRequested?.Invoke(this, (id, step));
            }
        };
        DockPanel.SetDock(dot, Dock.Left);
        DockPanel.SetDock(act, Dock.Right);
        DockPanel.SetDock(what, Dock.Left);
        return new Border { Classes = { StyleClasses.Card, StyleClasses.Waits }, Child = new DockPanel { Children = { dot, act, what, because } } };
    }

    /// <summary>The columns' heading: Task, the five steps, Now.</summary>
    private static Grid Heading()
    {
        Grid grid = Columns();
        string[] words = ["Task", .. IssueStages.All, "Now"];
        for (int i = 0; i < words.Length; i++)
        {
            TextBlock heading = ListRow.Heading();
            heading.Text = words[i];
            heading.HorizontalAlignment = i is > 0 and < 6 ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            Grid.SetColumn(heading, i);
            grid.Children.Add(heading);
        }
        grid.Margin = new Thickness(Gaps.Group, 0, Gaps.Group, Gaps.Normal);
        return grid;
    }

    private static Grid Columns() => new()
    {
        ColumnDefinitions =
        {
            new ColumnDefinition(1.6, GridUnitType.Star),
            new ColumnDefinition(StepWidth, GridUnitType.Pixel), new ColumnDefinition(StepWidth, GridUnitType.Pixel), new ColumnDefinition(StepWidth, GridUnitType.Pixel),
            new ColumnDefinition(StepWidth, GridUnitType.Pixel), new ColumnDefinition(StepWidth, GridUnitType.Pixel),
            new ColumnDefinition(1.2, GridUnitType.Star),
        },
    };

    /// <summary>Issues the person dropped from the page: one, or every landed one.</summary>
    public event EventHandler<IReadOnlyList<int>>? DropRequested;

    /// <summary>A task's row: its title, a bar a step, and what happens now; a click opens its session.</summary>
    private Button Row(IssueBoard board, Issue issue, string? now)
    {
        Grid grid = Columns();
        TextBlock named = new() { Text = $"#{issue.Id} {issue.Title}", TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(named);
        IssueStage? at = IssueStages.Of(issue.State);
        bool forPerson = BoardColumns.WaitsForPerson(board, issue);
        for (int i = 0; i < IssueStages.All.Count; i++)
        {
            bool done = at is { } s && (i < s.At || s.Finished);
            bool current = at is { } n && i == n.At && !n.Finished;
            Border bar = new() { Classes = { StyleClasses.StepBar }, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            bar.Classes.Set(StyleClasses.Done, done);
            bar.Classes.Set(StyleClasses.Now, current && !forPerson && (now is not null || issue.State is IssueState.Planning or IssueState.Testing or IssueState.Landing));
            bar.Classes.Set(StyleClasses.Waits, current && forPerson);
            Grid.SetColumn(bar, i + 1);
            grid.Children.Add(bar);
        }
        string said = NowOf(board, issue, now, forPerson);
        TextBlock words = new() { Classes = { StyleClasses.Caption }, Text = said, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (forPerson)
        {
            words.Bind(TextBlock.ForegroundProperty, words.GetResourceObservable(TokenKeys.Warning));
        }
        Grid.SetColumn(words, 6);
        grid.Children.Add(words);
        Button row = new() { Classes = { StyleClasses.NavRow }, Content = grid, MinHeight = ListRow.Height + Gaps.Group };
        ToolTip.SetTip(row, $"#{issue.Id} {issue.Title} · {said}");
        int id = issue.Id;
        row.Click += (_, _) => IssueRequested?.Invoke(this, id);
        row.ContextMenu = new ContextMenu { ItemsSource = new Control[] { ListMenus.Remove("Drop", () => DropRequested?.Invoke(this, [id])) } };
        return row;
    }

    /// <summary>What happens on a task now, in a few words.</summary>
    private static string NowOf(IssueBoard board, Issue issue, string? now, bool forPerson)
    {
        IReadOnlyList<int> waits = Dispatch.WaitsOn(board, issue);
        return issue switch
        {
            _ when Dispatch.Needs(issue) => "Stopped: needs you",
            _ when forPerson && issue.State == IssueState.PlanWaiting => "Plan waits for your approval",
            _ when forPerson => "Waits for your Land",
            _ when now is not null => now,
            { State: IssueState.Landed } => issue.LandedAs is { } hash ? $"Landed as {hash[..Math.Min(7, hash.Length)]}" : "Landed",
            { State: IssueState.Building or IssueState.ChangesRequested } when waits.Count > 0 => $"Queued · after {string.Join(", ", waits.Select(w => $"#{w}"))}",
            { State: IssueState.Building } => "Queued · next free agent",
            { State: IssueState.ChangesRequested } => "Sent back · next free agent",
            { State: IssueState.PlanWaiting or IssueState.ReviewWaiting } => "The orchestrator reviews it next",
            { State: IssueState.Backlog } when waits.Count > 0 => $"In the backlog · after {string.Join(", ", waits.Select(w => $"#{w}"))}",
            _ => IssueStates.WordOf(issue.State),
        };
    }

    /// <summary>The order rows stand in: what needs the person, what agents work on, what is queued, the backlog, landed.</summary>
    private static int Rank(IssueBoard board, Issue issue, Func<int, string?> doing) =>
        BoardColumns.WaitsForPerson(board, issue) ? 0
        : doing(issue.Id) is not null ? 1
        : issue.State is IssueState.Building or IssueState.ChangesRequested ? 2
        : issue.State == IssueState.Landed ? 4
        : 3;
}
