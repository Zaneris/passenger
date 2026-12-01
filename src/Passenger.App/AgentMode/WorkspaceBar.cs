using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Acp;
using Passenger.AgentMode.Issues;
using Passenger.Core;

namespace Passenger.App.AgentMode;

/// <summary>What the person asks of Claude Code's account from Agent mode's settings.</summary>
public enum AccountAsk
{
    SignIn,
    SignOut,
    ShowTerminal,
    CancelSignIn,
}

/// <summary>The workspace's three views of a milestone's issues.</summary>
public enum WorkspaceView
{
    Home,
    List,
    Board,
    Agents,
    Orchestrator,
}

/// <summary>The agents' settings, a panel over the page opened from the side's agents card: a heading with how they
/// stand (running, paused, idle); Account (which agents, who is signed in, the usage window as a bar with when it resets);
/// Models (the orchestrator's, the agents'); Work (how many at once, Autoplan, the skills folded to one line); and Pause
/// or Resume All with Done at its foot. It keeps the milestone's progress track the side shows, too.</summary>
public sealed class WorkspaceBar : UserControl
{
    /// <summary>The widest the milestone's choice stands, so the bar keeps to one line.</summary>
    public const double MilestoneWidth = 200;

    /// <summary>How wide the progress track stands.</summary>
    public const double TrackWidth = 120;

    /// <summary>How wide the panel stands over the page.</summary>
    public const double PanelWidth = 440;

    /// <summary>How wide a model's choice stands at most.</summary>
    public const double ModelWidth = 210;

    /// <summary>How far used a usage window is said as nearly out.</summary>
    public const double NearlyOut = 0.8;

