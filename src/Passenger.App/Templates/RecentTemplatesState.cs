using System.Text.Json.Nodes;
using Passenger.App.State;

namespace Passenger.App.Templates;

/// <summary>The templates New Solution and New Project made something from lately, by the short name a template is known
/// by across reads, with when: what their lists show under Recent, the newest first; and the item template New Item made
/// from last in each project, which it opens on there. Kept by name rather than as a list, so two windows' Creates merge
/// entry by entry.</summary>
public sealed record RecentTemplatesState : IStateDocument<RecentTemplatesState>
{
    /// <summary>How many are kept, the oldest dropped past it.</summary>
    public const int Limit = 5;

    public Dictionary<string, DateTimeOffset> Used { get; init; } = [];

    /// <summary>The item template New Item made from last in each project, by the project file's path (the folder's where
    /// it found none), as <see cref="ItemKinds.KeyOf"/> knows it.</summary>
    public Dictionary<string, string> Items { get; init; } = [];

    /// <summary>How many projects' last items are kept, any past it dropped.</summary>
    public const int ItemsLimit = 100;

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    /// <summary>The templates' names, the newest first.</summary>
    public IReadOnlyList<string> Newest() => [.. Used.OrderByDescending(u => u.Value).ThenBy(u => u.Key, StringComparer.Ordinal).Select(u => u.Key)];

    /// <summary>With a template made from now, newest of all even on a clock that has not moved since the last.</summary>
    public RecentTemplatesState Made(string template, DateTimeOffset now)
    {
        DateTimeOffset latest = Used.Values.DefaultIfEmpty(DateTimeOffset.MinValue).Max();
        return this with { Used = Kept(new(Used) { [template] = now > latest ? now : latest.AddTicks(1) }) };
    }

    /// <summary>With the item template New Item made from last in a project.</summary>
    public RecentTemplatesState MadeItem(string project, string template) => (this with { Items = new(Items, StringComparer.Ordinal) { [project] = template } }).Clamped();

    /// <summary>An entry without a name is left out, and only the newest are kept; a project's item of no template too,
    /// and the projects past <see cref="ItemsLimit"/>.</summary>
    public RecentTemplatesState Clamped() => this with
    {
        Used = Kept((Used ?? []).Where(u => !string.IsNullOrEmpty(u.Key)).ToDictionary(u => u.Key, u => u.Value)),
        Items = (Items ?? []).Where(i => !string.IsNullOrEmpty(i.Key) && !string.IsNullOrEmpty(i.Value)).Take(ItemsLimit).ToDictionary(i => i.Key, i => i.Value, StringComparer.Ordinal),
    };

    private static Dictionary<string, DateTimeOffset> Kept(Dictionary<string, DateTimeOffset> all) =>
        all.Count <= Limit ? all : all.OrderByDescending(u => u.Value).Take(Limit).ToDictionary(u => u.Key, u => u.Value);
}
