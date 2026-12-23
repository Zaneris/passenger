using System.Text.Json.Nodes;
using Passenger.App.State;

namespace Passenger.App.Mcp;

/// <summary>The agents' tools the person allowed for a folder for good (Allow Always, in the tool's question): any agent
/// uses them there unasked, each by the key its question was asked under, every tool at once (request_full_access) among
/// them; until the person takes one back in Settings' Agents page.</summary>
public sealed record AgentToolsAllowedState : IStateDocument<AgentToolsAllowedState>
{
    public IReadOnlyList<string> Allowed { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    public static IReadOnlyList<string> Sets => [nameof(Allowed)];

    public AgentToolsAllowedState Clamped() => this with { Allowed = [.. (Allowed ?? []).Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.Ordinal)] };

    /// <summary>Whether the tool keyed so is allowed for good.</summary>
    public bool Allows(string key) => Allowed.Contains(key, StringComparer.Ordinal);

    /// <summary>The allowances with a key's added.</summary>
    public AgentToolsAllowedState With(string key) => Allows(key) ? this : this with { Allowed = [.. Allowed, key] };

    /// <summary>The allowances with a key's taken back.</summary>
    public AgentToolsAllowedState Without(string key) => this with { Allowed = [.. Allowed.Where(k => !string.Equals(k, key, StringComparison.Ordinal))] };
}