    private readonly ColumnDefinition landedShare = new(0, GridUnitType.Star);
    private readonly ColumnDefinition underWayShare = new(0, GridUnitType.Star);
    private readonly ColumnDefinition restShare = new(1, GridUnitType.Star);
    private readonly TextBlock progressWords = MutedText.Caption("");
    private readonly TextBlock state = new() { Classes = { StyleClasses.Strong }, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border statePill = new() { Classes = { StyleClasses.StatePill }, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock account = new() { Classes = { StyleClasses.Strong }, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock accountSub = MutedText.CaptionWrapped("");
    private readonly Border accountCard = new() { Classes = { StyleClasses.Card } };
    private readonly Border initials;
    private readonly TextBlock initialLetter;
    private readonly StackPanel accountActs = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal };
    private readonly StackPanel modelsPart;
    private readonly TextBlock usageName = new() { Classes = { StyleClasses.Caption } };
    private readonly TextBlock usageShare = new() { Classes = { StyleClasses.Caption, StyleClasses.Strong } };
    private readonly TextBlock usageResets = MutedText.Caption("");
    private readonly ColumnDefinition usedShare = new(0, GridUnitType.Star);
    private readonly ColumnDefinition leftShare = new(1, GridUnitType.Star);
    private readonly Border usedBar = new();
    private readonly TextBlock usageNote = MutedText.CaptionWrapped("");
    private readonly StackPanel usagePart = new() { Spacing = Gaps.Small };
    private readonly Button skillsFold = new() { Classes = { StyleClasses.Link }, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock skills = MutedText.CaptionWrapped("");
    private readonly TextBlock pauseNote = MutedText.CaptionWrapped("");
    private readonly List<string> modelValues = [];
    private bool showing;
    private bool skillsOpen;

    public WorkspaceBar(Control milestones)
    {
        Grid shares = new() { ColumnDefinitions = { landedShare, underWayShare, restShare } };
        Border landed = new() { Classes = { StyleClasses.LandedShare } };
        Border underWay = new() { Classes = { StyleClasses.UnderWayShare } };
        Grid.SetColumn(underWay, 1);
        shares.Children.Add(landed);
        shares.Children.Add(underWay);
        Track = new Border { Classes = { StyleClasses.Track }, Width = TrackWidth, VerticalAlignment = VerticalAlignment.Center, Child = shares };
        Views.Add(WorkspaceView.Agents, "Work");
        Views.Add(WorkspaceView.Board, "Board");
        Views.Add(WorkspaceView.List, "Issues");
        Views.Add(WorkspaceView.Orchestrator, "Orchestrator");
        Views.Choice = WorkspaceView.Agents;
        // The side bar chooses the view; the panel keeps the milestone's progress and the agents' switches.
        Views.IsVisible = false;
        milestones.VerticalAlignment = VerticalAlignment.Center;
        milestones.MaxWidth = MilestoneWidth;
        progressWords.VerticalAlignment = VerticalAlignment.Center;
        for (int agents = 1; agents <= AgentPool.MostAgents; agents++)
        {
            Capacity.Add(agents, agents.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        Kind.Add(AgentKind.ClaudeCode, "Claude Code");
        Kind.Add(AgentKind.StandIn, "Stand-ins");
        foreach (ComboBox box in (ReadOnlySpan<ComboBox>)[OrchestratorModel, AgentModel])
        {
            box.PlaceholderText = "Claude Code's default";
            box.MinWidth = ModelWidth;
            box.MaxWidth = ModelWidth;
            box.VerticalAlignment = VerticalAlignment.Center;
            box.SelectionChanged += (_, _) =>
            {
                if (!showing && box.SelectedIndex >= 0 && box.SelectedIndex < modelValues.Count)
                {
                    ModelPicked?.Invoke(this, (box == OrchestratorModel, modelValues[box.SelectedIndex]));
                }
            };
        }
        Autoplan.VerticalAlignment = VerticalAlignment.Center;
        Capacity.VerticalAlignment = VerticalAlignment.Center;
        Kind.VerticalAlignment = VerticalAlignment.Center;
        skillsFold.Click += (_, _) =>
        {
            skillsOpen = !skillsOpen;
            skills.IsVisible = skillsOpen;
            skillsFold.Content = SkillsWords();
        };
        skills.IsVisible = false;
        CloseButton.Click += (_, _) => IsVisible = false;
        DoneButton.Click += (_, _) => IsVisible = false;

        statePill.Child = state;
        TextBlock title = new() { Classes = { StyleClasses.Strong }, Text = "Agents", VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(CloseButton, Dock.Right);
        DockPanel.SetDock(statePill, Dock.Right);
        DockPanel heading = new() { Children = { CloseButton, statePill, title } };
        statePill.Margin = new Thickness(0, 0, Gaps.Normal, 0);

        usedBar.Bind(Border.BackgroundProperty, usedBar.GetResourceObservable(TokenKeys.Accent));
        Grid usageBar = new() { ColumnDefinitions = { usedShare, leftShare }, Children = { usedBar } };
        Border usageTrack = new() { Classes = { StyleClasses.Track }, Child = usageBar, HorizontalAlignment = HorizontalAlignment.Stretch };
        DockPanel.SetDock(usageResets, Dock.Right);
        DockPanel.SetDock(usageShare, Dock.Right);
        usageShare.Margin = new Thickness(Gaps.Normal, 0);
        usagePart.Children.AddRange([new DockPanel { Children = { usageResets, usageShare, usageName } }, usageTrack, usageNote]);
        // The account is a card of its own: who is in and Sign out, or, signed out or signing in, the one thing to do.
        initials = Tags.Initials(out initialLetter);
        initials.Margin = new Thickness(0, 0, Gaps.Normal, 0);
        SignOutButton.VerticalAlignment = VerticalAlignment.Center;
        SignOutButton.Margin = new Thickness(Gaps.Normal, 0, 0, 0);
        SignInButton.Classes.Add(StyleClasses.Primary);
        SignOutButton.Click += (_, _) => AccountAsked?.Invoke(this, AccountAsk.SignOut);
        SignInButton.Click += (_, _) => AccountAsked?.Invoke(this, AccountAsk.SignIn);
        ShowTerminalButton.Click += (_, _) => AccountAsked?.Invoke(this, AccountAsk.ShowTerminal);
        CancelSignInButton.Click += (_, _) => AccountAsked?.Invoke(this, AccountAsk.CancelSignIn);
        accountActs.Children.AddRange([SignInButton, ShowTerminalButton, CancelSignInButton]);
        DockPanel.SetDock(initials, Dock.Left);
        DockPanel.SetDock(SignOutButton, Dock.Right);
        StackPanel words = new() { Spacing = Gaps.Hair, VerticalAlignment = VerticalAlignment.Center, Children = { account, accountSub } };
        accountCard.Child = new StackPanel { Spacing = Gaps.Normal, Children = { new DockPanel { Children = { initials, SignOutButton, words } }, accountActs } };
        modelsPart = Section("Models",
            Row(Said("Orchestrator", "Splits the work, reviews plans and changes"), OrchestratorModel),
            Row(Said("Agents", "Plan, build and test each task"), AgentModel));

        StackPanel pauseFoot = new() { Spacing = Gaps.Small, Children = { pauseNote } };
        DockPanel.SetDock(PauseButton, Dock.Left);
        DockPanel.SetDock(DoneButton, Dock.Right);
        DoneButton.Classes.Add(StyleClasses.Primary);
        DoneButton.Content = "Done";
        pauseNote.Margin = new Thickness(Gaps.Normal, 0);
        pauseNote.VerticalAlignment = VerticalAlignment.Center;
        DockPanel foot = new() { Children = { PauseButton, DoneButton, pauseFoot } };

        StackPanel panel = new()
        {
            Spacing = Gaps.Group,
            Children =
            {
                heading,
                Section("Account", accountCard, Row(Said("Agents run on", "Claude Code, or stand-ins to try the flow"), Kind), usagePart),
                modelsPart,
                Section("Work",
                    Row(Said("Agents at once", "More is faster, and uses your limit faster"), Capacity),
                    Row(Said("Autoplan the backlog", "Free agents plan the next ready tasks by themselves"), Autoplan),
                    skillsFold, skills),
                foot,
            },
        };
        Content = new Border { Classes = { StyleClasses.Card }, Width = PanelWidth, Child = panel };
        IsVisible = false;
    }

    /// <summary>A section of the panel: its heading, then its rows.</summary>
    private static StackPanel Section(string heading, params Control[] rows)
    {
        TextBlock named = ListRow.Heading();
        named.Text = heading;
        StackPanel section = new() { Spacing = Gaps.Normal, Children = { named } };
        section.Children.AddRange(rows);
        return section;
    }

    /// <summary>A choice's words and what it does, on the left of its row.</summary>
    private static StackPanel Said(string words, string does) => new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        Children = { new TextBlock { Text = words }, MutedText.CaptionWrapped(does) },
    };

    /// <summary>A row: what it is on the left, its control on the right.</summary>
    private static DockPanel Row(Control what, Control control)
    {
        DockPanel.SetDock(control, Dock.Right);
        control.Margin = new Thickness(Gaps.Normal, 0, 0, 0);
        return new DockPanel { Children = { control, what } };
    }

    public Segments<WorkspaceView> Views { get; } = new() { Name = "Views" };

    /// <summary>How far the milestone has come, as a track the side shows under its name.</summary>
    public Border Track { get; }

    /// <summary>Sign out, on the account's card while Claude Code is signed in.</summary>
    public Button SignOutButton { get; } = new() { Name = "SignOut", Content = "Sign out" };

    /// <summary>Sign in to Claude Code, on the card while it is signed out.</summary>
    public Button SignInButton { get; } = new() { Name = "SignIn", Content = "Sign in to Claude Code" };

    /// <summary>Show the Terminal, where the sign-in runs, while it runs.</summary>
    public Button ShowTerminalButton { get; } = new() { Name = "ShowSignIn", Content = "Show the Terminal" };

    /// <summary>Cancel, which ends the sign-in, while it runs.</summary>
    public Button CancelSignInButton { get; } = new() { Name = "CancelSignIn", Content = "Cancel" };

    /// <summary>What the person asked of the account: sign in or out, the sign-in's Terminal, or the sign-in ended.</summary>
    public event EventHandler<AccountAsk>? AccountAsked;

    /// <summary>How faint the models stand while none can be chosen (signed out).</summary>
    private const double Unchoosable = 0.55;

    /// <summary>The orchestrator's model, as the adapter offers them.</summary>
    public ComboBox OrchestratorModel { get; } = new() { Name = "OrchestratorModel" };

    /// <summary>The building agents' model.</summary>
    public ComboBox AgentModel { get; } = new() { Name = "AgentModel" };

    /// <summary>A model picked: for the orchestrator (true) or the agents, and its value.</summary>
    public event EventHandler<(bool Orchestrator, string Model)>? ModelPicked;

    /// <summary>Opens or closes the panel.</summary>
    public void ShowSettings() => IsVisible = !IsVisible;

    /// <summary>The agents in a few words; kept for what still names it, the side's card opening the panel.</summary>
    public Button AgentsButton { get; } = new() { Name = "AgentSettings", VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Closes the panel, from its heading.</summary>
    public Button CloseButton { get; } = new() { Name = "AgentSettingsClose", Content = "✕", VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Closes the panel, from its foot.</summary>
    public Button DoneButton { get; } = new() { Name = "AgentSettingsDone", VerticalAlignment = VerticalAlignment.Center };

    /// <summary>Whether agents take the backlog's ready issues of themselves.</summary>
    public CheckBox Autoplan { get; } = new() { Name = "Autoplan" };

    /// <summary>Which agents work: Claude Code's, or stand-ins to try the flow with no account.</summary>
    public Segments<AgentKind> Kind { get; } = new() { Name = "AgentKind" };

    /// <summary>How many agents work at once.</summary>
    public Segments<int> Capacity { get; } = new() { Name = "Capacity" };

    /// <summary>Pause All, or Resume All while paused, which the window binds to its actions.</summary>
    public Button PauseButton { get; } = new() { Name = "PauseAgents", VerticalAlignment = VerticalAlignment.Center };

    /// <summary>New Issue…, which the window binds to its action.</summary>
    public Button NewIssueButton { get; } = new() { Name = "NewIssue", VerticalAlignment = VerticalAlignment.Center };

    /// <summary>What the progress says, as drawn.</summary>
    public string ProgressSaid => progressWords.Text ?? "";

    /// <summary>The state the heading says, as drawn: Running, Paused or Idle.</summary>
    public string StateSaid => state.Text ?? "";

    /// <summary>Shows how far the milestone shown has come.</summary>
    public void ShowProgress(MilestoneProgress shown)
    {
        landedShare.Width = new GridLength(shown.Landed, GridUnitType.Star);
        underWayShare.Width = new GridLength(shown.Working, GridUnitType.Star);
        restShare.Width = new GridLength(Math.Max(0, shown.All - shown.Landed - shown.Working) + (shown.All == 0 ? 1 : 0), GridUnitType.Star);
        progressWords.Text = shown.All == 0 ? "No issues yet" : $"{shown.Landed} of {Plural.Of(shown.All, "issue")} landed · {shown.Working} under way";
    }

    private int skillCount;

    private string SkillsWords() => $"{(skillsOpen ? "▾" : "▸")} {Plural.Of(skillCount, "skill and command", "skills and commands")} the agents can use";

    /// <summary>Shows the agents as the pool has them.</summary>
    public void ShowAgents(AgentPool? pool)
    {
        Autoplan.IsChecked = pool?.Autoplan ?? false;
        Kind.Choice = pool?.Kind ?? AgentKind.ClaudeCode;
        Capacity.Choice = pool?.Capacity ?? 3;
        bool standIn = (pool?.Kind ?? AgentKind.ClaudeCode) == AgentKind.StandIn;
        bool signing = !standIn && pool is { SigningIn: true };
        bool signedOut = !standIn && !signing && pool is { SignedIn: false };
        bool signedIn = !standIn && !signing && pool is { SignedIn: true };
        state.Text = pool is null ? "Idle" : signing ? "Signing in" : signedOut ? "Waiting · not signed in" : pool.Paused ? "Paused"
            : pool.Busy > 0 ? $"Running · {pool.Busy} of {pool.Capacity} busy" : "Idle";
        statePill.Classes.Set(StyleClasses.Waits, pool?.Paused == true || signedOut);
        statePill.Classes.Set(StyleClasses.Now, signing || pool is { Paused: false, Busy: > 0 } && !signedOut);
        ShowAccount(pool, standIn, signing, signedOut, signedIn);
        pauseNote.Text = pool?.Paused == true ? "Paused: no agent works until you resume." : "Stops them now; Resume picks up where each was.";
        modelsPart.Opacity = signedOut ? Unchoosable : 1;
        ShowUsage(pool?.UsageNow, pool?.LimitReached == true, standIn);
        skillCount = pool?.Skills.Count ?? 0;
        skillsFold.IsVisible = skillCount > 0;
        skillsFold.Content = SkillsWords();
        skills.Text = pool is null ? "" : string.Join(", ", pool.Skills);
        skills.IsVisible = skillsOpen && skillCount > 0;
        showing = true;
        modelValues.Clear();
        modelValues.AddRange(pool?.Models.Select(m => m.Value) ?? []);
        List<string> names = [.. pool?.Models.Select(m => m.Name) ?? []];
        foreach ((ComboBox box, string? chosen) in (ReadOnlySpan<(ComboBox, string?)>)[(OrchestratorModel, pool?.OrchestratorModel), (AgentModel, pool?.AgentModel)])
        {
            if (box.ItemsSource is not List<string> had || !had.SequenceEqual(names))
            {
                box.ItemsSource = names;
            }
            // Nothing chosen shows the model Claude Code uses then, by its name, so the person sees what runs.
            box.SelectedIndex = modelValues.IndexOf(chosen ?? pool?.DefaultModel ?? "");
            box.IsEnabled = names.Count > 0;
            box.PlaceholderText = names.Count == 0 && signedOut ? "Sign in first"
                : names.Count == 0 && pool is { Asking: true } ? "Asking Claude Code…"
                : "Claude Code's default";
            ToolTip.SetTip(box, names.Count > 0 ? null
                : pool is { SignedIn: false } ? "Sign in, and Claude Code lists its models"
                : "The models are listed once Claude Code answers");
        }
        showing = false;
    }

    /// <summary>The account's card: signed in, who and Sign out; signed out, in the warning's frame with Sign in to Claude
    /// Code; signing in, in the accent's with Show the Terminal and Cancel; stand-ins, what they are.</summary>
    private void ShowAccount(AgentPool? pool, bool standIn, bool signing, bool signedOut, bool signedIn)
    {
        accountCard.Classes.Set(StyleClasses.Waits, signedOut);
        accountCard.Classes.Set(StyleClasses.Now, signing);
        initials.IsVisible = signedIn;
        initialLetter.Text = pool?.Account is { Length: > 0 } named ? named[..1].ToUpperInvariant() : "C";
        account.Text = standIn ? "Stand-in agents"
            : signing ? "Finish signing in"
            : signedOut ? "Not signed in to Claude Code"
            : pool?.Account ?? "Claude Code";
        accountSub.Text = standIn ? "They answer in a set way, to try the flow with no account"
            : signing ? "Claude Code's sign-in runs in the Terminal and opens your browser. Follow its steps; this card turns green once you are in."
            : signedOut ? "Agents wait. Sign in, and each picks up where it stopped."
            : signedIn ? "● Signed in · Claude Code" + (pool?.Plan is { } plan ? " · " + plan : "")
            : pool is { Asking: true } ? "Asking Claude Code who is signed in…"
            : "Told once Claude Code answers";
        account.Bind(TextBlock.ForegroundProperty, account.GetResourceObservable(signedOut ? TokenKeys.Warning : TokenKeys.Text));
        accountSub.Bind(TextBlock.ForegroundProperty, accountSub.GetResourceObservable(signedIn ? TokenKeys.Test_Passed : TokenKeys.TextMuted));
        SignOutButton.IsVisible = signedIn;
        SignOutButton.IsEnabled = pool is { Asking: false };
        ToolTip.SetTip(SignOutButton, "Stops the agents working now; they go on once you sign in again");
        accountActs.IsVisible = signedOut || signing;
        SignInButton.IsVisible = signedOut;
        SignInButton.IsEnabled = pool is { Asking: false };
        ShowTerminalButton.IsVisible = signing;
        CancelSignInButton.IsVisible = signing;
    }

    /// <summary>The usage window nearest its limit as a bar, amber once nearly out, with when it resets and what then happens.</summary>
    private void ShowUsage(UsageWindow? window, bool reached, bool standIn)
    {
        usagePart.IsVisible = !standIn;
        if (window is null)
        {
            usageName.Text = "Usage";
            usageShare.Text = "";
            usageResets.Text = "";
            usedShare.Width = new GridLength(0, GridUnitType.Star);
            leftShare.Width = new GridLength(1, GridUnitType.Star);
            usageNote.Text = "Told once an agent starts.";
            return;
        }
        double used = Math.Clamp(window.Used, 0, 1);
        bool nearly = used >= NearlyOut;
        string at = window.Resets is { } when ? when.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture) : "";
        usageName.Text = AgentPool.WindowName(window.Name);
        usageShare.Text = $"{(int)(used * 100)}%";
        usageResets.Text = at.Length > 0 ? "resets " + at : "";
        usedShare.Width = new GridLength(used, GridUnitType.Star);
        leftShare.Width = new GridLength(1 - used, GridUnitType.Star);
        string token = reached ? TokenKeys.Error : nearly ? TokenKeys.Warning : TokenKeys.Accent;
        usedBar.Bind(Border.BackgroundProperty, usedBar.GetResourceObservable(token));
        usageShare.Bind(TextBlock.ForegroundProperty, usageShare.GetResourceObservable(nearly ? token : TokenKeys.Text));
        usageNote.Text = reached ? $"Used up: agents wait{(at.Length > 0 ? $" until {at}" : "")}, then Retry takes each task again."
            : nearly ? $"Almost out: agents stop when it runs out{(at.Length > 0 ? $" and pick up again after {at}" : "")}." : "";
        usageNote.IsVisible = usageNote.Text.Length > 0;
    }
}
