using System.Text.Json;
using System.Text.Unicode;

namespace Passenger.Core;

/// <summary>A file's JSON that a person wrote, chose or added (a theme, a manifest, a tool's settings), read from its bytes.
/// .NET takes the bytes of a text as they come and says only as that text is asked for that they are none, by an
/// <see cref="InvalidOperationException"/> no reader of JSON expects. Here such a file doesn't read from the start, by the
/// <see cref="JsonException"/> every other broken file throws: one saved in another encoding than UTF-8, and one whose
/// text holds half a character (<c>\ud800</c> alone).</summary>
public static partial class Utf8Json
{
    private static ReadOnlySpan<byte> Mark => [0xEF, 0xBB, 0xBF];

    /// <summary>The JSON in some bytes, a byte order mark, as Windows' editors may save one, passed over.</summary>
    public static JsonDocument Read(ReadOnlyMemory<byte> json, JsonDocumentOptions options = default)
    {
        if (!Utf8.IsValid(json.Span))
        {
            throw new NotUtf8Exception(NotUtf8);
        }
        JsonDocument read = JsonDocument.Parse(json.Span.StartsWith(Mark) ? json[Mark.Length..] : json, options);
        // Only an escape can hold half a character now, and no more than one's first letter tells it from any other.
        if (json.Span.IndexOf("\\ud"u8) >= 0 || json.Span.IndexOf("\\uD"u8) >= 0)
        {
            try
            {
                Ask(read.RootElement);
            }
            catch (InvalidOperationException)
            {
                read.Dispose();
                throw new NotUtf8Exception(HalfCharacter);
            }
        }
        return read;
    }

    /// <summary>The JSON a stream holds from where it stands to its end.</summary>
    public static JsonDocument Read(Stream json, JsonDocumentOptions options = default)
    {
        using MemoryStream held = new();
        json.CopyTo(held);
        return Read(held.ToArray(), options);
    }

    /// <summary>Every name and text asked for once.</summary>
    private static void Ask(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty member in element.EnumerateObject())
                {
                    _ = member.Name;
                    Ask(member.Value);
                }
                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in element.EnumerateArray())
                {
                    Ask(item);
                }
                break;
            case JsonValueKind.String:
                _ = element.GetString();
                break;
        }
    }
}
