using System.Collections.Concurrent;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Xml;
using Microsoft.CodeAnalysis;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>The frameworks a project runs on, as their own assemblies: each shared framework whose reference pack the
/// project compiles against (<c>pack/version/ref/tfm/Name.dll</c>, the pack's FrameworkList.xml naming it), as the dotnet
/// the folder builds with holds it (DOTNET_HOST_PATH's, else the one above the pack), at the version a program of the pack's
/// rolls forward to: its minor version's newest patch, else the nearest later minor's, a release before a preview. Its
/// assemblies hold the code the reference assemblies only declare, and are documented by the pack's files
/// (<see cref="PackDocumentation"/>), as they ship none.</summary>
internal static class RuntimeAssemblies
{
    /// <summary>Each pack version's folder's shared framework folder, null where the dotnet holds none.</summary>
    private static readonly ConcurrentDictionary<string, string?> frameworks = new(PathNames.Comparer);

    /// <summary>Each shared framework folder's assemblies, as references documented by a pack's reference assemblies' folder,
    /// by both folders, made once.</summary>
    private static readonly ConcurrentDictionary<(string Shared, string Pack), MetadataReference[]> assemblies = new(new FolderPairs());

    /// <summary>Each project as compiled against its frameworks' own assemblies, while the project lives.</summary>
    private static readonly ConditionalWeakTable<Project, Project?> own = new();

    /// <summary>The project compiled against its shared frameworks' own assemblies in place of their reference packs' (in
    /// a solution of its own, its id kept); null where it compiles against no pack the dotnet holds a framework of.</summary>
    public static Project? Of(Project project) => own.GetValue(project, Made);

    /// <summary>Whether a reference assembly is one of a pack whose shared framework the dotnet holds.</summary>
    public static bool StandsIn(string reference) => SharedOf(reference) is not null;

    private static Project? Made(Project project)
    {
        List<MetadataReference> kept = [];
        // Each shared framework by the folder of the pack's reference assemblies standing in for it.
        Dictionary<string, string> shared = new(PathNames.Comparer);
        foreach (MetadataReference reference in project.MetadataReferences)
        {
            if (reference is PortableExecutableReference { FilePath: { } path } && SharedOf(path) is { } folder)
            {
                shared.TryAdd(folder, Path.GetDirectoryName(path)!);
            }
            else
            {
                kept.Add(reference);
            }
        }
        return shared.Count == 0 ? null : project.WithMetadataReferences([.. kept, .. shared.SelectMany(f => assemblies.GetOrAdd((f.Key, f.Value), AssembliesIn))]);
    }

    /// <summary>The shared framework folder a reference pack's assembly stands for; null for any other assembly.</summary>
    private static string? SharedOf(string reference)
    {
        string? framework = Path.GetDirectoryName(reference);
        string? references = framework is null ? null : Path.GetDirectoryName(framework);
        return references is not null && Path.GetFileName(references) == "ref" && Path.GetDirectoryName(references) is { } version
            ? frameworks.GetOrAdd(version, Find) : null;
    }

    private static string? Find(string pack)
    {
        if (NameOf(Path.Combine(pack, "data", "FrameworkList.xml")) is not { } name || Numbered(Path.GetFileName(pack)) is not { } asked)
        {
            return null;
        }
        string? packs = Path.GetDirectoryName(Path.GetDirectoryName(pack));
        string?[] roots = [HostRoot(), packs is not null && Path.GetFileName(packs) == "packs" ? Path.GetDirectoryName(packs) : null];
        foreach (string root in roots.OfType<string>().Distinct(PathNames.Comparer))
        {
            string folder = Path.Combine(root, "shared", name);
            if (!Directory.Exists(folder))
            {
                continue;
            }
            (string Folder, Version Version, bool Release)[] installed = [.. Directory.EnumerateDirectories(folder)
                .Select(d => (Folder: d, Number: Numbered(Path.GetFileName(d)), Release: !Path.GetFileName(d).Contains('-', StringComparison.Ordinal)))
                .Where(v => v.Number is { } number && number.Major == asked.Major && number.Minor >= asked.Minor)
                .Select(v => (v.Folder, v.Number!, v.Release))];
            if (installed.OrderBy(v => v.Version.Minor).ThenByDescending(v => v.Release).ThenByDescending(v => v.Version).FirstOrDefault() is { Folder: { } chosen })
            {
                return chosen;
            }
        }
        return null;
    }

    /// <summary>The folder of the dotnet the server was given to build the folder's projects with, its links followed.</summary>
    private static string? HostRoot()
    {
        return Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host && File.Exists(host) ? Path.GetDirectoryName(FileLinks.End(host) ?? host) : null;
    }

    /// <summary>A version's number before any preview label (<c>11.0.0-rc.2</c>); null for a name no version.</summary>
    private static Version? Numbered(string name) => Version.TryParse(name.Split('-')[0], out Version? number) ? number : null;

    /// <summary>The shared framework a pack's FrameworkList.xml names, as its root's FrameworkName; null where it names none.</summary>
    private static string? NameOf(string list)
    {
        try
        {
            using XmlReader reader = XmlReader.Create(list);
            return reader.MoveToContent() == XmlNodeType.Element && reader.GetAttribute("FrameworkName") is { Length: > 0 } name ? name : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or XmlException)
        {
            return null;
        }
    }

    /// <summary>A shared framework folder's assemblies: its files with metadata, its native libraries passed over, each
    /// documented by the pack's files.</summary>
    private static MetadataReference[] AssembliesIn((string Shared, string Pack) folders)
    {
        PackDocumentation documentation = PackDocumentation.Of(folders.Pack);
        return [.. Directory.EnumerateFiles(folders.Shared, "*.dll").Where(IsAssembly).Order(StringComparer.Ordinal)
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p, documentation: documentation))];
    }

    /// <summary>Two folders compared as paths are.</summary>
    private sealed class FolderPairs : IEqualityComparer<(string Shared, string Pack)>
    {
        public bool Equals((string Shared, string Pack) x, (string Shared, string Pack) y) => PathNames.Same(x.Shared, y.Shared) && PathNames.Same(x.Pack, y.Pack);

        public int GetHashCode((string Shared, string Pack) folders) => HashCode.Combine(PathNames.Comparer.GetHashCode(folders.Shared), PathNames.Comparer.GetHashCode(folders.Pack));
    }

    private static bool IsAssembly(string path)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            using PEReader reader = new(stream);
            return reader.HasMetadata && System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(reader).IsAssembly;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            return false;
        }
    }
}
