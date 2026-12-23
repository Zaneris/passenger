using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Debugging;

/// <summary>A row of Attach to Process: a .NET program, or the heading over a group of them.</summary>
public sealed record AttachRow(DotnetProcess? Process, Words? Heading = null);

/// <summary>Where the programs Attach to Process lists run: anywhere, on this machine, in any container, or in one
/// container (<see cref="AttachScope.Container"/>).</summary>
public enum AttachWhere
{
    Anywhere,
    ThisMachine,
    Containers,
    Container,
}

/// <summary>Attach to Process's choice of where the programs it lists run, the container named for one container's.</summary>
public sealed record AttachScope(AttachWhere Where, string? Container = null)
{
    public static AttachScope Anywhere { get; } = new(AttachWhere.Anywhere);

    /// <summary>Whether a program runs where the choice says.</summary>
    public bool Holds(DotnetProcess process) => Where switch
    {
        AttachWhere.ThisMachine => process.Container is null,
        AttachWhere.Containers => process.Container is not null,
        AttachWhere.Container => process.Container == Container,
        _ => true,
    };

    /// <summary>Where, as the list says it when nothing runs there.</summary>
    public Words Said => Where switch
    {
        AttachWhere.ThisMachine => DebuggingWords.OnThisMachine,
        AttachWhere.Containers => DebuggingWords.InAContainer,
        AttachWhere.Container => DebuggingWords.InContainer(Container ?? string.Empty),
        _ => DebuggingWords.Anywhere,
    };
}

/// <summary>What the program chosen in Attach to Process's dialog is for: the debugger (Attach to Process), or the
/// profiler (Attach Profiler's choice among the containers' programs).</summary>
public enum AttachPurpose
{
    Debugger,
    Profiler,
}

/// <summary>Attach to Process: the .NET programs running on this machine that the debugger can attach to, each by its
/// executable, process id, user and command line, those attached to before in this window first under Recently
/// attached, then those in the engine's running containers under each container (what to know first after the command
/// line; one no debugger can attach to says why, and Attach stays off for it). The search box narrows them by any of
/// those or a container's name as it is typed, its Sort and Filter to those of this machine, of the containers or of one
/// container (<see cref="Scope"/>), the arrow keys choose among the rows left, and Enter, a double-click or Attach with .NET
/// Debugger closes it with the program chosen (null when cancelled). Refresh lists them again, for a program started
/// since it opened. For the profiler it is titled and its button named Attach Profiler
/// (<see cref="AttachPurpose"/>).</summary>
public sealed class AttachToProcessDialog : IdeWindow
{
    private const string Columns = "220,90,110,*";

    /// <summary>Where a cell's words start in its column.</summary>
    private const double CellInset = Gaps.Tight;

    private readonly Func<Task<IReadOnlyList<DotnetProcess>>> list;
    private readonly Func<DotnetProcess, bool> recent;
    private readonly ListBox rows;
    private readonly EmptyState empty;
    private readonly Button attach;
    private IReadOnlyList<DotnetProcess>? listed;
    private AttachScope scope;

