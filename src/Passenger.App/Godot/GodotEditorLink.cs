using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.App.Containers;
using Passenger.Core;

namespace Passenger.App.Godot;

/// <summary>A request of Passenger's addon refused, or one of Godot's editor refused by it, in the words the addon is answered
/// with (the person's language, as Godot's editor shows them) and the window says.</summary>
internal sealed class GodotEditorRefused(Words why) : Exception(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A connection of Godot's editor that broke the addon's protocol, which Passenger ends.</summary>
internal sealed class GodotEditorBroke(Words why) : IOException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A request of Godot's editor it gave no answer to in time, or went before it answered.</summary>
internal sealed class GodotEditorUnanswered(Words why) : TimeoutException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>The window's door for Passenger's addon in Godot's editor (<c>Godot/Addon/passenger.gd</c>): a listener on
/// loopback, named while it listens by a file in Passenger's state only the person reads (<see cref="Listings"/>), with
/// the project's folder, the port and two secrets. A connection's first line must be the first secret, checked before
/// anything else is read, as Aspire's bearer token is; Passenger then says the second, so the addon knows the Passenger
/// the file names answered, and each side asks the other in lines of JSON: a request's id, method and params, answered
/// by its id with a result or an error's words, a message with no id only told. Requests are answered on the window's
/// thread by their method's handler (<see cref="Handle"/>); Passenger asks an editor through
/// <see cref="GodotEditorPeer.AskAsync"/>.</summary>
internal sealed class GodotEditorLink : IAsyncDisposable
{
    /// <summary>The folder of Passenger's state that lists the windows listening, which the addon reads.</summary>
    public const string ListingFolder = "godot-editors";

    /// <summary>How long a connection has to say its secret.</summary>
    private static readonly TimeSpan Greeting = TimeSpan.FromSeconds(10);

    private readonly Dictionary<string, Func<GodotEditorPeer, JsonElement, Task<JsonObject>>> requests = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Action<GodotEditorPeer, JsonElement>> told = new(StringComparer.Ordinal);
    private readonly List<GodotEditorPeer> peers = [];
    private readonly CancellationTokenSource ending = new();
    private TcpListener? listener;
    private byte[] tokenHash = [];
    private string reply = string.Empty;
    private Task? accepting;

    /// <summary>The Godot projects listened for, while they are; none before and after.</summary>
    public IReadOnlyList<string> Projects { get; private set; } = [];

    /// <summary>The file naming this listener in Passenger's state, while it listens.</summary>
    public string? Listing { get; private set; }

    /// <summary>The editors connected and taken, on the window's thread.</summary>
    public IReadOnlyList<GodotEditorPeer> Editors
    {
        get
        {
            lock (peers)
            {
                return [.. peers.Where(p => p.Welcomed)];
            }
        }
    }

    /// <summary>An editor taken or gone, on the window's thread.</summary>
    public event EventHandler? EditorsChanged;

    /// <summary>An editor taken went, on the window's thread: what it relayed ends with it.</summary>
    public event EventHandler<GodotEditorPeer>? EditorGone;

    /// <summary>Where every window listening is listed: Passenger's own state, as the addon finds it.</summary>
    public static string Listings => Path.Combine(State.StateStore.DefaultRoot, ListingFolder);

    /// <summary>A request's handler by its method, answered with what it returns, or the words of a <see cref="GodotEditorRefused"/>.</summary>
    public void Handle(string method, Func<GodotEditorPeer, JsonElement, Task<JsonObject>> handler) => requests[method] = handler;

    /// <summary>A told message's handler by its method.</summary>
    public void Hear(string method, Action<GodotEditorPeer, JsonElement> handler) => told[method] = handler;

    /// <summary>Listens for the editors of the folder's Godot projects (their canonical folders, and other spellings of them the
    /// addon may know them by), listing the listener in Passenger's state; one listening for other projects stops first. Off
    /// the window's thread for the file.</summary>
    public async Task ListenAsync(IReadOnlyList<string> projects, IReadOnlyList<string> spellings)
    {
        UiThread.Check();
        if (projects.Count > 0 && new HashSet<string>(Projects, PathNames.Comparer).SetEquals(projects) || ending.IsCancellationRequested)
        {
            return;
        }
        Stop();
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        reply = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        TcpListener started = new(IPAddress.Loopback, 0);
        started.Start();
        listener = started;
        Projects = projects;
        int port = ((IPEndPoint)started.LocalEndpoint).Port;
        string listing = Path.Combine(Listings, $"{Environment.ProcessId}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4))}.json");
        Listing = listing;
        string text = GodotEditorWire.ListingText([.. projects, .. spellings], port, token, reply, Environment.ProcessId);
        await BackgroundWork.Run(() =>
        {
            OwnFiles.Folder(Listings);
            Sweep(Listings);
            OwnFiles.Write(listing, text);
        });
        // Unheld: it accepts for as long as the folder is open, which no wait for the IDE to be quiet may wait out.
        accepting = BackgroundWork.Unheld(() => AcceptAsync(started, ending.Token));
    }

    /// <summary>The listings of Passengers no longer running, deleted.</summary>
    private static void Sweep(string folder)
    {
        foreach (string file in Directory.EnumerateFiles(folder, "*.json"))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            if (int.TryParse(name.Split('-')[0], System.Globalization.CultureInfo.InvariantCulture, out int process) && process != Environment.ProcessId
                && !DotnetProcesses.Runs(process))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
                {
                    // A listing that cannot be deleted names a port no one answers, which the addon passes over.
                }
            }
        }
    }

    private Task AcceptAsync(TcpListener from, CancellationToken cancel) =>
        Accepting.EachAsync(stop => from.AcceptTcpClientAsync(stop), client => IdeErrors.Observe(ServeAsync(client, cancel)), from.Stop, "The Godot editors' link", cancel);

    /// <summary>One connection: its secret checked, then its lines read until it ends.</summary>
    private async Task ServeAsync(TcpClient client, CancellationToken cancel)
    {
        GodotEditorPeer? peer = null;
        try
        {
            NetworkStream stream = client.GetStream();
            if (!await GodotEditorWire.GreetedAsync(stream, tokenHash, reply, Waits.Of(Greeting), cancel))
            {
                client.Dispose();
                return;
            }
            peer = new GodotEditorPeer(client, stream);
            lock (peers)
            {
                peers.Add(peer);
            }
            await peer.ReadAsync(message => Heard(peer, message), cancel);
        }
        catch (Exception ended) when (ended is IOException or ObjectDisposedException or SocketException or OperationCanceledException)
        {
            // The editor went, or the folder closed: its connection ends.
        }
        finally
        {
            if (peer is not null)
            {
                bool welcomed = peer.Welcomed;
                lock (peers)
                {
                    peers.Remove(peer);
                }
                peer.Dispose();
                if (welcomed)
                {
                    UiThread.Post(() =>
                    {
                        EditorGone?.Invoke(this, peer);
                        EditorsChanged?.Invoke(this, EventArgs.Empty);
                    });
                }
            }
            client.Dispose();
        }
    }

    /// <summary>A message heard: an answer given to its request, a told one handed to its handler, a request answered by its
    /// handler on the window's thread apart from the reading, so a long one (a build) holds up no answer the editor sends
    /// meanwhile; the first request must be hello, naming this project, before which nothing else is taken.</summary>
    private async Task Heard(GodotEditorPeer peer, JsonElement message)
    {
        string? method = JsonMembers.Text(message, "method");
        int? id = JsonMembers.Number(message, "id");
        if (method is null)
        {
            if (id is int answered)
            {
                peer.Answered(answered, message.Clone());
            }
            return;
        }
        JsonElement parameters = (JsonMembers.Object(message, "params") ?? default).Clone();
        if (!peer.Welcomed && method != "hello")
        {
            throw new GodotEditorBroke(GodotWording.AskedBeforeHello(method));
        }
        if (id is not int asked)
        {
            if (told.TryGetValue(method, out Action<GodotEditorPeer, JsonElement>? hear))
            {
                await UiThread.InvokeAsync(() =>
                {
                    hear(peer, parameters);
                    return true;
                });
            }
            return;
        }
        if (method == "hello")
        {
            await AnswerAsync(peer, asked, () => UiThread.InvokeAsync(() => Hello(peer, parameters)));
            if (!peer.Welcomed)
            {
                throw new GodotEditorBroke(GodotWording.NamedAnotherProject);
            }
            return;
        }
        IdeErrors.Observe(AnswerAsync(peer, asked, () => requests.TryGetValue(method, out Func<GodotEditorPeer, JsonElement, Task<JsonObject>>? handle)
            ? UiThread.InvokeAsync(() => handle(peer, parameters))
            : throw new GodotEditorRefused(GodotWording.TakesNoRequest(method))));
    }

    /// <summary>A request answered with what its handler returns, or the words it was refused in.</summary>
    private static async Task AnswerAsync(GodotEditorPeer peer, int id, Func<Task<JsonObject>> handle)
    {
        JsonObject answer;
        try
        {
            answer = new JsonObject { ["id"] = id, ["result"] = await handle() };
        }
        catch (GodotEditorRefused refused)
        {
            answer = new JsonObject { ["id"] = id, ["error"] = refused.Why.Shown };
        }
        await peer.SendAsync(answer);
    }

    /// <summary>The editor's hello: taken where it names one of these projects, its project, process and versions kept.</summary>
    private JsonObject Hello(GodotEditorPeer peer, JsonElement hello)
    {
        UiThread.Check();
        string? folder = JsonMembers.Text(hello, "folder");
        if (folder is null || Projects.FirstOrDefault(p => PathNames.Same(PathNames.Canonical(folder), p)) is not { } project)
        {
            throw new GodotEditorRefused(Projects.Count == 0 ? GodotWording.WindowOpenOnNone
                : GodotWording.WindowOpenOn(Plural.Listed(Words.Names(Projects.Select(p => PathNames.Shown(p, null))))));
        }
        peer.Project = project;
        peer.Editor = JsonMembers.Number(hello, "editor") ?? 0;
        peer.Godot = JsonMembers.Text(hello, "godot");
        peer.Addon = JsonMembers.Number(hello, "addon") ?? 0;
        peer.Welcomed = true;
        EditorsChanged?.Invoke(this, EventArgs.Empty);
        return new JsonObject
        {
            ["passenger"] = Product.Version,
            ["said"] = GodotWording.PlayBuildsHere.Shown,
        };
    }

    /// <summary>Stops listening: its listing deleted, every editor's connection ended.</summary>
    private void Stop()
    {
        listener?.Stop();
        listener = null;
        Projects = [];
        if (Listing is { } listing)
        {
            Listing = null;
            try
            {
                File.Delete(listing);
            }
            catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
            {
                // Left, it names a port no one answers, which the addon passes over and the next Passenger sweeps.
            }
        }
        lock (peers)
        {
            foreach (GodotEditorPeer peer in peers)
            {
                peer.Dispose();
            }
            peers.Clear();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await ending.CancelAsync();
        Stop();
        if (accepting is { } accept)
        {
            await accept.Ended();
        }
        ending.Dispose();
    }
}

