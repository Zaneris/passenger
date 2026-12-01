using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Passenger.AgentMode.Agents;
using Passenger.AgentMode.Gates;
using Passenger.AgentMode.Issues;
using Passenger.AgentMode.Plans;
using Passenger.Editor;

namespace Passenger.App.AgentMode;

/// <summary>The step an issue waits for next, as its thread's one button offers it.</summary>
public enum NextStep
{
    None,
    AddToBacklog,
    PlanIt,
    ReviewPlan,
    ReviewChange,
    Revert,

    /// <summary>An issue an agent stopped on, taken again.</summary>
    Retry,
}

/// <summary>An issue's page, as a session: its title with one pill for its state (Working · Agent 1 · 6 min, Needs you,
/// Waits for #5, Landed), Open Changes and one button for the step it waits for next; the five steps, Plan to Land; then
/// what happened, a plain line each from its History, the live "Building now" card with its earlier steps folded, and what
/// waits for the person; and a box for a note, which goes to the orchestrator.</summary>
public sealed class IssueThread : DockPanel
{
    private readonly TextBlock title = new() { Classes = { StyleClasses.PageTitle }, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock state = new() { Classes = { StyleClasses.Caption, StyleClasses.Strong }, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border pill;
    private readonly TextBlock ending = MutedText.Caption("");
    private readonly TextBlock subLine = MutedText.Caption("");
    private readonly StackPanel events = new() { Spacing = Gaps.Group, Margin = new Thickness(Gaps.Page, Gaps.Group, Gaps.Page, 0) };
    private readonly StackPanel stepsList = new() { Spacing = Gaps.Hair, Margin = new Thickness(Gaps.Small, Gaps.Normal) };
    private readonly StackPanel detail = new() { Spacing = Gaps.Normal, Margin = new Thickness(Gaps.Page, Gaps.Group) };
    private IReadOnlyList<Shown> shownSteps = [];
    private bool following = true;
    private string? stepsKey;
    private readonly Dictionary<SessionStep, TextBlock> rowWords = [];
    private bool showAll;
    private string? detailKey;
    private int chosenStep = -1;

    /// <summary>How wide the session's list of steps stands.</summary>
    public const double StepsWidth = 340;

    /// <summary>A step as the session's list shows it: its phase, kind, words and time, and the session's own step where
    /// the agent took it while Passenger was open (null for a line of the issue's History).</summary>
    private sealed record Shown(string Phase, string Kind, string Words, string When, SessionStep? Step);
    private NextStep next;

    public IssueThread()
    {
        NextButton.Classes.Add(StyleClasses.Primary);
        NextButton.VerticalAlignment = VerticalAlignment.Top;
        NextButton.Click += (_, _) =>
        {
            if (Issue is { } issue && next != NextStep.None)
            {
                NextRequested?.Invoke(this, (issue.Id, next));
            }
        };
        NextButton.VerticalAlignment = VerticalAlignment.Center;
        OpenChangesButton.VerticalAlignment = VerticalAlignment.Center;
        OpenChangesButton.Click += (_, _) =>
        {
            if (Issue is { } issue)
            {
                OpenChangesRequested?.Invoke(this, issue.Id);
            }
        };
        pill = new Border { Classes = { StyleClasses.StatePill }, VerticalAlignment = VerticalAlignment.Center, Child = state };
        HoldButton.VerticalAlignment = VerticalAlignment.Center;
        HoldButton.Click += (_, _) =>
        {
            if (Issue is { } issue)
            {
                HoldRequested?.Invoke(this, (issue.Id, !Held));
            }
        };
        StackPanel ends = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { pill, HoldButton, OpenChangesButton, NextButton } };
        DockPanel.SetDock(ends, Dock.Right);
        BackButton.VerticalAlignment = VerticalAlignment.Center;
        BackButton.Margin = new Thickness(0, 0, Gaps.Group, 0);
        BackButton.Click += (_, _) => BackRequested?.Invoke(this, EventArgs.Empty);
        DockPanel.SetDock(BackButton, Dock.Left);
        title.TextWrapping = TextWrapping.NoWrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        subLine.TextTrimming = TextTrimming.CharacterEllipsis;
        StackPanel titles = new() { Spacing = Gaps.Hair, VerticalAlignment = VerticalAlignment.Center, Children = { title, subLine } };
        DockPanel heading = new() { Children = { BackButton, ends, titles } };
        // The five steps are the session's own headings now (Plan to Land, each done, under way or to come).
        Stages.IsVisible = false;
        ending.IsVisible = false;
        StackPanel head = new() { Margin = new Thickness(Gaps.Page, Gaps.Wide), Children = { heading, Stages, ending } };
        Border headed = new() { Classes = { StyleClasses.WorkspaceBar }, Child = head };
        DockPanel.SetDock(headed, Dock.Top);

        Reply.PlaceholderText = "Answer its agent…";
        Reply.AcceptsReturn = true;
        Reply.TextWrapping = TextWrapping.Wrap;
        Reply.MaxHeight = ListRow.Height * 5;
        Reply.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
            {
                e.Handled = true;
                Send();
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        SendButton.Click += (_, _) => Send();
        SendButton.VerticalAlignment = VerticalAlignment.Bottom;
        SendButton.Margin = new Thickness(Gaps.Normal, 0, 0, 0);
        DockPanel.SetDock(SendButton, Dock.Right);
        DockPanel answer = new() { Margin = new Thickness(Gaps.Page, 0, Gaps.Page, Gaps.Group), Children = { SendButton, Reply } };
        DockPanel.SetDock(answer, Dock.Bottom);

        Children.Add(headed);
        Children.Add(answer);
        Border stepsSide = new()
        {
            Classes = { StyleClasses.SideBar },
            Width = StepsWidth,
            Child = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = stepsList },
        };
        DockPanel.SetDock(stepsSide, Dock.Left);
        StackPanel right = new() { Children = { events, detail } };
        Children.Add(new DockPanel { Children = { stepsSide, new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = right } } });
    }

