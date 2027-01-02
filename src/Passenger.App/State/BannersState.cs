using System.Text.Json.Nodes;

namespace Passenger.App.State;

/// <summary>What the person hid of the banners over the window's middle, in the store's banners.json, every folder alike:
/// each by its banner and what it said (<see cref="HiddenBanner"/>), so a banner stays hidden while it says the same and
/// shows again once it says something else; and what they put off for a while.</summary>
public sealed record BannersState : IStateDocument<BannersState>
{
    public IReadOnlyList<string> Hidden { get; init; } = [];

    /// <summary>What was put off, by the same key as what is hidden, each with when it may be said again.</summary>
    public IReadOnlyDictionary<string, DateTimeOffset> PutOff { get; init; } = new Dictionary<string, DateTimeOffset>();

    public static IReadOnlyList<string> Sets { get; } = [nameof(Hidden)];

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

    public BannersState Clamped() => this with
    {
        Hidden = [.. (Hidden ?? []).Where(h => !string.IsNullOrWhiteSpace(h)).Distinct(StringComparer.Ordinal)],
        PutOff = PutOff ?? new Dictionary<string, DateTimeOffset>(),
    };

    /// <summary>Whether the person hid a banner saying what <paramref name="key"/> names (<see cref="HiddenBanner.Key"/>).</summary>
    public bool Hides(string key) => Hidden.Contains(key, StringComparer.Ordinal);

    /// <summary>Whether the person put a banner saying what <paramref name="key"/> names off beyond a moment.</summary>
    public bool PutsOff(string key, DateTimeOffset at) => PutOff.TryGetValue(key, out DateTimeOffset until) && until > at;

    /// <summary>With a banner put off until a moment, and without those whose moment had come by <paramref name="now"/>.</summary>
    public BannersState With(string key, DateTimeOffset until, DateTimeOffset now) => this with
    {
        PutOff = new Dictionary<string, DateTimeOffset>(PutOff.Where(each => each.Key != key && each.Value > now).Append(new(key, until)), StringComparer.Ordinal),
    };
}

/// <summary>What a hidden banner is kept by: the banner, then what it said.</summary>
public static class HiddenBanner
{
    /// <summary>The .NET banner, by the installation its word that no shell's PATH names it was of.</summary>
    public const string Dotnet = "dotnet";

    /// <summary>The agents' own rules that block a tool of Passenger's by a name of before (MainWindow.AgentRules.cs).</summary>
    public const string AgentRules = "agentRules";

    /// <summary>The mobile banner, by what the folder's mobile projects need, in English.</summary>
    public const string Mobile = "mobile";

    /// <summary>The banner naming the solution above a folder, by the folder and the solution.</summary>
    public const string SolutionAbove = "solutionAbove";

    /// <summary>The banner offering to move a solution's projects on, by each project it was about as it was hidden.</summary>
    public const string Classic = "classic";

    /// <summary>The question whether a solution's Windows Forms apps are to run on macOS and Linux too, by the solution.</summary>
    public const string FormsAnywhere = "formsAnywhere";

    /// <summary>The tip that points out More Tool Windows, shown once.</summary>
    public const string MoreToolWindows = "moreToolWindows";

    /// <summary>The banner saying MSBuild reaches no node it starts, by what it says of why, in English.</summary>
    public const string Nodes = "nodes";

    public static string Key(string banner, string said) => $"{banner}:{said}";
}
