using System.Text.Encodings.Web;
using System.Text.Json;

namespace Microsoft.Web.WebView2.Core;

/// <summary>JSON as WebView2 writes it: letters of any language as they are, and what would end a script in a page escaped.</summary>
internal static class Json
{
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Of(string text) => Safe(JsonSerializer.Serialize(text, Plain));

    /// <summary>A script's gift as the page's own writer has it.</summary>
    public static string Of(JsonElement value) => value.ValueKind == JsonValueKind.String ? Of(value.GetString()!) : Safe(value.GetRawText());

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
