using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Win32.SafeHandles;
using Passenger.App.Debugging;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>The Explorer's operations on a project and on what its file names: one deleted, moved or renamed takes its
/// folder, its paths and what its build leaves out along, a delete leaving the solution too, and Add Existing Item
/// copies files in, links them or adds them in place.</summary>
[AboutMacOS("moves and deletes projects with their folders on macOS's own disks, to its Trash")]
public sealed class ExplorerProjectsTests : ExplorerRig
{
    public ExplorerProjectsTests() : this(TestFolders.Create("files-"), initialized: false)
    {
    }

    private ExplorerProjectsTests(string folder, bool initialized = false)
        : base(folder, initialized)
    {
    }

    /// <summary>A project deleted, moved or renamed in the Explorer takes its folder, its imports, its directives and
    /// what its build leaves out along, one Undo putting each back, and on Windows a folder a program holds is refused
    /// naming it, as one flow.</summary>
    [AvaloniaFact]
    public void Projects_moved_renamed_or_deleted_in_the_Explorer_take_their_paths_and_builds_along()
    {
        List<ExplorerProjectsTests> toDispose = [];
        ExplorerProjectsTests Make()
        {
            ExplorerProjectsTests instance = new();
            toDispose.Add(instance);
            return instance;
        }
        MainWindow? shared = null;
        try
        {
            Flow.Step("Delete on a project in its own folder moves that folder to the Trash only once asked again and one beside its solution leaves the folder", () => Make().Delete_on_a_project_in_its_own_folder_moves_that_folder_to_the_Trash_only_once_asked_again_and_one_beside_its_solution_leaves_the_folder(ref shared));
            Flow.Step("Undo of a project removed with its folder brings back both and redo takes both again", () => Make().Undo_of_a_project_removed_with_its_folder_brings_back_both_and_redo_takes_both_again(ref shared));
            Flow.Step("a folder renamed keeps out of the build the files its project removed by name or by glob and undo puts the project back", () => Make().A_folder_renamed_keeps_out_of_the_build_the_files_its_project_removed_by_name_or_by_glob_and_undo_puts_the_project_back(ref shared));
            Flow.Step("what was chosen for a project stays with it as its folder is renamed and undo brings both back", () => Make().What_was_chosen_for_a_project_stays_with_it_as_its_folder_is_renamed_and_undo_brings_both_back(ref shared));
            Flow.Step("a programs directives follow the project it names and the program itself moved and one undo puts each back", () => Make().A_programs_directives_follow_the_project_it_names_and_the_program_itself_moved_and_one_undo_puts_each_back(ref shared));
            Flow.Step("a project moved deeper follows its import and hint path and another projects import into it and still builds", () => Make().A_project_moved_deeper_follows_its_import_and_hint_path_and_another_projects_import_into_it_and_still_builds(ref shared));
            Flow.Step("a web projects Properties and wwwroot list first in the file system view once evaluated and refuse delete and rename", () => Make().A_web_projects_Properties_and_wwwroot_list_first_in_the_file_system_view_once_evaluated_and_refuse_delete_and_rename(ref shared));
        }
        finally
        {
            shared?.Close();
            DisposeAll(toDispose);
        }
    }

    /// <summary>Add Existing Item on a project or a folder of one copies files in, links them from where they are or adds
    /// them in place, each add one command of Undo, a project listing its files one by one given an item for its copy, and
    /// greys on a read-only or shared project saying why, as one flow.</summary>
    [AvaloniaFact]
    public void Add_Existing_Item_takes_files_into_a_project_copied_linked_or_in_place()
    {
        List<ExplorerProjectsTests> toDispose = [];
        ExplorerProjectsTests Make()
        {
            ExplorerProjectsTests instance = new();
            toDispose.Add(instance);
            return instance;
        }
        MainWindow? shared = null;
        try
        {
            Flow.Step("Add Existing Item copies a file in links one where it is and adds one in place each one command of Undo", () => Make().Add_Existing_Item_copies_a_file_in_links_one_where_it_is_and_adds_one_in_place_each_one_command_of_Undo(ref shared));
            Flow.Step("Add Existing Item gives a project listing its files an item for its copy and greys on a read only or shared project", () => Make().Add_Existing_Item_gives_a_project_listing_its_files_an_item_for_its_copy_and_greys_on_a_read_only_or_shared_project(ref shared));
            Flow.Step("a file made pasted or dropped in a project that names its files is given its item as one step of Undo", () => Make().A_file_made_pasted_or_dropped_in_a_project_that_names_its_files_is_given_its_item_as_one_step_of_undo(ref shared));
            Flow.Step("a file made in an F# program goes before the file F# runs as the program and the program builds", () => Make().A_file_made_in_an_FSharp_program_goes_before_the_file_FSharp_runs_as_the_program_and_the_program_builds());
        }
        finally
        {
            shared?.Close();
            DisposeAll(toDispose);
        }
    }

