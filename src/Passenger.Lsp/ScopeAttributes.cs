using System.Text.RegularExpressions;

namespace Passenger.Lsp;

/// <summary>Razor's false RZ10007: after a rename and back, its generator in Roslyn's server puts the attribute that scopes a
/// component's stylesheet (<c>b-</c> and ten letters or digits) on an element twice and calls the element wrong, in every
/// component of the solution with a scoped stylesheet, where a build finds nothing. No person writes that attribute, so
/// a finding naming it is dropped as a report is read, until a carried server holds dotnet/roslyn#86640.</summary>
internal static partial class ScopeAttributes
{
    private const string Repeated = "RZ10007";

    /// <summary>Whether a finding, by its code and words, is that false one.</summary>
    public static bool IsFalse(string? code, string message) => code == Repeated && Scope().IsMatch(message);

    [GeneratedRegex(@"(?<![\w-])b-[0-9a-z]{10}(?![\w-])", RegexOptions.CultureInvariant)]
    private static partial Regex Scope();
}
