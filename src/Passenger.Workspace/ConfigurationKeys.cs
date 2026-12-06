using System.Globalization;
using System.Text.Json;

namespace Passenger.Workspace;

/// <summary>A configuration key a JSON configuration file gives (sections joined by ':'), where its name stands (an item's,
/// its value's), and its value: a string's characters, any other JSON value's text.</summary>
public readonly record struct FileKey(string Key, int Start, int End, string Value);

/// <summary>A JSON configuration file (appsettings.json, user secrets) read as .NET's configuration reads it: nested objects'
/// names joined by ':', an array's items by their index, a name written whole at a level (<c>"ConnectionStrings:Shop"</c>)
/// the same key as one nested, a null no key. The one reader of such a file's keys, its connection strings among them.</summary>
public static class ConfigurationKeys
{
    /// <summary>The section a connection string's name is read under (GetConnectionString's).</summary>
    public const string ConnectionStringsSection = "ConnectionStrings";

    /// <summary>The file's keys in its order; none for a text that is empty or does not read as JSON.</summary>
    public static IReadOnlyList<FileKey> Of(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || JsonText.Read(text) is not { } root)
        {
            return [];
        }
        List<FileKey> keys = [];
        Walk(root, string.Empty, 0, 0);
        return keys;

        void Walk(JsonText.Node node, string prefix, int start, int end)
        {
            switch (node.Kind)
            {
                case JsonText.Kind.Object:
                    foreach (JsonText.Member member in node.Members)
                    {
                        Walk(member.Value, prefix.Length == 0 ? member.Name : $"{prefix}:{member.Name}", member.Start, member.Start + Quoted(text, member.Start));
                    }
                    break;
                case JsonText.Kind.Array:
                    for (int i = 0; i < node.Items.Count; i++)
                    {
                        Walk(node.Items[i], string.Create(CultureInfo.InvariantCulture, $"{prefix}:{i}"), node.Items[i].Start, node.Items[i].End);
                    }
                    break;
                default:
                    string written = text[node.Start..node.End];
                    if (prefix.Length > 0 && written != "null")
                    {
                        keys.Add(new FileKey(prefix, start, end, written.StartsWith('"') ? Unquoted(written) : written));
                    }
                    break;
            }
        }
    }

    /// <summary>The connection strings the file gives, each name (the key under <see cref="ConnectionStringsSection"/>) with
    /// its value, in its order.</summary>
    public static IReadOnlyList<(string Name, string Value)> ConnectionStrings(string? text) =>
        [.. Of(text).Where(k => k.Key.Length > ConnectionStringsSection.Length + 1 && k.Key[ConnectionStringsSection.Length] == ':'
            && k.Key.StartsWith(ConnectionStringsSection, StringComparison.OrdinalIgnoreCase)).Select(k => (k.Key[(ConnectionStringsSection.Length + 1)..], k.Value))];

    /// <summary>How long a quoted name is from its opening quote, both quotes in.</summary>
    internal static int Quoted(string text, int start)
    {
        int at = start + 1;
        while (at < text.Length && text[at] != '"')
        {
            at += text[at] == '\\' ? 2 : 1;
        }
        return Math.Min(at + 1, text.Length) - start;
    }

    /// <summary>A JSON string's characters, from its text with its quotes.</summary>
    internal static string Unquoted(string written)
    {
        try
        {
            return JsonSerializer.Deserialize<string>(written) ?? string.Empty;
        }
        catch (JsonException)
        {
            return written.Trim('"');
        }
    }
}
