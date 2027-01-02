using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.Conversion;

/// <summary>What a step's dialog says beside its look: its title, its button, and how a look sums up; and what is said as it is made, an upgrade's where a step says no other.</summary>
public sealed record StepWording(Words Title, Words Make, Func<SolutionPlan, Words> About)
{
    /// <summary>What it is as Undo names it.</summary>
    public Words Command { get; init; } = StepWords.UpgradeCommand;

    /// <summary>What of the plans agreed to is counted as changed: the projects, unless a step says otherwise.</summary>
    public Func<IReadOnlyList<ProjectPlan>, int> Counted { get; init; } = agreed => agreed.Count;

    public Func<int, Words> Made { get; init; } = count => StepWords.Converted(count);

    public Func<int, Words> Built { get; init; } = count => StepWords.ConvertedBuilt(count);

    public Func<int, Words> NotBuilt { get; init; } = count => StepWords.ConvertedNotBuilt(count);

    public Func<Words, Words> NotMade { get; init; } = why => StepWords.NotConverted(why);

    /// <summary>What proves the change once it is written, before its projects are built as always: null where it held, else what is said of where it didn't; null for a step with none.</summary>
    public Func<MainWindow, IReadOnlyList<ProjectPlan>, Task<Words?>>? Proves { get; init; }

    /// <summary>What goes on from the step once its projects have built; null for one that ends there.</summary>
    public Action<MainWindow>? Follows { get; init; }

    /// <summary>The title of a file's comparison, and what stands over the side it will be.</summary>
    public Func<string, Words> DiffTitle { get; init; } = file => StepWords.DiffTitle(file);

    public Words Then { get; init; } = StepWords.DiffThen;
}

/// <summary>The look at a step of moving a solution on (<see cref="ISolutionStep"/>), before anything is written: each project
/// with a box to leave it out, under it what would change and why, with a box where a change may be left out, and what a
/// person has to look at; or why the project stays as it is. Each file it would write opens as a diff. A box ticked or
/// cleared looks again, as one project's change may need another's. It closes with the plans agreed to, or null.</summary>
public sealed class SolutionStepDialog : IdeWindow
{
    private readonly StepWording wording;
    private readonly Func<PlanChoices, CancellationToken, Task<SolutionPlan>> look;
    private readonly Action<Window, PlannedWrite> showDiff;
    private readonly TextBlock about = new WrappingWords { Classes = { StyleClasses.Muted } };
    private readonly StackPanel rows = new() { Spacing = Gaps.Group, Margin = new Thickness(0, 0, Gaps.Wide, 0) };
    private readonly CancellationTokenSource closed = new();
    private readonly HashSet<string> leftOut = new(PathNames.Comparer);
    private readonly Dictionary<(string Project, string Change), bool> taken = [];
    private readonly FormDropDown release = new();
    private readonly Control releaseRow;
    private IReadOnlyList<int> offered = [];
    private int? major;
    private int looks;

    /// <summary>The most notes of a project's shown here; Problems lists them all.</summary>
    private const int NotesShown = 6;

    public SolutionStepDialog(StepWording wording, Func<PlanChoices, CancellationToken, Task<SolutionPlan>> look, Action<Window, PlannedWrite> showDiff)
    {
        this.wording = wording;
        this.look = look;
        this.showDiff = showDiff;
        this[ShownWords.TitleProperty] = wording.Title;
        Width = DialogWidths.Wide;
        Height = 560;
        MinWidth = 480;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Make = DialogFooter.Default(wording.Make);
        Make.Click += (_, _) => Close(Agreed);
        about[ShownWords.TextProperty] = StepWords.Looking;
        ToolButtons.Grey(Make, StepWords.Looking);
        FormRows.Scope(this);
        releaseRow = FormRows.Of(StepWords.ReleaseLabel, release);
        releaseRow.IsVisible = false;
        releaseRow.Margin = new Thickness(0, 0, 0, Gaps.Group);
        DockPanel.SetDock(releaseRow, Dock.Top);
        release.SelectionChanged += (_, _) =>
        {
            if (release.SelectedIndex >= 0 && release.SelectedIndex < offered.Count && offered[release.SelectedIndex] != major)
            {
                major = offered[release.SelectedIndex];
                IdeErrors.Observe(LookAsync());
            }
        };
        Content = DialogFooter.Headed(wording.Title, about,
            new DockPanel { Children = { releaseRow, new ScrollViewer { Content = rows, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled } } },
            DialogFooter.OkCancel(Make, () => Close(null)));
        Opened += (_, _) => IdeErrors.Observe(LookAsync());
        Closed += (_, _) => closed.Cancel();
    }

