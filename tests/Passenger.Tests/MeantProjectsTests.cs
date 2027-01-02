using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Which project an action means (what has the keys says it), the name two projects of one name are told apart by wherever
/// words name one alone, and what a list over the projects says it went without, over a solution with two projects named Data, one
/// MSBuild can't read and one whose file is gone.</summary>
public sealed class MeantProjectsTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("meant-"));

    public MeantProjectsTests()
    {
        TestFolders.WriteAll(folder,
        [
            ("nuget.config", "<configuration>\n  <packageSources>\n    <clear />\n    <add key=\"local\" value=\"feed\" />\n  </packageSources>\n</configuration>\n"),
            ("Shop.slnx", "<Solution>\n" + string.Concat(((string[])["App/App", "Broken/Broken", "Gone/Gone", "north/Data/Data", "south/Data/Data"]).Select(p => $"  <Project Path=\"{p}.csproj\" />\n")) + "</Solution>\n"),
            ("App/App.csproj", TestProjects.Console()),
            ("App/Program.cs", "System.Console.WriteLine();\n"),
            ("Broken/Broken.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n</Project>\n"),
            ("north/Data/Data.csproj", TestProjects.Library()),
            ("north/Data/North.cs", "public class North;\n"),
            ("south/Data/Data.csproj", TestProjects.Library()),
            ("south/Data/South.cs", "public class South;\n"),
        ]);
        Directory.CreateDirectory(Path.Combine(folder, "feed"));
    }

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void What_an_action_means_is_what_has_the_keys_and_a_list_says_what_it_went_without()
    {
        MainWindow window = Ui.OpenFolder(Path.Combine(folder, "Shop.slnx"), languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Projects.Count == 5 && window.Projects.All(p => p.IsEvaluated || p.Problem is not null || !p.Exists), "every project read", TimeSpan.FromMinutes(2));
            ProjectModel app = At(window, "App"), north = At(window, "north/Data"), south = At(window, "south/Data");
            Flow.Step("two projects of one name are told apart, and one alone by nothing", () =>
            {
                Assert.True(north.Shown != south.Shown && north.Shown.Contains("north", StringComparison.Ordinal), $"The two are {north.Shown} and {south.Shown}");
                Assert.Null(app.Apart);
            });
            Flow.Step("the file typed in says the project, though the Explorer still has another chosen", () =>
            {
                ChooseRow(window, app);
                Means(window, app);
                window.OpenFile("north/Data/North.cs");
                window.EditorArea.CodeEditor.Focus();
                Ui.Settle();
                Means(window, north);
                ChooseRow(window, south);
                Means(window, south);
            });
            Flow.Step("Find Action lists what would be built by its name", () =>
            {
                window.Perform(AppActions.FindAction);
                Ui.Settle();
                Assert.IsType<App.Navigation.ActionPopup>(window.Popup).Query = ActionTitles.BuildSelected.Shown;
                Ui.Settle();
                Assert.Contains(ActionTitles.BuildNamed(south.Shown).Shown, Texts((Control)window.Popup!));
                Ui.Press(window, "ESCAPE");
            });
            Flow.Step("an unloaded project is said unloaded by every action that takes a project, and an agent's tool", () =>
            {
                window.SetUnloaded(app.Path, unloaded: true);
                Ui.Settle();
                ChooseRow(window, app);
                string unloaded = WindowWords.IsUnloaded("App").Shown;
                foreach (string id in (string[])[AppActions.BuildSelected, AppActions.CleanSelected, AppActions.Publish, AppActions.PublishAgain, AppActions.ManageUserSecrets, AppActions.ProjectProperties])
                {
                    Assert.True(Why(window, id) == unloaded, $"{id} on an unloaded project says: {Why(window, id)}");
                }
                Exception refused = Assert.ThrowsAny<Exception>(() => Ui.Await(new PassengerTools(window).NuGetInstall("App", "Any.Package"), "nuget_install's answer"));
                Assert.Contains(WindowWords.IsUnloaded("App").English, refused.Message, StringComparison.Ordinal);
            });
            Flow.Step("the NuGet window says which projects it went without, and offers a project that did not load nothing", () =>
            {
                window.Perform(AppActions.ShowNuGet);
                string[] left = [Refusals.LeftOutUnloaded("App").Shown, Refusals.LeftOutMissing("Gone").Shown, Refusals.LeftOutFailed("Broken").Shown];
                Ui.WaitFor(() => left.All(l => Texts(window.NuGet).Any(t => t.Contains(l, StringComparison.Ordinal))),
                    () => $"[{string.Join(" | ", left)}] named over the list: [{string.Join(" | ", Texts(window.NuGet))}]");
            });
            Flow.Step("why a project did not load is in its row's tip, and in an agent's workspace", () =>
            {
                string problem = At(window, "Broken").Problem ?? throw new Xunit.Sdk.XunitException("Broken was read");
                Assert.Contains(problem, Row(window, At(window, "Broken")).Tip?.Shown, StringComparison.Ordinal);
                JsonElement workspace = JsonSerializer.SerializeToElement(Ui.Await(new PassengerTools(window).GetWorkspace(), "workspace's answer"), JsonSerializerOptions.Web);
                string?[] said = [.. ((string[])["App", "Broken", "Gone"]).Select(name => workspace.GetProperty("projects").EnumerateArray().Single(p => p.GetProperty("name").GetString() == name).GetProperty("problem").GetString())];
                Assert.True(said is [null, { } broken, { Length: > 0 }] && broken.Contains(problem, StringComparison.Ordinal), $"workspace says of App, Broken and Gone: [{string.Join(" | ", said)}]");
            });
            Flow.Step("Add Reference puts in no project whose file is gone", () =>
            {
                AddReferenceDialog dialog = window.ShowAddReference(north.Path);
                try
                {
                    ReferenceChoice[] offered = [.. dialog.GetLogicalDescendants().OfType<ListBox>().SelectMany(l => l.Items.OfType<ReferenceChoice>())];
                    Assert.True(offered.Single(c => c.Name == "Gone") is { CanChoose: false } && offered.Single(c => c.Name == "App").CanChoose,
                        $"Add Reference offers [{string.Join(", ", offered.Select(c => $"{c.Name} {c.CanChoose}"))}]");
                }
                finally
                {
                    dialog.Close();
                    Ui.Settle();
                }
            });
            Flow.Step("a project's question names it apart from the other of its name", () =>
            {
                List<string> asked = [];
                window.Confirm = (_, question, _) =>
                {
                    asked.Add(question);
                    return Task.FromResult(false);
                };
                Assert.False(Ui.Await(window.RemoveProjectAsync(north.Path), "the question"));
                Assert.Equal(WindowWords.RemoveProjectAsked(north.Shown).Shown, Assert.Single(asked));
            });
            Flow.Step("a feed disabled, enabled or edited is one step of Undo", () =>
            {
                string config = Path.Combine(folder, "nuget.config"), before = File.ReadAllText(config);
                Ui.Click(window.NuGet.Tabs.GetLogicalDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().ElementAt(2));
                Ui.WaitFor(() => window.NuGet.Sources.Chosen is not null && window.NuGet.Sources.GetVisualDescendants().OfType<CheckBox>().Any(), "the feeds of the folder's nuget.config");
                Ui.Click(window.NuGet.Sources.GetVisualDescendants().OfType<CheckBox>().First());
                Ui.WaitFor(() => File.ReadAllText(config) != before, "the feed disabled");
                Ui.Settle();
                ChooseRow(window, north);
                window.Confirm = (_, _, _) => Task.FromResult(true);
                Ui.Run(window, Passenger.Editor.EditorActions.Undo);
                Ui.WaitFor(() => File.ReadAllText(config) == before, () => $"Undo to put the feed back ({window.Status}): {File.ReadAllText(config)}");
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Publish Again's memory of an export, a Godot game's by its folder and a Unity player's by its project, as it was asked
    /// for, the last of them the one published last; what a Unity dialog closed with alone is no export done.</summary>
    [AvaloniaFact]
    public void An_export_done_is_what_Publish_Again_does()
    {
        PublishMemory memory = new();
        GodotExportRequest game = new("/games/spin", "Web", Debug: true, "/out/spin.html");
        memory.Built(game);
        Assert.Equal((game, "/games/spin"), (memory.GodotBuiltBy("/games/spin"), memory.Last));
        UnityExportRequest player = new("/games/probe", UnityPlatforms.All[0], null, Development: false, "/out");
        memory.ExportedUnity(player);
        Assert.Null(memory.UnityBuiltBy("/games/probe"));
        memory.Built(player);
        Assert.Equal((player, "/games/probe"), (memory.UnityBuiltBy("/games/probe"), memory.Last));
    }

    /// <summary>An agent names a project by the name it is listed by, its file's or its path; one that names two is refused, each by
    /// its path.</summary>
    [Fact]
    public void An_agent_names_a_project_by_any_name_it_is_listed_by()
    {
        ProjectModel api = ProjectModel.Unevaluated(Path.Combine(folder, "App", "App.csproj")) with { Name = "App (Shop.Api)" };
        ProjectModel north = ProjectModel.Unevaluated(Path.Combine(folder, "north", "Data", "Data.csproj")) with { Apart = "north/Data" };
        ProjectModel south = ProjectModel.Unevaluated(Path.Combine(folder, "south", "Data", "Data.csproj")) with { Apart = "south/Data" };
        ProjectModel[] all = [api, north, south];
        foreach (string asked in (string[])["App", "App (Shop.Api)", "app", "App.csproj", "App/App.csproj"])
        {
            Assert.Equal(api, AgentProjects.Named(all, asked, folder));
        }
        Assert.Equal(south, AgentProjects.Named(all, south.Shown, folder));
        Assert.Contains("south", Assert.Throws<ArgumentException>(() => AgentProjects.Named(all, "Data", folder)).Message, StringComparison.Ordinal);
        Assert.Null(AgentProjects.Named(all, "Nowhere", folder));
    }

    private static ProjectModel At(MainWindow window, string place) =>
        window.ExplorerView.Tree.Rows.Where(r => r.Kind == NodeKind.Project).Select(r => r.Path!).Where(p => p.Contains($"/{place}/", StringComparison.Ordinal) || p.Contains($"\\{place.Replace('/', '\\')}\\", StringComparison.Ordinal))
            .Select(p => window.Projects.FirstOrDefault(m => m.Path == p)).Single() ?? throw new Xunit.Sdk.XunitException($"No project at {place}");

    private static ExplorerNode Row(MainWindow window, ProjectModel project) => window.ExplorerView.Tree.Rows.Single(r => r.Kind == NodeKind.Project && r.Path == project.Path);

    private static void ChooseRow(MainWindow window, ProjectModel project) => Ui.ClickRow(window, Row(window, project));

    private static string? Why(MainWindow window, string id) => window.Actions.WhyNot(id, window.Actions.Context())?.Shown;

    /// <summary>Build Selected Projects and Manage User Secrets mean the project, and their titles say so.</summary>
    private static void Means(MainWindow window, ProjectModel project)
    {
        Assert.Equal([project.Path], window.SelectedProjects());
        ActionContext here = window.Actions.Context();
        Assert.Equal(ActionTitles.BuildNamed(project.Shown).Shown, window.Actions[AppActions.BuildSelected]!.TitleWhere(here).Shown);
        Assert.Equal(ActionTitles.ManageUserSecretsNamed(project.Shown).Shown, window.Actions[AppActions.ManageUserSecrets]!.TitleWhere(here).Shown);
    }

    private static IEnumerable<string> Texts(Control view) => view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty);
}
