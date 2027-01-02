using Passenger.Core;

namespace Passenger.Xaml.Pages;

/// <summary>Where a view stands in an ASP.NET MVC site, by its folders: the site's own, the area it is in ("" for none) and the controller its
/// folder is named after, null for a shared one. By the same folders its controller's file and other views are found.</summary>
public sealed record ViewPlace(string Site, string Area, string? Controller)
{
    private const string Views = "Views";
    private const string Shared = "Shared";
    private const string Areas = "Areas";
    private const string Controllers = "Controllers";
    private const string Suffix = "Controller.cs";

    /// <summary>The extensions a view may have, in the order MVC looks for them.</summary>
    private static readonly string[] Extensions = [RazorFiles.Page, ".vbhtml", ".aspx", ".ascx"];

    /// <summary>The place of a view's file; null for one under no Views folder.</summary>
    public static ViewPlace? Of(string view)
    {
        string? below = null;
        for (string? at = Path.GetDirectoryName(view); at is not null; below = Path.GetFileName(at), at = Path.GetDirectoryName(at))
        {
            if (Path.GetFileName(at).Equals(Views, StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(at) is { } over)
            {
                (string site, string area) = SiteOf(over);
                return new ViewPlace(site, area, below is null || below.Equals(Shared, StringComparison.OrdinalIgnoreCase) ? null : below);
            }
        }
        return null;
    }

    /// <summary>The site and the area of a folder that holds Views or Controllers.</summary>
    private static (string Site, string Area) SiteOf(string folder) =>
        Path.GetDirectoryName(folder) is { } above && Path.GetFileName(above).Equals(Areas, StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(above) is { } site ? (site, Path.GetFileName(folder)) : (folder, string.Empty);

    /// <summary>The folders a view of this place's controller is looked for in, nearest first: the controller's, the shared one, and the
    /// site's own after an area's.</summary>
    private IEnumerable<string> Folders()
    {
        foreach (string over in Area.Length > 0 ? (string[])[Path.Combine(Site, Areas, Area), Site] : [Site])
        {
            if (Controller is not null)
            {
                yield return Path.Combine(over, Views, Controller);
            }
            yield return Path.Combine(over, Views, Shared);
        }
    }

    /// <summary>The file a view's name leads to, by its address in the site or by the folders MVC looks in; null where none is there.</summary>
    public string? Find(string name)
    {
        if (name.StartsWith('~') || name.StartsWith('/'))
        {
            return PageConfig.Mapped(name, Site, Site) is { } mapped && File.Exists(mapped) ? mapped : null;
        }
        return name.Length == 0 || name.AsSpan().IndexOfAny("\0:") >= 0 ? null
            : Folders().SelectMany(f => Extensions.Select(e => Path.GetFullPath(Path.Combine(f, name + e))).Append(Path.GetFullPath(Path.Combine(f, name)))).FirstOrDefault(p => PathNames.IsUnder(p, Site) && File.Exists(p));
    }

    /// <summary>The names views of this place may be given by, each once; or their addresses in the site, by which a layout is.</summary>
    public IReadOnlyList<string> Offered(bool addresses)
    {
        List<string> found = [];
        foreach (string folder in Folders().Where(Directory.Exists))
        {
            foreach (string file in Directory.EnumerateFiles(folder).Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)))
            {
                found.Add(addresses ? "~/" + PathNames.Relative(file, Site) : Path.GetFileNameWithoutExtension(file));
            }
        }
        return [.. found.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The file of the controller whose action shows a view, and the action's name; null where no such file is there.</summary>
    public static (string File, string Action)? ActionOf(string view)
    {
        if (Of(view) is not { Controller: { } controller } place)
        {
            return null;
        }
        string file = Path.Combine(place.Area.Length > 0 ? Path.Combine(place.Site, Areas, place.Area) : place.Site, Controllers, controller + Suffix);
        return File.Exists(file) ? (file, Path.GetFileNameWithoutExtension(view)) : null;
    }

    /// <summary>The place of a controller's views, by the file that declares it: the nearest folder over it that holds Views; null for none.</summary>
    public static ViewPlace? OfController(string file, string controller, string area)
    {
        for (string? at = Path.GetDirectoryName(file); at is not null; at = Path.GetDirectoryName(at))
        {
            if (Directory.Exists(Path.Combine(at, Views)))
            {
                return new ViewPlace(SiteOf(at).Site, area, controller);
            }
        }
        return null;
    }

    /// <summary>The views named after an action in its controller's own folder, one for a kind of browser (Pay.Mobile.cshtml) among them.</summary>
    public IReadOnlyList<string> OwnOf(string action) => Folders().First() is var own && Controller is not null && Directory.Exists(own)
        ? [.. Directory.EnumerateFiles(own, action + ".*").Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase) && StemOf(Path.GetFileName(f)).Equals(action, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal)] : [];

    private static string StemOf(string name) => name.IndexOf('.', StringComparison.Ordinal) is > 0 and int dot ? name[..dot] : name;

    /// <summary>A view's name or address as it is once the view is named otherwise; null for one that isn't named so.</summary>
    public static string? Renamed(string value, string old, string name)
    {
        int last = value.LastIndexOf('/') + 1;
        return StemOf(value[last..]).Equals(old, StringComparison.OrdinalIgnoreCase) ? value[..last] + name + value[(last + old.Length)..] : null;
    }

    /// <summary>Whether a file is a controller's, by its name.</summary>
    public static bool IsController(string path) => path.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The view an action of a controller's file shows by its own name; null for a file that is no controller's, or where none is
    /// there.</summary>
    public static string? ViewOf(string controller, string action)
    {
        if (!IsController(controller))
        {
            return null;
        }
        for (string? at = Path.GetDirectoryName(controller); at is not null; at = Path.GetDirectoryName(at))
        {
            if (Path.GetFileName(at).Equals(Controllers, StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(at) is { } over)
            {
                (string site, string area) = SiteOf(over);
                return new ViewPlace(site, area, Path.GetFileName(controller)[..^Suffix.Length]).Find(action);
            }
        }
        return null;
    }
}
