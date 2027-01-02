using System.Xml;
using System.Xml.Linq;

namespace Passenger.Host;

/// <summary>A package packages.config lists: restored at that version alone, a tool of the build's where it says so.</summary>
public sealed record ClassicPackage(string Id, string Version, bool Development);

/// <summary>The packages.config NuGet kept beside a classic project.</summary>
public static class ClassicPackages
{
    public const string FileName = "packages.config";

    /// <summary>The files a project's packages may be listed in, the first there being the one: packages.NAME.config, then
    /// packages.config.</summary>
    public static IReadOnlyList<string> FilesOf(string project)
    {
        string folder = Path.GetDirectoryName(project)!;
        return [Path.Combine(folder, $"packages.{Path.GetFileNameWithoutExtension(project).Replace(' ', '_')}.config"), Path.Combine(folder, FileName)];
    }

    /// <summary>The packages a packages.config lists, in its order; null where it doesn't read as one.</summary>
    public static IReadOnlyList<ClassicPackage>? Read(string text)
    {
        try
        {
            List<ClassicPackage> packages = [];
            foreach (XElement package in XDocument.Parse(text).Root!.Elements().Where(e => e.Name.LocalName == "package"))
            {
                if ((string?)package.Attribute("id") is not { Length: > 0 } id || (string?)package.Attribute("version") is not { Length: > 0 } version)
                {
                    return null;
                }
                packages.Add(new ClassicPackage(id, version, string.Equals((string?)package.Attribute("developmentDependency"), "true", StringComparison.OrdinalIgnoreCase)));
            }
            return packages;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>The packages a project's list on disk holds; none where it has none, or one that doesn't read.</summary>
    internal static IReadOnlyList<ClassicPackage> Of(string project)
    {
        try
        {
            return FilesOf(project).FirstOrDefault(File.Exists) is { } list ? Read(File.ReadAllText(list)) ?? [] : [];
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
