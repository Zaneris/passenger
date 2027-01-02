using System.Diagnostics;
using System.Runtime.InteropServices;
using Passenger.App.Updates;
using Passenger.Core;

namespace Passenger.App.Debugging;

/// <summary>Where the debugger's hosts for programs of another processor than Passenger's come from for this window:
/// passenger-helper built for win-x86 or win-x64 with that processor's own runtime and dbgshim, which runs the debug adapter
/// for a program that runs as one on Windows, as a runtime's debugging library loads only into a process of its program's
/// processor. A build of one's own carries them beside the app (<see cref="Carried"/>, the app project's
/// IncludeAdapterHosts); a release carries none, and downloads its own version's release file into the state's cache the
/// first time such a program is debugged (<see cref="ReleaseAssets"/>).</summary>
public sealed record DebuggerHosts(string Carried, ReleaseFeed Releases, string Cache)
{
    /// <summary>The host's program, which a folder holding the host has.</summary>
    private const string Program = ChildProcesses.HelperHost + ".exe";

    /// <summary>debugger/ beside the app, each host in its processor's folder of it, and the state's
    /// cache/debugger/VERSION/win-x86 and win-x64, downloaded from <paramref name="releases"/>.</summary>
    public static DebuggerHosts Default(ReleaseFeed releases) => new(Path.Combine(AppContext.BaseDirectory, "debugger"), releases, State.StateStore.Cache("debugger"));

    /// <summary>The processor of the host a program that runs as <paramref name="runsAs"/> is debugged from; null for one of
    /// Passenger's own processor, whose adapter runs beside it, and for one that is not known.</summary>
    public static Architecture? Wanted(Architecture? runsAs) =>
        runsAs is { } processor && processor != RuntimeInformation.ProcessArchitecture ? processor : null;

    /// <summary>Why no host of a processor is made: an x64 program on Apple silicon, as the hosts are Windows'; a program of
    /// Arm64's, where Passenger's x64 build runs on Arm64 Windows. Null for one there is a host for.</summary>
    public static Words? WhyNone(Architecture processor) => !OperatingSystem.IsWindows() ? Refusals.DebuggerNotEmulated : processor is Architecture.X86 or Architecture.X64 ? null : Refusals.DebuggerHostNone;

    /// <summary>The release's file of a processor's host, by the fixed name the release workflow gives it.</summary>
    public static string Asset(Architecture processor) => $"Passenger-debugger-{Platform(processor)}.zip";

    /// <summary>What the person is told a processor's host is.</summary>
    public static Words Named(Architecture processor) => processor is Architecture.X86 ? DebuggingWords.X86Debugger : DebuggingWords.X64Debugger;

    /// <summary>The folder this version's host for a processor is downloaded into.</summary>
    public string Downloaded(Architecture processor) => ReleaseAssets.FolderOf(Cache, Platform(processor));

    /// <summary>The system a host runs on, which names its folder in its version's.</summary>
    private static string Platform(Architecture processor) => $"win-{Folder(processor)}";

    private static string Folder(Architecture processor) => processor switch
    {
        Architecture.X86 => "x86",
        Architecture.X64 => "x64",
        _ => throw new UnreachableException($"There is no debugger's host for {processor}"),
    };

    /// <summary>A processor's host's folder as it stands: the one the build carries, else this version's downloaded; null with
    /// neither.</summary>
    public string? Here(Architecture processor)
    {
        string carried = Path.Combine(Carried, Folder(processor));
        string downloaded = Downloaded(processor);
        return File.Exists(Path.Combine(carried, Program)) ? carried : File.Exists(Path.Combine(downloaded, Program)) ? downloaded : null;
    }

    /// <summary>A processor's host's folder: <see cref="Here"/>, else downloaded now, <paramref name="say"/> telling its
    /// progress. Throws <see cref="ReleaseAssetException"/> saying why there is none.</summary>
    public async Task<string> FolderAsync(Architecture processor, Action<Words>? say, CancellationToken cancel) =>
        Here(processor) ?? await ReleaseAssets.FolderAsync(Releases, Asset(processor), Cache, Platform(processor), Program, Named(processor), say, cancel,
            unreached: DebuggingWords.HostFromRelease).ConfigureAwait(false);
}
