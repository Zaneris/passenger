using System.Runtime.InteropServices;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>A project's apphost as a plan starts it: the file, beside the assembly it runs, and the variable naming the .NET
/// installation it takes its runtime from (<see cref="RuntimeVariables.RootFor"/>): the SDK's, or where the machine runs it
/// as another processor's (<paramref name="Emulated"/>) that one's (<see cref="X86Programs"/>, <see cref="X64Programs"/>).</summary>
public sealed record AppHost(string Program, string RootVariable, Architecture? Emulated = null);

/// <summary>Whether a plan starts a project through the apphost the SDK made for it, as dotnet run does: the program keeps
/// its own name, icon and, on Windows, its manifest, which <c>dotnet</c> running its assembly loses. An apphost built for
/// the SDK's own runtime identifier starts so, on the installation the SDK is part of, and a win-x86 one under a 64-bit
/// Windows SDK on the x86 installation, as Windows runs it, a 64-bit .NET loading no x86 assembly; so does an x64 one
/// under Arm64 Windows' SDK or Apple silicon's, on the x64 installation. One built for another system or processor (a Linux
/// one on Windows, an x64 one on an Arm Linux) would take another installation's runtime or
/// none, and the debugger could not follow it, so its assembly runs under <c>dotnet</c>.</summary>
public static class AppHosts
{
    /// <summary>The 32-bit x86 processor's name, as PlatformTarget and a runtime identifier write it.</summary>
    public const string X86 = "x86";

    /// <summary>The properties of a project's evaluation <see cref="Of"/>, <see cref="X86Programs.Builds"/> and <see cref="X64Programs.Builds"/> read.</summary>
    public static readonly string[] Properties =
    [
        MSBuildNames.RunCommand, MSBuildNames.RuntimeIdentifier, MSBuildNames.DefaultAppHostRuntimeIdentifier, MSBuildNames.NETCoreSdkRuntimeIdentifier,
        MSBuildNames.NETCoreSdkPortableRuntimeIdentifier, MSBuildNames.TargetFrameworkVersion, MSBuildNames.PlatformTarget, MSBuildNames.SelfContained,
    ];

    /// <summary>Whether a RunCommand is the apphost the SDK makes beside the assembly <paramref name="target"/>: the
    /// assembly's name, with .exe for Windows, in its folder.</summary>
    public static bool Is(string command, string target)
    {
        if (Path.GetDirectoryName(command) is not { Length: > 0 } folder || !PathNames.Same(PathNames.Canonical(folder), Path.GetDirectoryName(target)!))
        {
            return false;
        }
        StringComparer names = PathNames.NamesIn(folder);
        string name = Path.GetFileName(command);
        string assembly = Path.GetFileNameWithoutExtension(target);
        return names.Equals(name, assembly) || names.Equals(name, assembly + ".exe");
    }