    /// <param name="scope">Where the programs listed at first run, as the window last chose.</param>
    public AttachToProcessDialog(Func<Task<IReadOnlyList<DotnetProcess>>> list, Func<DotnetProcess, bool> recent, string search = "",
        AttachPurpose purpose = AttachPurpose.Debugger, AttachScope? scope = null)
    {
        this.list = list;
        this.recent = recent;
        this.scope = scope ?? AttachScope.Anywhere;
        Purpose = purpose;
        ShownWords.Set(this, TitleProperty, purpose == AttachPurpose.Profiler ? DebuggingWords.AttachProfilerTitle : DebuggingWords.AttachToProcessTitle);
        Width = DialogWidths.Workspace;
        Height = 520;
        MinWidth = 560;
        MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Search = SearchBox.Of(DebuggingWords.SearchProcesses, DebuggingWords.SearchProcessesPlaceholder);
        Search.Text = search;
        TypedText.Hear(Search, ShowRows);
        Search.AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        Button refresh = ToolButtons.Of(IconKeys.Rerun, DebuggingWords.RefreshProcesses, () => IdeErrors.Observe(RefreshAsync()));
        refresh.Margin = new Thickness(Gaps.Small, 0, 0, 0);
        refresh.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(refresh, Dock.Right);
        Places = new ToolWindows.FilterMenu(DebuggingWords.ShowProcessesRunning, PlaceItems);
        Places.Narrowed = this.scope.Where != AttachWhere.Anywhere;
        Places.Inside(Search);
        DockPanel top = new() { [DockPanel.DockProperty] = Dock.Top, Margin = new Thickness(0, 0, 0, Gaps.Wide), Children = { refresh, Search } };

        ColumnTitles titles = ColumnTitles.Of(Columns, [DebuggingWords.ExecutableColumn, DebuggingWords.ProcessIdColumn, DebuggingWords.UserColumn, DebuggingWords.CommandLineColumn], ColumnTitles.OverList, CellInset);

        rows = new ListBox { Classes = { StyleClasses.Tree } };
        ReusedRows.Use(rows, Row);
        ListRow.Headings(rows, item => item is AttachRow { Process: null });
        ListKeys.Act(rows, new ListActs { Open = Attach, Keys = e => ListKeys.Move(rows, e, i => Rows[i].Process is not null) });
        rows.SelectionChanged += (_, _) => GreyAttach();
        empty = new EmptyState(DebuggingWords.LookingForProcesses);
        Border table = new()
        {
            Classes = { StyleClasses.Framed },
            ClipToBounds = true,
            Child = new DockPanel { Children = { titles, new Panel { Children = { rows, empty } } } },
        };

        attach = new Button { [ShownWords.ContentProperty] = purpose == AttachPurpose.Profiler ? DebuggingWords.AttachProfilerTitle : DebuggingWords.AttachWithDebugger, Classes = { StyleClasses.Primary } };
        GreyAttach();
        attach.Click += (_, _) => Attach();
        Content = DialogFooter.Page(new DockPanel { [DialogFooter.InsetProperty] = true, Children = { top, table } }, DialogFooter.OkCancel(attach, () => Close(null)));
        FirstKeys = Search;
        Listed = RefreshAsync();
    }

    /// <summary>The search box, which narrows the rows as it is typed.</summary>
    public TextBox Search { get; }

    /// <summary>The search it opens with goes on from its end, as typed.</summary>
    protected override void KeysTaken(Control taken)
    {
        Search.CaretIndex = Search.Text?.Length ?? 0;
        Search.ClearSelection();
    }

    /// <summary>The choice of where the programs listed run, beside the search.</summary>
    public ToolWindows.FilterMenu Places { get; }

    /// <summary>Where the programs listed run; a change lists them again at once.</summary>
    public AttachScope Scope
    {
        get => scope;
        set
        {
            scope = value;
            Places.Narrowed = value.Where != AttachWhere.Anywhere;
            ShowRows();
            ScopeChanged?.Invoke(this, value);
        }
    }

    /// <summary>Raised as the person chooses where the programs listed run, for the window to open with next time.</summary>
    public event EventHandler<AttachScope>? ScopeChanged;

    /// <summary>What the program chosen is attached to.</summary>
    public AttachPurpose Purpose { get; }

    /// <summary>The programs listed now, in their order, what the search leaves.</summary>
    public IReadOnlyList<DotnetProcess> Shown => [.. Rows.Select(r => r.Process).OfType<DotnetProcess>()];

    /// <summary>Every row as listed, the group headings among them.</summary>
    public IReadOnlyList<AttachRow> Rows => rows.ItemsSource as IReadOnlyList<AttachRow> ?? [];

    /// <summary>The program chosen, which Attach attaches to.</summary>
    public DotnetProcess? Chosen => (rows.SelectedItem as AttachRow)?.Process;

