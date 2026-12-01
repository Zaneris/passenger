using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Passenger.AgentMode.Issues;
using Passenger.AgentMode.Plans;
using Passenger.App.Editors;
using Passenger.App.ToolWindows;

namespace Passenger.App.AgentMode;

/// <summary>An issue's sections as the person wrote them in the Issue tab, and whether Save &amp; Plan It asked for its plan.</summary>
public sealed record IssueEdit(int Issue, string WhatItsFor, string DoneWhen, string Notes, bool PlanIt);

/// <summary>What the workspace's right pane shows of an issue.</summary>
public enum ArtifactTab
{
    Work,
    Plan,
    Issue,
}

/// <summary>The issue page's right pane: the work (its tests try by try, the files its branch changed by name, the agent's
/// report with what is worth a look, the orchestrator's review, and Open Changes, which reads the code in Human mode), its
/// plan, and the issue itself, as tabs, with the plan opened full width and the pane hidden from its bar.</summary>
public sealed class ArtifactPane : DockPanel
{
    private readonly Action<Uri> browse;
    private readonly Segments<ArtifactTab> tabs = new() { Name = "ArtifactTabs" };
    private readonly StackPanel body = new() { Spacing = Gaps.Wide, Margin = new Thickness(Gaps.Group) };
    private readonly TextBlock outline = MutedText.CaptionWrapped("");
    private Issue? issue;
    private Plan? plan;
    private string? report;
    private bool editing;
    private string? filesKey;
    private IReadOnlyList<Passenger.Vcs.BranchFile>? filesRead;
    private IssueBoard? board;

