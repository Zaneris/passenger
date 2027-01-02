using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Passenger.Core;

/// <summary>Where the .NET command line is, found with the login shell's PATH (<see cref="ShellEnvironment"/>).</summary>
public static partial class Dotnet
{
    /// <summary>The SDK each folder's dotnet names, by the folder, the global.json over it as it stood when asked and whether
    /// the folder was trusted (a folder not trusted is asked from outside it), kept once named. Unheld, the ask being every
    /// caller's: on the first one's thread, one busy or never running again would hold the rest.</summary>
    private static readonly SharedWork<string, string> Sdks = new(sdk => sdk.IsCompletedSuccessfully, PathNames.Comparer, unheld: true);

    /// <summary>What names a folder's SDK: <c>dotnet --version</c> run there, or a test's stand-in.</summary>
    public static Func<string, ProcessStartInfo> SdkQuestion { get; set; } = folder => ChildProcesses.DotnetQuestion(["--version"], folder);

    /// <summary>The SDK a folder's dotnet runs (its global.json's, else the newest), as <c>dotnet --version</c> names it
    /// there: asked once for the folder and the global.json over it as it stands, on the thread pool whoever asks first, and
    /// again after <see cref="ForgetSdks"/>; an <see cref="InvalidOperationException"/> saying why when it names none (an
    /// <see cref="SdkUnnamedException"/> where dotnet ran and said why), which is asked again next time.</summary>
    public static Task<string> SdkAsync(string folder, CancellationToken cancel = default) =>
        Sdks.Take($"{folder}\n{GlobalJsonOver(folder)}\n{TakesOnlyTrusted(folder)}", () => AskSdkAsync(folder)).WaitAsync(cancel);

    /// <summary>Lets go of the SDKs named and the dotnet each folder takes, once one is installed or removed.</summary>
    public static void ForgetSdks()
    {
        Sdks.Forget();
        Taken.Clear();
    }

    /// <summary>The version dotnet names, taken as its line comes: whatever dotnet does after naming it is never waited for.
    /// A folder not there (deleted since it was asked of) starts no dotnet, which could only fail there, and is said gone.</summary>
    private static async Task<string> AskSdkAsync(string folder)
    {
        if (!Directory.Exists(folder))
        {
            throw new RefusedOperationException(VersionNotRunInGone(Words.Verbatim(folder)));
        }
        ChildAnswer version;
        try
        {
            version = await ChildProcesses.AnswerAsync(SdkQuestion(folder), line => SdkVersion().IsMatch(line.Trim()), limit: TimeSpan.FromMinutes(1))
                .ConfigureAwait(false);
        }
        catch (System.ComponentModel.Win32Exception unstarted)
        {
            throw new RefusedOperationException(Directory.Exists(folder) ? VersionNotStarted(SystemFailures.Of(unstarted)) : VersionNotRunInGone(Words.Verbatim(folder)), unstarted);
        }
        return version.Answer?.Trim() ?? throw new SdkUnnamedException(VersionFailed(Words.Verbatim(version.Said)),
            version.Unanswered is { } unanswered && !string.IsNullOrWhiteSpace(unanswered.Error) ? unanswered.Error : version.Unanswered?.Output ?? string.Empty);
    }

    /// <summary>Whether an SDK's dotnet build, publish or clean of a file-based program takes MSBuild's own switches beside
    /// its C# file (-tl, -consoleLoggerParameters): one before 10.0.400 then reads the C# file as a project file and fails
    /// it as no XML (MSB4025). False for no version, or one that does not read.</summary>
    public static bool ProgramsTakeMSBuildSwitches(string? sdk) => SdkFrom(sdk, ProgramSwitchesFrom) == true;

    /// <summary>The first SDK whose command line passes MSBuild's own switches on beside a file-based program's C# file.</summary>
    private const string ProgramSwitchesFrom = "10.0.400";

    /// <summary>Whether an SDK's MSBuild takes the terminal logger's switch (-tl): one before 8.0.100 refuses it as unknown
    /// (MSB1001) and runs nothing of its command. True for no version, or one that does not read: an SDK dotnet names no
    /// version of fails the command saying why, whatever its switches.</summary>
    public static bool TakesTerminalLoggerSwitch(string? sdk) => SdkFrom(sdk, TerminalLoggerFrom) != false;

