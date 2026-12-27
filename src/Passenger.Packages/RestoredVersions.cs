using System.Text.Json;
using Passenger.Core;

namespace Passenger.Packages;

/// <summary>A package a project gets through another package or a project it references, never naming it itself: the
/// version its restore resolved for a framework (null for a project of one), and what brings it in, each package the
/// project names and each project it references whose dependencies reach it.</summary>
public sealed record TransitiveUse(string? Framework, string Version, IReadOnlyList<string> BroughtBy);

/// <summary>A package another depends on, as a framework's restore resolved it: the range the one depending on it asks
/// for, as the assets file writes it, and the version resolved.</summary>
public sealed record RestoredDependency(string Id, string Asked, string Version)
{
    /// <summary>Whether the version resolved is other than the least the range asks for, as when another package or the
    /// project asks for a newer one.</summary>
    public bool Differs => VersionRange.Parse(Asked) is { Min: { } least } && VersionOrder.Instance.Compare(least, Version) != 0;

    /// <summary>The range asked for in brief, beside a version: "≥ 1.0.0", "= 1.0.0", else as the assets file writes it.</summary>
    public string AskedBriefly => VersionRange.Parse(Asked) switch
    {
        { IsExact: true, Min: { } only } => $"= {only}",
        { Min: { } least, MinIncluded: true, Max: null, Floating: false } => $"≥ {least}",
        _ => Asked,
    };

    /// <summary>The range asked for in words: "1.0.0 or later", "exactly 1.0.0", else as the assets file writes it.</summary>
    public Words AskedSaid => VersionRange.Parse(Asked) switch
    {
        { IsExact: true, Min: { } only } => NuGetWords.VersionExactly(Words.Verbatim(only)),
        { Min: { } least, MinIncluded: true, Max: null, Floating: false } => NuGetWords.VersionOrLater(Words.Verbatim(least)),
        _ => Words.Verbatim(Asked),
    };
}

/// <summary>A package's version a restore resolved, the assemblies of it that run, each by its path in the package's folder,
/// and what brings it in, none for one the project names.</summary>
public sealed record PackageAssemblies(string Id, string Version, IReadOnlyList<string> Files, IReadOnlyList<string> BroughtBy);

/// <summary>The package versions a project's restore resolved, as its project.assets.json says them: for each target
/// framework, by the name the project gives it (its alias in TargetFrameworks), each package's version, and what each
/// package and project there depends on, so what the project gets only through another is known.</summary>
public sealed class RestoredVersions
{
    private readonly Dictionary<string, Framework> byFramework;

    private RestoredVersions(Dictionary<string, Framework> byFramework) => this.byFramework = byFramework;

    public static RestoredVersions None { get; } = new(new Dictionary<string, Framework>(StringComparer.OrdinalIgnoreCase));

    /// <summary>The version of a package a framework's restore resolved (a project of one framework names none); null where
    /// it resolved none.</summary>
    public string? Of(string? framework, string id) => Named(framework)?.Packages.GetValueOrDefault(id);

    /// <summary>The versions of a package the frameworks' restores resolved, however the project came by it.</summary>
    public IEnumerable<string> VersionsOf(string id) => byFramework.Values.Select(f => f.Packages.GetValueOrDefault(id)).OfType<string>();

    /// <summary>Whether any framework's restore resolved a package, however the project came by it.</summary>
    public bool Holds(string id) => byFramework.Values.Any(f => f.Packages.ContainsKey(id));

    /// <summary>Whether it is a restore's word, not none for a project not restored or a file that does not read.</summary>
    public bool IsRead => byFramework.Count > 0;

    /// <summary>Whether another package, or a project referenced, brings a package in, in any framework's restore, whether the
    /// project names it too or not.</summary>
    public bool BroughtIn(string id) => byFramework.Values.Any(f => f.Dependencies.Concat(f.Projects)
        .Any(by => !by.Key.Equals(id, StringComparison.OrdinalIgnoreCase) && by.Value.Contains(id, StringComparer.OrdinalIgnoreCase)));

    /// <summary>The package a restore gives an assembly of the name to compile against (a compile asset's file named so),
    /// whichever framework's; null where none does.</summary>
    public string? PackageCompiling(string assembly) =>
        byFramework.Values.Select(f => f.Compiled.GetValueOrDefault(assembly)).FirstOrDefault(id => id is not null);

    /// <summary>The packages a framework's restore resolved, with their versions (a project of one framework names none).</summary>
    public IReadOnlyDictionary<string, string> All(string? framework) => Named(framework)?.Packages ?? new Dictionary<string, string>();

