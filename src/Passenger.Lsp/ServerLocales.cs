using System.Globalization;
using Passenger.Core;

namespace Passenger.Lsp;

/// <summary>The language Roslyn's server is started in: the one Passenger's words are in, where the server carries that
/// language's words beside it (its satellite resources), else English, as it carries none for Hindi or Punjabi; English
/// throughout in a Passenger that serves agents alone (<see cref="AgentsAlone"/>), as Passenger's words reach agents.</summary>
public static class ServerLocales
{
    public const string English = "en";

    /// <summary>Whether this process serves agents alone (an --mcp Passenger), its servers speaking English.</summary>
    public static bool AgentsAlone { get; set; }

    /// <summary>The language a server started now speaks.</summary>
    public static string InForce => AgentsAlone ? English : Of(UiLanguage.InForce, RoslynServerFolder.ServerFrom);

    /// <summary>The culture the server in <paramref name="serverFolder"/> carries words of for a language: the first of the
    /// language's chain it carries, else one region's of the language Passenger's words reach (Portuguese as Brazil's);
    /// English for English, a pseudo-locale, or a language it carries none of.</summary>
    public static string Of(UiLanguage language, string serverFolder)
    {
        if (language.Reached is not { } reached)
        {
            return English;
        }
        IReadOnlyList<string> carried = Carried(serverFolder);
        foreach (CultureInfo step in UiLanguage.Chain(language.Asked))
        {
            if (carried.FirstOrDefault(c => c.Equals(step.Name, StringComparison.OrdinalIgnoreCase)) is { } named)
            {
                return named;
            }
        }
        return carried.FirstOrDefault(c => CultureInfo.GetCultureInfo(c).Parent.Name.Equals(reached.Name, StringComparison.OrdinalIgnoreCase)) ?? English;
    }

    /// <summary>The cultures whose words of Roslyn's features the server's folder holds, by their folders' names.</summary>
    private static IReadOnlyList<string> Carried(string serverFolder) => Directory.Exists(serverFolder)
        ? [.. Directory.EnumerateDirectories(serverFolder).Where(d => File.Exists(Path.Combine(d, "Microsoft.CodeAnalysis.Features.resources.dll")))
            .Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)]
        : [];
}