/// <summary>One Godot editor connected to the window through Passenger's addon: its process, Godot's version and the
/// addon's, its requests of Passenger answered and Passenger's of it asked.</summary>
internal sealed class GodotEditorPeer : IDisposable
{
    private readonly TcpClient client;
    private readonly Stream stream;
    private readonly SemaphoreSlim writing = new(1, 1);
    private readonly Dictionary<int, TaskCompletionSource<JsonElement?>> asked = [];
    private int lastAsked;

    public GodotEditorPeer(TcpClient client, Stream stream)
    {
        this.client = client;
        this.stream = stream;
    }

    /// <summary>The folder of the Godot project it edits, as its hello named it, by which its res:// paths are read.</summary>
    public string Project { get; set; } = string.Empty;

    /// <summary>The editor's process, which its games name as theirs.</summary>
    public int Editor { get; set; }

    /// <summary>Godot's version as the editor says it.</summary>
    public string? Godot { get; set; }

    /// <summary>The addon's version.</summary>
    public int Addon { get; set; }

    /// <summary>Whether its hello named one of the window's projects.</summary>
    public bool Welcomed { get; set; }

    /// <summary>The games its sessions play, relayed into the window by session id, on the window's thread.</summary>
    public Dictionary<int, GodotGame> Games { get; } = [];

