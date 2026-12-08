using Passenger.App;
using Passenger.Core;
using Passenger.Packages;

namespace Passenger.Tests;

/// <summary>No test's restore reaches nuget.org or the person's feeds: in a test's folder with no nuget.config of its own,
/// the .NET command line's NuGet lists no package source, and the NuGet window finds no feed, audit source or package
/// source mapping in effect there, the run's own nuget.config above the folder clearing those of the user's and the
/// machine's files (on Windows the user's is the person's own); on macOS and Linux that user file is the run's. Nor does
/// a test's restore keep its packages anywhere but where its folder's nuget.config says, else the run's.</summary>
public sealed partial class NuGetIsolationTests : IDisposable
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("nuget-isolation-"));

    public void Dispose() => TestFolders.Delete(folder);

    [Fact]
    public async Task A_test_folder_with_no_nuget_config_of_its_own_restores_from_no_package_source()
    {
        ChildResult listed = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["nuget", "list", "source", "--format", "short"], folder),
            limit: Restore.Limit.Scaled(), cancel: TestContext.Current.CancellationToken);
        Assert.True(listed.Succeeded, $"dotnet nuget list source did not answer in a test's folder (exit code {listed.ExitCode}):\n{listed.Output}{listed.Error}");
        string[] sources = [.. listed.Output.Split('\n', StringSplitOptions.TrimEntries).Where(line => line.StartsWith("E ", StringComparison.Ordinal) || line.StartsWith("D ", StringComparison.Ordinal))];
        Assert.True(sources.Length == 0,
            $"A restore in a test's folder would take the package sources [{string.Join(", ", sources)}], so a package the cache lacks would come from there rather than fail the test");
    }

    /// <summary>The run carries no NUGET_PACKAGES, which NuGet takes over every nuget.config's globalPackagesFolder: neither
    /// .NET's environment, which a program the run starts inherits, nor on macOS and Linux the process's own, which a
    /// terminal's shell is forked with. So the .NET command line's NuGet keeps a test folder's packages in the run's
    /// package folder, which the run's nuget.config names, and those of a folder naming its own in that one.</summary>
    [Fact]
    public async Task The_run_carries_no_NUGET_PACKAGES_so_a_test_folder_naming_a_package_folder_of_its_own_restores_into_it()
    {
        Assert.True(Environment.GetEnvironmentVariable(TestRun.PackagesVariable) is null,
            $"The test process carries {TestRun.PackagesVariable}={Environment.GetEnvironmentVariable(TestRun.PackagesVariable)}, which every program it starts inherits and NuGet takes "
            + "over a test folder's own globalPackagesFolder: the run names its package folder in its nuget.config alone (TestRun.Packages)");
        Assert.True(OperatingSystem.IsWindows() || GetEnv(TestRun.PackagesVariable) == 0,
            $"The test process's own environment still carries {TestRun.PackagesVariable}, which a terminal's shell is forked with, so a restore typed there "
            + "keeps its packages in the run's package folder whatever its folder's nuget.config says: take it out through OwnEnvironment.Set");
        string runs = await PackagesOfAsync(folder);
        Assert.True(runs == TestRun.Packages, $"A restore in a test's folder with no nuget.config of its own keeps its packages in {runs}, not in the run's package folder "
            + $"{TestRun.Packages}, as the run's nuget.config above it names it: it finds none of the packages the solution's restore left there");
        string own = Directory.CreateDirectory(Path.Combine(folder, "own")).FullName;
        TestFolders.Write(own, "nuget.config", """
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <config>
                <add key="globalPackagesFolder" value="packages" />
              </config>
            </configuration>
            """);
        string kept = await PackagesOfAsync(own);
        Assert.True(PathNames.Same(kept, Path.Combine(own, "packages")), $"A restore in a test's folder whose nuget.config names its own package folder keeps its packages in {kept}, "
            + $"not in {Path.Combine(own, "packages")}: it shares what every other test restored, so a package one test left there is found by a test that expects it missing");
    }

    /// <summary>Where the .NET command line's NuGet keeps the packages of a restore in a folder, as it names the place.</summary>
    private static async Task<string> PackagesOfAsync(string folder)
    {
        const string Named = "global-packages: ";
        ChildResult listed = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["nuget", "locals", "global-packages", "--list"], folder),
            limit: Restore.Limit.Scaled(), cancel: TestContext.Current.CancellationToken);
        string said = listed.Output.Trim();
        Assert.True(listed.Succeeded && said.StartsWith(Named, StringComparison.Ordinal),
            $"dotnet nuget locals did not name the package folder of {folder} (exit code {listed.ExitCode}):\n{listed.Output}{listed.Error}");
        return said[Named.Length..];
    }

    /// <summary>A variable of the process's own environment on macOS and Linux, as a program forked from it finds it: 0 where it has none.</summary>
    [System.Runtime.InteropServices.LibraryImport("libc", EntryPoint = "getenv", StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf8)]
    private static partial nint GetEnv(string name);

    /// <summary>A step of <see cref="PackageSourcesTests"/>' flow, apart from this class's plain test.</summary>
    internal void The_nuget_window_on_a_test_folder_finds_no_feed_audit_source_or_mapping_in_effect_but_the_runs_clearing_file_above_it()
    {
        TestFolders.Write(folder, "Lib.csproj", TestProjects.Library());
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.Perform(AppActions.ShowNuGet);
            Ui.Landed(() => window.NuGet.PackageSources.Files.Count > 0, "the folder's NuGet settings read");
            PackageSourceSet settings = window.NuGet.PackageSources;
            Assert.True(settings.Problem is null, $"NuGet's settings for a test's folder do not read: {settings.Problem}");
            Assert.True(settings.Feeds.Count == 0 && settings.AuditSources.Count == 0 && !settings.Mapped,
                $"A test's folder has the feeds [{string.Join(", ", settings.Feeds.Select(f => $"{f.Name} {f.Source} from {f.DefinedIn}"))}], the audit sources "
                + $"[{string.Join(", ", settings.AuditSources.Select(f => f.Source))}] and a mapping {settings.Mapped}, which a restore there would ask beside the package cache");
            string runs = Path.Combine(PathNames.Canonical(TestRun.Root), "nuget.config");
            Assert.True(settings.Files.Any(f => PathNames.Same(f.Path, runs) && f.Clears),
                $"NuGet reads no nuget.config of the run's above a test's folder that clears the feeds of the user's and the machine's files: [{string.Join(", ", settings.Files.Select(f => $"{f.Path} ({f.Place})"))}]");
            if (!OperatingSystem.IsWindows())
            {
                ConfigFile user = Assert.Single(settings.Files, f => f.Place == ConfigPlace.User);
                Assert.True(PathNames.IsUnder(user.Path, PathNames.Canonical(TestRun.Root)) && user.Feeds.Count == 0,
                    $"The user's nuget.config NuGet reads is {user.Path}, naming [{string.Join(", ", user.Feeds.Select(f => f.Value))}], not the run's own naming no feed");
            }
        }
        finally
        {
            window.Close();
        }
    }
}
