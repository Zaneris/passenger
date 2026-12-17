using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;

namespace Passenger.Workspace;

/// <summary>An item written into a project's or a shared project's items file: its type, its file, where it shows in the
/// project (its Link) for a file from outside the project's folder, whether the project's wildcards take it once nothing
/// removes it, so a lone Remove naming it going is all it needs, and the file of its folder it depends on (its
/// DependentUpon), as Visual Studio writes a code-behind's.</summary>
public sealed record AddedItem([IdentifierOf(typeof(MSBuildNames))] [property: IdentifierOf(typeof(MSBuildNames))] string Type, string Path, string? Link = null,
    bool Wildcarded = false, string? DependentUpon = null);

/// <summary>What Add Existing Item asks of a project before it writes one: the item type the project gives a file of a kind
/// in its own folder, whether it takes files of a type there only by items naming them one by one, and whether it holds a
/// file already, as its evaluation tells and, where it has none, its own text.</summary>
public static class ExistingItems
{
    /// <summary>The item type the project's own files of a kind are, most of them (<c>Compile</c> for C#, <c>AvaloniaXaml</c>
    /// for Avalonia's markup), else the one a shared project's items file gives it (<see cref="SharedProjects.TypeOf"/>).</summary>
    public static string TypeOf(ProjectModel project, string file)
    {
        string kind = System.IO.Path.GetExtension(file);
        return Own(project).Where(i => i.Type != MSBuildNames.Folder && System.IO.Path.GetExtension(i.Path).Equals(kind, StringComparison.OrdinalIgnoreCase))
            .GroupBy(i => i.Type, StringComparer.OrdinalIgnoreCase).MaxBy(g => g.Count())?.Key ?? SharedProjects.TypeOf(file);
    }

    /// <summary>Whether a project takes a file of a type in its folder only by an item naming it: every file of that type its
    /// evaluation holds there is one its own text names, no wildcard's; with none held, whether its text uses no SDK, whose
    /// wildcards would take it.</summary>
    public static bool ListsOneByOne(ProjectModel project, string text, [IdentifierOf(typeof(MSBuildNames))] string type)
    {
        List<EvaluatedItem> held = [.. Own(project).Where(i => i.Type.Equals(type, StringComparison.OrdinalIgnoreCase))];
        if (held.Count == 0)
        {
            return !UsesSdk(text);
        }
        List<EvaluatedItem> named = [.. SharedProjects.ItemsIn(text, project.Path, _ => []).Where(i => i.Type.Equals(type, StringComparison.OrdinalIgnoreCase))];
        return held.All(h => named.Any(n => PathNames.Same(n.Path, h.Path)));
    }

    /// <summary>Whether a project holds a file already: an item its evaluation has, else, unevaluated, one its own text names
    /// or, where its text uses an SDK, any file in its folder.</summary>
    public static bool Holds(ProjectModel project, string text, string file) => project.Evaluated is not null
        ? project.HeldItems.Any(i => PathNames.Same(i.Path, file))
        : SharedProjects.ItemsIn(text, project.Path, _ => []).Any(i => PathNames.Same(i.Path, file)) || UsesSdk(text) && PathNames.IsUnder(file, project.Folder);

    /// <summary>The files a project holds in its own folder as its evaluation has them: no link, no package's.</summary>
    private static IEnumerable<EvaluatedItem> Own(ProjectModel project) =>
        project.HeldItems.Where(i => i.Link is null && !i.Packaged && PathNames.IsUnder(i.Path, project.Folder));

    /// <summary>Whether a project's text takes an SDK, by its Project's Sdk, an Sdk element or an Import naming one.</summary>
    private static bool UsesSdk(string text)
    {
        try
        {
            return XDocument.Parse(text).Root is { } root
                && (root.Attribute("Sdk") is not null || root.Elements().Any(e => e.Name.LocalName == "Sdk" || e.Name.LocalName == "Import" && e.Attribute("Sdk") is not null));
        }
        catch (XmlException)
        {
            return false;
        }
    }
}
