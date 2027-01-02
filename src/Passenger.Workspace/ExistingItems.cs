using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;

namespace Passenger.Workspace;

/// <summary>An item written into a project's or a shared project's items file: its type, its file, where it shows in the
/// project (its Link) for a file from outside the project's folder, whether the project's wildcards take it once nothing
/// removes it, so a lone Remove naming it going is all it needs, and the name of the file beside it that it goes with, where
/// it has one (a designer's code under its form); and whether the project's wildcards take the file as it is, so the item only
/// says more of it, by an Update.</summary>
public sealed record AddedItem([IdentifierOf(typeof(MSBuildNames))] [property: IdentifierOf(typeof(MSBuildNames))] string Type, string Path, string? Link = null,
    bool Wildcarded = false, string? DependentUpon = null, bool Updates = false);

/// <summary>What a file put in a project asks of it, one made there or Add Existing Item's: the item type the project gives
/// a file of a kind in its own folder, whether it takes files of a type there only by items naming them one by one, and
/// whether it holds a file already, as its evaluation tells and, where it has none, its own text.</summary>
public static class ExistingItems
{
    /// <summary>The item type the project's own files of a kind are, most of them (<c>Compile</c> for C#, <c>AvaloniaXaml</c>
    /// for Avalonia's markup), else the one a shared project's items file gives it (<see cref="SharedProjects.TypeOf"/>). A
    /// database project's SQL is what it is built from: it has one script to run before and one after, never another.</summary>
    public static string TypeOf(ProjectModel project, string file)
    {
        string kind = System.IO.Path.GetExtension(file);
        if (DatabaseProjects.Is(project.Path) && kind.ToLowerInvariant() is ".sql" or ".refactorlog")
        {
            return kind.Equals(".sql", StringComparison.OrdinalIgnoreCase) ? MSBuildNames.Build : MSBuildNames.RefactorLog;
        }
        return Own(project).Where(i => i.Type != MSBuildNames.Folder && System.IO.Path.GetExtension(i.Path).Equals(kind, StringComparison.OrdinalIgnoreCase))
            .GroupBy(i => i.Type, StringComparer.OrdinalIgnoreCase).MaxBy(g => g.Count())?.Key ?? SharedProjects.TypeOf(file);
    }

    /// <summary>Whether a project takes a file of a type in its folder only as its own text says, by an item naming it or a
    /// wildcard of its own: it uses no SDK, whose wildcards would take it, or turns them off for that type, or every file of
    /// the type its evaluation holds there is one its text takes. A database project's SDK has a wildcard for its SQL alone.</summary>
    public static bool ListsOneByOne(ProjectModel project, string text, [IdentifierOf(typeof(MSBuildNames))] string type)
    {
        if (DatabaseProjects.Is(project.Path))
        {
            return !UsesSdk(text) || type != MSBuildNames.Build || Off(CarriedProperties.EnableDefaultSqlItems);
        }
        if (!UsesSdk(text) || Off(CarriedProperties.EnableDefaultItems) || Off($"EnableDefault{type}Items"))
        {
            return true;
        }
        List<string> held = [.. Own(project).Where(OfType).Select(i => i.Path)];
        HashSet<string> taken = held.Count == 0 ? [] : new(SharedProjects.ItemsIn(text, project.Path, folder => held.Where(h => PathNames.IsUnder(h, folder))).Where(OfType).Select(i => i.Path), PathNames.Comparer);
        return held.Count > 0 && held.All(taken.Contains);

        bool OfType(EvaluatedItem item) => item.Type.Equals(type, StringComparison.OrdinalIgnoreCase);

        // As evaluated, else as its own text sets it, an evaluation kept from before not carrying it.
        bool Off(string property) => string.Equals(project.Property(property) ?? ProjectEdits.PropertyIn(text, property), "false", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The items files made in a project's folder need to be in it, each of its kind's type and under the file it
    /// goes with (<paramref name="parents"/>, by its path): none for one its text or its SDK's wildcards take.</summary>
    public static IReadOnlyList<AddedItem> Needed(ProjectModel project, string text, IReadOnlyCollection<string> files, IReadOnlyDictionary<string, string> parents)
    {
        Dictionary<string, bool> lists = new(StringComparer.OrdinalIgnoreCase);
        List<AddedItem> needed = [];
        foreach (string file in files)
        {
            string type = TypeOf(project, file);
            if (!lists.TryGetValue(type, out bool listed))
            {
                lists[type] = listed = ListsOneByOne(project, text, type);
            }
            if (listed && !SharedProjects.Takes(text, project.Path, file, type))
            {
                needed.Add(new AddedItem(type, file, DependentUpon: parents.TryGetValue(file, out string? parent) ? System.IO.Path.GetFileName(parent) : null));
            }
        }
        return needed;
    }

    /// <summary>The items that put files a template makes under it (<paramref name="parent"/>) in a project whose wildcards take them:
    /// an Update each, unless the project's text has one.</summary>
    public static IReadOnlyList<AddedItem> Under(ProjectModel project, string text, IEnumerable<string> files, string parent) =>
        [.. files.Select(f => (File: f, Type: TypeOf(project, f))).Where(f => !ListsOneByOne(project, text, f.Type) && !SharedProjects.Updates(text, project.Path, f.File))
            .Select(f => new AddedItem(f.Type, f.File, DependentUpon: System.IO.Path.GetFileName(parent), Updates: true))];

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
