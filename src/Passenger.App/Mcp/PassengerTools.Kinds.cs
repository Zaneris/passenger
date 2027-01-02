using Passenger.Core;

namespace Passenger.App.Mcp;

public sealed partial class PassengerTools
{
    /// <summary>A parameter only some of a tool's <paramref name="Kinds"/> of work take, and whether a call gives it.</summary>
    private readonly record struct Taken(string Name, bool IsGiven, string[] Kinds);

    /// <summary>The kind of work a call asks of a tool that does several, as the tool names it: refused where it has none so
    /// named, or where the call gives what that kind never takes, which would be done without it and not said.</summary>
    private static string Chosen(string tool, string parameter, string asked, IReadOnlyList<string> kinds, params ReadOnlySpan<Taken> given)
    {
        string kind = asked.Trim().ToLowerInvariant();
        if (!kinds.Contains(kind, StringComparer.Ordinal))
        {
            throw new ArgumentException($"{tool} has no {parameter} {asked}: it takes {string.Join(", ", kinds)}");
        }
        List<string> unfit = [];
        foreach (Taken each in given)
        {
            if (each.IsGiven && !each.Kinds.Contains(kind, StringComparer.Ordinal))
            {
                unfit.Add($"{each.Name} (of {Plural.Listed(each.Kinds)})");
            }
        }
        return unfit.Count == 0 ? kind : throw new ArgumentException($"{tool} with {parameter} {kind} takes no {string.Join(", ", unfit)}");
    }

    /// <summary>What a kind of a tool's work can't do without.</summary>
    private static T Needed<T>(T? value, string tool, string kind, string parameter) where T : class =>
        value ?? throw new ArgumentException($"{tool} {kind} needs {parameter}");

    /// <inheritdoc cref="Needed{T}(T, string, string, string)"/>
    private static T Needed<T>(T? value, string tool, string kind, string parameter) where T : struct =>
        value ?? throw new ArgumentException($"{tool} {kind} needs {parameter}");
}