    /// <summary>The first SDK whose MSBuild (17.8) takes the terminal logger's switch.</summary>
    private const string TerminalLoggerFrom = "8.0.100";

    /// <summary>Whether an SDK, as dotnet --version names it, is <paramref name="first"/> or a later one, a prerelease of
    /// it coming before it (<see cref="VersionOrder"/>); null for no version, or one that does not read as one.</summary>
    private static bool? SdkFrom(string? sdk, string first) =>
        sdk?.Trim() is { } version && SdkVersion().IsMatch(version) ? VersionOrder.Instance.Compare(version, first) >= 0 : null;

    /// <summary>A line that is an SDK's version alone, as dotnet --version names one; the lines it lists the SDKs on when
    /// global.json names none installed have each one's folder after it.</summary>
    [GeneratedRegex(@"^\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.+-]+)?$")]
    private static partial Regex SdkVersion();

    /// <summary>The .NET an SDK's version builds up to: 10.0 for 10.0.403 and 10.0.100-rc.1; null for one that does not read.</summary>
    public static Version? ChannelOf(string sdk) =>
        SdkChannel().Match(sdk) is { Success: true } m
        && int.TryParse(m.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int major)
        && int.TryParse(m.Groups[2].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out int minor)
            ? new Version(major, minor)
            : null;

    [GeneratedRegex(@"^(\d+)\.(\d+)\.")]
    private static partial Regex SdkChannel();

    /// <summary>The global.json dotnet reads in a folder (the nearest over it) with its last write and length; empty for none.</summary>
    public static string GlobalJsonOver(string folder) =>
        GlobalJsonIn(folder) is { } file ? string.Create(CultureInfo.InvariantCulture, $"{file.FullName}\n{file.LastWriteTimeUtc.Ticks}\n{file.Length}") : string.Empty;

    /// <summary>Whether a dotnet working in the folder takes nothing a folder not trusted chose: the folder is trusted, and so
    /// is the one holding the global.json the host reads there, the nearest over it, whoever put it there (which
    /// <see cref="GlobalJsonIn"/> may pass over), whose sdk.paths name the SDK that runs.</summary>
    public static bool TakesOnlyTrusted(string folder) => TakesOnlyTrusted(folder, WorkspaceTrust.Trusts);

    /// <summary><see cref="TakesOnlyTrusted(string)"/> by what <paramref name="trusts"/> trusts.</summary>
    internal static bool TakesOnlyTrusted(string folder, Func<string, bool> trusts)
    {
        if (!trusts(folder))
        {
            return false;
        }
        // The host walks up from its working folder as the system names it, links resolved.
        for (string? at = PathNames.Canonical(folder); !string.IsNullOrEmpty(at); at = Path.GetDirectoryName(at))
        {
            if (File.Exists(Path.Join(at, "global.json")))
            {
                return trusts(at);
            }
        }
        return true;
    }

    /// <summary>The global.json dotnet reads in a folder, the nearest over it in a folder of the person's
    /// (<see cref="FoldersUp"/>); null for none.</summary>
    public static FileInfo? GlobalJsonIn(string folder)
    {
        foreach (string at in FoldersUp.From(folder))
        {
            if (FoldersUp.Found(at, "global.json") is { } found && new FileInfo(found) is { Exists: true } file)
            {
                return file;
            }
        }
        return null;
    }

    /// <summary>A test's stand-in for the search <see cref="Host"/> makes, a machine with no .NET's throwing what the search
    /// throws; null for the search itself.</summary>
    public static Func<string>? HostSearch { get; set; }

    /// <summary>A test's stand-in for the places the installers put dotnet, its runtime's own dotnet then passed over; null
    /// for this machine's.</summary>
    public static IReadOnlyList<string>? PlacesStandIn { get; set; }

    /// <summary>The name of the .NET command line's program on this system.</summary>
    public static string HostName => OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";

    /// <summary>The <c>dotnet</c> of the installation <see cref="Use"/> chose, else the one that runs this app
    /// (framework-dependent, its runtime three folders under the host), else one on DOTNET_ROOT or the PATH, else where the
    /// installers put it; for a folder, the one its projects take (<see cref="Find(string?)"/>).</summary>
    public static string Host(string? folder = null) => HostSearch is { } standIn ? standIn() : Find(folder)?.Host ?? throw new DotnetMissingException(NotFound);

