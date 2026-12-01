using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.AgentMode.Agents;
using Passenger.AgentMode.Issues;
using Passenger.AgentMode.Plans;
using Passenger.App.Editors;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App.AgentMode;

/// <summary>A file of a change as Review mode lists it: the file, and whether the person has looked at it.</summary>
public sealed record ReviewedFile(BranchFile File, bool LookedAt);

/// <summary>The person's answer to a change waiting for them.</summary>
public enum ChangeAnswer
{
    Land,
    RequestChanges,
}

/// <summary>A change an agent made, read before it lands: the files it changed at the left, each ticked once the person
/// has looked at it, J and K going to the next and the one before; the chosen file's diff in one column; at the right the
/// decision (Approve &amp; Land, which Passenger alone does as one commit, or Request Changes with the notes), then the
/// checks, what the agent says is worth a look, its report read as Markdown and the person's notes. Its head names the
/// issue, its branch and its stage. Escape goes back to the workspace.</summary>
public sealed class ReviewModePage : DockPanel
{
    private readonly TextBlock title = new() { Classes = { StyleClasses.Strong }, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock meta = MutedText.Caption("");
    private readonly TextBlock looked = MutedText.Caption("");
    private readonly StageStrip stages = new();
    private readonly ContentControl diff = new();
    private readonly StackPanel side = new() { Spacing = Gaps.Group, Margin = new Thickness(Gaps.Group) };
    private readonly StackPanel notes = new() { Spacing = Gaps.Normal };
    private readonly StackPanel notesBlock;
    private readonly List<string> pending = [];
    private readonly HashSet<string> lookedAt = new(StringComparer.Ordinal);
    private readonly TextBlock waitsWords = new() { Classes = { StyleClasses.Strong }, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock waitsNote = MutedText.CaptionWrapped("");
    private readonly TextBlock sendWords = MutedText.CaptionWrapped("");
    private readonly Func<int, BranchFile, Task<Control?>> diffOf;
    private readonly Action<Uri> browse;
    private IReadOnlyList<BranchFile> files = [];
    private int showing;
    private bool wholeReport;

    public ReviewModePage(Action<Uri> browse, Func<int, BranchFile, Task<Control?>> diffOf)
    {
        this.browse = browse;
        this.diffOf = diffOf;
        Focusable = true;
        BackButton.VerticalAlignment = VerticalAlignment.Center;
        BackButton.Margin = new Thickness(0, 0, Gaps.Normal, 0);
        ToolTip.SetTip(BackButton, "Back to the issue's page (Escape)");
        BackButton.Click += (_, _) => BackRequested?.Invoke(this, EventArgs.Empty);
        meta.VerticalAlignment = VerticalAlignment.Center;
        meta.Margin = new Thickness(Gaps.Wide, 0, 0, 0);
        looked.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(looked, Dock.Right);
        DockPanel.SetDock(BackButton, Dock.Left);
        DockPanel.SetDock(meta, Dock.Right);
        DockPanel named = new() { Children = { meta, title } };
        StackPanel head = new() { Spacing = Gaps.Small, Margin = new Thickness(Gaps.Normal, 0, 0, 0), Children = { named, stages } };
        Border top = new() { Classes = { StyleClasses.WorkspaceBar }, Child = new DockPanel { Children = { BackButton, looked, head } } };
        DockPanel.SetDock(top, Dock.Top);

        waitsWords.Bind(TextBlock.ForegroundProperty, waitsWords.GetResourceObservable(TokenKeys.Warning));
        foreach (Button answer in (ReadOnlySpan<Button>)[LandButton, RequestButton])
        {
            answer.HorizontalAlignment = HorizontalAlignment.Stretch;
            answer.HorizontalContentAlignment = HorizontalAlignment.Center;
        }
        LandButton.Classes.Add(StyleClasses.Primary);
        LandButton.Click += (_, _) => Answer(ChangeAnswer.Land);
        RequestButton.Click += (_, _) => Answer(ChangeAnswer.RequestChanges);
        UpdateButton.Classes.Add(StyleClasses.Primary);
        UpdateButton.IsVisible = false;
        UpdateButton.Click += (_, _) =>
        {
            // Sent back with the one instruction a conflict needs: its agent merges, keeps both working and tests again.
            pending.Add(UpdateNote);
            Answer(ChangeAnswer.RequestChanges);
        };
        Decision = new Border
        {
            Classes = { StyleClasses.Card },
            Margin = new Thickness(Gaps.Group, Gaps.Group, Gaps.Group, 0),
            Child = new StackPanel { Spacing = Gaps.Normal, Children = { waitsWords, waitsNote, UpdateButton, LandButton, NoteBox, sendWords, RequestButton } },
        };
        DockPanel.SetDock(Decision, Dock.Top);

        ReusedRows.Use(Files, () =>
        {
            TextBlock mark = new() { Width = ListRow.Height, VerticalAlignment = VerticalAlignment.Center };
            TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            TextBlock counts = ListRow.DetailText();
            DockPanel.SetDock(mark, Dock.Left);
            DockPanel row = new() { Height = ListRow.Height, Children = { mark, counts, name } };
            return row.Showing<ReviewedFile>(file =>
            {
                mark.Text = file.LookedAt ? "✓" : "";
                name.Text = Path.GetFileName(file.File.Path);
                counts.Text = file.File.Kind switch
                {
                    ChangeKind.Added => $"new · +{file.File.Added}",
                    ChangeKind.Deleted => $"gone · −{file.File.Removed}",
                    _ => $"+{file.File.Added} −{file.File.Removed}",
                };
                ToolTip.SetTip(row, file.File.Path);
            });
        });
        Files.SelectionChanged += (_, _) =>
        {
            if (Files.SelectedIndex >= 0)
            {
                IdeErrors.Observe(ShowFileAsync(Files.SelectedIndex));
            }
        };
        TextBlock filesHeading = ListRow.Heading();
        filesHeading.Text = "Files · ↑ ↓ move";
        DockPanel filesSide = new() { Margin = new Thickness(Gaps.Normal) };
        DockPanel.SetDock(filesHeading, Dock.Top);
        filesSide.Children.Add(filesHeading);
        filesSide.Children.Add(Files);

        NoteBox.AcceptsReturn = true;
        NoteBox.TextWrapping = TextWrapping.Wrap;
        NoteBox.MinHeight = ListRow.Height * 3;
        NoteBox.PlaceholderText = "Or say what should change, then Request Changes…";
        sendWords.IsVisible = false;
        TextBlock notesHeading = ListRow.Heading();
        notesHeading.Text = "Your notes";
        // Made once and added again as the side is drawn again, as a control has one parent.
        notesBlock = new StackPanel { Spacing = Gaps.Normal, Children = { notesHeading, notes } };
        // The decision heads the side and scrolls with it, so no card lies over another.
        DockPanel decide = new() { Children = { new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = side } } };
        Children.Add(top);
        Children.Add(new PaneSplit(filesSide, new PaneSplit(diff, decide, "*,1,380"), "230,1,*"));
        Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Editor_Background));
    }

    /// <summary>The way back to the workspace.</summary>
    public Button BackButton { get; } = new() { Name = "BackFromReview" };

    public ListBox Files { get; } = new() { Classes = { StyleClasses.Tree }, Name = "ChangedFiles" };

    public Button LandButton { get; } = new() { Content = "Approve & Land" };

    /// <summary>Request Changes, sending the notes written here.</summary>
    public Button RequestButton { get; } = new() { Content = "Request Changes" };

    /// <summary>Update Its Branch, offered where the change can't land because the current branch moved under it.</summary>
    public Button UpdateButton { get; } = new() { Name = "UpdateBranch", Content = "Update Its Branch" };

    /// <summary>What Update Its Branch tells the agent.</summary>
    public const string UpdateNote = "Merge the branch the change lands on into this one and resolve every conflict, so what landed there and this "
        + "change both keep working; then build with no warnings and run every test.";

    public TextBox NoteBox { get; } = new() { Name = "ChangeNote" };

    /// <summary>Says how landing goes: under way (null), landed as a commit, or why it could not.</summary>
    public void ShowLanding(string? commit, string? refused = null)
    {
        sendWords.IsVisible = true;
        waitsWords.Text = refused is not null ? "It could not land" : commit is null ? "Landing…" : "Landed";
        sendWords.Text = refused ?? (commit is null ? "Making one commit on the branch you have checked out." : $"Landed as {commit[..Math.Min(7, commit.Length)]}. Back to its page…");
        LandButton.IsEnabled = refused is not null;
        RequestButton.IsEnabled = refused is not null;
        UpdateButton.IsEnabled = refused is not null;
        NoteBox.IsEnabled = refused is not null;
        sendWords.Bind(TextBlock.ForegroundProperty, sendWords.GetResourceObservable(refused is null ? TokenKeys.Text : TokenKeys.Error));
    }

    /// <summary>Says how a Request Changes went: sending, sent, or why it could not be.</summary>
    public void ShowSent(string? refused)
    {
        sendWords.IsVisible = true;
        sendWords.Text = refused ?? "Sent back. Its agent builds it again from your words.";
        LandButton.IsEnabled = refused is not null;
        RequestButton.IsEnabled = refused is not null;
        UpdateButton.IsEnabled = refused is not null;
        sendWords.Bind(TextBlock.ForegroundProperty, sendWords.GetResourceObservable(refused is null ? TokenKeys.Text : TokenKeys.Error));
    }

    /// <summary>The decision's card at the top of the right side.</summary>
    public Border Decision { get; }

    /// <summary>The issue whose change shows.</summary>
    public Issue? Issue { get; private set; }

    /// <summary>The files as listed, each with whether the person has looked at it.</summary>
    public IReadOnlyList<ReviewedFile> Listed => Files.ItemsSource as IReadOnlyList<ReviewedFile> ?? [];

    public event EventHandler? BackRequested;

    /// <summary>The person's answer, with every note written here.</summary>
    public event EventHandler<(int Issue, ChangeAnswer Answer, string Notes)>? Answered;

    /// <summary>Shows an issue's change: the files its branch changed, why it would not land (null where it lands cleanly),
    /// its plan's to-dos and the agent's report.</summary>
    public void Show(Issue issue, IReadOnlyList<BranchFile> changed, string? whyNotLanded, Plan? plan, string? report)
    {
        if (Issue?.Id != issue.Id)
        {
            lookedAt.Clear();
            pending.Clear();
            NoteBox.Text = "";
            sendWords.IsVisible = false;
            RequestButton.IsEnabled = true;
            UpdateButton.IsEnabled = true;
            wholeReport = false;
        }
        Issue = issue;
        files = changed;
        title.Text = $"#{issue.Id} {issue.Title}";
        BackButton.Content = $"← #{issue.Id}";
        NoteBox.IsEnabled = true;
        ToolTip.SetTip(title, issue.Title);
        meta.Text = $"{Worktrees.BranchOf(issue.Id)} · {Plural.Of(changed.Count, "file")} · +{changed.Sum(f => f.Added)} −{changed.Sum(f => f.Removed)}";
        stages.Show(issue.State);
        bool waits = issue.State == IssueState.ReviewWaiting;
        waitsWords.Text = waits ? "This change waits for you" : $"This change is {IssueStates.WordOf(issue.State)}";
        waitsNote.Text = !waits ? "" : whyNotLanded ?? $"Approve & Land puts it on the branch you have checked out as one commit, \"#{issue.Id} {issue.Title}\".";
        Decision.Classes.Set(StyleClasses.Waits, waits);
        LandButton.IsVisible = waits;
        LandButton.IsEnabled = whyNotLanded is null;
        // A branch the current one moved under is brought up to date by its agent, one click, rather than by the person's words.
        UpdateButton.IsVisible = waits && whyNotLanded is not null && whyNotLanded.Contains("conflicts", StringComparison.Ordinal);
        ToolTip.SetTip(LandButton, whyNotLanded);
        RequestButton.IsVisible = waits;
        NoteBox.IsVisible = waits;
        ShowSide(plan, report, whyNotLanded);
        ShowFiles();
        if (changed.Count > 0)
        {
            Files.SelectedIndex = Math.Clamp(showing, 0, changed.Count - 1);
        }
        else
        {
            diff.Content = new EmptyState("Its branch changed no file.");
        }
    }

    private void ShowSide(Plan? plan, string? report, string? whyNotLanded)
    {
        side.Children.Clear();
        side.Children.Add(Decision);
        side.Children.Add(Section("Checks",
        [
            report is null ? "○ Tests: no report yet" : report.Contains(IssueRun.TestsPassed, StringComparison.OrdinalIgnoreCase) ? "✓ Tests passed" : "✗ Tests did not pass",
            whyNotLanded is null ? "✓ Lands cleanly on the current branch" : "✗ " + whyNotLanded,
        ]));
        ChangeReport? read = report is null ? null : ChangeReport.Of(report);
        if (read is { WorthALook.Count: > 0 })
        {
            side.Children.Add(new Border { Classes = { StyleClasses.Card, StyleClasses.Worth }, Child = Section(ChangeReport.WorthALookLabel, [.. read.WorthALook.Select(w => "• " + w)]) });
        }
        if (read is { Whole.Length: > 0 })
        {
            side.Children.Add(ReportSection(read));
        }
        IReadOnlyList<(string Step, bool Done)> toDos = plan is null ? [] : PlanFile.ToDosOf(plan);
        if (toDos.Count > 0)
        {
            side.Children.Add(Section("The plan's to-dos", [.. toDos.Select(t => (t.Done ? "✓ " : "○ ") + t.Step)]));
        }
        side.Children.Add(notesBlock);
        ShowNotes();
    }

    /// <summary>What the agent says: its summary, then its whole report read as Markdown once asked for.</summary>
    private StackPanel ReportSection(ChangeReport read)
    {
        TextBlock heading = ListRow.Heading();
        heading.Text = "What the agent says";
        StackPanel section = new() { Spacing = Gaps.Normal, Children = { heading } };
        if (wholeReport || read.Summary.Length == 0)
        {
            Markdown.Render([.. Markdown.Parse(read.Whole)], section, browse);
        }
        else
        {
            section.Children.Add(new TextBlock { Text = Plainly.Line(read.Summary), TextWrapping = TextWrapping.Wrap });
        }
        if (read.Summary.Length > 0)
        {
            Button more = new() { Classes = { StyleClasses.Link }, Content = wholeReport ? "Show less" : "Read the whole report" };
            more.Click += (_, _) =>
            {
                wholeReport = !wholeReport;
                int at = side.Children.IndexOf(section);
                side.Children[at] = ReportSection(read);
            };
            section.Children.Add(more);
        }
        return section;
    }

    private static StackPanel Section(string title, IEnumerable<string> lines)
    {
        TextBlock heading = ListRow.Heading();
        heading.Text = title;
        StackPanel section = new() { Spacing = Gaps.Tight, Children = { heading } };
        foreach (string line in lines)
        {
            section.Children.Add(new TextBlock { Classes = { StyleClasses.Caption }, Text = line, TextWrapping = TextWrapping.Wrap });
        }
        return section;
    }

    private void ShowFiles()
    {
        int chosen = Files.SelectedIndex;
        Files.ItemsSource = files.Select(f => new ReviewedFile(f, lookedAt.Contains(f.Path))).ToList();
        if (chosen >= 0 && chosen < files.Count)
        {
            Files.SelectedIndex = chosen;
        }
        looked.Text = files.Count == 0 ? "" : $"Looked at {lookedAt.Count} of {Plural.Of(files.Count, "file")}";
    }

    private async Task ShowFileAsync(int at)
    {
        if (Issue is not { } issue || at >= files.Count)
        {
            return;
        }
        showing = at;
        BranchFile file = files[at];
        diff.Content = await diffOf(issue.Id, file) ?? new EmptyState($"{file.Path} could not be read from its branch.");
        if (lookedAt.Add(file.Path))
        {
            ShowFiles();
        }
    }

    private void ShowNotes()
    {
        notes.Children.Clear();
        foreach (string note in pending)
        {
            notes.Children.Add(new Border { Classes = { StyleClasses.Card }, Child = new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap } });
        }
        RequestButton.Content = "Request Changes";
        notesBlock.IsVisible = pending.Count > 0;
    }

    private void AddNote()
    {
        if ((NoteBox.Text ?? "").Trim() is not { Length: > 0 } words)
        {
            return;
        }
        string on = Files.SelectedItem is ReviewedFile file ? $"On {file.File.Path}: " : "";
        pending.Add(on + words.ReplaceLineEndings(" "));
        NoteBox.Text = "";
        ShowNotes();
    }

    private void Answer(ChangeAnswer answer)
    {
        if (Issue is not { } issue)
        {
            return;
        }
        if (answer == ChangeAnswer.RequestChanges)
        {
            if ((NoteBox.Text ?? "").Trim().Length > 0)
            {
                AddNote();
            }
            if (pending.Count == 0)
            {
                ShowSent("Say what should change in the box first: its agent builds again from your words.");
                LandButton.IsEnabled = true;
                NoteBox.Focus();
                return;
            }
            sendWords.IsVisible = true;
            sendWords.Text = "Sending it back…";
            RequestButton.IsEnabled = false;
            LandButton.IsEnabled = false;
            UpdateButton.IsEnabled = false;
        }
        Answered?.Invoke(this, (issue.Id, answer, string.Join(" ", pending)));
        if (answer == ChangeAnswer.RequestChanges)
        {
            pending.Clear();
            ShowNotes();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        bool typing = e.Source is TextBox;
        if (e.KeyModifiers == KeyModifiers.None && e.Key == Key.Escape)
        {
            BackRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }
        if (!typing && e.KeyModifiers == KeyModifiers.None && e.Key is Key.J or Key.K or Key.Down or Key.Up && files.Count > 0)
        {
            int step = e.Key is Key.J or Key.Down ? 1 : -1;
            Files.SelectedIndex = Math.Clamp(Files.SelectedIndex + step, 0, files.Count - 1);
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }
}
