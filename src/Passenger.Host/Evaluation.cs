using System.Collections.Concurrent;
using Microsoft.Build.Construction;
using Microsoft.Build.Definition;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Evaluation.Context;
using Microsoft.Build.Exceptions;
using Passenger.Core;

namespace Passenger.Host;

/// <summary>MSBuild's own evaluation of projects (conditions, imports, wildcards, Directory.Build.props and central
/// package management all as a build sees them), many at once on one shared context. Every project's outer evaluation
/// comes first, in the order asked, so each shows as soon as it can; a multi-targeted project's frameworks, which cost it
/// as much again each and change little of what it shows, follow once every outer one is in.</summary>
internal static class Evaluation
{
    /// <summary>A missing or broken import is no failure, an unknown SDK is.</summary>
    internal const ProjectLoadSettings Settings = ProjectLoadSettings.IgnoreMissingImports | ProjectLoadSettings.IgnoreEmptyImports
        | ProjectLoadSettings.IgnoreInvalidImports | ProjectLoadSettings.RejectCircularImports
        | ProjectLoadSettings.DoNotEvaluateElementsWithFalseCondition | ProjectLoadSettings.FailOnUnresolvedSdk;

    /// <summary>What each web SDK sets true as it is imported.</summary>
    private static readonly string[] WebSdks =
        ["UsingMicrosoftNETSdkWeb", "UsingMicrosoftNETSdkRazor", "UsingMicrosoftNETSdkBlazorWebAssembly", "UsingMicrosoftNETSdkStaticWebAssets"];

    /// <summary>The most folders stamped for one project, so a wildcard over a folder of thousands is not walked at length.</summary>
    private const int FolderLimit = 20_000;

    /// <summary>Evaluates the projects asked, handing each over as it is done; cancelled, it starts no other project.</summary>
    public static void Run(EvaluateParams asked, Action<EvaluatedProject> evaluated, CancellationToken cancel)
    {
        using ProjectCollection collection = new(asked.Properties.ToDictionary(p => p.Key, p => p.Value), loggers: null, ToolsetDefinitionLocations.Default);
        EvaluationContext context = EvaluationContext.Create(EvaluationContext.SharingPolicy.Shared);
        ConcurrentDictionary<string, (EvaluatedProject Outer, IReadOnlyList<string> Frameworks)> targeted = new(PathNames.Comparer);
        // Each worker takes the next project in the order asked: the active file's first.
        ApartScheduler.ForEach("Passenger evaluator", [.. asked.Projects], 0, cancel, path =>
        {
            (EvaluatedProject outer, IReadOnlyList<string> frameworks) = Outer(path, collection, context, asked.Of(path));
            evaluated(outer);
            if (!outer.Complete)
            {
                targeted[path] = (outer, frameworks);
            }
        });
        List<(EvaluatedProject Outer, IReadOnlyList<string> Frameworks)> inOrder =
            [.. asked.Projects.Distinct(PathNames.Comparer).Where(targeted.ContainsKey).Select(p => targeted[p])];
        ApartScheduler.ForEach("Passenger evaluator", inOrder, 0, cancel,
            t => evaluated(Frameworks(t.Outer, t.Frameworks, collection, context, asked.Of(t.Outer.Path))));
    }

    /// <summary>A project's outer evaluation: all of it for a project with one framework (or none), and for a
    /// multi-targeted one what it shows until its frameworks are in.</summary>
    private static (EvaluatedProject Project, IReadOnlyList<string> Frameworks) Outer(string path, ProjectCollection collection, EvaluationContext context, IReadOnlyDictionary<string, string> properties)
    {
        // Stamped before they are read: whatever changes once evaluation has begun changes the stamps too.
        long began = DateTime.UtcNow.Ticks;
        Stamp file = Stamps.Project(path);
        IReadOnlyList<Stamp> folders = Walked(path);
        IReadOnlyList<Stamp> above = [.. LookedFor(path, null)];
        if (file.Ticks == 0)
        {
            return (new EvaluatedProject { Path = path, Problem = $"{path} does not exist", Inputs = [file] }, []);
        }
        Project? outer = null;
        try
        {
            outer = Load(path, collection, context, properties, null);
            IReadOnlyList<string> inner = FrameworksOf(outer);
            string single = UsesSdk(outer) ? outer.GetPropertyValue(MSBuildNames.TargetFramework) : NoSdkFramework(outer) ?? string.Empty;
            IReadOnlyList<string> frameworks = inner.Count > 0 ? inner : single.Length > 0 ? [single] : [];
            EvaluatedProject read = Read(path, [outer], frameworks, [null], file, folders, above) with { Complete = inner.Count == 0 };
            // A project of one framework names it itself, so what its versions are without it is asked, where one may turn on it.
            return (read.Complete && single.Length > 0 && read.Dependencies.Any(d => d.Central.Any(c => c.Scope == CentralScope.Apart))
                ? Scoped(read, WithoutFramework(path, collection, context, properties)) : read, frameworks);
        }
        catch (Exception error) when (error is InvalidProjectFileException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return (new EvaluatedProject { Path = path, Problem = error.Message, Inputs = Failed(path, file, error, above, began), Folders = folders }, []);
        }
        finally
        {
            if (outer is not null)
            {
                collection.UnloadProject(outer);
            }
        }
    }