    /// <summary>The <c>dotnet</c> <see cref="Host"/> runs and where it was found; null with none.</summary>
    public static DotnetFound? Find()
    {
        if (HostSearch is { } standIn)
        {
            try
            {
                return new DotnetFound(standIn(), DotnetPlace.Path);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
        }
        return Candidates(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).FirstOrDefault();
    }

    /// <summary>The dotnet a folder's projects take: the first, in <see cref="Find()"/>'s order, whose installation holds an SDK
    /// the global.json over the folder takes (<see cref="GlobalJsonSdk.Takes"/>), any SDK without one, as the host's resolver
    /// takes the first place holding a match, one building what they target (<see cref="Target"/>) before it; else the one
    /// <see cref="Find()"/> finds, whose dotnet then says what it lacks. One that takes it is kept for the folder, its
    /// global.json and what it targets until <see cref="ForgetSdks"/>.</summary>
    public static DotnetFound? Find(string? folder)
    {
        if (folder is null || HostSearch is not null || Find() is not { } first)
        {
            return Find();
        }
        // Trusted later, the folder's global.json may name a dotnet of its own.
        Version? targeted = TargetOf(folder);
        string key = $"{folder}\n{GlobalJsonOver(folder)}\n{first.Host}\n{TakesOnlyTrusted(folder)}\n{targeted}";
        if (Taken.TryGetValue(key, out DotnetFound? kept))
        {
            return kept;
        }
        (DotnetFound? chosen, bool takes) = Choose(Candidates(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), folder, DotnetInstallation.Read,
            targeted: targeted);
        if (chosen is not null && takes)
        {
            Taken[key] = chosen;
        }
        return chosen;
    }

    /// <summary>Every dotnet there is, in <see cref="Find()"/>'s order: the stand-in alone where <see cref="HostSearch"/>
    /// stands in for the search.</summary>
    internal static IEnumerable<DotnetFound> Every() =>
        HostSearch is null ? Candidates(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) : Find() is { } standIn ? [standIn] : [];

    /// <summary>Whether a dotnet is an x64 program, whose SDK's MSBuild a process the system translates can load.</summary>
    public static bool IsX64(string host) => ProgramProcessors.Of(host).Contains(Architecture.X64);

    /// <summary>The installation a folder's projects take where it is not the one <see cref="Find()"/> finds, which what
    /// runs for the folder is given as DOTNET_ROOT, as the process is given the one it takes; null where it is that one.</summary>
    public static string? Apart(string? folder) => folder is not null && Find(folder) is { } taken && Find() is { } first && taken != first ? taken.Root : null;

    /// <summary>The dotnet each folder takes, by the folder, its global.json, the first dotnet found and what it targets.</summary>
    private static readonly ConcurrentDictionary<string, DotnetFound> Taken = new(StringComparer.Ordinal);

    /// <summary>The newest .NET each folder's projects were found to target (<see cref="Target"/>), by the folder.</summary>
    private static readonly ConcurrentDictionary<string, Version> Targets = new(PathNames.Comparer);

    /// <summary>Has the projects of a folder, and of the folders under it, take an installation whose SDK builds the .NET
    /// <paramref name="framework"/> their evaluation found them targeting, where the one they take builds none of it and
    /// no global.json asks for a version: the installation they take from now on where that changed it, the SDKs named
    /// then forgotten; null where it did not.</summary>
    public static string? Target(string folder, Version framework)
    {
        string? before = Find(folder)?.Root;
        Targets.AddOrUpdate(folder, framework, (_, was) => was >= framework ? was : framework);
        if (before is null || Find(folder)?.Root is not { } after || PathNames.Same(before, after))
        {
            return null;
        }
        ForgetSdks();
        return after;
    }

    /// <summary>The newest .NET the projects of a folder, or of one it lies in, were found to target; null for none.</summary>
    private static Version? TargetOf(string folder) => Targets.Where(t => PathNames.Within(folder, t.Key)).Select(t => t.Value).Max();

    /// <summary>The first installation dotnet's search for the folder's SDK reaches (<see cref="Searched"/>) holding an SDK
    /// the global.json over <paramref name="folder"/> takes, any without one, each read once; with no version asked, one whose
    /// newest SDK builds .NET <paramref name="targeted"/> before it. Translated, one with no x64 dotnet is passed over. With
    /// none, the first of <paramref name="candidates"/>; and whether it takes it. A global.json in a folder not trusted
    /// (<paramref name="trusts"/>) names no dotnet: only those found are searched.</summary>
    internal static (DotnetFound? Found, bool Takes) Choose(IEnumerable<DotnetFound> candidates, string folder, Func<string, DotnetInstallation> read,
        Func<string, bool>? trusts = null, Version? targeted = null)
    {
        GlobalJsonSdk? asked = GlobalJsonSdk.Read(GlobalJsonIn(folder)?.FullName);
        List<DotnetFound> found = [.. candidates];
        DotnetFound? first = found.FirstOrDefault();
        HashSet<string> seen = new(PathNames.Comparer);
        bool named = asked is not null && (trusts ?? WorkspaceTrust.Trusts)(Path.GetDirectoryName(asked.Path)!);
        Version? building = asked?.Version is null ? targeted : null;
        DotnetFound? holding = null;
        foreach (DotnetFound each in named ? Searched(found, asked) : found)
        {
            if (!seen.Add(each.Root) || (Translated && !IsX64(each.Host)))
            {
                continue;
            }
            if (read(each.Root).Sdks.FirstOrDefault(sdk => asked?.Takes(sdk) ?? true) is not { } newest)
            {
                continue;
            }
            if (building is null || ChannelOf(newest) >= building)
            {
                return (each, true);
            }
            holding ??= each;
        }
        return holding is not null ? (holding, true) : (first, false);
    }

    /// <summary>The dotnets whose installations dotnet looks for an SDK in, in its order: each of global.json's paths in
    /// turn, its <see cref="GlobalJsonSdk.HostPath"/> the installation of whichever dotnet runs, so every one
    /// <paramref name="found"/>, and each other folder (<see cref="InPath"/>); without paths, every one found.</summary>
    private static IEnumerable<DotnetFound> Searched(IReadOnlyList<DotnetFound> found, GlobalJsonSdk? asked)
    {
        if (asked?.Paths is not { } paths)
        {
            return found;
        }
        return paths.SelectMany(path => path == GlobalJsonSdk.HostPath ? found : asked.Asks(path) ? InPath(asked.Place(path), found.FirstOrDefault()) : []);
    }

    /// <summary>The installation in a folder a global.json's paths name: its own dotnet's, else, with an sdk folder and no
    /// dotnet, the folder itself run by the dotnet found first, as dotnet takes an SDK there and runs it on the runtime
    /// beside it; none otherwise.</summary>
    private static IEnumerable<DotnetFound> InPath(string place, DotnetFound? running)
    {
        string host = Path.GetFullPath(Path.Join(place, HostName));
        if (Programs.Runs(host))
        {
            return [new DotnetFound(host, DotnetPlace.GlobalJson)];
        }
        return running is not null && Directory.Exists(Path.Join(place, "sdk"))
            ? [new DotnetFound(running.Host, DotnetPlace.GlobalJson) { Root = PathNames.Canonical(place) }]
            : [];
    }

    /// <summary>Every dotnet there is, in the order <see cref="Find()"/> takes them, the installers' places under
    /// <paramref name="home"/> for the person's own.</summary>
    internal static IEnumerable<DotnetFound> Candidates(string home)
    {
        string name = HostName;
        if (Chosen is { } own && Programs.Runs(Path.Combine(own, name)))
        {
            yield return new DotnetFound(Path.Combine(own, name), DotnetPlace.Installed);
        }
        ShellEnvironment.Ready();
        // Translated, this process loads MSBuild only from an x64 SDK: one installed beside the system's own comes first.
        if (Translated && PlacesStandIn is null && TranslatedPlaces(name).FirstOrDefault(Programs.Runs) is { } x64)
        {
            yield return new DotnetFound(x64, DotnetPlace.Translated);
        }
        string fromRuntime = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", name));
        if (PlacesStandIn is null && Programs.Runs(fromRuntime))
        {
            yield return new DotnetFound(fromRuntime, DotnetPlace.Runtime);
        }
        if (Environment.GetEnvironmentVariable(RuntimeVariables.Root) is { Length: > 0 } root && Programs.Runs(Path.Combine(root, name)))
        {
            yield return new DotnetFound(Path.Combine(root, name), DotnetPlace.Root);
        }
        if (Programs.OnPath(name) is { } onPath)
        {
            yield return new DotnetFound(onPath, DotnetPlace.Path);
        }
        foreach (string installed in (PlacesStandIn ?? Installed(name, home)).Where(Programs.Runs))
        {
            yield return new DotnetFound(installed, DotnetPlace.Installed);
        }
    }

    /// <summary>Whether the system translates this process: an x64 build on an Arm64 system (Rosetta on a Mac, Windows'
    /// emulation), which loads only x64 code, an SDK's MSBuild among it.</summary>
    public static bool Translated => TranslatedStandIn ?? (RuntimeInformation.ProcessArchitecture == Architecture.X64 && RuntimeInformation.OSArchitecture == Architecture.Arm64);

    /// <summary>A test's stand-in for whether the system translates this process; null for the truth.</summary>
    public static bool? TranslatedStandIn { get; set; }

    /// <summary>Where an x64 .NET lies beside an Arm64 system's own: DOTNET_ROOT_X64's, then where Microsoft's x64 installer
    /// puts it there.</summary>
    private static IEnumerable<string> TranslatedPlaces(string name)
    {
        if (Environment.GetEnvironmentVariable(RuntimeVariables.RootFor("x64")) is { Length: > 0 } root)
        {
            yield return Path.Combine(root, name);
        }
        if (OperatingSystem.IsMacOS())
        {
            yield return Path.Combine("/usr/local/share/dotnet/x64", name);
        }
        else if (OperatingSystem.IsWindows())
        {
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "x64", name);
        }
    }

