using System.Runtime.InteropServices;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.LiveTree;
using Passenger.App.Run.Devices;
using Passenger.App.Testing;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>The app <c>dotnet new maui</c> makes, its iOS head debugged on an iOS simulator chosen beside its run
/// configuration, as the iOS workload lists them, the iOS head's debug path (<see cref="AvaloniaSimulatorTests"/> holds its
/// run path): Debug builds it for the simulator, boots one that is shut down with no window, installs and starts the app
/// with Passenger's relay carried into its data container, where it stops, steps, evaluates and takes Hot Reload's C# and
/// XAML edits; Stop ends the app and takes out what was carried, and a simulator the window booted is shut down as it
/// closes. The tests of the project <c>dotnet new iostest</c> makes run in its app on the simulator, and one is debugged
/// there. Each start a test of its own, so each fits the run's limit on one, an app made and first built once, before any
/// simulator boots, and built again by each start (<see cref="MadeApps"/>, <see cref="MauiApp.FirstBuilt"/>). Skips, saying why, where it cannot run (off a Mac, without MAUI's and iOS's workloads, Xcode,
/// an iPhone simulator or its relay). Debugged, so alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS]
public sealed class MauiSimulatorTests(MadeApps apps) : IClassFixture<MadeApps>
{
    private static TimeSpan Slow => Limits.WithinHang(TimeSpan.FromMinutes(8));

    /// <summary>What the update handler the test adds to the app writes once Hot Reload has applied an edit.</summary>
    private const string Handled = "Update handler called for MainPage";

    /// <summary>The file of that update handler, the test's own beside the template's.</summary>
    private const string UpdateSaid = "UpdateSaid.cs";

