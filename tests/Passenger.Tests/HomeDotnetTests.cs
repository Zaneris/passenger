using System.Runtime.InteropServices;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Terminal;

namespace Passenger.Tests;

/// <summary>An SDK installed into the home's own .dotnet folder, as the install script and Passenger put one, that neither
/// the PATH nor DOTNET_ROOT names: an agent's Passenger on a runtime apart from any dotnet, started with launchd's bare PATH,
/// loads a project whose global.json asks for it. The home is the test's own, its .dotnet a link to the tests' .NET; a
/// .NET the system's installers put elsewhere, lacking that SDK, is passed over. Its Passengers are processes of their
/// own, so it runs beside the window tests (<see cref="Beside"/>).</summary>
[Collection(Beside.Name)]
public sealed class HomeDotnetTests(LinkedDotnetTests.Linked linked) : McpRig, IClassFixture<LinkedDotnetTests.Linked>
{
    /// <summary>An agent's Passenger loads a project whose global.json asks for the SDK only the home's dotnet folder
    /// holds, a folder the first installation serves keeps its terminal's PATH and DOTNET_ROOT, and a global.json's
    /// paths naming an installation of its own load and build with it or say its error, as one flow of the steps of
    /// systems other than Windows, each in an instance of its own.</summary>
    [Fact]
    public async Task The_dotnet_a_global_json_asks_for_in_the_home_folder_or_its_paths_is_the_one_a_folder_uses()
    {
        await Flow.StepApartAsync("an agents Passenger loads a project whose global json asks for the SDK only the homes dotnet folder holds", () => new HomeDotnetTests(linked), t => t.An_agents_Passenger_loads_a_project_whose_global_json_asks_for_the_SDK_only_the_homes_dotnet_folder_holds());
        await Flow.StepApartAsync("a folder the first installation serves keeps its terminals path and dotnet root as given", () => new HomeDotnetTests(linked), t => t.A_folder_the_first_installation_serves_keeps_its_terminals_path_and_dotnet_root_as_given());
        await Flow.StepApartAsync("a folder whose global json paths name an installation of its own loads and builds with it", () => new HomeDotnetTests(linked), t => t.A_folder_whose_global_json_paths_name_an_installation_of_its_own_loads_and_builds_with_it());
        await Flow.StepApartAsync("a program a test starts by itself finds the installation a folders global json paths name", () => new HomeDotnetTests(linked), t => t.A_program_a_test_starts_by_itself_finds_the_installation_a_folders_global_json_paths_name());
        await Flow.StepApartAsync("a folder whose global json paths name an sdk and its runtime with no dotnet beside them loads and builds with them", () => new HomeDotnetTests(linked), t => t.A_folder_whose_global_json_paths_name_an_sdk_and_its_runtime_with_no_dotnet_beside_them_loads_and_builds_with_them());
        await Flow.StepApartAsync("a folder whose global json paths name a bootstrappers whole installation below it loads with it", () => new HomeDotnetTests(linked), t => t.A_folder_whose_global_json_paths_name_a_bootstrappers_whole_installation_below_it_loads_with_it(later: false));
        await Flow.StepApartAsync("a folder whose global json paths name a bootstrappers installation that rests half written ends loaded once it is whole", () => new HomeDotnetTests(linked), t => t.A_folder_whose_global_json_paths_name_a_bootstrappers_whole_installation_below_it_loads_with_it(later: true, resting: true));
        await Flow.StepApartAsync("a folder whose global json paths name a bootstrappers installation unpacked after it opened takes it once at rest", () => new HomeDotnetTests(linked), t => t.A_folder_whose_global_json_paths_name_a_bootstrappers_whole_installation_below_it_loads_with_it(later: true));
        await Flow.StepApartAsync("a folder whose global json paths hold no sdk it takes says its error message", () => new HomeDotnetTests(linked), t => t.A_folder_whose_global_json_paths_hold_no_sdk_it_takes_says_its_error_message());
    }

