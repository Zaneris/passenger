using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;
using Passenger.Packages;
using Passenger.Xaml.Metadata;

namespace Passenger.Xaml.Projects;

/// <summary>What MSBuild's evaluation says of where a project's restore and build put things, wherever its obj and output
/// folders were moved: its assets file, the package folder it restores into, the version it takes of each package (central
/// versions included), the assembly its build makes, and what its C# is parsed with.</summary>
public sealed record ProjectEvaluation(string? AssetsFile, string? PackageRoot, IReadOnlyDictionary<string, string> Versions, string? TargetPath = null)
{
    /// <summary>What its C# files are parsed with: the preprocessor symbols and C# version it compiles them with; null for
    /// none known.</summary>
    public CSharpParseOptions? Parsing { get; init; }

    /// <summary>The target framework chosen of a multi-targeted project's, as the project names it: the one its XAML is read
    /// against (<see cref="Parsing"/> is that framework's); null for a project of one.</summary>
    public string? TargetFramework { get; init; }

    /// <summary>The target framework whose build its XAML is previewed from (<see cref="TargetPath"/> is that framework's):
    /// the one chosen where Passenger runs it; null for a project of one.</summary>
    public string? PreviewFramework { get; init; }

    /// <summary>The reference pack of each shared framework that framework references, as the SDK names it.</summary>
    public IReadOnlyList<ReferencePack> Packs { get; init; } = [];

    /// <summary>The C# its design-time builds wrote under its intermediate output for it to compile, which its own folders
    /// leave out: the AssemblyInfo.cs MSBuild writes of its AssemblyAttribute items among them.</summary>
    public IReadOnlyList<string> Made { get; init; } = [];
}

/// <summary>A shared framework's reference pack as the SDK names it (<c>Microsoft.Android.Ref.37</c> for
/// <c>Microsoft.Android</c>), and its version, null for one a workload installs.</summary>
public sealed record ReferencePack(string Framework, string Name, string? Version);

