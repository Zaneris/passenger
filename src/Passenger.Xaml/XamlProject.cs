using System.Globalization;
using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Features;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Projects;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml;

/// <summary>A resource a XAML file defines with <c>x:Key</c>: its key and where it is written, what element makes it,
/// the theme variant it is for (the <c>x:Key</c> of the theme dictionary it is in: Dark, Light) with the dictionaries it
/// is grouped with, and its colour when it is a colour or a solid brush.</summary>
public sealed record ResourceDefinition(string Key, string Path, TextRange KeyRange, string ElementName, TextRange ElementRange, string? Variant,
    TextRange? Group, string? Colour)
{
    /// <summary>Where its colour is written (its Color attribute's value, a Color element's text).</summary>
    public TextRange? ColourRange { get; init; }

    /// <summary>Where the definition's own element starts, its key range's line found from it.</summary>
    public int Start => ElementRange.Start;
}

/// <summary>What the project needs to know of one of its XAML files without reading it against types: its
/// <c>x:Class</c>, its resources, the files it merges in, its named elements, the style classes it uses, and whether it
/// is the application's. Made from each parse, of a file open or on disk.</summary>
public sealed record XamlFileSummary(string Path, string? Class, IReadOnlyList<ResourceDefinition> Resources, IReadOnlyList<string> Includes,
    IReadOnlyList<(string Name, TextRange Range, string Element)> Names, IReadOnlyList<string> StyleClasses, bool IsApplication,
    IReadOnlyList<ThemeGroup> ThemeGroups)
{
    /// <summary>Whether it merges in a dictionary of an assembly outside the solution (a library's theme), whose keys are
    /// not known here.</summary>
    public bool ForeignIncludes { get; init; }

    /// <summary>The root element's namespace URI and name: the type an <c>x:Class</c> no C# declares derives from.</summary>
    public (string Uri, string Name)? Root { get; init; }

    /// <summary>Where the <c>x:Class</c> value is written, where a class no C# declares is declared.</summary>
    public SourcePlace? ClassPlace { get; init; }

    /// <summary>What the summary says, as one string, to tell whether a new one says anything new.</summary>
    public string Signature => signature ??= string.Join('|', [Class ?? string.Empty, Root?.ToString() ?? string.Empty, IsApplication.ToString(), ForeignIncludes.ToString(),
        .. Resources.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Key}:{r.ElementName}:{r.Variant}:{r.Colour}:{r.KeyRange.Start}:{r.ElementRange.End}")),
        .. Includes, .. Names.Select(n => $"{n.Name}:{n.Element}"), .. StyleClasses, .. ThemeGroups.Select(g => string.Join(',', g.Variants))]);

    private string? signature;

    /// <summary>Summarises a parse; <paramref name="resolve"/> turns an include's <c>Source</c> into its file.</summary>
    public static XamlFileSummary Of(string path, XmlTree tree, Func<string, string, string?> resolve)
    {
        List<ResourceDefinition> resources = [];
        List<string> includes = [];
        List<(string, TextRange, string)> names = [];
        HashSet<string> classes = new(StringComparer.Ordinal);
        List<ThemeGroup> groups = [];
        bool foreign = false;
        Dictionary<XmlElement, string> languagePrefixes = [];
        foreach (XmlElement element in tree.Elements)
        {
            string? x = LanguagePrefix(element, languagePrefixes);
            bool variantDictionary = element.Parent?.LocalName.EndsWith(".ThemeDictionaries", StringComparison.Ordinal) == true;
            if (x is not null && !variantDictionary && element.Attribute($"{x}:Key") is { } key && key.Value.Length > 0)
            {
                (string? variant, TextRange? group) = VariantOf(element);
                resources.Add(new ResourceDefinition(key.Value, path, key.ValueRange, element.LocalName, TextRange.FromBounds(element.Start, element.End),
                    variant, group, ColourOf(element, tree.Text)) { ColourRange = ColourRangeOf(element, tree.Text) });
            }
            if (element.LocalName.EndsWith(".ThemeDictionaries", StringComparison.Ordinal))
            {
                List<string> variants = [.. element.Children.Select(ThemeVariants.VariantOf).OfType<string>()];
                groups.Add(new ThemeGroup(TextRange.FromBounds(element.Start, element.End), variants));
            }
            // Avalonia's includes, and WPF's merged dictionary by its Source.
            if (element.LocalName is "ResourceInclude" or "MergeResourceInclude" or "StyleInclude" or "ResourceDictionary" && element.Attribute("Source") is { } source
                && source.Value.Length > 0 && !source.Value.TrimStart().StartsWith('{'))
            {
                if (resolve(source.Value, path) is { } included)
                {
                    includes.Add(included);
                }
                else
                {
                    foreign = true;
                }
            }
            XmlAttribute? named = (x is not null ? element.Attribute($"{x}:Name") : null) ?? (element.IsPropertyElement ? null : element.Attribute("Name"));
            if (named is { } name && name.Value.Length > 0)
            {
                names.Add((name.Value, name.ValueRange, element.LocalName));
            }
            if (element.Attribute("Classes") is { } used)
            {
                classes.UnionWith(used.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(c => !c.StartsWith(':')));
            }
            if (element.LocalName == "Style" && element.Attribute("Selector") is { } selector)
            {
                classes.UnionWith(Selectors.Tokenize(selector.Value).Where(t => t.Kind == SelectorPart.Class && t.Text.Length > 0).Select(t => t.Text));
            }
        }
        XmlElement? root = tree.Root;
        string? rootPrefix = root is null ? null : LanguagePrefix(root, languagePrefixes);
        XmlAttribute? classAttribute = root is not null && rootPrefix is not null ? root.Attribute($"{rootPrefix}:Class") : null;
        string? rootUri = root?.Attribute(root.Prefix.Length == 0 ? "xmlns" : "xmlns:" + root.Prefix)?.Value;
        return new XamlFileSummary(path, classAttribute?.Value, resources, includes, names, [.. classes], root?.LocalName == "Application", groups)
        {
            ForeignIncludes = foreign,
            Root = root is not null && rootUri is not null ? (rootUri, root.LocalName) : null,
            ClassPlace = classAttribute is null ? null : PlaceOf(path, tree.Text, classAttribute.ValueStart),
        };
    }

    /// <summary>An offset's line and column from zero, the lines counted as Roslyn counts them (<see cref="SourcePlace"/>).</summary>
    private static SourcePlace PlaceOf(string path, string text, int offset)
    {
        (int line, int column) = RoslynLines.PlaceOf(text, offset);
        return new SourcePlace(path, line, column);
    }

    /// <summary>The prefix XAML's language namespace has at an element, found once per element.</summary>
    private static string? LanguagePrefix(XmlElement element, Dictionary<XmlElement, string> known)
    {
        for (XmlElement? at = element; at is not null; at = at.Parent)
        {
            if (known.TryGetValue(at, out string? found))
            {
                return found;
            }
            foreach (XmlAttribute attribute in at.Attributes)
            {
                if (attribute.Prefix == "xmlns" && XamlDialect.IsLanguageUri(attribute.Value))
                {
                    known[element] = attribute.LocalName;
                    return attribute.LocalName;
                }
            }
        }
        // MAUI's implicit x:, in a file that declares no namespace.
        return XamlDialect.IsLanguageUri(XamlFile.DeclaredUri(element, "x")) ? "x" : null;
    }

    /// <summary>The theme variant a keyed element is for: that of the dictionary it is in under a
    /// <c>ThemeDictionaries</c> property element, and that group's place.</summary>
    private static (string? Variant, TextRange? Group) VariantOf(XmlElement element)
    {
        for (XmlElement? at = element.Parent; at is not null; at = at.Parent)
        {
            if (at.Parent is { } holder && holder.LocalName.EndsWith(".ThemeDictionaries", StringComparison.Ordinal) && ThemeVariants.VariantOf(at) is { } variant)
            {
                return (variant, TextRange.FromBounds(holder.Start, holder.End));
            }
        }
        return (null, null);
    }

    /// <summary>The colour a colour or solid brush resource is written as, if it is a literal.</summary>
    private static string? ColourOf(XmlElement element, string text) => element.LocalName switch
    {
        "SolidColorBrush" => element.Attribute("Color")?.Value ?? TextOf(element, text),
        "Color" => TextOf(element, text),
        _ => null,
    };

    private static TextRange? ColourRangeOf(XmlElement element, string text)
    {
        if (element.LocalName == "SolidColorBrush" && element.Attribute("Color") is { } attribute)
        {
            return attribute.ValueRange;
        }
        if (element.LocalName is "SolidColorBrush" or "Color" && element.Texts.Count == 1 && element.Children.Count == 0)
        {
            return TextRange.Trimmed(text, element.Texts[0].Range);
        }
        return null;
    }

    private static string? TextOf(XmlElement element, string text) =>
        element.Texts.Count == 1 && element.Children.Count == 0 ? text[element.Texts[0].Start..element.Texts[0].End].Trim() : null;
}