    /// <summary>Back to Progress, where the tasks are listed.</summary>
    public Button BackButton { get; } = new() { Name = "BackToProgress", Content = "← Progress" };

    /// <summary>Back to Progress asked for.</summary>
    public event EventHandler? BackRequested;

    /// <summary>Who works on the issue now, in a few words ("Agent 2 · Opus 5.5 · context 41%"); null where none does.</summary>
    public string? Who { get; set; }

    /// <summary>Pause this task's agent alone, or Resume it while paused.</summary>
    public Button HoldButton { get; } = new() { Name = "PauseTask", Content = "Pause" };

    /// <summary>Pause (true) or Resume (false) asked for one task.</summary>
    public event EventHandler<(int Issue, bool Pause)>? HoldRequested;

    /// <summary>Whether the person paused this task alone.</summary>
    public bool Held { get; set; }

    /// <summary>Whether the person paused every agent.</summary>
    public bool AgentsPaused { get; set; }

    /// <summary>The words under the title, as drawn.</summary>
    public string SubLineSaid => subLine.Text ?? "";

    /// <summary>The step the issue waits for next; hidden where it waits for none of the person's.</summary>
    public Button NextButton { get; } = new() { Name = "NextStep" };

    public StageStrip Stages { get; } = new();

    public TextBox Reply { get; } = new() { Name = "Reply" };

    public Button SendButton { get; } = new() { Content = "Send" };

    /// <summary>The issue shown, null for none.</summary>
    public Issue? Issue { get; private set; }

    /// <summary>The step the button offers.</summary>
    public NextStep Next => next;

    /// <summary>What the thread says, a line an event, as drawn.</summary>
    public string Text => string.Join('\n', events.Children.OfType<Control>().Select(Said));

    /// <summary>The button's step asked for.</summary>
    public event EventHandler<(int Issue, NextStep Step)>? NextRequested;

    /// <summary>The person's answer to an agent's ask: a choice, Allow, or null for Deny or Skip.</summary>
    public event EventHandler<(AgentAsk Ask, string? Answer)>? AskAnswered;

    /// <summary>The person's answer to its agent: a note for its plan while one waits.</summary>
    public event EventHandler<(int Issue, string Words)>? Replied;

    /// <summary>Open Changes: its worktree in Human mode.</summary>
    public Button OpenChangesButton { get; } = new() { Name = "OpenChangesHere", Content = "Open Changes" };

    /// <summary>An issue's worktree asked for in Human mode.</summary>
    public event EventHandler<int>? OpenChangesRequested;

    /// <summary>The pill's words as drawn.</summary>
    public string StateSaid => state.Text ?? "";