/// <summary>What a project's XAML is compiled against, read without MSBuild: the assemblies its restore resolved
/// (<c>project.assets.json</c>: each package's compile assets, the framework's reference pack), its project references,
/// its own C# files and the usings its SDK adds to them, and the items a dialect reads from its project file
/// (Avalonia's <c>AvaloniaResource</c>). A project not yet restored has no assemblies until it is.</summary>
public sealed record ProjectInputs(
    string ProjectPath,
    string AssemblyName,
    string? TargetFramework,
    IReadOnlyList<string> References,
    IReadOnlyList<string> ProjectReferences,
    IReadOnlyList<string> SourceFiles,
    IReadOnlyList<string> ImplicitUsings,
    string? AssetsFile,
    IReadOnlyList<string> Packages)
{
    public string Folder => Path.GetDirectoryName(ProjectPath)!;

    /// <summary>Whether its code is C#, which is read as it stands: a site's where it holds no file of Visual Basic.</summary>
    public bool IsCSharp => Site is { } site ? !site.HoldsBasic : ProjectPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase);

    /// <summary>What a web site of no project file is read with (<see cref="OfSite"/>); null for a project.</summary>
    public SiteInputs? Site { get; init; }

    /// <summary>The assembly ASP.NET compiles a site's App_Code into, by which its pages name what is there.</summary>
    private const string SiteAssembly = "App_Code";

    /// <summary>A web site of no project file, by its Web.config: the reference assemblies of the .NET Framework it names, those in its
    /// Bin, and its own C#, App_Code's and its pages', as it stands.</summary>
    public static ProjectInputs OfSite(string configPath)
    {
        string folder = Path.GetDirectoryName(configPath)!;
        string? named = null;
        try
        {
            named = Pages.PageConfig.Read(File.ReadAllText(configPath), folder, folder)?.TargetFramework;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Read again as it is written; a site that names none is 4.0's.
        }
        string framework = "net" + (named ?? "4.0").Replace(".", string.Empty, StringComparison.Ordinal);
        IReadOnlyList<string> bin = BinOf(folder);
        IReadOnlyList<string>? restored = RestoredFramework(folder, framework);
        return new ProjectInputs(configPath, SiteAssembly, framework, [.. restored ?? WindowsFramework(), .. bin], [], SourceFilesOf(folder), [], null, [])
        {
            Site = new SiteInputs(BinStamp(bin), ProjectFolders.Under(folder).Any(f => FilesIn(f, "*.vb").Count > 0))
            {
                Lacks = restored is null ? NetFrameworkBuilds.Referenced.FirstOrDefault(f => Ordered(f) >= Ordered(framework)) ?? NetFrameworkBuilds.Referenced[^1] : null,
            },
        };
    }

    /// <summary>Whether a site has other assemblies than as it was read, which no watcher tells: its Bin's, or .NET Framework's, which a
    /// restore brought since. False for a project.</summary>
    public bool IsBehindBin => Site is { } site && (BinStamp(BinOf(Folder)) != site.Bin || site.Lacks is not null && RestoredFramework(Folder, TargetFramework!) is not null);

    private static IReadOnlyList<string> BinOf(string folder)
    {
        try
        {
            string[] bins = [.. Directory.EnumerateDirectories(folder).Where(d => Path.GetFileName(d).Equals("bin", StringComparison.OrdinalIgnoreCase))];
            List<string> found = [.. bins.SelectMany(d => FilesIn(d, "*.dll")).Order(StringComparer.Ordinal)];
            // One that isn't there yet, by where Visual Studio copies it from (Vendor.dll.refresh), which it does as the site is built.
            foreach (string refresh in bins.SelectMany(d => FilesIn(d, "*.dll.refresh")).Order(StringComparer.Ordinal))
            {
                string name = Path.GetFileNameWithoutExtension(refresh);
                if (!found.Any(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase)) && File.ReadAllText(refresh).Trim('\0', '\r', '\n', ' ') is { Length: > 0 } from
                    && Path.GetFullPath(Path.Combine(folder, from.Replace('\\', Path.DirectorySeparatorChar))) is var assembly && FoundPaths.Askable(assembly) && File.Exists(assembly))
                {
                    found.Add(PathNames.Canonical(assembly));
                }
            }
            return found;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static string BinStamp(IEnumerable<string> bin) => string.Join('|', bin.Select(f => $"{f}:{FileStamp.Of(f)}"));

    /// <summary>The reference assemblies of the .NET Framework a site is compiled for, which a restore put in the package cache: its
    /// version's or the nearest after it; null where none is there. None of an older version, which lacks what the site may use.</summary>
    private static IReadOnlyList<string>? RestoredFramework(string folder, string framework)
    {
        string cache = NuGetSettings.PackageCache(folder);
        int asked = Ordered(framework);
        try
        {
            foreach (string name in NetFrameworkBuilds.Referenced.Where(f => Ordered(f) >= asked))
            {
                string package = Path.Combine(cache, (NetFrameworkBuilds.ReferencesPackage + name).ToLowerInvariant());
                foreach (string version in Directory.Exists(package) ? VersionOrder.NewestFirst(Directory.EnumerateDirectories(package)) : [])
                {
                    string assemblies = Path.Combine(version, "build", FrameworkNames.NetFramework, FrameworkNames.NetFrameworkVersion(name)!);
                    if (Directory.Exists(assemblies))
                    {
                        return [.. FilesIn(assemblies, "*.dll"), .. FilesIn(Path.Combine(assemblies, "Facades"), "*.dll")];
                    }
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // As a cache that holds none.
        }
        return null;
    }

    /// <summary>On Windows, the assemblies of the .NET Framework that is part of it, by which a site is read until a restore brings its
    /// version's; none elsewhere.</summary>
    private static IEnumerable<string> WindowsFramework()
    {
        if (!OperatingSystem.IsWindows())
        {
            return [];
        }
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows), runtime = FrameworkRuntimes.Version4;
        return ((string[])["Framework64", "Framework"]).Select(bits => Path.Combine(windows, "Microsoft.NET", bits, runtime)).Where(Directory.Exists).Take(1)
            .SelectMany(d => FilesIn(d, "System*.dll").Append(Path.Combine(d, "mscorlib.dll")));
    }

    /// <summary>A .NET Framework's short name as a number that orders it: 480 of net48, 472 of net472.</summary>
    private static int Ordered(string framework) => int.TryParse(framework.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out int digits)
        ? digits < 10 ? digits * 100 : digits < 100 ? digits * 10 : digits : 0;

    /// <summary>Whether it is built for .NET Framework, as its restore or, for one of the format from before the SDK, its project
    /// file says.</summary>
    public bool IsNetFramework => TargetFramework is { } framework ? FrameworkNames.IsNetFramework(framework) : PropertyValue(MSBuildNames.TargetFrameworkVersion) is not null
        || PropertyValue(MSBuildNames.TargetFramework) is { } named && FrameworkNames.IsNetFramework(named);

    /// <summary>Whether the project references a package, by its id.</summary>
    public bool Uses(string package) => Packages.Contains(package, StringComparer.OrdinalIgnoreCase);

    /// <summary>The version of each package its restore resolved, by id.</summary>
    public IReadOnlyDictionary<string, string> PackageVersions { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The assembly the project's build makes, as MSBuild's evaluation names it; null without one.</summary>
    public string? TargetPath { get; init; }

    /// <summary>What its C# files are parsed with, as MSBuild's evaluation gives it (<see cref="ProjectEvaluation.Parsing"/>);
    /// null without one.</summary>
    public CSharpParseOptions? Parsing { get; init; }

    /// <summary>The target framework chosen of a multi-targeted project's (<see cref="ProjectEvaluation.TargetFramework"/>),
    /// whose restore it is read from; null for a project of one.</summary>
    public string? ChosenFramework { get; init; }

    /// <summary>The target framework whose build alone is previewed (<see cref="ProjectEvaluation.PreviewFramework"/>); null
    /// for a project of one.</summary>
    public string? PreviewFramework { get; init; }

    /// <summary>The C# its builds write for it to compile outside its own folders (<see cref="ProjectEvaluation.Made"/>).</summary>
    public IReadOnlyList<string> Made { get; init; } = [];

    /// <summary>Where each package its restore resolved is, by id: the folder of its version in the package cache.</summary>
    public IReadOnlyDictionary<string, string> PackageFolders { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The shared frameworks its restore says it references, a profile's own name kept
    /// (<c>Microsoft.NETCore.App</c>, <c>Microsoft.WindowsDesktop.App.WPF</c>), and WPF's or Windows Forms' where its project
    /// references .NET Framework's assembly of it, as one of the format from before the SDK does.</summary>
    public IReadOnlyList<string> FrameworkReferences { get; init; } = [];

    /// <summary>The project a library's own XAML is read for (<see cref="Library"/>), whose restore resolved the library;
    /// null for a project's own XAML.</summary>
    public string? ReadFor { get; init; }

    /// <summary>A library's own XAML (<paramref name="assembly"/>'s, its files kept in <paramref name="folder"/>: a theme's,
    /// from its Source Link), read as this project references it: against this project's assemblies, the library's among
    /// them, with no project file, C# or projects of its own; null where this project references no assembly of that name.</summary>
    public ProjectInputs? Library(string assembly, string folder) => References.Any(r => Names(r, assembly))
        ? this with
        {
            ProjectPath = Path.Combine(folder, assembly + ".csproj"),
            AssemblyName = assembly,
            ProjectReferences = [],
            SourceFiles = [],
            ImplicitUsings = [],
            Made = [],
            TargetPath = null,
            Parsing = null,
            ReadFor = ProjectPath,
        }
        : null;

    /// <summary>The library's own assembly among the references a library's XAML is read against (<see cref="Library"/>);
    /// null for a project's own XAML.</summary>
    public string? LibraryAssembly => ReadFor is null ? null : References.FirstOrDefault(r => Names(r, AssemblyName));

    /// <summary>Whether a reference is an assembly of a name, by its file's.</summary>
    private static bool Names(string reference, string assembly) => string.Equals(Path.GetFileNameWithoutExtension(reference), assembly, StringComparison.OrdinalIgnoreCase);

    /// <summary>A property as the project sets it: its own file's, else the nearest Directory.Build.props' above it in the
    /// person's folders (<see cref="FoldersUp"/>); null when neither sets it plainly (without other properties in it), and
    /// for a library's own XAML, which has no project file here.</summary>
    public string? PropertyValue([IdentifierOf(typeof(MSBuildNames))] string name)
    {
        if (ReadFor is not null)
        {
            return null;
        }
        if (Property(Load(ProjectPath), name) is { } own)
        {
            return own;
        }
        foreach (string at in FoldersUp.From(Folder))
        {
            if (FoldersUp.Found(at, "Directory.Build.props") is { } props && File.Exists(props))
            {
                return Property(Load(props), name);
            }
        }
        return null;
    }

    /// <summary>Reads a project's inputs; <paramref name="dotnet"/> is where the .NET that builds it keeps its packs, whose
    /// <c>packs/</c> hold the framework's reference assemblies, its own folder's and, where it installs workloads for each
    /// user, the user's own, and <paramref name="evaluation"/> what MSBuild's evaluation says of where its restore and build
    /// put things, when there is one, which is taken before what the folders suggest.</summary>
    public static ProjectInputs Read(string projectPath, WorkloadFolders? dotnet, ProjectEvaluation? evaluation = null)
    {
        string folder = Path.GetDirectoryName(projectPath)!;
        XDocument? project = Load(projectPath);
        string assemblyName = Property(project, MSBuildNames.AssemblyName) ?? Path.GetFileNameWithoutExtension(projectPath);
        string? assets = evaluation?.AssetsFile is { Length: > 0 } evaluated && File.Exists(evaluated) ? evaluated : FindAssets(projectPath);
        List<string> references = [];
        List<string> projectReferences = [];
        List<string> packages = [];
        string? framework = null;
        string? chosen = evaluation?.TargetFramework;
        PackagePlaces places = new();
        Assets? read = assets is null ? null : ReadAssets(assets, chosen, places);
        if (read is not null)
        {
            framework = read.Framework;
            references.AddRange(read.Compile);
            projectReferences.AddRange(read.Projects.Select(p => Path.Combine(folder, p)).Where(FoundPaths.Askable).Select(PathNames.Canonical).Distinct(PathNames.Comparer));
            packages.AddRange(read.Packages);
            foreach (string shared in read.FrameworkReferences)
            {
                // The SDK's own name for the framework's pack where the evaluation gives it, a workload's (Microsoft.Android.Ref.37) included.
                ReferencePack? named = evaluation?.Packs.FirstOrDefault(p => string.Equals(p.Framework, shared, StringComparison.OrdinalIgnoreCase));
                string pack = named?.Name ?? PackOf(shared, read);
                references.AddRange(FrameworkAssemblies(dotnet, read, pack, named?.Version, ProfileOf(shared, pack), places));
            }
            references.AddRange(NetFrameworkAssemblies(read, places));
        }
        references.AddRange(Elements(project, MSBuildNames.Reference).Select(r => ProjectItems.Value(r, MSBuildNames.HintPath)).OfType<string>()
            .Select(hint => ProjectItems.PathOf(folder, hint)).OfType<ItemPath>().Where(p => !p.Glob && FoundPaths.Askable(p.Path) && File.Exists(p.Path)).Select(p => p.Path));
        // The project file's own references, should the project not be restored yet.
        foreach (XElement reference in Elements(project, MSBuildNames.ProjectReference))
        {
            if (reference.Attribute("Include")?.Value is { Length: > 0 } include && ProjectItems.PathOf(folder, include) is { Glob: false } named && FoundPaths.Askable(named.Path)
                && PathNames.Canonical(named.Path) is var full && !projectReferences.Contains(full, PathNames.Comparer))
            {
                projectReferences.Add(full);
            }
        }
        Dictionary<string, string> versions = read is null ? new(StringComparer.OrdinalIgnoreCase) : new(read.Versions, StringComparer.OrdinalIgnoreCase);
        foreach (XElement package in Elements(project, MSBuildNames.PackageReference))
        {
            if (package.Attribute("Include")?.Value is not { Length: > 0 } id)
            {
                continue;
            }
            if (!packages.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                packages.Add(id);
            }
            if (ProjectItems.Value(package, MSBuildNames.Version) is { Length: > 0 } version)
            {
                versions.TryAdd(id, version.Trim());
            }
        }
        foreach ((string id, string version) in evaluation?.Versions ?? new Dictionary<string, string>())
        {
            if (!packages.Contains(id, StringComparer.OrdinalIgnoreCase))
            {
                packages.Add(id);
            }
            versions.TryAdd(id, version);
        }
        Dictionary<string, string> folders = read is null ? new(StringComparer.OrdinalIgnoreCase) : new(read.Folders, StringComparer.OrdinalIgnoreCase);
        FindInCache(folders, versions, [evaluation?.PackageRoot, .. read?.PackageFolders ?? []], folder, places);
        // Two profiles of one framework (WPF's and Windows Forms') share its pack.
        return new ProjectInputs(projectPath, assemblyName, framework, [.. references.Distinct(StringComparer.Ordinal)], projectReferences, SourceFilesOf(folder),
            ImplicitUsingsOf(assets, framework, assemblyName), assets, packages)
        {
            PackageVersions = versions,
            PackageFolders = folders,
            TargetPath = evaluation?.TargetPath is { Length: > 0 } built ? built : null,
            Parsing = evaluation?.Parsing,
            FrameworkReferences = [.. read?.FrameworkReferences ?? [], .. Elements(project, MSBuildNames.Reference)
                .Select(r => FrameworkNames.DesktopOf((r.Attribute("Include")?.Value ?? string.Empty).Split(',')[0].Trim())).OfType<string>()],
            ChosenFramework = chosen,
            PreviewFramework = evaluation?.PreviewFramework,
            Made = evaluation?.Made ?? [],
        };
    }

    /// <summary>The folder of each package the restore's assets did not place, at the version the project takes, from the
    /// first package folder that holds it, the package cache the project's folder restores into last: what a project with
    /// no assets to read, or assets Passenger could not find, has; each asked of the disk only where <paramref name="places"/>
    /// lets it.</summary>
    private static void FindInCache(Dictionary<string, string> folders, IReadOnlyDictionary<string, string> versions, IEnumerable<string?> roots, string folder,
        PackagePlaces places)
    {
        List<string> looked = [.. roots.OfType<string>().Where(r => r.Length > 0 && places.Askable(r)).Distinct(PathNames.Comparer)];
        bool cached = false;
        foreach ((string id, string version) in versions)
        {
            // A range or a floating version names no one folder.
            if (folders.ContainsKey(id) || version.IndexOfAny(['*', '[', '(', ',', '$']) >= 0)
            {
                continue;
            }
            // Read only once a package is still to be found, as reading it reads the folder's configs.
            if (!cached)
            {
                cached = true;
                if (NuGetSettings.PackageCache(folder) is { Length: > 0 } cache && places.Askable(cache) && !looked.Contains(cache, PathNames.Comparer))
                {
                    looked.Add(cache);
                }
            }
            if (looked.Select(p => Path.Combine(p, id.ToLowerInvariant(), version.ToLowerInvariant())).Where(places.Askable).FirstOrDefault(Directory.Exists) is { } found)
            {
                folders[id] = found;
            }
        }
    }

    /// <summary>The files an item type of the project file includes (<c>AvaloniaResource</c>), its globs expanded and its
    /// removes taken away, as paths from the project's folder with forward slashes.</summary>
    public IReadOnlyList<string> Items(string itemType)
    {
        XDocument? project = Load(ProjectPath);
        Dictionary<string, string> included = new(StringComparer.Ordinal);
        foreach (XElement item in Elements(project, itemType))
        {
            foreach (ItemPath include in Named(item.Attribute("Include")?.Value))
            {
                foreach ((string name, string path) in Found(include))
                {
                    included.TryAdd(name, path);
                }
            }
            foreach (ItemPath remove in Named(item.Attribute("Remove")?.Value).Select(Canonical))
            {
                foreach (string name in included.Where(i => ItemPaths.Matches(remove, i.Value, PathNames.CaseIgnoredIn)).Select(i => i.Key).ToList())
                {
                    included.Remove(name);
                }
            }
        }
        return [.. included.Keys.Order(StringComparer.Ordinal)];
    }

    /// <summary>The paths a value of the project file names from its folder, those MSBuild expands left out.</summary>
    private static IEnumerable<ItemPath> Named(string? value) => ItemPaths.Parts(value).Select(p => ItemPaths.Read(p.Replace('\\', '/'))).OfType<ItemPath>();

    /// <summary>A path from the project's folder made canonical, as a walk names the files it finds.</summary>
    private ItemPath Canonical(ItemPath written) => Path.Combine(Folder, written.Path) is var full && FoundPaths.Askable(full)
        ? written with { Path = PathNames.Canonical(full) }
        : written with { Path = full };

    /// <summary>The files a path from the project's folder names (<c>Assets/**</c>, <c>Assets/*.png</c>) as MSBuild names
    /// them, each with its canonical path: a plain name as written, a glob's folder as written and what its wildcards found
    /// as the disk names it, in the folders a project's wildcards enter (<see cref="ProjectFolders.Enters"/>).</summary>
    private IEnumerable<(string Name, string Path)> Found(ItemPath written)
    {
        ItemPath whole = Canonical(written);
        if (!FoundPaths.Askable(whole.Path))
        {
            yield break;
        }
        if (!written.Glob)
        {
            if (File.Exists(whole.Path))
            {
                yield return (written.Whole, whole.Path);
            }
            yield break;
        }
        string head = written.Path.Length == 0 ? string.Empty : $"{written.Path}/";
        foreach (string file in PathNames.FilesUnder(whole.Path, ProjectFolders.Enters).SelectMany(f => f.Files))
        {
            if (ItemPaths.Matches(whole, file, PathNames.CaseIgnoredIn))
            {
                yield return (head + PathNames.Relative(file, whole.Path), file);
            }
        }
    }

    private static XDocument? Load(string path)
    {
        try
        {
            return XDocument.Load(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return null;
        }
    }

    private static IEnumerable<XElement> Elements(XDocument? project, string name) =>
        project?.Descendants().Where(e => e.Name.LocalName == name) ?? [];

    private static string? Property(XDocument? project, string name) =>
        Elements(project, name).Select(e => e.Value.Trim()).LastOrDefault(v => v.Length > 0 && !v.Contains("$(", StringComparison.Ordinal));

    /// <summary>The project's <c>project.assets.json</c>: in its <c>obj/</c>, or under an artifacts folder above it in the
    /// person's folders (<c>UseArtifactsOutput</c>'s <c>artifacts/obj/&lt;project&gt;/</c>, <see cref="FoldersUp"/>).</summary>
    public static string? FindAssets(string projectPath)
    {
        if (NamedPaths.IsUnasked(projectPath))
        {
            return null;
        }
        string folder = Path.GetDirectoryName(projectPath)!;
        string own = Path.Combine(folder, "obj", "project.assets.json");
        if (File.Exists(own))
        {
            return own;
        }
        string name = Path.GetFileNameWithoutExtension(projectPath);
        foreach (string at in FoldersUp.From(folder))
        {
            if (FoldersUp.Found(at, Path.Combine("artifacts", "obj", name, "project.assets.json")) is { } artifacts && File.Exists(artifacts))
            {
                return artifacts;
            }
        }
        return null;
    }

    private sealed record Assets(string Framework, List<string> Compile, List<string> Projects, List<string> FrameworkReferences, List<string> Packages,
        Dictionary<string, string> Versions, Dictionary<string, string> Folders)
    {
        /// <summary>The package folders the restore used, nearest first.</summary>
        public IReadOnlyList<string> PackageFolders { get; init; } = [];

        /// <summary>The packs the restore downloaded rather than found beside the SDK, by id and version
        /// (<c>Microsoft.WindowsDesktop.App.Ref</c> on a system without it).</summary>
        public IReadOnlyList<(string Id, string Version)> Downloads { get; init; } = [];
    }

    /// <summary>The restore's assets for one target: the framework chosen (<paramref name="chosen"/>, as the project names it)
    /// where the restore has it, else its first target without a runtime, which is what the project compiles against.</summary>
    private static Assets? ReadAssets(string path, string? chosen, PackagePlaces places)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            using JsonDocument json = JsonDocument.Parse(stream);
            JsonElement root = json.RootElement;
            if (JsonMembers.Object(root, "targets") is not { } targets || JsonMembers.Object(root, "libraries") is not { } libraries)
            {
                return null;
            }
            IReadOnlyList<JsonProperty> frameworks = JsonMembers.Properties(JsonMembers.Object(root, "project"), "frameworks");
            JsonProperty[] bare = [.. targets.EnumerateObject().Where(t => !t.Name.Contains('/', StringComparison.Ordinal) && t.Value.ValueKind == JsonValueKind.Object)];
            if (bare.Length == 0)
            {
                return null;
            }
            int index = chosen is null ? -1 : Array.FindIndex(bare, t => Names(t.Name, chosen));
            // A target the restore names by its long name (.NETCoreApp,Version=v10.0) is the project's framework in the same place.
            int place = chosen is null ? -1 : IndexOf(frameworks, f => Names(f.Name, chosen) || Names(JsonMembers.Text(f.Value, "targetAlias") ?? string.Empty, chosen));
            if (index < 0 && place >= 0 && frameworks.Count == bare.Length)
            {
                index = place;
            }
            JsonProperty target = bare[Math.Max(index, 0)];
            // Its frameworkReferences and downloads, in the project's entry for the same framework.
            int entry = index < 0 ? 0 : place >= 0 ? place : frameworks.Count == bare.Length ? index : 0;
            JsonElement? framed = entry < frameworks.Count ? frameworks[entry].Value : null;
            string framework = FrameworkNames.Short(target.Name);
            // Each place it names is asked of the disk only where it may be (PackagePlaces), as the file may be another machine's.
            string[] packageFolders = [.. JsonMembers.Properties(root, "packageFolders").Select(f => f.Name).Where(places.Askable)];
            List<string> compile = [];
            List<string> projects = [];
            List<string> packages = [];
            Dictionary<string, string> versions = new(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> found = new(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty library in target.Value.EnumerateObject())
            {
                string type = JsonMembers.Text(library.Value, "type") ?? string.Empty;
                if (JsonMembers.Object(libraries, library.Name) is not { } described)
                {
                    continue;
                }
                string relative = JsonMembers.Text(described, "path") ?? string.Empty;
                if (type == "project")
                {
                    if (JsonMembers.Text(described, "msbuildProject") is { } projectFile)
                    {
                        projects.Add(projectFile.Replace('\\', '/'));
                    }
                    continue;
                }
                string[] idAndVersion = library.Name.Split('/');
                packages.Add(idAndVersion[0]);
                if (idAndVersion.Length > 1)
                {
                    versions[idAndVersion[0]] = idAndVersion[1];
                }
                if (packageFolders.Select(f => Path.Combine(f, relative)).Where(places.Askable).FirstOrDefault(Directory.Exists) is { } inCache)
                {
                    found[idAndVersion[0]] = inCache;
                }
                foreach (JsonProperty asset in JsonMembers.Properties(library.Value, "compile"))
                {
                    if (!asset.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    foreach (string packageFolder in packageFolders)
                    {
                        string full = Path.Combine(packageFolder, relative, asset.Name);
                        if (places.Askable(full) && File.Exists(full))
                        {
                            compile.Add(full);
                            break;
                        }
                    }
                }
            }
            List<string> frameworkReferences = [.. JsonMembers.Properties(framed, "frameworkReferences").Select(f => f.Name)];
            List<(string, string)> downloads = [];
            foreach (JsonElement dependency in JsonMembers.Items(framed, "downloadDependencies"))
            {
                if (JsonMembers.Text(dependency, "name") is { } name && JsonMembers.Text(dependency, "version") is { } bounds)
                {
                    downloads.Add((name, bounds.Trim('[', ']', '(', ')').Split(',')[0].Trim()));
                }
            }
            return new Assets(framework, compile, projects, frameworkReferences, packages, versions, found) { PackageFolders = packageFolders, Downloads = downloads };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }

        static bool Names(string name, string framework) =>
            name.Equals(framework, StringComparison.OrdinalIgnoreCase) || FrameworkNames.Short(name).Equals(framework, StringComparison.OrdinalIgnoreCase);
    }

    private static int IndexOf(IReadOnlyList<JsonProperty> properties, Func<JsonProperty, bool> match)
    {
        for (int i = 0; i < properties.Count; i++)
        {
            if (match(properties[i]))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>The reference pack of a shared framework by its name, where no evaluation names it: a pack the restore
    /// downloaded that the name is a profile of (<c>Microsoft.Windows.SDK.NET.Ref.Windows</c>'s is
    /// <c>Microsoft.Windows.SDK.NET.Ref</c>); a profile shares its framework's (<c>Microsoft.WindowsDesktop.App.WPF</c>'s is
    /// <c>Microsoft.WindowsDesktop.App.Ref</c>).</summary>
    private static string PackOf(string framework, Assets read) =>
        read.Downloads.Select(d => d.Id).FirstOrDefault(id => ProfileOf(framework, id) is not null)
        ?? (FrameworkNames.IsWindowsDesktop(framework) ? FrameworkNames.WindowsDesktop : framework) + ".Ref";

    /// <summary>The profile of its pack a shared framework is, as its name goes on from the pack's (<c>Windows</c> of
    /// <c>Microsoft.Windows.SDK.NET.Ref.Windows</c>); null for a framework the pack serves whole.</summary>
    private static string? ProfileOf(string framework, string pack) =>
        framework.Length > pack.Length + 1 && framework.StartsWith(pack, StringComparison.OrdinalIgnoreCase) && framework[pack.Length] == '.' ? framework[(pack.Length + 1)..] : null;

    /// <summary>A reference pack's assemblies: the pack the restore downloaded (its <c>ref/&lt;target&gt;/</c>, else what its
    /// <c>data/FrameworkList.xml</c> lists for <paramref name="profile"/>, as the Windows SDK's projection is laid out), else
    /// the SDK's own (<c>packs/Microsoft.NETCore.App.Ref/10.0.x/ref/net10.0/</c>, in any of <paramref name="dotnet"/>'s
    /// folders, the user's own first), at the version the SDK names, else the newest of the target's major version, else
    /// the newest of any. A target's platform is not part of the pack's folder.</summary>
    private static IEnumerable<string> FrameworkAssemblies(WorkloadFolders? dotnet, Assets read, string pack, string? version, string? profile, PackagePlaces places)
    {
        string target = FrameworkNames.VersionOf(read.Framework) is { Major: >= 5 } net ? string.Create(CultureInfo.InvariantCulture, $"net{net.Major}.{net.Minor}") : read.Framework;
        foreach ((string id, string downloaded) in read.Downloads.Where(d => string.Equals(d.Id, pack, StringComparison.OrdinalIgnoreCase)))
        {
            foreach (string folder in read.PackageFolders)
            {
                string root = Path.Combine(folder, id.ToLowerInvariant(), downloaded.ToLowerInvariant());
                if (!places.Askable(root))
                {
                    continue;
                }
                string reference = Path.Combine(root, "ref", target);
                if (Directory.Exists(reference))
                {
                    return Directory.EnumerateFiles(reference, "*.dll");
                }
                if (Listed(root, profile) is { Count: > 0 } listed)
                {
                    return listed;
                }
            }
        }
        if (dotnet is null)
        {
            return [];
        }
        int? major = FrameworkNames.Major(target);
        IEnumerable<string> packs = dotnet.Under(WorkloadFolders.Packs).Select(folder => Path.Combine(folder, pack)).Where(Directory.Exists);
        List<(string Version, string Folder)> versions = [.. VersionOrder.NewestFirst(packs.SelectMany(Directory.EnumerateDirectories)).Select(d => (Version: Path.GetFileName(d), Folder: d))];
        // The version the SDK names first; a workload's pack, versioned by the platform's own numbers, at its newest.
        IEnumerable<(string Version, string Folder)> named = version is null ? [] : versions.Where(v => string.Equals(v.Version, version, StringComparison.OrdinalIgnoreCase));
        foreach ((_, string folder) in named.Concat(versions.Where(v => major is not null && VersionOrder.Major(v.Version) == major)).Concat(versions))
        {
            string reference = Path.Combine(folder, "ref", target);
            if (Directory.Exists(reference))
            {
                return Directory.EnumerateFiles(reference, "*.dll");
            }
            // A target newer than the pack: its newest framework's folder.
            string? newest = Directory.Exists(Path.Combine(folder, "ref")) ? Directory.EnumerateDirectories(Path.Combine(folder, "ref")).Order(StringComparer.Ordinal).LastOrDefault() : null;
            if (newest is not null)
            {
                return Directory.EnumerateFiles(newest, "*.dll");
            }
        }
        return [];
    }

    /// <summary>.NET Framework's reference assemblies for a target of it, WPF's and Windows Forms' among them: those the
    /// restore brought (<c>Microsoft.NETFramework.ReferenceAssemblies.net48</c>), as a package's or, for a project of the format
    /// from before the SDK, as a download; none for .NET's targets, or before the restore.</summary>
    private static IEnumerable<string> NetFrameworkAssemblies(Assets read, PackagePlaces places)
    {
        if (FrameworkNames.NetFrameworkVersion(read.Framework) is not { } version)
        {
            return [];
        }
        IEnumerable<string> packages = read.Folders.Where(f => IsNetFramework(f.Key)).Select(f => f.Value)
            .Concat(read.Downloads.Where(d => IsNetFramework(d.Id)).SelectMany(d => read.PackageFolders.Select(f => Path.Combine(f, d.Id.ToLowerInvariant(), d.Version.ToLowerInvariant()))));
        return packages.Select(p => Path.Combine(p, "build", FrameworkNames.NetFramework, version)).FirstOrDefault(f => places.Askable(f) && Directory.Exists(f)) is { } folder
            ? [.. FilesIn(folder, "*.dll"), .. FilesIn(Path.Combine(folder, "Facades"), "*.dll")] : [];

        static bool IsNetFramework(string package) => package.StartsWith("Microsoft.NETFramework.ReferenceAssemblies.", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The managed assemblies a pack's <c>data/FrameworkList.xml</c> lists, of a profile where one is named, that are
    /// in the pack; none for a pack that lists none.</summary>
    private static IReadOnlyList<string> Listed(string pack, string? profile)
    {
        XDocument? list = Load(Path.Combine(pack, "data", "FrameworkList.xml"));
        return list is null ? [] : [.. Elements(list, "File")
            .Where(f => f.Attribute("Type")?.Value == "Managed" && (profile is null || (f.Attribute("Profile")?.Value ?? string.Empty).Split(';').Contains(profile, StringComparer.OrdinalIgnoreCase)))
            .Select(f => f.Attribute("Path")?.Value).OfType<string>()
            .Select(p => Path.Combine(pack, p.Replace('/', Path.DirectorySeparatorChar))).Where(File.Exists)];
    }

    /// <summary>The project's builds of the framework previewed, newest first: in the evaluated output path, its own bin/ or an
    /// artifacts folder above it, each with its dependencies file beside it (.NET Framework's builds, an .exe among them, have
    /// none), none a reference assembly.</summary>
    public IReadOnlyList<string> Builds()
    {
        string? chosen = PreviewFramework;
        bool netFramework = chosen is null ? IsNetFramework : FrameworkNames.IsNetFramework(chosen);
        string[] names = netFramework ? [AssemblyName + ".exe", AssemblyName + ".dll"] : [AssemblyName + ".dll"];
        List<string> found = [];
        if (TargetPath is { } evaluated && File.Exists(evaluated))
        {
            found.Add(evaluated);
        }
        string bin = Path.Combine(Folder, "bin");
        if (Directory.Exists(bin))
        {
            found.AddRange(names.SelectMany(name => BuiltIn(bin, name)).Where(f => chosen is null || InFolderOf(f, chosen, bin)));
        }
        string project = Path.GetFileNameWithoutExtension(ProjectPath);
        foreach (string at in FoldersUp.From(Folder))
        {
            if (FoldersUp.Found(at, Path.Combine("artifacts", "bin", project)) is { } artifacts && Directory.Exists(artifacts))
            {
                found.AddRange(names.SelectMany(name => BuiltIn(artifacts, name)).Where(f => chosen is null || InFolderOf(f, chosen, artifacts)));
                break;
            }
        }
        return [.. found.Where(f => netFramework || File.Exists(Path.ChangeExtension(f, ".deps.json"))).OrderByDescending(File.GetLastWriteTimeUtc)];
    }

    /// <summary>The assemblies of a name a folder of builds holds at any depth, but reference assemblies, in a ref folder below
    /// it: one above it, as a person names theirs, says nothing of a build.</summary>
    public static IEnumerable<string> BuiltIn(string output, string name) =>
        Directory.EnumerateFiles(output, name, SearchOption.AllDirectories).Where(f => PathNames.Relative(f, output)?.Split('/').Contains("ref") != true);

    /// <summary>Whether a C# file is one of the project's own, as <see cref="SourceFiles"/> reads them, there now or not.</summary>
    public bool Compiles(string path) => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && ProjectFolders.Holds(Folder, path);

    /// <summary>The project's own C# files: those in its own folders (<see cref="ProjectFolders.Under"/>).</summary>
    private static List<string> SourceFilesOf(string folder) => [.. ProjectFolders.Under(folder).SelectMany(f => FilesIn(f, "*.cs"))];

    /// <summary>A folder's files a pattern names, none for a folder that cannot be read.</summary>
    internal static IReadOnlyList<string> FilesIn(string folder, string pattern)
    {
        try
        {
            return [.. Directory.EnumerateFiles(folder, pattern)];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>The usings the SDK writes into the project's <c>GlobalUsings.g.cs</c> beside its assets file, read as the
    /// project's own C# is: the one in a folder of the framework read (<paramref name="framework"/>) first; none while it
    /// cannot be read (a build writing it again, a clean taking it away), the project's next read taking them.</summary>
    private static IReadOnlyList<string> ImplicitUsingsOf(string? assets, string? framework, string assemblyName)
    {
        if (assets is null || Path.GetDirectoryName(assets) is not { } obj || !Directory.Exists(obj))
        {
            return [];
        }
        try
        {
            string[] written = [.. Directory.EnumerateFiles(obj, "*.GlobalUsings.g.cs", SearchOption.AllDirectories)];
            string? generated = written.FirstOrDefault(f => framework is not null && InFolderOf(f, framework, obj)) ?? written.FirstOrDefault();
            return generated is null ? [] : SourceTypes.Read(generated, File.ReadAllText(generated), assemblyName, CSharpParseOptions.Default).GlobalUsings;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Whether a build's file lies in a folder of a target framework's under <paramref name="within"/>: <c>net10.0/</c>,
    /// or an artifacts folder's <c>debug_net10.0/</c>, letter case ignored.</summary>
    public static bool InFolderOf(string file, string framework, string within)
    {
        for (string? folder = Path.GetDirectoryName(file); folder is { Length: > 0 } && PathNames.IsUnder(folder, within); folder = Path.GetDirectoryName(folder))
        {
            string name = Path.GetFileName(folder);
            if (name.Equals(framework, StringComparison.OrdinalIgnoreCase) || name.EndsWith("_" + framework, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>What a web site of no project file is read with beside a project's inputs: its Bin as it was read
/// (<see cref="ProjectInputs.IsBehindBin"/>), and whether it holds Visual Basic, which isn't read.</summary>
public sealed record SiteInputs(string Bin, bool HoldsBasic)
{
    /// <summary>The framework (net48) whose reference assemblies no restore has brought yet, by which its controls are known; null once
    /// they are there.</summary>
    public string? Lacks { get; init; }
}
