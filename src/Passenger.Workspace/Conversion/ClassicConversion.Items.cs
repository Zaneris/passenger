using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;

namespace Passenger.Workspace;

public sealed partial class ClassicConversion
{
    /// <summary>The item types WPF's build takes: XAML compiled, the application's own among it, and files put in beside it.</summary>
    internal static readonly string[] OfWpf = [MSBuildNames.Page, MSBuildNames.ApplicationDefinition, MSBuildNames.Resource, MSBuildNames.SplashScreen];

    /// <summary>What Visual Studio had read a XAML file as it was saved, which the SDK says of each by itself.</summary>
    private static readonly HashSet<string> XamlGenerators = new(StringComparer.OrdinalIgnoreCase) { "MSBuild:Compile", "MSBuild:UpdateDesignTimeXaml", "XamlIntelliSenseFileGenerator" };

    /// <summary>The item types an evaluation is asked for.</summary>
    public static IReadOnlyList<string> ItemTypes { get; } =
        [MSBuildNames.Compile, MSBuildNames.EmbeddedResource, MSBuildNames.None, MSBuildNames.Content, MSBuildNames.Reference, MSBuildNames.ProjectReference, .. OfWpf];

    private static readonly HashSet<string> Languages = CultureInfo.GetCultures(CultureTypes.AllCultures).Select(c => c.Name).Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The C# files the project compiles, in any of its builds.</summary>
    private readonly HashSet<string> compiled = new(PathNames.Comparer);

    /// <summary>What the SDK would take in that the project leaves out: files, and folders whole (Old\**).</summary>
    private readonly List<string> leftOut = [];

    /// <summary>Whether a resource takes its name from the C# file beside it, by the SDK's convention rather than item by item.</summary>
    private bool convention;

    /// <summary>Whether the project keeps its own list of C# files, one with wildcards or leaving out more than it takes in.</summary>
    private bool listed;

    /// <summary>The same of its XAML.</summary>
    private bool pagesListed;

    /// <summary>Whether the App.xaml the SDK takes for the application's is none of the project's: it says itself which file is.</summary>
    private bool ownApplication;

    /// <summary>Whether what builds it asks for its Content files by that name: WPF, which writes each one's in the program, so that a pack://
    /// address finds it, or ClickOnce, which publishes each.</summary>
    private bool namesContent;

    /// <summary>How many of the project's .resx files hold pictures or other objects, which need a package to build.</summary>
    private int Pictures { get; set; }

    private Converted? Items()
    {
        List<MadeItem> now = [.. input.Now.SelectMany(n => n.Items).DistinctBy(i => (i.Type, i.Path, i.Include))];
        namesContent = UsesWpf(input.Framework, input.Text, input.Now[0]) || PublishesByClickOnce;
        compiled.UnionWith(now.Where(i => i.Type == MSBuildNames.Compile).Select(i => i.Path));
        List<MadeItem> resources = [.. now.Where(i => i.Type == MSBuildNames.EmbeddedResource && IsResx(i.Path)).DistinctBy(i => i.Path)];
        Pictures = resources.Count(r => input.Read(r.Path) is { } text && HoldsObjects(text));
        List<MadeItem> besides = [.. resources.Where(r => input.Exists(BesideOf(r.Path)))];
        convention = besides.Any(r => r[MSBuildNames.DependentUpon].Length > 0) && besides.All(r => r[MSBuildNames.DependentUpon].Length > 0 || r["LogicalName"].Length > 0);
        List<XElement> code = [.. project.Items.Where(i => ClassicProject.Is(i, MSBuildNames.Compile))];
        IReadOnlyList<string> takenIn = [.. Given(MSBuildNames.Compile).Except(compiled, PathNames.Comparer)];
        listed = code.Any(c => PathOf(c) is not { Glob: false }) || takenIn.Count > compiled.Count;
        LeaveOut([.. listed ? [] : takenIn, .. Given(MSBuildNames.EmbeddedResource).Except(resources.Select(r => r.Path), PathNames.Comparer), .. StrayXaml(now)], now);
        LeaveOutConditioned();
        foreach (XElement item in project.Items)
        {
            if (Item(item) is { } left)
            {
                return left;
            }
        }
        return null;
    }

    /// <summary>The files of a type the SDK takes in by itself; an App.xaml it isn't told to take for the application's is a page.</summary>
    private IEnumerable<string> Given(string type) => ownApplication && type is MSBuildNames.ApplicationDefinition ? []
        : input.Bare[0].Items.Where(i => i.Type == type || (ownApplication && type == MSBuildNames.Page && i.Type == MSBuildNames.ApplicationDefinition)).Select(i => i.Path);

