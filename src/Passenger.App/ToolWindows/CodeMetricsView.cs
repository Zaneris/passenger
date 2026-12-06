using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Roslyn.Extension;

namespace Passenger.App.ToolWindows;

/// <summary>The Code Metrics window: each project's, namespace's, type's and member's metrics as the language server measured
/// them, the solution's summed up first, sorted by any column and narrowed by the filter's words as Coverage's are
/// (<see cref="MeasuredTree{TNode}"/>); a row with a place of its own gone to by Enter or a double-click. Its side bar
/// calculates them again, and before any report its words name the action that fills it.</summary>
internal sealed class CodeMetricsView : Panel
{
    private const double NameWidth = 240;
    private static readonly (double Width, Words Title, Words Tip, Func<CodeMetricsValues, long?> Value)[] Metrics =
    [
        (118, CodeMetricsWords.Maintainability, CodeMetricsWords.MaintainabilityTip, values => values.Maintainability),
        (140, CodeMetricsWords.CyclomaticComplexity, CodeMetricsWords.CyclomaticComplexityTip, values => values.Complexity),
        (134, CodeMetricsWords.InheritanceDepth, CodeMetricsWords.InheritanceDepthTip, values => values.Inheritance),
        (96, CodeMetricsWords.ClassCoupling, CodeMetricsWords.ClassCouplingTip, values => values.Coupling),
        (116, CodeMetricsWords.SourceLines, CodeMetricsWords.SourceLinesTip, values => values.SourceLines),
        (140, CodeMetricsWords.ExecutableLines, CodeMetricsWords.ExecutableLinesTip, values => values.ExecutableLines),
        (65, CodeMetricsWords.Code, CodeMetricsWords.CodeTip, values => values.Physical?.Code),
        (88, CodeMetricsWords.Comments, CodeMetricsWords.CommentsTip, values => values.Physical?.Comments),
        (66, CodeMetricsWords.Blank, CodeMetricsWords.BlankTip, values => values.Physical?.Blank),
        (102, CodeMetricsWords.PhysicalTotal, CodeMetricsWords.PhysicalTotalTip, values => values.Physical?.Total),
    ];

