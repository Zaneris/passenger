using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Mcp;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;

namespace Passenger.Tests;

/// <summary>A Razor component or page moved to another folder goes on working. A component takes that folder's namespace, and everything that names it goes on
/// compiling: a tag brought by a using, one written whole, C#'s own names, an alias of it, its code-behind and what it
/// names itself, all of it one command of Undo; a folder of components renamed alike; and what a project it comes to cannot see is said.</summary>
public sealed class ComponentMovesTests(BlazorModesApp app) : IClassFixture<BlazorModesApp>
{
    private const string Shelf = "Orchard/Components/Shelf";
    private const string Stores = "Orchard/Components/Pages/Stores";
    private const string Admin = "Orchard/Components/Pages/Admin";
    private const string Lobby = "Orchard/Components/Pages/Lobby";
    private const string Staff = "Orchard/Pages/Staff";
    private const string Yard = "Orchard/Pages/Yard";
    private const string RotaTop = "@page\n@model RotaModel\n";
    private const string RotaRest = "\n<stamp></stamp>\n<ink-blot></ink-blot>\n<p>@Clock.Now @Model.Week @CultureInfo.InvariantCulture.Name</p>\n";
    private const string StatementTop = "@model Bill\n";
    private const string StatementRest = "\n<stamp></stamp>\n<p>@Model.Total.ToString(CultureInfo.InvariantCulture)</p>\n";
    private const string Blot = "@addTagHelper Orchard.InkBlot*, Orchard\n";
    private const string Guarded = "@attribute [Authorize(Roles = \"Keeper\")]";

