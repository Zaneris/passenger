using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Dialects;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Projects;

/// <summary>Keeps one project's XAML context current: its assemblies read once, each C# file's types and each XAML file's
/// summary read again only when that file changes, and a new <see cref="XamlProject"/> made from them on demand. The
/// first load reads every file; after that a change costs its own file and a type system over what is kept. Safe on any
/// thread: every call takes the builder's lock, and the projects it hands out are immutable.</summary>
public sealed class XamlProjectBuilder
{
    private readonly object gate = new();
    /// <summary>Where the .NET that builds the projects keeps its packs; null for none found.</summary>
    private readonly WorkloadFolders? dotnet;

    /// <summary>What MSBuild's evaluation says of where a project's restore and build put things and what its C# is parsed
    /// with, by its path; any thread asks it.</summary>
    private readonly Func<string, ProjectEvaluation?>? evaluations;

    /// <summary>What the C# of a project with no evaluation to say so is parsed with.</summary>
    private readonly CSharpParseOptions unevaluated;

    private readonly Action<Exception>? failed;
    private readonly Dictionary<string, SourceTypes> sources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XamlFileSummary> files = new(StringComparer.Ordinal);

    /// <summary>What the language server's source generators add to the C#'s types, by each type's full name, as last told
    /// (<see cref="Generated"/>).</summary>
    private Dictionary<string, GeneratedPart> generated = new(StringComparer.Ordinal);

    /// <summary>The assembly attributes the language server's source generators declare, each of its project's assembly, as
    /// last told whole (<see cref="Generated"/>).</summary>
    private IReadOnlyList<GeneratedAttribute> generatorAttributes = [];

    /// <summary>The assembly attributes MSBuild writes for the project to compile (its AssemblyAttribute items', in the
    /// AssemblyInfo.cs of its intermediate output), by the file its design-time build wrote them in (<see cref="ProjectInputs.Made"/>).</summary>
    private IReadOnlyList<SourceTypes> written = [];

    /// <summary>Whether the language server has told what its generators make of every type (<see cref="Generated"/>), which
    /// then stands for what they make in place of <see cref="beyond"/>.</summary>
    private bool told;

    /// <summary>What the newest builds of the project and those it references hold beyond their own C#
    /// (<see cref="AssemblyTypes.MadeOutside"/>), as the load read them: whole types, and members of the C#'s types.</summary>
    private IReadOnlyList<MadeOutsideCode> beyond = [];
    private ProjectInputs inputs;
    private List<ProjectInputs> referenced = [];

    /// <summary>What each XAML file of a project referenced that the project's own come to says; null for one not there.</summary>
    private readonly Dictionary<string, XamlFileSummary?> theirs = new(StringComparer.Ordinal);
    private IReadOnlyList<AssemblyTypes> assemblies = [];
    private IReadOnlySet<string> themeKeys = new HashSet<string>();

    /// <summary>The builds read for projects of other languages than C#, with when each was made (<see cref="LastBuilds"/>).</summary>
    private Dictionary<AssemblyTypes, DateTime> lastBuilds = [];
    private IReadOnlyList<string> assets = [];
    private XamlProject? built;

    /// <summary>The XAML classes the last type system was made with (<see cref="XamlClasses"/>), so a XAML change that
    /// declares none anew keeps it.</summary>
    private string classes = string.Empty;

    private XamlProjectBuilder(ProjectInputs inputs, XamlDialect dialect, WorkloadFolders? dotnet, CSharpParseOptions unevaluated, Action<Exception>? failed,
        Func<string, ProjectEvaluation?>? evaluations)
    {
        this.inputs = inputs;
        Dialect = dialect;
        this.dotnet = dotnet;
        this.unevaluated = unevaluated;
        this.failed = failed;
        this.evaluations = evaluations;
    }

    public XamlDialect Dialect { get; }

    /// <summary>The Windows App SDK's package of WinUI, which an app references through the SDK's own.</summary>
    public const string WinUIPackage = "Microsoft.WindowsAppSDK.WinUI";

    public string ProjectPath => inputs.ProjectPath;

    public string Folder => inputs.Folder;