    /// <summary>The installation <see cref="Use"/> chose, which <see cref="Find()"/> finds before any other for as long as its
    /// dotnet is there, and as one no PATH names: the shell's own PATH and DOTNET_ROOT did not name it.</summary>
    internal static string? Chosen
    {
        get => chosen;
        set => chosen = value;
    }

    private static volatile string? chosen;

    /// <summary>Has this process and every program it starts, the terminal's shell among them, take the .NET installation
    /// in <paramref name="root"/> (one installed, or found where neither the PATH nor DOTNET_ROOT names it): DOTNET_ROOT
    /// names it and the PATH has it first, and it comes before even the dotnet running this app.</summary>
    public static void Use(string root)
    {
        string path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        bool taken = PathNames.Same(path.Split(Path.PathSeparator)[0], root) && PathNames.Same(Environment.GetEnvironmentVariable(RuntimeVariables.Root) ?? string.Empty, root);
        Chosen = PathNames.Canonical(root);
        if (taken)
        {
            return;
        }
        // Asked before the variable is another's: over one put here before, what the person had stands.
        (personsRoot, putRoot) = (PersonsRoot, root);
        OwnEnvironment.Set(RuntimeVariables.Root, root);
        OwnEnvironment.Set("PATH", Programs.FirstOnPath(path, root));
        ForgetSdks();
    }

