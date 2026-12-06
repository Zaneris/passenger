using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Passenger.App.Testing;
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

    private readonly TreeList list;
    private readonly MeasuredTree<CoverageNode> tree;
    private readonly EmptyState placeholder;
    private readonly TextBox filter = SearchBox.Finding(ToolWindowWords.FilterCoverage);
    private readonly TextBlock summary = MutedText.Summary();
    private readonly ColumnTitles titles;
    private readonly Panel table;
    private CoverageReport? report;

    public CoverageView()
    {
        list = new TreeList { Classes = { StyleClasses.Tree } };
        tree = new MeasuredTree<CoverageNode>(list, node => node.Children, node => node.Name, node => node.FullName,
            (node, column) => column == 1 ? node.Counts.LineRate : node.Counts.BranchRate);
        TypedText.Hear(filter, () =>
        {
            tree.Filter(Filter);
            Placed();
        });
        Children.Add(ToolBars.Side(
            ToolButtons.Of(AppActions.CoverAllTests, IconKeys.Coverage, ActionTitles.CoverAllTests, Request),
            ToolButtons.Of(AppActions.ExportCoverage, IconKeys.Export, ActionTitles.ExportCoverage, Request),
            ToolButtons.Of(AppActions.ClearCoverage, IconKeys.Clear, ActionTitles.ClearCoverage, Request)));
        Children.Add(ToolBars.Filter(filter));
        Children.Add(summary);
        titles = ColumnTitles.OfNumbers((ToolWindowWords.NameColumn, 0), (ToolWindowWords.LinesColumn, LinesWidth), (ToolWindowWords.BranchesColumn, BranchesWidth)).Sorting(Sort);
        ListFilter.Over(filter, list);
        ReusedRows.Use(list, Row);
        list.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters = { new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch) },
        });
        TreeKeys.Attach<MeasuredRow<CoverageNode>>(list, Toggle, row =>
        {
            GoToRequested?.Invoke(this, row.Node);
            return row.Node.Path is not null;
        });
        ListMenus.Attach(list, () => list.SelectedItem is not MeasuredRow<CoverageNode> chosen ? [] :
        [
            ListMenus.Source(() => GoToRequested?.Invoke(this, chosen.Node), chosen.Node.Path is null ? Refusals.CoverageUnplaced : null),
            ListMenus.Item(SharedWords.CopyName, () => IdeErrors.Observe(ClipboardText.CopyAsync(this, chosen.Node.Name))),
        ]);
        placeholder = new EmptyState();
        placeholder.ActionRequested += (_, action) => Request(action);
        table = new DockPanel { Children = { titles, list } };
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

    /// <summary>Gives the filter the keys, its text chosen: Find's keys while the window has them.</summary>
    public void FocusFilter()
    {
        filter.Focus();
        filter.SelectAll();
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

    /// <summary>Orders the rows by a column, as its title's click does, the least first (a number's the least covered): again
    /// by the same one the other way.</summary>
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

    /// <summary>A row for whichever node the list hands its container: its chevron and name, cut short where the window is
    /// narrow, its lines' share and its branches' share, how many of how many in its tip.</summary>
    private Control Row()
    {
        RowExpander chevron = RowExpander.Of<MeasuredRow<CoverageNode>>(Toggle);
        DockPanel.SetDock(chevron, Dock.Left);
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        SymbolBadge badge = SymbolBadge.Of();
        DockPanel named = new() { Children = { chevron, badge.Badge, name } };
        TextBlock[] numbers = [ColumnTitles.Number(), ColumnTitles.Number()];
        Grid row = titles.Row([named, .. numbers]);
        return row.Showing<MeasuredRow<CoverageNode>>(shown =>
        {
            CoverageNode node = shown.Node;
            chevron.Expands = shown.Expands;
            chevron.IsOpen = shown.IsExpanded;
            name.Text = node.Name;
            name.Classes.Set(StyleClasses.Strong, node.Kind == CoverageNodeKind.Project);
            badge.Show(KindBadges.Of(node.Kind));
            CoverageCounts counts = node.Counts;
            ShownWords.Set(row, ToolTip.TipProperty, node.Path is { } path
                ? ToolWindowWords.CoveredAtTip(node.FullName, string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(path)}:{node.Line}"), counts.LinesShown, counts.BranchesShown)
                : ToolWindowWords.CoveredTip(node.FullName, counts.LinesShown, counts.BranchesShown));
            named.Margin = ListRow.Indent(shown.Depth);
            Put(numbers[0], CoverageCounts.Shown(counts.LineRate), counts.LinesRun == 0);
            Put(numbers[1], CoverageCounts.Shown(counts.BranchRate), counts.Branches == 0);
        });

        static void Put(TextBlock cell, Words share, bool none)
        {
            ShownWords.Set(cell, TextBlock.TextProperty, share);
            cell.Classes.Set(StyleClasses.Muted, none);
        }
    }
}
