using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Navigation;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Find in Files' scope and file mask: the solution, one project (a project nested in its folder left to
/// itself, what it holds from elsewhere taken in), a directory with or without its subdirectories, or a named scope; a
/// mask of wildcards with commas, a ! leaving files out; the Solution view's Edit menu opening Find and Replace in Files on
/// a row's folder, project or file; and the scope and mask coming back the next time, and after a restart.</summary>
public sealed class FindInFilesScopeTests : IClassFixture<FindInFilesScopeTests.Shop>, IDisposable
{
    private readonly Shop shop;
    private readonly string folder;
    private readonly string settings = TestFolders.Create("settings-");

    public FindInFilesScopeTests(Shop shop)
    {
        this.shop = shop;
        shop.Reset();
        folder = shop.Folder;
    }

    public void Dispose() => TestFolders.Delete(settings);

    /// <summary>Find in Files searches and replaces in the scope chosen alone: a project's files without a project
    /// nested in it, a file mask and one after a bang, a folder's menu replacing only under it, a scope changed never
    /// replacing files of the search before nor Replace All pressed as it changes replacing outside the new one, a
    /// project's and the solution's taking in what the project holds from outside the folder, and the scope and mask
    /// coming back when Find opens again and after a restart.</summary>
    [AvaloniaFact]
    public void Find_in_files_searches_and_replaces_in_the_scope_chosen_alone()
    {
        Flow.StepApart("a search in one project finds only its files and leaves a project nested in it to itself", () => new FindInFilesScopeTests(shop), t => t.A_search_in_one_project_finds_only_its_files_and_leaves_a_project_nested_in_it_to_itself());
        Flow.StepApart("a file mask leaves out other files and one after a bang leaves out what it matches", () => new FindInFilesScopeTests(shop), t => t.A_file_mask_leaves_out_other_files_and_one_after_a_bang_leaves_out_what_it_matches());
        Flow.StepApart("Replace in Files from a folder's menu changes only the files under it", () => new FindInFilesScopeTests(shop), t => t.Replace_in_files_from_a_folders_menu_changes_only_the_files_under_it());
        Flow.StepApart("changing the scope cannot replace files from the previous search before the next search finishes", () => new FindInFilesScopeTests(shop), t => t.Changing_the_scope_cannot_replace_files_from_the_previous_search_before_the_next_search_finishes());
        Flow.StepApart("Replace All pressed as the scope changes replaces in the new scope alone", () => new FindInFilesScopeTests(shop), t => t.Replace_all_pressed_as_the_scope_changes_replaces_in_the_new_scope_alone());
        Flow.StepApart("Replace in Files from an unloaded project's row changes that project's files alone and with it gone from the solution the scope kept names it and finds nothing", () => new FindInFilesScopeTests(shop), t => t.Replace_in_files_from_an_unloaded_projects_row_changes_that_projects_files_alone_and_with_it_gone_from_the_solution_the_scope_kept_names_it_and_finds_nothing());
        Flow.StepApart("each project's row a compose project's too and several rows together search what those projects hold and no other's", () => new FindInFilesScopeTests(shop), t => t.Each_projects_row_a_compose_projects_too_and_several_rows_together_search_what_those_projects_hold_and_no_others());
        Flow.StepApart("a projects scope and the solutions search a file linked in from outside the folder and a packages code replacing only the linked one", () => new FindInFilesScopeTests(shop), t => t.A_projects_scope_and_the_solutions_search_a_file_linked_in_from_outside_the_folder_and_a_packages_code_replacing_only_the_linked_one());
        Flow.StepApart("the scope and the mask come back when find opens again and after a restart", () => new FindInFilesScopeTests(shop), t => t.The_scope_and_the_mask_come_back_when_find_opens_again_and_after_a_restart());
    }

