using System.Globalization;
using System.Text;
using Passenger.Core;

namespace Passenger.Xaml.Pages;

/// <summary>The code of a web site's pages as ASP.NET compiles it: a folder's pages in one assembly, each page's own code with the other half
/// of its class that ASP.NET writes, the fields of its controls.</summary>
public static class SitePages
{
    private static readonly string[] Kinds = [".aspx", ".ascx", ".master"];

    /// <summary>The directives by which a page is given another file's class.</summary>
    private static readonly string[] Naming = ["Register", "Reference", "MasterType", "PreviousPageType"];

    /// <summary>The attributes that name that file.</summary>
    private static readonly string[] Addresses = ["Src", "Page", "Control", "VirtualPath"];

    /// <summary>A page, and its code's file where it has one.</summary>
    private sealed record Page(string Path, string? Code, string Class, string? Fields, IReadOnlyList<string> Uses);

    /// <summary>Whether a file is a page that may have code of its own.</summary>
    public static bool IsPage(string path) => Kinds.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>A site's parts of its pages' code, after those of App_Code, which each is given.</summary>
    /// <param name="files">The site's files.</param>
    /// <param name="controls">What a page's tags name, by the page, its path and its configuration.</param>
    public static IReadOnlyList<SitePart> Parts(string site, IEnumerable<string> files, IReadOnlyList<SitePart> code, Func<PageFile, string, PageControls> controls, Func<string, string?> read)
    {
        List<Page> pages = [.. files.Where(IsPage).Select(f => Read(f, site, controls, read)).OfType<Page>()];
        Dictionary<string, string> folders = pages.ToDictionary(p => p.Path, p => System.IO.Path.GetDirectoryName(p.Path)!, PathNames.Comparer);
        // A folder reaches those whose pages its own are given; folders that reach one another are compiled as one.
        Dictionary<string, HashSet<string>> reached = folders.Values.Distinct(PathNames.Comparer).ToDictionary(f => f, _ => new HashSet<string>(PathNames.Comparer), PathNames.Comparer);
        foreach (Page page in pages)
        {
            reached[folders[page.Path]].UnionWith(page.Uses.Where(folders.ContainsKey).Select(u => folders[u]));
        }
        for (bool more = true; more;)
        {
            more = false;
            foreach (HashSet<string> each in reached.Values)
            {
                int before = each.Count;
                each.UnionWith(each.SelectMany(f => reached[f]).ToArray());
                more |= each.Count > before;
            }
        }
        Dictionary<string, string> joined = reached.Keys.ToDictionary(f => f, f => reached[f].Where(o => reached[o].Contains(f)).Append(f).Order(StringComparer.Ordinal).First(), PathNames.Comparer);
        List<SitePart> parts = [];
        // Those that reach fewest first, as a part is given only those before it.
        foreach (IGrouping<string, Page> group in pages.GroupBy(p => joined[folders[p.Path]], PathNames.Comparer).OrderBy(g => reached[g.Key].Select(f => joined[f]).Distinct(PathNames.Comparer).Count(f => !PathNames.Same(f, g.Key))).ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            List<List<Page>> apart = [];
            foreach (Page page in group)
            {
                // One class name in two files is two classes, in an assembly each.
                List<Page>? home = apart.FirstOrDefault(a => a.All(o => page.Code is null || o.Code is null || o.Class != page.Class || PathNames.Same(o.Code, page.Code)));
                if (home is null)
                {
                    apart.Add(home = []);
                }
                home.Add(page);
            }
            string[] given = [.. code.Select(c => c.Assembly), .. parts.Where(p => reached[group.Key].Any(f => PathNames.Same(joined[f], p.Folder)) && !PathNames.Same(p.Folder, group.Key)).Select(p => p.Assembly)];
            string name = "App_Web" + (PathNames.Same(group.Key, site) ? string.Empty : "_" + PathNames.Relative(group.Key, site)!.Replace('/', '_'));
            parts.AddRange(apart.Select((own, at) => new SitePart(group.Key, at == 0 ? name : string.Create(CultureInfo.InvariantCulture, $"{name}_{at + 1}"), own.Any(p => p.Code?.EndsWith(".vb", StringComparison.OrdinalIgnoreCase) == true),
                [.. own.Select(p => p.Code).OfType<string>().Distinct(PathNames.Comparer)], given)
            {
                Made = [.. own.Where(p => p.Fields is not null).DistinctBy(p => p.Class).Select(p => (p.Path, p.Fields!))],
                Unread = own.Any(p => p is { Code: not null, Fields: null }),
            }));
        }
        return parts;
    }

    private static Page? Read(string path, string site, Func<PageFile, string, PageControls> controls, Func<string, string?> read)
    {
        if (read(path) is not { } text || PageFile.Read(text) is not { Main: { } main } page)
        {
            return null;
        }
        string[] uses = [.. page.Directives.Where(d => Naming.Contains(d.Name, StringComparer.OrdinalIgnoreCase)).SelectMany(d => Addresses.Select(a => d[a])).OfType<string>()
            .Select(a => PageConfig.Mapped(a, Path.GetDirectoryName(path)!, site)).OfType<string>()];
        if (main["CodeFile"] is not { Length: > 0 } named || main["Inherits"]?.Split(',')[0].Trim() is not { Length: > 0 } type
            || PageConfig.Mapped(named, Path.GetDirectoryName(path)!, site) is not { } code || !File.Exists(code))
        {
            return new Page(path, null, string.Empty, null, uses);
        }
        bool basic = code.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        PageDesigner.Members? members = PageDesigner.MembersOf(page, controls(page, path), address => PageConfig.Mapped(address, Path.GetDirectoryName(path)!, site) is { } file && read(file) is { } other
            ? PageFile.Read(other).Main?["Inherits"] : null);
        return new Page(path, code, type, members is null ? null : Half(type, members, path.EndsWith(".aspx", StringComparison.OrdinalIgnoreCase), basic), uses);
    }

    /// <summary>The half of a page's class that ASP.NET writes, but for what only it calls.</summary>
    private static string Half(string type, PageDesigner.Members members, bool isPage, bool basic)
    {
        int dot = type.LastIndexOf('.');
        string space = dot < 0 ? string.Empty : type[..dot], name = type[(dot + 1)..];
        StringBuilder made = new();
        if (space.Length > 0)
        {
            made.Append(basic ? $"Namespace {space}\n" : $"namespace {space}\n{{\n");
        }
        made.Append(basic ? $"Partial Public Class {name}\n" : $"public partial class {name}\n{{\n");
        foreach (PageDesigner.Field field in members.Fields)
        {
            made.Append(basic ? $"Protected WithEvents {field.Name} As Global.{field.Type}\n" : $"protected global::{field.Type} {field.Name};\n");
        }
        foreach (PageDesigner.Field property in members.Properties)
        {
            made.Append(basic ? $"Public Shadows ReadOnly Property {property.Name}() As Global.{property.Type}\nGet\nReturn Nothing\nEnd Get\nEnd Property\n"
                : $"public new global::{property.Type} {property.Name} {{ get {{ return null; }} }}\n");
        }
        if (isPage)
        {
            made.Append(basic ? "Protected ReadOnly Property Profile() As Global.System.Web.Profile.DefaultProfile\nGet\nReturn Nothing\nEnd Get\nEnd Property\n"
                : "protected global::System.Web.Profile.DefaultProfile Profile { get { return null; } }\n");
        }
        made.Append(basic ? "End Class\n" : "}\n").Append(space.Length == 0 ? string.Empty : basic ? "End Namespace\n" : "}\n");
        return made.ToString();
    }
}