    private void Delete_on_a_project_in_its_own_folder_moves_that_folder_to_the_Trash_only_once_asked_again_and_one_beside_its_solution_leaves_the_folder(ref MainWindow? shared)
    {
        string library = Directory.CreateDirectory(Path.Combine(folder, "Lib")).FullName;
        File.Copy(Path.Combine(folder, "Shop.csproj"), Path.Combine(library, "Lib.csproj"));
        string solution = Path.Combine(folder, "Shop.slnx");
        File.WriteAllText(solution, "<Solution>\n  <Project Path=\"Shop.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
        MainWindow window = OpenOrSwitch(ref shared);
        List<string> asked = Answer(window);

        Ui.ClickRow(window, Assert.Single(window.ExplorerView.Tree.Rows, r => r.Kind == NodeKind.Project && r.Name == "Lib"));
        Ui.Press(window, "BACK_SPACE");
        Ui.WaitFor(() => Finished(window, "Moved"), "the project's folder to go");
        Assert.Equal("Moved Lib to the Trash", window.Status);
        Assert.Equal(["Remove Project", "Delete Project Files"], asked);
        Assert.False(Directory.Exists(library), $"The project's own folder stayed after the second question was answered, holding [{string.Join(", ", Left(library))}]");
        Assert.True(File.Exists(Path.Combine(trash, "Lib", "Lib.csproj")), "The project's folder is not in the Trash");
        string left = File.ReadAllText(solution);
        Assert.Contains("Shop.csproj", left, StringComparison.Ordinal);
        Assert.DoesNotContain("Lib.csproj", left, StringComparison.Ordinal);

        // The project and the solution share the repository's top folder, which Delete must never offer to trash.
        asked.Clear();
        Ui.ClickRow(window, Assert.Single(window.ExplorerView.Tree.Rows, r => r.Kind == NodeKind.Project));
        Ui.Press(window, "BACK_SPACE");
        Ui.WaitFor(() => Finished(window, "Removed"), "the project's removal");
        Assert.Equal("Removed Shop from Shop", window.Status);
        Assert.DoesNotContain("Shop.csproj", File.ReadAllText(solution), StringComparison.Ordinal);
        Assert.Equal(["Remove Project"], asked);
        Assert.True(File.Exists(Path.Combine(folder, "Shop.csproj")), "The project's file went with it");
        Assert.True(Directory.Exists(Path.Combine(folder, "Models")), "The folder beside the solution went to the Trash");
        Assert.True(Directory.EnumerateFileSystemEntries(trash).Select(Path.GetFileName).SequenceEqual(["Lib"]),
            $"Removing the project beside its solution put [{string.Join(", ", Directory.EnumerateFileSystemEntries(trash).Select(Path.GetFileName))}] in the Trash, where only Lib was");
        Assert.DoesNotContain(window.ExplorerView.Tree.Rows, r => r.Kind == NodeKind.Project);
    }

    /// <summary>A project removed with its folder moved to the Trash, as the second question asks, is one command: one Undo
    /// puts the project back in the solution and brings its folder back out of the Trash, and Redo takes both away again.</summary>
    private void Undo_of_a_project_removed_with_its_folder_brings_back_both_and_redo_takes_both_again(ref MainWindow? shared)
    {
        string library = Directory.CreateDirectory(Path.Combine(folder, "Lib")).FullName;
        File.Copy(Path.Combine(folder, "Shop.csproj"), Path.Combine(library, "Lib.csproj"));
        File.WriteAllText(Path.Combine(library, "Shelf.cs"), "class Shelf { }\n");
        string solution = Path.Combine(folder, "Shop.slnx");
        string listed = "<Solution>\n  <Project Path=\"Shop.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n";
        File.WriteAllText(solution, listed);
        MainWindow window = OpenOrSwitch(ref shared);
        List<string> asked = Questions(window);

        Ui.ClickRow(window, Assert.Single(window.ExplorerView.Tree.Rows, r => r.Kind == NodeKind.Project && r.Name == "Lib"));
        Ui.Press(window, "BACK_SPACE");
        Ui.WaitFor(() => Finished(window, "Moved"), "the project's folder to go");
        Assert.False(Directory.Exists(library), $"Lib's folder stayed: {window.Status}");
        Assert.DoesNotContain("Lib.csproj", File.ReadAllText(solution), StringComparison.Ordinal);
        Assert.Equal("Remove Project Lib", window.EditorArea.Commands.ToUndo(null)?.Name.English);

        asked.Clear();
        Ui.ClickRow(window, Assert.Single(window.ExplorerView.Tree.Rows, r => r.Kind == NodeKind.Project && r.Name == "Shop"));
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => window.Status?.StartsWith("Undone", StringComparison.Ordinal) == true || window.Status?.StartsWith("Cannot", StringComparison.Ordinal) == true,
            () => $"Undo of the removal: {window.Status}");
        Assert.True(asked.Count == 1 && asked[0].Contains("brings back Lib", StringComparison.Ordinal), $"Undo asked: {string.Join(" | ", asked)}");
        Assert.True(File.ReadAllText(Path.Combine(library, "Shelf.cs")) == "class Shelf { }\n" && File.Exists(Path.Combine(library, "Lib.csproj")),
            $"Undo of the removal left Lib's folder in the Trash, holding [{string.Join(", ", Left(trash))}]: {window.Status}");
        Assert.Equal(listed, File.ReadAllText(solution));
        Assert.Empty(Directory.EnumerateFileSystemEntries(trash));

        Ui.ClickRow(window, Assert.Single(window.ExplorerView.Tree.Rows, r => r.Kind == NodeKind.Project && r.Name == "Shop"));
        Ui.Run(window, EditorActions.Redo);
        Ui.WaitFor(() => window.Status?.StartsWith("Redone", StringComparison.Ordinal) == true || window.Status?.StartsWith("Cannot", StringComparison.Ordinal) == true,
            () => $"Redo of the removal: {window.Status}");
        Assert.False(Directory.Exists(library), $"Redo of the removal left Lib's folder: {window.Status}");
        Assert.True(File.Exists(Path.Combine(trash, "Lib", "Shelf.cs")), "Redo did not move Lib's folder to the Trash again");
        Assert.DoesNotContain("Lib.csproj", File.ReadAllText(solution), StringComparison.Ordinal);
    }

