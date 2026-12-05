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
/// them, the solution's summed up first, sorted by any column; a row with a place of its own gone to by Enter or a
/// double-click. Its side bar calculates them again, its filter narrows the rows to those whose name holds every word typed
/// (and what holds them), and before any report its words name the action that fills it.</summary>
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
        TypedText.Hear(filter, Relist);
        DockPanel named = new() { Children = { scopeName, summary } };
        ToolFlow.SetFills(named, new ToolLayout.Fills(120));
        Border context = ToolBars.Top(ToolBars.Flow(named, filter));
        titles = ColumnTitles.OfNumbers([(CodeMetricsWords.Scope, 0), .. Metrics.Select(metric => (metric.Title, metric.Width))])
            .Tips(column => column == 0 ? null : Metrics[column - 1].Tip).Sorting(Sort);
        list = new TreeList { Classes = { StyleClasses.Tree }, ItemsSource = rows };
        ListFilter.Over(filter, list);
        list.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters = { new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch) },
        });
        ReusedRows.Use(list, MakeRow);
        TreeKeys.Attach<Row>(list, Toggle, Open);
        ListMenus.Attach(list, () => list.SelectedItem is not Row chosen ? [] :
        [
            ListMenus.Source(() => Open(chosen), chosen.Source is null ? Refusals.MetricsRowUnplaced : null),
            ListMenus.Item(SharedWords.CopyName, () => IdeErrors.Observe(ClipboardText.CopyAsync(this, chosen.Name.Shown))),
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
        // Once there is a report, what the placeholder says is that nothing of it fits a filter.
        placeholder.Offer(null, null);
        results.IsVisible = true;
        return (true, said);
    }

    private void Sort(int column)
    {
        order = (column, order.Column == column && !order.Descending);
        Relist();
    }

    /// <summary>The rows as they stand, sorted and filtered: with words typed, those whose name holds every one, and the rows
    /// holding them, opened to show them; the solution's summary only while nothing narrows them.</summary>
    private void Relist()
    {
        if (projects.Count == 0)
        {
            return;
        }
        object? selected = list.SelectedItem;
        string[] words = (filter.Text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 0)
        {
            foreach (Row project in projects)
            {
                Open(project, words);
            }
        }
        IEnumerable<Row> shown = TreeRows<Row>.Shown(Below(projects, words), row => Below(row.Children, words));
        rows.Show(totals is { } total && words.Length == 0 ? [total, .. shown] : [.. shown]);
        list.SelectedItem = selected;
        bool none = rows.Count == 0;
        placeholder.Say(none ? CodeMetricsWords.NothingFits : null);
        placeholder.IsVisible = none;
        list.IsVisible = !none;
    }

    /// <summary>A level's rows in order, those the words leave (every row with none).</summary>
    private IEnumerable<Row> Below(IEnumerable<Row> level, string[] words) => Ordered(words.Length == 0 ? level : level.Where(row => Fits(row, words)));

    /// <summary>Whether a row's name holds every word, or a row under it does, as the measured tree is walked once for each
    /// filter.</summary>
    private static bool Fits(Row row, string[] words) => row.Fits ??= words.All(w => row.Name.Shown.Contains(w, StringComparison.OrdinalIgnoreCase))
        || row.Children.Any(child => Fits(child, words));

    /// <summary>Opens each row holding a row the words fit, so what they find shows, the fits read afresh for these words.</summary>
    private static bool Open(Row row, string[] words)
    {
        Stack<Row> left = new([row]);
        List<Row> all = [];
        while (left.TryPop(out Row? at))
        {
            at.Fits = null;
            all.Add(at);
            foreach (Row below in at.Children)
            {
                left.Push(below);
            }
        }
        foreach (Row each in all)
        {
            if (each.Expands && each.Children.Any(child => Fits(child, words)))
            {
                each.IsExpanded = true;
            }
        }
        return Fits(row, words);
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
        string[] words = (filter.Text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        rows.Follow(row, () => TreeRows<Row>.Shown(Below(row.Children, words), child => Below(child.Children, words)));
    }

    private Control MakeRow()
    {
        RowExpander chevron = RowExpander.Of<Row>(Toggle);
        DockPanel.SetDock(chevron, Dock.Left);
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        SymbolBadge badge = SymbolBadge.Of();
        DockPanel label = new() { Children = { chevron, badge.Badge, name } };
        TextBlock[] numbers = [.. Metrics.Select(_ => ColumnTitles.Number())];
        Grid grid = titles.Row([label, .. numbers]);
        return grid.Showing<Row>(row =>
        {
            chevron.Expands = row.Expands;
            chevron.IsOpen = row.IsExpanded;
            label.Margin = ListRow.Indent(row.Depth);
            badge.Show(row.Kind is { } kind ? KindBadges.Of(kind) : null);
            Put(name, row.Name, ReferenceEquals(row, totals));
            ShownWords.Set(name, ToolTip.TipProperty, row.ProjectPath is { } path ? Words.Verbatim(path) : null);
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
        string? projectPath = null, CodeMetricsSource? source = null, string? kind = null) : Observable, ITreeRow
    {
        private bool expanded;
        private IReadOnlyList<Row>? rows;

        public Words Name { get; } = name;

        /// <summary>Its symbol's kind as the server names it; null for a project or the totals.</summary>
        public string? Kind { get; } = kind;
        public CodeMetricsValues Values { get; } = values;
        public string? ProjectPath { get; } = projectPath;
        public CodeMetricsSource? Source { get; } = source;
        public int Depth { get; } = depth;
        public bool Expands => children.Count > 0;
        public IReadOnlyList<Row> Children => rows ??= [.. children.Select(child => new Row(
            child.Name.Length == 0 ? CodeMetricsWords.GlobalNamespace : Words.Verbatim(child.Name), child.Values, Depth + 1, child.Children, source: child.Source, kind: child.Kind))];

        /// <summary>The rows under it made so far: none until it is first opened.</summary>
        public IReadOnlyList<Row> Made => rows ?? [];

        /// <summary>Whether the filter's words fit it or a row under it, as last read; null until read for the words typed.</summary>
        public bool? Fits { get; set; }
        public bool IsExpanded { get => expanded; set => Set(ref expanded, value); }
    }
}
