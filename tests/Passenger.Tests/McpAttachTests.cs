using System.Diagnostics;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>An agent set up with <c>--mcp-attach</c> before any Passenger runs: its session has the tools from the start,
/// its first call has Passenger open its folder (headless here, or a window of the running Passenger's), the window asks
/// the person before the agent works there, and a window closed is found again at the next call. A window on another
/// folder is never joined, and on a person's window an agent's open of another folder is theirs to allow; an agent let in
/// on one folder is asked again once the person opens another there, and Settings keep a folder let in always from
/// another window meanwhile. What is held to a time is <see cref="McpAttachTimingTests"/>'.</summary>
[AboutMacOS]
public sealed class McpAttachTests : McpRig, IClassFixture<RestoredFolders>
{
    /// <summary>The fixture each step of a flow takes for an instance of its own.</summary>
    private readonly RestoredFolders restored;

    public McpAttachTests(RestoredFolders folders)
        : base(folders) => restored = folders;

    [Gate]
    [Fact]
    public async Task An_agent_set_up_before_Passenger_runs_has_the_tools_and_its_first_call_starts_Passenger_on_its_folder_which_asks()
    {
        // The agent's own state, where no window of this run's listens, its path longer than a socket's 104 bytes.
        string root = TestFolders.Create("mcp-state-");
        DeleteAtEnd(root);
        string state = Path.Combine(root, new string('s', 60), new string('t', 60));
        string notes = Plain("mcp-start-");
        Process proxy = StartPassenger(["--mcp-attach"], notes, new() { [StateStore.Variable] = state });
        await using McpClient client = await Connect(proxy, ["--mcp-attach"]);

        IList<McpClientTool> tools = await Exchange("Listing the tools", TimeSpan.FromMinutes(1), cancel => client.ListToolsAsync(cancellationToken: cancel).AsTask());
        string[] built = [.. typeof(PassengerTools).GetMethods().Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name).OfType<string>().Order(StringComparer.Ordinal)];
        Assert.Equal(built, tools.Select(t => t.Name).Order(StringComparer.Ordinal));
        Assert.True(client.ServerCapabilities.Resources is null && client.ServerCapabilities.Prompts is null, "The agent's session offers resources or prompts no window has");
        Told(client, attached: true);
        string sockets = McpHost.SocketFolderFor(state);
        DeleteAtEnd(sockets);
        Assert.NotEqual(McpHost.SocketFolder, sockets);
        Assert.True(Started(proxy).Length == 0, $"Listing the tools started a Passenger: {string.Join("; ", Started(proxy).Select(Processes.Describe))}");

