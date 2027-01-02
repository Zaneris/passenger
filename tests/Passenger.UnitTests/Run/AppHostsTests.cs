using System.Runtime.InteropServices;
using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.UnitTests.Run;

/// <summary>Whether a plan starts a project through its apphost, read from the evaluation's properties as they name a
/// project's output in a temporary folder: the SDK's own runtime identifier's apphost starts, naming the .NET it takes its
/// runtime from by the variable it reads first; another's runs under dotnet, saying why. And an apphost made to start
/// another assembly, its name written where the SDK wrote the build's.</summary>
public sealed class AppHostsTests : IDisposable
{
    private readonly string root = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void A_project_starts_through_its_apphost_where_the_SDKs_own_machine_runs_it_naming_the_NET_it_takes_else_under_dotnet_saying_why() => Cases.All(
        ("a framework dependent apphost for the sdks own machine starts naming the net of its processor", A_framework_dependent_apphost_for_the_sdks_own_machine_starts_naming_the_net_of_its_processor),
        ("a self contained apphost and one for the portable identifier of a distributions sdk start too", A_self_contained_apphost_and_one_for_the_portable_identifier_of_a_distributions_sdk_start_too),
        ("an apphost for another processor or system leaves its assembly to dotnet saying which it is built for", An_apphost_for_another_processor_or_system_leaves_its_assembly_to_dotnet_saying_which_it_is_built_for),
        ("a win x86 apphost under a 64 bit windows sdk starts on the x86 net", () => Cases.Each<string>(
        [
            "win-x64",
        ], A_win_x86_apphost_under_a_64_bit_windows_sdk_starts_on_the_x86_net)),
        ("an x64 apphost starts on the x64 net where an arm64 machine runs x64 programs and nowhere else", () => Cases.Each<(string Runtime, string Sdk, Architecture? Emulated)>(
        [
            ("win-x64", "win-arm64", Architecture.X64),
            ("osx-x64", "osx-arm64", Architecture.X64),
            ("win-x86", "win-arm64", Architecture.X86),
            ("linux-x64", "linux-arm64", null),
            ("osx-x64", "win-arm64", null),
            ("win-x64", "osx-arm64", null),
            ("win-arm64", "win-x64", null),
            ("osx-arm64", "osx-x64", null),
        ], row => An_x64_apphost_starts_on_the_x64_net_where_an_arm64_machine_runs_x64_programs_and_nowhere_else(row.Runtime, row.Sdk, row.Emulated))),
        ("an x64 assembly beside an apphost of apple silicons own runs under the x64 dotnet", An_x64_assembly_beside_an_apphost_of_Apple_silicons_own_runs_under_the_x64_dotnet),
        ("a build no NET of the machine loads is refused, by its processor or the runtime it carries, and any other left to run", () => Cases.Each<(string Sdk, string? Runtime, string? Target, bool Contained, bool Refused)>(
        [
            ("osx-arm64", "linux-arm64", "arm64", true, true),
            ("osx-arm64", "linux-arm64", "arm64", false, false),
            ("osx-arm64", "linux-x64", "x64", true, true),
            ("osx-arm64", "osx-x64", "x64", true, false),
            ("osx-arm64", null, "x64", false, false),
            ("linux-arm64", "linux-x64", "x64", false, true),
            ("linux-arm64", null, "x64", false, true),
            ("linux-arm64", "linux-x64", "AnyCPU", false, false),
            ("win-x64", null, "ARM64", false, true),
            ("win-x64", "linux-x64", "x64", false, false),
            ("win-x64", null, "x86", false, false),
            ("win-arm64", "win-x64", "x64", true, false),
            ("win-x64", "android-arm64", "arm64", true, false),
            ("win-x64", "browser-wasm", "AnyCPU", true, false),
            ("linux-x64", null, null, false, false),
        ], row => A_build_no_NET_of_the_machine_loads_is_refused(row.Sdk, row.Runtime, row.Target, row.Contained, row.Refused))),
        ("an assembly named with dots has its apphost beside it and another program or dotnet is none", An_assembly_named_with_dots_has_its_apphost_beside_it_and_another_program_or_dotnet_is_none),
        ("the variable an apphost reads first is its processors from net 6 and the shared one before", () => Cases.Each<(string, string, string)>(
        [
            ("osx-arm64", "v11.0", "DOTNET_ROOT_ARM64"),
            ("osx-x64", "v5.0", RuntimeVariables.Root),
            ("win-x86", "v3.1", RuntimeVariables.RootX86),
        ], row => The_variable_an_apphost_reads_first_is_its_processors_from_net_6_and_the_shared_one_before(row.Item1, row.Item2, row.Item3))),
        ("an apphost starts another assembly with its name written where the sdk wrote the builds and nowhere else", An_apphost_starts_another_assembly_with_its_name_written_where_the_sdk_wrote_the_builds_and_nowhere_else));

