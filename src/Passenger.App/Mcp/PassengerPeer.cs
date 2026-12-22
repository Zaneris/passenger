using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>A Passenger an agent's calls go on to: a person's window its relay joined, or one with no window that answers
/// for another worktree (<see cref="WorktreePassengers"/>). Each call is sent as the agent made it, what the other end tells
/// of it passed on as this call's own progress, in the order told and before its answer; the agent giving a call up is told
/// there too. Any thread.</summary>
internal sealed class PassengerPeer : IAsyncDisposable
{
    /// <summary>How long a call's failure waits for its connection's end to be told, as the thread pool may run it late on a
    /// busy machine; only a failure that is no such end waits it out.</summary>
    private static readonly TimeSpan EndingLimit = TimeSpan.FromSeconds(5);

    /// <summary>The calls under way that their agent asked progress of, by the token the other end tells it under.</summary>
    private readonly ConcurrentDictionary<ProgressToken, AgentCall> told = new();

    private McpClient? client;

    /// <summary>A notification that is no call's progress, by its method.</summary>
    public event Action<string>? Notified;

    /// <summary>The connection to a Passenger over <paramref name="transport"/>, made as <paramref name="agent"/>, whose name
    /// a window shows the person when it asks, in the protocol version the agent agreed with this server, so what the other
    /// end answers, passed on as it is, has nothing of a later version in it.</summary>
    public static async Task<PassengerPeer> ConnectAsync(IClientTransport transport, Implementation? agent, string? protocol, CancellationToken cancel)
    {
        PassengerPeer peer = new();
        peer.client = await McpClient.CreateAsync(new InOrder(PeerTransport.Of(transport), peer.Heard), new McpClientOptions
        {
            ClientInfo = agent ?? new Implementation { Name = "An agent", Version = "0" },
            ProtocolVersion = protocol,
            // This build's own server always answers the latest version's probe, so it is waited for, never given up on.
            DiscoverProbeTimeout = Timeout.InfiniteTimeSpan,
        }, cancellationToken: cancel);
        return peer;
    }

    private McpClient Client => client ?? throw new InvalidOperationException("The connection to a Passenger is not made yet");

    /// <summary>The connection's end, however it came.</summary>
    public Task Completion => Client.Completion;

    /// <summary>Whether a call under way has its progress told, which the other end writes at any moment.</summary>
    public bool Telling => !told.IsEmpty;

    /// <summary>One call of the agent's sent on, as <paramref name="call"/> has it, and its answer; null where the connection
    /// ended before it answered. The other end's own error answers (a protocol error) are thrown as they came.</summary>
    public async Task<CallToolResult?> CallAsync(CallToolRequestParams call, AgentCall telling, CancellationToken cancel)
    {
        string name = $"agent-{Guid.NewGuid():N}";
        RequestId id = new(name);
        // Its progress is told under a token of this connection's, which the call's agent hears as its own.
        ProgressToken? asked = telling.Token is null ? null : new ProgressToken(name);
        if (asked is { } token)
        {
            told[token] = telling;
        }
        try
        {
            Task<CallToolResult> answer = Client.SendRequestAsync<CallToolRequestParams, CallToolResult>(RequestMethods.ToolsCall, Forwarded(call, asked), requestId: id).AsTask();
            return await answer.WaitAsync(cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // The agent gave up: the other end is told, as the protocol has it, and stops waiting on the call.
            try
            {
                await Client.SendNotificationAsync(NotificationMethods.CancelledNotification, new CancelledNotificationParams { RequestId = id });
            }
            catch (Exception error) when (error is IOException or McpException or ObjectDisposedException or InvalidOperationException)
            {
                // It went too.
            }
            throw;
        }
        catch (Exception error) when (error is not McpProtocolException && !cancel.IsCancellationRequested)
        {
            if (!await EndedAsync(cancel))
            {
                throw;
            }
            return null;
        }
        finally
        {
            if (asked is { } forwarded)
            {
                told.TryRemove(forwarded, out _);
            }
        }
    }

    /// <summary>Whether a call's failure is its connection ending: the session fails the calls still waiting as its reader
    /// stops, and says it is complete only a moment after, on another of the pool's threads.</summary>
    public async Task<bool> EndedAsync(CancellationToken cancel)
    {
        try
        {
            await Completion.WaitAsync(EndingLimit, cancel);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await Client.DisposeAsync();
        }
        catch (Exception error) when (error is IOException or McpException or ObjectDisposedException or OperationCanceledException)
        {
            // Gone already.
        }
    }

    /// <summary>The agent's call as the other end is sent it: the same, but for its progress token, this connection's own or none.</summary>
    private static CallToolRequestParams Forwarded(CallToolRequestParams call, ProgressToken? token)
    {
        JsonObject sent = JsonSerializer.SerializeToNode(call, McpJsonUtilities.DefaultOptions)!.AsObject();
        JsonObject meta = sent["_meta"] as JsonObject ?? [];
        meta.Remove("progressToken");
        if (token is { } given)
        {
            meta["progressToken"] = JsonSerializer.SerializeToNode(given, McpJsonUtilities.DefaultOptions);
        }
        if (meta.Count == 0)
        {
            sent.Remove("_meta");
        }
        else
        {
            sent["_meta"] = meta;
        }
        return sent.Deserialize<CallToolRequestParams>(McpJsonUtilities.DefaultOptions)!;
    }

    /// <summary>What the other end told: a call's progress, passed on to its agent, or a notification of its own.</summary>
    private void Heard(JsonRpcNotification notification)
    {
        if (notification.Method != NotificationMethods.ProgressNotification)
        {
            Notified?.Invoke(notification.Method);
        }
        else if (notification.Params?.Deserialize<ProgressNotificationParams>(McpJsonUtilities.DefaultOptions) is { } progress
            && told.TryGetValue(progress.ProgressToken, out AgentCall? call))
        {
            call.Heard(progress.Progress.Message);
        }
    }

    /// <summary>The connection, what it tells heard as each message is read, in the order the other end wrote them, so a
    /// call's last word reaches the call before the answer written after it.</summary>
    private sealed class InOrder(IClientTransport inner, Action<JsonRpcNotification> heard) : IClientTransport
    {
        public string Name => inner.Name;

        public async Task<ITransport> ConnectAsync(CancellationToken cancellationToken = default) =>
            new Connected(await inner.ConnectAsync(cancellationToken).ConfigureAwait(false), heard);

        private sealed class Connected(ITransport transport, Action<JsonRpcNotification> heard) : ITransport
        {
            public string? SessionId => transport.SessionId;

            public ChannelReader<JsonRpcMessage> MessageReader { get; } = new Reader(transport.MessageReader, heard);

            public Task SendMessageAsync(JsonRpcMessage message, CancellationToken cancellationToken = default) =>
                transport.SendMessageAsync(message, cancellationToken);

            public ValueTask DisposeAsync() => transport.DisposeAsync();
        }

        private sealed class Reader(ChannelReader<JsonRpcMessage> messages, Action<JsonRpcNotification> heard) : ChannelReader<JsonRpcMessage>
        {
            public override Task Completion => messages.Completion;

            public override bool TryRead([MaybeNullWhen(false)] out JsonRpcMessage item)
            {
                if (!messages.TryRead(out item))
                {
                    return false;
                }
                if (item is JsonRpcNotification notification)
                {
                    heard(notification);
                }
                return true;
            }

            public override ValueTask<bool> WaitToReadAsync(CancellationToken cancellationToken = default) => messages.WaitToReadAsync(cancellationToken);
        }
    }
}
