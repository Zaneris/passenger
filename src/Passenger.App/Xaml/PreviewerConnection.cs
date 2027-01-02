using System.Net;
using System.Net.Sockets;
using Avalonia.Remote.Protocol;
using Avalonia.Remote.Protocol.Designer;
using Passenger.Core;

namespace Passenger.App.Xaml;

/// <summary>The port an Avalonia previewer connects to, which takes the connection it makes and no other: any program of the
/// machine may connect before it, and what is taken is sent the file's text. Whose one is the system says
/// (<see cref="TcpPeers"/>); where it doesn't, the previewer's is the one that begins with the session id it was given.</summary>
public sealed class PreviewerConnection : IDisposable
{
    /// <summary>How long a connection the system names no one for has to begin its session, others waiting behind it.</summary>
    private static readonly TimeSpan Beginning = TimeSpan.FromSeconds(20);

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);

    public PreviewerConnection() => listener.Start();

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>What the previewer is given to begin its session with.</summary>
    public string SessionId { get; } = Guid.NewGuid().ToString("N");

    /// <summary>Waits for the previewer's connection and hears it from then on: <paramref name="taken"/> is told of it before
    /// <paramref name="heard"/> of anything it says or <paramref name="broke"/>, each on a thread of the pool. Ends once it is
    /// taken, or the port closed before.</summary>
    /// <param name="isPreviewers">Whether the connection from the first place to the second is the previewer's; null where the system doesn't say.</param>
    public async Task TakeAsync(Func<IPEndPoint, IPEndPoint, Task<bool?>> isPreviewers, Action<IAvaloniaRemoteTransportConnection> taken,
        Action<IAvaloniaRemoteTransportConnection, object> heard, Action<Exception> broke, CancellationToken cancel)
    {
        try
        {
            while (true)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(cancel);
                bool? said = client.Client is { RemoteEndPoint: IPEndPoint peer, LocalEndPoint: IPEndPoint here } ? await isPreviewers(peer, here) : false;
                if (said != false && await HearAsync(Transport.Over(client), said == true, taken, heard, broke, cancel))
                {
                    listener.Stop();
                    return;
                }
                client.Dispose();
                IdeLog.Write(IdeLog.Ide, "Preview: a connection that is not the previewer's was closed");
            }
        }
        catch (Exception over) when (over is SocketException or ObjectDisposedException or OperationCanceledException || over is InvalidOperationException && cancel.IsCancellationRequested)
        {
            // The previewer or its pane went before it connected, or before this began to wait, when .NET says the port doesn't listen.
        }
    }

    /// <summary>Hears a connection, from its start, as a message that comes before its handler waits for one may be lost:
    /// whether it is taken, which one not <paramref name="known"/> is by its first message alone.</summary>
    private async Task<bool> HearAsync(IAvaloniaRemoteTransportConnection opened, bool known, Action<IAvaloniaRemoteTransportConnection> taken,
        Action<IAvaloniaRemoteTransportConnection, object> heard, Action<Exception> broke, CancellationToken cancel)
    {
        TaskCompletionSource<bool> judged = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool ours = false;
        void Judge(bool previewers)
        {
            if (judged.TrySetResult(previewers) && previewers)
            {
                ours = true;
                taken(opened);
            }
        }
        opened.OnMessage += (_, message) =>
        {
            Judge(message is StartDesignerSessionMessage begun && begun.SessionId == SessionId);
            if (ours)
            {
                heard(opened, message);
            }
        };
        opened.OnException += (_, error) =>
        {
            Judge(false);
            if (ours)
            {
                broke(error);
            }
        };
        if (known)
        {
            Judge(true);
        }
        opened.Start();
        await judged.Task.EndedWithin(Waits.Of(Beginning), cancel);
        Judge(false);
        return await judged.Task;
    }

    public void Dispose() => listener.Dispose();

    /// <summary>Avalonia's transport over a connection already taken.</summary>
    private sealed class Transport : BsonTcpTransport
    {
        private static readonly DefaultMessageTypeResolver Messages = new();

        public static IAvaloniaRemoteTransportConnection Over(TcpClient client) => new Transport().CreateTransport(Messages, client.GetStream(), client.Dispose);
    }
}