    /// <summary>A builder for a project whose XAML Passenger reads (an Avalonia, WPF or MAUI project), or null for another;
    /// <paramref name="dotnet"/> is where the .NET that builds it keeps its packs (<see cref="ProjectInputs.Read"/>),
    /// <paramref name="failed"/> hears of a file a load could not read, which it leaves out, <paramref name="evaluations"/>
    /// answers what MSBuild's evaluation says of a project (where its restore and build put things, what its C# is parsed
    /// with), from any thread, and a project it says nothing of has its C# parsed with <paramref name="unevaluated"/>.</summary>
    public static XamlProjectBuilder? For(string projectPath, WorkloadFolders? dotnet, CSharpParseOptions unevaluated, Action<Exception>? failed = null,
        Func<string, ProjectEvaluation?>? evaluations = null)
    {
        if (Path.GetFileName(projectPath).Equals(Pages.PageConfig.FileName, StringComparison.OrdinalIgnoreCase))
        {
            // A web site of no project file, by its configuration.
            return new XamlProjectBuilder(ProjectInputs.OfSite(projectPath), PagesDialect.Instance, dotnet, unevaluated, failed, evaluations);
        }
        ProjectInputs inputs = ProjectInputs.Read(projectPath, dotnet, evaluations?.Invoke(projectPath));
        return DialectOf(inputs) is { } dialect ? new XamlProjectBuilder(inputs, dialect, dotnet, unevaluated, failed, evaluations) : null;
    }

    /// <summary>A builder for a library's own XAML (<paramref name="assembly"/>'s, its files kept in <paramref name="folder"/>:
    /// a theme's, from its Source Link), read in the dialect of the project <paramref name="readFor"/> and against its
    /// assemblies (<see cref="ProjectInputs.Library"/>); null where that project references no such assembly, or its XAML
    /// is none Passenger reads.</summary>
    public static XamlProjectBuilder? ForLibrary(string readFor, string assembly, string folder, WorkloadFolders? dotnet, CSharpParseOptions unevaluated,
        Action<Exception>? failed = null, Func<string, ProjectEvaluation?>? evaluations = null)
    {
        ProjectInputs project = ProjectInputs.Read(readFor, dotnet, evaluations?.Invoke(readFor));
        return DialectOf(project) is { } dialect && project.Library(assembly, folder) is { } inputs
            ? new XamlProjectBuilder(inputs, dialect, dotnet, unevaluated, failed, evaluations) : null;
    }

    /// <summary>The library's own assembly a library's XAML is read against (<see cref="ProjectInputs.LibraryAssembly"/>);
    /// null for a project's own XAML.</summary>
    public string? LibraryAssembly
    {
        get
        {
            lock (gate)
            {
                return inputs.LibraryAssembly;
            }
        }
    }

    /// <summary>The dialect a project's XAML is in, by the framework it references: MAUI's for <c>UseMaui</c> or MAUI's controls
    /// (whose Avalonia handlers bring Avalonia's package, its Windows head the Windows App SDK's), Avalonia's for its package,
    /// WinUI's for the Windows App SDK's WinUI (<c>UseWinUI</c>, said before a restore), WPF's for WPF's shared framework
    /// (<c>UseWPF</c>, likewise) or .NET Framework's assembly of it; none's but its types for a web application of .NET
    /// Framework's (<see cref="PagesDialect"/>); null for any other.</summary>
    public static XamlDialect? DialectOf(ProjectInputs inputs)
    {
        if (inputs.Uses("Microsoft.Maui.Controls") || string.Equals(inputs.PropertyValue(MSBuildNames.UseMaui), "true", StringComparison.OrdinalIgnoreCase))
        {
            return MauiDialect.Instance;
        }
        if (inputs.Uses("Avalonia"))
        {
            return AvaloniaDialect.Instance;
        }
        if (inputs.Uses(WinUIPackage) || string.Equals(inputs.PropertyValue(MSBuildNames.UseWinUI), "true", StringComparison.OrdinalIgnoreCase))
        {
            return WinUIDialect.Instance;
        }
        bool wpf = FrameworkNames.UsesWpf(inputs.FrameworkReferences)
            || string.Equals(inputs.PropertyValue(MSBuildNames.UseWPF), "true", StringComparison.OrdinalIgnoreCase);
        return wpf ? WpfDialect.Instance : inputs is { IsNetFramework: true, ReadFor: null } && Pages.PageConfig.IsSite(inputs.Folder) ? PagesDialect.Instance : null;
    }

