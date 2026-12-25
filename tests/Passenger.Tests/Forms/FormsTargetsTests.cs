using System.Text.Json;
using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Forms;

/// <summary>What the build of a Windows Forms app that runs off Windows brings beside it (Passenger.WindowsForms' own targets), asked of MSBuild with nothing compiled: the
/// app's packages are named as the SDK names them once it has found them.</summary>
[Collection(Beside.Name)]
public sealed class FormsTargetsTests
{
    private const string Mark = "Passenger.WindowsForms.SqlServer.built", SqlServer = "Passenger.WindowsForms.SqlServer";

    /// <summary>What stands in for SQL Server goes with an app that has a client of it, with SQLite's library for the systems the build is for, unless the app has its own.</summary>
    [Theory]
    [InlineData("System.Data.SqlClient", "", "", new[] { "runtimes/linux-arm64/native/libe_sqlite3.so", "runtimes/linux-x64/native/libe_sqlite3.so", "runtimes/osx-arm64/native/libe_sqlite3.dylib", "runtimes/osx-x64/native/libe_sqlite3.dylib", Mark })]
    [InlineData("Microsoft.Data.SqlClient", "linux-arm64", "", new[] { "libe_sqlite3.so", Mark })]
    [InlineData("System.Data.SqlClient", "", "libe_sqlite3", new[] { Mark })]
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
        Assert.Equal(beside.Order(StringComparer.Ordinal), Of("None", "Link").Order(StringComparer.Ordinal));
        Assert.Equal(beside.Length > 0, Of("Reference", "Identity").Contains(SqlServer));
        // A publish leaves the mark out, by which an app knows it runs as it was built.
        Assert.All(told.RootElement.GetProperty("Items").GetProperty("None").EnumerateArray(), item => Assert.Equal(item.GetProperty("Link").GetString() == Mark ? "Never" : "PreserveNewest", item.GetProperty("CopyToPublishDirectory").GetString()));

        IEnumerable<string> Of(string kind, string metadata) => told.RootElement.GetProperty("Items").GetProperty(kind).EnumerateArray().Select(item => item.GetProperty(metadata).GetString()!);
    }
}
