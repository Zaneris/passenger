using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App.Mcp;

/// <summary>Where a call is answered that names places in another worktree of the open folder's repository, as the
/// Passenger it came to found (<see cref="WorktreeRouter"/>): a person's window says it to the agent's relay in the meta of
/// its answer, whose words refuse the call to anything that does not go there. Canonical paths.</summary>
/// <param name="Worktree">The worktree's top.</param>
/// <param name="Repository">The folder git keeps the repository in, which the worktree's own files lead to for as long as it
/// is that worktree (<see cref="IsThere"/>).</param>
/// <param name="Place">The first place the call names in it.</param>
/// <param name="Opens">What a Passenger that answers for it opens, the solution, project or folder at the same path below
/// the worktree as is open here; null where none may, and only a window of the person's on it takes the call.</param>
/// <param name="Places">The call's arguments that name places, each in full, as the Passenger there takes them.</param>
public sealed record Elsewhere(string Worktree, string Repository, string Place, string? Opens, IReadOnlyDictionary<string, JsonElement> Places)
{
    /// <summary>The meta key this is said under in an answer, and that marks a call sent to a worktree, naming it.</summary>
    [IdentifierHome]
    public const string Key = "passenger-ide.net/worktree";

    /// <summary>The notification by which a window tells an agent's relay that a worktree it sent calls to is trusted no
    /// longer, so what answers there ends.</summary>
    [IdentifierHome]
    public const string TrustTakenBack = "notifications/passenger-ide.net/trustTakenBack";

    /// <summary>Whether what lies at a worktree's folder is a worktree of the repository now, as its own files say, whatever
    /// git last listed: not gone, nor another repository put in its place.</summary>
    public static bool IsThere(string worktree, string repository) => Worktrees.CommonOf(worktree) is { } common && PathNames.Same(common, repository);

    /// <summary>What a window's answer says of where the call goes on, or null for the call's own answer.</summary>
    public static Elsewhere? Of(CallToolResult answer) => answer.Meta?[Key] is JsonObject said ? said.Deserialize<Elsewhere>(McpJsonUtilities.DefaultOptions) : null;

    /// <summary>The worktree a call says it was sent to, or null for a call as its agent made it.</summary>
    public static string? MarkOf(CallToolRequestParams? call) =>
        call?.Meta?[Key] is not { } mark ? null : mark is JsonValue value && value.TryGetValue(out string? worktree) ? worktree : mark.ToJsonString();

    /// <summary>The answer that sends an agent's relay there, its words refusing the call.</summary>
    public CallToolResult Said(string refused)
    {
        CallToolResult answer = ConnectedTool.Refused(refused);
        answer.Meta = new JsonObject { [Key] = JsonSerializer.SerializeToNode(this, McpJsonUtilities.DefaultOptions) };
        return answer;
    }

    /// <summary>The agent's call as it is sent there: marked with the worktree, its places in full.</summary>
    public CallToolRequestParams Sent(CallToolRequestParams call)
    {
        JsonObject sent = JsonSerializer.SerializeToNode(call, McpJsonUtilities.DefaultOptions)!.AsObject();
        JsonObject arguments = sent["arguments"]?.AsObject() ?? [];
        foreach ((string name, JsonElement place) in Places)
        {
            arguments[name] = JsonSerializer.SerializeToNode(place);
        }
        sent["arguments"] = arguments;
        JsonObject meta = sent["_meta"]?.AsObject() ?? [];
        meta[Key] = Worktree;
        sent["_meta"] = meta;
        return sent.Deserialize<CallToolRequestParams>(McpJsonUtilities.DefaultOptions)!;
    }
}
