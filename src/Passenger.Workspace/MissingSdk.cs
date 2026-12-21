using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>Why a folder's projects have no .NET SDK to load, build and run them with, as dotnet's words say it (the
/// project host's, which loaded none for the folder, <see cref="ProjectHostFailed.MissingSdk"/>): the version a
/// global.json asks for and that file, when the one it asks for is not installed; whether none is installed at all; and
/// those words whole.</summary>
public sealed partial record MissingSdk(string? Asked, string? GlobalJson, bool NoneInstalled, string Said)
{
    private const string Detailed = "Detailed error:";

    /// <summary>What dotnet's words say of the SDK it found none of: its own words past the native host's call and code.</summary>
    public static MissingSdk From(string words)
    {
        int detailed = words.IndexOf(Detailed, StringComparison.Ordinal);
        string said = (detailed < 0 ? words : words[(detailed + Detailed.Length)..]).Trim();
        return new MissingSdk(
            Requested().Match(said) is { Success: true } version ? version.Groups[1].Value : null,
            GlobalJsonFile().Match(said) is { Success: true } file ? file.Groups[1].Value.Trim() : null,
            said.Contains("No .NET SDKs were found", StringComparison.Ordinal),
            said);
    }

    /// <summary>No dotnet at all, in the words of the search for it.</summary>
    public static MissingSdk NoDotnet(string said) => new(null, null, NoneInstalled: true, said) { NoHost = true };

    /// <summary>No dotnet was found at all, runtime or SDK.</summary>
    public bool NoHost { get; init; }

    /// <summary>The SDK there is is the system's own processor's, whose MSBuild an x64 Passenger the system translates cannot
    /// load (<see cref="Dotnet.Translated"/>): the dotnet found is that processor's, or the x64 one beside it holds no SDK
    /// (<see cref="DotnetMachine.SystemsOwn"/>); in the words of the check that found it so.</summary>
    public static MissingSdk OtherProcessor(string said) => new(null, null, NoneInstalled: false, said) { ForOtherProcessor = true };

    /// <summary>The SDK found is built for another processor than this Passenger's.</summary>
    public bool ForOtherProcessor { get; init; }

    /// <summary>The places a global.json's sdk paths name, as dotnet lists those it looked in for the SDK asked, each as
    /// written; none where it names none or dotnet found one.</summary>
    public IReadOnlyList<string> SearchPaths => SearchedBlock().Match(Said) is { Success: true } listed
        ? [.. listed.Groups[1].Captures.Select(c => c.Value.Trim())]
        : [];

    /// <summary>The folders <see cref="SearchPaths"/> name but the running dotnet's own (<see cref="GlobalJsonSdk.HostPath"/>),
    /// each from the folder of the global.json dotnet's words name; none where they name no global.json.</summary>
    public IEnumerable<string> SearchedPlaces => GlobalJson is { } file && Path.GetDirectoryName(file) is { Length: > 0 } at
        ? SearchPaths.Where(p => p != GlobalJsonSdk.HostPath).Select(p => Path.GetFullPath(p, at))
        : [];

    /// <summary>Where dotnet found the SDK it would run but not the runtime that SDK runs on, as it names that folder; null
    /// where it says no such thing.</summary>
    public string? CannotRunIn => Location().Match(Said) is { Success: true } place ? place.Groups[1].Value.Trim().TrimEnd('/', '\\') : null;

    /// <summary>The runtime the SDK dotnet would run needs and lacks, "Microsoft.NETCore.App 10.0.16"; null where it names none.</summary>
    public string? RuntimeLacked => Framework().Match(Said) is { Success: true } runtime ? $"{runtime.Groups[1].Value} {runtime.Groups[2].Value}" : null;

    [GeneratedRegex(@"^ *Search paths:\r?\n(?:[ \t]+(\S[^\r\n]*)\r?\n?)+", RegexOptions.Multiline)]
    private static partial Regex SearchedBlock();

    [GeneratedRegex(@"^\.NET location: *(\S.*)$", RegexOptions.Multiline)]
    private static partial Regex Location();

    [GeneratedRegex(@"^Framework: '([^']+)', version '([^']+)'", RegexOptions.Multiline)]
    private static partial Regex Framework();

    [GeneratedRegex(@"^Requested SDK version: *(\S+)", RegexOptions.Multiline)]
    private static partial Regex Requested();

    [GeneratedRegex(@"^global\.json file: *(\S.*)$", RegexOptions.Multiline)]
    private static partial Regex GlobalJsonFile();
}
