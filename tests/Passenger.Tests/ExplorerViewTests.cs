using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Navigation;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>The Explorer's view, the solution's projects or the folder's files: the view a person switches to, by its
/// switch, Find Action or a key of their own, is kept with the folder, which opens in it again, after a restart too, while
/// another folder opens in its own; a folder never switched opens in the Solution view, as before the view was kept. A
/// solution's first look stands open to its projects' contents, a large one's to its projects alone, and a folder opened
/// again opens its rows as they were left.</summary>
[SameOnEverySystem]
public sealed class ExplorerViewTests : IDisposable
{
    private readonly string shop = PathNames.Canonical(TestFolders.Create("explorer-view-shop-"));
    private readonly string tool = PathNames.Canonical(TestFolders.Create("explorer-view-tool-"));
    private readonly string loose = PathNames.Canonical(TestFolders.Create("explorer-view-loose-"));
    private readonly string alone = PathNames.Canonical(TestFolders.Create("explorer-view-alone-"));
    private readonly string few = PathNames.Canonical(TestFolders.Create("explorer-view-few-"));
    private readonly string many = PathNames.Canonical(TestFolders.Create("explorer-view-many-"));
    private readonly string settings = TestFolders.Create("explorer-view-settings-");

    public ExplorerViewTests()
    {
        foreach ((string folder, string name) in (ReadOnlySpan<(string, string)>)[(shop, "Shop"), (tool, "Tool")])
        {
            TestFolders.Write(folder, $"{name}/{name}.csproj", TestProjects.Console());
            TestFolders.Write(folder, $"{name}/Program.cs", $"System.Console.WriteLine(\"{name}\");\n");
            TestFolders.Write(folder, $"{name}.slnx", $"<Solution>\n  <Project Path=\"{name}/{name}.csproj\" />\n</Solution>\n");
            TestFolders.Write(folder, "scripts/build.sh", "echo build\n");
        }
        TestFolders.Write(loose, "notes.md", "# Notes\n");
        TestFolders.Write(alone, "Greeter.csproj", TestProjects.Console());
        TestFolders.Write(alone, "Program.cs", "System.Console.WriteLine(new Form1());\n");
        TestFolders.Write(alone, "Form1.cs", "partial class Form1 { }\n");
        TestFolders.Write(alone, "Form1.Designer.cs", "partial class Form1 { }\n");
        TestFolders.Write(alone, "bin/Debug/Greeter.dll", string.Empty);
        TestFolders.Write(alone, "obj/project.assets.json", "{}\n");
        Solution(few, ExplorerTree.MostProjectsOpened);
        Solution(many, ExplorerTree.MostProjectsOpened + 1);
    }

    /// <summary>A solution of so many projects: Host at its top, Seed in src/tools, the rest in src or tests in turn, and a
    /// folder of solution items alone; Host holds a folder of its own.</summary>
    private static void Solution(string folder, int projects)
    {
        StringBuilder src = new(), tools = new(), tests = new(), top = new();
        for (int i = 0; i < projects; i++)
        {
            string name = i switch { 0 => "Host", 1 => "Seed", _ => $"Lib{i}" };
            (string place, StringBuilder into) = i switch { 0 => ("", top), 1 => ("src/tools/", tools), _ when i % 2 == 0 => ("src/", src), _ => ("tests/", tests) };
            TestFolders.Write(folder, $"{place}{name}/{name}.csproj", TestProjects.Console());
            TestFolders.Write(folder, $"{place}{name}/Program.cs", $"System.Console.WriteLine(\"{name}\");\n");
            into.Append(CultureInfo.InvariantCulture, $"    <Project Path=\"{place}{name}/{name}.csproj\" />\n");
        }
        TestFolders.Write(folder, "Host/Models/Order.cs", "class Order { }\n");
        TestFolders.Write(folder, "README.md", "# Fleet\n");
        TestFolders.Write(folder, "Fleet.slnx", "<Solution>\n  <Folder Name=\"/Solution Items/\">\n    <File Path=\"README.md\" />\n  </Folder>\n"
            + $"  <Folder Name=\"/src/\">\n{src}  </Folder>\n  <Folder Name=\"/src/tools/\">\n{tools}  </Folder>\n  <Folder Name=\"/tests/\">\n{tests}  </Folder>\n"
            + $"{top.ToString().Replace("    <", "  <", StringComparison.Ordinal)}</Solution>\n");
    }

    public void Dispose()
    {
        TestFolders.Delete(shop);
        TestFolders.Delete(tool);
        TestFolders.Delete(loose);
        TestFolders.Delete(alone);
        TestFolders.Delete(few);
        TestFolders.Delete(many);
        TestFolders.Delete(settings);
    }

