using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Build.Locator;
using Passenger.Core;

namespace Passenger.Host;

/// <summary>The host's start: the SDK the folder it is given picks (its global.json, else the newest), or the one it is
/// named, whose MSBuild it loads before anything touches MSBuild's types, then requests read from standard input until it
/// closes, which is the app letting go. Standard output is the protocol's alone: whatever else in the process writes to the console, or a
/// program it starts, goes to the host's log (<see cref="HostLog"/>).</summary>
public static class Program
{
    public static int Main(string[] args)
    {
        HelperTemporary.Take();
        Console.InputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Replies replies = new(StandardOutput.Take(HostLog.Heard, HostLog.Write));
        string folder = args is ["--folder", { } given, ..] ? given : Environment.CurrentDirectory;
        if (args is [_, _, "--sdk", { } named])
        {
            if (Sdks.Named(named, out string? refused) is not { } version)
            {
                replies.Error(0, refused);
                return 2;
            }
            MSBuildLocator.RegisterMSBuildPath(named);
            Serve(replies, new HostReady(named, version.ToString()));
            return 0;
        }
        VisualStudioInstance? sdk = Sdks.For(folder, out string? problem);
        if (sdk is null)
        {
            replies.Error(0, problem);
            return 2;
        }
        MSBuildLocator.RegisterInstance(sdk);
        Serve(replies, new HostReady(sdk.MSBuildPath, sdk.Version.ToString()));
        return 0;
    }

    /// <summary>In a method of its own, so no MSBuild type is resolved before the locator has said where MSBuild is.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Serve(Replies replies, HostReady ready) => new Server(replies, ready).Run(Console.In);
}

/// <summary>Finding the SDK a folder's projects build with: the one its global.json picks, else the newest.</summary>
public static partial class Sdks
{
    public static VisualStudioInstance? For(string folder, out string? problem)
    {
        try
        {
            VisualStudioInstance? found = Query(folder, everyRuntime: false);
            if (found is not null && TooOld(found.Version, folder) is { } old)
            {
                problem = old;
                return null;
            }
            problem = found is not null ? null
                : Query(folder, everyRuntime: true) is { } newer ? $"the .NET SDK {newer.Version} {HostWords.NewerSdk} ({Environment.Version}), for {folder}"
                : $"no .NET SDK this host's runtime ({Environment.Version}) can load was found for {folder}";
            return found;
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            problem = $"the .NET SDK for {folder} could not be found: {error.Message}";
            return null;
        }
    }

    /// <summary>The version of the SDK in a folder the host is named, read from its .version file as the locator reads an
    /// SDK's; null with why where it holds no MSBuild, is older than the host reads projects with, or is newer than this
    /// host's runtime loads, which the app then starts the host on the machine's newest for (<see cref="HostWords.NewerSdk"/>).</summary>
    public static Version? Named(string sdk, out string? problem)
    {
        string version = Path.Combine(sdk, ".version");
        Match read = File.Exists(Path.Combine(sdk, "Microsoft.Build.dll")) && File.Exists(version) ? SdkVersion().Match(File.ReadAllText(version)) : Match.Empty;
        if (!read.Success)
        {
            problem = $"no .NET SDK was found in {sdk}, which the folder's global.json's paths lead to";
            return null;
        }
        Version named = new(int.Parse(read.Groups[1].ValueSpan, CultureInfo.InvariantCulture), int.Parse(read.Groups[2].ValueSpan, CultureInfo.InvariantCulture),
            int.Parse(read.Groups[3].ValueSpan, CultureInfo.InvariantCulture));
        problem = named.Major > Environment.Version.Major || (named.Major == Environment.Version.Major && named.Minor > Environment.Version.Minor)
            ? $"the .NET SDK {named} {HostWords.NewerSdk} ({Environment.Version}), for {sdk}"
            : TooOld(named, sdk);
        return problem is null ? named : null;
    }

    /// <summary>Why an SDK's MSBuild is too old to read projects with (<see cref="HostWords.LeastSdk"/>); null where it is not.</summary>
    private static string? TooOld(Version sdk, string place) =>
        sdk < new Version(HostWords.LeastSdk) ? $"the .NET SDK {sdk} {HostWords.OlderSdk} ({HostWords.LeastSdk}), for {place}" : null;

    [GeneratedRegex(@"^(\d+)\.(\d+)\.(\d+)", RegexOptions.Multiline)]
    private static partial Regex SdkVersion();

    /// <summary>The SDK the folder picks, among those this runtime loads, or among every one installed.</summary>
    private static VisualStudioInstance? Query(string folder, bool everyRuntime) =>
        MSBuildLocator.QueryVisualStudioInstances(new VisualStudioInstanceQueryOptions
        {
            DiscoveryTypes = DiscoveryType.DotNetSdk,
            WorkingDirectory = folder,
            AllowAllRuntimeVersions = everyRuntime,
        }).FirstOrDefault();
}
