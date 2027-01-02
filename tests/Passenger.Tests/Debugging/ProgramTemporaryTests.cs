using System.Diagnostics;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>A program whose temporary folder isn't the debugger's is debugged as any other: its runtime keeps the debugger's pipes
/// in its own, where .NET's debugging library never looked (#3827).</summary>
[Collection(DebugSession.Collection)]
public sealed class ProgramTemporaryTests(ITestOutputHelper output)
{
    [Fact]
    public Task A_program_with_a_temporary_folder_of_its_own_is_debugged() => Flow.ApartAllAsync(3, () => new ProgramTemporaryTests(output),
        ("launched with one", t => t.Launched_it_stops_and_its_end_is_told()),
        ("attached to", t => t.Attached_to_as_it_runs_it_is_paused()),
        ("one that isn't there is said", t => t.A_folder_that_is_not_there_is_named()));

    private static Dictionary<string, string> With(string folder) => new() { ["TMPDIR"] = folder };

    private async Task Launched_it_stops_and_its_end_is_told()
    {
        await using DebugSession host = DebugSession.ForLaunch(output);
        await host.InitializeAsync().LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, ["changes"], environment: With(TestFolders.Create("own-temporary"))).WaitForInitializedEvent();
        await host.BreakpointsAsync(Debuggees.Line("PassengerCases", "Changes.cs", "return quantity; // shown"), Debuggees.Source("PassengerCases", "Changes.cs")).ConfigurationDoneAsync();
        Assert.Equal(StopReasons.Breakpoint, (await host.WaitForStoppedEvent()).Reason);
        await host.BreakpointsAsync([], Debuggees.Source("PassengerCases", "Changes.cs"));
        await host.ContinueAsync();
        Assert.Equal(0, (await host.WaitForEnd()).ExitCode);
    }

    private async Task Attached_to_as_it_runs_it_is_paused()
    {
        await using DebugSession host = DebugSession.ForAttach(output, startSuspended: false, out Process debuggee, programEnvironment: With(TestFolders.Create("own-temporary")));
        await host.InitializeAsync().AttachAsync(debuggee.Id).WaitForInitializedEvent();
        await host.ConfigurationDoneAsync();
        await host.RequestAsync(DapCommands.Pause, new ThreadArguments(0));
        Assert.Equal(StopReasons.Pause, (await host.WaitForStoppedEvent()).Reason);
    }

    private async Task A_folder_that_is_not_there_is_named()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' pipes are in no folder");
        string gone = Path.Combine(TestFolders.Create("own-temporary"), "gone");
        await using DebugSession host = DebugSession.ForLaunch(output);
        await host.InitializeAsync().LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, ["changes"], environment: With(gone)).WaitForInitializedEvent();
        DapException refused = await Assert.ThrowsAsync<DapException>(() => host.ConfigurationDoneAsync());
        Assert.Contains(DebuggerWords.TemporaryGone(gone).English, refused.Reason, StringComparison.Ordinal);
    }
}
