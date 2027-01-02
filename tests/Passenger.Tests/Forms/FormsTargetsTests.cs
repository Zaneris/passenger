using System.Text.Json;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Forms;

/// <summary>What the build of a Windows Forms app that runs off Windows brings beside it (Passenger.WindowsForms' own targets), asked of MSBuild with nothing compiled: the
/// app's packages are named as the SDK names them once it has found them.</summary>
[Collection(Beside.Name)]
public sealed class FormsTargetsTests
{
    private const string SqlServer = "Passenger.WindowsForms.SqlServer";

    /// <summary>What stands in for SQL Server goes with an app that has a client of it, with SQLite's library for the systems the build is for, unless the app has its own.</summary>
    [Theory]
    [InlineData("System.Data.SqlClient", "", "", new[] { "runtimes/linux-arm64/native/libe_sqlite3.so", "runtimes/linux-x64/native/libe_sqlite3.so", "runtimes/osx-arm64/native/libe_sqlite3.dylib", "runtimes/osx-x64/native/libe_sqlite3.dylib" })]
    [InlineData("Microsoft.Data.SqlClient", "linux-arm64", "", new[] { "libe_sqlite3.so" })]
    [InlineData("System.Data.SqlClient", "", "libe_sqlite3", new string[0])]
    [InlineData("Another.Client", "", "", new string[0])]
    public async Task An_app_with_a_client_of_sql_server_has_what_stands_in_for_it(string client, string system, string own, string[] beside)
    {
        string folder = PathNames.Canonical(TestFolders.Create("forms-targets-")), sqlite = Path.Combine(folder, "sqlite"), project = Path.Combine(folder, "App.proj"), helpers = Path.Combine(folder, SqlServer + ".dll");
        File.WriteAllText(helpers, string.Empty);
        File.WriteAllText(project, $"""
            <Project>
              <PropertyGroup>
                <PassengerFormsOffWindows>true</PassengerFormsOffWindows>
                <IntermediateOutputPath>obj/</IntermediateOutputPath>
                <RuntimeIdentifier>{system}</RuntimeIdentifier>
                <PassengerFormsSqlServer>{helpers}</PassengerFormsSqlServer>
                <PassengerFormsSqlite>{sqlite}/</PassengerFormsSqlite>
              </PropertyGroup>
              <Import Project="{Path.Combine(Debuggees.Root, "src", "Passenger.WindowsForms", "build", "Passenger.WindowsForms.targets")}" />
              <Target Name="ResolvePackageAssets">
                <ItemGroup>
                  <ResolvedCompileFileDefinitions Include="packages/ref/{client}.dll;packages/ref/Other.dll" />
                  <RuntimeTargetsCopyLocalItems Include="packages/runtimes/osx-arm64/native/{own}.dylib" Condition="'{own}' != ''" />
                </ItemGroup>
              </Target>
              <Target Name="ResolveAssemblyReferences" DependsOnTargets="ResolvePackageAssets" />
            </Project>
            """);
        ChildResult asked = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["msbuild", project, "-nologo", "-t:ResolveAssemblyReferences", "-getItem:None", "-getItem:Reference"], folder), cancel: TestContext.Current.CancellationToken);
        Assert.True(asked.ExitCode == 0, asked.Output + asked.Error);
        using JsonDocument told = JsonDocument.Parse(asked.Output);
        const string Place = "Passenger.WindowsForms/sql/";
        // The server itself lies there too, with its parser, wherever there is a client of it; an app's own folder has none of either.
        Assert.Equal(beside.Concat(client == "Another.Client" ? [] : [SqlServer + ".dll", "Microsoft.SqlServer.TransactSql.ScriptDom.dll"]).Select(each => Place + each).Order(StringComparer.Ordinal), Of("None", "Link").Order(StringComparer.Ordinal));
        Assert.DoesNotContain(SqlServer, Of("Reference", "Identity"));
        Assert.All(told.RootElement.GetProperty("Items").GetProperty("None").EnumerateArray(), item => Assert.Equal("PreserveNewest", item.GetProperty("CopyToPublishDirectory").GetString()));

        IEnumerable<string> Of(string kind, string metadata) => told.RootElement.GetProperty("Items").GetProperty(kind).EnumerateArray().Select(item => item.GetProperty(metadata).GetString()!);
    }

    /// <summary>An app's build takes the scripts of its repository beside it, and its publish only the one its project names.</summary>
    [Fact]
    public async Task Scripts_go_with_a_build_and_with_a_publish_only_as_the_project_says()
    {
        const string Beside = "Passenger.WindowsForms.SqlServer.scripts", Left = "Passenger.WindowsForms.SqlServer.left";
        string repository = PathNames.Canonical(TestFolders.Create("forms-scripts-")), project = Path.Combine(repository, "App", "App.csproj"), output = Path.Combine(repository, "App", "built"), published = Path.Combine(repository, "published");
        string made = Path.Combine(Debuggees.Root, "artifacts", "bin"), configuration = Path.GetFileName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        Directory.CreateDirectory(Path.Combine(repository, ".git"));
        Directory.CreateDirectory(Path.Combine(repository, "App"));
        Directory.CreateDirectory(Path.Combine(repository, "db"));
        File.WriteAllText(Path.Combine(repository, "db", "shop.sql"), "CREATE DATABASE Shop\nGO\nCREATE LOGIN shop WITH PASSWORD = 'x'");
        File.WriteAllText(Path.Combine(repository, "db", "other.sql"), "CREATE DATABASE Other");
        File.WriteAllText(Path.Combine(repository, "App", "Program.cs"), "System.Console.WriteLine(\"Data Source=.;Initial Catalog=Shop\");");
        File.WriteAllText(project, $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net{Environment.Version.Major}.0</TargetFramework>
                <UseAppHost>false</UseAppHost>
                <OutDir>built/</OutDir>
                <PassengerFormsOffWindows>true</PassengerFormsOffWindows>
                <PassengerFormsHelpers>{Made("Passenger.WindowsForms")}</PassengerFormsHelpers>
                <PassengerFormsSqlServer>{Made(SqlServer)}</PassengerFormsSqlServer>
                <PassengerFormsAnswers>{Made("Passenger.Win32")}</PassengerFormsAnswers>
                <PassengerFormsBuild>{Made("Passenger.WindowsForms.Build")}</PassengerFormsBuild>
                <PassengerFormsHasSqlite>true</PassengerFormsHasSqlite>
              </PropertyGroup>
              <ItemGroup>
                <Reference Include="Microsoft.Data.SqlClient" HintPath="{typeof(Microsoft.Data.SqlClient.SqlConnection).Assembly.Location}" />
              </ItemGroup>
              <Import Project="{Path.Combine(Debuggees.Root, "src", "Passenger.WindowsForms", "build", "Passenger.WindowsForms.targets")}" />
            </Project>
            """);
        // Read-only, as Team Foundation's source control leaves every file nobody has checked out.
        FileInfo shop = new(Path.Combine(repository, "db", "shop.sql")) { IsReadOnly = true }, other = new(Path.Combine(repository, "db", "other.sql")) { IsReadOnly = true };
        await RunAsync("build");
        Assert.Equal(["db/other.sql", "db/shop.sql"], In(output));

        other.IsReadOnly = shop.IsReadOnly = false;
        other.Delete();
        File.AppendAllText(shop.FullName, "\n-- changed");
        shop.IsReadOnly = true;
        await RunAsync("build");
        Assert.Equal(["db/shop.sql"], In(output));
        Assert.Equal(File.ReadAllText(shop.FullName), File.ReadAllText(Path.Combine(output, Beside, "db", "shop.sql")));
        string said = await RunAsync("publish", "-o", published);
        Assert.Contains("warning PWF0003", said, StringComparison.Ordinal);
        Assert.Empty(In(published));
        Assert.Equal(["Shop\tshop.sql"], File.ReadAllLines(Path.Combine(published, Left)));

        said = await RunAsync("publish", "-o", published, "-p:PassengerWindowsFormsScripts=../db/shop.sql");
        Assert.DoesNotContain("warning PWF0003", said, StringComparison.Ordinal);
        Assert.Equal(["shop.sql"], In(published));
        Assert.False(File.Exists(Path.Combine(published, Left)));

        await RunAsync("publish", "-o", published);
        Assert.Empty(In(published));
        shop.IsReadOnly = false;

        string Made(string name) => Path.Combine(made, name, configuration, name + ".dll");

        static string[] In(string folder) => !Directory.Exists(Path.Combine(folder, Beside)) ? [] : [.. Directory.EnumerateFiles(Path.Combine(folder, Beside), "*", SearchOption.AllDirectories).Select(each => PathNames.Relative(each, Path.Combine(folder, Beside))!).Order(StringComparer.Ordinal)];

        async Task<string> RunAsync(params string[] asked)
        {
            ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand([asked[0], project, "-nologo", .. asked[1..]], repository), cancel: TestContext.Current.CancellationToken);
            Assert.True(ran.ExitCode == 0, ran.Output + ran.Error);
            return ran.Output;
        }
    }
}