    /// <summary>The XAML the SDK would compile that the project does not: files it leaves out, one of another kind among them where
    /// the SDK would compile it all the same.</summary>
    private IReadOnlyList<string> StrayXaml(List<MadeItem> now)
    {
        ownApplication = input.Bare[0].Items.Any(i => i.Type == MSBuildNames.ApplicationDefinition && !now.Any(n => n.Type == MSBuildNames.ApplicationDefinition && PathNames.Same(n.Path, i.Path)));
        List<XElement> pages = [.. project.Items.Where(i => ClassicProject.Is(i, MSBuildNames.Page))];
        // What an item of these kinds names, the SDK takes out of the pages by itself.
        string[] kinds = [MSBuildNames.Page, MSBuildNames.ApplicationDefinition, MSBuildNames.Resource, MSBuildNames.Content, .. ownApplication ? [] : (string[])[MSBuildNames.None]];
        List<string> stray = [.. Given(MSBuildNames.Page).Except(now.Where(i => kinds.Contains(i.Type)).Select(i => i.Path), PathNames.Comparer)];
        pagesListed = pages.Any(p => PathOf(p) is not { Glob: false }) || stray.Count > Math.Max(pages.Count, 1);
        return pagesListed ? [] : stray;
    }

    /// <summary>A file the project takes under a condition alone, which the SDK would take beside it whatever is built.</summary>
    private void LeaveOutConditioned()
    {
        foreach (XElement item in project.Items.Where(i => !ProjectItems.Unconditioned(i)))
        {
            bool taken = item.Name.LocalName switch { MSBuildNames.Compile => !listed, MSBuildNames.Page => !pagesListed, MSBuildNames.EmbeddedResource => true, _ => false };
            if (taken && PathOf(item) is { Glob: false } file && Given(item.Name.LocalName).Contains(file.Path, PathNames.Comparer) && Relative(file.Path) is var relative && !leftOut.Contains(relative))
            {
                leftOut.Add(relative);
            }
        }
    }

    private string Relative(string path) => ItemPaths.Named(Path.GetRelativePath(input.Folder, path)).Replace('/', '\\');

    /// <summary>What an item of the project's own becomes: gone where the SDK gives the same, changed to an Update where it
    /// says more of a file the SDK takes in, else as written; or why it leaves the project whole.</summary>
    private Converted? Item(XElement item)
    {
        string include = ClassicProject.Include(item);
        switch (item.Name.LocalName)
        {
            case MSBuildNames.Reference:
                return Reference(item, include);
            case MSBuildNames.ProjectReference:
                Pruned(item, ["Project", "Name"], update: false);
                return null;
            case "Service" or "AppDesigner":
                gone.Add(item);
                return null;
            case MSBuildNames.COMReference or MSBuildNames.COMFileReference:
                notes.Add(new PlannedNote(input.Project, ClassicProject.LineOf(item), ConversionWords.ComCarried(include)));
                return null;
            case MSBuildNames.Analyzer when OfPackage(include) is not null:
                gone.Add(item);
                return null;
            case MSBuildNames.Folder:
                if (PathOf(item) is { Glob: false } folder && input.Bare[0].Items.Any(i => PathNames.IsUnder(i.Path, Path.TrimEndingDirectorySeparator(folder.Path))))
                {
                    gone.Add(item);
                }
                return null;
            case MSBuildNames.Compile or MSBuildNames.EmbeddedResource or MSBuildNames.None or MSBuildNames.Content or MSBuildNames.Page or MSBuildNames.ApplicationDefinition
                or MSBuildNames.Resource or MSBuildNames.SplashScreen:
                return File(item, include);
            default:
                return null;
        }
    }

