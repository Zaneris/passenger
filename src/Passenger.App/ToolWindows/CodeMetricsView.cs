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
    private const string Columns = "*,118,140,134,96,116,140,65,88,66,102";
    private const double TableWidth = 1220;

    private readonly TextBlock scopeName = new() { Classes = { StyleClasses.PaneTitle }, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock summary = MutedText.CaptionWrapped(string.Empty);
    private readonly EmptyState placeholder = new();
    private readonly ColumnTitles titles = ColumnTitles.Of(Columns,
        [CodeMetricsWords.Scope, CodeMetricsWords.Maintainability, CodeMetricsWords.CyclomaticComplexity,
         CodeMetricsWords.InheritanceDepth, CodeMetricsWords.ClassCoupling, CodeMetricsWords.SourceLines,
         CodeMetricsWords.ExecutableLines, CodeMetricsWords.Code, CodeMetricsWords.Comments, CodeMetricsWords.Blank,
         CodeMetricsWords.PhysicalTotal], numbers: true);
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
        ToolTip.SetTip(titles.Titles[5], CodeMetricsWords.SourceLinesTip.Shown);
        ToolTip.SetTip(titles.Titles[6], CodeMetricsWords.ExecutableLinesTip.Shown);
        ToolTip.SetTip(titles.Titles[10], CodeMetricsWords.PhysicalTotalTip.Shown);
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
        long[] counts = [values.Maintainability, values.Complexity, values.Inheritance, values.Coupling, values.SourceLines,
            values.ExecutableLines, values.Physical.Code, values.Physical.Comments, values.Physical.Blank, values.Physical.Total];
        rows.Children.Add(titles.Ruled([label, .. counts.Select(count => Cell(Numbers.Words(count), bold, TextAlignment.Right))]));
    }

    private static TextBlock Cell(Words text, bool bold, TextAlignment align = TextAlignment.Left)
    {
        TextBlock cell = new()
        {
            FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = align,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(Gaps.Normal, 0),
        };
        ShownWords.Set(cell, TextBlock.TextProperty, text);
        return cell;
    }
}
