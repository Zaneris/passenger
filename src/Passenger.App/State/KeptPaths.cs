using System.Text.Json.Nodes;
using Passenger.Core;

namespace Passenger.App.State;

/// <summary>How a document kept in a folder's .passenger writes the paths it holds: each text or member name that is the
/// folder's top or a path below it written from the top ("./src/App/Program.cs"), so the folder can move and a clone can
/// read what is shared, and read back whole; a text that begins "./" of itself written with "./" before it, so nothing is
/// read back as a path it never was. Any thread.</summary>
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

    /// <summary>A document as its file keeps it: every path below the top written from it.</summary>
    public JsonObject ToDisk(JsonObject document) => (JsonObject)Mapped(document, Written)!;

    /// <summary>A document read from its file: every path written from the top whole again.</summary>
    public JsonObject FromDisk(JsonObject document) => (JsonObject)Mapped(document, Read)!;

    /// <summary>A text as the file keeps it.</summary>
    public string Written(string text)
    {
        if (Path.IsPathFullyQualified(text) && (PathNames.IsUnder(text, Top) || PathNames.Same(text, Top)) && PathNames.Relative(text, Top) is { } relative)
        {
            return Mark + relative;
        }
        return text.StartsWith(Mark, StringComparison.Ordinal) ? Mark + text : text;
    }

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
