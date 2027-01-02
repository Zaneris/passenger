using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Explorer;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;

namespace Passenger.Tests;

public sealed partial class LanguageServerProjectsTests
{
    private void Code_metrics_count_linked_source_and_open_a_member_from_the_sorted_report(MainWindow window)
    {
        window.Width = 1580;
        window.Height = 900;
        Choose(window, "Lib (net11.0)");
        string program = Path.Combine(Folder, "App", "Program.cs");
        window.OpenFile(program);
        WaitForAbsent(window, program);
        ExplorerNode root = Assert.IsType<ExplorerNode>(window.ExplorerView.Tree.Root);
        // Before any report the window says what shows there, over a link to the action that fills it.
        window.ShowCodeQuality(CodeQualityTab.Metrics);
        Ui.Settle();
        EmptyState empty = Assert.Single(window.CodeMetricsWindow.GetVisualDescendants().OfType<EmptyState>(), e => e.IsEffectivelyVisible);
        Assert.True(empty.Text == CodeMetricsWords.MetricsShownHere.Shown && empty.Offered is { } offered && offered.StartsWith(ActionTitles.CalculateCodeMetrics.Shown, StringComparison.Ordinal),
            $"The Code Metrics window before any report says [{empty.Text}] over a link [{empty.Offered}], where it says what it lists over a link to Calculate Code Metrics");
        StopMetrics(window, empty.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible));

        Hearing heard = ActionWork.Hear();
        Assert.True(window.Perform(AppActions.CalculateCodeMetrics));
        heard.Ran();
        Ui.Await(heard.DoneAsync(default), "the report action to finish");
        Assert.Equal((false, "2 projects analyzed"), (heard.Outcome?.Failed, heard.Outcome?.Said.English));
        DockHost dock = window.DockHost;
        ToolWindow metrics = dock[ToolWindowIds.CodeQuality];
        Assert.Equal(dock[ToolWindowIds.Debug].Anchor, metrics.Anchor);
        Assert.Equal(dock[ToolWindowIds.NuGet].Anchor, metrics.Anchor);
        Control view = window.CodeMetricsWindow;
        ColumnTitles titles = Assert.Single(view.GetVisualDescendants().OfType<ColumnTitles>());

        int[] app = MetricValues(view, "App", 0);
        int[] lib = MetricValues(view, "Lib", 0);
        int[] summary = MetricValues(view, "Solution summary", 0);
        Assert.Equal<int>([14, 6, 2, 22], app[6..]);
        Assert.Equal<int>([17, 6, 2, 25], lib[6..]);
        Assert.Equal<int>([23, 6, 3, 32], summary[6..]);
        Assert.Equal(app[1] + lib[1], summary[1]);
        Assert.Equal(app[4] + lib[4], summary[4]);
        Assert.Equal(app[5] + lib[5], summary[5]);
        Assert.True(app[2] > lib[2]);
        Assert.Equal(app[2], summary[2]);
        Assert.True(summary[3] < app[3] + lib[3], "Both projects reference System.Uri in the same framework");
        Assert.Equal((int)Math.Round((2 * app[0] + 3 * lib[0]) / 5.0), summary[0]);

        // A number's title sorts the most first, again the least.
        Button depth = titles.Titles[3].GetVisualAncestors().OfType<Button>().First();
        Ui.Click(depth);
        Assert.Equal(["Solution summary", "App", "Lib"], MetricRows(view).Select(RowName));
        Assert.True(depth.GetVisualDescendants().OfType<RowIcon>().Single().IsVisible
            && titles.GetVisualDescendants().OfType<RowIcon>().Count(arrow => arrow.IsVisible) == 1, "The depth's title sorting the rows shows no arrow, or another title still does");
        Ui.Click(depth);
        Assert.Equal(["Solution summary", "Lib", "App"], MetricRows(view).Select(RowName));

        foreach ((string name, int depth) expanded in new[] { ("App", 0), ("App", 1), ("Reporter", 2) })
        {
            Grid row = MetricRow(view, expanded.name, expanded.depth);
            Ui.Click(Assert.Single(row.GetVisualDescendants().OfType<RowExpander>()));
        }
        Grid member = MetricRow(view, "Format(bool)", 3);
        Assert.Equal(2, MetricValues(view, "Format(bool)", 3)[1]);
        Assert.All(member.Children.OfType<TextBlock>().Skip(6), cell => Assert.True(string.IsNullOrEmpty(cell.Text)));
        Ui.Click(member.GetVisualAncestors().OfType<ListBoxItem>().First());
        Ui.Press(window, "ENTER");
        Assert.Equal("Reporter.cs", window.EditorArea.Active?.Name);
        Assert.Equal(4, window.EditorArea.CodeEditor.CaretPosition.Line);

