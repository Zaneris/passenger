using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.App.Containers;
using Passenger.Core;

namespace Passenger.App.EditorLinks;

/// <summary>A request of Passenger's plugin refused, or one of the engine's editor refused by it, in the words the plugin is
/// answered with (the person's language, as the editor shows them) and the window says.</summary>
internal sealed class EditorRefused(Words why) : Exception(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A connection of an engine's editor that broke the plugin's protocol, which Passenger ends.</summary>
internal sealed class EditorBroke(Words why) : IOException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A request of an engine's editor it gave no answer to in time, or went before it answered.</summary>
internal sealed class EditorUnanswered(Words why) : TimeoutException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>What a link says of its engine's editor, in that engine's words: a request before hello, a hello naming another
/// project, a request Passenger takes none of, the projects the window is open on, a request unanswered within a limit, and
/// a refusal saying nothing of why.</summary>
internal sealed record EditorLinkWords(Func<Words, Words> AskedBeforeHello, Words NamedAnotherProject, Func<Words, Words> TakesNoRequest,
    Words WindowOpenOnNone, Func<Words, Words> WindowOpenOn, Func<Words, Words> Unanswered, Words RefusedUnsaid);

/// <summary>The window's door for Passenger's plugin in an engine's editor (Godot's addon, Unity's package): a listener on
/// loopback, named while it listens by a file in Passenger's state only the person reads (<see cref="Listings"/>), with
/// the projects' folders, the port, two secrets and Passenger's program. A connection's first line must be the first
/// secret, checked before anything else is read; Passenger then says the second, so the plugin knows the Passenger the
/// file names answered, and each side asks the other in lines of JSON: a request's id, method and params, answered by its
/// id with a result or an error's words, a message with no id only told. Requests are answered on the window's thread by
/// their method's handler (<see cref="Handle"/>); Passenger asks an editor through <see cref="EditorPeer.AskAsync"/>.</summary>
internal abstract class EditorLink<TPeer> : IAsyncDisposable where TPeer : EditorPeer
{
    /// <summary>How long a connection has to say its secret.</summary>
    private static readonly TimeSpan Greeting = TimeSpan.FromSeconds(10);

    private readonly Dictionary<string, Func<TPeer, JsonElement, Task<JsonObject>>> requests = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Action<TPeer, JsonElement>> told = new(StringComparer.Ordinal);
    private readonly List<TPeer> peers = [];
    private readonly CancellationTokenSource ending = new();
    private readonly string listingFolder;
    private TcpListener? listener;
    private byte[] tokenHash = [];
    private string reply = string.Empty;
    private Task? accepting;

    protected EditorLink(string listingFolder, EditorLinkWords words)
    {
        this.listingFolder = listingFolder;
        Words = words;
    }

    /// <summary>What the link says of its engine's editor.</summary>
    public EditorLinkWords Words { get; }

    /// <summary>The projects listened for, while they are; none before and after.</summary>
    public IReadOnlyList<string> Projects { get; private set; } = [];

    /// <summary>The file naming this listener in Passenger's state, while it listens.</summary>
    public string? Listing { get; private set; }

    /// <summary>The editors connected and taken, on the window's thread.</summary>
    public IReadOnlyList<TPeer> Editors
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
    public event EventHandler<TPeer>? EditorGone;

    /// <summary>Where every window listening for an engine's editors is listed, by the folder of Passenger's state the
    /// engine's plugin reads.</summary>
    public static string ListingsIn(string folder) => Path.Combine(State.StateStore.DefaultRoot, folder);

    /// <summary>Where every window listening for this engine's editors is listed.</summary>
    public string Listings => ListingsIn(listingFolder);

    /// <summary>A request's handler by its method, answered with what it returns, or the words of an <see cref="EditorRefused"/>.</summary>
    public void Handle(string method, Func<TPeer, JsonElement, Task<JsonObject>> handler) => requests[method] = handler;

    /// <summary>A told message's handler by its method.</summary>
    public void Hear(string method, Action<TPeer, JsonElement> handler) => told[method] = handler;

    /// <summary>A connection's peer, once it said the secret.</summary>
    protected abstract TPeer Made(TcpClient client, Stream stream);

    /// <summary>The engine's own of an editor's hello, its project and process taken: its versions kept on the peer, and the
    /// answer's result.</summary>
    protected abstract JsonObject Welcome(TPeer peer, JsonElement hello);

    /// <summary>Listens for the editors of the folder's projects (their canonical folders, and other spellings of them the
    /// plugin may know them by), listing the listener in Passenger's state; one listening for other projects stops first. Off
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
        string listings = Listings;
        string listing = Path.Combine(listings, string.Create(CultureInfo.InvariantCulture, $"{Environment.ProcessId}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4))}.json"));
        Listing = listing;
        string text = EditorWire.ListingText([.. projects, .. spellings], port, token, reply, Environment.ProcessId, Product.Program);
        await BackgroundWork.Run(() =>
        {
            OwnFiles.Folder(listings);
            Sweep(listings);
            OwnFiles.Write(listing, text);
        });
        if (listener != started)
        {
            // Stopped while its listing was written, which then names a port no one answers.
            Unlist(listing);
            return;
        }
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
                    // A listing that cannot be deleted names a port no one answers, which the plugin passes over.
                }
            }
        }
    }

    private Task AcceptAsync(TcpListener from, CancellationToken cancel) =>
        Accepting.EachAsync(stop => from.AcceptTcpClientAsync(stop), client => IdeErrors.Observe(ServeAsync(client, cancel)), from.Stop, "An engine editors' link", cancel);

    /// <summary>One connection: its secret checked, then its lines read until it ends.</summary>
    private async Task ServeAsync(TcpClient client, CancellationToken cancel)
    {
        TPeer? peer = null;
        try
        {
            NetworkStream stream = client.GetStream();
            if (!await EditorWire.GreetedAsync(stream, tokenHash, reply, Waits.Of(Greeting), cancel))
            {
                client.Dispose();
                return;
            }
            peer = Made(client, stream);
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
                    IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"The editor {peer.Editor} on {peer.Project} let go of its link"));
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
    private async Task Heard(TPeer peer, JsonElement message)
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
            throw new EditorBroke(Words.AskedBeforeHello(method));
        }
        if (id is not int asked)
        {
            if (told.TryGetValue(method, out Action<TPeer, JsonElement>? hear))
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
                throw new EditorBroke(Words.NamedAnotherProject);
            }
            // Told only once the answer is on the wire: the plugin takes the link by it, before any request of the window's.
            await UiThread.InvokeAsync(() =>
            {
                EditorsChanged?.Invoke(this, EventArgs.Empty);
                return true;
            });
            return;
        }
        IdeErrors.Observe(AnswerAsync(peer, asked, () => requests.TryGetValue(method, out Func<TPeer, JsonElement, Task<JsonObject>>? handle)
            ? UiThread.InvokeAsync(() => handle(peer, parameters))
            : throw new EditorRefused(Words.TakesNoRequest(method))));
    }

    /// <summary>A request answered with what its handler returns, or the words it was refused in.</summary>
    private static async Task AnswerAsync(TPeer peer, int id, Func<Task<JsonObject>> handle)
    {
        JsonObject answer;
        try
        {
            answer = new JsonObject { ["id"] = id, ["result"] = await handle() };
        }
        catch (EditorRefused refused)
        {
            answer = new JsonObject { ["id"] = id, ["error"] = refused.Why.Shown };
        }
        await peer.SendAsync(answer);
    }

    /// <summary>The editor's hello: taken where it names one of these projects, its project and process kept, then the
    /// engine's own (<see cref="Welcome"/>).</summary>
    private JsonObject Hello(TPeer peer, JsonElement hello)
    {
        UiThread.Check();
        string? folder = JsonMembers.Text(hello, "folder");
        if (folder is null || Projects.FirstOrDefault(p => PathNames.Same(PathNames.Canonical(folder), p)) is not { } project)
        {
            throw new EditorRefused(Projects.Count == 0 ? Words.WindowOpenOnNone
                : Words.WindowOpenOn(Plural.Listed(Core.Words.Names(Projects.Select(p => PathNames.Shown(p, null))))));
        }
        peer.Project = project;
        peer.Editor = JsonMembers.Number(hello, "editor") ?? 0;
        JsonObject welcome = Welcome(peer, hello);
        peer.Welcomed = true;
        IdeErrors.Write(string.Create(CultureInfo.InvariantCulture, $"The editor {peer.Editor} on {project} linked"));
        return welcome;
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
            Unlist(listing);
        }
        lock (peers)
        {
            foreach (TPeer peer in peers)
            {
                peer.Dispose();
            }
            peers.Clear();
        }
    }

    /// <summary>A listing deleted.</summary>
    private static void Unlist(string listing)
    {
        try
        {
            File.Delete(listing);
        }
        catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
        {
            // Left, it names a port no one answers, which the plugin passes over and the next Passenger sweeps.
        }
    }

    /// <summary>Stops listening at once; the wait for its connections' taking to end needs no UI thread, and where none was
    /// taking them (it never listened) it has ended as it returns.</summary>
    public ValueTask DisposeAsync()
    {
        UiThread.Check();
        Task cancelled = ending.CancelAsync();
        Stop();
        Task accept = accepting ?? Task.CompletedTask;
        if (cancelled.IsCompletedSuccessfully && accept.IsCompleted)
        {
            ending.Dispose();
            return ValueTask.CompletedTask;
        }
        // Not held: the window's end waits for it with no UI thread to come back to (MainWindow.Ended).
        return new ValueTask(BackgroundWork.Unheld(async () =>
        {
            await cancelled;
            await accept.Ended();
            ending.Dispose();
        }));
    }
}

