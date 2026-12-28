using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.App.Templates;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A database project (.sqlproj) opened by its solution, one naming each of its files and one whose SDK takes its
/// SQL in by itself (#3819), and one of the older format. Microsoft.Build.Sql is stood in for by the lines of its 2.3.0 props
/// and targets that say which files a project holds, and by a build saying lines the SDK's own said.</summary>
public sealed class DatabaseProjectTests : IDisposable
{
    private const string Props = """
        <Project>
          <PropertyGroup>
            <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
            <EnableDefaultEmbeddedResourceItems>false</EnableDefaultEmbeddedResourceItems>
            <EnableDefaultNoneItems>false</EnableDefaultNoneItems>
            <DisableImplicitFrameworkReferences>true</DisableImplicitFrameworkReferences>
            <TargetFramework>netstandard2.1</TargetFramework>
          </PropertyGroup>
          <ItemGroup>
            <Build Condition="'$(EnableDefaultSqlItems)' == 'true'" Include="**/*.sql" Exclude="$(DefaultSqlItemExcludes)" />
          </ItemGroup>
        </Project>
        """;

    private const string Targets = """
        <Project>
          <PropertyGroup>
            <EnableDefaultSqlItems Condition=" '$(EnableDefaultSqlItems)' == '' ">true</EnableDefaultSqlItems>
            <DefaultSqlItemExcludes>$(DefaultSqlItemExcludes);$(BaseOutputPath)/**;$(BaseIntermediateOutputPath)/**</DefaultSqlItemExcludes>
          </PropertyGroup>
          <ItemGroup>
            <Build Remove="@(PreDeploy)" />
            <Build Remove="@(PostDeploy)" />
            <Build Remove="@(None)" />
          </ItemGroup>
          <Target Name="Build">
            <Exec Command="cat said.txt" Condition="'$(OS)' != 'Windows_NT'" />
            <Exec Command="type said.txt" Condition="'$(OS)' == 'Windows_NT'" />
          </Target>
        </Project>
        """;

    /// <summary>As SQL Server Data Tools wrote one, its build imported from Visual Studio's folder.</summary>
    private const string Older = """
        <?xml version="1.0" encoding="utf-8"?>
        <Project DefaultTargets="Build" xmlns="http://schemas.microsoft.com/developer/msbuild/2003" ToolsVersion="4.0">
          <Import Project="$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props" Condition="Exists('$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props')" />
          <PropertyGroup>
            <Name>Older</Name>
            <DSP>Microsoft.Data.Tools.Schema.Sql.Sql130DatabaseSchemaProvider</DSP>
            <OutputType>Database</OutputType>
            <TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion>
          </PropertyGroup>
          <PropertyGroup>
            <VisualStudioVersion Condition="'$(VisualStudioVersion)' == ''">11.0</VisualStudioVersion>
          </PropertyGroup>
          <Import Project="$(MSBuildExtensionsPath)\Microsoft\VisualStudio\v$(VisualStudioVersion)\SSDT\Microsoft.Data.Tools.Schema.SqlTasks.targets" />
          <ItemGroup>
            <Folder Include="dbo" />
          </ItemGroup>
          <ItemGroup>
            <Build Include="dbo\Order.sql" />
          </ItemGroup>
        </Project>
        """;

    private const string Scripts = """
            <PreDeploy Include="Scripts\Before.sql" />
            <PostDeploy Include="Scripts\After.sql" />
            <RefactorLog Include="Shop.refactorlog" />
        """;

    private const string Naming = $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <EnableDefaultSqlItems>false</EnableDefaultSqlItems>
          </PropertyGroup>
          <ItemGroup>
            <Folder Include="Tables" />
            <Folder Include="Stored Procedures" />
          </ItemGroup>
          <ItemGroup>
            <Build Include="Tables\Order.sql" />
            <Build Include="Stored Procedures\GetOrder.sql" />
          </ItemGroup>
          <ItemGroup>
        {Scripts}
          </ItemGroup>
        </Project>

        """;

    private const string Taking = $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <ItemGroup>
        {Scripts}
          </ItemGroup>
        </Project>

        """;

