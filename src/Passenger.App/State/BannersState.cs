using System.Text.Json.Nodes;

namespace Passenger.App.State;

/// <summary>What the person hid of the banners over the window's middle, in the store's banners.json, every folder alike:
/// each by its banner and what it said (<see cref="HiddenBanner"/>), so a banner stays hidden while it says the same and
/// shows again once it says something else.</summary>
public sealed record BannersState : IStateDocument<BannersState>
{
    public IReadOnlyList<string> Hidden { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned, HiddenByBanner];

    /// <summary>The step from the .NET banner's hidden installations, by folder alone, to each hide kept by its banner.</summary>
    private static void HiddenByBanner(JsonObject document)
    {
        if (document["hiddenOffPath"] is JsonArray roots)
        {
            document["hidden"] = new JsonArray([.. roots.Select(root => (JsonNode?)JsonValue.Create(HiddenBanner.Key(HiddenBanner.Dotnet, root?.GetValue<string>() ?? string.Empty)))]);
            document.Remove("hiddenOffPath");
        }
    }

    public BannersState Clamped() => this with { Hidden = [.. (Hidden ?? []).Where(h => !string.IsNullOrWhiteSpace(h)).Distinct(StringComparer.Ordinal)] };

    /// <summary>Whether the person hid a banner saying what <paramref name="key"/> names (<see cref="HiddenBanner.Key"/>).</summary>
    public bool Hides(string key) => Hidden.Contains(key, StringComparer.Ordinal);
}

/// <summary>What a hidden banner is kept by: the banner, then what it said.</summary>
public static class HiddenBanner
{
    /// <summary>The .NET banner, by the installation its word that no shell's PATH names it was of.</summary>
    public const string Dotnet = "dotnet";

    /// <summary>The mobile banner, by what the folder's mobile projects need, in English.</summary>
    public const string Mobile = "mobile";

    /// <summary>The banner naming the solution above a folder, by the folder and the solution.</summary>
    public const string SolutionAbove = "solutionAbove";

    /// <summary>The banner offering to move a solution's projects on, by each project it was about as it was hidden.</summary>
    public const string Classic = "classic";

    /// <summary>The tip that points out More Tool Windows, shown once.</summary>
    public const string MoreToolWindows = "moreToolWindows";

    /// <summary>The banner saying MSBuild reaches no node it starts, by what it says of why, in English.</summary>
    public const string Nodes = "nodes";

    public static string Key(string banner, string said) => $"{banner}:{said}";
}
