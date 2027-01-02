using System.Text.Json.Nodes;
using Passenger.App.State;

namespace Passenger.App.Agents;

/// <summary>What the offer to connect the agents found keeps: each agent it has named (<see cref="AgentOffers.KeyOf"/>), and
/// whether the person answered Don't Ask Again, after which it never comes.</summary>
public sealed record AgentOffersState : IStateDocument<AgentOffersState>
{
    public List<string> Offered { get; init; } = [];

    public bool Never { get; init; }

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    /// <summary>The agents named, each apart: two windows offering two agents keep both.</summary>
    public static IReadOnlyList<string> Sets { get; } = [nameof(Offered)];

    public AgentOffersState Clamped() => this with { Offered = Offered ?? [] };
}