    private void A_framework_dependent_apphost_for_the_sdks_own_machine_starts_naming_the_net_of_its_processor()
    {
        (AppHost? host, string? why) = AppHosts.Of(Evaluated("Hello", runtime: null, defaultHost: "osx-arm64"), Target("Hello"));
        Assert.True(host == new AppHost(Path.Combine(root, "Hello"), "DOTNET_ROOT_ARM64") && why is null,
            $"The apphost of the SDK's own osx-arm64 read as {host?.ToString() ?? "none"} ({why}), so Run would lose the program's manifest, icon and name to dotnet");
    }

    private void A_self_contained_apphost_and_one_for_the_portable_identifier_of_a_distributions_sdk_start_too()
    {
        (AppHost? contained, _) = AppHosts.Of(Evaluated("Hello.exe", runtime: "win-x64", defaultHost: null, sdk: "win-x64"), Target("Hello"));
        (AppHost? portable, _) = AppHosts.Of(Evaluated("Hello", runtime: "linux-x64", defaultHost: null, sdk: "fedora.40-x64", portable: "linux-x64"), Target("Hello"));
        Assert.True(contained == new AppHost(Path.Combine(root, "Hello.exe"), "DOTNET_ROOT_X64") && portable == new AppHost(Path.Combine(root, "Hello"), "DOTNET_ROOT_X64"),
            $"An apphost for the SDK's own machine did not start: {contained?.ToString() ?? "none"} for win-x64, {portable?.ToString() ?? "none"} for linux-x64 under a fedora.40-x64 SDK");
    }

    private void An_apphost_for_another_processor_or_system_leaves_its_assembly_to_dotnet_saying_which_it_is_built_for()
    {
        (AppHost? emulated, string? why) = AppHosts.Of(Evaluated("Hello", runtime: "linux-x64", defaultHost: null), Target("Hello"));
        (AppHost? linux, string? elsewhere) = AppHosts.Of(Evaluated("Hello", runtime: "linux-arm64", defaultHost: null), Target("Hello"));
        (AppHost? arm, string? onX64) = AppHosts.Of(Evaluated("Hello.exe", runtime: "win-arm64", defaultHost: null, sdk: "win-x64"), Target("Hello"));
        Assert.True(emulated is null && linux is null && arm is null, "An apphost for another machine started, which the .NET Passenger builds with does not run");
        Assert.True(why?.Contains("linux-x64", StringComparison.Ordinal) == true && elsewhere?.Contains("linux-arm64", StringComparison.Ordinal) == true
            && onX64?.Contains("win-arm64", StringComparison.Ordinal) == true, $"The run says nothing of why it is no apphost's: {why} / {elsewhere} / {onX64}");
    }

