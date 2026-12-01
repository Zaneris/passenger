using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Passenger.App.EditorLinks;

namespace Passenger.UnitTests.Godot;

/// <summary>What a plugin of Passenger's (Godot's addon, Unity's package) and the window say before anything else: the
/// listing the plugin reads (the folders, port, both secrets, the process listening and its program), the plugin's secret
/// taken only as a whole first line, before anything after it is read, and then answered with Passenger's own.</summary>
public class EditorWireTests
{
    private const string Token = "A1B2C3";
    private const string Reply = "D4E5F6";

    private static readonly byte[] TokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(Token));

    [Fact]
    public void The_listing_names_the_folders_once_the_port_both_secrets_the_process_and_its_program()
    {
        using JsonDocument read = JsonDocument.Parse(EditorWire.ListingText(["/games/spinner", "/games/spinner", "/link/spinner"], 50123, Token, Reply, 77, "/apps/Passenger"));
        JsonElement root = read.RootElement;

        Assert.Equal(["/games/spinner", "/link/spinner"], root.GetProperty("folders").EnumerateArray().Select(f => f.GetString()));
        Assert.True(root.GetProperty("port").GetInt32() == 50123 && root.GetProperty("token").GetString() == Token
            && root.GetProperty("reply").GetString() == Reply && root.GetProperty("process").GetInt32() == 77
            && root.GetProperty("program").GetString() == "/apps/Passenger", root.GetRawText());
    }

    /// <summary>Only Passenger's secret as the first line is answered, and a longer line is refused early.</summary>
    [Fact]
    public Task Only_the_secret_opens_the_editors_wire() => Cases.AllAsync(
        (nameof(Only_the_secret_as_the_first_line_is_answered_with_Passengers_own),
            Only_the_secret_as_the_first_line_is_answered_with_Passengers_own),
        (nameof(A_first_line_longer_than_any_secret_is_refused_before_its_end), A_first_line_longer_than_any_secret_is_refused_before_its_end));

    private Task Only_the_secret_as_the_first_line_is_answered_with_Passengers_own() => Cases.EachAsync<(string Said, bool Taken)>(
    [
        (Token + "\n", true),
        (Token + "\r\n", true),
        ("A1B2C4\n", false),
        (Token, false),
        ("\n", false),
    ], row => Only_the_secret_as_the_first_line_is_answered_with_Passengers_own(row.Said, row.Taken));

    private async Task Only_the_secret_as_the_first_line_is_answered_with_Passengers_own(string said, bool taken)
    {
        Wire wire = new(Encoding.UTF8.GetBytes(said + "{\"id\":1}\n"));

        bool greeted = await EditorWire.GreetedAsync(wire, TokenHash, Reply, Timeout.InfiniteTimeSpan, CancellationToken.None);

        Assert.Equal(taken, greeted);
        Assert.Equal(taken ? Reply + "\n" : string.Empty, Encoding.UTF8.GetString(wire.Written.ToArray()));
        Assert.True(!taken || wire.Unread == "{\"id\":1}\n", $"Nothing after the secret was to be read before it was checked; left: {wire.Unread}");
    }

    private async Task A_first_line_longer_than_any_secret_is_refused_before_its_end()
    {
        Wire wire = new(Encoding.UTF8.GetBytes(new string('A', 4096) + "\n"));

        Assert.False(await EditorWire.GreetedAsync(wire, TokenHash, Reply, Timeout.InfiniteTimeSpan, CancellationToken.None));
        Assert.True(wire.Unread.Length > 3000, $"Only the longest secret's bytes and one more were to be read; {wire.Unread.Length} left");
    }

    /// <summary>A connection's two directions: what the addon said, read a byte at a time, and what it is answered.</summary>
    private sealed class Wire(byte[] said) : Stream
    {
        private readonly MemoryStream read = new(said);

        public MemoryStream Written { get; } = new();

        public string Unread => Encoding.UTF8.GetString(said, (int)read.Position, said.Length - (int)read.Position);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => read.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => Written.Write(buffer, offset, count);
    }
}
