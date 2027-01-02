using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Passenger's package in one Unity Editor as a Passenger hears it: linked by the listing naming its project, its
/// secret and hello said, every request of Passenger's recorded and answered, and its own asked.</summary>
internal sealed class UnityEditorStandIn : IDisposable, IAsyncDisposable
{
    private readonly TcpClient client;
    private readonly StreamReader reader;
    private readonly StreamWriter writer;

    /// <summary>Held by each line as it is written: the test's asks and tells and the reading's answers come on threads of
    /// their own, and a writer takes one write at a time.</summary>
    private readonly SemaphoreSlim writing = new(1, 1);

    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement?>> answers = new();
    private readonly Task reading;
    private int asked = 100;

    /// <summary>What the first line the window sent was: a request's method, or "answer".</summary>
    private string? firstHeard;

    private UnityEditorStandIn(TcpClient client)
    {
        this.client = client;
        NetworkStream stream = client.GetStream();
        reader = new StreamReader(stream, Encoding.UTF8, false, 4096, leaveOpen: true);
        writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, leaveOpen: true) { NewLine = "\n", AutoFlush = true };
        reading = Waiting.Apart(ReadAsync);
    }

    /// <summary>The methods Passenger asked, in turn.</summary>
    public ConcurrentQueue<string> Asked { get; } = new();

    /// <summary>What Passenger last asked each method with.</summary>
    public ConcurrentDictionary<string, JsonElement> Params { get; } = new();

    /// <summary>The result each method is answered with, an empty object by default.</summary>
    public ConcurrentDictionary<string, Func<JsonObject>> Results { get; } = new();

    /// <summary>What the editor tells after answering a method, in turn, given what it was asked.</summary>
    public ConcurrentDictionary<string, Func<JsonElement, IReadOnlyList<(string Method, JsonObject Params)>>> Told { get; } = new();

    /// <summary>The listing a Passenger wrote naming the project among its folders: this process's in its state, else any
    /// Passenger's in the state folder given; null before there is one.</summary>
    public static JsonElement? ListingOf(string project, string? state = null)
    {
        string listings = Path.Combine(state ?? StateStore.DefaultRoot, "unity-editors");
        if (!Directory.Exists(listings))
        {
            return null;
        }
        foreach (string file in Directory.EnumerateFiles(listings, "*.json"))
        {
            using JsonDocument read = JsonDocument.Parse(File.ReadAllText(file));
            if ((state is not null || JsonMembers.Number(read.RootElement, "process") == Environment.ProcessId)
                && JsonMembers.Texts(read.RootElement, "folders").Any(f => PathNames.Same(f, project)))
            {
                return read.RootElement.Clone();
            }
        }
        return null;
    }

    /// <summary>The package linked as an editor on the project says it, playing or not, in batch mode or seen, the scenes and prefab
    /// given not saved.</summary>
    public static async Task<UnityEditorStandIn> ConnectAsync(JsonElement listing, string project, bool playing = false, bool batch = false, params string[] unsaved)
    {
        TcpClient connected = new();
        await connected.ConnectAsync(System.Net.IPAddress.Loopback, JsonMembers.Number(listing, "port") ?? 0);
        NetworkStream stream = connected.GetStream();
        await stream.WriteAsync(Encoding.UTF8.GetBytes(JsonMembers.Text(listing, "token") + "\n"));
        List<byte> reply = [];
        for (int next = stream.ReadByte(); next is not ('\n' or -1); next = stream.ReadByte())
        {
            reply.Add((byte)next);
        }
        Assert.Equal(JsonMembers.Text(listing, "reply"), Encoding.UTF8.GetString([.. reply]));
        UnityEditorStandIn standIn = new(connected);
        JsonElement? hello = await standIn.AskAsync("hello", new JsonObject
        {
            ["folder"] = project,
            ["editor"] = 1,
            ["unity"] = SupportedVersions.Unity.Tested,
            ["package"] = 1,
            ["playing"] = playing,
            ["paused"] = false,
            ["batch"] = batch,
            ["unsaved"] = new JsonArray([.. unsaved.Select(path => (JsonNode)path)]),
        });
        Assert.True(hello is not null, $"The window refused the Unity Editor's hello for {project}");
        Assert.True(standIn.firstHeard == "answer", $"The window asked the editor's package {standIn.firstHeard} before answering its hello, which the package takes its link by");
        return standIn;
    }

    /// <summary>Tells the window what needs no answer.</summary>
    public Task TellAsync(string method, JsonObject parameters) => WriteAsync(new JsonObject { ["method"] = method, ["params"] = parameters });

    /// <summary>Asks the window: its answer's result, or null where it refused or went.</summary>
    public async Task<JsonElement?> AskAsync(string method, JsonObject parameters)
    {
        int id = Interlocked.Increment(ref asked);
        TaskCompletionSource<JsonElement?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        answers[id] = answer;
        await WriteAsync(new JsonObject { ["id"] = id, ["method"] = method, ["params"] = parameters });
        return await answer.Task;
    }

    private async Task ReadAsync()
    {
        try
        {
            while (await reader.ReadLineAsync() is { } line)
            {
                using JsonDocument read = JsonDocument.Parse(line);
                JsonElement message = read.RootElement;
                int? id = JsonMembers.Number(message, "id");
                firstHeard ??= JsonMembers.Text(message, "method") ?? "answer";
                if (JsonMembers.Text(message, "method") is { } method)
                {
                    Params[method] = JsonMembers.Object(message, "params")?.Clone() ?? default;
                    Asked.Enqueue(method);
                    JsonObject result = Results.TryGetValue(method, out Func<JsonObject>? made) ? made() : new JsonObject();
                    await WriteAsync(new JsonObject { ["id"] = id, ["result"] = result });
                    foreach ((string told, JsonObject parameters) in Told.TryGetValue(method, out Func<JsonElement, IReadOnlyList<(string Method, JsonObject Params)>>? after) ? after(Params[method]) : [])
                    {
                        await TellAsync(told, parameters);
                    }
                }
                else if (id is int answered && answers.TryRemove(answered, out TaskCompletionSource<JsonElement?>? waiting))
                {
                    waiting.TrySetResult(JsonMembers.Object(message, "result")?.Clone());
                }
            }
        }
        catch (Exception ended) when (ended is IOException or ObjectDisposedException)
        {
            // The window let go of the link.
        }
        finally
        {
            foreach (TaskCompletionSource<JsonElement?> waiting in answers.Values)
            {
                waiting.TrySetResult(null);
            }
            // The writer goes with the link once no line is being written, as one refuses to be let go mid-write.
            await writing.WaitAsync();
            writer.Dispose();
            writing.Release();
        }
    }

    /// <summary>Writes a line to the window once the line before it is written (<see cref="writing"/>).</summary>
    private async Task WriteAsync(JsonObject message)
    {
        await writing.WaitAsync();
        try
        {
            await writer.WriteLineAsync(message.ToJsonString());
        }
        finally
        {
            writing.Release();
        }
    }

    public void Dispose()
    {
        Close();
        Ui.Await(reading, "the stand-in's reading to end with its link");
    }

    /// <summary>Closes the link off any window's thread, its reading waited out.</summary>
    public async ValueTask DisposeAsync()
    {
        Close();
        Assert.True(await Waiting.Within(reading, TimeSpan.FromSeconds(30)), "The stand-in's reading did not end with its link");
    }

    /// <summary>Ends the link, which ends the reading, and with it the writer (<see cref="ReadAsync"/>).</summary>
    private void Close()
    {
        client.Dispose();
        reader.Dispose();
    }
}