    /// <summary>A multi-targeted project complete: each framework's evaluation, with what its outer one depended on.</summary>
    private static EvaluatedProject Frameworks(EvaluatedProject outer, IReadOnlyList<string> frameworks, ProjectCollection collection, EvaluationContext context, IReadOnlyDictionary<string, string> properties)
    {
        List<Project> loaded = [];
        try
        {
            foreach (string framework in frameworks)
            {
                loaded.Add(Load(outer.Path, collection, context, properties, framework));
            }
            EvaluatedProject inner = Read(outer.Path, loaded, frameworks, [.. frameworks], outer.Inputs[0], [], outer.Inputs);
            return Scoped(inner, outer.Dependencies.SelectMany(d => d.Central)) with
            {
                Inputs = [.. outer.Inputs.Concat(inner.Inputs).DistinctBy(s => s.Path, PathNames.Comparer)],
                Folders = [.. outer.Folders.Concat(inner.Folders).DistinctBy(s => s.Path, PathNames.Comparer)],
            };
        }
        catch (Exception error) when (error is InvalidProjectFileException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return outer with { Complete = true, Problem = error.Message };
        }
        finally
        {
            foreach (Project project in loaded)
            {
                collection.UnloadProject(project);
            }
        }
    }

    /// <summary>A project's central versions with those the framework decides told from the rest: one that is not the same
    /// <paramref name="without"/> a framework, or in every framework the project builds for.</summary>
    private static EvaluatedProject Scoped(EvaluatedProject project, IEnumerable<CentralVersion> without)
    {
        HashSet<CentralVersion> whole = [.. without.Select(Bare)];
        foreach (FrameworkDependencies each in project.Dependencies)
        {
            whole.IntersectWith(each.Central.Select(Bare));
        }
        return project with
        {
            Dependencies = [.. project.Dependencies.Select(d => d.Central.Count == 0 ? d
                : d with { Central = [.. d.Central.Select(c => whole.Contains(Bare(c)) ? c : c with { Scope = CentralScope.Framework })] })],
        };

        static CentralVersion Bare(CentralVersion version) => version with { Scope = default };
    }

    /// <summary>A project's central versions as they are with no framework set; none where it does not evaluate so.</summary>
    private static IReadOnlyList<CentralVersion> WithoutFramework(string path, ProjectCollection collection, EvaluationContext context, IReadOnlyDictionary<string, string> properties)
    {
        Project? bare = null;
        try
        {
            bare = Load(path, collection, context, properties, string.Empty);
            return Dependencies(bare, null, OutsideRoots(bare)).Central;
        }
        catch (Exception error) when (error is InvalidProjectFileException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return [];
        }
        finally
        {
            if (bare is not null)
            {
                collection.UnloadProject(bare);
            }
        }
    }

