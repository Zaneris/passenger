using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Passenger.App.Run.Devices;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>Passenger as a Model Context Protocol server, three ways. <c>passenger --mcp [FOLDER]</c> is an IDE with no
/// window, its tools on standard input and output, for an agent to start as its own. Each window of the person's listens
/// on a socket of its own (<see cref="AgentSocket"/>), and <c>passenger --mcp-attach [PID] [FOLDER]</c> is the agent's
/// server for its whole session (<see cref="McpProxy"/>), joining the window over the folder it works in at its first call,
/// so the agent drives the IDE the person is looking at, once Enable MCP Server or the person's Allow lets it in. Each
/// connection is a server of its own over the same tools.</summary>
public static partial class McpHost
{
    /// <summary>The variable that, set to <c>off</c>, has an <c>--mcp</c> Passenger start no C# language server
    /// (<see cref="MainWindow.StartsLanguageServer"/>), for an agent that asks nothing of C#.</summary>
    [IdentifierHome]
    public const string LanguageServerVariable = "PASSENGER_MCP_LANGUAGE_SERVER";

    /// <summary>Whether <c>--mcp</c>'s IDE starts the C# language server: always, unless <see cref="LanguageServerVariable"/>
    /// says <c>off</c>; a value other than <c>off</c> or <c>on</c> is fatal as Passenger starts, as a malformed flag is.</summary>
    public static bool StartsLanguageServer => Environment.GetEnvironmentVariable(LanguageServerVariable) switch
    {
        null or "" or "on" => true,
        "off" => false,
        string other => throw new FormatException($"{LanguageServerVariable} takes off or on, not '{other}'"),
    };

    /// <summary>Where windows listen, one socket each, beside the process's <c>PID.open</c>: the state folder's socket folder
    /// (<see cref="SocketFolders"/>), where Passenger's other sockets are too.</summary>
    public static string SocketFolder => SocketFolders.For(StateStore.DefaultRoot);

    /// <summary>A state folder's agent sockets' folder (<see cref="SocketFolders.For"/>).</summary>
    public static string SocketFolderFor(string state) => SocketFolders.For(state);

    /// <summary>The socket folder made the user's alone, or why not (<see cref="SocketFolders.Own"/>).</summary>
    internal static string OwnSocketFolder() => SocketFolders.Own(StateStore.DefaultRoot);

    /// <summary>The socket folder when it is there and the user's own, else null: the windows an agent may join.</summary>
    internal static string? FoundSocketFolder() => SocketFolders.Found(StateStore.DefaultRoot);

    /// <summary>What an agent is told as it connects, by how it reaches Passenger: how to begin and find its way, and, beside a
    /// person (<paramref name="attached"/>), what their window asks and what it refuses while its folder is not trusted
    /// (<see cref="McpTools.Untrusted"/>), else what its own Passenger does.</summary>
    internal static string Instructions(bool attached) => attached ? AttachedInstructions : OwnInstructions;

