using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Client;
using Passenger.App.History;
using Passenger.App.Mcp;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A Passenger of its own process the system asks to end (SIGTERM, as a session ending or a plain kill sends it)
/// a moment after its person or its agent worked in it: it ends by itself, exit code 0, never at the limit that spares it
/// the system's kill, what it ran ended with it and what was typed on disk, or, where no save could take it, in Local
/// History, as after a kill that lets it do nothing. Windows sends no such signal.</summary>
public sealed class SystemEndTests(RestoredFolders folders) : McpRig(folders), IClassFixture<RestoredFolders>
{
    [Fact]
    public Task A_passenger_the_system_asks_to_end_keeps_what_was_typed_and_ends_what_it_ran() => Cases.AllAsync(
        ("a person's window running a program", A_persons_window_running_a_program),
        ("an agent's own Passenger with text typed and not saved", An_agents_own_Passenger_with_text_typed_and_not_saved),
        ("an agent that goes with text typed and not saved", An_agent_that_goes_with_text_typed_and_not_saved),
        ("text typed in a file no save could take", Text_typed_in_a_file_no_save_could_take_is_in_its_history_at_the_next_start));

    /// <summary>Ended with no word at all, as by a crash, a kill or a power cut, Passenger has lost no more of a file's text than
    /// was typed in the pause before: the next start lists it as a version of the file and says so over it, the file on disk as
    /// it was; its text no save took is kept apart from the versions while it still runs.</summary>
    [Fact]
    public async Task Text_typed_and_not_saved_is_in_the_files_history_after_a_Passenger_was_killed()
    {
        string plan = TestFolders.Write(Folder, "Plan.txt", "plan\n");
        Process passenger = StartPassenger(["--mcp", Folder], languageServer: false, environment: new() { [UnsavedTexts.Variable] = "200" });
        await using (McpClient client = await Connect(passenger, ["--mcp", Folder]))
        {
            await TypeAsync(client, "Plan.txt", "typed ");
            await Until(() => Kept().Contains("\"unsaved\"", StringComparison.Ordinal), "what was typed to be kept while Passenger runs");
            Assert.Empty((await Call(client, McpTools.HistoryList, new() { ["path"] = "Plan.txt" })).GetProperty("rows").EnumerateArray());
            ChildProcesses.Kill(passenger);
            await Until(() => !DotnetProcesses.Runs(passenger), "the Passenger killed to go");
        }
        Assert.Equal("plan\n", File.ReadAllText(plan));
        await FoundAgainAsync("Plan.txt", "typed plan\n");
        Assert.Equal("plan\n", File.ReadAllText(plan));

        string Kept() => Directory.EnumerateFiles(OwnState, "changes.log", SearchOption.AllDirectories).Select(log => System.Text.Encoding.UTF8.GetString(FileText.Read(log))).FirstOrDefault() ?? string.Empty;
    }

