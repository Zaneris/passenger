using System.Diagnostics;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>The .NET installation a program built in the open folder starts on, asked in one place for an app, a test host
/// and the previewer: the folder's .NET is chosen by the SDKs that build it, and may lack the runtime a build names.</summary>
public static class ProgramRuntimes
{
    /// <summary>The installation that has the runtime <paramref name="runs"/> names, for a program built in
    /// <paramref name="folder"/> and given <paramref name="environment"/> (<see cref="Dotnet.Running(string, RuntimeConfig, string?)"/>),
    /// or why none has; neither for a build that carries its runtime, or whose configuration does not read. Off the window's thread.</summary>
    public static (DotnetFound? Found, Words? Without) Of(string folder, RuntimeConfig? runs, IReadOnlyDictionary<string, string> environment)
    {
        if (runs is not { SelfContained: false })
        {
            return (null, null);
        }
        (DotnetFound? found, IReadOnlyList<string> looked) = Dotnet.Running(folder, runs, DotnetInstallation.RollForward(runs, environment));
        return (found, found is null && looked is [var first, ..] ? Without(first, looked, runs, environment) : null);
    }

    /// <summary>A build of the folder's run by a <c>dotnet exec</c> of these arguments, on the installation found for it
    /// (<see cref="Of"/>), or by the folder's own dotnet where that is it or none was looked for.</summary>
    public static ProcessStartInfo Command(DotnetFound? runs, IEnumerable<string> arguments, string folder) =>
        runs is null || PathNames.Same(runs.Host, Dotnet.Host(folder)) ? ChildProcesses.DotnetCommand(arguments, folder) : ChildProcesses.DotnetCommand(runs.Host, arguments, folder);

    /// <summary>Why a program does not start on the one installation its configuration names (<paramref name="root"/>); null
    /// where that has its runtime.</summary>
    public static Words? Without(string root, RuntimeConfig runs, IReadOnlyDictionary<string, string> environment) => Without(root, [root], runs, environment);

    /// <summary>The runtime a project targeting <paramref name="frameworkVersion"/> ("v10.0") is to run on, ASP.NET Core's with
    /// it for a web project: what is known of a build dotnet watch has yet to make; null for no version read.</summary>
    public static RuntimeConfig? Expected(string? frameworkVersion, bool web) =>
        frameworkVersion is { Length: > 1 } && Version.TryParse(frameworkVersion.TrimStart('v', 'V'), out Version? version)
            ? new RuntimeConfig(null, [(X86Programs.NetCore, $"{version.ToString(2)}.0"), .. web ? [(X86Programs.AspNetCore, $"{version.ToString(2)}.0")] : Array.Empty<(string, string?)>()],
                new Dictionary<string, string>())
            : null;

    private static Words? Without(string root, IReadOnlyList<string> looked, RuntimeConfig runs, IReadOnlyDictionary<string, string> environment) =>
        DotnetInstallation.Lacking(runs, name => DotnetInstallation.Framework(root, name), DotnetInstallation.RollForward(runs, environment)) is { Count: > 0 } lacking
            ? Refusals.RuntimeMissing(lacking, looked) : null;
}
