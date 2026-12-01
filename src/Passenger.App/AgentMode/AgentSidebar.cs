using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.AgentMode.Gates;
using Passenger.AgentMode.Issues;

namespace Passenger.App.AgentMode;

/// <summary>Agent mode's left side, on every view and as wide as the person drags it: New task; the views (Home,
/// Orchestrator, Board) as a list's rows, the view shown chosen; the milestone, chosen here, and its tasks, each with its
/// state (<see cref="IssueList"/>); and at its foot the agents in a few words, which opens their switches above it.</summary>
public sealed class AgentSidebar : DockPanel
{
    private readonly TextBlock agents = new() { Classes = { StyleClasses.Caption }, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock autoplan = new() { Classes = { StyleClasses.Caption, StyleClasses.Muted }, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock usage = new() { Classes = { StyleClasses.Caption }, TextWrapping = TextWrapping.Wrap };
    private readonly RowIcon gear = new() { DataKey = IconKeys.Settings, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };

    public AgentSidebar(IssueList issues, Control milestones)
    {
        Issues = issues;
        milestones.Margin = new Thickness(Gaps.Normal, 0, Gaps.Normal, Gaps.Small);
        milestones.HorizontalAlignment = HorizontalAlignment.Stretch;
        milestones.IsVisible = false;
        MilestoneHeading.Margin = new Thickness(Gaps.Group, Gaps.Group, Gaps.Normal, Gaps.Small);
        MilestoneHeading.Click += (_, _) => milestones.IsVisible = !milestones.IsVisible;
        StackPanel milestone = new() { Children = { MilestoneHeading, milestones } };
        NewIssueButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        NewIssueButton.Margin = new Thickness(Gaps.Normal, Gaps.Normal, Gaps.Normal, Gaps.Small);
        RowIcon plus = new() { DataKey = IconKeys.Add, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        NewIssueButton.Classes.Add(StyleClasses.NavRow);
        NewIssueButton.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { plus, newIssueWords } };
        foreach ((WorkspaceView view, string words, string icon) in (ReadOnlySpan<(WorkspaceView, string, string)>)[
            (WorkspaceView.Home, "Home", IconKeys.Explorer), (WorkspaceView.Orchestrator, "Progress", IconKeys.Hierarchy), (WorkspaceView.Board, "Board", IconKeys.Structure)])
        {
            RowIcon glyph = new() { DataKey = icon, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
            TextBlock named = new() { Text = words, VerticalAlignment = VerticalAlignment.Center };
            TextBlock detail = ListRow.DetailText();
            Border mark = new() { Classes = { StyleClasses.NavMark }, IsVisible = false };
            DockPanel.SetDock(mark, Dock.Left);
            DockPanel.SetDock(glyph, Dock.Left);
            DockPanel.SetDock(detail, Dock.Right);
            mark.Margin = new Thickness(0, Gaps.Small, Gaps.Normal, Gaps.Small);
            Button row = new() { Name = "Side" + view, Classes = { StyleClasses.NavRow }, Content = new DockPanel { Children = { mark, glyph, detail, named } } };
            row.Click += (_, _) => ViewRequested?.Invoke(this, view);
            rows[view] = (row, mark, detail);
            Views.Children.Add(row);
        }
        Button status = new()
        {
            Classes = { StyleClasses.Tile },
            Margin = new Thickness(Gaps.Normal, Gaps.Normal, Gaps.Normal, Gaps.Group),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = new DockPanel { Children = { gear, new StackPanel { Spacing = Gaps.Hair, Children = { agents, usage, autoplan } } } },
        };
        status.Name = "AgentsCard";
        ToolTip.SetTip(status, "The agents' settings: account and usage, models, how many at once, Autoplan, Pause All");
        status.Click += (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty);
        AgentsCard = status;
        SignInButton.Classes.Add(StyleClasses.Primary);
        SignInButton.Margin = new Thickness(Gaps.Normal, 0);
        SignInButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        SignInButton.IsVisible = false;
        SignInButton.Click += (_, _) => SignInRequested?.Invoke(this, EventArgs.Empty);
        StackPanel foot = new() { Children = { SignInButton, status } };
        DockPanel.SetDock(NewIssueButton, Dock.Top);
        DockPanel.SetDock(Views, Dock.Top);
        DockPanel.SetDock(milestone, Dock.Top);
        DockPanel.SetDock(foot, Dock.Bottom);
        Children.Add(NewIssueButton);
        Children.Add(Views);
        Children.Add(milestone);
        Children.Add(foot);
        Children.Add(issues);
        Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Frame));
    }

    /// <summary>The milestone shown, as a heading ("MILESTONE 0.1 ▾") that opens its choice.</summary>
    public Button MilestoneHeading { get; } = new() { Name = "MilestoneHeading", Classes = { StyleClasses.Link } };

    /// <summary>New Issue…, which the window binds to its action.</summary>
    public Button NewIssueButton { get; } = new() { Name = "SideNewIssue" };

    /// <summary>The views, a row each.</summary>
    public StackPanel Views { get; } = new() { Spacing = Gaps.Hair, Margin = new Thickness(Gaps.Normal, 0) };

    private readonly Dictionary<WorkspaceView, (Button Row, Border Mark, TextBlock Detail)> rows = [];
    private readonly TextBlock newIssueWords = new() { VerticalAlignment = VerticalAlignment.Center };

    /// <summary>The words of New Issue's row, as the window's action names it.</summary>
    public string NewIssueWords
    {
        get => newIssueWords.Text ?? "";
        set => newIssueWords.Text = value;
    }

    /// <summary>The milestone's issues by what they wait for.</summary>
    public IssueList Issues { get; }

    /// <summary>The agents in a few words at the side's foot, which opens their settings.</summary>
    public Button AgentsCard { get; }

    public event EventHandler<WorkspaceView>? ViewRequested;

    /// <summary>The agents' switches asked for.</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>Sign in, over the agents' card while Claude Code is signed out, so it shows from every view.</summary>
    public Button SignInButton { get; } = new() { Name = "SideSignIn", Content = "Sign in to Claude Code" };

    /// <summary>Sign in asked from the side.</summary>
    public event EventHandler? SignInRequested;

    /// <summary>Shows the views' rows, the one shown chosen (none for an issue's page), with how many run and wait.</summary>
    public void Show(WorkspaceView? shown, IssueBoard? board, int running, string? milestone = null)
    {
        int waiting = board is null ? 0 : BoardColumns.WaitingForPerson(board);
        MilestoneHeading.Content = $"MILESTONE {(milestone ?? "none").ToUpperInvariant()} ▾";
        foreach ((WorkspaceView view, (Button row, Border mark, TextBlock detail)) in rows)
        {
            row.Classes.Set(StyleClasses.Chosen, view == shown);
            mark.IsVisible = view == shown;
            detail.Text = view switch
            {
                WorkspaceView.Orchestrator when running > 0 => $"{running} running",
                WorkspaceView.Board when waiting > 0 => $"{waiting} need you",
                _ => null,
            };
        }
    }

    /// <summary>Shows the agents and the level in a few words.</summary>
    public void ShowAgents(AgentPool? pool, ControlLevel level, int queued)
    {
        DockPanel.SetDock(gear, Dock.Right);
        usage.Text = pool?.Usage ?? "";
        usage.IsVisible = usage.Text.Length > 0;
        usage.Bind(TextBlock.ForegroundProperty, usage.GetResourceObservable(pool?.LimitReached == true ? TokenKeys.Error : TokenKeys.TextMuted));
        string who = pool?.Kind == AgentKind.StandIn ? "Stand-ins" : "Claude Code";
        bool signing = pool is { Kind: AgentKind.ClaudeCode, SigningIn: true };
        bool signedOut = !signing && pool is { Kind: AgentKind.ClaudeCode, SignedIn: false };
        agents.Text = pool is null ? who : signing ? "Signing in…" : signedOut ? "Not signed in"
            : pool.Paused ? $"{who} · paused" : $"{who} · {pool.Busy} of {pool.Capacity} busy{(queued > 0 ? $" · {queued} queued" : "")}";
        agents.Bind(TextBlock.ForegroundProperty, agents.GetResourceObservable(signedOut ? TokenKeys.Warning : TokenKeys.Text));
        SignInButton.IsVisible = signedOut;
        if (signing || signedOut)
        {
            usage.Text = signing ? "Finish in the Terminal" : "Agents wait for you";
            usage.IsVisible = true;
        }
        autoplan.Text = $"Autoplan {(pool?.Autoplan == true ? "on" : "off")} · up to {pool?.Capacity ?? 3} at once · {ControlLevels.NameOf(level)}"
            + (pool?.Account is { } signedIn ? $" · {signedIn}" : "");
    }
}
