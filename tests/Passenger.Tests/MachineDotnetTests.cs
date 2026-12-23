using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.App.Updates;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Passenger on a machine whose .NET is none of its own: with none found, by Passenger's search or on the PATH
/// its helpers are given, Roslyn's server still starts and colours a lone C# file, its runtime's diagnostic port where
/// the profiler reads its counters though its temporary folder is its own; with only the .NET 8 SDK, a .NET 8
/// project loads, completes, builds, runs and debugs, Passenger's helpers running on the runtime Passenger runs on; an x64
/// Passenger the system translates, with no SDK it loads, offers Passenger for this computer and names the x64 SDK; a .NET
/// 11 project the first .NET found cannot build takes a newer one found after it. It changes what Passenger finds and the
/// process's PATH and DOTNET_ROOT, so it runs alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS]
public sealed class MachineDotnetTests : IDisposable
{
    /// <summary>A folder holding the .NET 8 SDK alone (Microsoft's archive unpacked), for the test of a machine with it only.</summary>
    [IdentifierHome]
    private const string Dotnet8Variable = "PASSENGER_TEST_DOTNET8";

    private static readonly string DotnetName = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";

    private readonly string folder = PathNames.Canonical(TestFolders.Create("machine-dotnet-"));
    private readonly string? path = Environment.GetEnvironmentVariable("PATH");
    private readonly string? root = Environment.GetEnvironmentVariable(RuntimeVariables.Root);

    public void Dispose()
    {
        Dotnet.HostSearch = null;
        Dotnet.PlacesStandIn = null;
        Dotnet.TranslatedStandIn = null;
        Dotnet.ForgetSdks();
        Environment.SetEnvironmentVariable("PATH", path);
        Environment.SetEnvironmentVariable(RuntimeVariables.Root, root);
        TestFolders.Delete(folder);
    }

    /// <summary>Passenger's search finding <paramref name="found"/> (none, throwing as the search does), the PATH holding no
    /// dotnet but it, and DOTNET_ROOT its folder.</summary>
    private void Find(string? found)
    {
        Dotnet.HostSearch = () => found ?? throw new FileNotFoundException("No .NET command line found: install the .NET SDK, or set DOTNET_ROOT to where it is.");
        Environment.SetEnvironmentVariable("PATH", string.Join(Path.PathSeparator, found is null ? Others() : Others().Prepend(Path.GetDirectoryName(found)!)));
        Environment.SetEnvironmentVariable(RuntimeVariables.Root, found is null ? null : Path.GetDirectoryName(found));
    }

    /// <summary>The folders of the PATH the test began with that hold no dotnet.</summary>
    private IEnumerable<string> Others() => (path ?? string.Empty).Split(Path.PathSeparator).Where(at => at.Length > 0 && !File.Exists(Path.Combine(at, DotnetName)));

    /// <summary>With no dotnet found the language server still colours a lone file, and a Passenger translated by
    /// Rosetta says it needs an x64 SDK, offering this computer's download and nothing else, as one
    /// flow, each step the check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void The_language_server_and_a_translated_Passenger_need_only_the_dotnet_they_can_load()
    {
        Flow.StepApart<MachineDotnetTests>("with no dotnet found the language server starts and colours a lone cs file", t => t.With_no_dotnet_found_the_language_server_starts_and_colours_a_lone_cs_file());
        Flow.StepApart<MachineDotnetTests>("the language server's runtime keeps its diagnostic port where the profiler reads its counters", t => t.The_language_servers_runtime_keeps_its_diagnostic_port_where_the_profiler_reads_its_counters());
        Flow.StepApart<MachineDotnetTests>("a translated passenger whose only sdk is the systems own says in the window that it needs an x64 one", t => t.A_translated_passenger_whose_only_sdk_is_the_systems_own_says_in_the_window_that_it_needs_an_x64_one());
        Flow.StepApart<MachineDotnetTests>("a translated passenger whose x64 dotnet holds a runtime alone beside the systems own sdk offers this computers download", t => t.A_translated_passenger_whose_x64_dotnet_holds_a_runtime_alone_beside_the_systems_own_sdk_offers_this_computers_download());
        Flow.StepApart<MachineDotnetTests>("a translated passenger with no dotnet offers this computers download and nothing else", t => t.A_translated_passenger_with_no_dotnet_offers_this_computers_download_and_nothing_else());
        Flow.StepApart<MachineDotnetTests>("a net 11 project the first dotnet found cannot build loads builds and runs with the newer one found after it", t => t.A_net_11_project_the_first_dotnet_found_cannot_build_loads_builds_and_runs_with_the_newer_one_found_after_it());
    }