    /// <summary>Whether a file is one of the project's XAML files.</summary>
    public bool Owns(string path) =>
        Dialect.Extensions.Contains(Path.GetExtension(path).ToLowerInvariant()) && ProjectFolders.Holds(Folder, path)
        && (PathNames.Relative(path, Folder) is not { } within || !Dialect.LeavesOut(within));

    /// <summary>Reads everything: the assemblies, every C# and XAML file (an open file's text from <paramref name="open"/>
    /// rather than disk), the assets.</summary>
    public XamlProject Load(Func<string, string?>? open = null)
    {
        lock (gate)
        {
            inputs = inputs.ReadFor is { } readFor
                ? ProjectInputs.Read(readFor, dotnet, evaluations?.Invoke(readFor)).Library(inputs.AssemblyName, inputs.Folder) ?? inputs
                : inputs.Site is not null ? ProjectInputs.OfSite(inputs.ProjectPath) : ProjectInputs.Read(inputs.ProjectPath, dotnet, evaluations?.Invoke(inputs.ProjectPath));
            // A library's XAML reads its own assembly's internal types, as its compiler did.
            string? library = inputs.LibraryAssembly;
            assemblies = [.. inputs.References.AsParallel().AsOrdered().Select(r => r == library ? AssemblyTypes.Own(r) : AssemblyTypes.Get(r)).OfType<AssemblyTypes>()];
            referenced = [];
            CollectReferences(inputs, new HashSet<string>(PathNames.Comparer) { inputs.ProjectPath });
            lastBuilds = LastBuilds();
            assemblies = [.. assemblies, .. lastBuilds.Keys];
            themeKeys = ThemeKeys(assemblies, Dialect.ThemeFiles(inputs.References));
            beyond = [.. new[] { Reading(() => Beyond(inputs, own: true, ParsingOf(inputs))) }
                .Concat(referenced.Select(r => Reading(() => Beyond(r, own: false, ParsingOf(r))))).OfType<MadeOutsideCode>()];
            written = Written();
            sources.Clear();
            List<(string Path, ProjectInputs Project)> cs = [.. inputs.SourceFiles.Select(f => (f, inputs))];
            cs.AddRange(referenced.SelectMany(r => r.SourceFiles.Select(f => (f, r))));
            foreach (SourceTypes read in cs.AsParallel().Select(f => Reading(() => SourceTypes.Read(f.Path, open?.Invoke(f.Path) ?? ReadText(f.Path), f.Project.AssemblyName,
                ParsingOf(f.Project)))).OfType<SourceTypes>())
            {
                sources[read.Path] = read;
            }
            files.Clear();
            theirs.Clear();
            assets = [.. Dialect.AssetItems.SelectMany(inputs.Items).Distinct(StringComparer.Ordinal)];
            List<string> xaml = [.. XamlFilesUnder(inputs.Folder)];
            XamlProject shell = Make();
            foreach (string path in xaml)
            {
                if (Reading(() => XamlFileSummary.Of(path, XmlTree.Parse(open?.Invoke(path) ?? ReadText(path)), shell.ResolveSource)) is { } summary)
                {
                    files[path] = summary;
                }
            }
            return built = Make();
        }
    }

    /// <summary>The newest build of each project whose own code is not read, one of another language than C#, with when it was made: of
    /// this one and those it references. What they declare is known as of it.</summary>
    private Dictionary<AssemblyTypes, DateTime> LastBuilds()
    {
        Dictionary<AssemblyTypes, DateTime> builds = [];
        foreach (ProjectInputs project in new[] { inputs }.Concat(referenced).Where(p => p.ReadFor is null && !p.IsCSharp))
        {
            if (project.Builds() is [{ } newest, ..] && AssemblyTypes.Get(newest) is { } made)
            {
                builds[made] = File.GetLastWriteTime(newest);
            }
        }
        return builds;
    }

    /// <summary>One file read as the project loads; null for one the reader trips on, said to <see cref="failed"/>, so the
    /// project's other files keep their help.</summary>
    private T? Reading<T>(Func<T> read)
        where T : class
    {
        try
        {
            return read();
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            failed?.Invoke(error);
            return null;
        }
    }

