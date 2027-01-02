using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>Agents that share one connection to Passenger, each in a Git worktree of its own: a call that names a place in
/// another worktree of the open folder's repository is answered about that worktree, by a Passenger of its own with no
/// window, or by the person's window there; a place in none is refused as any outside the folder is.</summary>
public sealed class McpWorktreesTests : McpRig
{
    private const string Helper = "static class Helper\n{\n    public static int Twice(int value) => value * 2;\n}\n";

    private readonly string main;

    /// <summary>A worktree inside the repository's folder, as Claude Code makes its helpers', and one beside it.</summary>
    private readonly string inside;
    private readonly string beside;

    public McpWorktreesTests()
    {
        main = PathNames.Canonical(TestFolders.Create("mcp-worktrees-"));
        DeleteAtEnd(main);
        beside = PathNames.Canonical(TestFolders.Create("mcp-beside-"));
        DeleteAtEnd(beside);
        beside = Path.Combine(beside, "b");
        inside = Path.Combine(main, ".wt", "a");
    }

    /// <summary>The repository and its two worktrees, a solution and another of the same project at the top of each and a folder
    /// in it, each with an edit of its own no commit holds: Helper.Twice is on line 3 of main, called once; line 4 inside,
    /// called twice; and Helper.Thrice in place of it beside.</summary>
    private async Task MadeAsync()
    {
        File.WriteAllText(Path.Combine(main, "Sum.csproj"), TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
        File.WriteAllText(Path.Combine(main, ".gitignore"), "bin/\nobj/\n.wt/\n");
        File.WriteAllText(Path.Combine(main, "Directory.Build.props"), "<Project />\n");
        File.WriteAllText(Path.Combine(main, "Program.cs"), "Console.WriteLine(Helper.Twice(1));\n");
        File.WriteAllText(Path.Combine(main, "Helper.cs"), Helper);
        File.WriteAllText(Path.Combine(main, "Sum.slnx"), "<Solution>\n  <Project Path=\"Sum.csproj\" />\n</Solution>\n");
        File.WriteAllText(Path.Combine(main, "Two.slnx"), "<Solution>\n  <Project Path=\"Sum.csproj\" />\n</Solution>\n");
        Directory.CreateDirectory(Path.Combine(main, "sub"));
        File.WriteAllText(Path.Combine(main, "sub", "Notes.txt"), "a needle below\n");
        File.WriteAllText(Path.Combine(main, "Notes.txt"), "a needle above\n");
        await TestGit.InitAsync(main);
        await TestGit.RunAsync(main, "worktree", "add", "-q", "-b", "a", inside);
        await TestGit.RunAsync(main, "worktree", "add", "-q", "-b", "b", beside);
        File.WriteAllText(Path.Combine(inside, "Helper.cs"), "// The first agent's.\n" + Helper);
        File.WriteAllText(Path.Combine(inside, "Program.cs"), "Console.WriteLine(Helper.Twice(1));\nConsole.WriteLine(Helper.Twice(2));\n");
        File.WriteAllText(Path.Combine(beside, "Helper.cs"), Helper.Replace("Twice", "Thrice", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(beside, "Program.cs"), "Console.WriteLine(Helper.Thrice(1));\n");
    }

    /// <summary>Two agents on one connection to an agent's own Passenger, asking at once, each about the code in its own
    /// worktree: each is answered about its own, its paths in full, and a change one makes is made there alone; a call that
    /// names no place is the open folder's, as before.</summary>
    [Fact]
    public async Task Two_agents_on_one_connection_each_in_its_own_worktree_are_answered_about_their_own_code()
    {
        await MadeAsync();
        await using McpClient client = await Start(["--mcp", Path.Combine(main, "Sum.slnx")]);
        Assert.Single((await Result(client, McpTools.IdeWorkspace)).Content);

        Task<JsonElement> first = Call(client, McpTools.CodeUsages, new() { ["path"] = Path.Combine(inside, "Helper.cs"), ["line"] = 4, ["column"] = 23 });
        Task<JsonElement> second = Call(client, McpTools.CodeUsages, new() { ["symbol"] = "Helper.Thrice", ["within"] = beside });
        AssertFiles(await first, (Path.Combine(inside, "Helper.cs"), 1), (Path.Combine(inside, "Program.cs"), 2));
        AssertFiles(await second, (Path.Combine(beside, "Helper.cs"), 1), (Path.Combine(beside, "Program.cs"), 1));
        AssertFiles(await Call(client, McpTools.CodeUsages, new() { ["symbol"] = "Helper.Twice" }), ("Helper.cs", 1), ("Program.cs", 1));
        // A build that passes here is not a worktree's, and says so to the agents working in theirs.
        CallToolResult built = await Result(client, McpTools.ProjectBuild);
        Assert.True(built.Content.Count == 2 && Text(built).Contains(main, StringComparison.Ordinal), $"A build does not say which folder it was of, though agents work in worktrees: {Text(built)}");

        JsonElement found = Assert.Single((await Call(client, McpTools.CodeFindSymbol, new() { ["query"] = "Thrice", ["within"] = beside })).EnumerateArray());
        Assert.Equal(Path.Combine(beside, "Helper.cs"), found.GetProperty("path").GetString());
        CallToolResult none = await Result(client, McpTools.CodeDefinition, new() { ["symbol"] = "Helper.Thrice", ["within"] = inside });
        Assert.True(none.IsError, $"A symbol only another worktree declares was found where it is not: {Text(none)}");
        Assert.Equal(inside, (await Call(client, McpTools.IdeWorkspace, new() { ["within"] = inside })).GetProperty("folder").GetString());
        File.WriteAllText(Path.Combine(inside, "Broken.cs"), "class Broken : Missing;\n");
        Assert.Contains((await Call(client, McpTools.CodeProblems, new() { ["path"] = inside })).GetProperty("solution").EnumerateArray(),
            problem => problem.GetProperty("path").GetString() == Path.Combine(inside, "Broken.cs") && problem.GetProperty("code").GetString() == "CS0246");
        File.Delete(Path.Combine(inside, "Broken.cs"));

        await Call(client, McpTools.CodeRename, new() { ["path"] = Path.Combine(inside, "Helper.cs"), ["line"] = 4, ["column"] = 23, ["newName"] = "Double" });
        Assert.Equal(["Double", "Twice", "Thrice"], ((string[])[inside, main, beside]).Select(tree => File.ReadAllText(Path.Combine(tree, "Helper.cs")).Split("static int ")[1].Split('(')[0]));
        Assert.Contains("Helper.Double(2)", File.ReadAllText(Path.Combine(inside, "Program.cs")), StringComparison.Ordinal);

        // Straight after a call, as an agent's helper ends and its worktree goes with it.
        int[] running = Started(LastPassenger());
        Assert.Equal(2, running.Length);
        await Call(client, McpTools.CodeProblems, new() { ["path"] = Path.Combine(beside, "Program.cs") });
        await TestGit.RunAsync(main, "worktree", "remove", "--force", beside);
        Assert.False(Path.Exists(beside), $"The worktree removed straight after a call about it left {string.Join(", ", Left(beside))}");
        await Until(() => Started(LastPassenger()).Length == 1, "the Passenger on the worktree removed to end");
        await Refused(client, new() { ["path"] = Path.Combine(beside, "Program.cs") }, Refusals.OutOfReach(Path.Combine(beside, "Program.cs"), main, changes: false).English);
        await client.DisposeAsync();
        await Until(() => running.All(id => !Processes.IsRunning(id)), "the other worktree's Passenger to end with its agent's");
    }

    /// <summary>Only a worktree git lists for the repository, whose own files lead back to it, is answered about: a folder that
    /// says it is one, and another repository the first one's files name, are refused as any folder outside is; and a call
    /// marked as sent to a worktree, which only Passenger marks, is refused where it is not this one, or names another's.
    /// Two worktrees in one call are refused, and one no call names goes unused.</summary>
    [Fact]
    public async Task A_place_in_no_worktree_of_the_repository_is_refused_and_a_forged_mark_is_answered_by_nothing()
    {
        await MadeAsync();
        string saysSo = PathNames.Canonical(Plain("mcp-says-so-"));
        File.WriteAllText(Path.Combine(saysSo, ".git"), $"gitdir: {Path.Combine(main, ".git", "worktrees", "a")}\n");
        string other = PathNames.Canonical(Plain("mcp-other-"));
        await TestGit.InitAsync(other);
        string planted = Path.Combine(main, ".git", "worktrees", "planted");
        Directory.CreateDirectory(planted);
        File.WriteAllText(Path.Combine(planted, "gitdir"), Path.Combine(other, ".git") + "\n");
        File.WriteAllText(Path.Combine(planted, "HEAD"), "ref: refs/heads/main\n");
        File.WriteAllText(Path.Combine(planted, "commondir"), "../..\n");
        TimeSpan idle = TimeSpan.FromSeconds(8);
        await using McpClient client = await Start(["--mcp", main], environment: new() { [WorktreeRoom.IdleVariable] = $"{idle.TotalMilliseconds}" }, languageServer: false);

        foreach (string outside in (string[])[saysSo, other])
        {
            await Refused(client, new() { ["path"] = Path.Combine(outside, "Notes.txt") }, Refusals.OutOfReach(Path.Combine(outside, "Notes.txt"), main, changes: false).English);
        }
        Assert.Empty(Started(LastPassenger()));

        string inA = Path.Combine(inside, "Helper.cs");
        foreach ((JsonNode mark, string path) in ((JsonNode, string)[])[(main, inA), (inside, inA), (inside, "Helper.cs"), (new JsonObject { ["worktree"] = main }, "Helper.cs")])
        {
            CallToolResult forged = await client.SendRequestAsync<CallToolRequestParams, CallToolResult>(RequestMethods.ToolsCall, new CallToolRequestParams
            {
                Name = McpTools.CodeRead,
                Arguments = new Dictionary<string, JsonElement> { ["path"] = JsonSerializer.SerializeToElement(path) },
                Meta = new JsonObject { [Elsewhere.Key] = mark },
            }, cancellationToken: Cancel);
            Assert.True(forged.IsError == true && !Text(forged).Contains("static class", StringComparison.Ordinal), $"A call marked {mark.ToJsonString()} for {path} was answered: {Text(forged)}");
        }
        Assert.Empty(Started(LastPassenger()));

        CallToolResult both = await Result(client, McpTools.CodeUsages, new() { ["path"] = inA, ["line"] = 4, ["column"] = 23, ["within"] = beside });
        Assert.True(both.IsError == true && Text(both).Contains(inA, StringComparison.Ordinal) && Text(both).Contains(beside, StringComparison.Ordinal), $"A call about two worktrees was answered: {Text(both)}");

        // Refused by the tool in the worktree, so a Passenger there answered.
        Task<JsonElement> asked = Call(client, McpTools.CodeRead, new() { ["path"] = inA });
        int used = 0;
        await Until(() => Started(LastPassenger()) is [int one] && (used = one) > 0, "a Passenger on the worktree asked about to start");
        Assert.Contains("The first agent's", (await asked).GetString(), StringComparison.Ordinal);
        long answered = Stopwatch.GetTimestamp();
        await Until(() => !Processes.IsRunning(used), "the Passenger on a worktree nobody asks about to end");
        Assert.True(Stopwatch.GetElapsedTime(answered) > idle - TimeSpan.FromSeconds(1), $"The Passenger on a worktree ended {Stopwatch.GetElapsedTime(answered).TotalSeconds:0.0} s after it answered, not after {idle.TotalSeconds} s unasked");
        Assert.Contains("The first agent's", (await Call(client, McpTools.CodeRead, new() { ["path"] = inA })).GetString(), StringComparison.Ordinal);
    }

    /// <summary>What answers about a worktree trusts its top alone, whatever is asked of it: another repository opened there is
    /// not trusted, so none of its code runs, and started on a folder outside its worktree it opens nothing. Of the settings
    /// its repository sets it leaves solution-wide analysis off, which would cost the machine most of what it takes.</summary>
    [Fact]
    public async Task A_Passenger_that_answers_about_a_worktree_trusts_it_alone_and_opens_nothing_outside_it()
    {
        await MadeAsync();
        string other = await StrangerAsync();
        TestFolders.Write(inside, ".passenger/settings.json", "{ \"version\": 1, \"reformatOnSave\": true, \"solutionWideAnalysis\": true }\n");
        await using McpClient client = await Start(["--mcp", inside], environment: new() { [McpProxy.WorktreeVariable] = inside }, languageServer: false);
        await Until(async () => await SettingAsync("reformatOnSave"), "the repository's settings to be in force");
        Assert.False(await SettingAsync("solutionWideAnalysis"), "The repository turned solution-wide analysis on in a Passenger that answers about a worktree");

        Assert.Equal("trusted", (await Call(client, McpTools.IdeWorkspace)).GetProperty("trust").GetString());
        Assert.Equal(Refusals.Untrusted.English, (await Call(client, McpTools.IdeOpen, new() { ["path"] = other })).GetProperty("trust").GetString());
        CallToolResult built = await Result(client, McpTools.ProjectBuild);
        Assert.True(built.IsError == true && Text(built) == Refusals.Untrusted.English, $"A build in a folder the Passenger was not started to trust answered: {Text(built)}");

        Process outside = StartPassenger(["--mcp", other], environment: new() { [McpProxy.WorktreeVariable] = inside }, languageServer: false);
        await Until(() => !DotnetProcesses.Runs(outside), "a Passenger started outside its worktree to end");
        Assert.Equal(2, outside.ExitCode);

        async Task<bool> SettingAsync(string name) => (await Call(client, McpTools.IdeFind, new() { ["what"] = "settings" })).GetProperty("settings").EnumerateArray()
            .Single(s => s.GetProperty("name").GetString() == name).GetProperty("value").GetBoolean();
    }

    /// <summary>Whose code answers is looked at as each call comes, not as git last listed it: another repository put where a
    /// worktree was is not answered about, nor one whose solution is a link out of it, nor one whose branch lacks the folder
    /// open here; while git can't list the worktrees a place in one is refused, never answered from the main checkout; and
    /// the worktree's Passenger follows the solution open here, and says what of the worktree it leaves out.</summary>
    [Fact]
    public async Task A_worktree_is_answered_about_only_as_it_is_when_asked_about()
    {
        await MadeAsync();
        string other = await StrangerAsync();
        string inA = Path.Combine(inside, "Helper.cs");
        McpClient client = await Start(["--mcp", Path.Combine(main, "Sum.slnx")], languageServer: false);
        Process agents = LastPassenger();
        await using (client)
        {
            Assert.Equal("Sum.slnx", Path.GetFileName((await Call(client, McpTools.IdeWorkspace, new() { ["within"] = inside })).GetProperty("solution").GetString()));
            await Call(client, McpTools.IdeOpen, new() { ["path"] = Path.Combine(main, "Two.slnx") });
            Assert.Equal("Two.slnx", Path.GetFileName((await Call(client, McpTools.IdeWorkspace, new() { ["within"] = inside })).GetProperty("solution").GetString()));

            // Git has listed the worktrees by now, and nothing it keeps of them changes here.
            Directory.Move(beside, beside + "-moved");
            Directory.Move(other, beside);
            Unanswered(await Result(client, McpTools.CodeRead, new() { ["path"] = Path.Combine(beside, "Helper.cs") }), "another repository in a worktree's place");
            Directory.Move(beside, other);
            Directory.Move(beside + "-moved", beside);
            Assert.Single(Started(agents));

            // Removed and made again under its name in a moment, on another branch: another Passenger answers about it.
            await Call(client, McpTools.CodeRead, new() { ["path"] = Path.Combine(beside, "Helper.cs") });
            int[] before = Started(agents);
            await TestGit.RunAsync(main, "worktree", "remove", "--force", beside);
            await TestGit.RunAsync(main, "worktree", "add", "-q", "-b", "again", beside);
            await Call(client, McpTools.CodeRead, new() { ["path"] = Path.Combine(beside, "Helper.cs") });
            int[] after = Started(agents);
            Assert.True(before.Length == 2 && after.Length == 2 && before.Intersect(after).Count() == 1,
                $"A worktree removed and made again under its name is answered about by the Passenger that read the one before: {string.Join(", ", before)}, then {string.Join(", ", after)}");

            string config = Path.Combine(main, ".git", "config");
            string kept = File.ReadAllText(config);
            await TestGit.RunAsync(main, "worktree", "add", "-q", "-b", "c", beside + "-c");
            File.WriteAllText(config, kept + "[broken\n");
            Unanswered(await Result(client, McpTools.CodeRead, new() { ["path"] = inA }), "a worktree inside the open folder, while git can't list any");
            File.WriteAllText(config, kept);
            Assert.Contains("The first agent's", (await Call(client, McpTools.CodeRead, new() { ["path"] = inA })).GetString(), StringComparison.Ordinal);

            if (!OperatingSystem.IsWindows())
            {
                int[] standing = Started(agents);
                File.Delete(Path.Combine(beside, "Two.slnx"));
                File.CreateSymbolicLink(Path.Combine(beside, "Two.slnx"), Path.Combine(other, "Sum.slnx"));
                Unanswered(await Result(client, McpTools.CodeRead, new() { ["path"] = Path.Combine(beside, "Helper.cs") }), "a worktree whose solution is a link out of it");
                Assert.Equal(standing, Started(agents));
            }
        }

        Directory.Delete(Path.Combine(beside, "sub"), recursive: true);
        await using McpClient below = await Start(["--mcp", Path.Combine(main, "sub")], languageServer: false);
        // Nothing the folder open holds is found, so only what is said of the rest of the worktree names that folder.
        CallToolResult found = await Result(below, McpTools.CodeFindText, new() { ["text"] = "above", ["directory"] = inside });
        Assert.True(found.IsError != true && !Text(found).Contains("Notes.txt", StringComparison.Ordinal) && Text(found).Contains(Path.Combine(inside, "sub"), StringComparison.Ordinal),
            $"The folder open alone was looked in, and the answer does not say so: {Text(found)}");
        CallToolResult unread = await Result(below, McpTools.CodeRead, new() { ["path"] = inside });
        Assert.True(unread is { IsError: true, Content: [_, TextContentBlock { Text: string said }] } && said.Contains(Path.Combine(inside, "sub"), StringComparison.Ordinal), $"An error about the folder open alone does not say so: {Text(unread)}");
        Unanswered(await Result(below, McpTools.CodeFindText, new() { ["text"] = "needle", ["directory"] = beside }), "a worktree whose branch lacks the folder open here");
    }

    /// <summary>Beside a person, once they let the agent in: a worktree is answered about by a Passenger with no window, their
    /// own windows and tabs as they were; a call they would be asked about is refused, saying to open the worktree; their
    /// window on a worktree answers for it, with what they have not saved; one whose repository they stopped trusting is
    /// refused, what answered for it ended; and as they end the agent's access, or say no, nothing works on for it.</summary>
    [AvaloniaFact]
    public void Beside_a_person_a_worktree_is_answered_about_unseen_only_while_the_agent_is_let_in_and_the_repository_trusted()
    {
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            await MadeAsync();
            return true;
        }), "the repository and its worktrees made", TimeSpan.FromMinutes(5));
        MainWindow window = Ui.OpenFolder(main, languageServer: false);
        window.OpenFile(Path.Combine(main, "Program.cs"));
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", main], environment: new() { [McpHost.LanguageServerVariable] = "off" })), "the agent attaching");
        Process relay = LastPassenger();
        string inA = Path.Combine(inside, "Helper.cs");
        string inB = Path.Combine(beside, "Helper.cs");
        MainWindow? theirs = null;
        try
        {
            Task<CallToolResult> denied = Waiting.Apart(() => Result(client, McpTools.CodeRead, new() { ["path"] = inA }));
            Press(Admission(window, "the window to ask whether the agent may work there"), McpWords.DontAllow.English);
            Assert.True(Await(denied, "the call the person did not allow").IsError, "An agent the person did not let in was answered about a worktree");
            Assert.Empty(Started(relay));

            window.ApplySettings(window.Settings with { McpServer = true });
            object?[] tabs = [.. window.EditorArea.Documents];
            Assert.Contains("The first agent's", Unasked(window, client, McpTools.CodeRead, new() { ["path"] = inA }).GetString(), StringComparison.Ordinal);
            Assert.Contains(inA, Unasked(window, client, McpTools.CodeFindText, new() { ["text"] = "agent's", ["directory"] = inside }).GetRawText().Replace(@"\\", @"\", StringComparison.Ordinal), StringComparison.Ordinal);
            int answering = Assert.Single(Started(relay));
            Assert.Single(PassengerApp.Windows);
            Assert.Equal(tabs, window.EditorArea.Documents);

            CallToolResult edit = UnaskedResult(window, client, McpTools.CodeEdit, new() { ["path"] = inA, ["oldText"] = "value * 2", ["newText"] = "value + value" });
            Unanswered(edit, "an edit nobody could be asked about");
            Assert.DoesNotContain("value + value", File.ReadAllText(inA), StringComparison.Ordinal);

            // The person's no for one worktree stands, though they trust its repository.
            using (WorkspaceTrust.Ask(beside))
            {
                // Said of a folder in it, the question naming the worktree, as opening its solution there would.
                MainWindow declined = Ui.OpenFolder(Path.Combine(beside, "sub"), languageServer: false);
                WaitFor(() => declined.AskingTrust is { IsVisible: true }, "the question whether to trust the worktree");
                Assert.Equal(beside, declined.AskingTrust!.Trusting);
                Ui.ClickButton(declined.AskingTrust!, WindowWords.OpenWithoutTrusting.English);
                declined.Close();
                Ui.Settle();
                Unanswered(UnaskedResult(window, client, McpTools.CodeRead, new() { ["path"] = inB }), "a worktree the person said not to trust");
                window.OpenWorktree(beside, newWindow: true);
                Ui.Settle();
                MainWindow opened = PassengerApp.Windows.Single(each => each != window);
                Assert.False(opened.Session.Trusted, "Open Worktree… trusted a worktree the person said not to trust");
                opened.Close();
                Ui.Settle();
                Unanswered(UnaskedResult(window, client, McpTools.CodeRead, new() { ["path"] = inB }), "a worktree the person said not to trust, opened since as a worktree");
                WorkspaceTrust.Forget(beside);
            }
            // Started with --no-mcp, a window is a process of its own, which its folder's worktree is kept from agents by all the same.
            Process shut = StartPassenger(["--no-mcp", Path.Combine(beside, "sub")], environment: new() { [McpProxy.StartVariable] = "headless", [StateStore.Variable] = TestRun.Settings });
            WaitFor(() => Directory.GetFiles(McpHost.SocketFolder, $"{shut.Id}-*").Any(file => Ui.Shared(file) == Path.Combine(beside, "sub")), "the window that lets no agent in to say its folder");
            Unanswered(UnaskedResult(window, client, McpTools.CodeRead, new() { ["path"] = inB }), "a worktree whose window lets no agent in");
            ChildProcesses.CloseInput(shut);
            WaitFor(() => !Processes.IsRunning(shut.Id), "the window that lets no agent in to end");
            using (new SilentWindow(beside))
            {
                Unanswered(UnaskedResult(window, client, McpTools.CodeRead, new() { ["path"] = inB }), "a worktree whose window did not finish connecting");
            }
            Assert.Equal([answering], Started(relay));

            theirs = Ui.OpenFolder(beside, languageServer: false);
            theirs.ApplySettings(theirs.Settings with { McpServer = true });
            theirs.OpenFile(inB);
            Ui.Settle();
            Typing.Replace(theirs, "value * 2", "value * 2 * 1");
            Assert.Contains("value * 2 * 1", Unasked(theirs, client, McpTools.CodeRead, new() { ["path"] = inB }).GetString(), StringComparison.Ordinal);
            Assert.Equal([answering], Started(relay));

            using (WorkspaceTrust.Ask(main))
            {
                WaitFor(() => !Processes.IsRunning(answering), "what answered for a worktree to end once its repository was trusted no longer");
                CallToolResult untrusted = UnaskedResult(window, client, McpTools.CodeRead, new() { ["path"] = inA });
                Assert.True(untrusted.IsError, $"A worktree of a repository not trusted was answered about: {Text(untrusted)}");
                Assert.Empty(Started(relay));
            }

            // Taken back while what answers starts: the call it was started for is refused, and it ends.
            Task<CallToolResult> waiting = Waiting.Apart(() => Result(client, McpTools.CodeRead, new() { ["path"] = inA }));
            WaitFor(() => Claims().Length > 0 || waiting.IsCompleted, "what answers for a worktree to start");
            using (WorkspaceTrust.Ask(main))
            {
                Unanswered(Await(waiting, "the call whose trust was taken back as it waited"), "a worktree whose trust was taken back as the call waited");
                WaitFor(() => Claims().Length == 0 && Started(relay).Length == 0, "what was starting to end");
            }

            // Taken back while a call waits for the one before to end, which hears nothing and so is killed after 2 s: none starts for it.
            Unasked(window, client, McpTools.CodeRead, new() { ["path"] = inA });
            OwnProcess.Of(Assert.Single(Started(relay))).Suspend("what answers for a worktree");
            using (WorkspaceTrust.Ask(main))
            {
                Ui.Hold(TimeSpan.FromSeconds(0.3), "the relay hears that the trust was taken back");
            }
            Task<CallToolResult> behind = Waiting.Apart(() => Result(client, McpTools.CodeRead, new() { ["path"] = inA }));
            Ui.Hold(TimeSpan.FromSeconds(0.7), "the call is let go to the worktree and waits for the one before to end");
            using (WorkspaceTrust.Ask(main))
            {
                Unanswered(Await(behind, "the call whose trust was taken back as another ended"), "a worktree whose trust was taken back as the call waited for another to end");
                WaitFor(() => Claims().Length == 0 && Started(relay).Length == 0, "the one before to end, and none to start");
            }

            Assert.Contains("The first agent's", Unasked(window, client, McpTools.CodeRead, new() { ["path"] = inA }).GetString(), StringComparison.Ordinal);
            int again = Assert.Single(Started(relay));
            window.ApplySettings(window.Settings with { McpServer = false });
            WaitFor(() => !Processes.IsRunning(again), "what answered for a worktree to end as the person ended the agent's access");
        }
        finally
        {
            Gone(client);
            theirs?.Close();
            window.Close();
        }
    }

    /// <summary>A worktree the person removes in Passenger goes whole though an agent asks about it: what answers about it ends
    /// first, and its folder goes to the Trash, on Windows too, where one something works in stays.</summary>
    [AvaloniaFact]
    public void A_worktree_the_person_removes_goes_with_what_answers_about_it()
    {
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            await MadeAsync();
            return true;
        }), "the repository and its worktrees made", TimeSpan.FromMinutes(5));
        string trash = Plain("mcp-trash-");
        MainWindow window = AgentsWindow(main, languageServer: false);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", main])), "the agent attaching");
        try
        {
            AssertFiles(Unasked(window, client, McpTools.CodeUsages, new() { ["symbol"] = "Helper.Thrice", ["within"] = beside }), (Path.Combine(beside, "Helper.cs"), 1), (Path.Combine(beside, "Program.cs"), 1));
            int answering = Assert.Single(Started(LastPassenger()));
            WorktreeInfo made = Await(window.Vcs.WorktreesAsync(), "the worktrees").Single(w => PathNames.Same(PathNames.Canonical(w.Folder), beside));

            // Another program given the id one had: it is named by a claim's file, but began at another time.
            Process stranger = StartPassenger(["--headless"]);
            string claim = Path.Combine(McpHost.SocketFolder, $"{ProcessId}-stranger.worktree");
            File.WriteAllText(claim, $"1\n{stranger.Id}\n{stranger.StartTime.ToUniversalTime().AddMinutes(-1).Ticks}\n0\n{beside}");

            Trash.Folder = trash;
            window.Confirm = (_, _, _) => Task.FromResult(true);
            Assert.True(Await(window.RemoveWorktreeAsync(made), "the worktree's removal"), "The worktree was not removed");
            Assert.False(Path.Exists(beside), $"The worktree removed left {string.Join(", ", Left(beside))}: {window.Status}");
            Assert.False(Processes.IsRunning(answering), "What answered about the worktree removed runs on");
            Assert.True(Processes.IsRunning(stranger.Id), "Removing a worktree ended a program that took the id of one that answered about it");
            File.Delete(claim);
            Unanswered(UnaskedResult(window, client, McpTools.CodeRead, new() { ["path"] = Path.Combine(beside, "Helper.cs") }), "a worktree removed");
        }
        finally
        {
            Trash.Folder = null;
            Gone(client);
            window.Close();
        }
    }

    /// <summary>As many answer at once on the machine as it has room for, whichever agents' they are: another agent's first
    /// call is refused while each is in use, naming no folder of theirs, and once they rest the one at rest longest makes room,
    /// one alone though two calls come at once for the same worktree, both answered.</summary>
    [Fact]
    public async Task Another_agents_call_is_refused_while_each_is_in_use_and_takes_the_room_of_the_one_at_rest_longest()
    {
        await MadeAsync();
        int most = WorktreeRoom.Most(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);
        string[] trees = [inside, beside, .. Enumerable.Range(2, most - 1).Select(i => $"{beside}-{i}")];
        foreach (string tree in trees.Skip(2))
        {
            await TestGit.RunAsync(main, "worktree", "add", "-q", "-b", Path.GetFileName(tree), tree);
        }
        string Helper(string tree) => Path.Combine(tree, "Helper.cs");
        Dictionary<string, string?> soon = new() { [WorktreeRoom.RestingVariable] = "1" };
        string another = trees[most];

        await using (McpClient busy = await Start(["--mcp", main], languageServer: false))
        {
            Process its = LastPassenger();
            foreach (string tree in trees.Take(most))
            {
                await Call(busy, McpTools.CodeRead, new() { ["path"] = Helper(tree) });
            }
            int[] running = Started(its);
            await Until(() => Claimed().Count(each => each.Rests) == most, "each to be said at rest");
            await using McpClient waiting = await Start(["--mcp", main], environment: soon, languageServer: false);
            CallToolResult refused = await Result(waiting, McpTools.CodeRead, new() { ["path"] = Helper(another) });
            Unanswered(refused, "a worktree there is no room for");
            Assert.DoesNotContain(trees.Take(most), tree => Text(refused).Contains(tree, StringComparison.Ordinal));
            Assert.Equal(running.Order(), Started(its).Order());
        }

        await using McpClient first = await Start(["--mcp", main], environment: soon, languageServer: false);
        Process agent = LastPassenger();
        foreach (string tree in trees.Take(most))
        {
            await Call(first, McpTools.CodeRead, new() { ["path"] = Helper(tree) });
        }
        int[] rested = Started(agent);
        await Until(() => Claimed().Count(each => each.Rests) == most, "each to rest");
        await using McpClient second = await Start(["--mcp", main], environment: soon, languageServer: false);
        Process other = LastPassenger();
        CallToolResult[] both = await Task.WhenAll(Result(second, McpTools.CodeRead, new() { ["path"] = Helper(another) }), Result(second, McpTools.CodeRead, new() { ["path"] = Path.Combine(another, "Program.cs") }));
        Assert.True(both.All(answer => answer.IsError != true), $"Two first calls at once about one worktree were not both answered: {string.Join(" | ", both.Select(Text))}");
        Assert.Single(Started(other));
        int[] left = Started(agent);
        Assert.True(left.Length == most - 1 && left.All(rested.Contains), $"{rested.Length - left.Length} made room for one");
        Assert.DoesNotContain(Claimed(), each => each.Worktree == trees[0]);
    }

    /// <summary>A repository of someone else's, with a solution, a project and a Helper.cs of its own; its folder.</summary>
    private async Task<string> StrangerAsync()
    {
        string other = PathNames.Canonical(Plain("mcp-stranger-"));
        File.WriteAllText(Path.Combine(other, "Sum.csproj"), TestProjects.Console(string.Empty));
        File.WriteAllText(Path.Combine(other, "Sum.slnx"), "<Solution>\n  <Project Path=\"Sum.csproj\" />\n</Solution>\n");
        File.WriteAllText(Path.Combine(other, "Helper.cs"), "static class Stranger;\n");
        await TestGit.InitAsync(other);
        return other;
    }

    /// <summary>The Passengers claimed to answer about worktrees now, in the run's sockets' folder.</summary>
    private static string[] Claims() => ClaimsIn(McpHost.SocketFolder);

    private static string[] ClaimsIn(string sockets) => Directory.Exists(sockets) ? Directory.GetFiles(sockets, "*.worktree") : [];

    /// <summary>The worktrees claimed in the folder the agents' own Passengers of this test share, each with whether it says it
    /// is at rest: a claim's fourth line is since when it has gone with no call, 0 while one is under way, its fifth the worktree.</summary>
    private (string Worktree, bool Rests)[] Claimed() =>
        [.. ClaimsIn(SocketFolders.For(OwnState)).Select(claim => Ui.Shared(claim).Split('\n')).Where(said => said.Length == 5).Select(said => (said[4], said[3] != "0"))];

    /// <summary>A call answered with no code: refused, whose words never carry any.</summary>
    private static void Unanswered(CallToolResult answer, string what) =>
        Assert.True(answer.IsError == true && !Text(answer).Contains("static class", StringComparison.Ordinal), $"{what} was answered: {Text(answer)}");

    private static void AssertFiles(JsonElement usages, params (string Path, int Places)[] files) =>
        Assert.Equal(files, usages.GetProperty("files").EnumerateArray().Select(file => (file.GetProperty("path").GetString()!, file.GetProperty("places").GetArrayLength())).Order());

    private async Task Refused(McpClient client, Dictionary<string, object?> arguments, string why)
    {
        CallToolResult refused = await Result(client, McpTools.CodeRead, arguments);
        Assert.True(refused.IsError == true && Text(refused) == why, $"A place in no worktree of the repository was to be refused as one outside the folder is; it was answered: {Text(refused)}");
    }

    private static string[] Left(string folder) => Directory.Exists(folder) ? Directory.GetFileSystemEntries(folder, "*", SearchOption.AllDirectories) : [];

    /// <summary>A window's socket and folder file, as a person's on a worktree has them, that lets go of whoever connects
    /// before a word is said.</summary>
    private sealed class SilentWindow : IDisposable
    {
        private readonly string path = Path.Combine(McpHost.SocketFolder, $"{ProcessId}-silent.sock");
        private readonly Socket listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

        public SilentWindow(string folder)
        {
            listener.Bind(new UnixDomainSocketEndPoint(path));
            listener.Listen(1);
            File.WriteAllText(Path.ChangeExtension(path, ".folder"), folder);
            IdeErrors.Observe(Waiting.Apart(async () =>
            {
                while (true)
                {
                    try
                    {
                        (await listener.AcceptAsync()).Dispose();
                    }
                    catch (Exception closed) when (closed is SocketException or ObjectDisposedException)
                    {
                        return true;
                    }
                }
            }));
        }

        public void Dispose()
        {
            listener.Dispose();
            File.Delete(path);
            File.Delete(Path.ChangeExtension(path, ".folder"));
        }
    }
}
