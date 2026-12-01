using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.AgentMode.Agents;
using Passenger.AgentMode.Issues;

namespace Passenger.App.AgentMode;

/// <summary>The Work view, where the person follows the work: a tile per agent with its issue, where it stands and for how
/// long, its tests try by try, the files it wrote and what it does now or last reported; Up next, the issues handed out as
/// agents free up; and beside them what the orchestrator did, newest first, from every issue's History. A tile opens its
/// issue. Only work the orchestrator gave up on, or that the level leaves to the person, asks for them here.</summary>
public sealed class AgentsView : DockPanel
{
    /// <summary>How many files a tile names before "and N more".</summary>
    private const int FilesNamed = 4;

    /// <summary>How many of the orchestrator's lines the log shows.</summary>
    private const int LogLines = 40;

    private readonly WrapPanel tiles = new() { Orientation = Orientation.Horizontal, ItemSpacing = Gaps.Group, LineSpacing = Gaps.Group, Margin = new Thickness(Gaps.Group) };
    private readonly StackPanel upNext = new() { Spacing = Gaps.Small, Margin = new Thickness(Gaps.Group, 0, Gaps.Group, Gaps.Group) };
    private readonly StackPanel log = new() { Spacing = Gaps.Normal, Margin = new Thickness(Gaps.Group) };

