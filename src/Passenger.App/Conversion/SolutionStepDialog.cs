using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.Conversion;

/// <summary>What a step's dialog says beside its look: its title, its button, and how a look sums up.</summary>
public sealed record StepWording(Words Title, Words Make, Func<IReadOnlyList<ProjectPlan>, Words> About);

/// <summary>The look at a step of moving a solution on (<see cref="ISolutionStep"/>), before anything is written: each project
/// with a box to leave it out, under it what would change and why, with a box where a change may be left out, and what a
/// person has to look at; or why the project stays as it is. Each file it would write opens as a diff. A box ticked or
/// cleared looks again, as one project's change may need another's. It closes with the plans agreed to, or null.</summary>
public sealed class SolutionStepDialog : IdeWindow
{
    private readonly StepWording wording;
    private readonly Func<PlanChoices, CancellationToken, Task<IReadOnlyList<ProjectPlan>>> look;
    private readonly Action<Window, PlannedWrite> showDiff;
    private readonly TextBlock about = new WrappingWords { Classes = { StyleClasses.Muted } };
    private readonly StackPanel rows = new() { Spacing = Gaps.Group, Margin = new Thickness(0, 0, Gaps.Wide, 0) };
    private readonly CancellationTokenSource closed = new();
    private readonly HashSet<string> leftOut = new(PathNames.Comparer);
    private readonly Dictionary<(string Project, string Change), bool> taken = [];
    private int looks;

    public SolutionStepDialog(StepWording wording, Func<PlanChoices, CancellationToken, Task<IReadOnlyList<ProjectPlan>>> look, Action<Window, PlannedWrite> showDiff)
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
        Content = DialogFooter.Headed(wording.Title, about,
            new ScrollViewer { Content = rows, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
            DialogFooter.OkCancel(Make, () => Close(null)));
        Opened += (_, _) => IdeErrors.Observe(LookAsync());
        Closed += (_, _) => closed.Cancel();
    }

    public Button Make { get; }

    /// <summary>What the last look made of each project; none until the first has ended.</summary>
    public IReadOnlyList<ProjectPlan> Plans { get; private set; } = [];

    /// <summary>The projects it would write, as agreed to.</summary>
    public IReadOnlyList<ProjectPlan> Agreed => [.. Plans.Where(p => p.Writes.Count > 0)];

    /// <summary>The box of a project, or of one of its changes that may be left out; null where it shows none.</summary>
    public CheckBox? BoxOf(string project, string? change = null) => rows.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault(b => Equals(b.Tag, (project, change)));

    private async Task LookAsync()
    {
        int asked = ++looks;
        ToolButtons.Grey(Make, StepWords.Looking);
        IReadOnlyList<ProjectPlan> plans;
        try
        {
            plans = await look(new PlanChoices(leftOut.ToHashSet(PathNames.Comparer), new Dictionary<(string, string), bool>(taken)), closed.Token);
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
        Plans = plans;
        Lay();
    }

    private void Lay()
    {
        object? keyed = (FocusManager?.GetFocusedElement() as Control)?.Tag;
        ShownWords.Set(about, TextBlock.TextProperty, wording.About(Plans));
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
        bool stays = plan.Left is not null;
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
            row.Children.Add(change.Optional ? In(Box(plan.Project, change.Id, change.What, change.Chosen)) : Said(change.What));
            if (change.Why is { } reason)
            {
                TextBlock because = MutedText.CaptionWrapped(reason);
                because.Margin = ListRow.Indent(change.Optional ? 3 : 2);
                row.Children.Add(because);
            }
        }
        foreach (PlannedNote note in plan.Notes)
        {
            DockPanel noted = new() { Margin = ListRow.Indent(1) };
            Avalonia.Controls.PathIcon mark = Banner.WarningMark();
            DockPanel.SetDock(mark, Dock.Left);
            noted.Children.Add(mark);
            noted.Children.Add(new WrappingWords { [ShownWords.TextProperty] = StepWords.AtLine(line: note.Line, what: note.What) });
            row.Children.Add(noted);
        }
        return row;
    }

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

    /// <summary>A box that leaves a project or a change out once cleared, and looks again.</summary>
    private CheckBox Box(string project, string? change, Words said, bool ticked)
    {
        TextBlock words = new WrappingWords { [ShownWords.TextProperty] = said };
        if (change is null)
        {
            words.Classes.Add(StyleClasses.PaneTitle);
        }
        CheckBox box = new() { IsChecked = ticked, Tag = (project, change), Content = words };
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