    /// <summary>Whether a site's Bin changed since it was read (<see cref="ProjectInputs.IsBehindBin"/>).</summary>
    public bool IsBehindBin
    {
        get
        {
            ProjectInputs read;
            lock (gate)
            {
                read = inputs;
            }
            return read.IsBehindBin;
        }
    }

    /// <summary>The project as last made, made now if nothing has been.</summary>
    public XamlProject Current
    {
        get
        {
            lock (gate)
            {
                return built ??= Make();
            }
        }
    }

    /// <summary>A C# file's text changed (typed, or written on disk): its types are read again; a file deleted goes. Null
    /// for a file neither the project nor one it references compiles.</summary>
    public XamlProject? SourceChanged(string path, string? text)
    {
        lock (gate)
        {
            ProjectInputs? project = Compiling(path);
            if (project is null)
            {
                return null;
            }
            if (text is null && !File.Exists(path))
            {
                sources.Remove(path);
            }
            else
            {
                sources[path] = SourceTypes.Read(path, text ?? ReadText(path), project.AssemblyName, ParsingOf(project));
            }
            return built = Make();
        }
    }

    /// <summary>The project file and those of the projects it references, whose C# its XAML reads.</summary>
    public IReadOnlyList<string> ProjectFiles
    {
        get
        {
            lock (gate)
            {
                return [inputs.ProjectPath, .. referenced.Select(r => r.ProjectPath)];
            }
        }
    }

    /// <summary>What the language server's source generators add to the C#'s types, and the types they alone declare, as its
    /// compilation has it now: in place of all that was known, the builds' types beyond the C# too, where
    /// <paramref name="files"/> is null (the projects' every type asked), with the assembly attributes the generators declare
    /// (<paramref name="attributes"/>), else of what was known of the types those C# files declare. Null where it says
    /// nothing new.</summary>
    public XamlProject? Generated(IReadOnlyList<GeneratedPart> found, IReadOnlyCollection<string>? files, IReadOnlyList<GeneratedAttribute>? attributes = null)
    {
        lock (gate)
        {
            Dictionary<string, GeneratedPart> now = files is null ? new(StringComparer.Ordinal)
                : new(generated.Where(g => !g.Value.Files.Any(f => files.Contains(f, PathNames.Comparer))), StringComparer.Ordinal);
            foreach (GeneratedPart part in found)
            {
                now[part.FullName] = part;
            }
            IReadOnlyList<GeneratedAttribute> declaring = files is null ? attributes ?? [] : generatorAttributes;
            if ((files is not null || told) && now.Count == generated.Count
                && now.All(g => generated.TryGetValue(g.Key, out GeneratedPart? known) && known.Signature == g.Value.Signature)
                && declaring.Select(a => a.Signature).SequenceEqual(generatorAttributes.Select(a => a.Signature), StringComparer.Ordinal))
            {
                return null;
            }
            generated = now;
            generatorAttributes = declaring;
            told |= files is null;
            return built = Make();
        }
    }

    /// <summary>The project's design-time builds wrote its code again: the assembly attributes MSBuild writes for it read
    /// again, null where they say nothing new.</summary>
    public XamlProject? MadeWritten()
    {
        lock (gate)
        {
            IReadOnlyList<SourceTypes> now = Written();
            if (now.Select(w => w.Path).SequenceEqual(written.Select(w => w.Path), StringComparer.Ordinal)
                && now.SelectMany(w => w.Attributes).Select(a => a.Signature).SequenceEqual(written.SelectMany(w => w.Attributes).Select(a => a.Signature), StringComparer.Ordinal))
            {
                return null;
            }
            written = now;
            return built = Make();
        }
    }

    /// <summary>The assembly attributes of each C# file the project's builds wrote for it (<see cref="ProjectInputs.Made"/>),
    /// as its own files' are read; a file gone or unread passed over.</summary>
    private IReadOnlyList<SourceTypes> Written() =>
        [.. inputs.Made.Where(File.Exists).Select(path => Reading(() => SourceTypes.Attributing(path, SourceTypes.AssemblyAttributesOf(path, ReadText(path), ParsingOf(inputs)))))
            .OfType<SourceTypes>().Where(w => w.Attributes.Count > 0)];

