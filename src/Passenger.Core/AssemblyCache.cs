using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Passenger.Core;

/// <summary>.NET Framework's assembly cache (the GAC), where the setup of a bought library puts it for every program of the machine: a folder a library, in it one a version, named
/// [v4.0_]VERSION_CULTURE_KEY. Read by those names alone, as .NET Framework reads it; compiled also into the helper that builds .NET Framework's projects.</summary>
/// <param name="windows">Windows' own folder.</param>
/// <param name="bits">The folder's ending for a program of this kind: 32, 64 or Arm64.</param>
public sealed class AssemblyCache(string windows, string bits)
{
    /// <summary>The files of a library in it, those for a program of these bits or any, .NET Framework 4's own cache first, each with its version and its key.</summary>
    public IEnumerable<CachedLibrary> FilesOf(string name)
    {
        string[] kinds = [@"Microsoft.NET/assembly/GAC_MSIL", $"Microsoft.NET/assembly/GAC_{bits}", "assembly/GAC_MSIL", $"assembly/GAC_{bits}", "assembly/GAC"];
        foreach (string held in kinds.Select(kind => Path.Combine(windows, kind, name)).Where(Directory.Exists).SelectMany(Directory.GetDirectories))
        {
            string[] parts = Path.GetFileName(held).Split('_');
            // A neutral culture is written as nothing; any other's holds words alone.
            if (parts.Length >= 3 && parts[parts.Length - 2].Length == 0 && Version.TryParse(parts[parts.Length - 3], out Version? version) && Path.Combine(held, name + ".dll") is var file && File.Exists(file))
            {
                yield return new CachedLibrary(version, parts[parts.Length - 1], file);
            }
        }
    }

    /// <summary>The file of a library a program asks for: of its key, at its version, else the next one up, as its maker's setup leads older programs on, and the newest where no version is asked for. None for one of .NET Framework's own, which
    /// modern .NET has its own of or none.</summary>
    public string? Find(AssemblyName asked)
    {
        if (asked.Name is not { } name || !string.IsNullOrEmpty(asked.CultureName) || IsFrameworks(name))
        {
            return null;
        }
        string key = string.Concat((asked.GetPublicKeyToken() ?? []).Select(b => b.ToString("x2")));
        IEnumerable<CachedLibrary> theirs = FilesOf(name).Where(f => key.Length == 0 || f.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        return (asked.Version is { } version ? theirs.Where(f => f.Version >= version).OrderBy(f => f.Version) : theirs.OrderByDescending(f => f.Version)).FirstOrDefault()?.File;
    }

    /// <summary>Whether a library is .NET Framework's own, which lies in its folder too.</summary>
    private bool IsFrameworks(string name) =>
        new[] { "Framework", "Framework64", "FrameworkArm64" }.SelectMany(kind => new[] { string.Empty, "WPF" }.Select(part => Path.Combine(windows, "Microsoft.NET", kind, "v4.0.30319", part, name + ".dll"))).Any(File.Exists);
}

/// <summary>A version of a library in the assembly cache: its key's token as the folder writes it, and its file.</summary>
public sealed class CachedLibrary(Version version, string key, string file)
{
    public Version Version { get; } = version;

    public string Key { get; } = key;

    public string File { get; } = file;
}
