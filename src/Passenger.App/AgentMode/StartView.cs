using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Passenger.AgentMode.Issues;
using Passenger.Core;

namespace Passenger.App.AgentMode;

/// <summary>Agent mode's Home, where it opens: one question, "What are we working on today?" (on a folder with nothing yet,
/// "What should we build in …?"), a line of where the milestone stands, and one box for the orchestrator with what helps
/// write it (@ a file, Attach a spec), the milestone, the level and the agents; under it the recent work as cards (what
/// needs the person first, then what agents work on, then what landed), and ways to start. What is sent goes to the
/// orchestrator's conversation; a card opens its issue.</summary>
public sealed class StartView : ScrollViewer
{
    /// <summary>The widest the page's words run.</summary>
    public const double Breadth = 760;

    /// <summary>What a suggestion puts in the box.</summary>
    public static IReadOnlyList<string> Suggestions { get; } = ["Fix the failing tests", "Add a feature from a spec", "Pay down the TODO list"];

    /// <summary>How many recent issues show as cards before "+N more".</summary>
    public const int RecentShown = 3;

    private readonly TextBlock question = new() { Classes = { StyleClasses.HeroTitle }, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock status = MutedText.Wrapped("");
    private readonly TextBlock limit = new() { TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button agents = new() { Classes = { StyleClasses.Pill }, Content = "Claude Code" };
    private readonly Button milestoneWords = new() { Classes = { StyleClasses.Pill } };
    private readonly TextBlock recentHeading = ListRow.Heading();
    private readonly WrapPanel recent = new() { Orientation = Orientation.Horizontal, ItemSpacing = Gaps.Normal, LineSpacing = Gaps.Normal };
    private readonly WrapPanel ways = new() { Orientation = Orientation.Horizontal, ItemSpacing = Gaps.Normal, LineSpacing = Gaps.Normal };
    private readonly TextBlock startHeading = ListRow.Heading();
    private readonly Grid steps = new() { ColumnDefinitions = new ColumnDefinitions("*,*,*"), ColumnSpacing = Gaps.Group };

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    public StartView()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Editor_Background));
        Box.Classes.Add(StyleClasses.Bare);
        Box.PlaceholderText = "Describe what to build or fix. The orchestrator files the issues and hands them out…";
        Box.AcceptsReturn = true;
        Box.TextWrapping = TextWrapping.Wrap;
        Box.MinHeight = ListRow.Height * 4;
        Box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
            {
                e.Handled = true;
                Send();
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        SendButton.Classes.Add(StyleClasses.Primary);
        SendButton.Content = new RowIcon { DataKey = IconKeys.ArrowUp, ForegroundKey = TokenKeys.AccentText };
        ToolTip.SetTip(SendButton, "Send to the orchestrator (Enter)");
        SendButton.Click += (_, _) => Send();
        FileButton.Click += (_, _) =>
        {
            Box.Text = (Box.Text ?? "") + "@";
            Box.CaretIndex = Box.Text.Length;
            Box.Focus();
        };
        SpecButton.Click += (_, _) => IdeErrors.Observe(AttachSpecAsync());
        StackPanel ends = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { agents, SendButton } };
        foreach (Button chip in (ReadOnlySpan<Button>)[milestoneWords, agents])
        {
            chip.VerticalAlignment = VerticalAlignment.Center;
            chip.Click += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);
        }
        DockPanel.SetDock(ends, Dock.Right);
        StackPanel helps = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { FileButton, SpecButton } };
        DockPanel foot = new() { Children = { ends, helps } };
        Border card = new() { Classes = { StyleClasses.Card }, Child = new StackPanel { Spacing = Gaps.Normal, Children = { Box, foot } } };
        milestoneWords.IsVisible = false;
        Switches.Margin = new Thickness(Gaps.Small, 0);
        limit.Bind(TextBlock.ForegroundProperty, limit.GetResourceObservable(TokenKeys.Error));
        recentHeading.Text = "Recent work";
        startHeading.Text = "Start from";
        Button all = new() { Classes = { StyleClasses.Link }, Content = "see all on the board ↗", VerticalAlignment = VerticalAlignment.Center };
        all.Click += (_, _) => AllRequested?.Invoke(this, EventArgs.Empty);
        recentRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { recentHeading, all } };
        Content = new StackPanel
        {
            MaxWidth = Breadth,
            Spacing = Gaps.Page,
            Margin = new Thickness(Gaps.Screen, TopRoom, Gaps.Screen, Gaps.Screen),
            VerticalAlignment = VerticalAlignment.Top,
            Children =
            {
                new StackPanel { Spacing = Gaps.Normal, Children = { question, status, limit } },
                new StackPanel { Spacing = Gaps.Normal, Children = { card, Switches } },
                new StackPanel { Spacing = Gaps.Normal, Children = { recentRow, recent } },
                new StackPanel { Spacing = Gaps.Normal, Children = { startHeading, steps } },
            },
        };
    }

    public TextBox Box { get; } = new() { Name = "WhatToBuild" };

    /// <summary>Ask me before building, ask me before landing: the project's level, in the box.</summary>
    public ApprovalSwitches Switches { get; } = new();

    public Button SendButton { get; } = new() { Name = "SendToOrchestrator" };

    /// <summary>The room above the question, as Replit leaves it: the page begins a third of the way down.</summary>
    public const double TopRoom = 140;

    private StackPanel? recentRow;

    /// <summary>Puts an @ in the box, as a file is named to the orchestrator.</summary>
    public Button FileButton { get; } = new() { Content = "@ a file", Classes = { StyleClasses.Pill } };

    /// <summary>Names a spec file the person picks, for the orchestrator to read.</summary>
    public Button SpecButton { get; } = new() { Content = "Attach a spec", Classes = { StyleClasses.Pill } };

    /// <summary>The person's words, to the orchestrator.</summary>
    public event EventHandler<string>? Asked;

    /// <summary>Names the folder in the question.</summary>
    /// <summary>Says Claude's usage limit is reached (null once it is not), in the error's colour under the question.</summary>
    public void ShowLimit(string? words)
    {
        limit.Text = words is null ? "" : $"Claude Code: {words}. Agents wait until it resets.";
        limit.IsVisible = words is not null;
    }

    /// <summary>An issue's card clicked.</summary>
    public event EventHandler<int>? IssueRequested;

    /// <summary>A chip of the box clicked (its milestone, level or agents): the agents' switches.</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>"+N more" clicked: the board, with every issue.</summary>
    public event EventHandler? AllRequested;

    private string? shownKey;

    /// <summary>Shows the home as the board reads now: on a folder with no issue, the first question and how agent mode goes;
    /// else where the milestone stands, its recent work and ways to start. <paramref name="doing"/> says what an agent does
    /// on an issue (null for none).</summary>
    public void Show(string folderName, IssueBoard board, string? milestone, Func<int, string?> doing)
    {
        // Drawn again only where an issue or an agent's words on one moved.
        string key = $"{folderName}|{milestone}|" + string.Join(';', board.Issues.Select(i => $"{i.Value.Id}:{i.Value.State}:{i.Value.Title}:{doing(i.Value.Id)}"));
        if (key == shownKey)
        {
            return;
        }
        shownKey = key;
        bool fresh = board.Issues.Count == 0;
        question.Text = fresh ? $"What should we build in {folderName}?" : "What are we working on today?";
        MilestoneProgress progress = BoardColumns.Progress(board, milestone);
        string? landed = board.Issues.Select(i => i.Value).Where(i => i.State == IssueState.Landed)
            .Select(i => (Issue: i, When: IssueFile.HistoryOf(i).LastOrDefault() ?? "")).OrderByDescending(l => l.When, StringComparer.Ordinal).FirstOrDefault().Issue is { } last
            ? $" The last to land was #{last.Id} {last.Title}."
            : "";
        status.Text = fresh
            ? "Tell the orchestrator what you want. It asks what it needs, then proposes the first milestone's issues for you to add."
            : $"Milestone {milestone ?? "(none)"} is {progress.Landed} of {Plural.Of(progress.All, "issue")} landed, {progress.Working} under way.{landed}";
        milestoneWords.Content = milestone is null ? "" : $"Milestone {milestone}";
        milestoneWords.IsVisible = false;

        ShowRecent(board, doing);
        ShowWays(fresh);
    }

    /// <summary>The issues worth a look first: those that need the person, then those agents work on, then the latest landed.</summary>
    private void ShowRecent(IssueBoard board, Func<int, string?> doing)
    {
        recent.Children.Clear();
        List<(Issue Issue, int Rank, string Said)> ranked = [];
        foreach (Issue issue in board.Issues.Select(i => i.Value).Where(i => i.State != IssueState.Dropped))
        {
            string when = IssueFile.HistoryOf(issue).LastOrDefault() is { } line && line.IndexOf(" · ", StringComparison.Ordinal) is > 0 and var dot ? line[..dot] : "";
            (int rank, string said) = BoardColumns.WaitsForPerson(board, issue) ? (0, "Needs you")
                : doing(issue.Id) is { } now ? (1, now)
                : issue.State == IssueState.Landed ? (3, when.Length > 0 ? $"Landed · {when}" : "Landed")
                : (2, BoardColumns.TagOf(board, issue) ?? IssueStates.WordOf(issue.State));
            ranked.Add((issue, rank, said));
        }
        List<(Issue Issue, int Rank, string Said)> ordered = [.. ranked.OrderBy(r => r.Rank).ThenByDescending(r => r.Issue.Id)];
        recentHeading.IsVisible = ordered.Count > 0;
        if (recentRow is not null)
        {
            recentRow.IsVisible = ordered.Count > 0;
        }
        foreach ((Issue issue, int rank, string said) in ordered.Take(RecentShown))
        {
            TextBlock title = new() { Classes = { StyleClasses.Strong }, Text = $"#{issue.Id} {issue.Title}", TextTrimming = TextTrimming.CharacterEllipsis };
            Border dot = new() { Classes = { StyleClasses.Stage }, VerticalAlignment = VerticalAlignment.Center };
            dot.Classes.Set(StyleClasses.Waits, rank == 0);
            dot.Classes.Set(StyleClasses.Now, rank == 1);
            dot.Classes.Set(StyleClasses.Done, rank == 3);
            TextBlock where = new() { Classes = { StyleClasses.Caption }, Text = said, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Button open = new()
            {
                Classes = { StyleClasses.Tile },
                Width = CardWidth,
                Content = new StackPanel { Spacing = Gaps.Normal, Children = { title, new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { dot, where } } } },
            };
            ToolTip.SetTip(open, issue.Title);
            int id = issue.Id;
            open.Click += (_, _) => IssueRequested?.Invoke(this, id);
            recent.Children.Add(open);
        }
        if (ordered.Count > RecentShown)
        {
            Button more = new() { Classes = { StyleClasses.Tile }, Content = $"+{ordered.Count - RecentShown} more", VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
            more.Click += (_, _) => AllRequested?.Invoke(this, EventArgs.Empty);
            recent.Children.Add(more);
        }
    }

    /// <summary>How wide a recent issue's card stands.</summary>
    public const double CardWidth = 216;

    /// <summary>Ways to start: on a folder with nothing yet a few to begin with and how agent mode goes; else work to start
    /// from, each putting its words in the box.</summary>
    private void ShowWays(bool fresh)
    {
        ways.Children.Clear();
        // The steps below say how to begin; suggestion pills would only crowd the box.
        ways.IsVisible = false;
        steps.Children.Clear();
        // Only a folder with nothing yet says how it goes; there are no ways to start once work is under way.
        steps.IsVisible = fresh;
        startHeading.IsVisible = fresh;
        if (!fresh)
        {
            return;
        }
        startHeading.Text = "How it goes";
        (string Title, string Words)[] three = fresh
            ?
            [
                ("You and the orchestrator plan", "A milestone of issues, in order."),
                ("Agents work in parallel", "Each issue in its own worktree, tested."),
                ("The orchestrator reviews and lands", "At Auto you hear only what needs you."),
            ]
            :
            [
                ("Plan the next milestone", "The orchestrator proposes its issues in order."),
                ("Fix a bug", "Describe it; an agent finds it, fixes it and tests it."),
                ("Cover it with tests", "Agents add tests where the code has none."),
            ];
        for (int i = 0; i < three.Length; i++)
        {
            Border badge = new() { Classes = { StyleClasses.StepBadge }, Child = new TextBlock { Classes = { StyleClasses.Caption, StyleClasses.Strong }, Text = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) } };
            StackPanel words = new() { Spacing = Gaps.Hair, Children = { new TextBlock { Classes = { StyleClasses.Strong }, Text = three[i].Title, TextWrapping = TextWrapping.Wrap }, MutedText.CaptionWrapped(three[i].Words) } };
            DockPanel.SetDock(badge, Dock.Left);
            badge.Margin = new Thickness(0, 0, Gaps.Normal, 0);
            Control step = new DockPanel { Children = { badge, words } };
            if (!fresh)
            {
                string title = three[i].Title;
                Button start = new() { Classes = { StyleClasses.Tile }, Content = step, HorizontalAlignment = HorizontalAlignment.Stretch };
                start.Click += (_, _) => Fill(title + ": ");
                step = start;
            }
            Grid.SetColumn(step, i);
            steps.Children.Add(step);
        }
    }

    private void Fill(string words)
    {
        Box.Text = words;
        Box.CaretIndex = words.Length;
        Box.Focus();
    }

    /// <summary>Names the agents who will plan it (Claude Code, or the stand-ins).</summary>
    public void ShowAgents(string words) => agents.Content = words;

    private async Task AttachSpecAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }
        IReadOnlyList<IStorageFile> picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Attach a spec", AllowMultiple = false });
        if (picked is [var file] && file.TryGetLocalPath() is { } path)
        {
            string had = (Box.Text ?? "").TrimEnd();
            Box.Text = (had.Length == 0 ? "" : had + "\n\n") + $"Read the spec in {path}.";
            Box.CaretIndex = Box.Text.Length;
            Box.Focus();
        }
    }

    private void Send()
    {
        if ((Box.Text ?? "").Trim() is { Length: > 0 } words)
        {
            Box.Text = "";
            Asked?.Invoke(this, words);
        }
    }
}
