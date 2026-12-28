using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Database projects on Microsoft.Build.Sql itself, which DatabaseProjectTests stands in for (#3819): what it takes
/// in where the project names each file and where it doesn't, the .dacpac each build makes, and where its errors and
/// warnings are in Problems. It asks nuget.org for a newer version and sends telemetry unless told not to, so it is.</summary>
public sealed class DatabaseSdkTests
{
    private static string Version => AvaloniaApp.Metadata("MicrosoftBuildSqlVersion");

    private readonly string folder = PathNames.Canonical(TestFolders.Create("sqlsdk-"));

    [AvaloniaFact]
    public void A_database_project_on_its_real_sdk_is_read_built_and_its_problems_placed()
    {
        Assert.SkipUnless(Directory.Exists(Path.Combine(TestRun.Packages, "microsoft.build.sql", Version)), $"Microsoft.Build.Sql {Version} is not in the package cache, where the tests' restore puts it");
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
        File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution>\n" + string.Concat(((string[])["Naming", "Taking", "Broken"]).Select(n => $"  <Project Path=\"{n}/{n}.sqlproj\" />\n")) + "</Solution>\n");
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
        }
        finally
        {
            window.Close();
        }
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