    /// <summary>Attach greyed, saying why, while no process is chosen or the one chosen cannot be attached to.</summary>
    private void GreyAttach() => ToolButtons.Grey(attach, Chosen is { } chosen ? chosen.WhyNot : Refusals.NoRowChosen);

    /// <summary>The last listing, done once the programs are shown.</summary>
    public Task Listed { get; private set; }

    /// <summary>What the list says when it shows no program: still looking, none running, or none the search finds.</summary>
    public string? Placeholder => empty.IsVisible ? empty.Text : null;

    /// <summary>Chooses a program's row, as a click does: this machine's by its process id, or a container's by its name and
    /// the program's command line there.</summary>
    public void Choose(int processId) => rows.SelectedItem = Rows.FirstOrDefault(r => r.Process is { Container: null } p && p.Id == processId);

    /// <summary>Chooses a container's program, by the container and what its command line holds.</summary>
    public void Choose(string container, string commandLine) =>
        rows.SelectedItem = Rows.FirstOrDefault(r => r.Process is { } p && p.Container == container && p.CommandLine.Contains(commandLine, StringComparison.Ordinal));

    /// <summary>Closes with the program chosen, as Attach with .NET Debugger does; one no debugger can attach to stays.</summary>
    public void Attach()
    {
        if (Chosen is { WhyNot: null } chosen)
        {
            Close(chosen);
        }
    }

    /// <summary>Lists the programs again, the one chosen kept while it runs.</summary>
    public Task RefreshAsync() => Listed = Refresh();

    private async Task Refresh()
    {
        listed = await list();
        ShowRows();
    }

    /// <summary>The rows the search leaves: those attached to before under Recently attached, then the others, with no
    /// headings when none was.</summary>
    private void ShowRows()
    {
        if (listed is null)
        {
            return;
        }
        string typed = Search.Text?.Trim() ?? string.Empty;
        List<DotnetProcess> found = [.. listed.Where(p => scope.Holds(p) && p.Matches(typed))];
        List<DotnetProcess> before = [.. found.Where(recent)];
        List<DotnetProcess> local = [.. found.Except(before).Where(p => p.Container is null)];
        List<IGrouping<string, DotnetProcess>> containers = [.. found.Except(before).Where(p => p.Container is not null).GroupBy(p => p.Container!)];
        List<AttachRow> shown = [];
        if (before.Count > 0)
        {
            shown.Add(new AttachRow(null, DebuggingWords.RecentlyAttached));
            shown.AddRange(before.Select(p => new AttachRow(p)));
        }
        if (local.Count > 0)
        {
            if (before.Count > 0 || containers.Count > 0)
            {
                shown.Add(new AttachRow(null, before.Count > 0 ? DebuggingWords.OtherProcesses : DebuggingWords.ThisMachineHeading));
            }
            shown.AddRange(local.Select(p => new AttachRow(p)));
        }
        foreach (IGrouping<string, DotnetProcess> container in containers)
        {
            // Its programs' ids there are known once Passenger's tools are in it, which attaching copies in: said before it does.
            shown.Add(new AttachRow(null, container.Any(p => p.Id == 0) ? DebuggingWords.ContainerCopiesTools(container.Key ?? string.Empty, Containers.ContainerTools.Copied)
                : DebuggingWords.ContainerHeading(container.Key ?? string.Empty)));
            shown.AddRange(container.Select(p => new AttachRow(p)));
        }
        DotnetProcess? kept = Chosen;
        rows.ItemsSource = shown;
        rows.SelectedItem = shown.FirstOrDefault(r => r.Process is { } p && kept is not null && p.Id == kept.Id && p.Container == kept.Container && p.CommandLine == kept.CommandLine)
            ?? shown.FirstOrDefault(r => r.Process is { WhyNot: null });
        GreyAttach();
        bool there = listed.Any(scope.Holds);
        empty.Say(there && typed.Length > 0 ? scope.Where == AttachWhere.Anywhere ? DebuggingWords.NoProcessMatches(typed) : DebuggingWords.NoProcessThereMatches(scope.Said, typed)
            : listed.Count > 0 ? DebuggingWords.NoProcessRuns(scope.Said)
            : Purpose == AttachPurpose.Profiler ? DebuggingWords.NothingToProfile
            : DebuggingWords.NoProcesses);
        empty.IsVisible = found.Count == 0;
        if (rows.SelectedItem is { } selected)
        {
            rows.ScrollIntoView(selected);
        }
    }

