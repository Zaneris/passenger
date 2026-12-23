using System.Diagnostics;
using System.Globalization;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A program that starts another and ends by itself leaves the other running, as it does started from a terminal,
/// run, debugged, profiled or under dotnet watch: named in the console, never stuck on what it writes, and going on past
/// the window and Passenger. Stop ends both, as Passenger's end does while the first still runs. What starts the other and
/// the other are one build, in a window a person sees.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS("what a process group and its watchdog end, and a pipe whose reader has gone")]
public sealed class LeftRunningTests : IClassFixture<LeftRunningTests.Launcher>
{
    private readonly Launcher launcher;

    public LeftRunningTests(Launcher launcher)
    {
        this.launcher = launcher;
        launcher.Reset();
    }

    private const string Leaves = "Leaves";
    private const string Holds = "Holds";
    private const string LeavesInTerminal = "Leaves in the terminal";
    private const string LeavesDesktop = "Leaves a desktop program";
    private const string HoldsDesktop = "Holds a desktop program";

    [AvaloniaFact]
    public void A_program_run_leaves_what_it_started()
    {
        MainWindow window = Open();
        try
        {
            Flow.Step("a program run that ends by itself leaves the one it started, which writes on in its console and past the next start there", () => A_run_leaves_it(window));
            Flow.Step("Stop ends a program and the one it started", () => Stop_ends_both(window));
            Flow.Step("under dotnet watch an ended program leaves the one it started", () => Watched_leaves_it(window));
            if (OperatingSystem.IsWindows())
            {
                Flow.Step("a program in the terminal leaves the one it started, whose tab closes without it", () => In_the_terminal_leaves_it(window));
                Flow.Step("a console program leaves the desktop program it had the system's shell start, which Stop ends with it", () => A_desktop_program_is_left_too(window));
            }
            Flow.Step("a program profiled leaves the one it started", () => Profiled_leaves_it(window));
            Flow.Step("a program left running runs on as its folder closes", () => A_folder_closed_leaves_it(window));
            Flow.Step("Passenger's own end ends what still runs and nothing let go of", Passengers_end_ends_only_what_runs);
        }
        finally
        {
            window.Close();
            launcher.EndAll();
        }
    }

    [AvaloniaFact]
    public void A_program_debugged_leaves_what_it_started()
    {
        MainWindow window = Open();
        try
        {
            Flow.Step("a program debugged that ends by itself leaves the one it started", () => Debugged_leaves_it(window));
            Flow.Step("Stop ends a debugged program and the one it started", () => Stop_ends_both_debugged(window));
        }
        finally
        {
            window.Close();
            launcher.EndAll();
        }
    }

    private MainWindow Open()
    {
        MainWindow window = launcher.Open(null, languageServer: false, seen: true);
        string project = PathNames.Canonical(launcher.PathOf("Launcher/Launcher.csproj"));
        window.SetConfigurations(
        [
            new RunConfiguration { Name = Leaves, Project = project, Arguments = "leave" },
            new RunConfiguration { Name = Holds, Project = project, Arguments = "hold" },
            new RunConfiguration { Name = LeavesDesktop, Project = project, Arguments = "leave desktop" },
            new RunConfiguration { Name = HoldsDesktop, Project = project, Arguments = "hold desktop" },
            new RunConfiguration { Name = LeavesInTerminal, Project = project, Arguments = "leave apart", Console = ConsoleKind.Terminal },
        ], Leaves);
        return window;
    }

    private void A_run_leaves_it(MainWindow window)
    {
        OwnProcess left = Run(window, Leaves);
        Ended(window);
        Assert.Contains(Named(left), Shown(window), StringComparison.Ordinal);
        launcher.GoesOn(left);
        int ended = Shown(window).IndexOf(LaunchWords.ProcessFinished(ExitCodes.Words(0)).Shown, StringComparison.Ordinal);
        Ui.PumpUntil(() => Shown(window)[ended..].Contains(Launcher.Beat, StringComparison.Ordinal), "what the program left running to write on in its console");

        OwnProcess next = Run(window, Leaves);
        Ended(window);
        // More than a pipe holds: a program nobody reads waits in its next write for good, or is ended by it.
        launcher.WritesMore(left);
        launcher.GoesOn(left);
        left.Kill();
        next.Kill();
    }

