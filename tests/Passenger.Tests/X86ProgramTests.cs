using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.App.Updates;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;
using Passenger.Inspector;
using Passenger.Text;
using Debuggees = Passenger.Tests.Debugging.Helpers.Debuggees;

namespace Passenger.Tests;

/// <summary>A program built for 32-bit x86 runs as Windows runs it, by its own apphost on an x86 .NET, never handed to the
/// 64-bit .NET, which cannot load its assembly; Debug follows it from the debugger's 32-bit host, stopping at a breakpoint,
/// reading its locals and stepping, as Attach does a 32-bit program running, and a 32-bit WPF app too; an x86 .NET lacking
/// what the program runs on is named before it starts; and off Windows it is refused, as .NET runs x86 programs on Windows
/// alone. A release, which carries no 32-bit debugger, downloads its own the first time it debugs a 32-bit program. Profile records it as Run starts it, and Run with Hot Reload runs it under dotnet watch. Its packs come from
/// nuget.org, which the test folder names. Debugged through the window, so run alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS]
public sealed class X86ProgramTests
{
    /// <summary>The program: where it was started from and the processor it runs as, each on a line of its own.</summary>
    private const string Program = """
        using System.Runtime.InteropServices;

        string path = Environment.ProcessPath ?? "none";
        Console.WriteLine($"started as {path}");
        int bits = IntPtr.Size * 8;
        Console.WriteLine($"runs as {RuntimeInformation.ProcessArchitecture}, 64-bit {bits == 64}");
        Console.WriteLine("ended");

        """;

    /// <summary>Program's line (from zero) writing where it started, its path read; the next two make <c>bits</c>, then
    /// use it.</summary>
    private const int Started = 3;

    [AvaloniaFact]
    public void A_32_bit_program_runs_debugs_and_profiles_by_its_apphost_as_x86()
    {
        // Carrying its x86 runtime, it runs on any Windows, x64 or Arm64, whatever x86 .NET is installed.
        string folder = Folder("x86-run-", "<RuntimeIdentifier>win-x86</RuntimeIdentifier>", "<SelfContained>true</SelfContained>");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                string? elsewhere = Ui.Await(window.RunAsync(), "Run's refusal of an x86 program off Windows", TimeSpan.FromMinutes(2))?.English;
                Assert.True(elsewhere?.Contains(Refusals.X86OnWindowsAlone.Shown, StringComparison.Ordinal) == true,
                    $"Run of an x86 program off Windows was not refused saying .NET runs one only on Windows, so it would fail loading its assembly: {elsewhere ?? "it ran"}");
                return;
            }
            Ui.Launched(window, window.RunAsync(), "the build and the run's start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, () => $"the run to end; the Run window shows:\n{Output(window)}", TimeSpan.FromMinutes(2));
            string ran = Output(window);
            string apphost = AppHost(folder, "Hello");
            Assert.True(ran.Contains($"started as {apphost}\n", StringComparison.Ordinal) && ran.Contains("runs as X86, 64-bit False\n", StringComparison.Ordinal),
                $"Run did not start the x86 program by its apphost {apphost} as a 32-bit process, so a 64-bit .NET would fail to load its assembly:\n{ran}");
            Assert.DoesNotContain("not by its apphost", ran, StringComparison.Ordinal);

            window.OpenFile(Path.Combine(PathNames.Canonical(folder), "Program.cs"));
            Ui.Settle();
            window.EditorArea.CodeEditor.GoTo(new TextPosition(Started, 0));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.Launched(window, window.DebugAsync(), "the debug session's start", TimeSpan.FromMinutes(2));
            StoppedAt(window, Started, "the breakpoint in the x86 program");
            Ui.WaitFor(() => Shown(window, "path") is not null, () => $"Variables to show the x86 program's path: {window.Debugger.Output()}");
            Assert.True(Shown(window, "path")?.Contains(apphost.Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.Ordinal) == true,
                $"The x86 program's local path read {Shown(window, "path") ?? "nothing"} at its breakpoint, not its apphost {apphost}");
            SteppedToBits(window, Started, "the x86 program");
            Assert.True(window.Perform(AppActions.ShowDebugTimeline), $"Timeline did not show at the x86 program's stop: {Ui.Said(window)}");
            Ui.WaitFor(() => window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown == DebuggerWords.RecorderNot32Bit.Shown,
                () => $"Step Back to say the x86 program isn't recorded, where it says {window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown ?? "nothing"}");
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"the debugged x86 program to run to its end: {window.Debugger.Output()}");

