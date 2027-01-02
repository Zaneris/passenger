using System.Diagnostics;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App.Mcp;
using Passenger.App;
using Passenger.Core;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>Attach Profiler for an agent, and why a memory profile has no heap, McpIdeTests' where what it tests is held to a
/// time: a profile's samples, so the class runs alone.</summary>
[Collection(Alone.Name)]
public sealed class McpIdeProfilingTests(RestoredFolders folders) : McpRig(folders), IClassFixture<RestoredFolders>
{
    /// <summary>An agent's profiles as one flow, sharing one windowless Passenger across its four sequential checks: a
    /// program already running profiled and left running, a memory profile saying why it has no heap, a slow request's
    /// async operations read down its awaits, and a program the debugger holds answered at once, leaving the next free.</summary>
    [Fact]
    public async Task An_agent_profiles_a_running_program_and_says_why_one_has_no_heap_or_is_held_by_the_debugger()
    {
        await TakeFolderAsync();
        // Its build turns .NET's event sources off, as one published with AOT, which Profile's recording of its async operations needs on.
        Write("Sum.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>", "<EventSourceSupport>false</EventSourceSupport>"));
        (string program, string helper) = SnapshotSum();
        await using McpClient client = await Start(["--mcp", Folder], languageServer: false);

        await Flow.StepAsync("an agent profiles a program already running and leaves it running",
            () => An_agent_profiles_a_program_already_running_and_leaves_it_running(client, program, helper));
        await Flow.StepAsync("an agents memory profile says why it has no heap",
            () => An_agents_memory_profile_says_why_it_has_no_heap(client, program, helper));
        await Flow.StepAsync("an agents profile reads a slow requests async operations down its awaits to the slow call",
            () => An_agents_profile_reads_a_slow_requests_async_operations_down_its_awaits_to_the_slow_call(client, program, helper));
        await Flow.StepAsync("an agents profile of a program the debugger holds answers at once and leaves the next free",
            () => An_agents_profile_of_a_program_the_debugger_holds_answers_at_once_and_leaves_the_next_free(client, program, helper));
    }

    /// <summary>Attach Profiler for an agent: the program Run started, profiled from now for a while, left running after. Its
    /// hot spot is named at the editor's line, below a comment whose breaks the compiler counted into the PDB's lines.</summary>
    private async Task An_agent_profiles_a_program_already_running_and_leaves_it_running(McpClient client, string programSource, string helper)
    {
        ResetSum(programSource, helper, ("Program.cs", $"File.WriteAllText(Path.Combine(@\"{Folder}\", \"spin.pid\"), Environment.ProcessId.ToString());\n"
            + "long turns = 0;\nwhile (true)\n{\n    turns = Spin.Turn(turns);\n}\n\n"
            + $"/* Pasted:{(char)0x2028}a{(char)0x2029}b{(char)0x85}c\rd */\nstatic class Spin\n{{\n    public static long Turn(long turns) => turns + 1;\n}}\n"));
        CallToolResult unattached = await Result(client, McpTools.RunProfile, new() { ["attach"] = true, ["seconds"] = 1 });
        Assert.True(unattached.IsError == true, $"Attach Profiler with nothing running answered: {Text(unattached)}");

        Assert.True((await Call(client, McpTools.RunStart, new() { ["waitSeconds"] = 0 })).GetProperty("stillRunning").GetBoolean());
        int spinning = await WrittenId("spin.pid", "the program to start");
        JsonElement profiled = await Call(client, McpTools.RunProfile, new() { ["attach"] = true, ["seconds"] = 2 });
        Assert.True(profiled.GetProperty("samples").GetInt32() > 0, $"Attach Profiler sampled nothing: {profiled.GetRawText()}");
        // The editor's line 11, which the compiler, ending a line at each of the comment's four breaks, numbered 15.
        JsonElement turn = Assert.Single(profiled.GetProperty("hotSpots").EnumerateArray(), h => h.GetProperty("method").GetString()!.Contains("Spin.Turn", StringComparison.Ordinal));
        Assert.True(turn.TryGetProperty("source", out JsonElement source) && source.GetString() == "Program.cs:11", $"Spin.Turn's hot spot is not named at its line: {turn}");
        using Process program = Process.GetProcessById(spinning);
        Assert.True(DotnetProcesses.Runs(program), "The program an agent attached the profiler to ended with its snapshot");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>An agent's profile asking for a memory snapshot hears why it has no heap: without seconds, before anything is
    /// built or run, as the heap is read from the program as it runs; with seconds, of a program that ended before they
    /// passed, in the answer's heap note.</summary>
    private async Task An_agents_memory_profile_says_why_it_has_no_heap(McpClient client, string program, string helper)
    {
        ResetSum(program, helper, ("Program.cs", $"File.WriteAllText(Path.Combine(@\"{Folder}\", \"ran.txt\"), \"ran\");\nConsole.WriteLine(\"done\");\n"));
        string ran = Path.Combine(Folder, "ran.txt");

        CallToolResult refused = await Result(client, McpTools.RunProfile, new() { ["memory"] = true });
        Assert.True(refused.IsError == true && Text(refused).Contains(PassengerTools.MemoryWithoutSeconds, StringComparison.Ordinal),
            $"A memory profile without seconds answered: {Text(refused)}");
        Assert.False(File.Exists(ran), "A memory profile refused for want of seconds ran the program all the same");

        JsonElement ended = await Call(client, McpTools.RunProfile, new() { ["memory"] = true, ["seconds"] = 60 });
        Assert.True(File.Exists(ran), $"The memory profile with seconds never ran the program: {ended.GetRawText()}");
        Assert.True(!ended.TryGetProperty("heap", out JsonElement heap) || heap.ValueKind == JsonValueKind.Null, $"The program that ended at once has a heap: {heap}");
        Assert.True(ended.TryGetProperty("heapNote", out JsonElement note) && note.GetString()?.StartsWith("The program ended before its memory snapshot", StringComparison.Ordinal) == true,
            $"The memory profile of a program that ended before its seconds passed says nothing of why it has no heap: {ended.GetRawText()}");
    }

    /// <summary>An agent's profile of a program whose request awaits a slow call through two async methods reads as the
    /// Async page does: the request its longest operation, mostly awaiting, at its line in the folder's code, what it
    /// awaited in turn down through the two methods to Task.Delay, the slow call; and which methods are not listed.</summary>
    private async Task An_agents_profile_reads_a_slow_requests_async_operations_down_its_awaits_to_the_slow_call(McpClient client, string program, string helper)
    {
        ResetSum(program, helper, ("Program.cs", """
            Request.HandleAsync().Wait();

            static class Request
            {
                public static async Task HandleAsync()
                {
                    await Task.Delay(300);
                    await Orders.GetAsync();
                }
            }

            static class Orders
            {
                public static async Task<int> GetAsync() => await Store.LoadAsync() + 1;
            }

            static class Store
            {
                public static async Task<int> LoadAsync()
                {
                    await Task.Delay(1200);
                    return 41;
                }
            }

            """));
        await Call(client, McpTools.IdeSet, new() { ["changes"] = new Dictionary<string, object> { ["profileAsyncOperations"] = true } });
        JsonElement profiled = await Call(client, McpTools.RunProfile);
        JsonElement operations = profiled.GetProperty("async");
        JsonElement request = operations.GetProperty("longest")[0];
        Assert.True(request.GetProperty("operation").GetString() == "Request.HandleAsync", $"The longest async operation is not the request: {operations}");
        double longest = request.GetProperty("longestMs").GetDouble();
        Assert.True(longest >= 1400 && request.GetProperty("awaitingMs").GetDouble() >= request.GetProperty("totalMs").GetDouble() * 0.9,
            $"The request's run, 1.5 s awaiting its two delays, reads: {request}");
        Assert.True(request.TryGetProperty("source", out JsonElement source) && source.GetString() == "Program.cs:6", $"The request is not named at its first line: {request}");
        string[] awaited = [.. request.GetProperty("awaited").EnumerateArray().Select(a => a.GetProperty("operation").GetString()!)];
        Assert.True(awaited.SequenceEqual(["Task.Delay", "Orders.GetAsync"]), $"What the request awaited, in turn, reads [{string.Join(", ", awaited)}]: {request}");
        JsonElement at = request;
        foreach (string next in (string[])["Orders.GetAsync", "Store.LoadAsync", "Task.Delay"])
        {
            at = at.GetProperty("awaited").EnumerateArray().FirstOrDefault(a => a.GetProperty("operation").GetString() == next);
            Assert.True(at.ValueKind == JsonValueKind.Object, $"The request's awaits do not reach {next}: {request}");
        }
        Assert.True(at.GetProperty("longestMs").GetDouble() >= 1100, $"The slow call reads: {at}");
        Assert.Contains("runtime async", operations.GetProperty("unlisted").GetString(), StringComparison.Ordinal);
        string built = Path.Combine(Folder, "bin", "Debug", TestProjects.Framework, "Sum.dll");
        Assert.True(RuntimeConfig.Read(built)?.Switch(RuntimeSwitches.EventSource) == false, "The program's own build was changed to profile it, or never turned its event sources off");
    }

    /// <summary>An agent's profile of a program the debugger holds answers at once rather than waiting on it: refused while
    /// the program is stopped at a breakpoint; and, the program stopping at another as the profile's time runs out, its run
    /// let go unread, saying so; neither leaves a later profile refused as one already under way.</summary>
    private async Task An_agents_profile_of_a_program_the_debugger_holds_answers_at_once_and_leaves_the_next_free(McpClient client, string program, string helper)
    {
        ResetSum(program, helper, ("Program.cs", "using System.Diagnostics;\n"
            + "Console.WriteLine(\"begun\");\n"
            + "Stopwatch clock = Stopwatch.StartNew();\n"
            + "long turns = 0;\n"
            + "while (clock.Elapsed < TimeSpan.FromSeconds(3)) { turns = Spin.Turn(turns); }\n"
            + "Console.WriteLine($\"spun {turns}\");\n"
            + "while (true) { turns = Spin.Turn(turns); }\n"
            + "static class Spin\n{\n    public static long Turn(long turns) => turns + 1;\n}\n"));
        const string Held = "is paused in the debugger: continue it to profile";
        // Timed against the program's breakpoints, so with no task events, whose wait for the program's start would meet them.
        await Call(client, McpTools.IdeSet, new() { ["changes"] = new Dictionary<string, object> { ["profileAsyncOperations"] = false } });
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 2 });
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 6 });
        await Call(client, McpTools.DebugStart, new() { ["waitSeconds"] = 120 });

        CallToolResult refused = await Result(client, McpTools.RunProfile, new() { ["attach"] = true, ["seconds"] = 1 });
        Assert.True(refused.IsError == true && Text(refused).Contains(Held, StringComparison.Ordinal),
            $"An agent's profile of the program stopped at its breakpoint answered: {Text(refused)}");

        // On to the second breakpoint, three seconds on, which it reaches as the profile's six seconds run.
        await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["waitSeconds"] = 0 });
        CallToolResult letGo = await Result(client, McpTools.RunProfile, new() { ["attach"] = true, ["seconds"] = 6 });
        Assert.True(letGo.IsError == true && Text(letGo).Contains($"{Held} (its run so far was let go unread)", StringComparison.Ordinal),
            $"An agent's profile of the program that stopped at a breakpoint as it ran answered: {Text(letGo)}");

        await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["waitSeconds"] = 0 });
        JsonElement profiled = await Call(client, McpTools.RunProfile, new() { ["attach"] = true, ["seconds"] = 1 });
        Assert.True(profiled.GetProperty("samples").GetInt32() > 0, $"Attach Profiler sampled nothing once the program went on: {profiled.GetRawText()}");
        await Call(client, McpTools.RunStop);
    }
}