    /// <summary>One project read from its evaluations (its outer one, or each framework's), with its inputs: the project
    /// file stamped as it was read, the imports outside the SDK and package folders as each was read, what is looked for
    /// above it as <paramref name="above"/> stamped it before the read, and the folders its files come from.</summary>
    private static EvaluatedProject Read(string path, IReadOnlyList<Project> each, IReadOnlyList<string> frameworks, IReadOnlyList<string?> named, Stamp file, IReadOnlyList<Stamp> folders,
        IReadOnlyList<Stamp> above)
    {
        Project first = each[0];
        HashSet<string> excluded = OutsideRoots(first);
        List<EvaluatedItem> items = Items(each);
        // SpecFlow does not advertise its item type, and neither generator skips hidden items.
        string[] features = [.. each
            .SelectMany(p => p.GetItems(MSBuildNames.ReqnrollFeatureFile)
                .Concat(p.GetItems(MSBuildNames.ReqnrollFeatureFiles))
                .Concat(p.GetItems(MSBuildNames.SpecFlowFeatureFiles)))
            .Select(i => i.GetMetadataValue(MSBuildNames.FullPath))
            .Where(f => f.Length > 0)
            .Select(PathNames.Canonical)
            .Distinct(PathNames.Comparer)];
        bool unity = first.GetItems(MSBuildNames.ProjectCapability).Any(c => c.EvaluatedInclude.Equals(UnityArguments.Capability, StringComparison.OrdinalIgnoreCase));
        string? definition = unity ? UnityAssemblyDefinitions.Of(items) : null;
        bool classic = !UsesSdk(first) && (NoSdkFramework(first) is not null || DatabaseProjects.Is(path));
        return new EvaluatedProject
        {
            Path = path,
            AssemblyName = NonEmpty(first.GetPropertyValue(MSBuildNames.AssemblyName)),
            OutputType = NonEmpty(first.GetPropertyValue(MSBuildNames.OutputType)),
            TargetFrameworks = frameworks,
            IsTestProject = each.Any(p => p.GetPropertyValue(MSBuildNames.IsTestProject).Equals("true", StringComparison.OrdinalIgnoreCase)),
            UnityTests = unity && (first.GetPropertyValue(UnityAssemblyDefinitions.TestAssembly).Equals("true", StringComparison.OrdinalIgnoreCase)
                || definition is not null && UnityAssemblyDefinitions.FileHoldsTests(definition)),
            IsAspireHost = each.Any(p => AspireHosts.Is(p.GetPropertyValue(AspireHosts.Property), p.GetItems(MSBuildNames.PackageReference).Select(i => i.EvaluatedInclude))),
            IsWeb = each.Any(p => WebSdks.Any(sdk => p.GetPropertyValue(sdk).Equals("true", StringComparison.OrdinalIgnoreCase))),
            IsClassic = classic,
            Listed = classic ? ClassicPackages.Of(path) : [],
            Dependencies = [.. each.Select((p, i) => Dependencies(p, named[i], excluded))],
            Symbols = [.. each.Select(DefinedSymbols.Of).OfType<FrameworkSymbols>()],
            Items = items,
            HostOptions = first.GetItems(MSBuildNames.RuntimeHostConfigurationOption)
                .GroupBy(o => o.EvaluatedInclude, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last().GetMetadataValue(MSBuildNames.Value), StringComparer.Ordinal),
            Capabilities = [.. each.SelectMany(p => p.GetItems(MSBuildNames.ProjectCapability)).Select(c => c.EvaluatedInclude).Where(c => c.Trim().Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)],
            Imports = PathNames.HasExtension(path, [".vbproj"]) ? [.. first.GetItems(MSBuildNames.Import).Select(i => i.EvaluatedInclude).Distinct(StringComparer.OrdinalIgnoreCase)] : [],
            FeatureFiles = features,
            Properties = Carried(first, excluded),
            Inputs = Inputs(file, each, excluded, [.. Before(above, LookedFor(path, first)), .. ConfigsLookedFor(each), .. PackagesLookedFor(each), .. IncludedHeads(path, items),
                .. definition is null ? [] : new[] { Stamps.File(definition) }, .. classic ? ClassicPackages.FilesOf(path).Select(Stamps.File) : []]),
            Folders = Folders(path, folders, items.Select(i => i.Path).Concat(features)),
        };
    }

    /// <summary>The files evaluations of a project read, stamped, each once: the project file as it was read, the imports
    /// outside the SDK and package folders (<see cref="OutsideRoots"/>) as MSBuild read each (<see cref="Stamps.AsRead"/>),
    /// and <paramref name="also"/> (what else the caller read, and what it looks for above the project, <see cref="LookedFor"/>).</summary>
    internal static IReadOnlyList<Stamp> Inputs(Stamp file, IEnumerable<Project> evaluations, IReadOnlyCollection<string> outside, IEnumerable<Stamp> also) =>
        [file, .. evaluations
            .SelectMany(p => p.Imports.Select(i => i.ImportedProject))
            .DistinctBy(i => i.FullPath, PathNames.Comparer)
            .Where(i => !outside.Any(root => PathNames.IsUnder(i.FullPath, root)))
            .Select(i => Stamps.AsRead(i.FullPath, i.LastWriteTimeWhenRead))
            .Concat(also)
            .DistinctBy(s => s.Path, PathNames.Comparer)];

    /// <summary>What is looked for above a project as an evaluation found it, each file as <paramref name="before"/> stamped
    /// it before the read where it did: one that came, went or changed as the project was read stands no more.</summary>
    internal static IEnumerable<Stamp> Before(IReadOnlyList<Stamp> before, IEnumerable<Stamp> found) =>
        found.Select(stamp => before.FirstOrDefault(b => PathNames.Same(b.Path, stamp.Path)) ?? stamp);

    /// <summary>For a program, the heads of the C# files it includes, whose directives are its project's too; none for a
    /// project.</summary>
    internal static IEnumerable<Stamp> IncludedHeads(string path, IEnumerable<EvaluatedItem> items) => ProgramFiles.IsProgram(path)
        ? items.Where(i => i.Type == MSBuildNames.Compile && ProgramFiles.IsProgram(i.Path) && !PathNames.Same(i.Path, path)).Select(i => Stamps.Head(i.Path))
        : [];