    /// <summary>The folder <see cref="Host"/> is installed in, its sdk, packs and shared folders beside it: the folder of the
    /// host's real path, as a link to it (a Linux distribution's /usr/bin/dotnet) lies outside the installation. For a
    /// folder, the installation its projects take (<see cref="Find(string?)"/>), which a global.json's paths may name
    /// apart from the dotnet that runs it (<see cref="DotnetFound.Root"/>).</summary>
    public static string Root(string? folder = null) =>
        HostSearch is not null ? HostFolder(folder) : Find(folder)?.Root ?? throw new DotnetMissingException(NotFound);

    /// <summary>The folder of the real path of the dotnet a folder's commands run (<see cref="Host"/>), which a PATH lends
    /// it from: its installation's own (<see cref="Root"/>) but where a global.json's paths name one with no dotnet.</summary>
    public static string HostFolder(string? folder = null) => Path.GetDirectoryName(PathNames.Canonical(Host(folder)))!;

    /// <summary>The folder dotnet keeps a person's global tools and templates under, as the dotnet Passenger starts finds
    /// it: DOTNET_CLI_HOME, else the home folder (USERPROFILE on Windows, HOME elsewhere), read once the login shell's
    /// environment is in; null when neither is set.</summary>
    public static string? CliHome()
    {
        ShellEnvironment.Ready();
        return WorkloadFolders.CliHome(Environment.GetEnvironmentVariable);
    }

