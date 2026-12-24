using Passenger.Core;
using Passenger.Host;

namespace Passenger.Workspace;

/// <summary>What a classic project's conversion works from: its text, what its builds work from now
/// (<see cref="Now"/>, one for each of <see cref="ClassicProject.Builds"/>, then one with none named), what the SDK would give an
/// empty project in its place (<see cref="Bare"/>, in the same order), and its files on disk.</summary>
public sealed record ConversionInput(string Project, string Text, IReadOnlyList<ProjectMakes> Now, IReadOnlyList<ProjectMakes> Bare)
{
    /// <summary>The .NET Framework version it converts to, as its TargetFrameworkVersion writes one (4.7.2).</summary>
    public required string Framework { get; init; }

    /// <summary>A file's text; null for one that isn't there or is no text.</summary>
    public required Func<string, string?> Read { get; init; }

    public required Func<string, bool> Exists { get; init; }

    /// <summary>The properties to write besides, so that a build takes what Visual Studio's defaults gave it, each for every
    /// build or under a condition (<see cref="ClassicConversion.Differs"/>).</summary>
    public IReadOnlyList<(string Name, string Value, string? Condition)> Wanted { get; init; } = [];

    public string Folder => Path.GetDirectoryName(Project)!;

    /// <summary>The project's own packages.config, where it has one.</summary>
    public string PackagesFile => Path.Combine(Folder, ClassicPackages.FileName);
}

/// <summary>A conversion's text and what it changes and notes, or why the project is left whole.</summary>
public sealed record Converted(string? Text, IReadOnlyList<PlannedChange> Changes, IReadOnlyList<PlannedNote> Notes, bool TakesPackages)
{
    public (Words Why, int? Line)? Left { get; init; }

    public static Converted LeftWhole(Words why, int? line) => new(null, [], [], false) { Left = (why, line) };
}

/// <summary>A package packages.config lists: restored at that version alone, a tool of the build's where it says so.</summary>
public sealed record ClassicPackage(string Id, string Version, bool Development);

/// <summary>The packages.config NuGet kept beside a classic project.</summary>
public static class ClassicPackages
{
    public const string FileName = "packages.config";

    /// <summary>The packages a packages.config lists, in its order; null where it doesn't read as one.</summary>
    public static IReadOnlyList<ClassicPackage>? Read(string text)
    {
        try
        {
            XmlText xml = new(text);
            List<ClassicPackage> packages = [];
            foreach (System.Xml.Linq.XElement package in xml.Root.Elements().Where(e => e.Name.LocalName == "package"))
            {
                if ((string?)package.Attribute("id") is not { Length: > 0 } id || (string?)package.Attribute("version") is not { Length: > 0 } version)
                {
                    return null;
                }
                packages.Add(new ClassicPackage(id, version, string.Equals((string?)package.Attribute("developmentDependency"), "true", StringComparison.OrdinalIgnoreCase)));
            }
            return packages;
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }
}