    /// <summary>The files that name a jar or are one, with their texts before any move.</summary>
    private static readonly Dictionary<string, string> Files = new()
    {
        [Shelf + "/_Imports.razor"] = "@using System.Globalization\n@using Numbers = System.Globalization.CultureInfo\n",
        [Shelf + "/Lid.razor"] = "<span>lid</span>\n",
        [Shelf + "/Jar.razor"] = "<Lid />\n<p>@Size.ToString(CultureInfo.InvariantCulture) @Numbers.InvariantCulture.Name</p>\n",
        [Shelf + "/Deep/Flask.razor"] = "<i>flask</i>\n",
        [Stores + "/_Imports.razor"] = "@using Orchard.Components.Shelf.Deep\n@using Pot = Orchard.Components.Shelf.Jar\n",
        [Stores + "/Attic.razor"] = "@page \"/attic\"\n\n<Flask />\n<p>@typeof(Pot).Name</p>\n",
        [Shelf + "/Jar.razor.cs"] = "using Microsoft.AspNetCore.Components;\n\nnamespace Orchard.Components.Shelf;\n\npublic partial class Jar\n{\n    [Parameter]\n    public int Size { get; set; }\n\n"
            + "    private const string Script = \"./Components/Shelf/Jar.razor.js\";\n\n    private Type Cover => typeof(Lid);\n\n    private Ledger? Kept { get; set; }\n}\n",
        [Shelf + "/Jar.razor.js"] = "export function shake() { }\n",
        ["Orchard/Clock.cs"] = "namespace Orchard;\n\npublic sealed class Clock\n{\n    public string Now => \"now\";\n}\n",
        [Admin + "/_Imports.razor"] = "@using Microsoft.AspNetCore.Authorization\n@layout Orchard.Components.Layout.MainLayout\n" + Guarded + "\n@attribute [StreamRendering(true)]\n@inject Orchard.Clock Clock\n@inject Orchard.Ledger Ledger\n",
        [Admin + "/Keys.razor"] = "@page \"/keys\"\n\n<h1>@Clock.Now</h1>\n",
        [Admin + "/Inner/Vault.razor"] = "@page \"/vault\"\n\n<h1>Vault</h1>\n",
        [Lobby + "/_Imports.razor"] = "@attribute [Microsoft.AspNetCore.Authorization.AllowAnonymous]\n@attribute [StreamRendering(false)]\n",
        [Lobby + "/Door.razor"] = "@page \"/door\"\n\n<h1>Door</h1>\n",
        ["Orchard/Ledger.cs"] = "namespace Orchard;\n\npublic sealed class Ledger;\n",
        ["Orchard/Jars.cs"] = "using Orchard.Components.Shelf;\nusing Crock = Orchard.Components.Shelf.Jar;\n\nnamespace Orchard.Counting;\n\npublic static class Jars\n{\n    public static Type Kind => typeof(Jar);\n\n"
            + "    public static Type Other => typeof(Crock);\n}\n",
        ["Orchard/Stamps.cs"] = "using Microsoft.AspNetCore.Razor.TagHelpers;\n\nnamespace Orchard;\n\npublic sealed class StampTagHelper : TagHelper;\n\npublic sealed class InkBlotTagHelper : TagHelper;\n",
        ["Orchard/Pages/_ViewImports.cshtml"] = "@using Orchard\n@namespace Orchard.Pages\n@addTagHelper *, Microsoft.AspNetCore.Mvc.TagHelpers\n",
        [Staff + "/_ViewImports.cshtml"] = "@using System.Globalization\n@using Microsoft.AspNetCore.Authorization\n" + Guarded + "\n@inject Orchard.Clock Clock\n@inject Orchard.Ledger Ledger\n"
            + "@addTagHelper *, Orchard\n@removeTagHelper Orchard.InkBlotTagHelper, Orchard\n@*\n@attribute [AllowAnonymous]\n*@\n",
        [Staff + "/Rota.cshtml"] = RotaTop + RotaRest,
        [Staff + "/Rota.cshtml.cs"] = "using Microsoft.AspNetCore.Mvc.RazorPages;\n\nnamespace Orchard.Pages.Staff;\n\npublic class RotaModel : PageModel\n{\n    public int Week => 7;\n}\n",
        [Staff + "/Tally.cshtml"] = "@page\n" + Blot + "\n<stamp></stamp>\n<ink-blot></ink-blot>\n",
        [Yard + "/_ViewImports.cshtml"] = "@using Microsoft.AspNetCore.Authorization\n@attribute [AllowAnonymous]\n@tagHelperPrefix th:\n",
        [Yard + "/_ViewStart.cshtml"] = "@{ Layout = null; }\n",
        ["Orchard/Pages/Guild/RotaModel.cs"] = "namespace Orchard.Pages.Guild;\n\npublic sealed class RotaModel;\n",
        [Staff + "/Night/Shift.cshtml"] = "@page\n\n<p>shift</p>\n",
        ["Orchard/Bill.cs"] = "namespace Orchard.Billing;\n\npublic sealed class Bill\n{\n    public decimal Total => 4;\n}\n",
        ["Orchard/Views/Bills/_ViewImports.cshtml"] = "@using Orchard.Billing\n@using System.Globalization\n@attribute [Microsoft.AspNetCore.Authorization.Authorize]\n@addTagHelper *, Orchard\n",
        ["Orchard/Views/Bills/Statement.cshtml"] = StatementTop + StatementRest,
        ["Orchard/Views/Bills/_Seal.cshtml"] = "<stamp></stamp>\n",
        ["Orchard/Views/Stock/_ViewImports.cshtml"] = "@using System.Globalization\n@attribute [Microsoft.AspNetCore.Authorization.AllowAnonymous]\n",
        ["Orchard/Doors.cs"] = "using Microsoft.AspNetCore.Mvc.ApplicationModels;\n\nnamespace Orchard;\n\npublic static class Doors\n{\n    private const string Cellars = \"/Cellars\";\n\n"
            + "    public static void Shut(PageConventionCollection pages)\n    {\n        pages.AuthorizeFolder(\"/Vaults\").AuthorizeFolder(Cellars).AllowAnonymousToFolder(\"/Vaults/Porch/\");\n"
            + "        pages.AuthorizePage(\"/Vaults/Till\", \"Keepers\").AuthorizeAreaFolder(\"Books\", \"/Entries\");\n    }\n}\n",
        ["Orchard/Pages/Vaults/Till.cshtml"] = "@page\n\n<p>till</p>\n",
        ["Orchard/Pages/Vaults/Porch/Bell.cshtml"] = "@page\n\n<p>bell</p>\n",
        ["Orchard/Pages/Cellars/Rack.cshtml"] = "@page\n\n<p>rack</p>\n",
        ["Orchard/Pages/Cellars/Bin.cshtml"] = "@page\n\n<p>bin</p>\n",
        ["Orchard/Pages/Cellars/Cask.cshtml"] = "@page\n\n<p>cask</p>\n",
        ["Orchard/Pages/Cellars/Flagon.cshtml"] = "@page\n\n<p>flagon</p>\n",
        ["Orchard/Areas/Books/Pages/Entries/Entry.cshtml"] = "@page\n\n<p>entry</p>\n",
        ["Orchard/Components/Pages/Pantry.razor"] = "@page \"/pantry\"\n@using Orchard.Components.Shelf\n\n<Jar Size=\"3\" />\n<Lid />\n",
        ["Orchard/Components/Pages/Cellar.razor"] = "@page \"/cellar\"\n\n<Orchard.Components.Shelf.Jar Size=\"1\"></Orchard.Components.Shelf.Jar>\n",
    };

