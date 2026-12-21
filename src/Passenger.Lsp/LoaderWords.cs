using Passenger.Roslyn.Extension;

namespace Passenger.Lsp;

/// <summary>The words Roslyn's server logs its loads in, in the language it speaks, as its loader says them
/// (<see cref="LoaderReady"/>): a project loaded with no problem, and a batch of loads ended. The one reader of those log
/// lines, which a server speaking German words otherwise than in English.</summary>
public sealed class LoaderWords(LoaderReady said)
{
    private readonly WordingFormat? loaded = WordingFormat.Read(said.Loaded);

    private readonly WordingFormat? batch = said.Batch is { } words ? WordingFormat.Read(words) : null;

    /// <summary>The project a line of the log says loaded with no problem, as the server named it; null for any other line.</summary>
    public string? Loaded(string logged) => loaded?.Match(Unprefixed(logged), whole: true) is { } holes && holes.TryGetValue(0, out string? project) ? project : null;

    /// <summary>Whether a line of the log says a batch of loads ended.</summary>
    public bool EndsBatch(string logged) => batch?.Match(Unprefixed(logged), whole: false) is not null;

    /// <summary>A line of the server's log without the bracketed names its logger puts first ("[passenger/loadProjects]")
    /// and the white space around it.</summary>
    public static string Unprefixed(string logged)
    {
        ReadOnlySpan<char> said = logged.AsSpan().Trim();
        while (said.StartsWith("[") && said.IndexOf(']') is int end and > 0)
        {
            said = said[(end + 1)..].TrimStart();
        }
        return said.ToString();
    }
}