    /// <summary>Shows an issue as its files say it now, with what an agent does on it (null for none).</summary>
    public void Show(IssueBoard board, Issue issue, string? doing, IReadOnlyList<AgentAsk>? asks = null,
        string? mind = null, IReadOnlyList<string>? log = null, IReadOnlyList<SessionStep>? session = null)
    {
        if (Issue?.Id != issue.Id)
        {
            following = true;
            chosenStep = -1;
            stepsKey = null;
            detailKey = null;
            runsOpen.Clear();
            showAll = false;
        }
        Issue = issue;
        Plan? plan = board.PlanOf(issue.Id)?.Value;
        title.Text = $"#{issue.Id} {issue.Title}";
        IReadOnlyList<int> waits = Dispatch.WaitsOn(board, issue);
        bool forPerson = BoardColumns.WaitsForPerson(board, issue);
        string? needs = issue.Keys[IssueFile.NeedsKey] is { Length: > 0 } asked ? asked : null;
        ControlLevel level = ControlLevels.Of(board, issue).Level;
        Stages.Show(issue.State, forPerson);
        ending.Text = issue.State == IssueState.Landed ? "" : level switch
        {
            ControlLevel.Auto => "Lands on its own when the review passes",
            ControlLevel.Review => "Waits for your Land after the review",
            _ => "Waits for you at its plan and its change",
        };
        string after = waits.Count == 0 ? "" : string.Join(", ", waits.Select(id => $"#{id}"));
        (string said, string? kind) = (needs, doing, issue.State) switch
        {
            ({ }, _, _) => ("Needs you", StyleClasses.Waits),
            (_, { } now, _) => ("Working · " + now, StyleClasses.Now),
            (_, _, IssueState.Landed) => ("Landed", StyleClasses.Done),
            _ when forPerson => ("Needs you", StyleClasses.Waits),
            _ when after.Length > 0 && issue.State is IssueState.Backlog or IssueState.Building => ($"Waits for {after}", null),
            _ when Held => ("Paused · Resume to go on", StyleClasses.Waits),
            _ when AgentsPaused && issue.State is IssueState.Planning or IssueState.Building or IssueState.Testing or IssueState.ChangesRequested
                => ("Not running · the agents are paused", StyleClasses.Waits),
            (_, _, IssueState.ChangesRequested) => ("Sent back · waits for a free agent", null),
            (_, _, IssueState.Building) => ("Not running · waits for a free agent", null),
            (_, _, IssueState.Planning or IssueState.Testing) => ("Not running · an agent takes it again next", null),
            (_, _, IssueState.Draft) => ("Draft", null),
            (_, _, IssueState.Backlog) => ("In the backlog", null),
            (_, _, IssueState.PlanWaiting or IssueState.ReviewWaiting) => ("The orchestrator reviews it next", StyleClasses.Now),
            _ => (IssueStates.WordOf(issue.State), StyleClasses.Now),
        };
        state.Text = said;
        // Pause is offered while an agent works on it or would take it next; Resume while it is paused alone.
        HoldButton.Content = Held ? "Resume" : "Pause";
        HoldButton.IsVisible = Held || doing is not null
            || issue.State is IssueState.Planning or IssueState.Building or IssueState.Testing or IssueState.ChangesRequested;
        bool branched = issue.State is not (IssueState.Draft or IssueState.Backlog or IssueState.Planning or IssueState.PlanWaiting or IssueState.Landed);
        subLine.Text = string.Join(" · ", new[]
        {
            Who ?? (doing is null ? "No agent on it now" : null),
            branched ? Worktrees.BranchOf(issue.Id) : null,
            IssueStates.WordOf(issue.State),
        }.OfType<string>());
        foreach (string mark in (ReadOnlySpan<string>)[StyleClasses.Waits, StyleClasses.Now, StyleClasses.Done])
        {
            pill.Classes.Set(mark, mark == kind);
        }
        next = issue.State switch
        {
            _ when needs is not null => NextStep.Retry,
            IssueState.Draft => NextStep.AddToBacklog,
            IssueState.Backlog when doing is null => NextStep.PlanIt,
            IssueState.PlanWaiting when plan is not null && forPerson => NextStep.ReviewPlan,
            IssueState.ReviewWaiting when forPerson => NextStep.ReviewChange,
            IssueState.Landed when issue.LandedAs is not null => NextStep.Revert,
            _ => NextStep.None,
        };
        NextButton.Content = next switch
        {
            NextStep.AddToBacklog => "Add to the Backlog",
            NextStep.PlanIt => after.Length > 0 ? "Plan It now" : "Plan It",
            NextStep.ReviewPlan => "Review Plan",
            NextStep.ReviewChange => "Review Change",
            NextStep.Revert => "Revert…",
            NextStep.Retry => "Retry",
            _ => "",
        };
        NextButton.IsVisible = next != NextStep.None;
        ToolTip.SetTip(NextButton, next == NextStep.PlanIt && after.Length > 0 ? $"It plans now and builds once {after} lands" : null);
        OpenChangesButton.IsVisible = issue.State is IssueState.Building or IssueState.Testing or IssueState.ReviewWaiting or IssueState.ChangesRequested or IssueState.Landing;
        Reply.IsEnabled = true;
        SendButton.IsEnabled = true;
        // Nothing reads a note on a task that landed or was dropped.
        Reply.IsVisible = issue.State is not (IssueState.Landed or IssueState.Dropped);
        SendButton.IsVisible = Reply.IsVisible;
        Reply.PlaceholderText = needs is not null ? "Answer the orchestrator: its agent builds again from your answer…"
            : doing is not null ? $"A note about #{issue.Id}: the orchestrator passes it to its agent…"
            : $"A note about #{issue.Id} for the orchestrator…";

        events.Children.Clear();
        ShowSteps(issue, session ?? [], doing is not null);
        if (shownSteps.Count == 0)
        {
            events.Children.Add(MutedText.Wrapped(issue.State is IssueState.Draft or IssueState.Backlog
                ? after.Length > 0 ? $"Nothing yet. Plan It plans it now; it builds once {after} lands." : "Nothing yet. Plan It hands it to an agent, which plans it first."
                : "Nothing logged yet."));
        }
        if (needs is not null)
        {
            Add("It stopped", needs + " Retry takes it again, or answer below and its agent works from your answer.", ("Retry", NextStep.Retry), waits: true);
        }
        else if (forPerson && issue.State == IssueState.PlanWaiting && plan is not null)
        {
            // The header's button offers it: the middle keeps to the step chosen.
        }
        else if (forPerson && issue.State == IssueState.ReviewWaiting)
        {
            // The header's button offers it: the middle keeps to the step chosen.
        }
        foreach (AgentAsk ask in (asks ?? []).Where(a => a.Issue == issue.Id))
        {
            AddAsk(ask);
        }
    }