    private void Changing_the_scope_cannot_replace_files_from_the_previous_search_before_the_next_search_finishes()
    {
        MainWindow window = Open();
        try
        {
            window.OpenFile(Full("App/Main.cs"));
            Ui.Settle();
            List<string> asked = [];
            window.Confirm = (_, question, _) =>
            {
                asked.Add(question);
                return Task.FromResult(true);
            };
            Ui.Press(window, Ui.Shortcut(AppActions.ReplaceInFiles));
            FindInFilesPopup popup = Assert.IsType<FindInFilesPopup>(window.Popup);
            Search(popup, "total");
            Assert.True(popup.Matches.Select(m => m.Path).Distinct().Count() > 1);
            string outside = File.ReadAllText(Full("Lib/Money.cs"));
            popup.Replacement = "sum";
            popup.ScopeKind = SearchScopeKind.Scope;
            popup.NamedScope = "Current File";
            // The next search may end before this returns or after: either way the replace asks only of its matches.
            popup.RequestReplace();
            Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, "the current-file replacement");
            Assert.Equal("Replaced 2 matches in 1 file", window.Status);
            string question = Assert.Single(asked);
            Assert.True(question.StartsWith("Replace 2 matches in 1 file with 'sum'?", StringComparison.Ordinal),
                $"Replace All asked '{question}': the previous search's matches in other files would have been replaced");
            Assert.Equal(outside, File.ReadAllText(Full("Lib/Money.cs")));
            Assert.Contains("sum", window.EditorArea.CodeEditor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    private void A_search_in_one_project_finds_only_its_files_and_leaves_a_project_nested_in_it_to_itself()
    {
        MainWindow window = Open();
        window.OpenFile(Full("App/Main.cs"));
        Ui.Settle();
        FindInFilesPopup popup = Find(window);
        Search(popup, "total");
        Assert.Equal(["Line.cs", "Main.cs", "Money.cs", "Money.g.cs", "notes.md", "Order.cs", "Plugin.cs", "total.md"], Found(popup));

        Ui.Press(window, "alt P");
        Assert.Equal((SearchScopeKind.Project, Full("App/App.csproj")), (popup.ScopeKind, popup.Project));
        string[] app = Found(popup);
        Assert.True(app.SequenceEqual(["Line.cs", "Main.cs", "notes.md", "Order.cs"]),
            $"Searching the App project found [{string.Join(", ", app)}]: another project's files, or those of the project nested in its folder");

        popup.Project = Full("Lib/Lib.csproj");
        Ui.Settle();
        Assert.Equal(["Money.cs", "Money.g.cs"], Found(popup));
        Assert.Equal("2 matches in 2 files", popup.Status);

        Ui.Press(window, "alt S");
        Assert.Equal("Open Files", popup.NamedScope);
        Assert.Equal(["Main.cs"], Found(popup));
        ScopeShows(popup, NavigationWords.ScopeOpenFiles, "in English");
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!);
        try
        {
            Ui.Settle();
            ScopeShows(popup, NavigationWords.ScopeOpenFiles, "once the pseudo-locale is put in force");
        }
        finally
        {
            UiLanguage.Put(Passenger.App.Settings.LanguageSetting.InForce(null));
            window.Close();
        }

        // The Scope drop-down shows its choice by Passenger's words, said again as the language changes, never by its key.
        static void ScopeShows(FindInFilesPopup popup, Words scope, string when)
        {
            ComboBox box = popup.GetVisualDescendants().OfType<ComboBox>().Single(b => b.IsEffectivelyVisible && Equals(b.SelectedItem, popup.NamedScope));
            string[] shown = [.. box.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];
            Assert.True(shown.Contains(scope.Shown), $"Find in Files' Scope drop-down shows [{string.Join(", ", shown)}] {when}, not '{scope.Shown}': its key, English in every language");
        }
    }

    private void A_file_mask_leaves_out_other_files_and_one_after_a_bang_leaves_out_what_it_matches()
    {
        MainWindow window = Open();
        FindInFilesPopup popup = Find(window);
        Search(popup, "total");
        Assert.Equal(8, Found(popup).Length);

        Ui.Press(window, "alt K");
        Assert.Equal("*.cs", popup.FileMask);
        string[] code = Found(popup);
        Assert.True(code.SequenceEqual(["Line.cs", "Main.cs", "Money.cs", "Money.g.cs", "Order.cs", "Plugin.cs"]), $"The mask *.cs let through [{string.Join(", ", code)}]");

        popup.FileMask = "*.cs, !*.g.cs";
        Ui.Settle();
        Assert.DoesNotContain("Money.g.cs", Found(popup));
        Assert.Equal(5, Found(popup).Length);

        popup.FileMask = "!*.cs";
        Ui.Settle();
        Assert.Equal(["notes.md", "total.md"], Found(popup));
        popup.FileMask = "*.MD,Plugin.?s";
        Ui.Settle();
        Assert.Equal(["notes.md", "Plugin.cs", "total.md"], Found(popup));

        popup.FileMask = " ";
        Ui.Settle();
        Assert.Empty(popup.Matches);
        Assert.Equal("Empty file mask", popup.Status);

        Ui.Press(window, "alt K");
        Assert.Null(popup.FileMask);
        Assert.Equal(8, Found(popup).Length);
        window.Close();
    }

    private void Replace_in_files_from_a_folders_menu_changes_only_the_files_under_it()
    {
        MainWindow window = Open();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        FindInFilesPopup popup = FromMenu(window, Reveal(window, "App/Models"), "Replace in Files…");
        Assert.Equal(SearchScopeKind.Directory, popup.ScopeKind);
        popup.Words = true;
        Search(popup, "total");
        popup.Replacement = "sum";
        popup.RequestReplace();
        Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, "the replacement");

        Assert.Equal("Replaced 3 matches in 3 files", window.Status);
        Assert.Equal("class Order { decimal sum; }\n", File.ReadAllText(Full("App/Models/Order.cs")));
        Assert.Equal("class Line { decimal sum; }\n", File.ReadAllText(Full("App/Models/Lines/Line.cs")));
        Assert.Equal("the sum, in words\n", File.ReadAllText(Full("App/Models/notes.md")));
        foreach ((string file, string text) in new[]
        {
            ("App/Main.cs", "// the total of the app\nclass Main { int total; }\n"),
            ("App/Plugins/Plugin.cs", "class Plugin { int total; }\n"),
            ("Lib/Money.g.cs", "// generated: total\n"),
            ("docs/total.md", "total\n"),
        })
        {
            Assert.True(File.ReadAllText(Full(file)) == text, $"Replace in Files on the Models folder changed {file}, outside it");
        }
        window.Close();
    }