    /// <summary>The choices of where the programs listed run: anywhere, this machine, any container, then each container
    /// running a program (the one chosen too, while none of its programs is listed).</summary>
    private IReadOnlyList<Control> PlaceItems()
    {
        List<Control> items =
        [
            MenuChoice.Of(DebuggingWords.AllProcesses, scope.Where == AttachWhere.Anywhere, () => Scope = AttachScope.Anywhere),
            MenuChoice.Of(DebuggingWords.ThisMachineChoice, scope.Where == AttachWhere.ThisMachine, () => Scope = new AttachScope(AttachWhere.ThisMachine)),
            MenuChoice.Of(DebuggingWords.AllContainers, scope.Where == AttachWhere.Containers, () => Scope = new AttachScope(AttachWhere.Containers)),
        ];
        string[] containers = [.. (listed ?? []).Select(p => p.Container).OfType<string>()
            .Concat(scope.Container is { } chosen ? [chosen] : []).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase)];
        if (containers.Length > 0)
        {
            items.Add(new Separator());
        }
        foreach (string container in containers)
        {
            items.Add(MenuChoice.Of(DebuggingWords.ContainerHeading(container), scope.Where == AttachWhere.Container && scope.Container == container,
                () => Scope = new AttachScope(AttachWhere.Container, container)));
        }
        return items;
    }

    /// <summary>The arrows move among the programs from the search box as in the list, past the headings; Enter attaches.</summary>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        switch (e.Key)
        {
            case Key.Enter:
                Attach();
                e.Handled = true;
                break;
            case Key.Up or Key.Down or Key.PageUp or Key.PageDown when ListKeys.Move(rows, e, i => Rows[i].Process is not null):
                e.Handled = true;
                break;
        }
    }

    /// <summary>A row for whichever heading or program the list hands its container: a group's heading, or a program's
    /// name, id, user and command line, its secrets masked (why it cannot be attached to, or what to know first, after it
    /// and in its tip).</summary>
    private static Control Row()
    {
        TextBlock heading = ListRow.Heading();
        TextBlock name = Cell(0, muted: false);
        TextBlock id = Cell(1, muted: false);
        TextBlock user = Cell(2, muted: true);
        TextBlock line = Cell(3, muted: true);
        Func<string, string> masked = Containers.ContainerSecrets.CommandLines();
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions(Columns), Height = ListRow.Height, Children = { name, id, user, line } };
        Panel row = new() { Children = { heading, grid } };
        return row.Showing<AttachRow>(shown =>
        {
            heading.IsVisible = shown.Process is null;
            grid.IsVisible = shown.Process is not null;
            ShownWords.Set(heading, TextBlock.TextProperty, shown.Heading);
            if (shown.Process is not { } process)
            {
                return;
            }
            name.Text = process.Known ?? process.Name;
            id.Text = process.Id == 0 ? string.Empty : process.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            user.Text = process.User;
            Words? said = process.WhyNot ?? process.Note;
            Words shownLine = Words.Verbatim(masked(process.CommandLine));
            ShownWords.Set(line, TextBlock.TextProperty, said is null ? shownLine : DebuggingWords.CommandLineNoted(shownLine, said));
            ShownWords.Set(line, ToolTip.TipProperty, said is null ? shownLine : DebuggingWords.CommandLineNotedTip(shownLine, said));
        });
    }

    private static TextBlock Cell(int column, bool muted)
    {
        TextBlock cell = new()
        {
            [Grid.ColumnProperty] = column,
            Margin = new Thickness(CellInset, 0, Gaps.Wide, 0),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        if (muted)
        {
            cell.Classes.Add(StyleClasses.Muted);
        }
        return cell;
    }
}
