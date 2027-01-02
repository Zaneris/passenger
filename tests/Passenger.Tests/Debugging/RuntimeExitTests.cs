using System.Diagnostics;
using System.Globalization;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>The debugger outlives the program it debugs, however that ends: .NET 11's debugging library ended its debugger as the
/// program did, where a process it had started ran on, so its end was never told (dotnet/runtime#139290).</summary>
[Collection(DebugSession.Collection)]
public sealed class RuntimeExitTests(ITestOutputHelper output)
{
    [Fact]
    public Task A_program_that_leaves_a_process_running_has_its_end_told_and_its_debugger_ends_of_itself() => Flow.ApartAllAsync(3, () => new RuntimeExitTests(output),
        ("run to its end on the newest .NET", t => t.Its_end_is_told_and_the_debugger_lives_on_past_the_process_it_left(Debuggees.NewestRuntime)),
        ("run to its end on the .NET it targets", t => t.Its_end_is_told_and_the_debugger_lives_on_past_the_process_it_left(null)),
        ("stopped on the newest .NET", t => t.Stopped_the_debugger_ends_of_itself()));

    /// <summary>The end is told with its code after all the program wrote; once the process it left has ended too, whose end the
    /// runtime's pipe to the program sees, the debugger still answers, and ends without a crash.</summary>
    private async Task Its_end_is_told_and_the_debugger_lives_on_past_the_process_it_left(IReadOnlyDictionary<string, string>? environment)
    {
        await using DebugSession host = await StartedAsync(["leaving"], environment);
        (string wrote, int? code) = await host.WaitForEnd();
        Assert.True(code == 7 && LeftBy(wrote) is not null, $"The program that left a process ended with 7, and its debugger told {code?.ToString(CultureInfo.InvariantCulture) ?? "no code"} after it wrote \"{wrote}\"");
        int left = LeftBy(wrote)!.Value;
        Assert.True(Waiting.Until(() => !DotnetProcesses.Runs(left), TimeSpan.FromSeconds(60)), "The process the program left had not ended after a minute");
        await EndsOfItselfAsync(host);
    }

    private async Task Stopped_the_debugger_ends_of_itself()
    {
        await using DebugSession host = await StartedAsync(["leaving", "waits"], Debuggees.NewestRuntime);
        await host.WaitForEvent<OutputEvent>(written => LeftBy(written.Output) is not null);
        await EndsOfItselfAsync(host);
    }

    [Fact]
    public Task A_program_attached_to_that_its_parent_never_collects_has_its_end_told() => Flow.ApartAllAsync(2, () => new RuntimeExitTests(output),
        ("its end is told, and a detach then answered", t => t.Its_end_is_told_though_its_parent_never_collects_it()),
        ("a detach at once after its end is answered", t => t.Let_go_of_as_it_ends_the_debugger_answers()));

    private async Task Its_end_is_told_though_its_parent_never_collects_it()
    {
        await using Uncollected program = await Uncollected.StartAsync(output);
        ChildProcesses.Kill(program.Process);
        await program.Host.WaitForEnd();
        await EndsOfItselfAsync(program.Host);
    }

    private async Task Let_go_of_as_it_ends_the_debugger_answers()
    {
        await using Uncollected program = await Uncollected.StartAsync(output);
        ChildProcesses.Kill(program.Process);
        await EndsOfItselfAsync(program.Host);
    }

    /// <summary>A program attached to, started by a shell that then becomes a program collecting no child (#3825).</summary>
    private sealed class Uncollected(DebugSession host, Process process, Process parent) : IAsyncDisposable
    {
        public DebugSession Host => host;

        public Process Process => process;

        public static async Task<Uncollected> StartAsync(ITestOutputHelper output)
        {
            Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows keeps no ended process for its parent");
            ProcessStartInfo start = new("/bin/sh", ["-c", "\"$@\" >/dev/null & echo $!; exec sleep 600", "sh", Dotnet.Host(), Debuggees.Program("PassengerCases"), "leaving", "waits"])
            {
                RedirectStandardOutput = true,
            };
            Process parent = Process.Start(start)!;
            string? said = await parent.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken);
            Process program = Process.GetProcessById(int.Parse(said!, CultureInfo.InvariantCulture));
            DebugSession host = DebugSession.ForAttach(output, program);
            await host.InitializeAsync();
            await host.AttachAsync(program.Id);
            await host.WaitForInitializedEvent();
            await host.ConfigurationDoneAsync();
            return new Uncollected(host, program, parent);
        }

        public async ValueTask DisposeAsync()
        {
            await host.DisposeAsync();
            ChildProcesses.Kill(parent);
            parent.Dispose();
        }
    }

    private static async Task EndsOfItselfAsync(DebugSession host)
    {
        Assert.True(await host.DisconnectAsync(TimeSpan.FromSeconds(60)), "The debugger left a disconnect unanswered after the program ended");
        Assert.True(host.Ended(TimeSpan.FromSeconds(60)) && host.AdapterCode == 0, $"The debugger ended with {(host.Ended(TimeSpan.Zero) ? host.AdapterCode.ToString(CultureInfo.InvariantCulture) : "nothing, running still")}, where it ends of itself with 0");
    }

    private async Task<DebugSession> StartedAsync(string[] arguments, IReadOnlyDictionary<string, string>? environment) => await DebugSession.ForLaunch(output)
        .InitializeAsync().LaunchAsync(Debuggees.Program("PassengerCases"), stopAtEntry: false, justMyCode: true, arguments, environment: environment)
        .WaitForInitializedEvent().ConfigurationDoneAsync();

    /// <summary>The process the program says it left; null where it said none.</summary>
    private static int? LeftBy(string? wrote) => wrote?.Split('\n').FirstOrDefault(line => line.StartsWith("left ", StringComparison.Ordinal)) is { } line
        && int.TryParse(line.AsSpan(5).Trim(), CultureInfo.InvariantCulture, out int id) ? id : null;
}
