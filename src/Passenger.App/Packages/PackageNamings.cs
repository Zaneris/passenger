using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;
using Passenger.Text;

namespace Passenger.App.Packages;

/// <summary>A file that names a package a Directory.Packages.props gives the version of, or that may, as it can't be read
/// (<paramref name="Unread"/>).</summary>
public sealed record PackageNaming(string File, bool Unread);

/// <summary>What still names packages below a Directory.Packages.props, whether the open solution has it or not, by the
/// files' text: each project, what it may import and each file-based program there, a Directory.Build.props above, and what
/// these import from elsewhere. A PackageReference or GlobalPackageReference of any condition counts, one that names a
/// property or an item by what those are set to; a folder with a Directory.Packages.props of its own that imports none is
/// passed over. A name too many keeps a version nothing uses, one too few breaks a project's restore.</summary>
internal sealed partial class PackageNamings
{
    /// <summary>Where MSBuild's own files and packages' are, which name no package of the folder's.</summary>
    private static readonly string[] Tools = ["$(MSBuildToolsPath", "$(MSBuildExtensionsPath", "$(MSBuildBinPath", "$(MSBuildSDKsPath", "$(VSToolsPath", "$(NuGetPackageRoot"];

    /// <summary>The MSBuild files projects take in.</summary>
    private static readonly string[] Shared = [".props", ".targets", ".projitems"];