/// <summary>One engine's editor connected to the window through Passenger's plugin: its project and process, its requests
/// of Passenger answered and Passenger's of it asked.</summary>
internal class EditorPeer : IDisposable
{
    private readonly TcpClient client;
    private readonly Stream stream;
    private readonly EditorLinkWords words;
    private readonly SemaphoreSlim writing = new(1, 1);
    private readonly Dictionary<int, TaskCompletionSource<JsonElement?>> asked = [];
    private int lastAsked;

    public EditorPeer(TcpClient client, Stream stream, EditorLinkWords words)
    {
        this.client = client;
        this.stream = stream;
        this.words = words;
    }

    /// <summary>The folder of the project it edits, as its hello named it.</summary>
    public string Project { get; set; } = string.Empty;

    /// <summary>The editor's process.</summary>
    public int Editor { get; set; }

    /// <summary>Whether its hello named one of the window's projects.</summary>
    public bool Welcomed { get; set; }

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

    /// <summary>Asks the editor: its answer's result, or null where it refused, went, or did not answer within the limit, a
    /// developer machine's, which the link makes as much longer as the machine's waits are (<see cref="Waits.Of"/>).</summary>
    public async Task<JsonElement?> AskAsync(string method, JsonObject parameters, TimeSpan limit, CancellationToken cancel = default) =>
        await ExchangeAsync(method, parameters, limit, cancel) is { } got && JsonMembers.Object(got, "result") is { } result ? result : null;

    /// <summary>Asks the editor as <see cref="AskAsync"/> does: its answer's result, its refusal thrown in the plugin's words
    /// (<see cref="EditorRefused"/>), and no answer as a <see cref="TimeoutException"/>.</summary>
    public async Task<JsonElement> RequestAsync(string method, JsonObject parameters, TimeSpan limit, CancellationToken cancel = default)
    {
        JsonElement got = await ExchangeAsync(method, parameters, limit, cancel)
            ?? throw new EditorUnanswered(words.Unanswered(Durations.Words(Waits.Of(limit))));
        return JsonMembers.Object(got, "result") ?? throw new EditorRefused(JsonMembers.Text(got, "error") is { } error ? Core.Words.Verbatim(error) : words.RefusedUnsaid);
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
            return await answer.Task.WaitAsync(Waits.Of(limit), cancel);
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