    /// <summary>By its RuntimeIdentifier, and by the apphost the SDK makes for a PlatformTarget alone; one the machine does
    /// not run is left to dotnet, saying why.</summary>
    private void An_x64_apphost_starts_on_the_x64_net_where_an_arm64_machine_runs_x64_programs_and_nowhere_else(string runtime, string sdk, Architecture? emulated)
    {
        string command = runtime.StartsWith("win", StringComparison.Ordinal) ? "Hello.exe" : "Hello";
        foreach (Dictionary<string, string> evaluated in (Dictionary<string, string>[])[Evaluated(command, runtime, defaultHost: null, sdk: sdk), Evaluated(command, runtime: null, defaultHost: runtime, sdk: sdk)])
        {
            (AppHost? host, string? why) = AppHosts.Of(evaluated, Target("Hello"));
            AppHost? expected = emulated is null ? null : new AppHost(Path.Combine(root, command), RuntimeVariables.RootFor(emulated is Architecture.X86 ? "x86" : "x64"), emulated);
            Assert.True(host == expected && why is null == emulated is not null,
                $"A {runtime} apphost under a {sdk} SDK read as {host?.ToString() ?? "none"} ({why}), where it is to be {expected?.ToString() ?? "none"}: the wrong .NET cannot load its assembly");
        }
    }

    /// <summary>What a Mac's SDK gives PlatformTarget x64 with no RuntimeIdentifier: its own apphost beside an x64 assembly.</summary>
    private void An_x64_assembly_beside_an_apphost_of_Apple_silicons_own_runs_under_the_x64_dotnet()
    {
        Dictionary<string, string> evaluated = Evaluated("Hello", runtime: null, defaultHost: "osx-arm64");
        evaluated[MSBuildNames.PlatformTarget] = "x64";
        (AppHost? host, string? why) = AppHosts.Of(evaluated, Target("Hello"));
        Assert.True(host is null && why is not null && X64Programs.Builds(evaluated), $"The Arm64 apphost was to start an x64 assembly, {host}, which its .NET cannot load");
        evaluated[MSBuildNames.PlatformTarget] = "AnyCPU";
        Assert.True(AppHosts.Of(evaluated, Target("Hello")).Started is not null && !X64Programs.Builds(evaluated), "An assembly for any processor lost its apphost");
    }

    private void A_build_no_NET_of_the_machine_loads_is_refused(string sdk, string? runtime, string? target, bool contained, bool refused)
    {
        Dictionary<string, string> evaluated = Evaluated("Hello", runtime, defaultHost: sdk, sdk: sdk);
        evaluated[MSBuildNames.PlatformTarget] = target ?? string.Empty;
        evaluated[MSBuildNames.SelfContained] = contained ? "true" : "false";
        Assert.Equal(refused ? (runtime ?? target!.ToLowerInvariant(), sdk) : null, AppHosts.NotHere(evaluated));
    }

    private void A_win_x86_apphost_under_a_64_bit_windows_sdk_starts_on_the_x86_net(string sdk)
    {
        (AppHost? x86, string? why) = AppHosts.Of(Evaluated("Plate.exe", runtime: null, defaultHost: "win-x86", sdk: sdk), Target("Plate"));
        Assert.True(x86 == new AppHost(Path.Combine(root, "Plate.exe"), "DOTNET_ROOT_X86", Architecture.X86) && why is null,
            $"A win-x86 apphost under a {sdk} SDK read as {x86?.ToString() ?? "none"} ({why}), so its 32-bit assembly would go to a 64-bit dotnet, which cannot load it");
        (AppHost? own, _) = AppHosts.Of(Evaluated("Plate.exe", runtime: null, defaultHost: "win-x86", sdk: "win-x86"), Target("Plate"));
        Assert.True(own is { Emulated: null }, $"The apphost of an x86 SDK's own machine read as {own?.ToString() ?? "none"}, where it starts on that SDK's .NET");
    }