    /// <summary>Which tool does what, by what an agent sets out to do, told first in either mode: a client may show an agent the
    /// tools by name alone, and Claude Code cuts the instructions at 4,096 characters, so both modes' whole texts fit there.
    /// A tool is named from <see cref="McpTools"/>.</summary>
    private const string ByTask = $"""
        Passenger is an IDE for C# and .NET, and these tools act on the workspace it has open. For C# it answers from the compiler: ask it who calls, uses, overrides or declares something, and have it change code across the solution, rather than searching and editing text. It also knows XAML, project files, GDScript and the web languages.

        Begin with {McpTools.Workspace}: the open folder, its projects, run configurations and open files. {McpTools.Open} opens another folder, solution or file.

        Find code
        - {McpTools.Hierarchy}: who calls a method, what it calls, and what implements, overrides or derives from a symbol.
        - {McpTools.Usages}: every place a symbol is used. {McpTools.Definition}: where it is declared. {McpTools.SymbolInfo}: its signature and documentation.
        - {McpTools.FindSymbol}: a type or member by name. {McpTools.Outline}: a file's types and members. {McpTools.Clones}: duplicated code. {McpTools.Dependencies}: what each project, namespace and type uses. {McpTools.FindInFiles}: text.

        Change code
        - {McpTools.Edit} changes a file, and {McpTools.EditorText} reads one. A file you write on disk yourself is taken in too: no need to wait.
        - {McpTools.Rename}: a symbol, everywhere it is used.
        - {McpTools.Refactor}: change a signature and its calls, move, safely delete, extract an interface, pull members up, push them down, clean up code and more. With describe true it answers the options to send.
        - {McpTools.CodeActions}: the fixes and refactorings offered at a place. {McpTools.ApplyCodeAction} applies one.

        Check, build and test
        - {McpTools.Diagnostics}: a file's errors and warnings, or with no path the Problems list. {McpTools.Build} builds or publishes.
        - {McpTools.TestsRun}: every test, or those whose full name contains filter. {McpTools.TestsList} lists them.

        Run and debug
        - {McpTools.Run} starts a run configuration, {McpTools.Output} reads what it wrote, {McpTools.Stop} ends it. {McpTools.HotReload} applies edits as it runs. {McpTools.Profile}: where its time goes.
        - To see why code throws or goes wrong: {McpTools.BreakpointSet} on a line, method or exception, then {McpTools.DebugStart}, {McpTools.DebugAttach}, or {McpTools.TestsRun} with debug. Each waits for the stop and answers its place and locals. Then {McpTools.DebugEvaluate}, {McpTools.DebugStep} (back too) and {McpTools.DebugContinue}.

        Use an app's UI
        - Start it with {McpTools.Run} or {McpTools.DebugStart}. {McpTools.AppTree} lists its elements, {McpTools.AppScreenshot} shows it, and {McpTools.AppClick}, {McpTools.AppType}, {McpTools.AppKey} and {McpTools.AppScroll} use it as a person would. {McpTools.AppDetails}: why an element looks as it does.
        - The app is an Avalonia 12, WPF, WinUI, Windows Forms, MAUI or Godot one, or with app ide, Passenger itself.

        Also: git (vcs_), packages (nuget_), earlier versions of files ({McpTools.LocalHistory}), {McpTools.Containers}, logs, traces and metrics ({McpTools.Telemetry}), databases, read only ({McpTools.Database}), a shell ({McpTools.TerminalRun}), {McpTools.Settings}, and the IDE's other commands ({McpTools.IdeAction}, listed by {McpTools.IdeActions}).
        """;

    /// <summary>What a person's window asks them, and what it refuses while its folder is not trusted.</summary>
    private static readonly string Attached = $"""
        Beside a person
        - Your first call joins the window a person has open on your folder, or opens one. They may be asked to let you in.
        - They may be asked before each call that changes something ({McpTools.Edit}, {McpTools.Build}, {McpTools.Run}, {McpTools.VcsCommit}, {McpTools.AppClick} and the like) or opens another folder. The call waits up to 2 minutes and says if it was refused; a later one asks again. Reading, stepping, {McpTools.Stop} and {McpTools.SaveAll} never ask.
        - Before several changes, call {McpTools.RequestFullAccess}, which asks once for them all.
        - Files you open or edit come in a tab behind theirs.
        - Until they trust the folder, none of its code runs: questions about C# are refused, as are {Plural.Listed([.. McpTools.Untrusted.Keys])}.
        """;

    private const string Own =
        "This Passenger is your own. It has no window, asks nobody and trusts the folder it was started on. Apps run where nobody sees them; one that can't says so.";

