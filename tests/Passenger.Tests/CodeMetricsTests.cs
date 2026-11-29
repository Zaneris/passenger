using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Explorer;

namespace Passenger.Tests;

public sealed class CodeMetricsTests(CodeMetricsTests.Solution solution) : IClassFixture<CodeMetricsTests.Solution>
{
    /// <summary>The solution report counts linked files once while measuring each project's compilation.</summary>
    [AvaloniaFact]
    public void Solution_metrics_aggregate_project_metrics_and_deduplicate_physical_lines()
    {
        MainWindow window = solution.Open(solution.PathOf("Catalog/Base.cs"), width: 1580, height: 700);
        try
        {
            ExplorerNode root = Assert.IsType<ExplorerNode>(window.ExplorerView.Tree.Root);
            Ui.ChooseFromRowMenu(window, root, "Tools", "Calculate Code Metrics");
            Ui.WaitFor(() => window.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == "Solution summary"),
                "the solution metrics and its project rows");
            DockHost dock = window.DockHost;
            ToolWindow metrics = dock[ToolWindowIds.CodeMetrics];
            Assert.Equal(ToolMode.Docked, metrics.Mode);
            Assert.Equal(ToolAnchor.BottomLeft, metrics.Anchor);
            Assert.Equal(dock[ToolWindowIds.Debug].Anchor, metrics.Anchor);
            Assert.Equal(dock[ToolWindowIds.NuGet].Anchor, metrics.Anchor);
            Control view = metrics.Content;
            ColumnTitles titles = Assert.Single(view.GetVisualDescendants().OfType<ColumnTitles>());
            Assert.Equal(11, titles.Titles.Count);
            Assert.All(titles.Titles.Skip(1), title =>
            {
                ToolTip tip = Assert.IsType<ToolTip>(ToolTip.GetTip(title));
                Assert.False(string.IsNullOrWhiteSpace(tip.Content as string), title.Text);
                Assert.Equal(PlacementMode.Top, ToolTip.GetPlacement(title));
            });
            TextBlock maintainability = Assert.Single(titles.Titles, title => title.Text == "Maintainability");
            ToolTip explanation = Assert.IsType<ToolTip>(ToolTip.GetTip(maintainability));
            Ui.Hover(maintainability);
            Ui.WaitFor(() => explanation.IsEffectivelyVisible && explanation.Bounds.Height > 0, "the Maintainability Index explanation");
            TextBlock words = Assert.Single(explanation.GetVisualDescendants().OfType<TextBlock>());
            Assert.Contains("0–100", words.Text, StringComparison.Ordinal);
            Assert.Equal(TextAlignment.Left, words.TextAlignment);
            Point bottom = explanation.TranslatePoint(new Point(0, explanation.Bounds.Height), window)!.Value;
            Assert.True(bottom.Y <= maintainability.TranslatePoint(default, window)!.Value.Y, "The tooltip covers the heading or values");
            ToolTip.SetIsOpen(maintainability, false);

            int[] catalog = Values(view, "Catalog");
            int[] reports = Values(view, "Reports");
            int[] summary = Values(view, "Solution summary");
            Assert.Equal<int>([9, 4, 1, 14], catalog[6..]);
            Assert.Equal<int>([8, 3, 1, 12], reports[6..]);
            Assert.Equal<int>([13, 4, 1, 18], summary[6..]);
            Assert.Equal(catalog[1] + reports[1], summary[1]);
            Assert.Equal(catalog[4] + reports[4], summary[4]);
            Assert.Equal(catalog[5] + reports[5], summary[5]);
            Assert.True(reports[2] > catalog[2], "The Reports project has a deeper inheritance chain");
            Assert.Equal(reports[2], summary[2]);
            Assert.True(summary[3] < catalog[3] + reports[3], "Both projects reference the same System.Uri type");
            Assert.Equal((int)Math.Round((3 * catalog[0] + 2 * reports[0]) / 5.0), summary[0]);

            ExplorerNode catalogProject = Assert.Single(root.Children!, node => node.Name == "Catalog");
            Ui.ChooseFromRowMenu(window, catalogProject, "Tools", "Calculate Code Metrics");
            Ui.WaitFor(() => view.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == "Project"),
                "the report for the selected project");
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Solution summary");
            Assert.Equal(catalog, Values(view, "Catalog"));

