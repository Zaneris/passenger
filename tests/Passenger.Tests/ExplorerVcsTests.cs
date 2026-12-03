using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>A project or solution row in the Solution view shows its own file's Git status colour and letter, without
/// marking the row for edits to other files inside the project folder, keeps the mark across view switches, and clears
/// it once committed.</summary>
public sealed class ExplorerVcsTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("explorer-vcs-"));

    public ExplorerVcsTests()
    {
        TestFolders.Write(folder, "Shop.App/Shop.App.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Shop.App/Program.cs", "System.Console.WriteLine(\"Shop\");\n");
        TestFolders.Write(folder, "Shop.Core/Shop.Core.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Shop.Core/Product.cs", "namespace Shop.Core;\n\npublic class Product\n{\n}\n");
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Shop.App/Shop.App.csproj\" />\n  <Project Path=\"Shop.Core/Shop.Core.csproj\" />\n</Solution>\n");
    }

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void Project_and_solution_rows_show_their_own_files_git_status_and_clear_it_once_committed()
    {
        TestGit.Init(folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            string solution = Path.Combine(folder, "Shop.slnx");
            string appProject = Path.Combine(folder, "Shop.App", "Shop.App.csproj");
            string coreProject = Path.Combine(folder, "Shop.Core", "Shop.Core.csproj");
            string program = Path.Combine(folder, "Shop.App", "Program.cs");

            Ui.WaitFor(() => window.ExplorerView.Tree.IsSolutionView && window.ExplorerView.Tree.Rows.Any(r => r.Kind == NodeKind.Project), "the Solution view's projects");
            Ui.Landed(() => window.Vcs.Branch == "main", "the main branch");
            Assert.Null(RowOf(window, NodeKind.Solution, solution).Change);
            Assert.Null(RowOf(window, NodeKind.Project, appProject).Change);
            Assert.Null(RowOf(window, NodeKind.Project, coreProject).Change);

            window.ExplorerView.Reveal(program);
            Ui.Settle();
            TestFolders.Write(folder, "Shop.App/Program.cs", "System.Console.WriteLine(\"Shop\");\n// edited\n");
            Ui.WaitFor(() => RowOf(window, NodeKind.File, program).Change == ChangeKind.Modified, "Program.cs marked modified");
            Assert.Null(RowOf(window, NodeKind.Project, appProject).Change);
            Assert.Null(RowOf(window, NodeKind.Project, coreProject).Change);
            Assert.Null(RowOf(window, NodeKind.Solution, solution).Change);

            TestFolders.Write(folder, "Shop.Core/Shop.Core.csproj",
                TestProjects.Library().Replace("</Project>", "  <!-- edited -->\n</Project>", StringComparison.Ordinal));
            Ui.WaitFor(() => RowOf(window, NodeKind.Project, coreProject).Change == ChangeKind.Modified, "Shop.Core project row marked modified");
            Assert.Null(RowOf(window, NodeKind.Project, appProject).Change);
            Assert.Null(RowOf(window, NodeKind.Solution, solution).Change);
            Control visualRow = Ui.Row(window.ExplorerView, RowOf(window, NodeKind.Project, coreProject));
            Assert.Contains(visualRow.GetVisualDescendants().OfType<TextBlock>(),
                t => t.IsVisible && t.Text == "M" && t.Classes.Contains(StyleClasses.VcsModified));

            TestFolders.Write(folder, "Shop.slnx",
                "<Solution>\n  <Project Path=\"Shop.App/Shop.App.csproj\" />\n  <Project Path=\"Shop.Core/Shop.Core.csproj\" />\n  <!-- edited -->\n</Solution>\n");
            Ui.WaitFor(() => RowOf(window, NodeKind.Solution, solution).Change == ChangeKind.Modified, "Shop solution row marked modified");

            window.ExplorerView.ShowView(ExplorerViewKind.Files);
            Ui.WaitFor(() => !window.ExplorerView.Tree.IsSolutionView, "the Files view");
            window.ExplorerView.ShowView(ExplorerViewKind.Solution);
            Ui.WaitFor(() => window.ExplorerView.Tree.IsSolutionView && window.ExplorerView.Tree.Rows.Any(r => r.Kind == NodeKind.Project), "the Solution view again");
            Assert.Equal(ChangeKind.Modified, RowOf(window, NodeKind.Solution, solution).Change);
            Assert.Equal(ChangeKind.Modified, RowOf(window, NodeKind.Project, coreProject).Change);

            TestGit.Run(folder, "commit", "-q", "-am", "Commit project and solution edits");
            Ui.WaitFor(() => RowOf(window, NodeKind.Project, coreProject).Change is null && RowOf(window, NodeKind.Solution, solution).Change is null,
                () => $"After commit Shop.Core is {RowOf(window, NodeKind.Project, coreProject).Change?.ToString() ?? "unchanged"} and Shop is {RowOf(window, NodeKind.Solution, solution).Change?.ToString() ?? "unchanged"}");
        }
        finally
        {
            window.Close();
        }
    }

    private static ExplorerNode RowOf(MainWindow window, NodeKind kind, string path) =>
        window.ExplorerView.Tree.Rows.First(r => r.Kind == kind && r.Path == path);
}
