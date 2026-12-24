using Passenger.Core;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>A program whose assembly its build changed after it was compiled, as a Windows Forms app's is so that it runs off Windows
/// (tests/Debuggees/EditedConsoleApp): it runs as its source says on every system, and is debugged by that source.</summary>
[Collection(DebugSession.Collection)]
public sealed class EditedAppTests(ITestOutputHelper output)
{
    private const string App = "EditedConsoleApp", Library = "EditedLibrary";

    [Fact]
    public Task An_app_changed_to_run_off_windows_runs_and_is_debugged_by_its_source() => Flow.ApartAllAsync(1, () => new EditedAppTests(output),
        ("it runs with its threads as it asks for them", _ => It_runs_with_its_threads_as_it_asks()),
        ("breakpoints and steps go by its lines through what was changed", test => test.Breakpoints_and_steps_go_by_its_lines()),
        ("stopping where it starts stops in its own Main", test => test.Stopping_at_the_start_stops_in_its_main()),
        ("a build for Windows has none of it wherever it is made", _ => A_build_for_windows_has_none_of_it()));

    private static async Task A_build_for_windows_has_none_of_it()
    {
        const string Asked = "PassengerFormsOffWindows";
        string project = Path.Combine(Debuggees.Root, "tests", "FormsApp", "FormsApp.csproj");
        foreach ((string system, bool changes) in new[] { ("win-x64", false), ("win-arm64", false), ("linux-x64", true), ("osx-arm64", true), (string.Empty, !OperatingSystem.IsWindows()) })
        {
            ChildResult told = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["msbuild", project, $"-getProperty:{Asked}", $"-property:RuntimeIdentifier={system}"]), cancel: TestContext.Current.CancellationToken);
            Assert.True(bool.TryParse(told.Output.Trim(), out bool does) && does == changes, $"a build for \"{system}\" says {told.Output}{told.Error}, not {changes}");
        }
    }

    private static async Task It_runs_with_its_threads_as_it_asks()
    {
        ChildResult ran = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand([Debuggees.Program(App), "one"]), cancel: TestContext.Current.CancellationToken);
        Assert.True((ran.ExitCode, ran.Output.Trim()) == (42, "worked 20, library 21, main STA"), $"it ended with {ran.ExitCode}, saying {ran.Output}{ran.Error}");
    }

    private async Task Breakpoints_and_steps_go_by_its_lines()
    {
        int asked = Debuggees.Line(App, "thread.SetApartmentState(ApartmentState.STA);");
        int worked = Debuggees.Line(App, "worked = state == ApartmentState.STA ? 20 : 1;");
        int inLibrary = Debuggees.Line(Library, "Apart.cs", "thread.SetApartmentState(ApartmentState.STA);");
        await using DebugSession session = DebugSession.ForLaunch(output);
        await session.InitializeAsync().LaunchAsync(Debuggees.Program(App), stopAtEntry: false, justMyCode: true).WaitForInitializedEvent();
        await session.BreakpointsAsync([asked, worked], Debuggees.Source(App, "Program.cs")).BreakpointsAsync(inLibrary, Debuggees.Source(Library, "Apart.cs")).ConfigurationDoneAsync();
        StoppedEvent stopped = await session.WaitForStoppedEvent();
        Assert.Equal(asked, stopped.Line);
        stopped = await session.StepInAsync(stopped.ThreadId!.Value).WaitForStoppedEvent();
        Assert.True(stopped.Line == asked + 1, $"Step Into at the changed call goes to line {stopped.Line}, not past it");
        stopped = await session.ContinueAsync().WaitForStoppedEvent();
        Assert.Equal(worked, stopped.Line);
        Assert.Contains(await session.LocalsAsync(stopped), local => local is { Name: "state", Value: "STA" });
        stopped = await session.ContinueAsync().WaitForStoppedEvent();
        Assert.Equal((inLibrary, Debuggees.Source(Library, "Apart.cs")), (stopped.Line, stopped.ReadStopInfo().filePath));
        stopped = await session.StepOverAsync(stopped.ThreadId!.Value).WaitForStoppedEvent();
        Assert.Equal(inLibrary + 1, stopped.Line);
    }

    private async Task Stopping_at_the_start_stops_in_its_main()
    {
        await using DebugSession session = DebugSession.ForLaunch(output);
        await session.InitializeAsync().LaunchAsync(Debuggees.Program(App), stopAtEntry: true, justMyCode: true).WaitForInitializedEvent();
        await session.ConfigurationDoneAsync();
        StoppedEvent stopped = await session.WaitForStoppedEvent();
        DapStackFrame top = await session.TopFrameAsync(stopped.ThreadId!.Value);
        Assert.True(top.Line == Debuggees.Line(App, "private static int Main(string[] arguments)") + 1, $"it stops at line {top.Line} in {top.Name}");
    }
}