    /// <summary>The template's three tests run as the Tests window's Run All runs them: built for the simulator, the app
    /// installed and started there for each test host, which connects to Passenger's client on this Mac's loopback.</summary>
    [AvaloniaFact]
    public void An_iostest_projects_tests_run_in_its_app_on_the_simulator_chosen_beside_its_configuration_each_told_and_the_app_ends_there()
    {
        using IDisposable hang = Limits.BeginHang();
        if (!OperatingSystem.IsMacOS())
        {
            Assert.Skip(Refusals.IosOnMacAlone.Shown);
        }
        (string folder, string project) = DeviceTests();
        (DeviceTarget target, AppleTools tools) = Listed(project);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Choose(window, project, target, MauiApp.DeviceTests);
            Assert.True(window.Perform(AppActions.RunAllTests));
            Ui.WaitFor(() => !window.Tests.IsBusy && window.Tests.Tree.Roots.SelectMany(r => r.Methods).Any(m => m.State != TestState.NotRun),
                () => $"the run of the tests in their app on {target.Name}: {window.BottomPanel.Tests.Status}\n{Ui.Said(window)}", Slow);
            Assert.True(System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern}$", string.Empty) == MauiApp.DeviceTestsRan,
                $"The tests did not run in their app on {target.Name}, each told: {window.BottomPanel.Tests.Status}");
            TestNode failed = window.Tests.Tree.Roots.SelectMany(r => r.Methods).Single(m => m.State == TestState.Failed);
            Assert.Contains("This test is expected to fail", failed.Details, StringComparison.Ordinal);
            Ui.WaitFor(() => !AppRuns(target), () => $"the tests' app to end on {target.Name} once their run was over", TimeSpan.FromSeconds(30));
        }
        finally
        {
            window.Close();
        }
        LeftAsFound(target, tools);
    }

    /// <summary>The tests of the project <c>dotnet new iostest</c> makes, debugged from the Tests window (<see cref="MauiApp.DebugDeviceTests"/>):
    /// the app started on the simulator through Passenger's relay in it as Debug starts an app there, with the Testing
    /// Platform's server options, stopping at a breakpoint in its first test; once it goes on each test is told as a run tells it,
    /// and the app ends there.</summary>
    [AvaloniaFact]
    public void An_iostest_projects_tests_debugged_from_the_tests_window_stop_at_a_breakpoint_in_one_on_the_simulator_then_each_test_is_told_and_the_app_ends_there()
    {
        using IDisposable hang = Limits.BeginHang();
        Relayed();
        (string folder, string project) = DeviceTests();
        (DeviceTarget target, AppleTools tools) = Listed(project);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Choose(window, project, target, MauiApp.DeviceTests);
            MauiApp.DebugDeviceTests(window, project, $"on {target.Name}", Slow);
            Ui.WaitFor(() => !AppRuns(target), () => $"the debugged tests' app to end on {target.Name} once their run was over", TimeSpan.FromSeconds(30));
        }
        finally
        {
            window.Close();
        }
        LeftAsFound(target, tools);
    }

    /// <summary>The project <c>dotnet new iostest</c> makes, restored from nuget.org, as made, or a skip saying why it could not be.</summary>
    private (string Folder, string Project) DeviceTests() => apps.Take("ios-device-tests", folder =>
        Ui.AwaitPumped(Waiting.Apart(() => MauiApp.CreateDeviceTestsAsync(folder, "iostest")), "dotnet new iostest and its restore", Slow));

    /// <summary>Whether a process of this Mac runs the device test project's app installed on the simulator.</summary>
    private static bool AppRuns(DeviceTarget target) => Processes.Listed().Values
        .Any(l => l.Contains($"/Devices/{target.Id}/", StringComparison.Ordinal) && l.Contains($"/{MauiApp.DeviceTests}.app/", StringComparison.Ordinal));

    /// <summary>Debugged from its start, it stops at a breakpoint in its page's constructor, then at its XAML's as the page is
    /// made, steps out of InitializeComponent and evaluates; it takes a C# edit, its handler called where it stopped running
    /// the edit, and its update handler is called once it goes on. A simulator shut down boots while the build runs, and the app
    /// is installed once both are done.</summary>
    [AvaloniaFact]
    public void A_maui_apps_ios_head_debugged_on_a_simulator_stops_in_its_page_and_its_xaml_steps_evaluates_and_takes_a_hot_reload_edit_its_update_handler_called()
    {
        using IDisposable hang = Limits.BeginHang();
        Debugged((window, project, target, tools) =>
        {
            string page = Path.Combine(PathNames.Canonical(Path.GetDirectoryName(project)!), "MainPage.xaml.cs");
            window.OpenFile(page);
            Ui.Settle();
            int line = Array.FindIndex(File.ReadAllLines(page), l => l.Trim() == "InitializeComponent();");
            window.EditorArea.CodeEditor.GoTo(new TextPosition(line, File.ReadAllLines(page)[line].IndexOf('I', StringComparison.Ordinal)));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            if (!target.Running)
            {
                Task<Words?> debugging = window.DebugAsync();
                BootsBesideTheBuild(window, debugging, target, tools);
                Ui.Launched(window, debugging, "the build, the install and the debugged start on the simulator", Slow);
            }
            else
            {
                Ui.Launched(window, window.DebugAsync(), "the build, the install and the debugged start on the simulator", Slow);
            }
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && Shown(window, "this") is not null,
                () => $"the stop at the breakpoint in MainPage's constructor with its locals; the debugger is {window.Debugger.Session?.State.ToString() ?? "not debugging"}: "
                    + $"{Ui.Said(window)}\n{Console(window)}", Slow);
            Assert.Contains("Content = (null)", Shown(window, "this"), StringComparison.Ordinal);
            (string? started, string carried) = Started(window);

            // Breakpoints in the page's XAML, bound in the code MAUI's source generator wrote of it.
            (string xaml, int hello, int clickMe) = MauiApp.XamlBreakpoints(window, project);
            Ui.Run(window, AppActions.Resume);
            MauiApp.StopsInXaml(window, xaml, hello, clickMe, Slow);
            Ui.Run(window, AppActions.StepOut);
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && Shown(window, "this") is { } shown && shown.Contains("ScrollView", StringComparison.Ordinal),
                () => $"the step out of InitializeComponent, the page's content shown made; this is {Shown(window, "this") ?? "not shown"} at {MauiApp.Top(window)}: {Ui.Said(window)}", Slow);
            window.OpenFile(page);
            Dap.EvaluateResponse count = Ui.Await(window.Debugger.Session!.EvaluateAsync("count + 41", (LiveFrame)window.BottomPanel.Debug.Frames[0], Dap.EvaluateContexts.Watch),
                "the page's count, evaluated where the app stopped", Slow);
            Assert.Equal("41", count.Result);

            Typing.Replace(window, "$\"Clicked {count} time\"", "$\"Pressed {count} time\"");
            Ui.Run(window, AppActions.ApplyHotReloadChanges);
            Ui.WaitFor(() => window.Debugger.LastApplied is not null, () => $"Hot Reload to say what it applied: {Ui.Said(window)}", Slow);
            Assert.True(window.Debugger.LastApplied!.Result == HotReloadResult.Applied,
                $"The app on the simulator did not take the edit: {window.Debugger.LastApplied.Said}\n{Console(window)}");
            Ui.Await(window.Debugger.Session!.EvaluateAsync("OnCounterClicked(null, EventArgs.Empty)", (LiveFrame)window.BottomPanel.Debug.Frames[0], Dap.EvaluateContexts.Watch),
                "the click handler the edit changed, called where the app stopped", Slow);
            Dap.EvaluateResponse text = Ui.Await(window.Debugger.Session!.EvaluateAsync("CounterBtn.Text", (LiveFrame)window.BottomPanel.Debug.Frames[0], Dap.EvaluateContexts.Watch),
                "the button's text after the edited handler ran", Slow);
            Assert.True(text.Result == "\"Pressed 1 time\"", $"The click handler ran as built, not as edited: the button says {text.Result}");

            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => Console(window).Contains(Handled, StringComparison.Ordinal),
                () => $"the app's update handler to be called once the app went on: {Ui.Said(window)}\n{Console(window)}", TimeSpan.FromMinutes(1));
            Stopped(window, started, carried);
        });
    }

    /// <summary>A start stopped while its simulator boots beside its build leaves the simulator shut down
    /// (<see cref="StoppedWhileBooting"/>): apart from the start that debugs, as each boots the simulator anew, and one half
    /// booted takes minutes to shut down on a slow Mac.</summary>
    [AvaloniaFact]
    public void A_start_stopped_while_its_simulator_boots_beside_its_build_leaves_it_shut_down()
    {
        using IDisposable hang = Limits.BeginHang();
        Debugged((window, project, target, tools) =>
        {
            Assert.SkipWhen(target.Running, $"{target.Name} runs already, so no start boots it");
            StoppedWhileBooting(window, project, target, tools);
        });
    }

    /// <summary>Debugged with breakpoints in its page's XAML, passed as the page is made, its inspector connected: a tap stops
    /// and steps in its click handler as an edit changed it, at the edit's lines (<see cref="MauiApp.StopsInEditedHandler"/>),
    /// then each XAML edit's code stops where it makes or sets what a breakpoint is on (<see cref="MauiApp.TakesXamlEdits"/>).</summary>
    [AvaloniaFact]
    public void A_maui_apps_ios_head_debugged_on_a_simulator_stops_in_its_edited_click_handler_and_where_each_xaml_edits_code_makes_what_they_are_on()
    {
        using IDisposable hang = Limits.BeginHang();
        Debugged((window, project, _, _) =>
        {
            (string xaml, int hello, int clickMe) = MauiApp.XamlBreakpoints(window, project);
            Ui.Launched(window, window.DebugAsync(), "the build, the install and the debugged start on the simulator", Slow);
            MauiApp.StopsInXaml(window, xaml, hello, clickMe, Slow);
            (string? started, string carried) = Started(window);
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => window.LiveApp is { State: LiveAppState.Connected },
                () => $"the debugged app's inspector to connect; it is {window.LiveApp?.State.ToString() ?? "not made"} ({window.LiveApp?.Problem}): {Ui.Said(window)}\n{Console(window)}", Slow);
            MauiApp.StopsInEditedHandler(window, window.LiveApp!, project, Slow);
            MauiApp.TakesXamlEdits(window, window.LiveApp!, project, (xaml, hello, clickMe), Slow);
            Stopped(window, started, carried);
        });
    }

    /// <summary>The MAUI app's iOS head (<see cref="Prepared"/>) opened with Hot Reload on and its simulator chosen, then
    /// <paramref name="debugged"/>; the simulator left as found once the window has closed.</summary>
    private void Debugged(Action<MainWindow, string, DeviceTarget, AppleTools> debugged)
    {
        (string folder, string project, DeviceTarget target, AppleTools tools) = Prepared();
        MainWindow window = Ui.OpenFolder(folder);
        window.ApplySettings(window.Settings with { HotReload = true });
        try
        {
            Choose(window, project, target);
            debugged(window, project, target, tools);
        }
        finally
        {
            window.Close();
        }
        LeftAsFound(target, tools);
    }

    /// <summary>A start on a simulator shut down boots it while its build runs, and Stop then leaves it shut down by the
    /// time the start answers that it stopped. The update handler's file is stamped anew first, so the start has a build to
    /// run whatever the tests before left built.</summary>
    private static void StoppedWhileBooting(MainWindow window, string project, DeviceTarget target, AppleTools tools)
    {
        File.SetLastWriteTimeUtc(Path.Combine(Path.GetDirectoryName(project)!, UpdateSaid), DateTime.UtcNow);
        Task<Words?> debugging = window.DebugAsync();
        // The window's loop run, never settled, as the start keeps it busy until it ends.
        Ui.PumpUntil(() => debugging.IsCompleted || window.IsBuilding && Up(Ui.AwaitPumped(Waiting.Apart(() => StateAsync(target, tools)), "simctl's devices")),
            $"{target.Name} to boot while the start's build runs", Slow);
        Assert.False(debugging.IsCompleted, $"The start ended before {target.Name} booted beside its build: {Answer(debugging)}{Ui.BuildErrors(window)}{Ui.IdeLogTail()}");
        Ui.AwaitPumped(window.Builds.StopAllAsync(), "Stop's answer once the start it stopped has settled", Slow);
        Assert.Equal(Passenger.App.Run.BuildRunController.StoppedStarting(MauiApp.Name).English, Ui.AwaitPumped(debugging, "the stopped start's answer", Slow)?.English);
        Assert.True(State(target, tools).Contains("(Shutdown)", StringComparison.Ordinal),
            $"The start stopped as {target.Name} booted beside its build left it {State(target, tools)}, where it was shut down before the start");
    }

    /// <summary>The start's simulator up or booting as its build ends, asked of simctl then, rather than booted only once the
    /// build has ended.</summary>
    private static void BootsBesideTheBuild(MainWindow window, Task<Words?> start, DeviceTarget target, AppleTools tools)
    {
        Task<string>? atEnd = null;
        void Built(object? sender, Passenger.App.Run.BuildOutcome outcome) => atEnd ??= Waiting.Apart(() => StateAsync(target, tools));
        window.Builds.BuildFinished += Built;
        try
        {
            Ui.WaitFor(() => atEnd is not null || start.IsCompleted, () => $"the start's build to end: {Ui.Said(window)}", Slow);
        }
        finally
        {
            window.Builds.BuildFinished -= Built;
        }
        Assert.True(atEnd is not null, $"The start ended with no build: {Answer(start)}{Ui.BuildErrors(window)}{Ui.IdeLogTail()}");
        string state = Ui.Await(atEnd, "simctl's devices as the build ended");
        Assert.True(Up(state), $"As the start's build ended simctl listed {target.Name} as {state}, where its boot began with the build");
    }

    /// <summary>Whether a simulator's line in simctl's listing says it is booting or booted.</summary>
    private static bool Up(string state) => state.Contains("(Booting)", StringComparison.Ordinal) || state.Contains("(Booted)", StringComparison.Ordinal);

    /// <summary>A start's answer as it ended, for a failure message.</summary>
    private static string Answer(Task<Words?> start) => start.IsCompletedSuccessfully ? start.Result?.English ?? "it started"
        : start.IsFaulted ? start.Exception!.Message : start.Status.ToString();

    /// <summary>The debugged app's process as simctl said it launched it, and where its start carried what it loads of
    /// Passenger's, read once it has stopped.</summary>
    private static (string? Started, string Carried) Started(MainWindow window) =>
        (SimulatorStart(window.BottomPanel.Debug.Console.Document.Snapshot, window), Carried(window));

    /// <summary>Stop ends the debugged app on the simulator and takes out what its start carried into it.</summary>
    private static void Stopped(MainWindow window, string? started, string carried)
    {
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debug session to end once stopped", TimeSpan.FromMinutes(1));
        Assert.True(started is not null, $"simctl did not say the app's process in the Debug console:\n{Console(window)}");
        Ui.WaitFor(() => !Runs(started!), () => $"the debugged app to end on the simulator once stopped; process {started} still runs", TimeSpan.FromSeconds(30));
        Ui.WaitFor(() => !Directory.Exists(carried), () => $"what the session carried into the app to be taken out once stopped; {carried} is still there", TimeSpan.FromSeconds(30));
    }

    /// <summary>The MAUI template's iOS head, with an update handler that says each type an update changed, as made, and the
    /// simulator to run it on (<see cref="Target"/>), or a skip saying why there is none.</summary>
    private (string Folder, string Project, DeviceTarget Target, AppleTools Tools) Prepared()
    {
        Relayed();
        (string folder, string project) = apps.Take("maui-ios-debug", Made);
        (DeviceTarget target, AppleTools tools) = Listed(project);
        return (folder, project, target, tools);
    }

    /// <summary>The MAUI template's iOS head made, restored and first built in <paramref name="into"/>, with the update
    /// handler; its project, and why it could not be made, or null.</summary>
    private static (string Project, string? Unmade) Made(string into)
    {
        (string project, string? unmade) = Ui.AwaitPumped(Waiting.Apart(() => MauiApp.CreateIosHeadAsync(into)), "dotnet new maui and the iOS head's restore", Slow);
        if (unmade is null)
        {
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(project)!, UpdateSaid), $$"""
                [assembly: System.Reflection.Metadata.MetadataUpdateHandler(typeof(MauiApp1.UpdateSaid))]

                namespace MauiApp1;

                internal static class UpdateSaid
                {
                    public static void UpdateApplication(Type[]? types) => Console.WriteLine($"{{Handled[..^"MainPage".Length]}}{string.Join(", ", (types ?? []).Select(t => t.Name))}");
                }
                """);
            MauiApp.FirstBuilt(project, Slow, "--framework", MauiApp.Ios);
        }
        return (project, unmade);
    }

    /// <summary>The simulator a project of iOS runs on (<see cref="Target"/>) and the Xcode the workload lists it with, or a
    /// skip saying why there is none.</summary>
    private static (DeviceTarget Target, AppleTools Tools) Listed(string project)
    {
        (IReadOnlyList<DeviceTarget> targets, AppleTools? tools, Words? problem) = Ui.Await(Waiting.Apart(() =>
            AppleSimulators.ListAsync(project, MauiApp.Ios, new Dictionary<string, string>(), CancellationToken.None)), "the iOS workload's simulators", Slow);
        if (tools is null)
        {
            Assert.Skip($"There is nothing to run on: {problem?.English}");
        }
        if (Target(targets) is not { } target)
        {
            Assert.Skip("The iOS workload lists no iPhone simulator: add one in Xcode, with its iOS simulator runtime");
            return default;
        }
        return (target, tools);
    }

    /// <summary>The simulator to run on: an iPhone simulator already booted, else the first shut down, which the window boots;
    /// never a device.</summary>
    private static DeviceTarget? Target(IReadOnlyList<DeviceTarget> targets) =>
        targets.Where(t => t is { Platform: TargetPlatform.Ios, Kind: TargetKind.Simulator } && t.Name.StartsWith("iPhone", StringComparison.Ordinal))
            .OrderBy(t => t.Running ? 0 : 1).FirstOrDefault();

    private static void Choose(MainWindow window, string project, DeviceTarget target, string name = MauiApp.Name)
    {
        Ui.WaitFor(() => window.Configurations.Any(c => c.Name == name), () => $"{name}'s run configuration; the window has configurations "
            + $"{string.Join(", ", window.Configurations.Select(c => c.Name))}: {Ui.Said(window)}", Slow);
        Assert.True(window.SelectConfiguration(name));
        ProjectModel model = window.Session.Projects.Single(p => PathNames.Same(p.Path, project));
        window.ChooseRunTarget(model, target);
        Ui.Settle();
        Assert.True(window.Session.Targets.Of(model)?.Key == target.Key, $"{target.Name} was not kept as where {name} runs");
    }

    /// <summary>The app's process as simctl said it launched it, in a console's text; null until it has.</summary>
    private static string? SimulatorStart(TextSnapshot shown, MainWindow window) =>
        window.Debugger.Tabs.Select(t => t.Plan?.Device?.App).LastOrDefault(a => a is not null)?.StartedIn(shown);

    /// <summary>Where the start carried what the app loads of Passenger's in its data container, which it has there now.</summary>
    private static string Carried(MainWindow window)
    {
        SimulatorApp app = window.Debugger.Tabs.Select(t => t.Plan?.Device?.App).LastOrDefault(a => a is not null) as SimulatorApp
            ?? throw new InvalidOperationException("Debug named no app on a simulator");
        Assert.True(File.Exists(Path.Combine(app.Carried, SimulatorApp.RelayFile)), $"The relay was not carried into the app's data container ({app.Carried}), where the app reads it");
        return app.Carried;
    }

    /// <summary>Whether a process of this Mac (a simulator's app is one) still runs.</summary>
    private static bool Runs(string process) =>
        Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("ps", ["-p", process, "-o", "pid="]))), "ps on the app's process").Output.Trim().Length > 0;

    /// <summary>A skip, saying why, off a Mac or where this build carries no debug relay for this Mac's simulators.</summary>
    private static void Relayed()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Assert.Skip(Refusals.IosOnMacAlone.Shown);
        }
        string runtime = $"iossimulator-{(RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64")}";
        if (!File.Exists(CarriedFiles.Relay(runtime, SimulatorApp.RelayFile)))
        {
            Assert.Skip($"This build carries no debug relay for {runtime}, which `just debug-relay apple` makes before a build carries it");
        }
    }

    /// <summary>The simulator as the test found it once the window has closed: shut down again where the window booted it,
    /// still booted where it was already.</summary>
    private static void LeftAsFound(DeviceTarget target, AppleTools tools)
    {
        string expected = target.Running ? "(Booted)" : "(Shutdown)";
        Ui.WaitFor(() => State(target, tools).Contains(expected, StringComparison.Ordinal),
            () => $"{target.Name} to be left {expected} as the window closed; simctl lists it as {State(target, tools)}", TimeSpan.FromMinutes(1));
    }

    /// <summary>The simulator's line in simctl's listing of devices.</summary>
    private static string State(DeviceTarget target, AppleTools tools) => Ui.Await(Waiting.Apart(() => StateAsync(target, tools)), "simctl's devices");

    private static async Task<string> StateAsync(DeviceTarget target, AppleTools tools) =>
        (await ChildProcesses.RunAsync(ChildProcesses.Command(tools.Simctl, ["list", "devices"]))).Output
            .Split('\n').FirstOrDefault(l => l.Contains(target.Id, StringComparison.Ordinal))?.Trim() ?? "not listed";

    private static string Console(MainWindow window) => window.BottomPanel.Debug.Console.Document.Snapshot.ToString();

    /// <summary>A local's value as Variables shows it where the program stopped; null before it shows one.</summary>
    private static string? Shown(MainWindow window, string name) => window.BottomPanel.Debug.Tree.Rows.FirstOrDefault(r => r.Depth == 0 && r.Name == name)?.Value;
}