    private readonly string folder = PathNames.Canonical(TestFolders.Create("sqlproj-"));

    public DatabaseProjectTests() => Trash.Folder = TestFolders.Create("trash-");

    public void Dispose() => Trash.Folder = null;

    [AvaloniaFact]
    public void A_database_project_shows_its_files_keeps_naming_them_and_lists_its_builds_errors_at_their_place()
    {
        TestFolders.Write(folder, "Directory.Build.props", Props);
        TestFolders.Write(folder, "Directory.Build.targets", Targets);
        foreach ((string name, string text) in (ReadOnlySpan<(string, string)>)[("Naming", Naming), ("Taking", Taking)])
        {
            TestFolders.Write(folder, $"{name}/{name}.sqlproj", text);
            TestFolders.Write(folder, $"{name}/Tables/Order.sql", "CREATE TABLE [dbo].[Order] (\n    [Id] INT NOT NULL\n);\n");
            TestFolders.Write(folder, $"{name}/Stored Procedures/GetOrder.sql", "CREATE PROCEDURE [dbo].[GetOrder] AS\n    SELECT [Id] FROM [dbo].[Order];\n");
            TestFolders.Write(folder, $"{name}/Scripts/Before.sql", "PRINT 'before';\n");
            TestFolders.Write(folder, $"{name}/Scripts/After.sql", "PRINT 'after';\n");
            TestFolders.Write(folder, $"{name}/Shop.refactorlog", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Operations Version=\"1.0\" />\n");
            string table = Path.Combine(folder, name, "Tables", "Order.sql");
            string procedure = Path.Combine(folder, name, "Stored Procedures", "GetOrder.sql");
            TestFolders.Write(folder, $"{name}/said.txt", $"{table}(2,31): Build error SQL46010: Incorrect syntax near 'KEEY'.\n"
                + $"{procedure}(3,22): Build warning SQL71502: Procedure: [dbo].[GetOrder] has an unresolved reference to object [dbo].[NoTable].\n"
                + $"{procedure}(2,12): StaticCodeAnalysis warning SR0001: Microsoft.Rules.Data : The shape of the result set produced by a SELECT * statement will change if the underlying table or view structure changes.\n");
        }
        TestFolders.Write(folder, "Older/Older.sqlproj", Older);
        TestFolders.Write(folder, "Older/dbo/Order.sql", "CREATE TABLE [dbo].[Order] ([Id] INT);\n");
        File.WriteAllText(Path.Combine(folder, "Shop.sln"), Solution);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        string[] names = ["Naming", "Taking"];
        Ui.WaitFor(() => names.All(n => Holds(window, n, "Tables/Order.sql")), () => $"MSBuild to evaluate both: {window.Status}, "
            + string.Join("; ", window.Projects.Select(p => $"{p.Name} {p.Problem} [{string.Join(", ", p.HeldItems.Select(i => $"{i.Type} {i.Path}"))}]")));
        foreach (string name in names)
        {
            Flow.Step($"{name} is shown as a database project of no framework", () => Is_shown_as_a_database_project(window, name));
            Flow.Step($"{name} lists its SQL, its scripts and its refactor log in the Solution view", () => Lists_each_of_its_files(window, name));
            Flow.Step($"{name}'s items follow a file made, copied in, renamed, moved and deleted, each one step of Undo", () => Items_follow_its_files(window, name));
            Flow.Step($"{name}'s build says SQL's error and warning in Problems at their place", () => Problems_lists_what_its_build_said(window, name));
        }
        Flow.Step("Add offers an SQL file, and no kind of C#'s, and what it makes is built", () => Add_offers_an_SQL_file_and_no_kind_of_C_sharps(window));
        Flow.Step("one of the older format shows its files and says why nothing here builds it", () => The_older_format_shows_its_files_and_says_why_it_is_not_built(window));
        window.Close();
        Flow.Step("opened by its own file it is its project's window", () =>
        {
            MainWindow alone = Ui.OpenFolder(At("Taking/Taking.sqlproj"), languageServer: false);
            Assert.Equal(At("Taking/Taking.sqlproj"), alone.WorkspaceModel?.ProjectFile);
            Ui.WaitFor(() => Holds(alone, "Taking", "Tables/Order.sql"), () => $"MSBuild to evaluate Taking opened alone: {alone.Status}");
            alone.Close();
        });
    }

