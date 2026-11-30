using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Explorer;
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
        string program = Path.Combine(folder, "App", "Program.cs");
        window.OpenFile(program);
        WaitForAbsent(window, program);
        ExplorerNode root = Assert.IsType<ExplorerNode>(window.ExplorerView.Tree.Root);
        StopMetrics(window);

        Hearing heard = ActionWork.Hear();
        Assert.True(window.Perform(AppActions.CalculateCodeMetrics));
        heard.Ran();
        Ui.Await(heard.DoneAsync(default), "the report action to finish");
        Assert.Equal((false, "2 projects analyzed"), (heard.Outcome?.Failed, heard.Outcome?.Said.English));
        DockHost dock = window.DockHost;
        ToolWindow metrics = dock[ToolWindowIds.CodeMetrics];
        Assert.Equal(dock[ToolWindowIds.Debug].Anchor, metrics.Anchor);
        Assert.Equal(dock[ToolWindowIds.NuGet].Anchor, metrics.Anchor);
        Control view = metrics.Content;
        ColumnTitles titles = Assert.Single(view.GetVisualDescendants().OfType<ColumnTitles>());
        CheckMetricsTips(window, titles);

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

        Button depth = Assert.IsType<Button>(titles.Titles[3].Parent);
        Ui.Click(depth);
        Assert.Equal(["Solution summary", "Lib", "App"], MetricRows(view).Select(RowName));
        Ui.Click(depth);
        Assert.Equal(["Solution summary", "App", "Lib"], MetricRows(view).Select(RowName));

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
        Assert.Equal("App", RowName(Assert.Single(MetricRows(view))));
        Assert.Equal(app, MetricValues(view, "App", 0));

        window.SetUnloaded(Path.Combine(folder, "Lib", "Lib.csproj"), true);
        Ui.ChooseFromRowMenu(window, root, "Tools", "Calculate Code Metrics");
        Ui.WaitFor(() => view.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == "Partial results. Skipped: Lib."),
            "the solution report to name its unloaded project");
        Assert.Equal(["Solution summary", "App"], MetricRows(view).Select(RowName));
        Assert.Equal(app[6..], MetricValues(view, "Solution summary", 0)[6..]);
    }

    private static void StopMetrics(MainWindow window)
    {
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task held = window.CSharpService!.Session!.Server.HoldNext(LspMethods.DispatchExtensionMessage, request =>
            request is RoslynExtension.DispatchWorkspaceMessageParams message && message.MessageName == Handlers.CodeMetrics, release.Task);
        try
        {
            Hearing heard = ActionWork.Hear();
            Assert.True(window.Perform(AppActions.CalculateCodeMetrics));
            heard.Ran();
            Ui.AwaitPumped(held, "the metrics request to reach the language server connection");
            Working work = Assert.IsType<Working>(window.Actions.Work.Of(AppActions.CalculateCodeMetrics));
            Assert.StartsWith("Calculating code metrics for ", work.Stage.English, StringComparison.Ordinal);
            Ui.Click(window.FindControl<Button>("StopButton")!, settle: false);
            Ui.Await(heard.DoneAsync(default), "Stop to finish the metrics action");
            Assert.Equal((true, "Calculate Code Metrics stopped."), (heard.Outcome?.Failed, heard.Outcome?.Said.English));
            Assert.Null(window.Actions.Work.Of(AppActions.CalculateCodeMetrics));
        }
        finally
        {
            release.TrySetResult();
        }
    }

    private static void CheckMetricsTips(MainWindow window, ColumnTitles titles)
    {
        Assert.Equal(11, titles.Titles.Count);
        Assert.All(titles.Titles.Skip(1), title =>
        {
            Button heading = Assert.IsType<Button>(title.Parent);
            Assert.False(string.IsNullOrWhiteSpace(Assert.IsType<TextBlock>(ToolTip.GetTip(heading)).Text), title.Text);
            Assert.Equal(PlacementMode.Top, ToolTip.GetPlacement(heading));
        });
        Button maintainability = Assert.IsType<Button>(titles.Titles[1].Parent);
        TextBlock words = Assert.IsType<TextBlock>(ToolTip.GetTip(maintainability));
        Ui.Hover(maintainability);
        Ui.WaitFor(() => words.IsEffectivelyVisible && words.Bounds.Height > 0, "the Maintainability Index explanation");
        Assert.Contains("0–100", words.Text, StringComparison.Ordinal);
        Assert.Equal(TextAlignment.Left, words.TextAlignment);
        Point bottom = words.TranslatePoint(new Point(0, words.Bounds.Height), window)!.Value;
        Assert.True(bottom.Y <= maintainability.TranslatePoint(default, window)!.Value.Y, "The tooltip covers the heading or values");
        ToolTip.SetIsOpen(maintainability, false);
    }

    private static IEnumerable<Grid> MetricRows(Control view) => view.GetVisualDescendants().OfType<Grid>()
        .Where(grid => grid.IsEffectivelyVisible && grid.DataContext is ITreeRow && grid.Children is [DockPanel, ..] && grid.Children.Count == 11);

    private static string RowName(Grid row) => ((DockPanel)row.Children[0]).Children.OfType<TextBlock>().Single().Text!;
    private static Grid MetricRow(Control view, string name, int depth) =>
        Assert.Single(MetricRows(view), row => RowName(row) == name && ((ITreeRow)row.DataContext!).Depth == depth);
    private static int[] MetricValues(Control view, string name, int depth) =>
        [.. MetricRow(view, name, depth).Children.OfType<TextBlock>()
            .Select(cell => int.TryParse(cell.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out int value) ? value : -1)];
}