    /// <summary>The folders a project's files come from, stamped: those under its own (<see cref="Walked"/>, stamped before
    /// it was evaluated), and the folder of each file it takes from elsewhere (../Shared/*.cs), not all under it: a file at
    /// the repository's top (a README packed with every project) would have the whole repository walked.</summary>
    internal static IReadOnlyList<Stamp> Folders(string path, IReadOnlyList<Stamp> walked, IEnumerable<string> files)
    {
        string own = Path.GetDirectoryName(path)!;
        return [.. walked, .. files
            .Where(f => !PathNames.IsUnder(f, own))
            .Select(f => Path.GetDirectoryName(f)!)
            .Distinct(PathNames.Comparer)
            .Where(d => !walked.Any(f => PathNames.Same(f.Path, d)) && Directory.Exists(d))
            .Select(Stamps.Folder)];
    }

    /// <summary>The frameworks a multi-targeted project's outer evaluation names (its TargetFrameworks, each once, letter case
    /// ignored), each evaluated on its own; none for an evaluation of one framework (TargetFramework set) or of none, and for a
    /// project of no SDK, which reads neither (<see cref="UsesSdk"/>).</summary>
    internal static IReadOnlyList<string> FrameworksOf(Project project) => project.GetPropertyValue(MSBuildNames.TargetFramework).Length > 0 || !UsesSdk(project) ? []
        : [.. project.GetPropertyValue(MSBuildNames.TargetFrameworks).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Whether a project's file names an SDK (its Project's Sdk, an Sdk element or an Import of one), whose targets
    /// read TargetFramework and TargetFrameworks; a project of none builds for its TargetFrameworkVersion alone.</summary>
    internal static bool UsesSdk(Project project) =>
        project.Xml.Sdk.Length > 0 || project.Xml.Children.OfType<ProjectSdkElement>().Any() || project.Xml.Imports.Any(i => i.Sdk.Length > 0);

    /// <summary>The one framework a project of no SDK builds for (<see cref="FrameworkNames.OfNoSdk"/>).</summary>
    private static string? NoSdkFramework(Project project) => FrameworkNames.OfNoSdk(project.GetPropertyValue(MSBuildNames.TargetFrameworkIdentifier),
        project.GetPropertyValue(MSBuildNames.TargetFrameworkVersion), project.GetPropertyValue(MSBuildNames.TargetFrameworkProfile));

    /// <summary>One evaluation of a project, of one framework when <paramref name="framework"/> is given.</summary>
    internal static Project Load(string path, ProjectCollection collection, EvaluationContext context, IReadOnlyDictionary<string, string> properties, string? framework)
    {
        Dictionary<string, string> global = new(properties, StringComparer.OrdinalIgnoreCase);
        if (framework is not null)
        {
            global[MSBuildNames.TargetFramework] = framework;
        }
        return WindowsTargeting.Load(given => VirtualProjects.Load(path, new ProjectOptions
        {
            GlobalProperties = given,
            ProjectCollection = collection,
            EvaluationContext = context,
            LoadSettings = Settings,
        }), global, collection);
    }

    private static string? NonEmpty(string value) => value.Length > 0 ? value : null;

    /// <summary>The carried properties (<see cref="CarriedProperties.Names"/>) that have a value, each with whether the
    /// element that last set it lies in the project's own files, outside the SDK and the package folders: the SDK turns
    /// EnableSdkContainerSupport on for every executable, which asks for nothing.</summary>
    private static Dictionary<string, EvaluatedProperty> Carried(Project project, HashSet<string> excluded)
    {
        Dictionary<string, EvaluatedProperty> carried = new(StringComparer.Ordinal);
        foreach (string name in CarriedProperties.Names)
        {
            if (project.GetProperty(name) is { EvaluatedValue.Length: > 0 } property)
            {
                string? file = property.Xml?.ContainingProject?.FullPath;
                bool own = file is { Length: > 0 } && !excluded.Any(root => PathNames.IsUnder(file, root));
                carried[name] = new EvaluatedProperty(property.EvaluatedValue, own);
            }
        }
        return carried;
    }

