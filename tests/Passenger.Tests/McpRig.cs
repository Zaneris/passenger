using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>What the MCP test classes share, an agent's side of them: Passengers started as its server (<c>--mcp</c>, or
/// <c>--mcp-attach</c> joining a person's window, which asks before it lets the agent in and before its first change), the
/// SDK's own client to them, the window's questions answered, a state folder of the test's own (<see cref="OwnState"/>),
/// the restored Sum project a class given RestoredFolders takes as a test first names it, and the folders a test made,
/// removed once the Passengers that worked in them have gone. Every exchange with Passenger has a time limit, and one that
/// runs out or fails ends the test naming it and quoting what Passenger said meanwhile.</summary>
public abstract class McpRig : IDisposable
{
    /// <summary>What names an installed Passenger for the agents to start in place of the build's.</summary>
    [IdentifierHome]
    public const string ExecutableVariable = "PASSENGER_EXECUTABLE";

    /// <summary>The build's, beside the tests, or an installed copy that <see cref="ExecutableVariable"/> names: CI's
    /// installer job has an agent debug through the Passenger its Windows installer installed.</summary>
    private static readonly string Passenger = Environment.GetEnvironmentVariable(ExecutableVariable) is { Length: > 0 } installed
        ? installed
        : Product.Program;

    private readonly RestoredFolders? folders;
    private string? sum;
    private readonly List<string> errors = [];
    private readonly List<Process> passengers = [];
    private readonly List<string> made = [];
    private readonly List<string> states = [];

    protected McpRig()
    {
    }

    protected McpRig(RestoredFolders folders) => this.folders = folders;

    /// <summary>A state folder of the test's own: its own Passengers' (a joining agent's is the run's, where the windows'
    /// sockets are) and that of a window the test gives it to.</summary>
    protected string OwnState { get; } = TestFolders.Create("agents-");

    /// <summary>The test's own Sum project, restored, taken as a test first names it: most of the tests work in folders of
    /// their own and take none. A window test takes it here, on the UI thread; a test with no window takes it first
    /// (<see cref="TakeFolderAsync"/>).</summary>
    protected string Folder => sum ??= Folders.Take("mcp-", WriteSum);

    /// <summary>Takes the test's own Sum project (<see cref="Folder"/>) for a test with no window, off the UI thread.</summary>
    protected async Task<string> TakeFolderAsync() => sum ??= await Folders.TakeAsync("mcp-", WriteSum);

    /// <summary>Captures the initial Program.cs and Helper.cs of the restored Sum project.</summary>
    protected (string Program, string Helper) SnapshotSum() =>
        (File.ReadAllText(Path.Combine(Folder, "Program.cs")), File.ReadAllText(Path.Combine(Folder, "Helper.cs")));

    /// <summary>Resets top-level source files in <see cref="Folder"/> back to Sum defaults and writes <paramref name="files"/>.</summary>
    protected void ResetSum(string program, string helper, params (string Name, string Text)[] files)
    {
        HashSet<string> kept = new(StringComparer.OrdinalIgnoreCase) { "Program.cs", "Helper.cs" };
        foreach ((string name, _) in files)
        {
            kept.Add(name);
        }
        foreach (string existing in Directory.GetFiles(Folder, "*.cs"))
        {
            if (!kept.Contains(Path.GetFileName(existing)))
            {
                File.Delete(existing);
            }
        }
        WriteIfChanged("Program.cs", program);
        WriteIfChanged("Helper.cs", helper);
        foreach ((string name, string text) in files)
        {
            WriteIfChanged(name, text);
        }
    }

    /// <summary>Writes a file in <see cref="Folder"/> only when its text differs from disk.</summary>
    private void WriteIfChanged(string name, string text)
    {
        string path = Path.Combine(Folder, name);
        if (!File.Exists(path) || File.ReadAllText(path) != text)
        {
            Write(name, text);
        }
    }

    private RestoredFolders Folders => folders ?? throw new InvalidOperationException($"{GetType().Name} takes no Sum project: its fixture is not RestoredFolders");