    private void Stop_ends_both(MainWindow window)
    {
        OwnProcess started = Run(window, Holds);
        int program = window.Runner.ProcessId ?? 0;
        Ui.Run(window, AppActions.Stop);
        Ended(window);
        Assert.True(Processes.Gone(program) && Processes.Gone(started.Id), $"Stop left running {Processes.Describe(program)} or {Processes.Describe(started.Id)}");
        Assert.DoesNotContain(Named(started), Shown(window), StringComparison.Ordinal);
    }

    private void Watched_leaves_it(MainWindow window)
    {
        window.ApplySettings(window.Settings with { HotReload = true });
        try
        {
            OwnProcess left = Run(window, Leaves);
            Until(() => Shown(window).Contains(Named(left), StringComparison.Ordinal), () => $"what the ended program left to be named; the Run window shows:\n{Shown(window)}");
            Assert.True(window.Runner.IsRunning, "dotnet watch ended with the program it ran");
            launcher.GoesOn(left);
            int watch = window.Runner.ProcessId ?? 0;
            Ui.Run(window, AppActions.Stop);
            Ended(window);
            Assert.True(Processes.Gone(watch), "Stop left dotnet watch running");
            // On Windows dotnet watch itself ends, as it ends, whatever its program started.
            if (!OperatingSystem.IsWindows())
            {
                launcher.GoesOn(left);
            }
            left.Kill();
        }
        finally
        {
            window.ApplySettings(window.Settings with { HotReload = false });
        }
    }

    /// <summary>On Windows alone, of a program with no part in the terminal, as a desktop app has none: on macOS and Linux the
    /// system itself hangs up what is in a terminal as the program that leads its session ends.</summary>
    private void In_the_terminal_leaves_it(MainWindow window)
    {
        Assert.True(window.SelectConfiguration(LeavesInTerminal));
        Ui.Launched(window, window.RunAsync(), "the launcher to start in the terminal", TimeSpan.FromMinutes(3));
        TerminalRun run = Assert.IsType<TerminalRun>(window.RunInTerminal);
        OwnProcess left = launcher.Launched();
        Ui.Await(run.Ended, "the launcher's end in the terminal");
        Assert.True(window.TerminalPanel.CloseTab(), "The launcher's tab did not close");
        launcher.GoesOn(left);
        left.Kill();
    }

    /// <summary>A WinExe with a window, started by UseShellExecute, which hands it none of the starter's console.</summary>
    private void A_desktop_program_is_left_too(MainWindow window)
    {
        OwnProcess left = Run(window, LeavesDesktop);
        Ended(window);
        Assert.Contains(Named(left, Launcher.Desktop), Shown(window), StringComparison.Ordinal);
        launcher.GoesOn(left);
        left.Kill();

        OwnProcess held = Run(window, HoldsDesktop);
        Ui.Run(window, AppActions.Stop);
        Ended(window);
        Assert.True(Processes.Gone(held.Id), $"Stop left running {Processes.Describe(held.Id)}");
    }

    private void Profiled_leaves_it(MainWindow window)
    {
        Assert.True(window.SelectConfiguration(Leaves));
        Ui.Launched(window, window.ProfileAsync(), "the launcher to start under the profiler", TimeSpan.FromMinutes(3));
        OwnProcess left = launcher.Launched();
        Ui.PumpUntil(() => Shown(window).Contains(Named(left), StringComparison.Ordinal), "what the profiled program left to be named", TimeSpan.FromMinutes(1));
        launcher.GoesOn(left);
        left.Kill();
    }

    private void A_folder_closed_leaves_it(MainWindow window)
    {
        OwnProcess left = Run(window, Leaves);
        Ended(window);
        Assert.True(window.Perform(AppActions.CloseSolution), $"The solution did not close: {window.Status}");
        launcher.WritesMore(left);
        launcher.GoesOn(left);
        left.Kill();
    }