    private Converted? File(XElement item, string include)
    {
        string type = item.Name.LocalName;
        if (PathOf(item) is not { Glob: false } named)
        {
            return null;
        }
        string path = named.Path;
        bool there = input.Exists(path);
        if (type == MSBuildNames.EmbeddedResource && Path.GetExtension(path).Equals(".licx", StringComparison.OrdinalIgnoreCase))
        {
            if (input.Read(path)?.Trim() is { Length: > 0 })
            {
                return Converted.LeftWhole(ConversionWords.LeftLicenses(Path.GetFileName(path)), ClassicProject.LineOf(item));
            }
            gone.Add(item);
            return null;
        }
        if (PathNames.Same(path, input.PackagesFile) && packages.Count > 0)
        {
            gone.Add(item);
            return null;
        }
        if (!there)
        {
            notes.Add(new PlannedNote(input.Project, ClassicProject.LineOf(item), ConversionWords.FileMissing(include)));
            return null;
        }
        // Content's own list is the project's, but a file the SDK takes in as None builds alike where neither WPF nor ClickOnce looks for it.
        bool given = ProjectItems.Unconditioned(item) && !(type == MSBuildNames.Compile && listed) && !(type == MSBuildNames.Page && pagesListed)
            && !(type == MSBuildNames.Content && namesContent) && Given(type == MSBuildNames.Content ? MSBuildNames.None : type).Contains(path, PathNames.Comparer);
        List<string> unread = ["SubType"];
        if (type is MSBuildNames.Page or MSBuildNames.ApplicationDefinition && XamlGenerators.Contains(ProjectItems.Value(item, MSBuildNames.Generator)?.Trim() ?? string.Empty))
        {
            unread.Add(MSBuildNames.Generator);
        }
        if (type != MSBuildNames.EmbeddedResource && item.Elements().Any(e => ClassicProject.Is(e, MSBuildNames.DependentUpon)) && NestsByName(path, ProjectItems.Value(item, MSBuildNames.DependentUpon)!)
            || type == MSBuildNames.EmbeddedResource && convention && NamedBeside(path, ProjectItems.Value(item, MSBuildNames.DependentUpon)))
        {
            unread.Add(MSBuildNames.DependentUpon);
        }
        if (given && item.Elements().All(e => unread.Contains(e.Name.LocalName)) && item.Attributes().All(a => a.Name.LocalName == "Include"))
        {
            gone.Add(item);
        }
        else if (type == MSBuildNames.Content || !given)
        {
            Pruned(item, [.. unread.Where(u => u != MSBuildNames.DependentUpon)], update: false);
        }
        else
        {
            Pruned(item, unread, update: true);
        }
        return null;
    }

