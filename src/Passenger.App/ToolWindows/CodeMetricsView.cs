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
    private readonly ColumnTitles titles;
    private readonly TreeRows<Row> rows = [];
    private readonly TreeList list;
    private readonly DockPanel results;
    private IReadOnlyList<Row> projects = [];
    private Row? totals;
    private (int Column, bool Descending) order;

    internal CodeMetricsView(Action<CodeMetricsSource> goTo)
    {
        DockPanel.SetDock(scopeName, Dock.Left);
        scopeName.Margin = new Thickness(0, 0, Gaps.Wide, 0);
        scopeName.MaxWidth = 240;
        scopeName.TextTrimming = TextTrimming.CharacterEllipsis;
        Border context = ToolBars.Top(new DockPanel
        {
            Margin = new Thickness(Gaps.Normal, 0),
            Children = { scopeName, summary },
        });
        titles = ColumnTitles.OfNumbers([(CodeMetricsWords.Scope, 0), .. Metrics.Select(metric => (metric.Title, metric.Width))])
            .Tips(column => column == 0 ? null : Metrics[column - 1].Tip).Sorting(Sort);
        list = new TreeList { Classes = { StyleClasses.Tree }, ItemsSource = rows };
        list.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters = { new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch) },
        });
        ReusedRows.Use(list, MakeRow);
        TreeKeys.Attach<Row>(list, Toggle, Open);
        ListMenus.Attach(list, () => list.SelectedItem is not Row chosen ? [] :
        [
            ListMenus.Source(() => Open(chosen), chosen.Source is null ? Refusals.MetricsRowUnplaced : null),
            ListMenus.Item(SharedWords.CopyName, () => IdeErrors.Observe(ListMenus.CopyAsync(this, chosen.Name.Shown))),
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
        Children.AddRange([results, placeholder]);
        Clear();

        bool Open(Row row)
        {
            if (row.Source is not { } source)
            {
                return false;
            }
            goTo(source);
            return true;
        }
    }

    internal void Clear() => Say(CodeMetricsWords.Empty);

    internal void Say(Words words)
    {
        projects = [];
        totals = null;
        rows.Clear();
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
        totals = solution && report.Solution is { } all ? new Row(CodeMetricsWords.SolutionSummary, all, 0, []) : null;
        projects = [.. report.Projects.Select(project => new Row(Words.Verbatim(Path.GetFileNameWithoutExtension(project.Path)), project.Values,
            0, project.Children, project.Path))];
        Relist();
        placeholder.IsVisible = false;
        results.IsVisible = true;
        return (true, said);
    }

    private void Sort(int column)
    {
        order = (column, order.Column == column && !order.Descending);
        Relist();
    }

    private void Relist()
    {
        object? selected = list.SelectedItem;
        IEnumerable<Row> shown = TreeRows<Row>.Shown(Ordered(projects), row => Ordered(row.Children));
        rows.Show(totals is { } total ? [total, .. shown] : [.. shown]);
        list.SelectedItem = selected;
    }

    private IOrderedEnumerable<Row> Ordered(IEnumerable<Row> level)
    {
        if (order.Column == 0)
        {
            return order.Descending ? level.OrderByDescending(row => row.Name.Shown, StringComparer.OrdinalIgnoreCase)
                : level.OrderBy(row => row.Name.Shown, StringComparer.OrdinalIgnoreCase);
        }

        Func<CodeMetricsValues, long?> value = Metrics[order.Column - 1].Value;
        IOrderedEnumerable<Row> sorted = order.Descending ? level.OrderByDescending(row => value(row.Values)) : level.OrderBy(row => value(row.Values));
        return sorted.ThenBy(row => row.Name.Shown, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Every row opened, at every depth.</summary>
    internal void ExpandAll() => OpenAll(true);

    /// <summary>Every row closed, at every depth.</summary>
    internal void CollapseAll() => OpenAll(false);

    /// <summary>Opens or closes every row, the rows under each made only where they open.</summary>
    private void OpenAll(bool open)
    {
        Stack<Row> left = new(projects);
        while (left.TryPop(out Row? row))
        {
            row.IsExpanded = open && row.Expands;
            foreach (Row below in open ? row.Children : row.Made)
            {
                left.Push(below);
            }
        }
        Relist();
    }

    private void Toggle(Row row)
    {
        row.IsExpanded = !row.IsExpanded;
        if (row.IsExpanded)
        {
            rows.Open(row, TreeRows<Row>.Shown(Ordered(row.Children), child => Ordered(child.Children)));
        }
        else
        {
            rows.Close(row);
        }
    }

    private Control MakeRow()
    {
        RowExpander chevron = RowExpander.Of<Row>(Toggle);
        DockPanel.SetDock(chevron, Dock.Left);
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        DockPanel label = new() { Children = { chevron, name } };
        TextBlock[] numbers = [.. Metrics.Select(_ => ColumnTitles.Number())];
        Grid grid = titles.Row([label, .. numbers]);
        return grid.Showing<Row>(row =>
        {
            chevron.Expands = row.Expands;
            chevron.IsOpen = row.IsExpanded;
            label.Margin = new Thickness(row.Depth * Gaps.Indent, 0, 0, 0);
            Put(name, row.Name, ReferenceEquals(row, totals));
            ToolTip.SetTip(name, row.ProjectPath);
            for (int i = 0; i < numbers.Length; i++)
            {
                Words? value = Metrics[i].Value(row.Values) is { } number ? Numbers.Words(number) : null;
                Put(numbers[i], value, ReferenceEquals(row, totals));
            }
        });
    }

    private static void Put(TextBlock cell, Words? words, bool strong)
    {
        ShownWords.Set(cell, TextBlock.TextProperty, words);
        cell.Classes.Set(StyleClasses.Strong, strong);
    }

    private sealed class Row(Words name, CodeMetricsValues values, int depth, IReadOnlyList<CodeMetricsNode> children,
        string? projectPath = null, CodeMetricsSource? source = null) : Observable, ITreeRow
    {
        private bool expanded;
        private IReadOnlyList<Row>? rows;

        public Words Name { get; } = name;
        public CodeMetricsValues Values { get; } = values;
        public string? ProjectPath { get; } = projectPath;
        public CodeMetricsSource? Source { get; } = source;
        public int Depth { get; } = depth;
        public bool Expands => children.Count > 0;
        public IReadOnlyList<Row> Children => rows ??= [.. children.Select(child => new Row(
            child.Name.Length == 0 ? CodeMetricsWords.GlobalNamespace : Words.Verbatim(child.Name), child.Values, Depth + 1, child.Children, source: child.Source))];

        /// <summary>The rows under it made so far: none until it is first opened.</summary>
        public IReadOnlyList<Row> Made => rows ?? [];
        public bool IsExpanded { get => expanded; set => Set(ref expanded, value); }
    }
}