    /// <summary>A Passenger's end, its own and a crash's, in a process of its own that starts the launcher as Run does.</summary>
    private void Passengers_end_ends_only_what_runs()
    {
        launcher.BuildKeeper();
        Cases.All(
            ("let go of, ending", () => Kept("leave", "seen", "end", runsOn: true)),
            ("let go of, crashing", () => Kept("leave", "seen", "crash", runsOn: true)),
            ("left where nobody sees Passenger", () => Kept("leave", "unseen", "end", runsOn: false)),
            ("still running, ending", () => Kept("hold", "seen", "end", runsOn: false)),
            ("still running, crashing", () => Kept("hold", "seen", "crash", runsOn: false)));

        void Kept(string how, string seen, string end, bool runsOn)
        {
            using Process keeper = launcher.Keep(how, seen, end);
            OwnProcess started = launcher.Launched();
            Ui.PumpUntil(() => !DotnetProcesses.Runs(keeper), "Passenger's stand-in to end", TimeSpan.FromMinutes(1));
            if (runsOn)
            {
                if (end == "end")
                {
                    launcher.WritesMore(started);
                }
                launcher.GoesOn(started);
                started.Kill();
            }
            else
            {
                Assert.True(Processes.Gone(started.Id), $"What the program started ran on once Passenger had ended: {Processes.Describe(started.Id)}");
            }
        }
    }

    private void Debugged_leaves_it(MainWindow window)
    {
        (DebugSession session, OwnProcess left) = Debug(window, Leaves);
        int adapter = session.AdapterProcessId;
        Until(() => session.State == DebugState.Ended && Debugged(window, session).Contains(Named(left), StringComparison.Ordinal),
            () => $"the launcher's end and what it left named; the session is {session.State}, what it left {(Processes.IsRunning(left.Id) ? "running" : "gone")}:\n{Debugged(window, session)}");
        Assert.True(Processes.Gone(adapter), "The debugger ran on with what the program left");
        launcher.WritesMore(left);
        launcher.GoesOn(left);
        left.Kill();
    }

    private void Stop_ends_both_debugged(MainWindow window)
    {
        (DebugSession session, OwnProcess started) = Debug(window, Holds);
        int program = Ui.Await(session.ProcessStarted, "the program's process");
        Ui.Run(window, AppActions.Stop);
        Ui.PumpUntil(() => session.State == DebugState.Ended, "the launcher to end once stopped", TimeSpan.FromMinutes(1));
        Assert.True(Processes.Gone(program) && Processes.Gone(started.Id), $"Stop left running {Processes.Describe(program)} or {Processes.Describe(started.Id)}");
    }

    private (DebugSession Session, OwnProcess Started) Debug(MainWindow window, string configuration)
    {
        Assert.True(window.SelectConfiguration(configuration));
        Ui.Launched(window, window.DebugAsync(), "the launcher to start under the debugger", TimeSpan.FromMinutes(3));
        OwnProcess started = launcher.Launched();
        return (window.Debugger.SessionNamed(configuration)!, started);
    }

    /// <summary>A configuration run in the Run window; the program it started.</summary>
    private OwnProcess Run(MainWindow window, string configuration)
    {
        Assert.True(window.SelectConfiguration(configuration));
        Ui.Launched(window, window.RunAsync(), "the launcher to start", TimeSpan.FromMinutes(3));
        return launcher.Launched();
    }

    /// <summary>The Run window's program has ended, though what it started still writes to its console.</summary>
    private static void Ended(MainWindow window) =>
        Until(() => !window.Runner.IsRunning, () => $"the launcher's end; the Run window shows:\n{Shown(window)}");

    /// <summary>Waited for while the program left writes on, which keeps the window from being quiet; its words made as the
    /// wait gives up.</summary>
    private static void Until(Func<bool> condition, Func<string> what)
    {
        try
        {
            Ui.PumpUntil(condition, "what follows", TimeSpan.FromMinutes(1));
        }
        catch (TimeoutException waited)
        {
            throw new TimeoutException($"Not in time: {what()}", waited);
        }
    }

    private static string Named(OwnProcess left, string? program = null) => WindowWords.HolderProgram(program ?? Launcher.Program, left.Id.ToString(CultureInfo.InvariantCulture)).Shown;