    public AgentsView()
    {
        TextBlock logHeading = ListRow.Heading();
        logHeading.Text = "What the orchestrator did";
        logHeading.Margin = new Thickness(Gaps.Group, Gaps.Group, Gaps.Group, 0);
        DockPanel.SetDock(logHeading, Dock.Top);
        DockPanel side = new() { Children = { logHeading, new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = log } } };
        Border aside = new() { Classes = { StyleClasses.SideBar }, Width = SideWidth, Child = side };
        DockPanel.SetDock(aside, Dock.Right);
        Children.Add(aside);
        Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new StackPanel { Children = { tiles, upNext } } });
    }

    /// <summary>How wide the orchestrator's log stands.</summary>
    public const double SideWidth = 340;

    /// <summary>How wide a tile stands.</summary>
    public const double TileWidth = 340;

    /// <summary>An issue's page asked for.</summary>
    public event EventHandler<int>? OpenRequested;

    /// <summary>The person's answer to an agent's ask: a choice, Allow, or null for Deny or Skip.</summary>
    public event EventHandler<(AgentAsk Ask, string? Answer)>? AskAnswered;

    /// <summary>An issue's plan asked for, full width (where the level leaves plans to the person).</summary>
    public event EventHandler<int>? ReviewRequested;

    /// <summary>The tiles' words as drawn, a tile a line.</summary>
    public string Text => string.Join('\n', tiles.Children.OfType<Border>().Select(t => string.Join(" · ", ((StackPanel)t.Child!).Children.OfType<TextBlock>().Select(b => b.Text))));

    /// <summary>The log's lines as drawn, newest first.</summary>
    public string LogText => string.Join('\n', log.Children.OfType<TextBlock>().Select(b => b.Text));

    public void Show(IReadOnlyList<AgentSlot> slots, IssueBoard board, string? milestone, IReadOnlyList<int> delegated, IReadOnlyList<AgentAsk> asks)
    {
        tiles.Children.Clear();
        foreach (AgentSlot slot in slots)
        {
            tiles.Children.Add(Tile(slot, board, asks.FirstOrDefault(a => a.Agent == slot.Number)));
        }
        foreach (Issue stuck in board.Issues.Select(i => i.Value).Where(i => i.Milestone == milestone && Dispatch.Needs(i) && !slots.Any(s => s.Issue == i.Id)))
        {
            tiles.Children.Add(Stuck(stuck));
        }
        ShowUpNext(board, milestone, delegated, slots);
        ShowLog(board);
    }

    private Border Tile(AgentSlot slot, IssueBoard board, AgentAsk? ask)
    {
        int? shown = slot.Issue ?? slot.LeftWaiting;
        Issue? issue = shown is int id ? board.IssueOf(id)?.Value : null;
        bool waits = ask is not null || (slot.Issue is null && issue is not null && BoardColumns.WaitsForPerson(board, issue));
        StackPanel body = new() { Spacing = Gaps.Normal };
        TextBlock head = new() { Classes = { StyleClasses.Strong }, TextTrimming = TextTrimming.CharacterEllipsis, Text = issue is null ? $"Agent {slot.Number} · Free" : $"#{issue.Id} {issue.Title}" };
        body.Children.Add(head);
        if (issue is null)
        {
            body.Children.Add(MutedText.CaptionWrapped(slot.Issue is null ? "Takes the next issue the orchestrator hands out" : slot.Doing));
            return Framed(body, waits: false, open: null);
        }
        string where = ask is not null ? (ask.IsCommand ? $"Asks you: may it run {ask.Words}?" : $"Asks you: {ask.Words}")
            : waits ? "Waits for you"
            : slot.Issue is null ? BoardColumns.TagOf(board, issue) ?? IssueStates.WordOf(issue.State)
            : $"{slot.Doing}{(slot.For.Length > 0 ? " · " + slot.For : "")}";
        TextBlock state = new() { Classes = { StyleClasses.Caption }, Text = $"Agent {slot.Number} · {where}", TextWrapping = TextWrapping.Wrap };
        if (waits)
        {
            state.Bind(TextBlock.ForegroundProperty, state.GetResourceObservable(TokenKeys.Warning));
        }
        body.Children.Add(state);
        if (slot.Issue is not null && ask is null)
        {
            body.Children.Add(new ProgressBar { IsIndeterminate = true });
        }
        AddTests(body, issue);
        AddFiles(body, slot.Files);
        if (slot.Steps.LastOrDefault() is { } now && slot.Issue is not null)
        {
            body.Children.Add(MutedText.CaptionWrapped("Now: " + now));
        }
        else if (board.ReportOf(issue.Id) is { } report && ChangeReport.Of(report).Summary is { Length: > 0 } summary)
        {
            body.Children.Add(MutedText.CaptionWrapped("Report: " + summary));
        }
        if (ask is not null)
        {
            StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal };
            foreach ((string words, string? answer) in ask.Options)
            {
                Button button = new() { Content = words };
                button.Click += (_, _) => AskAnswered?.Invoke(this, (ask, answer));
                buttons.Children.Add(button);
            }
            body.Children.Add(buttons);
        }
        else if (waits && issue.State == IssueState.PlanWaiting)
        {
            Button review = new() { Content = "Review Plan", Classes = { StyleClasses.Primary }, HorizontalAlignment = HorizontalAlignment.Left };
            review.Click += (_, _) => ReviewRequested?.Invoke(this, issue.Id);
            body.Children.Add(review);
        }
        return Framed(body, waits, issue.Id);
    }

    /// <summary>An issue the orchestrator gave up on, no agent on it: why, for the person to answer on its page.</summary>
    private Border Stuck(Issue issue)
    {
        TextBlock state = new() { Classes = { StyleClasses.Caption }, Text = "The orchestrator stopped: needs you", TextWrapping = TextWrapping.Wrap };
        state.Bind(TextBlock.ForegroundProperty, state.GetResourceObservable(TokenKeys.Warning));
        StackPanel body = new() { Spacing = Gaps.Normal, Children = { new TextBlock { Classes = { StyleClasses.Strong }, Text = $"#{issue.Id} {issue.Title}", TextTrimming = TextTrimming.CharacterEllipsis }, state } };
        AddTests(body, issue);
        body.Children.Add(MutedText.CaptionWrapped(issue.Keys[IssueFile.NeedsKey] ?? ""));
        return Framed(body, waits: true, issue.Id);
    }

    /// <summary>Each try's tests as a bar of passed and failed, with the counts and the failing tests named.</summary>
    private static void AddTests(StackPanel body, Issue issue)
    {
        IReadOnlyList<(int Run, TestCounts Counts)> tries = TestCounts.OfHistory(IssueFile.HistoryOf(issue));
        if (tries.Count == 0)
        {
            return;
        }
        (int run, TestCounts counts) = tries[^1];
        TextBlock heading = ListRow.Heading();
        heading.Text = $"Tests · try {run}";
        Grid bar = new() { Height = Gaps.Normal, ColumnDefinitions = { new ColumnDefinition(Math.Max(counts.Passed, 0), GridUnitType.Star), new ColumnDefinition(Math.Max(counts.Failed, 0), GridUnitType.Star) } };
        Border passed = new() { Classes = { StyleClasses.LandedShare } };
        Border failed = new() { Classes = { StyleClasses.FailedShare } };
        Grid.SetColumn(failed, 1);
        bar.Children.Add(passed);
        bar.Children.Add(failed);
        body.Children.Add(heading);
        body.Children.Add(new Border { Classes = { StyleClasses.Track }, Child = bar });
        TextBlock said = MutedText.CaptionWrapped($"{counts.Passed} passed · {counts.Failed} failed" + (counts.Failing.Count > 0 ? " · " + string.Join(", ", counts.Failing) : ""));
        if (counts.Failed > 0)
        {
            said.Bind(TextBlock.ForegroundProperty, said.GetResourceObservable(TokenKeys.Error));
        }
        body.Children.Add(said);
    }

    /// <summary>The files written, by name, the first few, then how many more.</summary>
    private static void AddFiles(StackPanel body, IReadOnlyList<string> files)
    {
        if (files.Count == 0)
        {
            return;
        }
        TextBlock heading = ListRow.Heading();
        heading.Text = $"Files touched · {files.Count}";
        body.Children.Add(heading);
        foreach (string file in files.Take(FilesNamed))
        {
            body.Children.Add(new TextBlock { Classes = { StyleClasses.Caption }, Text = file, TextTrimming = TextTrimming.CharacterEllipsis });
        }
        if (files.Count > FilesNamed)
        {
            body.Children.Add(MutedText.Caption($"and {files.Count - FilesNamed} more"));
        }
    }

    private Border Framed(StackPanel body, bool waits, int? open)
    {
        Border tile = new() { Classes = { StyleClasses.Card }, Width = TileWidth, Child = body };
        tile.Classes.Set(StyleClasses.Waits, waits);
        if (open is int id)
        {
            Button page = new() { Content = "Open issue", HorizontalAlignment = HorizontalAlignment.Left };
            page.Click += (_, _) => OpenRequested?.Invoke(this, id);
            body.Children.Add(page);
        }
        return tile;
    }

    private void ShowUpNext(IssueBoard board, string? milestone, IReadOnlyList<int> delegated, IReadOnlyList<AgentSlot> slots)
    {
        upNext.Children.Clear();
        HashSet<int> busy = [.. slots.Select(s => s.Issue).OfType<int>()];
        List<BoardCard> backlog = [.. BoardColumns.Cards(board, milestone)[BoardColumn.Backlog].Where(c => !busy.Contains(c.Id))];
        TextBlock heading = ListRow.Heading();
        heading.Text = "Up next";
        upNext.Children.Add(heading);
        if (backlog.Count == 0)
        {
            upNext.Children.Add(MutedText.CaptionWrapped("Nothing waits in the backlog."));
            return;
        }
        string listed = string.Join(" · ", backlog.OrderBy(c => delegated.Contains(c.Id) ? delegated.ToList().IndexOf(c.Id) : int.MaxValue)
            .Select(c => $"#{c.Id} {c.Title}" + (c.WaitsOn is { } waits ? $" ({waits.ToLowerInvariant()})" : "")));
        upNext.Children.Add(MutedText.CaptionWrapped(listed));
        upNext.Children.Add(MutedText.CaptionWrapped("The orchestrator hands these out as agents free up (Autoplan), or as you Plan It."));
    }

    /// <summary>Every issue's History, newest first: what the orchestrator, the agents and the person decided.</summary>
    private void ShowLog(IssueBoard board)
    {
        log.Children.Clear();
        List<(string When, string Line)> lines = [];
        foreach (Issue issue in board.Issues.Select(i => i.Value))
        {
            foreach (string line in IssueFile.HistoryOf(issue))
            {
                int dot = line.IndexOf(" · ", StringComparison.Ordinal);
                string when = dot > 0 ? line[..dot] : "";
                string what = dot > 0 ? line[(dot + 3)..] : line;
                lines.Add((when, $"#{issue.Id} · {what}"));
            }
        }
        foreach ((string when, string line) in lines.OrderByDescending(l => l.When, StringComparer.Ordinal).Take(LogLines))
        {
            string time = when.Length >= 16 ? when[11..16] : when;
            log.Children.Add(new TextBlock { Classes = { StyleClasses.Caption }, Text = $"{time}  {line}", TextWrapping = TextWrapping.Wrap });
        }
        if (log.Children.Count == 0)
        {
            log.Children.Add(MutedText.CaptionWrapped("Nothing yet. What the orchestrator hands out, reviews and lands shows here."));
        }
    }
}