    /// <summary>The files view chosen comes back as the folder opens again and after a restart, each folder in the view
    /// chosen last in it, and a folder an older Passenger kept in the solution view, as one flow, each step the check
    /// one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void Each_folder_opens_in_the_Explorer_view_chosen_last_in_it()
    {
        Flow.StepApart<ExplorerViewTests>("the files view chosen by the switch comes back as the folder opens again and after a restart", t => t.The_files_view_chosen_by_the_switch_comes_back_as_the_folder_opens_again_and_after_a_restart());
        Flow.StepApart<ExplorerViewTests>("each folder opens in the view chosen last in it and one never switched in the solution view", t => t.Each_folder_opens_in_the_view_chosen_last_in_it_and_one_never_switched_in_the_solution_view());
        Flow.StepApart<ExplorerViewTests>("a folders state an older passenger wrote without the view opens in the solution view", t => t.A_folders_state_an_older_passenger_wrote_without_the_view_opens_in_the_solution_view());
        Flow.StepApart<ExplorerViewTests>("a folder holding a lone project opens as that project and one with another project under it as the folder", t => t.A_folder_holding_a_lone_project_opens_as_that_project_and_one_with_another_project_under_it_as_the_folder());
        Flow.StepApart<ExplorerViewTests>("a solution first opened stands open to its projects contents or past nine projects to its projects and opened again as it was left", t => t.A_solution_first_opened_stands_open_to_its_projects_contents_or_past_nine_projects_to_its_projects_and_opened_again_as_it_was_left());
    }

    /// <summary>A solution opened with no rows kept stands open to what the person came to see: its folders down to its
    /// projects and, of a solution of at most nine, each project to its Dependencies and top files, those still closed; of
    /// ten, its projects closed under their folders, a list to choose from. A folder of solution items alone stays closed. The
    /// rows the person then closes and opens are the folder's: a switch to the Files view and back, and a restart, bring
    /// them back as they were left, never the first look over them.</summary>
    private void A_solution_first_opened_stands_open_to_its_projects_contents_or_past_nine_projects_to_its_projects_and_opened_again_as_it_was_left()
    {
        MainWindow window = Keeping(shop);
        ExplorerTree tree = window.ExplorerView.Tree;
        Assert.True(Rows(tree) == "Shop+ | Shop+ | Dependencies | Program.cs",
            $"A solution of one project first opened as {Rows(tree)}, where its project stands open to its Dependencies and Program.cs");
        window.Close();
        Ui.Settle();

        window = Keeping(many);
        tree = window.ExplorerView.Tree;
        string shown = Rows(tree);
        Assert.True(tree.Rows.Count(r => r.Kind == NodeKind.Project) == ExplorerTree.MostProjectsOpened + 1
            && tree.Rows.All(r => r.Kind == NodeKind.Project ? !r.IsExpanded : r.Kind != NodeKind.SolutionFolder || r.IsExpanded == r.Name is not "Solution Items"),
            $"A solution of {ExplorerTree.MostProjectsOpened + 1} projects first opened as {shown}, where its folders stand open to its projects, each closed, and Solution Items closed");
        window.Close();
        Ui.Settle();

        window = Keeping(few);
        tree = window.ExplorerView.Tree;
        shown = Rows(tree);
        Assert.True(tree.Rows.Count(r => r is { Kind: NodeKind.Project, IsExpanded: true }) == ExplorerTree.MostProjectsOpened
            && tree.Rows.Where(r => r.Kind == NodeKind.SolutionFolder).All(r => r.IsExpanded == r.Name is not "Solution Items")
            && tree.Rows.Count(r => r is { Kind: NodeKind.Dependencies, IsExpanded: false }) == ExplorerTree.MostProjectsOpened && shown.Contains("Host+ | Dependencies | Models | Program.cs", StringComparison.Ordinal),
            $"A solution of {ExplorerTree.MostProjectsOpened} projects first opened as {shown}, where its folders and every project stand open, their rows closed");

        Ui.ClickRow(window, tree.Rows.Single(r => r is { Kind: NodeKind.Project, Name: "Seed" }));
        Ui.Press(window, "LEFT");
        Ui.ClickRow(window, tree.Rows.Single(r => r.Path == Path.Combine(few, "Host", "Models")));
        Ui.Press(window, "RIGHT");
        string left = Rows(tree);
        Assert.True(left.Contains("Seed |", StringComparison.Ordinal) && left.Contains("Models+ | Order.cs", StringComparison.Ordinal),
            $"Left on Seed and Right on Host's Models left the rows {left}");
        Ui.Click(window.ExplorerView.ViewSwitchButton);
        Assert.True(Shown(window) == ExplorerViewKind.Files && tree.Rows.Count(r => r.IsExpanded) == 1,
            $"The Files view first opened as {Rows(tree)}, where only the folder's top stands open");
        Ui.Click(window.ExplorerView.ViewSwitchButton);
        Assert.True(Rows(tree) == left, $"Switched to the Files view and back, the Solution view shows {Rows(tree)}, not the rows left: {left}");
        window.Close();
        Ui.Settle();

        window = Keeping(few);
        tree = window.ExplorerView.Tree;
        Assert.True(Rows(tree) == left, $"After a restart the solution opened as {Rows(tree)}, not as it was left: {left}");
        window.Close();
    }

