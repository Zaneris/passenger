using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Microsoft.Web.WebView2.Core;

/// <summary>JSON as WebView2 writes it: letters of any language as they are, and what would end a script in a page escaped.</summary>
internal static class Json
{
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Of(string text) => Safe(JsonSerializer.Serialize(text, Plain));

    /// <summary>A script's gift, an object's names in order as Edge has them: the system's web views keep none.</summary>
    public static string Of(JsonElement value)
    {
        using MemoryStream into = new();
        using (Utf8JsonWriter json = new(into, new JsonWriterOptions { Encoder = Plain.Encoder }))
        {
            Write(json, value);
        }
        return Safe(Encoding.UTF8.GetString(into.ToArray()));
    }

    private static void Write(Utf8JsonWriter json, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                json.WriteStartObject();
                foreach (JsonProperty each in value.EnumerateObject().OrderBy(each => each.Name, StringComparer.Ordinal))
                {
                    json.WritePropertyName(each.Name);
                    Write(json, each.Value);
                }
                json.WriteEndObject();
                break;
            case JsonValueKind.Array:
                json.WriteStartArray();
                foreach (JsonElement each in value.EnumerateArray())
                {
                    Write(json, each);
                }
                json.WriteEndArray();
                break;
            default:
                value.WriteTo(json);
                break;
        }
    }

    /// <summary>What a page gave, however deep; null for what is no JSON.</summary>
    public static JsonDocument? Read(string json)
    {
        const int Deepest = 1000;
        try
        {
            return JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = Deepest });
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string? TextOf(string json) => JsonSerializer.Deserialize<string>(json);

    /// <summary>Whether it is JSON at all, read as a page would.</summary>
    public static bool Is(string json)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(json);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Each of these stands in a text alone, in JSON.</summary>
    private static string Safe(string json) => json.Replace("<", "\\u003C", StringComparison.Ordinal).Replace("\u2028", "\\u2028", StringComparison.Ordinal).Replace("\u2029", "\\u2029", StringComparison.Ordinal);
}
