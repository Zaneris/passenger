using System.Globalization;
using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>What .NET the machine or the folder open lacks, worst first.</summary>
public enum DotnetLack
{
    /// <summary>Nothing: an SDK the folder's projects take is there.</summary>
    None,

    /// <summary>No dotnet at all, runtime or SDK.</summary>
    NoDotnet,

    /// <summary>A dotnet with runtimes alone, no SDK.</summary>
    RuntimeOnly,

    /// <summary>For an x64 Passenger the system translates, no x64 SDK: none at all, or only the system's own processor's,
    /// whose MSBuild it cannot load (<see cref="DotnetMachine.SystemsOwn"/>, <see cref="MissingSdk.ForOtherProcessor"/>).</summary>
    OtherProcessor,

    /// <summary>The SDK a global.json over the folder asks for is not installed.</summary>
    GlobalJsonSdk,

    /// <summary>The folder's SDK found none for another reason dotnet gives (<see cref="MissingSdk.Said"/>).</summary>
    NoSdk,

    /// <summary>A project targets a .NET newer than the folder's SDK builds.</summary>
    OlderThanProject,

    /// <summary>Nothing, but the SDK was found where neither the PATH nor DOTNET_ROOT names it.</summary>
    OffPath,
}

/// <summary>What .NET the machine (<see cref="DotnetMachine"/>) or the folder open lacks: none at all, a runtime alone,
/// the SDK its global.json asks for, an SDK older than a project's framework; lacking nothing, whether the SDK was found
/// where the shell's PATH does not reach. Made from what was read off the UI thread.</summary>
public sealed partial record DotnetWant(DotnetLack Lack)
{
    /// <summary>The installation found (its folder), where there is one.</summary>
    public string? Root { get; init; }

    /// <summary>The SDK the folder's projects are evaluated with, or the machine's newest.</summary>
    public string? Sdk { get; init; }

    /// <summary>For <see cref="DotnetLack.OlderThanProject"/>, the project and the .NET it targets ("11.0").</summary>
    public (string Project, string Framework)? Newer { get; init; }

    /// <summary>For <see cref="DotnetLack.GlobalJsonSdk"/> and <see cref="DotnetLack.NoSdk"/>, dotnet's words of the want.</summary>
    public MissingSdk? Missing { get; init; }

    /// <summary>For <see cref="DotnetLack.OlderThanProject"/>, what the global.json that chose the SDK asks of it, where one
    /// asks for a version; null where none chose it.</summary>
    public GlobalJsonSdk? ChosenBy { get; init; }

    /// <summary>For <see cref="DotnetLack.OlderThanProject"/>, the newest SDK installed of each channel that builds the
    /// project's .NET, newest first: those global.json could ask for.</summary>
    public IReadOnlyList<string> Builders { get; init; } = [];

    /// <summary>For <see cref="DotnetLack.OtherProcessor"/>, the installation of the system's own processor holding its SDK;
    /// null where there is no SDK at all.</summary>
    public string? SystemsOwn { get; init; }

    /// <summary>The global.json the want names, where it names one: the one that chose the SDK, or that asks for one missing.</summary>
    public string? GlobalJson => ChosenBy?.Path ?? Missing?.GlobalJson;

    public static readonly DotnetWant Nothing = new(DotnetLack.None);

    /// <summary>Whether the folder's projects have no SDK at all to load, build and run them with, so what needs one refuses.</summary>
    public bool NoSdkAtAll => Lack is DotnetLack.NoDotnet or DotnetLack.RuntimeOnly or DotnetLack.OtherProcessor or DotnetLack.GlobalJsonSdk or DotnetLack.NoSdk;

    /// <summary>The want of the machine and the folder: the machine's first (for a Passenger the system translates, no SDK
    /// at all, or an SDK of the system's own processor alone, is no SDK it loads), then the folder's SDK as its project host
    /// found it (<paramref name="missing"/>, or the version it loaded, which the global.json <paramref name="globalJson"/> may
    /// have chosen), then each project's frameworks against that version, an SDK global.json chose that does not build a
    /// project naming those installed that do.</summary>
    public static DotnetWant Of(DotnetMachine? machine, MissingSdk? missing, string? folderSdk, IEnumerable<(string Name, IReadOnlyList<string> Frameworks)> projects,
        GlobalJsonSdk? globalJson = null) =>
        machine is null ? Nothing : Wanted(machine, missing, folderSdk, projects, globalJson);

