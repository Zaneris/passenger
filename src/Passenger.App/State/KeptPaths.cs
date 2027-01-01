using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Passenger.Core;

namespace Passenger.App.State;

/// <summary>How a document kept in a folder's .passenger writes the paths it holds: a member its type marks as one
/// (<see cref="KeptPathAttribute"/>) that is the folder's top or a path below it is written from the top
/// ("./src/App/Program.cs"), so the folder can move and a clone can read what is shared, and read back whole. Any other text
/// stays as it was typed, a command line that begins with a path among them; one that begins "./" of itself is written with
/// "./" before it, so nothing is read back as a path it never was. Any thread.</summary>
public sealed class KeptPaths(string top)
{
    /// <summary>What begins a path written from the top.</summary>
    private const string Mark = "./";

    /// <summary>Whether the top is a work tree by its .git file, as a linked worktree is, which goes first as Git removes it.</summary>
    private readonly bool linked = File.Exists(Path.Join(top, ".git"));

    /// <summary>The folder the paths are written from, canonical.</summary>
    public string Top { get; } = top;

    /// <summary>Whether the top was deleted, moved or removed as a worktree since it was opened: writing there would make it
    /// again, or add to what is left of it.</summary>
    public bool Gone => !Directory.Exists(Top) || (linked && !File.Exists(Path.Join(Top, ".git")));

    /// <summary>A document of a type as its file keeps it: every path below the top written from it.</summary>
    public JsonObject ToDisk(JsonObject document, Type type, JsonSerializerOptions options) => (JsonObject)Kept(document, options.GetTypeInfo(type), null, options)!;

    /// <summary>A document read from its file: every path written from the top whole again.</summary>
    public JsonObject FromDisk(JsonObject document) => (JsonObject)Mapped(document, Read)!;

    /// <summary>A path as the file keeps it: from the top where it is below it and reads back the very same, else as it stands.</summary>
    public string Written(string path) =>
        Path.IsPathFullyQualified(path) && (PathNames.IsUnder(path, Top) || PathNames.Same(path, Top)) && PathNames.Relative(path, Top) is { } relative && Read(Mark + relative) == path
            ? Mark + relative : Typed(path);

    /// <summary>A text that is no path as the file keeps it.</summary>
    private static string Typed(string text) => text.StartsWith(Mark, StringComparison.Ordinal) ? Mark + text : text;

    /// <summary>A node as its type's marks say it is kept. What the type does not know, another version's member, may be a path, so it
    /// is written as one.</summary>
    /// <param name="type">What the node holds; null where nothing says.</param>
    /// <param name="marked">The mark on the member holding it; null for none.</param>
    private JsonNode? Kept(JsonNode? node, JsonTypeInfo? type, KeptPathAttribute? marked, JsonSerializerOptions options)
    {
        if (type is null)
        {
            return Mapped(node, Written);
        }
        switch (node)
        {
            case JsonObject members when type.Kind == JsonTypeInfoKind.Dictionary:
                KeptPathAttribute? held = marked is { Values: true } or { As: not null } ? marked : null;
                JsonTypeInfo value = options.GetTypeInfo(marked?.As ?? type.ElementType!);
                return new JsonObject(members.Select(m => KeyValuePair.Create(marked is null ? Typed(m.Key) : Written(m.Key), Kept(m.Value, value, held, options))));
            case JsonObject members when type.Kind == JsonTypeInfoKind.Object:
                return new JsonObject(members.Select(m => KeyValuePair.Create(Typed(m.Key), type.Properties.FirstOrDefault(p => p.Name == m.Key) is { } member
                    ? Kept(m.Value, options.GetTypeInfo(member.PropertyType), MarkOf(member), options) : Mapped(m.Value, Written))));
            case JsonArray items:
                JsonTypeInfo? item = type.Kind == JsonTypeInfoKind.Enumerable ? options.GetTypeInfo(marked?.As ?? type.ElementType!) : type;
                return new JsonArray([.. items.Select(i => Kept(i, item, marked, options))]);
            default:
                return Mapped(node, marked is null ? Typed : Written);
        }
    }

    private static KeptPathAttribute? MarkOf(JsonPropertyInfo member) =>
        member.AttributeProvider?.GetCustomAttributes(typeof(KeptPathAttribute), false).OfType<KeptPathAttribute>().FirstOrDefault();

    /// <summary>A text as the file kept it, read back.</summary>
    public string Read(string text)
    {
        if (!text.StartsWith(Mark, StringComparison.Ordinal))
        {
            return text;
        }
        string rest = text[Mark.Length..];
        return rest.StartsWith(Mark, StringComparison.Ordinal) ? rest
            : rest == "." ? Top
            : Path.GetFullPath(Path.Join(Top, OperatingSystem.IsWindows() ? rest.Replace('/', '\\') : rest));
    }

    /// <summary>A copy of a node with each text and member name mapped.</summary>
    internal static JsonNode? Mapped(JsonNode? node, Func<string, string> map) => node switch
    {
        JsonObject members => new JsonObject(members.Select(m => KeyValuePair.Create(map(m.Key), Mapped(m.Value, map)))),
        JsonArray items => new JsonArray([.. items.Select(i => Mapped(i, map))]),
        JsonValue value when value.TryGetValue(out string? text) => JsonValue.Create(map(text)),
        _ => node?.DeepClone(),
    };
}
