using System.Xml;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Xaml.Projects;

namespace Passenger.Xaml.Pages;

/// <summary>One of the assemblies ASP.NET compiles a web site of no project file into: its folder, its files and those before it that it
/// is given.</summary>
public sealed record SitePart(string Folder, string Assembly, bool IsBasic, IReadOnlyList<string> Files, IReadOnlyList<string> Uses)
{
    /// <summary>The code ASP.NET writes for it, by the page each is of.</summary>
    public IReadOnlyList<(string Page, string Text)> Made { get; init; } = [];

    /// <summary>Whether some of the code it is compiled with isn't known, so a name not found may be there all the same.</summary>
    public bool Unread { get; init; }
}

/// <summary>What ASP.NET compiles the code of a web site of no project file into, and with what, by its Web.config: App_Code, each folder of
/// it the configuration names first and by itself. One project of the whole site would call right what ASP.NET refuses (App_Code
/// naming a page's class) and wrong what it takes (a class of one name in two folders).</summary>
public sealed record SiteParts(string Framework, IReadOnlyList<string> Arguments, IReadOnlyList<string> BasicArguments, IReadOnlyList<SitePart> Parts)
{
    private const string AppCode = "App_Code";
    private const string CSharp = ".cs";
    private const string VisualBasic = ".vb";

    /// <summary>The assemblies .NET Framework's own configuration compiles every site with.</summary>
    private static readonly HashSet<string> Given = new(StringComparer.OrdinalIgnoreCase)
    {
        "mscorlib", "Microsoft.CSharp", "System", "System.Configuration", "System.Core", "System.Data", "System.Data.DataSetExtensions", "System.Drawing", "System.EnterpriseServices", "System.IdentityModel",
        "System.Runtime.Serialization", "System.ServiceModel", "System.ServiceModel.Activation", "System.ServiceModel.Web", "System.Web", "System.Web.Activation", "System.Web.ApplicationServices",
        "System.Web.DynamicData", "System.Web.Extensions", "System.Web.Services", "System.WorkflowServices", "System.Xml", "System.Xml.Linq",
    };

    /// <summary>What .NET Framework's configuration gives the C# compiler, which is C# 5's where a site names no other.</summary>
    private static readonly string[] Fixed = ["/noconfig", "/nostdlib+", "/target:library", "/nowarn:1659;1699;1701;612;618;2008"];

    /// <summary>A site's parts, by its folder's files as they are and what it is read with (<see cref="ProjectInputs.OfSite"/>).</summary>
    public static SiteParts Of(ProjectInputs site)
    {
        XElement? web = Configuration(site.ProjectPath)?.Elements().FirstOrDefault(static e => e.Name.LocalName == "system.web");
        XElement? compilation = web?.Elements().FirstOrDefault(static e => e.Name.LocalName == "compilation");
        HashSet<string> named = new(Given, StringComparer.OrdinalIgnoreCase);
        foreach (XElement assembly in compilation?.Elements().Where(static e => e.Name.LocalName == "assemblies").SelectMany(static a => a.Elements()) ?? [])
        {
            string name = assembly.Attribute("assembly")?.Value.Split(',')[0].Trim() ?? string.Empty;
            _ = assembly.Name.LocalName switch
            {
                "add" => named.Add(name),
                "remove" => named.Remove(name),
                "clear" => Cleared(named),
                _ => false,
            };
        }
        // Of the framework's, those ASP.NET is given; of the site's own, all.
        string? framework = Path.GetDirectoryName(site.References.FirstOrDefault(static r => Path.GetFileName(r).Equals("mscorlib.dll", StringComparison.OrdinalIgnoreCase)));
        string[] references = [.. site.References.Where(r => framework is null || Path.GetDirectoryName(r) != framework || named.Contains(Path.GetFileNameWithoutExtension(r))).Select(static r => $"/reference:{r}")];
        bool debug = compilation?.Attribute("debug")?.Value.Equals("true", StringComparison.OrdinalIgnoreCase) == true;
        string[] shared = [.. Fixed, .. debug ? (string[])["/debug+", "/define:DEBUG"] : [], .. references];
        return new SiteParts(site.TargetFramework!, [.. shared, $"/langversion:{VersionIn(site.ProjectPath)}"], Basic(shared, site, compilation), Compiled(site.Folder, compilation));
    }

    /// <summary>Whether ASP.NET compiles a site with code it writes itself of files that aren't read here: a data set's or a service's
    /// description, resources, a profile's properties, what a provider of the site's own makes.</summary>
    public static bool IsWrittenInPart(ProjectInputs site)
    {
        IEnumerable<XElement> web = Configuration(site.ProjectPath)?.Elements().Where(static e => e.Name.LocalName == "system.web").Elements() ?? [];
        return FolderIn(site.Folder, "App_GlobalResources") is not null || FolderIn(site.Folder, "App_WebReferences") is not null
            || web.Where(static e => e.Name.LocalName == "compilation").Elements().Any(static e => e.Name.LocalName == "buildProviders" && e.HasElements)
            || web.Any(static e => e.Name.LocalName == "profile" && (e.HasElements || e.Attribute("inherits") is not null))
            || FolderIn(site.Folder, AppCode) is { } code && PathNames.FilesUnder(code, static _ => true).SelectMany(static f => f.Files)
                .Any(static f => Path.GetExtension(f).ToUpperInvariant() is ".XSD" or ".WSDL" or ".DISCOMAP" or ".RESX" or ".SVCMAP" or ".EDMX");
    }