    /// <summary>A framework's packages, each with the version restore takes (its own, its VersionOverride, else under
    /// central package management its PackageVersion's), the projects it references, and the assemblies it references by
    /// itself, written in its own files (outside <paramref name="excluded"/>, the SDK and package folders).</summary>
    private static FrameworkDependencies Dependencies(Project project, string? framework, HashSet<string> excluded)
    {
        Dictionary<string, string> central = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, CentralVersion> own = new(StringComparer.OrdinalIgnoreCase);
        if (project.GetPropertyValue(CarriedProperties.ManagePackageVersionsCentrally).Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            string props = project.GetPropertyValue(CarriedProperties.DirectoryPackagesPropsPath);
            Dictionary<ProjectRootElement, Dictionary<string, int>> written = [];
            foreach (ProjectItem version in project.GetItems(MSBuildNames.PackageVersion))
            {
                string given = central[version.EvaluatedInclude] = version.GetMetadataValue(MSBuildNames.Version);
                // The element that gives the version, which may be an Update of another's.
                ProjectItemElement? by = version.GetMetadata(MSBuildNames.Version)?.Xml?.Parent as ProjectItemElement ?? version.Xml;
                if (by?.ContainingProject is { FullPath: { Length: > 0 } file } root && !excluded.Any(outside => PathNames.IsUnder(file, outside)))
                {
                    if (!written.TryGetValue(root, out Dictionary<string, int>? times))
                    {
                        written[root] = times = TimesWritten(root);
                    }
                    own[version.EvaluatedInclude] = new CentralVersion(version.EvaluatedInclude, given, PathNames.Same(file, props) ? null : file, by.Location.Line)
                    {
                        Scope = times.GetValueOrDefault(version.EvaluatedInclude) > 1 ? CentralScope.Apart : CentralScope.Every,
                    };
                }
                else
                {
                    own.Remove(version.EvaluatedInclude);
                }
            }
        }
        List<PackageDependency> packages = [.. project.GetItems(MSBuildNames.PackageReference)
            .Select(p => new PackageDependency(
                p.EvaluatedInclude,
                NonEmpty(p.GetMetadataValue(MSBuildNames.VersionOverride)) ?? NonEmpty(p.GetMetadataValue(MSBuildNames.Version)) ?? central.GetValueOrDefault(p.EvaluatedInclude),
                p.GetMetadataValue(MSBuildNames.IsImplicitlyDefined).Equals("true", StringComparison.OrdinalIgnoreCase)))
            .DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];
        List<string> projects = [.. project.GetItems(MSBuildNames.ProjectReference)
            .Select(r => NonEmpty(r.GetMetadataValue(ProgramFiles.RefMetadata)) ?? r.GetMetadataValue(MSBuildNames.FullPath)).Distinct(PathNames.Comparer)];
        List<string> shared = [.. project.GetItems(MSBuildNames.FrameworkReference).Select(r => r.EvaluatedInclude).Distinct(StringComparer.OrdinalIgnoreCase)];
        return new FrameworkDependencies(framework, packages, projects)
        {
            Central = [.. own.Values],
            AnalyzerProjects = [.. project.GetItems(MSBuildNames.ProjectReference)
                .Where(r => r.GetMetadataValue(MSBuildNames.OutputItemType).Split(';', StringSplitOptions.TrimEntries)
                    .Contains(MSBuildNames.Analyzer, StringComparer.OrdinalIgnoreCase))
                .Select(r => r.GetMetadataValue(MSBuildNames.FullPath)).Distinct(PathNames.Comparer)],
            FrameworkReferences = shared,
            TargetingPacks = TargetingPacks(project, shared),
            WindowsTargeting = WindowsTargeting.Given(project),
            TargetPath = NonEmpty(project.GetPropertyValue(CarriedProperties.TargetPath)),
            Assemblies = [.. project.GetItems(MSBuildNames.Reference)
                .Where(r => !r.GetMetadataValue(MSBuildNames.IsImplicitlyDefined).Equals("true", StringComparison.OrdinalIgnoreCase)
                    && r.Xml?.ContainingProject?.FullPath is { Length: > 0 } file && !excluded.Any(root => PathNames.IsUnder(file, root)))
                .Select(r => AssemblyOf(project, r)).DistinctBy(a => a.Name, StringComparer.OrdinalIgnoreCase)],
            NetFrameworkDesktop = project.GetPropertyValue(MSBuildNames.TargetFrameworkIdentifier) != FrameworkNames.NetFramework ? []
                : [.. project.GetItems(MSBuildNames.Reference).Select(r => AssemblyOf(project, r).Name).Select(FrameworkNames.DesktopOf).OfType<string>().Distinct()],
        };
    }

    /// <summary>How many elements of a file give each package a central version, whatever their conditions say.</summary>
    private static Dictionary<string, int> TimesWritten(ProjectRootElement file)
    {
        Dictionary<string, int> times = new(StringComparer.OrdinalIgnoreCase);
        foreach (ProjectItemElement element in file.AllChildren.OfType<ProjectItemElement>().Where(e => e.ItemType.Equals(MSBuildNames.PackageVersion, StringComparison.OrdinalIgnoreCase)))
        {
            foreach (string name in $"{element.Include};{element.Update}".Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                times[name] = times.GetValueOrDefault(name) + 1;
            }
        }
        return times;
    }

