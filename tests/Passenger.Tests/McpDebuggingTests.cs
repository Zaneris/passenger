using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Lsp;

namespace Passenger.Tests;

/// <summary>An agent with no window (<c>--mcp</c>) where it debugs, or where what it tests is held to a time (a call's
/// progress told every second): the code found, its warnings read and the program debugged, launched and attached to; a
/// debugged test run's tally; a debug session stopped as it starts; and a long call's progress. So it runs alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpDebuggingTests : McpRig, IClassFixture<RestoredFolders>
{
    /// <summary>The fixture each step of a flow takes for an instance of its own.</summary>
    private readonly RestoredFolders restored;

    public McpDebuggingTests(RestoredFolders folders)
        : base(folders) => restored = folders;

    /// <summary>Of a COM type put into a program the compiler keeps the members its code uses: one it doesn't is said to be left out, where
    /// the compiler's words deny that the type has it.</summary>
    [Fact]
    public async Task A_member_of_a_com_type_the_program_doesnt_hold_is_said_to_be_left_out()
    {
        await TakeFolderAsync();
        Write("Shapes/Interop.Shapes.csproj", TestProjects.Library());
        Write("Shapes/Shapes.cs", """
            using System.Runtime.InteropServices;
            [assembly: ImportedFromTypeLib("Shapes")]
            [assembly: Guid("5F1C9E4E-3C0B-4C57-9D0F-4C6C4B6E1A11")]
            namespace Shapes
            {
                [ComImport, Guid("5F1C9E4E-3C0B-4C57-9D0F-4C6C4B6E1A12"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
                public interface ICircle
                {
                    int Radius { get; }
                    int Area { get; }
                }
            }
            """);
        Write("Com/Com.csproj", TestProjects.Console().With("  <ItemGroup>\n    <ProjectReference Include=\"../Shapes/Interop.Shapes.csproj\" EmbedInteropTypes=\"true\" />\n  </ItemGroup>\n"));
        Write("Com/Program.cs", "static class Program\n{\n    static void Main()\n    {\n        Shapes.ICircle? circle = null;\n        int radius = circle?.Radius ?? 1;\n        System.Console.Write(radius);\n    }\n}\n");
        await using McpClient client = await Start(["--mcp", Path.Combine(Folder, "Com")]);
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 7 });
        Assert.Equal("paused", (await Call(client, McpTools.DebugStart, new() { ["waitSeconds"] = 120 })).GetProperty("state").GetString());
        string said = Text(await Result(client, McpTools.DebugEvaluate, new() { ["expression"] = "circle.Area" }));
        Assert.Contains(DebuggerWords.MemberNotEmbedded(type: "ICircle", member: "Area").English, said, StringComparison.Ordinal);
        await Call(client, McpTools.RunStop);
    }

    [Fact]
    public async Task An_agent_with_a_windowless_Passenger_finds_code_reads_its_warnings_and_debugs_it()
    {
        await TakeFolderAsync();
        // A name that has the one asked for in it, in a file the server reads before Helper.cs.
        Write("Aaa.cs", "static class Aaa\n{\n    public static int TwiceMore(int value) => value;\n}\n");
        await using McpClient client = await Start(["--mcp", Folder]);
        IList<McpClientTool> tools = await Exchange("Listing the tools", TimeSpan.FromMinutes(1), cancel => client.ListToolsAsync(cancellationToken: cancel).AsTask());
        // An agent's own Passenger lists every tool but those that mean something only beside a person, which --mcp-attach lists too.
        string[] built = [.. typeof(PassengerTools).GetMethods().Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name).OfType<string>()
            .Where(t => !McpTools.AttachedOnly.Contains(t)).Order(StringComparer.Ordinal)];
        Assert.Equal(built, tools.Select(t => t.Name).Order(StringComparer.Ordinal));
        // Agents that find tools by their names alone see them listed so: an area, its tools standing together, and what one does there.
        string[] areas = ["code", "container", "database", "debug", "engine", "git", "history", "ide", "nuget", "project", "run", "terminal", "test", "ui"];
        string[] unlike = [.. built.Concat(McpTools.AttachedOnly).Where(t => !System.Text.RegularExpressions.Regex.IsMatch(t, $"^({string.Join('|', areas)})(_[a-z]+)+$"))];
        Assert.True(unlike.Length == 0, $"An agent's tool is named area_what, its area one of {string.Join(", ", areas)}: {string.Join(", ", unlike)}");
        string testsRun = Assert.Single(tools, t => t.Name == McpTools.TestRun).Description;
        Assert.True(testsRun.Contains("Testing Platform", StringComparison.Ordinal) && testsRun.Contains("xUnit v3", StringComparison.Ordinal),
            $"test_run tells an agent its tests run otherwise than they do: {testsRun}");
        // Every session pays to read the list, so it says each thing once, a parameter several share in the instructions, and is held under 60.5 KB.
        string told = Told(client, attached: false);
        foreach (string shared in (string[])["symbol", "within", "control", "session", "resource", "waitSeconds"])
        {
            Assert.True(told.Contains($"- {shared}: ", StringComparison.Ordinal), $"The instructions don't say what {shared} takes, which no tool says: {told}");
            Assert.Empty(tools.Where(t => t.ProtocolTool.InputSchema.GetProperty("properties").TryGetProperty(shared, out JsonElement parameter)
                && parameter.TryGetProperty("description", out _)).Select(t => t.Name));
        }
        Assert.DoesNotContain(tools, t => SaysNothing(t.ProtocolTool.InputSchema));
        Assert.DoesNotContain(tools, t => t.ProtocolTool.Annotations?.Title is not null);
        string[] untitled = [.. tools.Where(t => string.IsNullOrWhiteSpace(t.ProtocolTool.Title)).Select(t => t.Name)];
        Assert.True(untitled.Length == 0, $"An agent's client shows these tools by their bare names, as they have no title: {string.Join(", ", untitled)}");
        int listed = tools.Sum(t => JsonSerializer.Serialize(t.ProtocolTool, ModelContextProtocol.McpJsonUtilities.DefaultOptions).Length);
        Assert.True(listed < 60_500, $"The tools an agent reads as each session starts take {listed} bytes");

        // A tool's refusal reads alike whichever tool refuses: Passenger's words alone.
        CallToolResult unread = await Result(client, McpTools.CodeOutline, new() { ["path"] = "Nowhere.cs" });
        CallToolResult unbuilt = await Result(client, McpTools.ProjectBuild, new() { ["publish"] = "Nowhere" });
        Assert.True(unread.IsError == true && Text(unread).StartsWith("No file is at Nowhere.cs", StringComparison.Ordinal)
            && unbuilt.IsError == true && Text(unbuilt).StartsWith("No project Nowhere", StringComparison.Ordinal),
            $"Two tools' refusals read otherwise than in Passenger's words alone: outline's \"{Text(unread)}\", build's \"{Text(unbuilt)}\"");
        // An argument's refusal too, whether the tool's work began or not: never .NET's name of the parameter after the words, nor the SDK's words alone.
        CallToolResult unacted = await Result(client, McpTools.IdeAction, new() { ["action"] = "nowhere.action" });
        CallToolResult unfiled = await Result(client, McpTools.CodeProblems, new() { ["from"] = 3 });
        Assert.True(unacted.IsError == true && Text(unacted).StartsWith("No action is called nowhere.action: ", StringComparison.Ordinal) && Text(unacted).EndsWith(" holds it", StringComparison.Ordinal)
            && unfiled.IsError == true && Text(unfiled).StartsWith("from reads on a file's findings: ", StringComparison.Ordinal) && Text(unfiled).EndsWith(" a path within", StringComparison.Ordinal),
            $"Two tools' refusals of an argument read otherwise than in Passenger's words alone: ide_action's \"{Text(unacted)}\", diagnostics' \"{Text(unfiled)}\"");

        // The symbol named as asked comes first, so a limit of one finds it rather than one with the name inside its own.
        JsonElement symbol = Assert.Single((await Call(client, McpTools.CodeFindSymbol, new() { ["query"] = "Twice", ["limit"] = 1 })).EnumerateArray());
        Assert.Equal(("Twice", "Helper.cs", 3), (symbol.GetProperty("name").GetString(), symbol.GetProperty("path").GetString(), symbol.GetProperty("line").GetInt32()));

        // Code in an answer reads as written, its quotes and angle brackets as they are, not as \u0022s an agent pays for.
        string found = Text(await Result(client, McpTools.CodeFindText, new() { ["text"] = "total {total}" }));
        Assert.True(found.Contains("Console.WriteLine($\\\"total {total}\\\");", StringComparison.Ordinal) && !found.Contains("\\u00", StringComparison.Ordinal),
            $"code_find_text wrote a line of code as: {found}");

        JsonElement warning = Assert.Single((await Call(client, McpTools.CodeProblems, new() { ["path"] = "Helper.cs" })).EnumerateArray(),
            d => d.GetProperty("code").GetString() == "CS0219");
        Assert.Equal("warning", warning.GetProperty("severity").GetString());
        Assert.Equal(5, warning.GetProperty("line").GetInt32());
        // One rule run over the solution whatever its severity, as Run Inspection by Name runs it; one no analyzer reports refused.
        string[] unnecessary = [.. (await Call(client, McpTools.CodeProblems, new() { ["rule"] = "IDE0059" })).EnumerateArray()
            .Select(d => $"{d.GetProperty("code").GetString()} {d.GetProperty("path").GetString()}:{d.GetProperty("line").GetInt32()}:{d.GetProperty("column").GetInt32()}")];
        Assert.True(unnecessary is ["IDE0059 Helper.cs:5:13"], $"diagnostics of the rule IDE0059 listed [{string.Join("; ", unnecessary)}], not Helper.cs's unused value alone");
        CallToolResult unknown = await Result(client, McpTools.CodeProblems, new() { ["rule"] = "PSG9999" });
        Assert.True(unknown.IsError == true && Text(unknown).Contains("No analyzer of the solution reports PSG9999", StringComparison.Ordinal),
            $"diagnostics of a rule no analyzer reports answered {Text(unknown)}");

        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 4 });
        JsonElement stop = await Call(client, McpTools.DebugStart);
        Assert.Equal("paused", stop.GetProperty("state").GetString());
        Assert.StartsWith("Program.cs:4:", stop.GetProperty("location").GetString(), StringComparison.Ordinal);
        Assert.Equal("1", Local(stop, "i"));
        Assert.Equal("0", Local(stop, "total"));
        Assert.Equal("42", (await Call(client, McpTools.DebugEvaluate, new() { ["expression"] = "Helper.Twice(i) + 40" })).GetProperty("value").GetString());
        JsonElement ran = await Call(client, McpTools.DebugEvaluate, new() { ["expression"] = "System.GC.Collect()" });
        Assert.True((ran.GetProperty("value").GetString(), ran.GetProperty("type").GetString()) == (DebuggerWords.RanWithNoValue.English, "void"),
            $"debug_evaluate of a call that returns nothing answered {ran}");
        int depth = stop.GetProperty("frames").GetArrayLength();
        foreach ((string tool, Dictionary<string, object?> arguments) in new (string, Dictionary<string, object?>)[]
        {
            (McpTools.DebugEvaluate, new() { ["expression"] = "i", ["frame"] = 99 }),
            (McpTools.DebugEvaluate, new() { ["expression"] = "i", ["value"] = "1", ["frame"] = 99 }),
        })
        {
            CallToolResult past = await Result(client, tool, arguments);
            Assert.True(past.IsError == true && Text(past).Contains("There is no frame 99: the stopped thread has ", StringComparison.Ordinal)
                && Text(past).Contains($"{depth} frame", StringComparison.Ordinal),
                $"{tool} in frame 99 of a stack {depth} deep answered: {Text(past)}");
        }

        stop = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" });
        Assert.Equal("2", Local(stop, "i"));

        // An agent's next step may be a click the debugger never sees, so the answer comes once the breakpoint is bound.
        JsonElement later = Assert.Single((await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 6 })).EnumerateArray(),
            b => b.GetProperty("line").GetInt32() == 6);
        Assert.Equal("bound", later.GetProperty("status").GetString());
        // Turned off it is kept, and stays off through a change that doesn't say otherwise.
        JsonElement off = Assert.Single((await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 6, ["enabled"] = false })).EnumerateArray(), b => b.GetProperty("line").GetInt32() == 6);
        Assert.False(off.GetProperty("enabled").GetBoolean());
        JsonElement changed = Assert.Single((await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 6, ["condition"] = "true" })).EnumerateArray(), b => b.GetProperty("line").GetInt32() == 6);
        Assert.False(changed.GetProperty("enabled").GetBoolean(), "A change to a breakpoint turned off turned it on");
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 6, ["remove"] = true });

        // An edit made while paused runs once it goes on: Twice(2) and Twice(3) add one each.
        await Call(client, McpTools.IdeOpen, new() { ["path"] = "Helper.cs", ["line"] = 6, ["column"] = 25 });
        await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["app"] = "ide", ["text"] = " + 1" });

        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 4, ["remove"] = true });
        stop = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" });
        Assert.Equal("exception", stop.GetProperty("reason").GetString());
        Assert.StartsWith("InvalidOperationException: the end", stop.GetProperty("exception").GetString(), StringComparison.Ordinal);
        string output = (await Call(client, McpTools.RunOutput, new() { ["of"] = "debug" })).GetString()!;
        Assert.True(output.Contains("total 14", StringComparison.Ordinal), $"The edit made while paused did not run once the program went on:\n{output}");

        // The pointer rested rather than pressed, a tip's words come in the answer, and nothing is clicked (#3582).
        string rested = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["app"] = "ide", ["control"] = "#SearchButton", ["count"] = 0 }));
        Assert.True(rested.Contains(ActionTitles.GoToEverything.English, StringComparison.Ordinal), $"The pointer rested on the magnifier, whose tip names Go to Everything, answered: {rested}");
        Assert.StartsWith("Nothing in", Text(await Call(client, McpTools.UiTree, new() { ["app"] = "ide", ["filter"] = nameof(Passenger.App.Navigation.SymbolPopup) })), StringComparison.Ordinal);

        CallToolResult picture = await Result(client, McpTools.UiShow, new() { ["app"] = "ide" });
        ImageContentBlock image = Assert.IsType<ImageContentBlock>(picture.Content[0]);
        Assert.Equal("image/png", image.MimeType);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], image.DecodedData.Slice(0, 4).ToArray());

        await Call(client, McpTools.RunStop);
        Assert.Equal("not debugging", (await Call(client, McpTools.DebugState)).GetProperty("state").GetString());

        CallToolResult refused = await Result(client, McpTools.DebugStep, new() { ["kind"] = "continue" });
        Assert.True(refused.IsError);
        Assert.Contains("debug_start starts it", Assert.IsType<TextContentBlock>(Assert.Single(refused.Content)).Text, StringComparison.Ordinal);

        // A program already running, started as a terminal would start it.
        ProcessStartInfo start = ChildProcesses.Command(Debugging.Helpers.Debuggees.Apphost("LoopingConsoleApp"), ["sleep"]);
        start.RedirectStandardOutput = true;
        using (Process looping = ChildProcesses.Start(start))
        {
            try
            {
                Assert.Equal("looping", looping.StandardOutput.ReadLine());
                JsonElement program = Assert.Single((await Call(client, McpTools.DebugState, new() { ["of"] = "processes" })).EnumerateArray(), p => p.GetProperty("processId").GetInt32() == looping.Id);
                Assert.Equal("LoopingConsoleApp", program.GetProperty("program").GetString());
                string source = Debugging.Helpers.Debuggees.Source("LoopingConsoleApp", "Program.cs");
                int line = Debugging.Helpers.Debuggees.Line("LoopingConsoleApp", "turns++;");
                await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = source, ["line"] = line });
                // Waited for as long as a loaded machine takes to attach and bind; the answer comes as soon as it stops.
                JsonElement attached = await Call(client, McpTools.DebugStart, new() { ["attach"] = true, ["processId"] = looping.Id, ["waitSeconds"] = 60 });
                Assert.True(attached.GetProperty("state").GetString() == "paused"
                    && attached.TryGetProperty("reason", out JsonElement reason) && reason.GetString() == Passenger.Dap.StopReasons.Breakpoint,
                    $"The attached program did not stop at its breakpoint: {attached}");
                Assert.EndsWith($"Program.cs:{line}:5", attached.GetProperty("location").GetString(), StringComparison.Ordinal);
                Assert.True(long.TryParse(Local(attached, "turns"), out long turns) && turns >= 0, $"The stop's locals had no count of turns: {attached}");
                // Paused in its sleep, below the runtime's frames: an evaluation reads the locals of the frame the stop shows.
                await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = source, ["line"] = line, ["remove"] = true });
                await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["waitSeconds"] = 0 });
                JsonElement pausedInSleep = await Call(client, McpTools.DebugStep, new() { ["kind"] = "pause" });
                string counted = Local(pausedInSleep, "turns") ?? throw new Xunit.Sdk.XunitException($"The pause's locals had no count of turns: {pausedInSleep}");
                JsonElement evaluated = await Call(client, McpTools.DebugEvaluate, new() { ["expression"] = "turns" });
                Assert.True(evaluated.GetProperty("value").GetString() == counted
                    && (!evaluated.TryGetProperty("frame", out JsonElement below) || below.GetString()!.Contains("Program.cs:", StringComparison.Ordinal)),
                    $"Evaluating turns, which the pause listed as {counted}, did not read it in the stop's frame: {evaluated}");
                // Attached to as it ran, it reads its input from what started it, never the debugger: input is refused, saying so.
                CallToolResult typed = await Result(client, McpTools.RunInput, new() { ["text"] = "hello" });
                Assert.True(typed.IsError == true && Text(typed).Contains(Refusals.InputFromStarter("LoopingConsoleApp", "from what started it").English, StringComparison.Ordinal),
                    $"run_input to a program the debugger attached to did not refuse, saying where it reads its input: {Text(typed)}");
                Assert.Equal("Detached from LoopingConsoleApp, which runs on", (await Call(client, McpTools.RunStop, new() { ["detach"] = true })).GetString());
                Assert.Equal("not debugging", (await Call(client, McpTools.DebugState)).GetProperty("state").GetString());
                Assert.False(looping.WaitForExit(TimeSpan.FromSeconds(2)), "The program the agent detached from ended");
            }
            finally
            {
                ChildProcesses.Kill(looping);
            }
        }

        // The C# server never takes a project file, so its problems come from the editor's marks: the server's would be none.
        await Call(client, McpTools.IdeOpen, new() { ["path"] = "Sum.csproj", ["line"] = 7, ["column"] = 1 });
        await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["app"] = "ide", ["text"] = "<Import Project=\"Missing.props\" />" });
        JsonElement missing = Assert.Single((await Call(client, McpTools.CodeProblems, new() { ["path"] = "Sum.csproj" })).EnumerateArray());
        Assert.Equal(("error", 7), (missing.GetProperty("severity").GetString(), missing.GetProperty("line").GetInt32()));
        Assert.Contains("Missing.props", missing.GetProperty("message").GetString(), StringComparison.Ordinal);
        // The hover card's lines end as the system's do (Windows' "\r\n").
        string framework = (await Call(client, McpTools.CodeSymbol, new() { ["path"] = "Sum.csproj", ["line"] = 4, ["column"] = 8 })).GetString()!.ReplaceLineEndings("\n");
        Assert.True(framework.StartsWith($"TargetFramework = {TestProjects.Framework}\nMSBuild property, set in Sum.csproj, line 4", StringComparison.Ordinal),
            $"code_symbol on a project file's property did not say its value and where it was set: {framework}");
    }

    /// <summary>An agent's stops and breakpoints as one flow, sharing one warm session across Sum steps: a million-char
    /// local, a debugged test run's tally, async unhandled exceptions, Release stepping and attach, lambda/invalid/temp/
    /// waiting breakpoints, recorded step-back, step-back before calls, library step-back, unloaded recorder, and loops.</summary>
    [Fact]
    public async Task An_agents_debugger_stops_steps_and_binds_breakpoints_as_the_code_is_written()
    {
        restored.Expect(3);
        await Flow.ApartAllAsync(3, () => new McpDebuggingTests(restored),
            ("sum debugger stops and breakpoints on one warm session", async t =>
            {
                await t.TakeFolderAsync();
                (string program, string helper) = t.SnapshotSum();
                await using McpClient client = await t.Start(["--mcp", t.Folder], languageServer: false);

                await t.An_agents_stops_beside_a_million_character_local_answer_its_first_characters_and_its_length(client, program, helper);
                await t.ClearBreakpointsAsync(client);
                await t.An_agents_breakpoint_given_a_lambdas_column_stops_inside_it_and_one_on_its_line_at_the_statement(client, program, helper);
                await t.ClearBreakpointsAsync(client);
                await t.An_agents_breakpoint_in_a_lambda_written_away_from_its_closed_file_stops_at_the_statement_listed_by_its_line(client, program, helper);
                await t.ClearBreakpointsAsync(client);
                await t.An_agents_breakpoint_outside_a_files_lines_or_in_no_file_is_refused_and_none_is_kept(client, program, helper);
                await t.ClearBreakpointsAsync(client);
                await t.An_agents_temporary_breakpoint_and_one_waiting_for_a_tracepoint_stop_as_they_say_and_are_listed_so(client, program, helper);
            }),
            ("sum debugger recording calls alone on one warm session", async t =>
            {
                await t.TakeFolderAsync();
                (string program, string helper) = t.SnapshotSum();
                t.Write("Properties/launchSettings.json", DebuggerRig.CallsAlone);
                await using McpClient client = await t.Start(["--mcp", t.Folder], languageServer: false);

                await t.An_agents_recorded_run_steps_back_into_a_call_it_ran_past_and_reads_its_argument_and_return(client, program, helper);
                await t.ClearBreakpointsAsync(client);
                await t.An_agents_step_back_before_any_call_of_its_own_goes_to_mains_start_saying_so(client, program, helper);
                await t.ClearBreakpointsAsync(client);
                await t.An_agents_step_back_to_a_call_library_code_made_stands_at_the_line_that_called_the_library(client, program, helper);
                await t.ClearBreakpointsAsync(client);
                await t.An_agents_step_back_through_a_loop_reading_lines_goes_turn_by_turn_each_with_the_line_it_read(client, program, helper);
            }),
            ("sum debugger recording and release stepping on one warm session", async t =>
            {
                await t.TakeFolderAsync();
                (string program, string helper) = t.SnapshotSum();
                await using McpClient client = await t.Start(["--mcp", t.Folder], languageServer: false);

                await t.An_agents_step_back_goes_line_by_line_each_with_its_locals_as_they_were(client, program, helper);
                await t.ClearBreakpointsAsync(client);
                await t.A_release_builds_step_out_stops_in_its_caller_and_a_step_over_at_its_next_statement(client, program, helper);
                await t.ClearBreakpointsAsync(client);
                await t.An_agents_attach_to_a_running_release_build_reads_its_module_and_frames_as_its_own(client, program, helper);
            }),
            ("an agent going on from a stop in a debugged test run gets its tally as it ends",
                t => t.An_agent_going_on_from_a_stop_in_a_debugged_test_run_gets_its_tally_as_it_ends()),
            ("an async programs unhandled exception stops at its throw with its locals once and a caught one stops nothing",
                t => t.An_async_programs_unhandled_exception_stops_at_its_throw_with_its_locals_once_and_a_caught_one_stops_nothing()),
            ("an agent paused at a deadlock reads which threads wait and where", t => t.An_agent_paused_at_a_deadlock_reads_which_threads_wait_and_where()),
            ("an agents run whose recorder did not load says so at its stop and a step back",
                t => t.An_agents_run_whose_recorder_did_not_load_says_so_at_its_stop_and_a_step_back()));
    }

    /// <summary>Removes every active line breakpoint and closes open editor tabs on a shared debug MCP session.</summary>
    private async Task ClearBreakpointsAsync(McpClient client)
    {
        JsonElement listed = await Call(client, McpTools.DebugState, new() { ["of"] = "breakpoints" });
        foreach (JsonElement bp in listed.EnumerateArray())
        {
            if (!bp.TryGetProperty("path", out JsonElement path) || path.ValueKind != JsonValueKind.String
                || !bp.TryGetProperty("line", out JsonElement line) || line.ValueKind != JsonValueKind.Number)
            {
                continue;
            }
            Dictionary<string, object?> remove = new() { ["path"] = path.GetString(), ["line"] = line.GetInt32(), ["remove"] = true };
            if (bp.TryGetProperty("column", out JsonElement column) && column.ValueKind == JsonValueKind.Number)
            {
                remove["column"] = column.GetInt32();
            }
            await Call(client, McpTools.DebugBreakpoint, remove);
        }
        await Result(client, McpTools.IdeAction, new() { ["action"] = Passenger.App.AppActions.CloseAllTabs });
    }

    /// <summary>Two threads each holding the lock the other waits for: debug_state's threads name both, each at its own line in the
    /// wait, beside the one stopped; one asked for by its id answers its frames, and an id that is none is refused with those there are.</summary>
    private async Task An_agent_paused_at_a_deadlock_reads_which_threads_wait_and_where()
    {
        await TakeFolderAsync();
        Write("Program.cs", """
            using System.Threading;
            object one = new(), two = new();
            CountdownEvent held = new(2);
            Thread first = new(First) { Name = "First" }, second = new(Second) { Name = "Second" };
            first.Start();
            second.Start();
            first.Join();

            void First()
            {
                lock (one)
                {
                    held.Signal();
                    held.Wait();
                    lock (two) { }
                }
            }

            void Second()
            {
                lock (two)
                {
                    held.Signal();
                    held.Wait();
                    lock (one) { }
                }
            }
            """.ReplaceLineEndings("\n"));
        await using McpClient client = await Start(["--mcp", Folder], languageServer: false);
        await Call(client, McpTools.DebugStart, new() { ["waitSeconds"] = 1 });
        JsonElement[] threads = [];
        Deadline until = Deadline.In(TimeSpan.FromMinutes(1).Scaled());
        while (!until.Passed && !(Waits("First", 15) && Waits("Second", 25)))
        {
            JsonElement stop = await Call(client, McpTools.DebugStep, new() { ["kind"] = "pause" });
            Assert.Equal("paused", stop.GetProperty("state").GetString());
            threads = [.. (await Call(client, McpTools.DebugState, new() { ["of"] = "threads" })).EnumerateArray()];
            if (!(Waits("First", 15) && Waits("Second", 25)))
            {
                await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["waitSeconds"] = 1 });
            }
        }
        Assert.True(Waits("First", 15) && Waits("Second", 25), $"Paused at two threads waiting for each other's lock, debug_state's threads were [{string.Join("; ", threads)}]");
        Assert.Single(threads, t => t.TryGetProperty("stopped", out JsonElement stopped) && stopped.ValueKind == JsonValueKind.True);
        int id = threads.Single(t => t.GetProperty("name").GetString() == "Second").GetProperty("id").GetInt32();
        JsonElement second = await Call(client, McpTools.DebugState, new() { ["of"] = $"threads {id}" });
        Assert.True(second.GetProperty("frames").EnumerateArray().Any(f => f.GetString()!.Contains("Program.cs:25", StringComparison.Ordinal)), $"The second thread's own frames were {second}");
        CallToolResult none = await Result(client, McpTools.DebugState, new() { ["of"] = "threads 0" });
        Assert.True(none.IsError == true && Text(none).Contains(id.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal), $"A thread that isn't there was answered {Text(none)}");

        bool Waits(string name, int line) => threads.Any(t => t.GetProperty("name").GetString() == name && t.TryGetProperty("at", out JsonElement at)
            && at.GetString()?.Contains($"Program.cs:{line}", StringComparison.Ordinal) == true && t.TryGetProperty("in", out JsonElement inside) && inside.ValueKind == JsonValueKind.String);
    }

    /// <summary>An agent's run stopped after a loop: debug_step back goes to the lines before it one at a time, the loop's last turn with
    /// total as it was before it, into the call that line made, and to the line that last changed total.</summary>
    private async Task An_agents_step_back_goes_line_by_line_each_with_its_locals_as_they_were(McpClient client, string program, string helper)
    {
        ResetSum(program, helper);
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 6 });
        await Call(client, McpTools.DebugStart);
        foreach ((string kind, string at, string name, string value) in new[]
        {
            ("back", "Program.cs:2", "total", "12"), ("back", "Program.cs:2", "i", "3"), ("back", "Program.cs:5", "total", "12"), ("back", "Program.cs:4", "total", "6"),
            ("into", "Helper.cs:4", "value", "3"), ("over", "Helper.cs:5", "value", "3"), ("over", "Helper.cs:6", "unused", "1"), ("out", "Program.cs:4", "Twice() returned", "6"),
        })
        {
            JsonElement stood = await Call(client, McpTools.DebugStep, new() { ["kind"] = kind });
            Holds(stood, at, name, value, $"debug_step {kind}");
        }
        foreach (string was in new[] { "2", "0" })
        {
            Holds(await Call(client, McpTools.DebugStep, new() { ["changed"] = "total" }), "Program.cs:4", "total", was, "debug_step to where total changed");
        }
        await Call(client, McpTools.RunStop);

        static void Holds(JsonElement stood, string at, string name, string value, string asked) =>
            Assert.True(stood.TryGetProperty("at", out JsonElement place) && place.GetString()?.EndsWith(at, StringComparison.Ordinal) == true
                && stood.GetProperty("values").EnumerateArray().Any(v => v.GetProperty("name").GetString() == name && v.GetProperty("value").GetString() == value),
                $"{asked} answered {stood}, where it stands at {at} with {name} {value}");
    }

    /// <summary>An agent's recorded run of a loop reading lines and calling none of its own code, given its lines through
    /// run_input while stopped before the loop, then stopped after it: debug_step back goes turn by turn, each turn's line in
    /// its words at the line reading it, and of timeline lists each turn's call and return at that line.</summary>
    private async Task An_agents_step_back_through_a_loop_reading_lines_goes_turn_by_turn_each_with_the_line_it_read(McpClient client, string program, string helper)
    {
        ResetSum(program, helper, ("Program.cs", "int total = 0;\nwhile (Console.ReadLine() is { } line && line != \"quit\")\n{\n    total += line.Length;\n}\nConsole.WriteLine($\"total {total}\");\n"));
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 1 });
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 6 });
        JsonElement stop = await Call(client, McpTools.DebugStart);
        Assert.True(stop.GetProperty("location").GetString() == "Program.cs:1:1", $"debug_start answered {stop}, where it stops before the loop");
        foreach (string line in new[] { "add 5", "sub 2", "quit" })
        {
            await Call(client, McpTools.RunInput, new() { ["text"] = line });
        }
        stop = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" });
        Assert.True(stop.GetProperty("location").GetString() == "Program.cs:6:1" && Local(stop, "total") == "10",
            $"debug_step answered {stop}, where the loop read the three lines given and stopped after it, total 10");
        foreach (string read in new[] { "quit", "sub 2", "add 5" })
        {
            JsonElement back = await Call(client, McpTools.DebugStep, new() { ["kind"] = "back" });
            Assert.True(back.GetProperty("said").GetString()?.Contains($" · Console.ReadLine() returned \"{read}\" · ", StringComparison.Ordinal) == true
                && back.GetProperty("at").GetString()?.EndsWith("Program.cs:2", StringComparison.Ordinal) == true,
                $"debug_step back answered {back}, where it stands at the loop's line, Program.cs:2, reading \"{read}\"");
        }
        JsonElement timeline = await Call(client, McpTools.DebugState, new() { ["of"] = "timeline" });
        string[] turns = [.. timeline.EnumerateArray().Where(m => m.GetProperty("said").GetString()!.StartsWith("Console.ReadLine()", StringComparison.Ordinal))
            .Select(m => $"{m.GetProperty("said").GetString()} at {m.GetProperty("at").GetString()}")];
        Assert.True(turns.Length == 6 && turns.All(turn => turn.EndsWith(" at Program.cs:2", StringComparison.Ordinal)),
            $"debug_state of timeline listed the loop's turns as {string.Join(" | ", turns)}, where each line's read is a call and its return at Program.cs:2");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>An agent's recorded run stopped before Twice(2): back stands at Main's line calling Twice, its return beside it,
    /// into at Twice's start, which debug_state names as the past stop; of timeline and of calls list them; Twice's return by
    /// its number stands at Main's line as back did, refusing Set Next Statement, forward the live stop; back to Main's start,
    /// out to the live stop running nothing.</summary>
    private async Task An_agents_recorded_run_steps_back_into_a_call_it_ran_past_and_reads_its_argument_and_return(McpClient client, string program, string helper)
    {
        ResetSum(program, helper);
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 4, ["condition"] = "i == 2" });
        JsonElement stop = await Call(client, McpTools.DebugStart);
        Assert.Equal(("Program.cs:4:5", "2"), (stop.GetProperty("location").GetString(), Local(stop, "i")));
        Assert.True(Recording(stop)?.StartsWith("Recording: ", StringComparison.Ordinal) == true && Recording(stop)!.Contains(" moments led to this stop (", StringComparison.Ordinal),
            $"debug_start answered {stop}, where its stop says the program records by default and how many moments it holds");

        JsonElement back = await Call(client, McpTools.DebugStep, new() { ["kind"] = "back" });
        Assert.True(back.GetProperty("kind").GetString() == DapMomentKinds.Return && Valued(back, "Twice() returned") == "2" && At(back).EndsWith("Program.cs:4", StringComparison.Ordinal)
            && back.GetProperty("frames")[0].GetString()?.EndsWith("Helper.cs:7", StringComparison.Ordinal) == true
            && back.GetProperty("frames")[1].GetString()?.EndsWith("Program.cs:4", StringComparison.Ordinal) == true,
            $"debug_step back answered {back}, where it stands at Main's line Program.cs:4 calling Twice, Twice's return of 2 beside it, Twice at its end, Helper.cs:7, above");
        back = await Call(client, McpTools.DebugStep, new() { ["kind"] = "into" });
        Assert.True(back.GetProperty("kind").GetString() == DapMomentKinds.Call && back.GetProperty("said").GetString()?.Contains("Twice(1) called", StringComparison.Ordinal) == true
            && Valued(back, "value") == "1" && At(back).EndsWith("Helper.cs:4", StringComparison.Ordinal), $"debug_step into answered {back}, where Twice was called with 1, at its start");
        // An expression is read at the moment shown, never at the live stop, whose i is 2 and total is 2.
        JsonElement given = await Call(client, McpTools.DebugEvaluate, new() { ["expression"] = "value" });
        Assert.True(given.GetProperty("value").GetString() == "1", $"debug_evaluate of value with Twice(1) shown answered {given}, where the call was given 1");
        CallToolResult unchanged = await Result(client, McpTools.DebugStep, new() { ["changed"] = "value" });
        string first = DebuggerWords.NoOtherValue(Words.Verbatim("value"), Words.Verbatim("1"), Words.Verbatim("Twice(1)")).English;
        Assert.True(unchanged.IsError == true && Text(unchanged).Contains(first, StringComparison.Ordinal), $"debug_step to where value changed answered {Text(unchanged)}, where Twice was called once: {first}");
        foreach ((string what, Dictionary<string, object?> asked) in new (string, Dictionary<string, object?>)[]
        {
            ("a name of the live stop's", new() { ["expression"] = "i" }), ("a value set", new() { ["expression"] = "value", ["value"] = "9" }), ("a mark", new() { ["expression"] = "value", ["mark"] = true }),
        })
        {
            CallToolResult unread = await Result(client, McpTools.DebugEvaluate, asked);
            Assert.True(unread.IsError == true, $"debug_evaluate of {what} with a recorded moment shown answered {Text(unread)}, where the moment holds none and nothing reaches the program");
        }
        // To a line from a moment shown, through the recording as Run to Cursor goes: the live stop stands there, nothing run.
        JsonElement ran = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["path"] = "Program.cs", ["line"] = 4 });
        while (ran.TryGetProperty("moment", out _))
        {
            ran = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["path"] = "Program.cs", ["line"] = 4 });
        }
        Assert.True(ran.GetProperty("location").GetString() == "Program.cs:4:5" && (Local(ran, "i"), Local(ran, "total")) == ("2", "2"),
            $"debug_step to Program.cs:4 from a recorded moment answered {ran}, where it goes through the recording to the live stop, i and total still 2");
        await Call(client, McpTools.DebugStep, new() { ["kind"] = "back" });
        back = await Call(client, McpTools.DebugStep, new() { ["kind"] = "into" });
        JsonElement live = await Call(client, McpTools.DebugState);
        Assert.True(live.GetProperty("location").GetString() == "Program.cs:4:5" && live.TryGetProperty("past", out JsonElement past)
            && past.GetString()?.Contains($"recorded moment {back.GetProperty("moment").GetInt32()} ", StringComparison.Ordinal) == true,
            $"debug_state with Twice's call shown answered {live}, where it gives the live stop and names the moment the window shows");
        JsonElement timeline = await Call(client, McpTools.DebugState, new() { ["of"] = "timeline" });
        // The breakpoint's first hit went on before Twice(1), its condition false; the newest last, as the Timeline lists them.
        Assert.Equal(["The breakpoint went on: its condition i == 2 was false", "Twice(1)", "Twice() returned 2"],
            timeline.EnumerateArray().TakeLast(3).Select(m => m.GetProperty("said").GetString()));
        Assert.True(Recording(live)?.StartsWith($"Recording: {timeline.GetArrayLength()} moments ", StringComparison.Ordinal) == true,
            $"debug_state at the recorded stop said {Recording(live) ?? "nothing of its recording"}, where of timeline lists {timeline.GetArrayLength()} moments");
        // of calls lists a method's recorded calls as This Method does: Twice's one, by a line of it, and the stop's own, Main's, running still.
        JsonElement twice = Assert.Single((await Call(client, McpTools.DebugState, new() { ["of"] = "calls Helper.cs:3" })).EnumerateArray());
        Assert.True((Joined(twice, "arguments"), twice.GetProperty("ended").GetString(), twice.GetProperty("result").GetString(), twice.GetProperty("from").GetString())
            == ("value: 1", DapCallEnds.Returned, "2", "Program.cs:4"),
            $"debug_state of calls Helper.cs:3 answered {twice}, where Twice was called once from Program.cs:4 with value 1 and returned 2");
        JsonElement main = Assert.Single((await Call(client, McpTools.DebugState, new() { ["of"] = "calls" })).EnumerateArray());
        Assert.True(main.GetProperty("ended").GetString() == DapCallEnds.Running, $"debug_state of calls answered {main}, where the stop's method, Main, runs still");

        // A return by its number stands where the steps stand at it: Main's line calling Twice, as back showed it (#2659).
        JsonElement chosen = await Call(client, McpTools.DebugStep, new() { ["moment"] = timeline[timeline.GetArrayLength() - 1].GetProperty("moment").GetInt32() });
        Assert.True(chosen.GetProperty("kind").GetString() == DapMomentKinds.Return && Valued(chosen, "Twice() returned") == "2" && At(chosen).EndsWith("Program.cs:4", StringComparison.Ordinal),
            $"debug_step to the newest moment by its number answered {chosen}, where Twice's return of 2 stands at Main's line calling it, as a step back stood");
        // Only the live stop takes Set Next Statement: a past moment's refuses it, moving nothing.
        CallToolResult moved = await Result(client, McpTools.DebugStep, new() { ["kind"] = "jump", ["path"] = "Program.cs", ["line"] = 4 });
        Assert.True(moved.IsError == true && Text(moved).Contains(Refusals.NextStatementAtLiveStop.English, StringComparison.Ordinal),
            $"debug_step at a past moment answered {Text(moved)}, where only the live stop takes it");
        stop = await Call(client, McpTools.DebugStep, new() { ["kind"] = "forward" });
        Assert.True(stop.GetProperty("location").GetString() == "Program.cs:4:5" && Local(stop, "i") == "2" && !stop.TryGetProperty("past", out _),
            $"debug_step forward past the newest step answered {stop}, where the live stop is, no past one shown");
        JsonElement start = await Call(client, McpTools.DebugStep, new() { ["kind"] = "back" });
        while (start.GetProperty("said").GetString()?.StartsWith("Moment ", StringComparison.Ordinal) == true && !start.GetProperty("said").GetString()!.Contains(" · Main(", StringComparison.Ordinal))
        {
            start = await Call(client, McpTools.DebugStep, new() { ["kind"] = "back" });
        }
        Assert.True(start.GetProperty("kind").GetString() == DapMomentKinds.Call, $"debug_step back to the earliest step answered {start}, where Main's call is its start");
        // A step from a moment shown goes on through the recording, out of Main, running still, to the live stop, running nothing.
        stop = await Call(client, McpTools.DebugStep, new() { ["kind"] = "out" });
        Assert.True(stop.GetProperty("location").GetString() == "Program.cs:4:5" && (Local(stop, "i"), Local(stop, "total")) == ("2", "2") && !stop.TryGetProperty("past", out _),
            $"debug_step out from Main's start answered {stop}, where it goes on through the recording to the live stop, i and total still 2");
        // On to Twice(2): the call before was given another value, which is where this one's changed.
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Helper.cs", ["line"] = 5 });
        stop = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" });
        Assert.Equal(("Helper.cs:5:9", "2"), (stop.GetProperty("location").GetString(), Local(stop, "value")));
        foreach (string was in new[] { "2", "1" })
        {
            JsonElement changed = await Call(client, McpTools.DebugStep, new() { ["changed"] = "value" });
            Assert.True(changed.GetProperty("kind").GetString() == DapMomentKinds.Call && Valued(changed, "value") == was && At(changed).EndsWith("Helper.cs:4", StringComparison.Ordinal),
                $"debug_step to where value changed answered {changed}, where Twice was given {was} at its start");
        }
        await Call(client, McpTools.RunStop);

        static string? Recording(JsonElement stop) => stop.TryGetProperty("recording", out JsonElement said) ? said.GetString() : null;

        static string At(JsonElement moment) => moment.TryGetProperty("at", out JsonElement at) ? at.GetString() ?? string.Empty : string.Empty;

        static string Joined(JsonElement call, string name) => string.Join(", ", call.GetProperty(name).EnumerateArray().Select(e => e.GetString()));

        static string? Valued(JsonElement moment, string name) => moment.GetProperty("values").EnumerateArray()
            .FirstOrDefault(v => v.GetProperty("name").GetString() == name) is { ValueKind: JsonValueKind.Object } found ? found.GetProperty("value").GetString() : null;
    }

    /// <summary>A top-level program stopped after LINQ ran its lambda and the serializer read a record's getter: debug_step back
    /// stands at the getter's return at the line serializing (3), then at the lambda's last return at the LINQ line (2), each
    /// where the program's own code called the library; where the frames up to it could not be read (x64), saying its line
    /// was not recorded, never Main's first line (#2683).</summary>
    private async Task An_agents_step_back_to_a_call_library_code_made_stands_at_the_line_that_called_the_library(McpClient client, string program, string helper)
    {
        ResetSum(program, helper, ("Program.cs", "Plant rose = new(\"Rose\", 2);\nint[] doubled = [.. new[] { 1, 2 }.Select(n => n * 2)];\nstring text = System.Text.Json.JsonSerializer.Serialize(rose);\n"
            + "Console.WriteLine($\"{doubled.Length} {text}\");\nrecord Plant(string Name, double Litres)\n{\n    public int Days => (int)Litres;\n}\n"));
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 4 });
        JsonElement stop = await Call(client, McpTools.DebugStart);
        Assert.True(stop.GetProperty("location").GetString() == "Program.cs:4:1", $"debug_start answered {stop}, where it stops at Program.cs:4");
        foreach ((string returned, int line) in new[] { ("Days returned 2", 3), ("returned 4", 2) })
        {
            JsonElement back = await Call(client, McpTools.DebugStep, new() { ["kind"] = "back" });
            string at = back.TryGetProperty("at", out JsonElement place) ? place.GetString() ?? string.Empty : string.Empty;
            Assert.True(back.GetProperty("said").GetString()?.Contains(returned, StringComparison.Ordinal) == true
                && (at.EndsWith($"Program.cs:{line}", StringComparison.Ordinal)
                    || System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture != System.Runtime.InteropServices.Architecture.Arm64
                        && at.EndsWith(Passenger.Dap.DebuggerWords.FrameLineUnrecorded(string.Empty).English, StringComparison.Ordinal)),
                $"debug_step back answered {back}, where {returned} stands at Program.cs:{line}, the line of the program's own code that called the library");
        }
        await Call(client, McpTools.RunStop);
    }

    /// <summary>A top-level program stopped at its second line, before any call of its own: debug_step back goes to Main's
    /// start, saying no call of the person's code ran between it and the stop, nothing recorded before it, and forward comes
    /// back to the stop.</summary>
    private async Task An_agents_step_back_before_any_call_of_its_own_goes_to_mains_start_saying_so(McpClient client, string program, string helper)
    {
        ResetSum(program, helper, ("Program.cs", "string x = \"hello\";\nint n = Helper.Twice(3);\nConsole.WriteLine(x + n);\n"));
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 2 });
        JsonElement stop = await Call(client, McpTools.DebugStart);
        Assert.True(stop.TryGetProperty("location", out JsonElement located) && located.GetString() == "Program.cs:2:1" && Local(stop, "x") == "\"hello\"",
            $"debug_start of a program setting x then calling Twice answered {stop}, where it stops at Program.cs:2 with x \"hello\"");
        JsonElement owner = await Call(client, McpTools.DebugStep, new() { ["kind"] = "back" });
        Assert.True(owner.GetProperty("kind").GetString() == DapMomentKinds.Call && owner.GetProperty("said").GetString()?.Contains(" · Main(", StringComparison.Ordinal) == true
            && owner.GetProperty("said").GetString()!.EndsWith($" · {Passenger.App.Debugging.DebuggingWords.NothingCalledBeforeStop("Program.cs:2").English}", StringComparison.Ordinal)
            && owner.GetProperty("at").GetString()?.EndsWith("Program.cs:1", StringComparison.Ordinal) == true,
            $"debug_step back at a top-level program's second line answered {owner}, where it goes to Main's start saying no call of the person's code ran before the stop");
        CallToolResult earliest = await Result(client, McpTools.DebugStep, new() { ["kind"] = "back" });
        Assert.True(earliest.IsError == true && Text(earliest).Contains(Refusals.EarliestMoment.English, StringComparison.Ordinal),
            $"debug_step back from Main's start answered {Text(earliest)}, where nothing is recorded before it");
        stop = await Call(client, McpTools.DebugStep, new() { ["kind"] = "forward" });
        Assert.True(stop.GetProperty("location").GetString() == "Program.cs:2:1" && !stop.TryGetProperty("past", out _),
            $"debug_step forward from Main's start answered {stop}, where it comes back to the live stop");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>An agent's debug_start of a program whose runtime does not load the recorder, a file no system loads given in
    /// its place, stops as it would: its answer and debug_state's say the recorder did not load, where a run that recorded
    /// nothing yet counts its moments, and a step back is refused saying so.</summary>
    private async Task An_agents_run_whose_recorder_did_not_load_says_so_at_its_stop_and_a_step_back()
    {
        await TakeFolderAsync();
        string folder = TestFolders.Create("recorder-");
        DeleteAtEnd(folder);
        TestFolders.Write(folder, "not-a-library", "a recorder no system loads\n");
        await using McpClient client = await Start(["--mcp", Folder],
            environment: new() { [global::Passenger.Dap.AdapterEnvironment.RecorderVariable] = Path.Combine(folder, "not-a-library") }, languageServer: false);
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 4 });
        JsonElement stop = await Call(client, McpTools.DebugStart);
        Assert.True((stop.GetProperty("location").GetString(), Recording(stop)) == ("Program.cs:4:5", DebuggerWords.RecorderNotLoaded.English),
            $"debug_start of a program whose runtime did not load the recorder answered {stop}, where it stops at Program.cs:4 saying the recorder did not load");
        JsonElement state = await Call(client, McpTools.DebugState);
        Assert.True(Recording(state) == DebuggerWords.RecorderNotLoaded.English, $"debug_state at the stop answered {state}, where it says the recorder did not load");
        CallToolResult back = await Result(client, McpTools.DebugStep, new() { ["kind"] = "back" });
        Assert.True(back.IsError == true && Text(back).Contains(DebuggerWords.RecorderNotLoaded.English, StringComparison.Ordinal),
            $"debug_step back where the recorder did not load answered {Text(back)}, where it is refused saying so");
        await Call(client, McpTools.RunStop);

        static string? Recording(JsonElement stop) => stop.TryGetProperty("recording", out JsonElement said) ? said.GetString() : null;
    }

    /// <summary>An agent's temporary breakpoint and one waiting for a tracepoint that holds at the loop's third turn are listed
    /// so by debug_state; the temporary one stops at the first turn and is listed no more, and the waiting one stops at the
    /// third turn alone, each stop saying how long the program ran to it (two turns' sleeps to the second); the list marked
    /// at the first stop is read by its label at the second, as is a list assigned and marked in one call; one waiting for
    /// no breakpoint is refused and never set; one whose condition cannot be evaluated stops, listed saying why.</summary>
    private async Task An_agents_temporary_breakpoint_and_one_waiting_for_a_tracepoint_stop_as_they_say_and_are_listed_so(McpClient client, string program, string helper)
    {
        ResetSum(program, helper, ("Program.cs", "int total = 0; List<int> seen = []; List<int> other = [9]; List<int> picked = [];\nfor (int i = 1; i <= 3; i++)\n{\n    total += i; seen.Add(i);\n    Console.WriteLine($\"at {i}\");\n    Thread.Sleep(150);\n}\n"
            + "Console.WriteLine($\"total {total}\");\n"));
        // What a call doesn't name of a breakpoint there stays as it was, the person's own it may be: a tracepoint turned off and on never stops the program (#4178).
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 5 });
        foreach (Dictionary<string, object?> place in (Dictionary<string, object?>[])[new() { ["path"] = "Program.cs", ["line"] = 4 }, new() { ["method"] = "Helper.Twice" }])
        {
            await Call(client, McpTools.DebugBreakpoint, new(place)
            {
                ["condition"] = "true", ["hitCondition"] = ">=2", ["logMessage"] = "traced", ["suspend"] = false, ["temporary"] = true, ["waitFor"] = "Program.cs:5",
            });
            string set = Does(await Only(place));
            foreach (bool on in (bool[])[false, true])
            {
                await Call(client, McpTools.DebugBreakpoint, new(place) { ["enabled"] = on });
                JsonElement turned = await Only(place);
                Assert.Equal((on, set), (turned.GetProperty("enabled").GetBoolean(), Does(turned)));
            }
            // Taken off as it is said: an empty text, or false.
            await Call(client, McpTools.DebugBreakpoint, new(place) { ["condition"] = string.Empty, ["logMessage"] = string.Empty, ["waitFor"] = string.Empty, ["temporary"] = false });
            JsonElement bare = await Only(place);
            Assert.True(!Has(bare, "condition") && !Has(bare, "logMessage") && !Has(bare, "waitsFor") && !Has(bare, "temporary") && bare.GetProperty("hitCondition").GetString() == ">=2"
                && !bare.GetProperty("suspend").GetBoolean(), $"A breakpoint given an empty condition, message and wait is listed as {bare}");
            // A snapshot point keeps what it captures through a change too, and is one until it is said not to be.
            await Call(client, McpTools.DebugBreakpoint, new(place) { ["snapshot"] = true, ["capture"] = new[] { "total + 1" }, ["snapshotLimit"] = 7 });
            string captures = (await Only(place)).GetProperty("snapshot").GetString()!;
            await Call(client, McpTools.DebugBreakpoint, new(place) { ["hitCondition"] = string.Empty });
            Assert.Equal(captures, (await Only(place)).GetProperty("snapshot").GetString());
            await Call(client, McpTools.DebugBreakpoint, new(place) { ["snapshot"] = false });
            Assert.False(Has(await Only(place), "snapshot"), "A snapshot point said to be none stayed one");
            await Call(client, McpTools.DebugBreakpoint, new(place) { ["remove"] = true });
        }
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 5, ["remove"] = true });
        // An exception's as well, its scenarios with it.
        const string Thrown = "System.FormatException";
        Dictionary<string, object?> thrown = new() { ["exception"] = Thrown };
        JsonElement caught = OfThrown(await Call(client, McpTools.DebugBreakpoint, new(thrown) { ["condition"] = "true", ["hitCondition"] = ">=2", ["logMessage"] = "traced", ["suspend"] = false, ["scenarios"] = new[] { "unhandled" } }));
        Assert.Equal("unhandled", Assert.Single(caught.GetProperty("scenarios").EnumerateArray()).GetString());
        foreach (bool on in (bool[])[false, true])
        {
            JsonElement turned = OfThrown(await Call(client, McpTools.DebugBreakpoint, new(thrown) { ["enabled"] = on }));
            Assert.Equal((on, Does(caught), caught.GetProperty("scenarios").GetRawText()), (turned.GetProperty("enabled").GetBoolean(), Does(turned), turned.GetProperty("scenarios").GetRawText()));
        }
        await Call(client, McpTools.DebugBreakpoint, new(thrown) { ["remove"] = true });

        static JsonElement OfThrown(JsonElement breakpoints) => breakpoints.EnumerateArray().Single(b => Has(b, "exception") && b.GetProperty("exception").GetString() == Thrown);

        // The breakpoint of a place as debug_state lists it.
        async Task<JsonElement> Only(Dictionary<string, object?> place) => Assert.Single((await Call(client, McpTools.DebugState, new() { ["of"] = "breakpoints" })).EnumerateArray(),
            b => place.ContainsKey("method") ? Has(b, "method") : Has(b, "line") && b.GetProperty("line").GetInt32() == 4);
        static bool Has(JsonElement breakpoint, string member) => breakpoint.TryGetProperty(member, out _);
        static string Does(JsonElement breakpoint) => string.Join(", ", ((string[])["condition", "hitCondition", "logMessage", "suspend", "temporary", "waitsFor", "snapshot"])
            .Select(member => $"{member} {(breakpoint.TryGetProperty(member, out JsonElement held) ? held.GetRawText() : "none")}"));

        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 4, ["temporary"] = true });
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 5, ["condition"] = "i == 3", ["suspend"] = false });
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 6, ["waitFor"] = "Program.cs:5" });
        CallToolResult unwaited = await Result(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 8, ["waitFor"] = "Program.cs:2" });
        Assert.True(unwaited.IsError == true, $"debug_breakpoint waiting for no breakpoint answered {Text(unwaited)}");
        JsonElement listed = await Call(client, McpTools.DebugState, new() { ["of"] = "breakpoints" });
        Assert.True(Listed(listed, 8) is null, $"debug_breakpoint refused for what it waits for left its breakpoint set: {listed}");
        Assert.True(Listed(listed, 4) is { } once && once.TryGetProperty("temporary", out JsonElement temporary) && temporary.GetBoolean()
            && Listed(listed, 6) is { } waiting && waiting.TryGetProperty("waitsFor", out JsonElement waits) && waits.GetString() == "Program.cs:5",
            $"debug_state listed the temporary breakpoint and the one waiting for Program.cs:5 as {listed}");

        // Started recording nothing, for this start alone: its stop tells of none, a step back that its start asked so (#2687).
        JsonElement stop = await Call(client, McpTools.DebugStart, new() { ["record"] = false });
        Assert.Equal(("Program.cs:4:5", "1"), (stop.GetProperty("location").GetString(), Local(stop, "i")));
        Assert.True(stop.GetProperty("elapsed").GetString() is { } began && began.StartsWith("ran ", StringComparison.Ordinal) && began.Contains(" since debugging began", StringComparison.Ordinal),
            $"The first stop said the program ran \"{stop.GetProperty("elapsed").GetString()}\", where it says how long the program ran of its own since debugging began");
        CallToolResult unrecorded = await Result(client, McpTools.DebugStep, new() { ["kind"] = "back" });
        Assert.True(!stop.TryGetProperty("recording", out _) && unrecorded.IsError == true && Text(unrecorded).Contains(Refusals.StartedUnrecordedAsked.English, StringComparison.Ordinal)
            && !Text(unrecorded).Contains(Refusals.StartedUnrecorded.English, StringComparison.Ordinal),
            $"debug_start with record false answered {stop} and a step back {Text(unrecorded)}, where the program records nothing and the step back says its start asked for no recording");
        JsonElement modules = await Call(client, McpTools.DebugState, new() { ["of"] = "modules" });
        JsonElement first = modules.EnumerateArray().First();
        Assert.True(first.GetProperty("name").GetString() == "Sum.dll" && first.GetProperty("userCode").GetBoolean() && first.GetProperty("symbols").GetString() == "Loaded"
            && modules.EnumerateArray().Any(m => m.GetProperty("name").GetString() == "System.Private.CoreLib.dll" && !m.GetProperty("userCode").GetBoolean()),
            $"debug_state of modules listed {modules}, where Sum.dll, user code with its symbols loaded, comes first and CoreLib is not user code");
        JsonElement marked = await Call(client, McpTools.DebugEvaluate, new() { ["expression"] = "seen", ["mark"] = true });
        Assert.True(marked.TryGetProperty("mark", out JsonElement label) && label.GetString() == "$1", $"debug_evaluate with mark answered {marked}, where it marks seen as $1");
        JsonElement picked = await Call(client, McpTools.DebugEvaluate, new() { ["expression"] = "picked", ["value"] = "other", ["mark"] = true });
        Assert.True(picked.TryGetProperty("mark", out JsonElement named) && named.GetString() == "$2", $"debug_evaluate with value and mark answered {picked}, where it marks picked, assigned other, as $2");
        listed = await Call(client, McpTools.DebugState, new() { ["of"] = "breakpoints" });
        Assert.True(Listed(listed, 4) is null, $"The temporary breakpoint was still listed once it stopped: {listed}");
        stop = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" });
        Assert.Equal(("Program.cs:6:5", "3"), (stop.GetProperty("location").GetString(), Local(stop, "i")));
        Assert.Equal("3", (await Call(client, McpTools.DebugEvaluate, new() { ["expression"] = "$1.Count" })).GetProperty("value").GetString());
        Assert.Equal(("1", "9"), ((await Call(client, McpTools.DebugEvaluate, new() { ["expression"] = "picked.Count" })).GetProperty("value").GetString(),
            (await Call(client, McpTools.DebugEvaluate, new() { ["expression"] = "$2[0]" })).GetProperty("value").GetString()));
        string? elapsed = stop.GetProperty("elapsed").GetString();
        Assert.True(elapsed is not null && System.Text.RegularExpressions.Regex.Match(elapsed, @"^ran ([\d.,]+) (ms|s) since the last stop(, held .+ by the debugger)?$") is { Success: true } said
            && double.Parse(said.Groups[1].Value.Replace(",", "", StringComparison.Ordinal), System.Globalization.CultureInfo.InvariantCulture) * (said.Groups[2].Value == "s" ? 1000 : 1) >= 300,
            $"The stop after two turns' sleeps of 150 ms said the program ran \"{elapsed}\", where it ran at least 300 ms since the last stop");
        // A condition the debugger cannot evaluate stops the program, and the breakpoint says why, as the gutter's hover does.
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 8, ["condition"] = "noSuchName == 1" });
        Assert.Equal("Program.cs:8:1", (await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" })).GetProperty("location").GetString());
        listed = await Call(client, McpTools.DebugState, new() { ["of"] = "breakpoints" });
        Assert.True(Listed(listed, 8) is { } unread && unread.TryGetProperty("message", out JsonElement why)
            && why.GetString()?.StartsWith("The condition 'noSuchName == 1' could not be evaluated, so the breakpoint stopped", StringComparison.Ordinal) == true,
            $"debug_state listed the breakpoint whose condition could not be evaluated as {listed}, where it says why it stopped");
        Assert.Equal("not debugging", (await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" })).GetProperty("state").GetString());

        static JsonElement? Listed(JsonElement breakpoints, int line) => breakpoints.EnumerateArray()
            .FirstOrDefault(b => b.TryGetProperty("line", out JsonElement at) && at.ValueKind == JsonValueKind.Number && at.GetInt32() == line) is { ValueKind: JsonValueKind.Object } found
            ? found : null;
    }

    /// <summary>An agent's debug sessions as one flow, sharing warm sessions where steps use the same project:
    /// Passenger's helpers on its own runtime, a stop ending a session still starting, a running configuration ended
    /// first, output answering the program debugged, a web app answered once it serves, snapshot points, failed runtime
    /// debugging, long-call progress, and a launch never reaching its breakpoint.</summary>
    [Fact]
    public async Task An_agents_debug_sessions_start_end_and_say_what_they_wait_for_on_Passengers_own_runtime()
    {
        restored.Expect(5);
        await Flow.ApartAllAsync(3, () => new McpDebuggingTests(restored),
            ("an agents attach answers in its time whatever became of the one before it", async t =>
            {
                await t.TakeFolderAsync();
                await using McpClient client = await t.Start(["--mcp", t.Folder], languageServer: false);
                await t.An_agents_attach_answers_in_its_time_whatever_became_of_the_one_before_it(client);
            }),
            ("passengers own helpers run on the runtime Passenger runs on", async t =>
            {
                await t.TakeFolderAsync();
                await using McpClient client = await t.Start(["--mcp", t.Folder]);
                await t.Passengers_own_helpers_run_on_the_runtime_Passenger_runs_on(client);
            }),
            ("an agents stop ends a debug session whose program is still starting",
                t => t.An_agents_stop_ends_a_debug_session_whose_program_is_still_starting()),
            ("run/debug restart and unreached breakpoint on one warm session", async t =>
            {
                await t.TakeFolderAsync();
                (string program, string helper) = t.SnapshotSum();
                await using McpClient client = await t.Start(["--mcp", t.Folder], languageServer: false);
                await t.An_agents_run_and_debug_of_a_configuration_that_runs_end_it_first_and_answer_with_the_new_start(client);
                await t.ClearBreakpointsAsync(client);
                await t.A_launch_that_never_reaches_its_breakpoint_says_so_and_its_progress_says_what_it_waits_for(client, program, helper);
            }),
            ("an agents output naming no console answers the program debugged naming it not the run that ended",
                t => t.An_agents_output_naming_no_console_answers_the_program_debugged_naming_it_not_the_run_that_ended()),
            ("web app debug start snapshot point and failed runtime", async t =>
            {
                string web = await t.WebAppAsync();
                await using (McpClient client = await t.Start(["--mcp", web], languageServer: false))
                {
                    await t.An_agents_debug_start_of_a_web_app_answers_once_it_serves_saying_where_it_listens(client);
                    await t.An_agents_snapshot_point_in_a_running_web_app_captures_each_requests_locals_and_never_pauses_it(client, web);
                }
                await t.An_agents_debug_start_whose_debugging_the_runtime_gives_up_answers_that_it_failed_and_the_app_is_ended(web);
            }));
    }

    /// <summary>An attach cut off leaves the next one its program (#3736), which may come before the word of the cut. One to a program whose runtime never answers (stopped by
    /// the system, which Windows has no signal for) says in its time that the debugger is still taking hold; Stop gives it
    /// up, an attach once it goes on taking hold of it; and one cut off as it waits so is given up with its call, the next one's not refused.</summary>
    private async Task An_agents_attach_answers_in_its_time_whatever_became_of_the_one_before_it(McpClient client)
    {
        List<Process> started = [];
        try
        {
            Process running = Looping();
            await CutOff(running, () => Task.FromResult(true));
            Assert.Equal("running", await StateOf(running));
            await Call(client, McpTools.RunStop, new() { ["detach"] = true });
            if (OperatingSystem.IsWindows())
            {
                return;
            }

            Process held = Looping();
            Process heldToo = Looping();
            await SignalAsync("-STOP", held);
            await SignalAsync("-STOP", heldToo);
            // Where the system stopped it decides whether the debugger is refused in the time, or waits on: it answers either way.
            CallToolResult unanswered = await Result(client, McpTools.DebugStart, new() { ["attach"] = true, ["processId"] = held.Id, ["waitSeconds"] = 1 });
            Assert.True(unanswered.IsError == true || Text(unanswered).Contains("\"state\":\"starting\"", StringComparison.Ordinal), $"An attach to a program that never answers said: {Text(unanswered)}");
            await Call(client, McpTools.RunStop);
            Assert.Equal("not debugging", await State());

            // The next attach comes before the word that this one was given up, as a client's two messages may: it waits for that end.
            Task<string?>? next = null;
            await CutOff(heldToo, async () =>
            {
                if (await State() != "starting")
                {
                    return false;
                }
                next = StateOf(running);
                await Waiting.ForAsync(TimeSpan.FromSeconds(1), "the next attach to reach Passenger before the word of the cut", Cancel);
                return true;
            });
            Assert.Equal("running", await next!);
            await Call(client, McpTools.RunStop, new() { ["detach"] = true });
            await SignalAsync("-CONT", held);
            Assert.Equal("running", await StateOf(held));
            await Call(client, McpTools.RunStop, new() { ["detach"] = true });
            Assert.True(started.All(DotnetProcesses.Runs), "A program an attach was given up on ended");
        }
        finally
        {
            started.ForEach(ChildProcesses.Kill);
        }

        Process Looping()
        {
            ProcessStartInfo start = ChildProcesses.Command(Debugging.Helpers.Debuggees.Apphost("LoopingConsoleApp"), ["sleep"]);
            start.RedirectStandardOutput = true;
            Process looping = ChildProcesses.Start(start);
            started.Add(looping);
            Assert.Equal("looping", looping.StandardOutput.ReadLine());
            return looping;
        }

        async Task SignalAsync(string signal, Process program) =>
            Assert.True((await ChildProcesses.RunAsync(ChildProcesses.Command("/bin/kill", [signal, program.Id.ToString(CultureInfo.InvariantCulture)]))).Succeeded, $"The program took no {signal}");

        async Task<string?> State() => (await Call(client, McpTools.DebugState)).GetProperty("state").GetString();

        // An attach answers in its time, on a loaded machine before the debugger has taken hold, which debug_state then says it has.
        async Task<string?> StateOf(Process program)
        {
            string? state = (await Call(client, McpTools.DebugStart, new() { ["attach"] = true, ["processId"] = program.Id, ["waitSeconds"] = 1 })).GetProperty("state").GetString();
            await Waiting.UntilAsync(async () => state != "starting" || (state = await State()) != "starting", TimeSpan.FromMinutes(1), Cancel);
            return state;
        }

        // Each is waited for longer than the test waits for its answer, so only the cut ends it.
        async Task CutOff(Process program, Func<Task<bool>> once)
        {
            using CancellationTokenSource cut = new();
            Task<CallToolResult> attach = Result(client, McpTools.DebugStart, new() { ["attach"] = true, ["processId"] = program.Id, ["waitSeconds"] = 600 }, cut);
            Assert.True(await Waiting.UntilAsync(once, TimeSpan.FromMinutes(1), Cancel), "The attach to cut off never began");
            await cut.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => attach);
        }
    }

    /// <summary>Passenger's own helpers, Roslyn's server, the project host and the debug adapter, run on the very runtime
    /// Passenger runs on, whatever runtimes the machine has: a published Passenger's carried one (its own folder), so
    /// nothing of Passenger's needs the machine's .NET. Run against an installed Passenger too (McpRig.ExecutableVariable).</summary>
    private async Task Passengers_own_helpers_run_on_the_runtime_Passenger_runs_on(McpClient client)
    {
        Assert.Contains((await Call(client, McpTools.CodeProblems, new() { ["path"] = "Helper.cs" })).EnumerateArray(), d => d.GetProperty("code").GetString() == "CS0219");
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 4 });
        Assert.Equal("paused", (await Call(client, McpTools.DebugStart)).GetProperty("state").GetString());
        Process passenger = LastPassenger();
        string? own = DotnetProcesses.RuntimeFolder(passenger.Id);
        Assert.True(own is not null, $"Passenger's own runtime (process {passenger.Id}) could not be read.{Said()}");
        // As the system lists what it started, whatever a debugger could attach to.
        IReadOnlyList<DotnetProcess> under = [.. Processes.Descendants(passenger.Id).Select(DotnetProcesses.Describe).OfType<DotnetProcess>()];
        foreach ((string helper, string assembly) in new[]
        {
            ("Roslyn's server", RoslynServerFolder.Assembly), ("The project host", "Passenger.Host.dll"), ("The debug adapter", "Passenger.DebugAdapter.dll"),
        })
        {
            DotnetProcess[] found = [.. under.Where(p => p.CommandLine.Contains(assembly, StringComparison.OrdinalIgnoreCase))];
            Assert.True(found.Length == 1, $"{helper} is not among the .NET processes Passenger started: {string.Join(" | ", under.Select(p => p.CommandLine))}");
            string? runtime = DotnetProcesses.RuntimeFolder(found[0].Id);
            Assert.True(runtime is not null && PathNames.Same(runtime, own),
                $"{helper} (process {found[0].Id}, {found[0].CommandLine}) runs on the runtime in {runtime}, not the one Passenger runs on in {own}");
        }
        await Call(client, McpTools.RunStop);
    }

    /// <summary>A local a million characters long is shown to an agent as its first few thousand, saying its length and the
    /// debug_evaluate that reads on, so each stop's answer stays one an agent's client takes; that read gives the next part
    /// whole. A local's type reads as C# writes it, as Variables shows it.</summary>
    private async Task An_agents_stops_beside_a_million_character_local_answer_its_first_characters_and_its_length(McpClient client, string program, string helper)
    {
        ResetSum(program, helper, ("Program.cs", "string big = new string('x', 1_000_000) + \"end\"; List<(int, decimal)> pairs = [(1, 2.5m)];\nint step = 0;\nstep++;\nstep++;\nConsole.WriteLine(big.Length + step);\n"));
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 3 });
        foreach ((string tool, string at) in new[] { (McpTools.DebugStart, "Program.cs:3:"), (McpTools.DebugStep, "Program.cs:4:") })
        {
            JsonElement stop = await Call(client, tool);
            string answer = stop.GetRawText();
            Assert.True(answer.Length < 20_000, $"{tool} beside a local of a million characters answered {answer.Length:N0} characters, more than an agent's client may take");
            Assert.StartsWith(at, stop.GetProperty("location").GetString(), StringComparison.Ordinal);
            JsonElement big = stop.GetProperty("locals").EnumerateArray().Single(l => l.GetProperty("name").GetString() == "big");
            Assert.True(big.TryGetProperty("cut", out JsonElement cut)
                && cut.GetString() == "1,000,003 characters, the first 3,998 shown: debug_evaluate big.Substring(3998, 3998) reads on",
                $"{tool} did not say the local's length and how to read on: {big}");
            Assert.Equal($"\"{new string('x', 3998)}…", big.GetProperty("value").GetString());
            JsonElement pairs = stop.GetProperty("locals").EnumerateArray().Single(l => l.GetProperty("name").GetString() == "pairs");
            Assert.True(pairs.GetProperty("type").GetString() == "List<(int, decimal)>", $"{tool} gave a local's type as {pairs.GetProperty("type")}, where C# and Variables write List<(int, decimal)>");
        }
        JsonElement next = await Call(client, McpTools.DebugEvaluate, new() { ["expression"] = "big.Substring(3998, 3998)" });
        Assert.True(next.GetProperty("value").GetString() == $"\"{new string('x', 3998)}\"" && !next.TryGetProperty("cut", out _),
            $"The read a cut offered did not give the next part whole: {next.GetRawText()[..Math.Min(200, next.GetRawText().Length)]}");
        Assert.Equal("\"xxend\"", (await Call(client, McpTools.DebugEvaluate, new() { ["expression"] = "big.Substring(999_998)" })).GetProperty("value").GetString());
        await Call(client, McpTools.RunStop);
    }

    /// <summary>A debugged test run an agent goes on with from its stop answers, as its test host ends, with the tally and
    /// failures test_run gives; its stop answers that it is paused there, never an earlier run's tally; stopped at a
    /// failed assertion, an evaluation reads the test's own local, not the assertion's; and with Record Calls on, the test
    /// host VSTest started and the debugger attached to records from its start, its timeline holding the stopped test's call.</summary>
    private async Task An_agent_going_on_from_a_stop_in_a_debugged_test_run_gets_its_tally_as_it_ends()
    {
        string tests = PathNames.Canonical(TestFolders.Create("mcp-debug-tests-"));
        DeleteAtEnd(tests);
        await TestFolders.PrepareAsync(async () =>
        {
            File.WriteAllText(Path.Combine(tests, "Sums.Tests.csproj"),
                $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n" +
                $"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n    <PackageReference Include=\"xunit\" Version=\"{TestPackages.XunitTwo}\" />\n" +
                $"    <PackageReference Include=\"xunit.runner.visualstudio\" Version=\"{TestPackages.XunitTwoRunner}\" />\n  </ItemGroup>\n</Project>\n");
            File.WriteAllText(Path.Combine(tests, "SumTests.cs"),
                "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class SumTests\n{\n    [Fact]\n    public void Two_and_two_make_four()\n    {\n        int sum = 2 + 2;\n" +
                "        Assert.Equal(4, sum);\n    }\n\n    [Fact]\n    public void Two_and_two_make_five()\n    {\n        int two = 2;\n        Assert.Equal(5, two + two);\n    }\n}\n");
            await Restore.RunAsync(tests);
        }, tests);
        await using McpClient client = await Start(["--mcp", tests], languageServer: false);
        Assert.StartsWith("Tests passed: 1, failed: 1 of 2", (await Call(client, McpTools.TestRun)).GetProperty("summary").GetString(), StringComparison.Ordinal);
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "SumTests.cs", ["line"] = 10 });
        // Stopped at the breakpoint, and at the failing test's exception where the exception breakpoints say so, in either order.
        JsonElement paused = await Call(client, McpTools.TestRun, new() { ["debug"] = true });
        Assert.True(paused.GetProperty("summary").GetString()!.StartsWith("Running under the debugger, paused at ", StringComparison.Ordinal) && paused.GetProperty("failures").GetArrayLength() == 0,
            $"test_run with debug, its test paused, did not answer that it is paused there: {paused}");
        JsonElement ended = paused.GetProperty("debugger");
        // The test host recorded from its start: the stopped test's call is among the moments that led to the stop.
        string stoppedIn = ended.GetProperty("location").GetString()!.StartsWith("SumTests.cs:10:", StringComparison.Ordinal) ? "Two_and_two_make_four" : "Two_and_two_make_five";
        JsonElement recorded = await Call(client, McpTools.DebugState, new() { ["of"] = "timeline" });
        Assert.True(ended.TryGetProperty("recording", out JsonElement recording) && recording.GetString()!.StartsWith("Recording: ", StringComparison.Ordinal)
            && recorded.EnumerateArray().Any(m => m.GetProperty("said").GetString()!.StartsWith($"{stoppedIn}(", StringComparison.Ordinal)),
            $"The debugged test host, started with Record Calls on, recorded nothing of {stoppedIn}'s call: its stop said {ended}, its timeline "
            + string.Join(" | ", recorded.EnumerateArray().Take(5).Select(m => m.GetProperty("said").GetString())));
        List<string> stops = [];
        while (ended.GetProperty("state").GetString() == "paused" && stops.Count < 5)
        {
            stops.Add(ended.GetProperty("location").GetString()!);
            if (ended.GetProperty("reason").GetString() == Passenger.Dap.StopReasons.Exception)
            {
                // Stopped in the assertion's code, the stop shows the test's frame: an evaluation reads that frame's locals.
                JsonElement two = await Call(client, McpTools.DebugEvaluate, new() { ["expression"] = "two" });
                Assert.True(two.GetProperty("value").GetString() == "2" && two.TryGetProperty("frame", out JsonElement test)
                    && test.GetString()!.Contains("Two_and_two_make_five", StringComparison.Ordinal),
                    $"At the failed assertion, the test's own local was not read in the test's frame: {two}");
            }
            ended = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" });
        }
        Assert.Contains(stops, s => s.StartsWith("SumTests.cs:10:", StringComparison.Ordinal));
        Assert.Contains(stops, s => s.StartsWith("SumTests.cs:18:", StringComparison.Ordinal));
        Assert.Equal("not debugging", ended.GetProperty("state").GetString());
        Assert.True(ended.TryGetProperty("tests", out JsonElement tally), $"debug_step answered the debugged run's end without its tests: {ended}");
        Assert.StartsWith("Tests passed: 1, failed: 1 of 2", tally.GetProperty("summary").GetString(), StringComparison.Ordinal);
        JsonElement failure = Assert.Single(tally.GetProperty("failures").EnumerateArray());
        Assert.Equal("Sums.Tests.SumTests.Two_and_two_make_five", failure.GetProperty("test").GetString());
        Assert.Contains("Assert.Equal() Failure", failure.GetProperty("details").GetString(), StringComparison.Ordinal);
    }

    /// <summary>A program whose top-level statements await, crashing five ways: an exception thrown in sync code they
    /// call ("here"), in an async method they await after its own awaits, through another awaiting it (none), in one
    /// going on on another thread from its first await before they have its task to await ("elsewhere"), or inside an
    /// await using awaited inside another ("disposing"), which no code catches; or the second, caught by the code awaiting
    /// it ("caught").</summary>
    private const string Crashing = """
        using System.Runtime.CompilerServices;

        if (args is ["caught"])
        {
            try
            {
                await CrashesLaterAsync(1);
            }
            catch (InvalidOperationException e)
            {
                Console.WriteLine($"caught {e.Message}");
            }
            return;
        }
        if (args is ["handled"])
        {
            try
            {
                Crash(2);
            }
            catch (InvalidOperationException)
            {
            }
            return;
        }
        await Task.Yield();
        if (args is ["here"])
        {
            Crash(1);
        }
        if (args is ["elsewhere"])
        {
            await CrashesElsewhereAsync();
        }
        if (args is ["disposing"])
        {
            await using Disposed outer = new();
            await CrashesDisposingAsync();
        }
        await CrashesLaterAsync(1);

        static async Task CrashesLaterAsync(int depth)
        {
            await Task.Yield();
            if (depth > 0)
            {
                await CrashesLaterAsync(depth - 1);
            }
            string reached = $"crashing at {depth}";
            throw new InvalidOperationException(reached);
        }

        static void Crash(int depth)
        {
            string here = $"here at {depth}";
            throw new InvalidOperationException(here);
        }

        static async Task CrashesDisposingAsync()
        {
            await using (Disposed inner = new())
            {
                string disposing = "crashing in await using";
                throw new InvalidOperationException(disposing);
            }
        }

        static async Task CrashesElsewhereAsync()
        {
            await new GoesOnElsewhere();
            try
            {
                string elsewhere = "crashing elsewhere";
                throw new InvalidOperationException(elsewhere);
            }
            finally
            {
                GoesOnElsewhere.Unwound.Set();
            }
        }

        // Goes on on another thread, the thread awaiting held in the await until what went on has unwound from its throw.
        sealed class GoesOnElsewhere : INotifyCompletion
        {
            public static readonly ManualResetEventSlim Unwound = new();

            public GoesOnElsewhere GetAwaiter() => this;

            public bool IsCompleted => false;

            public void GetResult()
            {
            }

            public void OnCompleted(Action continuation)
            {
                ThreadPool.UnsafeQueueUserWorkItem(_ => continuation(), null);
                Unwound.Wait();
            }
        }

        sealed class Disposed : IAsyncDisposable
        {
            public async ValueTask DisposeAsync() => await Task.Yield();
        }

        """;

    /// <summary>An exception an async program leaves unhandled stops it where it was thrown, with that frame's locals, as a
    /// synchronous program's does, and once: going on ends the program. So does one thrown where its method went on on
    /// another thread before the code awaiting it had its task, as a loaded machine has it, and one thrown through await
    /// usings, each said unhandled. One the code awaiting it catches stops nothing; one a breakpoint on its type stops, which
    /// the program's catch takes, is said caught there.</summary>
    private async Task An_async_programs_unhandled_exception_stops_at_its_throw_with_its_locals_once_and_a_caught_one_stops_nothing()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-async-crash-"));
        DeleteAtEnd(folder);
        await TestFolders.PrepareAsync(async () =>
        {
            File.WriteAllText(Path.Combine(folder, "Crashing.csproj"), TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
            File.WriteAllText(Path.Combine(folder, "Program.cs"), Crashing);
            await Restore.RunAsync(folder);
        }, folder);
        await using McpClient client = await Start(["--mcp", folder], languageServer: false);
        foreach ((string? arguments, string thrown, string local, string value) in new (string?, string, string, string)[]
        {
            (null, "throw new InvalidOperationException(reached);", "reached", "\"crashing at 0\""),
            ("here", "throw new InvalidOperationException(here);", "here", "\"here at 1\""),
            ("elsewhere", "throw new InvalidOperationException(elsewhere);", "elsewhere", "\"crashing elsewhere\""),
            // The compiler's catches an await using writes, in each method, pass it on: none is a handler of the person's.
            ("disposing", "throw new InvalidOperationException(disposing);", "disposing", "\"crashing in await using\""),
        })
        {
            int line = Array.FindIndex(Crashing.Split('\n'), l => l.Trim() == thrown) + 1;
            JsonElement stop = await Call(client, McpTools.DebugStart, arguments is null ? null : new() { ["arguments"] = arguments });
            Assert.True(stop.GetProperty("state").GetString() == "paused" && stop.GetProperty("reason").GetString() == Passenger.Dap.StopReasons.Exception
                && At(stop).StartsWith($"Program.cs:{line}:", StringComparison.Ordinal),
                $"The async program{(arguments is null ? "" : $" run with {arguments}")} left its exception unhandled and did not stop at its throw on line {line}: {stop}");
            // The exception as the window says it: its type as C# writes it, its message, and that nothing catches it.
            Assert.True(Local(stop, local) == value && stop.GetProperty("thrown").GetString() == "InvalidOperationException (unhandled)"
                && stop.GetProperty("exception").GetString() == $"InvalidOperationException: {value.Trim('"')}",
                $"Stopped at the throw on line {line}, {local} did not read {value} or the exception was not said as the window says it, unhandled: {stop}");
            if (arguments is null)
            {
                // Folded as the Debug window folds them: the thread pool's frames one line of .NET's, the awaiting caller right under it.
                int awaited = Array.FindIndex(Crashing.Split('\n'), l => l.Trim() == "await CrashesLaterAsync(depth - 1);") + 1;
                string[] frames = [.. stop.GetProperty("frames").EnumerateArray().Select(f => f.GetString()!)];
                Assert.True(frames.Length > 2 && frames[0].EndsWith($"Program.cs:{line}", StringComparison.Ordinal)
                    && Regex.IsMatch(frames[1], @"^1-(\d+): \d+ frames of \.NET$") && frames[2].Contains("CrashesLaterAsync(int depth)", StringComparison.Ordinal)
                    && frames[2].EndsWith($"Program.cs:{awaited}", StringComparison.Ordinal),
                    $"The async stop's frames, for an agent:\n{string.Join('\n', frames)}\nwhere the thread pool's frames are one line of .NET's and the caller awaiting at line {awaited} under it");
            }
            JsonElement ended = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" });
            Assert.True(ended.GetProperty("state").GetString() == "not debugging",
                $"Going on from the unhandled exception's stop did not end the program, which stopped again: {ended}");
        }
        JsonElement caught = await Call(client, McpTools.DebugStart, new() { ["arguments"] = "caught" });
        Assert.True(caught.GetProperty("state").GetString() == "not debugging",
            $"An exception the awaiting code catches stopped the program: {caught}");
        Assert.Contains("caught crashing at 0", Text(await Result(client, McpTools.RunOutput, new() { ["of"] = "debug" })), StringComparison.Ordinal);

        // Stopped where its type is thrown, one the program's own catch takes is said caught there, at the catch's line.
        await Call(client, McpTools.DebugBreakpoint, new() { ["exception"] = "System.InvalidOperationException" });
        JsonElement handled = await Call(client, McpTools.DebugStart, new() { ["arguments"] = "handled" });
        string[] lines = Crashing.Split('\n');
        int catches = Array.FindIndex(lines, l => l.Trim() == "Crash(2);") + 1;
        Assert.True(handled.TryGetProperty("thrown", out JsonElement thrownAt) && thrownAt.GetString() is { } said
            && said.StartsWith("InvalidOperationException (thrown, caught in ", StringComparison.Ordinal)
            && (said.EndsWith($" at Program.cs:{catches + 2})", StringComparison.Ordinal) || said.EndsWith($" at Program.cs:{catches + 3})", StringComparison.Ordinal)),
            $"An exception the program's catch below line {catches} takes was not said caught there: {handled}");
        await Call(client, McpTools.DebugBreakpoint, new() { ["exception"] = "System.InvalidOperationException", ["remove"] = true });
        await Call(client, McpTools.RunStop);
    }

    /// <summary>Where a stop is, as debug_start and its steps say; empty where it names no place of the folder's.</summary>
    private static string At(JsonElement stop) => stop.TryGetProperty("location", out JsonElement location) ? location.GetString() ?? string.Empty : string.Empty;

    /// <summary>The folder's own program built as Release is stepped through as a Debug build is: stopped in a method, a step
    /// out stops in its caller with what the method returned, and a step over at the caller's next statement.</summary>
    private async Task A_release_builds_step_out_stops_in_its_caller_and_a_step_over_at_its_next_statement(McpClient client, string program, string helper)
    {
        ResetSum(program, helper);
        await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.ChooseBuildConfiguration, ["input"] = "Release|AnyCPU" });
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Helper.cs", ["line"] = 6 });
        JsonElement stop = await Call(client, McpTools.DebugStart);
        Assert.True(At(stop).StartsWith("Helper.cs:6:", StringComparison.Ordinal), $"Debug did not stop at the breakpoint in Twice: {stop}");
        Assert.True(Directory.Exists(Path.Combine(Folder, "bin", "Release")), "Debug under Release did not build the program as Release");
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Helper.cs", ["line"] = 6, ["remove"] = true });

        stop = await Call(client, McpTools.DebugStep, new() { ["kind"] = "out" });
        Assert.True(stop.GetProperty("state").GetString() == "paused" && At(stop).StartsWith("Program.cs:4:", StringComparison.Ordinal),
            $"A step out of Twice in the Release build did not stop in its caller: {stop}");
        Assert.True(Local(stop, "Twice() returned") == "2", $"The step out of Twice(1) did not list what it returned: {stop}");
        stop = await Call(client, McpTools.DebugStep, new() { ["kind"] = "over" });
        Assert.True(stop.GetProperty("state").GetString() == "paused" && At(stop).StartsWith("Program.cs:2:", StringComparison.Ordinal),
            $"A step over in the Release build did not stop at the loop's next statement: {stop}");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>The folder's own program built as Release and running before the debugger came, its code compiled optimized
    /// for good, which Just My Code passes over: an agent attached to it reads its module first among the modules, as the
    /// program's own, and a pause in it lists its frame as its own, never folded among .NET's.</summary>
    private async Task An_agents_attach_to_a_running_release_build_reads_its_module_and_frames_as_its_own(McpClient client, string program, string helper)
    {
        ResetSum(program, helper, ("Program.cs", "Console.WriteLine(\"looping\");\nwhile (true)\n{\n    Thread.Sleep(Helper.Twice(50));\n}\n"));
        await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.ChooseBuildConfiguration, ["input"] = "Release|AnyCPU" });
        await Call(client, McpTools.ProjectBuild);
        string builtProgram = Programs.CommandIn([Path.Combine(Folder, "bin", "Release", TestProjects.Framework)], "Sum")
            ?? throw new Xunit.Sdk.XunitException("Build under Release left no Sum program in bin/Release");
        ProcessStartInfo start = ChildProcesses.Command(builtProgram, []);
        start.RedirectStandardOutput = true;
        using Process looping = ChildProcesses.Start(start);
        try
        {
            Assert.Equal("looping", looping.StandardOutput.ReadLine());
            await Call(client, McpTools.DebugStart, new() { ["attach"] = true, ["processId"] = looping.Id, ["waitSeconds"] = 1 });
            JsonElement modules = await Call(client, McpTools.DebugState, new() { ["of"] = "modules" });
            JsonElement first = modules.EnumerateArray().First();
            Assert.True(first.GetProperty("name").GetString() == "Sum.dll" && first.TryGetProperty("own", out JsonElement own) && own.GetBoolean()
                && !first.GetProperty("userCode").GetBoolean() && first.GetProperty("optimized").GetBoolean(),
                $"debug_state of modules listed {modules}, where Sum.dll, the program's own compiled optimized before the debugger came, comes first as its own");
            JsonElement paused = await Call(client, McpTools.DebugStep, new() { ["kind"] = "pause" });
            Assert.True(paused.GetProperty("frames").EnumerateArray().Any(f => f.GetString()?.Contains(" at Program.cs:", StringComparison.Ordinal) == true),
                $"A pause in the program attached to answered {paused}, where its frame in Program.cs is listed as its own, never folded among .NET's");
            await Call(client, McpTools.RunStop, new() { ["detach"] = true });
        }
        finally
        {
            ChildProcesses.Kill(looping);
        }
    }

    /// <summary>An agent's stop ends a debug session still starting: while debug_start waits for a program whose runtime is
    /// held at its start (the test's own diagnostic port), stop ends the session and the program at once, and debug_start
    /// answers that it was stopped.</summary>
    private async Task An_agents_stop_ends_a_debug_session_whose_program_is_still_starting()
    {
        using Debugging.Helpers.StartHold hold = new();
        await TakeFolderAsync();
        Directory.CreateDirectory(Path.Combine(Folder, "Properties"));
        File.WriteAllText(Path.Combine(Folder, "Properties", "launchSettings.json"), JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["profiles"] = new Dictionary<string, object> { ["Held"] = new Dictionary<string, object> { ["commandName"] = "Project", ["environmentVariables"] = hold.Environment } },
        }));
        await using McpClient client = await Start(["--mcp", Folder], languageServer: false);
        Task<int> held = hold.Held(TimeSpan.FromMinutes(3));
        Task<CallToolResult> debugging = Result(client, McpTools.DebugStart, new() { ["configuration"] = "Sum: Held" });
        OwnProcess program = default;
        try
        {
            if (await Task.WhenAny(held, debugging) == debugging)
            {
                Assert.Fail($"debug_start answered before the program came to the hold: {Text(await debugging)}{Said()}");
            }
            program = OwnProcess.Of(await held);

            Assert.StartsWith("Stopped", (await Call(client, McpTools.RunStop)).GetString());
            Assert.True(await Waiting.Within(debugging, TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken),
                $"debug_start still waited for the program {TimeSpan.FromSeconds(15).Scaled().TotalSeconds} s after the agent's stop{Said()}");
            CallToolResult stopped = await debugging;
            Assert.True(stopped.IsError == true && Text(stopped).Contains("Debugging Sum: Held was stopped as it started", StringComparison.Ordinal),
                $"debug_start, stopped as it started, answered: {Text(stopped)}");
            Assert.True(Processes.Gone(program.Id), $"The agent's stop left the program running: {Processes.Describe(program.Id)}");
            Assert.Equal("not debugging", (await Call(client, McpTools.DebugState)).GetProperty("state").GetString());
        }
        finally
        {
            program.Kill();
        }
    }

    /// <summary>An agent's run and debug_start of a configuration that runs, by Run or under the debugger, each end the program
    /// running first and start it again, one copy left running each time, and each answers with what it came to, the new
    /// start running, never the end of the program it took the place of.</summary>
    private async Task An_agents_run_and_debug_of_a_configuration_that_runs_end_it_first_and_answer_with_the_new_start(McpClient client)
    {
        string runs = Path.Combine(Folder, "program.pids");
        Write("Program.cs", $"File.AppendAllText(@\"{runs}\", Environment.ProcessId + \"\\n\");\nThread.Sleep(Timeout.Infinite);\n");
        List<OwnProcess> started = [];
        try
        {
            string[] tools = [McpTools.RunStart, McpTools.RunStart, McpTools.DebugStart, McpTools.DebugStart, McpTools.RunStart, McpTools.DebugStart];
            for (int i = 0; i < tools.Length; i++)
            {
                JsonElement answer = await Call(client, tools[i], new() { ["waitSeconds"] = 1 });
                string asked = i == 0 ? tools[i] : $"{tools[i]} after {tools[i - 1]}";
                Assert.True(tools[i] == McpTools.DebugStart ? answer.GetProperty("state").GetString() == "running" : answer.GetProperty("stillRunning").GetBoolean(),
                    $"The agent's {asked} answered: {answer}{Said()}");
                int[] ids = [];
                Assert.True(await Waiting.UntilAsync(() => (ids = Ids(runs)).Length == i + 1, TimeSpan.FromMinutes(1), Cancel, TimeSpan.FromMilliseconds(100)),
                    $"After the agent's {asked}, {Plural.Of(ids.Length, "program")} had started, not {i + 1}{Said()}");
                started.Add(OwnProcess.Of(ids[^1]));
                foreach (int ended in ids[..^1])
                {
                    Assert.True(Processes.Gone(ended), $"The agent's {asked} left an earlier copy running beside the new one: {Processes.Describe(ended)}");
                }
            }
        }
        finally
        {
            await Call(client, McpTools.RunStop);
            started.ForEach(program => program.Kill());
        }

        static int[] Ids(string file) => File.Exists(file)
            ? [.. Ui.Shared(file).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse)]
            : [];
    }

    /// <summary>An agent's breakpoint given a column in a lambda written on its statement's line is the lambda's, at its body:
    /// it stops inside the lambda each time it runs, where one on the line stops once at the statement; a column no lambda
    /// holds is refused, naming where the line's lambdas are.</summary>
    private async Task An_agents_breakpoint_given_a_lambdas_column_stops_inside_it_and_one_on_its_line_at_the_statement(McpClient client, string program, string helper)
    {
        const string Counting = "int count = items.Count(i => i > 1);";
        int lambda = Counting.IndexOf("i =>", StringComparison.Ordinal) + 1;
        int body = Counting.IndexOf("i > 1", StringComparison.Ordinal) + 1;
        ResetSum(program, helper, ("Program.cs", $"int[] items = [1, 2, 3];\n{Counting}\nConsole.WriteLine($\"count {{count}}\");\n"));
        CallToolResult missed = await Result(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 2, ["column"] = 5 });
        Assert.True(missed.IsError == true && Text(missed).Contains($"its lambdas are at columns {lambda}-{Counting.Length - 2}", StringComparison.Ordinal),
            $"debug_breakpoint at a column no lambda holds answered: {Text(missed)}");
        JsonElement set = Assert.Single((await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 2, ["column"] = lambda })).EnumerateArray());
        Assert.Equal((2, body), (set.GetProperty("line").GetInt32(), set.GetProperty("column").GetInt32()));
        Assert.Equal(2, (await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 2 })).GetArrayLength());

        JsonElement stop = await Call(client, McpTools.DebugStart);
        Assert.Equal(("Program.cs:2:1", (string?)null), (stop.GetProperty("location").GetString(), Local(stop, "i")));
        foreach (string i in new[] { "1", "2", "3" })
        {
            stop = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" });
            Assert.Equal(($"Program.cs:2:{body}", i), (stop.GetProperty("location").GetString(), Local(stop, "i")));
        }
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 2, ["column"] = body, ["remove"] = true });
        Assert.Equal("not debugging", (await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" })).GetProperty("state").GetString());
        Assert.Contains("count 2", (await Call(client, McpTools.RunOutput, new() { ["of"] = "debug" })).GetString(), StringComparison.Ordinal);
    }

    /// <summary>An agent's breakpoint in a lambda of a closed file whose lambda is then written away on disk is the line's
    /// once the program is debugged: it stops once at the statement and is listed by its line, never asking the debugger
    /// for a column nothing holds.</summary>
    private async Task An_agents_breakpoint_in_a_lambda_written_away_from_its_closed_file_stops_at_the_statement_listed_by_its_line(McpClient client, string program, string helper)
    {
        const string Counting = "int count = items.Count(i => i > 1);";
        int body = Counting.IndexOf("i > 1", StringComparison.Ordinal) + 1;
        ResetSum(program, helper, ("Program.cs", $"int[] items = [1, 2, 3];\n{Counting}\nConsole.WriteLine($\"count {{count}}\");\n"));
        JsonElement set = Assert.Single((await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 2, ["column"] = body })).EnumerateArray());
        Assert.Equal((2, body), (set.GetProperty("line").GetInt32(), set.GetProperty("column").GetInt32()));
        Write("Program.cs", "int[] items = [1, 2, 3];\nint count = items.Length;\nConsole.WriteLine($\"count {count}\");\n");

        JsonElement stop = await Call(client, McpTools.DebugStart);
        Assert.Equal("Program.cs:2:1", stop.GetProperty("location").GetString());
        JsonElement listed = Assert.Single((await Call(client, McpTools.DebugState, new() { ["of"] = "breakpoints" })).EnumerateArray(),
            b => b.TryGetProperty("path", out JsonElement path) && path.GetString() == "Program.cs");
        Assert.True(listed.GetProperty("line").GetInt32() == 2 && (!listed.TryGetProperty("column", out JsonElement column) || column.ValueKind == JsonValueKind.Null),
            $"The breakpoint whose lambda was written away is listed as {listed}, not as its line's");
        Assert.Equal("not debugging", (await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" })).GetProperty("state").GetString());
        Assert.Contains("count 3", (await Call(client, McpTools.RunOutput, new() { ["of"] = "debug" })).GetString(), StringComparison.Ordinal);
    }

    /// <summary>A line breakpoint an agent sets below a file's first line, past its last, or in a file not there is refused
    /// naming the file's lines or the file, and none is kept, where each was kept, the first two stopping at the program's
    /// first statement.</summary>
    private async Task An_agents_breakpoint_outside_a_files_lines_or_in_no_file_is_refused_and_none_is_kept(McpClient client, string program, string helper)
    {
        ResetSum(program, helper, ("Program.cs", "int total = 1;\ntotal += 2;\nConsole.WriteLine($\"total {total}\");"));
        foreach (int line in (int[])[0, -5, 4, 999])
        {
            CallToolResult outside = await Result(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = line });
            Assert.True(outside.IsError == true && Text(outside).Contains($"Line {line} is outside Program.cs, whose lines are 1 to 3", StringComparison.Ordinal),
                $"debug_breakpoint at line {line} of a 3-line file answered: {Text(outside)}");
        }
        CallToolResult missing = await Result(client, McpTools.DebugBreakpoint, new() { ["path"] = "NoSuchFile.cs", ["line"] = 1 });
        Assert.True(missing.IsError == true && Text(missing).Contains("No file NoSuchFile.cs is here to set a breakpoint in", StringComparison.Ordinal),
            $"debug_breakpoint in a file not there answered: {Text(missing)}");
        JsonElement kept = await Call(client, McpTools.DebugState, new() { ["of"] = "breakpoints" });
        Assert.False(kept.EnumerateArray().Any(b => b.TryGetProperty("line", out JsonElement line) && line.ValueKind == JsonValueKind.Number),
            $"Refused breakpoints were kept: {kept}");
        JsonElement set = Assert.Single((await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 3 })).EnumerateArray());
        Assert.Equal(3, set.GetProperty("line").GetInt32());
    }

    /// <summary>An agent's output naming no console, once a program Run started has ended and while another is debugged,
    /// answers the debugged program's lines under a line naming it, never the ended run's; once that one has ended too, the
    /// run's, under a line naming it and how it ended.</summary>
    private async Task An_agents_output_naming_no_console_answers_the_program_debugged_naming_it_not_the_run_that_ended()
    {
        await TakeFolderAsync();
        Write("Program.cs", "Console.WriteLine($\"said {args[0]}\");\nConsole.WriteLine(\"then\");\n");
        Write("Properties/launchSettings.json", "{\n  \"profiles\": {\n"
            + "    \"Ran\": { \"commandName\": \"Project\", \"commandLineArgs\": \"ran\" },\n"
            + "    \"Debugged\": { \"commandName\": \"Project\", \"commandLineArgs\": \"debugged\" }\n  }\n}\n");
        await using McpClient client = await Start(["--mcp", Folder], languageServer: false);
        JsonElement ran = await Call(client, McpTools.RunStart, new() { ["configuration"] = "Sum: Ran", ["waitSeconds"] = 120 });
        Assert.True(ran.GetProperty("exitCode").GetInt32() == 0 && ran.GetProperty("output").GetString()!.Contains("said ran", StringComparison.Ordinal), $"The first program's run answered: {ran}");

        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 2 });
        JsonElement stop = await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Sum: Debugged" });
        Assert.Equal("paused", stop.GetProperty("state").GetString());
        string output = string.Empty;
        await Waiting.UntilAsync(async () => (output = (await Call(client, McpTools.RunOutput)).GetString()!).Contains("said debugged", StringComparison.Ordinal),
            TimeSpan.FromSeconds(30), Cancel, TimeSpan.FromMilliseconds(200));
        Assert.True(output.StartsWith("Sum: Debugged, debugged, paused:\n", StringComparison.Ordinal) && output.Contains("said debugged", StringComparison.Ordinal)
            && !output.Contains("said ran", StringComparison.Ordinal), $"output naming no console, while a program is debugged after another ran, answered:\n{output}");

        Assert.Equal("not debugging", (await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" })).GetProperty("state").GetString());
        output = (await Call(client, McpTools.RunOutput)).GetString()!;
        Assert.True(output.StartsWith("Sum: Ran ended with exit code 0:\n", StringComparison.Ordinal) && output.Contains("said ran", StringComparison.Ordinal),
            $"output naming no console, once the debugged program had ended too, answered:\n{output}");
    }

    /// <summary>An agent's debug_start of a web app, which serves until it is stopped, answers once the app's host has
    /// started, running and saying where it listens, rather than waiting out its time for a stop or an end that never
    /// comes; the app answers there.</summary>
    private async Task An_agents_debug_start_of_a_web_app_answers_once_it_serves_saying_where_it_listens(McpClient client)
    {
        // Far longer than the app takes to start, which the answer is not to wait out.
        JsonElement started = await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Web: Serve", ["waitSeconds"] = 600 });
        Match listening = Regex.Match(started.GetProperty("status").GetString() ?? string.Empty, @"listening at (http://127\.0\.0\.1:\d+)");
        Assert.True(started.GetProperty("state").GetString() == "running" && listening.Success, $"debug_start of a web app answered: {started.GetRawText()}");
        using (System.Net.Http.HttpClient http = new())
        {
            Assert.Equal("served", await http.GetStringAsync(new Uri(listening.Groups[1].Value), TestContext.Current.CancellationToken));
        }
        await Call(client, McpTools.RunStop);
    }

    /// <summary>An agent's snapshot point in a web app's handler, reading an expression of its own, captures each of three
    /// requests as the app serves it: debug_state of snapshots lists them newest first, each with the handler's locals (its
    /// list's, set's, queue's and stack's items too) and the expression as they were at that request, and how long the app
    /// was held for it, within the request's answer. The app never stops, answering with no continue, its session running.</summary>
    private async Task An_agents_snapshot_point_in_a_running_web_app_captures_each_requests_locals_and_never_pauses_it(McpClient client, string folder)
    {
        TestFolders.Write(folder, "Program.cs", "WebApplication app = WebApplication.Create(args);\napp.MapGet(\"/order/{id:int}\", (int id) =>\n{\n"
            + "    int total = id * 3;\n    string note = $\"order {id}\";\n    List<int> parts = [id, total];\n    HashSet<string> tags = [note];\n"
            + "    Queue<int> waiting = new([id, id + 1]);\n    Stack<int> undo = new([id, id + 1]);\n    return $\"{note} costs {total}\";\n});\napp.Run();\n");
        JsonElement set = await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 10, ["snapshot"] = true, ["capture"] = new[] { "total + 1" } });
        Assert.True(set.EnumerateArray().Single().GetProperty("snapshot").GetString()?.StartsWith("captures the stack and locals with total + 1", StringComparison.Ordinal) == true
            && !set.EnumerateArray().Single().GetProperty("suspend").GetBoolean(), $"debug_breakpoint of a snapshot point, which never stops the app, answered {set}");
        JsonElement started = await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Web: Serve", ["waitSeconds"] = 600 });
        Match listening = Regex.Match(started.GetProperty("status").GetString() ?? string.Empty, @"listening at (http://127\.0\.0\.1:\d+)");
        Assert.True(started.GetProperty("state").GetString() == "running" && listening.Success, $"debug_start of a web app answered: {started.GetRawText()}");
        List<TimeSpan> answered = [];
        using (System.Net.Http.HttpClient http = new())
        {
            for (int id = 1; id <= 3; id++)
            {
                long asked = Stopwatch.GetTimestamp();
                Assert.Equal($"order {id} costs {id * 3}", await http.GetStringAsync(new Uri($"{listening.Groups[1].Value}/order/{id}"), TestContext.Current.CancellationToken));
                answered.Add(Stopwatch.GetElapsedTime(asked));
            }
        }
        Assert.Equal("running", (await Call(client, McpTools.DebugState)).GetProperty("state").GetString());
        JsonElement[] snapshots = [.. (await Call(client, McpTools.DebugState, new() { ["of"] = "snapshots" })).EnumerateArray()];
        Assert.True(snapshots.Length == 3, $"debug_state of snapshots listed {snapshots.Length} after three requests: {string.Join(", ", snapshots.Select(s => s.GetRawText()))}");
        for (int at = 0; at < 3; at++)
        {
            JsonElement snapshot = snapshots[at];
            int id = 3 - at;
            Dictionary<string, string?> locals = snapshot.GetProperty("locals").EnumerateArray().ToDictionary(l => l.GetProperty("name").GetString()!, l => l.GetProperty("value").GetString());
            Assert.True(locals.GetValueOrDefault("id") == $"{id}" && locals.GetValueOrDefault("total") == $"{id * 3}" && locals.GetValueOrDefault("note") == $"\"order {id}\""
                && snapshot.GetProperty("asked").EnumerateArray().Single().GetProperty("value").GetString() == $"{id * 3 + 1}",
                $"The snapshot of request {id} read: {snapshot.GetRawText()}");
            // The collections' counts and items, read from what each stores, a queue's head first and a stack's top first.
            Dictionary<string, string> held = snapshot.GetProperty("locals").EnumerateArray().Where(l => l.TryGetProperty("members", out JsonElement m) && m.ValueKind == JsonValueKind.Array)
                .ToDictionary(l => l.GetProperty("name").GetString()!, l => $"{l.GetProperty("value").GetString()}: "
                    + string.Join(", ", l.GetProperty("members").EnumerateArray().Where(m => m.GetProperty("name").GetString()!.StartsWith('[')).Select(m => m.GetProperty("value").GetString())));
            Assert.Equal((string[])[$"Count = 2: {id}, {id * 3}", $"Count = 1: \"order {id}\"", $"Count = 2: {id}, {id + 1}", $"Count = 2: {id + 1}, {id}"],
                (string[])[.. ((string[])["parts", "tags", "waiting", "undo"]).Select(name => held.GetValueOrDefault(name) ?? $"no {name}")]);
            double paused = snapshot.GetProperty("pausedMs").GetDouble();
            Assert.True(paused > 0 && paused <= answered[id - 1].TotalMilliseconds,
                $"The snapshot of request {id} said the app was held {paused} ms, where its answer took {answered[id - 1].TotalMilliseconds} ms in all");
            TestContext.Current.TestOutputHelper?.WriteLine($"Request {id}: answered in {answered[id - 1].TotalMilliseconds:F1} ms, the app held {paused:F1} ms for its snapshot");
        }
        await Call(client, McpTools.RunStop);
    }

    /// <summary>An agent's debug_start of a web app whose debugging the runtime gives up for good as it starts, as it once did
    /// under load, holding the app where it stood, answers once the app is ended, saying its debugging failed and why,
    /// rather than waiting out its whole time for an app that will never serve; its console says so too.</summary>
    private async Task An_agents_debug_start_whose_debugging_the_runtime_gives_up_answers_that_it_failed_and_the_app_is_ended(string folder)
    {
        // The engine takes the load of the app's hosting as the runtime's word that its debugging failed.
        await using McpClient client = await Start(["--mcp", folder],
            environment: new() { [global::Passenger.Dap.AdapterEnvironment.FailAtModuleVariable] = "Microsoft.AspNetCore.Hosting.dll" }, languageServer: false);
        // Far longer than the call's own limit: only the app's end can answer it.
        JsonElement started = await Call(client, McpTools.DebugStart, new() { ["configuration"] = "Web: Serve", ["waitSeconds"] = 600 });
        Assert.True(started.GetProperty("state").GetString() == "not debugging"
            && started.GetProperty("status").GetString() == "Debugging Web: Serve ended: the runtime's debugging of the program failed (0x80004005), so it can be debugged no further",
            $"debug_start of a web app whose debugging failed as it started answered: {started.GetRawText()}");
        string console = (await Call(client, McpTools.RunOutput, new() { ["of"] = "debug" })).GetString()!;
        Assert.True(console.Contains("The runtime's debugging of the program failed (0x80004005): it can be debugged no further, so it is ended.", StringComparison.Ordinal),
            $"The Debug console of a program whose debugging failed reads:\n{console}");
    }

    /// <summary>A web app that answers "served" at its root, restored, in a folder of the test's own; its launch
    /// profile Serve listens at port 0, the port it took said only in its own words.</summary>
    private async Task<string> WebAppAsync()
    {
        string folder = PathNames.Canonical(TestFolders.Create("mcp-web-"));
        DeleteAtEnd(folder);
        TestFolders.Write(folder, "Web.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>"));
        TestFolders.Write(folder, "Program.cs", "WebApplication app = WebApplication.Create(args);\napp.MapGet(\"/\", () => \"served\");\napp.Run();\n");
        TestFolders.Write(folder, "Properties/launchSettings.json",
            "{\n  \"profiles\": {\n    \"Serve\": { \"commandName\": \"Project\", \"applicationUrl\": \"http://127.0.0.1:0\" }\n  }\n}\n");
        await Restore.RunAsync(Path.Combine(folder, "Web.csproj"));
        return folder;
    }

    /// <summary>A launch whose program never reaches its breakpoint in the time waited is answered as running, naming the
    /// breakpoint it never stopped at, never as a plain "running" an agent takes for a stop yet to come; its progress says
    /// meanwhile what it waits for, the stop at that breakpoint among it.</summary>
    private async Task A_launch_that_never_reaches_its_breakpoint_says_so_and_its_progress_says_what_it_waits_for(McpClient client, string program, string helper)
    {
        ResetSum(program, helper, ("Program.cs", "int ticks = 0;\nwhile (true)\n{\n    ticks++;\n    Thread.Sleep(50);\n    if (ticks < 0)\n    {\n"
            + "        Console.WriteLine(\"never\");\n    }\n}\n"));
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 8 });
        Heard heard = new();
        CallToolResult started = await Result(client, McpTools.DebugStart, new() { ["waitSeconds"] = 4 }, heard: heard);
        Assert.False(started.IsError == true, $"debug_start failed: {Text(started)}");
        JsonElement answer = JsonDocument.Parse(Text(started)).RootElement;
        Assert.Equal("running", answer.GetProperty("state").GetString());
        Assert.True(answer.GetProperty("status").GetString()!.Contains("in the 4 s waited it never stopped at its breakpoint at Program.cs:8", StringComparison.Ordinal),
            $"A launch that never reached its breakpoint did not say so: {answer}");
        Assert.True(heard.Told.Any(t => t.Message?.Contains("for a stop at its breakpoint at Program.cs:8", StringComparison.Ordinal) == true),
            $"The agent was never told the launch waits for a stop at its breakpoint: {heard}");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>Whether a schema says what leaving a parameter out says already: a null default, or null among its types.</summary>
    private static bool SaysNothing(JsonElement schema) => schema.ValueKind switch
    {
        JsonValueKind.Object => schema.EnumerateObject().Any(p => (p.Name == "default" && p.Value.ValueKind == JsonValueKind.Null)
            || (p.Name == "type" && p.Value.ValueKind == JsonValueKind.Array) || SaysNothing(p.Value)),
        JsonValueKind.Array => schema.EnumerateArray().Any(SaysNothing),
        _ => false,
    };
}

