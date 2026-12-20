using System.Collections.Concurrent;
using System.Xml;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Evaluation.Context;
using Microsoft.Build.Exceptions;
using Microsoft.Build.Execution;
using Passenger.Core;

namespace Passenger.Host;

/// <summary>What a build of a project reads, as its evaluations with the build's global properties can say, and what it
/// makes, with each project it references in turn (every framework of one, with those properties but the framework, and the
/// configuration and platform the build tells it a reference is mapped to, as a reference is built). A build that reads
/// more than its evaluations show is said as such: a project not SDK-style C#, a target or build event of the project's
/// own, a response file, a reference given other properties. Evaluated afresh each time, every file stamped before the
/// build it comes before; several projects asked at once share their evaluations, each project they reach evaluated once,
/// side by side.</summary>
internal static class BuildReads
{
    /// <summary>A reference's metadata that builds it with other global properties than its evaluation here has.</summary>
    private static readonly string[] Reglobalizing = ["SetConfiguration", "SetPlatform", "SetTargetFramework", "AdditionalProperties", "Properties"];

    /// <summary>A reference's metadata that builds it without global properties it names: other properties than its
    /// evaluation here has only where the build gives one of them (the Web SDK's references name WebPublishProfileFile,
    /// which no launch's build gives).</summary>
    private static readonly string[] Removing = ["GlobalPropertiesToRemove", "UndefineProperties"];

    /// <summary>Properties naming a file the build reads that may be no item a build reads (an icon, a key, a manifest).</summary>
    private static readonly string[] FileProperties =
    [
        "ApplicationIcon", "ApplicationManifest", "Win32Resource", "Win32Manifest", "KeyOriginatorFile", "AssemblyOriginatorKeyFile",
        "CodeAnalysisRuleSet", "UserRuntimeConfig", "AppConfig",
    ];

    /// <summary>What a build of each project asked reads and makes, in the order asked.</summary>
    public static IReadOnlyList<BuildInputs> Run(InputsParams asked, CancellationToken cancel)
    {
        Dictionary<string, string> globals = new(asked.Properties, StringComparer.OrdinalIgnoreCase);
        string? framework = globals.Remove(MSBuildNames.TargetFramework, out string? given) ? given : null;
        Dictionary<string, (string Configuration, string Platform)>? told = globals.Remove(MSBuildNames.CurrentSolutionConfigurationContents, out string? contents)
            ? Told(contents) : new(PathNames.Comparer);
        if (told is null)
        {
            return [.. asked.Projects.Select(project => new BuildInputs { Unknown = $"{Path.GetFileName(project)}'s build is told its references' configurations in a list MSBuild cannot read" })];
        }
        using ProjectCollection collection = new(globals, loggers: null, ToolsetDefinitionLocations.Default);
        Evaluated evaluated = new(collection, EvaluationContext.Create(EvaluationContext.SharingPolicy.Shared), globals, told);
        try
        {
            evaluated.Load([.. asked.Projects.Select(project => (project, framework))], cancel);
            return [.. asked.Projects.Select(project => Inputs(project, framework, evaluated, cancel))];
        }
        finally
        {
            foreach (Project loaded in collection.LoadedProjects.ToList())
            {
                collection.UnloadProject(loaded);
            }
        }
    }

    /// <summary>What a build of one project reads and makes, from the evaluations made (<see cref="Evaluated"/>).</summary>
    private static BuildInputs Inputs(string asked, string? framework, Evaluated evaluated, CancellationToken cancel)
    {
        Dictionary<string, Stamp> reads = new(PathNames.Comparer);
        HashSet<string> seen = new(PathNames.Comparer) { asked };
        HashSet<string> restored = new(PathNames.Comparer);
        Queue<string> references = new();
        List<string> referenced = [];
        string? output = null;
        string? written = null;
        try
        {
            List<(Project Project, Walk Walk)> evaluations = evaluated.Of(asked, framework, reads);
            foreach ((Project project, Walk walk) in evaluations)
            {
                if (walk.Why is { } why)
                {
                    return new BuildInputs { Unknown = why };
                }
                Take(walk);
            }
            // A multi-targeted project built for no one framework (its outer evaluation and each framework's) has no one folder.
            if (evaluations is [(Project built, _)] && PathOf(built, "OutDir") is { Length: > 0 } folder
                && PathOf(built, MSBuildNames.IntermediateOutputPath) is { Length: > 0 } intermediate && built.GetPropertyValue("CleanFile") is { Length: > 0 } list)
            {
                output = folder;
                written = Path.Combine(intermediate, list);
            }
            while (references.TryDequeue(out string? reference))
            {
                cancel.ThrowIfCancellationRequested();
                foreach ((Project project, Walk walk) in evaluated.Of(reference, null, reads))
                {
                    if (walk.Why is { } why)
                    {
                        return new BuildInputs { Unknown = why };
                    }
                    Take(walk);
                    if (project.GetPropertyValue(CarriedProperties.TargetPath) is { Length: > 0 } target)
                    {
                        referenced.Add(Path.GetFullPath(Separated(target), project.DirectoryPath));
                    }
                }
            }
        }
        catch (Exception error) when (Unevaluated(error))
        {
            return new BuildInputs { Unknown = error.Message };
        }
        return new BuildInputs
        {
            Reads = [.. reads.Values.OrderBy(s => s.Path, StringComparer.Ordinal)], Output = output, Written = written, Referenced = referenced,
            Restored = [.. restored.Where(reads.ContainsKey)],
        };

        void Take(Walk walk)
        {
            foreach ((string path, Stamp stamp) in walk.Reads)
            {
                reads.TryAdd(path, stamp);
            }
            foreach (string reference in walk.References)
            {
                if (seen.Add(reference))
                {
                    references.Enqueue(reference);
                }
            }
            restored.UnionWith(walk.Restored);
        }
    }

