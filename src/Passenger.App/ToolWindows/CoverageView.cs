using System.Globalization;
using Avalonia.Controls;
using Passenger.App.Testing;
using Passenger.App.Tables;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>The Coverage window: what the last run with coverage measured, by project, namespace, type and member, each with
/// the share of its lines the tests ran and the share of its branches they took (how many of how many in its tip), sorted by
/// any column and narrowed by the filter's words as Code Metrics' are (<see cref="MeasuredTree{TNode}"/>); a row's member or
/// type is gone to by Enter, F4 or a double-click. Its side bar runs every test with coverage, exports the coverage as
/// Cobertura and clears it. Its summary says what the coverage came to and what it left out (tests run where it is not
/// measured).</summary>
public sealed class CoverageView : DockPanel
{
    private const double LinesWidth = 52;
    private const double BranchesWidth = 68;

    private readonly MeasuredTree<CoverageNode> tree;
    private readonly EmptyState placeholder;
    private readonly TextBox filter = SearchBox.Finding(ToolWindowWords.FilterCoverage);
    private readonly TextBlock summary = MutedText.Summary();
    private readonly Control table;
    private CoverageReport? report;

    public CoverageView()
    {
        tree = new MeasuredTree<CoverageNode>(Columns, node => node.Children, new TreeLook<CoverageNode>
        {
            FullName = node => node.FullName,
            Badge = node => KindBadges.Of(node.Kind),
            Tip = node => node.Path is { } path
                ? ToolWindowWords.CoveredAtTip(node.FullName, string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(path)}:{node.Line}"), node.Counts.LinesShown, node.Counts.BranchesShown)
                : ToolWindowWords.CoveredTip(node.FullName, node.Counts.LinesShown, node.Counts.BranchesShown),
            Open = row =>
            {
                GoToRequested?.Invoke(this, row.Node);
                return row.Node.Path is not null;
            },
            Menu = node =>
            [
                ListMenus.Source(() => GoToRequested?.Invoke(this, node), node.Path is null ? Refusals.CoverageUnplaced : null),
                ListMenus.Item(SharedWords.CopyName, () => IdeErrors.Observe(ClipboardText.CopyAsync(this, node.Name))),
            ],
            Named = ToolWindowTitles.Coverage,
        });
        TypedText.Hear(filter, () => tree.Filter(filter.Text ?? string.Empty));
        ListFilter.Over(filter, tree.List);
        tree.Listed += (_, _) => Placed();
        Children.Add(ToolBars.Side(
            ToolButtons.Of(AppActions.CoverAllTests, IconKeys.Coverage, ActionTitles.CoverAllTests, Request),
            ToolButtons.Of(AppActions.ExportCoverage, IconKeys.Export, ActionTitles.ExportCoverage, Request),
            ToolButtons.Of(AppActions.ClearCoverage, IconKeys.Clear, ActionTitles.ClearCoverage, Request)));
        Children.Add(ToolBars.Filter(filter));
        Children.Add(summary);
        placeholder = new EmptyState();
        placeholder.ActionRequested += (_, action) => Request(action);
        table = tree.Table;
        Children.Add(new Panel { Children = { table, placeholder } });
        Show(null, []);
    }

    /// <summary>A side bar's button pressed: the app action it runs.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>A row's member or type to go to.</summary>
    public event EventHandler<CoverageNode>? GoToRequested;

    private void Request(string action) => ActionRequested?.Invoke(this, action);

    /// <summary>The rows listed, as the filter, the order and the rows opened leave them.</summary>
    public IReadOnlyList<MeasuredRow<CoverageNode>> Rows => tree.Rows;

    /// <summary>What the window says over the rows: what the coverage came to, and what it left out.</summary>
    public string Summary => summary.Text ?? string.Empty;

    /// <summary>What the window says in place of rows; null while it lists some.</summary>
    public string? Said => placeholder.IsVisible ? placeholder.Text : null;

    /// <summary>The filter's words.</summary>
    public string Filter
    {
        get => filter.Text ?? string.Empty;
        set => filter.Text = value;
    }

    /// <summary>Shows what a run with coverage measured, and what it left out; none says how to measure it.</summary>
    public void Show(CoverageReport? measured, IReadOnlyList<Words> leftOut)
    {
        UiThread.Check();
        report = measured;
        Words? said = measured?.Said;
        MutedText.Say(summary, said is null ? null
            : (leftOut.Count == 0 ? said : Clauses.Then(said, ToolWindowWords.NotMeasured(Plural.Listed(leftOut)))).Capitalized());
        tree.Show(measured?.Projects ?? []);
        Placed();
    }

    /// <summary>Orders the rows by a column, as its title's click does, a number's the most covered first, a name's from A:
    /// again by the same one the other way.</summary>
    public void Sort(int column) => tree.Sort(column);

    /// <summary>Opens or closes a row, as a click on its chevron does.</summary>
    public void Toggle(MeasuredRow<CoverageNode> row) => tree.Toggle(row);

    /// <summary>Every row opened.</summary>
    public void ExpandAll() => tree.ExpandAll();

    /// <summary>Every row closed.</summary>
    public void CollapseAll() => tree.CollapseAll();

    /// <summary>The rows, or in their place what the window says: how to measure coverage before any, that the run measured
    /// none of the folder's own code, or that nothing fits the filter.</summary>
    private void Placed()
    {
        placeholder.IsVisible = tree.IsEmpty;
        table.IsVisible = !tree.IsEmpty;
        if (report is null)
        {
            placeholder.Say(ToolWindowWords.TestedLinesShownHere);
        }
        else
        {
            placeholder.Say(report.Files.Count == 0 ? ToolWindowWords.NoOwnCodeMeasured : ToolWindowWords.NothingMeasuredFits);
        }
        placeholder.Offer(report is null ? AppActions.CoverAllTests : null, ActionTitles.CoverAllTests);
    }

    /// <summary>A node's cells: its name (a project's strong), its lines' share and its branches' share, each muted where
    /// it has none to share, the least covered first by its title.</summary>
    private static readonly TableColumn<CoverageNode>[] Columns =
    [
        new(ToolWindowWords.NameColumn, node => node.Name, Strong: node => node.Kind == CoverageNodeKind.Project),
        new(ToolWindowWords.LinesColumn, node => CoverageCounts.Shown(node.Counts.LineRate).Shown, Number: true, Muted: node => node.Counts.LinesRun == 0,
            Width: LinesWidth, Value: node => node.Counts.LineRate),
        new(ToolWindowWords.BranchesColumn, node => CoverageCounts.Shown(node.Counts.BranchRate).Shown, Number: true, Muted: node => node.Counts.Branches == 0,
            Width: BranchesWidth, Value: node => node.Counts.BranchRate),
    ];
}
