using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Roslyn.Extension;

namespace Passenger.App.ToolWindows;

/// <summary>A project or solution report, with the physical source breakdown beside the compiler-based metrics.</summary>
internal sealed class CodeMetricsView : Panel
{
    private const double TableWidth = 1220;
    private static readonly (double Width, Words Title, Words Tip, Func<CodeMetricsValues, long> Value)[] Metrics =
    [
        (118, CodeMetricsWords.Maintainability, CodeMetricsWords.MaintainabilityTip, values => values.Maintainability),
        (140, CodeMetricsWords.CyclomaticComplexity, CodeMetricsWords.CyclomaticComplexityTip, values => values.Complexity),
        (134, CodeMetricsWords.InheritanceDepth, CodeMetricsWords.InheritanceDepthTip, values => values.Inheritance),
        (96, CodeMetricsWords.ClassCoupling, CodeMetricsWords.ClassCouplingTip, values => values.Coupling),
        (116, CodeMetricsWords.SourceLines, CodeMetricsWords.SourceLinesTip, values => values.SourceLines),
        (140, CodeMetricsWords.ExecutableLines, CodeMetricsWords.ExecutableLinesTip, values => values.ExecutableLines),
        (65, CodeMetricsWords.Code, CodeMetricsWords.CodeTip, values => values.Physical.Code),
        (88, CodeMetricsWords.Comments, CodeMetricsWords.CommentsTip, values => values.Physical.Comments),
        (66, CodeMetricsWords.Blank, CodeMetricsWords.BlankTip, values => values.Physical.Blank),
        (102, CodeMetricsWords.PhysicalTotal, CodeMetricsWords.PhysicalTotalTip, values => values.Physical.Total),
    ];

    private readonly TextBlock scopeName = new() { Classes = { StyleClasses.PaneTitle }, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock summary = MutedText.CaptionWrapped(string.Empty);
    private readonly EmptyState placeholder = new();
    private readonly ColumnTitles titles = ColumnTitles.OfNumbers(
        [(CodeMetricsWords.Scope, 0), .. Metrics.Select(metric => (metric.Title, metric.Width))], inset: 0, cell: Gaps.Normal);
    private readonly StackPanel rows = new();
    private readonly DockPanel results;

    internal CodeMetricsView()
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
        ScrollViewer table = new()
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new StackPanel { MinWidth = TableWidth, Children = { titles, rows } },
        };
        results = new DockPanel { Children = { context, table } };
        Children.AddRange([results, placeholder]);
        for (int i = 0; i < Metrics.Length; i++)
        {
            TextBlock title = titles.Titles[i + 1];
            title.HorizontalAlignment = HorizontalAlignment.Stretch;
            ToolTip tip = new() { [ShownWords.ContentProperty] = Metrics[i].Tip };
            TextBlock.SetTextAlignment(tip, TextAlignment.Left);
            ToolTip.SetTip(title, tip);
            ToolTip.SetPlacement(title, PlacementMode.Top);
            ToolTip.SetVerticalOffset(title, -Gaps.Tight);
        }
        Clear();
    }

    internal void Clear() => Say(CodeMetricsWords.Empty);

    internal void Say(Words words)
    {
        rows.Children.Clear();
        results.IsVisible = false;
        placeholder.Say(words);
        placeholder.IsVisible = true;
    }

    internal void Show(string scope, bool solution, CodeMetricsReport report, IReadOnlyList<string> unloaded)
    {
        IReadOnlyList<Words> skipped = Words.Names(unloaded.Concat(report.Skipped)
            .Select(path => Path.GetFileNameWithoutExtension(path)).Order(StringComparer.OrdinalIgnoreCase));
        if (report.Projects.Count == 0)
        {
            Say(skipped.Count == 0 ? CodeMetricsWords.NoProjects : CodeMetricsWords.Unavailable(Plural.Listed(skipped)));
            return;
        }
        scopeName.Text = scope;
        ShownWords.Set(summary, TextBlock.TextProperty, skipped.Count == 0
            ? solution ? CodeMetricsWords.Analyzed(report.Projects.Count) : CodeMetricsWords.Project
            : CodeMetricsWords.Partial(Plural.Listed(skipped)));
        rows.Children.Clear();
        if (solution && report.Solution is { } totals)
        {
            AddRow(CodeMetricsWords.SolutionSummary, totals, bold: true);
        }
        foreach (CodeMetricsProject project in report.Projects.OrderBy(project => Path.GetFileName(project.Path), StringComparer.OrdinalIgnoreCase))
        {
            AddRow(Path.GetFileNameWithoutExtension(project.Path), project.Values, tip: project.Path);
        }
        placeholder.IsVisible = false;
        results.IsVisible = true;
    }

    private void AddRow(Words name, CodeMetricsValues values, bool bold = false, string? tip = null)
    {
        TextBlock label = Cell(name, bold);
        if (tip is not null)
        {
            ToolTip.SetTip(label, tip);
        }
        rows.Children.Add(titles.Ruled([label, .. Metrics.Select(metric => Cell(Numbers.Words(metric.Value(values)), bold, TextAlignment.Right))]));
    }

    private static TextBlock Cell(Words text, bool bold, TextAlignment align = TextAlignment.Left)
    {
        TextBlock cell = new()
        {
            [ShownWords.TextProperty] = text,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = align,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(Gaps.Normal, 0),
        };
        cell.Classes.Set(StyleClasses.Strong, bold);
        return cell;
    }
}