/// <summary>A <c>ThemeDictionaries</c> property element: where it stands and the variants its dictionaries are keyed by.</summary>
public sealed record ThemeGroup(TextRange Range, IReadOnlyList<string> Variants);

/// <summary>A file of the project a library's assembly was built from, as an include or asset path names it: the assembly
/// by its name and by the file a project compiles against, and the file's path in that project, from its folder
/// (<c>/Controls/Button.xaml</c>), as the library's Source Link gives it.</summary>
public sealed record LibraryFile(string AssemblyName, string Assembly, string Path);

/// <summary>A project's XAML as a whole: its types, its dialect, every XAML file's summary, the assets it embeds
/// (<c>AvaloniaResource</c>), and the resource keys its themes compile in. Immutable; a change makes a new one.</summary>
public sealed class XamlProject
{
    public XamlProject(ProjectInputs inputs, TypeSystem types, XamlDialect dialect, IReadOnlyDictionary<string, XamlFileSummary> files,
        IReadOnlyList<string> assets, IReadOnlySet<string> themeKeys, IReadOnlyList<(string AssemblyName, string Folder)> referenced)
    {
        Inputs = inputs;
        Types = types;
        Dialect = dialect;
        Files = files;
        Assets = assets;
        ThemeKeys = themeKeys;
        Referenced = referenced;
    }