    private void A_folder_renamed_keeps_out_of_the_build_the_files_its_project_removed_by_name_or_by_glob_and_undo_puts_the_project_back(ref MainWindow? shared)
    {
        // Old.cs and Stale.cs no longer compile, so the project removes them: one by its name, the other by its folder's glob.
        string project = Path.Combine(folder, "Shop.csproj");
        string written = $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n"
            + "  <ItemGroup>\n    <Compile Remove=\"Legacy\\Old.cs\" />\n    <Compile Remove=\"Legacy\\Generated\\**\" />\n    <Folder Include=\"Legacy\\Generated\\\" />\n  </ItemGroup>\n</Project>\n";
        File.WriteAllText(project, written);
        string legacy = PathNames.Canonical(Path.Combine(folder, "Legacy"));
        Directory.CreateDirectory(Path.Combine(legacy, "Generated"));
        File.WriteAllText(Path.Combine(legacy, "Kept.cs"), "namespace Shop.Legacy;\n\npublic class Kept\n{\n}\n");
        File.WriteAllText(Path.Combine(legacy, "Old.cs"), "this was C# once\n");
        File.WriteAllText(Path.Combine(legacy, "Generated", "Stale.cs"), "and so was this\n");
        MainWindow window = OpenOrSwitch(ref shared);
        List<string> asked = Answer(window);

        window.ExplorerView.Reveal(legacy);
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == legacy));
        Ui.Run(window, AppActions.Rename);
        NamePopup popup = Assert.IsType<NamePopup>(window.Popup);
        popup.Text = string.Empty;
        window.KeyTextInput("Archive");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => !window.IsPopupOpen, $"the rename to finish: {popup.Problem}");
        Assert.True(Directory.Exists(Path.Combine(folder, "Archive")), $"Legacy was not renamed: {window.Status}");
        Assert.Equal(written.Replace("Legacy\\", "Archive\\", StringComparison.Ordinal), File.ReadAllText(project));

        string archive = PathNames.Canonical(Path.Combine(folder, "Archive"));
        window.ExplorerView.Reveal(archive);
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == archive));
        Ui.Run(window, EditorActions.Undo);
        Assert.Equal(["Undo"], asked);
        Assert.True(Directory.Exists(legacy), $"Undo did not rename Archive back: {window.Status}");
        Assert.Equal(written, File.ReadAllText(project));
    }

    /// <summary>What the person chose for the projects in a folder renamed (#4286), one unloaded and one's framework, migrations, device
    /// and publish profile, is theirs still at their new paths, and at the old ones once Undo put the folder back.</summary>
    private void What_was_chosen_for_a_project_stays_with_it_as_its_folder_is_renamed_and_undo_brings_both_back(ref MainWindow? shared)
    {
        string root = PathNames.Canonical(folder);
        TestFolders.Write(root, "Libs/Lib/Lib.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFrameworks>{TestProjects.Framework};netstandard2.0</TargetFrameworks>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(root, "Libs/Old/Old.csproj", TestProjects.Library());
        TestFolders.Write(root, "Shop.slnx", "<Solution>\n  <Project Path=\"Shop.csproj\" />\n  <Project Path=\"Libs/Lib/Lib.csproj\" />\n  <Project Path=\"Libs/Old/Old.csproj\" />\n</Solution>\n");
        MainWindow window = OpenOrSwitch(ref shared);
        Answer(window);
        ProjectSession session = window.Session;
        ProjectModel? At(string place) => session.Workspace?.Projects.FirstOrDefault(p => PathNames.Same(p.Path, Path.Combine(root, place, "Lib", "Lib.csproj")));
        Ui.WaitFor(() => At("Libs")?.TargetFrameworks.Count == 2, "Lib's two frameworks");
        ProjectModel lib = At("Libs")!;
        session.ChooseUnloaded(Path.Combine(root, "Libs", "Old", "Old.csproj"), unloaded: true);
        session.Frameworks.Choose(lib, "netstandard2.0");
        session.MigrationEnvironments.Choose(lib, "Staging");
        session.MigrationFolders.Choose(lib, "Shop", "Data/Migrations");
        session.MigrationChoices.Choose(lib);
        session.MigrationChoices.ChooseStartup(lib, lib);
        session.MigrationChoices.ChooseContext(lib, "Shop");
        session.Targets.Choose(lib, new Passenger.App.Run.Devices.DeviceTarget(Passenger.App.Run.Devices.TargetPlatform.Android, "emulator-5554", "Pixel 9", Passenger.App.Run.Devices.TargetKind.Emulator, true));
        // A project that was once where this one goes gives way to it.
        session.Publishing.Published(Path.Combine(root, "Code", "Lib", "Lib.csproj"), "OfOneGone");
        session.Publishing.Published(lib.Path, "ToFolder");
        Chosen("Libs");

        window.ExplorerView.ShowView(ExplorerViewKind.Files);
        Ui.Settle();
        Choose("Libs");
        Ui.Run(window, AppActions.Rename);
        NamePopup popup = Assert.IsType<NamePopup>(window.Popup);
        popup.Text = string.Empty;
        window.KeyTextInput("Code");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => !window.IsPopupOpen && At("Code") is not null, () => $"the rename to finish: {popup.Problem}, {window.Status}");
        Chosen("Code");
        Choose("Code");
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => At("Libs") is not null, () => $"Undo to rename the folder back: {window.Status}");
        Chosen("Libs");

        void Choose(string place)
        {
            string path = Path.Combine(root, place);
            window.ExplorerView.Reveal(path);
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == path));
        }

        void Chosen(string place)
        {
            ProjectModel now = At(place)!;
            Assert.Equal((true, "netstandard2.0", "Staging", "Data/Migrations", now.Path, now.Path, "Shop", "Pixel 9", "ToFolder", now.Path),
                (session.Unloaded.SetEquals([Path.Combine(root, place, "Old", "Old.csproj")]), session.Frameworks.Of(now), session.MigrationEnvironments.Of(now), session.MigrationFolders.Of(now, "Shop"),
                    session.MigrationChoices.Project, session.MigrationChoices.StartupOf(now), session.MigrationChoices.ContextOf(now), session.Targets.Of(now)?.Name,
                    session.Publishing.ProfileOf(now.Path), session.Publishing.Last));
        }
    }

    /// <summary>A file-based program's directives follow what they name: the project its <c>#:project</c> names renamed in
    /// the Explorer, its value names the new folder and the program evaluates with the project there; the program cut and
    /// pasted into a deeper folder, its <c>#:project</c> and <c>#:include</c> name from there what they named before. One
    /// Undo puts each back whole: the folder or the program where it was, and the program's text as it was.</summary>
    private void A_programs_directives_follow_the_project_it_names_and_the_program_itself_moved_and_one_undo_puts_each_back(ref MainWindow? shared)
    {
        File.Delete(Path.Combine(folder, "Shop.csproj"));
        string root = PathNames.Canonical(folder);
        TestFolders.Write(root, "Lib/Lib.csproj", TestProjects.Library());
        TestFolders.Write(root, "Lib/Shapes.cs", "namespace Lib;\n\npublic static class Shapes\n{\n    public const string Name = \"shapes\";\n}\n");
        const string Program = "#!/usr/bin/env dotnet\n#:project ../Lib/Lib.csproj\n#:include helper.cs\nSystem.Console.WriteLine(Lib.Shapes.Name + Helper.Name);\n";
        TestFolders.Write(root, "scripts/tool.cs", Program);
        TestFolders.Write(root, "scripts/helper.cs", "static class Helper\n{\n    public const string Name = \"helper\";\n}\n");
        string cli = Directory.CreateDirectory(Path.Combine(root, "tools", "cli")).FullName;
        string tool = Path.Combine(root, "scripts", "tool.cs");
        string lib = Path.Combine(root, "Lib");
        MainWindow window = OpenOrSwitch(ref shared);
        List<string> asked = Answer(window);
        Evaluated(tool, Path.Combine(lib, "Lib.csproj"), "as written");

        Choose(lib);
        Ui.Run(window, AppActions.Rename);
        NamePopup popup = Assert.IsType<NamePopup>(window.Popup);
        popup.Text = string.Empty;
        window.KeyTextInput("Geometry");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => !window.IsPopupOpen, () => $"the rename to finish: {popup.Problem}");
        string geometry = Path.Combine(root, "Geometry");
        Assert.True(Directory.Exists(geometry), $"Lib was not renamed: {window.Status}");
        Assert.Equal(Program.Replace("../Lib/", "../Geometry/", StringComparison.Ordinal), File.ReadAllText(tool));
        Evaluated(tool, Path.Combine(geometry, "Lib.csproj"), "once Lib was renamed Geometry");

        Choose(geometry);
        Ui.Run(window, EditorActions.Undo);
        Assert.Equal(["Undo"], asked);
        Assert.True(Directory.Exists(lib) && !Directory.Exists(geometry), $"Undo did not rename Geometry back: {window.Status}");
        Assert.Equal(Program, File.ReadAllText(tool));

        Choose(tool);
        Ui.Run(window, EditorActions.Cut);
        Choose(cli);
        Ui.Run(window, EditorActions.Paste);
        Assert.Equal("Moved tool.cs to cli", window.Status);
        string moved = Path.Combine(cli, "tool.cs");
        Assert.Equal(Program.Replace("../Lib/", "../../Lib/", StringComparison.Ordinal).Replace("#:include helper.cs", "#:include ../../scripts/helper.cs", StringComparison.Ordinal),
            File.ReadAllText(moved));
        Evaluated(moved, Path.Combine(lib, "Lib.csproj"), "once it moved to tools/cli");
        Assert.True(window.Projects.Single(p => p.Path == moved).Holds(Path.Combine(root, "scripts", "helper.cs")),
            "The program moved no longer compiles the helper.cs it included, left in scripts");

        Choose(cli);
        Ui.Run(window, EditorActions.Undo);
        Assert.Equal(["Undo", "Undo"], asked);
        Assert.True(File.Exists(tool) && !File.Exists(moved), $"Undo did not move tool.cs back: {window.Status}");
        Assert.Equal(Program, File.ReadAllText(tool));

        void Choose(string path)
        {
            window.ExplorerView.Reveal(path);
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == path));
        }

        void Evaluated(string program, string referenced, string when)
        {
            string References() => window.Projects.FirstOrDefault(p => p.Path == program) is { } found
                ? found.IsEvaluated ? string.Join(", ", found.ProjectReferences) : $"not evaluated: {found.Problem ?? "not yet"}"
                : "not a project";
            Ui.WaitFor(() => References() == referenced, () => $"{Path.GetFileName(program)}, {when}, to evaluate with its #:project's {referenced} ({References()})", TimeSpan.FromMinutes(1));
        }
    }

    /// <summary>A project cut and pasted a folder deeper: its Import and its reference's HintPath name from there the files
    /// they named, and another project's Import of a file in its folder names it where it went, so both still build with
    /// the .NET command line; one Undo puts the folder and both project files back.</summary>
    private void A_project_moved_deeper_follows_its_import_and_hint_path_and_another_projects_import_into_it_and_still_builds(ref MainWindow? shared)
    {
        File.Delete(Path.Combine(folder, "Shop.csproj"));
        string root = PathNames.Canonical(folder);
        const string Defines = "<Project>\n  <PropertyGroup>\n    <DefineConstants>$(DefineConstants);{0}</DefineConstants>\n  </PropertyGroup>\n</Project>\n";
        TestFolders.Write(root, "build/common.props", string.Format(System.Globalization.CultureInfo.InvariantCulture, Defines, "COMMON"));
        TestFolders.Write(root, "native/Native.csproj", TestProjects.Library());
        TestFolders.Write(root, "native/Greeting.cs", "namespace Native;\n\npublic static class Greeting\n{\n    public const string Text = \"native\";\n}\n");
        string app = TestProjects.Library().With("  <Import Project=\"..\\..\\build\\common.props\" />\n"
            + "  <ItemGroup>\n    <Reference Include=\"Native\">\n      <HintPath>..\\..\\lib\\Native.dll</HintPath>\n    </Reference>\n  </ItemGroup>\n");
        TestFolders.Write(root, "src/App/App.csproj", app);
        TestFolders.Write(root, "src/App/App.props", string.Format(System.Globalization.CultureInfo.InvariantCulture, Defines, "APP"));
        TestFolders.Write(root, "src/App/Greeter.cs",
            "#if !COMMON\n#error build/common.props is not imported\n#endif\nnamespace App;\n\npublic static class Greeter\n{\n    public const string Text = Native.Greeting.Text;\n}\n");
        string tool = TestProjects.Library().With("  <Import Project=\"..\\App\\App.props\" />\n  <ItemGroup>\n    <ProjectReference Include=\"..\\App\\App.csproj\" />\n  </ItemGroup>\n");
        TestFolders.Write(root, "src/Tool/Tool.csproj", tool);
        TestFolders.Write(root, "src/Tool/Uses.cs", "#if !APP\n#error App.props is not imported\n#endif\nnamespace Tool;\n\npublic static class Uses\n{\n    public const string Text = App.Greeter.Text;\n}\n");
        string apps = Directory.CreateDirectory(Path.Combine(root, "src", "apps")).FullName;
        Built(Path.Combine(root, "native", "Native.csproj"), "before the test, so App has no Native.dll to reference", "-o", Path.Combine(root, "lib"));
        MainWindow window = OpenOrSwitch(ref shared);
        List<string> asked = Answer(window);

        Choose(Path.Combine(root, "src", "App"));
        Ui.Run(window, EditorActions.Cut);
        Choose(apps);
        Ui.Run(window, EditorActions.Paste);
        Assert.Equal("Moved App to apps", window.Status);
        string moved = Path.Combine(apps, "App", "App.csproj");
        string toolProject = Path.Combine(root, "src", "Tool", "Tool.csproj");
        Assert.Equal(app.Replace("..\\..\\", "..\\..\\..\\", StringComparison.Ordinal), File.ReadAllText(moved));
        Assert.Equal(tool.Replace("..\\App\\", "..\\apps\\App\\", StringComparison.Ordinal), File.ReadAllText(toolProject));
        Built(toolProject, "once App moved, so a path one of them names was left behind");

        Choose(apps);
        Ui.Run(window, EditorActions.Undo);
        Assert.Equal(["Undo"], asked);
        Assert.True(File.Exists(Path.Combine(root, "src", "App", "App.csproj")) && !File.Exists(moved), $"Undo did not move App back: {window.Status}");
        Assert.Equal(app, File.ReadAllText(Path.Combine(root, "src", "App", "App.csproj")));
        Assert.Equal(tool, File.ReadAllText(toolProject));

        void Choose(string path)
        {
            window.ExplorerView.Reveal(path);
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == path));
        }
    }

    /// <summary>A project built with the .NET command line, as a person would check it, with the options given.</summary>
    private static void Built(string project, string when, params string[] options)
    {
        ChildResult built = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", project, "-nologo", "-v:q", .. options]), limit: Restore.Limit.Scaled())),
            $"{Path.GetFileName(project)}'s build", Restore.Limit.Scaled() + TestFolders.Spare);
        Assert.True(built.Succeeded, $"{Path.GetFileName(project)} does not build {when}:\n{built.Output}{built.Error}");
    }

    /// <summary>Add Existing Item on a project's folder: files from outside the open folder copied in by Copy Here, a name
    /// there asked of first and kept as it was when the person declines, the SDK's project left as it was; a file from
    /// elsewhere in the folder linked by Add as Link, the project naming it from its folder with its Link, the Explorer
    /// showing it there; a file the project left out added in place by the Remove that left it out going, one it holds said
    /// so. Each is one command of Undo, which puts the project back byte for byte.</summary>
    private void Add_Existing_Item_copies_a_file_in_links_one_where_it_is_and_adds_one_in_place_each_one_command_of_Undo(ref MainWindow? shared)
    {
        File.Delete(Path.Combine(folder, "Shop.csproj"));
        string elsewhere = TestFolders.Create("elsewhere-");
        string extra = TestFolders.Write(elsewhere, "Extra.cs", "class Extra { }\n");
        string clash = TestFolders.Write(elsewhere, "Order.cs", "class Other { }\n");
        string util = PathNames.Canonical(TestFolders.Write(folder, "Shared/Util.cs", "class Util { }\n"));
        const string Ordered = "namespace Lib.Models;\n\npublic class Order\n{\n}\n";
        string order = PathNames.Canonical(TestFolders.Write(folder, "Lib/Models/Order.cs", Ordered));
        string draft = PathNames.Canonical(TestFolders.Write(folder, "Lib/Models/Draft.cs", "class Draft { }\n"));
        string leaving = TestProjects.Library().With("  <ItemGroup>\n    <Compile Remove=\"Models/Draft.cs\" />\n  </ItemGroup>\n");
        string lib = TestFolders.Write(folder, "Lib/Lib.csproj", leaving);
        File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution>\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
        MainWindow window = OpenOrSwitch(ref shared);
        // Declines to replace what has a name already, and agrees to Undo.
        List<string> asked = [];
        window.Confirm = (title, text, _) =>
        {
            asked.Add(text);
            return Task.FromResult(title != "Files Already Exist");
        };
        IReadOnlyList<string> pick = [];
        window.PickFiles = (_, _, _) => Task.FromResult(pick);
        Ui.WaitFor(() => Holds(window, order), "MSBuild to evaluate Lib");
        ExplorerNode Models() => Row(window, Path.Combine("Lib", "Models"));

        pick = [extra, clash];
        Ui.ChooseFromRowMenu(window, Models(), "Add", "Existing Item…");
        ChoiceDialog question = CopyOrLinkAsked(window);
        Assert.Equal("Extra.cs and Order.cs are outside 'Models'. Copy them here, or add them to Lib as links to where they are?", Said(question));
        Ui.ClickButton(question, "Copy Here");
        string copied = PathNames.Canonical(Path.Combine(folder, "Lib", "Models", "Extra.cs"));
        Ui.WaitFor(() => Holds(window, copied), () => $"Lib to hold Extra.cs copied into Models: {window.Status}");
        Assert.True(asked.SequenceEqual(["Order.cs with the same name already exists in 'Models'. Replace?"]), $"Copy Here asked [{string.Join(" | ", asked)}], not whether to replace Order.cs");
        Assert.True(File.ReadAllText(order) == Ordered, "Copy Here replaced Order.cs though the person declined");
        Assert.True(File.ReadAllText(lib) == leaving, $"Copying into an SDK's project changed its file to\n{File.ReadAllText(lib)}");
        Assert.Equal("Added Extra.cs to Lib", window.Status);
        Assert.Equal("Add Existing Item Extra.cs and Order.cs", window.EditorArea.Commands.ToUndo(null)?.Name.English);
        Undo(() => !File.Exists(copied), "the copy of Extra.cs to go");

        pick = [util];
        Ui.ChooseFromRowMenu(window, Models(), "Add", "Existing Item…");
        Ui.ClickButton(CopyOrLinkAsked(window), "Add as Link");
        Ui.WaitFor(() => Holds(window, util), () => $"Lib to link Util.cs: {window.Status}");
        Assert.Equal(leaving.Replace("<Compile Remove=\"Models/Draft.cs\" />", "<Compile Remove=\"Models/Draft.cs\" />\n    <Compile Include=\"..\\Shared\\Util.cs\" Link=\"Models\\Util.cs\" />",
            StringComparison.Ordinal), File.ReadAllText(lib));
        ExplorerNode linked = Row(window, Path.Combine("Shared", "Util.cs"));
        Assert.True(linked.LinkedBy is not null && window.ExplorerView.Tree.Rows.Contains(linked), "Util.cs linked into Lib's Models shows no link there");
        Assert.True(window.ExplorerView.Selected?.Path is { } chosen && PathNames.Same(chosen, util), $"The Explorer chose {window.ExplorerView.Selected?.Name}, not Util.cs it linked");
        Assert.Equal("Added Util.cs to Lib", window.Status);
        Undo(() => !Holds(window, util), "the link to Util.cs to go");
        Assert.Equal(leaving, File.ReadAllText(lib));
        Assert.True(File.Exists(util), "Undo of the link took Util.cs itself away");

        pick = [draft, order];
        Ui.ChooseFromRowMenu(window, Models(), "Add", "Existing Item…");
        Ui.WaitFor(() => Holds(window, draft), () => $"Lib to take in Draft.cs: {window.Status}");
        Assert.False(window.OwnedWindows.OfType<ChoiceDialog>().Any(), "Files already in the folder were asked whether to copy or link them");
        Assert.Equal(TestProjects.Library(), File.ReadAllText(lib));
        Assert.Equal("Added Draft.cs to Lib; Order.cs is in Lib already", window.Status);
        Undo(() => !Holds(window, draft), "Draft.cs to leave Lib again");
        Assert.Equal(leaving, File.ReadAllText(lib));

        void Undo(Func<bool> undone, string what)
        {
            Ui.ClickRow(window, Row(window, Path.Combine("Lib", "Lib.csproj")));
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(undone, () => $"Undo for {what}: {window.Status}, Lib.csproj\n{File.ReadAllText(lib)}");
        }
    }

    /// <summary>Add Existing Item on a project naming each of its C# files gives a copy an item of its own after them, which
    /// Undo takes back with the copy; on a project whose file is read-only and on a shared project it greys saying why.</summary>
    private void Add_Existing_Item_gives_a_project_listing_its_files_an_item_for_its_copy_and_greys_on_a_read_only_or_shared_project(ref MainWindow? shared)
    {
        File.Delete(Path.Combine(folder, "Shop.csproj"));
        string util = TestFolders.Write(folder, "Shared/Util.cs", "class Util { }\n");
        string listing = TestProjects.Library("<EnableDefaultCompileItems>false</EnableDefaultCompileItems>").With("  <ItemGroup>\n    <Compile Include=\"Program.cs\" />\n  </ItemGroup>\n");
        string old = TestFolders.Write(folder, "Old/Old.csproj", listing);
        string program = PathNames.Canonical(TestFolders.Write(folder, "Old/Program.cs", "class Program { }\n"));
        string locked = TestFolders.Write(folder, "Locked/Locked.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Common/Common.shproj", "<Project>\n  <Import Project=\"Common.projitems\" Label=\"Shared\" />\n</Project>\n");
        TestFolders.Write(folder, "Common/Common.projitems", "<Project>\n  <ItemGroup>\n    <Compile Include=\"$(MSBuildThisFileDirectory)Helper.cs\" />\n  </ItemGroup>\n</Project>\n");
        TestFolders.Write(folder, "Common/Helper.cs", "class Helper { }\n");
        File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution>\n  <Project Path=\"Old/Old.csproj\" />\n  <Project Path=\"Locked/Locked.csproj\" />\n"
            + "  <Project Path=\"Common/Common.shproj\" />\n</Solution>\n");
        File.SetAttributes(locked, FileAttributes.ReadOnly);
        try
        {
            MainWindow window = OpenOrSwitch(ref shared);
            Questions(window);
            window.PickFiles = (_, _, _) => Task.FromResult<IReadOnlyList<string>>([util]);
            Ui.WaitFor(() => Holds(window, program), "MSBuild to evaluate Old");

            Ui.ChooseFromRowMenu(window, Row(window, Path.Combine("Old", "Old.csproj")), "Add", "Existing Item…");
            Ui.ClickButton(CopyOrLinkAsked(window), "Copy Here");
            string copied = PathNames.Canonical(Path.Combine(folder, "Old", "Util.cs"));
            Ui.WaitFor(() => Holds(window, copied), () => $"Old, which names each of its C# files, to compile Util.cs copied into it: {window.Status}\n{File.ReadAllText(old)}");
            Assert.Equal(listing.Replace("<Compile Include=\"Program.cs\" />", "<Compile Include=\"Program.cs\" />\n    <Compile Include=\"Util.cs\" />", StringComparison.Ordinal), File.ReadAllText(old));
            Ui.ClickRow(window, Row(window, Path.Combine("Old", "Old.csproj")));
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => !File.Exists(copied) && File.ReadAllText(old) == listing, () => $"Undo to take Util.cs and its item away: {window.Status}\n{File.ReadAllText(old)}");

            foreach ((string project, string why) in (ReadOnlySpan<(string, string)>)[(Path.Combine("Locked", "Locked.csproj"), "Locked.csproj is read-only"),
                (Path.Combine("Common", "Common.shproj"), "Common is a shared project: put the file in its folder, then choose Include in Project")])
            {
                Ui.RightClick(Ui.Row(window.ExplorerView, Row(window, project)));
                MenuItem[] items = [.. (window.ExplorerView.OpenMenu ?? throw new InvalidOperationException($"No menu opened on {project}")).Items.OfType<MenuItem>()];
                MenuItem? shown = items.FirstOrDefault(i => (string?)i.Header == "Add")?.Items.OfType<MenuItem>().FirstOrDefault(i => (string?)i.Header == "Existing Item…");
                window.ExplorerView.OpenMenu?.Close();
                Ui.Settle();
                Assert.True(shown is { IsEnabled: false } && Equals(ToolTip.GetTip(shown), why),
                    $"{project}'s Add menu shows Existing Item… {(shown is null ? "not at all" : shown.IsEnabled ? "enabled" : $"greyed saying '{ToolTip.GetTip(shown)}'")}, not greyed saying '{why}'");
            }
        }
        finally
        {
            File.SetAttributes(locked, FileAttributes.Normal);
        }
    }

    /// <summary>A file made, pasted or dropped in a project that names its files one by one is given its item there, with the
    /// file that goes with it under it, so the build compiles it and the Solution view shows it, the file and the item one
    /// step of Undo; a project its SDK's wildcards fill is left as it is (#3154).</summary>
    private void A_file_made_pasted_or_dropped_in_a_project_that_names_its_files_is_given_its_item_as_one_step_of_undo(ref MainWindow? shared)
    {
        File.Delete(Path.Combine(folder, "Shop.csproj"));
        string listing = TestProjects.Library("<EnableDefaultCompileItems>false</EnableDefaultCompileItems>").With("  <ItemGroup>\n    <Compile Include=\"Program.cs\" />\n  </ItemGroup>\n");
        string old = TestFolders.Write(folder, "Old/Old.csproj", listing);
        string program = PathNames.Canonical(TestFolders.Write(folder, "Old/Program.cs", "class Program { }\n"));
        string wild = TestFolders.Write(folder, "Wild/Wild.csproj", TestProjects.Library());
        string wildText = File.ReadAllText(wild);
        string form = PathNames.Canonical(TestFolders.Write(folder, "Wild/Form.cs", "partial class Form { }\n"));
        TestFolders.Write(folder, "Wild/Form.Designer.cs", "partial class Form { int x; }\n");
        string loose = PathNames.Canonical(TestFolders.Write(folder, "Loose.cs", "class Loose { }\n"));
        File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution>\n  <Project Path=\"Old/Old.csproj\" />\n  <Project Path=\"Wild/Wild.csproj\" />\n</Solution>\n");
        MainWindow window = OpenOrSwitch(ref shared);
        Questions(window);
        Ui.WaitFor(() => Holds(window, program) && Holds(window, form), "MSBuild to evaluate Old and Wild");
        string into = PathNames.Canonical(Path.GetDirectoryName(old)!);

        foreach ((string what, Action make, string[] came, string items) in (IEnumerable<(string, Action, string[], string)>)[
            ("New Class", () => Assert.Null(window.CreateType(into, "Models/Order.cs", "Class")), ["Models/Order.cs"], "    <Compile Include=\"Models\\Order.cs\" />\n"),
            ("a paste of a form with its designer's code", () => Ui.Await(window.PutAsync([form], into, copy: true), "the paste"), ["Form.cs", "Form.Designer.cs"],
                "    <Compile Include=\"Form.cs\" />\n    <Compile Include=\"Form.Designer.cs\" DependentUpon=\"Form.cs\" />\n"),
            ("a drop of a file from outside it", () => Ui.Await(window.PutAsync([loose], into, copy: false), "the drop"), ["Loose.cs"], "    <Compile Include=\"Loose.cs\" />\n")])
        {
            make();
            string[] files = [.. came.Select(c => Path.Combine(into, c.Replace('/', Path.DirectorySeparatorChar)))];
            Ui.WaitFor(() => files.All(f => Holds(window, f)), () => $"Old to compile what {what} put in it: {window.Status}\n{File.ReadAllText(old)}");
            Assert.Equal(listing.Replace("    <Compile Include=\"Program.cs\" />\n", "    <Compile Include=\"Program.cs\" />\n" + items, StringComparison.Ordinal), File.ReadAllText(old));
            foreach (string file in files)
            {
                window.ExplorerView.Reveal(file);
                Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Any(r => r.Path == file), $"the Solution view to show {Path.GetFileName(file)} after {what}");
            }
            Ui.ClickRow(window, Row(window, Path.Combine("Old", "Old.csproj")));
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => files.All(f => !File.Exists(f)) && File.ReadAllText(old) == listing, () => $"one Undo to take back {what} and its items: {window.Status}\n{File.ReadAllText(old)}");
        }
        Assert.Null(window.CreateType(Path.GetDirectoryName(form)!, "Order.cs", "Class"));
        Ui.WaitFor(() => Holds(window, Path.Combine(Path.GetDirectoryName(form)!, "Order.cs")), "Wild to take the class its wildcard finds");
        Assert.Equal(wildText, File.ReadAllText(wild));

        // Moved out again, a folder's files leave the project that names them, where a link follows its file (#4229).
        Assert.Null(window.CreateType(into, "Parts/Part.cs", "Class"));
        string parts = Path.Combine(into, "Parts"), wilds = Path.GetDirectoryName(form)!, part = Path.Combine(wilds, "Parts", "Part.cs");
        string listed = File.ReadAllText(old).Replace("    <Compile Include=\"Parts\\Part.cs\" />\n", "    <Compile Include=\"Parts\\Part.cs\" />\n    <Compile Include=\"..\\Loose.cs\" Link=\"Loose.cs\" />\n", StringComparison.Ordinal);
        File.WriteAllText(old, listed);
        Ui.WaitFor(() => Holds(window, Path.Combine(parts, "Part.cs")) && window.ProjectOf(program)!.HeldItems.Any(i => PathNames.Same(i.Path, loose)), () => $"Old to compile its part and the file it links:\n{File.ReadAllText(old)}");
        Assert.Single(Ui.Await(window.PutAsync([parts], wilds, copy: false), "the folder's move to Wild"));
        Assert.Equal(listed.Replace("    <Compile Include=\"Parts\\Part.cs\" />\n", string.Empty, StringComparison.Ordinal), File.ReadAllText(old));
        Assert.Single(Ui.Await(window.PutAsync([loose], wilds, copy: false), "the linked file's move to Wild"));
        Assert.Contains("<Compile Include=\"..\\Wild\\Loose.cs\" Link=\"Loose.cs\" />", File.ReadAllText(old), StringComparison.Ordinal);
        Ui.ClickRow(window, Row(window, Path.Combine("Old", "Old.csproj")));
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.Exists(loose), () => $"Undo to bring the linked file back: {window.Status}");
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => !File.Exists(part) && File.Exists(Path.Combine(parts, "Part.cs")) && File.ReadAllText(old) == listed, () => $"one Undo to take back the move and the items: {window.Status}\n{File.ReadAllText(old)}");
    }

    /// <summary>A file made in an F# console program, whose project names its files in the order F# compiles them, is given its
    /// item before Program.fs, the last file, whose code F# runs as the program and which uses the new one, so the program
    /// builds; after it, F# would refuse Program.fs (#3267).</summary>
    private void A_file_made_in_an_FSharp_program_goes_before_the_file_FSharp_runs_as_the_program_and_the_program_builds()
    {
        File.Delete(Path.Combine(folder, "Shop.csproj"));
        string console = $"<Project Sdk=\"Microsoft.NET.Sdk\">\n\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n\n"
            + "  <ItemGroup>\n    <Compile Include=\"Program.fs\" />\n  </ItemGroup>\n\n</Project>\n";
        string app = TestFolders.Write(folder, "App/App.fsproj", console);
        string program = PathNames.Canonical(TestFolders.Write(folder, "App/Program.fs", "printfn \"%d\" Util.answer\n"));
        File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution>\n  <Project Path=\"App/App.fsproj\" />\n</Solution>\n");
        MainWindow window = Open();
        Questions(window);
        Ui.WaitFor(() => Holds(window, program), "MSBuild to evaluate the F# program");
        string into = PathNames.Canonical(Path.GetDirectoryName(app)!);

        Assert.Null(window.CreateFile(into, "Util.fs", "module Util\n\nlet answer = 42\n"));
        string util = Path.Combine(into, "Util.fs");
        Ui.WaitFor(() => Holds(window, util), () => $"the F# program to compile the file made in it: {window.Status}\n{File.ReadAllText(app)}");
        Assert.Equal(console.Replace("    <Compile Include=\"Program.fs\" />", "    <Compile Include=\"Util.fs\" />\n    <Compile Include=\"Program.fs\" />", StringComparison.Ordinal), File.ReadAllText(app));
        window.Close();
        Built(app, "once a file is made in it");
    }

    /// <summary>Add Existing Item's one question for the files picked from outside the folder.</summary>
    private static ChoiceDialog CopyOrLinkAsked(MainWindow window)
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<ChoiceDialog>().Any(d => d.IsVisible), () => $"Add Existing Item to ask whether to copy or link: {window.Status}");
        ChoiceDialog asked = DialogButtonsTests.Check(window.OwnedWindows.OfType<ChoiceDialog>().Single(d => d.IsVisible));
        Assert.Equal("Add Existing Item", asked.Title);
        return asked;
    }

    /// <summary>The question a dialog asks, as its paragraphs show it and a screen reader says it.</summary>
    private static string? Said(Window dialog) => Avalonia.Automation.AutomationProperties.GetHelpText(dialog);

    /// <summary>In the File System view of a folder holding a web project and no solution, the project's Properties
    /// and, once MSBuild has evaluated the project as a web one, its wwwroot are listed before its other folders
    /// and refuse Delete and Rename saying why, Properties' Delete too while it is chosen with another folder.</summary>
    private void A_web_projects_Properties_and_wwwroot_list_first_in_the_file_system_view_once_evaluated_and_refuse_delete_and_rename(ref MainWindow? shared)
    {
        File.WriteAllText(Path.Combine(folder, "Shop.csproj"), TestProjects.Web());
        TestFolders.Write(folder, "Properties/launchSettings.json", "{ \"profiles\": {} }\n");
        TestFolders.Write(folder, "wwwroot/site.css", "body { margin: 0; }\n");
        MainWindow window = OpenOrSwitch(ref shared);
        List<string> asked = Answer(window);
        Assert.False(window.ExplorerView.Tree.IsSolutionView, "The Explorer of the folder holding Shop.csproj alone did not switch to the Files view");
        string webRoot = PathNames.Canonical(Path.Combine(folder, "wwwroot"));
        IReadOnlyList<ExplorerNode> rows = window.ExplorerView.Tree.Rows;
        Ui.WaitFor(() => rows.Any(r => r.Path == webRoot && r.SdkFolder == SdkFolder.WebRoot),
            () => $"wwwroot shown as Shop's web root once MSBuild evaluated it a web project: [{string.Join(", ", rows.Select(r => $"{r.Name} {r.SdkFolder}"))}]");
        Assert.Equal(["Properties", "wwwroot", "Models"], rows.Where(r => r is { Depth: 1, Kind: NodeKind.Folder }).Select(r => r.Name));
        Assert.Equal(SdkFolder.Properties, Row(window, "Properties").SdkFolder);

        Ui.ClickRow(window, Row(window, "wwwroot"));
        Ui.Run(window, AppActions.Rename);
        Assert.Equal("wwwroot is the project's web root: ASP.NET Core serves its static files from it", window.Status);
        Ui.ClickRow(window, Row(window, "Properties"));
        Ui.Press(window, "BACK_SPACE");
        Assert.Equal("Properties holds the project's launch and publish profiles", window.Status);
        // Chosen with another folder, Properties keeps Delete from taking either, the keys on the other.
        ExplorerNode properties = Row(window, "Properties");
        Ui.ClickRow(window, Row(window, "Models"));
        AlsoChoose(window, properties);
        Ui.Press(window, "BACK_SPACE");
        Assert.Equal("Properties holds the project's launch and publish profiles", window.Status);
        Assert.True(Directory.Exists(Path.Combine(folder, "Models")), "Delete on a folder chosen with Properties took the folder, leaving Properties");
        Assert.True(Directory.Exists(webRoot) && Directory.Exists(Path.Combine(folder, "Properties")) && asked.Count == 0, "A folder the SDK reads was renamed or deleted");
    }
}