    /// <summary>The apphost that starts the assembly <paramref name="target"/> by its project's evaluation
    /// (<paramref name="properties"/>, <see cref="Properties"/> among them); null where dotnet run starts no apphost of it,
    /// or where the apphost is built for a runtime identifier the SDK's is not, or for another processor than its assembly,
    /// with why in those cases.</summary>
    public static (AppHost? Started, string? Why) Of(IReadOnlyDictionary<string, string> properties, string target)
    {
        string? command = Value(MSBuildNames.RunCommand);
        string? runtime = Value(MSBuildNames.RuntimeIdentifier) ?? Value(MSBuildNames.DefaultAppHostRuntimeIdentifier);
        if (command is null || !Is(command, target) || runtime is null || Value(MSBuildNames.NETCoreSdkRuntimeIdentifier) is not { } sdk)
        {
            return (null, null);
        }
        bool x86 = OnWindows(runtime) && ProcessorOf(runtime).Equals(X86, StringComparison.OrdinalIgnoreCase)
            && OnWindows(sdk) && !ProcessorOf(sdk).Equals(X86, StringComparison.OrdinalIgnoreCase);
        bool x64 = X64Programs.RunUnder(sdk) && ProcessorOf(runtime).Equals(X64Programs.X64, StringComparison.OrdinalIgnoreCase)
            && (OnWindows(sdk) ? OnWindows(runtime) : runtime.StartsWith("osx", StringComparison.OrdinalIgnoreCase));
        if (!x86 && !x64 && !string.Equals(runtime, sdk, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(runtime, Value(MSBuildNames.NETCoreSdkPortableRuntimeIdentifier), StringComparison.OrdinalIgnoreCase))
        {
            return (null, $"its apphost is built for {runtime}, and the .NET it builds with is {sdk}'s");
        }
        // PlatformTarget x64 alone gives an x64 apphost on Windows only; a Mac's SDK makes its own, whose .NET cannot load the assembly.
        if (!x64 && X64Programs.Builds(properties))
        {
            return (null, $"its apphost is built for {runtime}, and its assembly for {X64Programs.X64}");
        }
        string program = Path.Combine(Path.GetDirectoryName(target)!, Path.GetFileName(command));
        return (new AppHost(program, RootVariable(runtime, Value(MSBuildNames.TargetFrameworkVersion)), x86 ? Architecture.X86 : x64 ? Architecture.X64 : null), null);

        string? Value(string name) => properties.GetValueOrDefault(name) is { Length: > 0 } value ? value : null;
    }

    /// <summary>What a project builds for and the machine it does not run on, by its evaluation: its assembly is for a processor the
    /// machine runs neither itself nor by emulation, or it carries another system's runtime; null for one its apphost or
    /// dotnet runs, a build of any processor's for another system among them, and for a device's or a browser's.</summary>
    public static (string Built, string Machine)? NotHere(IReadOnlyDictionary<string, string> properties)
    {
        string? runtime = Value(MSBuildNames.RuntimeIdentifier);
        if ((Value(MSBuildNames.NETCoreSdkPortableRuntimeIdentifier) ?? Value(MSBuildNames.NETCoreSdkRuntimeIdentifier)) is not { } machine
            || runtime is not null && SystemOf(runtime) is null)
        {
            return null;
        }
        bool processor = Value(MSBuildNames.PlatformTarget) is { } target && Processors.Contains(target, StringComparer.OrdinalIgnoreCase)
            && !target.Equals(ProcessorOf(machine), StringComparison.OrdinalIgnoreCase) && !X86Programs.Builds(properties) && !X64Programs.Builds(properties);
        bool system = runtime is not null && "true".Equals(Value(MSBuildNames.SelfContained), StringComparison.OrdinalIgnoreCase) && SystemOf(runtime) != SystemOf(machine);
        return processor || system ? (runtime ?? Value(MSBuildNames.PlatformTarget)!.ToLowerInvariant(), machine) : null;

        string? Value(string name) => properties.GetValueOrDefault(name) is { Length: > 0 } value ? value : null;
    }

    /// <summary>The processors PlatformTarget names one by one, any other of its values being any.</summary>
    private static readonly string[] Processors = [X86, X64Programs.X64, "arm", "arm64"];

    /// <summary>The desktop or server system a runtime identifier is of, a distribution's Linux's; null for a device's or a
    /// browser's.</summary>
    private static string? SystemOf(string runtime) => OnWindows(runtime) ? "win"
        : runtime.StartsWith("osx", StringComparison.OrdinalIgnoreCase) ? "osx"
        : Array.Exists(["android", "ios", "tvos", "maccatalyst", "browser", "wasi"], other => runtime.StartsWith(other, StringComparison.OrdinalIgnoreCase)) ? null
        : "linux";

    /// <summary>The variable naming the .NET installation an apphost for <paramref name="runtime"/> reads first, as dotnet run
    /// sets it: its processor's from .NET 6 on (<paramref name="frameworkVersion"/>, "v10.0"), else the one of every
    /// processor, which a 32-bit apphost on 64-bit Windows reads as <see cref="RuntimeVariables.RootX86"/>.</summary>
    public static string RootVariable(string runtime, string? frameworkVersion)
    {
        string processor = ProcessorOf(runtime);
        if (frameworkVersion is { Length: > 1 } written && Version.TryParse(written.TrimStart('v', 'V'), out Version? version) && version.Major >= 6)
        {
            return RuntimeVariables.RootFor(processor);
        }
        return OnWindows(runtime) && processor.Equals(X86, StringComparison.OrdinalIgnoreCase) ? RuntimeVariables.RootX86 : RuntimeVariables.Root;
    }

    /// <summary>A runtime identifier's processor, after its last dash ("x86" of win-x86).</summary>
    private static string ProcessorOf(string runtime) => runtime[(runtime.LastIndexOf('-') + 1)..];

    /// <summary>Whether a runtime identifier is Windows' (win-x86, win10-x64).</summary>
    private static bool OnWindows(string runtime) => runtime.StartsWith("win", StringComparison.OrdinalIgnoreCase);

    /// <summary>The room an apphost keeps for the name of the assembly it starts, as the SDK writes it there: the name's
    /// UTF-8, then zeros to the room's end.</summary>
    private const int NameRoom = 1024;

    /// <summary>An apphost made in a self-contained build's folder (<paramref name="folder"/>, a copy of its own) to start
    /// <paramref name="assembly"/> there on the runtime the build carries, as no dotnet of the build's processor may be at
    /// hand: the build's own apphost for its assembly <paramref name="built"/> with the other's name written in
    /// (<see cref="Retargeted"/>), and the assembly copied beside it with the build's runtime configuration and dependencies
    /// under its name, where the apphost reads them. The apphost made; null where the build has none naming its assembly.</summary>
    public static string? Carrying(string folder, string built, string assembly)
    {
        string name = Path.GetFileNameWithoutExtension(built);
        string own = Path.Combine(folder, name + ".exe");
        if (!File.Exists(own) || Retargeted(File.ReadAllBytes(own), Path.GetFileName(built), Path.GetFileName(assembly)) is not { } made)
        {
            return null;
        }
        string started = Path.GetFileNameWithoutExtension(assembly);
        File.Copy(assembly, Path.Combine(folder, Path.GetFileName(assembly)), overwrite: true);
        foreach (string kind in (string[])[".runtimeconfig.json", ".deps.json"])
        {
            if (File.Exists(Path.Combine(folder, name + kind)))
            {
                File.Copy(Path.Combine(folder, name + kind), Path.Combine(folder, started + kind), overwrite: true);
            }
        }
        string program = Path.Combine(folder, started + ".exe");
        AtomicFile.Write(program, made);
        return program;
    }

    /// <summary>An apphost's bytes made to start the assembly <paramref name="to"/> where they start <paramref name="from"/>,
    /// each an assembly's file name beside it: the one place they hold <paramref name="from"/> in the room the SDK writes it
    /// in (<see cref="NameRoom"/>) given <paramref name="to"/> instead. Null where they hold it so other than once, or
    /// <paramref name="to"/> would not fit.</summary>
    public static byte[]? Retargeted(ReadOnlySpan<byte> apphost, string from, string to)
    {
        byte[] named = System.Text.Encoding.UTF8.GetBytes(from);
        byte[] taking = System.Text.Encoding.UTF8.GetBytes(to);
        if (named.Length == 0 || named.Length >= NameRoom || taking.Length >= NameRoom)
        {
            return null;
        }
        int at = -1;
        for (int after = 0, found; (found = apphost[after..].IndexOf(named)) >= 0; after += found + 1)
        {
            int start = after + found;
            if (start + NameRoom <= apphost.Length && !apphost.Slice(start + named.Length, NameRoom - named.Length).ContainsAnyExcept((byte)0))
            {
                if (at >= 0)
                {
                    return null;
                }
                at = start;
            }
        }
        if (at < 0)
        {
            return null;
        }
        byte[] made = apphost.ToArray();
        made.AsSpan(at, NameRoom).Clear();
        taking.CopyTo(made, at);
        return made;
    }
}