    public ProjectInputs Inputs { get; }

    public TypeSystem Types { get; }

    public XamlDialect Dialect { get; }

    /// <summary>Every XAML file of the project, by its full path.</summary>
    public IReadOnlyDictionary<string, XamlFileSummary> Files { get; }

    /// <summary>The XAML files of the projects it references that its own include, and those they include in turn, by their
    /// full paths: where a theme's library keeps the resources an app merges in.</summary>
    public IReadOnlyDictionary<string, XamlFileSummary> Merged { get; init; } = new Dictionary<string, XamlFileSummary>();

    /// <summary>The assemblies whose types are known as of a build alone, their projects being of another language than C#, by name,
    /// with when each was built.</summary>
    public IReadOnlyDictionary<string, DateTime> LastBuilds { get; init; } = new Dictionary<string, DateTime>();

    /// <summary>The names of the assemblies of its own and of the projects it references whose code isn't read: those of
    /// <see cref="LastBuilds"/>, and those not built.</summary>
    public IReadOnlySet<string> Unread { get; init; } = new HashSet<string>();

    /// <summary>What a XAML file says, one of the project's own or merged from a project it references; null for any other.</summary>
    public XamlFileSummary? FileAt(string path) => Files.GetValueOrDefault(path) ?? Merged.GetValueOrDefault(path);

    /// <summary>Whether a file merges in what is not read here, which may define any key: a library's own dictionary, or a
    /// file of a project referenced that isn't read (included as it is typed, or linked from another place).</summary>
    public bool MergesUnread(XamlFileSummary file) =>
        file.ForeignIncludes || file.Includes.Any(i => FileAt(i) is null && !IsOwn(i));

    /// <summary>The project's embedded assets, as paths from its folder with forward slashes.</summary>
    public IReadOnlyList<string> Assets { get; }

    /// <summary>The keys the themes it references define in their compiled XAML (Fluent's brushes and colours): known to
    /// exist though no file here defines them.</summary>
    public IReadOnlySet<string> ThemeKeys { get; }

    /// <summary>The projects it references, by assembly name and folder, whose files <c>avares://</c> reaches too.</summary>
    public IReadOnlyList<(string AssemblyName, string Folder)> Referenced { get; }

    public string AssemblyName => Inputs.AssemblyName;

    public string Folder => Inputs.Folder;

    public XamlFileSummary? Application => Files.Values.FirstOrDefault(f => f.IsApplication);

    /// <summary>Whether a <c>{Binding}</c> compiles by default: the project's <c>AvaloniaUseCompiledBindingsByDefault</c>,
    /// else Avalonia's own default, on from Avalonia 12; never in a dialect that compiles no binding (WPF's).</summary>
    public bool CompilesBindings => compiles ??= Dialect.CompilesBindings && (Inputs.PropertyValue("AvaloniaUseCompiledBindingsByDefault") is { } set
        ? string.Equals(set, "true", StringComparison.OrdinalIgnoreCase)
        : Inputs.PackageVersions.TryGetValue("Avalonia", out string? version) && int.TryParse(version.Split('.')[0], System.Globalization.CultureInfo.InvariantCulture, out int major) && major >= 12);

    private bool? compiles;