    /// <summary>A XAML file's text changed: its summary is made again; a file deleted goes, and one merged from a project
    /// referenced (<see cref="Merges"/>) is read from the disk again.</summary>
    public XamlProject XamlChanged(string path, string? text, XmlTree? tree = null)
    {
        lock (gate)
        {
            if (theirs.Remove(path))
            {
                // Read again as the project is made.
            }
            else if (text is null && tree is null && !File.Exists(path))
            {
                files.Remove(path);
            }
            else
            {
                XamlProject current = built ?? Make();
                files[path] = XamlFileSummary.Of(path, tree ?? XmlTree.Parse(text ?? ReadText(path)), current.ResolveSource);
            }
            return built = Remake();
        }
    }

    /// <summary>An open XAML file's text as it is typed: its summary taken when it says something new (a resource, an
    /// include, a name, a class), so the project's other files see it; null when it says nothing new.</summary>
    public XamlProject? XamlTyped(string path, XmlTree tree)
    {
        lock (gate)
        {
            XamlProject current = built ?? Make();
            XamlFileSummary summary = XamlFileSummary.Of(path, tree, current.ResolveSource);
            if (files.TryGetValue(path, out XamlFileSummary? known) && known.Signature == summary.Signature)
            {
                return null;
            }
            files[path] = summary;
            return built = Remake();
        }
    }

    /// <summary>Which project compiles a C# file, of this one and those it references; null for none.</summary>
    private ProjectInputs? Compiling(string path) =>
        new[] { inputs }.Concat(referenced).FirstOrDefault(project => project.Compiles(path));

    /// <summary>What a project's C# files are parsed with: what its evaluation says, else what a project with none takes.</summary>
    private CSharpParseOptions ParsingOf(ProjectInputs project) => project.Parsing ?? unevaluated;

    private XamlProject Make()
    {
        IReadOnlyList<XmlnsDefinition> implied = [.. Dialect.ImpliedDefinitions(inputs.AssemblyName), .. Dialect.FrameworkDefinitions(assemblies.SelectMany(a => a.Types))];
        // Until the server tells, what the builds made stands for what the generators make, a type's members the first's.
        IReadOnlyList<GeneratedPart> made = told ? [.. generated.Values]
            : [.. generated.Values.Concat(beyond.SelectMany(b => b.Parts).Where(p => !generated.ContainsKey(p.FullName))).DistinctBy(p => p.FullName, StringComparer.Ordinal)];
        // A class a XAML file's x:Class names is that file's, its compiler's code for it in the build though it is.
        HashSet<string> named = [.. files.Values.Select(f => f.Class).OfType<string>()];
        IReadOnlyList<ClrType> outside = told ? [] : [.. beyond.SelectMany(b => b.Types).Where(t => !named.Contains(t.FullName))];
        // The assembly attributes generators declare and MSBuild writes read as those the C# declares, each of its assembly, as the dialect's compiler reads them all.
        IReadOnlyList<GeneratedAttribute> attributing = told ? generatorAttributes : [.. beyond.SelectMany(b => b.Attributes.Select(a => new GeneratedAttribute(a, b.AssemblyName)))];
        IReadOnlyList<SourceTypes> code = [.. sources.Values, .. written, .. attributing.GroupBy(a => a.AssemblyName ?? inputs.AssemblyName, StringComparer.Ordinal)
            .Select(g => SourceTypes.Attributing(inputs.ProjectPath, [.. g.Select(a => a.Attribute)], g.Key))];
        TypeSystem types = new(assemblies, code, inputs.AssemblyName, inputs.ImplicitUsings, implied, made, outside);
        if (XamlClasses(types) is { Count: > 0 } declared)
        {
            types = new TypeSystem(assemblies, [.. code, .. declared], inputs.AssemblyName, inputs.ImplicitUsings, implied, made, outside);
        }
        classes = ClassesSaid();
        return With(types);
    }

    /// <summary>The project after a XAML file changed: its types kept unless the files' classes changed.</summary>
    private XamlProject Remake() => built is null || ClassesSaid() != classes ? Make() : With(built.Types);