    /// <summary>A Reference: gone where the SDK gives the assembly or a package reference brings it; as written where it
    /// names a file or an assembly of .NET Framework's; the project left whole where nothing says which file it is.</summary>
    private Converted? Reference(XElement item, string include)
    {
        string name = NameOf(include);
        string? hint = ProjectItems.Value(item, MSBuildNames.HintPath)?.Trim();
        if (hint is not null && OfPackage(hint) is not null)
        {
            gone.Add(item);
            return null;
        }
        bool isOwn = hint is not null && FrameworkAssemblies.IsOwnFile(name, hint);
        if ((hint is not null && !isOwn) || AssemblyFiles.Is(include))
        {
            if (ProjectItems.PathOf(input.Folder, hint ?? include) is { Glob: false } file && !input.Exists(file.Path))
            {
                notes.Add(new PlannedNote(input.Project, ClassicProject.LineOf(item), ConversionWords.AssemblyMissing(assembly: name, path: Words.Verbatim(hint ?? include))));
            }
            return null;
        }
        bool given = input.Bare[0].Items.Any(i => i.Type == MSBuildNames.Reference && i.Include.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (given && ProjectItems.Unconditioned(item) && item.Elements().All(e => e.Name.LocalName is "RequiredTargetFramework" or "SpecificVersion" or "Private" or "Name" || (isOwn && e.Name.LocalName == MSBuildNames.HintPath)))
        {
            gone.Add(item);
            return null;
        }
        if (given || FrameworkAssemblies.Holds(name) || include.Contains('$'))
        {
            Pruned(item, isOwn ? ["RequiredTargetFramework", MSBuildNames.HintPath] : ["RequiredTargetFramework"], update: false);
            return null;
        }
        return Converted.LeftWhole(ConversionWords.LeftAssembly(name), ClassicProject.LineOf(item));
    }

    /// <summary>An item without the metadata nothing reads, written short where nothing is left in it, and naming a file the
    /// SDK took in by Update.</summary>
    private void Pruned(XElement item, IReadOnlyCollection<string> unread, bool update)
    {
        List<XElement> dropped = [.. item.Elements().Where(e => unread.Contains(e.Name.LocalName))];
        if (item.HasElements && dropped.Count == item.Elements().Count() && !item.Nodes().OfType<XComment>().Any())
        {
            string tag = xml.StartTag(item);
            edits.Add(xml.Replacing(item, (update ? Included().Replace(tag, "${space}Update${equals}", 1) : tag) + " />"));
            return;
        }
        gone.UnionWith(dropped);
        if (update)
        {
            edits.Add(xml.Renaming(item, "Include", "Update"));
        }
    }

    /// <summary>What the SDK would take in and the project leaves out: each folder that holds none of the project's files by
    /// itself, and each file left over.</summary>
    private void LeaveOut(IReadOnlyList<string> files, List<MadeItem> now)
    {
        if (files.Count == 0)
        {
            return;
        }
        changes.Add(new PlannedChange("leftOut", ConversionWords.FilesLeftOut(files.Count)));
        HashSet<string> holding = new(PathNames.Comparer);
        foreach (string path in now.Where(i => i.Type is not (MSBuildNames.Reference or MSBuildNames.ProjectReference)).Select(i => i.Path))
        {
            for (string? folder = Path.GetDirectoryName(path); folder is not null && holding.Add(folder); folder = Path.GetDirectoryName(folder))
            {
            }
        }
        HashSet<string> written = new(StringComparer.Ordinal);
        foreach (string file in files.Order(StringComparer.Ordinal))
        {
            string left = file;
            bool whole = false;
            for (string folder = Path.GetDirectoryName(file)!; !PathNames.Same(folder, input.Folder) && !holding.Contains(folder); folder = Path.GetDirectoryName(folder)!)
            {
                left = folder;
                whole = true;
            }
            string relative = Relative(left);
            if (written.Add(whole ? relative + @"\**" : relative))
            {
                leftOut.Add(whole ? relative + @"\**" : relative);
            }
        }
    }

    private ItemPath? PathOf(XElement item) => ProjectItems.PathOf(input.Folder, ClassicProject.Include(item));

    /// <summary>Whether a file stands under another by its name alone, as every IDE shows it: Form1.Designer.cs under Form1.cs, App.xaml.cs
    /// under App.xaml.</summary>
    private static bool NestsByName(string path, string under) => Path.GetFileName(path) is var name && Path.GetExtension(under) is var kind
        && (kind.Equals(".cs", StringComparison.OrdinalIgnoreCase) && name.StartsWith(Path.GetFileNameWithoutExtension(under) + ".", StringComparison.OrdinalIgnoreCase)
            || kind.Equals(".xaml", StringComparison.OrdinalIgnoreCase) && name.Equals(under + ".cs", StringComparison.OrdinalIgnoreCase));

    private bool NamedBeside(string resource, string? dependsOn) =>
        dependsOn is not null && dependsOn.Equals(Path.GetFileName(BesideOf(resource)), StringComparison.OrdinalIgnoreCase) && input.Exists(BesideOf(resource));

    /// <summary>The C# file the SDK's convention names a resource by: Form1.cs beside Form1.resx and Form1.de.resx.</summary>
    internal static string BesideOf(string resource)
    {
        string name = Path.GetFileNameWithoutExtension(resource);
        string bare = Path.GetExtension(name) is { Length: > 1 } language && Languages.Contains(language[1..]) ? Path.GetFileNameWithoutExtension(name) : name;
        return Path.Combine(Path.GetDirectoryName(resource) ?? string.Empty, bare + ".cs");
    }

    private static bool IsResx(string path) => Path.GetExtension(path).Equals(".resx", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a .resx holds more than text: a value of a type, serialized, or a file read as anything but text.</summary>
    internal static bool HoldsObjects(string resx)
    {
        try
        {
            return XDocument.Parse(resx).Root!.Elements().Where(e => ClassicProject.Is(e, "data")).Any(d =>
            {
                string type = (string?)d.Attribute("type") ?? string.Empty;
                if (type.StartsWith("System.Resources.ResXFileRef", StringComparison.Ordinal))
                {
                    return !TextFile().IsMatch(d.Elements().FirstOrDefault(e => ClassicProject.Is(e, "value"))?.Value ?? string.Empty);
                }
                return d.Attribute("mimetype") is not null || (type.Length > 0 && !type.StartsWith("System.String,", StringComparison.Ordinal) && !type.StartsWith("System.Resources.ResXNullRef", StringComparison.Ordinal));
            });
        }
        catch (System.Xml.XmlException)
        {
            return false;
        }
    }

    [GeneratedRegex(@"(?<space>\s)Include(?<equals>\s*=)", RegexOptions.CultureInvariant)]
    private static partial Regex Included();

    /// <summary>A file a .resx reads as text or as bytes, which every build embeds as they are.</summary>
    [GeneratedRegex(@";\s*System\.(String|Byte\[\]|IO\.MemoryStream)\s*,", RegexOptions.CultureInvariant)]
    private static partial Regex TextFile();

    [GeneratedRegex(@"\$\((?!(Configuration|Platform)\))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OtherProperty();

    /// <summary>A version whose last numbers each build makes, but in a comment, where Visual Studio's own AssemblyInfo.cs shows one.</summary>
    [GeneratedRegex(@"^[^/\r\n]*assembly\s*:\s*(System\.Reflection\.)?AssemblyVersion(Attribute)?\s*\(\s*""[^""]*\*", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex FloatingVersion();

    [GeneratedRegex(@"^[ \t]*#[ \t]*(if|elif)\b([^\w\r\n]*(?<symbol>\w+))*", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Directives();

    [GeneratedRegex(@"^NET\d+(_OR_GREATER)?$", RegexOptions.CultureInvariant)]
    private static partial Regex SdkSymbol();
}