    /// <summary>Whether a compiled binding's <c>?.</c> after a <c>Nullable&lt;T&gt;</c> reads <c>T</c>'s members alone, as
    /// Avalonia's compiler does from 12.2.1 (an earlier one read the nullable's own); where no Avalonia version is known, as
    /// the newest reads it.</summary>
    public bool ConditionalReadsValue => !Inputs.PackageVersions.TryGetValue("Avalonia", out string? version)
        || !Version.TryParse(new string([.. version.TakeWhile(c => char.IsAsciiDigit(c) || c == '.')]), out Version? read) || read >= new Version(12, 2, 1);

    /// <summary>A project with the file of <paramref name="summary"/> summarised afresh (an open file's text as it stands).</summary>
    public XamlProject With(XamlFileSummary summary)
    {
        Dictionary<string, XamlFileSummary> files = new(Files, StringComparer.Ordinal) { [summary.Path] = summary };
        return new XamlProject(Inputs, Types, Dialect, files, Assets, ThemeKeys, Referenced) { Merged = Merged };
    }

    /// <summary>The URI the project's build names one of its files by (avares:// for Avalonia's, a pack URI for WPF's), what
    /// relative URIs in it resolve against; null in a dialect whose build names none (MAUI's).</summary>
    public string? UriOf(string file) => Dialect.UriOf(AssemblyName, PathIn(Folder, file));

    /// <summary>A file's path in the assembly of the project in <paramref name="folder"/>, as a URI writes it
    /// (<c>Views/C%23/Page.xaml</c>): from the folder where it is inside it, else its name alone, as a build names a file
    /// linked in from outside, each part escaped.</summary>
    public static string PathIn(string folder, string file)
    {
        string relative = PathNames.Relative(file, folder) ?? Path.GetFileName(file);
        return string.Join('/', relative.Split('/').Select(Uri.EscapeDataString));
    }

    /// <summary>The file an include's or asset's <c>Source</c> names from a file: <c>avares://Assembly/path</c> of this
    /// project or one it references, WPF's <c>pack://application:,,,/</c> and <c>/Assembly;component/path</c> likewise,
    /// WinUI's <c>ms-appx:///path</c> of the app's package, a path from the folder of the file's project (<c>/Theme/Tokens.axaml</c>),
    /// or one from the file's own folder. Null for one in no project here, an assembly's own resource, or a path the disk is
    /// never asked of however the value reaches it (a share's, a device's, one under an automount root: <see cref="FoundPaths"/>).</summary>
    public string? ResolveSource(string source, string fromFile)
    {
        if (SourceNamed(source) is not { } named)
        {
            return null;
        }
        string? folder = named.FromFile ? Path.GetDirectoryName(fromFile)!
            : named.Assembly is not { } assembly ? FolderOf(fromFile)
            : string.Equals(assembly, AssemblyName, named.Compared) ? Folder
            : Referenced.FirstOrDefault(r => string.Equals(r.AssemblyName, assembly, named.Compared)).Folder;
        return folder is not null && Path.GetFullPath(Path.Combine(folder, named.Inside)) is var path && FoundPaths.Askable(path) ? path : null;
    }

    /// <summary>Whether a file lies in this project's folder, rather than in that of one it references.</summary>
    public bool IsOwn(string file) => PathNames.Same(FolderOf(file), Folder);

    /// <summary>The folder of the project a file is of, the nearest above it of this one's and those it references; this one's
    /// for a file of none.</summary>
    private string FolderOf(string file) =>
        Referenced.Select(r => r.Folder).Append(Folder).Where(f => PathNames.IsUnder(file, f)).MaxBy(f => f.Length) ?? Folder;

    /// <summary>The library's file an include's or asset's <c>Source</c> names from a file, which no project here builds and
    /// the library's Source Link gives (<see cref="LibraryFile"/>): in a library's own XAML (<see cref="ProjectInputs.ReadFor"/>)
    /// one of its own, named as <see cref="ResolveSource"/> names a project's; anywhere, one of an assembly the project
    /// references. Its path is left as written, so one that climbs out of the library's folder is refused where it is had.
    /// Null for any other.</summary>
    public LibraryFile? LibraryFileOf(string source, string fromFile)
    {
        if (SourceNamed(source) is not { } named)
        {
            return null;
        }
        string? inside = !named.FromFile ? named.Inside
            : PathNames.Relative(Path.GetDirectoryName(fromFile)!, Folder) is { } folder ? (folder == "." ? string.Empty : folder + "/") + named.Inside
            : null;
        if (inside is null)
        {
            return null;
        }
        string path = "/" + inside.TrimStart('/');
        if (named.Assembly is not { } assembly || string.Equals(assembly, AssemblyName, named.Compared))
        {
            return Inputs.LibraryAssembly is { } own ? new LibraryFile(AssemblyName, own, path) : null;
        }
        if (Referenced.Any(r => string.Equals(r.AssemblyName, assembly, named.Compared)))
        {
            return null;
        }
        return Inputs.References.FirstOrDefault(r => string.Equals(Path.GetFileNameWithoutExtension(r), assembly, named.Compared)) is { } reference
            ? new LibraryFile(Path.GetFileNameWithoutExtension(reference), reference, path)
            : null;
    }