    public Button Make { get; }

    /// <summary>The .NET the projects move to, where the step moves any.</summary>
    public ComboBox Release => release;

    /// <summary>What the last look made of each project; none until the first has ended.</summary>
    public IReadOnlyList<ProjectPlan> Plans => Looked.Projects;

    /// <summary>The last look whole.</summary>
    public SolutionPlan Looked { get; private set; } = new([]);

    /// <summary>The projects it would write, as agreed to.</summary>
    public IReadOnlyList<ProjectPlan> Agreed => [.. Plans.Where(p => p.Writes.Count > 0)];

    /// <summary>The box of a project, or of one of its changes that may be left out; null where it shows none.</summary>
    public CheckBox? BoxOf(string project, string? change = null) => rows.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault(b => Equals(b.Tag, (project, change)));

    private async Task LookAsync()
    {
        int asked = ++looks;
        ToolButtons.Grey(Make, StepWords.Looking);
        SolutionPlan looked;
        try
        {
            looked = await look(new PlanChoices(leftOut.ToHashSet(PathNames.Comparer), new Dictionary<(string, string), bool>(taken)) { Major = major }, closed.Token);
        }
        catch (OperationCanceledException) when (closed.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ProjectHostFailed)
        {
            ShownWords.Set(about, TextBlock.TextProperty, RefusedException.Of(error));
            return;
        }
        // A look asked since shows what the person ticked last.
        if (asked != looks)
        {
            return;
        }
        Looked = looked;
        if (!offered.SequenceEqual(looked.Offered))
        {
            (offered, major) = (looked.Offered, looked.Major);
            release.ItemsSource = DropDown.Choices([.. offered.Select(m => ModernProject.IsLongTerm(m) ? StepWords.ReleaseLongTerm(ModernProject.Release(m)) : ModernProject.Release(m))]);
            release.SelectedIndex = major is { } chosen ? offered.ToList().IndexOf(chosen) : -1;
        }
        releaseRow.IsVisible = offered.Count > 0;
        Lay();
    }

