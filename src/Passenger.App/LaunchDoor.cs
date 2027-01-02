using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Passenger.Core;

namespace Passenger.App;

/// <summary>The socket Passenger opens for what one start of a program carries to connect back to it (its inspector, its
/// update handlers' hook), and who may come in by it: whoever says the start's own token as its first line, which only the
/// environment of that start holds. Anybody else, whoever comes first, is turned away and leaves the way free.</summary>
internal static class LaunchDoor
{
    /// <summary>How many may stand waiting: where there is no room macOS refuses the next, a program that knows the token too,
    /// for as long as another stands there.</summary>
    public const int Waiting = 16;

    /// <summary>How long whoever connects may take to say the token.</summary>
    private static readonly TimeSpan TokenLimit = TimeSpan.FromSeconds(5);

    /// <summary>A token for one start.</summary>
    public static string Token() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    /// <summary>Takes who connects until <paramref name="until"/>, each asked apart, so one that says nothing keeps nobody
    /// waiting, and gives <paramref name="come"/> each that says the token; then closes the listener.</summary>
    /// <param name="what">What is to come, for the log: "Shop's inspector".</param>
    public static async Task OpenAsync(Socket listener, string token, string what, Action<Socket> come, CancellationToken until)
    {
        await Accepting.EachAsync(stop => listener.AcceptAsync(stop), client => IdeErrors.Observe(AskAsync(client)), listener.Dispose, $"The socket {what} connects to", until);
        listener.Dispose();

        async Task AskAsync(Socket client)
        {
            if (await SaysAsync(client, token, until))
            {
                come(client);
                return;
            }
            client.Dispose();
            if (!until.IsCancellationRequested)
            {
                IdeErrors.Write($"Something that is not {what} connected to the socket opened for it, and was turned away: the socket still waits");
            }
        }
    }

    private static async Task<bool> SaysAsync(Socket client, string token, CancellationToken stop)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(Waits.Of(TokenLimit));
        try
        {
            return await SaidAsync(client, Encoding.UTF8.GetBytes(token + "\n"), limit.Token);
        }
        catch (Exception error) when (error is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            return false;
        }
    }

    /// <summary>Whether what comes next on a connection is <paramref name="line"/> whole, read to its last byte and no further,
    /// so what is said after it is the reader's.</summary>
    public static async Task<bool> SaidAsync(Socket socket, byte[] line, CancellationToken stop)
    {
        byte[] said = new byte[line.Length];
        for (int read = 0; read < said.Length;)
        {
            int more = await socket.ReceiveAsync(said.AsMemory(read), SocketFlags.None, stop);
            if (more == 0)
            {
                return false;
            }
            read += more;
        }
        return CryptographicOperations.FixedTimeEquals(said, line);
    }
}
