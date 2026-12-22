using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Stop lets a program shut down, as a person presses it: a .NET host stops its services and is disposed of, all it
/// writes meanwhile in its console, and exits with its own code; one that passes over the asking is ended by a second Stop,
/// or at Stop's limit, which its console says; in the Run window, in the terminal and under the debugger, at a breakpoint
/// too; and nothing but the program hears it, another child of Passenger's living on. Its programs share one build.</summary>
[Collection(ProcessAlone.Name)]
public sealed class StopTests : IClassFixture<StopTests.Orders>
{
    private readonly Orders orders;

    public StopTests(Orders orders)
    {
        this.orders = orders;
        orders.Reset();
    }

    private const string Host = "Host";
    private const string Deaf = "Deaf";
    private const string InTerminal = "Host in the terminal";

    /// <summary>The program's own exit code once its host has stopped.</summary>
    private const int Own = 3;

    [AvaloniaFact]
    public void Stop_lets_a_program_run_shut_down_and_ends_one_that_does_not()
    {
        MainWindow window = Open();
        try
        {
            Flow.Step("a host stops its services as it is stopped, its console showing it, and nothing else hears it", () => A_host_shuts_down_in_the_Run_window(window));
            Flow.Step("a rerun starts the program again only once it has shut down", () => A_rerun_waits_for_the_program_to_shut_down(window));
            Flow.Step("a second Stop ends a program that passes over the first", () => A_second_Stop_ends_a_program_at_once(window));
            Flow.Step("a Stop as a rerun waits for the program ends it and starts nothing", () => A_Stop_during_a_rerun_starts_nothing(window));
            Flow.Step("a program still running at the limit is ended and its console says so", () => A_program_is_ended_at_the_limit(window));
            Flow.Step("a host in the terminal shuts down as it does in the Run window", () => A_host_shuts_down_in_the_terminal(window));
            Flow.Step("the parts of a run end at once as their folder closes", () => A_runs_parts_end_with_their_folder(window));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Stop_lets_a_program_debugged_shut_down_and_ends_one_that_does_not()
    {
        MainWindow window = Open();
        try
        {
            Flow.Step("a host debugged stops its services as it is stopped", () => A_debugged_host_shuts_down(window, paused: false, Host));
            Flow.Step("a host held at a breakpoint goes on from it and stops at no other", () => A_debugged_host_shuts_down(window, paused: true, Host));
            Flow.Step("a host debugged in the terminal goes on from its breakpoint and shuts down there", () => A_debugged_host_shuts_down(window, paused: true, InTerminal));
            Flow.Step("a debugged program that passes over the first Stop is ended by a second", () => A_second_Stop_ends_a_debugged_program(window));
            Flow.Step("a debugged program still running at the limit is ended and its console says so", () => A_debugged_program_is_ended_at_the_limit(window));
        }
        finally
        {
            window.Close();
        }
    }

    private MainWindow Open()
    {
        MainWindow window = orders.Open(null, languageServer: false);
        string project = PathNames.Canonical(orders.PathOf("Orders.csproj"));
        window.SetConfigurations(
        [
            new RunConfiguration { Name = Host, Project = project },
            new RunConfiguration { Name = Deaf, Project = project, Arguments = "deaf" },
            new RunConfiguration { Name = InTerminal, Project = project, Console = ConsoleKind.Terminal },
        ], Host);
        return window;
    }

    private void A_host_shuts_down_in_the_Run_window(MainWindow window)
    {
        Run(window, Host);
        using Process other = Bystander();
        try
        {
            Ui.Run(window, AppActions.Stop);
            Assert.True(window.Runner is { WasStopped: true, Stopped: StopWay.Asked }, $"Stop did not ask the program to end: {window.Runner.Stopped}");
            Assert.True(window.Runner.IsRunning && window.Builds.WhyNotStop() is null, "Stop could not be pressed again while the program shut down");
            Assert.Equal(Own, Ui.Await(window.RunEnd, "the host's end"));
            string shown = Shown(window);
            ShutDown(shown);
            Assert.Contains(ProgramStop.Stopping.Shown, shown, StringComparison.Ordinal);
            Assert.DoesNotContain(AtLimit, shown, StringComparison.Ordinal);
            Assert.True(DotnetProcesses.Runs(other), "Another of Passenger's children ended as Stop asked the program to end");
        }
        finally
        {
            ChildProcesses.Kill(other);
        }
    }

    private void A_rerun_waits_for_the_program_to_shut_down(MainWindow window)
    {
        Run(window, Host);
        File.Delete(orders.Settled);
        int first = window.Runner.ProcessId ?? 0;
        Task again = window.Builds.RerunAsync();
        Ui.WaitFor(() => window.Runner.IsRunning && window.Runner.ProcessId is int id && id != first && Shown(window).Contains(Orders.Up, StringComparison.Ordinal),
            () => $"the host to run again: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
        Assert.True(File.Exists(orders.Settled), "Rerun started the program again before its services had stopped");
        Ui.Await(again, "the rerun");
        Ui.Run(window, AppActions.Stop);
        Assert.Equal(Own, Ui.Await(window.RunEnd, "the host's end"));
    }

    private void A_second_Stop_ends_a_program_at_once(MainWindow window)
    {
        Run(window, Deaf);
        Ui.Run(window, AppActions.Stop);
        Ui.PumpUntil(() => Shown(window).Contains(Orders.Asked, StringComparison.Ordinal), "the program to be asked to end", TimeSpan.FromMinutes(1));
        Assert.True(window.Runner is { IsRunning: true, Stopped: StopWay.Asked }, "A program that passed over the asking was ended by it");
        Ui.Run(window, AppActions.Stop);
        int code = Ui.Await(window.RunEnd, "the program's end once Stop was pressed again");
        Assert.True(window.Runner.Stopped == StopWay.Ended && code != 0, $"The second Stop did not end the program ({window.Runner.Stopped}, {ExitCodes.Said(code)})");
        Assert.DoesNotContain(AtLimit, Shown(window), StringComparison.Ordinal);
    }

    private void A_Stop_during_a_rerun_starts_nothing(MainWindow window)
    {
        Run(window, Deaf);
        int first = window.Runner.ProcessId ?? 0;
        Task<Words?> again = window.Builds.RerunAsync();
        Ui.PumpUntil(() => Shown(window).Contains(Orders.Asked, StringComparison.Ordinal), "the rerun to ask the program to end", TimeSpan.FromMinutes(1));
        Ui.Run(window, AppActions.Stop);
        Assert.NotNull(Ui.Await(again, "the rerun to give up"));
        Assert.True(!window.Runner.IsRunning && window.Runner.ProcessId == first, "The rerun started the program again though Stop was pressed");
    }

    private void A_program_is_ended_at_the_limit(MainWindow window)
    {
        using IDisposable limit = Limited();
        Run(window, Deaf);
        Ui.Run(window, AppActions.Stop);
        int code = Ui.Await(window.RunEnd, "the program's end at the limit");
        Assert.True(window.Runner.Stopped == StopWay.Overran && code != 0, $"The program was not ended at the limit ({window.Runner.Stopped}, {ExitCodes.Said(code)})");
        Assert.Contains(AtLimit, Shown(window), StringComparison.Ordinal);
    }

    private void A_host_shuts_down_in_the_terminal(MainWindow window)
    {
        Assert.True(window.SelectConfiguration(InTerminal));
        Ui.Launched(window, window.RunAsync(), "the host to start in the terminal", TimeSpan.FromMinutes(3));
        TerminalRun run = Assert.IsType<TerminalRun>(window.RunInTerminal);
        Ui.WaitFor(() => Screen(run).Contains(Orders.Up, StringComparison.Ordinal), () => $"the host to be up; its tab shows:\n{Screen(run)}", TimeSpan.FromMinutes(1));
        Ui.Run(window, AppActions.Stop);
        Assert.Equal(StopWay.Asked, run.Stopped);
        Assert.Equal(Own, Ui.Await(run.Ended, "the host's end in the terminal"));
        ShutDown(Screen(run));
    }

    private void A_runs_parts_end_with_their_folder(MainWindow window)
    {
        string command = $"\"{Dotnet.Host()}\" \"{orders.Built}\" deaf".Replace('\\', '/');
        window.Session.Configurations.SetOwnRuns([new RunConfiguration { Name = "Both", Kind = RunKind.Projects, Starts = [Part("first"), Part("second")] }]);
        Assert.True(window.SelectConfiguration("Both"));
        Ui.Launched(window, window.RunAsync(), "the run's parts to start", TimeSpan.FromMinutes(1));
        PartRun[] parts = [.. window.RunParts];
        Assert.Equal(["first", "second"], parts.Select(p => p.Name));
        Ui.WaitFor(() => parts.All(p => p.Console.Document.Snapshot.ToString().Contains(Orders.Up, StringComparison.Ordinal)), "each part to be up", TimeSpan.FromMinutes(1));
        int[] processes = [.. parts.Select(p => p.ProcessId ?? 0)];
        Assert.True(window.Perform(AppActions.CloseSolution), $"The solution did not close: {window.Status}");
        Assert.Null(window.Folder);
        Assert.All(processes, process => Assert.True(Processes.Gone(process), $"A part of the run ran on once its folder closed: {Processes.Describe(process)}"));

        RunPart Part(string name) => new(string.Empty, ProjectLaunchAction.Start, string.Empty) { Kind = RunPartKind.Command, Command = command, Name = name };
    }

    private void A_debugged_host_shuts_down(MainWindow window, bool paused, string configuration)
    {
        Assert.True(window.SelectConfiguration(configuration));
        if (paused)
        {
            window.Debugger.Breakpoints.Toggle(orders.Program, orders.LineOf(Orders.Beat));
            window.Debugger.Breakpoints.Toggle(orders.Program, orders.LineOf(Orders.Stopping));
        }
        try
        {
            Ui.Launched(window, window.DebugAsync(), "the host to start under the debugger", TimeSpan.FromMinutes(3));
            DebugSession session = window.Debugger.SessionNamed(configuration) ?? throw new Xunit.Sdk.XunitException($"Debug did not start the host: {Ui.Said(window)}");
            Ui.WaitFor(() => paused ? session.State == DebugState.Paused : Debugged(window, session).Contains(Orders.Up, StringComparison.Ordinal),
                () => $"the host to be {(paused ? "held at the breakpoint" : "up")}; it is {session.State}:\n{Debugged(window, session)}", TimeSpan.FromMinutes(1));
            int stops = 0;
            session.StateChanged += (_, _) => stops += session.State == DebugState.Paused ? 1 : 0;
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => session.State == DebugState.Ended, () => $"the host to end; it is {session.State}:\n{Debugged(window, session)}", TimeSpan.FromMinutes(1));
            Assert.True(session.ExitCode == Own, $"The host did not exit by itself: {(session.ExitCode is { } code ? ExitCodes.Said(code) : "no code")}\n{Debugged(window, session)}");
            Assert.True(stops == 0, "The program stopped at a breakpoint again as it shut down");
            Ui.WaitFor(() => Debugged(window, session).Contains(Orders.Disposed, StringComparison.Ordinal), () => $"the last the host wrote:\n{Debugged(window, session)}");
            ShutDown(Debugged(window, session));
        }
        finally
        {
            foreach (int line in window.Debugger.Breakpoints.In(orders.Program).Select(b => b.Line).ToList())
            {
                window.Debugger.Breakpoints.Toggle(orders.Program, line);
            }
        }
    }

    private void A_second_Stop_ends_a_debugged_program(MainWindow window)
    {
        DebugSession session = DebugDeaf(window);
        Ui.Run(window, AppActions.Stop);
        Ui.PumpUntil(() => Debugged(window, session).Contains(Orders.Asked, StringComparison.Ordinal), "the program to be asked to end", TimeSpan.FromMinutes(1));
        Assert.True(session.State == DebugState.Running && window.Builds.WhyNotStop() is null, $"A program that passed over the asking was ended by it: {session.State}");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => session.State == DebugState.Ended, "the program to end once Stop was pressed again");
        Assert.DoesNotContain(AtLimit, Debugged(window, session), StringComparison.Ordinal);
    }

    private void A_debugged_program_is_ended_at_the_limit(MainWindow window)
    {
        using IDisposable limit = Limited();
        DebugSession session = DebugDeaf(window);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => session.State == DebugState.Ended, "the program to end at the limit");
        Assert.Contains(AtLimit, Debugged(window, session), StringComparison.Ordinal);
    }