    /// <summary>The Explorer's rows as names, each open one marked +, between bars.</summary>
    private static string Rows(ExplorerTree tree) => string.Join(" | ", tree.Rows.Select(r => r.Name + (r.IsExpanded ? "+" : "")));

    /// <summary>A folder whose top holds one .csproj and no solution opens as that project, as its own file does: named so,
    /// in the project's view, its build output out of sight and a form's designer file under the form; the Files view a
    /// switch away. Once another project stands under it, it opens as the folder of both.</summary>
    private void A_folder_holding_a_lone_project_opens_as_that_project_and_one_with_another_project_under_it_as_the_folder()
    {
        MainWindow window = Keeping(alone);
        Assert.True(Shown(window) == ExplorerViewKind.Solution && window.WorkspaceModel?.ProjectFile == Path.Combine(alone, "Greeter.csproj")
            && window.Title == "Greeter", $"A folder holding Greeter.csproj alone opened as {window.WorkspaceModel?.OpenedAs}, titled {window.Title}, in the {Shown(window)} view");
        Assert.True(window.Status == "Greeter" && window.EditorArea.FolderNamed == "Greeter" && window.FindControl<TextBlock>("ProjectName")!.Text == "Greeter",
            $"With no file shown, the status bar names the folder \"{window.Status}\" and the editors' empty area \"{window.EditorArea.FolderNamed}\", where the toolbar and the title name it Greeter");
        ExplorerTree tree = window.ExplorerView.Tree;
        Assert.True(tree.Rows.Single(r => r.Kind == NodeKind.Project).IsExpanded, $"The project's view opened as {Rows(tree)}, its project closed");
        ExplorerNode form = tree.Rows.Single(r => r.Path == Path.Combine(alone, "Form1.cs"));
        tree.Expand(form);
        Ui.Settle();
        string[] rows = [.. tree.Rows.Select(r => new string(' ', r.Depth * 2) + r.Name)];
        Assert.True(!rows.Any(r => r.Trim() is "bin" or "obj") && rows.Contains(new string(' ', (form.Depth + 1) * 2) + "Form1.Designer.cs")
            && tree.Rows.IndexOf(tree.Rows.Single(r => r.Name == "Form1.Designer.cs")) == tree.Rows.IndexOf(form) + 1,
            $"The project's view lists:\n{string.Join('\n', rows)}\nwhere bin and obj are out of sight and Form1.Designer.cs stands under Form1.cs");
        window.Close();
        Ui.Settle();

        TestFolders.Write(alone, "tools/Seed/Seed.csproj", TestProjects.Console());
        window = Keeping(alone);
        Ui.WaitFor(() => window.WorkspaceModel?.Projects.Count == 2, () => $"the walk to find Seed.csproj under Greeter's folder; the workspace has {window.WorkspaceModel?.Projects.Count} projects");
        Assert.True(Shown(window) == ExplorerViewKind.Files && window.WorkspaceModel?.ProjectFile is null,
            $"A folder holding Greeter.csproj and Seed.csproj under it opened as {window.WorkspaceModel?.OpenedAs}, in the {Shown(window)} view, where it is the folder of both");
        window.Close();
    }