    /// <summary>The scene the editor edits, as it last said, which its games' live editing is set back to.</summary>
    public string EditedScene { get; set; } = string.Empty;

    /// <summary>The edits made since Play's last build, kept for each game it starts held, which takes its own copy.</summary>
    public Debugging.BuiltEdits? Kept { get; set; }

    /// <summary>Whether the next Play Passenger asked for is debugged (true) or only run (false); null for the editor's own
    /// Play, which Settings decides.</summary>
    public bool? Debugs { get; set; }

    /// <summary>Whether the next Play Passenger asked for builds first, as its configuration says; null for the editor's own
    /// Play, which always does.</summary>
    public bool? Builds { get; set; }

    /// <summary>The scenes the editor has open, by res:// path, as it last said.</summary>
    public IReadOnlyCollection<string> OpenScenes { get; set; } = [];

    /// <summary>The scenes it holds unsaved edits in, as it last said; none from a Godot that cannot say (<see cref="SaysUnsaved"/>).</summary>
    public IReadOnlyCollection<string> UnsavedScenes { get; set; } = [];

    /// <summary>Whether its Godot says which scenes hold unsaved edits (4.7 and newer).</summary>
    public bool SaysUnsaved { get; set; }

    /// <summary>The resource file its inspector shows, by res:// path, or null.</summary>
    public string? Inspected { get; set; }

