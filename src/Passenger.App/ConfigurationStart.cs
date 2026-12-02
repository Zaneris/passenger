using Passenger.Core;

namespace Passenger.App;

/// <summary>A run configuration the command line starts once the folder's configurations are read, as Run (<c>--run
/// [NAME]</c>) or Debug (<c>--debug [NAME]</c>) starts the one chosen: the configuration named as Edit Configurations
/// names it, letter case aside, else the one chosen. Read and checked here from the words alone; a name none of the
/// folder's configurations has is refused naming those it has, as a malformed flag is.</summary>
public sealed record ConfigurationStart(string? Name, bool Debug)
{
    /// <summary>The flag that asks for it.</summary>
    public string Flag => Debug ? "--debug" : "--run";

    /// <summary>What it does to the configuration, as the words of its refusals choose by it.</summary>
    private string Verb => Debug ? "debug" : "run";

    /// <summary>Why it cannot start where Passenger opens no folder: the configuration's name, if any, comes after the flag
    /// and the folder before it, so a folder given only after the flag was taken for the name.</summary>
    public Words NoFolder => CommandLineWords.RunNeedsFolder(Words.Verbatim(Flag));

    /// <summary>Why a configuration (by its name) did not start: greyed, or begun and come to nothing; a failed build's first
    /// error beside its count, for a log or a shell that shows no Problems window.</summary>
    public Words Cannot(string configuration, Words why, string? firstError = null) => firstError is null
        ? CommandLineWords.RunCannot(Words.Verbatim(Flag), configuration, Verb, why)
        : CommandLineWords.RunCannotAt(Words.Verbatim(Flag), configuration, Verb, why, firstError);

    /// <summary>Why it cannot start where the folder (by its <paramref name="shown"/> name) closed before its run
    /// configurations were read.</summary>
    public Words ClosedFirst(string shown) => CommandLineWords.RunFolderClosed(Words.Verbatim(Flag), shown);

    /// <summary>The start a <c>--run</c> or <c>--debug</c> at <paramref name="at"/> asks for, its name the word after it
    /// unless that is another flag or empty, which <paramref name="at"/> then moves past.</summary>
    public static ConfigurationStart Read(IReadOnlyList<string> args, ref int at)
    {
        bool debug = args[at] == "--debug";
        if (at + 1 < args.Count && args[at + 1].Length > 0 && !args[at + 1].StartsWith('-'))
        {
            at++;
            return new ConfigurationStart(args[at], debug);
        }
        return new ConfigurationStart(null, debug);
    }

    /// <summary>Null where the folder (by its <paramref name="shown"/> name) has the configuration named among its
    /// <paramref name="names"/>, or any to choose from where none is named; else why not, listing the names it has.</summary>
    public Words? WhyNot(string shown, IReadOnlyList<string> names)
    {
        Words flag = Words.Verbatim(Flag);
        if (names.Count == 0)
        {
            return Name is null ? CommandLineWords.RunNoConfigurations(flag, shown, Verb) : CommandLineWords.RunNamedNoConfigurations(flag, Name, shown, Verb);
        }
        return Name is null || names.Any(n => string.Equals(n, Name, StringComparison.OrdinalIgnoreCase)) ? null
            : CommandLineWords.RunNamesNone(flag, Name, shown, Plural.Listed([.. names.Select(n => CommandLineWords.Quoted(n))]));
    }
}
