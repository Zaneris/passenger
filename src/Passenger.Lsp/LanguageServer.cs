using System.Collections.Frozen;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Passenger.Core;
using StreamJsonRpc;

namespace Passenger.Lsp;

/// <summary>A request that waited past its server's patience: which and how long (<see cref="Asked"/>), where the
/// conversation with the server stood (<see cref="LanguageServer.Conversation"/>), and whether the person is told
/// (<see cref="Told"/>): someone waits on it, or the server has stopped answering its check; else it is the log's alone.</summary>
public readonly record struct LongWait(string Asked, string Conversation, bool Told);

/// <summary>A spell of the server's check going unanswered while the server works (<see cref="LanguageServer.Busy"/>):
/// what has waited and how long (<see cref="Asked"/>), what shows the server working (<see cref="Working"/>), and where the
/// conversation stood; <see cref="Over"/> once it answers its check again, <see cref="Asked"/> then saying after how long.</summary>
public readonly record struct BusySpell(string Asked, string Working, string Conversation, bool Over);

/// <summary>How a server that loads its own projects said one's load stands, and why it failed where it did, in its words.</summary>
public sealed record ServerProjectLoad(ServerProjectState State, string? Why)
{
    /// <summary>The files it compiles, once loaded; none said of one still loading, or that failed.</summary>
    public IReadOnlySet<string> Files { get; init; } = FrozenSet<string>.Empty;
}

public enum ServerProjectState
{
    Loading,
    Loaded,
    Failed,
}

/// <summary>A language server process and the JSON-RPC connection to it over its standard input and
/// output, or over TCP on a loopback port (Godot's, in its editor: one Passenger started, or the person's own). Requests and notifications go out typed, and each failure of the server's comes back as a
/// <see cref="LanguageServerFailed"/>, the connection's own exceptions never past this class; what the server asks of
/// the client (its settings, a capability it registers, a refresh) is answered here and surfaced as events, each raised
/// on any thread, as is what it tells the person (<see cref="Logged"/>, <see cref="Shown"/>, <see cref="Progressed"/>).
/// Its standard error and its own logs go to <see cref="LogFolder"/>, and with <see cref="Trace"/> set every message.</summary>
public sealed class LanguageServer : IAsyncDisposable
{
    /// <summary>How long a request waits before the server is checked: one this old may be slow work (usages across a
    /// large solution) or a server that will never answer. Settable, with <see cref="ResponseLimit"/>, so a test waits
    /// them out quickly; both as much longer on a slower machine as <see cref="Waits"/> says.</summary>
    public TimeSpan SlowRequest { get; set; } = Waits.Of(TimeSpan.FromSeconds(5));

    /// <summary>How long the check may go unanswered, the server showing no sign of work all the while, before it is called
    /// not responding. Roslyn answers it through the queue every request goes through, on the threads its work runs on: in
    /// milliseconds while it loads or runs a long request with processors to spare, but only once that work gives way where
    /// it takes every thread the server has (Find Usages over a large solution on four busy cores: minutes).</summary>
    public TimeSpan ResponseLimit { get; set; } = Waits.Of(TimeSpan.FromSeconds(10));

    /// <summary>The share of one processor's time a server must have used over a stretch of its check going unanswered to
    /// count as working there: a stuck one uses next to none, a busy one most of a processor or more.</summary>
    private const double WorkingShare = 0.05;

    /// <summary>How long a request may wait before its wait is said (<see cref="Waited"/>), once, in the server's log too:
    /// longer than any answer a person waits on, so what it says is the server's or Passenger's to explain.</summary>
    public TimeSpan Patience { get; set; } = Waits.Of(TimeSpan.FromSeconds(30));

    /// <summary>Servers running in this process, for a test's words on what each was doing as a wait gave up.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<LanguageServer, byte> Live = new();

    /// <summary>The check: the folding ranges of a document never opened, which Roslyn answers with none, finding no
    /// document. Its URI is no file's, so no server takes it in as a loose file to load, on any system.</summary>
    private static readonly FoldingRangeParams Check = new(new TextDocumentIdentifier("passenger:is-the-server-answering.cs"));

    /// <summary>Servers started in this IDE, for the handshake salt of each one's MSBuild nodes.</summary>
    private static int started;

    /// <summary>The server's process, null for one another program runs, reached on its port alone.</summary>
    private readonly Process? process;

    /// <summary>The connection to a server reached over TCP, null for one on its standard input and output.</summary>
    private readonly TcpClient? socket;
    private readonly JsonRpc rpc;
    private readonly CountedMessages messages;
    private readonly ClientTarget client;
    private readonly ServerLog log;

    /// <summary>Done once the server's error stream has been read into its log to its end.</summary>
    private readonly Task errorsHeard;

    /// <summary>The requests waiting on the server, each named, with when it was asked and whether someone waits on its
    /// answer (<see cref="NobodyWaits"/>).</summary>
    private readonly Dictionary<long, (string Method, long Since, Asker? By)> waiting = [];

    /// <summary>Who asks the requests of this flow (<see cref="AskedBy"/>); none where someone waits on them, as on any
    /// request a flow says nothing of.</summary>
    private static readonly AsyncLocal<Asker?> asker = new();

    /// <summary>Who asks a flow's requests, and whether anyone waits on their answers: the window asking of itself, until a
    /// person's own question takes its question over (<see cref="Waits"/> set), from when a long wait is told to them.</summary>
    public sealed class Asker
    {
        private volatile bool waits;

        public bool Waits
        {
            get => waits;
            set => waits = value;
        }
    }
    private readonly Dictionary<string, (int Left, TaskCompletionSource Spent)> refusing = [];
    private readonly List<Hold> holding = [];
    private readonly Timer watch;

    /// <summary>The last of the sends waiting their turn behind a message made and written off its caller's thread
    /// (<see cref="NotifyApart"/>), done once each has gone: a send made while one waits goes after it, in the order made.</summary>
    private Task turn = Task.CompletedTask;
    private readonly Lock turns = new();

    /// <summary>The watch on what the server's process holds of the machine's memory (<see cref="HeldTooMuch"/>); null for
    /// a server another program runs.</summary>
    private readonly IDisposable? memory;
    private long requests;
    private long changes;

    /// <summary>A count of what may have changed the server's answers since it started: each notification it was sent (an
    /// open, a change or close of a document, files changed on disk, options), each project it was given, each time it said
    /// its projects loaded or its diagnostics changed, and each change it made, as asked or as told, that nothing said
    /// (<see cref="AnswersMoved"/>); never a request that only reads (a completion list, a symbol's lookup, a pull).
    /// Roslyn's server watches nothing itself, so an answer pulled at one count stands while the count does.</summary>
    public long Changes => Interlocked.Read(ref changes);

    /// <summary>Counts a change the server has made as it was asked, or as it took in a file it was told changed on disk
    /// (<see cref="WrittenLately.TookIn"/>), which it says only seconds later, if at all.</summary>
    internal void AnswersMoved() => Interlocked.Increment(ref changes);

    /// <summary>Counts one more of what may change the server's answers (<see cref="Changes"/>): a method of the protocol's
    /// own ($/cancelRequest, $/progress) is none.</summary>
    private void Changing(string method)
    {
        if (!method.StartsWith("$/", StringComparison.Ordinal))
        {
            Interlocked.Increment(ref changes);
        }
        if (method is LspMethods.DidChange or LspMethods.DidClose)
        {
            Interlocked.Increment(ref textsTold);
        }
    }

    /// <summary>A count of the open documents' texts told changed or gone: one opened moves no place a request names.</summary>
    private long textsTold;

    private long partialResults;
    private long checkedAt;
    private long checkAnsweredAt;
    private readonly HashSet<long> waitSaid = [];
    private int checking;
    private volatile bool hung;
    private volatile bool killed;
    private volatile bool disposing;
    private volatile string? ended;

    /// <summary>The server's name among the requests in flight (<see cref="InFlight"/>).</summary>
    private readonly string who;

    private readonly Dictionary<string, object> options;

    /// <summary>What <c>workspace/configuration</c> answers for a section, for a server that is not Roslyn; null for
    /// Roslyn's options (<see cref="Option"/>).</summary>
    private readonly Func<string?, object?>? configure;

    /// <summary>What <c>vscode/content</c> answers (a JSON schema by its URI); null for a server that asks none.</summary>
    private readonly Func<string, CancellationToken, Task<string>>? content;

    /// <summary>The command running now that takes what the server asks of the client as it runs (<see cref="CommandRun"/>),
    /// one at a time (<see cref="commandRuns"/>); null while none runs, when every edit the server asks for is refused.</summary>
    private CommandRun? commandRun;
    private readonly SemaphoreSlim commandRuns = new(1, 1);

