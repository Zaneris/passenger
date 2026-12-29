using System.Xml;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.Xaml.Pages;

/// <summary>What a tag's prefix stands for: the controls of a namespace, in an assembly where one is named, or one user control by
/// the name its tag has and its .ascx file, as a path; and what says so, a page's directive or a Web.config, null for .NET
/// Framework's own.</summary>
public sealed record PagePrefix(string Prefix, string? Namespace, string? Assembly, string? TagName, string? Source, string? SaidBy)
{
    /// <summary>The assembly's name alone, its version and key left out; null for none named.</summary>
    public string? AssemblyName => Assembly?.Split(',')[0].Trim() is { Length: > 0 } name ? name : null;
}

/// <summary>What the Web.config files over a page say of it: the language of code whose directive names none, the prefixes every
/// page may use, and whether each could be read.</summary>
public sealed record PageConfig(string? DefaultLanguage, IReadOnlyList<PagePrefix> Prefixes, bool Whole)
{
    /// <summary>The namespaces its pages' code uses without naming them.</summary>
    public IReadOnlyList<string> Namespaces { get; init; } = [];

    /// <summary>The version of .NET Framework its pages are compiled for (4.7.2); null where it names none.</summary>
    public string? TargetFramework { get; init; }

    public const string FileName = "Web.config";

    /// <summary>Whether a folder is a site's: one with its configuration, its name in any case.</summary>
    public static bool IsSite(string folder) => ConfigIn(folder) is not null;

    /// <summary>The folder of the site a page of no project is in: the farthest above it that has a configuration, within the folder
    /// open; null where none has.</summary>
    public static string? SiteOf(string path, string? within)
    {
        string? site = null;
        for (string? at = Path.GetDirectoryName(path); at is not null && within is not null && (PathNames.Same(at, within) || PathNames.IsUnder(at, within)); at = Path.GetDirectoryName(at))
        {
            site = IsSite(at) ? at : site;
        }
        return site;
    }