    /// <summary>The session's steps, by phase (Plan, Build, Test, Review, Land, each marked done, under way or to come):
    /// the agent's own steps as it took them while Passenger was open, else the issue's History; the newest opened while
    /// following, the one clicked otherwise.</summary>
    private void ShowSteps(Issue issue, IReadOnlyList<SessionStep> session, bool working)
    {
        // Drawn again only where a step came, failed or the issue moved: an agent's streaming leaves the list as it stands.
        string key = $"{issue.Id}|{issue.State}|{IssueFile.HistoryOf(issue).Count}|{session.Count}|{session.Count(s => s.Failed)}|{working}|{following}|{showAll}";
        if (key == stepsKey)
        {
            foreach ((SessionStep step, TextBlock words) in rowWords)
            {
                words.Text = step.Words;
            }
            ShowDetail();
            return;
        }
        stepsKey = key;
        rowWords.Clear();
        List<Shown> all = [.. session.Select(s => new Shown(s.Phase, s.Kind, s.Words, s.When, s))];
        int hidden = 0;
        if (!showAll)
        {
            int before = all.Count;
            all = [.. all.Where((s, i) => !Routine(s) && !(i > 0 && all[i - 1].Words == s.Words && all[i - 1].Kind == s.Kind))];
            hidden = before - all.Count;
        }
        foreach (string line in IssueFile.HistoryOf(issue))
        {
            int dot = line.IndexOf(" · ", StringComparison.Ordinal);
            string when = dot > 0 && line[..dot].Length >= 16 ? line[11..16] : "";
            string words = dot > 0 ? line[(dot + 3)..] : line;
            // A line the session already says (Passenger's own words of a run) is not said twice.
            if (!all.Any(a => a.Kind == "note" && a.Words == words))
            {
                all.Add(new Shown(PhaseOf(words), words.StartsWith("You ", StringComparison.Ordinal) ? "you" : "orchestrator", words, when, null));
            }
        }
        string[] phases = ["Plan", "Build", "Test", "Review", "Land"];
        all = [.. all.Select((s, at) => (s, at)).OrderBy(x => Array.IndexOf(phases, x.s.Phase)).ThenBy(x => x.s.When, StringComparer.Ordinal).ThenBy(x => x.at).Select(x => x.s)];
        shownSteps = all;
        if (following)
        {
            chosenStep = all.Count - 1;
        }
        stepsList.Children.Clear();
        if (hidden > 0 || showAll)
        {
            Button routine = new()
            {
                Classes = { StyleClasses.Link },
                Content = showAll ? "Hide routine steps" : $"{Plural(hidden, "routine step")} hidden (git, grep, ls…) · Show all",
                Margin = new Thickness(Gaps.Normal, Gaps.Small),
            };
            routine.Click += (_, _) =>
            {
                showAll = !showAll;
                ShowSteps(issue, session, working);
            };
            stepsList.Children.Add(routine);
        }
        IssueStage? at = IssueStages.Of(issue.State);
        for (int p = 0; p < phases.Length; p++)
        {
            bool done = at is { } s && (p < s.At || s.Finished);
            bool now = at is { } n && p == n.At && !n.Finished;
            List<int> inPhase = [.. Enumerable.Range(0, all.Count).Where(i => all[i].Phase == phases[p])];
            string who = string.Join(", ", inPhase.Select(i => all[i].Step?.Who).OfType<string>().Where(w => w.Length > 0).Distinct());
            TextBlock heading = ListRow.Heading();
            string took = PhaseTook(inPhase.Select(i => all[i].When));
            heading.Text = $"{(done ? "✓" : now ? "●" : "○")} {phases[p].ToUpperInvariant()}{(took.Length > 0 ? " · " + took : inPhase.Count > 0 ? $" · {Plural(inPhase.Count, "step")}" : "")}{(who.Length > 0 ? " · " + who : "")}";
            heading.TextTrimming = TextTrimming.CharacterEllipsis;
            heading.Margin = new Thickness(Gaps.Normal, Gaps.Normal, 0, Gaps.Hair);
            ToolTip.SetTip(heading, heading.Text);
            stepsList.Children.Add(heading);
            ShowPhase(all, inPhase, working, issue, session);
        }
        if (following && working)
        {
            TextBlock live = MutedText.CaptionWrapped("Following live: the newest step opens as it comes. Click any step to stop following.");
            live.Margin = new Thickness(Gaps.Normal);
            stepsList.Children.Add(live);
        }
        if (!following)
        {
            Button follow = new() { Classes = { StyleClasses.Link }, Content = "Follow live", Margin = new Thickness(Gaps.Normal) };
            follow.Click += (_, _) =>
            {
                following = true;
                ShowSteps(issue, session, working);
            };
            stepsList.Children.Add(follow);
        }
        ShowDetail();
    }