    private static DebugSession DebugDeaf(MainWindow window)
    {
        Assert.True(window.SelectConfiguration(Deaf));
        Ui.Launched(window, window.DebugAsync(), "the program to start under the debugger", TimeSpan.FromMinutes(3));
        DebugSession session = window.Debugger.SessionNamed(Deaf) ?? throw new Xunit.Sdk.XunitException($"Debug did not start the program: {Ui.Said(window)}");
        Ui.WaitFor(() => Debugged(window, session).Contains(Orders.Up, StringComparison.Ordinal), "the program to be up", TimeSpan.FromMinutes(1));
        return session;
    }

    /// <summary>A configuration run in the Run window until it says it is up.</summary>
    private static void Run(MainWindow window, string configuration)
    {
        Assert.True(window.SelectConfiguration(configuration));
        Ui.Launched(window, window.RunAsync(), "the program to start", TimeSpan.FromMinutes(3));
        Ui.WaitFor(() => Shown(window).Contains(Orders.Up, StringComparison.Ordinal), () => $"the program to be up; the Run window shows:\n{Shown(window)}", TimeSpan.FromMinutes(1));
    }

    private static string Shown(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();

    private static string Screen(TerminalRun run) => string.Join('\n', run.Session.Screen.Lines.Select(l => l.Text()));

    /// <summary>What a debugged program wrote: in its Debug tab's console, and in its terminal's tab where it runs in one.</summary>
    private static string Debugged(MainWindow window, DebugSession session) =>
        window.Debugger.Tabs.Single(t => t.Session == session).Console.Document.Snapshot + (session.Terminal is { } run ? "\n" + Screen(run) : string.Empty);

    /// <summary>The host shut down whole: its service stopped, then it was disposed of, in what its console shows.</summary>
    private static void ShutDown(string shown)
    {
        int settled = shown.IndexOf(Orders.SettledLine, StringComparison.Ordinal);
        Assert.True(settled >= 0 && shown.IndexOf(Orders.Disposed, settled, StringComparison.Ordinal) > settled,
            $"The host's services did not stop and dispose as it was stopped, or their lines did not reach its console:\n{shown}");
    }

    private static string AtLimit => LaunchWords.StoppedAtLimit(Durations.Words(ProgramStop.Limit)).Shown;

    /// <summary>Stop's limit made short while held.</summary>
    private static IDisposable Limited()
    {
        Environment.SetEnvironmentVariable(ProgramStop.LimitVariable, "1500");
        return new Undone(() => Environment.SetEnvironmentVariable(ProgramStop.LimitVariable, null));
    }

    private sealed class Undone(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>Another child of Passenger's, up, which no Stop of the window's is for: the same program, passing nothing over.</summary>
    private Process Bystander()
    {
        ProcessStartInfo start = ChildProcesses.DotnetCommand([orders.Built, "idle"], orders.Folder);
        start.RedirectStandardOutput = true;
        Process other = ChildProcesses.Start(start);
        Assert.Equal(Orders.Up, Ui.Await(ChildProcesses.Output(other).ReadLineAsync(), "another child of Passenger's to be up"));
        return other;
    }

    /// <summary>One program: a .NET host whose service writes as it stops and as it is disposed of; with "deaf", a program
    /// that passes over Ctrl+C and Ctrl+Break, saying so; with "idle", one that does neither.</summary>
    public sealed class Orders : SharedProject
    {
        public const string Up = "orders up";
        public const string Asked = "orders asked";
        public const string SettledLine = "orders settled";
        public const string Disposed = "orders connection closed";
        public const string Beat = "beats++;";
        public const string Stopping = "await Task.Delay(300, CancellationToken.None);";

        public Orders()
            : base("stop-")
        {
            TestFolders.Write(Folder, "Orders.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>")
                .Replace("</Project>", "  <ItemGroup>\n    <FrameworkReference Include=\"Microsoft.AspNetCore.App\" />\n  </ItemGroup>\n</Project>", StringComparison.Ordinal));
            TestFolders.Write(Folder, "Program.cs", $$"""
                using Microsoft.Extensions.DependencyInjection;
                using Microsoft.Extensions.Hosting;

                if (args is ["idle"])
                {
                    Console.WriteLine("{{Up}}");
                    Thread.Sleep(Timeout.Infinite);
                }
                if (args is ["deaf"])
                {
                    Console.CancelKeyPress += (_, asked) =>
                    {
                        asked.Cancel = true;
                        Console.WriteLine("{{Asked}}");
                    };
                    Console.WriteLine("{{Up}}");
                    Thread.Sleep(Timeout.Infinite);
                }
                HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
                builder.Services.AddHostedService<Settling>();
                using (IHost host = builder.Build())
                {
                    await host.RunAsync();
                }
                return {{Own}};

                sealed class Settling : BackgroundService, IAsyncDisposable
                {
                    protected override async Task ExecuteAsync(CancellationToken stopping)
                    {
                        Console.WriteLine("{{Up}}");
                        int beats = 0;
                        while (!stopping.IsCancellationRequested)
                        {
                            {{Beat}}
                            await Task.Delay(200, CancellationToken.None);
                        }
                    }

                    public override async Task StopAsync(CancellationToken cancel)
                    {
                        await base.StopAsync(cancel);
                        {{Stopping}}
                        Console.WriteLine("{{SettledLine}}");
                        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "settled.txt"), "settled");
                    }

                    public ValueTask DisposeAsync()
                    {
                        Console.WriteLine("{{Disposed}}");
                        return ValueTask.CompletedTask;
                    }
                }

                """);
        }

        public string Program => PathNames.Canonical(PathOf("Program.cs"));

        public string Built => PathOf($"bin/Debug/{TestProjects.Framework}/Orders.dll");

        /// <summary>What its service writes beside the program once it has stopped.</summary>
        public string Settled => PathOf($"bin/Debug/{TestProjects.Framework}/settled.txt");

        public int LineOf(string code) => File.ReadAllLines(Program).ToList().FindIndex(line => line.Contains(code, StringComparison.Ordinal));
    }
}