    /// <summary>The packages a package depends on in a framework's restore (a project of one framework names none), each
    /// with the range it asks for and the version resolved, in the order the assets file lists them: none for a package it
    /// did not resolve, and none for a dependency it resolved as a project.</summary>
    public IReadOnlyList<RestoredDependency> DependenciesOf(string? framework, string id) =>
        Named(framework) is { } restored && restored.Asked.TryGetValue(id, out (string Id, string Asked)[]? asked)
            ? [.. asked.Where(a => restored.Packages.ContainsKey(a.Id)).Select(a => new RestoredDependency(a.Id, a.Asked, restored.Packages[a.Id]))]
            : [];

    /// <summary>The packages each framework's restore resolved that the project names in none of its references, by
    /// package, each framework's use (its name null where the project has one), what brings each in sorted.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<TransitiveUse>> Transitive()
    {
        Dictionary<string, List<TransitiveUse>> found = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string name, Framework framework) in byFramework)
        {
            foreach ((string id, SortedSet<string> by) in framework.Reached())
            {
                (found.TryGetValue(id, out List<TransitiveUse>? uses) ? uses : found[id] = []).Add(
                    new TransitiveUse(byFramework.Count == 1 ? null : name, framework.Packages[id], [.. by]));
            }
        }
        return found.ToDictionary(p => p.Key, p => (IReadOnlyList<TransitiveUse>)p.Value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The packages with no native library for a runtime identifier (<see cref="NativeLibraries"/>), in each
    /// framework's restore, by the restore's word alone.</summary>
    public IReadOnlyList<MissingNative> WithoutNative(string runtime)
    {
        List<MissingNative> found = [];
        foreach ((string name, Framework framework) in byFramework)
        {
            string[] missing = [.. NativeLibraries.Missing(framework.Natives, runtime)];
            Dictionary<string, SortedSet<string>> reached = missing.Length == 0 ? [] : framework.Reached();
            found.AddRange(missing.Select(id => new MissingNative(byFramework.Count == 1 ? null : name, id, framework.Packages[id], [.. reached.GetValueOrDefault(id) ?? []])));
        }
        return found;
    }

    /// <summary>The packages each framework's restore runs assemblies of, with those files as the package's folder holds them
    /// and what brings in one the project doesn't name.</summary>
    public IReadOnlyList<PackageAssemblies> Assemblies()
    {
        List<PackageAssemblies> found = [];
        foreach (Framework framework in byFramework.Values)
        {
            Dictionary<string, SortedSet<string>> reached = framework.Reached();
            found.AddRange(framework.Assemblies.Select(a => new PackageAssemblies(a.Key, framework.Packages[a.Key], a.Value, [.. reached.GetValueOrDefault(a.Key) ?? []])));
        }
        return found;
    }

    private Framework? Named(string? framework) =>
        framework is not null ? byFramework.GetValueOrDefault(framework) : byFramework.Count == 1 ? byFramework.Values.First() : null;

    /// <summary>An assets file's targets read (a runtime's own targets passed over); none where it does not read as one.</summary>
    public static RestoredVersions Read(Stream assets)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(assets);
            JsonElement root = read.RootElement;
            if (JsonMembers.Object(root, "targets") is not { } targets)
            {
                return None;
            }
            // A target is named as its framework's key under project.frameworks: its targetAlias, and the packages named there.
            Dictionary<string, string> aliases = new(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, HashSet<string>> named = new(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty framework in JsonMembers.Properties(JsonMembers.Object(root, "project"), "frameworks"))
            {
                aliases[framework.Name] = JsonMembers.Text(framework.Value, "targetAlias") is { Length: > 0 } alias ? alias : framework.Name;
                named[framework.Name] = new HashSet<string>(JsonMembers.Properties(framework.Value, "dependencies").Select(d => d.Name), StringComparer.OrdinalIgnoreCase);
            }
            Dictionary<string, Framework> found = new(StringComparer.OrdinalIgnoreCase);
            foreach (JsonProperty target in targets.EnumerateObject().Where(t => !t.Name.Contains('/', StringComparison.Ordinal) && t.Value.ValueKind == JsonValueKind.Object))
            {
                Framework framework = new(named.GetValueOrDefault(target.Name) ?? []);
                foreach (JsonProperty library in target.Value.EnumerateObject())
                {
                    if (library.Name.Split('/', 2) is [{ Length: > 0 } id, { Length: > 0 } version]
                        && JsonMembers.Value(library.Value, "type") is { ValueKind: JsonValueKind.String } type)
                    {
                        string[] dependencies = [.. JsonMembers.Properties(library.Value, "dependencies").Select(d => d.Name)];
                        if (type.ValueEquals("package"))
                        {
                            framework.Packages[id] = version;
                            // A folder's placeholder (_._) says the framework gives that assembly itself.
                            foreach (string asset in JsonMembers.Properties(library.Value, "compile").Select(c => c.Name).Where(c => c.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                            {
                                framework.Compiled.TryAdd(Path.GetFileNameWithoutExtension(asset), id);
                            }
                            if (JsonMembers.Properties(library.Value, "runtime").Select(r => r.Name).Where(r => r.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToArray() is { Length: > 0 } run)
                            {
                                framework.Assemblies[id] = run;
                            }
                            if (NativesOf(library.Value) is { } natives)
                            {
                                framework.Natives[id] = natives;
                            }
                            framework.Dependencies[id] = dependencies;
                            framework.Asked[id] = [.. JsonMembers.Properties(library.Value, "dependencies")
                                .Select(d => (d.Name, d.Value.ValueKind == JsonValueKind.String ? d.Value.GetString() ?? string.Empty : string.Empty))];
                        }
                        else if (type.ValueEquals("project"))
                        {
                            framework.Projects[id] = dependencies;
                        }
                    }
                }
                found[aliases.GetValueOrDefault(target.Name) ?? target.Name] = framework;
            }
            return new RestoredVersions(found);
        }
        catch (JsonException)
        {
            // A restore being written, or a file that is no assets file: nothing said.
            return None;
        }
    }

    /// <summary>The native files a package's restore lists for single systems; null for a package with none.</summary>
    private static NativeAssets? NativesOf(JsonElement library)
    {
        List<(string Runtime, string Path)> files = [];
        bool managed = JsonMembers.Properties(library, "compile").Concat(JsonMembers.Properties(library, "runtime")).Any(asset => !NativeLibraries.IsPlaceholder(asset.Name));
        foreach (JsonProperty asset in JsonMembers.Properties(library, "runtimeTargets"))
        {
            if (JsonMembers.Text(asset.Value, "assetType") == "native")
            {
                files.Add((JsonMembers.Text(asset.Value, "rid") ?? string.Empty, asset.Name));
            }
            else
            {
                managed |= JsonMembers.Text(asset.Value, "assetType") == "runtime" && !NativeLibraries.IsPlaceholder(asset.Name);
            }
        }
        return files.Count == 0 ? null : new NativeAssets(files, managed);
    }

    /// <summary>One framework's restore: its packages' versions, what each package and each referenced project depends on
    /// (a package's with the range it asks for), the packages the project names, and the assemblies its packages give.</summary>
    private sealed class Framework(HashSet<string> named)
    {
        public Dictionary<string, string> Packages { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string[]> Dependencies { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, (string Id, string Asked)[]> Asked { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string[]> Projects { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Each assembly a package gives to compile against, by its file's name, with the package.</summary>
        public Dictionary<string, string> Compiled { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Each package that gives assemblies to run, with those.</summary>
        public Dictionary<string, string[]> Assemblies { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Each package with native files for single systems, with those.</summary>
        public Dictionary<string, NativeAssets> Natives { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Each package the project does not name, with what brings it in: a package it names, or a project it
        /// references (one no other referenced project depends on), whose dependencies reach it.</summary>
        public Dictionary<string, SortedSet<string>> Reached()
        {
            Dictionary<string, SortedSet<string>> reached = new(StringComparer.OrdinalIgnoreCase);
            HashSet<string> under = new(Projects.Values.SelectMany(d => d), StringComparer.OrdinalIgnoreCase);
            IEnumerable<string> roots = Packages.Keys.Where(named.Contains).Concat(Projects.Keys.Where(p => !under.Contains(p)));
            foreach (string root in roots)
            {
                HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase) { root };
                Stack<string> next = new(Of(root));
                while (next.TryPop(out string? id))
                {
                    if (!seen.Add(id))
                    {
                        continue;
                    }
                    if (Packages.ContainsKey(id) && !named.Contains(id))
                    {
                        (reached.TryGetValue(id, out SortedSet<string>? by) ? by : reached[id] = new SortedSet<string>(StringComparer.OrdinalIgnoreCase)).Add(root);
                    }
                    foreach (string dependency in Of(id))
                    {
                        next.Push(dependency);
                    }
                }
            }
            return reached;
        }

        private string[] Of(string id) => Dependencies.GetValueOrDefault(id) ?? Projects.GetValueOrDefault(id) ?? [];
    }
}