    /// <summary>The scene and node Passenger last asked the editor to select, whose selection the editor then tells back and
    /// Passenger does not follow; null once told or for none.</summary>
    public (string Scene, string Node)? SelectionAsked { get; set; }

    /// <summary>Whether Passenger asked the editor to play, its game yet to begin.</summary>
    public bool PlayAsked { get; set; }

    /// <summary>Whether a game the editor plays because Passenger asked still plays, which Stop ends in the editor.</summary>
    public bool PlaysForPassenger { get; set; }

    /// <summary>Each line read handed on, until the connection ends.</summary>
    public async Task ReadAsync(Func<JsonElement, Task> heard, CancellationToken cancel)
    {
        using StreamReader reader = new(stream, Encoding.UTF8, false, 4096, leaveOpen: true);
        try
        {
            while (await reader.ReadLineAsync(cancel) is { } line)
            {
                JsonDocument read;
                try
                {
                    read = JsonDocument.Parse(line);
                }
                catch (JsonException)
                {
                    continue;
                }
                using (read)
                {
                    if (read.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        await heard(read.RootElement);
                    }
                }
            }
        }
        finally
        {
            End();
        }
    }

    /// <summary>Asks the editor: its answer's result, or null where it refused, went, or did not answer within the limit.</summary>
    public async Task<JsonElement?> AskAsync(string method, JsonObject parameters, TimeSpan limit, CancellationToken cancel = default) =>
        await ExchangeAsync(method, parameters, limit, cancel) is { } got && JsonMembers.Object(got, "result") is { } result ? result : null;

    /// <summary>Asks the editor as <see cref="AskAsync"/> does: its answer's result, its refusal thrown in the addon's words
    /// (<see cref="GodotEditorRefused"/>), and no answer as a <see cref="TimeoutException"/>.</summary>
    public async Task<JsonElement> RequestAsync(string method, JsonObject parameters, TimeSpan limit, CancellationToken cancel = default)
    {
        JsonElement got = await ExchangeAsync(method, parameters, limit, cancel)
            ?? throw new GodotEditorUnanswered(GodotWording.EditorUnanswered(Durations.Words(limit)));
        return JsonMembers.Object(got, "result") ?? throw new GodotEditorRefused(JsonMembers.Text(got, "error") is { } error ? Words.Verbatim(error) : GodotWording.EditorRefusedUnsaid);
    }

    /// <summary>A request's answer whole, or null where the editor went or did not answer within the limit.</summary>
    private async Task<JsonElement?> ExchangeAsync(string method, JsonObject parameters, TimeSpan limit, CancellationToken cancel)
    {
        TaskCompletionSource<JsonElement?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int id;
        lock (asked)
        {
            id = ++lastAsked;
            asked[id] = answer;
        }
        await SendAsync(new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters });
        try
        {
            return await answer.Task.WaitAsync(limit, cancel);
        }
        catch (TimeoutException)
        {
            return null;
        }
        finally
        {
            lock (asked)
            {
                asked.Remove(id);
            }
        }
    }

    /// <summary>Tells the editor what needs no answer.</summary>
    public Task TellAsync(string method, JsonObject parameters) => SendAsync(new JsonObject { ["method"] = method, ["params"] = parameters });

    internal void Answered(int id, JsonElement message)
    {
        TaskCompletionSource<JsonElement?>? waiting;
        lock (asked)
        {
            asked.Remove(id, out waiting);
        }
        waiting?.TrySetResult(message);
    }

    /// <summary>A message written whole, one at a time.</summary>
    internal async Task SendAsync(JsonObject message)
    {
        byte[] line = Encoding.UTF8.GetBytes(message.ToJsonString() + "\n");
        await writing.WaitAsync();
        try
        {
            await stream.WriteAsync(line);
        }
        catch (Exception gone) when (gone is IOException or ObjectDisposedException or SocketException)
        {
            // The editor went: what it was told is lost with it.
        }
        finally
        {
            writing.Release();
        }
    }

    /// <summary>Every request left ends unanswered.</summary>
    private void End()
    {
        lock (asked)
        {
            foreach (TaskCompletionSource<JsonElement?> waiting in asked.Values)
            {
                waiting.TrySetResult(null);
            }
            asked.Clear();
        }
    }

    public void Dispose()
    {
        End();
        client.Dispose();
    }
}