    /// <summary>#3801: an unloaded project's row takes that project, never the first of those loaded: its folder's files are
    /// found and replaced, no other's. The scope is kept, and once the solution no longer names the project Find in Files still
    /// opens on it by its name, says that it isn't there and finds nothing, so a Replace All changes no other project.</summary>
    private void Replace_in_files_from_an_unloaded_projects_row_changes_that_projects_files_alone_and_with_it_gone_from_the_solution_the_scope_kept_names_it_and_finds_nothing()
    {
        string lib = Full("Lib/Lib.csproj");
        string[] others = ["App/Main.cs", "App/Models/Order.cs", "App/Plugins/Plugin.cs", "docs/total.md"];
        Dictionary<string, string> before = others.ToDictionary(f => f, f => File.ReadAllText(Full(f)));
        MainWindow window = Keeping(folder);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.SetUnloaded(lib, unloaded: true);
        Ui.Settle();
        FindInFilesPopup popup = FromMenu(window, ProjectRow(window, lib), "Replace in Files…");
        Assert.True((popup.ScopeKind, popup.Project) == (SearchScopeKind.Project, lib),
            $"Replace in Files on the unloaded Lib's row opened on {popup.ScopeKind} {popup.Project}: Replace All there changes a project nobody chose");
        Search(popup, "total");
        Assert.Equal(["Money.cs", "Money.g.cs"], Found(popup));
        // An agent naming it searches it so too, told what that covers.
        Passenger.App.Mcp.FindInFilesResult asked = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).FindInFiles("total", project: "Lib"), "an agent's find_in_files in the unloaded Lib");
        Assert.Equal(["Money.cs", "Money.g.cs"], asked.Matches.Select(m => Path.GetFileName(m.Path)).Order(StringComparer.Ordinal));
        popup.Replacement = "sum";
        popup.RequestReplace();
        Ui.WaitFor(() => File.ReadAllText(Full("Lib/Money.cs")).Contains("sum", StringComparison.Ordinal), () => $"the replacement in Lib: {window.Status}");
        Untouched("Replace All in the unloaded Lib");
        Ui.Press(window, "ESCAPE");
        Ui.WaitFor(() => window.Popup is null, "Replace in Files to close");
        window.Close();

        string solution = File.ReadAllText(Full("Shop.slnx"));
        File.WriteAllText(Full("Shop.slnx"), solution.Replace("  <Project Path=\"Lib/Lib.csproj\" />\n", string.Empty, StringComparison.Ordinal));
        try
        {
            window = Keeping(folder);
            window.OpenFile(Full("App/Main.cs"));
            Ui.Settle();
            popup = Find(window);
            Assert.True((popup.ScopeKind, popup.Project) == (SearchScopeKind.Project, lib),
                $"With Lib gone from the solution, the scope kept opened on {popup.ScopeKind} {popup.Project}, another project in its place");
            Search(popup, "total");
            Assert.Empty(Found(popup));
            Assert.Equal(WorkspaceWords.ProjectNotHere("Lib").Shown, popup.Status);
            Untouched("A search in a project that is gone");
            window.Close();
        }
        finally
        {
            File.WriteAllText(Full("Shop.slnx"), solution);
        }

        void Untouched(string what)
        {
            foreach ((string file, string text) in before)
            {
                Assert.True(File.ReadAllText(Full(file)) == text, $"{what} changed {file}, which is not Lib's");
            }
        }
    }

    /// <summary>#3801: every row the Explorer shows as a project is searched as that project: a Docker Compose project's, no
    /// project MSBuild loads, by the files it names; and several rows chosen together by what each project holds, a project
    /// nested in one's folder and what lies beside a compose project at the solution's top left to themselves; a solution
    /// folder of loose files alone by those files.</summary>
    private void Each_projects_row_a_compose_projects_too_and_several_rows_together_search_what_those_projects_hold_and_no_others()
    {
        string yard = PathNames.Canonical(TestFolders.Create("scope-yard-"));
        try
        {
            TestFolders.Write(yard, "Yard.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"App/Plugins/Plugins.csproj\" />\n  <Project Path=\"docker-compose.dcproj\" />\n"
                + "  <Folder Name=\"/Solution Items/\">\n    <File Path=\"notes.txt\" />\n    <File Path=\"LICENSE\" />\n  </Folder>\n</Solution>\n");
            TestFolders.Write(yard, "notes.txt", "the total\n");
            TestFolders.Write(yard, "LICENSE", "no such word\n");
            TestFolders.Write(yard, "App/App.csproj", TestProjects.Library());
            TestFolders.Write(yard, "App/Main.cs", "class Main { int total; }\n");
            TestFolders.Write(yard, "App/Plugins/Plugins.csproj", TestProjects.Library());
            TestFolders.Write(yard, "App/Plugins/Plugin.cs", "class Plugin { int total; }\n");
            TestFolders.Write(yard, "docker-compose.dcproj", "<Project Sdk=\"Microsoft.Docker.Sdk\">\n  <ItemGroup>\n    <None Include=\"docker-compose.yml\" />\n  </ItemGroup>\n</Project>\n");
            TestFolders.Write(yard, "docker-compose.yml", "services: {}\n# total\n");
            TestFolders.Write(yard, "docs/total.md", "total\n");
            MainWindow window = Ui.OpenFolder(yard, languageServer: false);
            ExplorerNode app = ProjectRow(window, Path.Combine(yard, "App", "App.csproj"));
            ExplorerNode compose = ProjectRow(window, Path.Combine(yard, "docker-compose.dcproj"));
            Holds([compose], "docker-compose.yml");
            Holds([app], "Main.cs");
            Holds([app, compose], "docker-compose.yml", "Main.cs");
            Holds([window.ExplorerView.Tree.Root!.Children!.Single(r => r.Kind == NodeKind.SolutionFolder)], "notes.txt");
            FindInFilesPopup popup = FromMenu(window, compose, "Replace in Files…");
            Assert.True(popup.Project == compose.Path, $"Replace in Files on the Docker Compose project's row opened on {popup.Project}");
            window.Close();

            void Holds(IReadOnlyList<ExplorerNode> rows, params string[] files)
            {
                Passenger.App.Workspace.FilesFound found = Ui.Await(window.FindInFilesAsync(new Passenger.Text.SearchQuery("total"), window.ScopeOf(rows)!, CancellationToken.None), "the search of the rows");
                string[] names = [.. found.Matches.Select(m => m.Name).Distinct().Order(StringComparer.OrdinalIgnoreCase)];
                Assert.True(names.SequenceEqual(files), $"Find in Files on {string.Join(" and ", rows.Select(r => r.Name))} searched [{string.Join(", ", names)}], not [{string.Join(", ", files)}] alone");
            }
        }
        finally
        {
            TestFolders.Delete(yard);
        }
    }

    /// <summary>The Explorer's row of a project, at the solution's top.</summary>
    private static ExplorerNode ProjectRow(MainWindow window, string project) => window.ExplorerView.Tree.Root!.Children!.Single(r => r.Path == project);

    /// <summary>Replace All acts on the query and scope as they stand, though the matches shown for a moment after the
    /// scope changes are still the last search's.</summary>
    private void Replace_all_pressed_as_the_scope_changes_replaces_in_the_new_scope_alone()
    {
        string[] others = ["App/Models/Order.cs", "App/Plugins/Plugin.cs", "Lib/Money.cs", "Lib/Money.g.cs", "docs/total.md"];
        Dictionary<string, string> before = others.ToDictionary(f => f, f => File.ReadAllText(Full(f)));
        MainWindow window = Keeping(folder);
        window.OpenFile(Full("App/Main.cs"));
        Ui.Settle();
        List<string> asked = [];
        window.Confirm = (_, question, _) =>
        {
            asked.Add(question);
            return Task.FromResult(true);
        };
        Ui.Press(window, Ui.Shortcut(AppActions.ReplaceInFiles));
        FindInFilesPopup popup = Assert.IsType<FindInFilesPopup>(window.Popup);
        Assert.Equal(SearchScopeKind.Solution, popup.ScopeKind);
        Search(popup, "total");
        Assert.Equal(8, Found(popup).Length);

        popup.Replacement = "sum";
        popup.ScopeKind = SearchScopeKind.Scope;
        popup.NamedScope = "Current File";
        popup.RequestReplace();
        Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, "the replacement");
        Assert.Equal("Replaced 2 matches in 1 file", window.Status);
        Assert.StartsWith("Replace 2 matches in 1 file with 'sum'?", Assert.Single(asked), StringComparison.Ordinal);
        Assert.Equal("// the sum of the app\nclass Main { int sum; }\n", window.EditorArea.CodeEditor.Document.Snapshot.ToString());
        foreach (string file in others)
        {
            Assert.True(File.ReadAllText(Full(file)) == before[file], $"Replace All in the current file changed {file}, which the solution's search had found");
        }
        window.Close();
    }

    /// <summary>Till links in a ledger from a folder outside the open one, and a NuGet package outside it adds its own code to
    /// Till through its targets: the solution's search and Till's own find both, as they find Till's own file, and Replace
    /// All in Till writes the ledger and leaves the package's code as NuGet wrote it, naming it as not replaced. Of what Till
    /// holds in folders the search passes over, a generator's code it shows from obj is found, but left by Replace as
    /// generated, a node package's file its SDK takes in from node_modules never.</summary>
    private void A_projects_scope_and_the_solutions_search_a_file_linked_in_from_outside_the_folder_and_a_packages_code_replacing_only_the_linked_one()
    {
        string till = PathNames.Canonical(TestFolders.Create("scope-till-"));
        string outside = PathNames.Canonical(TestFolders.Create("scope-outside-"));
        try
        {
            string ledger = Path.Combine(outside, "Ledger", "Ledger.cs");
            string counter = Path.Combine(outside, "packages", "kit", "1.0.0", "src", "Counter.cs");
            TestFolders.Write(outside, "Ledger/Ledger.cs", "class Ledger { decimal tally; }\n");
            TestFolders.Write(outside, "packages/kit/1.0.0/.nupkg.metadata", "{ \"version\": 2 }\n");
            TestFolders.Write(outside, "packages/kit/1.0.0/build/Kit.targets",
                "<Project>\n  <ItemGroup>\n    <Compile Include=\"$(MSBuildThisFileDirectory)../src/Counter.cs\" />\n  </ItemGroup>\n</Project>\n");
            TestFolders.Write(outside, "packages/kit/1.0.0/src/Counter.cs", "class Counter { int tally; }\n");
            TestFolders.Write(till, "Till/Till.csproj", TestProjects.Library($"<NuGetPackageRoot>{Path.Combine(outside, "packages")}/</NuGetPackageRoot>")
                .With($"  <ItemGroup>\n    <Compile Include=\"{ledger}\" Link=\"Ledger.cs\" />\n    <None Include=\"obj/generated/**/*.cs\" />\n  </ItemGroup>\n  <Import Project=\"{Path.Combine(outside, "packages", "kit", "1.0.0", "build", "Kit.targets")}\" />\n"));
            TestFolders.Write(till, "Till/Drawer.cs", "class Drawer { int tally; }\n");
            string emitted = Path.Combine(till, "Till", "obj", "generated", "Kit", "Drawer.g.cs");
            string dependency = Path.Combine(till, "Till", "node_modules", "kit", "index.js");
            TestFolders.Write(till, "Till/obj/generated/Kit/Drawer.g.cs", "partial class Drawer { int emitted; }\n");
            TestFolders.Write(till, "Till/node_modules/kit/index.js", "export const tally = 0; // emitted\n");
            TestFolders.Write(till, "Till.slnx", "<Solution>\n  <Project Path=\"Till/Till.csproj\" />\n</Solution>\n");
            MainWindow window = Ui.OpenFolder(till, languageServer: false);
            List<string> asked = [];
            window.Confirm = (_, question, _) =>
            {
                asked.Add(question);
                return Task.FromResult(true);
            };
            Ui.WaitFor(() => window.Projects.Any(p => p.Evaluated?.Items.Any(i => PathNames.Same(i.Path, counter)) == true && p.Evaluated.Items.Any(i => i.Link == "Ledger.cs")
                    && p.Evaluated.Items.Any(i => PathNames.Same(i.Path, PathNames.Canonical(emitted))) && p.Evaluated.Items.Any(i => PathNames.Same(i.Path, PathNames.Canonical(dependency)))),
                "MSBuild to evaluate Till with the ledger it links in, the package's code, the generator's code it shows and the node package's file its SDK takes in");

            FindInFilesPopup popup = Find(window);
            Assert.Equal(SearchScopeKind.Solution, popup.ScopeKind);
            Search(popup, "tally");
            string[] solution = Found(popup);
            Assert.True(solution.SequenceEqual(["Counter.cs", "Drawer.cs", "Ledger.cs"]), $"Searching the solution found [{string.Join(", ", solution)}], not Till's own Drawer.cs, the ledger it links in and the package's Counter.cs");
            popup.ScopeKind = SearchScopeKind.Project;
            popup.Project = PathNames.Canonical(Path.Combine(till, "Till", "Till.csproj"));
            Ui.Settle();
            string[] project = Found(popup);
            Assert.True(project.SequenceEqual(["Counter.cs", "Drawer.cs", "Ledger.cs"]), $"Searching Till found [{string.Join(", ", project)}], not its own Drawer.cs, the ledger it links in and the package's Counter.cs");

            popup.Replacement = "count";
            popup.RequestReplace();
            Ui.WaitFor(() => window.Status?.StartsWith("Replaced", StringComparison.Ordinal) == true, () => $"the replacement in Till: {window.Status}");
            Assert.True(window.Status!.StartsWith("Replaced 2 matches in 2 files", StringComparison.Ordinal) && window.Status.Contains("Counter.cs", StringComparison.Ordinal),
                $"Replace All in Till said \"{window.Status}\", not that it replaced in Drawer.cs and the ledger and left the package's Counter.cs");
            Assert.True(Assert.Single(asked).Contains("Counter.cs", StringComparison.Ordinal), $"Replace All asked \"{asked[0]}\", naming nothing it would leave");
            Assert.Equal("class Ledger { decimal count; }\n", File.ReadAllText(ledger));
            Assert.Equal("class Counter { int tally; }\n", File.ReadAllText(counter));
            Assert.Equal("export const tally = 0; // emitted\n", File.ReadAllText(dependency));

            Search(popup, "emitted");
            string[] generated = Found(popup);
            Assert.True(generated.SequenceEqual(["Drawer.g.cs"]), $"Searching Till for what its generator emitted found [{string.Join(", ", generated)}], not the generator's Drawer.g.cs it shows from obj alone, never the node package's index.js");
            popup.Replacement = "made";
            popup.RequestReplace();
            Ui.WaitFor(() => window.Status?.StartsWith("Nothing replaced", StringComparison.Ordinal) == true, () => $"Replace All in the generator's code: {window.Status}");
            Assert.Equal("Nothing replaced; not replaced: Drawer.g.cs (generated by the build, which writes it again)", window.Status);
            Exception refused = Assert.ThrowsAny<Exception>(() => Ui.Await(new Passenger.App.Mcp.PassengerTools(window).ReplaceInFiles("emitted", "made", wholeWords: true), "an agent's replace_in_files"));
            Assert.True(refused.Message.Contains("Drawer.g.cs (generated by the build, which writes it again)", StringComparison.Ordinal),
                $"An agent's replace_in_files in the generator's code answered \"{refused.Message}\", not that it left Drawer.g.cs as generated");
            Assert.True(File.ReadAllText(emitted) == "partial class Drawer { int emitted; }\n", $"Replace in Files wrote the generator's Drawer.g.cs in obj, which the next build writes again: {File.ReadAllText(emitted)}");
            window.Close();
        }
        finally
        {
            TestFolders.Delete(till);
            TestFolders.Delete(outside);
        }
    }

    private void The_scope_and_the_mask_come_back_when_find_opens_again_and_after_a_restart()
    {
        MainWindow first = Keeping(folder);
        FindInFilesPopup popup = Find(first);
        Ui.Press(first, "alt D");
        popup.Directory = Full("Lib");
        Ui.Press(first, "alt Y");
        Ui.Press(first, "alt K");
        popup.FileMask = "*.cs, !*.g.cs";
        Ui.Settle();
        Ui.Press(first, "ESCAPE");

        popup = Find(first);
        Assert.Equal((SearchScopeKind.Directory, Full("Lib"), false, "*.cs, !*.g.cs"), (popup.ScopeKind, popup.Directory, popup.Recursive, popup.FileMask));
        popup.Words = true;
        Search(popup, "total");
        Assert.Equal(["Money.cs"], Found(popup));
        Passenger.Text.SearchQuery asked = popup.Query;
        Ui.Press(first, "ESCAPE");
        first.Close();

        MainWindow second = Keeping(folder);
        popup = Find(second);
        Assert.True((popup.ScopeKind, popup.Directory, popup.Recursive, popup.FileMask) == (SearchScopeKind.Directory, Full("Lib"), false, "*.cs, !*.g.cs"),
            $"After a restart Find in Files opened on {popup.ScopeKind} {popup.Directory} (recursive {popup.Recursive}) with the mask {popup.FileMask ?? "off"}");
        Assert.True(popup.Query == asked && Found(popup).SequenceEqual(["Money.cs"]), $"After a restart Find in Files opened on {popup.Query}, not on the folder's last search, {asked}");
        Ui.Press(second, "ESCAPE");

        // Another folder has its own scope and last search, and the mask is every folder's.
        string other = TestFolders.Create("other-");
        File.WriteAllText(Path.Combine(other, "One.cs"), "class One { }\n");
        second.OpenFolder(other);
        Ui.Settle();
        popup = Find(second);
        Assert.Equal((SearchScopeKind.Solution, "*.cs, !*.g.cs", string.Empty), (popup.ScopeKind, popup.FileMask, popup.Text));
        Ui.Press(second, "ESCAPE");
        second.Close();
    }

    /// <summary>Find in Files as its shortcut opens it, where the keys are.</summary>
    private static FindInFilesPopup Find(MainWindow window)
    {
        Ui.Press(window, Ui.Shortcut(AppActions.FindInFiles));
        return Assert.IsType<FindInFilesPopup>(window.Popup);
    }

    private static void Search(FindInFilesPopup popup, string text)
    {
        popup.Text = text;
        Ui.Settle();
        Ui.WaitFor(() => popup.Searching.IsCompleted, $"the search for {text}");
    }

    /// <summary>The names of the files the matches are in, each once, in order.</summary>
    private static string[] Found(FindInFilesPopup popup)
    {
        Ui.WaitFor(() => popup.Searching.IsCompleted, "the search");
        return [.. popup.Matches.Select(m => m.Name).Distinct().Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The Solution view's row of a file or folder, opened down to and chosen.</summary>
    private ExplorerNode Reveal(MainWindow window, string relative)
    {
        window.ExplorerView.Reveal(Full(relative));
        Ui.Settle();
        return window.ExplorerView.Selected ?? throw new InvalidOperationException($"The Solution view shows no {relative}");
    }

    /// <summary>A row's right-click menu, Edit, and an item of it, as clicks on them would; the popup it opens.</summary>
    private static FindInFilesPopup FromMenu(MainWindow window, ExplorerNode row, string item)
    {
        Ui.ChooseFromRowMenu(window, row, "Find", item);
        return Assert.IsType<FindInFilesPopup>(window.Popup);
    }

    /// <summary>A window on the solution, with no C# language server: Find in Files, its scopes and the Solution view's
    /// projects ask nothing of C#.</summary>
    private MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        return window;
    }

    /// <summary>The window a person uses, as the app makes it: one that keeps its state, here in the test's own folder; with
    /// no C# language server, as <see cref="Open"/>.</summary>
    private MainWindow Keeping(string open)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(open);
        Ui.Settle();
        return window;
    }

    private string Full(string relative) => PathNames.Canonical(Path.Combine(folder, relative));

    /// <summary>A solution of three projects, one nested in another's folder, with "total" in code, notes, generated code and
    /// docs outside every project, never restored; each test starting on it as written, what a replacement wrote put back.</summary>
    public sealed class Shop : SharedProject
    {
        private static readonly string Project = TestProjects.Library();

        public Shop()
            : base("scope-")
        {
            Put("Shop.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"App/Plugins/Plugins.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
            Put("App/App.csproj", Project);
            Put("App/Main.cs", "// the total of the app\nclass Main { int total; }\n");
            Put("App/Models/Order.cs", "class Order { decimal total; }\n");
            Put("App/Models/Lines/Line.cs", "class Line { decimal total; }\n");
            Put("App/Models/notes.md", "the total, in words\n");
            Put("App/Plugins/Plugins.csproj", Project);
            Put("App/Plugins/Plugin.cs", "class Plugin { int total; }\n");
            Put("Lib/Lib.csproj", Project);
            Put("Lib/Money.cs", "record Money(decimal Total);\n");
            Put("Lib/Money.g.cs", "// generated: total\n");
            Put("docs/total.md", "total\n");
        }

        /// <summary>Never restored: no window of the class starts a language server, and the scopes are the projects as evaluated.</summary>
        public override ValueTask InitializeAsync() => new(PrepareAsync(restore: false));

        private void Put(string relative, string text)
        {
            string path = PathOf(relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
    }
}