    private LanguageServer(Process? process, TcpClient? socket, string who, JsonRpc rpc, CountedMessages messages, ClientTarget client, ServerLog log, Task errorsHeard,
        string logFolder, IReadOnlyDictionary<string, object>? options, Func<string?, object?>? configure = null, Func<string, CancellationToken, Task<string>>? content = null)
    {
        this.socket = socket;
        this.configure = configure;
        this.content = content;
        this.options = new Dictionary<string, object>(options ?? new Dictionary<string, object>(), StringComparer.Ordinal);
        this.process = process;
        this.rpc = rpc;
        this.messages = messages;
        this.client = client;
        this.log = log;
        this.errorsHeard = errorsHeard;
        LogFolder = logFolder;
        WatchedFiles = new WatchedFiles(this);
        ProcessId = process?.Id ?? 0;
        this.who = who;
        Live[this] = 0;
        rpc.Disconnected += (_, e) =>
        {
            gone.Cancel();
            RestoreEnded();
            if (!disposing)
            {
                // Noted before it is told, so a handler added meanwhile hears it or finds it in Ended.
                ended = e.Description;
                Exited?.Invoke(this, e.Description);
            }
        };
        watch = new Timer(_ => Watch(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        memory = process is null ? null : HelperMemory.Watch(process, () => MemoryBound, held =>
        {
            if (disposing)
            {
                return true;
            }
            // Nobody to end it yet: the next look past the bound asks again.
            if (HeldTooMuch is not { } heard)
            {
                return false;
            }
            Note($"Held {Sizes.Said(held)}, past the {Sizes.Said(MemoryBound)} a helper may hold");
            heard(this, held);
            return true;
        });
    }

    /// <summary>The connection to the server ended without being asked to (it crashed or was killed), with why;
    /// raised on any thread, once: a handler added after the server started reads <see cref="Ended"/> after adding it.</summary>
    public event EventHandler<string>? Exited;

    /// <summary>Why the connection ended without being asked to, once <see cref="Exited"/> has been raised; else null.</summary>
    public string? Ended => ended;

    /// <summary>The server stopped answering: a request waited <see cref="SlowRequest"/>, and a question it answers at
    /// once then went unanswered, the last <see cref="ResponseLimit"/> of it with no sign of work (<see cref="Working"/>):
    /// it is deadlocked, suspended or thrashing. Raised once, with what waited, on any thread; the server is left running
    /// for the caller to <see cref="Kill"/>.</summary>
    public event EventHandler<string>? NotResponding;

    /// <summary>The server's process held more of the machine's memory than a helper may (<see cref="MemoryBound"/>): raised
    /// once, with the bytes it held, on any thread, at the first look past it with a handler here; the server is left
    /// running for the caller to <see cref="Kill"/>.</summary>
    public event EventHandler<long>? HeldTooMuch;

    /// <summary>The most the server's process may hold before <see cref="HeldTooMuch"/>: <see cref="HelperMemory.Bound"/>,
    /// or a test's own for this server alone.</summary>
    public long MemoryBound { get; set; } = HelperMemory.Bound;

    /// <summary>The server's check went unanswered for <see cref="ResponseLimit"/> while it showed it was working
    /// (<see cref="Working"/>), so it is waited for rather than called not responding: raised as such a spell begins, and
    /// again, <see cref="BusySpell.Over"/>, once it answers its check; on any thread.</summary>
    public event EventHandler<BusySpell>? Busy;

    /// <summary>A request waited past <see cref="Patience"/>: raised once for it, on any thread, with which, how long, and
    /// where the conversation stands (<see cref="Conversation"/>).</summary>
    public event EventHandler<LongWait>? Waited;

    /// <summary>The copy of Roslyn's server this one runs from, in the state's cache (<see cref="RoslynServerFolder"/>); null
    /// where it runs from the app's own roslyn/, and for every other server.</summary>
    public string? ServerCopy { get; private set; }

    /// <summary>The server's temporary folder where the folder is the server's alone (<see cref="RoslynServerFolder.GiveTemporary"/>),
    /// removed once it is ended (<see cref="LetGoOfTemporary"/>); null for one that shares its folder, and for every other server.</summary>
    private string? temporary;

    /// <summary>Removes the server's own temporary folder, off the caller's thread, once its process is ended: the library code,
    /// loose files' projects and runtime files it wrote there are no other's.</summary>
    private void LetGoOfTemporary()
    {
        if (Interlocked.Exchange(ref temporary, null) is { } own)
        {
            // Unheld: a server's end, which the window's own end may wait on, and which nothing shown waits for.
            UnawaitedWork.Observe(BackgroundWork.Unheld(() => UserTemporary.LetGo(own)));
        }
    }

    /// <summary>The language the server words its titles and messages in, as it was started (<see cref="ServerLocales"/>).</summary>
    public string Locale { get; private set; } = ServerLocales.English;

    /// <summary>The server's process id, kept once the process is gone; 0 for a server another program runs.</summary>
    public int ProcessId { get; }

    /// <summary>The folder the server said it works on as it was initialized, where that is another than the one it was
    /// started for (<see cref="LspMethods.GodotChangeWorkspace"/>: a Godot editor open on another project); else null.</summary>
    public string? OtherFolder { get; private set; }

    /// <summary>Each project a server that loads its own projects said it loads (F#'s, <see cref="LspMethods.FSharpNotifyWorkspace"/>),
    /// by its file, as it last said: still loading, loaded, or failed with why.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, ServerProjectLoad> loadsSaid = new(PathNames.Comparer);

    /// <summary>How the server last said a project's load stands (<see cref="loadsSaid"/>); null where it has said nothing
    /// of the project. Any thread.</summary>
    public ServerProjectLoad? ProjectLoadOf(string project) => loadsSaid.GetValueOrDefault(project);

    /// <summary>Whether the server has said it is through loading the projects it finds, none of them loading again since. Any thread.</summary>
    public bool OwnProjectsLoaded { get; private set; }

    /// <summary>Whether a project the server loaded compiles a file, by its canonical path, which it then checks; null while
    /// that is not known: projects still loading, or one that failed with the file under its folder. Any thread.</summary>
    public bool? Compiles(string path) => loadsSaid.Values.Any(load => load.Files.Contains(path)) ? true
        : !OwnProjectsLoaded || loadsSaid.Any(said => said.Value.State == ServerProjectState.Failed && PathNames.IsUnder(path, Path.GetDirectoryName(said.Key)!)) ? null
        : false;

    /// <summary>The server said a project's load moved on (<see cref="ProjectLoadOf"/>), or that all are through
    /// (<see cref="OwnProjectsLoaded"/>); raised on any thread.</summary>
    public event EventHandler? ProjectLoadsChanged;

    /// <summary>A project's load as the server said it, from its file on.</summary>
    private void ProjectLoadSaid(string project, ServerProjectLoad load)
    {
        loadsSaid[PathNames.Canonical(project)] = load;
        OwnProjectsLoaded &= load.State != ServerProjectState.Loading;
        ProjectLoadsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A message the server logged (<c>window/logMessage</c>), every one of which is in its own log too; raised on
    /// any thread.</summary>
    public event EventHandler<LogMessageParams>? Logged;

    /// <summary>A message the server shows the person: <c>window/showMessage</c>, or Roslyn's toast. Raised on any
    /// thread.</summary>
    public event EventHandler<LogMessageParams>? Shown;

    /// <summary>Work the server reports the progress of (<c>$/progress</c>: Roslyn's project loads); raised on any thread.</summary>
    public event EventHandler<WorkProgress>? Progressed;

    private readonly Lock saying = new();

    /// <summary>What the server logged, showed and reported the progress of while held, in order; null while not held.</summary>
    private List<Action>? heldSaid;

    /// <summary>Holds what the server logs, shows and reports the progress of (<see cref="Logged"/>, <see cref="Shown"/>,
    /// <see cref="Progressed"/>) for listeners that come later, which <see cref="ReleaseSaid"/> says it all to.</summary>
    public void HoldSaid()
    {
        lock (saying)
        {
            heldSaid ??= [];
        }
    }

    /// <summary>Says what was held to the listeners there now, in order, before anything the server says after.</summary>
    public void ReleaseSaid()
    {
        while (true)
        {
            List<Action> said;
            lock (saying)
            {
                if (heldSaid is not { Count: > 0 })
                {
                    heldSaid = null;
                    return;
                }
                said = heldSaid;
                heldSaid = [];
            }
            foreach (Action say in said)
            {
                say();
            }
        }
    }

    /// <summary>Raises one of the events <see cref="HoldSaid"/> holds, now or once released.</summary>
    private void Say(Action say)
    {
        lock (saying)
        {
            if (heldSaid is not null)
            {
                heldSaid.Add(say);
                return;
            }
        }
        say();
    }

    /// <summary>Where every message to and from every server goes while set, with the server's process and an arrow
    /// for its direction ("-->" to the server); called on the connection's threads.</summary>
    public static Action<int, string>? Trace { get; set; }

    /// <summary>Roslyn has finished loading the projects it was asked to open; raised on any thread.</summary>
    public event EventHandler? ProjectsLoaded;

    /// <summary>How many times the server has said its projects loaded (<see cref="ProjectsLoaded"/>), counted before it is told.</summary>
    public int ProjectLoads => Volatile.Read(ref projectLoads);

    private int projectLoads;

    /// <summary>Where Passenger's project loader in the server gets the projects' design-time builds it asks for. A restore
    /// under way as another client takes the server up has its turn there from then on.</summary>
    public IProjectFeed? Feed
    {
        get => Volatile.Read(ref feed);
        set
        {
            Volatile.Write(ref feed, value);
            if (value is not null && Volatile.Read(ref restore) is { Turn: null } begun)
            {
                UnawaitedWork.Observe(TakeTurnAsync(begun, value));
            }
        }
    }

    private IProjectFeed? feed;

    /// <summary>The restore the server asked for last, until it has ended; its turn once its client has given it one.</summary>
    private sealed record RestoreBegun(int Number)
    {
        public IDisposable? Turn;
    }

    private RestoreBegun? restore;

    /// <summary>The server's turn at restoring, waited for: it restores one after another, so that it asks says that the last
    /// has ended.</summary>
    private async Task RestoreAsync(int number)
    {
        RestoreBegun begun = new(number);
        LetGoOfRestore(Interlocked.Exchange(ref restore, begun));
        if (Feed is { } from)
        {
            await TakeTurnAsync(begun, from).ConfigureAwait(false);
        }
    }

    private async Task TakeTurnAsync(RestoreBegun begun, IProjectFeed from)
    {
        IDisposable? mine = await from.RestoresAsync(gone.Token).ConfigureAwait(false);
        // Another feed's turn given first is kept; one that comes once the restore has ended is nobody's.
        if (mine is not null && Interlocked.CompareExchange(ref begun.Turn, mine, null) is not null)
        {
            mine.Dispose();
        }
        if (Volatile.Read(ref restore) != begun)
        {
            LetGoOfRestore(begun);
        }
    }

    private static void LetGoOfRestore(RestoreBegun? ended)
    {
        if (ended is not null)
        {
            Interlocked.Exchange(ref ended.Turn, null)?.Dispose();
        }
    }

    /// <summary>A restore has ended (the one numbered so; whichever it is once the server has).</summary>
    private void RestoreEnded(int? number = null)
    {
        if (Volatile.Read(ref restore) is { } begun && (number is null || number == begun.Number))
        {
            LetGoOfRestore(Interlocked.Exchange(ref restore, null));
        }
    }

    /// <summary>Cancelled once the server is gone, which takes no turn any more.</summary>
    private readonly CancellationTokenSource gone = new();

    /// <summary>The words the server logs its loads in, as Passenger's loader in it says them; null for a server without it.</summary>
    public LoaderWords? LoaderWords
    {
        get => Volatile.Read(ref loaderWords);
        set => Volatile.Write(ref loaderWords, value);
    }

    private LoaderWords? loaderWords;

    /// <summary>A project's design-time builds given to Passenger's project loader in the server, which loads the project
    /// from them (or, given none, fails to): the project as it named it, and when it asked, so every file on disk before
    /// then is in what it loads. Raised on the answering thread, before the answer goes.</summary>
    public event EventHandler<ProjectGiven>? ProjectGiven;

    /// <summary>Passenger's project loader in the server asked for a project's design-time builds (as it named the project),
    /// which it loads once given: raised on the answering thread before they are looked for, <see cref="ProjectGiven"/>
    /// following once they go.</summary>
    public event EventHandler<string>? ProjectAsked;

    /// <summary>The server's colours moved in a way only it knows (a project reloaded, a file changed elsewhere): the
    /// semantic tokens should be asked for again. Raised on any thread.</summary>
    public event EventHandler? ColoursRefreshRequested;

    /// <summary>Has the request of these parameters, once sent, tell <paramref name="request"/> whether it reached the server
    /// after every word that its colours moved read so far (<see cref="ColoursRefreshRequested"/>, which comes later):
    /// placed as it crosses to the server, not as its caller sends it.</summary>
    internal void Follow(object parameters, SentRequest request) => messages.Follow(parameters, request);

    /// <summary>The server's diagnostics moved in a way only it knows: they should be pulled again, and only they, since
    /// asking a long file's colours again costs the server a second. Raised on any thread.</summary>
    public event EventHandler? DiagnosticsRefreshRequested;

    /// <summary>A document's diagnostics, as a server that pushes them sends them (<c>textDocument/publishDiagnostics</c>:
    /// TypeScript's); raised on any thread.</summary>
    public event EventHandler<PublishDiagnosticsParams>? DiagnosticsPublished;

    /// <summary>The server is done with a version of a document, its diagnostics all pushed
    /// (<see cref="PushPace.SaysWhenDone"/>); raised on any thread, after the pushes that came before.</summary>
    public event EventHandler<VersionedTextDocumentIdentifier>? DocumentAnalyzed;

    /// <summary>A message of the server's own beyond the protocol (ESLint's <c>eslint/status</c>, <c>eslint/noLibrary</c>,
    /// <c>eslint/noConfig</c>, <c>eslint/probeFailed</c>, <c>eslint/openDoc</c>): a request among them is answered at once
    /// with nothing. Raised on any thread.</summary>
    public event EventHandler<ServerMessage>? Said;

    /// <summary>The TypeScript server says which TypeScript it runs: its version, and where it is from (<c>user-setting</c>,
    /// the one it was named; <c>workspace</c>, the project's own node_modules; <c>bundled</c>, the one carried beside it).
    /// Raised on any thread.</summary>
    public event EventHandler<(string Version, string? Source)>? TypeScriptVersion;

    /// <summary>The TypeScript the server last said it runs, null until it has (or for another server).</summary>
    public (string Version, string? Source)? TypeScript { get; private set; }

    /// <summary>Where Razor's questions about a Razor file's HTML go (<see cref="RazorHtml"/>): the HTML language server,
    /// started if it is not yet, or null while there is none, when Passenger answers what it can itself.</summary>
    public Func<CancellationToken, Task<LanguageServer?>>? HtmlServer
    {
        get => client.Html.Server;
        set => client.Html.Server = value;
    }

    public string LogFolder { get; }

    /// <summary>The file this server's log is written to, in <see cref="LogFolder"/>.</summary>
    public string LogPath => log.FilePath;

    /// <summary>The files the server asked the client to watch for it, rather than watch them itself.</summary>
    public WatchedFiles WatchedFiles { get; }

    /// <summary>A line of the client's own in the server's log, timed as the server's are.</summary>
    internal void Note(string line) => log.Write(string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:HH:mm:ss.fff} {line}"));

    /// <summary>What the server's log notes as the server says its projects loaded.</summary>
    public const string LoadedNote = "The server said its projects loaded";

    /// <summary>What the server's log notes as the server says its diagnostics may have changed, every pull before it standing
    /// for nothing (<see cref="Changes"/>).</summary>
    public const string RefreshedNote = "The server said its diagnostics may have changed";

    /// <summary>Why Passenger's extension to the server (<see cref="RoslynExtension"/>) cannot be asked, or null when every
    /// handler of it is active.</summary>
    public Words? ExtensionProblem { get; private set; } = LspWords.NotStarted;

    public JsonElement Capabilities { get; private set; }

    public SemanticTokensLegend? Legend { get; private set; }

    /// <summary>The legend of a Razor file's colours, which Razor registers as it starts: C#'s token types, then markup's
    /// and Razor's own. Null until it has.</summary>
    public SemanticTokensLegend? RazorLegend => client.RazorLegend;

    /// <summary>The diagnostic sources the server registered (Roslyn splits them: syntax, semantic,
    /// analyzers), each pulled on its own.</summary>
    public IReadOnlyList<string?> DiagnosticSources => client.DiagnosticSources;

    /// <summary>Lets go of what Razor gave the client of a closed Razor file's HTML.</summary>
    internal void ForgetRazorHtml(string path) => client.Html.Forget(path);

    /// <summary>A Razor file's HTML as Razor last gave it, its C# blanked out; null before it gave any.</summary>
    internal string? RazorHtmlOf(string path) => client.Html.TextOf(path);

    /// <summary>The HTML server's diagnostics of a Razor file's HTML, on the lines it has as the file does.</summary>
    internal Task<IReadOnlyList<Diagnostic>> RazorHtmlDiagnosticsAsync(string path, string text, CancellationToken cancel) =>
        client.Html.DiagnosticsAsync(path, text, cancel);

    /// <summary>The sources that answer for the whole workspace (<c>workspace/diagnostic</c>), as well as for one document.</summary>
    public IReadOnlyList<string?> WorkspaceDiagnosticSources => client.WorkspaceDiagnosticSources;

    /// <summary>The options set on the server as it stands: those it started with and every change since.</summary>
    public IReadOnlyDictionary<string, object> Options
    {
        get
        {
            lock (options)
            {
                return new Dictionary<string, object>(options, StringComparer.Ordinal);
            }
        }
    }

    /// <summary>Changes several of the server's options at once, which it asks for again once.</summary>
    public void SetOptions(IReadOnlyDictionary<string, object> changed)
    {
        lock (options)
        {
            foreach ((string name, object value) in changed)
            {
                options[name] = value;
            }
        }
        Notify(LspMethods.DidChangeConfiguration, new { settings = new { } });
    }

    /// <summary>Makes the server's options these alone, as one started with them has them, which it asks for again if
    /// they changed: a server another window leaves, or one started ahead of its window, takes its window's.</summary>
    public void ReplaceOptions(IReadOnlyDictionary<string, object> wanted)
    {
        lock (options)
        {
            if (options.Count == wanted.Count && options.All(option => wanted.TryGetValue(option.Key, out object? value) && Equals(option.Value, value)))
            {
                return;
            }
            options.Clear();
            foreach ((string name, object value) in wanted)
            {
                options[name] = value;
            }
        }
        Notify(LspMethods.DidChangeConfiguration, new { settings = new { } });
    }

    /// <summary>Every document's diagnostics from one source, each report given to <paramref name="streamed"/> as the server
    /// sends it, since Roslyn holds the pull open until the source next changes; the answer's own are given back. Given
    /// <paramref name="frameworks"/>, Passenger's extension answers, each multi-targeted project analysed in its framework
    /// alone and every report naming its project, and <paramref name="analysed"/> is called once it has analysed every
    /// source, after the reports it found, before it holds the pull open.</summary>
    public async Task<IReadOnlyList<WorkspaceDocumentDiagnosticReport>> WorkspaceDiagnosticsAsync(string? source, IReadOnlyList<PreviousResultId> previous,
        Action<IReadOnlyList<WorkspaceDocumentDiagnosticReport>> streamed, CancellationToken cancel = default, IReadOnlyDictionary<string, string>? frameworks = null,
        Action? analysed = null)
    {
        string token = string.Create(CultureInfo.InvariantCulture, $"passenger-workspace-diagnostic-{Interlocked.Increment(ref partialResults)}");
        client.Partials[token] = report =>
        {
            if (report is { Items.Count: > 0 })
            {
                streamed(report.Items);
            }
            else if (report is not null && frameworks is not null)
            {
                analysed?.Invoke();
            }
        };
        try
        {
            // How long it is held says nothing of the server, nor is it work in flight.
            string method = frameworks is null ? LspMethods.WorkspaceDiagnostic : Roslyn.Extension.ExtensionMethods.WorkspaceDiagnostic;
            return (await InvokeAsync<WorkspaceDiagnosticReport>(method, new WorkspaceDiagnosticParams(source, previous, token, frameworks), cancel, inFlight: false))?.Items ?? [];
        }
        finally
        {
            // The answer is read apart from the server's other messages: those it sent before it are handled first.
            await HandledSoFarAsync().ConfigureAwait(false);
            client.Partials.TryRemove(token, out _);
        }
    }

    /// <summary>Done once every message the server sent before now has been handled, in the order they are (one at a time).</summary>
    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    private Task HandledSoFarAsync()
    {
        TaskCompletionSource handled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        (rpc.SynchronizationContext ?? throw new InvalidOperationException("The server's messages have no order to wait in")).Post(_ => handled.SetResult(), null);
        return handled.Task;
    }

    /// <summary>An option's value: one changed while running, else Passenger's own, else null, which leaves the server's as it is.</summary>
    private object? Option(string name)
    {
        lock (options)
        {
            return Answered(options, name);
        }
    }

    /// <summary>Whether a Roslyn server started with the options <paramref name="set"/> takes <paramref name="wanted"/> as it
    /// runs (<see cref="ReplaceOptions"/>): told they changed, it asks again for every option, but passes over one answered
    /// empty, so an option set at its start that <paramref name="wanted"/> leaves out stays as it was.</summary>
    public static bool TakesOptions(IReadOnlyDictionary<string, object> set, IReadOnlyDictionary<string, object> wanted) =>
        set.Keys.All(name => Answered(wanted, name) is not null);

    /// <summary>What the server is answered for an option with these set: their value, else Passenger's own, else null.</summary>
    private static object? Answered(IReadOnlyDictionary<string, object> set, string name) =>
        set.TryGetValue(name, out object? value) ? value : Settings.TryGetValue(name, out object? own) ? own : null;

    /// <summary>The process has ended, or been ended by <see cref="Kill"/>, or let go of (<see cref="DisposeAsync"/>).</summary>
    public bool HasExited => killed || (process is null ? ended is not null || socket is not { Connected: true } : !DotnetProcesses.Runs(process));

    /// <summary>The folder of a state's cache holding its servers' copies of the solutions' own analyzers.</summary>
    public const string AnalyzerCopiesFolder = "analyzers";

    /// <summary>Starts the Roslyn language server Passenger ships (under <c>roslyn/</c> beside the app, run from its copy
    /// in <paramref name="stateCache"/> where it may not write there, <see cref="RoslynServerFolder"/>), initializes it for
    /// a folder, and returns once it has said what it can do. Cancelled or failed, it leaves no process behind, at once
    /// rather than once the server answers.</summary>
    public static async Task<LanguageServer> StartRoslynAsync(string folder, string logFolder, CancellationToken cancel, IReadOnlyDictionary<string, object>? options = null,
        string? stateCache = null)
    {
        string from = RoslynServerFolder.ServerFrom;
        string carried = Path.Combine(from, RoslynServerFolder.Assembly);
        if (!File.Exists(carried))
        {
            throw new HelperMissingException(LspWords.RoslynServerMissing, carried);
        }
        string? copy = await RoslynServerFolder.CopyAsync(from, stateCache, cancel).ConfigureAwait(false);
        string server = Path.Combine(copy ?? from, RoslynServerFolder.Assembly);
        Directory.CreateDirectory(logFolder);
        List<string> arguments =
        [
            "--stdio", "--logLevel", "Information", "--telemetryLevel", "off",
            "--extensionLogDirectory", logFolder, "--clientProcessId", Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
        ];
        if (File.Exists(RoslynExtension.Assembly))
        {
            arguments.AddRange(["--extension", RoslynExtension.Assembly]);
        }
        // On the runtime Passenger runs on, whatever the machine has: with no .NET at all, a lone file still has its help.
        ProcessStartInfo start = ChildProcesses.ConservingMemory(ChildProcesses.NamingDotnet(ChildProcesses.HelperCommand(server, arguments), folder));
        // A server's MSBuild nodes are its own: a restart ends them, which would cut short a build that took one up.
        start.Environment[MSBuildNames.NodeHandshakeSalt] += string.Create(CultureInfo.InvariantCulture, $"-server-{Interlocked.Increment(ref started)}");
        if (stateCache is not null)
        {
            // Its restores take the dotnet its PATH finds first: the folder's, though no window has put it on Passenger's yet.
            ChildProcesses.FindingDotnet(start, folder, stateCache);
            // A project of the solution's own analyzers given it as copies by content, which a rebuild never loads all again over.
            start.Environment[Roslyn.Extension.ProjectMethods.AnalyzerCopiesVariable] = Path.Combine(stateCache, AnalyzerCopiesFolder);
        }
        // A temporary folder of its own, where no other server takes away the library code it writes for Go to Declaration.
        (bool ownTemporary, string? alone) = RoslynServerFolder.GiveTemporary(start, stateCache);
        if (ownTemporary)
        {
            // NuGet's scratch stays where Passenger's own restores take it, its extraction locks shared with them.
            NuGetScratch.Give(start);
        }
        // The server's restore is given no property but the build configuration, and off Windows a WPF project restores only with this (NETSDK1100).
        if (!OperatingSystem.IsWindows() && !start.Environment.ContainsKey(MSBuildNames.EnableWindowsTargeting))
        {
            start.Environment[MSBuildNames.EnableWindowsTargeting] = "true";
            // Or every project, a plain one too, would fetch the Windows packs it never uses, and fail to restore offline.
            start.Environment.TryAdd(MSBuildNames.DisableTransitiveFrameworkReferenceDownloads, "true");
        }
        // Its parser recurses unchecked, 2 KB a pattern's level: 16 MB holds the 1,000 brackets a file it's given goes to.
        start.Environment.TryAdd(RuntimeVariables.ThreadStackSize, "1000000");
        // The server collector kept 3 to 5 times the live heap and never gave it back; the workstation one holds near it (#559).
        if (!start.Environment.ContainsKey(RuntimeVariables.GcServer))
        {
            start.Environment[RuntimeVariables.GcServer] = "0";
        }
        LanguageServer server2;
        try
        {
            server2 = await StartCoreAsync(start, folder, logFolder, ClientCapabilities.Value, null, options, null, null, cancel, ServerLocales.InForce).ConfigureAwait(false);
        }
        catch
        {
            // A start that failed or was given up left its process ended: what it wrote in its folder goes with it.
            if (alone is not null)
            {
                UserTemporary.LetGo(alone);
            }
            throw;
        }
        server2.temporary = alone;
        if (copy is not null)
        {
            server2.ServerCopy = copy;
            RoslynServerFolder.Running(copy, server2);
        }
        try
        {
            try
            {
                server2.ExtensionProblem = await RoslynExtension.ActivateAsync(server2, cancel).ConfigureAwait(false);
            }
            catch (LanguageServerFailed failed)
            {
                // The server runs on without it.
                server2.ExtensionProblem = LspWords.ExtensionNotActivated(failed.Why);
            }
        }
        catch
        {
            // A start given up (another folder opened) leaves no server behind.
            server2.Abandon();
            throw;
        }
        return server2;
    }

    /// <summary>Starts a language server other than Roslyn (a web language's, on Node.js), initializes it for a folder
    /// with the capabilities and options it is given, and returns once it has said what it can do. Cancelled or failed,
    /// it leaves no process behind.</summary>
    public static Task<LanguageServer> StartAsync(ServerStart start, CancellationToken cancel)
    {
        Directory.CreateDirectory(start.LogFolder);
        return start.Port is { } port
            ? StartOnPortAsync(start, port, cancel)
            : StartCoreAsync(start.Process ?? throw new ArgumentException("A server on its standard input and output needs its program", nameof(start)), start.Folder,
                start.LogFolder, start.Capabilities, start.InitializationOptions, null, start.Configuration ?? (_ => null), start.Content, cancel);
    }

    /// <summary>A server reached over TCP on a loopback port: its program started first where the start names one, its
    /// output and errors heard into its log, and connected to once it listens; else the one already listening there.</summary>
    private static async Task<LanguageServer> StartOnPortAsync(ServerStart start, int port, CancellationToken cancel)
    {
        Process? process = null;
        if (start.Process is { } program)
        {
            program.RedirectStandardInput = true;
            program.RedirectStandardOutput = true;
            program.RedirectStandardError = true;
            process = ChildProcesses.Start(program);
            ChildProcesses.HoldFamily(process);
        }
        ServerLog log;
        try
        {
            log = process is null ? ServerLog.Begin(start.LogFolder, string.Create(CultureInfo.InvariantCulture, $"port{port}")) : ServerLog.Begin(start.LogFolder, process.Id);
        }
        catch
        {
            if (process is not null)
            {
                End(process);
            }
            throw;
        }
        Task heard = process is null ? Task.CompletedTask : HearAllAsync(process, log);
        UnawaitedWork.Observe(heard);
        TcpClient socket;
        try
        {
            socket = await ConnectAsync(port, process, start.Listening, start.Taken, cancel).ConfigureAwait(false);
        }
        catch
        {
            if (process is not null)
            {
                End(process);
            }
            log.Dispose();
            throw;
        }
        SocketStream stream = new(socket.GetStream());
        TracedStream input = new(stream, process?.Id ?? port, "-->", static () => Trace);
        TracedStream output = new(stream, process?.Id ?? port, "<--", static () => Trace, across: input);
        string who = process is null ? string.Create(CultureInfo.InvariantCulture, $"the server on port {port}") : string.Create(CultureInfo.InvariantCulture, $"{Named(process.StartInfo)}, process {process.Id} on port {port}");
        return await ConnectedAsync(process, socket, who, input, output, log, heard, start.Folder, start.LogFolder, start.Capabilities, start.InitializationOptions,
            null, start.Configuration ?? (_ => null), start.Content, start.TellsRootPath, cancel).ConfigureAwait(false);
    }

    /// <summary>A port's number as its words name it, as written in every language.</summary>
    private static Words Port(int port) => Words.Verbatim(port.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>The connection to a server listening on a loopback port, tried while the program started to serve there
    /// runs, until it listens, <paramref name="limit"/> passes or the port is held where it cannot listen
    /// (<paramref name="taken"/>, asked each second); tried once where no program was started.</summary>
    private static async Task<TcpClient> ConnectAsync(int port, Process? process, TimeSpan limit, Func<int, Words?>? taken, CancellationToken cancel)
    {
        long began = Stopwatch.GetTimestamp();
        for (int tries = 1; ; tries++)
        {
            TcpClient client = new() { NoDelay = true };
            bool connected = false;
            try
            {
                await client.ConnectAsync(IPAddress.Loopback, port, cancel).ConfigureAwait(false);
                connected = true;
                return client;
            }
            catch (SocketException refused)
            {
                if (process is null)
                {
                    throw new LanguageServerFailed(LspWords.NothingListens(Port(port)), LspMethods.Initialize, refused) { Ended = true };
                }
                if (!DotnetProcesses.Runs(process))
                {
                    throw new LanguageServerFailed(LspWords.EndedBeforeListening(ExitCodes.Words(process.ExitCode), Port(port)), LspMethods.Initialize, refused) { Ended = true };
                }
                if (tries % 10 == 0 && taken?.Invoke(port) is { } holder)
                {
                    throw new LanguageServerFailed(LspWords.PortTaken(Port(port), holder), LspMethods.Initialize, refused) { PortTaken = true };
                }
                if (Stopwatch.GetElapsedTime(began) > limit)
                {
                    throw new LanguageServerFailed(LspWords.DidNotListen(Port(port), Durations.Words(limit)), LspMethods.Initialize, refused);
                }
            }
            finally
            {
                if (!connected)
                {
                    client.Dispose();
                }
            }
            await Task.Delay(TimeSpan.FromMilliseconds(100), cancel).ConfigureAwait(false);
        }
    }

    /// <summary>A server program's output and errors heard into its log to their end, which closes the log: one reached
    /// over TCP says nothing of the protocol on them.</summary>
    private static async Task HearAllAsync(Process process, ServerLog log)
    {
        try
        {
            await ChildProcesses.Hear(process, output: log.Write, errors: log.Write).ConfigureAwait(false);
        }
        finally
        {
            log.Dispose();
        }
    }

    private static async Task<LanguageServer> StartCoreAsync(ProcessStartInfo start, string folder, string logFolder, JsonElement capabilities,
        object? initializationOptions, IReadOnlyDictionary<string, object>? options, Func<string?, object?>? configure,
        Func<string, CancellationToken, Task<string>>? content, CancellationToken cancel, string locale = ServerLocales.English)
    {
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        Process process = ChildProcesses.Start(start);
        // Its restores' MSBuild nodes outlive the restores, and would keep the folder they started in for their idle time.
        ChildProcesses.HoldFamily(process);
        // Every message passes the trace from initialize on, so one turned on while the server runs starts at the next.
        TracedStream input = new(process.StandardInput.BaseStream, process.Id, "-->", static () => Trace);
        TracedStream output = new(ChildProcesses.OutputStream(process), process.Id, "<--", static () => Trace, across: input);
        ServerLog log;
        try
        {
            log = ServerLog.Begin(logFolder, process.Id);
        }
        catch
        {
            End(process);
            throw;
        }
        Task errorsHeard = HearErrorsAsync(process, log);
        UnawaitedWork.Observe(errorsHeard);
        return await ConnectedAsync(process, null, string.Create(CultureInfo.InvariantCulture, $"{Named(process.StartInfo)}, process {process.Id}"), input, output, log, errorsHeard, folder, logFolder, capabilities,
            initializationOptions, options, configure, content, false, cancel, locale).ConfigureAwait(false);
    }

    /// <summary>The JSON-RPC connection made over a server's streams, initialized for a folder; a start given up or failed
    /// leaves no server behind.</summary>
    private static async Task<LanguageServer> ConnectedAsync(Process? process, TcpClient? socket, string who, TracedStream input, TracedStream output, ServerLog log,
        Task errorsHeard, string folder, string logFolder, JsonElement capabilities, object? initializationOptions, IReadOnlyDictionary<string, object>? options,
        Func<string?, object?>? configure, Func<string, CancellationToken, Task<string>>? content, bool rootPath, CancellationToken cancel, string locale = ServerLocales.English)
    {
        EnvelopeFormatter formatter = new(Json.Options);
        CountedMessages handler = new(input, output, formatter);
        ClientTarget client = new();
        // One at a time, in order: a progress report handled after its end would leave the load showing.
        JsonRpc rpc = new(handler) { SynchronizationContext = new Microsoft.VisualStudio.Threading.NonConcurrentSynchronizationContext(sticky: false) };
        ToldCancellation.Use(rpc);
        rpc.AddLocalRpcTarget(client, new JsonRpcTargetOptions { UseSingleObjectParameterDeserialization = true });
        LanguageServer server2 = new(process, socket, who, rpc, handler, client, log, errorsHeard, logFolder, options, configure, content);
        client.Owner = server2;
        rpc.StartListening();

        try
        {
            string root = DocumentUris.FromPath(folder);
            InitializeParams initialize = new(Environment.ProcessId, root, [new WorkspaceFolder(root, Path.GetFileName(folder))], capabilities, locale,
                InitializationOptions: initializationOptions, RootPath: rootPath ? folder : null);
            server2.Locale = locale;
            // Given up at once, not cancelled: a start given up ends the server, so it fails with the connection, unseen.
            Task<JsonElement> answer = rpc.InvokeWithParameterObjectAsync<JsonElement>(LspMethods.Initialize, initialize, CancellationToken.None);
            UnawaitedWork.Dismiss(answer);
            JsonElement result = await answer.WaitAsync(cancel).ConfigureAwait(false);
            server2.Capabilities = JsonMembers.Object(result, "capabilities") ?? default;
            if (JsonMembers.Value(JsonMembers.Value(server2.Capabilities, "semanticTokensProvider"), "legend") is { } legend)
            {
                server2.Legend = legend.Deserialize<SemanticTokensLegend>(Json.Options);
            }
            cancel.ThrowIfCancellationRequested();
            // What it said before its answer (Godot's word of the folder it works on) is heard before its start returns.
            await server2.HandledSoFarAsync().ConfigureAwait(false);
            await rpc.NotifyWithParameterObjectAsync(LspMethods.Initialized, new { }).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            // A start given up (another folder opened) or failed leaves no server behind, nor its log held open.
            server2.Abandon();
            if (server2.Failure(LspMethods.Initialize, error, cancel) is { } failed)
            {
                throw failed;
            }
            throw;
        }
        return server2;
    }

    /// <summary>Whether a fault nothing observed is StreamJsonRpc's own word that the connection was lost, on the answer a
    /// request waited for, which it drops when the request's sending fails as the server goes (its caller is told of that
    /// failure, thrown): never thrown itself, so never a caller's.</summary>
    public static bool IsDroppedAnswer(AggregateException unobserved) =>
        unobserved.InnerExceptions.All(e => e is ConnectionLostException { InnerException: null, StackTrace: null });

    /// <summary>Ends a server whose start was given up or failed, at once, with its log: there is no shutdown to ask it for.</summary>
    private void Abandon()
    {
        disposing = true;
        Live.TryRemove(this, out _);
        watch.Dispose();
        memory?.Dispose();
        rpc.Dispose();
        socket?.Dispose();
        if (process is not null)
        {
            End(process);
        }
        log.Dispose();
        LetGoOfTemporary();
    }

    /// <summary>Whether the server said it answers a request (its capability for it, such as <c>renameProvider</c>, there
    /// and not false).</summary>
    public bool Provides(string capability) =>
        JsonMembers.Value(Capabilities, capability) is { ValueKind: not (JsonValueKind.False or JsonValueKind.Null or JsonValueKind.Undefined) };

    /// <summary>Whether the server says its code actions are of kinds none of which is a refactoring (<c>refactor</c>, or one
    /// below it): TypeScript 7's lists quick fixes and source actions alone. A server naming no kinds may offer any.</summary>
    public bool RefactorsNone =>
        JsonMembers.Value(JsonMembers.Object(Capabilities, "codeActionProvider"), "codeActionKinds") is { ValueKind: JsonValueKind.Array } kinds
        && !kinds.EnumerateArray().Any(k => k.ValueKind == JsonValueKind.String && k.GetString() is { } kind
            && (kind == "refactor" || kind.StartsWith("refactor.", StringComparison.Ordinal)));

    /// <summary>Whether the server takes each change of a document as its whole text (<c>textDocumentSync</c>'s change kind
    /// Full, Godot's), not as the edits made.</summary>
    public bool TakesWholeTexts =>
        (JsonMembers.Number(Capabilities, "textDocumentSync") ?? JsonMembers.Number(JsonMembers.Object(Capabilities, "textDocumentSync"), "change")) == FullSync;

    /// <summary>LSP's document sync by whole texts.</summary>
    private const int FullSync = 1;

    /// <summary>The characters after which the server offers completion unasked (<c>completionProvider.triggerCharacters</c>).</summary>
    public IReadOnlyList<string> CompletionTriggers => JsonMembers.Texts(JsonMembers.Object(Capabilities, "completionProvider"), "triggerCharacters");

    /// <summary>The characters the server formats around once typed (<c>documentOnTypeFormattingProvider</c>'s first trigger
    /// and the rest), read once from what it said it does.</summary>
    public IReadOnlyList<string> FormattingTriggers => Capabilities.ValueKind == JsonValueKind.Undefined ? []
        : formattingTriggers ??= TriggersOf(JsonMembers.Object(Capabilities, "documentOnTypeFormattingProvider"));

    private IReadOnlyList<string>? formattingTriggers;

    /// <summary>The characters after which the server may write more on its own (<c>_vs_onAutoInsertProvider</c>'s triggers).</summary>
    public IReadOnlyList<string> AutoInsertTriggers => JsonMembers.Texts(JsonMembers.Object(Capabilities, "_vs_onAutoInsertProvider"), "_vs_triggerCharacters");

    private static List<string> TriggersOf(JsonElement? provider)
    {
        List<string> triggers = [.. JsonMembers.Texts(provider, "moreTriggerCharacter")];
        if (JsonMembers.Text(provider, "firstTriggerCharacter") is { } first)
        {
            triggers.Insert(0, first);
        }
        return triggers;
    }

    /// <summary>The server's error stream heard into its log to its end, which closes the log.</summary>
    private static async Task HearErrorsAsync(Process process, ServerLog log)
    {
        try
        {
            await ChildProcesses.Hear(process, errors: log.Write).ConfigureAwait(false);
        }
        finally
        {
            log.Dispose();
        }
    }

    /// <summary>Ends a server that never finished starting, at once: there is no shutdown to ask it for.</summary>
    private static void End(Process process)
    {
        ChildProcesses.Kill(process);
        process.Dispose();
    }

    /// <summary>A request the server is watched answering: one still waiting after <see cref="SlowRequest"/> has the
    /// server checked, and raises <see cref="NotResponding"/> if that goes unanswered too; <paramref name="about"/> names
    /// what it asks where the method alone does not (an extension handler's, a diagnostic pull's source). One the server
    /// cancels by itself is asked again (<see cref="AsksAgain"/>). A <see cref="LanguageServerFailed"/> when the server does
    /// not answer it.</summary>
    public async Task<T?> RequestAsync<T>(string method, object parameters, CancellationToken cancel = default, string? about = null)
    {
        long texts = Interlocked.Read(ref textsTold);
        long id = Interlocked.Increment(ref requests);
        lock (waiting)
        {
            waiting[id] = (about is null ? method : $"{method} ({about[(about.LastIndexOf('.') + 1)..]})", Stopwatch.GetTimestamp(), asker.Value);
        }
        try
        {
            for (int asked = 1; ; asked++)
            {
                try
                {
                    // Not back on the caller's thread: an answer read where it arrives (completion's) must not wait for a window's.
                    return await InvokeAsync<T>(method, parameters, cancel).ConfigureAwait(false);
                }
                catch (LanguageServerFailed failed) when (AsksAgain(failed, texts, asked))
                {
                }
            }
        }
        finally
        {
            lock (waiting)
            {
                waiting.Remove(id);
            }
        }
    }

    /// <summary>How many times in a row a request the server cancels by itself is asked.</summary>
    private const int Asks = 5;

    /// <summary>Whether a request the server cancelled by itself (one a change made stale) is asked again as it was:
    /// while no open document's text was told changed since, as the places it names would be another text's, and never a
    /// command, which may have done some of its work. One not asked again fails as cancelled, for its caller to ask of the
    /// text as it stands.</summary>
    private bool AsksAgain(LanguageServerFailed failed, long texts, int asked) =>
        failed.Cancelled && asked < Asks && failed.Method != LspMethods.ExecuteCommand && !HasExited && texts == Interlocked.Read(ref textsTold);

    /// <summary>Marks the rest of an async method's flow as asking what nobody waits on (an open file's diagnostics pulled
    /// as the window keeps its marks): a request of it past <see cref="Patience"/> is the log's alone, unless the server
    /// has stopped answering its check too (<see cref="LongWait.Told"/>). Its caller's flow is left as it was.</summary>
    public static void NobodyWaits() => asker.Value = new Asker();

    /// <summary>Marks the rest of an async method's flow as asking for <paramref name="by"/>, whose requests are told as
    /// <see cref="NobodyWaits"/>' are until someone waits on them (<see cref="Asker.Waits"/>).</summary>
    public static void AskedBy(Asker by) => asker.Value = by;

    /// <summary>A notification the caller waits to see sent (the solution to open); a <see cref="LanguageServerFailed"/>
    /// when the server can no longer take it.</summary>
    public async Task NotifyAsync(string method, object parameters)
    {
        Changing(method);
        try
        {
            await (Volatile.Read(ref turn).IsCompleted ? rpc.NotifyWithParameterObjectAsync(method, parameters) : await TellInTurn(method, parameters));
        }
        catch (Exception error) when (Failure(method, error, CancellationToken.None) is { } failed)
        {
            throw failed;
        }
    }

    /// <summary>Refuses the next requests of a method as the server may refuse one or cancel it unanswered (a pull a change
    /// made stale), for a test of what follows. Done once all are refused.</summary>
    public Task RefuseNext(string method, int requests)
    {
        lock (refusing)
        {
            TaskCompletionSource spent = new(TaskCreationOptions.RunContinuationsAsynchronously);
            refusing[method] = (requests, spent);
            return spent.Task;
        }
    }

    /// <summary>Holds the next request or notification of a method whose parameters <paramref name="which"/> takes unsent
    /// until <paramref name="until"/> ends, as a server busy with it holds its answer, or one slow to take in a file
    /// changed on disk (the server's check too, <see cref="IsCheck"/>), for a test of what goes on meanwhile. Done once
    /// one is held.</summary>
    public Task HoldNext(string method, Func<object, bool> which, Task until)
    {
        Hold hold = new(method, which, until, Answered: false, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        lock (holding)
        {
            holding.Add(hold);
        }
        return hold.Holding.Task;
    }

    /// <summary>Holds the next answer to come of a method whose parameters <paramref name="which"/> takes until
    /// <paramref name="until"/> ends, as one the server worked out before what goes on meanwhile, for a test of that: a
    /// request let go before its answer came leaves it to the next. Done once an answer is held.</summary>
    public Task HoldNextAnswer(string method, Func<object, bool> which, Task until)
    {
        Hold hold = new(method, which, until, Answered: true, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        lock (holding)
        {
            holding.Add(hold);
        }
        return hold.Holding.Task;
    }

    /// <summary>A request a test holds: unsent, or its answer once it has come; <see cref="Holding"/> done once it is held.</summary>
    private sealed record Hold(string Method, Func<object, bool> Which, Task Until, bool Answered, TaskCompletionSource Holding);

    private Hold? Held(string method, object parameters, bool answered)
    {
        lock (holding)
        {
            int at = holding.FindIndex(h => h.Method == method && h.Answered == answered && h.Which(parameters));
            if (at < 0)
            {
                return null;
            }
            Hold held = holding[at];
            holding.RemoveAt(at);
            return held;
        }
    }

    private bool Refused(string method)
    {
        lock (refusing)
        {
            if (!refusing.TryGetValue(method, out (int Left, TaskCompletionSource Spent) next) || next.Left == 0)
            {
                return false;
            }
            refusing[method] = (next.Left - 1, next.Spent);
            if (next.Left == 1)
            {
                next.Spent.SetResult();
            }
            return true;
        }
    }

    private async Task<T?> InvokeAsync<T>(string method, object parameters, CancellationToken cancel, bool inFlight = true)
    {
        using IDisposable flight = inFlight ? InFlight.Begin(method, who) : InFlight.None;
        try
        {
            if (Refused(method))
            {
                throw new LanguageServerFailed(LspWords.ServerRefused(Words.Verbatim("as a test asked")), method);
            }
            if (Held(method, parameters, answered: false) is { } unsent)
            {
                unsent.Holding.TrySetResult();
                await unsent.Until.WaitAsync(cancel).ConfigureAwait(false);
            }
            Task<T?> answer = Volatile.Read(ref turn).IsCompleted ? rpc.InvokeWithParameterObjectAsync<T?>(method, parameters, cancel)
                : await AskInTurn<T>(method, parameters, cancel).WaitAsync(cancel).ConfigureAwait(false);
            try
            {
                T? answered = await answer.WaitAsync(cancel).ConfigureAwait(false);
                if (Held(method, parameters, answered: true) is { } kept)
                {
                    kept.Holding.TrySetResult();
                    await kept.Until.WaitAsync(cancel).ConfigureAwait(false);
                }
                return answered;
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                UnawaitedWork.Dismiss(answer);
                throw;
            }
        }
        catch (Exception error) when (Failure(method, error, cancel) is { } failed)
        {
            throw failed;
        }
    }

    /// <summary>The program a server runs, by name: Roslyn's assembly or a web server's script under dotnet or Node.js.</summary>
    private static string Named(ProcessStartInfo start) =>
        start.ArgumentList.FirstOrDefault(a => a.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || a.EndsWith(".js", StringComparison.OrdinalIgnoreCase)
            || a.EndsWith(".cjs", StringComparison.OrdinalIgnoreCase)) is { } program
            ? Path.GetFileNameWithoutExtension(program) : Path.GetFileNameWithoutExtension(start.FileName);

    /// <summary>LSP's error for a request the server refuses as made of a document it has changed since.</summary>
    private const int ContentModified = -32801;

    /// <summary>The connection's exception as the server's failure: gone (it crashed, was ended for hanging or let go for
    /// one started again, the connection disposed or its pipe closed), refused (an error it answered with), or cancelled
    /// by the server rather than the caller (Roslyn cancels what a change made stale, and all it still works on as it is
    /// asked to shut down, which is its end). Null for anything else: the caller's own cancellation, or a bug (an answer
    /// that does not read as asked), which must surface as itself.</summary>
    private LanguageServerFailed? Failure(string method, Exception error, CancellationToken cancel) => error switch
    {
        OperationCanceledException when cancel.IsCancellationRequested => null,
        OperationCanceledException when !disposing => new LanguageServerFailed(LspWords.ServerCancelled, method, error) { Cancelled = true, LetGo = true },
        OperationCanceledException or ConnectionLostException or ObjectDisposedException or IOException => new LanguageServerFailed(
            killed ? LspWords.StoppedResponding : LspWords.StoppedBeforeAnswering, method, error) { Ended = true, LetGo = disposing && !killed },
        RemoteRpcException refused => new LanguageServerFailed(LspWords.ServerRefused(refused.Message.Split('\n')[0].Trim()), method, error)
        {
            Outdated = refused is RemoteInvocationException { ErrorCode: ContentModified },
        },
        _ => null,
    };

    /// <summary>Makes a request nothing waits on the answer to (Razor's word that a file closed), from the thread pool, where
    /// its failure is caught: awaited on a window's thread as it closes, the failure would be left to a dispatcher that never
    /// runs again, unobserved.</summary>
    internal void Tell(string method, object parameters) => UnawaitedWork.Observe(BackgroundWork.Unheld(async () =>
    {
        try
        {
            await InvokeAsync<JsonElement>(method, parameters, CancellationToken.None).ConfigureAwait(false);
        }
        catch (LanguageServerFailed)
        {
            // Gone, or refused: nothing waits on it.
        }
    }));

    /// <summary>Sends a notification nothing waits on (a document's change, its closing). One the server can no longer
    /// take, having ended or been ended, is dropped: a server started again is sent the open documents afresh.</summary>
    public void Notify(string method, object parameters)
    {
        Changing(method);
        UnawaitedWork.Observe(NotifyOrDropAsync(method, parameters));
    }

    /// <summary>Sends a notification, in its turn unless it is the turn others wait behind (<paramref name="ownTurn"/>).</summary>
    private async Task NotifyOrDropAsync(string method, object parameters, bool ownTurn = false)
    {
        try
        {
            if (Held(method, parameters, answered: false) is { } held)
            {
                held.Holding.TrySetResult();
                await held.Until.ConfigureAwait(false);
            }
            await (ownTurn || Volatile.Read(ref turn).IsCompleted ? rpc.NotifyWithParameterObjectAsync(method, parameters) : await TellInTurn(method, parameters));
        }
        catch (Exception error) when (error is ConnectionLostException or ObjectDisposedException or IOException)
        {
        }
    }

    /// <summary>Sends a notification whose parameters are made and written off the caller's thread (a document's whole text
    /// as it opens), in its place among the sends all the same: whatever is sent after it, from any thread, goes after it.
    /// Dropped as <see cref="Notify"/> drops one the server can no longer take.</summary>
    internal void NotifyApart(string method, Func<object> parameters) =>
        TakeTurn(method, () => NotifyOrDropAsync(method, parameters(), ownTurn: true));

    /// <summary>Makes a send of a notification's in its turn, off the caller's thread, the turn over once it ends.</summary>
    private void TakeTurn(string method, Func<Task> send)
    {
        Changing(method);
        Task sent;
        lock (turns)
        {
            Task before = turn;
            turn = sent = BackgroundWork.Run(async () =>
            {
                await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                await send().ConfigureAwait(false);
            });
        }
        UnawaitedWork.Observe(sent);
    }

    /// <summary>How long a document's save or close sent alone waits for the server's word on what came before it, and what
    /// follows it for its word on it: longer than it takes to begin on a message, not on a whole check of a long file.</summary>
    private static readonly TimeSpan AloneWithin = TimeSpan.FromMilliseconds(250);

    /// <summary>The version of each document the server last said it is done with (<see cref="DocumentAnalyzed"/>), by its path.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> doneWith = new(PathNames.Comparer);

    /// <summary>Whether the server last said it is done with this version of a document.</summary>
    internal bool IsDoneWith(string uri, int version) => doneWith.TryGetValue(DocumentUris.ToPath(uri), out int done) && done == version;

    /// <summary>Sends a document's save or close alone: once the server is done with its version last sent, and with what is sent
    /// after waiting until it is done with this too, each for <see cref="AloneWithin"/> at most. A server that takes messages
    /// sent together in any order (F#'s) else puts back the text a save or a close found over a change that came with it.</summary>
    internal void NotifyAlone(string method, object parameters, string uri, int version) => TakeTurn(method, async () =>
    {
        string path = DocumentUris.ToPath(uri);
        await DoneAsync(path, version, null).ConfigureAwait(false);
        await DoneAsync(path, null, () => NotifyOrDropAsync(method, parameters, ownTurn: true)).ConfigureAwait(false);
    });

    /// <summary>Waits until the server is done with a version of a document, or, with none given, makes a send and waits for its
    /// next word on the document whatever its version; <see cref="AloneWithin"/> at most.</summary>
    private async Task DoneAsync(string path, int? version, Func<Task>? send)
    {
        TaskCompletionSource said = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void Said(object? sender, VersionedTextDocumentIdentifier done)
        {
            if ((version is null || done.Version == version) && PathNames.Same(DocumentUris.ToPath(done.Uri), path))
            {
                said.TrySetResult();
            }
        }
        DocumentAnalyzed += Said;
        try
        {
            if (send is not null)
            {
                await send().ConfigureAwait(false);
            }
            // One being ended is waited on for nothing, so a folder closes at once however many files were open.
            if (!disposing && (version is null || !doneWith.TryGetValue(path, out int done) || done != version))
            {
                await Task.WhenAny(said.Task, Task.Delay(Waits.Of(AloneWithin))).ConfigureAwait(false);
            }
        }
        finally
        {
            DocumentAnalyzed -= Said;
        }
    }

    /// <summary>A request made in its turn (<see cref="InTurn"/>): its own task, once it is made.</summary>
    private Task<Task<T?>> AskInTurn<T>(string method, object parameters, CancellationToken cancel) =>
        InTurn(() => rpc.InvokeWithParameterObjectAsync<T?>(method, parameters, cancel), cancel);

    /// <summary>A notification made in its turn (<see cref="InTurn"/>): its own task, once it is made.</summary>
    private Task<Task> TellInTurn(string method, object parameters) => InTurn(() => rpc.NotifyWithParameterObjectAsync(method, parameters), CancellationToken.None);

    /// <summary>Makes a send once those waiting their turn before it have gone, and has those made after it wait for it: the
    /// connection writes its messages in the order their sends are made. Its task is the send's own; cancelled meanwhile,
    /// the send is never made.</summary>
    private Task<TSent> InTurn<TSent>(Func<TSent> send, CancellationToken cancel)
        where TSent : Task
    {
        lock (turns)
        {
            if (!turn.IsCompleted)
            {
                TaskCompletionSource<TSent> made = new(TaskCreationOptions.RunContinuationsAsynchronously);
                turn = AfterAsync(turn, send, made, cancel);
                return made.Task;
            }
        }
        return Task.FromResult(send());
    }

    private static async Task AfterAsync<TSent>(Task before, Func<TSent> send, TaskCompletionSource<TSent> made, CancellationToken cancel)
        where TSent : Task
    {
        // Never on the thread that asked, which holds the turns' lock.
        await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ForceYielding);
        if (cancel.IsCancellationRequested)
        {
            made.TrySetCanceled(cancel);
            return;
        }
        try
        {
            made.TrySetResult(send());
        }
        catch (Exception error)
        {
            made.TrySetException(error);
        }
    }

    /// <summary>Ends a server that stopped answering, at once, since it would answer no shutdown either: every request
    /// waiting on it fails, and <see cref="Exited"/> is not raised, its caller having let it go.</summary>
    public void Kill()
    {
        disposing = true;
        killed = true;
        Live.TryRemove(this, out _);
        // Its callback holds the server, and through it what the client gave it, for as long as the timer runs.
        watch.Dispose();
        memory?.Dispose();
        socket?.Dispose();
        // Its tree and its process group, so a BuildHost it was loading with goes too.
        if (process is not null)
        {
            ChildProcesses.Kill(process);
        }
        LetGoOfTemporary();
    }

    /// <summary>Checks the server, at most once in <see cref="SlowRequest"/>, while a request has waited that long; runs
    /// on the timer's thread each second.</summary>
    private void Watch()
    {
        if (!disposing)
        {
            SayLongWaits();
        }
        if (disposing || hung || Stopwatch.GetElapsedTime(Interlocked.Read(ref checkedAt)) < SlowRequest)
        {
            return;
        }
        string? slowest = null;
        TimeSpan waited = SlowRequest;
        lock (waiting)
        {
            foreach ((string method, long since, _) in waiting.Values)
            {
                TimeSpan age = Stopwatch.GetElapsedTime(since);
                if (age >= waited)
                {
                    (slowest, waited) = (method, age);
                }
            }
        }
        if (slowest is not null && Interlocked.CompareExchange(ref checking, 1, 0) == 0)
        {
            Interlocked.Exchange(ref checkedAt, Stopwatch.GetTimestamp());
            UnawaitedWork.Observe(CheckAsync(slowest, waited));
        }
    }

    /// <summary>Waits for the check's answer, the server's work looked at after each <see cref="ResponseLimit"/> it goes
    /// unanswered: a server working is waited for, said once as <see cref="Busy"/>, and one that did nothing all that while
    /// is not responding.</summary>
    private async Task CheckAsync(string slowest, TimeSpan waited)
    {
        long sent = Stopwatch.GetTimestamp();
        long since = sent;
        TimeSpan used = ProcessorTime();
        bool busy = false;
        try
        {
            // Run apart, so a write held up by a server that reads nothing never holds the limit's clock.
            Task answered = BackgroundWork.Unheld(AnswerAsync);
            while (!await Answered(answered, ResponseLimit).ConfigureAwait(false))
            {
                if (disposing)
                {
                    return;
                }
                TimeSpan now = ProcessorTime();
                string? working = Working(now - used, Stopwatch.GetElapsedTime(since), messages.LastHeard > since, messages.Unanswered.Select(u => u.Method).FirstOrDefault());
                string asked = $"{slowest} waited {Durations.Said(waited)}, then a check went unanswered for {Durations.Said(Stopwatch.GetElapsedTime(sent))}";
                if (working is null)
                {
                    hung = true;
                    string why = $"{asked}, the last {Durations.Said(Stopwatch.GetElapsedTime(since))} with the server using no processor time and sending nothing";
                    Note($"Not responding: {why}: {Conversation()}");
                    NotResponding?.Invoke(this, why);
                    return;
                }
                if (!busy)
                {
                    busy = true;
                    BusySpell spell = new($"{slowest} has waited {Durations.Said(waited + Stopwatch.GetElapsedTime(sent))}", working, Conversation(), Over: false);
                    Note($"Busy: {asked}, the server {working}, so it is waited for: {spell.Conversation}");
                    Busy?.Invoke(this, spell);
                }
                (since, used) = (Stopwatch.GetTimestamp(), now);
            }
            if (busy)
            {
                string after = $"it answered its check after {Durations.Said(Stopwatch.GetElapsedTime(sent))}";
                Note($"No longer busy: {after}");
                Busy?.Invoke(this, new BusySpell(after, string.Empty, string.Empty, Over: true));
            }
        }
        finally
        {
            Interlocked.Exchange(ref checking, 0);
        }
    }

    /// <summary>Whether the check was answered within <paramref name="limit"/>.</summary>
    private static async Task<bool> Answered(Task answered, TimeSpan limit)
    {
        try
        {
            await answered.WaitAsync(limit).ConfigureAwait(false);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>The processor time the server's process has used, user and system; none for a server another program runs,
    /// or one gone.</summary>
    private TimeSpan ProcessorTime()
    {
        if (process is null)
        {
            return TimeSpan.Zero;
        }
        try
        {
            return process.TotalProcessorTime;
        }
        catch (Exception unread) when (unread is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return TimeSpan.Zero;
        }
    }

    /// <summary>What shows a server at work over a stretch (<paramref name="over"/>) of its check going unanswered, in
    /// words for the log; null for nothing: it used under <see cref="WorkingShare"/> of a processor's time, sent nothing,
    /// and asked Passenger nothing still unanswered (<paramref name="owed"/>, the method of the oldest such question).</summary>
    private static string? Working(TimeSpan used, TimeSpan over, bool sent, string? owed) =>
        used.Ticks >= over.Ticks * WorkingShare ? $"used {Durations.Said(used)} of processor time in the last {Durations.Said(over)}"
        : sent ? $"sent messages in the last {Durations.Said(over)}"
        : owed is not null ? $"waits on Passenger's answer to its {owed}"
        : null;

    /// <summary>Whether the server did nothing over the stretch from now (<see cref="Working"/>), once it has passed.</summary>
    internal async Task<bool> RestsAsync(TimeSpan over)
    {
        long since = Stopwatch.GetTimestamp();
        TimeSpan used = ProcessorTime();
        await Task.Delay(over).ConfigureAwait(false);
        return Working(ProcessorTime() - used, Stopwatch.GetElapsedTime(since), messages.LastHeard > since, null) is null;
    }

    private async Task AnswerAsync()
    {
        try
        {
            if (Held(LspMethods.FoldingRange, Check, answered: false) is { } held)
            {
                held.Holding.TrySetResult();
                await held.Until.ConfigureAwait(false);
            }
            await rpc.InvokeWithParameterObjectAsync<JsonElement>(LspMethods.FoldingRange, Check);
            Interlocked.Exchange(ref checkAnsweredAt, Stopwatch.GetTimestamp());
        }
        catch (Exception error) when (error is RemoteRpcException or ObjectDisposedException or IOException or OperationCanceledException)
        {
            // An error is an answer too, and a connection gone is Exited's to report.
        }
    }

    /// <summary>Whether a test's hold (<see cref="HoldNext"/>) takes these parameters for the server's check, which asks
    /// as a fold of no document does.</summary>
    public static bool IsCheck(object parameters) => ReferenceEquals(parameters, Check);

    /// <summary>Whether the server answers its checks: none went unanswered past <see cref="ResponseLimit"/>, and none out
    /// has waited <see cref="SlowRequest"/>, as long as a request waits before the server is checked.</summary>
    private bool Answering() =>
        !hung && (Volatile.Read(ref checking) == 0 || Stopwatch.GetElapsedTime(Interlocked.Read(ref checkedAt)) < SlowRequest);

    /// <summary>Each request that has waited past <see cref="Patience"/> said once, the conversation's words with it, into
    /// the server's log and to <see cref="Waited"/>: told to the person where someone waits on it, or the server has
    /// stopped answering its check, else the log's alone (<see cref="LongWait.Told"/>).</summary>
    private void SayLongWaits()
    {
        List<(string Method, TimeSpan Age, bool WaitedOn)> past = [];
        lock (waiting)
        {
            waitSaid.RemoveWhere(id => !waiting.ContainsKey(id));
            foreach ((long id, (string asked, long since, Asker? by)) in waiting)
            {
                TimeSpan age = Stopwatch.GetElapsedTime(since);
                if (age >= Patience && waitSaid.Add(id))
                {
                    past.Add((asked, age, by?.Waits ?? true));
                }
            }
        }
        if (past.Count == 0)
        {
            return;
        }
        List<(string Method, TimeSpan Age, bool WaitedOn)> told = Answering() ? [.. past.Where(p => p.WaitedOn)] : past;
        List<(string Method, TimeSpan Age, bool WaitedOn)> named = told.Count > 0 ? told : past;
        (string method, TimeSpan longest, _) = named.MaxBy(p => p.Age);
        string more = named.Count > 1 ? $", with {Numbers.Said(named.Count - 1)} more past {Durations.Said(Patience)}" : string.Empty;
        string unwaitedOn = told.Count > 0 ? string.Empty : named.Count > 1 ? ", none of them waited on" : ", nobody waiting on it";
        LongWait wait = new($"{method} has waited {Durations.Said(longest)}{more}{unwaitedOn}", Conversation(), told.Count > 0);
        Note($"{wait.Asked}: {wait.Conversation}");
        Waited?.Invoke(this, wait);
    }

    /// <summary>Where the conversation with the server stands, in words: the requests waiting on it, the oldest first; when
    /// it last answered a check and last sent anything; its requests Passenger has not answered; Passenger's messages not
    /// yet taken in by it; and the last messages each way.</summary>
    public string Conversation()
    {
        List<(string Method, TimeSpan Age)> asking;
        lock (waiting)
        {
            asking = [.. waiting.Values.Select(w => (w.Method, Stopwatch.GetElapsedTime(w.Since))).OrderByDescending(w => w.Item2)];
        }
        IReadOnlyList<(string Method, long Since)> unanswered = messages.Unanswered;
        long unsent = messages.Unsent;
        long heard = messages.LastHeard;
        long check = Interlocked.Read(ref checkAnsweredAt);
        List<string> parts =
        [
            asking.Count == 0 ? "no request waits on it" : $"{Plural.Of(asking.Count, "request")} {Plural.Agreeing(asking.Count, "waits", "wait")} on it ("
                + string.Join(", ", asking.Take(6).Select(a => $"{a.Method} {Durations.Said(a.Age)}")) + (asking.Count > 6 ? ", …" : string.Empty) + ")",
            check == 0 ? "it has answered no check" : $"it answered Passenger's check {Durations.Said(Stopwatch.GetElapsedTime(check))} ago",
            heard == 0 ? "it has sent nothing" : $"it last sent a message {Durations.Said(Stopwatch.GetElapsedTime(heard))} ago",
            unanswered.Count == 0 ? "Passenger owes it no answer"
                : "Passenger has not yet answered its " + string.Join(", ", unanswered.Take(4).Select(u => $"{u.Method} ({Durations.Said(Stopwatch.GetElapsedTime(u.Since))})")),
            unsent == 0 ? "every message Passenger wrote has reached it" : $"{Numbers.Said(unsent)} of Passenger's messages have not yet reached its input",
        ];
        return $"{who}: {string.Join("; ", parts)}. Its last messages: {string.Join(", ", messages.Recent())}";
    }

    /// <summary>Where the conversation stands with each server of this process that has a request waiting, a line each;
    /// empty with none, for a test's words as a wait gives up.</summary>
    public static string Conversations()
    {
        List<string> lines = [];
        foreach (LanguageServer server in Live.Keys)
        {
            bool asking;
            lock (server.waiting)
            {
                asking = server.waiting.Count > 0;
            }
            if (asking || server.messages.Unanswered.Count > 0)
            {
                lines.Add(server.Conversation());
            }
        }
        return string.Join('\n', lines);
    }

    /// <summary>How many servers this process holds that log to a folder, for a test that a start leaves none behind.</summary>
    public static int LiveIn(string logFolder) => Live.Keys.Count(server => server.LogFolder == logFolder);

    /// <summary>Runs one of the server's own commands (<c>workspace/executeCommand</c>) that asks nothing of the client as it
    /// runs (TypeScript's tsserver requests): an edit it asks for is refused.</summary>
    public Task<JsonElement> ExecuteCommandAsync(LspCommand command, CancellationToken cancel = default) =>
        RequestAsync<JsonElement>(LspMethods.ExecuteCommand, new ExecuteCommandParams(command.Command, command.Arguments ?? []), cancel);

    /// <summary>Runs one of the server's own commands (ESLint's fixes, TypeScript's refactorings), what it asks of the client
    /// as it runs taken by <paramref name="run"/>: one such command at a time, so each edit the server asks for is the one's
    /// it came during.</summary>
    public async Task<JsonElement> ExecuteCommandAsync(LspCommand command, CommandRun run, CancellationToken cancel = default)
    {
        await commandRuns.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            Volatile.Write(ref commandRun, run);
            return await ExecuteCommandAsync(command, cancel).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref commandRun, null);
            commandRuns.Release();
        }
    }

    /// <summary>Whether the server runs a command itself: one its <c>executeCommandProvider</c> lists. Roslyn's lists none,
    /// leaving its commands to the client (<see cref="ClientCommands"/>).</summary>
    public bool Runs(string command) => JsonMembers.Texts(JsonMembers.Object(Capabilities, "executeCommandProvider"), "commands").Contains(command);

    /// <summary>A call hierarchy item's callers, each with where the calls are.</summary>
    public async Task<IReadOnlyList<IncomingCall>> IncomingCallsAsync(HierarchyItem item, CancellationToken cancel = default) =>
        await RequestAsync<List<IncomingCall>>(LspMethods.IncomingCalls, new HierarchyItemParams(item), cancel) ?? [];

    public async Task<IReadOnlyList<OutgoingCall>> OutgoingCallsAsync(HierarchyItem item, CancellationToken cancel = default) =>
        await RequestAsync<List<OutgoingCall>>(LspMethods.OutgoingCalls, new HierarchyItemParams(item), cancel) ?? [];

    public async Task<IReadOnlyList<HierarchyItem>> SupertypesAsync(HierarchyItem item, CancellationToken cancel = default) =>
        await RequestAsync<List<HierarchyItem>>(LspMethods.Supertypes, new HierarchyItemParams(item), cancel) ?? [];

    /// <summary>A type hierarchy item's subtypes: in every project its file is in where Passenger's extension answers
    /// (<see cref="Roslyn.Extension.ExtensionMethods.Subtypes"/>), as the server's own finds them only in the one project
    /// the item names.</summary>
    public async Task<IReadOnlyList<HierarchyItem>> SubtypesAsync(HierarchyItem item, CancellationToken cancel = default) =>
        await RequestAsync<List<HierarchyItem>>(ExtensionProblem is null ? Roslyn.Extension.ExtensionMethods.Subtypes : LspMethods.Subtypes, new HierarchyItemParams(item), cancel) ?? [];

    /// <summary>Asks the server to shut down and exit, waits a little for it to go, then ends it and its log. Nothing in it
    /// blocks the caller's thread, the window's included: each wait is awaited, and what follows one runs off it.</summary>
    public async ValueTask DisposeAsync()
    {
        disposing = true;
        Live.TryRemove(this, out _);
        // However it goes, a write into the pipes closed under it included (Node's SIGPIPE, 141), it did not fail.
        if (process is not null)
        {
            ChildProcesses.Ending(process);
        }
        watch.Dispose();
        memory?.Dispose();
        try
        {
            if (!HasExited)
            {
                using CancellationTokenSource limit = new(TimeSpan.FromSeconds(3));
                await Volatile.Read(ref turn).WaitAsync(limit.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                // Given up at its limit, not cancelled: a cancelled request waits for the server's word, which a hung one never gives.
                Task<object?> answer = rpc.InvokeWithCancellationAsync<object?>(LspMethods.Shutdown, [], CancellationToken.None);
                UnawaitedWork.Dismiss(answer);
                await answer.WaitAsync(limit.Token).ConfigureAwait(false);
                await rpc.NotifyAsync(LspMethods.Exit).ConfigureAwait(false);
            }
        }
        catch (Exception error) when (error is OperationCanceledException or ConnectionLostException or RemoteRpcException or ObjectDisposedException)
        {
        }
        rpc.Dispose();
        socket?.Dispose();
        if (process is null)
        {
            // Another program's server goes on without this connection.
            log.Dispose();
            return;
        }
        using (CancellationTokenSource limit = new(TimeSpan.FromSeconds(2)))
        {
            // Its error stream read into its log to its end too, which holds its last words.
            await Task.WhenAll(process.WaitForExitAsync(limit.Token), errorsHeard).WaitAsync(limit.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
        // Killed whether it went or not: a server that exits can leave its BuildHost running, in its process group.
        ChildProcesses.Kill(process);
        process.Dispose();
        log.Dispose();
        LetGoOfTemporary();
    }

    /// <summary>The server's options Passenger sets: parameter name hints before a literal, a null or an indexer's argument,
    /// never where the argument already says the name; type hints on a <c>var</c>, a lambda's parameter and a target-typed
    /// <c>new</c>, none for a collection expression; no file-based program found in the folder by the server itself, since
    /// the client names those it loads (a second project of the same program would answer beside it).</summary>
    private static readonly Dictionary<string, object> Settings = new(StringComparer.Ordinal)
    {
        ["dotnet_enable_automatic_discovery"] = false,
        ["dotnet_enable_inlay_hints_for_parameters"] = true,
        ["dotnet_enable_inlay_hints_for_literal_parameters"] = true,
        ["dotnet_enable_inlay_hints_for_indexer_parameters"] = true,
        ["dotnet_enable_inlay_hints_for_object_creation_parameters"] = false,
        ["dotnet_enable_inlay_hints_for_other_parameters"] = false,
        ["dotnet_suppress_inlay_hints_for_parameters_that_differ_only_by_suffix"] = true,
        ["dotnet_suppress_inlay_hints_for_parameters_that_match_method_intent"] = true,
        ["dotnet_suppress_inlay_hints_for_parameters_that_match_argument_name"] = true,
        ["csharp_enable_inlay_hints_for_types"] = true,
        ["csharp_enable_inlay_hints_for_implicit_variable_types"] = true,
        ["csharp_enable_inlay_hints_for_lambda_parameter_types"] = true,
        ["csharp_enable_inlay_hints_for_implicit_object_creation"] = true,
        ["csharp_enable_inlay_hints_for_collection_expressions"] = false,
    };

    /// <summary>A server's socket read as its pipe is: the connection reset or aborted by the other end (the server's program
    /// gone) is the end of the stream, as a pipe's writer gone is, never a fault of the read nothing awaits; a write after it
    /// fails, as the connection lost.</summary>
    private sealed class SocketStream(NetworkStream inner) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            try
            {
                return inner.Read(buffer);
            }
            catch (IOException reset) when (Ended(reset))
            {
                return 0;
            }
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            try
            {
                return await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            }
            catch (IOException reset) when (Ended(reset))
            {
                return 0;
            }
        }

        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        public override void Write(ReadOnlySpan<byte> buffer) => inner.Write(buffer);

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            inner.WriteAsync(buffer, offset, count, cancellationToken);

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.WriteAsync(buffer, cancellationToken);

        public override void Flush() => inner.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        private static bool Ended(IOException error) =>
            error.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionReset or SocketError.ConnectionAborted or SocketError.Shutdown };

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>The server's log: its standard error and the messages it logs (a project load that never ends says where
    /// it stopped), a file to each server, since Windows lets no second writer open a file one has open and a server
    /// started again while the last one's log is still held would otherwise fail to start. Shared for reading and
    /// deleting, and closed at the stream's end or the server's, so the folder it is in can go.</summary>
    private sealed class ServerLog(string path) : IDisposable
    {
        /// <summary>The servers' logs kept in a folder, the newest: older ones go as a server starts, so a folder that every
        /// server of every session writes to stays small.</summary>
        private const int Kept = 20;

        private readonly StreamWriter writer = new(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true };
        private bool closed;

        public string FilePath { get; } = path;

        /// <summary>A new server's log, named by when it began, so the names sort oldest first, and by its process, the id
        /// the IDE's log names when it ends; the oldest logs past <see cref="Kept"/> are deleted, but those of servers
        /// still running (another window's, another IDE's on the same settings).</summary>
        public static ServerLog Begin(string folder, int processId) => Begin(folder, processId.ToString(System.Globalization.CultureInfo.InvariantCulture));

        /// <summary>A new server's log named by what it is (<c>port6005</c> for one another program runs), which no process
        /// keeps from deletion.</summary>
        public static ServerLog Begin(string folder, string named)
        {
            string[] older;
            try
            {
                older = [.. Directory.EnumerateFiles(folder, "server-*.log").Order(StringComparer.Ordinal)];
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                older = [];
            }
            foreach (string stale in older.SkipLast(Kept - 1).Where(log => !Running(log)))
            {
                try
                {
                    File.Delete(stale);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // Open somewhere that shares no deletion (a reader on Windows): it goes another time.
                }
            }
            return new ServerLog(Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"server-{DateTime.Now:yyyyMMdd-HHmmss}-{named}.log")));
        }

        /// <summary>Whether a log's process, the last part of its name, is running: its own or, its id reused, another's,
        /// which only keeps the log a while longer.</summary>
        private static bool Running(string log)
        {
            string name = Path.GetFileNameWithoutExtension(log);
            if (!int.TryParse(name.AsSpan(name.LastIndexOf('-') + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int id))
            {
                return false;
            }
            try
            {
                using Process process = Process.GetProcessById(id);
                return true;
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>A line the server wrote, or null for the end of its stream, which closes the file.</summary>
        public void Write(string? line)
        {
            lock (writer)
            {
                if (closed)
                {
                    return;
                }
                if (line is null)
                {
                    closed = true;
                    writer.Dispose();
                    return;
                }
                try
                {
                    writer.WriteLine(line);
                }
                catch (IOException)
                {
                    // A log that cannot be written (a full disk) is never the end of the IDE: this runs on the reader's thread.
                }
            }
        }

        public void Dispose() => Write(null);
    }

    /// <summary>What the client answers when the server asks: the options in <see cref="Settings"/>, the rest left to
    /// their defaults, every registration and progress token accepted.</summary>
    private sealed class ClientTarget
    {
        private readonly List<string?> diagnosticSources = [];
        private readonly List<string?> workspaceSources = [];

        /// <summary>What takes each partial result of a request under way, by the token it was asked with.</summary>
        public System.Collections.Concurrent.ConcurrentDictionary<string, Action<WorkspaceDiagnosticReport?>> Partials { get; } = new(StringComparer.Ordinal);

        public IReadOnlyList<string?> WorkspaceDiagnosticSources
        {
            get
            {
                lock (diagnosticSources)
                {
                    return [.. workspaceSources];
                }
            }
        }

        public LanguageServer? Owner { get; set; }

        public RazorHtml Html { get; } = new();

        public SemanticTokensLegend? RazorLegend { get; private set; }

        /// <summary>Whether a registration is one of Razor's: Razor's are each for its files, by a document selector,
        /// where Roslyn's are for every file.</summary>
        private static bool ForRazor(Registration registration) =>
            JsonMembers.Items(registration.RegisterOptions, "documentSelector").Any(filter => JsonMembers.Text(filter, "language") == LanguageIds.Razor);

        public IReadOnlyList<string?> DiagnosticSources
        {
            get
            {
                // One with no identifier repeats what the named ones report: pulled only when there are none.
                lock (diagnosticSources)
                {
                    List<string?> named = diagnosticSources.Where(s => s is not null).ToList();
                    return named.Count > 0 ? named : [null];
                }
            }
        }

        /// <summary>Godot's word that it works on another folder than it was told: its own project's.</summary>
        [JsonRpcMethod(LspMethods.GodotChangeWorkspace)]
        public void GodotChangeWorkspace(JsonElement said)
        {
            if (Owner is { } owner && JsonMembers.Text(said, "path") is { } path)
            {
                owner.OtherFolder = path;
            }
        }

        /// <summary>F#'s word of a project's load, its content JSON written as text: a project loading, loaded with the files
        /// it compiles, or one it could not load with why, and that it is through them all; anything else passed over.</summary>
        [JsonRpcMethod(LspMethods.FSharpNotifyWorkspace)]
        public void FSharpNotifyWorkspace(JsonElement said)
        {
            if (Owner is not { } owner || JsonMembers.ObjectIn(JsonMembers.Text(said, "content") ?? string.Empty) is not { } content)
            {
                return;
            }
            JsonElement? data = JsonMembers.Object(content, "Data");
            switch (JsonMembers.Text(content, "Kind"))
            {
                case "projectLoading" when JsonMembers.Text(data, "Project") is { } project:
                    owner.ProjectLoadSaid(project, new ServerProjectLoad(ServerProjectState.Loading, null));
                    break;
                case "project" when JsonMembers.Text(data, "Project") is { } project:
                    owner.ProjectLoadSaid(project, new ServerProjectLoad(ServerProjectState.Loaded, null)
                    {
                        Files = JsonMembers.Items(data, "Files").Select(file => file.GetString()).OfType<string>().Select(FoundPaths.Canonical).ToFrozenSet(PathNames.Comparer),
                    });
                    break;
                case "workspaceLoad" when JsonMembers.Text(data, "Status") == "finished":
                    owner.OwnProjectsLoaded = true;
                    owner.ProjectLoadsChanged?.Invoke(owner, EventArgs.Empty);
                    break;
                case "error" when JsonMembers.Text(JsonMembers.Object(data, "AdditionalData"), "Project") is { } project:
                    owner.ProjectLoadSaid(project, new ServerProjectLoad(ServerProjectState.Failed, JsonMembers.Text(data, "Message")));
                    break;
            }
        }

        /// <summary>F#'s word that it is done with a version of a document.</summary>
        [JsonRpcMethod(LspMethods.FSharpDocumentAnalyzed)]
        public void FSharpDocumentAnalyzed(JsonElement said)
        {
            if (Owner is { } owner && JsonMembers.Object(said, "textDocument") is { } document && JsonMembers.Text(document, "uri") is { } uri
                && JsonMembers.Number(document, "version") is { } version)
            {
                owner.doneWith[DocumentUris.ToPath(uri)] = version;
                owner.DocumentAnalyzed?.Invoke(owner, new VersionedTextDocumentIdentifier(uri, version));
            }
        }

        [JsonRpcMethod(LspMethods.LogMessage)]
        public void LogMessage(LogMessageParams message) => Heard(message, shown: false);

        [JsonRpcMethod(LspMethods.ShowMessage)]
        public void ShowMessage(LogMessageParams message) => Heard(message, shown: true);

        /// <summary>A message the server logged or asked to show, written in the log and told to whoever listens.</summary>
        private void Heard(LogMessageParams message, bool shown)
        {
            Owner?.log.Write(string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:HH:mm:ss.fff} {(shown ? "Shown: " : string.Empty)}{message.Message}"));
            if (Owner is { } owner)
            {
                owner.Say(() => (shown ? owner.Shown : owner.Logged)?.Invoke(owner, message));
            }
        }

        /// <summary>Roslyn's own showMessage, with commands for VS Code's C# extension (Show C# logs) that have no meaning here.</summary>
        [JsonRpcMethod(LspMethods.ShowToast)]
        public void ShowToast(ShowToastParams toast) => ShowMessage(new LogMessageParams(toast.MessageType, toast.Message));

        /// <summary>Roslyn asks for each option as <c>csharp|group.name</c> or <c>group.name</c>; the ones named in
        /// <see cref="Settings"/> are answered, the rest left to the server's defaults. Another server's sections
        /// (<c>css</c>, <c>html</c>, <c>typescript</c>) are answered as it was started to answer them.</summary>
        [JsonRpcMethod(LspMethods.Configuration)]
        public object?[] Configuration(ConfigurationParams request) => Owner?.configure is { } configure
            ? [.. request.Items.Select(item => configure(item.Section))]
            : [.. request.Items.Select(item => item.Section is { } section ? Owner?.Option(section[(section.LastIndexOfAny(['.', '|']) + 1)..]) : null)];

        /// <summary>A document's diagnostics from a server that pushes them.</summary>
        [JsonRpcMethod(LspMethods.PublishDiagnostics)]
        public void PublishDiagnostics(PublishDiagnosticsParams published)
        {
            if (Owner is { } owner)
            {
                owner.DiagnosticsPublished?.Invoke(owner, published);
            }
        }

        /// <summary>Content the server cannot fetch itself (the JSON server's schemas by their URI, which it is told to leave
        /// to the client); asked of the client's answer, awaited apart from the messages that follow.</summary>
        [JsonRpcMethod("vscode/content")]
        [VerbatimWords("a language server's message read wrongly, or Passenger's answer to one, which the server's log and Passenger's name in English")]
        public async Task<string> Content(JsonElement asked)
        {
            string? uri = asked.ValueKind switch
            {
                JsonValueKind.String => asked.GetString(),
                JsonValueKind.Array when asked.GetArrayLength() > 0 && asked[0].ValueKind == JsonValueKind.String => asked[0].GetString(),
                JsonValueKind.Object => JsonMembers.Text(asked, "uri"),
                _ => null,
            };
            if (uri is null || Owner?.content is not { } content)
            {
                throw new LocalRpcException($"Passenger has no content for {uri ?? asked.ToString()}") { ErrorCode = -32603 };
            }
            try
            {
                return await content(uri, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception error) when (error is not LocalRpcException)
            {
                // The server says so where the file names the schema, to the person, in their language.
                throw new LocalRpcException(error is IWordedFailure worded ? worded.Why.Shown : error.Message) { ErrorCode = -32603 };
            }
        }

        /// <summary>A question for the person with choices (the TypeScript server's, of a version it cannot use): none chosen,
        /// what it said is logged.</summary>
        [JsonRpcMethod(LspMethods.ShowMessageRequest)]
        public object? ShowMessageRequest(LogMessageParams message)
        {
            LogMessage(message);
            return null;
        }

        [JsonRpcMethod(LspMethods.ShowDocument)]
        public object ShowDocument(JsonElement? request = null) => new { success = false };

        /// <summary>An edit a server's own command makes (ESLint's fixes, TypeScript's refactorings): made by the command run
        /// it came during, else refused. Awaited apart from the messages that follow.</summary>
        [JsonRpcMethod(LspMethods.ApplyEdit)]
        public async Task<object> ApplyEdit(JsonElement request)
        {
            if (Owner is not { } owner || Volatile.Read(ref owner.commandRun) is not { } run || JsonMembers.Value(request, "edit") is not { } edit)
            {
                return new { applied = false, failureReason = "Passenger makes a server's edits only for a command it runs" };
            }
            string? refused = await run.Apply(edit.Clone()).ConfigureAwait(false);
            return refused is null ? new { applied = true } : new { applied = false, failureReason = refused };
        }

        /// <summary>The TypeScript server's word, as a refactoring it ran ends, of a name it wrote to be renamed at once: kept for
        /// the command run it came during.</summary>
        [JsonRpcMethod(LspMethods.TypeScriptRename)]
        public object? TypeScriptRename(JsonElement place)
        {
            if (Owner is { } owner && Volatile.Read(ref owner.commandRun) is { } run && JsonMembers.Text(JsonMembers.Object(place, "textDocument"), "uri") is { } uri
                && JsonMembers.Value(place, "position") is { } position && position.Deserialize<LspPosition>(Json.Options) is { } at)
            {
                run.RenameAt = new LspLocation(uri, new LspRange(at, at));
            }
            return null;
        }

        [JsonRpcMethod("eslint/status")]
        public void EslintStatus(JsonElement said) => Say("eslint/status", said);

        [JsonRpcMethod("eslint/exitCalled")]
        public void EslintExitCalled(JsonElement said) => Say("eslint/exitCalled", said);

        [JsonRpcMethod("eslint/showOutputChannel")]
        public void EslintShowOutput(JsonElement? said = null) => Say("eslint/showOutputChannel", said ?? default);

        [JsonRpcMethod("eslint/noLibrary")]
        public object EslintNoLibrary(JsonElement said) => Asked("eslint/noLibrary", said);

        [JsonRpcMethod("eslint/noConfig")]
        public object EslintNoConfig(JsonElement said) => Asked("eslint/noConfig", said);

        [JsonRpcMethod("eslint/probeFailed")]
        public object EslintProbeFailed(JsonElement said) => Asked("eslint/probeFailed", said);

        [JsonRpcMethod("eslint/openDoc")]
        public object EslintOpenDoc(JsonElement said) => Asked("eslint/openDoc", said);

        private void Say(string method, JsonElement said)
        {
            Owner?.log.Write(string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:HH:mm:ss.fff} {method} {(said.ValueKind == JsonValueKind.Undefined ? string.Empty : said.GetRawText())}"));
            if (Owner is { } owner)
            {
                owner.Said?.Invoke(owner, new ServerMessage(method, said.ValueKind == JsonValueKind.Undefined ? said : said.Clone()));
            }
        }

        private object Asked(string method, JsonElement said)
        {
            Say(method, said);
            return new { };
        }

        /// <summary>The TypeScript server's word on which TypeScript it runs, the project's own or the one Passenger carries.</summary>
        [JsonRpcMethod(LspMethods.TypeScriptVersion)]
        public void TypeScriptVersion(JsonElement version)
        {
            Owner?.log.Write(string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:HH:mm:ss.fff} TypeScript {version}"));
            if (Owner is { } owner && JsonMembers.Text(version, "version") is { } number)
            {
                string? source = JsonMembers.Text(version, "source");
                owner.TypeScript = (number, source);
                owner.TypeScriptVersion?.Invoke(owner, (number, source));
            }
        }

        [JsonRpcMethod(LspMethods.RegisterCapability)]
        public object? RegisterCapability(RegistrationParams request)
        {
            foreach (Registration registration in request.Registrations.Where(r => r.Method == LspMethods.DidChangeWatchedFiles))
            {
                Owner?.WatchedFiles.Register(registration.Id, registration.RegisterOptions);
            }
            foreach (Registration registration in request.Registrations.Where(ForRazor))
            {
                if (registration.Method == LspMethods.SemanticTokens && JsonMembers.Value(registration.RegisterOptions, "legend") is { } legend)
                {
                    RazorLegend = legend.Deserialize<SemanticTokensLegend>(Json.Options);
                }
            }
            // Razor's are left out: a Razor file's diagnostics are its one source, pulled as the file's own.
            foreach (Registration registration in request.Registrations.Where(r => r.Method == LspMethods.DocumentDiagnostic && !ForRazor(r)))
            {
                string? identifier = JsonMembers.Text(registration.RegisterOptions, "identifier");
                bool workspace = JsonMembers.Bool(registration.RegisterOptions, "workspaceDiagnostics") == true;
                lock (diagnosticSources)
                {
                    if (!diagnosticSources.Contains(identifier))
                    {
                        diagnosticSources.Add(identifier);
                    }
                    if (workspace && !workspaceSources.Contains(identifier))
                    {
                        workspaceSources.Add(identifier);
                    }
                }
            }
            return null;
        }

        /// <summary>Registrations the server takes back: its files watched, by the protocol's own spelling of the list
        /// (<c>unregisterations</c>) or the plain one.</summary>
        [JsonRpcMethod(LspMethods.UnregisterCapability)]
        public object? UnregisterCapability(JsonElement? request = null)
        {
            if ((JsonMembers.Value(request, "unregisterations") ?? JsonMembers.Value(request, "unregistrations")) is { ValueKind: JsonValueKind.Array } list)
            {
                foreach (JsonElement taken in list.EnumerateArray())
                {
                    if (JsonMembers.Text(taken, "id") is { } id && JsonMembers.Text(taken, "method") == LspMethods.DidChangeWatchedFiles)
                    {
                        Owner?.WatchedFiles.Unregister(id);
                    }
                }
            }
            return null;
        }

        [JsonRpcMethod(LspMethods.WorkDoneProgressCreate)]
        public object? CreateProgress(JsonElement? request = null) => null;

        /// <summary>Work done progress, or a request's partial result where the server names its token and value as work
        /// done progress names them (<see cref="Partial"/>).</summary>
        [JsonRpcMethod(LspMethods.Progress)]
        public void Progress(ProgressParams progress)
        {
            if (WorkProgress.From(progress) is { } work && Owner is { } owner)
            {
                owner.Say(() => owner.Progressed?.Invoke(owner, work));
            }
            else if (progress.Token.ValueKind == JsonValueKind.String && Partials.ContainsKey(progress.Token.GetString()!))
            {
                Partial(progress.Token, progress.Value.ValueKind == JsonValueKind.Object ? progress.Value.Deserialize<WorkspaceDiagnosticReport>(Json.Options) : null);
            }
        }

        /// <summary>A request's partial result, which a server may send with its token and value in order rather than named,
        /// read as the workspace diagnostics' reports it streams, the one request that asks for partial results; one no
        /// request under way asked for is dropped.</summary>
        [JsonRpcMethod(LspMethods.Progress)]
        public void Progress(JsonElement partialToken, WorkspaceDiagnosticReport? partialValue) => Partial(partialToken, partialValue);

        private void Partial(JsonElement partialToken, WorkspaceDiagnosticReport? partialValue)
        {
            if (partialToken.ValueKind == JsonValueKind.String && partialToken.GetString() is { } token && Partials.TryGetValue(token, out Action<WorkspaceDiagnosticReport?>? take))
            {
                take(partialValue);
            }
        }

        [JsonRpcMethod(LspMethods.ProjectInitializationComplete)]
        public void ProjectsLoaded(JsonElement? message = null)
        {
            Owner?.Note(LoadedNote);
            Owner?.Changing(LspMethods.ProjectInitializationComplete);
            if (Owner is { } owner)
            {
                Interlocked.Increment(ref owner.projectLoads);
            }
            Owner?.ProjectsLoaded?.Invoke(Owner, EventArgs.Empty);
        }

        /// <summary>Passenger's project loader in the server asking for a project's design-time builds, from the client's
        /// feed (its project host's builds), what they read that changed since told as changed on disk, kept for the
        /// registrations its load sends; awaited apart from the messages that follow, which go on being handled.</summary>
        [JsonRpcMethod(Roslyn.Extension.ProjectMethods.Info)]
        public async Task<Roslyn.Extension.ProjectInfoResult> ProjectInfo(Roslyn.Extension.ProjectInfoParams asked)
        {
            if (Owner is not { Feed: { } feed } owner)
            {
                return new Roslyn.Extension.ProjectInfoResult(null, "Passenger has no design-time builds to give");
            }
            DateTime at = DateTime.UtcNow;
            owner.Changing(Roslyn.Extension.ProjectMethods.Info);
            owner.ProjectAsked?.Invoke(owner, asked.Path);
            FedProject fed = await feed.InfoAsync(asked.Path, CancellationToken.None).ConfigureAwait(false);
            if (fed.Info.Infos is { } infos)
            {
                owner.WatchedFiles.Given(infos, fed.Inputs ?? []);
            }
            owner.WatchedFiles.Tell(fed.Changed);
            owner.ProjectGiven?.Invoke(owner, new ProjectGiven(asked.Path, at, fed.Changed.Count > 0, fed.Info.Infos));
            return fed.Info;
        }

        /// <summary>The server is to restore, once nothing of the client's restores the same projects.</summary>
        [JsonRpcMethod(Roslyn.Extension.ProjectMethods.Restore)]
        public async Task<Roslyn.Extension.RestoreTurn> Restore(Roslyn.Extension.ServerRestore asked)
        {
            if (Owner is not { } owner)
            {
                return new Roslyn.Extension.RestoreTurn(null, [], null);
            }
            await owner.RestoreAsync(asked.Number).ConfigureAwait(false);
            return owner.Feed is { } feed ? await feed.RestoredByAsync(asked.Due ?? []).ConfigureAwait(false) : new Roslyn.Extension.RestoreTurn(null, [], null);
        }

        [JsonRpcMethod(Roslyn.Extension.ProjectMethods.RestoreEnded)]
        public void RestoreEnded(Roslyn.Extension.ServerRestore ended) => Owner?.RestoreEnded(ended.Number);

        [JsonRpcMethod(LspMethods.SemanticTokensRefresh)]
        public object? RefreshTokens(JsonElement? request = null)
        {
            // Noted as it was read (CountedMessages), perhaps well before now: what came before it was handled first.
            Owner?.ColoursRefreshRequested?.Invoke(Owner, EventArgs.Empty);
            return null;
        }

        [JsonRpcMethod(LspMethods.DiagnosticRefresh)]
        public object? RefreshDiagnostics(JsonElement? request = null)
        {
            Owner?.Note(RefreshedNote);
            Owner?.Changing(LspMethods.DiagnosticRefresh);
            Owner?.DiagnosticsRefreshRequested?.Invoke(Owner, EventArgs.Empty);
            return null;
        }

        [JsonRpcMethod(LspMethods.InlayHintRefresh)]
        public object? RefreshHints(JsonElement? request = null) => null;

        [JsonRpcMethod(LspMethods.CodeLensRefresh)]
        public object? RefreshLenses(JsonElement? request = null) => null;

        [JsonRpcMethod(LspMethods.TelemetryEvent)]
        public void Telemetry(JsonElement? message = null)
        {
        }

        /// <summary>A Razor file's HTML, which Razor sends before it asks HTML's answer at a place in it: the requests below,
        /// each as Razor received it wrapped with the file and its HTML's checksum (<see cref="RazorHtml"/>). Each goes to
        /// the HTML server when there is one; without it, a list answers empty, so Razor goes on with its own part (the C#'s
        /// formatting, its components' completion), and one answers null. The HTML is taken at once, and each request
        /// awaited apart from the messages that follow.</summary>
        [JsonRpcMethod(LspMethods.RazorUpdateHtml)]
        public object? UpdateHtml(JsonElement update)
        {
            Html.UpdateNow(update);
            return null;
        }

        [JsonRpcMethod(LspMethods.Completion)]
        public async Task<object> HtmlCompletion(JsonElement forwarded) =>
            await Html.ForwardAsync(LspMethods.Completion, forwarded).ConfigureAwait(false) is { ValueKind: JsonValueKind.Object or JsonValueKind.Array } answer
                ? answer : Html.Completion(forwarded);

        [JsonRpcMethod(LspMethods.CompletionResolve)]
        public async Task<JsonElement?> HtmlCompletionResolve(JsonElement forwarded) =>
            await Html.ForwardAsync(LspMethods.CompletionResolve, forwarded).ConfigureAwait(false) ?? Asked(forwarded);

        [JsonRpcMethod(LspMethods.CodeActionResolve)]
        public JsonElement? HtmlCodeActionResolve(JsonElement forwarded) => Asked(forwarded);

        [JsonRpcMethod(LspMethods.Formatting)]
        public Task<object> HtmlFormatting(JsonElement forwarded) => List(LspMethods.Formatting, forwarded);

        [JsonRpcMethod(LspMethods.RangeFormatting)]
        public Task<object> HtmlRangeFormatting(JsonElement forwarded) => List(LspMethods.RangeFormatting, forwarded);

        [JsonRpcMethod(LspMethods.OnTypeFormatting)]
        public object[] HtmlOnTypeFormatting(JsonElement? forwarded = null) => [];

        [JsonRpcMethod(LspMethods.CodeAction)]
        public object[] HtmlCodeActions(JsonElement? forwarded = null) => [];

        [JsonRpcMethod(LspMethods.DocumentHighlight)]
        public Task<object> HtmlHighlights(JsonElement forwarded) => List(LspMethods.DocumentHighlight, forwarded);

        [JsonRpcMethod(LspMethods.References)]
        public Task<object> HtmlReferences(JsonElement forwarded) => List(LspMethods.References, forwarded);

        [JsonRpcMethod(LspMethods.FoldingRange)]
        public Task<object> HtmlFolds(JsonElement forwarded) => List(LspMethods.FoldingRange, forwarded);

        [JsonRpcMethod(LspMethods.DocumentColor)]
        public Task<object> HtmlColours(JsonElement forwarded) => List(LspMethods.DocumentColor, forwarded);

        [JsonRpcMethod(LspMethods.ColorPresentation)]
        public Task<object> HtmlColourPresentations(JsonElement forwarded) => List(LspMethods.ColorPresentation, forwarded);

        [JsonRpcMethod(LspMethods.Hover)]
        public Task<JsonElement?> HtmlHover(JsonElement forwarded) => Html.ForwardAsync(LspMethods.Hover, forwarded);

        [JsonRpcMethod(LspMethods.SignatureHelp)]
        public Task<JsonElement?> HtmlSignatureHelp(JsonElement forwarded) => Html.ForwardAsync(LspMethods.SignatureHelp, forwarded);

        [JsonRpcMethod(LspMethods.Definition)]
        public Task<JsonElement?> HtmlDefinition(JsonElement forwarded) => Html.ForwardAsync(LspMethods.Definition, forwarded);

        [JsonRpcMethod(LspMethods.Implementation)]
        public object? HtmlImplementation(JsonElement? forwarded = null) => null;

        [JsonRpcMethod(LspMethods.PrepareRename)]
        public object? HtmlPrepareRename(JsonElement? forwarded = null) => null;

        [JsonRpcMethod(LspMethods.Rename)]
        public Task<JsonElement?> HtmlRename(JsonElement forwarded) => Html.ForwardAsync(LspMethods.Rename, forwarded);

        [JsonRpcMethod(LspMethods.LinkedEditingRange)]
        public object? HtmlLinkedEditing(JsonElement? forwarded = null) => null;

        /// <summary>Asked by Razor after an '=' alone, for an attribute's quotes, which Passenger's typing never asks
        /// for: its tags are closed from Razor's own answer and its HTML (<see cref="LspDocument.AutoInsertAsync"/>).</summary>
        [JsonRpcMethod(LspMethods.OnAutoInsert)]
        public object? HtmlAutoInsert(JsonElement? forwarded = null) => null;

        /// <summary>A forwarded request whose answer is a list: the HTML server's, or none.</summary>
        private async Task<object> List(string method, JsonElement forwarded) =>
            await Html.ForwardAsync(method, forwarded).ConfigureAwait(false) is { ValueKind: JsonValueKind.Array } answer ? answer : Array.Empty<object>();

        /// <summary>The request Razor wrapped, which a resolve answers unchanged: HTML has nothing to add to it.</summary>
        private static JsonElement? Asked(JsonElement forwarded) =>
            JsonMembers.Value(forwarded, "request")?.Clone();
    }
}