    private static string Shown(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();

    private static string Debugged(MainWindow window, DebugSession session) => window.Debugger.Output(session).ToString()!;

    /// <summary>A program that starts itself again as another ("desk"), sharing its console, and then ends ("leave") or goes
    /// on ("hold"). The other counts its beats in a file after writing each to its output, until told to go; on Windows it may
    /// be the same code built as a desktop program ("desktop"), with a window. Beside it a stand-in for Passenger, which
    /// starts it as a person's program and ends.</summary>
    public sealed class Launcher : SharedProject
    {
        public const string Beat = "desk beats";

        public const string Desktop = "Desktop.exe";

        public static string Program => OperatingSystem.IsWindows() ? "Launcher.exe" : "Launcher";

        private readonly List<OwnProcess> launched = [];

        public Launcher()
            : base("left-")
        {
            TestFolders.Write(Folder, "Launcher.slnx", """<Solution><Project Path="Launcher/Launcher.csproj" /></Solution>""");
            TestFolders.Write(Folder, "Launcher/Launcher.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>", "<AllowUnsafeBlocks>true</AllowUnsafeBlocks>")
                .Replace("</Project>", "  <ItemGroup Condition=\"'$(OS)' == 'Windows_NT'\">\n    <ProjectReference Include=\"../Desktop/Desktop.csproj\" ReferenceOutputAssembly=\"false\" />\n  </ItemGroup>\n</Project>", StringComparison.Ordinal));
            TestFolders.Write(Folder, "Desktop/Desktop.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>", "<AllowUnsafeBlocks>true</AllowUnsafeBlocks>")
                .Replace("<OutputType>Exe</OutputType>", "<OutputType>WinExe</OutputType>", StringComparison.Ordinal)
                .Replace("</Project>", "  <ItemGroup>\n    <Compile Include=\"../Launcher/Program.cs\" />\n  </ItemGroup>\n</Project>", StringComparison.Ordinal));
            TestFolders.Write(Folder, "Launcher/Program.cs", $$"""
                using System.Diagnostics;

                // The desktop program is given the launcher's folder, where the test looks.
                string At(string name) => Path.Combine(args is ["desk", string folder] ? folder : AppContext.BaseDirectory, name);
                if (args is ["desk", ..])
                {
                    if (args is [_, _])
                    {
                        new Thread(() => User32.MessageBox(0, "Left running", "Desktop", 0)) { IsBackground = true }.Start();
                    }
                    string own = $"desk-{Environment.ProcessId}";
                    File.WriteAllText(At(own + ".up"), "");
                    File.WriteAllText(At("desk.new"), Environment.ProcessId.ToString());
                    File.Move(At("desk.new"), At("desk.id"), true);
                    for (int beat = 0; beat < 1500; beat++)
                    {
                        Console.WriteLine("{{Beat}}");
                        if (File.Exists(At(own + ".more")))
                        {
                            File.Delete(At(own + ".more"));
                            for (int line = 0; line < 2000; line++)
                            {
                                Console.WriteLine(new string('m', 200));
                            }
                            if (!OperatingSystem.IsWindows())
                            {
                                // A pipe no one reads ends a program not of .NET, which passes that over, with its next write.
                                using Process sh = Process.Start("/bin/sh", ["-c", "echo told"]);
                                sh.WaitForExit();
                                if (sh.ExitCode != 0)
                                {
                                    return sh.ExitCode;
                                }
                            }
                            File.WriteAllText(At(own + ".written"), "");
                        }
                        File.AppendAllText(At(own + ".beats"), ".");
                        Thread.Sleep(200);
                    }
                    return 0;
                }
                using Process desk = Process.Start(args is [_, "desktop"]
                    ? new ProcessStartInfo(Path.GetFullPath(At("../../../../Desktop/bin/Debug/{{TestProjects.Framework}}/{{Desktop}}")), ["desk", AppContext.BaseDirectory]) { UseShellExecute = true }
                    : new ProcessStartInfo(Environment.ProcessPath!, ["desk"]) { UseShellExecute = false, CreateNoWindow = args is [_, "apart"] })!;
                while (!File.Exists(At($"desk-{desk.Id}.up")))
                {
                    Thread.Sleep(20);
                }
                Console.WriteLine("launched");
                if (args is ["hold", ..])
                {
                    Thread.Sleep(Timeout.Infinite);
                }
                return 0;

                static partial class User32
                {
                    [System.Runtime.InteropServices.LibraryImport("user32", EntryPoint = "MessageBoxW", StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf16)]
                    public static partial int MessageBox(nint owner, string text, string caption, uint kind);
                }

                """);
            TestFolders.Write(Folder, "Keeper/Keeper.csproj", $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <TargetFramework>net{Environment.Version.Major}.0</TargetFramework>
                    <ImplicitUsings>enable</ImplicitUsings>
                    <UseAppHost>false</UseAppHost>
                  </PropertyGroup>
                  <ItemGroup>
                    <Reference Include="Passenger.Core" HintPath="{Path.Combine(AppContext.BaseDirectory, "Passenger.Core.dll")}" />
                  </ItemGroup>
                </Project>
                """);
            TestFolders.Write(Folder, "Keeper/Program.cs", """
                using System.Diagnostics;
                using Passenger.Core;

                ProcessStartInfo start = ChildProcesses.ThePersons(ChildProcesses.Command(args[0], [args[1]]), unseen: args[2] == "unseen");
                start.RedirectStandardOutput = true;
                start.RedirectStandardError = true;
                Process program = ChildProcesses.Start(start);
                while (await ChildProcesses.Output(program).ReadLineAsync() is { } line && line != "launched")
                {
                }
                if (args[1] == "leave")
                {
                    await program.WaitForExitAsync();
                    ChildProcesses.Leave(program.Id);
                    if (args[3] == "end")
                    {
                        // As a window's runner lets go of its console, whose folder closes first.
                        ChildProcesses.DropOutput(ChildProcesses.Output(program), ChildProcesses.Errors(program));
                    }
                }
                if (args[3] == "crash")
                {
                    // Its watchdog hears within seconds which runtime files the programs would leave.
                    await Task.Delay(TimeSpan.FromSeconds(3));
                    Process.GetCurrentProcess().Kill();
                }
                """);
        }

        private string Beside(string name) => PathOf($"Launcher/bin/Debug/{TestProjects.Framework}/{name}");

        private string Of(OwnProcess desk, string name) => Beside($"desk-{desk.Id.ToString(CultureInfo.InvariantCulture)}.{name}");

        /// <summary>The program launched, once it says which process it is.</summary>
        public OwnProcess Launched()
        {
            Ui.PumpUntil(() => File.Exists(Beside("desk.id")), "the launched program to be up", TimeSpan.FromMinutes(2));
            OwnProcess desk = OwnProcess.Of(int.Parse(File.ReadAllText(Beside("desk.id")), CultureInfo.InvariantCulture));
            launched.Add(desk);
            File.Delete(Beside("desk.id"));
            return desk;
        }

        /// <summary>The program left runs on, writing, well past what any grace gives it.</summary>
        public void GoesOn(OwnProcess desk)
        {
            long Beats() => new FileInfo(Of(desk, "beats")) is { Exists: true } file ? file.Length : 0;
            Ui.Hold(TimeSpan.FromSeconds(5), "past every grace a program's end gives what it left");
            Assert.True(Processes.IsRunning(desk.Id), $"What the program started (process {desk.Id}) ended after it, at beat {Beats()}");
            long beats = Beats();
            Ui.PumpUntil(() => Beats() > beats, "what the program started to go on", TimeSpan.FromSeconds(30));
        }

        /// <summary>The program left writes more than a pipe holds, to its end.</summary>
        public void WritesMore(OwnProcess desk)
        {
            File.WriteAllText(Of(desk, "more"), string.Empty);
            Ui.PumpUntil(() => File.Exists(Of(desk, "written")), $"what the program left (process {desk.Id}, {(Processes.IsRunning(desk.Id) ? "running" : "gone")}) to write more than a pipe holds", TimeSpan.FromMinutes(1));
        }

        public void EndAll() => launched.ForEach(desk => desk.Kill());

        public void BuildKeeper()
        {
            ChildResult built = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", PathOf("Keeper/Keeper.csproj"), "-nologo", "-v:q", "-nodeReuse:false"]),
                limit: Restore.Limit)), "Passenger's stand-in to be built");
            Assert.True(built.Succeeded, $"Passenger's stand-in did not build:\n{built.Output}{built.Error}");
        }

        /// <summary>Passenger's stand-in started, to start the launcher <paramref name="how"/> and <paramref name="end"/>.</summary>
        public Process Keep(string how, string seen, string end)
        {
            string keeper = PathOf($"Keeper/bin/Debug/net{Environment.Version.Major}.0/Keeper.dll");
            return ChildProcesses.Start(ChildProcesses.DotnetCommand([keeper, Beside(Program), how, seen, end], Folder));
        }
    }
}
