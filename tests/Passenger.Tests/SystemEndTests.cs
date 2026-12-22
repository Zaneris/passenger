using System.Diagnostics;
using ModelContextProtocol.Client;
using Passenger.App.Mcp;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A Passenger of its own process the system asks to end (SIGTERM, as a session ending or a plain kill sends it)
/// a moment after its person or its agent worked in it: it ends by itself, exit code 0, never at the limit that spares it
/// the system's kill, what it ran ended with it and what was typed on disk. Windows sends no such signal.</summary>
[AboutMacOS]
public sealed class SystemEndTests(RestoredFolders folders) : McpRig(folders), IClassFixture<RestoredFolders>
{
    [Fact]
    public Task A_passenger_the_system_asks_to_end_keeps_what_was_typed_and_ends_what_it_ran() => Cases.AllAsync(
        ("a person's window running a program", A_persons_window_running_a_program),
        ("an agent's own Passenger with text typed and not saved", An_agents_own_Passenger_with_text_typed_and_not_saved));

    private async Task A_persons_window_running_a_program()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows ends a session through its windows");
        Counting();
        string state = TestFolders.Create("system-end-state-");
        DeleteAtEnd(state);
        string sockets = McpHost.SocketFolderFor(state);
        DeleteAtEnd(sockets);
        Process passenger = StartPassenger(["--headless", Folder, "--run", "Sum"], Folder, new() { [StateStore.Variable] = state });
        int program = await WrittenId("counting.pid", "the program Run started");

        await EndsAsync(passenger, program);
        string[] left = Directory.Exists(sockets) ? [.. Directory.EnumerateFiles(sockets, $"{passenger.Id}*")] : [];
        Assert.True(left.Length == 0, $"The Passenger the system ended left {string.Join(", ", left)} for agents to find");
    }

    private async Task An_agents_own_Passenger_with_text_typed_and_not_saved()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows ends a session through its windows");
        Write("Plan.txt", "plan\n");
        Process passenger = StartPassenger(["--mcp", Folder], languageServer: false);
        await using McpClient client = await Connect(passenger, ["--mcp", Folder]);
        await Call(client, McpTools.Open, new() { ["path"] = "Plan.txt", ["line"] = 1, ["column"] = 1 });
        await Call(client, McpTools.AppType, new() { ["app"] = "ide", ["text"] = "typed " });
        string plan = Path.Combine(Folder, "Plan.txt");
        Assert.Equal("plan\n", File.ReadAllText(plan));

        await EndsAsync(passenger, null);
        Assert.True(File.ReadAllText(plan) == "typed plan\n", $"What was typed the moment before the system ended Passenger is lost: Plan.txt holds \"{File.ReadAllText(plan)}\"");
    }

    /// <summary>The folder's program counting until it is ended, its process's id in counting.pid.</summary>
    private void Counting() => ResetSum(
        $"System.IO.File.WriteAllText(@\"{Path.Combine(Folder, "counting.pid")}\", System.Environment.ProcessId.ToString());\nwhile (true)\n{{\n    System.Threading.Thread.Sleep(50);\n}}\n",
        "static class Helper { }\n");

    /// <summary>Asks a Passenger to end as the system does, and finds it gone by itself in the time a system gives, with the
    /// program it ran.</summary>
    private async Task EndsAsync(Process passenger, int? program)
    {
        long asked = Stopwatch.GetTimestamp();
        OwnProcess.Of(passenger).Terminate();
        await Until(() => !DotnetProcesses.Runs(passenger), "the Passenger the system asked to end to go");
        TimeSpan took = Stopwatch.GetElapsedTime(asked);
        Assert.True(passenger.ExitCode == 0, $"The Passenger the system asked to end went with {ExitCodes.Said(passenger.ExitCode)} after {took.TotalSeconds:0.0} s, not by itself");
        TestContext.Current.TestOutputHelper?.WriteLine($"Ended {took.TotalSeconds:0.00} s after the system asked");
        if (program is int ran)
        {
            await Until(() => !Processes.IsRunning(ran), "the program it ran to end with it");
        }
    }
}
