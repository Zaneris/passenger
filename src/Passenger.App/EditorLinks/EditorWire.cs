using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Passenger.App.EditorLinks;

/// <summary>What a plugin of Passenger's in an engine's editor (Godot's addon, Unity's package) and the window say to each
/// other before anything else: the listing the plugin reads, and the secret it says first and the one it is answered with.</summary>
public static class EditorWire
{
    /// <summary>The longest first line read before it is refused.</summary>
    private const int LongestSecret = 256;

    /// <summary>The listing's text: the folders it answers for, its port, the secret an editor says and the one it is answered
    /// with, the process listening, by which a listing left by a Passenger gone is told, and its program, which a plugin
    /// starts to open a file where no window answers.</summary>
    public static string ListingText(IReadOnlyList<string> folders, int port, string token, string reply, int process, string program) => new JsonObject
    {
        ["folders"] = new JsonArray([.. folders.Distinct(StringComparer.Ordinal).Select(f => (JsonNode?)JsonValue.Create(f))]),
        ["port"] = port,
        ["token"] = token,
        ["reply"] = reply,
        ["process"] = process,
        ["program"] = program,
    }.ToJsonString();

    /// <summary>Whether a connection's first line is the secret, read a byte at a time so nothing after it is read before it
    /// is checked; once it is, the reply is said. A line longer than any secret, or none within the limit, is refused.</summary>
    public static async Task<bool> GreetedAsync(Stream stream, byte[] tokenHash, string reply, TimeSpan limit, CancellationToken cancel)
    {
        using CancellationTokenSource within = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        within.CancelAfter(limit);
        byte[] line = new byte[LongestSecret];
        byte[] one = new byte[1];
        int length = 0;
        try
        {
            while (true)
            {
                if (await stream.ReadAsync(one, within.Token) == 0)
                {
                    return false;
                }
                if (one[0] == (byte)'\n')
                {
                    break;
                }
                if (length == line.Length)
                {
                    return false;
                }
                line[length++] = one[0];
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return false;
        }
        int said = length > 0 && line[length - 1] == (byte)'\r' ? length - 1 : length;
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(line.AsSpan(0, said)), tokenHash))
        {
            return false;
        }
        await stream.WriteAsync(Encoding.UTF8.GetBytes(reply + "\n"), cancel);
        return true;
    }
}