    private static string WriteSum(string project)
    {
        File.WriteAllText(Path.Combine(project, "Sum.csproj"),
            TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
        File.WriteAllText(Path.Combine(project, "Program.cs"),
            "int total = 0;\nfor (int i = 1; i <= 3; i++)\n{\n    total += Helper.Twice(i);\n}\nConsole.WriteLine($\"total {total}\");\nthrow new InvalidOperationException(\"the end\");\n");
        File.WriteAllText(Path.Combine(project, "Helper.cs"),
            "static class Helper\n{\n    public static int Twice(int value)\n    {\n        int unused = 1;\n        return value * 2;\n    }\n}\n");
        return project;
    }

    /// <summary>A folder a test made for itself, removed with the test once the Passengers that worked in it have gone.</summary>
    protected void DeleteAtEnd(string folder) => made.Add(folder);

    /// <summary>Another state folder of the test's own, for a Passenger that starts with nothing kept, let go of with the
    /// test as <see cref="OwnState"/> is.</summary>
    protected string FreshState()
    {
        string state = TestFolders.Create("agents-");
        states.Add(state);
        return state;
    }

    /// <summary>Settings the person kept, which the test's own Passengers read as they start: a program's path among them,
    /// which ide_set refuses an agent.</summary>
    protected void KeepSettings(System.Text.Json.Nodes.JsonObject settings)
    {
        settings["version"] = global::Passenger.App.Settings.AppSettings.Upgrades.Count;
        File.WriteAllText(Path.Combine(OwnState, StateStore.SettingsFile), settings.ToJsonString());
    }

    /// <summary>The person's own state as a Passenger given a home of the test's finds it, and the environment that gives it
    /// that home: where Passenger and the engines' plugins keep the person's state with no PASSENGER_SETTINGS, which names
    /// it here as it names every state of the run's, so the person's own is never read.</summary>
    protected static (string State, Dictionary<string, string?> Environment) PersonsStateIn(string home)
    {
        string state = OperatingSystem.IsWindows() ? Path.Combine(home, "AppData", "Local", "Passenger")
            : OperatingSystem.IsMacOS() ? Path.Combine(home, "Library", "Application Support", "Passenger") : Path.Combine(home, ".local", "share", "Passenger");
        return (state, new()
        {
            ["HOME"] = home,
            ["XDG_DATA_HOME"] = Path.Combine(home, ".local", "share"),
            ["LOCALAPPDATA"] = Path.Combine(home, "AppData", "Local"),
            [StateStore.Variable] = state,
        });
    }

    /// <summary>The Passenger the test started last.</summary>
    protected Process LastPassenger()
    {
        lock (passengers)
        {
            return passengers[^1];
        }
    }

    public virtual void Dispose()
    {
        List<Process> spawned;
        lock (passengers)
        {
            spawned = [.. passengers];
        }
        foreach (Process passenger in spawned)
        {
            EndInput(passenger);
        }
        TimeSpan waitLimit = MainWindow.EndLimit + TimeSpan.FromSeconds(5).Scaled();
        if (spawned.Count > 1)
        {
            ApartScheduler.ForEach("mcp dispose", spawned, 0, CancellationToken.None, passenger =>
            {
                if (!passenger.WaitForExit(waitLimit))
                {
                    ChildProcesses.Kill(passenger);
                }
                passenger.Dispose();
            });
        }
        else if (spawned.Count == 1)
        {
            Process passenger = spawned[0];
            if (!passenger.WaitForExit(waitLimit))
            {
                ChildProcesses.Kill(passenger);
            }
            passenger.Dispose();
        }
        if (sum is not null)
        {
            TestFolders.Delete(sum);
        }
        // The folders of the test's state in the person's own temporary folder: its agents' sockets, its language servers' and the SDK's temporary folders.
        UserTemporary.LetGoOf([.. new[] { OwnState }.Concat(states).SelectMany(state => new[] { state, Path.Combine(state, "cache") })]);
        foreach (string state in states.Prepend(OwnState))
        {
            TestFolders.Delete(state);
        }
        foreach (string folder in made)
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>Longer than any one exchange may take, for a wait on an agent's calls, whose own limits fail first and
    /// name the call.</summary>
    protected static readonly TimeSpan AgentLimit = TimeSpan.FromMinutes(6).Scaled();

    protected static CancellationToken Cancel => TestContext.Current.CancellationToken;

    protected static string ProcessId => Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The debugger engine's log of what Passenger debugs, which a failed call quotes.</summary>
    protected string EngineLog => Path.Combine(OwnState, "engine.log");

    /// <summary>Passenger started as an agent's MCP server (<see cref="StartPassenger"/>), and the agent's client to it.</summary>
    protected Task<McpClient> Start(IList<string> arguments, string? workingDirectory = null, Dictionary<string, string?>? environment = null, string? protocol = null,
        bool languageServer = true, string? executable = null) =>
        Connect(StartPassenger(arguments, workingDirectory, environment, languageServer, executable), arguments, protocol);

    /// <summary>Passenger started as the IDE starts a child, with a state folder of the test's own for its log (or, joining
    /// a window, the run's, where the windows' sockets are), the engine's log and any other change to the environment (null
    /// takes a variable away), its standard error kept; an <c>--mcp</c> Passenger whose agent asks nothing of C# starts no C#
    /// language server (<paramref name="languageServer"/>). Not the SDK's process transport, whose tree kill can hang this
    /// process. The agent going closes its input; <see cref="Dispose"/> ends the rest.</summary>
    protected Process StartPassenger(IList<string> arguments, string? workingDirectory = null, Dictionary<string, string?>? environment = null, bool languageServer = true,
        string? executable = null)
    {
        ProcessStartInfo start = ChildProcesses.Command(executable ?? Passenger, arguments, workingDirectory);
        start.Environment[StateStore.Variable] = arguments.Contains("--mcp-attach") ? TestRun.Settings : OwnState;
        start.Environment[global::Passenger.Dap.AdapterEnvironment.EngineLogVariable] = EngineLog;
        if (!languageServer)
        {
            start.Environment[McpHost.LanguageServerVariable] = "off";
        }
        foreach ((string name, string? value) in environment ?? new())
        {
            if (value is null)
            {
                start.Environment.Remove(name);
            }
            else
            {
                start.Environment[name] = value;
            }
        }
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        Process passenger = ChildProcesses.Start(start);
        IdeErrors.Observe(ChildProcesses.Hear(passenger, errors: line =>
        {
            lock (errors)
            {
                errors.Add(line);
            }
        }));
        lock (passengers)
        {
            passengers.Add(passenger);
        }
        return passenger;
    }

    /// <summary>An agent's client to a Passenger this test started, over its standard input and output, asking for the
    /// protocol version given (the SDK's latest else). Its probe of the latest waits as long as the start may, since one given
    /// up while the server answers it leaves the initialize it falls back to refused.</summary>
    protected Task<McpClient> Connect(Process passenger, IList<string> arguments, string? protocol = null) =>
        Exchange($"Starting passenger {string.Join(' ', arguments)}", TimeSpan.FromMinutes(1),
            cancel => McpClient.CreateAsync(new PassengerTransport(passenger), new McpClientOptions
            {
                ClientInfo = Agent,
                ProtocolVersion = protocol,
                InitializationTimeout = TimeSpan.FromMinutes(1).Scaled(),
                DiscoverProbeTimeout = Timeout.InfiniteTimeSpan,
            }, cancellationToken: cancel));

    /// <summary>The agent as its client names itself, which a window asking to let it in shows the person.</summary>
    private static readonly Implementation Agent = new() { Name = "test-agent", Title = "Test Agent", Version = "1.0" };

    /// <summary>The SDK's stream transport over a Passenger's input and output; the agent going closes the input, and
    /// Passenger ends on its own. What it tells a Passenger that has gone (killed, as a test may) is dropped: the SDK sends a
    /// call's cancellation unawaited, and its failure would be the next window test's caught error.</summary>
    private sealed class PassengerTransport(Process passenger) : IClientTransport
    {
        public string Name => "passenger";

        public async Task<ITransport> ConnectAsync(CancellationToken cancellationToken = default) =>
            new Session(new PeerTransport(await new StreamClientTransport(passenger.StandardInput.BaseStream, passenger.StandardOutput.BaseStream).ConnectAsync(cancellationToken)), passenger);

        private sealed class Session(ITransport inner, Process passenger) : ITransport
        {
            public string? SessionId => inner.SessionId;

            public System.Threading.Channels.ChannelReader<JsonRpcMessage> MessageReader => inner.MessageReader;

            public Task SendMessageAsync(JsonRpcMessage message, CancellationToken cancellationToken = default) => inner.SendMessageAsync(message, cancellationToken);

            public async ValueTask DisposeAsync()
            {
                await inner.DisposeAsync();
                EndInput(passenger);
            }
        }
    }

    /// <summary>Closes a Passenger's input, which ends it as an agent going does; one that has gone already is left.</summary>
    protected static void EndInput(Process passenger)
    {
        try
        {
            passenger.StandardInput.Close();
        }
        catch (Exception gone) when (gone is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // It had gone, its pipe with it.
        }
    }

    /// <summary>What a server tells its agent as it connects, held to what an agent reads of it: whole within the characters
    /// Claude Code keeps, and naming the tools that mean something only beside a person (<see cref="McpTools.AttachedOnly"/>)
    /// where <paramref name="attached"/> alone.</summary>
    protected static string Told(McpClient client, bool attached)
    {
        const int Kept = 4096;
        string told = client.ServerInstructions ?? string.Empty;
        Assert.True(told.Length is > 0 and <= Kept, $"The instructions of an agent {(attached ? "beside a person" : "with a Passenger of its own")} are {told.Length} characters, "
            + $"of which Claude Code keeps {Kept}, so its agent never reads: {(told.Length > Kept ? told[Kept..] : "any, as there are none")}");
        Assert.True(McpTools.AttachedOnly.All(tool => told.Contains(tool, StringComparison.Ordinal) == attached),
            $"The instructions of an agent {(attached ? "beside a person leave out" : "with a Passenger of its own name")} a tool only a person's window has: {told}");
        return told;
    }

    /// <summary>A window over a folder whose person has let agents in; with no C# language server for a test whose agent
    /// asks nothing of C# code.</summary>
    protected static MainWindow AgentsWindow(string at, bool languageServer = true)
    {
        MainWindow window = Ui.OpenFolder(at, languageServer: languageServer);
        window.ApplySettings(window.Settings with { McpServer = true });
        Assert.True(window.AgentSocket is not null, $"The window does not listen for agents: {window.Status}");
        return window;
    }

    /// <summary>The windows' sockets for agents, in the run's state's socket folder (<see cref="TestRun"/>), not the person's.</summary>
    protected static string[] Sockets() =>
        Directory.Exists(global::Passenger.App.Mcp.McpHost.SocketFolder) ? Directory.GetFiles(global::Passenger.App.Mcp.McpHost.SocketFolder, "*.sock") : [];

    protected string[] Errors()
    {
        lock (errors)
        {
            return [.. errors];
        }
    }

    /// <summary>The id a program Passenger started wrote to a file in the folder; a wait that runs out says what Passenger
    /// said meanwhile.</summary>
    protected async Task<int> WrittenId(string file, string what)
    {
        try
        {
            return await Processes.WrittenIdAsync(Path.Combine(Folder, file), what);
        }
        catch (TimeoutException waited)
        {
            throw new TimeoutException(waited.Message + Said(), waited);
        }
    }

    /// <summary>A task's result once done, the window's loop running meanwhile, since the agent's calls are answered on it.</summary>
    protected T Await<T>(Task<T> task, string what)
    {
        WaitFor(() => task.IsCompleted, what, AgentLimit);
        return task.IsCompleted ? task.GetAwaiter().GetResult() : throw new InvalidOperationException($"The wait for {what} came back before it ended");
    }

    /// <summary><see cref="Ui.WaitFor"/>, failing with what Passenger said meanwhile.</summary>
    protected void WaitFor(Func<bool> condition, string what, TimeSpan? limit = null)
    {
        try
        {
            Ui.WaitFor(condition, what, limit);
        }
        catch (TimeoutException waited)
        {
            throw new TimeoutException(waited.Message + Said(), waited);
        }
    }

    /// <summary>The window's question to the person on an agent's behalf, once it is asked: whether a tool's call may go on
    /// (<see cref="AgentToolDialog"/>), or another folder open.</summary>
    protected Avalonia.Controls.Window Question(MainWindow window, string what)
    {
        WaitFor(() => Questions(window).Any(), what);
        return Questions(window).Single();
    }

    /// <summary>The questions the window asks the person on an agent's behalf: a tool's call, or another folder opened.</summary>
    protected static IEnumerable<Avalonia.Controls.Window> Questions(MainWindow window) =>
        window.OwnedWindows.Where(w => w is AgentToolDialog or ConfirmDialog);

    /// <summary>An agent's call the window first asks the person about, its question saying what the tool would do; allowed
    /// until the window closes, the call's answer.</summary>
    protected JsonElement Asked(MainWindow window, McpClient client, [IdentifierOf(typeof(McpTools))] string tool, Dictionary<string, object?>? arguments = null)
    {
        Task<JsonElement> calling = Waiting.Apart(() => Call(client, tool, arguments));
        Avalonia.Controls.Window asked = Question(window, $"the question for the agent's {tool}");
        Assert.True(asked.Title == WantsTo(tool), $"The question for the agent's {tool} said: {string.Join(" | ", Texts(asked))}");
        Press(asked, McpWords.AllowUntilClose.English);
        return Await(calling, $"the agent's {tool}");
    }

    /// <summary>The title of the question whether the rig's agent may use a tool: what the tool would do, by the kind of work asked
    /// of one that does several.</summary>
    protected static string WantsTo([IdentifierOf(typeof(McpTools))] string tool, string? kind = null) =>
        McpWords.WantsTo(Words.Verbatim(Agent.Title!), ToolsInWords.Does(kind is null ? tool : $"{tool} {kind}")!).English;

    /// <summary>An agent's call answered without a question to the person.</summary>
    protected JsonElement Unasked(MainWindow window, McpClient client, [IdentifierOf(typeof(McpTools))] string tool, Dictionary<string, object?>? arguments = null) =>
        Unasked(window, tool, Waiting.Apart(() => Call(client, tool, arguments)));

    /// <summary>An agent's call answered without a question to the person, its answer whole, an error's included.</summary>
    protected CallToolResult UnaskedResult(MainWindow window, McpClient client, [IdentifierOf(typeof(McpTools))] string tool, Dictionary<string, object?>? arguments = null) =>
        Unasked(window, tool, Waiting.Apart(() => Result(client, tool, arguments)));

    private T Unasked<T>(MainWindow window, string tool, Task<T> calling)
    {
        WaitFor(() => calling.IsCompleted || Questions(window).Any(), $"the agent's {tool}", AgentLimit);
        Assert.True(!Questions(window).Any(),
            $"The agent's {tool} asked the person: {string.Join(" | ", Questions(window).SelectMany(Texts))}");
        return Await(calling, $"the agent's {tool}");
    }

    /// <summary>The words a dialog shows, as read: a value broken between its parts (a file's name at its dot) whole.</summary>
    protected static string[] Texts(Avalonia.Controls.Window dialog) =>
        [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog).OfType<Avalonia.Controls.TextBlock>()
            .Select(t => (t.Text ?? string.Empty).Replace(TrimmedTip.PartBreak.ToString(), string.Empty, StringComparison.Ordinal))];

    protected static void Press(Avalonia.Controls.Window dialog, string button)
    {
        Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog).OfType<Avalonia.Controls.Button>().First(b => (string?)b.Content == button));
    }

    /// <summary>A tool's answer, read as the JSON it is, before the words saying what it left out or is not of; a tool's
    /// error fails the test with its words and what Passenger said meanwhile.</summary>
    protected async Task<JsonElement> Call(McpClient client, [IdentifierOf(typeof(McpTools))] string tool, Dictionary<string, object?>? arguments = null)
    {
        CallToolResult result = await Result(client, tool, arguments);
        string text = Text(result);
        if (result.IsError == true)
        {
            Assert.Fail($"{tool} failed: {text}{Said()}");
        }
        if (result.Content is [TextContentBlock { Text: ['[' or '{', ..] json }, TextContentBlock, ..])
        {
            text = json;
        }
        if (text.StartsWith('[') || text.StartsWith('{'))
        {
            try
            {
                using JsonDocument read = JsonDocument.Parse(text);
                return read.RootElement.Clone();
            }
            catch (JsonException)
            {
                // Words that begin with a bracket, as a terminal's screen does under a prompt like "[me@host ~]$".
            }
        }
        // A tool that answers in words (stop's "Stopped") is a JSON string of them.
        return JsonSerializer.SerializeToElement(text);
    }

    /// <summary>A tool's whole result, an error's included, within the time the tool may take, or until the test gives up
    /// on it; with <paramref name="heard"/>, the call asks for progress and keeps what it is told.</summary>
    protected Task<CallToolResult> Result(McpClient client, [IdentifierOf(typeof(McpTools))] string tool, Dictionary<string, object?>? arguments = null, CancellationTokenSource? giveUp = null, Heard? heard = null) =>
        Exchange($"The {tool} call", Limit(tool, arguments), cancel => client.CallToolAsync(tool, arguments, heard, cancellationToken: cancel).AsTask(), giveUp, heard);

    /// <summary>The progress an agent's call was told, as the SDK hands it over, on any thread.</summary>
    protected sealed class Heard : IProgress<ModelContextProtocol.ProgressNotificationValue>
    {
        /// <summary>Every progress the agent's session is told from here, kept also when its client hands it over after
        /// the answer to the call it was told of, which a call's own <see cref="Heard"/> no longer hears.</summary>
        public static IAsyncDisposable All(McpClient client, Heard heard) =>
            client.RegisterNotificationHandler(NotificationMethods.ProgressNotification, (notification, _) =>
            {
                if (notification.Params?.Deserialize<ProgressNotificationParams>(ModelContextProtocol.McpJsonUtilities.DefaultOptions) is { } progress)
                {
                    heard.Report(progress.Progress);
                }
                return ValueTask.CompletedTask;
            });

        private readonly List<ModelContextProtocol.ProgressNotificationValue> told = [];

        public IReadOnlyList<ModelContextProtocol.ProgressNotificationValue> Told
        {
            get
            {
                lock (told)
                {
                    return [.. told];
                }
            }
        }

        public void Report(ModelContextProtocol.ProgressNotificationValue value)
        {
            lock (told)
            {
                told.Add(value);
            }
        }

        /// <summary>What it was told, as a failure quotes it.</summary>
        public override string ToString() => Told.Count == 0 ? "nothing" : string.Join(" | ", Told.Select(t => $"{t.Progress}: {t.Message}"));

        /// <summary>The last of the different things it was told, as a call that never answered quotes them.</summary>
        public string Last(int count)
        {
            List<string> said = [];
            foreach (string message in Told.Select(t => t.Message ?? string.Empty).Where(m => said.Count == 0 || said[^1] != m))
            {
                said.Add(message);
            }
            return said.Count == 0 ? "nothing" : string.Join(" | ", said.TakeLast(count));
        }
    }

    /// <summary>A tool call the agent gives up on as the protocol has it: sent under an id of its own, and on giving up a
    /// "cancelled" notification naming that id. The SDK's own call can drop that notification (1 in 200 under load), leaving
    /// the window waiting. With <paramref name="progress"/> it asks for progress, which <see cref="Heard.All"/> hears.</summary>
    protected static async Task<CallToolResult> CallGivingUp(McpClient client, [IdentifierOf(typeof(McpTools))] string tool, Dictionary<string, object?> arguments, CancellationToken giveUp,
        bool progress = false)
    {
        RequestId id = new($"given-up-{Guid.NewGuid():N}");
        CallToolRequestParams call = new()
        {
            Name = tool,
            Arguments = arguments.ToDictionary(a => a.Key, a => JsonSerializer.SerializeToElement(a.Value, ModelContextProtocol.McpJsonUtilities.DefaultOptions)),
        };
        if (progress)
        {
            call.Meta = new System.Text.Json.Nodes.JsonObject { ["progressToken"] = id.ToString() };
        }
        Task<CallToolResult> answer = client.SendRequestAsync<CallToolRequestParams, CallToolResult>(RequestMethods.ToolsCall, call, requestId: id).AsTask();
        try
        {
            return await answer.WaitAsync(giveUp);
        }
        catch (OperationCanceledException) when (giveUp.IsCancellationRequested)
        {
            // Sending it also ends the SDK's wait for the answer that will not come.
            await client.SendNotificationAsync(NotificationMethods.CancelledNotification, new CancelledNotificationParams { RequestId = id });
            throw;
        }
    }

    /// <summary>How long a tool may take before the test calls it hung: minutes for one that builds first (a Migrations
    /// command's ide_action among them); for one that asks the language server, longer than the 120 s Passenger waits for it
    /// to load the folder, so its own words come back; a minute for any other.</summary>
    protected static TimeSpan Limit([IdentifierOf(typeof(McpTools))] string tool, Dictionary<string, object?>? arguments = null) => tool switch
    {
        McpTools.ProjectBuild or McpTools.DebugStart or McpTools.RunStart or McpTools.TestRun or McpTools.RunProfile or McpTools.NugetInstall => TimeSpan.FromMinutes(5),
        McpTools.IdeAction when arguments?.GetValueOrDefault("action") is string action && Builds.Contains(action) => TimeSpan.FromMinutes(5),
        McpTools.CodeProblems or McpTools.CodeSymbol or McpTools.CodeDefinition or McpTools.CodeUsages or McpTools.CodeRename or McpTools.CodeFixes
            or McpTools.CodeApplyFix or McpTools.CodeFindSymbol or McpTools.CodeOutline or McpTools.CodeRefactor => TimeSpan.FromMinutes(3),
        _ => TimeSpan.FromMinutes(1),
    };

    /// <summary>The actions whose ide_action builds before it runs: each Migrations command, which builds the project and its
    /// startup project and then runs dotnet ef.</summary>
    private static readonly HashSet<string> Builds =
    [
        AppActions.MigrationsRefresh, AppActions.AddMigration, AppActions.RemoveLastMigration, AppActions.UpdateDatabase,
        AppActions.UpdateDatabaseTo, AppActions.ScriptMigrations, AppActions.BundleMigrations,
    ];

    /// <summary>One exchange with Passenger, given up after a limit: one that runs out of time or fails ends the test naming
    /// it, with what Passenger said meanwhile, so a hang fails saying why rather than stopping the run in silence.</summary>
    protected async Task<T> Exchange<T>(string what, TimeSpan limit, Func<CancellationToken, Task<T>> exchange, CancellationTokenSource? giveUp = null, Heard? heard = null)
    {
        CancellationToken given = giveUp?.Token ?? default;
        using CancellationTokenSource timer = CancellationTokenSource.CreateLinkedTokenSource(Cancel, given);
        limit = limit.Scaled();
        timer.CancelAfter(limit);
        try
        {
            return await exchange(timer.Token);
        }
        catch (Exception error) when (!Cancel.IsCancellationRequested && !given.IsCancellationRequested
            && (error is TimeoutException || (error is OperationCanceledException && timer.IsCancellationRequested)))
        {
            string told = heard is null ? string.Empty : $"\nWhat the call was told to say, last: {heard.Last(5)}";
            throw new TimeoutException($"{what} had no answer in {limit.TotalSeconds:0} s.{told}{Said()}{Stacks()}", error);
        }
        catch (Exception error) when (!Cancel.IsCancellationRequested && !given.IsCancellationRequested)
        {
            throw new InvalidOperationException($"{what} failed: {error.Message}{Said()}", error);
        }
    }

    /// <summary>Where the managed threads of the Passenger the test started last stood, as a call it never answered says, or
    /// how it ended where it had: a call to a Passenger gone waits out its limit, its client never told.</summary>
    private string Stacks()
    {
        Process? last;
        lock (passengers)
        {
            last = passengers.Count == 0 ? null : passengers[^1];
        }
        if (last is null)
        {
            return string.Empty;
        }
        if (DotnetProcesses.Runs(last))
        {
            return ManagedStacks.Describe("Where Passenger's threads were", last.Id);
        }
        last.WaitForExit();
        // .NET gives a child a signal ended on macOS and Linux 128 and the signal's number.
        return $"\nPassenger (process {last.Id}) had ended, with exit code {last.ExitCode}"
            + (!OperatingSystem.IsWindows() && last.ExitCode > 128 ? $", by signal {last.ExitCode - 128}" : string.Empty);
    }

    /// <summary>What Passenger said before something went wrong: its standard error, and the end of its log, of its C#
    /// language server's and of the debugger engine's, which on a machine nobody can watch (CI's) are all there is to go by.</summary>
    protected string Said()
    {
        string[] written = Errors();
        return $"\nPassenger's standard error:{(written.Length == 0 ? " nothing" : "\n  " + string.Join("\n  ", written.TakeLast(40)))}"
            + Tail("Passenger's log", Path.Combine(OwnState, "logs", "passenger.log"), 20)
            + ServerTold()
            // An attached agent's window and proxy keep the run's own state, not the test's.
            + Tail("The run's Passenger log", Path.Combine(TestRun.Settings, "logs", "passenger.log"), 20)
            + Tail("The run's MCP log", Path.Combine(TestRun.Settings, "logs", "mcp.log"), 30)
            + Tail("The debugger engine's log", EngineLog, 30);

        static string Tail(string name, string path, int lines)
        {
            try
            {
                // Shared, since its writer may still have it open, which Windows otherwise refuses a reader.
                using StreamReader reader = new(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                return $"\n{name} ends:\n  {string.Join("\n  ", reader.ReadToEnd().TrimEnd().Split('\n').TakeLast(lines))}";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }
    }

    /// <summary>The newest C# language server's log of the test's own state: when it was told of files changed on disk and
    /// what it registered to hear of, then its last lines; nothing where no server started.</summary>
    private string ServerTold()
    {
        string folder = Path.Combine(OwnState, "logs", "roslyn");
        if (!Directory.Exists(folder) || Directory.EnumerateFiles(folder, "server-*.log").Order(StringComparer.Ordinal).LastOrDefault() is not { } log)
        {
            return string.Empty;
        }
        // Shared, as the server's Passenger may still be writing it.
        string[] lines = Ui.Shared(log).TrimEnd().Split('\n');
        string[] told = [.. lines.Where(l => l.Contains("Told the server", StringComparison.Ordinal) || l.Contains("watched for the server", StringComparison.Ordinal)
            || l.Contains("otherwise than the disk", StringComparison.Ordinal)).TakeLast(20)];
        return $"\nThe C# language server's log ({Path.GetFileName(log)}), of files told and watched:\n  {(told.Length == 0 ? "nothing" : string.Join("\n  ", told))}"
            + $"\nThe C# language server's log ends:\n  {string.Join("\n  ", lines.TakeLast(15))}";
    }

    protected static string? Local(JsonElement stop, string name) =>
        stop.GetProperty("locals").EnumerateArray().FirstOrDefault(l => l.GetProperty("name").GetString() == name) is { ValueKind: JsonValueKind.Object } local
            ? local.GetProperty("value").GetString()
            : null;

    protected void Write(string relative, string text) => TestFolders.Write(Folder, relative, text);

    /// <summary>A working tree under a folder (work), one commit in and Notes.txt changed since, whose origin is a bare
    /// repository beside it (remote.git) that refuses every push when <paramref name="refusing"/>, its pre-receive hook
    /// saying why.</summary>
    protected static async Task<string> RepositoryAsync(string root, bool refusing)
    {
        string remote = Path.Combine(root, "remote.git");
        string work = Path.Combine(root, "work");
        Directory.CreateDirectory(work);
        await TestGit.RunAsync(root, "init", "-q", "--bare", remote);
        if (refusing)
        {
            string hook = Path.Combine(remote, "hooks", "pre-receive");
            File.WriteAllText(hook, "#!/bin/sh\necho 'pushes are closed here' >&2\nexit 1\n");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
        File.WriteAllText(Path.Combine(work, "Notes.txt"), "one\ntwo\nthree\n");
        await TestGit.InitAsync(work);
        await TestGit.RunAsync(work, "remote", "add", "origin", remote);
        File.WriteAllText(Path.Combine(work, "Notes.txt"), "one\n2\nthree\n");
        return work;
    }

    /// <summary><see cref="RepositoryAsync"/> from the UI thread (a window test's body), git run on the thread pool and
    /// waited for with the window's loop running, never for its work to land.</summary>
    protected static string Repository(string root, bool refusing) =>
        Ui.AwaitPumped(Waiting.Apart(() => RepositoryAsync(root, refusing)), $"the repositories made under {root}", TimeSpan.FromMinutes(5));

    /// <summary>A folder of the test's own with one text file, which opens with no language server to wait for.</summary>
    protected string Plain(string name)
    {
        string made = TestFolders.Create(name);
        File.WriteAllText(Path.Combine(made, "Notes.txt"), "notes\n");
        DeleteAtEnd(made);
        return made;
    }

    /// <summary>The Passengers a process has started that run now: those it started, at any depth, that are its own program,
    /// one ended that Linux lists until its last thread has gone left out, as <see cref="Processes.IsRunning"/> has it.</summary>
    protected static int[] Started(Process proxy)
    {
        string name = proxy.ProcessName;
        return [.. Processes.Descendants(proxy.Id).Where(id =>
        {
            try
            {
                using Process child = Process.GetProcessById(id);
                return child.ProcessName == name && Processes.IsRunning(id);
            }
            catch (Exception gone) when (gone is ArgumentException or InvalidOperationException)
            {
                return false;
            }
        })];
    }

    /// <summary>The window's question whether an agent may work there, once asked, held to the dialogs' rules.</summary>
    protected AgentAdmissionDialog Admission(MainWindow window, string what)
    {
        WaitFor(() => window.OwnedWindows.OfType<AgentAdmissionDialog>().Any(d => d.IsVisible), what);
        return DialogButtonsTests.Check(window.OwnedWindows.OfType<AgentAdmissionDialog>().Single(d => d.IsVisible));
    }

    /// <summary>The agent's session ended, the window's loop running meanwhile.</summary>
    protected void Gone(McpClient client) => Await(Waiting.Apart(async () =>
    {
        await client.DisposeAsync();
        return true;
    }), "the agent going");

    /// <summary>Waits off the UI thread for a condition, failing with what Passenger said meanwhile.</summary>
    protected async Task Until(Func<bool> condition, string what)
    {
        TimeSpan limit = TimeSpan.FromMinutes(2);
        if (!await Waiting.UntilAsync(condition, limit, Cancel, TimeSpan.FromMilliseconds(20)))
        {
            throw new TimeoutException($"Waited {limit.Scaled().TotalSeconds} s for {what}.{Said()}");
        }
    }

    /// <inheritdoc cref="Until(Func{bool}, string)"/>
    protected async Task Until(Func<Task<bool>> condition, string what)
    {
        TimeSpan limit = TimeSpan.FromMinutes(2);
        if (!await Waiting.UntilAsync(condition, limit, Cancel, TimeSpan.FromMilliseconds(20)))
        {
            throw new TimeoutException($"Waited {limit.Scaled().TotalSeconds} s for {what}.{Said()}");
        }
    }

    /// <summary>A tool's path, line and column (from 1) just after the first <paramref name="after"/> in a file's text.</summary>
    protected static Dictionary<string, object?> At(string text, string path, string after)
    {
        int at = text.IndexOf(after, StringComparison.Ordinal);
        Assert.True(at >= 0, $"{path} has no {after}");
        at += after.Length;
        int line = text[..at].Count(c => c == '\n');
        int column = at - (text.LastIndexOf('\n', at - 1) + 1);
        return new() { ["path"] = path, ["line"] = line + 1, ["column"] = column + 1 };
    }

    /// <summary>What a tool answered in words, or an error's words.</summary>
    protected static string Text(JsonElement answer) => answer.ValueKind == JsonValueKind.String ? answer.GetString()! : answer.GetRawText();

    protected static string Text(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text));

    /// <summary>usages' places listed, each file's "line:column text" read apart, in the answer's order; a file only counted
    /// (the answer held to its limit) lists none, read on through within.</summary>
    protected static IReadOnlyList<(string Path, int Line, int Column, string Text)> Used(JsonElement usages) =>
        [.. usages.GetProperty("files").EnumerateArray().Where(file => file.TryGetProperty("places", out _)).SelectMany(file => file.GetProperty("places").EnumerateArray().Select(place =>
        {
            string said = place.GetString()!;
            int space = said.IndexOf(' ', StringComparison.Ordinal);
            string[] at = (space < 0 ? said : said[..space]).Split(':');
            return (file.GetProperty("path").GetString()!, int.Parse(at[0], System.Globalization.CultureInfo.InvariantCulture),
                int.Parse(at[1], System.Globalization.CultureInfo.InvariantCulture), space < 0 ? string.Empty : said[(space + 1)..]);
        }))];

    /// <summary>Whether a place of usages (<see cref="Used"/>) is marked as declaring the symbol.</summary>
    protected static bool Declares(string text) => text.StartsWith("(declaration)", StringComparison.Ordinal);

    /// <summary>The windows of an app as ui_tree lists them at depth 0 (Passenger's own with <c>ide</c>).</summary>
    protected async Task<string> WindowsAsync(McpClient client, string? app = null) =>
        Text(await Call(client, McpTools.UiTree, app is null ? new() { ["depth"] = 0 } : new() { ["app"] = app, ["depth"] = 0 }));

    /// <summary>A PNG's width and height, from its header.</summary>
    protected static (int Width, int Height) PngSize(byte[] png)
    {
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], png[..4]);
        return (BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16, 4)), BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20, 4)));
    }
}