        using CancellationTokenSource giveUp = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        Task<CallToolResult> waiting = CallGivingUp(client, McpTools.IdeWorkspace, new(), giveUp.Token);
        string? window = null;
        // The window writes its socket's .folder as it opens, so the read must not fail beside that write.
        await Until(() => (window = Directory.Exists(sockets) ? Directory.GetFiles(sockets, "*.sock").FirstOrDefault(s =>
            Ui.Shared(Path.ChangeExtension(s, ".folder")) == PathNames.Canonical(notes)) : null) is not null,
            "Passenger to start with a window on the agent's folder");
        Assert.Contains(McpHostProcess(window!), Started(proxy));
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(window!) < 104, $"The window's socket is {window!.Length} characters long: {window}");
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(sockets));
        }
        string log = Path.Combine(state, "logs", "passenger.log");
        await Until(() => File.Exists(log) && Ui.Shared(log).Contains($"Agents: Test Agent asks to work in the window on {PathNames.Canonical(notes)}", StringComparison.Ordinal),
            "the started Passenger's window to ask the person to let Test Agent in");
        Assert.False(waiting.IsCompleted, $"The call was answered before the person answered: {waiting.Status}");

        giveUp.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        int started = McpHostProcess(window!);
        await client.DisposeAsync();
        await Until(() => !Processes.IsRunning(started), "the Passenger the agent started to end with its session");
    }

    /// <summary>On Linux an agent's call with no window to join, where its environment gives no display (an agent's client
    /// handing its servers none), is refused at once, saying what Passenger looked for and what gives it a window, and
    /// starts no Passenger: one started there ended on Avalonia's exception unseen, kept as a crash, while the call waited
    /// out its two minutes.</summary>
    [Fact]
    public async Task An_agents_call_with_no_window_to_join_and_no_display_to_open_one_on_is_refused_saying_so_and_starts_no_Passenger()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "a window's display comes from the environment on Linux alone");
        string state = TestFolders.Create("mcp-no-display-");
        DeleteAtEnd(state);
        DeleteAtEnd(McpHost.SocketFolderFor(state));
        string notes = Plain("mcp-no-display-notes-");
        // A person's own agent, whose call starts the app itself, never the run's headless stand-in: with no display, it starts none.
        Process proxy = StartPassenger(["--mcp-attach"], notes,
            new() { [StateStore.Variable] = state, [McpProxy.StartVariable] = null, [NoDisplay.X11] = null, [NoDisplay.Wayland] = null });
        await using McpClient client = await Connect(proxy, ["--mcp-attach"]);

        CallToolResult refused = await Result(client, McpTools.IdeWorkspace);

        string said = Text(refused);
        Assert.True(refused.IsError == true
            && said.Contains($"Passenger was not started on {PathNames.Canonical(notes)}: Passenger has no display to open its window on, as DISPLAY is not set", StringComparison.Ordinal)
            && said.Contains("--mcp FOLDER", StringComparison.Ordinal),
            $"An agent's call with no window to join and no display was to be refused saying DISPLAY is not set and what gives the agent a Passenger; it was answered: {said}");
        Assert.True(Started(proxy).Length == 0, $"The call started a Passenger with no display to open its window on: {string.Join("; ", Started(proxy).Select(Processes.Describe))}");
    }

    /// <summary>An agent's client that asks the system to end its server 20 ms after closing the server's input (OpenCode
    /// 1's end) has it end cleanly: exit code 0, and the headless Passenger it started ended with it and its socket taken
    /// away.</summary>
    [Fact]
    public async Task An_agents_server_the_system_asks_to_end_as_its_input_closes_ends_cleanly_with_the_passenger_it_started()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no SIGTERM for an agent's client to send");
        (Process proxy, _, string sockets, int started) = await CallGivenUpAsync();

        OwnProcess asked = OwnProcess.Of(proxy);
        proxy.StandardInput.Close();
        Waiting.For(TimeSpan.FromMilliseconds(20), "OpenCode 1's moment between closing the input and SIGTERM");
        // Gone already, it is sent nothing, which is as good.
        asked.Terminate();
        await Until(() => !DotnetProcesses.Runs(proxy), "the agent's server to end");
        Assert.Equal(0, proxy.ExitCode);
        await Until(() => !Processes.IsRunning(started), "the Passenger the agent started to end with it");
        Assert.Empty(Directory.Exists(sockets) ? Directory.GetFiles(sockets, "*.sock") : []);
    }

    /// <summary>A headless Passenger ended with its window open leaves no socket for an agent to find: one held up past the
    /// time its agent's server gives it to end, as on a loaded machine, which that server ends and takes the socket of, and
    /// one the system asks to end as its window opens.</summary>
    [Fact]
    public Task A_passenger_ended_with_its_window_open_leaves_no_socket() => Cases.AllAsync(
        ("one held up as its agent goes, which its agent's server ends", () => LeavesNoSocket((client, started) =>
        {
            started.Suspend("the Passenger the agent started");
            return client.DisposeAsync();
        })),
        ("one the system asks to end as its window opens", () =>
        {
            Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no SIGTERM to ask a program to end with");
            return LeavesNoSocket((_, started) =>
            {
                started.Terminate();
                return ValueTask.CompletedTask;
            });
        }));

    /// <summary>Ends the headless Passenger an agent's call started as <paramref name="end"/> does as soon as its window
    /// listens, and finds its socket and the file beside it gone with it.</summary>
    private async Task LeavesNoSocket(Func<McpClient, OwnProcess, ValueTask> end)
    {
        (_, McpClient client, string sockets, int started) = await CallGivenUpAsync();
        await using McpClient agent = client;

        await end(client, OwnProcess.Of(started));

        await Until(() => !Processes.IsRunning(started), "the Passenger the agent started to end");
        await Until(() => !Left().Any(), $"what the ended Passenger left in {sockets} to be taken away: {string.Join(", ", Left())}");

        IEnumerable<string> Left() => Directory.Exists(sockets) ? Directory.EnumerateFiles(sockets, $"{started}*") : [];
    }

    /// <summary>An agent's server whose first call started a headless Passenger and was given up as its window listened: the
    /// server and its client, the folder of its state's sockets, and the Passenger's process.</summary>
    private async Task<(Process Server, McpClient Client, string Sockets, int Started)> CallGivenUpAsync()
    {
        string root = TestFolders.Create("mcp-given-up-");
        DeleteAtEnd(root);
        string state = Path.Combine(root, "state");
        Process proxy = StartPassenger(["--mcp-attach"], Plain("mcp-given-up-"), new() { [StateStore.Variable] = state });
        McpClient client = await Connect(proxy, ["--mcp-attach"]);
        string sockets = McpHost.SocketFolderFor(state);
        DeleteAtEnd(sockets);
        using CancellationTokenSource giveUp = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        Task<CallToolResult> waiting = CallGivingUp(client, McpTools.IdeWorkspace, new(), giveUp.Token);
        string? socket = null;
        await Until(() => (socket = Directory.Exists(sockets) ? Directory.GetFiles(sockets, "*.sock").FirstOrDefault() : null) is not null,
            "Passenger to start with a window on the agent's folder");
        int started = McpHostProcess(socket!);
        giveUp.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        return (proxy, client, sockets, started);
    }

    /// <summary>The gate's attach first call and agent setups: an agent's first call having the running Passenger open
    /// its folder in a window of its own that asks first, and Settings giving each agent its setup.</summary>
    [Gate]
    [AvaloniaFact]
    public void An_attached_agent_opens_its_folder_in_a_window_of_its_own_asking_first()
    {
        Flow.StepApart("an agents first call has the running Passenger open its folder in a window of its own which asks first", () => new McpAttachTests(restored), t => t.An_agents_first_call_has_the_running_Passenger_open_its_folder_in_a_window_of_its_own_which_asks_first());
        Flow.StepApart("settings gives each agent its setup for this copy and copies it whole", () => new McpAttachTests(restored), t => t.Settings_gives_each_agent_its_setup_for_this_copy_and_copies_it_whole());
    }

    /// <summary>The gate's attach protocol negotiation and cancellation: an older protocol answered in its own version,
    /// and a call given up taking the window's question away.</summary>
    [Gate]
    [AvaloniaFact]
    public void An_attached_agent_answers_older_protocols_and_drops_cancelled_questions()
    {
        Flow.StepApart("an agent on an older protocol is answered in its own version through attach", () => new McpAttachTests(restored), t => t.An_agent_on_an_older_protocol_is_answered_in_its_own_version_through_attach());
        Flow.StepApart("an agent giving up on its call takes the windows question away", () => new McpAttachTests(restored), t => t.An_agent_giving_up_on_its_call_takes_the_windows_question_away());
    }

    /// <summary>The gate's folder admission rules: another folder's open the person's to allow, and a folder let in
    /// always staying when another window's settings take back a different one.</summary>
    [Gate]
    [AvaloniaFact]
    public void An_attached_agent_is_let_into_a_folder_only_as_the_person_allows()
    {
        Flow.StepApart("an agents open over table changes not submitted and a program in the terminal asks the person what their own open asks", () => new McpAttachTests(restored),
            t => t.An_agents_open_over_table_changes_not_submitted_and_a_program_in_the_terminal_asks_the_person_what_their_own_open_asks());
        Flow.StepApart("an agents open of another folder is the persons to allow on their window and not asked on the agents own", () => new McpAttachTests(restored), t => t.An_agents_open_of_another_folder_is_the_persons_to_allow_on_their_window_and_not_asked_on_the_agents_own());
        Flow.StepApart("a folder let in always from one window stays when another windows settings take back a different one", () => new McpAttachTests(restored), t => t.A_folder_let_in_always_from_one_window_stays_when_another_windows_settings_take_back_a_different_one());
    }

    /// <summary>The gate's folder transitions for attached agents: one let in asked again once the person opens another
    /// in its window, and one set up in a folder going on there.</summary>
    [Gate]
    [AvaloniaFact]
    public void An_attached_agent_is_asked_again_or_rejoins_when_a_window_opens_another_folder()
    {
        Flow.StepApart("an agent let in on one folder is asked again once the person opens another in its window", () => new McpAttachTests(restored), t => t.An_agent_let_in_on_one_folder_is_asked_again_once_the_person_opens_another_in_its_window());
        Flow.StepApart("an agent set up in a folder goes on there once its window opens another", () => new McpAttachTests(restored), t => t.An_agent_set_up_in_a_folder_goes_on_there_once_its_window_opens_another());
    }

    /// <summary>An attached agent's questions as one flow, each step one test's check in an instance of its own: one taken
    /// away let go, a folder opened while one shows taking it away, the keys left in the editor with an Enter never
    /// allowing, an edit allowed once asked again and one allowed longer not its input to Passenger, a tool's question in
    /// the person's words alone, every tool's request going on unasked once allowed while a denial holds, and a tool
    /// allowed until the window closes or always going on unasked there alone until taken back.</summary>
    [AvaloniaFact]
    public void An_attached_agents_questions_are_answered_by_the_person_alone_and_let_go_once_taken_away()
    {
        Flow.StepApart("an agents question taken away is let go", () => new McpAttachTests(restored), t => t.An_agents_question_taken_away_is_let_go());
        Flow.StepApart("a folder opened while an agents question shows takes the question away and refuses its call", () => new McpAttachTests(restored), t => t.A_folder_opened_while_an_agents_question_shows_takes_the_question_away_and_refuses_its_call());
        Flow.StepApart("an agents question leaves the keys in the editor and an Enter never allows", () => new McpAttachTests(restored), t => t.An_agents_question_leaves_the_keys_in_the_editor_and_an_Enter_never_allows());
        Flow.StepApart("an agents edit allowed once is asked again at its next and one allowed for the session is not its input to passenger asked apart", () => new McpAttachTests(restored), t => t.An_agents_edit_allowed_once_is_asked_again_at_its_next_and_one_allowed_for_the_session_is_not_its_input_to_passenger_asked_apart());
        Flow.StepApart("a tools question reads in the persons words with no English or code name", () => new McpAttachTests(restored), t => t.A_tools_question_reads_in_the_persons_words_with_no_English_or_code_name());
        Flow.StepApart("an agents request for every tool lets each go on unasked once allowed and denied holds for the session", () => new McpAttachTests(restored), t => t.An_agents_request_for_every_tool_lets_each_go_on_unasked_once_allowed_and_denied_holds_for_the_session());
        Flow.StepApart("a tool allowed until close or always goes on unasked there alone until taken back", () => new McpAttachTests(restored), t => t.A_tool_allowed_until_close_or_always_goes_on_unasked_there_alone_until_taken_back());
    }

    /// <summary>An attached agent's actions as one flow, each step one test's check in an instance of its own: what it read
    /// open without a tab until it goes, nothing shown taking the person's keys or bringing a window forward, a popup or
    /// dialog action refused, nothing opened over the person's code, a file it opens given a tab behind the person's, its
    /// open of what a window is on going to that window, never opening the same folder twice, a read under way never
    /// taken for the window's end, and a worktree inside its repository's folder a checkout of its own.</summary>
    [AvaloniaFact]
    public void An_attached_agents_actions_and_files_stay_behind_the_persons_keys_and_windows()
    {
        restored.Expect(2);
        Flow.StepApart("the files an agent read stay open without a tab until it goes and the persons own stay open after", () => new McpAttachTests(restored), t => t.The_files_an_agent_read_stay_open_without_a_tab_until_it_goes_and_the_persons_own_stay_open_after());
        Flow.StepApart("an agents open edit ide actions and build stay behind the persons keys and windows", () => new McpAttachTests(restored), t => t.An_agents_open_edit_ide_actions_and_build_stay_behind_the_persons_keys_and_windows());
        Flow.StepApart("an agents ide action opens no list menu box or dialog over the persons code and leaves their keys", () => new McpAttachTests(restored), t => t.An_agents_ide_action_opens_no_list_menu_box_or_dialog_over_the_persons_code_and_leaves_their_keys());
        Flow.StepApart("an agents open of what a window is on goes to that window and opens no other", () => new McpAttachTests(restored), t => t.An_agents_open_of_what_a_window_is_on_goes_to_that_window_and_opens_no_other());
        Flow.StepApart("an agents open brings no window forward and one letting no agent in says so", () => new McpAttachTests(restored), t => t.An_agents_open_brings_no_window_forward_and_one_letting_no_agent_in_says_so());
        Flow.StepApart("a read under way never looks like the windows end", () => new McpAttachTests(restored), t => t.A_read_under_way_never_looks_like_the_windows_end());
        Flow.StepApart("an agent in a worktree inside its repository works in a window on the worktree never the repositorys", () => new McpAttachTests(restored), t => t.An_agent_in_a_worktree_inside_its_repository_works_in_a_window_on_the_worktree_never_the_repositorys());
    }

    private void An_agents_first_call_has_the_running_Passenger_open_its_folder_in_a_window_of_its_own_which_asks_first()
    {
        string wanted = Plain("mcp-wanted-");
        string unrelated = Plain("mcp-unrelated-");
        MainWindow first = new() { Width = 1200, Height = 800, StateFolder = OwnState, StartsLanguageServer = false };
        first.Show();
        first.KeepLayout();
        first.KeepSettings();
        first.OpenFolder(unrelated);
        Ui.Settle();
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", wanted])), "the agent's session starting");
        try
        {
            Task<CallToolResult> denied = Waiting.Apart(() => Result(client, McpTools.IdeWorkspace));
            WaitFor(() => PassengerApp.Windows.Count == 2, "the running Passenger to open the agent's folder in a window of its own");
            MainWindow second = PassengerApp.Windows.Single(w => w != first);
            Assert.Equal(PathNames.Canonical(wanted), second.Folder);
            AgentAdmissionDialog asked = Admission(second, "the window to ask whether the agent may work there");
            Assert.Contains("Test Agent wants to work in this window", Texts(asked));
            Assert.Empty(first.OwnedWindows.OfType<AgentAdmissionDialog>());

            Press(asked, McpWords.DontAllow.English);
            CallToolResult no = Await(denied, "the call the person did not allow");
            Assert.True(no.IsError == true && Text(no).Contains("did not let Test Agent work there", StringComparison.Ordinal),
                $"A call the person did not let in was answered: {Text(no)}");
            Assert.True(first.Agents == 0 && second.Agents == 0, "An agent the person did not let in is counted on a window");

            Task<JsonElement> allowed = Waiting.Apart(() => Call(client, McpTools.IdeWorkspace));
            AgentAdmissionDialog again = Admission(second, "the window to ask again at the next call");
            Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(again).OfType<CheckBox>().Single(c => (string?)c.Content == "Always for this folder").IsChecked = true;
            Press(again, McpWords.Allow.English);
            Assert.Equal(second.Folder, Await(allowed, "the call the person allowed").GetProperty("folder").GetString());
            WaitFor(() => second.AgentStatus == "Agent connected", "the status bar to say an agent is on the window");
            Assert.Null(first.AgentStatus);

            second.Close();
            Ui.Settle();
            JsonElement reopened = Await(Waiting.Apart(() => Call(client, McpTools.IdeWorkspace)), "the call after the agent's window closed");
            MainWindow third = PassengerApp.Windows.Single(w => w != first);
            Assert.Equal(third.Folder, reopened.GetProperty("folder").GetString());
            Assert.Empty(third.OwnedWindows.OfType<AgentAdmissionDialog>());

            McpClient another = Await(Waiting.Apart(() => Start(["--mcp-attach"], wanted)), "a second agent's session starting");
            try
            {
                Assert.Equal(third.Folder, Await(Waiting.Apart(() => Call(another, McpTools.IdeWorkspace)), "the second agent's call").GetProperty("folder").GetString());
                Assert.Equal(2, PassengerApp.Windows.Count);
                WaitFor(() => third.AgentStatus == "2 agents connected", "the window to count both agents");
            }
            finally
            {
                Gone(another);
            }

            SettingsDialog taking = DialogButtonsTests.Check(third.ShowSettings());
            taking.Page = SettingsDialog.AgentsPage;
            Ui.Settle();
            Assert.Equal([PathNames.Canonical(wanted)], taking.AgentFolders.Names);
            Ui.Click(taking.AgentFolders.Of(PathNames.Canonical(wanted))!.Remove!, settle: false);
            Assert.True(taking.AgentFolders.Rows.Count == 0 && taking.AgentFolders.Said == SettingsWords.NoAgentFolders.English,
                $"The folder's × left the table listing {string.Join(", ", taking.AgentFolders.Names)} and saying '{taking.AgentFolders.Said}'");
            taking.Ok();
            Ui.Settle();
            Assert.False(third.AlwaysLetsAgentsIn, "The folder taken back still lets agents in unasked");
            Task<CallToolResult> afterwards = Waiting.Apart(() => Result(client, McpTools.IdeWorkspace));
            Press(Admission(third, "the window to ask again once its folder was taken back"), McpWords.DontAllow.English);
            Assert.True(Await(afterwards, "the call after the folder was taken back").IsError, "A call after the folder was taken back went on unasked");
        }
        finally
        {
            Gone(client);
            foreach (MainWindow window in PassengerApp.Windows.Reverse().ToList())
            {
                window.Close();
            }
        }
    }

    /// <summary>An agent that agreed an older protocol version with --mcp-attach (OpenCode's 2025-11-25) is answered in
    /// that version: the window is joined in it, so nothing of a later one (a result's serverInfo and resultType) reaches
    /// an agent that never asked for it.</summary>
    private void An_agent_on_an_older_protocol_is_answered_in_its_own_version_through_attach()
    {
        string older = Plain("mcp-older-");
        MainWindow window = Ui.OpenFolder(older, languageServer: false);
        window.ApplySettings(window.Settings with { McpServer = true });
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId], protocol: "2025-11-25")), "the agent attaching");
        try
        {
            Assert.Equal("2025-11-25", client.NegotiatedProtocolVersion);
            CallToolResult answer = Await(Waiting.Apart(() => Result(client, McpTools.IdeWorkspace)), "the workspace call");
            Assert.True(answer.IsError != true, $"workspace failed: {Text(answer)}");
            Assert.True(answer.Meta is null && answer.ResultType is null,
                $"An agent on 2025-11-25 was answered with a later version's fields: _meta {answer.Meta?.ToJsonString()}, resultType {answer.ResultType}");
        }
        finally
        {
            window.ApplySettings(window.Settings with { McpServer = false });
            Gone(client);
            window.Close();
        }
    }

    /// <summary>The files an agent's calls read stay open after them, with no tab, until the agent goes; a file the person
    /// has open in a tab, which the agent read too, stays as it was once the agent goes.</summary>
    private void The_files_an_agent_read_stay_open_without_a_tab_until_it_goes_and_the_persons_own_stay_open_after()
    {
        string folder = Plain("mcp-kept-");
        File.WriteAllText(Path.Combine(folder, "Mine.txt"), "mine\n");
        MainWindow window = AgentsWindow(folder, languageServer: false);
        Assert.Null(window.OpenFile(Path.Combine(folder, "Mine.txt")));
        Ui.Settle();
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Await(Waiting.Apart(() => Call(client, McpTools.CodeRead, new() { ["path"] = "Notes.txt" })), "the agent reading Notes.txt");
            Await(Waiting.Apart(() => Call(client, McpTools.CodeRead, new() { ["path"] = "Mine.txt" })), "the agent reading Mine.txt");
            Passenger.App.Workspace.OpenDocument? notes = window.EditorArea.Documents.FirstOrDefault(d => Path.GetFileName(d.Path) == "Notes.txt");
            Assert.True(notes is not null && !window.EditorArea.HasTab(notes),
                $"Notes.txt, which the agent read, was not kept open without a tab after its call: the window has open {string.Join(", ", window.EditorArea.Documents.Select(d => Path.GetFileName(d.Path)))} ({PassengerApp.Windows.Count} windows)");
        }
        finally
        {
            Gone(client);
        }
        WaitFor(() => window.EditorArea.Documents.All(d => Path.GetFileName(d.Path) != "Notes.txt"), "Notes.txt, kept for the agent, to close as the agent went");
        Passenger.App.Workspace.OpenDocument mine = Assert.Single(window.EditorArea.Documents, d => Path.GetFileName(d.Path) == "Mine.txt");
        Assert.True(window.EditorArea.HasTab(mine), "The person's own Mine.txt lost its tab as the agent that read it went");
        window.Close();
    }

    /// <summary>An agent that gives up on the call the window's let-in question holds takes the question away: nothing waits
    /// on it, and a later "Allow" would let in an agent that asked nothing. The window's limit is long, so only the giving up
    /// can close it within the wait.</summary>
    private void An_agent_giving_up_on_its_call_takes_the_windows_question_away()
    {
        string unattended = Plain("mcp-given-up-");
        MainWindow window = new() { Width = 1200, Height = 800, AgentAnswerLimit = TimeSpan.FromMinutes(10), StartsLanguageServer = false };
        window.Show();
        window.OpenFolder(unattended);
        Ui.Settle();
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            using CancellationTokenSource giveUp = new();
            Task<CallToolResult> givenUp = Waiting.Apart(() => CallGivingUp(client, McpTools.IdeWorkspace, new(), giveUp.Token));
            WaitFor(() => window.OwnedWindows.OfType<AgentAdmissionDialog>().Any(d => d.IsVisible), "the window to ask whether the agent may work there");
            // Headless windows never lose activation, so only the words standing out can show a question waits.
            Button agent = window.FindControl<Button>("AgentButton")!;
            Assert.True(agent.Classes.Contains(StyleClasses.Asking), "The status bar's words on a question an agent waits on should stand out (asking)");
            giveUp.Cancel();
            WaitFor(() => givenUp.IsCompleted && !window.OwnedWindows.OfType<AgentAdmissionDialog>().Any(d => d.IsVisible) && window.AgentStatus is null,
                "the question to go once the agent gave up on the call that waited on it");
            Assert.False(agent.Classes.Contains(StyleClasses.Asking), "The status bar's words should stop standing out once no question waits");
        }
        finally
        {
            Gone(client);
            window.Close();
        }
    }

    /// <summary>An agent's question taken away, the agent having given up on the call that waited on it: the question goes,
    /// held by nothing the window keeps for the questions after it.</summary>
    private void An_agents_question_taken_away_is_let_go()
    {
        string unattended = Plain("mcp-question-gone-");
        MainWindow window = new() { Width = 1200, Height = 800, AgentAnswerLimit = TimeSpan.FromMinutes(10), StartsLanguageServer = false };
        window.Show();
        window.OpenFolder(unattended);
        Ui.Settle();
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Ui.Collected(AskedAndTakenAway(window, client), "the question taken away to be let go: held by the window, each question an agent "
                + "raised would keep its dialog for the window's life");
        }
        finally
        {
            Gone(client);
            window.Close();
        }
    }

    /// <summary>The window asked whether the agent may work there, then the agent giving up on its call: the question held only
    /// weakly here.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private WeakReference<AgentAdmissionDialog> AskedAndTakenAway(MainWindow window, McpClient client)
    {
        using CancellationTokenSource giveUp = new();
        Task<CallToolResult> givenUp = Waiting.Apart(() => CallGivingUp(client, McpTools.IdeWorkspace, new(), giveUp.Token));
        WaitFor(() => window.OwnedWindows.OfType<AgentAdmissionDialog>().Any(d => d.IsVisible), "the window to ask whether the agent may work there");
        WeakReference<AgentAdmissionDialog> asked = new(window.OwnedWindows.OfType<AgentAdmissionDialog>().Single(d => d.IsVisible));
        giveUp.Cancel();
        WaitFor(() => givenUp.IsCompleted && !window.OwnedWindows.OfType<AgentAdmissionDialog>().Any(), "the question to go once the agent gave up on its call");
        return asked;
    }

    /// <summary>Settings' Agents page gives each agent its setup for this copy of Passenger, as the person pastes it: the
    /// running program's own path in every command and configuration, Claude Desktop's with the window's folder after
    /// --mcp-attach and Grok Build's with its project's, the configurations JSON and TOML that read, an agent's name
    /// searched keeping its own setups, and each Copy putting its text on the clipboard whole.</summary>
    private void Settings_gives_each_agent_its_setup_for_this_copy_and_copies_it_whole()
    {
        string project = Plain("mcp-setup-");
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = OwnState, StartsLanguageServer = false };
        window.Show();
        window.OpenFolder(project);
        Ui.Settle();
        SettingsDialog dialog = DialogButtonsTests.Check(window.ShowSettings());
        try
        {
            dialog.Query = "claude";
            Ui.Settle();
            Assert.Equal([SettingsDialog.AgentsPage], dialog.Pages);
            dialog.Query = "copilot";
            dialog.Page = SettingsDialog.AgentsPage;
            Ui.Settle();
            Assert.Equal(["Set up an agent", "A repository's .mcp.json", "GitHub Copilot", "GitHub Copilot CLI"], dialog.Shown);
            dialog.Query = string.Empty;
            dialog.Page = SettingsDialog.AgentsPage;
            Ui.Settle();
            Dictionary<string, string> setups = dialog.AgentSetups.ToDictionary(s => s.Heading, s => s.Text);
            Assert.Equal(["Claude Code", "A repository's .mcp.json", "Claude Desktop", "Codex", "Codex's config.toml", "Codex in the ChatGPT desktop app", "GitHub Copilot",
                "GitHub Copilot CLI", "Antigravity", "Grok Build", "Grok Build in a terminal", "OpenCode", "OpenCode 2", "Pi", "T3 Code"], dialog.AgentSetups.Select(s => s.Heading));

            string claude = setups["Claude Code"];
            Assert.StartsWith("claude mcp add passenger -- ", claude, StringComparison.Ordinal);
            Assert.EndsWith(" --mcp-attach", claude, StringComparison.Ordinal);
            string passenger = claude["claude mcp add passenger -- ".Length..^" --mcp-attach".Length];
            Assert.True(File.Exists(passenger) && PathNames.Same(passenger, PathNames.Canonical(passenger)), $"Claude Code's command names no program: {claude}");
            Assert.Equal($"codex mcp add passenger -- {passenger} --mcp-attach", setups["Codex"]);
            Assert.Equal($"copilot mcp add --timeout 600000 passenger -- {passenger} --mcp-attach", setups["GitHub Copilot CLI"]);
            Assert.Equal($"grok mcp add passenger -- {passenger} --mcp-attach", setups["Grok Build in a terminal"]);
            Assert.Equal($"pi mcp add passenger --exposure direct -- {passenger} --mcp-attach", setups["Pi"]);
            Assert.Equal($"[mcp_servers.passenger]\ncommand = {JsonSerializer.Serialize(passenger)}\nargs = [\"--mcp-attach\"]\ntool_timeout_sec = 1800", setups["Codex's config.toml"]);
            Assert.Equal(passenger, setups["Codex in the ChatGPT desktop app"]);
            foreach ((string heading, string[] arguments) in new (string, string[])[]
            {
                ("A repository's .mcp.json", ["--mcp-attach"]), ("Claude Desktop", ["--mcp-attach", PathNames.Canonical(project)]), ("GitHub Copilot", ["--mcp-attach"]),
                ("Antigravity", ["--mcp-attach"]), ("Grok Build", ["--mcp-attach", "${workspaceFolder}"]), ("T3 Code", ["--mcp-attach"]),
            })
            {
                JsonElement server = JsonDocument.Parse(setups[heading]).RootElement.GetProperty("mcpServers").GetProperty("passenger");
                Assert.Equal(passenger, server.GetProperty("command").GetString());
                Assert.Equal(arguments, server.GetProperty("args").EnumerateArray().Select(a => a.GetString()!));
            }
            // OpenCode's in each version's shape, OpenCode 2's tools called directly rather than through Code Mode.
            JsonElement openCode = JsonDocument.Parse(setups["OpenCode"]).RootElement.GetProperty("mcp").GetProperty("passenger");
            JsonElement openCode2 = JsonDocument.Parse(setups["OpenCode 2"]).RootElement.GetProperty("mcp").GetProperty("servers").GetProperty("passenger");
            foreach (JsonElement server in (JsonElement[])[openCode, openCode2])
            {
                Assert.Equal("local", server.GetProperty("type").GetString());
                Assert.Equal([passenger, "--mcp-attach"], server.GetProperty("command").EnumerateArray().Select(a => a.GetString()!));
            }
            Assert.Equal((true, 600_000), (openCode.GetProperty("enabled").GetBoolean(), openCode.GetProperty("timeout").GetInt32()));
            Assert.Equal((false, 1_800_000), (openCode2.GetProperty("codemode").GetBoolean(), openCode2.GetProperty("timeout").GetProperty("execution").GetInt32()));

            Button copy = dialog.CopyButtons["Claude Desktop"];
            Ui.Click(copy, settle: false);
            Ui.WaitFor(() => Ui.Clipboard(dialog) == setups["Claude Desktop"], "Claude Desktop's configuration on the clipboard");
            Assert.Equal("Copied", Ui.WordsOf(copy));
            Ui.Click(dialog.CopyButtons["Claude Code"], settle: false);
            Ui.WaitFor(() => Ui.Clipboard(dialog) == claude, "Claude Code's command on the clipboard");
            Assert.Equal(("Copy", "Copied"), (copy.Content, dialog.CopyButtons["Claude Code"].Content));
        }
        finally
        {
            dialog.Close();
            window.Close();
        }
    }

    /// <summary>What leaving the folder would lose is asked of the person before an agent's open they allowed goes on (#4263): a
    /// table's changes, then a program in the terminal, as their own open asks; a Cancel of either refuses the open, the
    /// folder and what it holds as they were, and agreed to, each is written or ended and the folder opens.</summary>
    private void An_agents_open_over_table_changes_not_submitted_and_a_program_in_the_terminal_asks_the_person_what_their_own_open_asks()
    {
        string theirs = PathNames.Canonical(Plain("mcp-holds-"));
        string elsewhere = PathNames.Canonical(Plain("mcp-over-"));
        string shop = Path.Combine(theirs, "shop.db");
        Assert.Null(Shop("CREATE TABLE Items (Id INTEGER PRIMARY KEY, Name TEXT); INSERT INTO Items VALUES (1, 'as it was')"));
        TestFolders.Write(theirs, "Shop.csproj", TestProjects.Console());
        TestFolders.Write(theirs, "appsettings.json", $$$"""{"ConnectionStrings":{"Shop":{{{JsonSerializer.Serialize($"Data Source={shop};Pooling=False")}}}}}""");
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, Unseen = false };
        window.Show();
        window.OpenFolder(theirs);
        Ui.Settle();
        window.ApplySettings(window.Settings with { McpServer = true });
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Shop"), "the shop's connection");
            DatabaseTests.Open(window, "Shop");
            DatabaseTests.Open(window, "Tables");
            window.DatabaseExplorer.Choose(window.DatabaseExplorer.Rows.Single(r => r.Title == "Items"));
            Assert.True(window.Perform(AppActions.DatabaseOpenTable), $"Open Table Data did not run: {window.Status}");
            Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTable?.Rows is { RowCount: 1 }, "the table's rows");
            global::Passenger.App.Database.DatabaseTableTab table = window.EditorArea.Active!.DatabaseTable!;
            DatabaseTests.Write(window, Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<global::Passenger.App.Tables.CellGrid>().Single(g => g.Name == "DatabaseTabResults"), (0, 1), "the person's");
            global::Passenger.Terminal.TerminalSession shell = TerminalRig.OpenTerminal(window, OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh", []);
            TerminalRig.Run(window, OperatingSystem.IsWindows() ? "ping -n 600 127.0.0.1" : "sleep 600");
            Ui.WaitFor(() => window.TerminalPanel.Programs.Count == 1, "the program to run in the terminal");

            Refused("the table's changes", () => Ui.ClickButton(Changes(), SharedWords.Cancel.Shown));
            Assert.False(table.Edits.IsEmpty, "The table's changes the person kept the folder for were dropped");
            Refused("the terminal's program", () =>
            {
                Ui.ClickButton(Changes(), global::Passenger.App.Database.DatabaseWords.WriteAndCommit.Shown);
                Ui.ClickButton(Ends(), SharedWords.Cancel.Shown);
            });
            Assert.Equal("the person's", Shop("SELECT Name FROM Items"));
            Assert.True(shell.IsRunning && window.TerminalPanel.Programs.Count == 1, "The program the person kept the folder for was ended");

            Task<JsonElement> opening = Waiting.Apart(() => Call(client, McpTools.IdeOpen, new() { ["path"] = elsewhere }));
            Press(Question(window, "the open asked again"), McpWords.Allow.English);
            Ui.ClickButton(Ends(), WindowWords.EndAndOpen.Shown);
            Assert.Equal(elsewhere, Await(opening, "the open the person agreed to").GetProperty("folder").GetString());
            Assert.Equal(elsewhere, window.Folder);
        }
        finally
        {
            Gone(client);
            window.ApplySettings(window.Settings with { McpServer = false });
            window.Close();
        }

        void Refused(string what, Action keeps)
        {
            Task<CallToolResult> opening = Waiting.Apart(() => Result(client, McpTools.IdeOpen, new() { ["path"] = elsewhere }));
            Press(Question(window, $"the question for the agent's open over {what}"), McpWords.Allow.English);
            keeps();
            CallToolResult no = Await(opening, $"the open the person gave up for {what}");
            Assert.True(no.IsError == true && Text(no).Contains("did not let Test Agent open", StringComparison.Ordinal), $"An open given up for {what} was answered: {Text(no)}");
            Assert.Equal(theirs, window.Folder);
        }

        ChoiceDialog Changes()
        {
            WaitFor(() => window.OwnedWindows.OfType<ChoiceDialog>().Any(d => d.IsVisible), "the question about the table's changes");
            ChoiceDialog asked = DialogButtonsTests.Check(window.OwnedWindows.OfType<ChoiceDialog>().Single(d => d.IsVisible));
            Assert.Equal(global::Passenger.App.Database.DatabaseWords.ChangesNotWritten.Shown, asked.Title);
            Ui.Press(asked, "ENTER");
            Assert.True(asked.IsVisible, "An Enter answered a question that came by itself");
            return asked;
        }

        Window Ends()
        {
            WaitFor(() => Questions(window).Any(q => q.Title == WindowWords.TerminalProgramsTitle(1).Shown), "the question about the terminal's program");
            return Questions(window).Single();
        }

        object? Shop(string sql)
        {
            using Microsoft.Data.Sqlite.SqliteConnection connection = new($"Data Source={shop};Pooling=False");
            connection.Open();
            using Microsoft.Data.Sqlite.SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar();
        }
    }

    private void An_agents_open_of_another_folder_is_the_persons_to_allow_on_their_window_and_not_asked_on_the_agents_own()
    {
        string theirs = Plain("mcp-theirs-");
        string elsewhere = Plain("mcp-elsewhere-");
        MainWindow window = AgentsWindow(theirs, languageServer: false);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", theirs])), "the agent attaching");
        try
        {
            Task<CallToolResult> refused = Waiting.Apart(() => Result(client, McpTools.IdeOpen, new() { ["path"] = elsewhere }));
            Window asked = DialogButtonsTests.Check(Question(window, "the question for the agent's open"));
            Assert.Contains(Texts(asked), t => t.StartsWith("Test Agent wants to open ", StringComparison.Ordinal) && t.EndsWith($" here, replacing {window.Folder}.", StringComparison.Ordinal));
            Press(asked, McpWords.DontAllow.English);
            CallToolResult no = Await(refused, "the open the person did not allow");
            Assert.True(no.IsError == true && Text(no).Contains("did not let Test Agent open", StringComparison.Ordinal), $"An open the person did not allow was answered: {Text(no)}");
            Assert.Equal(PathNames.Canonical(theirs), window.Folder);

            Task<JsonElement> opening = Waiting.Apart(() => Call(client, McpTools.IdeOpen, new() { ["path"] = elsewhere }));
            Press(Question(window, "the open asked again"), McpWords.Allow.English);
            Assert.Equal(PathNames.Canonical(elsewhere), Await(opening, "the open the person allowed").GetProperty("folder").GetString());
            Assert.Equal(PathNames.Canonical(elsewhere), window.Folder);
        }
        finally
        {
            Gone(client);
            window.Close();
        }

        // The agent's own Passenger has nobody to ask.
        McpClient own = Await(Waiting.Apart(() => Start(["--mcp", theirs], languageServer: false)), "the agent's own Passenger starting");
        try
        {
            Assert.Equal(PathNames.Canonical(elsewhere), Await(Waiting.Apart(() => Call(own, McpTools.IdeOpen, new() { ["path"] = elsewhere })), "the open on the agent's own Passenger")
                .GetProperty("folder").GetString());
        }
        finally
        {
            Gone(own);
        }
    }

    /// <summary>An agent let in on one folder works there alone: the person opening another in its window shuts it out, and its
    /// next call is asked again, changing nothing in the folder the person opened meanwhile. The agent's own open of a
    /// folder, which the person allows, keeps it let in there, though its first change there is asked for again.</summary>
    private void An_agent_let_in_on_one_folder_is_asked_again_once_the_person_opens_another_in_its_window()
    {
        string first = Plain("mcp-first-");
        string second = Plain("mcp-second-");
        string third = Plain("mcp-third-");
        MainWindow window = Ui.OpenFolder(first, languageServer: false);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Task<JsonElement> editing = Waiting.Apart(() => Call(client, McpTools.CodeEdit, Note("first")));
            Press(Admission(window, "the window to ask whether the agent may work there"), McpWords.Allow.English);
            Press(Question(window, "the question for the agent's edit"), McpWords.AllowUntilClose.English);
            Await(editing, "the edit in the first folder");
            Assert.Equal("notes first\n", File.ReadAllText(Path.Combine(first, "Notes.txt")));
            WaitFor(() => window.Agents == 1, "the window to count the agent it let in");

            window.OpenFolder(second);
            Ui.Settle();
            WaitFor(() => window.Agents == 0, "the agent let in on the first folder to be shut out as the window opened the second");
            Task<CallToolResult> again = Waiting.Apart(() => Result(client, McpTools.CodeEdit, Note("second")));
            AgentAdmissionDialog asked = Admission(window, "the window to ask again on the folder the person opened");
            Assert.Contains(Texts(asked), t => t.Contains($"read and search {Path.GetFileName(second.TrimEnd(Path.DirectorySeparatorChar))},", StringComparison.Ordinal));
            Press(asked, McpWords.DontAllow.English);
            CallToolResult refused = Await(again, "the edit after the window opened another folder");
            Assert.True(refused.IsError == true && Text(refused).Contains("did not let Test Agent work there", StringComparison.Ordinal),
                $"The agent's edit after the person opened another folder was answered: {Text(refused)}");
            Assert.Equal("notes\n", File.ReadAllText(Path.Combine(second, "Notes.txt")));

            Task<JsonElement> editingSecond = Waiting.Apart(() => Call(client, McpTools.CodeEdit, Note("second")));
            Press(Admission(window, "the window to ask at the agent's next call"), McpWords.Allow.English);
            Press(Question(window, "the question for the agent's edit in the second folder"), McpWords.AllowUntilClose.English);
            Await(editingSecond, "the edit in the second folder");
            Assert.Equal("notes second\n", File.ReadAllText(Path.Combine(second, "Notes.txt")));
            Task<JsonElement> opening = Waiting.Apart(() => Call(client, McpTools.IdeOpen, new() { ["path"] = third }));
            Press(Question(window, "the question for the agent's open"), McpWords.Allow.English);
            Assert.Equal(PathNames.Canonical(third), Await(opening, "the agent's open the person allowed").GetProperty("folder").GetString());
            Task<JsonElement> editingThird = Waiting.Apart(() => Call(client, McpTools.CodeEdit, Note("third")));
            Window allowing = Question(window, "the question for the agent's first edit in the folder it opened");
            Assert.Equal(WantsTo(McpTools.CodeEdit), allowing.Title);
            Assert.DoesNotContain(window.OwnedWindows.OfType<AgentAdmissionDialog>(), d => d.IsVisible);
            Press(allowing, McpWords.AllowUntilClose.English);
            Await(editingThird, "the edit in the folder the agent opened");
            Assert.Equal("notes third\n", File.ReadAllText(Path.Combine(third, "Notes.txt")));
            Assert.Equal(1, window.Agents);
        }
        finally
        {
            Gone(client);
            window.Close();
        }
    }

    /// <summary>A question an agent's call waits on goes as the person opens another folder in the window, its call refused
    /// saying the folder changed, so an Allow never makes the change in the folder opened since: with Enable MCP Server on,
    /// the agent stays let in, its edit asked about in the first folder is made in neither, and its next edit is asked about
    /// in the folder now open.</summary>
    private void A_folder_opened_while_an_agents_question_shows_takes_the_question_away_and_refuses_its_call()
    {
        string first = Plain("mcp-asked-");
        string second = Plain("mcp-opened-");
        MainWindow window = Ui.OpenFolder(first, languageServer: false);
        window.ApplySettings(window.Settings with { McpServer = true });
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Task<CallToolResult> editing = Waiting.Apart(() => Result(client, McpTools.CodeEdit, Note("asked")));
            Window asked = Question(window, "the question for the agent's edit in the first folder");
            window.OpenFolder(second);
            Ui.Settle();
            Assert.False(asked.IsVisible, "The question for the agent's edit in the folder left stayed open over the folder opened, where an Allow would make it");
            CallToolResult refused = Await(editing, "the agent's edit asked about in the folder left");
            Assert.True(refused.IsError == true && Text(refused).Contains(Refusals.FolderChanged(PathNames.Canonical(first)).English, StringComparison.Ordinal),
                $"The agent's edit asked about in the folder left was answered: {Text(refused)}");
            Assert.Equal(("notes\n", "notes\n"), (File.ReadAllText(Path.Combine(first, "Notes.txt")), File.ReadAllText(Path.Combine(second, "Notes.txt"))));

            Task<JsonElement> again = Waiting.Apart(() => Call(client, McpTools.CodeEdit, Note("opened")));
            Press(Question(window, "the question for the agent's edit in the folder opened"), McpWords.AllowUntilClose.English);
            Await(again, "the agent's edit in the folder opened");
            Assert.Equal(("notes\n", "notes opened\n"), (File.ReadAllText(Path.Combine(first, "Notes.txt")), File.ReadAllText(Path.Combine(second, "Notes.txt"))));
        }
        finally
        {
            window.ApplySettings(window.Settings with { McpServer = false });
            Gone(client);
            window.Close();
        }
    }

    /// <summary>An agent's questions come over the window without the keys and no key answers Allow: an Enter the person types
    /// in the editor goes into their file, and one pressed in the question itself leaves it waiting, the agent not let in and
    /// its edit not made, until a click of Allow answers each.</summary>
    private void An_agents_question_leaves_the_keys_in_the_editor_and_an_Enter_never_allows()
    {
        string folder = Plain("mcp-enter-");
        string typed = TestFolders.Write(folder, "Typed.txt", "typed\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(typed);
        Ui.Settle();
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "typed");
        editor.Focus();
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Task<JsonElement> editing = Waiting.Apart(() => Call(client, McpTools.CodeEdit, Note("allowed")));
            AgentAdmissionDialog admission = Admission(window, "the window to ask whether the agent may work there");
            EnterLeavesWaiting(window, editor, admission, editing, "typed\n\n");
            Assert.Equal(0, window.Agents);
            Press(admission, McpWords.Allow.English);

            Window asked = DialogButtonsTests.Check(Question(window, "the question for the agent's edit"));
            EnterLeavesWaiting(window, editor, asked, editing, "typed\n\n\n");
            Assert.Equal("notes\n", File.ReadAllText(Path.Combine(folder, "Notes.txt")));
            Press(asked, McpWords.AllowUntilClose.English);
            Await(editing, "the agent's edit, allowed");
            Assert.Equal("notes allowed\n", File.ReadAllText(Path.Combine(folder, "Notes.txt")));
            Assert.True(ReferenceEquals(editor, window.FocusManager?.GetFocusedElement()),
                $"Once the person answered, the keys are with {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}, not back in the editor");
        }
        finally
        {
            Gone(client);
            window.Close();
        }
    }

    /// <summary>A call of a tool that changes something is the person's to allow once or for the session: Allow Once, the
    /// accent's answer that no key gives, lets the call its question shows go on alone, another call of the tool waiting with
    /// it asked its own with its own arguments, and the next edit asked again; Allow for This Session lets every later edit go
    /// on unasked. ui_use's input to Passenger's own windows (app ide) is asked apart, though ui_use is allowed for the
    /// session, so no allowance for an app's input drives the person's IDE.</summary>
    private void An_agents_edit_allowed_once_is_asked_again_at_its_next_and_one_allowed_for_the_session_is_not_its_input_to_passenger_asked_apart()
    {
        string folder = Plain("mcp-once-");
        string more = TestFolders.Write(folder, "More.txt", "more\n");
        string later = TestFolders.Write(folder, "Later.txt", "later\n");
        string notes = Path.Combine(folder, "Notes.txt");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            // Two edits at once: the question shows one call, Allow Once lets that one alone go on, and the other asks its own.
            Task<CallToolResult> editingNotes = Waiting.Apart(() => Result(client, McpTools.CodeEdit, new() { ["path"] = "Notes.txt", ["oldText"] = "notes", ["newText"] = "allowed" }));
            Task<CallToolResult> editingMore = Waiting.Apart(() => Result(client, McpTools.CodeEdit, new() { ["path"] = "More.txt", ["oldText"] = "more", ["newText"] = "allowed" }));
            Press(Admission(window, "the window to ask whether the agent may work there"), McpWords.Allow.English);
            AgentToolDialog first = DialogButtonsTests.Check(Assert.IsType<AgentToolDialog>(Question(window, "the question for the agent's first edit")));
            Button[] answers = [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(first).OfType<Button>().Where(b => b.Content is string)];
            string[] order = OperatingSystem.IsMacOS() ? [McpWords.Deny.English, McpWords.AllowUntilClose.English, McpWords.AllowOnce.English]
                : [McpWords.AllowOnce.English, McpWords.AllowUntilClose.English, McpWords.Deny.English];
            Assert.Equal(order, answers.Select(b => (string)b.Content!));
            Assert.True(answers.Single(b => b.Classes.Contains(StyleClasses.Primary)).Content is string accented && accented == McpWords.AllowOnce.English && !answers.Any(b => b.IsDefault),
                "Allow Once is not the question's one accented answer, or one of its answers is Enter's");
            bool notesFirst = Texts(first).Contains("Notes.txt");
            Assert.True(notesFirst || Texts(first).Contains("More.txt"),
                $"The question shows neither edit's arguments: {string.Join(" | ", Texts(first))}");
            Press(first, McpWords.AllowOnce.English);
            (Task<CallToolResult> allowed, Task<CallToolResult> waited, string other) = notesFirst
                ? (editingNotes, editingMore, "More.txt")
                : (editingMore, editingNotes, "Notes.txt");
            CallToolResult once = Await(allowed, "the edit allowed once");
            Assert.False(once.IsError == true, $"The edit allowed once was refused: {Text(once)}");
            Window second = Question(window, "the question for the other edit, which waited with the first");
            Assert.True(Texts(second).Contains(other), $"The other edit's question said: {string.Join(" | ", Texts(second))}");
            Assert.False(waited.IsCompleted, "The edit that waited with the one allowed once went on without its own question");
            Press(second, McpWords.Deny.English);
            Assert.Contains($"did not allow {McpTools.CodeEdit}", Text(Await(waited, "the edit denied")), StringComparison.Ordinal);
            Assert.Equal(notesFirst ? ("allowed\n", "more\n") : ("notes\n", "allowed\n"), (File.ReadAllText(notes), File.ReadAllText(more)));

            Task<CallToolResult> again = Waiting.Apart(() => Result(client, McpTools.CodeEdit, new() { ["path"] = "Later.txt", ["oldText"] = "later", ["newText"] = "session" }));
            Window asking = Question(window, "the question for the agent's next edit, as the one before was allowed once");
            Assert.Equal(WantsTo(McpTools.CodeEdit), asking.Title);
            Press(asking, McpWords.AllowUntilClose.English);
            CallToolResult session = Await(again, "the edit allowed for the session");
            Assert.False(session.IsError == true, $"The edit allowed for the session was refused: {Text(session)}");
            Unasked(window, client, McpTools.CodeEdit, new() { ["path"] = "Later.txt", ["oldText"] = "session", ["newText"] = "unasked" });
            Assert.Equal("unasked\n", File.ReadAllText(later));

            // ui_use on an app, allowed for the session, answers that none runs; its input to Passenger's own windows asks apart.
            Task<CallToolResult> clicking = Waiting.Apart(() => Result(client, McpTools.UiUse, new() { ["action"] = "click", ["x"] = 10, ["y"] = 10 }));
            Window app = Question(window, "the question for the agent's click in an app");
            Assert.Equal(WantsTo(McpTools.UiUse, "click"), app.Title);
            Press(app, McpWords.AllowUntilClose.English);
            Assert.Contains("No Avalonia, WPF, WinUI, Windows Forms or MAUI app", Text(Await(clicking, "the click in an app")), StringComparison.Ordinal);
            // A yes covers the kind of work its question said, never another the tool does.
            Assert.Contains("No Avalonia, WPF, WinUI, Windows Forms or MAUI app",
                Text(UnaskedResult(window, client, McpTools.UiUse, new() { ["action"] = " Click ", ["x"] = 20, ["y"] = 10 })), StringComparison.Ordinal);
            Task<CallToolResult> typing = Waiting.Apart(() => Result(client, McpTools.UiUse, new() { ["action"] = "type", ["text"] = "typed" }));
            Window typed = Question(window, "the question for the agent's typing in an app, where its clicks alone are allowed");
            Assert.Equal(WantsTo(McpTools.UiUse, "type"), typed.Title);
            Press(typed, McpWords.Deny.English);
            Assert.Contains($"did not allow {McpTools.UiUse} type", Text(Await(typing, "the typing denied")), StringComparison.Ordinal);
            Task<CallToolResult> clickingOwn = Waiting.Apart(() => Result(client, McpTools.UiUse, new() { ["action"] = "click", ["app"] = "ide", ["control"] = "#RunConfigButton" }));
            Window own = Question(window, "the question for the agent's click in Passenger's own windows");
            string[] said = Texts(own);
            Assert.True(own.Title == WantsTo(McpTools.UiUse, "click") && said.Contains(McpWords.InOwnWindows.English)
                && said.Contains(AgentArgumentWords.App.English) && said.Contains("ide"),
                $"The question for the agent's click in Passenger's own windows said: {string.Join(" | ", said)}");
            Press(own, McpWords.Deny.English);
            CallToolResult refused = Await(clickingOwn, "the click in Passenger's own windows the person denied");
            Assert.True(refused.IsError == true && Text(refused).Contains("did not allow ui_use click in Passenger's own windows (app ide)", StringComparison.Ordinal),
                $"The agent's click in Passenger's own windows, denied, was answered: {Text(refused)}");
        }
        finally
        {
            Gone(client);
            window.Close();
        }
    }

    /// <summary>A tool's question reads whole in the person's words: every tool that changes something says what it does,
    /// every argument of one that asks is named by its meaning, and in the pseudo-locale the question and the status bar
    /// waiting on it show no English and no tool's or parameter's code name, only the agent's name and the values it gave.</summary>
    private void A_tools_question_reads_in_the_persons_words_with_no_English_or_code_name()
    {
        string folder = Plain("mcp-words-");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Task<JsonElement> letIn = Waiting.Apart(() => Call(client, McpTools.IdeWorkspace));
            Press(Admission(window, "the window to ask whether the agent may work there"), McpWords.Allow.English);
            Await(letIn, "the agent's first call");
            IList<McpClientTool> offered = Await(Waiting.Apart(() => client.ListToolsAsync(cancellationToken: Cancel).AsTask()), "the agent's tools");
            // The window asks of a tool neither read-only nor declared harmless.
            foreach (Tool tool in offered.Select(t => t.ProtocolTool).Where(t => t.Annotations is not { ReadOnlyHint: true }))
            {
                Assert.True(ToolsInWords.Does(tool.Name) is not null,
                    $"{tool.Name} changes something yet has no words for what it does: its question and the status bar would show its English title");
                string[] unnamed = tool.Annotations is not { DestructiveHint: false } && JsonMembers.Object(tool.InputSchema, "properties") is { } parameters
                    ? [.. parameters.EnumerateObject().Select(p => p.Name).Where(p => ToolsInWords.Argument(tool.Name, p) is null)] : [];
                Assert.True(unnamed.Length == 0, $"{tool.Name}'s question would name its {string.Join(", ", unnamed)} as code does, having no person's name for it");
                string[] unsaid = tool.Annotations is not { DestructiveHint: false } && JsonMembers.Object(tool.InputSchema, "properties") is { } given ? [.. AgentArgumentsTests.Wrong(tool.Name, given)] : [];
                Assert.True(unsaid.Length == 0, $"A question shows what nobody can judge at a glance: {string.Join("; ", unsaid)}");
            }

            UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
            Task<CallToolResult> editing = Waiting.Apart(() => Result(client, McpTools.CodeEdit, Note("pseudo")));
            Window asked = Question(window, "the question for the agent's edit");
            Ui.Settle();
            string waiting = window.AgentStatus ?? string.Empty;
            PseudoEnglish english = new();
            foreach (string name in (string[])["Test Agent", "Notes.txt", "notes", "notes pseudo"])
            {
                english.Name(name);
            }
            english.Read("the question for the agent's edit", asked);
            string[] said = [.. Texts(asked), waiting];
            string[] code = [McpTools.CodeEdit, "path", "oldText", "newText"];
            string[] coded = [.. said.Where(t => t.Split([' ', ':', ',', '.', '?', '(', ')', '[', ']', '\n'], StringSplitOptions.RemoveEmptyEntries).Intersect(code).Any())];
            Assert.True(english.Found.Count == 0 && english.English(waiting).Length == 0 && coded.Length == 0
                && waiting.Contains(ToolsInWords.Does(McpTools.CodeEdit)!.Shown, StringComparison.Ordinal),
                $"The question for the agent's edit, or the status bar waiting on it, reads otherwise than in the person's words in the pseudo-locale: "
                + $"{string.Join("; ", english.Found)} | {english.English(waiting)} | {string.Join(" | ", coded)} | {waiting}");
            Press(asked, McpWords.Deny.Shown);
            Assert.True(Await(editing, "the edit denied").IsError == true, "The edit denied in the pseudo-locale went on");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
            Gone(client);
            window.Close();
        }
    }

    /// <summary>An agent's ide_full_access asks once for every tool that changes something, naming what they do and
    /// listing them, Allow Once accented and no key answering it: allowed until Close, the edit whose question waited
    /// goes on, and an edit, a build and a click in an app go on unasked, until the agent opens another
    /// folder, where each tool asks again; denied there, a later request is refused unasked while an edit still asks at its
    /// call. The agent's own Passenger, where nothing asks, offers no ide_full_access.</summary>
    private void An_agents_request_for_every_tool_lets_each_go_on_unasked_once_allowed_and_denied_holds_for_the_session()
    {
        string folder = Plain("mcp-every-");
        string other = Plain("mcp-every-other-");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Task<CallToolResult> waiting = Waiting.Apart(() => Result(client, McpTools.CodeEdit, Note("waited")));
            Press(Admission(window, "the window to ask whether the agent may work there"), McpWords.Allow.English);
            Window edit = Question(window, "the question for the agent's edit");
            Task<CallToolResult> requesting = Waiting.Apart(() => Result(client, McpTools.IdeFullAccess));
            WaitFor(() => EveryTool(window) is not null, "the question for every tool");
            AgentToolDialog asked = DialogButtonsTests.Check(EveryTool(window)!);
            string[] said = Texts(asked);
            Assert.True(said.Contains(McpWords.AllowEveryTool.English) && said.Any(t => t.StartsWith("Test Agent, connected through Passenger's MCP server, asks to use the tools below", StringComparison.Ordinal)
                && t.Contains("click or type in the apps it runs and in Passenger's own windows", StringComparison.Ordinal)),
                $"The question for every tool said: {string.Join(" | ", said)}");
            string listed = said.Single(t => t.Contains(ToolsInWords.Does(McpTools.TerminalRun)!.English, StringComparison.OrdinalIgnoreCase));
            Assert.True(((string[])[McpTools.CodeEdit, McpTools.ProjectBuild, McpTools.UiUse, McpTools.GitCommit, McpTools.DebugEvaluate, McpTools.TerminalRun])
                    .All(t => ToolsInWords.AllOf(t).All(does => listed.Contains(does.English, StringComparison.OrdinalIgnoreCase)))
                && !((string[])[McpTools.CodeSaveAll, McpTools.RunStop, McpTools.DebugStep, McpTools.IdeOpen, McpTools.IdeFullAccess])
                    .Any(t => listed.Contains(ToolsInWords.Does(t)!.English, StringComparison.OrdinalIgnoreCase)),
                $"The question for every tool lists the tools that ask otherwise than they do: {listed}");
            Button[] answers = [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(asked).OfType<Button>().Where(b => b.Content is string)];
            string[] order = OperatingSystem.IsMacOS() ? [McpWords.Deny.English, McpWords.AllowUntilClose.English, McpWords.AllowOnce.English]
                : [McpWords.AllowOnce.English, McpWords.AllowUntilClose.English, McpWords.Deny.English];
            Assert.Equal(order, answers.Select(b => (string)b.Content!));
            Assert.True(answers.Single(b => b.Classes.Contains(StyleClasses.Primary)).Content is string accented && accented == McpWords.AllowOnce.English && !answers.Any(b => b.IsDefault),
                "Allow Once is not the question's one accented answer, or one of its answers is Enter's");
            Ui.Click(window.FindControl<Button>("AgentButton")!);
            Assert.True(asked.IsActive, "Choosing the status bar's words left the question for every tool, the last asked, behind");
            Ui.Press(asked, "enter");
            Assert.True(asked.IsVisible && !requesting.IsCompleted, "An Enter in the question for every tool answered it");

            Press(asked, McpWords.AllowUntilClose.English);
            CallToolResult allowed = Await(requesting, "the request for every tool, allowed");
            Assert.True(allowed.IsError != true && Text(allowed).Contains("allowed every tool", StringComparison.Ordinal), $"The request for every tool, allowed, was answered: {Text(allowed)}");
            CallToolResult waited = Await(waiting, "the edit whose question waited as every tool was allowed");
            Assert.True(waited.IsError != true && !edit.IsVisible, $"The edit asked about before every tool was allowed was answered: {Text(waited)}");
            Unasked(window, client, McpTools.CodeEdit, Note("unasked"));
            Assert.Equal("notes unasked waited\n", File.ReadAllText(Path.Combine(folder, "Notes.txt")));
            Unasked(window, client, McpTools.ProjectBuild);
            // In an app, none running: no test but McpAvaloniaAppTests' inspects Passenger's own windows in the test process.
            string clicked = Text(UnaskedResult(window, client, McpTools.UiUse, new() { ["action"] = "click", ["x"] = 10, ["y"] = 10 }));
            Assert.Contains("No Avalonia, WPF, WinUI, Windows Forms or MAUI app", clicked, StringComparison.Ordinal);
            Assert.Contains("allowed already", Text(UnaskedResult(window, client, McpTools.IdeFullAccess)), StringComparison.Ordinal);

            // The agent's own open, still the person's to allow, leaves every tool asking again in the folder it opens.
            Task<JsonElement> opening = Waiting.Apart(() => Call(client, McpTools.IdeOpen, new() { ["path"] = other }));
            Press(Question(window, "the question for the agent's open"), McpWords.Allow.English);
            Assert.Equal(PathNames.Canonical(other), Await(opening, "the agent's open the person allowed").GetProperty("folder").GetString());
            Task<CallToolResult> editingOther = Waiting.Apart(() => Result(client, McpTools.CodeEdit, Note("other")));
            Window again = Question(window, "the question for the agent's edit in the folder it opened");
            Assert.Equal(WantsTo(McpTools.CodeEdit), again.Title);
            Press(again, McpWords.Deny.English);
            Assert.Contains($"did not allow {McpTools.CodeEdit}", Text(Await(editingOther, "the edit denied in the folder opened")), StringComparison.Ordinal);

            Task<CallToolResult> requestingThere = Waiting.Apart(() => Result(client, McpTools.IdeFullAccess));
            Window everyThere = Question(window, "the question for every tool in the folder the agent opened");
            Assert.Contains(McpWords.AllowEveryTool.English, Texts(everyThere));
            Press(everyThere, McpWords.Deny.English);
            CallToolResult denied = Await(requestingThere, "the request for every tool, denied");
            Assert.True(denied.IsError == true && Text(denied).Contains("denied every tool at once", StringComparison.Ordinal), $"The request for every tool, denied, was answered: {Text(denied)}");
            CallToolResult refused = UnaskedResult(window, client, McpTools.IdeFullAccess);
            Assert.True(refused.IsError == true && Text(refused).Contains("not asked again", StringComparison.Ordinal), $"The request after every tool was denied was answered: {Text(refused)}");
            Task<CallToolResult> stillAsked = Waiting.Apart(() => Result(client, McpTools.CodeEdit, Note("asked")));
            Window asking = Question(window, "the question for the agent's edit after every tool was denied");
            Assert.Equal(WantsTo(McpTools.CodeEdit), asking.Title);
            Press(asking, McpWords.AllowOnce.English);
            CallToolResult once = Await(stillAsked, "the edit allowed once after every tool was denied");
            Assert.False(once.IsError == true, $"The edit allowed once was refused: {Text(once)}");
            Assert.Equal("notes asked\n", File.ReadAllText(Path.Combine(other, "Notes.txt")));
        }
        finally
        {
            Gone(client);
            window.Close();
        }

        // The agent's own Passenger has nobody to ask.
        McpClient own = Await(Waiting.Apart(() => Start(["--mcp", folder], languageServer: false)), "the agent's own Passenger starting");
        try
        {
            IList<McpClientTool> offered = Await(Waiting.Apart(() => own.ListToolsAsync(cancellationToken: Cancel).AsTask()), "the agent's own Passenger's tools");
            Assert.DoesNotContain(offered, t => t.Name == McpTools.IdeFullAccess);
        }
        finally
        {
            Gone(own);
        }

        static AgentToolDialog? EveryTool(MainWindow window) =>
            window.OwnedWindows.OfType<AgentToolDialog>().FirstOrDefault(d => d.IsVisible && d.Title == McpWords.AllowEveryTool.English);
    }

    /// <summary>Shares one non-LS window and one --mcp-attach client across the compatible file-behind, tool-window,
    /// popup-refusal, and floating-build checks.</summary>
    private void An_agents_open_edit_ide_actions_and_build_stay_behind_the_persons_keys_and_windows()
    {
        TestFolders.Write(Folder, "Notes.txt", "notes\n");
        string typed = TestFolders.Write(Folder, "Typed.txt", "typed\n");
        MainWindow window = Ui.OpenFolder(Folder, languageServer: false);
        window.ApplySettings(window.Settings with { McpServer = true });
        ResetTyped(window, typed);
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Flow.Step("an agents open or edit of a closed file gives it a tab behind the persons which keeps the keys",
                () => An_agents_open_or_edit_of_a_closed_file_gives_it_a_tab_behind_the_persons_which_keeps_the_keys(window, client, Folder));
            ResetTyped(window, typed);
            Flow.Step("an agents ide action shows a tool window without the persons keys and brings no window forward",
                () => An_agents_ide_action_shows_a_tool_window_without_the_persons_keys_and_brings_no_window_forward(window, client));
            window.DockHost.Hide(ToolWindowIds.Structure);
            window.DockHost.Hide(ToolWindowIds.Problems);
            window.Activate();
            ResetTyped(window, typed);
            Flow.Step("an agents ide action of a popup or dialog is refused and its build shows the Build window behind",
                () => An_agents_ide_action_of_a_popup_or_dialog_is_refused_and_its_build_shows_the_Build_window_behind(window, client));
        }
        finally
        {
            window.ApplySettings(window.Settings with { McpServer = false });
            Gone(client);
            window.Close();
        }
    }

    private static void ResetTyped(MainWindow window, string typed)
    {
        foreach (Passenger.App.Workspace.OpenDocument doc in window.EditorArea.Documents.ToList())
        {
            window.EditorArea.CloseDeleted(doc);
        }
        File.WriteAllText(typed, "typed\n");
        window.OpenFile(typed);
        Ui.Settle();
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "typed");
        editor.Focus();
        Ui.Settle();
    }

    /// <summary>An agent's ide_action shows what it shows without the person's keys or a window brought forward: Problems
    /// shown for it leaves an Enter the person types going into their file, and its Focus Editor, whose whole work is to
    /// move the keys, is refused with a floating tool window in front, which stays there.</summary>
    private void An_agents_ide_action_shows_a_tool_window_without_the_persons_keys_and_brings_no_window_forward(MainWindow window, McpClient client)
    {
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        Asked(window, client, McpTools.IdeAction, new() { ["action"] = AppActions.ShowProblems });
        Ui.Settle();
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Problems), "The agent's ide_action of Problems did not show the Problems window");
        Ui.Press(window, "enter");
        Assert.True(editor.Document.Snapshot.ToString() == "typed\n\n",
            $"After the agent showed Problems, an Enter the person typed went to {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}, not into their file");

        List<Window> floats = [];
        EventHandler<Window> opened = (_, floatWindow) => floats.Add(floatWindow);
        window.DockHost.WindowOpened += opened;
        try
        {
            window.DockHost.Show(ToolWindowIds.Structure);
            window.DockHost.SetMode(window.DockHost[ToolWindowIds.Structure], Passenger.App.Docking.ToolMode.Floating);
            Ui.Settle();
        }
        finally
        {
            window.DockHost.WindowOpened -= opened;
        }
        Window structure = Assert.Single(floats);
        Ui.Leave(window);
        structure.Activate();
        Ui.Settle();
        Assert.True(structure.IsActive && !window.IsActive, $"The floating Structure window did not come in front of the IDE's window: it is {(structure.IsActive ? "active" : "inactive")}, the IDE's {(window.IsActive ? "active" : "inactive")}");
        CallToolResult focusing = Await(Waiting.Apart(() => Result(client, McpTools.IdeAction, new() { ["action"] = AppActions.FocusEditor })), "the agent's Focus Editor");
        Ui.Settle();
        Assert.True(structure.IsActive && !window.IsActive,
            $"The agent's Focus Editor left the IDE's window {(window.IsActive ? "active" : "inactive")} and the floating Structure window {(structure.IsActive ? "active" : "inactive")}");
        Assert.True(focusing.IsError == true && Text(focusing).Contains(Refusals.PersonsKeys.English, StringComparison.Ordinal),
            $"The agent's Focus Editor was answered: {Text(focusing)}");
        // Asked by its id, as every action no longer fits one answer.
        string listed = Assert.Single(Await(Waiting.Apart(() => Call(client, McpTools.IdeFind, new() { ["query"] = AppActions.FocusEditor })), "the agent's list of actions").EnumerateArray()
            .Select(a => a.GetString()!), a => a.StartsWith($"{AppActions.FocusEditor}: ", StringComparison.Ordinal));
        Assert.True(listed.EndsWith($" - cannot run: {Refusals.PersonsKeys.English}", StringComparison.Ordinal), $"ide_find lists Focus Editor for the agent as {listed}");
    }

    /// <summary>An agent's ide_action of an action that asks the person in a popup (Go to File) or a dialog (Edit
    /// Configurations) is refused saying why, opening neither, so an Enter the person types still goes into their file; and
    /// the Build window, floating, shows for the agent's build behind what the person is in, activating no window.</summary>
    private void An_agents_ide_action_of_a_popup_or_dialog_is_refused_and_its_build_shows_the_Build_window_behind(MainWindow window, McpClient client)
    {
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        foreach (string action in (string[])[AppActions.GoToFile, AppActions.EditConfigurations])
        {
            int owned = window.OwnedWindows.Count;
            CallToolResult refused = Await(Waiting.Apart(() => Result(client, McpTools.IdeAction, new() { ["action"] = action })), $"the agent's {action}");
            Ui.Settle();
            Assert.True(refused.IsError == true && Text(refused).Contains(Refusals.AsksThePerson.English, StringComparison.Ordinal),
                $"The agent's {action} in the person's window was answered: {Text(refused)}");
            Assert.True(!window.IsPopupOpen && window.OwnedWindows.Count == owned,
                $"The agent's {action} opened {(window.IsPopupOpen ? window.Popup?.GetType().Name : window.OwnedWindows.LastOrDefault()?.GetType().Name)} over the person's work");
        }
        Ui.Press(window, "enter");
        Assert.True(editor.Document.Snapshot.ToString() == "typed\n\n",
            $"After the agent's Go to File and Edit Configurations, an Enter the person typed went to {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}, not into their file");

        Asked(window, client, McpTools.ProjectBuild);
        window.DockHost.SetMode(window.DockHost[ToolWindowIds.Build], Passenger.App.Docking.ToolMode.Floating);
        window.DockHost.Hide(ToolWindowIds.Build);
        Ui.Settle();
        List<Window> floats = [];
        EventHandler<Window> opened = (_, floatWindow) => floats.Add(floatWindow);
        window.DockHost.WindowOpened += opened;
        try
        {
            Ui.Leave(window);
            Assert.False(window.IsActive, "The IDE's window is still active once the person went elsewhere");
            JsonElement built = Await(Waiting.Apart(() => Call(client, McpTools.ProjectBuild)), "the agent's second build");
            Ui.Settle();
            Window build = Assert.Single(floats);
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Build) && build.IsVisible, $"The agent's build did not show the floating Build window: {built}");
            Assert.True(!build.IsActive && !window.IsActive,
                $"The agent's build activated {(build.IsActive ? "the floating Build window" : "the IDE's window")}, bringing it in front of what the person was in");
        }
        finally
        {
            window.DockHost.WindowOpened -= opened;
        }
    }

    /// <summary>An agent's ide_action of what would open a list, a menu, an inline box or a dialog over the person's code (Show
    /// Fixes and Refactorings, Find, Rename, Show Context Menu, Surround With, Safe Delete of a local still used) is refused, Rename
    /// and Safe Delete as rename's and refactor's: nothing opens over the person's file, which keeps the keys and its caret,
    /// and an Enter they type goes into it; the person's own Show Fixes and Refactorings there lists the fixes the agent's did not.</summary>
    private void An_agents_ide_action_opens_no_list_menu_box_or_dialog_over_the_persons_code_and_leaves_their_keys()
    {
        MainWindow window = AgentsWindow(Folder);
        string program = Path.Combine(Folder, "Program.cs");
        window.OpenFile(program);
        Ui.WaitFor(() => window.CSharpService is { IsReady: true }, $"the language server to load the project ({window.CSharpService?.State})", TimeSpan.FromMinutes(3));
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "int tot");
        editor.Focus();
        string before = editor.Document.Snapshot.ToString();
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
        try
        {
            Asked(window, client, McpTools.IdeAction, new() { ["action"] = AppActions.ShowProblems });
            Ui.Settle();
            foreach (string action in (string[])[AppActions.QuickFix, AppActions.Find, AppActions.Rename, AppActions.ShowContextMenu, AppActions.SurroundWith, AppActions.SafeDelete])
            {
                int owned = window.OwnedWindows.Count;
                CallToolResult answered = Await(Waiting.Apart(() => Result(client, McpTools.IdeAction, new() { ["action"] = action })), $"the agent's {action}");
                Ui.Settle();
                string said = Text(answered);
                Assert.True(answered.IsError == true ? McpTools.Covered.TryGetValue(action, out string? tool) ? said == PassengerTools.CoveredBy(action, tool)
                    : said.Contains(Refusals.AsksThePerson.English, StringComparison.Ordinal) : said == $"Ran {action}",
                    $"The agent's {action} in the person's window was answered: {said}");
                string? opened = window.IsPopupOpen ? window.Popup?.GetType().Name
                    : window.EditorArea.FindBar.IsVisible ? "the find bar"
                    : window.OpenContextMenu is not null ? "a context menu"
                    : window.Assist.Offered.Count > 0 ? $"the list of {window.Assist.OfferedTitle}"
                    : window.Assist.Renaming is not null ? "the rename box"
                    : window.Assist.IsCompletionOpen ? "the completion list"
                    : window.OwnedWindows.Count != owned ? window.OwnedWindows.LastOrDefault()?.GetType().Name
                    : null;
                Assert.True(opened is null, $"The agent's {action} opened {opened} over the person's work");
                Assert.True(ReferenceEquals(editor, window.FocusManager?.GetFocusedElement()),
                    $"After the agent's {action}, the keys are with {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}, not the person's file");
                Assert.True(editor.Document.Snapshot.ToString() == before && editor.Selections.Primary is { IsEmpty: true, Caret: 7 },
                    $"The agent's {action} changed the person's file or moved their caret to {editor.Selections.Primary}:\n{editor.Document.Snapshot}");
            }
            int lines = editor.Document.Snapshot.LineCount;
            Ui.Press(window, "enter");
            Assert.True(editor.Document.Snapshot.LineCount == lines + 1 && editor.CaretPosition.Line == 1,
                $"After the agent's actions, an Enter the person typed went to {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}, not into their file:\n{editor.Document.Snapshot}");

            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Ui.PlaceAfter(editor, "int tot");
            Ui.Run(window, AppActions.QuickFix);
            Ui.WaitFor(() => window.Assist.Offered.Count > 0, "the person's own Show Fixes and Refactorings to list the fixes the agent's did not");
            Ui.Press(window, "escape");
        }
        finally
        {
            window.ApplySettings(window.Settings with { McpServer = false });
            Gone(client);
            window.Close();
        }
    }

    /// <summary>A file an agent opens or edits on the person's window comes in a tab behind theirs: with the keys in their file,
    /// the agent's open of a closed file, and its edit of that file once its tab is closed again, each leave the person's tab
    /// shown and an Enter they type going into it, the agent's file's tab there behind.</summary>
    private void An_agents_open_or_edit_of_a_closed_file_gives_it_a_tab_behind_the_persons_which_keeps_the_keys(MainWindow window, McpClient client, string folder)
    {
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        Passenger.App.Workspace.OpenDocument persons = window.EditorArea.Active!;
        string expected = "typed\n";
        void LeftBehind(string what)
        {
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument? notes = window.EditorArea.Documents.FirstOrDefault(d => d.Name == "Notes.txt");
            Assert.True(window.EditorArea.Active == persons && ReferenceEquals(editor, window.FocusManager?.GetFocusedElement()),
                $"The agent's {what} showed {window.EditorArea.Active?.Name ?? "nothing"}, the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}, in place of the person's Typed.txt");
            Assert.True(notes is not null && window.EditorArea.HasTab(notes), $"The agent's {what} left Notes.txt with no tab");
            Ui.Press(window, "enter");
            expected += "\n";
            Assert.True(editor.Document.Snapshot.ToString() == expected,
                $"After the agent's {what}, an Enter the person typed went to {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}, not into their file: {editor.Document.Snapshot}");
        }

        Await(Waiting.Apart(() => Call(client, McpTools.IdeOpen, new() { ["path"] = "Notes.txt", ["line"] = 1, ["column"] = 3 })), "the agent's open");
        LeftBehind("open");
        Assert.True(window.EditorArea.Close(window.EditorArea.Documents.Single(d => d.Name == "Notes.txt")), "Notes.txt's tab did not close");
        Ui.Settle();
        Asked(window, client, McpTools.CodeEdit, Note("behind"));
        LeftBehind("edit");
        Assert.Equal("notes behind\n", File.ReadAllText(Path.Combine(folder, "Notes.txt")));
    }

    /// <summary>A question shown without the keys: an Enter in the window goes to the editor; chosen from the status bar's
    /// words, the question takes the keys, and an Enter there answers nothing, the agent's call still waiting.</summary>
    private void EnterLeavesWaiting(MainWindow window, Passenger.Editor.CodeEditor editor, Window question, Task waiting, string afterEnter)
    {
        Assert.False(question.IsActive, $"\"{question.Title}\" took the keys from the editor as it came");
        Assert.True(ReferenceEquals(editor, window.FocusManager?.GetFocusedElement()),
            $"With \"{question.Title}\" asked, the keys are with {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}, not the editor the person typed in");
        Ui.Press(window, "enter");
        Assert.Equal(afterEnter, editor.Document.Snapshot.ToString());

        Ui.Click(window.FindControl<Avalonia.Controls.Button>("AgentButton")!);
        Assert.True(question.IsActive && !editor.IsKeyboardFocusWithin,
            $"Choosing the status bar's words on \"{question.Title}\" left it {(question.IsActive ? "active" : "inactive")}, the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}");
        Ui.Press(question, "enter");
        Assert.True(question.IsVisible, $"An Enter in \"{question.Title}\" answered it");
        Assert.False(waiting.IsCompleted, $"An Enter in \"{question.Title}\" let the agent's call go on");
        Assert.Equal(afterEnter, editor.Document.Snapshot.ToString());
    }

    /// <summary>With Enable MCP Server on, a window keeps its agents as the person opens another folder there, but an agent
    /// set up in the first goes on in it: --mcp-attach joins a window on its own folder again (the running Passenger opening
    /// one), never the window now on the other.</summary>
    private void An_agent_set_up_in_a_folder_goes_on_there_once_its_window_opens_another()
    {
        string own = Plain("mcp-own-");
        string other = Plain("mcp-other-");
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = OwnState, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.KeepSettings();
        window.OpenFolder(own);
        Ui.Settle();
        window.ApplySettings(window.Settings with { McpServer = true });
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", own])), "the agent attaching");
        try
        {
            Assert.Equal(PathNames.Canonical(own), Await(Waiting.Apart(() => Call(client, McpTools.IdeWorkspace)), "the agent's first call").GetProperty("folder").GetString());
            window.OpenFolder(other);
            Ui.Settle();
            JsonElement after = Await(Waiting.Apart(() => Call(client, McpTools.IdeWorkspace)), "the agent's call after its window opened another folder");
            Assert.Equal(PathNames.Canonical(own), after.GetProperty("folder").GetString());
            MainWindow joined = PassengerApp.Windows.Single(w => w != window);
            Assert.Equal((PathNames.Canonical(own), PathNames.Canonical(other)), (joined.Folder, window.Folder));
        }
        finally
        {
            Gone(client);
            foreach (MainWindow open in PassengerApp.Windows.Reverse().ToList())
            {
                open.Close();
            }
        }
    }

    /// <summary>An agent works in the window already on what it asks for and opens no other: its open of its window's folder
    /// and of a file there stays in that window, its open of a folder another window is on goes to that window, which a
    /// call after its connection ended finds again, a folder a window that lets no agent in is on is refused rather than
    /// opened twice, and an agent whose folder holds a window's (a solution opened below its repository) joins that window.</summary>
    private void An_agents_open_of_what_a_window_is_on_goes_to_that_window_and_opens_no_other()
    {
        string own = Plain("mcp-held-");
        string other = Plain("mcp-beside-");
        string unreachable = Plain("mcp-unreached-");
        string repository = Plain("mcp-repository-");
        string solution = Path.Combine(repository, "src");
        Directory.CreateDirectory(solution);
        MainWindow first = Ui.OpenFolder(own, languageServer: false);
        MainWindow second = Ui.OpenFolder(other, languageServer: false);
        MainWindow below = Ui.OpenFolder(solution, languageServer: false);
        MainWindow unreached = new() { Width = 1200, Height = 800, StartsLanguageServer = false, AgentsAllowed = false };
        unreached.Show();
        unreached.OpenFolder(unreachable);
        Ui.Settle();
        MainWindow[] windows = [first, second, below, unreached];
        foreach (MainWindow window in windows)
        {
            window.ApplySettings(window.Settings with { McpServer = true });
        }
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", own])), "the agent attaching");
        McpClient? beneath = null;
        try
        {
            Assert.Equal(PathNames.Canonical(own), Unasked(first, client, McpTools.IdeOpen, new() { ["path"] = own }).GetProperty("folder").GetString());
            Unasked(first, client, McpTools.IdeOpen, new() { ["path"] = "Notes.txt" });
            Assert.Contains(first.EditorArea.Documents, d => d.Path == PathNames.Canonical(Path.Combine(own, "Notes.txt")));
            Assert.True(PassengerApp.Windows.Count == windows.Length, $"The agent's open of its window's folder and a file there opened another window: {Folders()}");

            Assert.Equal(PathNames.Canonical(other), Unasked(first, client, McpTools.IdeOpen, new() { ["path"] = other }).GetProperty("folder").GetString());
            Assert.True((first.Folder, second.Folder, PassengerApp.Windows.Count) == (PathNames.Canonical(own), PathNames.Canonical(other), windows.Length),
                $"The agent's open of the folder another window is on opened it a second time: {Folders()}");
            WaitFor(() => second.Agents == 1 && first.Agents == 0, "the agent to work in the window on the folder it opened");

            // Its connection there ended, its next call finds that window again, never one on the folder it was set up in.
            second.ApplySettings(second.Settings with { McpServer = false });
            Ui.Settle();
            second.ApplySettings(second.Settings with { McpServer = true });
            Assert.Equal(PathNames.Canonical(other), Await(Waiting.Apart(() => Call(client, McpTools.IdeWorkspace)), "the call after its connection ended").GetProperty("folder").GetString());

            CallToolResult refused = UnaskedResult(second, client, McpTools.IdeOpen, new() { ["path"] = unreachable });
            Assert.True(refused.IsError == true && (second.Folder, unreached.Folder) == (PathNames.Canonical(other), PathNames.Canonical(unreachable)),
                $"The agent's open of a folder a window that lets no agent in is on was answered {Text(refused)}: {Folders()}");

            beneath = Await(Waiting.Apart(() => Start(["--mcp-attach", repository])), "an agent in the repository attaching");
            Assert.Equal(PathNames.Canonical(solution), Await(Waiting.Apart(() => Call(beneath, McpTools.IdeWorkspace)), "the call of the agent in the repository").GetProperty("folder").GetString());
            Assert.True(PassengerApp.Windows.Count == windows.Length, $"The agent in the repository opened another window: {Folders()}");
        }
        finally
        {
            Gone(client);
            if (beneath is not null)
            {
                Gone(beneath);
            }
            foreach (MainWindow window in PassengerApp.Windows.Reverse().ToList())
            {
                window.ApplySettings(window.Settings with { McpServer = false });
                window.Close();
            }
        }
    }

    /// <summary>An agent's call that has the running Passenger open its folder brings no window forward, none coming in front
    /// meanwhile: a window on the folder that lets no agent in is told the agent at once, and a folder none is on opens in a
    /// window of its own that comes without the keys.</summary>
    private void An_agents_open_brings_no_window_forward_and_one_letting_no_agent_in_says_so()
    {
        string front = Plain("mcp-front-");
        string closedTo = Plain("mcp-no-agents-");
        string fresh = Plain("mcp-fresh-");
        MainWindow person = Ui.OpenFolder(front, languageServer: false);
        MainWindow closed = new() { Width = 1200, Height = 800, StartsLanguageServer = false, AgentsAllowed = false };
        closed.Show();
        closed.OpenFolder(closedTo);
        Ui.Settle();
        PassengerApp.BringForward(person);
        Ui.Settle();
        List<string?> fronted = [];
        void Fronted(object? sender, EventArgs e) => fronted.Add(PassengerApp.Front?.Folder);
        PassengerApp.FrontChanged += Fronted;
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", closedTo])), "the agent attaching on the folder of the window letting no agent in");
        McpClient? other = null;
        try
        {
            CallToolResult refused = Await(Waiting.Apart(() => Result(client, McpTools.IdeWorkspace)), "the call on the folder of the window letting no agent in");
            Ui.Settle();
            Assert.True(refused.IsError == true && fronted.Count == 0 && PassengerApp.Windows.Count == 2,
                $"The agent's call on a folder a window letting no agent in is on was answered {Text(refused)}, bringing forward the windows on {string.Join(", ", fronted)}: {Folders()}");

            other = Await(Waiting.Apart(() => Start(["--mcp-attach", fresh])), "the agent attaching on a folder no window is on");
            Task<CallToolResult> opening = Waiting.Apart(() => Result(other, McpTools.IdeWorkspace));
            WaitFor(() => PassengerApp.Windows.Count == 3, "the running Passenger to open the agent's folder in a window of its own");
            MainWindow opened = PassengerApp.Windows.Single(w => w != person && w != closed);
            AgentAdmissionDialog asked = Admission(opened, "the window opened for the agent to ask to let it in");
            Assert.True(!opened.ShowActivated && fronted.Count == 0,
                $"The window opened for the agent came {(opened.ShowActivated ? "with the keys" : "without the keys")}, bringing forward the windows on {string.Join(", ", fronted)}");
            Press(asked, McpWords.DontAllow.English);
            Assert.True(Await(opening, "the call the person did not let in").IsError, "The call the person did not let in went on");
        }
        finally
        {
            PassengerApp.FrontChanged -= Fronted;
            Gone(client);
            if (other is not null)
            {
                Gone(other);
            }
            foreach (MainWindow window in PassengerApp.Windows.Reverse().ToList())
            {
                window.Close();
            }
        }
    }

    /// <summary>A read under way never looks like the window's end: with the relay's look at its connection meeting a read
    /// (<see cref="McpProxy.MeetReadVariable"/>), an agent's call beside one waiting on the person goes on over the same
    /// connection, the waiting edit's question still shown and its call made once allowed, never cut short as ended.</summary>
    private void A_read_under_way_never_looks_like_the_windows_end()
    {
        string folder = Plain("mcp-read-");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.ApplySettings(window.Settings with { McpServer = true });
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", folder], environment: new() { [McpProxy.MeetReadVariable] = "on" })), "the agent attaching");
        try
        {
            Await(Waiting.Apart(() => Call(client, McpTools.IdeWorkspace)), "the agent's first call");
            Task<CallToolResult> editing = Waiting.Apart(() => Result(client, McpTools.CodeEdit, Note("met"), heard: new Heard()));
            Window asked = Question(window, "the question for the agent's edit");
            Assert.Equal(PathNames.Canonical(folder), Await(Waiting.Apart(() => Call(client, McpTools.IdeWorkspace)), "the call beside the waiting edit").GetProperty("folder").GetString());
            Assert.True(asked.IsVisible && !editing.IsCompleted,
                $"The relay took its connection for ended as its reader took the window's line: the edit's question {(asked.IsVisible ? "shows" : "went")}, the edit {(editing.IsCompleted ? Text(editing.Result) : "waits")}");
            Press(asked, McpWords.AllowUntilClose.English);
            Assert.True(Await(editing, "the edit allowed").IsError != true && File.ReadAllText(Path.Combine(folder, "Notes.txt")) == "notes met\n",
                $"The edit allowed after the call beside it was not made: {File.ReadAllText(Path.Combine(folder, "Notes.txt"))}");
        }
        finally
        {
            window.ApplySettings(window.Settings with { McpServer = false });
            Gone(client);
            window.Close();
        }
    }

    /// <summary>An agent in a worktree inside its repository's folder (as agents make them, under a dot folder) works in a
    /// window on that worktree, a checkout of its own as Passenger's launches take it: never the repository's window, though
    /// its folder holds the worktree's; with none on the worktree the running Passenger opens one, which a second session
    /// there joins.</summary>
    private void An_agent_in_a_worktree_inside_its_repository_works_in_a_window_on_the_worktree_never_the_repositorys()
    {
        string main = PathNames.Canonical(Plain("mcp-repo-"));
        TestGit.Init(main);
        string inside = PathNames.Canonical(Path.Combine(main, ".wt", "x"));
        TestGit.Run(main, "worktree", "add", "-q", "-b", "x", inside);
        MainWindow repository = Ui.OpenFolder(main, languageServer: false);
        repository.ApplySettings(repository.Settings with { McpServer = true });
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", inside])), "the agent in the worktree attaching");
        McpClient? second = null;
        try
        {
            Task<JsonElement> calling = Waiting.Apart(() => Call(client, McpTools.IdeWorkspace));
            WaitFor(() => calling.IsCompleted || PassengerApp.Windows.Count == 2, "the agent in the worktree to join a window");
            Assert.True(PassengerApp.Windows.Count == 2,
                $"The agent in the worktree joined the window on {(calling.IsCompleted ? calling.Result.GetProperty("folder").GetString() : "nothing yet")}, its repository's");
            MainWindow onWorktree = PassengerApp.Windows.Single(w => w != repository);
            Press(Admission(onWorktree, "the window on the worktree to ask to let the agent in"), McpWords.Allow.English);
            Assert.Equal(inside, Await(calling, "the call in the worktree").GetProperty("folder").GetString());
            onWorktree.ApplySettings(onWorktree.Settings with { McpServer = true });

            second = Await(Waiting.Apart(() => Start(["--mcp-attach", inside])), "a second agent in the worktree attaching");
            Assert.Equal(inside, Await(Waiting.Apart(() => Call(second, McpTools.IdeWorkspace)), "the second agent's call").GetProperty("folder").GetString());
            Assert.True(PassengerApp.Windows.Count == 2 && repository.Agents == 0, $"The second agent in the worktree opened another window or joined the repository's: {Folders()}");
        }
        finally
        {
            Gone(client);
            if (second is not null)
            {
                Gone(second);
            }
            foreach (MainWindow window in PassengerApp.Windows.Reverse().ToList())
            {
                window.ApplySettings(window.Settings with { McpServer = false });
                window.Close();
            }
        }
    }

    /// <summary>Allow until Close lets any agent use a tool unasked in its window until it closes, an agent reconnecting
    /// there too, where a new window asks again; Allow Always lets any agent use it in the folder for good, a later window's
    /// too, never another folder's; Settings' Agents page lists it, and once taken back there the tool asks again.</summary>
    private void A_tool_allowed_until_close_or_always_goes_on_unasked_there_alone_until_taken_back()
    {
        string folder = Plain("mcp-allowed-");
        string other = Plain("mcp-not-allowed-");
        MainWindow beside = Ui.OpenFolder(other, languageServer: false);
        beside.ApplySettings(beside.Settings with { McpServer = true });
        List<McpClient> clients = [];
        try
        {
            MainWindow first = Keeping();
            McpClient one = Attach(folder);
            Task<JsonElement> editing = Waiting.Apart(() => Call(one, McpTools.CodeEdit, Note("one")));
            AgentToolDialog asked = DialogButtonsTests.Check((AgentToolDialog)Question(first, "the question for the agent's edit"));
            Button[] answers = [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(asked).OfType<Button>().Where(b => b.IsEffectivelyVisible)];
            Assert.True(answers.Length == 4 && answers.Select(b => Avalonia.VisualExtensions.TranslatePoint(b, default, asked)!.Value.Y).Distinct().Count() == 1,
                $"The question's {answers.Length} answers stand in more than one row: {string.Join(", ", answers.Select(b => b.Content))}");
            Press(asked, McpWords.AllowUntilClose.English);
            Await(editing, "the edit allowed until the window closes");
            Gone(one);
            clients.Remove(one);
            Unasked(first, Attach(folder), McpTools.CodeEdit, Note("two"));
            first.Close();
            Ui.Settle();

            MainWindow second = Keeping();
            McpClient three = Attach(folder);
            Task<JsonElement> again = Waiting.Apart(() => Call(three, McpTools.CodeEdit, Note("three")));
            Press(Question(second, "the question for the edit in a new window"), McpWords.AllowAlways.English);
            Await(again, "the edit allowed always");
            second.Close();
            Ui.Settle();

            MainWindow third = Keeping();
            McpClient four = Attach(folder);
            Unasked(third, four, McpTools.CodeEdit, Note("four"));
            McpClient elsewhere = Attach(other);
            Task<CallToolResult> editingElsewhere = Waiting.Apart(() => Result(elsewhere, McpTools.CodeEdit, Note("other")));
            Press(Question(beside, "the question for the edit in another folder"), McpWords.Deny.English);
            Assert.True(Await(editingElsewhere, "the edit denied in the other folder").IsError, "The edit allowed always in one folder went on in another");

            SettingsDialog settings = DialogButtonsTests.Check(third.ShowSettings());
            settings.Page = SettingsDialog.AgentsPage;
            Ui.Settle();
            Assert.Equal([McpTools.CodeEdit], settings.AllowedTools.Names);
            Ui.Click(settings.AllowedTools.Of(McpTools.CodeEdit)!.Remove, settle: false);
            settings.Ok();
            Ui.Settle();
            Task<JsonElement> asking = Waiting.Apart(() => Call(four, McpTools.CodeEdit, Note("five")));
            Press(Question(third, "the question for the edit taken back in Settings"), McpWords.AllowOnce.English);
            Await(asking, "the edit allowed once after it was taken back");
        }
        finally
        {
            foreach (McpClient client in clients)
            {
                Gone(client);
            }
            foreach (MainWindow open in PassengerApp.Windows.Reverse().ToList())
            {
                open.ApplySettings(open.Settings with { McpServer = false });
                open.Close();
            }
        }

        // A person's window on the folder, keeping its state where the test's windows keep theirs, letting agents in unasked.
        MainWindow Keeping()
        {
            MainWindow window = new() { Width = 1200, Height = 800, StateFolder = OwnState, StartsLanguageServer = false };
            window.Show();
            window.KeepLayout();
            window.KeepSettings();
            window.OpenFolder(folder);
            Ui.Settle();
            window.ApplySettings(window.Settings with { McpServer = true });
            return window;
        }

        McpClient Attach(string on)
        {
            McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", on])), $"an agent attaching on {Path.GetFileName(on)}");
            clients.Add(client);
            return client;
        }
    }

    /// <summary>A folder let in always from one window stays let in when another window's Settings, open since before, take
    /// back a different one: the list merges what each changed.</summary>
    private void A_folder_let_in_always_from_one_window_stays_when_another_windows_settings_take_back_a_different_one()
    {
        string taken = Plain("mcp-taken-");
        string kept = Plain("mcp-kept-");
        MainWindow settingsWindow = new() { Width = 1200, Height = 800, StateFolder = OwnState, StartsLanguageServer = false };
        settingsWindow.Show();
        settingsWindow.KeepLayout();
        settingsWindow.KeepSettings();
        settingsWindow.OpenFolder(taken);
        Ui.Settle();
        settingsWindow.ApplySettings(settingsWindow.Settings with { AgentFolders = [PathNames.Canonical(taken)] });
        MainWindow asking = new() { Width = 1200, Height = 800, StateFolder = OwnState, StartsLanguageServer = false };
        asking.Show();
        asking.KeepLayout();
        asking.KeepSettings();
        asking.OpenFolder(kept);
        Ui.Settle();
        SettingsDialog dialog = DialogButtonsTests.Check(settingsWindow.ShowSettings());
        McpClient client = Await(Waiting.Apart(() => Start(["--mcp-attach", kept])), "the agent attaching");
        try
        {
            dialog.Page = SettingsDialog.AgentsPage;
            Ui.Settle();
            Assert.Equal([PathNames.Canonical(taken)], dialog.AgentFolders.Names);

            Task<JsonElement> letIn = Waiting.Apart(() => Call(client, McpTools.IdeWorkspace));
            AgentAdmissionDialog asked = Admission(asking, "the other window to ask whether the agent may work there");
            Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(asked).OfType<CheckBox>().Single(c => (string?)c.Content == "Always for this folder").IsChecked = true;
            Press(asked, McpWords.Allow.English);
            Await(letIn, "the call let in always");
            Assert.True(asking.AlwaysLetsAgentsIn, "Always for this folder did not keep the folder");

            Ui.Click(dialog.AgentFolders.Of(PathNames.Canonical(taken))!.Remove!, settle: false);
            dialog.Ok();
            Ui.Settle();
            Assert.False(settingsWindow.AlwaysLetsAgentsIn, "The folder Settings took back still lets agents in unasked");
            Assert.True(asking.AlwaysLetsAgentsIn, "The folder the other window let in always while Settings were open was dropped as Settings took back another");
            Assert.Equal([PathNames.Canonical(kept)], settingsWindow.Settings.AgentFolders);
        }
        finally
        {
            dialog.Close();
            Gone(client);
            asking.Close();
            settingsWindow.Close();
        }
    }

    /// <summary>The folders the windows are on, as a failure names them.</summary>
    private static string Folders() => string.Join(", ", PassengerApp.Windows.Select(w => w.Folder ?? "none"));

    /// <summary>An edit of Notes.txt, as <see cref="McpRig.Plain"/> writes it, that adds a word.</summary>
    private static Dictionary<string, object?> Note(string word) => new() { ["path"] = "Notes.txt", ["oldText"] = "notes", ["newText"] = $"notes {word}" };

    /// <summary>The process a window's socket is named for (<c>PID-WINDOW.sock</c>).</summary>
    private static int McpHostProcess(string socket) => int.Parse(Path.GetFileNameWithoutExtension(socket).Split('-')[0], System.Globalization.CultureInfo.InvariantCulture);
}
