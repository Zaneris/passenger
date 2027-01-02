using Passenger.Roslyn.Extension;

namespace Passenger.Lsp;

/// <summary>The words Roslyn's server logs its loads and restores in, in the language it speaks, as its loader says them
/// (<see cref="LoaderReady"/>): a project loaded with no problem, a batch of loads ended, and a restore's work, stages, start,
/// failure and end. The one reader of those lines, which a server speaking German words otherwise than in English.</summary>
public sealed class LoaderWords(LoaderReady said)
{
    private readonly WordingFormat? loaded = WordingFormat.Read(said.Loaded);

    private readonly WordingFormat? batch = said.Batch is { } words ? WordingFormat.Read(words) : null;

    /// <summary>A restore's stage as its log lines say it, before each line of it: "{stage}: {line}", the server's own pattern.</summary>
    private readonly WordingFormat? staged = said.Restore is { } restore ? WordingFormat.Read(restore.Stage + ": {1}") : null;

    private readonly WordingFormat? stage = said.Restore is { } restore ? WordingFormat.Read(restore.Stage) : null;

    private readonly WordingFormat? running = said.Restore is { } restore ? WordingFormat.Read(restore.Running) : null;

    private readonly WordingFormat? failed = said.Restore is { } restore ? WordingFormat.Read(restore.Failed) : null;

    private readonly WordingFormat? loading = said.Loading is { } words ? WordingFormat.Read(words) : null;

    /// <summary>The project a line of the log says loaded with no problem, as the server named it; null for any other line.</summary>
    public string? Loaded(string logged) => loaded?.Match(Unprefixed(logged), whole: true) is { } holes && holes.TryGetValue(0, out string? project) ? project : null;

    /// <summary>Whether a line of the log says a batch of loads ended.</summary>
    public bool EndsBatch(string logged) => batch?.Match(Unprefixed(logged), whole: false) is not null;

    /// <summary>A line of a restore's log: the name of the file its stage restores and what it says of it; null for any other line.</summary>
    public (string Restoring, string Said)? Restoring(string logged) =>
        staged?.Match(Unprefixed(logged), whole: true) is { } holes && holes.TryGetValue(0, out string? name) && holes.TryGetValue(1, out string? line) ? (name, line) : null;

    /// <summary>The path a restore's line (<see cref="Restoring"/>) says dotnet restore began on; null for another line.</summary>
    public string? RestoreBegun(string line) => PathIn(running, line);

    /// <summary>The path a restore's line (<see cref="Restoring"/>) says its restore failed on; null for another line.</summary>
    public string? RestoreFailed(string line) => PathIn(failed, line);

    /// <summary>Whether a line of the log says the restore ended.</summary>
    public bool EndsRestore(string logged) => said.Restore is { } restore && Unprefixed(logged) == restore.Complete.Trim();

    /// <summary>Whether the server's work of this title is a restore.</summary>
    public bool IsRestore(string? title) => said.Restore is { } restore && title == restore.Title;

    /// <summary>Whether the server's work of this title loads projects.</summary>
    public bool IsLoad(string? title) => title is not null && loading?.Match(title.Trim(), whole: true) is not null;

    /// <summary>Whether what the server's work says it does now is a restore's stage, as its progress names each.</summary>
    public bool IsRestoreStage(string? doing) => doing is not null && stage?.Match(doing.Trim(), whole: true) is not null;

    private static string? PathIn(WordingFormat? format, string line) => format?.Match(line.Trim(), whole: true) is { } holes && holes.TryGetValue(0, out string? path) ? path : null;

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