    /// <summary>The configuration and platform a build is told each project it references is mapped to, by its path, read as
    /// its AssignProjectConfiguration reads them (<see cref="MSBuildNames.CurrentSolutionConfigurationContents"/>); null for
    /// text that is no such list.</summary>
    private static Dictionary<string, (string Configuration, string Platform)>? Told(string contents)
    {
        Dictionary<string, (string Configuration, string Platform)> told = new(PathNames.Comparer);
        XmlDocument document = new() { XmlResolver = null };
        try
        {
            using XmlReader reader = XmlReader.Create(new StringReader(contents), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
            document.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }
        foreach (XmlElement project in document.DocumentElement?.ChildNodes.OfType<XmlElement>() ?? [])
        {
            if (project.GetAttribute("AbsolutePath") is { Length: > 0 } path && project.InnerText.Split('|') is [{ Length: > 0 } configuration, { Length: > 0 } platform])
            {
                told[Path.GetFullPath(path)] = (configuration, platform);
            }
        }
        return told;
    }

    /// <summary>What one evaluation says a build of it reads, the projects it references and those of its reads a restore
    /// writes (<see cref="Unknown"/>); or why a build of it reads more than that.</summary>
    private sealed record Walk(string? Why, Dictionary<string, Stamp> Reads, IReadOnlyList<string> References, HashSet<string> Restored)
    {
        public static Walk Of(Project project)
        {
            Dictionary<string, Stamp> reads = new(PathNames.Comparer);
            Queue<string> references = new();
            HashSet<string> restored = new(PathNames.Comparer);
            string? why = Unknown(project, references, new HashSet<string>(PathNames.Comparer), reads, new HashSet<string>(PathNames.Comparer), restored);
            return new Walk(why, reads, [.. references], restored);
        }
    }

    /// <summary>Whether an evaluation's failure says only that the project's build cannot be accounted for.</summary>
    private static bool Unevaluated(Exception error) =>
        error is InvalidProjectFileException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException;

    /// <summary>The evaluations a request's answers read, each project's made and walked once (its file stamped before it is
    /// read): those asked first, side by side, then the projects they reference, a round at a time, each one the build is
    /// told of (<paramref name="told"/>) with its configuration and platform. One a round did not reach is made when first read.</summary>
    private sealed class Evaluated(ProjectCollection collection, EvaluationContext context, IReadOnlyDictionary<string, string> globals,
        IReadOnlyDictionary<string, (string Configuration, string Platform)> told)
    {
        private readonly ConcurrentDictionary<string, Lazy<(Stamp File, List<(Project Project, Walk Walk)>? Projects, Exception? Failed)>> made = new(PathNames.Comparer);

        /// <summary>Makes the evaluations of the projects given, and of every project they reference in turn, as a build of
        /// each reaches it (a reference with every framework of its own).</summary>
        public void Load(IReadOnlyList<(string Path, string? Framework)> projects, CancellationToken cancel)
        {
            HashSet<string> reached = new(PathNames.Comparer);
            List<(string Path, string? Framework)> round = [.. projects];
            while (round.Count > 0)
            {
                ApartScheduler.ForEach("Passenger build reader", round, 0, cancel, each => _ = Get(each.Path, each.Framework));
                round = [.. round.SelectMany(each => Get(each.Path, each.Framework).Projects ?? []).SelectMany(each => each.Walk.References)
                    .Where(reference => reached.Add(reference) && !made.ContainsKey(Key(reference, null))).Select(reference => (reference, (string?)null))];
            }
        }

        /// <summary>A project's evaluations a build reads (<see cref="Evaluations"/>), each with its walk, its file's stamp put
        /// in <paramref name="reads"/>; the failure of either thrown again.</summary>
        public List<(Project Project, Walk Walk)> Of(string path, string? framework, Dictionary<string, Stamp> reads)
        {
            (Stamp file, List<(Project Project, Walk Walk)>? projects, Exception? failed) = Get(path, framework);
            reads.TryAdd(path, file);
            return projects ?? throw failed!;
        }

        private (Stamp File, List<(Project Project, Walk Walk)>? Projects, Exception? Failed) Get(string path, string? framework) =>
            made.GetOrAdd(Key(path, framework), _ => new(() =>
            {
                Stamp file = Stamps.File(path);
                try
                {
                    return (file, [.. Evaluations(path, framework, collection, context, GlobalsOf(path)).Select(project => (project, Walk.Of(project)))], null);
                }
                catch (Exception error) when (Unevaluated(error))
                {
                    return (file, null, error);
                }
            })).Value;

        private static string Key(string path, string? framework) => $"{framework}|{path}";

        /// <summary>The global properties a project is built with: the build's, with the configuration and platform it is told
        /// the project is mapped to, if any.</summary>
        private IReadOnlyDictionary<string, string> GlobalsOf(string path) => told.TryGetValue(path, out (string Configuration, string Platform) mapped)
            ? new Dictionary<string, string>(globals, StringComparer.OrdinalIgnoreCase) { [MSBuildNames.Configuration] = mapped.Configuration, [MSBuildNames.Platform] = mapped.Platform }
            : globals;
    }

    /// <summary>A project's evaluations a build reads: of the framework given, else its one, else its outer one and each of its
    /// frameworks'.</summary>
    private static List<Project> Evaluations(string path, string? framework, ProjectCollection collection, EvaluationContext context,
        IReadOnlyDictionary<string, string> globals)
    {
        Project first = Evaluation.Load(path, collection, context, globals, framework);
        return framework is not null ? [first] : [first, .. Evaluation.FrameworksOf(first).Select(each => Evaluation.Load(path, collection, context, globals, each))];
    }

    /// <summary>What one evaluation says a build reads, added to <paramref name="reads"/> and its references to
    /// <paramref name="references"/>; or why a build of it reads more than that.</summary>
    private static string? Unknown(Project project, Queue<string> references, HashSet<string> seen, Dictionary<string, Stamp> reads, HashSet<string> repositories,
        HashSet<string> restored)
    {
        string name = Path.GetFileName(project.FullPath);
        if (!project.FullPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            || !project.GetPropertyValue("UsingMicrosoftNETSdk").Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            return $"{name} is no SDK-style C# project";
        }
        HashSet<string> installed = Evaluation.OutsideRoots(project);
        if (project.Targets.Values.FirstOrDefault(t => !Installed(t.FullPath, installed)) is { } own)
        {
            return $"{name} has a target of its own, {own.Name} in {Path.GetFileName(own.FullPath)}";
        }
        foreach (string step in (string[])["PreBuildEvent", "PostBuildEvent"])
        {
            if (project.GetPropertyValue(step).Trim().Length > 0)
            {
                return $"{name} has a {step}";
            }
        }
        for (string? at = project.DirectoryPath; at is not null; at = Path.GetDirectoryName(at))
        {
            if (File.Exists(Path.Combine(at, "Directory.Build.rsp")))
            {
                return $"{Path.Combine(at, "Directory.Build.rsp")} gives the build switches of its own";
            }
        }
        foreach (Stamp input in Evaluation.Inputs(Stamps.File(project.FullPath), [project], installed, Evaluation.LookedFor(project.FullPath, project)))
        {
            reads.TryAdd(input.Path, input);
        }
        string assets = PathOf(project, CarriedProperties.ProjectAssetsFile);
        Read(assets);
        restored.Add(assets);
        string extensions = PathOf(project, "MSBuildProjectExtensionsPath");
        string named = Path.GetFileName(project.FullPath);
        restored.UnionWith([Path.Combine(extensions, named + ".nuget.g.props"), Path.Combine(extensions, named + ".nuget.g.targets"), PathOf(project, CarriedProperties.NuGetLockFilePath)]);
        foreach (string property in FileProperties)
        {
            Read(PathOf(project, property));
        }
        // What the build itself writes, some of which items name (the intermediate assembly, its symbols, markers).
        string[] built = [.. ((string[])["BaseOutputPath", MSBuildNames.BaseIntermediateOutputPath, "OutDir", MSBuildNames.IntermediateOutputPath])
            .Select(folder => PathOf(project, folder)).Where(folder => folder.Length > 0)];
        HashSet<string> sources = new(PathNames.Comparer);
        foreach (ProjectItem item in project.AllEvaluatedItems)
        {
            if (item.ItemType == MSBuildNames.ProjectReference)
            {
                if ((Reglobalizing.FirstOrDefault(m => item.GetMetadataValue(m).Length > 0)
                    ?? Removing.FirstOrDefault(m => item.GetMetadataValue(m).Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                        .Any(removed => project.GlobalProperties.Keys.Contains(removed, StringComparer.OrdinalIgnoreCase)))) is { } metadata)
                {
                    return $"{name} references {item.EvaluatedInclude} with {metadata}";
                }
                string reference = item.GetMetadataValue(MSBuildNames.FullPath);
                if (seen.Add(reference))
                {
                    references.Enqueue(reference);
                }
                continue;
            }
            // A None file the build does not copy is none it reads (a launch profile, a database the app writes beside it), scoped CSS aside.
            if (item.ItemType == MSBuildNames.None && item.GetMetadataValue("CopyToOutputDirectory") is var copy && (copy.Length == 0 || copy.Equals("Never", StringComparison.OrdinalIgnoreCase))
                && !BuildInputs.IsProcessedStatic(item.EvaluatedInclude))
            {
                continue;
            }
            // What Clean deletes, which a build writes rather than reads: a file-based program's caches beside its output.
            if (item.ItemType == "Clean")
            {
                continue;
            }
            string path = item.ItemType == MSBuildNames.Reference && item.GetMetadataValue(MSBuildNames.HintPath) is { Length: > 0 } hint
                ? Path.GetFullPath(Separated(hint), project.DirectoryPath)
                : FullPath(item);
            if (path.Length > 0 && !Installed(path, installed) && !built.Any(folder => PathNames.IsUnder(path, folder)) && File.Exists(path))
            {
                Read(path);
                if (item.ItemType is MSBuildNames.Compile or MSBuildNames.AdditionalFiles)
                {
                    sources.Add(Path.GetDirectoryName(path)!);
                }
            }
        }
        // The analyzers' settings over every source, which the compiler finds by walking up from each.
        HashSet<string> above = new(PathNames.Comparer);
        foreach (string folder in sources)
        {
            for (string? at = folder; at is not null && above.Add(at); at = Path.GetDirectoryName(at))
            {
                Read(Path.Combine(at, ".editorconfig"));
                Read(Path.Combine(at, ".globalconfig"));
            }
        }
        Repository(project.DirectoryPath, repositories, Read);
        return null;

        void Read(string file)
        {
            if (file.Length > 0)
            {
                reads.TryAdd(file, Stamps.File(file));
            }
        }
    }

    /// <summary>A property's path made full from the project's folder, its separators this system's as MSBuild's tasks take
    /// them; empty for a property with no value.</summary>
    private static string PathOf(Project project, string property) =>
        project.GetPropertyValue(property) is { Length: > 0 } value ? Path.GetFullPath(Separated(value), project.DirectoryPath) : string.Empty;

    /// <summary>A path an item or property writes, its separators this system's as MSBuild's tasks take them.</summary>
    internal static string Separated(string path) => Path.DirectorySeparatorChar == '\\' ? path : path.Replace('\\', Path.DirectorySeparatorChar);

    /// <summary>An item's full path, or none for an include that names no path.</summary>
    private static string FullPath(ProjectItem item)
    {
        try
        {
            return item.GetMetadataValue(MSBuildNames.FullPath);
        }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        {
            return string.Empty;
        }
    }

    private static bool Installed(string path, HashSet<string> installed) => installed.Any(root => PathNames.IsUnder(path, root));

    /// <summary>The Git repository over a folder, once: its HEAD and the branch it names, loose and packed, since the SDK
    /// stamps the assembly's informational version with the commit (a worktree's .git file leads to its own HEAD).</summary>
    private static void Repository(string folder, HashSet<string> repositories, Action<string> read)
    {
        for (string? at = folder; at is not null; at = Path.GetDirectoryName(at))
        {
            string dotGit = Path.Combine(at, ".git");
            string? git = Directory.Exists(dotGit) ? dotGit
                : File.Exists(dotGit) && File.ReadAllText(dotGit).Trim() is { } link && link.StartsWith("gitdir:", StringComparison.Ordinal)
                    ? Path.GetFullPath(link["gitdir:".Length..].Trim(), at)
                    : null;
            if (git is null)
            {
                continue;
            }
            if (!repositories.Add(git))
            {
                return;
            }
            string head = Path.Combine(git, "HEAD");
            read(head);
            string common = File.Exists(Path.Combine(git, "commondir")) ? Path.GetFullPath(File.ReadAllText(Path.Combine(git, "commondir")).Trim(), git) : git;
            read(Path.Combine(common, "packed-refs"));
            if (File.Exists(head) && File.ReadAllText(head).Trim() is { } said && said.StartsWith("ref:", StringComparison.Ordinal))
            {
                read(Path.Combine(common, said["ref:".Length..].Trim()));
            }
            return;
        }
    }
}