    private async Task Text_typed_in_a_file_no_save_could_take_is_in_its_history_at_the_next_start()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows ends a session through its windows");
        string locked = TestFolders.Write(Folder, "Locked.txt", "locked\n");
        try
        {
            Process passenger = StartPassenger(["--mcp", Folder], languageServer: false);
            await using (McpClient client = await Connect(passenger, ["--mcp", Folder]))
            {
                await TypeAsync(client, "Locked.txt", "typed ");
                // Another program takes the file for its own only now, so no question of it takes the keys typed.
                File.SetAttributes(locked, FileAttributes.ReadOnly);
                await EndsAsync(passenger, null);
            }
            Assert.Equal("locked\n", File.ReadAllText(locked));
            await FoundAgainAsync("Locked.txt", "typed locked\n");
            Assert.Equal("locked\n", File.ReadAllText(locked));
        }
        finally
        {
            File.SetAttributes(locked, FileAttributes.Normal);
        }
    }

    /// <summary>A person signs out of Windows with text typed that no save can take, the question whether to make its file
    /// writable open: Passenger's window lets the session end, asking nothing more, and the next start has the text.</summary>
    [Fact]
    public async Task Signing_out_of_Windows_ends_Passenger_unasked_with_the_text_no_save_could_take_kept()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Only Windows ends a session through its windows");
            return;
        }
        string locked = TestFolders.Write(Folder, "Locked.txt", "locked\n");
        string hooks = TestFolders.Create("system-end-hook-");
        DeleteAtEnd(hooks);
        try
        {
            await using (UiaTreeTests.Seen seen = await UiaTreeTests.Seen.StartAsync(PathNames.Canonical(Folder), OwnState, hooks))
            {
                await seen.DoAsync("open", locked);
                File.SetAttributes(locked, FileAttributes.ReadOnly);
                await seen.DoAsync("type", "typed ");
                await seen.SessionEndsAsync();
            }
            Assert.Equal("locked\n", File.ReadAllText(locked));
            await FoundAgainAsync("Locked.txt", "typed locked\n");
        }
        finally
        {
            File.SetAttributes(locked, FileAttributes.Normal);
        }
    }

    private async Task TypeAsync(McpClient client, string file, string text)
    {
        await Call(client, McpTools.IdeOpen, new() { ["path"] = file, ["line"] = 1, ["column"] = 1 });
        await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["app"] = "ide", ["text"] = text });
    }

    /// <summary>The next Passenger on the same state lists a file's text never saved among its versions, and says so over the
    /// file, offering it back.</summary>
    private async Task FoundAgainAsync(string file, string typed)
    {
        Process next = StartPassenger(["--mcp", Folder], languageServer: false);
        await using McpClient client = await Connect(next, ["--mcp", Folder]);
        await Call(client, McpTools.IdeOpen, new() { ["path"] = file, ["line"] = 1, ["column"] = 1 });
        JsonElement[] rows = [.. (await Call(client, McpTools.HistoryList, new() { ["path"] = file })).GetProperty("rows").EnumerateArray()];
        Assert.True(rows.Length > 0, $"The next start lists nothing of what was typed in {file} as the last one ended");
        JsonElement kept = await Call(client, McpTools.HistoryList, new() { ["path"] = file, ["set"] = rows[0].GetProperty("set").GetInt64() });
        Assert.Equal(typed, kept.GetProperty("text").GetString());
        await Call(client, McpTools.UiElement, new() { ["app"] = "ide", ["control"] = "#PutUnsavedBackLink" });
    }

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
        await Call(client, McpTools.IdeOpen, new() { ["path"] = "Plan.txt", ["line"] = 1, ["column"] = 1 });
        await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["app"] = "ide", ["text"] = "typed " });
        string plan = Path.Combine(Folder, "Plan.txt");
        Assert.Equal("plan\n", File.ReadAllText(plan));

        await EndsAsync(passenger, null);
        Assert.True(File.ReadAllText(plan) == "typed plan\n", $"What was typed the moment before the system ended Passenger is lost: Plan.txt holds \"{File.ReadAllText(plan)}\"");
    }

    /// <summary>With its agent gone, its input closed, Passenger saves what was typed, writes its history and ends by itself,
    /// waiting for nothing its window's loop, over by then, would have to end.</summary>
    private async Task An_agent_that_goes_with_text_typed_and_not_saved()
    {
        Write("Left.txt", "left\n");
        Process passenger = StartPassenger(["--mcp", Folder], languageServer: false);
        await using (McpClient client = await Connect(passenger, ["--mcp", Folder]))
        {
            await TypeAsync(client, "Left.txt", "typed ");
        }
        passenger.StandardInput.Close();
        await Until(() => !DotnetProcesses.Runs(passenger), "the Passenger whose agent has gone to end");
        Assert.True(passenger.ExitCode == 0, $"The Passenger whose agent has gone went with {ExitCodes.Said(passenger.ExitCode)}, not by itself");
        Assert.Equal("typed left\n", File.ReadAllText(Path.Combine(Folder, "Left.txt")));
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