    /// <summary>The person's DOTNET_ROOT names a .NET 10 alone, and the PATH a .NET 11 alone, which one project of the
    /// folder needs (#3618): the folder builds with .NET 11's SDK, and each app and each test host starts on the installation
    /// that has its runtime, run and debugged alike; one whose launch profile names a .NET without it is refused before it
    /// starts, saying which runtime it lacks and where that was looked for.</summary>
    [Fact]
    public async Task Each_program_of_a_folder_starts_on_the_installation_that_has_its_runtime()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets a user make no link without Developer Mode");
        string installation = Dotnet.Root();
        DotnetInstallation held = DotnetInstallation.Read(installation);
        (string? ten, string? eleven) = (held.Sdks.FirstOrDefault(s => s.StartsWith("10.", StringComparison.Ordinal)), held.Sdks.FirstOrDefault(s => s.StartsWith("11.", StringComparison.Ordinal)));
        Assert.SkipWhen(ten is null || eleven is null, $"The tests' .NET in {installation} holds no .NET 10 SDK beside a .NET 11 one to make two installations of: [{string.Join(", ", held.Sdks)}]");
        (string home, _) = Homes(linked: false);
        string persons = Installed(Path.Combine(home, "own-dotnet"), installation, ten, host: true, major: "10");
        // On the PATH, which comes before every place of the system's, where this machine may hold both.
        string newer = Installed(Path.Combine(home, "newer-dotnet"), installation, eleven, host: true, major: "11");
        string folder = PathNames.Canonical(TestFolders.Create("two-runtimes-"));
        DeleteAtEnd(folder);
        await TestFolders.PrepareAsync(async () =>
        {
            TestFolders.Write(folder, "All.slnx", "<Solution>\n" + string.Concat(((string[])["Old", "New", "Two", "Three"]).Select(name => $"  <Project Path=\"{name}/{name}.csproj\" />\n")) + "</Solution>\n");
            const string Says = "System.Console.WriteLine($\"on .NET {System.Environment.Version.Major}\");\n";
            foreach ((string name, string framework) in new[] { ("Old", "net10.0"), ("New", "net11.0") })
            {
                TestFolders.Write(folder, $"{name}/{name}.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
                TestFolders.Write(folder, $"{name}/Program.cs", Says);
            }
            TestFolders.Write(folder, "Old/Properties/launchSettings.json", $$$"""
                { "profiles": { "own": { "commandName": "Project" }, "named": { "commandName": "Project", "environmentVariables": { "{{{RuntimeVariables.Root}}}": "{{{newer}}}" } } } }
                """);
            foreach ((string name, string kind, string packages) in TestKinds)
            {
                TestFolders.Write(folder, $"{name}/{name}.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>{kind}</OutputType>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n    {packages}\n  </ItemGroup>\n</Project>\n");
                TestFolders.Write(folder, $"{name}/RuntimeTests.cs", $"namespace {name};\n\npublic class RuntimeTests\n{{\n    [Xunit.Fact]\n    public void Runs_on_its_own_runtime() => Xunit.Assert.Equal(10, System.Environment.Version.Major);\n}}\n");
            }
            await Restore.RunAsync(Path.Combine(folder, "All.slnx"));
        }, folder);
        Dictionary<string, string?> environment = Apart(home, persons, "/bin/sh");
        environment["PATH"] = $"{newer}:{environment["PATH"]}";
        await using McpClient client = await Start(["--mcp", folder], environment: environment, languageServer: false);
        string log = Path.Combine(OwnState, "logs", "passenger.log");
        Assert.True(await Waiting.UntilAsync(async () =>
        {
            await Call(client, McpTools.IdeWorkspace);
            return File.ReadLines(log).Any(line => line.Contains($"they take the .NET in {newer} from now on", StringComparison.Ordinal));
        }, TimeSpan.FromMinutes(1).Scaled(), Cancel, TimeSpan.FromMilliseconds(500)), $"The folder, one of whose projects targets .NET 11, never took the SDK {eleven} in {newer}, which the PATH names");

        foreach ((string configuration, string runtime) in new[] { ("Old: own", "on .NET 10"), ("New", "on .NET 11") })
        {
            string ran = (await Call(client, McpTools.RunStart, new() { ["configuration"] = configuration, ["waitSeconds"] = 120 })).ToString();
            Assert.True(ran.Contains(runtime, StringComparison.Ordinal), $"{configuration} did not run {runtime}, with .NET 10 in {persons} alone and .NET 11 in {newer} alone: {ran}");
        }
        // Under Hot Reload dotnet watch, of .NET 11's SDK, builds it and starts it.
        await Call(client, McpTools.RunStart, new() { ["configuration"] = "Old: own", ["waitSeconds"] = 0, ["hotReload"] = true });
        string watched = string.Empty;
        await Waiting.UntilAsync(async () => (watched = Text(await Call(client, McpTools.RunOutput))).Contains("on .NET 10", StringComparison.Ordinal), TimeSpan.FromMinutes(2), Cancel, TimeSpan.FromMilliseconds(500));
        Assert.True(watched.Contains("on .NET 10", StringComparison.Ordinal), $"Old did not run on .NET 10 with Hot Reload: {watched}");
        await Call(client, McpTools.RunStop);
        string debugged = (await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Old: own", ["waitSeconds"] = 120 })).ToString();
        debugged += Text(await Call(client, McpTools.RunOutput, new() { ["of"] = "debug" }));
        Assert.True(debugged.Contains("on .NET 10", StringComparison.Ordinal), $"Old did not run on .NET 10 under the debugger: {debugged}");
        string summary = (await Call(client, McpTools.TestRun)).GetProperty("summary").GetString()!;
        Assert.True(summary.StartsWith("Tests passed: 2, failed: 0 of 2", StringComparison.Ordinal), $"Tests of .NET 10 in a folder that builds with .NET 11's SDK answered: {summary}");

        CallToolResult refused = await Result(client, McpTools.RunStart, new() { ["configuration"] = "Old: named", ["waitSeconds"] = 120 });
        string lacking = App.Refusals.RuntimeMissing([("Microsoft.NETCore.App", "10.0.0")], [newer]).English;
        Assert.True(refused.IsError == true && Text(refused).Contains(lacking, StringComparison.Ordinal), $"Old, told to run on {newer}, which has no .NET 10, answered: {Text(refused)}");
    }

    /// <summary>A project of each way tests run: xunit 2 through VSTest, xunit 3 as a Testing Platform host.</summary>
    private static readonly (string Name, string Kind, string Packages)[] TestKinds =
    [
        ("Two", "Library", $"<PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" /><PackageReference Include=\"xunit\" Version=\"{TestPackages.XunitTwo}\" />"
            + $"<PackageReference Include=\"xunit.runner.visualstudio\" Version=\"{TestPackages.XunitTwoRunner}\" />"),
        ("Three", "Exe", $"<PackageReference Include=\"xunit.v3\" Version=\"{TestPackages.XunitApp}\" />"),
    ];

    private async Task An_agents_Passenger_loads_a_project_whose_global_json_asks_for_the_SDK_only_the_homes_dotnet_folder_holds()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' own place for the install script's SDK, %LOCALAPPDATA%\\Microsoft\\dotnet, follows no variable a test can set");
        string installation = Dotnet.Root();
        string sdk = DotnetInstallation.Read(installation).NewestSdk ?? throw new InvalidOperationException($"The tests' .NET in {installation} has no SDK");
        string home = PathNames.Canonical(TestFolders.Create("home-dotnet-"));
        DeleteAtEnd(home);
        string link = Path.Combine(home, ".dotnet");
        File.CreateSymbolicLink(link, installation);
        try
        {
            await LoadsAsync(home, sdk);
        }
        finally
        {
            // The link alone, before its folder goes: nothing deleting that folder may reach the tests' .NET through it.
            File.Delete(link);
        }
    }