    private void With_no_dotnet_found_the_language_server_starts_and_colours_a_lone_cs_file()
    {
        Find(null);
        TestFolders.Write(folder, "Hello.cs", "var greeting = \"hi\";\n\n");
        MainWindow window = Ui.OpenFolder(folder);
        window.OpenFile("Hello.cs");
        Ui.WaitFor(() => window.CSharpService is { IsReady: true }, () => $"the language server to start with no .NET ({window.CSharpService?.State})", TimeSpan.FromMinutes(2));
        int server = window.CSharpService!.Session!.Server.ProcessId;
        Ui.WaitFor(() => Ui.IdeLog().Contains($"(process {server}) gave an open file its colours", StringComparison.Ordinal), "the lone file's colours from the server");
        window.Close();
    }

    /// <summary>The server's temporary folder is its own, a path too long for a socket's beside macOS's own: its runtime's
    /// diagnostic socket is made where the temporary folder it started with says, as every .NET program's, and the
    /// profiler's session there hears the runtime's counters.</summary>
    private void The_language_servers_runtime_keeps_its_diagnostic_port_where_the_profiler_reads_its_counters()
    {
        TestFolders.Write(folder, "Hello.cs", "var greeting = \"hi\";\n\n");
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile("Hello.cs");
            Ui.WaitFor(() => window.CSharpService is { IsReady: true }, () => $"the language server to start ({window.CSharpService?.State})", TimeSpan.FromMinutes(2));
            int server = window.CSharpService!.Session!.Server.ProcessId;
            if (!OperatingSystem.IsWindows())
            {
                string? socket = RuntimeFiles.Of(server)?.Socket;
                Assert.True(socket is not null && File.Exists(socket) && PathNames.Same(Path.GetDirectoryName(socket)!, Path.TrimEndingDirectorySeparator(Path.GetTempPath())),
                    $"The language server's runtime (process {server}) made no diagnostic socket in the temporary folder it started with, {Path.GetTempPath()}, "
                    + $"where the diagnostics tools look for it ({socket ?? "unread"}): nothing can profile or count it");
            }
            int heard = 0;
            Passenger.Profiler.MetricsHeard counters = new(readings => Interlocked.Add(ref heard, readings.Count), _ => { }, _ => { });
            Passenger.Profiler.LiveMetrics live = Ui.Await(Passenger.Profiler.LiveMetrics.AttachAsync(server, ["System.Runtime"], counters), "the profiler's session at the language server's diagnostic port");
            try
            {
                Ui.WaitFor(() => Volatile.Read(ref heard) > 0, "the language server's runtime counters at its diagnostic port");
            }
            finally
            {
                Ui.Await(live.DisposeAsync().AsTask(), "the profiler's session to end");
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void With_only_the_dotnet_8_sdk_a_net_8_console_project_loads_completes_builds_runs_and_stops_at_a_breakpoint()
    {
        string? eight = Environment.GetEnvironmentVariable(Dotnet8Variable);
        Assert.SkipWhen(eight is not { Length: > 0 } || !File.Exists(Path.Combine(eight, DotnetName)),
            $"{Dotnet8Variable} names no folder holding the .NET 8 SDK alone (Microsoft's archive of it, unpacked)");
        Find(Path.Combine(PathNames.Canonical(eight), DotnetName));
        TestFolders.Write(folder, "Eight.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n"
            + "    <TargetFramework>net8.0</TargetFramework>\n    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Program.cs", "int total = 0;\nfor (int i = 1; i <= 3; i++)\n{\n    total += i;\n}\nConsole.WriteLine($\"total {total}\");\n\n");
        // From its own folder: the repository's global.json asks for an SDK the .NET 8 one alone can't be.
        Restore.Run(folder, from: folder);
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile("Program.cs");
            Ui.WaitFor(() => window.CSharpService is { IsReady: true }, () => $"the language server to load Eight.csproj ({window.CSharpService?.State})", TimeSpan.FromMinutes(2));
            Assert.True(window.Projects.Single().IsEvaluated, $"Eight.csproj was not evaluated with the .NET 8 SDK: {Ui.Said(window)}");
            Completes(window, "Console.WriteLine($\"total {total}\");\n");

            Ui.Launched(window, window.RunAsync(), "Eight to build and run with the .NET 8 SDK", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "Eight to finish", TimeSpan.FromMinutes(2));
            Assert.Contains("total 6", Output(window), StringComparison.Ordinal);

            window.Debugger.Breakpoints.Toggle(Path.Combine(folder, "Program.cs"), 3);
            Ui.Launched(window, window.DebugAsync(), "Eight to start under the debugger", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Debugger.Stop is not null || window.Debugger.Session?.State == DebugState.Ended, "Eight to stop at its breakpoint", TimeSpan.FromMinutes(1));
            Assert.True(window.Debugger.Stop?.Top is { Line: 4 }, $"Eight did not stop at line 4 but at {window.Debugger.Stop?.Top?.Source?.Path}:{window.Debugger.Stop?.Top?.Line} ({window.Status})");
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
            window.Close();
        }
    }

    /// <summary>An x64 Passenger the system translates (Rosetta, Windows' emulation) whose only .NET SDK is built for the
    /// system's own processor, whose MSBuild its project host would end loading, says in the banner and the status bar that
    /// it needs an x64 SDK and that the system's own build of Passenger suits the computer.</summary>
    private void A_translated_passenger_whose_only_sdk_is_the_systems_own_says_in_the_window_that_it_needs_an_x64_one()
    {
        string arm = Installation("arm64", 0x0100000C, "11.0.100");
        Find(Path.Combine(arm, DotnetName));
        Dotnet.TranslatedStandIn = true;
        string app = App();
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
        window.Show();
        try
        {
            window.OpenFolder(app);
            Ui.WaitFor(() => window.DotnetSaid == Refusals.OnlyNativeSdk.Shown && window.Status == Refusals.OnlyNativeSdk.Shown,
                () => $"the banner and the status bar to say an x64 SDK is needed; the banner says \"{window.DotnetSaid}\" and the status bar \"{window.Status}\"");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>An x64 Passenger the system translates whose x64 .NET beside the system's own holds a runtime alone, where
    /// the system's own holds an SDK, says that it needs an x64 SDK and that Passenger for this computer's processor suits
    /// it, in the banner, the status bar and the refusals of what needs an SDK, never that only a runtime is installed; the
    /// banner's link and a click on the status bar download that Passenger.</summary>
    private void A_translated_passenger_whose_x64_dotnet_holds_a_runtime_alone_beside_the_systems_own_sdk_offers_this_computers_download()
    {
        string x64 = Installation("x64", 0x01000007);
        string systems = Installation("arm64", 0x0100000C, "11.0.100");
        // Found first, as the x64 installation is beside the system's own; the system's own where the installers put it.
        Find(Path.Combine(x64, DotnetName));
        Dotnet.HostSearch = null;
        Dotnet.PlacesStandIn = [Path.Combine(systems, DotnetName)];
        Dotnet.TranslatedStandIn = true;
        Dotnet.ForgetSdks();
        string app = App();
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
        window.Show();
        try
        {
            window.OpenFolder(app);
            Ui.WaitFor(() => window.DotnetSaid == Refusals.OnlyNativeSdk.Shown && window.Status == Refusals.OnlyNativeSdk.Shown,
                () => $"the banner and the status bar to say an x64 SDK is needed; the banner says \"{window.DotnetSaid}\" and the status bar \"{window.Status}\"");
            Assert.True(window.DotnetWant is { Lack: DotnetLack.OtherProcessor } want && want.SystemsOwn == systems,
                $"The window took the want for {window.DotnetWant.Lack}, the system's own SDK in {window.DotnetWant.SystemsOwn}");
            Assert.True(window.Session.Models.MissingSdk is { ForOtherProcessor: true } refused && refused.Said.Contains(x64, StringComparison.Ordinal),
                $"The project host refused the folder saying: {window.Session.Models.MissingSdk?.Said}");
            Assert.Equal(Refusals.OnlyNativeSdk.Shown, window.Actions.WhyNot(AppActions.Build, window.Actions.Context())?.Shown);
            string? told = Ui.Await(new App.Mcp.PassengerTools(window).GetWorkspace(), "an agent's workspace").SdkMissing;
            Assert.True(told is not null && told.StartsWith(Refusals.OnlyNativeSdk.Shown, StringComparison.Ordinal) && told.Contains(Releases.ThisSystemsDownload.AbsoluteUri, StringComparison.Ordinal),
                $"An agent's workspace said of .NET: {told}");

            Ui.ClickButton(window, OperatingSystem.IsMacOS() ? "Download Passenger for Apple Silicon" : "Download Passenger for Arm64");
            Assert.Equal(Releases.ThisSystemsDownload, Assert.Single(window.Browsed));
            Assert.Equal("download the Passenger built for this computer", window.StatusPlace?.Name.English);
            window.StatusPlace!.Go();
            Assert.Equal([Releases.ThisSystemsDownload, Releases.ThisSystemsDownload], window.Browsed);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>An x64 Passenger the system translates on a computer with no .NET at all says, in the banner and the status
    /// bar, that it loads projects only with an x64 SDK and that Passenger for this computer suits it, whose link and a click
    /// on the status bar download it, the banner offering nothing else; an agent's workspace says the want with the
    /// download's address.</summary>
    private void A_translated_passenger_with_no_dotnet_offers_this_computers_download_and_nothing_else()
    {
        Find(null);
        Dotnet.TranslatedStandIn = true;
        string app = App();
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
        window.Show();
        try
        {
            window.OpenFolder(app);
            string said = Refusals.TranslatedWithoutSdk(null).Shown;
            Ui.WaitFor(() => window.DotnetSaid == said && window.Status == said,
                () => $"the banner and the status bar to say Passenger for this computer suits it; the banner says \"{window.DotnetSaid}\" and the status bar \"{window.Status}\"");
            Assert.True(window.DotnetWant is { Lack: DotnetLack.OtherProcessor, Root: null, SystemsOwn: null },
                $"The window took the want for {window.DotnetWant.Lack} of {window.DotnetWant.Root}, the system's own SDK in {window.DotnetWant.SystemsOwn}");
            string[] links = BannerLinks(window);
            Assert.True(links.Contains(SystemsOwnLink) && !links.Contains("Install .NET SDK…") && !links.Contains("Download Page"),
                $"The window offers [{string.Join(", ", links)}], where Passenger for this computer alone is Passenger's to offer");
            ActionContext here = window.Actions.Context();
            Assert.Equal(said, window.Actions.WhyNot(AppActions.Build, here)?.Shown);
            Assert.Equal(said, window.Actions.WhyNot(AppActions.NewSolution, here)?.Shown);
            string? told = Ui.Await(new App.Mcp.PassengerTools(window).GetWorkspace(), "an agent's workspace").SdkMissing;
            Assert.True(told is not null && told.StartsWith(said, StringComparison.Ordinal) && told.Contains(Releases.ThisSystemsDownload.AbsoluteUri, StringComparison.Ordinal),
                $"An agent's workspace said of .NET: {told}");

            Ui.ClickButton(window, SystemsOwnLink);
            Assert.Equal(Releases.ThisSystemsDownload, Assert.Single(window.Browsed));
            Assert.Equal("download the Passenger built for this computer", window.StatusPlace?.Name.English);
            window.StatusPlace!.Go();
            Assert.Equal([Releases.ThisSystemsDownload, Releases.ThisSystemsDownload], window.Browsed);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A .NET 11 project where the first .NET found is the system's older one and the person's newer one is found
    /// after it, as Fedora's dnf and dotnet-install.sh leave them to a start without the shell's environment (the PATH
    /// naming the system's dotnet alone, no DOTNET_ROOT, the installers' places the system's then the home's): its
    /// projects take the person's .NET, whose SDK builds them, and load, build and run with it, the window never saying
    /// they need an SDK (#3410). Each installation is made of the machine's own SDKs, runtimes and packs.</summary>
    private void A_net_11_project_the_first_dotnet_found_cannot_build_loads_builds_and_runs_with_the_newer_one_found_after_it()
    {
        Version eleven = new(11, 0);
        string[] places = [Dotnet.Root(), .. OperatingSystem.IsLinux() ? Dotnet.LinuxFolders : []];
        (string Root, string Sdk)[] held = [.. places.Where(Directory.Exists).Distinct(PathNames.Comparer).SelectMany(root => DotnetInstallation.Read(root).Sdks.Select(sdk => (root, sdk)))];
        (string Root, string Sdk) newer = held.FirstOrDefault(h => Dotnet.ChannelOf(h.Sdk) >= eleven);
        (string Root, string Sdk) older = held.FirstOrDefault(h => Dotnet.ChannelOf(h.Sdk) is { } channel && channel < eleven);
        Assert.SkipWhen(newer.Sdk is null || older.Sdk is null,
            $"No .NET installed here holds both a .NET 11 SDK and an older one to stand for the person's and the system's: [{string.Join(", ", held.Select(h => $"{h.Sdk} in {h.Root}"))}]");
        string systems = Installed(Path.Combine("usr", "lib64", "dotnet"), older);
        string persons = Installed(Path.Combine("home", ".dotnet"), newer);
        string bin = Directory.CreateDirectory(Path.Combine(folder, "usr", "bin")).FullName;
        Link(() => File.CreateSymbolicLink(Path.Combine(bin, DotnetName), Path.Combine(systems, DotnetName)));
        Dotnet.HostSearch = null;
        Dotnet.PlacesStandIn = [Path.Combine(systems, DotnetName), Path.Combine(persons, DotnetName)];
        Environment.SetEnvironmentVariable("PATH", string.Join(Path.PathSeparator, Others().Prepend(bin)));
        Environment.SetEnvironmentVariable(RuntimeVariables.Root, null);
        Dotnet.ForgetSdks();
        string app = App();
        TestFolders.Write(app, "Program.cs", "System.Console.WriteLine($\"on .NET {System.Environment.Version.Major}\");\n");
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
        window.Show();
        try
        {
            window.OpenFolder(app);
            bool wanted = false;
            Ui.WaitFor(() =>
            {
                wanted |= window.DotnetWant.Lack == DotnetLack.OlderThanProject;
                return window.Session.Models.SdkVersion == newer.Sdk && window.Projects.Single().IsEvaluated && window.DotnetWant.Lack != DotnetLack.OlderThanProject;
            }, () => $"App.csproj evaluated with the .NET SDK {newer.Sdk} of the person's .NET, not {window.Session.Models.SdkVersion}, the window's want {window.DotnetWant.Lack}");
            Assert.False(wanted, $"The window said the project needs a newer .NET SDK while the person's .NET, whose SDK {newer.Sdk} builds it, was taken");
            Assert.True(PathNames.Same(Dotnet.Root(app), persons), $"The folder's projects take the .NET in {Dotnet.Root(app)}, not the person's in {persons}, whose SDK builds them");

            Ui.Launched(window, window.RunAsync(), "App to build and run with the person's .NET", TimeSpan.FromMinutes(2));
            string finished = LaunchWords.ProcessFinished(ExitCodes.Words(0)).Shown;
            Ui.WaitFor(() => Output(window).Contains(finished, StringComparison.Ordinal), () => $"App to build and run to its end: {Output(window)}", TimeSpan.FromMinutes(2));
            Assert.Contains("on .NET 11", Output(window), StringComparison.Ordinal);
            Assert.NotEqual(DotnetLack.OlderThanProject, window.DotnetWant.Lack);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>An installation in the test's folder holding the SDK <paramref name="held"/> names, its dotnet a copy of the
    /// one in the installation holding it and the rest of that installation's folders linked; its folder.</summary>
    private string Installed(string name, (string Root, string Sdk) held)
    {
        string root = Directory.CreateDirectory(Path.Combine(folder, name)).FullName;
        File.Copy(Path.Combine(held.Root, DotnetName), Path.Combine(root, DotnetName));
        foreach (string part in Directory.EnumerateDirectories(held.Root).Select(Path.GetFileName).OfType<string>().Where(p => p != "sdk"))
        {
            Link(() => Directory.CreateSymbolicLink(Path.Combine(root, part), Path.Combine(held.Root, part)));
        }
        Link(() => Directory.CreateSymbolicLink(Path.Combine(Directory.CreateDirectory(Path.Combine(root, "sdk")).FullName, held.Sdk), Path.Combine(held.Root, "sdk", held.Sdk)));
        return root;
    }

    /// <summary>Makes a link, skipping the test where Windows lets this user make none.</summary>
    private static void Link(Func<FileSystemInfo> make)
    {
        try
        {
            make();
        }
        catch (Exception refused) when (OperatingSystem.IsWindows() && refused is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"Windows lets this user make no symlink: {refused.Message}");
        }
    }

    /// <summary>The banner's link to Passenger for the system's own processor.</summary>
    private static string SystemsOwnLink => OperatingSystem.IsMacOS() ? "Download Passenger for Apple Silicon" : "Download Passenger for Arm64";

    /// <summary>The words of every button the window shows, the banner's links among them.</summary>
    private static string[] BannerLinks(MainWindow window) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => b.Content).OfType<string>()];

    /// <summary>A console project of .NET 11 in the test's folder; its folder.</summary>
    private string App()
    {
        string app = Path.Combine(folder, "app");
        TestFolders.Write(app, "App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n"
            + "    <TargetFramework>net11.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(app, "Program.cs", "System.Console.WriteLine(1);\n");
        return app;
    }

    /// <summary>An installation in the test's folder whose dotnet is a Mach-O program of <paramref name="cpu"/>, holding
    /// the runtime 11.0.0 and these SDKs; its folder.</summary>
    private string Installation(string name, int cpu, params string[] sdks)
    {
        string root = Path.Combine(folder, name);
        byte[] program = new byte[64];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(program, 0xFEEDFACF);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(program.AsSpan(4), cpu);
        Directory.CreateDirectory(Path.Combine(root, "shared", "Microsoft.NETCore.App", "11.0.0"));
        StandInProgram.Write(Path.Combine(root, DotnetName), program);
        foreach (string sdk in sdks)
        {
            TestFolders.Write(root, $"sdk/{sdk}/dotnet.dll", string.Empty);
            TestFolders.Write(root, $"sdk/{sdk}/dotnet.runtimeconfig.json",
                "{ \"runtimeOptions\": { \"tfm\": \"net11.0\", \"framework\": { \"name\": \"Microsoft.NETCore.App\", \"version\": \"11.0.0\" } } }\n");
        }
        return root;
    }

    /// <summary>Console's members are offered after its dot, typed on a line of its own after <paramref name="after"/>, the
    /// line then made a whole statement, so the program still builds.</summary>
    private static void Completes(MainWindow window, string after)
    {
        Ui.PlaceAfter(window.EditorArea.CodeEditor, after);
        window.KeyTextInput("System.Console");
        window.KeyTextInput(".");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("WriteLine"),
            () => $"Console's members after its dot, where the list shows [{string.Join(", ", window.Assist.CompletionLabels.Take(8))}]");
        Ui.Press(window, "ESCAPE");
        Typing.Replace(window, "System.Console.", "System.Console.WriteLine(\"completed\");");
    }

    private static string Output(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();
}
