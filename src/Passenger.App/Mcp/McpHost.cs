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

    private static readonly string SharedInstructions =
        "Passenger is a C# IDE (with Visual Basic, F#, XAML, MSBuild files and the web languages). These tools act on its open workspace as its user would. " +
        "Lines and columns count from 1; relative paths are the open folder's; a file outside it, but in a project a trusted solution or AppHost names beside it, is read only where definition and usages lead (a package's file, generated or decompiled code) and never changed. A true or false parameter is false where left out. Parameters several tools share: configuration, a run " +
        "configuration (the chosen one by default); arguments, a command line in place of its own; waitSeconds, how long a call " +
        "waits for the program to stop or end, or to be up: its UI shown (an AppHost's, its resources), its host listening, or " +
        "its app started on a device; session, a debugged program as debug_state's sessions name it (by " +
        "default the one paused, else the only one); resource, an Aspire resource (name or AppHostPath::name), a compose " +
        "service of the run, or a part of a run of several parts by its Run window tab's name, as workspace lists them, which run " +
        "and profile start alone, its configuration started if no run has it, and debug_start restarts; terminal, true to start it in a Terminal tab from now on (false: the Run " +
        "and Debug windows), as Edit Configurations' Use external console; project, a project by its file's name, its name as " +
        "workspace lists it, or its path; symbol, in place of path, line and column, a C# symbol of the solution's " +
        "own code by name: Name, Type.Member or Namespace.Type, an overload as Member(string, int), or its documentation id " +
        "(M:Namespace.Type.Member(System.String)); app, an app_ tool's app: run, debug, profile, a debugged program's or an AppHost " +
        "service's name, or ide for Passenger's own windows, by default the one running; window, its window: @N, type or \"title\", by " +
        "default the first; control (and filter), an element of it: @N, an id app_tree shows, or a query: a type (or one it derives " +
        "from), #name, .class and \"text\" it shows (Button#Save, \"Save\", TextBlock.title), steps joined by / for one inside another " +
        "(#Panel/Button), [n] for the nth match, a template's part only by its #name or @N; modifiers, keys held as app_key names them; within, a folder or file whose places alone usages or hierarchy lists, whose C# alone clones looks through (a project file: its project's), or whose projects, run configurations, open files and routes workspace; from, the line " +
        "editor_text, outline, a file's diagnostics, its local_history or usages within it reads on from (editor_text's column, the column of a line cut short), or for clones the group, counted from 1. An answer that would run past 40,000 characters keeps what comes first " +
        "(usages: every file it can, counted, the first files' places listed) and says how many it left out and how to ask for them, in its " +
        "more or, after a list, in words; a place's line is shown around its column, 200 characters at most.\n\n" +
        "Begin with workspace: the folder and solution open, their projects, run configurations and open files (open opens another folder, " +
        "solution or file). Find your way by meaning rather than by text: find_symbol finds a type or member by name, outline lists a file's " +
        "types and members with their lines, and symbol_info, definition, usages and hierarchy follow the symbol at a line " +
        "and column (in C#, else the one the line declares) or named by symbol; find_in_files searches text. editor_text reads a file with its lines numbered; edit changes one as the editor does " +
        "(an open file the editor has not changed also takes what is written on disk); diagnostics checks it. A file written a moment " +
        "before is waited for (up to 10 s) until the language server has read it, so rename, refactor and code actions work on what was " +
        "written: there is no need to wait or try again.\n\n" +
        "Change code across the solution as the IDE's refactorings do rather than file by file: rename a symbol everywhere, and refactor for " +
        "Change Signature (every call updated), Move, Safe Delete, Extract Interface, Pull Members Up, Push Members Down, Introduce Field or " +
        "Parameter, Encapsulate Field, Optimize Imports and Code Cleanup; refactor with describe true answers what its dialog offers and the " +
        "options to send back, changing nothing. Each change a tool makes to files is one step of the IDE's Undo, the files saved.\n\n" +
        "build, run, tests_list and tests_run build (and publish), run and test. To debug: breakpoint_set, then debug_start (or debug_attach), debug_step, " +
        "debug_evaluate, debug_state and debug_continue, each waiting for the program to stop or end and saying where, with the locals " +
        "where it stopped. An Avalonia 12 app, a WPF, WinUI or Windows Forms one on Windows, or a MAUI one on Android, an iOS " +
        "simulator or Mac Catalyst, that run or debug_start starts is looked at and used as a person tests it: app_tree, " +
        "app_screenshot, app_click, app_type, app_key, app_scroll, app_binding_errors. A Godot game the same, Passenger its remote debugger: its " +
        "nodes are the elements, input reaching it through a helper node Passenger adds under its root; ide_action app.godot.pauseLoop " +
        "and app.godot.nextFrame pause its loop and step it a frame, and with app.liveTree.selectElement on, app_click picks the node at " +
        "a point. godot_editor and unity_editor act in the person's Godot editor or Unity Editor on the folder's project, through " +
        "Passenger's plugin there: read gives the scene it edits as it holds it, unsaved changes too; a scene given is opened first; node, " +
        "object and to are paths from its root; each change is one step of that editor's Undo, written to the scene's file only as it is " +
        "saved; open and read never ask the person. Also version control (vcs_status, " +
        "vcs_commit), NuGet (nuget_search, nuget_install), Problems and Local History (diagnostics with no path, local_history), the settings (settings, " +
        "settings_set), the container engine (containers, container_exec, container_action), DB Deck's connections, read " +
        "alone (database), and Passenger's own " +
        "window (the app_ tools with app ide, ide_action, which refuses an action a tool does, naming it).";

    private static readonly string Attached =
        "Attached to a person's Passenger (--mcp-attach), the first call joins the Passenger window open on the agent's folder (the folder " +
        "after --mcp-attach, else the agent's working folder). With none open, it has the running Passenger open that folder, or starts " +
        "Passenger on it, in a window the person sees, and waits for it. Unless the person has turned on Enable MCP server, or let agents " +
        "into that folder always, the window asks them to let the agent in. The person is also asked before a call of a tool that " +
        "changes something (edit, rename, build, run, debug_start, breakpoint_set, debug_evaluate, vcs_commit, the app_ tools' input and the " +
        "like; reading, save_all, stop and stepping never ask), allowing that call alone or the tool until the agent disconnects, an app_ " +
        "tool's input to app ide apart from an app's; and before it opens another folder in their window. An agent about to change " +
        "several things asks once with request_full_access, which the person may answer by allowing every tool until it disconnects. " +
        "A call waits for each answer 2 minutes at most, telling its progress meanwhile when asked to; one refused or left unanswered says so, and a later call asks " +
        "again. A file the agent opens or edits there comes in a tab behind the person's, whose tab, caret and keys stay as they were. " +
        "Where the person has not trusted the folder, none of its code runs and none of the feeds it names is asked until they trust it: " +
        $"{Plural.Listed([.. McpTools.Untrusted.Keys])} are refused at once, as are ide_action's actions that would run its code (building it " +
        "among them) and C# answers, as its C# language server does not start.";

    private const string Own =
        "Passenger --mcp FOLDER is an agent's own IDE with no window, which asks nothing, trusts the folder it was started on (the agent " +
        "runs there already), and runs apps where nobody sees them (an Avalonia app on its headless platform), saying so when one cannot " +
        "run there.";

    // After the parts they are made of, which a static field's initializer reads in the order they are written.
    private static readonly string AttachedInstructions = $"{SharedInstructions}\n\n{Attached}";

    private static readonly string OwnInstructions = $"{SharedInstructions}\n\n{Own}";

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
    /// optional parameter's null default and null type, a flag's false default, which the instructions say once), its
    /// title once, where the SDK writes it again in its annotations, and no annotations where none says anything.</summary>
    internal static McpServerTool Lean(McpServerTool tool)
    {
        Tool shown = tool.ProtocolTool;
        if (shown.Annotations is { } annotations && annotations.Title == shown.Title)
        {
            annotations.Title = null;
        }
        if (shown.Annotations is { Title: null, ReadOnlyHint: null, DestructiveHint: null, IdempotentHint: null, OpenWorldHint: null })
        {
            shown.Annotations = null;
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
            if (part["type"] is JsonArray { Count: 2 } types && types.Select(t => t?.GetValue<string>()).ToList() is { } named
                && named.Contains("null") && named.Single(t => t != "null") is { } type)
            {
                part["type"] = type;
            }
            if (part.TryGetPropertyValue("default", out JsonNode? given)
                && (given is null || part["type"] is JsonValue { } kind && kind.GetValue<string>() == "boolean" && given.GetValueKind() == JsonValueKind.False))
            {
                part.Remove("default");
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

        MainWindow window = new() { Width = 1600, Height = 1000, AgentsAllowed = launch.ListenForAgents };
        window.SetRenderScaling(2);
        window.Show();
        window.Start(launch);

        using CancellationTokenSource done = new();
        int code = 0;
        IdeErrors.Observe(Program.EndUnlessStartedAsync(window, refused =>
        {
            code = refused;
            done.Cancel();
        }));
        using System.Runtime.InteropServices.PosixSignalRegistration? terminated = EndOnSignal(() => UiThread.Post(done.Cancel));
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
    internal static void RemoveStale()
    {
        if (FoundSocketFolder() is not { } sockets)
        {
            return;
        }
        foreach (string path in Directory.EnumerateFiles(sockets))
        {
            if (!path.EndsWith(AtomicFile.Temporary, StringComparison.Ordinal) && ProcessOf(path) is int pid && !DotnetProcesses.Runs(pid))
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