    /// <summary>Where the .NET a folder's projects take (<see cref="Root(string?)"/>), or the one in <paramref name="root"/>,
    /// keeps the workloads of the SDK it runs for the folder, with no folder of the one it runs in the home folder
    /// (<see cref="WorkloadFolders"/>): that SDK asked only where the installation carries a marker of some band. Off the
    /// window's thread; a <see cref="FileNotFoundException"/> with no .NET found.</summary>
    public static async Task<WorkloadFolders> WorkloadsAsync(string? folder, string? root = null)
    {
        string installation = root ?? Root(folder);
        if (!WorkloadFolders.MayInstallForEachUser(installation))
        {
            return new WorkloadFolders(installation, null);
        }
        string? sdk;
        try
        {
            sdk = await SdkAsync(folder ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // dotnet names no SDK here, so none can be said to install for this user.
            sdk = null;
        }
        return WorkloadFolders.Of(installation, sdk, CliHome());
    }

    /// <summary>Where Linux's package managers and Microsoft's packages put .NET, in the order Passenger looks there, before
    /// the install script's <see cref="InstallScriptFolder"/>: Linux's install.sh looks there too.</summary>
    public static IReadOnlyList<string> LinuxFolders { get; } = ["/usr/share/dotnet", "/usr/lib/dotnet", "/usr/lib64/dotnet"];

    /// <summary>The folder of a home Microsoft's install script puts .NET in.</summary>
    public const string InstallScriptFolder = ".dotnet";

    /// <summary>Where dotnetup puts the .NET command line (<see cref="DotnetupFolder"/>), first, as somebody installs it to
    /// choose their .NET over the system's; then Microsoft's installers, the package managers and the install script, that
    /// one's under <paramref name="home"/> too.</summary>
    private static IEnumerable<string> Installed(string name, string home)
    {
        if (DotnetupFolder(home, Environment.GetEnvironmentVariable) is { } dotnetup)
        {
            yield return Path.Combine(dotnetup, name);
        }
        if (OperatingSystem.IsWindows())
        {
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", name);
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "dotnet", name);
        }
        else if (OperatingSystem.IsMacOS())
        {
            yield return "/usr/local/share/dotnet/dotnet";
            yield return "/opt/homebrew/opt/dotnet/libexec/dotnet";
        }
        else
        {
            foreach (string folder in LinuxFolders)
            {
                yield return Path.Combine(folder, name);
            }
        }
        yield return Path.Combine(home, InstallScriptFolder, name);
    }
}

/// <summary>How <see cref="Dotnet.Find()"/> found a dotnet: the one running this app, DOTNET_ROOT's, the PATH's, or one
/// neither names, where an installer puts it or <see cref="Dotnet.Use"/> chose it; or, for a process the system translates,
/// the x64 one beside the system's own; or, for a folder, where its global.json's sdk paths say.</summary>
public enum DotnetPlace
{
    Runtime,
    Root,
    Path,
    Installed,
    Translated,

    /// <summary>Installed in a folder a global.json's sdk paths name.</summary>
    GlobalJson,
}

/// <summary>dotnet named no SDK for a folder (<see cref="Dotnet.SdkAsync"/>): why, in each reader's language, and what it
/// said, its lines as written, for a reader of dotnet's words.</summary>
public sealed class SdkUnnamedException(Words why, string said) : InvalidOperationException(why.English), IWordedFailure
{
    public Words Why { get; } = why;

    /// <summary>What dotnet said in place of a version: its errors, else its output, as it wrote them.</summary>
    public string Said { get; } = said;
}

/// <summary>No .NET installation was found to run a <c>dotnet</c> command: why, in each reader's language.</summary>
public sealed class DotnetMissingException(Words why) : FileNotFoundException(why.English), IWordedFailure
{
    public Words Why { get; } = why;
}

/// <summary>A <c>dotnet</c> found, and how.</summary>
public sealed record DotnetFound(string Host, DotnetPlace Place)
{
    /// <summary>The installation's folder, its sdk and shared folders beside the host's real path; for a folder a
    /// global.json's paths name with no dotnet of its own, that folder, whose SDK and runtime the host runs.</summary>
    public string Root { get; init; } = Path.GetDirectoryName(PathNames.Canonical(Host))!;
}
