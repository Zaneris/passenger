using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Database projects on Microsoft.Build.Sql itself, which DatabaseProjectTests stands in for (#3819): what it takes
/// in where the project names each file and where it doesn't, the .dacpac each build makes, and where its errors and
/// warnings are in Problems; and one of the format from before it, which Passenger's own files build with that SDK's targets
/// into the same .dacpac, with no Visual Studio. The SDK asks nuget.org for a newer version and sends telemetry unless told not to, so it is.</summary>
public sealed class DatabaseSdkTests
{
    private static string Version => AvaloniaApp.Metadata("MicrosoftBuildSqlVersion");

    private readonly string folder = PathNames.Canonical(TestFolders.Create("sqlsdk-"));

    [AvaloniaFact]
    public void A_database_project_on_its_real_sdk_is_read_built_and_its_problems_placed()
    {
        Assert.SkipUnless(Directory.Exists(Path.Combine(TestRun.Packages, "microsoft.build.sql", Version)), $"Microsoft.Build.Sql {Version} is not in the package cache, where the tests' restore puts it");
        string own = File.ReadAllText(Path.Combine(NetFrameworkBuilds.Folder, "extensions", "Microsoft", "VisualStudio", "v0", "SSDT", "Microsoft.Data.Tools.Schema.SqlTasks.targets"));
        Assert.True(own.Contains($">{Version}</PassengerBroughtVersion>", StringComparison.Ordinal), $"Passenger builds an older database project with another version than {Version}, which this test holds it to");
        TestFolders.Write(folder, "Directory.Build.props", """
            <Project>
              <PropertyGroup>
                <SkipCheckForNewSDKVersion>true</SkipCheckForNewSDKVersion>
                <DacFxTelemetryEnabled>false</DacFxTelemetryEnabled>
                <DSP>Microsoft.Data.Tools.Schema.Sql.Sql160DatabaseSchemaProvider</DSP>
              </PropertyGroup>
            </Project>
            """);
        Written("Naming", $"""
            <Project DefaultTargets="Build">
              <Sdk Name="Microsoft.Build.Sql" Version="{Version}" />
              <PropertyGroup>
                <EnableDefaultSqlItems>false</EnableDefaultSqlItems>
              </PropertyGroup>
              <ItemGroup>
                <Build Include="Tables\Order.sql" />
                <Build Include="Tables\GetOrder.sql" />
                <PreDeploy Include="Scripts\Before.sql" />
                <PostDeploy Include="Scripts\After.sql" />
                <RefactorLog Include="Naming.refactorlog" />
              </ItemGroup>
            </Project>
            """, "SELECT [Id] FROM [dbo].[Order];");
        Written("Taking", $"""
            <Project Sdk="Microsoft.Build.Sql/{Version}">
              <PropertyGroup>
                <RunSqlCodeAnalysis>true</RunSqlCodeAnalysis>
              </PropertyGroup>
              <ItemGroup>
                <PreDeploy Include="Scripts\Before.sql" />
                <PostDeploy Include="Scripts\After.sql" />
                <RefactorLog Include="Taking.refactorlog" />
              </ItemGroup>
            </Project>
            """, "SELECT * FROM [dbo].[Order];\n    SELECT [Id] FROM [dbo].[NoTable];");
        Written("Broken", $"""<Project Sdk="Microsoft.Build.Sql/{Version}" />""", "SELECT [Id] FROM [dbo].[Order];");
        TestFolders.Write(folder, "Broken/Tables/Lines.sql", "CREATE VIEW [dbo].[Lines] AS\n    SELECT [Id] FROM [dbo].[NoTable];\n");
        Written("Older", OlderFormat("""
            <Build Include="Tables\Order.sql" />
                <Build Include="Tables\GetOrder.sql" />
                <PreDeploy Include="Scripts\Before.sql" />
                <PostDeploy Include="Scripts\After.sql" />
                <RefactorLog Include="Older.refactorlog" />
            """), "SELECT [Id] FROM [dbo].[Order];");
        TestFolders.Write(folder, "Referring/Referring.sqlproj", OlderFormat("""
            <Build Include="Both.sql" />
                <ProjectReference Include="..\Older\Older.sqlproj">
                  <DatabaseVariableLiteralValue>Older</DatabaseVariableLiteralValue>
                </ProjectReference>
            """));
        TestFolders.Write(folder, "Referring/Both.sql", "CREATE VIEW [dbo].[Both] AS\n    SELECT [Id] FROM [Older].[dbo].[Order];\n");
        TestFolders.Write(folder, "Coded/Coded.sqlproj", OlderFormat("""<Compile Include="Code.cs" />"""));
        TestFolders.Write(folder, "Coded/Code.cs", "public class Code { }\n");
        TestFolders.Write(folder, "System/System.sqlproj", OlderFormat("""<ArtifactReference Include="$(DacPacRootPath)\Extensions\Microsoft\SQLDB\Extensions\SqlServer\130\SqlSchemas\master.dacpac" />"""));
        File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution>\n" + string.Concat(((string[])["Naming", "Taking", "Broken", "Older", "Referring", "Coded", "System"]).Select(n => $"  <Project Path=\"{n}/{n}.sqlproj\" />\n")) + "</Solution>\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            foreach (string name in (string[])["Naming", "Taking"])
            {
                Flow.Step($"{name} holds its SQL, its scripts and its refactor log, and nothing else", () =>
                {
                    Ui.WaitFor(() => window.Projects.Single(p => p.Name == name) is { IsEvaluated: true } or { Problem: not null }, $"MSBuild to evaluate {name}", TimeSpan.FromMinutes(2));
                    ProjectModel project = window.Projects.Single(p => p.Name == name);
                    Assert.True(project.Problem is null, $"{name} did not load: {project.Problem}");
                    Assert.Equal(ProjectKind.Database, ProjectKinds.Of(project));
                    Assert.Equal([$"{MSBuildNames.Build} Tables/GetOrder.sql", $"{MSBuildNames.Build} Tables/Order.sql", $"{MSBuildNames.PostDeploy} Scripts/After.sql", $"{MSBuildNames.PreDeploy} Scripts/Before.sql",
                        $"{MSBuildNames.RefactorLog} {name}.refactorlog"], project.HeldItems.Select(i => $"{i.Type} {PathNames.Relative(i.Path, project.Folder)}").Order(StringComparer.Ordinal));
                });
                Flow.Step($"{name}'s build makes its .dacpac", () =>
                {
                    BuildOutcome built = Built(window, name);
                    Assert.True(built.Succeeded && File.Exists(Path.Combine(folder, name, "bin", "Debug", name + ".dacpac")), $"{name} was not built: {built.Message.English}\n{string.Join('\n', built.Output)}");
                    Assert.Equal(name == "Naming" ? [] : ["SQL71502 (3,12)", "SQL71502 (3,22)", "SR0001 (2,12)"], Placed(built, $"{name}/Tables/GetOrder.sql"));
                });
            }
            Flow.Step("a reference to a table that isn't there is an error at its place", () =>
            {
                BuildOutcome broken = Built(window, "Broken");
                Assert.False(broken.Succeeded, "A view of a table that isn't there was built");
                Assert.True(Placed(broken, "Broken/Tables/Lines.sql").Contains("SQL71501 (2,22)"), $"The error is not at the table's name: {string.Join('\n', broken.Output)}");
            });
            Flow.Step("the older format's project is built with the one it references, into what the SDK's own is built into", () =>
            {
                Assert.All(window.Projects.Where(p => p.Name is "Older" or "Referring"), p => Assert.Null(p.DataToolsUnbuilt));
                BuildOutcome built = Built(window, "Referring");
                Assert.True(built.Succeeded && File.Exists(Path.Combine(folder, "Referring", "bin", "Debug", "Referring.dacpac")), $"The older format was not built: {built.Message.English}\n{string.Join('\n', built.Output)}");
                Assert.Empty(built.Problems);
                foreach (string part in (string[])["model.xml", "predeploy.sql", "postdeploy.sql", "refactor.xml"])
                {
                    Assert.True(Part("Older", part) == Part("Naming", part), $"The older format's .dacpac holds another {part} than the SDK's:\n{Part("Older", part)}\n\n{Part("Naming", part)}");
                }
            });
            Flow.Step("the older format's project built by a solution is given no assembly of .NET Framework to miss", () =>
            {
                string older = TestFolders.Write(folder, "Alone/Alone.slnx", "<Solution>\n  <Project Path=\"../Older/Older.sqlproj\">\n    <Build />\n  </Project>\n</Solution>\n");
                string made = Path.Combine(folder, "Older", "bin", "Debug", "Older.dacpac");
                File.Delete(made);
                // MSBuild warns of a missing assembly only where somebody hears its ordinary messages, as a solution's worker nodes do.
                ChildResult whole = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", older, "-t:Rebuild", "-v:n"], folder), limit: Restore.Limit)), "the build of a solution of it");
                Assert.True(whole.Succeeded && File.Exists(made) && !whole.Output.Contains("MSB3245", StringComparison.Ordinal), whole.Output);
            });
            Flow.Step("a project added to a solution is built with it", () =>
            {
                string added = TestFolders.Write(folder, "Added/Added.sqlproj", $"""<Project Sdk="Microsoft.Build.Sql/{Version}" />""");
                TestFolders.Write(folder, "Added/Place.sql", "CREATE TABLE [dbo].[Place] (\n    [Id] INT NOT NULL PRIMARY KEY\n);\n");
                window.PickFiles = (_, _, _) => Task.FromResult<IReadOnlyList<string>>([added]);
                Ui.Await(window.AddExistingProjectsAsync(null), "the project to be added to the solution", TimeSpan.FromMinutes(1));
                Ui.WaitFor(() => window.Projects.Any(p => p.Name == "Added" && p.IsEvaluated), "the project added to be read", TimeSpan.FromMinutes(2));
                BuildOutcome whole = Ui.Await(window.BuildAsync(), "the solution's build", TimeSpan.FromMinutes(4));
                Assert.True(File.Exists(Path.Combine(folder, "Added", "bin", "Debug", "Added.dacpac")),
                    $"The solution's build, which ended with \"{whole.Message.English}\", left the project just added out:\n{File.ReadAllText(Path.Combine(folder, "Shop.slnx"))}\n{string.Join('\n', whole.Output)}");
            });
            Flow.Step("one a solution already leaves out is said to be, at its entry, whose fix has it built", () =>
            {
                string solution = Path.Combine(folder, "Shop.slnx"), made = Path.Combine(folder, "Naming", "bin", "Debug", "Naming.dacpac");
                Problem? Row(string project) => window.BottomPanel.Problems.ToolsetProblems.SingleOrDefault(p => p.Project == project && p.Path is { } at && PathNames.Same(at, PathNames.Canonical(solution)));
                Assert.Null(Row("Added"));
                Problem row = Row("Naming") ?? throw new InvalidOperationException("Nothing in Problems says that the solution's build leaves Naming out");
                Assert.True(row is { Severity: ProblemSeverity.Warning, Fixable: true } && File.ReadAllLines(solution)[row.Position.Line].Contains("Naming.sqlproj", StringComparison.Ordinal), $"The row is not at Naming's entry: {row}");
                PassengerTools agent = new(window);
                string fix = WindowWords.BuildWithSolution("Naming").English;
                IReadOnlyList<string> offered = Ui.Await(agent.CodeActions("Shop.slnx", row.Position.Line + 1, row.Position.Column + 1), "the fixes at the entry");
                Assert.True(offered.Any(o => o.StartsWith(fix, StringComparison.Ordinal)), $"The entry's fixes are [{string.Join("; ", offered)}]");
                Ui.Await(agent.ApplyCodeAction("Shop.slnx", row.Position.Line + 1, row.Position.Column + 1, fix), "the fix made");
                Ui.WaitFor(() => Row("Naming") is null, "the row to go once the solution says that Naming is built");
                Assert.NotNull(Row("Taking"));
                File.Delete(made);
                BuildOutcome whole = Ui.Await(window.BuildAsync(), "the solution's build", TimeSpan.FromMinutes(4));
                Assert.True(whole.Succeeded && File.Exists(made), $"The solution's build left Naming out still: {whole.Message.English}\n{string.Join('\n', whole.Output)}");
            });
            Flow.Step("code for SQL Server and its own master database, which the SDK can't build, are said rather than left out", () =>
            {
                Assert.Equal(["PNF0018"], Built(window, "Coded").Problems.Select(p => p.Code));
                Assert.Equal(["PNF0019"], Built(window, "System").Problems.Select(p => p.Code));
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A database project as SQL Server Data Tools wrote one, its build imported from Visual Studio's folder.</summary>
    private static string OlderFormat(string items) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <Project DefaultTargets="Build" xmlns="http://schemas.microsoft.com/developer/msbuild/2003" ToolsVersion="4.0">
          <Import Project="$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props" Condition="Exists('$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props')" />
          <PropertyGroup>
            <Configuration Condition=" '$(Configuration)' == '' ">Debug</Configuration>
            <Platform Condition=" '$(Platform)' == '' ">AnyCPU</Platform>
            <OutputType>Database</OutputType>
            <TargetFrameworkVersion>v4.7.2</TargetFrameworkVersion>
            <TargetLanguage>CS</TargetLanguage>
            <OutputPath>bin\$(Configuration)\</OutputPath>
            <VisualStudioVersion Condition="'$(VisualStudioVersion)' == ''">11.0</VisualStudioVersion>
            <SSDTExists Condition="Exists('$(MSBuildExtensionsPath)\Microsoft\VisualStudio\v$(VisualStudioVersion)\SSDT\Microsoft.Data.Tools.Schema.SqlTasks.targets')">True</SSDTExists>
            <VisualStudioVersion Condition="'$(SSDTExists)' == ''">11.0</VisualStudioVersion>
          </PropertyGroup>
          <Import Condition="'$(SQLDBExtensionsRefPath)' != ''" Project="$(SQLDBExtensionsRefPath)\Microsoft.Data.Tools.Schema.SqlTasks.targets" />
          <Import Condition="'$(SQLDBExtensionsRefPath)' == ''" Project="$(MSBuildExtensionsPath)\Microsoft\VisualStudio\v$(VisualStudioVersion)\SSDT\Microsoft.Data.Tools.Schema.SqlTasks.targets" />
          <ItemGroup>
            {items}
          </ItemGroup>
        </Project>
        """;

    /// <summary>A part of the .dacpac a project's build made, its text.</summary>
    private string Part(string name, string part)
    {
        using System.IO.Compression.ZipArchive made = System.IO.Compression.ZipFile.OpenRead(Path.Combine(folder, name, "bin", "Debug", name + ".dacpac"));
        using StreamReader read = new((made.GetEntry(part) ?? throw new InvalidOperationException($"{name}.dacpac holds no {part}")).Open());
        return read.ReadToEnd();
    }

    private void Written(string name, string project, string statements)
    {
        TestFolders.Write(folder, $"{name}/{name}.sqlproj", project + "\n");
        TestFolders.Write(folder, $"{name}/Tables/Order.sql", "CREATE TABLE [dbo].[Order] (\n    [Id] INT NOT NULL PRIMARY KEY\n);\n");
        TestFolders.Write(folder, $"{name}/Tables/GetOrder.sql", $"CREATE PROCEDURE [dbo].[GetOrder] AS\n    {statements}\n");
        TestFolders.Write(folder, $"{name}/README.md", "# Notes\n");
        if (name == "Broken")
        {
            return;
        }
        TestFolders.Write(folder, $"{name}/Scripts/Before.sql", "PRINT 'before';\n");
        TestFolders.Write(folder, $"{name}/Scripts/After.sql", "PRINT 'after';\n");
        TestFolders.Write(folder, $"{name}/{name}.refactorlog", "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Operations Version=\"1.0\" xmlns=\"http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02\" />\n");
    }

    private BuildOutcome Built(MainWindow window, string name) =>
        Ui.Await(window.Builds.BuildTestsAsync([Path.Combine(folder, name, name + ".sqlproj")], TestContext.Current.CancellationToken), $"{name}'s build", TimeSpan.FromMinutes(4));

    /// <summary>A build's problems in a file, each its code and its place as the build counts it, in order.</summary>
    private IEnumerable<string> Placed(BuildOutcome built, string file) => built.Problems
        .Where(p => p.Path is { } path && PathNames.Same(PathNames.Canonical(path), PathNames.Canonical(Path.Combine(folder, file)))).Select(p => $"{p.Code} ({p.Position.Line + 1},{p.Position.Column + 1})").Distinct().Order(StringComparer.Ordinal);
}