    private void Add_offers_an_SQL_file_and_no_kind_of_C_sharps(MainWindow window)
    {
        string project = At("Naming/Naming.sqlproj");
        string before = File.ReadAllText(project);
        ExplorerNode tables = Row(window, "Naming/Tables");
        Ui.RightClick(Ui.Row(window.ExplorerView, tables));
        MenuItem add = window.ExplorerView.OpenMenu!.Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Add");
        string?[] offered = [.. add.Items.OfType<MenuItem>().Select(i => i.Header as string)];
        window.ExplorerView.OpenMenu.Close();
        Ui.Settle();
        string sql = WindowWords.KindInMenu(TemplateWords.SqlFileTitle).Shown;
        Assert.True(offered.Contains(sql), $"Add offers no SQL file in a database project, but [{string.Join(", ", offered)}]");
        Assert.Empty(OwnTemplates.Types.Select(t => WindowWords.KindInMenu(t.Titled).Shown).Intersect(offered));
        Ui.ChooseFromRowMenu(window, tables, "Add", sql);
        window.KeyTextInput("Stock");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => Holds(window, "Naming", "Tables/Stock.sql"), () => $"Naming to hold the SQL file made: {window.Status}\n{File.ReadAllText(project)}");
        Assert.Contains("<Build Include=\"Tables\\Stock.sql\" />", File.ReadAllText(project), StringComparison.Ordinal);
        Ui.ClickRow(window, Row(window, "Naming/Naming.sqlproj"));
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(project) == before && !File.Exists(At("Naming/Tables/Stock.sql")), () => $"one Undo to take the SQL file back: {window.Status}");
    }

    private void The_older_format_shows_its_files_and_says_why_it_is_not_built(MainWindow window)
    {
        Words why = ProjectWords.DataToolsUnbuilt("Older");
        ExplorerNode row = Row(window, "Older/Older.sqlproj");
        Assert.True(row is { ProjectKind: ProjectKind.Database, Detail: null } && row.Tip?.English == why.English, $"Older is shown as {row.ProjectKind}, '{row.Detail?.English}' beside it, its tip '{row.Tip?.English}'");
        Assert.Equal(NodeKind.File, Row(window, "Older/dbo/Order.sql").Kind);
        Problem told = Assert.Single(window.BottomPanel.Problems.ToolsetProblems, p => p.Project == "Older");
        Assert.Equal((ProblemSeverity.Error, why.English), (told.Severity, told.Message));
        BuildOutcome unbuilt = Ui.Await(window.Builds.BuildTestsAsync([At("Older/Older.sqlproj")], TestContext.Current.CancellationToken), "the older project's build", TimeSpan.FromMinutes(2));
        Assert.Equal([why.English], unbuilt.Problems.Select(p => p.Message));
    }

    private void Is_shown_as_a_database_project(MainWindow window, string name)
    {
        ExplorerNode row = Row(window, $"{name}/{name}.sqlproj");
        Assert.True(row is { ProjectKind: ProjectKind.Database, Detail: null }, $"{name} is shown as {row.ProjectKind}, with '{row.Detail?.English}' beside its name");
        Assert.DoesNotContain(window.ExplorerView.Tree.Rows, r => r.Kind == NodeKind.Framework);
    }

    private void Lists_each_of_its_files(MainWindow window, string name)
    {
        foreach (string file in (ReadOnlySpan<string>)["Tables/Order.sql", "Stored Procedures/GetOrder.sql", "Scripts/Before.sql", "Scripts/After.sql", "Shop.refactorlog"])
        {
            Assert.True(Row(window, $"{name}/{file}").Kind == NodeKind.File, $"The Solution view shows no file {file} in {name}");
        }
    }

    private void Items_follow_its_files(MainWindow window, string name)
    {
        string project = At($"{name}/{name}.sqlproj");
        string before = File.ReadAllText(project);
        string tables = At($"{name}/Tables");
        string loose = PathNames.Canonical(TestFolders.Write(folder, "Loose.sql", "CREATE VIEW [dbo].[Loose] AS SELECT 1 AS [One];\n"));
        const string order = "<Build Include=\"Tables\\Order.sql\" />";
        const string got = "<Build Include=\"Stored Procedures\\GetOrder.sql\" />";
        const string after = "<PostDeploy Include=\"Scripts\\After.sql\" />";
        // The one naming its files has each change written; the one taking them in only what names a script.
        bool names = name == "Naming";
        foreach ((string what, Action change, string came, string? went, string written) in (IEnumerable<(string, Action, string, string?, string)>)[
            ("New File", () => Assert.Null(window.CreateFile(tables, "Line.sql", "CREATE TABLE [dbo].[Line] ([Id] INT);\n")), "Tables/Line.sql", null,
                names ? before.Replace(got, got + "\n    <Build Include=\"Tables\\Line.sql\" />", StringComparison.Ordinal) : before),
            ("a copy put in", () => Assert.Single(Ui.Await(window.PutAsync([loose], tables, copy: true), "the copy")), "Tables/Loose.sql", null,
                names ? before.Replace(got, got + "\n    <Build Include=\"Tables\\Loose.sql\" />", StringComparison.Ordinal) : before),
            ("a rename", () => Assert.Null(Ui.Await(window.RenameAsync(At($"{name}/Tables/Order.sql"), "Orders.sql"), "the rename")), "Tables/Orders.sql", "Tables/Order.sql",
                names ? before.Replace(order, "<Build Include=\"Tables\\Orders.sql\" />", StringComparison.Ordinal) : before),
            ("a script's rename", () => Assert.Null(Ui.Await(window.RenameAsync(At($"{name}/Scripts/After.sql"), "Seed.sql"), "the script's rename")), "Scripts/Seed.sql", "Scripts/After.sql",
                before.Replace(after, "<PostDeploy Include=\"Scripts\\Seed.sql\" />", StringComparison.Ordinal)),
            ("a move", () => Assert.Single(Ui.Await(window.PutAsync([At($"{name}/Tables/Order.sql")], At($"{name}/Stored Procedures"), copy: false), "the move")),
                "Stored Procedures/Order.sql", "Tables/Order.sql",
                names ? before.Replace(order, "<Build Include=\"Stored Procedures\\Order.sql\" />", StringComparison.Ordinal) : before),
            ("a delete", () => Assert.True(Ui.Await(window.DeleteAsync(At($"{name}/Tables/Order.sql")), "the delete"), window.Status), "Scripts/After.sql", "Tables/Order.sql",
                names ? before.Replace("    " + order + "\n", string.Empty, StringComparison.Ordinal) : before),
            ("a script's delete", () => Assert.True(Ui.Await(window.DeleteAsync(At($"{name}/Scripts/After.sql")), "the script's delete"), window.Status), "Tables/Order.sql", "Scripts/After.sql",
                before.Replace("    " + after + "\n", string.Empty, StringComparison.Ordinal))])
        {
            // New File is a step of Undo only where a project's file changes with it, as in a project of any kind.
            if (!names && what == "New File")
            {
                continue;
            }
            change();
            string State() => $"{window.Status}\n{File.ReadAllText(project)}";
            Ui.WaitFor(() => Holds(window, name, came) && (went is null || !Holds(window, name, went)), () => $"{name} to hold its files as {what} left them: {State()}");
            Assert.True(File.ReadAllText(project) == written, $"After {what}, {name}.sqlproj is not as it should be: {State()}");
            Assert.Equal(NodeKind.File, Row(window, $"{name}/{came}").Kind);

            Ui.ClickRow(window, Row(window, $"{name}/{name}.sqlproj"));
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => File.ReadAllText(project) == before && Holds(window, name, "Tables/Order.sql") && Holds(window, name, "Scripts/After.sql")
                && (went is null || !Holds(window, name, came) || what.EndsWith("delete", StringComparison.Ordinal)), () => $"one Undo to take back {what} and its item: {State()}");
            Assert.True(went is null ? !File.Exists(At($"{name}/{came}")) : File.Exists(At($"{name}/{went}")), $"One Undo of {what} left its file as it was: {State()}");
        }
    }

    private void Problems_lists_what_its_build_said(MainWindow window, string name)
    {
        Ui.ClickRow(window, Row(window, $"{name}/{name}.sqlproj"));
        Ui.Run(window, AppActions.Build);
        string table = At($"{name}/Tables/Order.sql");
        string procedure = At($"{name}/Stored Procedures/GetOrder.sql");
        Ui.WaitFor(() => !window.IsBuilding && Said("SQL46010") is not null, () => $"{name}'s build to end and its error to be listed: {window.Status}, "
            + string.Join("; ", window.BottomPanel.Problems.Problems.Select(p => $"{p.Code} {p.Path}")), TimeSpan.FromMinutes(2));
        Assert.Equal((ProblemSeverity.Error, table, new TextPosition(1, 30)), Said("SQL46010"));
        Assert.Equal((ProblemSeverity.Warning, procedure, new TextPosition(2, 21)), Said("SQL71502"));
        Assert.Equal((ProblemSeverity.Warning, procedure, new TextPosition(1, 11)), Said("SR0001"));

        // The whole solution is built, so another project's are there too.
        (ProblemSeverity, string, TextPosition)? Said(string code) => window.BottomPanel.Problems.Problems.Where(p => p.Code == code && p.Path is not null)
            .Select(p => ((ProblemSeverity, string, TextPosition)?)(p.Severity, PathNames.Canonical(p.Path!), p.Position)).FirstOrDefault(p => PathNames.IsUnder(p!.Value.Item2, At(name)));
    }

    private string At(string name) => PathNames.Canonical(Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar)));

    private bool Holds(MainWindow window, string project, string file) =>
        window.Projects.Any(p => p.Name == project && p.HeldItems.Any(i => i.Type != MSBuildNames.Folder && PathNames.Same(i.Path, At($"{project}/{file}"))));

    private ExplorerNode Row(MainWindow window, string name)
    {
        string path = At(name);
        Ui.WaitFor(() =>
        {
            window.ExplorerView.Reveal(path);
            return window.ExplorerView.Tree.Rows.Any(r => r.Path == path);
        }, $"the Solution view to show {name}");
        return window.ExplorerView.Tree.Rows.First(r => r.Path == path);
    }

    /// <summary>The solution as dotnet sln and Visual Studio write one: a database project by its own type.</summary>
    private static string Solution => "Microsoft Visual Studio Solution File, Format Version 12.00\n# Visual Studio Version 17\n"
        + Listed("Naming", First) + Listed("Taking", Second) + Listed("Older", Third)
        + "Global\n\tGlobalSection(SolutionConfigurationPlatforms) = preSolution\n\t\tDebug|Any CPU = Debug|Any CPU\n\t\tRelease|Any CPU = Release|Any CPU\n\tEndGlobalSection\n"
        + "\tGlobalSection(ProjectConfigurationPlatforms) = postSolution\n" + Configured(First) + Configured(Second) + Configured(Third) + "\tEndGlobalSection\nEndGlobal\n";

    private const string First = "{6B1F2C0E-5D0B-4C55-9C0C-0A8B6E0C1A01}";
    private const string Second = "{6B1F2C0E-5D0B-4C55-9C0C-0A8B6E0C1A02}";
    private const string Third = "{6B1F2C0E-5D0B-4C55-9C0C-0A8B6E0C1A03}";

    private static string Listed(string name, string id) =>
        $"Project(\"{{42EA0DBD-9CF1-443E-919E-BE9C484E4577}}\") = \"{name}\", \"{name}\\{name}.sqlproj\", \"{id}\"\nEndProject\n";

    private static string Configured(string id) => string.Concat(((string[])["Debug", "Release"]).Select(c =>
        $"\t\t{id}.{c}|Any CPU.ActiveCfg = {c}|Any CPU\n\t\t{id}.{c}|Any CPU.Build.0 = {c}|Any CPU\n"));
}