/// <summary>The wall-clock progress-tick rate check of <see cref="McpDebuggingTests"/>, kept in <see cref="Alone"/> so
/// parallel processes cannot starve its unscaled four-second window.</summary>
[Collection(Alone.Name)]
public sealed class McpDebuggingProgressTimingTests : McpRig, IClassFixture<RestoredFolders>
{
    public McpDebuggingProgressTimingTests(RestoredFolders folders)
        : base(folders)
    {
    }

    /// <summary>A call that takes a while tells an agent that asked for progress what it is doing as it goes (the run's
    /// stages, then the wait for the program), at rising counts, and writes nothing to standard error.</summary>
    [Fact]
    public async Task A_call_that_takes_a_while_tells_its_agent_what_it_is_doing_and_nothing_reaches_standard_error()
    {
        await TakeFolderAsync();
        File.WriteAllText(Path.Combine(Folder, "Program.cs"), "Console.WriteLine(\"waiting\");\nThread.Sleep(Timeout.Infinite);\n");
        await using McpClient client = await Start(["--mcp", Folder], languageServer: false);
        Heard heard = new();
        CallToolResult ran = await Result(client, McpTools.RunStart, new() { ["waitSeconds"] = 4 }, heard: heard);
        Assert.False(ran.IsError == true, $"run failed: {Text(ran)}{Said()}");
        IReadOnlyList<ModelContextProtocol.ProgressNotificationValue> told = heard.Told;
        Assert.True(told.Count >= 2, $"A run that waited 4 s for its program told its agent {told.Count} times (every second asked): {heard}");
        // The SDK's client hands the progress over as it comes, not always in order.
        Assert.True(told.Select(t => t.Progress).Distinct().Count() == told.Count, $"The progress told repeated a count: {heard}");
        Assert.True(told.Any(t => t.Message?.StartsWith("Running Sum: waiting up to 4 s for it to end", StringComparison.Ordinal) == true),
            $"The agent was never told the run waits for its program: {heard}");
        // Each word says how long the call has taken so far.
        Assert.Matches($@"\({SaidWhile.Pattern}\)$", told[^1].Message ?? string.Empty);
        await Call(client, McpTools.RunStop);
        Assert.True(Errors().Length == 0, $"The agent's Passenger wrote to its standard error, which an agent may never read:\n{string.Join('\n', Errors())}");
    }
}
