using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Agents;

/// <summary>Passenger's entry put into an agent's configuration, or taken out of it, as text where it stands: the entry is
/// the one a setup of Settings › Agents gives (<see cref="AgentSetup"/>), written under the names that setup writes it
/// under; every other entry, comment and line of the file stays as it was, and a text that does not read is changed
/// nowhere, saying why.</summary>
public static class AgentConfigs
{
    private static readonly string[] Table = ["mcp_servers", AgentSurface.Server];

    /// <summary>The text with Passenger's entry as <paramref name="setup"/> gives it, written over the one there or added;
    /// the setup itself for a file with nothing in it. Null with why where the text does not read.</summary>
    public static (string? Text, Words? Problem) With(string? text, EntryShape shape, string setup)
    {
        string eol = text?.Contains("\r\n", StringComparison.Ordinal) == true ? "\r\n" : "\n";
        if (string.IsNullOrWhiteSpace(text))
        {
            return (setup.ReplaceLineEndings(eol) + eol, null);
        }
        if (shape != EntryShape.Toml)
        {
            (IReadOnlyList<string> path, JsonNode entry) = Entry(setup);
            return JsonText.SetMember(text, path, entry);
        }
        if (TomlTables.WrittenOtherwise(text, Table))
        {
            return (null, AgentWords.TomlWrittenOtherwise);
        }
        string table = setup.ReplaceLineEndings(eol) + eol;
        if (TomlTables.Find(text, Table) is { } stands)
        {
            string after = text[stands.End..];
            return (text[..stands.Start] + table + (after.Length > 0 && !BeginsEmpty(after) ? eol : string.Empty) + after, null);
        }
        return (text + (text.EndsWith('\n') ? string.Empty : eol) + eol + table, null);
    }

    /// <summary>Whether a text's first line is an empty one.</summary>
    private static bool BeginsEmpty(string text) => text.IndexOf('\n') is int end and >= 0 && text.AsSpan(0, end).Trim().Length == 0;

    /// <summary>The text without Passenger's entry, as it is where it holds none. Null with why where it does not read.</summary>
    public static (string? Text, Words? Problem) Without(string text, EntryShape shape)
    {
        if (shape == EntryShape.Toml)
        {
            if (TomlTables.WrittenOtherwise(text, Table))
            {
                return (null, AgentWords.TomlWrittenOtherwise);
            }
            if (TomlTables.Find(text, Table) is not { } stands)
            {
                return (text, null);
            }
            string before = text[..stands.Start], after = text[stands.End..];
            if (after.Trim().Length > 0)
            {
                // One empty line stays of those that stood on both sides of it.
                return (before + (BeginsEmpty(after) && (before.Length == 0 || before.EndsWith("\n\n", StringComparison.Ordinal) || before.EndsWith("\r\n\r\n", StringComparison.Ordinal)) ? after[(after.IndexOf('\n') + 1)..] : after), null);
            }
            string kept = before.TrimEnd('\r', '\n');
            return (kept.Length > 0 ? kept + (text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n") : string.Empty, null);
        }
        string[][] paths = shape == EntryShape.OpenCode ? [["mcp", "servers", AgentSurface.Server], ["mcp", AgentSurface.Server]] : [["mcpServers", AgentSurface.Server]];
        string? changed = text;
        Words? problem = null;
        foreach (string[] path in paths)
        {
            (changed, problem) = changed is null ? (null, problem) : JsonText.SetMember(changed, path, null);
        }
        return (changed, problem);
    }

    /// <summary>Which of OpenCode's versions a text of its configuration is written for: true where it holds servers under
    /// <c>mcp.servers</c> as version 2 writes them, false where it holds one straight under <c>mcp</c> as version 1 does,
    /// null where it tells neither.</summary>
    public static bool? WrittenForLater(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        try
        {
            using JsonDocument document = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            JsonElement? servers = JsonMembers.Object(document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement : null, "mcp");
            return JsonMembers.Object(servers, "servers") is not null ? true
                : JsonMembers.Properties(document.RootElement, "mcp").Any(server => server.Value.ValueKind == JsonValueKind.Object && JsonMembers.Value(server.Value, "type") is not null) ? false
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Passenger's entry in a setup's JSON and the names it stands under, from the setup's root.</summary>
    private static (IReadOnlyList<string> Path, JsonNode Entry) Entry(string setup)
    {
        List<string> path = [];
        JsonNode node = JsonNode.Parse(setup)!;
        while (path.Count == 0 || path[^1] != AgentSurface.Server)
        {
            (string name, JsonNode? under) = node.AsObject().Single();
            path.Add(name);
            node = under!;
        }
        return (path, node);
    }
}