        ExplorerNode appProject = Assert.Single(root.Children!, node => node.Name == "App");
        Ui.ChooseFromRowMenu(window, appProject, "Tools", "Calculate Code Metrics");
        Ui.WaitFor(() => MetricRows(view).Any(row => RowName(row) == "App"), "the selected project's metrics");
        // A lone project is listed open, as in Coverage.
        Grid[] scoped = [.. MetricRows(view)];
        Assert.True(scoped is [var lone, _, ..] && RowName(lone) == "App" && lone.DataContext is ITreeRow { IsExpanded: true }
            && scoped.Skip(1).All(row => row.DataContext is ITreeRow { Depth: 1 }),
            $"Code Metrics of App alone listed [{string.Join(", ", scoped.Select(RowName))}], where its project stands open over its namespaces");
        Assert.Equal(app, MetricValues(view, "App", 0));

        window.SetUnloaded(Path.Combine(Folder, "Lib", "Lib.csproj"), true);
        Ui.ChooseFromRowMenu(window, root, "Tools", "Calculate Code Metrics");
        Ui.WaitFor(() => view.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == "Every project measured but Lib"),
            "the solution report to name its unloaded project");
        Assert.Equal(["Solution summary", "App"], MetricRows(view).Select(RowName).Take(2));
        Assert.True(MetricRow(view, "App", 0).DataContext is ITreeRow { IsExpanded: true }, "The solution's lone project measured is listed closed, where Coverage lists one open");
        Assert.Equal(app[6..], MetricValues(view, "Solution summary", 0)[6..]);

        // At a side, where the names take more than half the place, the table scrolls as one and every column comes whole into view.
        ToolAnchor home = metrics.Anchor;
        dock.Move(metrics, ToolAnchor.RightTop);
        Ui.Settle();
        ScrollViewer across = titles.FindAncestorOfType<ScrollViewer>()!;
        Grid summed = MetricRow(view, "Solution summary", 0);
        HashSet<int> whole = [];
        Point over = Ui.Centre(across, window);
        for (int turn = 0; turn < 120; turn++)
        {
            whole.UnionWith(summed.Children.Where(cell => Grid.GetColumn(cell) > 0 && cell.Clip is null && cell.TranslatePoint(default, across) is { } at
                && at.X >= -0.5 && at.X + cell.Bounds.Width <= across.Viewport.Width + 0.5).Select(Grid.GetColumn));
            if (across.Offset.X >= across.Extent.Width - across.Viewport.Width - 0.5)
            {
                break;
            }
            window.MouseWheel(over, new Vector(-1, 0));
            Ui.Settle();
        }
        Assert.True(whole.Count == titles.Titles.Count - 1,
            $"Code Metrics at a side {across.Viewport.Width:0.#} wide, scrolled from its start to its end, showed only columns {string.Join(", ", whole.Order())} whole of the {titles.Titles.Count - 1} after its names");
        dock.Move(metrics, home);
        Ui.Settle();
    }

    /// <summary>Calculate Code Metrics, begun by the empty window's link, stopped by Stop Background Work as it waits on the server.</summary>
    private static void StopMetrics(MainWindow window, Button link)
    {
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task held = window.CSharpService!.Session!.Server.HoldNext(LspMethods.DispatchExtensionMessage, request =>
            request is RoslynExtension.DispatchWorkspaceMessageParams message && message.MessageName == Handlers.CodeMetrics, release.Task);
        try
        {
            Hearing heard = ActionWork.Hear();
            Ui.Click(link, settle: false);
            heard.Ran();
            Ui.AwaitPumped(held, "the metrics request to reach the language server connection");
            Working work = Assert.IsType<Working>(window.Actions.Work.Of(AppActions.CalculateCodeMetrics));
            Assert.StartsWith("Calculating code metrics for ", work.Stage.English, StringComparison.Ordinal);
            Assert.True(window.Perform(AppActions.StopWork), $"Stop Background Work did not run: {window.Status}");
            Ui.Await(heard.DoneAsync(default), "Stop to finish the metrics action");
            Assert.Equal((true, "Calculate Code Metrics stopped"), (heard.Outcome?.Failed, heard.Outcome?.Said.English));
            Assert.Null(window.Actions.Work.Of(AppActions.CalculateCodeMetrics));
        }
        finally
        {
            release.TrySetResult();
        }
    }

    /// <summary>The table Code Metrics shows (the solution's, App alone with Lib unloaded) is ColumnTitles' as every table's
    /// is: what each column holds in its title's tip, the tooltip's own words above the titles, as titles that sort no table
    /// have them too; Expand All and Collapse All in its header; and each row's menu, Go to Source greyed saying why on a
    /// row of no one place and Copy Name.</summary>
    private static void Code_metrics_table_takes_every_tables_tips_menus_and_tree_actions(MainWindow window)
    {
        Control view = window.CodeMetricsWindow;
        ColumnTitles titles = Assert.Single(view.GetVisualDescendants().OfType<ColumnTitles>());
        CheckMetricsTips(window, titles);
        ColumnTitles unsorted = ColumnTitles.OfNumbers((Words.Verbatim("Type"), 0), (Words.Verbatim("Objects"), 80))
            .Tips(column => column == 1 ? Words.Verbatim("How many objects of the type the heap holds") : null);
        Assert.True(ToolTip.GetTip(unsorted.Titles[0]) is null && ToolTip.GetTip(unsorted.Titles[1]) as string == "How many objects of the type the heap holds"
            && ToolTip.GetPlacement(unsorted.Titles[1]) == PlacementMode.Top,
            $"Titles that sort no table say '{ToolTip.GetTip(unsorted.Titles[0])}' and '{ToolTip.GetTip(unsorted.Titles[1])}' placed {ToolTip.GetPlacement(unsorted.Titles[1])}, "
            + "where the column given words says them above its title");

        TreeList list = Assert.Single(view.GetVisualDescendants().OfType<TreeList>());
        Ui.Click(ToolPaneButton(view, AppActions.ExpandAll));
        ITreeRow[] all = [.. list.Items.OfType<ITreeRow>()];
        Assert.True(all.Length > 2 && all.All(row => row.IsExpanded == row.Expands), $"Expand All left {all.Count(row => row.Expands && !row.IsExpanded)} of {all.Length} rows closed");
        object member = all.First(row => RowName(ListedRow(Ui.Row(list, row))) == "Format(bool)");
        Ui.Click(Ui.Row(list, member));
        Ui.ChooseFromMenu(list, "Copy Name");
        Assert.Equal("Format(bool)", Ui.Clipboard(window));
        // Copy writes the row's cells, its name and each metric, between tabs.
        Ui.Press(window, Ui.Shortcut(Passenger.Editor.EditorActions.Copy));
        string[] copied = (Ui.Clipboard(window) ?? string.Empty).Split('\t');
        Assert.True(copied.Length == 11 && copied[0] == "Format(bool)", $"Copy on the Format(bool) row wrote \"{Ui.Clipboard(window)}\", where it writes its name and its ten metrics between tabs");
        Ui.Click(ToolPaneButton(view, AppActions.CollapseAll));
        Assert.Equal(["Solution summary", "App"], MetricRows(view).Select(RowName));
        Assert.DoesNotContain(list.Items.OfType<ITreeRow>(), row => row.IsExpanded);

        // The filter leaves the rows named with its words and those holding them, opened; words fitting none say so.
        TextBox filter = Assert.Single(view.GetVisualDescendants().OfType<TextBox>(), box => box.Classes.Contains(StyleClasses.Search));
        Ui.Click(filter);
        window.KeyTextInput("Format");
        Ui.Settle();
        Assert.Equal(["App", "App", "Reporter", "Format(bool)"], MetricRows(view).Select(RowName));
        window.KeyTextInput("ted");
        Ui.Settle();
        Assert.True(!list.IsVisible && view.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == "Nothing measured fits the filter"),
            $"A filter fitting no row leaves [{string.Join(", ", MetricRows(view).Select(RowName))}] listed, where the window says nothing fits");
        filter.Text = string.Empty;
        Ui.Settle();
        string[] cleared = [.. MetricRows(view).Select(RowName)];
        Assert.True(cleared is ["Solution summary", "App", "App", ..] && !cleared.Contains("Reporter") && !cleared.Contains("Format(bool)"),
            $"The filter emptied lists [{string.Join(", ", cleared)}], where the summary comes back and the rows it alone opened are closed again");
        // A row the words fit has every row under it, as in Coverage: a type's name lists its members once it is opened.
        filter.Text = "Reporter";
        Ui.Settle();
        Assert.Equal(["App", "App", "Reporter"], MetricRows(view).Select(RowName));
        Ui.Click(ToolPaneButton(view, AppActions.ExpandAll));
        Ui.Settle();
        Assert.True(MetricRows(view).Select(RowName).ToArray() is ["App", "App", "Reporter", ..] and var listed && listed.Contains("Format(bool)"),
            $"The filter Reporter opened lists [{string.Join(", ", MetricRows(view).Select(RowName))}], where Reporter is listed with its members");
        filter.Text = string.Empty;
        Ui.Settle();
        // The side bar calculates again, as the window has nothing chosen in the Explorer the whole solution's.
        Hearing heard = ActionWork.Hear();
        Ui.Click(view.GetVisualDescendants().OfType<Button>().Single(button => button.Name == AppActions.CalculateCodeMetrics));
        heard.Ran();
        Ui.Await(heard.DoneAsync(default), "the side bar's Calculate Code Metrics to finish");
        Assert.Equal((false, "Every project measured but Lib"), (heard.Outcome?.Failed, heard.Outcome?.Said.English));

        Ui.Click(MetricRow(view, "Solution summary", 0).GetVisualAncestors().OfType<ListBoxItem>().First());
        list.RaiseEvent(new ContextRequestedEventArgs());
        Ui.Settle();
        ContextMenu menu = list.ContextMenu ?? throw new Xunit.Sdk.XunitException("The summary's row has no menu");
        MenuItem[] items = [.. menu.Items.OfType<MenuItem>()];
        Ui.GreyedSayWhy(items, "The summary's menu");
        MenuItem source = Assert.Single(items, item => item.Header as string == "Go to Source");
        Assert.True(!source.IsEnabled && ToolTip.GetTip(source) as string == Refusals.MetricsRowUnplaced.English,
            $"Go to Source on the solution's summary is {(source.IsEnabled ? "enabled" : "greyed")} saying '{ToolTip.GetTip(source)}', where it is greyed saying the row is no one place");
        menu.Close();
    }

    private static Button ToolPaneButton(Control view, string action) =>
        view.GetVisualAncestors().OfType<DockPanel>().First(panel => panel.Classes.Contains(StyleClasses.ToolPane))
            .GetVisualDescendants().OfType<Button>().First(button => button.Name == action);

    private static void CheckMetricsTips(MainWindow window, ColumnTitles titles)
    {
        Assert.Equal(11, titles.Titles.Count);
        Assert.All(titles.Titles.Skip(1), title =>
        {
            Button heading = title.GetVisualAncestors().OfType<Button>().First();
            Assert.True(ToolTip.GetTip(title) is null && ToolTip.GetTip(heading) is string { Length: > 0 } && ToolTip.GetPlacement(heading) == PlacementMode.Top,
                $"{title.Text} has a tip '{ToolTip.GetTip(title)}' and its button '{ToolTip.GetTip(heading)}' placed {ToolTip.GetPlacement(heading)}, where the button alone says above it what its column holds");
        });
        Button maintainability = titles.Titles[1].GetVisualAncestors().OfType<Button>().First();
        Ui.Hover(maintainability);
        ToolTip? open = null;
        Ui.WaitFor(() => (open = window.GetVisualDescendants().OfType<ToolTip>().FirstOrDefault(shown => shown.IsEffectivelyVisible && shown.Bounds.Height > 0)) is not null,
            "the Maintainability Index explanation");
        ToolTip tip = open!;
        TextBlock words = Assert.Single(tip.GetVisualDescendants().OfType<TextBlock>());
        Assert.Contains("0–100", words.Text, StringComparison.Ordinal);
        Assert.True(words.TextLayout.TextLines.Count > 1 && words.TextAlignment is (TextAlignment.Start or TextAlignment.Left) && tip.Bounds.Width <= tip.MaxWidth,
            $"The tip's words run {words.TextLayout.TextLines.Count} lines aligned {words.TextAlignment} in a tooltip {tip.Bounds.Width:0} wide, where they wrap left to right inside the tooltip's own width ({tip.MaxWidth:0})");
        Point bottom = tip.TranslatePoint(new Point(0, tip.Bounds.Height), window)!.Value;
        Assert.True(bottom.Y <= maintainability.TranslatePoint(default, window)!.Value.Y, "The tooltip covers the heading or values");
        ToolTip.SetIsOpen(maintainability, false);
    }

    private static Grid ListedRow(Control container) =>
        container.GetVisualDescendants().OfType<Grid>().First(grid => grid.DataContext is ITreeRow && grid.Children is [ShrinkingRow, ..] && grid.Children.Count == 11);

    private static IEnumerable<Grid> MetricRows(Control view) => view.GetVisualDescendants().OfType<Grid>()
        .Where(grid => grid.IsEffectivelyVisible && grid.DataContext is ITreeRow && grid.Children is [ShrinkingRow, ..] && grid.Children.Count == 11);

    private static string RowName(Grid row) => string.Concat(((ShrinkingRow)row.Children[0]).Children.OfType<TextBlock>().Where(t => t.IsVisible).Select(t => t.Text));
    private static Grid MetricRow(Control view, string name, int depth) =>
        Assert.Single(MetricRows(view), row => RowName(row) == name && ((ITreeRow)row.DataContext!).Depth == depth);
    private static int[] MetricValues(Control view, string name, int depth) =>
        [.. MetricRow(view, name, depth).Children.OfType<TextBlock>()
            .Select(cell => int.TryParse(cell.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out int value) ? value : -1)];
}
