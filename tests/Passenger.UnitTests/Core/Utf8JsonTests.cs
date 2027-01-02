using System.Text;
using System.Text.Json;
using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A file's JSON read from its bytes: what .NET would only throw for once a text of it is asked for refuses the file as
/// it is read, as any other JSON that is broken; everything else reads as it did.</summary>
public class Utf8JsonTests
{
    [Fact]
    public void A_file_whose_text_is_no_unicode_does_not_read() => Cases.Each<(string Name, byte[] Bytes, Words Why)>(
    [
        ("a value in Latin-1", Encoding.Latin1.GetBytes("{\"name\": \"M\u00FCrbe\"}"), Utf8Json.NotUtf8),
        ("a name in Latin-1", Encoding.Latin1.GetBytes("{\"M\u00FCrbe\": 1}"), Utf8Json.NotUtf8),
        ("UTF-16", [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("{}")], Utf8Json.NotUtf8),
        ("half a character in a list", "{\"names\": [1, \"\\uD83D\"]}"u8.ToArray(), Utf8Json.HalfCharacter),
        ("half a character in a name", "{\"a\": {\"\\ude00\": 1}}"u8.ToArray(), Utf8Json.HalfCharacter),
    ], row =>
    {
        NotUtf8Exception refused = Assert.Throws<NotUtf8Exception>(() => Utf8Json.Read(row.Bytes));
        Assert.Equal(row.Why.English, SystemFailures.Of(refused).English);
        // Every reader of a file takes this one already.
        Assert.IsAssignableFrom<JsonException>(refused);
        using MemoryStream stream = new(row.Bytes);
        Assert.Throws<NotUtf8Exception>(() => Utf8Json.Read(stream));
    }, row => row.Name);

    [Fact]
    public void A_file_in_UTF_8_reads_whole_with_a_byte_order_mark_or_without()
    {
        byte[] json = "{\"name\": \"M\u00FCrbe \\uD83D\\uDE00 \\uD7FF\", /* warm */}"u8.ToArray();
        foreach (byte[] bytes in (byte[][])[json, [0xEF, 0xBB, 0xBF, .. json]])
        {
            using JsonDocument read = Utf8Json.Read(bytes, LenientJson.Document);
            Assert.Equal("M\u00FCrbe \U0001F600 \uD7FF", JsonMembers.Text(read.RootElement, "name"));
            using MemoryStream stream = new(bytes);
            using JsonDocument streamed = Utf8Json.Read(stream, LenientJson.Document);
            Assert.Equal("M\u00FCrbe \U0001F600 \uD7FF", JsonMembers.Text(streamed.RootElement, "name"));
        }
        Assert.IsNotType<NotUtf8Exception>(Assert.ThrowsAny<JsonException>(() => Utf8Json.Read("{\"name\": "u8.ToArray())));
    }
}