    private readonly HashSet<string> ids;
    private readonly HashSet<string> evaluated;
    private readonly HashSet<string> read = new(PathNames.Comparer);
    private readonly HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> waiting = new();
    private readonly Dictionary<string, PackageNaming> found = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Where a property's value or another item names a package, which a reference naming that property or item takes.</summary>
    private readonly Dictionary<string, string> held = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string File, string Import)> unfollowed = [];
    private bool indirect;

    private PackageNamings(IEnumerable<string> ids, IEnumerable<string> evaluated)
    {
        this.ids = new(ids, StringComparer.OrdinalIgnoreCase);
        this.evaluated = new(evaluated, PathNames.Comparer);
    }

    /// <summary>By package, a file that names it below any of the Directory.Packages.props files <paramref name="props"/>, or
    /// one that can't be read; none for a package nothing names. The imports of the projects <paramref name="evaluated"/> need
    /// no following; <paramref name="but"/>, whose own references are going, is passed over. It reads the disk.</summary>
    public static IReadOnlyDictionary<string, PackageNaming> Of(IEnumerable<string> props, IEnumerable<string> ids, IEnumerable<string> evaluated, string? but = null)
    {
        PackageNamings asked = new(ids, evaluated);
        if (but is not null)
        {
            asked.read.Add(but);
        }
        foreach (string folder in props.Select(p => Path.GetDirectoryName(p)!).Distinct(PathNames.Comparer))
        {
            foreach (string file in PathNames.FilesUnder(folder, sub => Enters(sub) && !KeepsItsOwn(sub)).SelectMany(f => f.Files).Where(MayName))
            {
                asked.Read(file);
            }
            foreach (string file in FoldersUp.From(folder).SelectMany(above => (string[])[Path.Combine(above, "Directory.Build.props"), Path.Combine(above, "Directory.Build.targets")]).Where(File.Exists))
            {
                asked.Read(file);
            }
        }
        while (asked.waiting.TryDequeue(out string? import))
        {
            asked.Read(import);
        }
        return asked.Found();
    }

    /// <summary>Whether the look goes into a folder: a hidden one too, but for Git's and those a build or a package manager fills.</summary>
    private static bool Enters(string folder) => !ProjectFolders.Passed.Is(folder) && !Path.GetFileName(folder.AsSpan()).Equals(".git", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a folder's projects take their versions from a Directory.Packages.props of its own alone.</summary>
    private static bool KeepsItsOwn(string folder)
    {
        try
        {
            return File.Exists(Path.Combine(folder, "Directory.Packages.props")) && FileText.Load(Path.Combine(folder, "Directory.Packages.props")) is { } own
                && !own.Text.Contains("<Import", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool MayName(string file) => ProgramFiles.IsProgram(file)
        || file.EndsWith("proj", StringComparison.OrdinalIgnoreCase) || Shared.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);

    private void Read(string file)
    {
        if (!read.Add(file))
        {
            return;
        }
        if (ProgramFiles.IsProgram(file))
        {
            foreach (string named in ProgramFiles.Head(file).Select(ProgramFiles.Parse).OfType<(string Kind, string Value)>().Where(d => d.Kind == "package").Select(d => d.Value.Split('@')[0]))
            {
                Name(named, file);
            }
            return;
        }
        names.Add(Path.GetFileName(file));
        string? text;
        try
        {
            text = FileText.Load(file)?.Text;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            text = null;
        }
        if (text is null)
        {
            Unread(file);
            return;
        }
        try
        {
            foreach (XElement element in XDocument.Parse(text).Descendants())
            {
                Read(file, element);
            }
        }
        catch (XmlException)
        {
            // Text that is no XML names what it holds anywhere.
            foreach (string id in ids.Where(id => text.Contains(id, StringComparison.OrdinalIgnoreCase)))
            {
                Name(id, file);
            }
        }
    }

    private void Read(string file, XElement element)
    {
        string kind = element.Name.LocalName;
        if (kind is MSBuildNames.PackageReference or MSBuildNames.GlobalPackageReference)
        {
            foreach (string written in Written(element))
            {
                indirect |= written.Contains("$(", StringComparison.Ordinal) || written.Contains("@(", StringComparison.Ordinal);
                Name(written, file);
            }
        }
        else if (kind == "Import")
        {
            Follow(file, (string?)element.Attribute("Project") ?? string.Empty, element.Attribute("Sdk") is not null);
        }
        else if (kind != MSBuildNames.PackageVersion && element.Parent is { } parent)
        {
            foreach (string value in parent.Name.LocalName == "PropertyGroup" ? Each(element.Value) : Written(element))
            {
                if (ids.Contains(value))
                {
                    held.TryAdd(value, file);
                }
            }
        }
    }

    private static IEnumerable<string> Written(XElement element) => Each((string?)element.Attribute("Include")).Concat(Each((string?)element.Attribute("Update")));

    private static IEnumerable<string> Each(string? value) => (value ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private void Name(string id, string file)
    {
        if (ids.Contains(id) && (!found.TryGetValue(id, out PackageNaming? by) || by.Unread))
        {
            found[id] = new PackageNaming(file, Unread: false);
        }
    }

    private void Unread(string file)
    {
        foreach (string id in ids)
        {
            found.TryAdd(id, new PackageNaming(file, Unread: true));
        }
    }

    /// <summary>What a file imports read too: a path written out, or beside the file, or one its name finds above it; what no
    /// name finds is told apart once everything is read.</summary>
    private void Follow(string file, string import, bool sdk)
    {
        if (sdk || import.Length == 0 || Tools.Any(tool => import.StartsWith(tool, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }
        string folder = Path.GetDirectoryName(file)!;
        string path = import.Replace("$(MSBuildThisFileDirectory)", folder + "/", StringComparison.OrdinalIgnoreCase)
            .Replace("$(MSBuildProjectDirectory)", folder, StringComparison.OrdinalIgnoreCase).Replace('\\', '/');
        if (!path.Contains("$(", StringComparison.Ordinal) && !path.Contains('*', StringComparison.Ordinal))
        {
            string whole = PathNames.Canonical(Path.GetFullPath(path, folder));
            if (FoundPaths.Askable(whole) && File.Exists(whole))
            {
                waiting.Enqueue(whole);
            }
            return;
        }
        Match named = FileNamed.Match(path);
        if (named.Success && FoldersUp.From(folder).Select(at => FoldersUp.Found(at, named.Value)).FirstOrDefault(at => at is not null) is { } above)
        {
            waiting.Enqueue(PathNames.Canonical(above));
        }
        else if (!evaluated.Contains(file) && !path.Contains("FileAbove(", StringComparison.OrdinalIgnoreCase))
        {
            unfollowed.Add((file, named.Value));
        }
    }

    private Dictionary<string, PackageNaming> Found()
    {
        if (indirect)
        {
            foreach ((string id, string file) in held)
            {
                Name(id, file);
            }
        }
        foreach ((string file, _) in unfollowed.Where(u => !names.Contains(u.Import)))
        {
            Unread(file);
        }
        return found;
    }

    /// <summary>The name of the MSBuild file a path with properties in it ends in, or a function is given.</summary>
    [GeneratedRegex(@"[\w.-]+\.(props|targets|proj|projitems)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FileNamed { get; }
}
