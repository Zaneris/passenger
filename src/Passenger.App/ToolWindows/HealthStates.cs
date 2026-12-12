using Avalonia.Controls;
using Passenger.Core;

namespace Passenger.App.ToolWindows;

/// <summary>The health a container's health check gives it (Docker's and Podman's healthy, unhealthy, starting) and an
/// AppHost's health reports give a resource (Aspire's Healthy, Unhealthy, Degraded), each named once whatever its case,
/// and the one reading of them into words and a tag that the Containers and Aspire windows, their Details and an agent's
/// tools share (<see cref="Said"/>, <see cref="Tag"/>).</summary>
[IdentifierHome]
public static class HealthStates
{
    public const string Healthy = "healthy";
    public const string Unhealthy = "unhealthy";

    /// <summary>Docker's and Podman's: its check has not yet passed, nor failed often enough to call it unhealthy.</summary>
    public const string Starting = "starting";

    /// <summary>Aspire's: a report says it works, though not wholly.</summary>
    public const string Degraded = "degraded";

    /// <summary>A health as a person reads it, in the language in force: each health Docker, Podman and Aspire name in
    /// Passenger's words, and one a later engine or Aspire adds, which no word of Passenger's names yet, as it gives it.</summary>
    [VerbatimWords("a health a later engine or Aspire adds, which no word of Passenger's names yet")]
    public static Words Said(string health) => health.ToLowerInvariant() switch
    {
        Healthy => ToolWindowWords.HealthHealthy,
        Unhealthy => ToolWindowWords.HealthUnhealthy,
        Starting => ToolWindowWords.HealthStarting,
        Degraded => ToolWindowWords.HealthDegraded,
        _ => Words.Verbatim(health),
    };

    /// <summary>Whether a health is unhealthy, whatever its case.</summary>
    public static bool IsUnhealthy(string? health) => string.Equals(health, Unhealthy, StringComparison.OrdinalIgnoreCase);

    /// <summary>A health as a tag in its colour, as the lists and the Details tabs show it beside a state: healthy as a
    /// passed test, unhealthy as an error, any other as a warning.</summary>
    public static Border Tag(string health) => Tags.Said(Said(health),
        string.Equals(health, Healthy, StringComparison.OrdinalIgnoreCase) ? TokenKeys.Test_Passed : IsUnhealthy(health) ? TokenKeys.Error : TokenKeys.Warning);
}
