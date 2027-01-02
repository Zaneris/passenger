using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>How an ASP.NET app on .NET Framework is served, as its project's web settings say it (a web application project's,
/// in its file and its .user file), or its solution's for a web site of no project file: its address and what IIS Express is
/// told of it. Read as text, as no evaluation carries what lies in ProjectExtensions.</summary>
public sealed record WebServing
{
    /// <summary>The kind ProjectTypeGuids names a web application project by.</summary>
    public const string ApplicationKind = "{349C5851-65DF-11DA-9384-00065B846F21}";

    /// <summary>The kind a solution lists a web site of no project file by.</summary>
    public const string SiteKind = "{E24C65DC-7377-472B-9ABA-BC803B73C61A}";

    /// <summary>The port it is served on over HTTP; null where its settings name none.</summary>
    public int? Port { get; init; }

    /// <summary>The port it is served on over HTTPS; null for none.</summary>
    public int? SecurePort { get; init; }

    /// <summary>The path its address begins with, "/" for a whole site ("/Shop").</summary>
    public string Path { get; init; } = "/";

    /// <summary>Whether its own address is the HTTPS one.</summary>
    public bool Secure { get; init; }

    /// <summary>The bits it asks IIS Express to have, 32 or 64; null where it doesn't say.</summary>
    public int? Bits { get; init; }

    /// <summary>Whether it runs in the classic pipeline.</summary>
    public bool Classic { get; init; }

    /// <summary>Whether Windows accounts sign in to it, and whether anyone may come without signing in; null where it doesn't say.</summary>
    public bool? WindowsAccounts { get; init; }

    /// <inheritdoc cref="WindowsAccounts"/>
    public bool? Anonymous { get; init; }

    /// <summary>Whether a start opens the browser, and the page it opens: one of the app's, or a whole address.</summary>
    public bool Opens { get; init; } = true;

    /// <inheritdoc cref="Opens"/>
    public string Page { get; init; } = string.Empty;

    private static readonly FileMemo<XDocument> Files = new();

    /// <summary>What a web application project's settings say, its .user file's over its own. A project for x86 alone has 32
    /// bits, whatever they say; one of services with no page or start of its own opens the first service.</summary>
    public static WebServing OfProject(ProjectModel project)
    {
        WebServing said = Of(Files.Read(project.Path, Parsed), Files.Read(project.Path + ".user", Parsed));
        return said with
        {
            Bits = project.Property(MSBuildNames.PlatformTarget) is { } platform && Is(platform, "x86") ? 32 : said.Bits,
            Page = said.Page.Length > 0 ? said.Page : ServiceAlone(project),
        };
    }

    /// <summary>The service at the top of a project that has no page there and no Global.asax to route by, as a service
    /// project's address by itself answers that it may not be listed; empty for any other.</summary>
    private static string ServiceAlone(ProjectModel project)
    {
        List<string> top = [.. (project.Evaluated?.Items ?? []).Where(item => PathNames.Same(System.IO.Path.GetDirectoryName(item.Path) ?? string.Empty, project.Folder))
            .Select(item => System.IO.Path.GetFileName(item.Path))];
        bool Ends(string file, params ReadOnlySpan<string> extensions) => PathNames.HasExtension(file, extensions.ToArray());
        return top.Any(file => Ends(file, ".aspx", ".htm", ".html", ".asax", RazorFiles.Page, ".vbhtml")) ? string.Empty
            : top.Where(file => Ends(file, ".svc", ".asmx")).Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault() ?? string.Empty;
    }

    /// <summary>The settings two such files' texts give.</summary>
    public static WebServing Of(XDocument? project, XDocument? user)
    {
        string? Said(string name) => Value(user, name) ?? Value(project, name);
        Uri? address = Uri.TryCreate(Said("IISUrl"), UriKind.Absolute, out Uri? given) && given.Scheme is "http" or "https" ? given : null;
        bool secure = address is { Scheme: "https" };
        // An address of Windows' own IIS (http://localhost/Shop) names no port of its own to be served on elsewhere.
        int? named = address is { IsDefaultPort: false } ? address.Port : null;
        string action = Said("StartAction") ?? string.Empty;
        string page = action switch
        {
            "SpecificPage" => Said("StartPageUrl") ?? string.Empty,
            "URL" => Said("StartExternalURL") ?? string.Empty,
            _ => string.Empty,
        };
        return new WebServing
        {
            Port = (secure ? null : named) ?? Number(Said("DevelopmentServerPort")),
            SecurePort = secure && named is { } port ? port : Number(Said("IISExpressSSLPort")),
            Secure = secure,
            Path = address is null ? Rooted(Said("DevelopmentServerVPath")) : Rooted(Uri.UnescapeDataString(address.AbsolutePath)),
            Bits = Said("Use64BitIISExpress") is { } wide ? Is(wide, "true") ? 64 : 32 : null,
            Classic = Said("IISExpressUseClassicPipelineMode") is { } classic && Is(classic, "true"),
            WindowsAccounts = Enabled(Said("IISExpressWindowsAuthentication")),
            Anonymous = Enabled(Said("IISExpressAnonymousAuthentication")),
            Opens = action != "NoStartPage",
            Page = page,
        };
    }

    /// <summary>The address it is served at on a port, with its path; its pages lie below.</summary>
    public static Uri Address(bool secure, int port, string path) =>
        new(string.Create(CultureInfo.InvariantCulture, $"{(secure ? "https" : "http")}://localhost:{port}{(path == "/" ? string.Empty : path)}/"));