    /// <summary>How long a phase took from its first step to its last ("5 min"), by their times of day; empty where they
    /// are one minute, or too far apart to be one sitting (a run Passenger was closed in the middle of).</summary>
    private static string PhaseTook(IEnumerable<string> times)
    {
        List<int> minutes = [.. times.Select(t => TimeSpan.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out TimeSpan at) ? (int)at.TotalMinutes : -1).Where(m => m >= 0)];
        if (minutes.Count < 2)
        {
            return "";
        }
        int took = minutes.Max() - minutes.Min();
        return took is > 0 and <= MostPhase ? $"{took} min" : "";
    }

    /// <summary>The longest a phase is said to take, in minutes: past it, its steps were not one sitting.</summary>
    private const int MostPhase = 180;

    /// <summary>The commands an agent looks around with, which say nothing of the work: Git's reads, searches, listings,
    /// file reads and clean-ups. A build, a test run and anything else stays.</summary>
    private static readonly string[] Looking =
    [
        "git status", "git log", "git branch", "git show", "git diff", "git rev-parse", "git remote", "git config",
        "grep", "rg ", "ls", "cat ", "head ", "tail ", "find ", "pwd", "echo ", "rm ", "mkdir ", "cd ", "wc ", "sed -n", "which ", "type ",
    ];

    /// <summary>Whether a step is routine: one of <see cref="Looking"/>'s commands, failed or not.</summary>
    private static bool Routine(Shown step) =>
        step.Step is not null && step.Kind == "execute" && CommandOf(step.Words) is { } command
        && Looking.Any(look => command.StartsWith(look, StringComparison.Ordinal) || command == look.TrimEnd());

    /// <summary>How many steps of one kind in a row fold into one line.</summary>
    private const int FoldsFrom = 3;

    /// <summary>A phase's steps: a run of reads, commands or searches folded into one line ("Ran 9 commands") a click
    /// opens, never the one chosen or the newest while following; edits, failures and decisions always their own row.</summary>
    private void ShowPhase(List<Shown> all, List<int> inPhase, bool working, Issue issue, IReadOnlyList<SessionStep> session)
    {
        int k = 0;
        while (k < inPhase.Count)
        {
            int first = inPhase[k];
            int end = k;
            while (end + 1 < inPhase.Count && Folds(all[inPhase[end + 1]], all[first].Kind) && Folds(all[first], all[first].Kind))
            {
                end++;
            }
            int run = end - k + 1;
            string runKey = all[first].Step?.Id ?? "";
            bool holdsChosen = Enumerable.Range(k, run).Any(j => inPhase[j] == chosenStep && !following);
            if (run >= FoldsFrom && !runsOpen.Contains(runKey) && !holdsChosen)
            {
                // The newest step while following stays its own row below the fold, so the live one is always seen.
                bool keepLast = working && following && inPhase[end] == all.Count - 1;
                int folded = keepLast ? run - 1 : run;
                if (folded >= FoldsFrom)
                {
                    stepsList.Children.Add(FoldRow(all, inPhase.GetRange(k, folded), runKey, issue, session, working));
                    if (keepLast)
                    {
                        stepsList.Children.Add(StepRow(all[inPhase[end]], inPhase[end], live: true));
                    }
                    k = end + 1;
                    continue;
                }
            }
            for (int j = k; j <= end; j++)
            {
                stepsList.Children.Add(StepRow(all[inPhase[j]], inPhase[j], live: working && following && inPhase[j] == all.Count - 1));
            }
            k = end + 1;
        }
    }

    /// <summary>Whether a step folds with others of its kind: a read, command or search that did not fail.</summary>
    private static bool Folds(Shown step, string kind) =>
        step.Kind == kind && kind is "read" or "execute" or "search" && step.Step?.Failed != true;

    private Button FoldRow(List<Shown> all, List<int> run, string runKey, Issue issue, IReadOnlyList<SessionStep> session, bool working)
    {
        string kind = all[run[0]].Kind;
        string words = kind switch
        {
            "execute" => $"Ran {Plural(run.Count, "command")}",
            "read" => $"Read {Plural(run.Count, "file")}",
            _ => $"Searched {Plural(run.Count, "time")}",
        };
        Panel badge = Badge(kind);
        TextBlock said = new() { Text = "▸ " + words, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        TextBlock time = ListRow.DetailText();
        time.Text = $"{all[run[0]].When}–{all[run[^1]].When}";
        DockPanel.SetDock(badge, Dock.Left);
        DockPanel.SetDock(time, Dock.Right);
        Button row = new() { Classes = { StyleClasses.NavRow }, Content = new DockPanel { Children = { badge, time, said } } };
        ToolTip.SetTip(row, string.Join("\n", run.Select(i => all[i].Words)));
        row.Click += (_, _) =>
        {
            runsOpen.Add(runKey);
            stepsKey = null;
            ShowSteps(issue, session, working);
        };
        return row;
    }

    private readonly HashSet<string> runsOpen = new(StringComparer.Ordinal);

    /// <summary>The phase a History line belongs to, by what it says.</summary>
    private static string PhaseOf(string words) =>
        words.StartsWith("Tests,", StringComparison.Ordinal) ? "Test"
        : words.StartsWith("Landed", StringComparison.Ordinal) ? "Land"
        : words.Contains("passed the change", StringComparison.Ordinal) || words.Contains("sent the change back", StringComparison.Ordinal) ? "Review"
        : words.Contains("stopped", StringComparison.Ordinal) ? "Build"
        : "Plan";

    private Button StepRow(Shown shown, int at, bool live)
    {
        Panel badge = Badge(shown.Kind);
        TextBlock words = new() { Text = shown.Words, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (shown.Step is { } kept)
        {
            rowWords[kept] = words;
        }
        if (shown.Step?.Failed == true)
        {
            words.Bind(TextBlock.ForegroundProperty, words.GetResourceObservable(TokenKeys.Error));
        }
        TextBlock time = ListRow.DetailText();
        time.Text = live ? "now" : shown.When;
        DockPanel.SetDock(badge, Dock.Left);
        DockPanel.SetDock(time, Dock.Right);
        Button row = new() { Classes = { StyleClasses.NavRow }, Content = new DockPanel { Children = { badge, time, words } } };
        row.Classes.Set(StyleClasses.Chosen, at == chosenStep);
        ToolTip.SetTip(row, shown.Words);
        row.Click += (_, _) =>
        {
            following = false;
            chosenStep = at;
            foreach (Button other in stepsList.Children.OfType<Button>())
            {
                other.Classes.Set(StyleClasses.Chosen, other == row);
            }
            ShowDetail();
        };
        return row;
    }

    /// <summary>How wide a step's kind mark stands.</summary>
    private const double KindWidth = 22;

    /// <summary>A step's kind as a small tinted mark in its kind's colour (<see cref="KindMark"/>).</summary>
    private static Panel Badge(string kind)
    {
        string colour = KindColour(kind);
        Border tint = new() { Classes = { StyleClasses.Tag }, Opacity = BadgeTint };
        tint.Bind(Border.BackgroundProperty, tint.GetResourceObservable(colour));
        TextBlock mark = new()
        {
            Classes = { StyleClasses.Caption, StyleClasses.Strong },
            Text = KindMark(kind),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        mark.Bind(TextBlock.ForegroundProperty, mark.GetResourceObservable(colour));
        return new Panel
        {
            Width = KindWidth,
            Height = KindWidth,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, Gaps.Normal, 0),
            Children = { tint, mark },
        };
    }

    /// <summary>How strongly a badge's ground takes its kind's colour.</summary>
    private const double BadgeTint = 0.18;

    private static string KindColour(string kind) => kind switch
    {
        "edit" or "delete" or "move" => TokenKeys.Test_Passed,
        "execute" => TokenKeys.Warning,
        "read" or "fetch" => TokenKeys.Link,
        "search" => TokenKeys.Accent,
        "orchestrator" => TokenKeys.Accent,
        "you" => TokenKeys.Text,
        _ => TokenKeys.TextMuted,
    };

    /// <summary>A step's kind as a mark: R a read, E an edit, $ a command, S a search, O the orchestrator, · Passenger.</summary>
    private static string KindMark(string kind) => kind switch
    {
        "read" => "R",
        "edit" or "delete" or "move" => "E",
        "execute" => "$",
        "search" or "fetch" => "S",
        "orchestrator" => "O",
        "you" => "Y",
        _ => "·",
    };

    /// <summary>What the chosen step did: the files it changed, as diffs; the output it gave; else its words.</summary>
    private void ShowDetail()
    {
        Shown? chosen = chosenStep >= 0 && chosenStep < shownSteps.Count ? shownSteps[chosenStep] : null;
        string key = $"{chosenStep}|{shownSteps.Count}|{chosen?.Words}|{chosen?.Step?.Version}|{following}";
        if (key == detailKey)
        {
            return;
        }
        detailKey = key;
        detail.Children.Clear();
        if (chosen is not { } shown)
        {
            return;
        }
        string who = shown.Step?.Who is { Length: > 0 } by ? by + " · " : "";
        detail.Children.Add(DetailHeading(shown.Kind, shown.Words, $"{who}{shown.Phase} · {shown.When}{(following ? " · following live" : "")}"));
        if (shown.Step is not { } step)
        {
            // A line of the issue's History says it all, whole here where its row cuts it short.
            detail.Children.Add(new TextBlock { Text = shown.Words, TextWrapping = TextWrapping.Wrap });
            return;
        }
        foreach ((string path, string? before, string after) in step.Changes)
        {
            TextBlock named = new() { Classes = { StyleClasses.Code }, Text = before is null ? path + " · new file" : path };
            detail.Children.Add(named);
            Border holder = new() { Classes = { StyleClasses.Card } };
            if (DiffOf is null)
            {
                holder.Child = UnifiedDiff.Of(before ?? "", after);
            }
            else
            {
                holder.Child = MutedText.Caption("Reading the change…");
                IdeErrors.Observe(FillDiffAsync(holder, key, path, before, after));
            }
            detail.Children.Add(holder);
        }
        if (step.Output.Count > 0 || step.Kind == "execute")
        {
            detail.Children.Add(Terminal(step.Kind == "execute" ? CommandOf(step.Words) : null, step.Output));
        }
        if (step.Changes.Count == 0 && step.Output.Count == 0)
        {
            detail.Children.Add(MutedText.Wrapped(step.Kind == "note" ? "What Passenger said of the run." : "Its agent sent no output for this step yet."));
        }
    }

    /// <summary>The chosen step's heading: its kind's mark, its words, and who took it when.</summary>
    private static DockPanel DetailHeading(string kind, string words, string about)
    {
        Panel badge = Badge(kind);
        DockPanel.SetDock(badge, Dock.Left);
        TextBlock aside = MutedText.Caption(about);
        aside.VerticalAlignment = VerticalAlignment.Center;
        aside.Margin = new Thickness(Gaps.Group, 0, 0, 0);
        DockPanel.SetDock(aside, Dock.Right);
        TextBlock said = new() { Classes = { StyleClasses.Strong }, Text = words, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(said, words);
        return new DockPanel { Margin = new Thickness(0, 0, 0, Gaps.Small), Children = { badge, aside, said } };
    }

    /// <summary>How many lines of a step's output show, the rest left to Open Changes and the agent log.</summary>
    private const int TerminalLines = 400;

    /// <summary>A step's output as a terminal shows it: the code font on the editor's ground, a failing line in the error's
    /// colour and a passing summary in the passed tests' colour.</summary>
    private static Border Terminal(string? command, IReadOnlyList<string> output)
    {
        StackPanel lines = new();
        if (command is { Length: > 0 })
        {
            SelectableTextBlock typed = new() { Classes = { StyleClasses.Code, StyleClasses.Strong }, Text = "$ " + command, TextWrapping = TextWrapping.Wrap };
            lines.Children.Add(typed);
        }
        if (output.Count == 0)
        {
            lines.Children.Add(MutedText.Caption("No output yet."));
        }
        foreach (string line in output.SelectMany(o => o.Split('\n')).Select(l => l.TrimEnd('\r')).Where(l => !l.StartsWith("```", StringComparison.Ordinal)).Take(TerminalLines))
        {
            SelectableTextBlock row = new() { Classes = { StyleClasses.Code }, Text = line.Length == 0 ? " " : line, TextWrapping = TextWrapping.Wrap };
            if (LineColour(line) is { } token)
            {
                row.Bind(TextBlock.ForegroundProperty, row.GetResourceObservable(token));
            }
            lines.Children.Add(row);
        }
        Border terminal = new() { Classes = { StyleClasses.Card }, Child = lines };
        terminal.Bind(Border.BackgroundProperty, terminal.GetResourceObservable(TokenKeys.Editor_Background));
        return terminal;
    }

    /// <summary>A line of output's colour: a diff's added lines and passing summaries in the passed tests' colour, its
    /// removed lines and failures in the error's, a hunk's and file's heading muted; else the text's own.</summary>
    private static string? LineColour(string line) => line switch
    {
        _ when line.StartsWith("+++", StringComparison.Ordinal) || line.StartsWith("---", StringComparison.Ordinal) => TokenKeys.TextMuted,
        _ when line.StartsWith("diff --git", StringComparison.Ordinal) || line.StartsWith("@@", StringComparison.Ordinal) || line.StartsWith("index ", StringComparison.Ordinal) => TokenKeys.Link,
        _ when line.StartsWith('+') => TokenKeys.Test_Passed,
        _ when line.StartsWith('-') => TokenKeys.Error,
        _ when line.Contains("Failed", StringComparison.Ordinal) || line.Contains(" error ", StringComparison.OrdinalIgnoreCase) => TokenKeys.Error,
        _ when line.Contains("Passed!", StringComparison.Ordinal) || line.Contains("Build succeeded", StringComparison.Ordinal) => TokenKeys.Test_Passed,
        _ => null,
    };

    /// <summary>The command a step ran, from its words ("Running dotnet test"); null where they name none.</summary>
    private static string? CommandOf(string words) =>
        words.StartsWith("Running ", StringComparison.Ordinal) && words != "Running a command" ? words["Running ".Length..] : null;

    /// <summary>A file's change as the window's diffs show one, given its path, its text before (null for a new file) and
    /// after; unset, a change shows in one column.</summary>
    public Func<string, string?, string, Task<Control>>? DiffOf { get; set; }

    private async Task FillDiffAsync(Border holder, string key, string path, string? before, string after)
    {
        Control diff = await DiffOf!(path, before, after);
        if (detailKey == key)
        {
            holder.Child = Fitted(diff);
        }
    }

    /// <summary>A diff in the detail's scrolling column, as tall as its lines up to <see cref="MostDiffRows"/>, past which it
    /// scrolls itself.</summary>
    private static Control Fitted(Control diff)
    {
        if (diff is CodeEditor pane)
        {
            pane.Height = Math.Min(pane.Document.Snapshot.LineCount + DiffSpareRows, MostDiffRows) * pane.LineHeight;
        }
        return diff;
    }

    /// <summary>The most rows of code a diff in the detail shows before it scrolls.</summary>
    private const int MostDiffRows = 30;

    /// <summary>Rows' room under a diff's last line, for its scroll bar.</summary>
    private const int DiffSpareRows = 1;

    /// <summary>A file of the branch shown in place of a step: its diff, as the files' card asked.</summary>
    public void ShowFile(string path, Control diff)
    {
        following = false;
        chosenStep = -1;
        detailKey = "file:" + path;
        foreach (Button row in stepsList.Children.OfType<Button>())
        {
            row.Classes.Set(StyleClasses.Chosen, false);
        }
        detail.Children.Clear();
        detail.Children.Add(DetailHeading("edit", path, "Its branch's change to this file, against where the branch began"));
        detail.Children.Add(new Border { Classes = { StyleClasses.Card }, Child = Fitted(diff) });
    }

    private static string Plural(int count, string word) => Passenger.Core.Plural.Of(count, word);

    /// <summary>One event: who or what it is about, its words, and a button where it waits for the person.</summary>
    private void Add(string about, string words, (string Words, NextStep Step)? act = null, bool waits = false)
    {
        TextBlock what = new() { Classes = { StyleClasses.Caption, StyleClasses.Strong }, Text = about };
        TextBlock said = new() { Text = words, TextWrapping = TextWrapping.Wrap };
        StackPanel body = new() { Spacing = Gaps.Tight, Children = { what, said } };
        if (act is { } step)
        {
            Button button = new() { Content = step.Words, HorizontalAlignment = HorizontalAlignment.Left, Classes = { StyleClasses.Primary } };
            button.Click += (_, _) =>
            {
                if (Issue is { } issue)
                {
                    NextRequested?.Invoke(this, (issue.Id, step.Step));
                }
            };
            body.Children.Add(button);
        }
        if (waits)
        {
            Border card = new() { Classes = { StyleClasses.Card, StyleClasses.Waits }, Child = body };
            events.Children.Add(card);
            return;
        }
        events.Children.Add(body);
    }

    private void AddAsk(AgentAsk ask) => events.Children.Add(AskCard(ask, $"Agent {ask.Agent} asks"));

    /// <summary>An agent's ask waiting for the person: Allow or Deny for a command, a button a choice and Skip for a question.</summary>
    private Border AskCard(AgentAsk ask, string heading)
    {
        TextBlock what = new() { Classes = { StyleClasses.Caption, StyleClasses.Strong }, Text = heading };
        TextBlock said = new() { Text = ask.IsCommand ? $"May it run: {ask.Words}" : ask.Words, TextWrapping = TextWrapping.Wrap };
        WrapPanel buttons = new() { Orientation = Orientation.Horizontal, ItemSpacing = Gaps.Normal, LineSpacing = Gaps.Normal };
        foreach ((string words, string? answer) in ask.Options)
        {
            Button button = new() { Content = words };
            if (answer is not null && buttons.Children.Count == 0)
            {
                button.Classes.Add(StyleClasses.Primary);
            }
            button.Click += (_, _) => AskAnswered?.Invoke(this, (ask, answer));
            buttons.Children.Add(button);
        }
        return new Border { Classes = { StyleClasses.Card, StyleClasses.Waits }, Child = new StackPanel { Spacing = Gaps.Tight, Children = { what, said, buttons } } };
    }

    private static string Said(Control shown) => string.Join(": ", shown.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));

    private void Send()
    {
        if (Issue is { } issue && Reply.IsEnabled && (Reply.Text ?? "").Trim() is { Length: > 0 } words)
        {
            Reply.Text = "";
            Replied?.Invoke(this, (issue.Id, words));
        }
    }
}