            ToggleButton stripe = Assert.Single(dock.GetVisualDescendants().OfType<ToggleButton>(), button => Equals(button.Tag, metrics.Id));
            Assert.True(stripe.IsEffectivelyVisible);
            DockPanel pane = view.GetVisualAncestors().OfType<DockPanel>().First();
            Button hide = Assert.Single(pane.GetVisualDescendants().OfType<Button>(), button => button.Name == AppActions.HideToolWindow);
            Ui.Click(hide);
            Assert.False(metrics.IsShown);
            Ui.Click(stripe);
            Assert.True(metrics.IsShown);
            Assert.Equal(catalog, Values(view, "Catalog"));

            Ui.Run(window, AppActions.ShowDebug);
            Assert.True(dock.IsShown(ToolWindowIds.Debug));
            Assert.False(metrics.IsShown);
            Assert.True(window.Perform(AppActions.ShowCodeMetrics));
            Ui.Settle();
            Assert.True(metrics.IsShown);
            Assert.False(dock.IsShown(ToolWindowIds.Debug));
            Assert.Equal(catalog, Values(view, "Catalog"));
            Assert.Equal("Base.cs", window.EditorArea.Active?.Name);
        }
        finally
        {
            window.Close();
        }
    }

    private static int[] Values(Control view, string row)
    {
        TextBlock name = Assert.Single(view.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == row && text.Parent is Grid);
        Grid grid = Assert.IsType<Grid>(name.Parent);
        return [.. grid.Children.OfType<TextBlock>().Skip(1).Select(text => int.Parse(text.Text!, NumberStyles.Number, CultureInfo.InvariantCulture))];
    }

    public sealed class Solution : SharedProject
    {
        public Solution() : base("code-metrics-")
        {
            Directory.CreateDirectory(PathOf("Catalog"));
            Directory.CreateDirectory(PathOf("Reports"));
            File.WriteAllText(PathOf("Shop.slnx"), """
                <Solution>
                  <Project Path="Catalog/Catalog.csproj" />
                  <Project Path="Reports/Reports.csproj" />
                </Solution>
                """);
            const string Linked = "    <Compile Include=\"../Linked.cs\" Link=\"Linked.cs\" />\n";
            File.WriteAllText(PathOf("Catalog/Catalog.csproj"), TestProjects.Library().With($"  <ItemGroup>\n{Linked}  </ItemGroup>\n"));
            File.WriteAllText(PathOf("Reports/Reports.csproj"), TestProjects.Library().With(
                $"  <ItemGroup>\n{Linked}    <ProjectReference Include=\"../Catalog/Catalog.csproj\" />\n  </ItemGroup>\n"));
            File.WriteAllText(PathOf("Catalog/Base.cs"),
                "// Catalog base\npublic class Base\n{\n    public System.Uri Path => new(\"https://example.test\"); // comment after code\n}\n"
                + "public sealed class Sku { }\n");
            File.WriteAllText(PathOf("Reports/Child.cs"),
                "public sealed class Child : Base\n{\n    public System.Uri Format(bool full) => full ? Path : new(\"https://example.test/report\");\n}\n");
            File.WriteAllText(PathOf("Linked.cs"), "\n/* Shared source\n   included in both compilations. */\n"
                + "/// <summary>Linked into both projects.</summary>\ninternal static class Linked\n{\n"
                + "    internal const string Marker = \"// stays code\";\n}\n");
        }
    }
}