            Ui.Launched(window, window.ProfileAsync(), "the profiled start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.ProfilerView.Snapshot is not null, () => $"the profiled program's end to show its snapshot; the Run window shows:\n{Output(window)}",
                TimeSpan.FromMinutes(2));
            string profiled = Output(window);
            Assert.True(profiled.Contains($"started as {apphost}\n", StringComparison.Ordinal) && profiled.Contains("runs as X86, 64-bit False\n", StringComparison.Ordinal),
                $"Profile did not start the x86 program by its apphost {apphost} as a 32-bit process:\n{profiled}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>On Windows a running 32-bit program is listed for Attach and attached to, a 32-bit WPF app debugs, a 32-bit
    /// Windows Forms app shows its controls and draws its picture, a 32-bit program run with Hot Reload runs as x86 under
    /// dotnet watch, one whose x86 .NET is missing has it named for the person to install before it starts, and a release
    /// downloads its 32-bit debugger on a first Debug, as one flow of Windows's steps, each in an instance of its own.</summary>
    [AvaloniaFact]
    public void On_Windows_32_bit_programs_attach_debug_as_wpf_and_windows_forms_apps_run_under_dotnet_watch_and_name_a_missing_x86_dotnet()
    {
        Flow.StepApart<X86ProgramTests>("a running 32 bit program is listed for attach and attached to, stopped at a breakpoint with its locals",
            t => t.A_running_32_bit_program_is_listed_for_attach_and_attached_to_stopped_at_a_breakpoint_with_its_locals());
        Flow.StepApart<X86ProgramTests>("a 32 bit wpf app stops at a breakpoint reads its locals and steps",
            t => t.A_32_bit_wpf_app_stops_at_a_breakpoint_reads_its_locals_and_steps());
        Flow.StepApart<X86ProgramTests>("a debugged 32 bit windows forms app shows its controls in the live visual tree and draws its picture",
            t => t.A_debugged_32_bit_windows_forms_app_shows_its_controls_in_the_live_visual_tree_and_draws_its_picture());
        Flow.StepApart<X86ProgramTests>("a 32 bit program run with hot reload runs as x86 under dotnet watch", t => t.A_32_bit_program_run_with_hot_reload_runs_as_x86_under_dotnet_watch());
        Flow.StepApart<X86ProgramTests>("a 32 bit programs missing x86 net is named for the person to install before it starts", t => t.A_32_bit_programs_missing_x86_net_is_named_for_the_person_to_install_before_it_starts());
        Flow.StepApart<X86ProgramTests>("a release downloads its 32 bit debugger on a first debug checked against its sha256sums refusing a wrong sum and ending at stop",
            t => t.A_release_downloads_its_32_bit_debugger_on_a_first_debug_checked_against_its_sha256sums_refusing_a_wrong_sum_and_ending_at_stop());
    }

    /// <summary>A program that runs as another processor's than Passenger is debugged from the debugger's host for that one on
    /// Windows, and refused before it starts anywhere else, where there is none.</summary>
    [Fact]
    public void A_program_of_another_processor_is_debugged_from_its_host_on_windows_and_refused_elsewhere()
    {
        Architecture other = RuntimeInformation.ProcessArchitecture is Architecture.X64 ? Architecture.X86 : Architecture.X64;
        Assert.Null(DebuggerHosts.Wanted(RuntimeInformation.ProcessArchitecture));
        Assert.Equal(other, DebuggerHosts.Wanted(other));
        Assert.Equal(OperatingSystem.IsWindows() ? null : nameof(Refusals.DebuggerNotEmulated), DebuggerHosts.WhyNone(other)?.Key);
    }

    /// <summary>A program carrying another system's runtime is refused by Run, Debug and Profile alike before it is built or
    /// started, saying what it is built for and what this machine is.</summary>
    [AvaloniaFact]
    public void A_program_built_for_another_system_is_refused_before_it_starts_by_run_debug_and_profile()
    {
        string folder = TestFolders.Create("another-system-");
        string built = OperatingSystem.IsLinux() ? "win-x64" : "linux-x64";
        TestFolders.Write(folder, "Hello.csproj", TestProjects.Console([$"<RuntimeIdentifier>{built}</RuntimeIdentifier>", "<SelfContained>true</SelfContained>"]));
        TestFolders.Write(folder, "Program.cs", Program);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            string machine = $"{(OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux")}-{(RuntimeInformation.ProcessArchitecture is Architecture.Arm64 ? "arm64" : "x64")}";
            string expected = LaunchWords.CannotRunHere("Hello", Refusals.BuiltForAnother(built, machine)).English;
            Assert.Equal(expected, Ui.Await(window.RunAsync(), "Run's refusal", TimeSpan.FromMinutes(2))?.English);
            Assert.Equal(expected, Ui.Await(window.DebugAsync(), "Debug's refusal", TimeSpan.FromMinutes(2))?.English);
            Assert.Equal(expected, Ui.Await(window.ProfileAsync(), "Profile's refusal", TimeSpan.FromMinutes(2))?.English);
            Assert.False(Directory.Exists(Path.Combine(folder, "bin")), "The program was built before it was refused");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>On Arm64 Windows a program built for x64, which Windows runs by emulation, runs and is profiled by its own
    /// apphost, and is debugged from the debugger's x64 host: stopped at a breakpoint with its locals, stepped, and its calls
    /// said not to be recorded; one carrying no runtime runs, debugs and is profiled on the x64 .NET, and where that is missing
    /// has it named before it starts (#3717).</summary>
    [AvaloniaFact]
    public void An_x64_program_on_arm64_windows_runs_debugs_and_profiles_by_its_apphost_as_x64()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() && RuntimeInformation.OSArchitecture is Architecture.Arm64, "Only Arm64 Windows runs a program of x64's beside its own");
        string folder = Folder("x64-emulated-", "<PlatformTarget>x64</PlatformTarget>", "<RuntimeIdentifier>win-x64</RuntimeIdentifier>", "<SelfContained>true</SelfContained>");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            string started = $"started as {AppHost(folder, "Hello", "win-x64")}\nruns as X64, 64-bit True\n";
            Ui.Launched(window, window.RunAsync(), "the build and the run's start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, () => $"the run to end; the Run window shows:\n{Output(window)}", TimeSpan.FromMinutes(2));
            Assert.Contains(started, Output(window), StringComparison.Ordinal);

            window.Debugger.Breakpoints.Toggle(Path.Combine(PathNames.Canonical(folder), "Program.cs"), Started);
            Ui.Launched(window, window.DebugAsync(), "the debug session's start", TimeSpan.FromMinutes(4));
            StoppedAt(window, Started, "the breakpoint in the x64 program");
            Ui.WaitFor(() => Shown(window, "path") is not null, () => $"Variables to show the x64 program's path: {window.Debugger.Output()}");
            SteppedToBits(window, Started, "the x64 program", "64");
            Assert.True(window.Perform(AppActions.ShowDebugTimeline), $"Timeline did not show at the x64 program's stop: {Ui.Said(window)}");
            Ui.WaitFor(() => window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown == DebuggerWords.RecorderOtherProcessor.Shown,
                () => $"Step Back to say the x64 program isn't recorded, where it says {window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown ?? "nothing"}");
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"the x64 program to run to its end: {window.Debugger.Output()}");
            Assert.Contains("runs as X64, 64-bit True", window.Debugger.Output().ToString(), StringComparison.Ordinal);

            Ui.Launched(window, window.ProfileAsync(), "the profiled start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.ProfilerView.Snapshot is not null, () => $"the profiled program's end to show its snapshot; the Run window shows:\n{Output(window)}", TimeSpan.FromMinutes(2));
            Assert.Contains(started, Output(window), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
        An_x64_program_carrying_no_runtime_runs_debugs_and_profiles_on_the_x64_net();
        A_program_whose_own_net_is_missing_has_it_named_before_it_starts(X64Programs.X64);
    }

    private static void An_x64_program_carrying_no_runtime_runs_debugs_and_profiles_on_the_x64_net()
    {
        string folder = Folder("x64-dependent-", "<PlatformTarget>x64</PlatformTarget>");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            RunConfiguration configuration = new()
            {
                Name = "On the x64 .NET",
                Project = Path.Combine(PathNames.Canonical(folder), "Hello.csproj"),
                Environment = new Dictionary<string, string> { [RuntimeVariables.RootFor(X64Programs.X64)] = X64Dotnet() },
            };
            window.SetConfigurations([configuration], configuration.Name);
            Ui.Launched(window, window.RunAsync(), "the build and the run's start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, () => $"the run to end; the Run window shows:\n{Output(window)}", TimeSpan.FromMinutes(2));
            Assert.Contains("Hello.exe\nruns as X64, 64-bit True\n", Output(window), StringComparison.Ordinal);
            window.Debugger.Breakpoints.Toggle(Path.Combine(PathNames.Canonical(folder), "Program.cs"), Started);
            Ui.Launched(window, window.DebugAsync(), "the debug session's start", TimeSpan.FromMinutes(2));
            StoppedAt(window, Started, "the breakpoint in the x64 program on the x64 .NET");
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"the x64 program to run to its end: {window.Debugger.Output()}");
            Ui.Launched(window, window.ProfileAsync(), "the profiled start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.ProfilerView.Snapshot is not null, () => $"the profiled program's end to show its snapshot; the Run window shows:\n{Output(window)}", TimeSpan.FromMinutes(2));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>An x64 .NET installation in a folder of the test's, laid out from the runtime a self-contained x64 build
    /// restored, as this machine need hold none.</summary>
    private static string X64Dotnet()
    {
        string root = PathNames.Canonical(TestFolders.Create("x64-dotnet-"));
        string pack = VersionOrder.Newest(Directory.GetDirectories(Path.Combine(TestRun.Packages, "microsoft.netcore.app.runtime.win-x64"))
            .Where(version => Path.GetFileName(version).StartsWith(TestProjects.Framework["net".Length..], StringComparison.Ordinal)))!;
        string shared = Directory.CreateDirectory(Path.Combine(root, "shared", "Microsoft.NETCore.App", Path.GetFileName(pack))).FullName;
        string host = Directory.CreateDirectory(Path.Combine(root, "host", "fxr", Path.GetFileName(pack))).FullName;
        string runtime = Path.Combine(pack, "runtimes", "win-x64");
        foreach (string file in Directory.GetFiles(Path.Combine(runtime, "lib", TestProjects.Framework)).Concat(Directory.GetFiles(Path.Combine(runtime, "native"))))
        {
            File.Copy(file, Path.Combine(Path.GetFileName(file) == "hostfxr.dll" ? host : shared, Path.GetFileName(file)));
        }
        return root;
    }

    /// <summary>On a Mac with Apple silicon a program built for x64 is planned on the x64 .NET alone: by its apphost where its
    /// runtime identifier makes that x64 too, else, as the SDK makes the Mac's own for a PlatformTarget by itself, by the x64
    /// dotnet; and no variable names the x64 .NET to an Arm64 program.</summary>
    [AvaloniaTheory]
    [InlineData("<RuntimeIdentifier>osx-x64</RuntimeIdentifier>", true)]
    [InlineData("<OutputType>Exe</OutputType>", false)]
    public void An_x64_program_on_Apple_silicon_is_planned_on_the_x64_NET_alone(string property, bool byAppHost)
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && RuntimeInformation.OSArchitecture is Architecture.Arm64, "Only a Mac with Apple silicon runs a program of x64's beside its own");
        MainWindow window = Ui.OpenFolder(Folder("x64-mac-", "<PlatformTarget>x64</PlatformTarget>", property), languageServer: false);
        try
        {
            (LaunchPlan? plan, Words? problem) = Ui.Await(window.Builds.ResolvePlanAsync(window.Session.Configurations.Chosen!, null), "the x64 program's plan", TimeSpan.FromMinutes(2));
            Assert.True(plan is { Emulated.Processor: Architecture.X64 }, $"The x64 program is not planned on the x64 .NET, and the Mac's own cannot load its assembly: {problem?.English ?? plan?.Program}");
            string root = plan!.Emulated!.Root;
            Assert.True(plan.ByAppHost == byAppHost, $"Planned by {plan.Program}");
            Assert.Equal(byAppHost ? "Hello" : Path.Combine(root, "dotnet"), byAppHost ? Path.GetFileName(plan.Program) : plan.Program);
            Assert.Equal(byAppHost ? [] : ["Hello.dll"], plan.Arguments.Select(Path.GetFileName));
            Assert.Equal(byAppHost ? root : null, plan.Environment.GetValueOrDefault("DOTNET_ROOT_X64"));
            Assert.DoesNotContain("DOTNET_ROOT_ARM64", plan.Environment.Keys);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A release carries no 32-bit debugger: the first Debug of a 32-bit program downloads its own version's from its
    /// release (a stand-in on loopback serving this build's), checked against the release's SHA256SUMS, into the state's
    /// cache. A SHA256SUMS naming other bytes is refused, saying so, and a download Stop ends keeps nothing; the whole one
    /// debugs, and the next Debug downloads nothing.</summary>
    private void A_release_downloads_its_32_bit_debugger_on_a_first_debug_checked_against_its_sha256sums_refusing_a_wrong_sum_and_ending_at_stop()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(".NET runs x86 programs only on Windows, the one system Passenger debugs one on");
        }
        string carried = Path.Combine(DebuggerHosts.Default(ReleaseFeed.Default).Carried, "x86");
        string asset = DebuggerHosts.Asset(Architecture.X86);
        string named = DebuggerHosts.Named(Architecture.X86).English;
        Assert.True(File.Exists(Path.Combine(carried, ChildProcesses.HelperHost + ".exe")), $"This build carries no 32-bit debugger in {carried} for its stand-in release to serve");
        byte[] zip;
        using (MemoryStream packed = new())
        {
            ZipFile.CreateFromDirectory(carried, packed);
            zip = packed.ToArray();
        }
        using UpdatesTests.StandIn github = new();
        string tag = $"v{Product.Version}";
        github.Serve(tag, asset, zip);
        string cache = TestFolders.Create("x86-debugger-cache-");
        DebuggerHosts source = new(Path.Combine(cache, "carried-none"), new ReleaseFeed(github.Listing, TimeSpan.FromSeconds(5)), cache);
        string folder = Folder("x86-download-", "<RuntimeIdentifier>win-x86</RuntimeIdentifier>", "<SelfContained>true</SelfContained>");
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, DebuggerHostsFrom = source };
        window.Show();
        window.OpenFolder(folder);
        Ui.Settle();
        try
        {
            window.Debugger.Breakpoints.Toggle(Path.Combine(PathNames.Canonical(folder), "Program.cs"), Started);
            Words? gone = Ui.Await(window.DebugAsync(), "Debug's refusal without the release's list", TimeSpan.FromMinutes(4));
            Assert.True(gone?.Shown.Contains(DebuggingWords.HostFromRelease.Shown, StringComparison.Ordinal), $"Debug with no release to download from doesn't say where the debugger comes from and what to do: {gone?.Shown ?? "it debugged"}");
            Assert.True(Told().Contains(gone!.Shown, StringComparison.Ordinal), $"Why Debug could not start is in the status bar alone, which cuts it short: {Told()}");

            github.Serve(tag, "SHA256SUMS", Encoding.UTF8.GetBytes($"{Convert.ToHexStringLower(SHA256.HashData((byte[])[1, 2, 3]))}  {asset}\n"));
            string? refused = Ui.Await(window.DebugAsync(), "Debug's refusal of a 32-bit debugger whose download did not match", TimeSpan.FromMinutes(4))?.English;
            string mismatched = Refusals.Undebugged("Hello",
                Refusals.DebuggerHostMissing(Architecture.X86, $"{named} downloaded from the {tag} release did not match its SHA256SUMS, and nothing of it was used")).Shown;
            Assert.True(refused == mismatched, $"Debug with a 32-bit debugger whose download did not match its SHA256SUMS answered\n{refused ?? "nothing: it debugged"}\nwhere it should say\n{mismatched}");
            Assert.False(window.Debugger.IsDebugging, "A session started on a 32-bit debugger whose download did not match its SHA256SUMS");
            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(cache, Product.Version)));

            // The download held half sent: the work says what it is doing, and Stop ends it, keeping nothing.
            github.Serve(tag, "SHA256SUMS", Encoding.UTF8.GetBytes($"{Convert.ToHexStringLower(SHA256.HashData(zip))}  {asset}\n"));
            github.Hold(asset);
            Task<Words?> held = window.DebugAsync();
            Ui.PumpUntil(() => window.Actions.Work.Of(AppActions.Debug)?.Stage.Shown.StartsWith($"Downloading {named}", StringComparison.Ordinal) == true
                || held.IsCompleted, "Debug's work to say it is downloading the 32-bit debugger", TimeSpan.FromMinutes(4));
            Ui.PumpUntil(() => held.IsCompleted || Told().Contains(UpdatesWords.DownloadingSized(what: DebuggerHosts.Named(Architecture.X86), size: Sizes.Words(zip.Length)).Shown, StringComparison.Ordinal),
                "the Debug console to say what comes and how large it is", TimeSpan.FromMinutes(1));
            Assert.False(held.IsCompleted, $"Debug ended before it downloaded the 32-bit debugger: {(held.IsCompleted ? held.Result : null)}");
            Ui.Run(window, AppActions.Stop, settle: false);
            github.Let();
            string? stopped = Ui.Await(held, "Debug's start to end at Stop as it downloaded")?.English;
            Assert.True(stopped == "Debugging Hello was stopped as it started", $"Stop as the 32-bit debugger downloaded ended Debug's start saying {stopped ?? "nothing: it debugged"}");
            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(cache, Product.Version)));

            int asked = github.RequestsFor(asset).Length;
            Ui.Launched(window, window.DebugAsync(), "the debug session's start on the 32-bit debugger downloaded", TimeSpan.FromMinutes(4));
            StoppedAt(window, Started, "the breakpoint in the x86 program its downloaded debugger follows");
            Assert.True(File.Exists(Path.Combine(source.Downloaded(Architecture.X86), ChildProcesses.HelperHost + ".exe")), $"The 32-bit debugger downloaded was not kept in {source.Downloaded(Architecture.X86)}");
            Assert.Equal(asked + 1, github.RequestsFor(asset).Length);
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"the x86 program to run to its end: {window.Debugger.Output()}");

            Ui.Launched(window, window.DebugAsync(), "the debug session's start on the 32-bit debugger kept", TimeSpan.FromMinutes(2));
            StoppedAt(window, Started, "the breakpoint in the x86 program debugged again");
            Assert.True(github.RequestsFor(asset).Length == asked + 1, "The 32-bit debugger was downloaded again where the cache kept it");
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"the x86 program debugged again to run to its end: {window.Debugger.Output()}");
        }
        finally
        {
            window.Close();
        }

        string Told() => window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
    }

    private void A_running_32_bit_program_is_listed_for_attach_and_attached_to_stopped_at_a_breakpoint_with_its_locals()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(".NET runs x86 programs only on Windows: elsewhere Run refuses one before its build, as the test beside this holds");
        }
        string folder = Folder("x86-attach-", "<RuntimeIdentifier>win-x86</RuntimeIdentifier>", "<SelfContained>true</SelfContained>");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Process? program = null;
        try
        {
            window.Build(BuildKind.Build);
            Ui.WaitFor(() => !window.IsBuilding, "the build");
            string apphost = AppHost(folder, "Hello");
            Assert.True(File.Exists(apphost), $"The build made no {apphost}: {Ui.Said(window)}");
            window.Debugger.Breakpoints.Toggle(Path.Combine(PathNames.Canonical(folder), "Program.cs"), Started);

            // Held at its start by its diagnostic port, which the attach lets go once the debugger has hold of its runtime.
            ProcessStartInfo start = ChildProcesses.Command(apphost, []);
            start.Environment[RuntimeVariables.DefaultDiagnosticPortSuspend] = "1";
            start.RedirectStandardOutput = true;
            program = ChildProcesses.Start(start);
            Task<string> output = program.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            int id = program.Id;
            Ui.WaitFor(() => DotnetProcesses.List().Any(p => p.Id == id), "the held x86 program's runtime to start");
            DotnetProcess listed = Assert.Single(Ui.Await(window.AttachableAsync(), "the programs Attach lists"), p => p.Id == id);
            Assert.True(listed.WhyNot is null, $"Attach listed the running x86 program as one it cannot attach to: {listed.WhyNot}");

            Assert.Null(Ui.Await(window.AttachAsync(listed), "the debugger to attach to the x86 program"));
            StoppedAt(window, Started, "the breakpoint in the x86 program attached to");
            Ui.WaitFor(() => Shown(window, "path") is not null, () => $"Variables to show the attached x86 program's path: {window.Debugger.Output()}");
            Assert.True(Shown(window, "path")?.Contains(apphost.Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.Ordinal) == true,
                $"The x86 program attached to read its local path as {Shown(window, "path") ?? "nothing"} at its breakpoint, not its apphost {apphost}");
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"the x86 program attached to to run to its end: {window.Debugger.Output()}");
            Assert.True(program.WaitForExit(TimeSpan.FromSeconds(30).Scaled()), "The x86 program attached to did not end");
            Assert.Contains("runs as X86, 64-bit False", Ui.Await(output, "the x86 program's output to its end"), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            if (program is not null)
            {
                ChildProcesses.Kill(program);
                program.Dispose();
            }
        }
    }

    /// <summary>The WPF app's window: <c>bits</c> made on <see cref="WpfStarted"/>'s next line, then shown.</summary>
    private const string WpfWindowCode = """
        namespace Plate;

        public partial class MainWindow : System.Windows.Window
        {
            public MainWindow()
            {
                InitializeComponent();
                int bits = IntPtr.Size * 8;
                Said.Text = $"runs as {bits}-bit";
            }
        }

        """;

    /// <summary>The line (from zero) of the WPF window's code where its window has its parts, before <c>bits</c> is
    /// made.</summary>
    private const int WpfStarted = 6;

    private void A_32_bit_wpf_app_stops_at_a_breakpoint_reads_its_locals_and_steps()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("WPF and x86 programs run only on Windows");
        }
        string folder = TestFolders.Create("x86-wpf-");
        TestFolders.Write(folder, "Plate.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>WinExe</OutputType>
                <TargetFramework>{TestProjects.Framework}-windows</TargetFramework>
                <UseWPF>true</UseWPF>
                <ImplicitUsings>enable</ImplicitUsings>
                <PlatformTarget>x86</PlatformTarget>
                <RuntimeIdentifier>win-x86</RuntimeIdentifier>
                <SelfContained>true</SelfContained>
              </PropertyGroup>
            </Project>

            """);
        TestFolders.Write(folder, "App.xaml", """
            <Application x:Class="Plate.App" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" StartupUri="MainWindow.xaml" />

            """);
        TestFolders.Write(folder, "App.xaml.cs", "namespace Plate;\n\npublic partial class App : System.Windows.Application\n{\n}\n");
        TestFolders.Write(folder, "MainWindow.xaml", """
            <Window x:Class="Plate.MainWindow" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" Title="Plate" Width="300" Height="200">
                <TextBlock x:Name="Said" />
            </Window>

            """);
        TestFolders.Write(folder, "MainWindow.xaml.cs", WpfWindowCode);
        TestFolders.Write(folder, "nuget.config", TestRun.FromNuGetOrg);
        Restore.Run(Path.Combine(folder, "Plate.csproj"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile(Path.Combine(PathNames.Canonical(folder), "MainWindow.xaml.cs"));
            Ui.Settle();
            window.EditorArea.CodeEditor.GoTo(new TextPosition(WpfStarted, 0));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.Launched(window, window.DebugAsync(), "the WPF app's debug session's start", TimeSpan.FromMinutes(4));
            StoppedAt(window, WpfStarted, "the breakpoint in the x86 WPF app's window");
            Ui.WaitFor(() => Shown(window, "this") is not null, () => $"Variables to show the x86 WPF app's window as this: {window.Debugger.Output()}");
            SteppedToBits(window, WpfStarted, "the x86 WPF app");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"the debugged x86 WPF app to end at Stop: {window.Debugger.Output()}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>tests/Debuggees/FormsTreeApp built for x86 and debugged: the Live Visual Tree shows its form's controls, and its
    /// inspector, in the app's 32-bit process, draws the form as the app draws it.</summary>
    private void A_debugged_32_bit_windows_forms_app_shows_its_controls_in_the_live_visual_tree_and_draws_its_picture()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows Forms and x86 programs run only on Windows");
        }
        string folder = PathNames.Canonical(TestFolders.Create("x86-forms-"));
        foreach (string file in Directory.GetFiles(Debuggees.Source("FormsTreeApp")))
        {
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        }
        // Carrying its x86 runtime, it runs on any Windows, x64 or Arm64, whatever x86 .NET is installed.
        TestFolders.Write(folder, "FormsTreeApp.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>WinExe</OutputType>
                <TargetFramework>{TestProjects.Framework}-windows</TargetFramework>
                <UseWindowsForms>true</UseWindowsForms>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <PlatformTarget>x86</PlatformTarget>
                <RuntimeIdentifier>win-x86</RuntimeIdentifier>
                <SelfContained>true</SelfContained>
              </PropertyGroup>
            </Project>

            """);
        TestFolders.Write(folder, "nuget.config", TestRun.FromNuGetOrg);
        Restore.Run(Path.Combine(folder, "FormsTreeApp.csproj"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.Launched(window, window.DebugAsync(), "the x86 Windows Forms app's debug session's start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element.Name == "Count"), () => $"the Live Visual Tree to show the x86 app's form: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
            LiveApp live = window.LiveApp ?? throw new Xunit.Sdk.XunitException("The Live Visual Tree shows no app");
            Picture picture;
            try
            {
                picture = Ui.Await(live.CaptureAsync(window.LiveTree.Rows[0].Element.Id, null, null), "the x86 app's picture of its form");
            }
            catch (LiveAppException refused)
            {
                throw new Xunit.Sdk.XunitException($"The x86 app's inspector drew no picture of its form: {refused.Why.English}");
            }
            Assert.True(picture is { Width: > 100, Height: > 100 } && picture.Png.Length > 4000, $"The x86 app's picture of its form is {picture.Width}x{picture.Height}, {picture.Png.Length} bytes, as a blank one would be");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"the debugged x86 Windows Forms app to end at Stop: {window.Debugger.Output()}");
        }
        finally
        {
            window.Close();
        }
    }

    private void A_32_bit_program_run_with_hot_reload_runs_as_x86_under_dotnet_watch()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(".NET runs x86 programs only on Windows: elsewhere Run refuses one before its build, as the test beside this holds");
        }
        string folder = Folder("x86-watch-", "<RuntimeIdentifier>win-x86</RuntimeIdentifier>", "<SelfContained>true</SelfContained>");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.Launched(window, window.Builds.RunAsync(hotReload: true), "dotnet watch's start", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => Output(window).Contains("ended\n", StringComparison.Ordinal) || window.Runner.Ended.IsCompleted,
                () => $"the program under dotnet watch to end; the Run window shows:\n{Output(window)}", TimeSpan.FromMinutes(4));
            string ran = Output(window);
            Assert.True(ran.Contains("runs as X86, 64-bit False\n", StringComparison.Ordinal),
                $"Run with Hot Reload did not run the x86 program as a 32-bit process under dotnet watch:\n{ran}");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, () => $"dotnet watch to end at Stop; the Run window shows:\n{Output(window)}", TimeSpan.FromMinutes(1));
        }
        finally
        {
            window.Close();
        }
    }

    private void A_32_bit_programs_missing_x86_net_is_named_for_the_person_to_install_before_it_starts()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(".NET runs x86 programs only on Windows, where an x86 .NET is installed: elsewhere Run refuses one before its build, as the test beside this holds");
        }
        A_program_whose_own_net_is_missing_has_it_named_before_it_starts(AppHosts.X86);
    }

    /// <summary>A program built for <paramref name="processor"/> alone, whose .NET of that processor this machine lacks, is
    /// refused naming the runtime it needs.</summary>
    private static void A_program_whose_own_net_is_missing_has_it_named_before_it_starts(string processor)
    {
        string folder = Folder($"{processor}-missing-", $"<PlatformTarget>{processor}</PlatformTarget>");
        // A stand-in for a machine without that .NET: the folder the apphost reads first, empty.
        string none = Directory.CreateDirectory(Path.Combine(PathNames.Canonical(folder), "no-dotnet")).FullName;
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            // Named apart from the project's own configuration, which its generated one takes.
            RunConfiguration configuration = new()
            {
                Name = "Without its .NET",
                Project = Path.Combine(PathNames.Canonical(folder), "Hello.csproj"),
                Environment = new Dictionary<string, string> { [RuntimeVariables.RootFor(processor)] = none },
            };
            window.SetConfigurations([configuration], configuration.Name);
            string? refused = Ui.Await(window.RunAsync(), $"Run's refusal of an {processor} program with no {processor} .NET", TimeSpan.FromMinutes(4))?.English;
            (string, string)[] lacking = [(".NET Runtime", TestProjects.Framework["net".Length..])];
            Words missing = processor == AppHosts.X86 ? Refusals.X86RuntimeMissing(none, lacking) : Refusals.X64RuntimeMissing(none, lacking);
            string expected = $"Could not run Hello: {missing.Shown}";
            Assert.True(refused == expected,
                $"Run of an {processor} program with no {processor} .NET did not name the runtime to install, so the program would fail as it starts:\n{refused ?? "it ran"}\nwhere it should say\n{expected}");
            Assert.DoesNotContain("started as", Output(window), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A folder of one console project, Hello, built for x86 but as the properties given say otherwise, restored from nuget.org on
    /// Windows, where it runs.</summary>
    private static string Folder(string name, params string[] properties)
    {
        string folder = TestFolders.Create(name);
        TestFolders.Write(folder, "Hello.csproj", TestProjects.Console(["<ImplicitUsings>enable</ImplicitUsings>", "<PlatformTarget>x86</PlatformTarget>", .. properties]));
        TestFolders.Write(folder, "Program.cs", Program);
        TestFolders.Write(folder, "nuget.config", TestRun.FromNuGetOrg);
        if (OperatingSystem.IsWindows())
        {
            Restore.Run(Path.Combine(folder, "Hello.csproj"));
        }
        return folder;
    }

    /// <summary>The apphost a self-contained project's Debug build makes for a runtime.</summary>
    private static string AppHost(string folder, string name, string runtime = "win-x86") => Path.Combine(PathNames.Canonical(folder), "bin", "Debug", TestProjects.Framework, runtime, name + ".exe");

    /// <summary>Waits for the program to stop on <paramref name="line"/> (from zero) of the file shown.</summary>
    private static void StoppedAt(MainWindow window, int line, string what) =>
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && window.EditorArea.CodeEditor.LineMarks.Contains(new LineMark(line, LineMarkKind.ExecutionPoint)),
            () => $"{what} to stop on line {line + 1}; the debugger is {window.Debugger.Session?.State.ToString() ?? "not debugging"}: {Ui.Said(window)}\n{window.Debugger.Output()}",
            TimeSpan.FromMinutes(2));

    /// <summary>From a stop on <paramref name="line"/>, steps over it and the line making <c>bits</c>, each step stopping on
    /// the next line, and reads <c>bits</c> as a program's of so many <paramref name="bits"/>.</summary>
    private static void SteppedToBits(MainWindow window, int line, string what, string bits = "32")
    {
        Ui.Run(window, AppActions.StepOver);
        StoppedAt(window, line + 1, $"the step over in {what}");
        Ui.Run(window, AppActions.StepOver);
        StoppedAt(window, line + 2, $"the step over the line making bits in {what}");
        Ui.WaitFor(() => Shown(window, "bits") == bits,
            () => $"{what} to read bits as {bits} after the step that made it, where Variables shows {Shown(window, "bits") ?? "none"}: {window.Debugger.Output()}");
    }

    /// <summary>A local's value as Variables shows it where the program stopped; null before it shows one.</summary>
    private static string? Shown(MainWindow window, string local) => window.BottomPanel.Debug.Tree.Rows.FirstOrDefault(r => r.Depth == 0 && r.Name == local)?.Value;

    private static string Output(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();
}