    /// <summary>Whether projects evaluated anew (<paramref name="landed"/>) may move this want: only where it was read from
    /// the projects at all, a project of them now targeting a .NET newer than the SDK builds, or being the one it names.</summary>
    public bool MovedBy(IEnumerable<(string Name, IReadOnlyList<string> Frameworks)> landed) =>
        Lack is DotnetLack.None or DotnetLack.OffPath or DotnetLack.OlderThanProject && Sdk is { } sdk && Channel(sdk) is { } built
        && landed.Any(p => NewestOf(p.Frameworks) > built || Newer is { } newer && newer.Project == p.Name);

    /// <summary>The want <see cref="Of"/> gives of a machine read.</summary>
    private static DotnetWant Wanted(DotnetMachine machine, MissingSdk? missing, string? folderSdk, IEnumerable<(string Name, IReadOnlyList<string> Frameworks)> projects,
        GlobalJsonSdk? globalJson)
    {
        if (machine.Found is not { } found)
        {
            return machine.Translated ? new DotnetWant(DotnetLack.OtherProcessor) { Missing = missing } : new DotnetWant(DotnetLack.NoDotnet);
        }
        if (machine.SystemsOwn is { } own)
        {
            return OtherProcessor(own.Root, own.NewestSdk);
        }
        if (machine.NewestSdk is not { } newest)
        {
            return machine.Translated ? OtherProcessor(null, null) : new DotnetWant(DotnetLack.RuntimeOnly) { Root = found.Root };
        }
        if (missing is { ForOtherProcessor: true })
        {
            return OtherProcessor(found.Root, newest);
        }
        if (missing is { Asked: not null })
        {
            return new DotnetWant(DotnetLack.GlobalJsonSdk) { Root = found.Root, Sdk = newest, Missing = missing };
        }
        if (missing is not null)
        {
            return new DotnetWant(missing.NoneInstalled ? DotnetLack.RuntimeOnly : DotnetLack.NoSdk)
            {
                Root = found.Root,
                Missing = missing,
            };
        }
        string sdk = folderSdk ?? newest;
        if (Channel(sdk) is { } built)
        {
            foreach ((string name, IReadOnlyList<string> frameworks) in projects)
            {
                if (NewestOf(frameworks) is { } wanted && wanted > built)
                {
                    string channel = wanted.ToString(2);
                    GlobalJsonSdk? chose = globalJson is { Version: not null } && folderSdk is not null ? globalJson : null;
                    IReadOnlyList<string> builders = [.. machine.Installation!.Sdks.Where(s => Channel(s) >= wanted).DistinctBy(Channel)];
                    return new DotnetWant(DotnetLack.OlderThanProject)
                    {
                        Root = found.Root,
                        Sdk = sdk,
                        Newer = (name, channel),
                        ChosenBy = chose,
                        Builders = chose is null ? [] : builders,
                    };
                }
            }
        }
        return found.Place == DotnetPlace.Installed
            ? new DotnetWant(DotnetLack.OffPath) { Root = found.Root, Sdk = sdk }
            : Nothing with { Root = found.Root, Sdk = sdk };

        // No SDK it loads is installed: Passenger for the system's own processor loads it, or an x64 SDK installed by hand.
        DotnetWant OtherProcessor(string? own, string? sdk) => new(DotnetLack.OtherProcessor) { Root = found.Root, Sdk = sdk, Missing = missing, SystemsOwn = own };
    }

    /// <summary>The .NET an SDK's version builds up to: 10.0 for 10.0.403 and 10.0.100-rc.1.</summary>
    private static Version? Channel(string sdk) =>
        SdkChannel().Match(sdk) is { Success: true } m ? new Version(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)) : null;

    /// <summary>The newest .NET a project's frameworks target, kept for the list: the frameworks of a project a batch of
    /// evaluations left as it was are the same list, so a landing reads only the batch's again.</summary>
    private static Version? NewestOf(IReadOnlyList<string> frameworks) => Newest.Of(frameworks);

    private static readonly ListKept<string, Version?> Newest = new(frameworks => frameworks.Select(Targeted).OfType<Version>().Max());

    /// <summary>The .NET a target framework names (11.0 for net11.0 and net11.0-windows); null for .NET Framework's,
    /// .NET Standard's and the rest.</summary>
    public static Version? Targeted(string framework) =>
        NetFramework().Match(framework) is { Success: true } m && int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) is >= 5 and var major
            ? new Version(major, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture))
            : null;

    [GeneratedRegex(@"^(\d+)\.(\d+)\.")]
    private static partial Regex SdkChannel();

    [GeneratedRegex(@"^net(\d+)\.(\d+)(?:-|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NetFramework();
}
