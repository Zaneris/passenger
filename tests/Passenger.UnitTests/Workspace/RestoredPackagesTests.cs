using Passenger.Host;

namespace Passenger.UnitTests.Workspace;

/// <summary>The packages gone since a project's last restore, by the list NuGet leaves beside its assets file: the first not
/// there, named as its folder names it whichever system restored it; none where all are there, where that restore failed,
/// or where there is no list that reads.</summary>
public sealed class RestoredPackagesTests
{
    private const string Here = "/home/ada/.nuget/packages/polly.core/8.6.0/polly.core.8.6.0.nupkg.sha512";

    private const string Away = "/home/ada/.nuget/packages/serilog/4.3.0/serilog.4.3.0.nupkg.sha512";

    private const string OnWindows = @"C:\\Users\\Ada\\.nuget\\packages\\dapper\\2.1.66\\dapper.2.1.66.nupkg.sha512";

    [Fact]
    public void The_first_package_gone_since_the_last_restore_is_named_by_NuGets_own_list() => Cases.Each<(string Name, string? List, (string, string)? Gone)>(
    [
        ("every package there", Listed("true", Here), null),
        ("one gone", Listed("true", Here, Away), ("serilog", "4.3.0")),
        ("one a folder restored on Windows names", Listed("true", OnWindows), ("dapper", "2.1.66")),
        ("a restore that failed", Listed("false", Away), null),
        ("a list that does not read", "{ \"version\": 2,", null),
        ("no list", null, null),
    ], row =>
    {
        string folder = Directory.CreateTempSubdirectory("restored-").FullName;
        try
        {
            if (row.List is { } list)
            {
                File.WriteAllText(Path.Join(folder, "project.nuget.cache"), list);
            }
            (string, string)? gone = RestoredPackages.Gone(Path.Join(folder, "project.assets.json"), file => file == Here);
            Assert.True(gone == row.Gone, $"{gone?.ToString() ?? "None"} is said to be gone, where it is {row.Gone?.ToString() ?? "none"}");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }, row => row.Name);

    private static string Listed(string success, params string[] files) =>
        $$"""{ "version": 2, "dgSpecHash": "x", "success": {{success}}, "expectedPackageFiles": [{{string.Join(", ", files.Select(f => $"\"{f}\""))}}], "logs": [] }""";
}
