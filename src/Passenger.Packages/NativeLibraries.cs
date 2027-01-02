using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.Packages;

/// <summary>A package a framework's restore resolved that has no native library for a system, though it has them for
/// others: the framework (null for a project of one), and what brings the package in where the project names none.</summary>
public sealed record MissingNative(string? Framework, string Id, string Version, IReadOnlyList<string> BroughtBy);

/// <summary>The files a package has for single systems, as a restore wrote them down: each native one's runtime identifier
/// and path, and whether the package has an assembly of its own for the framework.</summary>
internal sealed record NativeAssets(IReadOnlyList<(string Runtime, string Path)> Files, bool Managed);

/// <summary>Whether a package has a native library for a system, by its files' names alone. A package is said to miss one
/// only where that is sure: it carries native libraries and no assembly, as an assembly may do without them; they are for
/// another processor of that system or for two other systems, as those of one system alone are that system's; its name is
/// of no single processor's; and no other package brings a library of the same name.</summary>
public static partial class NativeLibraries
{
    private const string Runtimes = "runtimes/";

    /// <summary>What NuGet puts for a folder with no file: nothing is needed there, or the project takes none of it.</summary>
    private const string Placeholder = "_._";

    private static readonly string[] Desktops = ["win", "osx", "linux"];

    /// <summary>Whether a package of these files (their paths in it) has a native library a program of a runtime identifier
    /// loads, or says that it needs none.</summary>
    public static bool HasFor(IEnumerable<string> files, string runtime)
    {
        HashSet<string> taken = Taken(runtime);
        return files.Any(file => file.StartsWith(Runtimes, StringComparison.OrdinalIgnoreCase) && file.Split('/') is [_, { } of, { } kind, _, ..]
            && kind.Equals("native", StringComparison.OrdinalIgnoreCase) && taken.Contains(Portable(of)));
    }

    /// <summary>The system a runtime identifier names, with the identifier as the SDK writes it: "macOS (osx-arm64)"; the
    /// identifier alone for one of no desktop or server system.</summary>
    public static string Named(string runtime) => SystemOf(Portable(runtime)) switch
    {
        "win" => $"Windows ({runtime})",
        "osx" => $"macOS ({runtime})",
        "linux" => $"Linux ({runtime})",
        _ => runtime,
    };

    /// <summary>The packages among one framework's that have no native library for a runtime identifier, by the rules above;
    /// none for a device's or a browser's.</summary>
    internal static IEnumerable<string> Missing(IReadOnlyDictionary<string, NativeAssets> packages, string runtime)
    {
        string asked = Portable(runtime);
        string system = SystemOf(asked);
        if (!Desktops.Contains(system) || !asked.Contains('-', StringComparison.Ordinal))
        {
            yield break;
        }
        HashSet<string> taken = Taken(runtime);
        HashSet<string> there = [.. packages.Values.SelectMany(p => p.Files).Where(f => taken.Contains(Portable(f.Runtime))).Select(f => LibraryOf(f.Path))];
        foreach ((string id, NativeAssets assets) in packages)
        {
            string[] systems = [.. assets.Files.Where(f => !IsPlaceholder(f.Path)).Select(f => SystemOf(Portable(f.Runtime))).Where(Desktops.Contains).Distinct()];
            if (!assets.Managed && (systems.Contains(system) || systems.Length > 1) && !OneProcessor.IsMatch(id)
                && !assets.Files.Any(f => taken.Contains(Portable(f.Runtime)) || there.Contains(LibraryOf(f.Path))))
            {
                yield return id;
            }
        }
    }

    /// <summary>Whether an asset's path stands for no file.</summary>
    internal static bool IsPlaceholder(string path) => path.EndsWith(Placeholder, StringComparison.Ordinal);

    /// <summary>The runtime identifiers whose files a program of one takes, as the SDK's portable graph falls back from it:
    /// linux-musl-x64 takes linux-musl's, linux-x64's, linux's, unix's and any's.</summary>
    private static HashSet<string> Taken(string runtime)
    {
        string asked = Portable(runtime);
        string[] parts = asked.Split('-');
        HashSet<string> taken = [asked, parts[0], "any"];
        if (parts is [{ } system, { } variant, { } processor])
        {
            taken.UnionWith([$"{system}-{variant}", $"{system}-{processor}"]);
        }
        if (parts[0] != "win")
        {
            taken.UnionWith(["unix", $"unix-{parts[^1]}"]);
        }
        return taken;
    }

    /// <summary>A runtime identifier with its system's version left out and a Linux distribution's name for linux:
    /// osx.11.0-arm64 is osx-arm64, ubuntu.22.04-x64 linux-x64 and alpine-x64 linux-musl-x64.</summary>
    private static string Portable(string runtime)
    {
        string lower = runtime.ToLowerInvariant();
        int dash = lower.IndexOf('-', StringComparison.Ordinal);
        string system = (dash < 0 ? lower : lower[..dash]).Split('.')[0];
        string rest = dash < 0 ? string.Empty : lower[dash..];
        return system switch
        {
            "win7" or "win8" or "win81" or "win10" => "win" + rest,
            "alpine" => "linux-musl" + rest,
            "ubuntu" or "debian" or "linuxmint" or "rhel" or "centos" or "rocky" or "almalinux" or "fedora" or "ol" or "opensuse" or "sles" or "arch" or "gentoo" or "tizen" => "linux" + rest,
            _ => system + rest,
        };
    }

    private static string SystemOf(string portable) => portable.Split('-')[0];

    /// <summary>A library's name as each system writes it: libe_sqlite3.dylib, libe_sqlite3.so.0 and e_sqlite3.dll are
    /// e_sqlite3.</summary>
    private static string LibraryOf(string path)
    {
        string name = Extension.Replace(path[(path.LastIndexOf('/') + 1)..].ToLowerInvariant(), string.Empty);
        return name.StartsWith("lib", StringComparison.Ordinal) ? name[3..] : name;
    }

    [GeneratedRegex(@"\.(dll|dylib|so(\.[0-9.]+)?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Extension { get; }

    /// <summary>A package's id naming one system's one processor (Company.Library.osx-x64).</summary>
    [GeneratedRegex(@"\b(win|osx|linux)[0-9.]*(-musl|-bionic)?-(x64|x86|arm64|arm)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OneProcessor { get; }
}