    private static XDocument? Parsed(string path)
    {
        try
        {
            return XDocument.Parse(File.ReadAllText(path));
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>The last value a file gives a property by its local name, conditions unread; null for none, or an empty one.</summary>
    private static string? Value(XDocument? file, string name) =>
        file?.Descendants().LastOrDefault(e => e.Name.LocalName == name && !e.HasElements)?.Value.Trim() is { Length: > 0 } value ? value : null;

    private static bool Is(string value, string expected) => value.Equals(expected, StringComparison.OrdinalIgnoreCase);

    private static bool? Enabled(string? value) => value is null ? null : Is(value, "enabled");

    internal static int? Number(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int port) && port is > 0 and < 65536 ? port : null;

    /// <summary>A path as an address begins with it: a slash before, none after.</summary>
    internal static string Rooted(string? path) => "/" + (path ?? string.Empty).Trim('/');
}

/// <summary>A web site of no project file: a folder of pages ASP.NET compiles as they are asked for, as a solution lists it by
/// its folder or its address, or as the open folder is one (<see cref="In"/>).</summary>
public sealed record WebSite(string Name, string Folder, WebServing Serving) : SolutionEntry(Name)
{
    /// <summary>The projects of the solution it is given the assemblies of, by the paths of their files.</summary>
    public string[] References { get; init; } = [];

    /// <summary>One site is another where all it says is alike.</summary>
    public bool Equals(WebSite? other) => other is not null && (Name, Folder, Serving) == (other.Name, other.Folder, other.Serving) && References.SequenceEqual(other.References, PathNames.Comparer);

    public override int GetHashCode() => HashCode.Combine(Name, Folder, Serving);

    private const string ConfigurationFile = "Web.config";

    /// <summary>What each of a solution's lines calls the folder of a site listed by its address, the nearest first.</summary>
    private static readonly IReadOnlyList<string> FolderKeys = ["SlnRelativePath", "Debug.AspNetCompiler.PhysicalPath"];

    private const string PortKey = "VWDPort";

    private static readonly FileMemo<string> Frameworks = new();

    /// <summary>What a solution lists by a project line of a site's kind and that line's section, its folder from the solution's:
    /// the site, or a project that is elsewhere for one on another computer that was not looked for (<see cref="NamedPaths"/>),
    /// as nothing reads that; null for one naming no folder.</summary>
    internal static SolutionEntry? Of(SlnProject project, IReadOnlyList<string> lines, string solution, IReadOnlyList<SlnProject> all)
    {
        string root = System.IO.Path.GetDirectoryName(solution)!;
        Dictionary<string, string> said = new(StringComparer.OrdinalIgnoreCase);
        for (int i = project.Start + 1; i < project.End; i++)
        {
            if (lines[i].IndexOf(" = \"", StringComparison.Ordinal) is > 0 and int at)
            {
                said[lines[i][..at].Trim()] = lines[i][(at + 4)..].TrimEnd().TrimEnd('"');
            }
        }
        Uri? address = Uri.TryCreate(project.Path, UriKind.Absolute, out Uri? given) && given.Scheme is "http" or "https" ? given : null;
        string? folder = address is null ? project.Path : FolderKeys.Select(key => said.GetValueOrDefault(key)).FirstOrDefault(f => f is { Length: > 0 });
        if (folder is not { Length: > 0 })
        {
            return null;
        }
        string named = System.IO.Path.Combine(root, folder.Replace('\\', '/')), site = System.IO.Path.TrimEndingDirectorySeparator(NamedPaths.Canonical(named, solution));
        if (NamedPaths.IsElsewhere(named, solution))
        {
            return new ProjectModel(site, project.Name, null, [], [], [], false) { IsElsewhere = true };
        }
        bool secure = address is { Scheme: "https" };
        int? port = address is { IsDefaultPort: false } ? address.Port : null;
        return new WebSite(project.Name, site, new WebServing
        {
            Port = (secure ? null : port) ?? WebServing.Number(said.GetValueOrDefault(PortKey)),
            SecurePort = secure ? port : null,
            Secure = secure,
            Path = address is null ? "/" : WebServing.Rooted(Uri.UnescapeDataString(address.AbsolutePath)),
        })
        {
            // "{id}|Lib.dll;{id}|Other.dll;"
            References = [.. (said.GetValueOrDefault("ProjectReferences") ?? string.Empty).Split(';').Select(r => r.Split('|')[0].Trim()).Where(static id => id.Length > 0)
                .Select(id => all.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase))).OfType<SlnProject>().Select(p => NamedPaths.Canonical(System.IO.Path.Combine(root, p.Path.Replace('\\', '/')), solution))],
        };
    }

    /// <summary>The site a folder of no project or solution is, by the ASP.NET settings its Web.config holds; null for none.
    /// It reads the disk.</summary>
    public static WebSite? In(string folder) => FrameworkIn(folder) is null ? null : new WebSite(System.IO.Path.GetFileName(folder), folder, new WebServing());

    /// <summary>The .NET Framework a site's Web.config compiles its pages for ("net48"), 4.0's where it names none; null for a
    /// folder whose Web.config holds no ASP.NET settings, or that has none.</summary>
    public static string? FrameworkIn(string folder) => Frameworks.Read(System.IO.Path.Combine(folder, ConfigurationFile), path =>
    {
        try
        {
            return XDocument.Parse(File.ReadAllText(path)).Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "system.web") is { } web
                ? "net" + (web.Element("compilation")?.Attribute("targetFramework")?.Value ?? "4.0").Replace(".", string.Empty, StringComparison.Ordinal) : null;
        }
        catch (XmlException)
        {
            return null;
        }
    });
}
