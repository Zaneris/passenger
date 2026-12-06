using System.Net;
using System.Net.Sockets;
using Passenger.Core;

namespace Passenger.App.Unity;

/// <summary>The Visual Studio Editor package's messenger in a Unity editor on this machine (<see cref="UnityEditorMessages"/>), asked from a socket of
/// Passenger's own on the loopback, which the editor answers. Any thread.</summary>
public sealed class UnityMessenger : IDisposable
{
    /// <summary>How long an editor has to answer: it reads its messages once an editor frame, which a busy editor draws
    /// seconds apart (an import, a compilation).</summary>
    public static readonly TimeSpan Answering = TimeSpan.FromSeconds(10);

    private readonly UdpClient socket = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly IPEndPoint editor;

    /// <summary>A link to the messenger of the editor with this process id.</summary>
    public UnityMessenger(int editorProcess) => editor = new IPEndPoint(IPAddress.Loopback, UnityEditorMessages.PortOf(editorProcess));

    /// <summary>Sends a message, which the editor takes in its next frame.</summary>
    public async Task SendAsync(UnityMessage message, CancellationToken cancel) =>
        await socket.SendAsync(UnityEditorMessages.Written(message), editor, cancel).ConfigureAwait(false);

    /// <summary>Sends a message and waits for the editor's answer of the kind given, passing over others; null where none
    /// comes within <paramref name="limit"/>, a developer machine's made as much longer as the machine's waits are
    /// (<see cref="Waits.Of"/>), or nothing listens (an editor whose External Script Editor is not Visual Studio's, whose
    /// package's messenger is then off).</summary>
    public async Task<UnityMessage?> AskAsync(UnityMessage message, UnityMessageType answer, TimeSpan limit, CancellationToken cancel)
    {
        using CancellationTokenSource within = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        within.CancelAfter(Waits.Of(limit));
        try
        {
            await SendAsync(message, within.Token).ConfigureAwait(false);
            while (true)
            {
                UdpReceiveResult got = await socket.ReceiveAsync(within.Token).ConfigureAwait(false);
                if (UnityEditorMessages.Read(got.Buffer) is { } heard && heard.Type == answer)
                {
                    return heard;
                }
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return null;
        }
        catch (SocketException)
        {
            // The system's word that nothing listens on the port (Windows says it as a reset).
            return null;
        }
    }

    public void Dispose() => socket.Dispose();
}
