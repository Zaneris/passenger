using System.Text.Json;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using Passenger.App.Mcp;
using Passenger.App;

namespace Passenger.Tests;

/// <summary>An agent's Hot Reload: the edits it made in the editor applied to the program it debugs, and an edit the
/// runtime cannot take named at its line, the program restarted for it only when asked.</summary>
[Collection(ProcessAlone.Name)]
public sealed class McpHotReloadTests : McpRig, IClassFixture<RestoredFolders>
{
    /// <summary>The fixture each step of a flow takes for an instance of its own.</summary>
    private readonly RestoredFolders restored;

    public McpHotReloadTests(RestoredFolders folders)
        : base(folders) => restored = folders;

    /// <summary>An agent's Hot Reload as one flow, sharing one session across the debugger checks while dotnet watch
    /// runs alongside: a second reload naming only the file it sent, a stop at an exception type, run to a line, a move
    /// back and changes applied with each rude edit told, and changes applied under dotnet watch.</summary>
    [Fact]
    public async Task An_agents_Hot_Reload_applies_its_changes_and_says_each_rude_edit_under_the_debugger_or_dotnet_watch()
    {
        restored.Expect(3);
        await Flow.ApartAllAsync(2, () => new McpHotReloadTests(restored),
            ("hot reload under the debugger and rude edits", async t =>
            {
                await t.TakeFolderAsync();
                (string program, string helper) = t.SnapshotSum();
                t.Write("Program.cs", "int total = 0;\nfor (int i = 1; i <= 3; i++)\n{\n    total += Helper.Twice(i) + Other.Half(i);\n}\nConsole.WriteLine($\"total {total}\");\n");
                t.Write("Helper.cs", "static class Helper\n{\n    public static int Twice(int value)\n    {\n        return value * 2;\n    }\n}\n");
                t.Write("Other.cs", "static class Other\n{\n    public static int Half(int value)\n    {\n        return value / 2;\n    }\n}\n");
                await using McpClient client = await t.Start(["--mcp", t.Folder]);

                await t.An_agents_second_hot_reload_names_only_the_file_it_sent(client);
                await t.Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 4, ["remove"] = true });
                await t.An_agent_stops_at_an_exception_type_runs_to_a_line_moves_back_and_applies_hot_reload_changes_told_each_rude_edit_at_its_line(client, program, helper);
            }),
            ("an agent applies hot reload changes to what run runs under dotnet watch and is told what dotnet watch made of them",
                t => t.An_agent_applies_hot_reload_changes_to_what_run_runs_under_dotnet_watch_and_is_told_what_dotnet_watch_made_of_them()));
    }

    /// <summary>An agent's debugging with no window, its tools' answers each checked once: an exception breakpoint on a type,
    /// listed and stopping where that type is thrown, and one that never stops answered inactive; Run to Cursor and Set Next
    /// Statement, moves in a row each answered with its own line; and Hot Reload of an edit made while paused, then of one
    /// the runtime cannot take, named at its line and the program restarted for it only when asked.</summary>
    private async Task An_agent_stops_at_an_exception_type_runs_to_a_line_moves_back_and_applies_hot_reload_changes_told_each_rude_edit_at_its_line(McpClient client, string program, string helper)
    {
        ResetSum(program, helper,
            ("Program.cs", "int total = 0;\ntotal += 1;\ntotal += 10;\ntotal += 100;\nfor (int turn = 1; turn <= 2; turn++)\n{\n"
                + "    try { throw new ArgumentException(\"argument\"); } catch (ArgumentException) { }\n"
                + "    try { throw new InvalidOperationException($\"operation {turn}\"); } catch (InvalidOperationException) { }\n}\n"
                + "for (int i = 1; i <= 3; i++)\n{\n    total += Helper.Twice(i);\n}\nConsole.WriteLine($\"total {total}\");\n"),
            ("Helper.cs", "static class Helper\n{\n    static int calls;\n\n    public static int Twice(int value)\n    {\n        calls++;\n        return value * 2;\n    }\n}\n"));
        // Force any open Program.cs tab from the previous debug stop to take the rewritten disk text immediately.
        await Call(client, McpTools.CodeRead, new() { ["path"] = "Program.cs" });
        await Call(client, McpTools.DebugBreakpoint, new() { ["exception"] = "System.InvalidOperationException" });
        // Listed with "Any exception", the new one in every scenario.
        JsonElement[] exceptions = [.. (await Call(client, McpTools.DebugState, new() { ["of"] = "breakpoints" })).EnumerateArray()
            .Where(b => b.TryGetProperty("exception", out JsonElement type) && type.ValueKind == JsonValueKind.String)];
        Assert.Equal(["Any exception", "System.InvalidOperationException"], exceptions.Select(b => b.GetProperty("exception").GetString()));
        Assert.Equal(["thrownInUserCode", "thrownInExternalCode", "handledInUserCode", "handledInExternalCode", "unhandled"],
            exceptions[1].GetProperty("scenarios").EnumerateArray().Select(s => s.GetString()));

        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 2 });
        Assert.StartsWith("Program.cs:2:", (await Call(client, McpTools.DebugStart)).GetProperty("location").GetString(), StringComparison.Ordinal);
        // Set while debugging with no handler scenario, it never stops: answered inactive, never bound, and the turns' pass it.
        JsonElement inactive = Assert.Single((await Call(client, McpTools.DebugBreakpoint, new()
        {
            ["exception"] = "System.ArgumentException", ["scenarios"] = new[] { "thrownInUserCode", "thrownInExternalCode" },
        })).EnumerateArray(), b => b.TryGetProperty("exception", out JsonElement type) && type.GetString() == "System.ArgumentException");
        Assert.True(inactive.GetProperty("status").GetString() == "inactive"
            && inactive.GetProperty("message").GetString() == "The exception breakpoint is currently inactive because all 'Exception handler' options are disabled",
            $"An exception breakpoint with no handler scenario was answered as one that stops: {inactive}");
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 2, ["remove"] = true });
        JsonElement ranTo = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue", ["path"] = "Program.cs", ["line"] = 4 });
        Assert.True(ranTo.TryGetProperty("location", out JsonElement ranToAt) && ranToAt.GetString()!.StartsWith("Program.cs:4:", StringComparison.Ordinal), $"Running to line 4 answered {ranTo}");
        Assert.Equal("11", Local(ranTo, "total"));
        // Moves in a row, each answered with its own stop, never the one before it.
        foreach (int to in new[] { 3, 4, 3, 4, 3 })
        {
            JsonElement moved = await Call(client, McpTools.DebugStep, new() { ["kind"] = "jump", ["path"] = "Program.cs", ["line"] = to });
            Assert.True(moved.GetProperty("location").GetString()!.StartsWith($"Program.cs:{to}:", StringComparison.Ordinal) && Local(moved, "total") == "11",
                $"Set Next Statement to line {to} answered another stop than its own: {moved}");
        }

        // The argument exception passes; the stop is the first turn's, at the line that throws the type named.
        JsonElement thrown = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" });
        Assert.Equal("exception", thrown.GetProperty("reason").GetString());
        Assert.StartsWith("InvalidOperationException: operation 1", thrown.GetProperty("exception").GetString(), StringComparison.Ordinal);
        Assert.StartsWith("Program.cs:8:", thrown.GetProperty("location").GetString(), StringComparison.Ordinal);
        // Removed while paused, it lets the second turn's pass: the next stop is the loop's, line 3 done twice.
        await Call(client, McpTools.DebugBreakpoint, new() { ["exception"] = "System.InvalidOperationException", ["remove"] = true });
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 12 });
        JsonElement looped = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" });
        Assert.True(looped.GetProperty("location").GetString()!.StartsWith("Program.cs:12:", StringComparison.Ordinal) && Local(looped, "total") == "121",
            $"With the exception breakpoint removed, the program did not run on to the loop, line 3 done twice: {looped}");

        await Call(client, McpTools.IdeOpen, new() { ["path"] = "Helper.cs", ["line"] = 8, ["column"] = 25 });
        await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["app"] = "ide", ["text"] = " + 1" });
        JsonElement applied = await Call(client, McpTools.RunHotReload);
        Assert.True(applied.GetProperty("result").GetString() == "applied" && applied.GetProperty("methods").GetInt32() == 1
            && applied.GetProperty("files").EnumerateArray().Select(f => f.GetString()).SequenceEqual(["Helper.cs"]) && !applied.GetProperty("restartNeeded").GetBoolean(),
            $"The edit to Twice's body was not applied: {applied}");
        Assert.Equal("124", Local(await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" }), "total"));

        // The runtime cannot change a field's type; with restart false the program stays paused in the code it has.
        await Call(client, McpTools.IdeOpen, new() { ["path"] = "Helper.cs", ["line"] = 3, ["column"] = 12 });
        await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["app"] = "ide", ["text"] = "u" });
        JsonElement rude = await Call(client, McpTools.RunHotReload, new() { ["restart"] = false });
        Assert.True(rude.GetProperty("result").GetString() == "restartNeeded" && rude.GetProperty("restartNeeded").GetBoolean() && !rude.GetProperty("restarted").GetBoolean(),
            $"Changing a field's type did not say a restart is needed, or restarted unasked: {rude}");
        JsonElement edit = Assert.Single(rude.GetProperty("edits").EnumerateArray(), e => e.GetProperty("severity").GetString() == "error");
        Assert.True(edit.GetProperty("path").GetString() == "Helper.cs" && edit.GetProperty("line").GetInt32() == 3
            && edit.GetProperty("code").GetString()!.StartsWith("ENC", StringComparison.Ordinal), $"The rude edit is not named at its line: {edit}");
        JsonElement still = await Call(client, McpTools.DebugState);
        Assert.True(still.GetProperty("state").GetString() == "paused" && Local(still, "total") == "124", $"The program did not stay where it was: {still}");

        JsonElement restarted = await Call(client, McpTools.RunHotReload, new() { ["restart"] = true });
        Assert.True(restarted.GetProperty("restarted").GetBoolean() && restarted.GetProperty("debugger").GetProperty("state").GetString() == "paused"
            && restarted.GetProperty("debugger").GetProperty("location").GetString()!.StartsWith("Program.cs:12:", StringComparison.Ordinal),
            $"The restart for the rude edit did not stop at the breakpoint again: {restarted}");
        Assert.Equal("114", Local(await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" }), "total"));
        // Such an edit still waiting as the program is told to go on restarts it too: the answer is the new program's stop, never the old one's end.
        await Call(client, McpTools.CodeEdit, new() { ["path"] = "Helper.cs", ["oldText"] = "static uint calls", ["newText"] = "static long calls" });
        JsonElement anew = await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" });
        Assert.True(anew.TryGetProperty("location", out JsonElement anewAt) && anewAt.GetString()!.StartsWith("Program.cs:12:", StringComparison.Ordinal) && Local(anew, "total") == "111",
            $"Going on with an edit that needs a restart answered {anew}");
        await Call(client, McpTools.RunStop);
    }

    /// <summary>Two applies, each of an edit to another file, answer each with the file it sent alone: the second, written on disk
    /// a moment before as an agent's own file tools write, names only its own file, not the one the first already sent.</summary>
    private async Task An_agents_second_hot_reload_names_only_the_file_it_sent(McpClient client)
    {
        await Call(client, McpTools.DebugBreakpoint, new() { ["path"] = "Program.cs", ["line"] = 4 });
        Assert.StartsWith("Program.cs:4:", (await Call(client, McpTools.DebugStart)).GetProperty("location").GetString(), StringComparison.Ordinal);

        foreach (string file in new[] { "Helper.cs", "Other.cs" })
        {
            string body = file == "Helper.cs" ? "value * 2" : "value / 2";
            if (file == "Helper.cs")
            {
                await Call(client, McpTools.CodeEdit, new() { ["path"] = file, ["oldText"] = body, ["newText"] = body + " + 1" });
            }
            else
            {
                string path = Path.Combine(Folder, file);
                File.WriteAllText(path, File.ReadAllText(path).Replace(body, body + " + 1", StringComparison.Ordinal));
            }
            JsonElement applied = await Call(client, McpTools.RunHotReload);
            string said = applied.GetProperty("said").GetString()!;
            Assert.True(applied.GetProperty("result").GetString() == "applied" && applied.GetProperty("files").EnumerateArray().Select(f => f.GetString()).SequenceEqual([file])
                && said.EndsWith($": {file} (1 method updated)", StringComparison.Ordinal),
                $"Hot Reload of an edit to {file} alone answered: {applied}");
            await Call(client, McpTools.DebugStep, new() { ["kind"] = "continue" });
        }
        await Call(client, McpTools.RunStop);
    }

    /// <summary>An agent's run_hot_reload on the person's window is the window's own Apply Hot Reload Changes: it shows as that
    /// action's work while it applies, and its outcome is the window's last apply.</summary>
    [AvaloniaFact]
    public void An_agents_hot_reload_on_the_persons_window_is_its_apply_hot_reload_changes_shown_as_its_work()
    {
        restored.Expect(3);
        File.WriteAllText(Path.Combine(Folder, "Helper.cs"),
            "static class Helper\n{\n    public static int Twice(int value)\n    {\n        return value * 2;\n    }\n}\n");
        MainWindow window = AgentsWindow(Folder);
        Ui.WaitFor(() => window.CSharpService is { IsReady: true }, $"the language server to load the project ({window.CSharpService?.State})", TimeSpan.FromMinutes(3));
        List<string> worked = [];
        window.Actions.Work.Changed += (_, change) =>
        {
            if (change.Work.Id == AppActions.ApplyHotReloadChanges && !change.Ended)
            {
                worked.Add(change.Work.Stage.Shown);
            }
        };
        McpClient? client = null;
        try
        {
            window.OpenFile(Path.Combine(Folder, "Program.cs"));
            window.EditorArea.CodeEditor.GoTo(new global::Passenger.Text.TextPosition(3, 4));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.Run(window, AppActions.Debug);
            Ui.WaitFor(() => window.Debugger.Session?.State == global::Passenger.App.Debugging.DebugState.Paused && window.Debugger.Stop is not null,
                $"the program to stop at its breakpoint{Ui.BuildErrors(window)}");
            window.OpenFile(Path.Combine(Folder, "Helper.cs"));
            Typing.Replace(window, "value * 2", "value * 2 + 1");

            client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
            Task<JsonElement> applying = Waiting.Apart(() => Call(client, McpTools.RunHotReload));
            Press(Question(window, "the question for the agent's run_hot_reload"), McpWords.AllowUntilClose.English);
            JsonElement applied = Await(applying, "the agent's run_hot_reload");
            Assert.True(applied.GetProperty("result").GetString() == "applied" && applied.GetProperty("methods").GetInt32() == 1, $"The agent's edit was not applied: {applied}");
            Assert.True(worked.Contains("Applying Hot Reload changes…"), $"The agent's apply did not show as Apply Hot Reload Changes' work; it showed: {string.Join(" | ", worked)}");
            Assert.Equal(global::Passenger.App.Debugging.HotReloadResult.Applied, window.Debugger.LastApplied?.Result);
        }
        finally
        {
            if (window.Debugger.IsDebugging)
            {
                window.Perform(AppActions.StopAll);
                Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
            }
            if (client is not null)
            {
                Gone(client);
            }
            window.Close();
        }
    }

    /// <summary>Run with Hot Reload (Settings' Hot Reload, or run's hotReload, since the headless IDE keeps the default settings)
    /// runs the program under dotnet watch, which takes saved edits: run_hot_reload saves them and answers with what dotnet watch
    /// said of them, and output shows the program running them.</summary>
    private async Task An_agent_applies_hot_reload_changes_to_what_run_runs_under_dotnet_watch_and_is_told_what_dotnet_watch_made_of_them()
    {
        await TakeFolderAsync();
        File.WriteAllText(Path.Combine(Folder, "Program.cs"),
            "while (true)\n{\n    Console.WriteLine(Talk.Say());\n    Thread.Sleep(200);\n}\n\nstatic class Talk\n{\n    public static string Say() => \"before the edit\";\n}\n");
        await using McpClient client = await Start(["--mcp", Folder]);
        // As where run comes first, never built: the design-time build's output folder goes, for dotnet watch to make.
        Assert.Contains((await Call(client, McpTools.CodeFindSymbol, new() { ["query"] = "Talk" })).EnumerateArray(), s => s.GetProperty("path").GetString() == "Program.cs");
        TestFolders.Delete(Path.Combine(Folder, "bin"));
        Assert.True((await Call(client, McpTools.RunStart, new() { ["waitSeconds"] = 0, ["hotReload"] = true })).GetProperty("stillRunning").GetBoolean());
        // dotnet watch watches once it has loaded the project, which is after the program has started.
        string output = string.Empty;
        await Waiting.UntilAsync(async () =>
        {
            output = (await Call(client, McpTools.RunOutput, new() { ["lines"] = 100000 })).GetString()!;
            return output.Contains("before the edit", StringComparison.Ordinal) && output.Contains("Waiting for changes", StringComparison.Ordinal);
        }, TimeSpan.FromMinutes(2), Cancel, TimeSpan.FromMilliseconds(500));
        Assert.True(output.Contains("Waiting for changes", StringComparison.Ordinal), $"dotnet watch never watched the program:\n{output[..Math.Min(output.Length, 3000)]}");

        await Call(client, McpTools.IdeOpen, new() { ["path"] = "Program.cs", ["line"] = 9, ["column"] = 51 });
        await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["app"] = "ide", ["text"] = ", edited" });
        JsonElement applied = await Call(client, McpTools.RunHotReload);
        Assert.True(applied.GetProperty("result").GetString() == "applied" && applied.GetProperty("said").GetString()!.Contains("dotnet watch applied the changes", StringComparison.Ordinal),
            $"dotnet watch did not apply the saved edit: {applied}\n{(await Call(client, McpTools.RunOutput)).GetString()}");
        await Waiting.UntilAsync(async () =>
        {
            output = (await Call(client, McpTools.RunOutput)).GetString()!;
            return output.Contains("before the edit, edited", StringComparison.Ordinal);
        }, TimeSpan.FromSeconds(30), Cancel, TimeSpan.FromMilliseconds(500));
        Assert.True(output.Contains("before the edit, edited", StringComparison.Ordinal), $"The running program never ran the edit:\n{output[Math.Max(0, output.Length - 3000)..]}");
        await Call(client, McpTools.RunStop);
    }
}