    /// <summary>The assembly a Reference names: by the file its HintPath names, else by its own path where it names a file
    /// (a .dll or .exe), else by its name alone.</summary>
    private static AssemblyDependency AssemblyOf(Project project, ProjectItem reference)
    {
        string include = reference.EvaluatedInclude.Trim();
        if (Path.GetExtension(include) is { } extension && (extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) || extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)))
        {
            string file = Path.GetFullPath(BuildReads.Separated(include), project.DirectoryPath);
            return new AssemblyDependency(Path.GetFileNameWithoutExtension(file), file);
        }
        string name = include.Split(',', 2)[0].Trim();
        string hint = reference.GetMetadataValue(MSBuildNames.HintPath).Trim();
        return new AssemblyDependency(name, hint.Length > 0 ? Path.GetFullPath(BuildReads.Separated(hint), project.DirectoryPath) : null);
    }

    /// <summary>The reference pack of each shared framework a project references, as the SDK picks it: the
    /// KnownFrameworkReference of that framework for the project's .NET version, its TargetingPackName and version.</summary>
    private static List<TargetingPack> TargetingPacks(Project project, IReadOnlyList<string> shared)
    {
        string version = project.GetPropertyValue(MSBuildNames.TargetFrameworkVersion);
        if (!project.GetPropertyValue(MSBuildNames.TargetFrameworkIdentifier).Equals(FrameworkNames.NetCoreApp, StringComparison.OrdinalIgnoreCase) || version.Length < 2)
        {
            return [];
        }
        string target = "net" + version.TrimStart('v', 'V');
        List<TargetingPack> packs = [];
        foreach (ProjectItem known in project.GetItems(MSBuildNames.KnownFrameworkReference))
        {
            if (shared.Contains(known.EvaluatedInclude, StringComparer.OrdinalIgnoreCase)
                && known.GetMetadataValue(MSBuildNames.TargetFramework).Equals(target, StringComparison.OrdinalIgnoreCase)
                && NonEmpty(known.GetMetadataValue(MSBuildNames.TargetingPackName)) is { } name && !packs.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                string pinned = known.GetMetadataValue(MSBuildNames.TargetingPackVersion);
                packs.Add(new TargetingPack(known.EvaluatedInclude, name, pinned.Length == 0 || pinned.StartsWith("**", StringComparison.Ordinal) ? null : pinned));
            }
        }
        return packs;
    }

    /// <summary>The project's files, every evaluation's, each once: of the file item types, a database project's own and
    /// those the project names as such, but those it hides (Visible false), each a shared project brings in naming its
    /// items file, and each a NuGet package's own build file names from that package's folder (<see cref="PackageLayout"/>)
    /// marked so, its Link only where the package placed it (<see cref="PlacedBy"/>).</summary>
    internal static List<EvaluatedItem> Items(IReadOnlyList<Project> evaluations)
    {
        List<EvaluatedItem> items = [];
        HashSet<(string, string)> seen = [];
        foreach (Project project in evaluations)
        {
            string[] packageFolders = [.. PackageFolders(project)];
            IReadOnlyList<string> its = DatabaseProjects.Is(project.FullPath) ? MSBuildNames.DatabaseItemTypes : [];
            IEnumerable<string> types = MSBuildNames.FileItemTypes.Concat(its).Concat(project.GetItems(MSBuildNames.AvailableItemName).Select(i => i.EvaluatedInclude)).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (string type in types)
            {
                foreach (ProjectItem item in project.GetItems(type))
                {
                    if (item.GetMetadataValue(MSBuildNames.Visible).Equals("false", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    string full = item.GetMetadataValue(MSBuildNames.FullPath);
                    if (full.Length == 0 || !seen.Add((type, full)))
                    {
                        continue;
                    }
                    string? from = item.Xml?.ContainingProject?.FullPath;
                    string? shared = from is not null && from.EndsWith(EvaluatedItem.SharedItemsExtension, StringComparison.OrdinalIgnoreCase) ? from : null;
                    string? packaged = from is null ? null
                        : packageFolders.Select(f => PackageLayout.VersionFolder(from, f)?.Folder).FirstOrDefault(p => p is not null && PathNames.IsUnder(full, p));
                    string? link = packaged is null || PlacedBy(item, packaged) ? NonEmpty(item.GetMetadataValue(MSBuildNames.Link)) : null;
                    items.Add(new EvaluatedItem(type, full, link, NonEmpty(item.GetMetadataValue(MSBuildNames.DependentUpon)), shared, packaged is not null,
                        // A .resx whose class MSBuild itself writes needs no other.
                        Tool: NonEmpty(item.GetMetadataValue(MSBuildNames.Generator)) is { } tool && item.GetMetadataValue(MSBuildNames.StronglyTypedLanguage).Length == 0
                            ? new ItemTool(tool, NonEmpty(item.GetMetadataValue(MSBuildNames.LastGenOutput)), NonEmpty(item.GetMetadataValue(MSBuildNames.CustomToolNamespace))) : null));
                }
            }
        }
        return items;
    }

    /// <summary>Whether a package's own build file placed its item (a canonical package version's folder): its Link, or the
    /// LinkBase the SDK makes a Link of, written there at any step of the metadata's making, so the Link the SDK gives
    /// every file from elsewhere by its name alone places nothing.</summary>
    private static bool PlacedBy(ProjectItem item, string package)
    {
        foreach (string name in (string[])[MSBuildNames.Link, MSBuildNames.LinkBase])
        {
            for (ProjectMetadata? step = item.GetMetadata(name); step is not null; step = step.Predecessor)
            {
                if (step.Xml?.ContainingProject?.FullPath is { } written && PathNames.IsUnder(written, package))
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>The NuGet package folders a project's restore takes packages from (its root and fallback folders), full.</summary>
    private static IEnumerable<string> PackageFolders(Project project) =>
        new[] { project.GetPropertyValue(CarriedProperties.NuGetPackageRoot) }
            .Concat(project.GetPropertyValue(CarriedProperties.NuGetPackageFolders).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(f => f.Length > 0 && Path.IsPathFullyQualified(f)).Select(f => Path.TrimEndingDirectorySeparator(Path.GetFullPath(f)));

    /// <summary>Where imports never change but with their versions, which the imports kept say: the .NET install (the
    /// SDK, its props and targets), the workloads' packs and manifests in the user's own folder where it installs them for
    /// each user (<see cref="WorkloadFolders"/>), the NuGet package folders, and Passenger's own files that every build of its
    /// reads (<see cref="MSBuildNames.NetFrameworkFolder"/>), beside the host's folder.</summary>
    internal static HashSet<string> OutsideRoots(Project project)
    {
        HashSet<string> roots = new(PathNames.Comparer);
        foreach (string property in new[] { "NetCoreRoot", "NetCoreTargetingPackRoot", "MSBuildBinPath", MSBuildNames.ExtensionsPath })
        {
            Add(project.GetPropertyValue(property));
        }
        roots.UnionWith(PackageFolders(project));
        Add(Path.Combine(Path.GetDirectoryName(typeof(Evaluation).Assembly.Location)!, "..", MSBuildNames.NetFrameworkFolder));
        string root = project.GetPropertyValue("NetCoreRoot");
        if (root.Length > 0 && Path.IsPathFullyQualified(root)
            && WorkloadFolders.Of(root, project.GetPropertyValue("NETCoreSdkVersion"), WorkloadFolders.CliHome(Environment.GetEnvironmentVariable)).UserLocal is { } own)
        {
            Add(Path.Combine(own, WorkloadFolders.Packs));
            Add(Path.Combine(own, WorkloadFolders.Manifests));
        }
        return roots;

        void Add(string folder)
        {
            if (folder.Length > 0 && Path.IsPathFullyQualified(folder))
            {
                roots.Add(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)));
            }
        }
    }

    /// <summary>The files MSBuild looks for from a project's folder up, by the property that names each and its default name;
    /// global.json, which no property names, gives the SDKs from the package folders their versions (msbuild-sdks).</summary>
    private static readonly (string? Property, string Name)[] Above =
    [
        ("_DirectoryBuildPropsFile", "Directory.Build.props"),
        ("_DirectoryBuildTargetsFile", "Directory.Build.targets"),
        ("_DirectoryPackagesPropsFile", "Directory.Packages.props"),
        (null, "global.json"),
    ];

    /// <summary>What would change a project's evaluation by coming or going, stamped (most as not there): each
    /// Directory.Build.props, .targets, Directory.Packages.props and global.json looked for from the project's folder up,
    /// as far as the first it finds, and the props and targets a restore writes for the project to import, with the packages'
    /// own those import. Without an evaluation (one that failed), by their default names and place.</summary>
    internal static IEnumerable<Stamp> LookedFor(string path, Project? evaluated)
    {
        string folder = Path.GetDirectoryName(path)!;
        foreach ((string? property, string name) in Above)
        {
            string named = property is not null && evaluated?.GetPropertyValue(property) is { Length: > 0 } given ? given : name;
            for (string? at = folder; at is not null; at = Path.GetDirectoryName(at))
            {
                Stamp stamp = Stamps.File(Path.Combine(at, named));
                yield return stamp;
                if (stamp.Length >= 0)
                {
                    break;
                }
            }
        }
        string restored = evaluated?.GetPropertyValue("MSBuildProjectExtensionsPath") is { Length: > 0 } written && Path.IsPathFullyQualified(written)
            ? written
            : Path.Combine(folder, "obj");
        string file = evaluated?.GetPropertyValue("MSBuildProjectFile") is { Length: > 0 } projectFile ? projectFile : Path.GetFileName(path);
        foreach (string generated in RestoredIn(restored, file))
        {
            yield return Stamps.File(generated);
            foreach (string gone in Gone(generated, evaluated))
            {
                yield return Stamps.Presence(gone, there: false);
            }
        }
    }

    /// <summary>The props and targets a restore writes for a project to import, by the folder it keeps them in and its file's name: an older
    /// project's may go to a folder of their own there (<see cref="MSBuildNames.RestoredApart"/>).</summary>
    internal static IEnumerable<string> RestoredIn(string extensions, string file) =>
        ((string[])[extensions, Path.Combine(extensions, MSBuildNames.RestoredApart)]).SelectMany(at => (string[])[Path.Combine(at, file + ".nuget.g.props"), Path.Combine(at, file + ".nuget.g.targets")]);

    /// <summary>The packages' build files that the props or targets a restore <paramref name="generated"/> import and that are
    /// not there, their packages gone from the package folders: a restore brings them again with the generated file as it was.</summary>
    private static IEnumerable<string> Gone(string generated, Project? evaluated) =>
        (evaluated?.Imports.FirstOrDefault(i => PathNames.Same(i.ImportedProject.FullPath, generated)).ImportedProject?.Imports ?? [])
            .Select(import => evaluated!.ExpandString(import.Project))
            .Where(path => Path.IsPathFullyQualified(path) && !File.Exists(path));

    /// <summary>The .editorconfig and .globalconfig files the evaluations looked for from the folder of each source up, each
    /// stamped by whether it found one there, whose EditorConfigFiles the compiler and the language server are given: one
    /// coming or going changes those, where an edit of one is read by whoever reads it.</summary>
    internal static IEnumerable<Stamp> ConfigsLookedFor(IEnumerable<Project> evaluations)
    {
        foreach (Project project in evaluations)
        {
            HashSet<string> found = new(project.GetItems(MSBuildNames.EditorConfigFiles).Select(i => i.EvaluatedInclude), PathNames.Comparer);
            foreach (ProjectItem looked in project.GetItems("PotentialEditorConfigFiles").Concat(project.GetItems("GlobalAnalyzerConfigFiles")))
            {
                yield return Stamps.Presence(looked.EvaluatedInclude, found.Contains(looked.EvaluatedInclude));
            }
        }
    }

    /// <summary>What an older project (<see cref="UsesSdk"/>) looks for in the packages folder of its packages.config, or wherever
    /// else its text leads, stamped by whether it was there: the libraries its references' hint paths name and the build files
    /// it imports where they exist. A restore brings them with every file the project reads as it was.</summary>
    internal static IEnumerable<Stamp> PackagesLookedFor(IEnumerable<Project> evaluations)
    {
        foreach (Project project in evaluations.Where(p => !UsesSdk(p)))
        {
            IEnumerable<string> hinted = project.GetItems(MSBuildNames.Reference).Select(r => r.GetMetadataValue(MSBuildNames.HintPath));
            IEnumerable<string> imported = project.Xml.Imports.Where(i => i.Condition.Contains("Exists", StringComparison.OrdinalIgnoreCase)).Select(i => project.ExpandString(i.Project));
            foreach (string named in hinted.Concat(imported).Where(n => n.Length > 0 && !n.Contains('*')))
            {
                string path = Path.GetFullPath(BuildReads.Separated(named), project.DirectoryPath);
                yield return Stamps.Presence(path, File.Exists(path));
            }
        }
    }

    /// <summary>What an evaluation that failed read, so a fix to it has the project evaluated again: the project file, the
    /// file MSBuild names as broken (stamped since the read <paramref name="began"/>), and what it looks for above the project
    /// as <paramref name="above"/> stamped it before the read.</summary>
    internal static IReadOnlyList<Stamp> Failed(string path, Stamp file, Exception error, IReadOnlyList<Stamp> above, long began)
    {
        List<Stamp> read = [file];
        if (error is InvalidProjectFileException { ProjectFile: { Length: > 0 } broken } && !PathNames.Same(broken, path))
        {
            read.Add(Stamps.Since(broken, began));
        }
        return [.. read.Concat(above).DistinctBy(s => s.Path, PathNames.Comparer)];
    }

    /// <summary>Every folder under a project's that a wildcard would enter, stamped: each once whatever links reach it, and
    /// none a link goes up to (<see cref="PathNames.FoldersUnder"/>), the nearest first up to the limit, several read at once.
    /// A program's own folder alone, which its project takes nothing from unless its directives name it.</summary>
    internal static IReadOnlyList<Stamp> Walked(string path)
    {
        string folder = Path.GetDirectoryName(path)!;
        return ProgramFiles.IsProgram(path) ? [Stamps.Folder(folder)]
            : [.. PathNames.FoldersUnder(folder, sub => Stamps.Counts(sub, folder: true)).Take(FolderLimit).AsParallel().AsOrdered().Select(Stamps.Folder)];
    }
}