    /// <summary>What a parameter means wherever a tool has it, said once here rather than on each.</summary>
    private const string SharedParameters = $"""
        Parameters several tools share
        - Lines and columns count from 1. Relative paths are the open folder's.
        - symbol: a C# symbol by name, in place of path, line and column: Name, Type.Member, Namespace.Type, or Member(string, int) for one overload.
        - within: the folder or file that {McpTools.Usages}, {McpTools.Hierarchy}, {McpTools.Clones} or {McpTools.Workspace} answers about.
        - control: an app's element, by the @id {McpTools.AppTree} shows or a query: type, #name, .class or "text" (Button#Save), / for one inside another (#Panel/Button), [2] for the second.
        - session: which debugged program, as {McpTools.DebugState} names them.
        - resource: one service or project of a run, as {McpTools.Workspace} names it.
        - waitSeconds: how long to wait for the program to stop, end or be up.
        """;

    // After the parts they are made of, which a static field's initializer reads in the order they are written.
    private static readonly string AttachedInstructions = $"{ByTask}\n\n{Attached}\n\n{SharedParameters}";

    private const string OwnInstructions = $"{ByTask}\n\n{Own}\n\n{SharedParameters}";

    /// <summary>The server as an agent sees it, whichever way it is reached.</summary>
    internal static Implementation ServerInfo => new()
    {
        Name = "passenger",
        Title = "Passenger",
        Version = Product.Version,
    };