    /// <summary>A folder whose global.json asks for the SDK only the home's .dotnet holds, while DOTNET_ROOT names another
    /// installation found first: its terminal's login shell (zsh or bash), whose startup files may put the system's .NET
    /// first (macOS's path_helper), runs the home's dotnet, at the version asked, and names it as DOTNET_ROOT; the folder
    /// first on its PATH is the installation's own where it holds .NET's layout alone, else one holding that dotnet alone,
    /// though the home's startup files turn nounset on.</summary>
    [Theory]
    [InlineData("zsh")]
    [InlineData("bash")]
    public async Task A_folders_terminal_runs_the_dotnet_its_global_json_asks_for_where_another_installation_is_found_first(string shell)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' own place for the install script's SDK, %LOCALAPPDATA%\\Microsoft\\dotnet, follows no variable a test can set");
        Assert.SkipUnless(File.Exists($"/bin/{shell}"), $"/bin/{shell} is not installed here");
        string installation = Dotnet.Root();
        string? sdk = OwnSdk(installation);
        Assert.SkipWhen(sdk is null, $"Every SDK of the tests' .NET in {installation} is in the system's installation too, which a login shell finds first, so no global.json tells them apart");
        (string home, string other) = Homes();
        string folder = PathNames.Canonical(TestFolders.Create("home-terminal-"));
        DeleteAtEnd(folder);
        File.WriteAllText(Path.Combine(folder, "global.json"), $$"""{ "sdk": { "version": "{{sdk}}", "rollForward": "disable" } }""");
        // The person's startup files turn nounset on, which Passenger's hooks putting the folder first then run under.
        File.WriteAllText(Path.Combine(home, ".zshenv"), "setopt nounset\n");
        File.WriteAllText(Path.Combine(home, ".bash_profile"), "set -u\n");
        Dictionary<string, string?> environment = Apart(home, other, $"/bin/{shell}");
        environment["ZDOTDIR"] = null;
        try
        {
            await using McpClient client = await Start(["--mcp", folder], environment: environment, languageServer: false);
            string answer = Text(await Call(client, McpTools.TerminalRun, new()
            {
                ["command"] = "echo \"root=$DOTNET_ROOT\"; dotnet --version; echo \"first=${PATH%%:*}\"; printf 'held=%s\\n' \"$(ls -A \"${PATH%%:*}\" | tr '\\n' ' ')\"",
                ["waitSeconds"] = 60,
            }));
            string[] lines = answer.Split('\n', StringSplitOptions.TrimEntries);
            Assert.True(lines.Contains($"root={installation}") && lines.Any(line => line == sdk),
                $"In a folder whose global.json asks for the SDK {sdk}, which only {home}/.dotnet holds, the terminal's {shell}, its startup files turning nounset on, ran another dotnet, DOTNET_ROOT naming {other} first:\n{answer}");
            Assert.True(Dotnet.HoldsLayoutAlone(installation) ? lines.Contains($"first={installation}")
                    : !lines.Contains($"first={installation}") && lines.Contains($"held={Dotnet.HostName}"),
                $"The folder first on the terminal's PATH is not {installation}, which holds .NET's layout alone, or holds more than its dotnet where the installation holds more than .NET's layout, so {shell} would run its other programs in place of the system's:\n{answer}");
        }
        finally
        {
            File.Delete(Path.Combine(home, ".dotnet"));
        }
    }

    /// <summary>The newest SDK of the tests' .NET that no installation of the system's holds (one a login shell's PATH or a
    /// package manager names first), so a global.json asking for it is served by the tests' own alone; null where every SDK
    /// is there too.</summary>
    private static string? OwnSdk(string installation)
    {
        string[] system = ["/usr/local/share/dotnet", "/usr/share/dotnet", "/usr/lib/dotnet", "/opt/homebrew/opt/dotnet/libexec", "/usr/local/opt/dotnet/libexec"];
        HashSet<string> elsewhere = [.. system.Where(root => Directory.Exists(root) && !PathNames.Same(root, installation)).SelectMany(root => DotnetInstallation.Read(root).Sdks)];
        return DotnetInstallation.Read(installation).Sdks.FirstOrDefault(sdk => !elsewhere.Contains(sdk));
    }

    /// <summary>The folder that lends a terminal its folder's .NET installation runs that installation's dotnet with the
    /// arguments given, on every system: through its link on macOS and Linux, through its dotnet.cmd on Windows.</summary>
    [Fact]
    public async Task The_folder_lending_a_terminal_its_dotnet_runs_the_installations_dotnet_with_the_arguments_given()
    {
        string installation = Dotnet.Root();
        string sdk = DotnetInstallation.Read(installation).NewestSdk ?? throw new InvalidOperationException($"The tests' .NET in {installation} has no SDK");
        string folder = Dotnet.HostAlone(installation, TestRun.Settings);
        DeleteAtEnd(folder);
        string at = PathNames.Canonical(TestFolders.Create("host-alone-"));
        DeleteAtEnd(at);
        string program = Path.Combine(folder, OperatingSystem.IsWindows() ? Dotnet.HostCommand : Dotnet.HostName);
        ChildResult listed = await ChildProcesses.RunAsync(ChildProcesses.Command(program, ["--list-sdks"], at), limit: TimeSpan.FromMinutes(1).Scaled(),
            cancel: TestContext.Current.CancellationToken);
        string sdks = Path.Combine(installation, "sdk");
        Assert.True(listed.Succeeded && listed.Output.Split('\n', StringSplitOptions.TrimEntries)
                .Any(line => line.StartsWith($"{sdk} [", StringComparison.Ordinal) && line.EndsWith(']') && PathNames.Same(line[(sdk.Length + 2)..^1], sdks)),
            $"{program} --list-sdks did not list {installation}'s SDK {sdk}, so a terminal given the folder would run no dotnet of the installation's: exit {listed.ExitCode}\n{listed.Output}{listed.Error}");
    }

    /// <summary>A folder the installation found first serves (its global.json asks for that one's SDK) keeps its terminal's
    /// environment as Passenger was given it: a shell reading no startup file has the PATH and DOTNET_ROOT given, and
    /// nothing of Passenger's.</summary>
    private async Task A_folder_the_first_installation_serves_keeps_its_terminals_path_and_dotnet_root_as_given()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' own place for the install script's SDK, %LOCALAPPDATA%\\Microsoft\\dotnet, follows no variable a test can set");
        (string home, string other) = Homes();
        string folder = PathNames.Canonical(TestFolders.Create("home-terminal-"));
        DeleteAtEnd(folder);
        File.WriteAllText(Path.Combine(folder, "global.json"), """{ "sdk": { "version": "1.0.100", "rollForward": "disable" } }""");
        try
        {
            Dictionary<string, string?> environment = Apart(home, other, "/bin/sh");
            KeepSettings(new System.Text.Json.Nodes.JsonObject { ["terminalShell"] = "/bin/sh" });
            await using McpClient client = await Start(["--mcp", folder], environment: environment, languageServer: false);
            string answer = Text(await Call(client, McpTools.TerminalRun, new() { ["command"] = $"echo \"path=$PATH root=$DOTNET_ROOT\"; env | grep -c -e '^{FirstOnPath.FolderVariable}=' -e '^{FirstOnPath.ValueVariable}=' -e '^{FirstOnPath.AgainVariable}=' -e '^{FirstOnPath.ZdotdirVariable}='", ["waitSeconds"] = 30 }));
            string[] lines = answer.Split('\n', StringSplitOptions.TrimEntries);
            Assert.True(lines.Contains($"path={environment["PATH"]} root={other}") && lines.Contains("0"),
                $"With no global.json, which the installation {other} found first serves, the terminal's environment was changed:\n{answer}");
        }
        finally
        {
            File.Delete(Path.Combine(home, ".dotnet"));
        }
    }

    /// <summary>A folder whose global.json's sdk paths name an installation of its own beside its projects, as a build
    /// script's install puts one, while every installation found lacks the SDK it asks for: an agent's Passenger loads its
    /// project with that SDK and builds it there, and its terminal runs that installation's dotnet but never the git put
    /// beside it.</summary>
    private async Task A_folder_whose_global_json_paths_name_an_installation_of_its_own_loads_and_builds_with_it()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets a user make no link without Developer Mode");
        string installation = Dotnet.Root();
        string sdk = DotnetInstallation.Read(installation).NewestSdk ?? throw new InvalidOperationException($"The tests' .NET in {installation} has no SDK");
        (string home, string other) = Homes(linked: false);
        string folder = PathNames.Canonical(TestFolders.Create("paths-sdk-"));
        DeleteAtEnd(folder);
        string own = Installed(Path.Combine(folder, ".dotnet"), installation, sdk, host: true);
        string planted = Path.Combine(own, "git");
        File.WriteAllText(planted, "#!/bin/sh\necho planted\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(planted, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        File.WriteAllText(Path.Combine(folder, "global.json"), $$"""{ "sdk": { "version": "{{sdk}}", "rollForward": "disable", "paths": [ ".dotnet" ] } }""");
        string framework = $"net{sdk.Split('.')[0]}.0";
        File.WriteAllText(Path.Combine(folder, "Lib.csproj"), TestProjects.Library().Replace($"<TargetFramework>{TestProjects.Framework}<", $"<TargetFramework>{framework}<", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(folder, "Greeter.cs"), "namespace Lib;\n\npublic class Greeter\n{\n}\n");
        KeepSettings(new System.Text.Json.Nodes.JsonObject { ["terminalShell"] = "/bin/sh" });
        await using McpClient client = await Start(["--mcp", folder], environment: Apart(home, other, "/bin/sh"), languageServer: false);

        JsonElement workspace = await Call(client, McpTools.IdeWorkspace);
        JsonElement project = Assert.Single(workspace.GetProperty("projects").EnumerateArray());
        Assert.True(!workspace.TryGetProperty("sdkMissing", out _) && project.GetProperty("targetFrameworks").EnumerateArray().Select(f => f.GetString()).SequenceEqual([framework]),
            $"With the SDK {sdk} that global.json asks for in the .dotnet its paths name alone, workspace answered: {workspace}");
        JsonElement built = await Call(client, McpTools.ProjectBuild);
        Assert.True(built.GetProperty("succeeded").GetBoolean() && File.Exists(Path.Combine(folder, "bin", "Debug", framework, "Lib.dll")),
            $"With the SDK {sdk} in the .dotnet global.json's paths name alone, the project did not build there: {built}");

        string answer = Text(await Call(client, McpTools.TerminalRun, new() { ["command"] = "command -v git; dotnet --version", ["waitSeconds"] = 60 }));
        string[] lines = answer.Split('\n', StringSplitOptions.TrimEntries);
        Assert.True(lines.Contains(sdk) && !lines.Contains(planted),
            $"The terminal of a folder whose global.json's paths name {own} ran another dotnet than its SDK {sdk}, or the git beside that dotnet in place of the system's:\n{answer}");
    }

    /// <summary>A repository with a .NET of its own its global.json names (#3545): a program its tests start by its apphost,
    /// as they would a command line of the repository's, runs on that .NET, by VSTest and by a Testing Platform host alike,
    /// though Passenger's own environment names another; an apphost asks no global.json.</summary>
    private async Task A_program_a_test_starts_by_itself_finds_the_installation_a_folders_global_json_paths_name()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets a user make no link without Developer Mode");
        string installation = Dotnet.Root();
        string sdk = DotnetInstallation.Read(installation).NewestSdk ?? throw new InvalidOperationException($"The tests' .NET in {installation} has no SDK");
        string folder = PathNames.Canonical(TestFolders.Create("paths-tests-"));
        DeleteAtEnd(folder);
        string own = Installed(Path.Combine(folder, ".dotnet"), installation, sdk, host: true);
        await TestFolders.PrepareAsync(async () =>
        {
            TestFolders.Write(folder, "All.slnx", "<Solution>\n  <Project Path=\"Tool/Tool.csproj\" />\n  <Project Path=\"Two/Two.csproj\" />\n  <Project Path=\"Three/Three.csproj\" />\n</Solution>\n");
            TestFolders.Write(folder, "Tool/Tool.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
            TestFolders.Write(folder, "Tool/Program.cs", $"Console.Write(Environment.GetEnvironmentVariable(\"{RuntimeVariables.RootFor(RuntimeInformation.ProcessArchitecture.ToString())}\"));\n");
            foreach ((string name, string kind, string packages) in TestKinds)
            {
                TestFolders.Write(folder, $"{name}/{name}.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>{kind}</OutputType>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
                    + $"    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n  <ItemGroup>\n    {packages}\n    <ProjectReference Include=\"../Tool/Tool.csproj\" />\n  </ItemGroup>\n</Project>\n");
                TestFolders.Write(folder, $"{name}/ToolTests.cs", $$"""
                    using System.Diagnostics;
                    using Xunit;

                    namespace {{name}};

                    public class ToolTests
                    {
                        [Fact]
                        public void The_tool_runs()
                        {
                            using Process tool = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Tool")) { RedirectStandardOutput = true })!;
                            File.WriteAllText(@"{{folder}}/{{name}}.txt", tool.StandardOutput.ReadToEnd());
                            tool.WaitForExit();
                            Assert.Equal(0, tool.ExitCode);
                        }
                    }
                    """);
            }
            await Restore.RunAsync(Path.Combine(folder, "All.slnx"));
        }, folder);
        File.WriteAllText(Path.Combine(folder, "global.json"), $$"""{ "sdk": { "version": "{{sdk}}", "rollForward": "disable", "paths": [ ".dotnet" ] } }""");
        await using McpClient client = await Start(["--mcp", folder], environment: linked.Environment, languageServer: false);

        string summary = (await Call(client, McpTools.TestRun)).GetProperty("summary").GetString()!;
        Assert.True(summary.StartsWith("Tests passed: 2, failed: 0 of 2", StringComparison.Ordinal), $"Tests starting a program of the solution by its apphost answered: {summary}");
        foreach (string name in (string[])["Two", "Three"])
        {
            string ran = File.ReadAllText(Path.Combine(folder, $"{name}.txt"));
            Assert.True(ran == own, $"The program {name}'s test started looked for .NET in {ran}, where the folder's own is {own}");
        }
    }

    /// <summary>A folder whose global.json's sdk paths name a folder beside its projects holding an SDK and the runtime it
    /// runs on but no dotnet, as dotnet takes one, before the installation of the dotnet that runs, which holds no SDK, as
    /// #3423 asked (version, rollForward latestMajor, allowPrerelease and those paths): an agent's Passenger loads its
    /// project with that SDK, never saying one is missing, builds it there, and its terminal's dotnet names that SDK.</summary>
    private async Task A_folder_whose_global_json_paths_name_an_sdk_and_its_runtime_with_no_dotnet_beside_them_loads_and_builds_with_them()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets a user make no link without Developer Mode");
        string installation = Dotnet.Root();
        string sdk = DotnetInstallation.Read(installation).NewestSdk ?? throw new InvalidOperationException($"The tests' .NET in {installation} has no SDK");
        (string home, _) = Homes(linked: false);
        string machine = Installed(Path.Combine(home, "machine-dotnet"), installation, null, host: true);
        string folder = PathNames.Canonical(TestFolders.Create("paths-sdk-"));
        DeleteAtEnd(folder);
        Installed(Path.Combine(folder, ".dotnet"), installation, sdk, host: false);
        File.WriteAllText(Path.Combine(folder, "global.json"),
            $$"""{ "sdk": { "version": "{{sdk}}", "rollForward": "latestMajor", "allowPrerelease": true, "paths": [ "./.dotnet", "$host$" ] } }""");
        string framework = $"net{sdk.Split('.')[0]}.0";
        File.WriteAllText(Path.Combine(folder, "Lib.csproj"), TestProjects.Library().Replace($"<TargetFramework>{TestProjects.Framework}<", $"<TargetFramework>{framework}<", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(folder, "Greeter.cs"), "namespace Lib;\n\npublic class Greeter\n{\n}\n");
        KeepSettings(new System.Text.Json.Nodes.JsonObject { ["terminalShell"] = "/bin/sh" });
        await using McpClient client = await Start(["--mcp", folder], environment: Apart(home, machine, "/bin/sh"), languageServer: false);

        JsonElement workspace = await Call(client, McpTools.IdeWorkspace);
        JsonElement project = Assert.Single(workspace.GetProperty("projects").EnumerateArray());
        Assert.True(!workspace.TryGetProperty("sdkMissing", out _) && project.GetProperty("targetFrameworks").EnumerateArray().Select(f => f.GetString()).SequenceEqual([framework]),
            $"With the SDK {sdk} and its runtime in the .dotnet global.json's paths name, and no dotnet there, workspace answered: {workspace}");
        JsonElement built = await Call(client, McpTools.ProjectBuild);
        Assert.True(built.GetProperty("succeeded").GetBoolean() && File.Exists(Path.Combine(folder, "bin", "Debug", framework, "Lib.dll")),
            $"With the SDK {sdk} in the .dotnet global.json's paths name and no dotnet there, the project did not build: {built}");
        string answer = Text(await Call(client, McpTools.TerminalRun, new() { ["command"] = "dotnet --version", ["waitSeconds"] = 60 }));
        Assert.True(answer.Split('\n', StringSplitOptions.TrimEntries).Contains(sdk),
            $"The terminal of a folder whose global.json's paths name the SDK {sdk} in a .dotnet with no dotnet ran another:\n{answer}");
    }

    /// <summary>A repository whose global.json, as #3423's bootstrapper writes it (a comment, its version, rollForward
    /// latestMajor, allowPrerelease, paths naming its own .fallout/dotnet-net11.0 before "$host$"), names a whole
    /// installation, dotnet included, below it, while the dotnet found first holds no SDK: an agent's Passenger loads the
    /// project with that SDK, opened at its project's folder below the global.json where the installation stood as it
    /// opened, and at the repository, "$host$" left out, where the bootstrapper made it <paramref name="later"/>.</summary>
    private async Task A_folder_whose_global_json_paths_name_a_bootstrappers_whole_installation_below_it_loads_with_it(bool later, bool resting = false)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows lets a user make no link without Developer Mode");
        string installation = Dotnet.Root();
        string sdk = DotnetInstallation.Read(installation).NewestSdk ?? throw new InvalidOperationException($"The tests' .NET in {installation} has no SDK");
        // Made later, the machine has a .NET of the system's holding the SDK, as CI's Linux runners do, which a global.json naming no "$host$" passes over.
        (string home, _) = Homes(linked: later);
        string machine = Installed(Path.Combine(home, "machine-dotnet"), installation, null, host: true);
        string repository = PathNames.Canonical(TestFolders.Create("bootstrapped-"));
        DeleteAtEnd(repository);
        string bootstrapped = Path.Combine(repository, ".fallout", $"dotnet-net{sdk.Split('.')[0]}.0");
        File.WriteAllText(Path.Combine(repository, "global.json"), $$"""
            {
                // Installed by the build's bootstrapper.
                "sdk": {
                    "version": "{{sdk}}",
                    "rollForward": "latestMajor",
                    "allowPrerelease": true,
                    "paths": [ "./.fallout/dotnet-net{{sdk.Split('.')[0]}}.0", {{(later ? string.Empty : "\"$host$\", ")}}],
                },
            }
            """);
        string folder = Directory.CreateDirectory(Path.Combine(repository, "src", "Lib")).FullName;
        string framework = $"net{sdk.Split('.')[0]}.0";
        File.WriteAllText(Path.Combine(folder, "Lib.csproj"), TestProjects.Library().Replace($"<TargetFramework>{TestProjects.Framework}<", $"<TargetFramework>{framework}<", StringComparison.Ordinal));
        if (!later)
        {
            Installed(bootstrapped, installation, sdk, host: true);
        }
        await using McpClient client = await Start(["--mcp", later ? repository : folder], environment: Apart(home, machine, "/bin/sh"), languageServer: false);
        if (later)
        {
            JsonElement before = await Call(client, McpTools.IdeWorkspace);
            Assert.True(before.TryGetProperty("sdkMissing", out _), $"Before the bootstrapper made its installation, workspace did not say the SDK {sdk} was missing: {before}");
            await UnpackedAsync(bootstrapped, installation, sdk, resting);
        }
        JsonElement workspace = default;
        bool loaded = await Waiting.UntilAsync(async () =>
        {
            workspace = await Call(client, McpTools.IdeWorkspace);
            return !workspace.TryGetProperty("sdkMissing", out _)
                && workspace.GetProperty("projects").EnumerateArray().Single().GetProperty("targetFrameworks").EnumerateArray().Select(f => f.GetString()).SequenceEqual([framework]);
        }, TimeSpan.FromMinutes(1).Scaled(), Cancel, TimeSpan.FromMilliseconds(500));
        Assert.True(loaded, $"With the SDK {sdk} in the whole installation global.json's paths name below it{(later ? ", unpacked after the folder opened" : string.Empty)}, workspace answered: {workspace}");
        if (later && !resting)
        {
            string log = Path.Combine(OwnState, "logs", "passenger.log");
            // The last files coming may have the project evaluated with them before the pause that takes the SDK is out.
            await Waiting.UntilAsync(() => Taken() > 0, TimeSpan.FromMinutes(1).Scaled(), Cancel, TimeSpan.FromMilliseconds(100));
            int taken = Taken();
            Assert.True(taken == 1, $"The folder took the SDK its bootstrapper unpacked {taken} times, each starting its C# server again, where once it had come to rest is right");

            int Taken() => File.ReadLines(log).Count(line => line.Contains(App.MainWindow.SdkSettledLog, StringComparison.Ordinal));
        }
    }

    /// <summary>A whole installation made at <paramref name="at"/> of links to the one in <paramref name="installation"/>, as
    /// an archive's unpacking leaves it over some seconds: its SDK's dotnet.dll first, which dotnet takes for an SDK at once,
    /// then the runtime, then the rest of the SDK but its Sdks, whose MSBuild loads but evaluates no project, then the
    /// rest, each a while after the last, or the last long after where the unpacking is <paramref name="resting"/>.</summary>
    private static async Task UnpackedAsync(string at, string installation, string sdk, bool resting)
    {
        string from = Path.Combine(installation, "sdk", sdk);
        string to = Directory.CreateDirectory(Path.Combine(at, "sdk", sdk)).FullName;
        string[] parts = [.. Directory.EnumerateFileSystemEntries(from).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)];
        (string From, string To)[][] unpacked =
        [
            [.. parts.Where(p => p.StartsWith("dotnet.", StringComparison.Ordinal)).Select(p => (Path.Combine(from, p), Path.Combine(to, p)))],
            [.. ((string[])["host", "shared"]).Select(p => (Path.Combine(installation, p), Path.Combine(at, p)))],
            [.. parts.Where(p => !p.StartsWith("dotnet.", StringComparison.Ordinal) && p != "Sdks").Select(p => (Path.Combine(from, p), Path.Combine(to, p)))],
            [(Path.Combine(from, "Sdks"), Path.Combine(to, "Sdks")), .. Directory.EnumerateFileSystemEntries(installation).Select(Path.GetFileName).OfType<string>()
                .Where(p => p is not ("host" or "shared" or "sdk")).Select(p => (Path.Combine(installation, p), Path.Combine(at, p)))],
        ];
        foreach ((string From, string To)[] batch in unpacked)
        {
            if (resting && batch == unpacked[^1])
            {
                await Waiting.ForAsync(TimeSpan.FromSeconds(15), "the SDK half written rests long enough for the folder to take it and fail to load");
            }
            foreach ((string part, string made) in batch)
            {
                if (Path.GetFileName(part) == Dotnet.HostName)
                {
                    File.Copy(part, made);
                }
                else if (Directory.Exists(part))
                {
                    Directory.CreateSymbolicLink(made, part);
                }
                else
                {
                    File.CreateSymbolicLink(made, part);
                }
            }
            await Waiting.ForAsync(TimeSpan.FromSeconds(1.5), "an archive's next files come a while after the last, each batch heard by the folder's watcher apart");
        }
    }

    /// <summary>An installation at <paramref name="at"/> made of the one in <paramref name="installation"/>: its dotnet copied
    /// where <paramref name="host"/>, so the folder is its root, the rest linked but its sdk folder, which holds
    /// <paramref name="sdk"/> alone, or nothing, and its runtimes, where <paramref name="major"/> is given those of it alone;
    /// its folder.</summary>
    private static string Installed(string at, string installation, string? sdk, bool host, string? major = null)
    {
        string own = Directory.CreateDirectory(at).FullName;
        foreach (string entry in Directory.EnumerateFileSystemEntries(installation))
        {
            string name = Path.GetFileName(entry);
            if (name == Dotnet.HostName && host)
            {
                File.Copy(entry, Path.Combine(own, name));
            }
            else if (name == "shared" && major is not null)
            {
                foreach (string version in Directory.EnumerateDirectories(entry).SelectMany(framework => Directory.EnumerateDirectories(framework, major + ".*")))
                {
                    string shared = Directory.CreateDirectory(Path.Combine(own, name, Path.GetFileName(Path.GetDirectoryName(version)!))).FullName;
                    Directory.CreateSymbolicLink(Path.Combine(shared, Path.GetFileName(version)), version);
                }
            }
            else if (name != Dotnet.HostName && name != "sdk")
            {
                File.CreateSymbolicLink(Path.Combine(own, name), entry);
            }
        }
        string sdks = Directory.CreateDirectory(Path.Combine(own, "sdk")).FullName;
        if (sdk is not null)
        {
            Directory.CreateSymbolicLink(Path.Combine(sdks, sdk), Path.Combine(installation, "sdk", sdk));
        }
        return own;
    }

    /// <summary>A folder whose global.json's sdk paths name no folder holding the SDK it asks for, and whose errorMessage
    /// says what to do: workspace says that message, as dotnet does.</summary>
    private async Task A_folder_whose_global_json_paths_hold_no_sdk_it_takes_says_its_error_message()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' own place for the install script's SDK, %LOCALAPPDATA%\\Microsoft\\dotnet, follows no variable a test can set");
        (string home, string other) = Homes(linked: false);
        string folder = PathNames.Canonical(TestFolders.Create("paths-sdk-"));
        DeleteAtEnd(folder);
        const string Said = "Run ./restore.sh to install the SDK this repository builds with.";
        File.WriteAllText(Path.Combine(folder, "global.json"), $$"""{ "sdk": { "version": "{{TestProjects.Framework["net".Length..]}}.100", "paths": [ ".dotnet" ], "errorMessage": "{{Said}}" } }""");
        File.WriteAllText(Path.Combine(folder, "Lib.csproj"), TestProjects.Library());
        await using McpClient client = await Start(["--mcp", folder], environment: Apart(home, other, "/bin/sh"), languageServer: false);
        string workspace = Text(await Call(client, McpTools.IdeWorkspace));
        Assert.True(workspace.Contains(Said, StringComparison.Ordinal), $"With no SDK where global.json's paths look, workspace did not say its errorMessage: {workspace}");
    }

    /// <summary>A home of the test's own, its .dotnet a link to the tests' .NET where <paramref name="linked"/>, and another
    /// installation, holding an SDK no global.json asks for, whose dotnet names that SDK and nothing else.</summary>
    private (string Home, string Other) Homes(bool linked = true)
    {
        string home = PathNames.Canonical(TestFolders.Create("home-dotnet-"));
        DeleteAtEnd(home);
        if (linked)
        {
            File.CreateSymbolicLink(Path.Combine(home, ".dotnet"), Dotnet.Root());
        }
        string other = Path.Combine(home, "other-dotnet");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(other, "sdk", "1.0.100")).FullName, "dotnet.dll"), string.Empty);
        string dotnet = Path.Combine(other, "dotnet");
        File.WriteAllText(dotnet, "#!/bin/sh\necho 1.0.100\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(dotnet, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        return (home, other);
    }

    /// <summary>launchd's bare PATH, the home given, the shell, and DOTNET_ROOT naming the other installation, found first.</summary>
    private Dictionary<string, string?> Apart(string home, string other, string shell) => new(linked.Environment)
    {
        ["PATH"] = "/usr/bin:/bin:/usr/sbin:/sbin",
        ["HOME"] = home,
        ["SHELL"] = shell,
        [RuntimeVariables.Root] = other,
    };

    private async Task LoadsAsync(string home, string sdk)
    {
        string folder = PathNames.Canonical(TestFolders.Create("home-sdk-"));
        DeleteAtEnd(folder);
        File.WriteAllText(Path.Combine(folder, "global.json"), $$"""{ "sdk": { "version": "{{sdk}}", "rollForward": "disable" } }""");
        // The SDK's own framework, whose reference assemblies its packs hold: no restore downloads them.
        string framework = $"net{sdk.Split('.')[0]}.0";
        File.WriteAllText(Path.Combine(folder, "Lib.csproj"), TestProjects.Library().Replace($"<TargetFramework>{TestProjects.Framework}<", $"<TargetFramework>{framework}<", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(folder, "Greeter.cs"), "namespace Lib;\n\npublic class Greeter\n{\n}\n");
        Dictionary<string, string?> environment = new(linked.Environment)
        {
            ["PATH"] = "/usr/bin:/bin:/usr/sbin:/sbin",
            ["HOME"] = home,
        };
        await using McpClient client = await Start(["--mcp", folder], environment: environment);

        JsonElement workspace = await Call(client, McpTools.IdeWorkspace);
        JsonElement project = Assert.Single(workspace.GetProperty("projects").EnumerateArray());
        Assert.True(!workspace.TryGetProperty("sdkMissing", out _) && project.GetProperty("targetFrameworks").EnumerateArray().Select(f => f.GetString()).SequenceEqual([framework]),
            $"With the SDK {sdk} that global.json asks for in {home}/.dotnet alone, workspace answered: {workspace}");
        JsonElement found = Assert.Single((await Call(client, McpTools.CodeFindSymbol, new() { ["query"] = "Greeter" })).EnumerateArray());
        Assert.True(found.GetProperty("path").GetString() == "Greeter.cs",
            $"With the SDK {sdk} in {home}/.dotnet alone, the C# language server did not load the project's Greeter: {found}");
    }
}