    private readonly TextBlock scopeName = new() { Classes = { StyleClasses.PaneTitle }, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock summary = MutedText.CaptionWrapped(string.Empty);
    private readonly EmptyState placeholder = new();
    private readonly TextBox filter = SearchBox.Finding(CodeMetricsWords.FilterMetrics);
    private readonly ColumnTitles titles;
    private readonly TreeList list;
    private readonly MeasuredTree<Measured> tree;
    private readonly DockPanel results;
    private Measured? totals;

    /// <summary>Whether a report is shown, which the filter narrows.</summary>
    private bool reported;

    internal CodeMetricsView(Action<CodeMetricsSource> goTo)
    {
        list = new TreeList { Classes = { StyleClasses.Tree } };
        tree = new MeasuredTree<Measured>(list, node => node.Children, node => node.Name.Shown, node => node.FullName,
            (node, column) => Metrics[column - 1].Value(node.Values));
        DockPanel.SetDock(scopeName, Dock.Left);
        scopeName.Margin = new Thickness(0, 0, Gaps.Wide, 0);
        scopeName.MaxWidth = 240;
        scopeName.TextTrimming = TextTrimming.CharacterEllipsis;
        TypedText.Hear(filter, Narrowed);
        DockPanel named = new() { Children = { scopeName, summary } };
        ToolFlow.SetFills(named, new ToolLayout.Fills(120));
        Border context = ToolBars.Top(ToolBars.Flow(named, filter));
        titles = ColumnTitles.OfNumbers([(CodeMetricsWords.Scope, 0), .. Metrics.Select(metric => (metric.Title, metric.Width))])
            .Tips(column => column == 0 ? null : Metrics[column - 1].Tip).Sorting(tree.Sort);
        ListFilter.Over(filter, list);
        list.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters = { new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch) },
        });
        ReusedRows.Use(list, MakeRow);
        TreeKeys.Attach<MeasuredRow<Measured>>(list, tree.Toggle, Open);
        ListMenus.Attach(list, () => list.SelectedItem is not MeasuredRow<Measured> chosen ? [] :
        [
            ListMenus.Source(() => Open(chosen), chosen.Node.Source is null ? Refusals.MetricsRowUnplaced : null),
            ListMenus.Item(SharedWords.CopyName, () => IdeErrors.Observe(ClipboardText.CopyAsync(this, chosen.Node.Name.Shown))),
        ]);
        ScrollViewer table = new()
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Content = new DockPanel { MinWidth = NameWidth + Metrics.Sum(metric => metric.Width), Children = { titles, list } },
        };
        results = new DockPanel { Children = { context, table } };
        DockPanel whole = new();
        whole.Children.Add(ToolBars.Side(ToolButtons.Of(AppActions.CalculateCodeMetrics, IconKeys.Rerun, ActionTitles.CalculateCodeMetrics,
            action => ActionRequested?.Invoke(this, action))));
        whole.Children.Add(new Panel { Children = { results, placeholder } });
        Children.Add(whole);
        placeholder.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        Clear();

        bool Open(MeasuredRow<Measured> row)
        {
            if (row.Node.Source is not { } source)
            {
                return false;
            }
            goTo(source);
            return true;
        }
    }

    /// <summary>The side bar's button pressed: the app action it runs.</summary>
    internal event EventHandler<string>? ActionRequested;

    /// <summary>No report: its words say what shows here, over a link to the action that makes one.</summary>
    internal void Clear()
    {
        Say(null);
        placeholder.Say(CodeMetricsWords.MetricsShownHere);
        placeholder.Offer(AppActions.CalculateCodeMetrics, ActionTitles.CalculateCodeMetrics);
    }

    internal void Say(Words? words)
    {
        reported = false;
        totals = null;
        tree.Show([]);
        results.IsVisible = false;
        placeholder.Say(words);
        placeholder.IsVisible = true;
    }

    internal (bool Succeeded, Words Said) Show(string scope, bool solution, CodeMetricsReport report, IReadOnlyList<string> unloaded)
    {
        IReadOnlyList<Words> skipped = Words.Names(unloaded.Concat(report.Skipped)
            .Select(path => Path.GetFileNameWithoutExtension(path)).Order(StringComparer.OrdinalIgnoreCase));
        if (report.Projects.Count == 0)
        {
            Words problem = skipped.Count == 0 ? CodeMetricsWords.NoProjects : CodeMetricsWords.Unavailable(Plural.Listed(skipped));
            Say(problem);
            return (false, problem);
        }
        scopeName.Text = scope;
        Words said = skipped.Count == 0 ? CodeMetricsWords.Analyzed(report.Projects.Count) : CodeMetricsWords.Partial(Plural.Listed(skipped));
        ShownWords.Set(summary, TextBlock.TextProperty, !solution && skipped.Count == 0 ? CodeMetricsWords.Project : said);
        totals = solution && report.Solution is { } all ? new Measured(CodeMetricsWords.SolutionSummary, string.Empty, all, []) : null;
        reported = true;
        tree.Show([.. report.Projects.Select(Project)], totals);
        // Once there is a report, what the placeholder says is that nothing of it fits a filter.
        placeholder.Offer(null, null);
        results.IsVisible = true;
        Placed();
        return (true, said);
    }

    /// <summary>The rows the filter's words leave, and once there is a report what the window says where they leave none.</summary>
    private void Narrowed()
    {
        tree.Filter(filter.Text ?? string.Empty);
        if (reported)
        {
            Placed();
        }
    }

    /// <summary>The rows, or in their place that nothing measured fits the filter.</summary>
    private void Placed()
    {
        placeholder.Say(tree.IsEmpty ? ToolWindowWords.NothingMeasuredFits : null);
        placeholder.IsVisible = tree.IsEmpty;
        list.IsVisible = !tree.IsEmpty;
    }

    /// <summary>Every row opened, at every depth.</summary>
    internal void ExpandAll() => tree.ExpandAll();

    /// <summary>Every row closed, at every depth.</summary>
    internal void CollapseAll() => tree.CollapseAll();

    /// <summary>A project's node and every node under it, each with the names above it before its own, as the filter reads them.</summary>
    private static Measured Project(CodeMetricsProject project)
    {
        string name = Path.GetFileNameWithoutExtension(project.Path);
        return new Measured(Words.Verbatim(name), name, project.Values, [.. project.Children.Select(child => Below(child, name))], project.Path);

        static Measured Below(CodeMetricsNode node, string above)
        {
            string full = node.Name.Length == 0 ? above : $"{above}.{node.Name}";
            return new Measured(node.Name.Length == 0 ? CodeMetricsWords.GlobalNamespace : Words.Verbatim(node.Name), full, node.Values,
                [.. node.Children.Select(child => Below(child, full))], Source: node.Source, Kind: node.Kind);
        }
    }

    private Control MakeRow()
    {
        RowExpander chevron = RowExpander.Of<MeasuredRow<Measured>>(tree.Toggle);
        DockPanel.SetDock(chevron, Dock.Left);
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        SymbolBadge badge = SymbolBadge.Of();
        DockPanel label = new() { Children = { chevron, badge.Badge, name } };
        TextBlock[] numbers = [.. Metrics.Select(_ => ColumnTitles.Number())];
        Grid grid = titles.Row([label, .. numbers]);
        return grid.Showing<MeasuredRow<Measured>>(row =>
        {
            Measured node = row.Node;
            bool sum = ReferenceEquals(node, totals);
            chevron.Expands = row.Expands;
            chevron.IsOpen = row.IsExpanded;
            label.Margin = ListRow.Indent(row.Depth);
            badge.Show(node.Kind is { } kind ? KindBadges.Of(kind) : null);
            Put(name, node.Name, sum);
            ShownWords.Set(name, ToolTip.TipProperty, node.ProjectPath is { } path ? Words.Verbatim(path) : null);
            for (int i = 0; i < numbers.Length; i++)
            {
                Words? value = Metrics[i].Value(node.Values) is { } number ? Numbers.Words(number) : null;
                Put(numbers[i], value, sum);
            }
        });
    }

    private static void Put(TextBlock cell, Words? words, bool strong)
    {
        ShownWords.Set(cell, TextBlock.TextProperty, words);
        cell.Classes.Set(StyleClasses.Strong, strong);
    }

    /// <summary>A row's node: a project, namespace, type or member as the report measured it, or the solution's summary; its
    /// name as shown, the names above it before its own, its symbol's kind as the server names it (none for a project or the
    /// summary), and the project's path or the one place its code is written, where it has one.</summary>
    private sealed record Measured(Words Name, string FullName, CodeMetricsValues Values, IReadOnlyList<Measured> Children,
        string? ProjectPath = null, CodeMetricsSource? Source = null, string? Kind = null);
}