    public ArtifactPane(Action<Uri> browse)
    {
        this.browse = browse;
        tabs.Add(ArtifactTab.Work, "Work");
        tabs.Add(ArtifactTab.Plan, "Plan");
        tabs.Add(ArtifactTab.Issue, "Issue");
        tabs.Choice = ArtifactTab.Work;
        OpenChangesButton.Click += (_, _) =>
        {
            if (issue is { } open)
            {
                OpenChangesRequested?.Invoke(this, open.Id);
            }
        };
        tabs.Chosen += (_, _) => ShowBody();
        DockPanel.SetDock(HideButton, Dock.Right);
        DockPanel.SetDock(FullButton, Dock.Right);
        // The page's side reads as cards, as I6 draws it: the tabs stay for the plan and the editor, unseen.
        DockPanel bar = new() { Children = { HideButton, FullButton, tabs } };
        Children.Add(new Border { IsVisible = false, Child = bar });
        Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = body });
        Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Editor_Background));
    }

    /// <summary>What the issue is for, edited in place (the Issue tab's Edit).</summary>
    public TextBox WhatBox { get; } = SectionBox("WhatItsFor", 3);

    /// <summary>When the issue is done, edited in place.</summary>
    public TextBox DoneBox { get; } = SectionBox("DoneWhen", 2);

    /// <summary>The person's notes for its agent, edited in place.</summary>
    public TextBox NotesBox { get; } = SectionBox("IssueNotes", 2);

    /// <summary>The issue's sections written anew by the person, and whether they asked for its plan with them.</summary>
    public event EventHandler<IssueEdit>? IssueEdited;

    /// <summary>Open Changes: the issue's worktree in Human mode, where the editor and its diff read the code.</summary>
    public Button OpenChangesButton { get; } = new() { Name = "OpenChanges", Content = "Open Changes in Human Mode" };

    /// <summary>An issue's worktree asked for in Human mode.</summary>
    public event EventHandler<int>? OpenChangesRequested;

    /// <summary>The files an issue's branch changed, by path with lines added and removed, as the window reads them.</summary>
    public Func<int, Task<IReadOnlyList<Passenger.Vcs.BranchFile>>>? FilesOf { get; set; }

    /// <summary>The plan opened full width.</summary>
    public Button FullButton { get; } = ToolButtons.Of(IconKeys.ExpandAll, "Open the plan full width");

    /// <summary>The pane hidden, its issue's thread taking its room.</summary>
    public Button HideButton { get; } = ToolButtons.Of(IconKeys.Minimize, "Hide this pane");

    public Segments<ArtifactTab> Tabs => tabs;

    /// <summary>The work on an issue as it went: its tests try by try, the files its branch changed, the agent's report
    /// with what it says is worth a look, and the orchestrator's review, each a card.</summary>
    private void ShowWork(Issue issue)
    {
        StackPanel task = Card("The task");
        Button edit = new() { Classes = { StyleClasses.Link }, Content = "Edit", HorizontalAlignment = HorizontalAlignment.Right };
        edit.Click += (_, _) =>
        {
            editing = true;
            tabs.Choice = ArtifactTab.Issue;
            WhatBox.Focus();
        };
        edit.IsVisible = issue.State is IssueState.Draft or IssueState.Backlog or IssueState.PlanWaiting;
        task.Children.Insert(0, edit);
        TextBlock about = new()
        {
            Classes = { StyleClasses.Caption },
            Text = BoardColumns.SummaryOf(issue) is { } summary ? Passenger.AgentMode.Agents.Plainly.Unmarked(summary) : "It says no more than its title yet.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            MaxLines = TaskLines,
            TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
        };
        if (issue.Section(IssueFile.DoneWhen)?.Trim() is { Length: > 0 } done)
        {
            ToolTip.SetTip(about, "Done when: " + Passenger.AgentMode.Agents.Plainly.Unmarked(done));
        }
        task.Children.Add(about);
        if (plan is not null)
        {
            Button read = new() { Classes = { StyleClasses.Link }, Content = "Read the plan" };
            read.Click += (_, _) => PlanRequested?.Invoke(this, issue.Id);
            task.Children.Add(read);
        }

        StackPanel files = Card("Files changed");
        TextBlock reading = MutedText.CaptionWrapped(issue.State is IssueState.Draft or IssueState.Backlog or IssueState.Planning or IssueState.PlanWaiting
            ? "None yet: its agent writes once the plan is approved."
            : issue is { State: IssueState.Landed, LandedAs: { } landedAs } ? $"Landed in {landedAs[..Math.Min(7, landedAs.Length)]}: its branch is taken out, and its files are in that commit."
            : "Reading its branch…");
        files.Children.Add(reading);
        if (FilesOf is { } filesOf && issue.State is not (IssueState.Draft or IssueState.Backlog or IssueState.Planning or IssueState.PlanWaiting or IssueState.Landed))
        {
            // The branch is read once per change of the issue, never at each redraw.
            filesIssue = issue.Id;
            string key = $"{issue.Id}:{issue.State}:{IssueFile.HistoryOf(issue).Count}";
            if (filesKey == key && filesRead is { } known)
            {
                files.Children.Remove(reading);
                ShowFiles(files, known);
            }
            else
            {
                filesKey = key;
                IdeErrors.Observe(ShowFilesAsync(issue.Id, files, reading, filesOf));
            }
        }

        StackPanel tests = Card("Tests");
        IReadOnlyList<(int Run, Passenger.AgentMode.Agents.TestCounts Counts)> tries = Passenger.AgentMode.Agents.TestCounts.OfHistory(IssueFile.HistoryOf(issue));
        if (tries.Count == 0)
        {
            tests.Children.Add(MutedText.CaptionWrapped("Not run yet. They run after the build."));
        }
        foreach ((int run, Passenger.AgentMode.Agents.TestCounts counts) in tries.Reverse())
        {
            TextBlock line = MutedText.CaptionWrapped($"Try {run}: {counts.Passed} passed, {counts.Failed} failed"
                + (counts.Failing.Count > 0 ? " · " + string.Join(", ", counts.Failing) : ""));
            if (counts.Failed > 0)
            {
                line.Bind(TextBlock.ForegroundProperty, line.GetResourceObservable(TokenKeys.Error));
            }
            tests.Children.Add(line);
        }

        StackPanel? saidCard = null;
        StackPanel? waitingCard = null;
        if (report is not null)
        {
            Passenger.AgentMode.Agents.ChangeReport read = Passenger.AgentMode.Agents.ChangeReport.Of(report);
            StackPanel said = Card("What its agent says");
            said.Children.Add(new TextBlock { Classes = { StyleClasses.Caption }, Text = Passenger.AgentMode.Agents.Plainly.Line(read.Summary.Length > 0 ? read.Summary : read.Whole), TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            if (read.WorthALook.Count > 0)
            {
                // What it says is worth a look folds to one line, as S7 keeps the column short.
                StackPanel worthList = new() { Spacing = Gaps.Small, IsVisible = worthOpen };
                foreach (string worth in read.WorthALook)
                {
                    worthList.Children.Add(MutedText.CaptionWrapped("· " + worth));
                }
                Button fold = new() { Classes = { StyleClasses.Link } };
                void Say() => fold.Content = $"{(worthOpen ? "▾" : "▸")} {Passenger.Core.Plural.Of(read.WorthALook.Count, "thing", "things")} worth a look";
                Say();
                fold.Click += (_, _) =>
                {
                    worthOpen = !worthOpen;
                    worthList.IsVisible = worthOpen;
                    Say();
                };
                said.Children.Add(fold);
                said.Children.Add(worthList);
            }
            saidCard = said;
        }

        List<Issue> waiting = [.. (board?.Issues ?? []).Select(i => i.Value).Where(i => i.After.Contains(issue.Id) && i.State != IssueState.Landed && issue.State != IssueState.Landed)];
        if (waiting.Count > 0)
        {
            // One card for every issue waiting on this one: each builds once this lands, and one in the backlog can plan now.
            StackPanel after = Card($"Waiting on this · {waiting.Count}");
            waitingCard = after;
            foreach (Issue next in waiting)
            {
                TextBlock named = new() { Text = $"#{next.Id} {next.Title}", TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                DockPanel row = new() { Children = { named } };
                if (next.State == IssueState.Backlog)
                {
                    Button planNow = new() { Classes = { StyleClasses.Link }, Content = "Plan now", Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
                    int id = next.Id;
                    planNow.Click += (_, _) => PlanItRequested?.Invoke(this, id);
                    DockPanel.SetDock(planNow, Dock.Right);
                    row.Children.Insert(0, planNow);
                }
                after.Children.Add(row);
            }
            after.Children.Add(MutedText.CaptionWrapped("Each builds once this lands."));
        }
        // S7's order: what the tests say first, then the files, then the task and the agent's own words.
        StackPanel?[] order = [tests, files, task, saidCard, waitingCard];
        List<Control> cards = [.. order.OfType<StackPanel>().Select(c => c.Parent).OfType<Control>()];
        int first = cards.Min(c => body.Children.IndexOf(c));
        foreach (Control card in cards)
        {
            body.Children.Remove(card);
        }
        body.Children.InsertRange(first, cards);
    }

    /// <summary>How many lines of the task's words the column shows.</summary>
    private const int TaskLines = 4;

    private bool worthOpen;

    /// <summary>An issue's plan asked for, full width.</summary>
    public event EventHandler<int>? PlanRequested;

    /// <summary>Plan It asked for on an issue that waits on the one shown.</summary>
    public event EventHandler<int>? PlanItRequested;

    private async Task ShowFilesAsync(int id, StackPanel files, TextBlock reading, Func<int, Task<IReadOnlyList<Passenger.Vcs.BranchFile>>> filesOf)
    {
        IReadOnlyList<Passenger.Vcs.BranchFile> changed = await filesOf(id);
        if (issue?.Id != id)
        {
            return;
        }
        files.Children.Remove(reading);
        filesRead = changed;
        ShowFiles(files, changed);
    }

    /// <summary>A changed file asked for: its diff shows on the task page.</summary>
    public event EventHandler<(int Issue, Passenger.Vcs.BranchFile File)>? FileRequested;

    private int filesIssue;

    private void ShowFiles(StackPanel files, IReadOnlyList<Passenger.Vcs.BranchFile> changed)
    {
        if (changed.Count == 0)
        {
            files.Children.Add(MutedText.CaptionWrapped("Its branch changed no file yet."));
        }
        foreach (Passenger.Vcs.BranchFile file in changed)
        {
            TextBlock counts = ListRow.DetailText();
            counts.Text = $"+{file.Added} −{file.Removed}";
            DockPanel.SetDock(counts, Dock.Right);
            Button open = new()
            {
                Classes = { StyleClasses.Link },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = new DockPanel { Children = { counts, new TextBlock { Classes = { StyleClasses.Caption }, Text = file.Path, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis } } },
            };
            ToolTip.SetTip(open, "Show its change");
            int id = filesIssue;
            open.Click += (_, _) => FileRequested?.Invoke(this, (id, file));
            files.Children.Add(open);
        }
        files.Children.Add(MutedText.CaptionWrapped("Click a file for its change; Open Changes reads it all in the editor."));
    }

    /// <summary>A card on the pane under a heading, its rows added after.</summary>
    private StackPanel Card(string heading)
    {
        TextBlock title = ListRow.Heading();
        title.Text = heading;
        StackPanel rows = new() { Spacing = Gaps.Small, Children = { title } };
        body.Children.Add(new Border { Classes = { StyleClasses.Card }, Child = rows });
        return rows;
    }

    /// <summary>The issue's words, with Edit while no agent has taken it beyond its plan's wait; Edit shows its sections
    /// in boxes, What it's for, Done when and Notes, to Save, Save &amp; Plan It (from the backlog) or Cancel.</summary>
    private void ShowIssue(Issue issue)
    {
        string written = issue.Text[issue.Keys.BodyStart..].Trim('\r', '\n');
        bool editable = issue.State is IssueState.Draft or IssueState.Backlog or IssueState.PlanWaiting;
        if (editing && editable)
        {
            WhatBox.Text = issue.Section(IssueFile.WhatItsFor)?.Trim() ?? "";
            DoneBox.Text = issue.Section(IssueFile.DoneWhen)?.Trim() ?? "";
            NotesBox.Text = issue.Section(IssueFile.Notes)?.Trim() ?? "";
            body.Children.Add(new TextBlock { Classes = { StyleClasses.Strong }, Text = $"#{issue.Id} {issue.Title}", TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            foreach ((string label, TextBox box) in (ReadOnlySpan<(string, TextBox)>)[(IssueFile.WhatItsFor, WhatBox), (IssueFile.DoneWhen, DoneBox), ("Notes for its agent", NotesBox)])
            {
                TextBlock heading = ListRow.Heading();
                heading.Text = label;
                // The boxes are made once and drawn again into new rows, so each leaves its last row first.
                if (box.Parent is Panel had)
                {
                    had.Children.Remove(box);
                }
                body.Children.Add(new StackPanel { Spacing = Gaps.Small, Children = { heading, box } });
            }
            StackPanel buttons = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal };
            if (issue.State == IssueState.Backlog)
            {
                buttons.Children.Add(Saving("Save & Plan It", issue.Id, planIt: true, primary: true));
            }
            buttons.Children.Add(Saving("Save", issue.Id, planIt: false, primary: issue.State != IssueState.Backlog));
            Button cancel = new() { Content = "Cancel" };
            cancel.Click += (_, _) =>
            {
                editing = false;
                tabs.Choice = ArtifactTab.Work;
            };
            buttons.Children.Add(cancel);
            body.Children.Add(buttons);
            return;
        }
        if (editable)
        {
            Button edit = new() { Name = "EditIssue", Content = "Edit", HorizontalAlignment = HorizontalAlignment.Left };
            edit.Click += (_, _) =>
            {
                editing = true;
                ShowBody();
                WhatBox.Focus();
            };
            body.Children.Add(edit);
        }
        if (written.Length == 0 || BoardColumns.SummaryOf(issue) is null)
        {
            body.Children.Add(MutedText.Wrapped("The issue says no more than its title yet. Edit it to say what it's for and when it's done, before Plan It."));
        }
        Markdown.Render([.. Markdown.Parse(written)], body, browse);
    }

    private Button Saving(string words, int id, bool planIt, bool primary)
    {
        Button save = new() { Content = words };
        save.Classes.Set(StyleClasses.Primary, primary);
        save.Click += (_, _) =>
        {
            editing = false;
            IssueEdited?.Invoke(this, new IssueEdit(id, WhatBox.Text ?? "", DoneBox.Text ?? "", NotesBox.Text ?? "", planIt));
            tabs.Choice = ArtifactTab.Work;
        };
        return save;
    }

    private static TextBox SectionBox(string name, int lines) => new()
    {
        Name = name,
        AcceptsReturn = true,
        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
        MinHeight = ListRow.Height * lines,
    };

    /// <summary>The pane's words as drawn, a block a line.</summary>
    public string Text => string.Join('\n', body.GetLogicalDescendants().OfType<MarkdownText>().Select(b => b.Shown));

    /// <summary>Shows an issue's plan, itself and its report, keeping the tab shown where the issue is the same.</summary>
    public void Show(IssueBoard board, Issue shown)
    {
        bool same = issue?.Id == shown.Id;
        issue = shown;
        plan = board.PlanOf(shown.Id)?.Value;
        this.board = board;
        report = board.ReportOf(shown.Id);
        FullButton.IsEnabled = plan is not null;
        if (!same)
        {
            // An issue that says nothing yet opens to be written, as the person's words are what its plan starts from.
            editing = shown.State is IssueState.Draft or IssueState.Backlog && plan is null && BoardColumns.SummaryOf(shown) is null;
            tabs.Choice = editing ? ArtifactTab.Issue : ArtifactTab.Work;
        }
        else if (editing)
        {
            return;
        }
        string key = $"{shown.Text.GetHashCode(StringComparison.Ordinal)}|{plan?.Text.GetHashCode(StringComparison.Ordinal)}|{report?.GetHashCode(StringComparison.Ordinal)}|"
            + string.Join(';', board.Issues.Where(i => i.Value.Id == shown.Id || i.Value.After.Contains(shown.Id))
                .Select(i => $"{i.Value.Id}:{i.Value.State}:{string.Join(',', i.Value.After)}"));
        if (same && key == shownKey)
        {
            return;
        }
        shownKey = key;
        ShowBody();
    }

    private string? shownKey;

    private void ShowBody()
    {
        body.Children.Clear();
        if (issue is null)
        {
            return;
        }
        switch (tabs.Choice)
        {
            case ArtifactTab.Plan when plan is not null:
                IReadOnlyList<Sections.Section> parts = Sections.Of(plan.Text, plan.Keys.BodyStart);
                outline.Text = parts.Count == 0 ? "" : "Outline · " + string.Join(" · ", parts.Select((p, i) => $"{i + 1} {p.Heading}"));
                outline.IsVisible = parts.Count > 0;
                body.Children.Add(outline);
                PlanMarkdown.Render(plan.Text[plan.Keys.BodyStart..], body, browse);
                break;
            case ArtifactTab.Plan:
                body.Children.Add(new EmptyState("No plan yet: Plan It hands the issue to an agent, which writes one for you to approve."));
                break;
            case ArtifactTab.Work:
                ShowWork(issue);
                break;
            default:
                ShowIssue(issue);
                break;
        }
    }
}