    [AvaloniaFact]
    public void A_component_moved_to_another_folder_is_followed_by_all_that_names_it_and_one_Undo_takes_it_back()
    {
        foreach ((string file, string text) in Files)
        {
            TestFolders.Write(app.Folder, file, text);
        }
        Directory.CreateDirectory(app.PathOf("Orchard/Components/Kitchen"));
        MainWindow window = Ui.OpenFolder(app.Folder);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Flow.Step(nameof(A_component_dragged_to_a_folder_keeps_every_file_compiling), () => A_component_dragged_to_a_folder_keeps_every_file_compiling(window));
            Flow.Step(nameof(A_folder_of_components_renamed_takes_its_usings_with_it), () => A_folder_of_components_renamed_takes_its_usings_with_it(window));
            Flow.Step(nameof(A_page_keeps_what_its_folder_gave_it_its_protection_first), () => A_page_keeps_what_its_folder_gave_it_its_protection_first(window));
            Flow.Step(nameof(A_page_open_or_shut_by_its_new_folder_is_warned_of), () => A_page_open_or_shut_by_its_new_folder_is_warned_of(window));
            Flow.Step(nameof(A_page_of_Razor_Pages_keeps_what_its_ViewImports_gave_it), () => A_page_of_Razor_Pages_keeps_what_its_ViewImports_gave_it(window));
            Flow.Step(nameof(A_page_names_its_own_model_where_another_of_its_name_stands), () => A_page_names_its_own_model_where_another_of_its_name_stands(window));
            Flow.Step(nameof(A_view_and_a_partial_view_keep_what_they_use), () => A_view_and_a_partial_view_keep_what_they_use(window));
            Flow.Step(nameof(A_page_copied_is_given_its_lines_and_the_old_one_stays), () => A_page_copied_is_given_its_lines_and_the_old_one_stays(window));
            Flow.Step(nameof(A_call_that_protects_pages_follows_what_it_names_and_a_page_that_leaves_it_is_warned_of), () => A_call_that_protects_pages_follows_what_it_names_and_a_page_that_leaves_it_is_warned_of(window));
            Flow.Step(nameof(A_component_moved_to_a_project_that_lacks_what_it_names_says_so), () => A_component_moved_to_a_project_that_lacks_what_it_names_says_so(window));
        }
        finally
        {
            window.Close();
        }
        Flow.Step(nameof(What_a_page_may_have_lost_is_warned_of_where_CSharp_cannot_be_read), What_a_page_may_have_lost_is_warned_of_where_CSharp_cannot_be_read);
    }

    /// <summary>What imports a component's script goes on naming it as the component is renamed and moved (#4261), with no language server: its
    /// own code, a constant, a page's tag and the app's use of a library's, a name that is no script's left alone, all of it one Undo.</summary>
    [AvaloniaFact]
    public void A_component_renamed_or_moved_is_followed_by_what_imports_its_script()
    {
        string folder = PathNames.Canonical(TestFolders.Create("component-scripts-"));
        Dictionary<string, string> texts = new()
        {
            ["Shop/Shop.csproj"] = $"<Project Sdk=\"Microsoft.NET.Sdk.Web\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n"
                + "    <ProjectReference Include=\"../Parts/Parts.csproj\" />\n  </ItemGroup>\n</Project>\n",
            ["Parts/Parts.csproj"] = $"<Project Sdk=\"Microsoft.NET.Sdk.Razor\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n",
            ["Shop/Components/Pages/Map.razor"] = "@inject IJSRuntime JS\n\n@code {\n    private Task Load() => JS.InvokeVoidAsync(\"import\", \"./Components/Pages/Map.razor.js\").AsTask();\n}\n",
            ["Shop/Components/Pages/Map.razor.js"] = "export function draw() { }\n",
            ["Shop/Scripts.cs"] = "public static class Scripts\n{\n    public const string Map = \"/Components/Pages/Map.razor.js?v=2\";\n\n    public const string Other = \"./Components/Map.razor.js\";\n\n"
                + "    public const string Dial = \"./_content/Parts/Dial.razor.js\";\n}\n",
            ["Parts/Dial.razor"] = "<p>dial</p>\n",
            ["Parts/Dial.razor.js"] = "export function turn() { }\n",
        };
        foreach ((string file, string text) in texts)
        {
            TestFolders.Write(folder, file, text);
        }
        Directory.CreateDirectory(Path.Combine(folder, "Shop", "Maps"));
        Directory.CreateDirectory(Path.Combine(folder, "Parts", "Dials"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Ui.WaitFor(() => window.Session.Workspace?.Projects.Any(p => p.ProjectReferences.Count == 1) == true, () => $"the app's reference to the library to be read: {window.Status}");
            window.OpenFile(At("Shop/Components/Pages/Map.razor"));
            Ui.Settle();
            Assert.Null(Ui.Await(window.RenameAsync(At("Shop/Components/Pages/Map.razor"), "Chart.razor"), "the component's rename")?.Shown);
            Ui.Settle();
            Assert.Equal(texts["Shop/Components/Pages/Map.razor"].Replace("Map.razor.js", "Chart.razor.js", StringComparison.Ordinal), Text("Shop/Components/Pages/Chart.razor"));
            Assert.Equal(texts["Shop/Scripts.cs"].Replace("Pages/Map.razor.js", "Pages/Chart.razor.js", StringComparison.Ordinal), Text("Shop/Scripts.cs"));
            // Undo takes it back with its tab closed since, too.
            Ui.Run(window, AppActions.SaveAll);
            Ui.Settle();
            window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Find(At("Shop/Components/Pages/Chart.razor"))!);
            Ui.Settle();
            UndoneHere();

            Assert.Equal(2, Ui.Await(window.PutAsync([At("Shop/Components/Pages/Map.razor")], At("Shop/Maps"), copy: false), "the component's move").Count);
            Ui.Settle();
            Assert.Contains("\"./Maps/Map.razor.js\"", Text("Shop/Maps/Map.razor"), StringComparison.Ordinal);
            Assert.Contains("\"/Maps/Map.razor.js?v=2\"", Text("Shop/Scripts.cs"), StringComparison.Ordinal);
            UndoneHere();

            Ui.Await(window.PutAsync([At("Parts/Dial.razor")], At("Parts/Dials"), copy: false), "the library's component's move");
            Ui.Settle();
            Assert.Contains("\"./_content/Parts/Dials/Dial.razor.js\"", Text("Shop/Scripts.cs"), StringComparison.Ordinal);
            UndoneHere();

            // Served by another project now, at an address of its own: left, and said.
            Ui.Await(window.PutAsync([At("Shop/Components/Pages/Map.razor")], At("Parts"), copy: false), "the component's move to the library");
            Ui.Settle();
            Assert.Equal(texts["Shop/Scripts.cs"], Text("Shop/Scripts.cs"));
            Words left = AssistWords.XamlSourceLeft(file: Words.Verbatim("Scripts.cs"), sources: Plural.Listed(Words.Names(["/Components/Pages/Map.razor.js"])));
            Assert.True(window.Status?.Contains(left.Shown, StringComparison.Ordinal) == true, $"The import that still names the old place is said, where the status bar reads: {window.Status}");
        }
        finally
        {
            window.Close();
        }

        string At(string file) => Path.Combine(folder, Path.Combine(file.Split('/')));

        string Text(string file) => (window.EditorArea.Find(At(file))?.Text.Snapshot.ToString() ?? File.ReadAllText(At(file))).ReplaceLineEndings("\n");

        void UndoneHere()
        {
            window.ExplorerView.Reveal(At("Shop/Scripts.cs"));
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == At("Shop/Scripts.cs")));
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => texts.All(t => File.Exists(At(t.Key)) && Text(t.Key) == t.Value),
                () => $"one Undo to put every file back, where these differ: {string.Join(", ", texts.Where(t => !File.Exists(At(t.Key)) || Text(t.Key) != t.Value).Select(t => t.Key))} ({window.Status})");
        }
    }

    private void A_component_dragged_to_a_folder_keeps_every_file_compiling(MainWindow window)
    {
        Compiles(window, "before anything moved");
        Assert.Equal(3, Ui.Await(window.PutAsync([app.PathOf(Shelf + "/Jar.razor")], app.PathOf("Orchard/Components/Kitchen"), copy: false), "the component's move").Count);
        Ui.Settle();
        Assert.Equal(Files["Orchard/Components/Pages/Pantry.razor"].Replace("Shelf\n", "Shelf\n@using Orchard.Components.Kitchen\n", StringComparison.Ordinal), Read(window, "Orchard/Components/Pages/Pantry.razor"));
        Assert.Equal(Files["Orchard/Components/Pages/Cellar.razor"].Replace("Shelf", "Kitchen", StringComparison.Ordinal), Read(window, "Orchard/Components/Pages/Cellar.razor"));
        Assert.Equal(["@using Orchard.Components.Shelf", "@using System.Globalization", "@using Numbers = System.Globalization.CultureInfo"], Read(window, "Orchard/Components/Kitchen/Jar.razor").Split('\n').Where(l => l.StartsWith("@using", StringComparison.Ordinal)));
        Assert.Contains("namespace Orchard.Components.Kitchen;", Read(window, "Orchard/Components/Kitchen/Jar.razor.cs"), StringComparison.Ordinal);
        Assert.Contains("\"./Components/Kitchen/Jar.razor.js\"", Read(window, "Orchard/Components/Kitchen/Jar.razor.cs"), StringComparison.Ordinal);
        Assert.Equal(Files[Stores + "/_Imports.razor"].Replace("Shelf.Jar", "Kitchen.Jar", StringComparison.Ordinal), Read(window, Stores + "/_Imports.razor"));
        string counting = Read(window, "Orchard/Jars.cs");
        Assert.Contains("typeof(Jar)", counting, StringComparison.Ordinal);
        Assert.Contains("using Crock = Orchard.Components.Kitchen.Jar;", counting, StringComparison.Ordinal);
        Assert.Contains("typeof(Crock)", counting, StringComparison.Ordinal);
        Compiles(window, "after the component moved");
        Undone(window);
    }

    private void A_folder_of_components_renamed_takes_its_usings_with_it(MainWindow window)
    {
        Assert.Null(Ui.Await(window.RenameAsync(app.PathOf(Shelf), "Larder"), "the folder's rename"));
        Ui.Settle();
        Assert.Equal(Files["Orchard/Components/Pages/Pantry.razor"].Replace("Shelf", "Larder", StringComparison.Ordinal), Read(window, "Orchard/Components/Pages/Pantry.razor"));
        Assert.Equal(Files[Stores + "/_Imports.razor"].Replace("Shelf", "Larder", StringComparison.Ordinal), Read(window, Stores + "/_Imports.razor"));
        Assert.Equal(Files[Shelf + "/Jar.razor"], Read(window, "Orchard/Components/Larder/Jar.razor"));
        Compiles(window, "after the folder was renamed");
        Undone(window);
    }

    private void A_page_keeps_what_its_folder_gave_it_its_protection_first(MainWindow window)
    {
        // Moved and copied alike: the lines its folder gave it, but for a service it never names, and the using they need.
        const string Came = "Orchard/Components/Pages/Keys.razor";
        const string Given = "@layout Orchard.Components.Layout.MainLayout\n" + Guarded + "\n@attribute [StreamRendering(true)]\n";
        foreach (bool copy in new[] { false, true })
        {
            Put(window, Admin + "/Keys.razor", "Orchard/Components/Pages", copy);
            Assert.Equal("@page \"/keys\"\n@using Microsoft.AspNetCore.Authorization\n" + Given + "@inject Orchard.Clock Clock\n\n<h1>@Clock.Now</h1>\n", Read(window, Came));
            Assert.True(window.MovedPagesSaid is null && window.Status?.Contains(Guarded, StringComparison.Ordinal) == true, $"What the page was given is not said: {window.Status}, {window.MovedPagesSaid}");
            if (!copy)
            {
                Compiles(window, "after the page left the folder that protects it");
            }
            else
            {
                IsKeptOnceEdited();
            }
            Undone(window);
            Gone("Undo");
        }
        // The copy comes back with the lines it was given, and goes again.
        Ui.Run(window, EditorActions.Redo);
        Ui.WaitFor(() => File.Exists(app.PathOf(Came)) && Read(window, Came).Contains(Guarded, StringComparison.Ordinal), () => $"Redo to bring the copy back whole ({window.Status})");
        Undone(window);
        Gone("Undo after Redo");
        // A folder below the one that gives them, moved whole.
        Put(window, Admin + "/Inner", "Orchard/Components/Pages", copy: false);
        Assert.Equal("@page \"/vault\"\n@using Microsoft.AspNetCore.Authorization\n" + Given + "\n<h1>Vault</h1>\n", Read(window, "Orchard/Components/Pages/Inner/Vault.razor"));
        Undone(window);

        // A copy somebody wrote by hand since stays, whatever Passenger wrote in it before.
        void IsKeptOnceEdited()
        {
            string path = app.PathOf(Came);
            (string left, DateTime written) = (File.ReadAllText(path), File.GetLastWriteTimeUtc(path));
            File.WriteAllText(path, left + "<p>by hand</p>\n");
            Ui.Settle();
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => window.Status?.Contains(EditorWords.ChangedSince("Keys.razor").Shown, StringComparison.Ordinal) == true, () => $"Undo to say that the copy was changed since ({window.Status})");
            Assert.True(File.Exists(path) && File.ReadAllText(path) == left + "<p>by hand</p>\n", "Undo took away a copy somebody had written in since");
            File.WriteAllText(path, left);
            File.SetLastWriteTimeUtc(path, written);
            Ui.Settle();
        }

        void Gone(string by) => Ui.WaitFor(() => !File.Exists(app.PathOf(Came)), () => $"{by} to take the page away from where it went ({window.Status})");
    }

    private void A_page_open_or_shut_by_its_new_folder_is_warned_of(MainWindow window)
    {
        // [AllowAnonymous] undoes any [Authorize]; and of an attribute a class takes once, the folder's stays alone.
        Put(window, Admin + "/Keys.razor", Lobby, copy: false);
        string open = Read(window, Lobby + "/Keys.razor");
        Assert.True(open.Contains(Guarded, StringComparison.Ordinal) && !open.Contains("StreamRendering", StringComparison.Ordinal), $"The page under [AllowAnonymous] reads:\n{open}");
        Assert.True(window.MovedPagesSaid?.Contains("AllowAnonymous", StringComparison.Ordinal) == true, $"Nothing warns that anybody can open the page: {window.MovedPagesSaid}");
        Compiles(window, "after the page came to a folder open to anybody");
        Undone(window);
        Assert.True(window.MovedPagesSaid is null, $"The warning outlived the move Undo took back: {window.MovedPagesSaid}");

        // An agent's move says so in its answer, as it never looks at the window.
        Assert.True(Ui.Await(ToldOfAsync(window, Admin + "/Keys.razor", Lobby), "an agent's move")?.Contains("AllowAnonymous", StringComparison.Ordinal) == true, "An agent that opened a page to anybody was not told so");
        Ui.Settle();
        Undone(window);

        Put(window, Lobby + "/Door.razor", Admin, copy: false);
        Assert.Equal(Files[Lobby + "/Door.razor"], Read(window, Admin + "/Door.razor"));
        Assert.True(window.MovedPagesSaid?.Contains("AllowAnonymous", StringComparison.Ordinal) == true, $"Nothing says that the page is protected now: {window.MovedPagesSaid}");
        Compiles(window, "after the page came to a folder that protects it");
        Undone(window);
    }

    private void A_page_of_Razor_Pages_keeps_what_its_ViewImports_gave_it(MainWindow window)
    {
        // Its model's class stays where it was; the tag it runs a helper for keeps it, the one its folder kept plain stays plain.
        const string Usings = "@using Microsoft.AspNetCore.Authorization\n@using Orchard.Pages.Staff\n@using System.Globalization\n";
        const string Given = "@inject Orchard.Clock Clock\n@addTagHelper *, Orchard\n@removeTagHelper Orchard.InkBlotTagHelper, Orchard\n";
        Assert.Equal(3, Ui.Await(window.PutAsync([app.PathOf(Staff + "/Rota.cshtml"), app.PathOf(Staff + "/Tally.cshtml")], app.PathOf("Orchard/Pages"), copy: false), "the pages' move").Count);
        Ui.Settle();
        Assert.Equal(RotaTop + Usings + Guarded + "\n" + Given + RotaRest, Read(window, "Orchard/Pages/Rota.cshtml"));
        // A page's own lines of tag helpers run after those of its folders, so what it is given goes over them.
        Assert.Equal("@page\n@addTagHelper *, Orchard\n" + Blot + "@using Microsoft.AspNetCore.Authorization\n" + Guarded + "\n\n<stamp></stamp>\n<ink-blot></ink-blot>\n", Read(window, "Orchard/Pages/Tally.cshtml"));
        Assert.True(window.MovedPagesSaid is null && window.Status?.Contains(Guarded, StringComparison.Ordinal) == true, $"What the page was given is not said: {window.Status}, {window.MovedPagesSaid}");
        Compiles(window, "after the pages left the folder that gives them their lines");
        Undone(window);

        Put(window, Staff + "/Rota.cshtml", Yard, copy: false);
        Assert.True(window.MovedPagesSaid?.Contains("AllowAnonymous", StringComparison.Ordinal) == true, $"Nothing warns that anybody can open the page: {window.MovedPagesSaid}");
        Assert.True(window.MovedPagesSaid?.Contains("@tagHelperPrefix th:", StringComparison.Ordinal) == true, $"Nothing warns that the page's tags run no helper there: {window.MovedPagesSaid}");
        Assert.True(window.Status?.Contains("Pages/Yard/_ViewStart.cshtml", StringComparison.Ordinal) == true, $"Nothing says that another file may set the page's layout: {window.Status}");
        Undone(window);

        // Renamed, the folder takes its lines along, and its pages still find their models.
        Assert.Null(Ui.Await(window.RenameAsync(app.PathOf(Staff), "Crew"), "the folder of pages' rename"));
        Ui.Settle();
        Assert.Equal(RotaTop + "@using Orchard.Pages.Staff\n" + RotaRest, Read(window, "Orchard/Pages/Crew/Rota.cshtml"));
        Compiles(window, "after the folder of pages was renamed");
        Undone(window);
    }

    private void A_page_names_its_own_model_where_another_of_its_name_stands(MainWindow window)
    {
        // There a bare RotaModel is that folder's own, whatever the page's usings.
        Put(window, Staff + "/Rota.cshtml", "Orchard/Pages/Guild", copy: false);
        string page = Read(window, "Orchard/Pages/Guild/Rota.cshtml");
        Assert.StartsWith("@page\n@model Orchard.Pages.Staff.RotaModel\n", page, StringComparison.Ordinal);
        Assert.DoesNotContain("@using Orchard.Pages.Staff", page, StringComparison.Ordinal);
        Assert.EndsWith(RotaRest, page, StringComparison.Ordinal);
        Compiles(window, "after the page came beside another class of its model's name");
        Undone(window);
    }

    private void A_view_and_a_partial_view_keep_what_they_use(MainWindow window)
    {
        // Who may open a view its controller says, so of [Authorize] and [AllowAnonymous] it is given nothing and warned of nothing.
        Assert.Equal(2, Ui.Await(window.PutAsync([app.PathOf("Orchard/Views/Bills/Statement.cshtml"), app.PathOf("Orchard/Views/Bills/_Seal.cshtml")], app.PathOf("Orchard/Views/Stock"), copy: false), "the views' move").Count);
        Ui.Settle();
        Assert.Equal(StatementTop + "@using Orchard.Billing\n@addTagHelper *, Orchard\n" + StatementRest, Read(window, "Orchard/Views/Stock/Statement.cshtml"));
        Assert.Equal("@addTagHelper *, Orchard\n<stamp></stamp>\n", Read(window, "Orchard/Views/Stock/_Seal.cshtml"));
        Assert.True(window.MovedPagesSaid is null, $"A view is warned of as a page is: {window.MovedPagesSaid}");
        Compiles(window, "after the views moved");
        Undone(window);
    }

    private void A_page_copied_is_given_its_lines_and_the_old_one_stays(MainWindow window)
    {
        Put(window, Staff + "/Night/Shift.cshtml", "Orchard/Pages", copy: true);
        Assert.Equal("@page\n@using Microsoft.AspNetCore.Authorization\n" + Guarded + "\n\n<p>shift</p>\n", Read(window, "Orchard/Pages/Shift.cshtml"));
        Assert.Equal(Files[Staff + "/Night/Shift.cshtml"], Read(window, Staff + "/Night/Shift.cshtml"));
        Undone(window);
        Ui.WaitFor(() => !File.Exists(app.PathOf("Orchard/Pages/Shift.cshtml")), () => $"Undo to take the copy away ({window.Status})");
    }

    private void What_a_page_may_have_lost_is_warned_of_where_CSharp_cannot_be_read()
    {
        MainWindow window = Ui.OpenFolder(app.Folder, languageServer: false);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        try
        {
            Warned("Rota.cshtml", Staff + "/Rota.cshtml", "Orchard/Pages");
            Warned("Night", Staff + "/Night", "Orchard/Pages");
            // What gave the pages their lines goes with them.
            Warned(null, Staff, Yard);
            // No imports are lost here, but the program says who opens a page by where it lies.
            string startup = TestFolders.Write(app.Folder, "Orchard/Startup.cs", "// pages.AuthorizeFolder(\"/Vaults\");\n");
            try
            {
                Warned("Till.cshtml", "Orchard/Pages/Vaults/Till.cshtml", "Orchard/Pages");
            }
            finally
            {
                File.Delete(startup);
            }
        }
        finally
        {
            window.Close();
        }

        void Warned(string? named, string what, string into)
        {
            Put(window, what, into, copy: false);
            Assert.True(named is null ? window.MovedPagesSaid is null : window.MovedPagesSaid?.Contains(named, StringComparison.Ordinal) == true, $"With {what} moved into {into} unread, the warning reads: {window.MovedPagesSaid}");
            Undone(window);
        }
    }

    /// <summary>Asked of a running app, ASP.NET Core starts and serves with a call that names a folder or page not there, and logs
    /// nothing of it: a folder renamed would leave its pages open to anybody unseen.</summary>
    private void A_call_that_protects_pages_follows_what_it_names_and_a_page_that_leaves_it_is_warned_of(MainWindow window)
    {
        Named("Vaults", "Orchard/Pages/Vaults", "Strongroom", [("/Vaults", "/Strongroom")], null);
        Named("a page", "Orchard/Pages/Vaults/Till.cshtml", "Desk.cshtml", [("/Vaults/Till", "/Vaults/Desk")], null);
        Named("an area", "Orchard/Areas/Books", "Accounts", [("\"Books\"", "\"Accounts\"")], null);
        Named("a folder a constant names", "Orchard/Pages/Cellars", "Cave", [], "AuthorizeFolder(Cellars)");

        // Named as no page any more, nothing protects it: the calls stay as written, and both are said to be lost.
        Assert.Null(Ui.Await(window.RenameAsync(app.PathOf("Orchard/Pages/Vaults/Till.cshtml"), "T.txt"), "the page's rename to a text"));
        Ui.Settle();
        Assert.Equal(Files["Orchard/Doors.cs"], Read(window, "Orchard/Doors.cs"));
        Assert.All((string[])["AuthorizePage(\"/Vaults/Till\", \"Keepers\")", "AuthorizeFolder(\"/Vaults\")"], call => Assert.Contains(call, window.MovedPagesSaid, StringComparison.Ordinal));
        Undone(window);

        // The page's own call goes with it, its folder's does not.
        Put(window, "Orchard/Pages/Vaults/Till.cshtml", "Orchard/Pages", copy: false);
        Holds("a page out of a protected folder", [("/Vaults/Till", "/Till")], "AuthorizeFolder(\"/Vaults\")");
        Put(window, "Orchard/Pages/Vaults/Till.cshtml", "Orchard/Pages/Vaults/Porch", copy: false);
        Holds("a page into a folder open to anybody", [("/Vaults/Till", "/Vaults/Porch/Till")], "AllowAnonymousToFolder(\"/Vaults/Porch/\")");
        Put(window, "Orchard/Areas/Books/Pages/Entries/Entry.cshtml", "Orchard.Client", copy: false);
        Holds("a page into another project", [], "AuthorizeAreaFolder(\"Books\", \"/Entries\")");

        void Named(string what, string path, string name, (string Was, string Now)[] calls, string? warned)
        {
            Assert.Null(Ui.Await(window.RenameAsync(app.PathOf(path), name), $"the rename of {what}"));
            Ui.Settle();
            Holds(what, calls, warned);
        }

        void Holds(string what, (string Was, string Now)[] calls, string? warned)
        {
            string doors = calls.Aggregate(Files["Orchard/Doors.cs"], static (text, c) => text.Replace(c.Was, c.Now, StringComparison.Ordinal));
            Assert.True(doors == Read(window, "Orchard/Doors.cs"), $"With {what} moved, what protects the pages reads:\n{Read(window, "Orchard/Doors.cs")}");
            Assert.True(warned is null ? window.MovedPagesSaid is null : window.MovedPagesSaid?.Contains(warned, StringComparison.Ordinal) == true, $"With {what} moved, the warning reads: {window.MovedPagesSaid}");
            Assert.True(window.MovedPagesSaid?.Contains('\n') != true, $"With {what} moved, one reason is said a line for each page: {window.MovedPagesSaid}");
            Undone(window);
        }
    }

    private async Task<string?> ToldOfAsync(MainWindow window, string what, string into)
    {
        await using AgentCall call = AgentCall.Begin(null, null, null, McpTools.IdeAction, "an agent's move", Words.Verbatim("an agent"), "a test", traced: false);
        await window.PutAsync([app.PathOf(what)], app.PathOf(into), copy: false);
        return call.ToldToo;
    }

    private void Put(MainWindow window, string what, string into, bool copy)
    {
        Ui.Await(window.PutAsync([app.PathOf(what)], app.PathOf(into), copy), $"{what} into {into}");
        Ui.Settle();
    }

    private void A_component_moved_to_a_project_that_lacks_what_it_names_says_so(MainWindow window)
    {
        Ui.Await(window.PutAsync([app.PathOf(Shelf + "/Jar.razor")], app.PathOf("Orchard.Client"), copy: false), "the component's move to the client");
        Ui.Settle();
        Words lacks = AssistWords.ComponentLacks(component: Words.Code("Jar"), names: Plural.Listed(Words.Names(["Ledger", "Lid"])), project: Words.Verbatim("Orchard.Client"));
        Assert.True(window.Status?.Contains(lacks.Shown, StringComparison.Ordinal) == true, $"What the client cannot see is said, where the status bar reads: {window.Status}");
        Undone(window);
    }

    /// <summary>Every file that names a jar or is one has no error, wherever it is now, once the projects loaded with it there.</summary>
    private void Compiles(MainWindow window, string when)
    {
        foreach (string name in Files.Keys.Where(f => !Path.GetFileName(f).StartsWith('_') && !f.EndsWith(".js", StringComparison.Ordinal)).Select(f => Path.GetFileName(f)!))
        {
            string path = Directory.EnumerateFiles(app.Folder, name, SearchOption.AllDirectories).Single(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
            window.OpenFile(path);
            Ui.Settle();
            OpenDocument document = window.EditorArea.Active!;
            Ui.WaitFor(() => window.CSharpService?.For(document) is { Diagnostics: { } found } && !document.IsChecking && found.All(d => d.Severity != DiagnosticSeverity.Error),
                () => $"{name} to have no error {when}, where it has {string.Join(" | ", (window.CSharpService?.For(document)?.Diagnostics ?? []).Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Message))}\n{document.Text.Snapshot}",
                TimeSpan.FromMinutes(3));
        }
    }

    /// <summary>One Undo in the Solution view, after which every file is where it was and as it was.</summary>
    private void Undone(MainWindow window)
    {
        window.ExplorerView.Reveal(app.PathOf("Orchard/Program.cs"));
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == app.PathOf("Orchard/Program.cs")));
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => Files.All(f => File.Exists(app.PathOf(f.Key)) && Read(window, f.Key) == f.Value),
            () => $"one Undo to put every file back, where these differ: {string.Join(", ", Files.Where(f => !File.Exists(app.PathOf(f.Key)) || Read(window, f.Key) != f.Value).Select(f => f.Key))} ({window.Status})");
    }

    /// <summary>A file's text as its editor has it, or as it is on disk where none shows it.</summary>
    private string Read(MainWindow window, string file) =>
        (window.EditorArea.Find(app.PathOf(file))?.Text.Snapshot.ToString() ?? File.ReadAllText(app.PathOf(file))).ReplaceLineEndings("\n");
}