    private XamlProject With(TypeSystem types)
    {
        Dictionary<string, XamlFileSummary> own = new(files, StringComparer.Ordinal);
        IReadOnlyList<(string AssemblyName, string Folder)> beside = [.. referenced.Select(r => (r.AssemblyName, r.Folder))];
        IReadOnlySet<string> unread = new[] { inputs }.Concat(referenced).Where(p => p.ReadFor is null && !p.IsCSharp).Select(p => p.AssemblyName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, DateTime> built = lastBuilds.ToDictionary(b => b.Key.Name, b => b.Value, StringComparer.OrdinalIgnoreCase);
        XamlProject alone = new(inputs, types, Dialect, own, assets, themeKeys, beside) { LastBuilds = built, Unread = unread };
        return beside.Count == 0 ? alone : new XamlProject(inputs, types, Dialect, own, assets, themeKeys, beside) { Merged = MergedBy(alone), LastBuilds = built, Unread = unread };
    }

    /// <summary>The files of the projects referenced that the project's own include, and those they do in turn, each read from
    /// the disk once until it changes there.</summary>
    private Dictionary<string, XamlFileSummary> MergedBy(XamlProject project)
    {
        Dictionary<string, XamlFileSummary> found = new(StringComparer.Ordinal);
        Stack<string> included = new(files.Values.SelectMany(f => f.Includes));
        while (included.TryPop(out string? path))
        {
            if (found.ContainsKey(path) || project.IsOwn(path))
            {
                continue;
            }
            if (!theirs.TryGetValue(path, out XamlFileSummary? summary))
            {
                theirs[path] = summary = File.Exists(path)
                    ? Reading(() => XamlFileSummary.Of(path, XmlTree.Parse(ReadText(path)), project.ResolveSource)) : null;
            }
            if (summary is null)
            {
                continue;
            }
            found[path] = summary;
            foreach (string next in summary.Includes)
            {
                included.Push(next);
            }
        }
        return found;
    }

    /// <summary>Whether a XAML file is one of a project referenced that this one's resources are merged from, or would be were
    /// it there.</summary>
    public bool Merges(string path)
    {
        lock (gate)
        {
            return theirs.ContainsKey(path);
        }
    }

    /// <summary>What the XAML files say of their classes, to tell when the type system must be made again.</summary>
    private string ClassesSaid() =>
        string.Join('|', files.Values.Where(f => f.Class is not null).Select(f => $"{f.Path}:{f.Class}:{f.Root}").Order(StringComparer.Ordinal));

    /// <summary>The class each XAML file's <c>x:Class</c> names that no C# declares, where the dialect's compiler makes it
    /// (a XAML-only WPF control, MarkupCompile's class alone): a class of its root element's type, declared at its x:Class.</summary>
    private List<SourceTypes> XamlClasses(TypeSystem types)
    {
        List<SourceTypes> declared = [];
        if (!Dialect.MakesClasses)
        {
            return declared;
        }
        foreach (XamlFileSummary file in files.Values)
        {
            if (file.Class is not { Length: > 0 } name || file.ClassPlace is not { } place || types.Find(name) is not null
                || !name.Split('.').All(SyntaxFacts.IsValidIdentifier))
            {
                continue;
            }
            int dot = name.LastIndexOf('.');
            TypeRef? root = file.Root is { } element
                ? types.ClrNamespacesOf(element.Uri).Select(n => types.Find(n.Length > 0 ? $"{n}.{element.Name}" : element.Name)).OfType<ClrType>()
                    .Select(t => TypeRef.Named(t.FullName)).FirstOrDefault()
                : null;
            ClrType type = new(dot < 0 ? string.Empty : name[..dot], name[(dot + 1)..], ClrTypeKind.Class, new TypeOrigin(inputs.AssemblyName, null, place),
                _ => new ClrTypeDetails(root, [], [], [], IsAbstract: false, IsStatic: false, IsPublic: true, HasDefaultConstructor: true, []));
            declared.Add(SourceTypes.Declaring(file.Path, [type]));
        }
        return declared;
    }

    /// <summary>What a project's newest build holds that no file of its own folders declares (what its source generators and
    /// build steps made), types and members of its C#'s types, and assembly attributes, read as its C# is parsed: its internal
    /// ones too where they are the XAML's <paramref name="own"/> project's, each folder asked once whether it is the project's
    /// own; none without a build.</summary>
    private static MadeOutsideCode Beyond(ProjectInputs project, bool own, CSharpParseOptions parsing)
    {
        if (project.Builds() is not [{ } newest, ..] || (own ? AssemblyTypes.Own(newest) : AssemblyTypes.Get(newest)) is not { } assembly)
        {
            return MadeOutsideCode.None;
        }
        Dictionary<string, bool> folders = new(PathNames.Comparer);
        return assembly.MadeOutside(document => Path.GetDirectoryName(document) is { } folder
            && (folders.TryGetValue(folder, out bool known) ? known : folders[folder] = ProjectFolders.Holds(project.Folder, document)), parsing);
    }

    private void CollectReferences(ProjectInputs from, HashSet<string> seen)
    {
        foreach (string project in from.ProjectReferences)
        {
            if (!seen.Add(project) || !File.Exists(project))
            {
                continue;
            }
            ProjectInputs read = ProjectInputs.Read(project, dotnet, evaluations?.Invoke(project));
            referenced.Add(read);
            CollectReferences(read, seen);
        }
    }

    /// <summary>The keys a theme's compiled XAML holds: its string constants that read as resource keys; and those of the
    /// framework's theme files (<see cref="XamlDialect.ThemeFiles"/>).</summary>
    private static IReadOnlySet<string> ThemeKeys(IReadOnlyList<AssemblyTypes> assemblies, IEnumerable<string> files)
    {
        HashSet<string> keys = new(StringComparer.Ordinal);
        foreach (string file in files)
        {
            keys.UnionWith(ThemeFileKeys.Of(file));
        }
        foreach (AssemblyTypes assembly in assemblies)
        {
            if (!assembly.Name.Contains(".Themes.", StringComparison.Ordinal))
            {
                continue;
            }
            foreach (string value in assembly.Strings)
            {
                if (value.Length >= 3 && char.IsUpper(value[0]) && value.All(c => char.IsLetterOrDigit(c) || c is '.' or '_'))
                {
                    keys.Add(value);
                }
            }
        }
        return keys;
    }

    /// <summary>Whether a project's own folders hold a file of a dialect's XAML, by its name, read from the disk alone: one
    /// that holds none has no XAML to read. With the number of files looked at to find out.</summary>
    public static (bool Holds, int Walked) HoldsXaml(string projectPath)
    {
        int walked = 0;
        foreach (string file in ProjectFolders.Under(Path.GetDirectoryName(projectPath)!).SelectMany(f => ProjectInputs.FilesIn(f, "*")))
        {
            walked++;
            if (AvaloniaDialect.Instance.Extensions.Concat(WpfDialect.Instance.Extensions).Contains(Path.GetExtension(file).ToLowerInvariant()))
            {
                return (true, walked);
            }
        }
        return (false, walked);
    }

    /// <summary>Whether a XAML file of a project's own folders, as <paramref name="open"/> gives an open one's text, else as
    /// on disk, may use a C# symbol (<see cref="Features.CodeSymbol.MayBeIn"/>).</summary>
    public static bool XamlHolds(string projectPath, Features.CodeSymbol symbol, Func<string, string?> open) =>
        XamlIn(projectPath).Any(file => symbol.MayBeIn(open(file) ?? ReadText(file)));

    /// <summary>The XAML files of a project's own folders, whichever dialect it is of.</summary>
    public static IEnumerable<string> XamlIn(string projectPath)
    {
        HashSet<string> extensions = [.. AvaloniaDialect.Instance.Extensions, .. WpfDialect.Instance.Extensions];
        return ProjectFolders.Under(Path.GetDirectoryName(projectPath)!).SelectMany(f => ProjectInputs.FilesIn(f, "*")).Where(f => extensions.Contains(Path.GetExtension(f).ToLowerInvariant()));
    }

    /// <summary>The project's own XAML files: those in its own folders (<see cref="ProjectFolders.Under"/>).</summary>
    private IEnumerable<string> XamlFilesUnder(string folder) =>
        ProjectFolders.Under(folder).SelectMany(f => ProjectInputs.FilesIn(f, "*")).Where(f => Dialect.Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())
            && (PathNames.Relative(f, folder) is not { } within || !Dialect.LeavesOut(within)));

    private static string ReadText(string path)
    {
        try
        {
            return FileText.Load(path)?.Text ?? string.Empty;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }
}
