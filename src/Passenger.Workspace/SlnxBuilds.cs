using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>A project of a .slnx that MSBuild leaves out as it builds the solution, and where the solution lists it.</summary>
public sealed record PassedOver(string Project, TextPosition At);

/// <summary>Which projects a .slnx has to say are built. MSBuild builds those of .NET's languages and C++ by themselves; one of any
/// other kind it knows it passes over without a word, unless its entry, or the solution for its kind, has a Build. Of those, the kinds
/// here are the ones a .NET SDK builds: a shared project has nothing to build, a Compose project needs its engine.</summary>
public static class SlnxBuilds
{
    /// <summary>What an entry says to have its project built.</summary>
    public const string Said = "<Build />";

    /// <summary>The kinds to say it of, a database's, JavaScript's and an installer's, each with the type MSBuild takes it for.</summary>
    private static readonly (string Extension, Guid Type)[] Kinds =
    [
        (DatabaseProjects.Extension, new("00d1a9c2-b5f0-4af3-8072-f6c62b433612")),
        (".esproj", new("54a90642-561a-4bb1-a94e-469adee60c69")),
        (".wixproj", new("930c7802-8a8c-48f9-8165-68863bccd9dd")),
    ];

    /// <summary>Whether a project is built with a .slnx only where that says so.</summary>
    public static bool HasToBeSaid(string project) => Kinds.Any(k => PathNames.HasExtension(project, [k.Extension]));

    /// <summary>The entries of a .slnx, read with its lines, whose projects its build leaves out with nothing said of it: one that
    /// says when it is built, or takes another type, is as somebody chose.</summary>
    internal static IEnumerable<(string Path, TextPosition At)> PassedOver(XElement solution)
    {
        XElement[] rules = [.. solution.Elements().Where(e => e.Name.LocalName == "Configurations").Elements().Where(e => e.Name.LocalName == "ProjectType" && SaysBuild(e))];
        foreach (XElement entry in solution.Descendants().Where(e => e.Name.LocalName == "Project" && !SaysBuild(e)))
        {
            if (entry.Attribute("Path")?.Value is { } path && Kinds.FirstOrDefault(k => PathNames.HasExtension(path, [k.Extension])) is { Extension: { } extension } kind
                && (entry.Attribute("Type")?.Value is not { } type || Guid.TryParse(type, out Guid named) && named == kind.Type)
                && !rules.Any(r => r.Attribute("Extension")?.Value is not { } of || of.Equals(extension, StringComparison.OrdinalIgnoreCase)))
            {
                IXmlLineInfo at = entry;
                yield return (path, new TextPosition(Math.Max(at.LineNumber - 1, 0), Math.Max(at.LinePosition - 2, 0)));
            }
        }
    }

    /// <summary>Whether an entry, or a rule for a kind, says anything of when its projects are built.</summary>
    internal static bool SaysBuild(XElement element) => element.Elements().Any(e => e.Name.LocalName == "Build");
}