    /// <summary>What an include's or asset's <c>Source</c> names, as written: a file of an assembly by its name (compared as
    /// its kind of URI compares it) and its path there, the project's own where it names none, or a path from the file's own
    /// folder; null for a URI of another scheme, or nothing.</summary>
    private static (string? Assembly, StringComparison Compared, string Inside, bool FromFile)? SourceNamed(string source)
    {
        string value = source.Trim();
        const string Pack = "pack://application:,,,";
        if (value.StartsWith(Pack, StringComparison.OrdinalIgnoreCase))
        {
            value = "/" + value[Pack.Length..].TrimStart('/');
        }
        else if (value.StartsWith(WinUIDialect.AppScheme, StringComparison.OrdinalIgnoreCase))
        {
            value = "/" + Uri.UnescapeDataString(value[WinUIDialect.AppScheme.Length..].TrimStart('/'));
        }
        int component = value.StartsWith('/') ? value.IndexOf(";component/", StringComparison.OrdinalIgnoreCase) : -1;
        if (component > 0)
        {
            // /Assembly[;Version][;Key];component/path
            return (value[1..component].Split(';')[0], StringComparison.OrdinalIgnoreCase, Uri.UnescapeDataString(value[(component + ";component/".Length)..]), false);
        }
        if (value.StartsWith("avares://", StringComparison.Ordinal))
        {
            string rest = value["avares://".Length..];
            int slash = rest.IndexOf('/');
            return slash < 0 ? null : (rest[..slash], StringComparison.Ordinal, Uri.UnescapeDataString(rest[(slash + 1)..]), false);
        }
        if (value.Contains("://", StringComparison.Ordinal) || value.Length == 0)
        {
            return null;
        }
        return value.StartsWith('/') ? (null, StringComparison.Ordinal, value.TrimStart('/'), false) : (null, StringComparison.Ordinal, value, true);
    }

    /// <summary>The summaries a file's resources come from: itself, what it merges in (and they in turn), and the
    /// application's with what it merges in, nearest first, each once.</summary>
    public IReadOnlyList<XamlFileSummary> ResourceScopes(XamlFileSummary file)
    {
        List<XamlFileSummary> scopes = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        Walk(file);
        if (Application is { } application)
        {
            Walk(application);
        }
        return scopes;

        void Walk(XamlFileSummary summary)
        {
            if (!seen.Add(summary.Path))
            {
                return;
            }
            scopes.Add(summary);
            foreach (string included in summary.Includes)
            {
                if (FileAt(included) is { } next)
                {
                    Walk(next);
                }
            }
        }
    }

    /// <summary>Every definition of a key a file can reach, nearest first.</summary>
    public IReadOnlyList<ResourceDefinition> Definitions(XamlFileSummary file, string key) =>
        [.. ResourceScopes(file).SelectMany(s => s.Resources.Where(r => r.Key == key))];

    /// <summary>The variants a key is missing from in a theme dictionary group that defines it in another: Light, for a
    /// key only Dark defines.</summary>
    public IReadOnlyList<(ThemeGroup Group, string Missing, ResourceDefinition Defined)> MissingVariants(XamlFileSummary file, string key)
    {
        List<(ThemeGroup, string, ResourceDefinition)> missing = [];
        foreach (XamlFileSummary scope in ResourceScopes(file))
        {
            foreach (ThemeGroup group in scope.ThemeGroups)
            {
                List<ResourceDefinition> inGroup = [.. scope.Resources.Where(r => r.Key == key && r.Group == group.Range)];
                if (inGroup.Count == 0)
                {
                    continue;
                }
                foreach (string variant in group.Variants)
                {
                    if (!inGroup.Any(r => r.Variant == variant))
                    {
                        missing.Add((group, variant, inGroup[0]));
                    }
                }
            }
        }
        return missing;
    }
}