    /// <summary>What Visual Basic's compiler is given: beside what C#'s is, its own switches, and the namespaces of the pages, which ASP.NET
    /// imports into all of a site's Visual Basic.</summary>
    private static string[] Basic(string[] shared, ProjectInputs site, XElement? compilation)
    {
        IReadOnlyList<string> imported = PageConfig.Of(Path.Combine(site.Folder, "Default.aspx"), site.Folder, static path =>
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }).Namespaces;
        return
        [
            .. shared.Where(static a => a is not "/noconfig" and not "/nostdlib+" && !a.StartsWith("/nowarn", StringComparison.Ordinal)), "/optioninfer+",
            Is("strict", false) ? "/optionstrict+" : "/optionstrict-", Is("explicit", true) ? "/optionexplicit+" : "/optionexplicit-", $"/imports:{string.Join(',', PageScript.Given.Concat(imported).Prepend("Microsoft.VisualBasic").Distinct(StringComparer.Ordinal))}",
        ];

        bool Is(string name, bool otherwise) => bool.TryParse(compilation?.Attribute(name)?.Value, out bool said) ? said : otherwise;
    }

    private static bool Cleared(HashSet<string> named)
    {
        named.Clear();
        return true;
    }

    private static XElement? Configuration(string path)
    {
        try
        {
            return XDocument.Load(path).Root;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException)
        {
            // Read again once it is written.
            return null;
        }
    }

    /// <summary>The C# a site is written in: what its own compiler (system.codedom) is told, else the framework's compiler's.</summary>
    private static string VersionIn(string config)
    {
        XElement? compiler = Configuration(config)?.Elements().Where(static e => e.Name.LocalName == "system.codedom").SelectMany(static e => e.Descendants())
            .FirstOrDefault(static e => e.Name.LocalName == "compiler" && e.Attribute("language")?.Value.Contains("c#", StringComparison.OrdinalIgnoreCase) == true);
        const string Option = "langversion:";
        string options = compiler?.Attribute("compilerOptions")?.Value ?? string.Empty;
        return compiler is null ? "5" : options.IndexOf(Option, StringComparison.OrdinalIgnoreCase) is >= 0 and int at ? options[(at + Option.Length)..].Split(' ')[0] is { Length: > 0 } said and not "default" ? said : "7.3" : "7.3";
    }

    private static List<SitePart> Compiled(string site, XElement? compilation)
    {
        List<SitePart> parts = [];
        if (FolderIn(site, AppCode) is not { } code)
        {
            return parts;
        }
        List<string> apart = [];
        foreach (string? name in compilation?.Elements().Where(static e => e.Name.LocalName == "codeSubDirectories").SelectMany(static d => d.Elements()).Where(static e => e.Name.LocalName == "add")
            .Select(static e => e.Attribute("directoryName")?.Value.Replace('\\', '/').Trim('/')) ?? [])
        {
            // One a name below App_Code leads to; ASP.NET refuses any other.
            if (name is { Length: > 0 } && Path.GetFullPath(Path.Combine(code, name)) is var folder && PathNames.IsUnder(folder, code) && Directory.Exists(folder))
            {
                Add(parts, folder, "App_SubCode_" + name.Replace('/', '_'), []);
                apart.Add(folder);
            }
        }
        Add(parts, code, AppCode, apart);
        return parts;
    }

    /// <summary>A folder's code as one assembly; where it has both languages, which ASP.NET refuses, C#'s alone.</summary>
    private static void Add(List<SitePart> parts, string folder, string assembly, List<string> apart)
    {
        string[] csharp = FilesOf(folder, CSharp, apart), basic = csharp.Length > 0 ? [] : FilesOf(folder, VisualBasic, apart);
        if (csharp.Length + basic.Length > 0)
        {
            parts.Add(new SitePart(folder, assembly, basic.Length > 0, csharp.Length > 0 ? csharp : basic, [.. parts.Select(static p => p.Assembly)]));
        }
    }

    private static string[] FilesOf(string folder, string extension, List<string> apart) => [.. PathNames.FilesUnder(folder, f => !apart.Any(a => PathNames.Same(f, a))).SelectMany(static f => f.Files)
        .Where(f => f.EndsWith(extension, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal)];

    private static string? FolderIn(string folder, string name)
    {
        try
        {
            return Directory.EnumerateDirectories(folder).FirstOrDefault(d => Path.GetFileName(d).Equals(name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