/// <summary>An app's windows as ui_tree's lines give them: each one's @id, type, title (its shown text or its title's
/// words), size in units, pixels a unit, whether active, a popup's owner's @id and whether hidden; and the app its first
/// line names.</summary>
internal static partial class AppTreeWindows
{
    public sealed record Window(string Id, string Type, string? Title, double Width, double Height, double Scaling, bool Active, string? Owner, bool Hidden);

    /// <summary>The windows of an answer of ui_tree, every line saying its scaling, at whatever depth.</summary>
    public static IReadOnlyList<Window> Of(string tree) =>
        [.. tree.Split('\n').Select(line => WindowLine().Match(line)).Where(m => m.Success).Select(m => new Window(
            "@" + m.Groups["id"].Value, m.Groups["type"].Value, m.Groups["title"].Success ? m.Groups["title"].Value : m.Groups["text"].Success ? m.Groups["text"].Value : null,
            Number(m.Groups["width"].Value), Number(m.Groups["height"].Value), Number(m.Groups["scaling"].Value), m.Groups["active"].Success,
            m.Groups["owner"].Success ? "@" + m.Groups["owner"].Value : null, m.Value.Contains(" [hidden]", StringComparison.Ordinal)))];

    /// <summary>The app ui_tree's first line names, its framework and its process (null where it names none).</summary>
    public static (string App, string Framework, int? Process) App(string tree)
    {
        System.Text.RegularExpressions.Match named = Named().Match(tree.Split('\n')[0]);
        Assert.True(named.Success, $"ui_tree's answer does not begin by naming its app: {tree}");
        return (named.Groups["app"].Value, named.Groups["framework"].Value,
            named.Groups["process"].Success ? int.Parse(named.Groups["process"].Value, System.Globalization.CultureInfo.InvariantCulture) : null);
    }

    private static double Number(string text) => double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*(?<type>[^\s#.""@]+)\S*(?: ""(?<text>[^""]*)"")? @(?<id>\d+)(?: -?[\d.]+,-?[\d.]+ (?<width>[\d.]+)x(?<height>[\d.]+))?.*?(?: title ""(?<title>[^""]*)"")?(?: (?<width>[\d.]+)x(?<height>[\d.]+))? \[scaling (?<scaling>[\d.]+)\](?<active> \[active\])?(?: \[owner @(?<owner>\d+)\])?")]
    private static partial System.Text.RegularExpressions.Regex WindowLine();

    [System.Text.RegularExpressions.GeneratedRegex(@"^(?<app>.+) \((?<framework>[^,()]+(?:\([^)]*\))?[^,()]*)(?:, process (?<process>\d+))?\)$")]
    private static partial System.Text.RegularExpressions.Regex Named();
}
