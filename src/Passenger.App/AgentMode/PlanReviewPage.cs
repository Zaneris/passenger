using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Passenger.AgentMode.Issues;
using Passenger.AgentMode.Plans;
using Passenger.App.Editors;
using Passenger.App.ToolWindows;

namespace Passenger.App.AgentMode;

/// <summary>How a plan shows: drawn to read, its changes since the version before, or its Markdown as written.</summary>
public enum PlanShow
{
    Read,
    Changes,
    Markdown,
}

/// <summary>A section of a plan as its outline lists it: its place, its heading, and whether the person has read to it.</summary>
public sealed record OutlineEntry(int Index, string Heading, bool Read);

/// <summary>A plan read full width, however long: its outline at the left, each section ticked once the person has
/// scrolled to it and taken there by a click; the plan at a reading width, or its Markdown as written; the person's notes
/// at the right, each on the section chosen; and at its foot, while the plan waits for them, Ask for Changes (with the
/// notes) and Approve &amp; Build. Escape or the way back returns to the workspace.</summary>
public sealed class PlanReviewPage : DockPanel
{
    /// <summary>The widest the plan's words run.</summary>
    public const double ReadingWidth = 760;

    private readonly Action<Uri> browse;
    private readonly TextBlock meta = MutedText.Caption("");
    private readonly Segments<PlanShow> shows = new() { Name = "PlanShows" };
    private readonly Func<int, Task<Control?>> changesOf;
    private readonly StackPanel article = new() { Spacing = Gaps.Wide, MaxWidth = ReadingWidth, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(Gaps.Page, Gaps.Screen) };
    private readonly ScrollViewer reading = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly List<Control> sections = [];
    private readonly HashSet<int> read = [];
    private readonly StackPanel notes = new() { Spacing = Gaps.Normal };
    private readonly List<string> pending = [];
    private readonly TextBlock waitsWords = new() { Classes = { StyleClasses.Strong }, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock waitsNote = MutedText.Caption("");
    private IReadOnlyList<Sections.Section> parts = [];
    private Plan? plan;

    public PlanReviewPage(Action<Uri> browse, Func<int, Task<Control?>> changesOf)
    {
        this.browse = browse;
        this.changesOf = changesOf;
        Focusable = true;
        BackButton.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(BackButton, "Back to the issue's page (Escape)");
        BackButton.Click += (_, _) => BackRequested?.Invoke(this, EventArgs.Empty);
        shows.Add(PlanShow.Read, "Read");
        shows.Add(PlanShow.Changes, "Changes since the last version");
        shows.Add(PlanShow.Markdown, "Markdown");
        shows.Choice = PlanShow.Read;
        shows.Chosen += (_, _) => ShowPlan();
        DockPanel.SetDock(shows, Dock.Right);
        StackPanel where = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { BackButton, MutedText.Of("/"), new TextBlock { Classes = { StyleClasses.Strong }, Text = "Plan", VerticalAlignment = VerticalAlignment.Center }, meta } };
        meta.VerticalAlignment = VerticalAlignment.Center;
        Border top = new() { Classes = { StyleClasses.WorkspaceBar }, Child = new DockPanel { Children = { shows, where } } };
        DockPanel.SetDock(top, Dock.Top);

        waitsWords.Bind(TextBlock.ForegroundProperty, waitsWords.GetResourceObservable(TokenKeys.Warning));
        waitsNote.VerticalAlignment = VerticalAlignment.Center;
        ApproveButton.Classes.Add(StyleClasses.Primary);
        ApproveButton.Click += (_, _) => Answer(PlanAnswer.Approve);
        AskButton.Click += (_, _) => Answer(PlanAnswer.AskAgain);
        StackPanel answers = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Normal, Children = { AskButton, ApproveButton } };
        DockPanel.SetDock(answers, Dock.Right);
        StackPanel words = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Wide, Children = { waitsWords, waitsNote } };
        Decision = new Border { Classes = { StyleClasses.DecisionBar }, Child = new DockPanel { Children = { answers, words } } };
        DockPanel.SetDock(Decision, Dock.Bottom);

        ReusedRows.Use(Outline, () =>
        {
            TextBlock mark = new() { Width = ListRow.Height, VerticalAlignment = VerticalAlignment.Center };
            TextBlock heading = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            StackPanel row = new() { Orientation = Orientation.Horizontal, Children = { mark, heading } };
            return row.Showing<OutlineEntry>(entry =>
            {
                mark.Text = entry.Read ? "✓" : "";
                heading.Text = $"{entry.Index + 1} · {entry.Heading}";
            });
        });
        Outline.SelectionChanged += (_, _) =>
        {
            if (Outline.SelectedItem is OutlineEntry entry && entry.Index < sections.Count)
            {
                sections[entry.Index].BringIntoView();
                NoteBox.PlaceholderText = $"A note on {entry.Index + 1} · {entry.Heading}…";
            }
        };
        DockPanel outlineSide = new() { Margin = new Thickness(Gaps.Normal) };
        TextBlock outlineHeading = ListRow.Heading();
        outlineHeading.Text = "Outline";
        DockPanel.SetDock(outlineHeading, Dock.Top);
        outlineSide.Children.Add(outlineHeading);
        outlineSide.Children.Add(Outline);

        reading.Content = article;
        reading.ScrollChanged += (_, _) => MarkRead();
        NoteBox.AcceptsReturn = true;
        NoteBox.TextWrapping = TextWrapping.Wrap;
        NoteBox.MinHeight = ListRow.Height * 3;
        AddNoteButton.Click += (_, _) => AddNote();
        TextBlock notesHeading = ListRow.Heading();
        notesHeading.Text = "Your notes";
        StackPanel notesSide = new() { Spacing = Gaps.Normal, Margin = new Thickness(Gaps.Wide), Children = { notesHeading, notes, NoteBox, AddNoteButton } };

        Children.Add(top);
        Children.Add(Decision);
        Children.Add(new PaneSplit(outlineSide, new PaneSplit(reading, new ScrollViewer { Content = notesSide }, "*,1,300"), "240,1,*"));
        Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Editor_Background));
    }

    /// <summary>The way back to the workspace, naming the issue.</summary>
    public Button BackButton { get; } = new() { Name = "BackToIssue" };

    public ListBox Outline { get; } = new() { Classes = { StyleClasses.Tree }, Name = "Outline" };

    public Button ApproveButton { get; } = new() { Content = "Approve & Build" };

    /// <summary>Ask for Changes, sending the notes written here.</summary>
    public Button AskButton { get; } = new() { Content = "Ask for Changes" };

    public TextBox NoteBox { get; } = new() { Name = "PlanNote" };

    public Button AddNoteButton { get; } = new() { Content = "Add Note" };

    /// <summary>The bar at the page's foot.</summary>
    public Border Decision { get; }

    /// <summary>The issue whose plan shows.</summary>
    public Issue? Issue { get; private set; }

    /// <summary>The plan as drawn, a block a line.</summary>
    public string Text => string.Join('\n', article.GetLogicalDescendants().OfType<MarkdownText>().Select(b => b.Shown));

    /// <summary>The notes written here and not yet sent.</summary>
    public IReadOnlyList<string> Pending => pending;

    public event EventHandler? BackRequested;

    /// <summary>The person's answer: Approve, or Ask Again with every note written here.</summary>
    public event EventHandler<(int Issue, PlanAnswer Answer, string Note)>? Answered;

    /// <summary>Shows an issue's plan; the sections read and the notes written stay while the plan is the same issue's.</summary>
    public void Show(Issue issue, Plan shown, bool hasPrevious)
    {
        shows[PlanShow.Changes].IsVisible = hasPrevious;
        if (!hasPrevious && shows.Choice == PlanShow.Changes)
        {
            shows.Choice = PlanShow.Read;
        }
        if (Issue?.Id != issue.Id)
        {
            read.Clear();
            pending.Clear();
            NoteBox.Text = "";
        }
        Issue = issue;
        plan = shown;
        parts = Sections.Of(shown.Text, shown.Keys.BodyStart);
        BackButton.Content = $"← #{issue.Id} {issue.Title}";
        int lines = shown.Text[shown.Keys.BodyStart..].Split('\n').Length;
        meta.Text = $"{Passenger.Core.Plural.Of(lines, "line")} · {Passenger.Core.Plural.Of(parts.Count, "section")}";
        bool waits = issue.State == IssueState.PlanWaiting && shown.Approved is null;
        waitsWords.Text = waits ? "This plan waits for you" : shown.Approved is { } when ? $"You approved this plan on {when}" : "This plan is not waiting for you";
        waitsNote.Text = waits ? "Nothing is built until you approve it." : "";
        ApproveButton.IsVisible = waits;
        AskButton.IsVisible = waits;
        ShowNotes();
        ShowPlan();
    }

    private void ShowPlan()
    {
        article.Children.Clear();
        sections.Clear();
        reading.Content = article;
        if (plan is null)
        {
            return;
        }
        if (shows.Choice == PlanShow.Changes && Issue is { } issue)
        {
            ShowOutline();
            IdeErrors.Observe(ShowChangesAsync(issue.Id));
            return;
        }
        if (shows.Choice == PlanShow.Markdown)
        {
            article.Children.Add(new SelectableTextBlock { Classes = { StyleClasses.Code }, Text = plan.Text, TextWrapping = TextWrapping.Wrap });
            ShowOutline();
            return;
        }
        int bodyStart = plan.Keys.BodyStart;
        int firstSection = parts.Count > 0 ? parts[0].HeadingStart : plan.Text.Length;
        if (firstSection > bodyStart)
        {
            Render(plan.Text[bodyStart..firstSection], article);
        }
        foreach (Sections.Section part in parts)
        {
            StackPanel section = new() { Spacing = Gaps.Wide };
            Render(plan.Text[part.HeadingStart..part.End], section);
            article.Children.Add(section);
            sections.Add(section);
        }
        ShowOutline();
    }

    private void Render(string markdown, Panel into) => PlanMarkdown.Render(markdown, into, browse);

    /// <summary>The plan's changes since the version before, as Passenger shows any diff, in place of the plan.</summary>
    private async Task ShowChangesAsync(int id)
    {
        Control? diff = await changesOf(id);
        if (shows.Choice == PlanShow.Changes && Issue?.Id == id)
        {
            reading.Content = diff ?? new EmptyState("The version before could not be read.");
        }
    }

    private void ShowOutline()
    {
        int chosen = Outline.SelectedIndex;
        Outline.ItemsSource = parts.Select((p, i) => new OutlineEntry(i, p.Heading, read.Contains(i))).ToList();
        if (chosen >= 0 && chosen < parts.Count)
        {
            Outline.SelectedIndex = chosen;
        }
    }

    /// <summary>Each section whose top the person has scrolled to, ticked in the outline.</summary>
    private void MarkRead()
    {
        bool more = false;
        for (int i = 0; i < sections.Count; i++)
        {
            // A section not yet laid out stands at the top whatever its place, so only one with a height counts.
            if (!read.Contains(i) && sections[i].Bounds.Height > 0 && reading.Bounds.Height > 0
                && sections[i].TranslatePoint(default, reading) is { } top && top.Y < reading.Bounds.Height - Gaps.Screen)
            {
                read.Add(i);
                more = true;
            }
        }
        if (more)
        {
            ShowOutline();
        }
    }

    private void ShowNotes()
    {
        notes.Children.Clear();
        string kept = plan?.Section(PlanFile.YourNotes) ?? "";
        foreach (string note in kept.Split('\n').Select(n => n.Trim().TrimStart('-').Trim()).Where(n => n.Length > 0))
        {
            notes.Children.Add(new Border { Classes = { StyleClasses.Card }, Child = MutedText.Wrapped(note) });
        }
        foreach (string note in pending)
        {
            notes.Children.Add(new Border { Classes = { StyleClasses.Card }, Child = new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap } });
        }
        AskButton.Content = pending.Count == 0 ? "Ask for Changes" : $"Ask for Changes · {Passenger.Core.Plural.Of(pending.Count, "note")}";
    }

    private void AddNote()
    {
        if ((NoteBox.Text ?? "").Trim() is not { Length: > 0 } words)
        {
            return;
        }
        string on = Outline.SelectedItem is OutlineEntry entry ? $"On {entry.Index + 1} · {entry.Heading}: " : "";
        pending.Add(on + words.ReplaceLineEndings(" "));
        NoteBox.Text = "";
        ShowNotes();
    }

    private void Answer(PlanAnswer answer)
    {
        if (Issue is not { } issue)
        {
            return;
        }
        if (answer == PlanAnswer.AskAgain && (NoteBox.Text ?? "").Trim().Length > 0)
        {
            AddNote();
        }
        Answered?.Invoke(this, (issue.Id, answer, string.Join(" ", pending)));
        if (answer == PlanAnswer.AskAgain && pending.Count > 0)
        {
            pending.Clear();
            ShowNotes();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            BackRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }
}