    /// <summary>A folder's Web.config as the disk names it; null for none.</summary>
    public static string? ConfigIn(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder).FirstOrDefault(f => Path.GetFileName(f).Equals(FileName, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private const string AspPrefix = "asp";
    private const string SystemWeb = "System.Web";
    private const string Extensions = "System.Web.Extensions";

    /// <summary>What .NET Framework's own configuration gives every page.</summary>
    private static readonly PagePrefix[] Framework =
    [
        new(AspPrefix, "System.Web.UI.WebControls", SystemWeb, null, null, null), new(AspPrefix, "System.Web.UI.WebControls.WebParts", SystemWeb, null, null, null),
        new(AspPrefix, "System.Web.UI", Extensions, null, null, null), new(AspPrefix, "System.Web.UI.WebControls", Extensions, null, null, null),
        new(AspPrefix, "System.Web.UI.WebControls.Expressions", Extensions, null, null, null), new(AspPrefix, "System.Web.DynamicData", "System.Web.DynamicData", null, null, null),
        new(AspPrefix, "System.Web.UI.WebControls", "System.Web.Entity", null, null, null),
    ];

    /// <summary>Whether a page's code is Visual Basic's, as its own directive or a script of it says, else as the configuration does.</summary>
    public bool IsVisualBasic(PageFile page) => IsBasic(page.Main?["Language"] ?? DefaultLanguage);

    public static bool IsBasic(string? language) => language is not null && (language.Trim().Equals("vb", StringComparison.OrdinalIgnoreCase)
        || language.Trim().Equals("vbs", StringComparison.OrdinalIgnoreCase) || language.Trim().Equals("visualbasic", StringComparison.OrdinalIgnoreCase));

    /// <summary>The configuration of a page: each Web.config from <paramref name="root"/>, its application's folder, down to the
    /// page's own, a nearer one's language over a farther one's; read by <paramref name="read"/>, null for a file not there.</summary>
    public static PageConfig Of(string page, string root, Func<string, string?> read)
    {
        List<PagePrefix> prefixes = [.. Framework];
        List<string> namespaces = [];
        string? language = null;
        bool whole = true;
        List<string> folders = [];
        for (string? folder = Path.GetDirectoryName(page); folder is not null && (PathNames.Same(folder, root) || PathNames.IsUnder(folder, root)); folder = Path.GetDirectoryName(folder))
        {
            folders.Insert(0, folder);
        }
        foreach (string folder in folders)
        {
            if (ConfigIn(folder) is not { } path)
            {
                continue;
            }
            if (read(path) is not { } text || Read(text, folder, root) is not { } config)
            {
                whole = false;
                continue;
            }
            language = config.DefaultLanguage ?? language;
            prefixes.AddRange(config.Prefixes);
            namespaces.AddRange(config.Namespaces);
            whole &= config.Whole;
        }
        return new PageConfig(language, prefixes, whole) { Namespaces = namespaces };
    }

    /// <summary>What one Web.config of a folder says; null for one that is no XML, as it is typed.</summary>
    public static PageConfig? Read(string text, string folder, string root)
    {
        XDocument config;
        try
        {
            config = XDocument.Parse(text);
        }
        catch (XmlException)
        {
            return null;
        }
        List<PagePrefix> prefixes = [];
        bool whole = !Named(config, "pages").Any(p => p.Attribute("configSource") is not null);
        foreach (XElement controls in Named(config, "controls").Where(c => c.Parent?.Name.LocalName == "pages"))
        {
            whole &= controls.Attribute("configSource") is null;
            foreach (XElement element in controls.Elements().Where(e => e.Name.LocalName == "add"))
            {
                // A location's own prefixes are its pages' alone: taken for every page, as a page is told no wrong by one too many.
                if (Said(element, "tagPrefix") is { } prefix)
                {
                    prefixes.Add(new PagePrefix(prefix, Said(element, "namespace"), Said(element, "assembly"), Said(element, "tagName"), Mapped(Said(element, "src"), folder, root), Path.Combine(folder, FileName)));
                }
            }
        }
        return new PageConfig(Named(config, "compilation").Select(c => Said(c, "defaultLanguage")).LastOrDefault(l => l is not null), prefixes, whole)
        {
            Namespaces = [.. Named(config, "namespaces").Where(n => n.Parent?.Name.LocalName == "pages").SelectMany(n => n.Elements()).Where(e => e.Name.LocalName == "add").Select(e => Said(e, "namespace")).OfType<string>()],
            TargetFramework = Named(config, "compilation").Concat(Named(config, "httpRuntime")).Select(c => Said(c, "targetFramework")).FirstOrDefault(f => f is not null),
        };
    }

    /// <summary>Every prefix a page may use: the configuration's and its own Register directives'.</summary>
    public IReadOnlyList<PagePrefix> With(PageFile page, string path, string root) =>
        [.. Prefixes, .. page.Directives.Where(d => d.Name.Equals("Register", StringComparison.OrdinalIgnoreCase) && d["TagPrefix"] is { Length: > 0 })
            .Select(d => new PagePrefix(d["TagPrefix"]!, d["Namespace"], d["Assembly"], d["TagName"], Mapped(d["Src"], Path.GetDirectoryName(path)!, root), path))];

    /// <summary>The file a page's address names: from the application's folder after a "~/" or "/", else from the folder of what
    /// names it; null for none, or one of no path.</summary>
    public static string? Mapped(string? address, string from, string root)
    {
        if (address is not { Length: > 0 } || address.Contains("://", StringComparison.Ordinal) || address.Contains('\0'))
        {
            return null;
        }
        string relative = address.Replace('\\', '/');
        bool rooted = relative.StartsWith("~/", StringComparison.Ordinal) || relative.StartsWith('/');
        string full = Path.GetFullPath(Path.Combine(rooted ? root : from, relative.TrimStart('~').TrimStart('/')));
        return FoundPaths.Askable(full) ? full : null;
    }

    private static IEnumerable<XElement> Named(XDocument config, string name) => config.Descendants().Where(e => e.Name.LocalName == name);

    private static string? Said(XElement element, string attribute) => element.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(attribute, StringComparison.OrdinalIgnoreCase))?.Value is { Length: > 0 } value ? value : null;
}