    private void Lay()
    {
        object? keyed = (FocusManager?.GetFocusedElement() as Control)?.Tag;
        ShownWords.Set(about, TextBlock.TextProperty, wording.About(Looked));
        rows.Children.Clear();
        rows.Children.AddRange(Plans.Select(Row));
        ToolButtons.Grey(Make, Agreed.Count > 0 ? null : StepWords.NothingTicked);
        if (keyed is not null)
        {
            rows.UpdateLayout();
            rows.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Focusable && keyed.Equals(c.Tag))?.Focus();
        }
    }

    /// <summary>A project's name with its box and its files, and what is said of it under them, in from the name.</summary>
    private StackPanel Row(ProjectPlan plan)
    {
        // A box only where something would be written.
        bool stays = plan.Left is not null || plan.Writes.Count == 0;
        Control name = stays && !leftOut.Contains(plan.Project)
            ? new TextBlock { [ShownWords.TextProperty] = Words.Verbatim(plan.Name), Classes = { StyleClasses.PaneTitle }, VerticalAlignment = VerticalAlignment.Center }
            : Box(plan.Project, null, Words.Verbatim(plan.Name), !leftOut.Contains(plan.Project));
        WrapPanel files = new() { ItemSpacing = Gaps.Wide, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (PlannedWrite write in plan.Writes.Where(w => w.After is not null))
        {
            Words file = Words.Verbatim(Path.GetFileName(write.Path));
            Button link = new() { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = file, Tag = write.Path };
            ShownWords.Set(link, ToolTip.TipProperty, StepWords.ShowDiffOf(file));
            link.Click += (_, _) => showDiff(this, write);
            files.Children.Add(link);
        }
        DockPanel.SetDock(files, Dock.Right);
        StackPanel row = new() { Spacing = Gaps.Tight, Children = { new DockPanel { Children = { files, name } } } };
        if (plan.Left is { } why)
        {
            row.Children.Add(Said(plan.LeftLine is { } line ? StepWords.AtLine(line: line, what: why) : why, muted: true));
        }
        foreach (PlannedChange change in plan.Changes)
        {
            row.Children.Add(In(change.Optional ? Box(change.With ?? plan.Project, change.Id, change.What, change.Chosen, change.Why) : Reasoned(new WrappingWords { [ShownWords.TextProperty] = change.What }, change.Why)));
        }
        // What surely fails first and what is only to be known last, the rest left to Problems.
        List<PlannedNote> notes = [.. plan.Notes.OrderByDescending(n => n.Breaks).ThenBy(n => n.IsTold)];
        foreach (PlannedNote note in notes.Take(notes.Count > NotesShown ? NotesShown - 1 : NotesShown))
        {
            DockPanel noted = new() { Margin = ListRow.Indent(1) };
            Avalonia.Controls.PathIcon mark = note.IsTold ? Banner.InfoMark() : Banner.WarningMark();
            DockPanel.SetDock(mark, Dock.Left);
            noted.Children.Add(mark);
            noted.Children.Add(new WrappingWords { [ShownWords.TextProperty] = Placed(plan, note) });
            row.Children.Add(noted);
        }
        if (notes.Count > NotesShown)
        {
            row.Children.Add(Said(StepWords.MoreInProblems(notes.Count - NotesShown + 1), muted: true));
        }
        return row;
    }

    /// <summary>A note after its line, and its file where that isn't the project's own.</summary>
    private static Words Placed(ProjectPlan plan, PlannedNote note) => note.Line <= 0 ? note.What
        : PathNames.Same(note.Path, plan.Project) ? StepWords.AtLine(line: note.Line, what: note.What)
        : StepWords.AtFileLine(file: Path.GetFileName(note.Path), line: note.Line, what: note.What);

    private static T In<T>(T said) where T : Control
    {
        said.Margin = ListRow.Indent(1);
        return said;
    }

    private static TextBlock Said(Words words, bool muted = false)
    {
        TextBlock said = In(new WrappingWords { [ShownWords.TextProperty] = words });
        if (muted)
        {
            said.Classes.Add(StyleClasses.Muted);
        }
        return said;
    }

    /// <summary>What changes with why under it, where that isn't plain.</summary>
    private static Control Reasoned(TextBlock what, Words? why) => why is null ? what : new StackPanel { Spacing = Gaps.Hair, Children = { what, MutedText.CaptionWrapped(why) } };

    /// <summary>A box that leaves a project or a change out once cleared, and looks again.</summary>
    private CheckBox Box(string project, string? change, Words said, bool ticked, Words? why = null)
    {
        TextBlock words = new WrappingWords { [ShownWords.TextProperty] = said };
        if (change is null)
        {
            words.Classes.Add(StyleClasses.PaneTitle);
        }
        Control content = Reasoned(words, why);
        // The square stands in the middle of a field's height, which one line of words does by itself.
        content.Margin = new Thickness(0, why is null ? 0 : Gaps.Small, 0, 0);
        CheckBox box = new() { IsChecked = ticked, Tag = (project, change), Content = content };
        ShownWords.Set(box, AutomationProperties.NameProperty, said);
        box.IsCheckedChanged += (_, _) =>
        {
            bool takes = box.IsChecked == true;
            if (change is not null)
            {
                taken[(project, change)] = takes;
            }
            else if (takes)
            {
                leftOut.Remove(project);
            }
            else
            {
                leftOut.Add(project);
            }
            IdeErrors.Observe(LookAsync());
        };
        return box;
    }
}
