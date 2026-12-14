using Passenger.Core;

namespace Passenger.Lsp;

/// <summary>The language Roslyn's server is started in: the one Passenger's words are in, where the server carries that
/// language's words beside it (its satellite resources), else English, as it carries none for Hindi or Punjabi; English
/// throughout in a Passenger that serves agents alone (<see cref="AgentsAlone"/>), as Passenger's words reach agents.</summary>
public static partial class ServerLocales
{
    /// <summary>Whether this process serves agents alone (an --mcp Passenger), its servers speaking English.</summary>
    public static bool AgentsAlone { get; set; }

    /// <summary>The language a server started now speaks.</summary>
    public static string InForce => AgentsAlone ? English : Of(UiLanguage.InForce, RoslynServerFolder.ServerFrom);

    /// <summary>The culture the server in <paramref name="serverFolder"/> carries words of for a language (<see cref="Of(UiLanguage, IReadOnlyList{string})"/>).</summary>
    public static string Of(UiLanguage language, string serverFolder) => Of(language, CarriedIn(serverFolder));
}