    /// <summary>The build's tools, PassengerTools' methods that are one: what every connection and <c>--mcp-attach</c>
    /// list.</summary>
    internal static IEnumerable<MethodInfo> ToolMethods() =>
        typeof(PassengerTools).GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null);

    /// <summary>How a tool's answer is written as JSON: its text as written, quotes, angle brackets and the rest left as
    /// they are rather than as \u0022s, so code in an answer reads as code, and a member with no value left out, so an
    /// answer costs an agent no more than it should.</summary>
    internal static readonly JsonSerializerOptions AnswerJson = new(McpJsonUtilities.DefaultOptions)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>How every connection and <c>--mcp-attach</c> create a tool of the build's: its answer as <see cref="AnswerJson"/>
    /// writes it, its schema the same in both.</summary>
    internal static McpServerToolCreateOptions ToolCreateOptions() => new() { SerializerOptions = AnswerJson };

    /// <summary>A tool as every connection and <c>--mcp-attach</c> list it: its schema without what says nothing (an
    /// optional parameter's null default and null type), and its title once, where the SDK writes it again in its
    /// annotations.</summary>
    internal static McpServerTool Lean(McpServerTool tool)
    {
        Tool shown = tool.ProtocolTool;
        if (shown.Annotations is { } annotations && annotations.Title == shown.Title)
        {
            annotations.Title = null;
        }
        if (JsonNode.Parse(shown.InputSchema.GetRawText()) is JsonObject schema)
        {
            Trim(schema);
            using JsonDocument lean = JsonDocument.Parse(schema.ToJsonString());
            shown.InputSchema = lean.RootElement.Clone();
        }
        return tool;

        static void Trim(JsonNode? node)
        {
            if (node is JsonArray items)
            {
                foreach (JsonNode? item in items)
                {
                    Trim(item);
                }
                return;
            }
            if (node is not JsonObject part)
            {
                return;
            }
            if (part.TryGetPropertyValue("default", out JsonNode? given) && given is null)
            {
                part.Remove("default");
            }
            if (part["type"] is JsonArray { Count: 2 } types && types.Select(t => t?.GetValue<string>()).ToList() is { } named
                && named.Contains("null") && named.Single(t => t != "null") is { } type)
            {
                part["type"] = type;
            }
            foreach (JsonNode? child in part.Select(p => p.Value).ToList())
            {
                Trim(child);
            }
        }
    }

    /// <summary>The <see cref="PassengerTools"/> a call reaches: its connection's, which <see cref="ConnectedTool"/> gives the
    /// call it serves.</summary>
    internal static readonly AsyncLocal<PassengerTools?> Serving = new();

    /// <summary>The build's tools, each made once a process (its schema read by reflection and trimmed, <see cref="Lean"/>),
    /// on whichever thread first asks, never the UI thread: every connection shares them, each call reaching its own
    /// connection's tools through <see cref="Serving"/>, and <c>--mcp-attach</c> lists them.</summary>
    internal static IReadOnlyList<McpServerTool> Tools => made.Value;

    private static readonly Lazy<McpServerTool[]> made = new(() => [.. ToolMethods().Select(method =>
        Lean(McpServerTool.Create(method, _ => Serving.Value ?? throw new InvalidOperationException("A Passenger tool ran outside an agent's call"), ToolCreateOptions())))]);

    /// <summary>The tools as one connection reaches them (<see cref="ConnectedTool"/>), made of <see cref="Tools"/>: call off
    /// the UI thread, which the first connection's would hold while every tool's schema is made.</summary>
    public static McpServerOptions Options(MainWindow window, AgentConnection connection) =>
        Options(Task.FromResult(new PassengerTools(window, connection)), window, connection);

    /// <summary>--mcp's server, its tools' list answered at once and each call waiting for the IDE it acts on.</summary>
    private static McpServerOptions Options(Task<PassengerTools> ready, AgentConnection connection) => Options(ready, null, connection);

    private static McpServerOptions Options(Task<PassengerTools> tools, MainWindow? window, AgentConnection connection)
    {
        McpServerPrimitiveCollection<McpServerTool> collection = [];
        foreach (McpServerTool tool in ToolsOf(connection.Attached))
        {
            collection.Add(new ConnectedTool(tool, window, connection, tools));
        }
        return new McpServerOptions
        {
            ServerInfo = ServerInfo,
            ServerInstructions = Instructions(connection.Attached),
            ToolCollection = collection,
        };
    }

    /// <summary>The tools an agent is offered, by how it reaches Passenger: beside a person (<paramref name="attached"/>) every
    /// one, else those that mean something with nobody there (<see cref="McpTools.AttachedOnly"/>).</summary>
    internal static IEnumerable<McpServerTool> ToolsOf(bool attached) =>
        Tools.Where(tool => attached || !McpTools.AttachedOnly.Contains(tool.ProtocolTool.Name));

    /// <summary>How long an MCP mode the system asked to end takes to end as the end of its input ends it, before it goes
    /// however far it got.</summary>
    internal static readonly TimeSpan EndLimit = TimeSpan.FromSeconds(3);

    /// <summary>Has the system's request to end the process (SIGTERM, which a client may send just after closing the
    /// input) end it as the end of its input does, <paramref name="end"/>, so its state is written and what it started
    /// ends, the process going after <see cref="EndLimit"/> at the latest, or once what its starts put on devices is out
    /// (<see cref="ExitOnceEndedAsync"/>), unless <paramref name="kept"/> takes the signal as its own. Null where the system
    /// has no such signal.</summary>
    internal static System.Runtime.InteropServices.PosixSignalRegistration? EndOnSignal(Action end, Func<bool>? kept = null)
    {
        try
        {
            return System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM, context =>
            {
                context.Cancel = true;
                if (kept?.Invoke() == true)
                {
                    return;
                }
                end();
                IdeErrors.Observe(ExitOnceEndedAsync());
            });
        }
        catch (PlatformNotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The process gone, however far its end got, <see cref="EndLimit"/> after the system asked it to end, or later
    /// while an app's end on a device is under way: once every start there is out, within the
    /// <see cref="DeviceLaunches.EndLimit"/> a folder's end gives them, as an end through its input waits for them.</summary>
    private static async Task ExitOnceEndedAsync()
    {
        try
        {
            await Task.WhenAll(Task.Delay(EndLimit), DeviceStart.EveryOut().WaitAsync(DeviceLaunches.EndLimit));
        }
        catch (TimeoutException)
        {
            // Past that limit the process goes all the same.
        }
        Environment.Exit(143);
    }

    /// <summary><c>--mcp</c>: the IDE with no window, its tools on the standard input given (<see cref="StandardInput.Take"/>)
    /// and output until the agent closes them or the system asks it to end. Its server answers before the IDE is up (initialize and the tools' list need none of
    /// it), so an agent asking as it connects finds the tools at once; each call waits for the IDE.</summary>
    public static int RunStdio(LaunchOptions launch, Stream input)
    {
        // Before the head start, so nothing it starts finds a display.
        PassengerApp.RunsHeadless();
        PassengerApp.RunsForAgent();
        PassengerApp.RunsUnwatched();
        // Standard output is the protocol's alone, standard error the agent may never read: the rest goes to the log.
        Stream output = IdeLog.TakeForProtocol();
        // The settings read first, so a trace they ask for has the language server begun ahead and the agent's first calls.
        AppSettings? named = SettingsStore.KeptWhereNamed();
        if (named is not null)
        {
            SettingsStore.LogsInForce(named);
        }
        // The folder's opening begun now, on workers, while its window is built, from what a state of its own kept, else the person's, read alone.
        string? caches = StateStore.NamedApart;
        HeadStart? ahead = HeadStart.Begin(launch, StartsLanguageServer, caches ?? StateStore.DefaultRoot, ours: caches is not null);

        using CancellationTokenSource done = new();
        TaskCompletionSource<PassengerTools> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        // The agent's own IDE: nobody else is at it to ask.
        AgentConnection connection = new(done.Token, attached: false);
        // Not held, and made on a worker while the window is: it serves as long as the agent stays, each tool holding what it starts.
        IdeErrors.Observe(BackgroundWork.Unheld(async () =>
        {
            try
            {
                McpServer server = McpServer.Create(new PeerTransport(new StreamServerTransport(input, output, "passenger")), Options(ready.Task, connection));
                await server.RunAsync(done.Token);
            }
            finally
            {
                ended.TrySetResult();
            }
        }));
        using System.Runtime.InteropServices.PosixSignalRegistration? terminated = EndOnSignal(() => ended.TrySetResult());

        if (!Program.SetUpHeadless(launch))
        {
            return 2;
        }

        // The agent's own IDE, which no other agent joins.
        MainWindow window = new() { Width = 1600, Height = 1000, AgentsAllowed = false, AgentsOwn = true, TakesLaunches = false, StartsLanguageServer = StartsLanguageServer, HeadStart = ahead };
        IdeErrors.Write($"Passenger {Product.Named} for an agent, with no window shown: its window built "
            + $"{Durations.Said(System.Diagnostics.Stopwatch.GetElapsedTime(Program.StartedAt))} after launch");
        window.OpenOnNamedSettings(launch, named);
        if (caches is not null)
        {
            window.KeepCaches();
        }
        window.SetRenderScaling(2);
        window.Show();
        window.Start(launch);
        ready.SetResult(new PassengerTools(window, connection));
        // Posted once the dispatcher is this thread's: the agent may have gone before it was.
        IdeErrors.Observe(ended.Task.ContinueWith(_ => UiThread.Post(done.Cancel), TaskScheduler.Default));
        Dispatcher.UIThread.MainLoop(done.Token);
        // What the agent left running (a program, a debugger) ends with the windows, as it does with the person's.
        PassengerApp.Quit();
        PassengerApp.End();
        return 0;
    }

    /// <summary><c>--headless [PATH]</c>: a person's window on the headless platform, which <c>--mcp-attach</c> starts
    /// in place of the installed app under <see cref="McpProxy.StartVariable"/>, as does a launch no running Passenger
    /// took there: it listens for agents and asks before letting them in, as any window does, and takes launches, until
    /// the input given ends (<see cref="StandardInput.Take"/>), or, with exit code 2, the run configuration its command
    /// line starts could not start.</summary>
    public static int RunHeadless(LaunchOptions launch, Stream input)
    {
        // Its starter reads nothing of its output or error: the console goes to the log.
        IdeLog.TakeConsole();
        PassengerApp.RunsUnwatched();
        if (!Program.SetUpHeadless(launch))
        {
            return 2;
        }

        using CancellationTokenSource done = new();
        // Taken before its window opens: ended by the signal itself, it would leave the window's socket.
        using System.Runtime.InteropServices.PosixSignalRegistration? terminated = EndOnSignal(() => UiThread.Post(done.Cancel));
        MainWindow window = new() { Width = 1600, Height = 1000, AgentsAllowed = launch.ListenForAgents };
        window.SetRenderScaling(2);
        window.Show();
        window.Start(launch);

        int code = 0;
        IdeErrors.Observe(Program.EndUnlessStartedAsync(window, refused =>
        {
            code = refused;
            done.Cancel();
        }));
        // Not held: it waits for the end of the input, which its starter's own end closes.
        IdeErrors.Observe(BackgroundWork.Unheld(() =>
        {
            try
            {
                input.CopyTo(Stream.Null);
            }
            finally
            {
                UiThread.Post(done.Cancel);
            }
        }));
        Dispatcher.UIThread.MainLoop(done.Token);
        PassengerApp.Quit();
        PassengerApp.End();
        return code;
    }

    /// <summary><c>--mcp-attach [PID] [FOLDER]</c>: the agent's server, joining the window over its folder at its first
    /// call (<see cref="McpProxy"/>).</summary>
    public static int Attach(int? processId, string? folder) => McpProxy.Run(processId, folder);

    /// <summary>The file beside a window's socket that names the folder open in it.</summary>
    internal static string FolderFile(string socket) => Path.ChangeExtension(socket, ".folder");

    /// <summary>Takes away the sockets (and their folder files) of IDEs that are no longer running, passing over a folder
    /// file a window is writing (<see cref="AtomicFile"/>'s temporary file, named for no process).</summary>
    internal static void RemoveStale() => Remove(static process => !DotnetProcesses.Runs(process));

    /// <summary>Has this process's sockets and their folder files taken away as it exits with windows still open, past the
    /// limit of an end the system asked for (<see cref="EndOnSignal"/>), as a window closed takes away its own.</summary>
    internal static void LetGoAtExit()
    {
        if (Interlocked.Exchange(ref letsGo, 1) == 0)
        {
            AppDomain.CurrentDomain.ProcessExit += static (_, _) => RemoveOwn();
        }

        static void RemoveOwn()
        {
            try
            {
                Remove(static process => process == Environment.ProcessId);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The folder itself is gone, or left to the next Passenger's look at what is stale.
            }
        }
    }

    /// <summary>1 once <see cref="LetGoAtExit"/> was asked for.</summary>
    private static int letsGo;

    private static void Remove(Func<int, bool> of)
    {
        if (FoundSocketFolder() is not { } sockets)
        {
            return;
        }
        foreach (string path in Directory.EnumerateFiles(sockets))
        {
            if (!path.EndsWith(AtomicFile.Temporary, StringComparison.Ordinal) && ProcessOf(path) is int pid && of(pid))
            {
                try
                {
                    File.Delete(path);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }

    /// <summary>The process a socket is named for: <c>PID-WINDOW.sock</c>, or an older build's
    /// <c>PID.sock</c>.</summary>
    internal static int? ProcessOf(string path) =>
        int.TryParse(Path.GetFileNameWithoutExtension(path).Split('-')[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int pid)
            ? pid
            : null;

    internal static string? WindowFolder(string socket)
    {
        try
        {
            return File.ReadAllText(FolderFile(socket)) is { Length: > 0 } folder ? folder : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>How closely a window's folder holds a place: its length when it does, so the innermost wins, else -1.</summary>
    internal static int Holding(string? folder, string here)
    {
        if (folder is null)
        {
            return -1;
        }
        return PathNames.Within(here, folder) ? folder.Length : -1;
    }
}