    private void An_assembly_named_with_dots_has_its_apphost_beside_it_and_another_program_or_dotnet_is_none()
    {
        (AppHost? dotted, _) = AppHosts.Of(Evaluated("My.Game", runtime: null, defaultHost: "osx-arm64"), Target("My.Game"));
        Assert.True(dotted is { } host && host.Program == Path.Combine(root, "My.Game"), $"My.Game's apphost read as {dotted?.ToString() ?? "none"}");
        Assert.True(AppHosts.Is(Path.Combine(root, "My.Game.exe"), Target("My.Game")), "My.Game.exe was not read as My.Game.dll's apphost on Windows");
        Assert.False(AppHosts.Is(Path.Combine(root, "My"), Target("My.Game")), "A program named as the assembly's first word was read as its apphost");
        Assert.False(AppHosts.Is(Path.Combine(root, "elsewhere", "My.Game"), Target("My.Game")), "A program of another folder was read as the assembly's apphost");
        Dictionary<string, string> underDotnet = Evaluated("My.Game", runtime: null, defaultHost: "osx-arm64");
        underDotnet[MSBuildNames.RunCommand] = "dotnet";
        Assert.Equal((null, null), AppHosts.Of(underDotnet, Target("My.Game")));
    }

    private void The_variable_an_apphost_reads_first_is_its_processors_from_net_6_and_the_shared_one_before(string runtime, string framework, string variable) =>
        Assert.Equal(variable, AppHosts.RootVariable(runtime, framework));

    /// <summary>An apphost's bytes as the SDK writes them for FormsTreeApp.dll: its name, then zeros to the 1024 bytes kept for
    /// it, between other bytes, and the name once more where a resource writes it with more after it.</summary>
    private void An_apphost_starts_another_assembly_with_its_name_written_where_the_sdk_wrote_the_builds_and_nowhere_else()
    {
        byte[] resource = [.. "OriginalFilename FormsTreeApp.dll version"u8];
        byte[] room = new byte[1024];
        "FormsTreeApp.dll"u8.CopyTo(room);
        byte[] apphost = [.. "MZ header"u8, .. resource, .. room, .. "code after"u8];
        byte[] made = AppHosts.Retargeted(apphost, "FormsTreeApp.dll", "Passenger.WinFormsDesigner.dll")
            ?? throw new Xunit.Sdk.XunitException("The apphost's name of FormsTreeApp.dll was not found where the SDK writes it");
        byte[] expected = new byte[1024];
        "Passenger.WinFormsDesigner.dll"u8.CopyTo(expected);
        Assert.Equal([.. "MZ header"u8, .. resource, .. expected, .. "code after"u8], made);
        Assert.Null(AppHosts.Retargeted(apphost, "Other.dll", "Passenger.WinFormsDesigner.dll"));
        Assert.Null(AppHosts.Retargeted([.. room, .. room], "FormsTreeApp.dll", "Passenger.WinFormsDesigner.dll"));
        Assert.Null(AppHosts.Retargeted(apphost, "FormsTreeApp.dll", new string('a', 1024)));
    }

    /// <summary>An evaluation of a project building into the test's folder, its RunCommand <paramref name="command"/> there,
    /// for <paramref name="runtime"/> or of none (its apphost for <paramref name="defaultHost"/>), under an SDK of
    /// <paramref name="sdk"/> (<paramref name="portable"/> its portable identifier where another).</summary>
    private Dictionary<string, string> Evaluated(string command, string? runtime, string? defaultHost, string sdk = "osx-arm64", string? portable = null)
    {
        Dictionary<string, string> properties = new(StringComparer.OrdinalIgnoreCase)
        {
            [MSBuildNames.RunCommand] = Path.Combine(root, command),
            [MSBuildNames.NETCoreSdkRuntimeIdentifier] = sdk,
            [MSBuildNames.NETCoreSdkPortableRuntimeIdentifier] = portable ?? sdk,
            [MSBuildNames.TargetFrameworkVersion] = "v11.0",
        };
        if (runtime is not null)
        {
            properties[MSBuildNames.RuntimeIdentifier] = runtime;
        }
        if (defaultHost is not null)
        {
            properties[MSBuildNames.DefaultAppHostRuntimeIdentifier] = defaultHost;
        }
        return properties;
    }

    private string Target(string assembly) => Path.Combine(root, assembly + ".dll");
}