    private void The_files_view_chosen_by_the_switch_comes_back_as_the_folder_opens_again_and_after_a_restart()
    {
        MainWindow window = Keeping(shop);
        Assert.Equal(ExplorerViewKind.Solution, Shown(window));
        Ui.Click(window.ExplorerView.ViewSwitchButton);
        Assert.Equal(ExplorerViewKind.Files, Shown(window));

        // Closed under another language, the toolbar and the status bar say No solution in it, and again as English comes back.
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        try
        {
            Assert.Null(window.CloseSolution());
            Ui.Settle();
            string? named = window.FindControl<TextBlock>("ProjectName")!.Text;
            Assert.True(named == WindowWords.NoSolution.Shown, $"Closed, the toolbar's solution widget still reads {named}, where no solution is open");
            Assert.True(window.Status == WindowWords.NoSolution.Shown && window.Status != WindowWords.NoSolution.English,
                $"Closed under the pseudo-locale, the status bar reads \"{window.Status}\", not No solution in it");
            UiLanguage.Put(UiLanguage.English);
            Ui.Settle();
            Assert.True(window.Status == WindowWords.NoSolution.English,
                $"The status bar reads \"{window.Status}\" once English is in force: the No solution it gave itself as the folder closed is not said again as the language changes");
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
        }
        window.OpenFolder(shop);
        Ui.Settle();
        Assert.True(Shown(window) == ExplorerViewKind.Files, "Closed and opened again, the folder's Explorer went back to the Solution view the person switched away from");
        window.Close();

        MainWindow restarted = Keeping(shop);
        Assert.True(Shown(restarted) == ExplorerViewKind.Files, "After a restart the folder's Explorer opened in the Solution view, not the Files view the person left it in");
        restarted.Close();
    }

    private void Each_folder_opens_in_the_view_chosen_last_in_it_and_one_never_switched_in_the_solution_view()
    {
        MainWindow window = Keeping(shop);
        Ui.Click(window.ExplorerView.ViewSwitchButton);
        Assert.Equal(ExplorerViewKind.Files, Shown(window));

        window.OpenFolder(tool);
        Ui.Settle();
        Assert.True(Shown(window) == ExplorerViewKind.Solution, "A folder never switched opened in the Files view another folder was left in");
        window.OpenFolder(shop);
        Ui.Settle();
        Assert.True(Shown(window) == ExplorerViewKind.Files, "Opened again after another folder, the folder lost the Files view it was left in");

        Ui.Click(window.ExplorerView.ViewSwitchButton);
        window.OpenFolder(tool);
        Ui.Settle();
        Ui.Click(window.ExplorerView.ViewSwitchButton);
        window.OpenFolder(shop);
        Ui.Settle();
        Assert.True(Shown(window) == ExplorerViewKind.Solution, "Switched back to the Solution view, the folder opened again in the Files view");
        window.OpenFolder(tool);
        Ui.Settle();
        Assert.True(Shown(window) == ExplorerViewKind.Files, "The second folder lost the Files view it was left in");
        window.Close();
    }

    private void A_folders_state_an_older_passenger_wrote_without_the_view_opens_in_the_solution_view()
    {
        TestFolders.Write(ProjectState.FolderOf(settings, shop), "workspace.json", JsonSerializer.Serialize(new
        {
            version = 1,
            recentFiles = new[] { Path.Combine(shop, "Shop", "Program.cs") },
            unloadedProjects = Array.Empty<string>(),
            godotEditorOffered = false,
        }));
        MainWindow window = Keeping(shop);
        Assert.True(Shown(window) == ExplorerViewKind.Solution, "A folder whose state an older Passenger wrote, with no view in it, opened in the Files view");
        Assert.True(window.ExplorerView.Tree.Rows.Single(r => r.Kind == NodeKind.Project).IsExpanded,
            $"A folder whose state an older Passenger wrote, with no rows in it, opened as {Rows(window.ExplorerView.Tree)}, its project closed");
        Ui.Click(window.ExplorerView.ViewSwitchButton);
        Reopen(window);
        Assert.True(Shown(window) == ExplorerViewKind.Files, "A folder whose state an older Passenger wrote did not keep the view switched to since");
        window.Close();
    }

    /// <summary>The view the Explorer shows, as its rows and its switch's words both say it, failing where they differ.</summary>
    private static ExplorerViewKind Shown(MainWindow window)
    {
        ExplorerViewKind shown = window.ExplorerView.ViewShown;
        string? words = window.ExplorerView.ViewSwitchButton.GetVisualDescendants().OfType<TextBlock>().Single().Text;
        Assert.True(words == shown.ToString(), $"The Explorer shows its {shown} view while its switch says {words}");
        return shown;
    }

    /// <summary>The folder open closed and opened again in the same window.</summary>
    private static void Reopen(MainWindow window)
    {
        string folder = window.Folder!;
        Assert.Null(window.CloseSolution());
        Ui.Settle();
        window.OpenFolder(folder);
        Ui.Settle();
    }

    /// <summary>A window keeping its state in the test's own folder, as a person's does, with a folder open in it.</summary>
    private MainWindow Keeping(string folder)
    {
        MainWindow window = new() { Width = 1000, Height = 700, StartsLanguageServer = false, StateFolder = settings };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Count > 0, "the Explorer's rows");
        return window;
    }
}
