using System.Xml;
using System.Xml.Linq;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Workspace;

namespace Passenger.App.Testing;

/// <summary>A test project's assembly for one of its target frameworks, where its build puts it.</summary>
public sealed record TestAssembly(ProjectModel Project, string Framework, string Path)
{
    /// <summary>The run settings file its project names (RunSettingsFilePath, as `dotnet test` takes it), as a full path;
    /// null for none.</summary>
    public string? RunSettings { get; init; }

    /// <summary>The folders of the VSTest adapters its project's packages.config brings, for tests with none beside them
    /// (<see cref="Passenger.Packages.PackagesFolders.AdaptersOf"/>).</summary>
    public IReadOnlyList<string> Adapters { get; init; } = [];

    /// <summary>Where its project's code declares its tests as a runner looks through it; null where none was read.</summary>
    public DeclaredLines? Declared { get; init; }
}

/// <summary>Where the test projects build their assemblies, one per target framework, asked of the warm project host with
/// the global properties a test run's build of each is given (the configuration and platform chosen, as a build of it
/// alone is given them): each project's target frameworks as MSBuild evaluates them (from a property, an import,
/// Directory.Build.props), then, for a project of several, each framework's TargetPath as its inner build sees it
/// (GetTargetFrameworks, GetTargetPath).</summary>
public static class TestAssemblies
{
    /// <summary>The assemblies, built or not, the projects' in their order, as a build of each alone builds them, given
    /// <paramref name="also"/> beside the properties their build is given (continuous testing's own output folder); a project
    /// MSBuild cannot evaluate is logged and left out.</summary>
    public static async Task<IReadOnlyList<TestAssembly>> ResolveAsync(IReadOnlyList<ProjectModel> projects, string folder, WorkspaceModel? workspace,
        Action<Words> log, CancellationToken cancel, IReadOnlyDictionary<string, string>? also = null)
    {
        if (projects.Count == 0)
        {
            return [];
        }
        ProjectHost host;
        try
        {
            host = await ProjectHosts.ForAsync(folder, cancel);
        }
        catch (ProjectHostFailed failed)
        {
            throw new RefusedException(TestingWords.OutputsUnasked(SystemFailures.Of(failed)), failed);
        }
        (IReadOnlyList<TestAssembly> Assemblies, string? Problem)[] each = await Task.WhenAll(projects.Select(p =>
            OfAsync(host, p, With(ProjectModels.Properties(workspace, p), also), cancel)));
        List<string> problems = [.. each.Select(e => e.Problem).OfType<string>()];
        foreach (string problem in problems)
        {
            log(problem);
        }
        string? solution = workspace?.Solution is { } opened ? System.IO.Path.GetDirectoryName(opened.Path) : null;
        List<TestAssembly> found = await BackgroundWork.Run(() => each.SelectMany(e => e.Assemblies).Select(a => a.Project.Listed.Count == 0 || HasAdapter(a) ? a
            : a with { Adapters = PackagesFolders.AdaptersOf(a.Project.Path, solution, a.Framework) }).ToList(), cancel);
        if (found.Count == 0 && problems.Count > 0)
        {
            throw new RefusedException(TestingWords.OutputsUnasked(Words.Verbatim(string.Join("; ", problems))));
        }
        return found;
    }

    private static Dictionary<string, string> With(Dictionary<string, string> properties, IReadOnlyDictionary<string, string>? also)
    {
        foreach ((string name, string value) in also ?? new Dictionary<string, string>())
        {
            properties[name] = value;
        }
        return properties;
    }

    /// <summary>One project's assemblies, a framework's at a time in the order its TargetFrameworks gives them, or why MSBuild
    /// could not say, with the global properties its build is given. A project of one framework is asked as its build builds
    /// it, with no TargetFramework of the request's.</summary>
    private static async Task<(IReadOnlyList<TestAssembly> Assemblies, string? Problem)> OfAsync(ProjectHost host, ProjectModel project,
        Dictionary<string, string> globals, CancellationToken cancel)
    {
        try
        {
            PropertiesAnswer outer = await host.PropertiesAsync(project.Path, globals, [MSBuildNames.TargetFramework, MSBuildNames.TargetFrameworks, CarriedProperties.TargetPath, MSBuildNames.RunSettingsFilePath], cancel);
            if (outer.Problem is { } problem)
            {
                return ([], $"{project.Name} could not be evaluated: {problem}");
            }
            // One of the format from before the SDK has none: its TargetFrameworkVersion says what it builds for.
            string? single = project.Evaluated?.IsClassic == true ? project.TargetFrameworks.FirstOrDefault() : outer.Values.GetValueOrDefault(MSBuildNames.TargetFramework);
            string[] frameworks = [.. (outer.Values.GetValueOrDefault(MSBuildNames.TargetFrameworks) ?? string.Empty)
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase)];
            // A TargetFramework of its own, or none to choose among, is a project MSBuild builds once (no cross-targeting).
            if (single is { Length: > 0 } || frameworks.Length == 0)
            {
                return single is { Length: > 0 } && outer.Values.GetValueOrDefault(CarriedProperties.TargetPath) is { Length: > 0 } path
                    ? ([new TestAssembly(project, single, PathNames.Canonical(path)) { RunSettings = SettingsOf(project, outer) }], null)
                    : ([], null);
            }
            PropertiesAnswer[] inner = await Task.WhenAll(frameworks.Select(framework =>
                host.PropertiesAsync(project.Path, new Dictionary<string, string>(globals, StringComparer.OrdinalIgnoreCase) { [MSBuildNames.TargetFramework] = framework }, [CarriedProperties.TargetPath, MSBuildNames.RunSettingsFilePath], cancel)));
            List<TestAssembly> assemblies = [];
            List<string> problems = [];
            for (int i = 0; i < frameworks.Length; i++)
            {
                if (inner[i].Problem is { } failed)
                {
                    problems.Add($"{project.Name} ({frameworks[i]}) could not be evaluated: {failed}");
                }
                else if (inner[i].Values.GetValueOrDefault(CarriedProperties.TargetPath) is { Length: > 0 } path)
                {
                    assemblies.Add(new TestAssembly(project, frameworks[i], PathNames.Canonical(path)) { RunSettings = SettingsOf(project, inner[i]) });
                }
            }
            return (assemblies, problems.Count == 0 ? null : string.Join("; ", problems));
        }
        catch (ProjectHostFailed failed)
        {
            return ([], $"{project.Name} could not be evaluated: {failed.Reason}");
        }
    }

    /// <summary>The run settings file a project names (RunSettingsFilePath), asked of the warm project host with the global
    /// properties a build of it is given; null for none, or where MSBuild cannot say.</summary>
    public static async Task<string?> RunSettingsOfAsync(ProjectModel project, string folder, WorkspaceModel? workspace, CancellationToken cancel)
    {
        try
        {
            ProjectHost host = await ProjectHosts.ForAsync(folder, cancel);
            PropertiesAnswer answer = await host.PropertiesAsync(project.Path, ProjectModels.Properties(workspace, project), [MSBuildNames.RunSettingsFilePath], cancel);
            return answer.Problem is null ? SettingsOf(project, answer) : null;
        }
        catch (ProjectHostFailed)
        {
            return null;
        }
    }

    /// <summary>What a run settings file says; null, said, for one that cannot be read. A worker's: it reads the file.</summary>
    [VerbatimWords("words of an XML document that does not read, said in English as .NET's XML reader says its own beside them")]
    public static XElement? ReadRunSettings(string file, Action<Words>? log)
    {
        try
        {
            return XDocument.Load(file).Root is { Name.LocalName: "RunSettings" } read ? read : throw new XmlException("its root is not RunSettings");
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or XmlException)
        {
            log?.Invoke(TestingWords.RunSettingsLeftOut(Words.Verbatim(PathNames.Shown(file, null)), Words.Verbatim(unread.Message)));
            return null;
        }
    }

    /// <summary>The explicit option a project's tests run under where its framework has one (<see cref="TestFramework.ExplicitOption"/>),
    /// as the framework reads the person's configuration of it (<see cref="ExplicitOptions"/>) for the runner that runs the
    /// assembly: a Testing Platform application's from its testconfig.json beside its program, VSTest's from the project's run
    /// settings; off for another framework's project, or where nothing says otherwise. A worker's: it reads files.</summary>
    public static ExplicitTests ExplicitOf(TestAssembly assembly)
    {
        if (TestFrameworks.All.FirstOrDefault(f => f.ExplicitOption is not null && f.IsOf(assembly.Project)) is not { } framework)
        {
            return ExplicitTests.Off;
        }
        if (!TestingPlatformRunner.IsApplication(assembly.Path))
        {
            return assembly.RunSettings is { } file && ReadRunSettings(file, null) is { } settings ? ExplicitOptions.FromRunSettings(settings, framework) : ExplicitTests.Off;
        }
        string configuration = System.IO.Path.ChangeExtension(assembly.Path, ".testconfig.json");
        try
        {
            return File.Exists(configuration) ? ExplicitOptions.FromConfiguration(File.ReadAllText(configuration), framework) : ExplicitTests.Off;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            // One that cannot be read cannot start the program either, which its run says.
            return ExplicitTests.Off;
        }
    }

    /// <summary>Whether a VSTest adapter lies beside an assembly, as its project's build put it there: VSTest then takes that one,
    /// and given the packages folder's too for another assembly of the run would take one of the two for both.</summary>
    private static bool HasAdapter(TestAssembly assembly) => System.IO.Path.GetDirectoryName(assembly.Path) is { } beside && Directory.Exists(beside)
        && Directory.EnumerateFiles(beside, "*" + PackagesFolders.AdapterFile, new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive }).Any();

    /// <summary>Why nothing runs an assembly's tests: its project's packages.config lists a framework and no package that runs
    /// its tests, and none lies beside the assembly; null where something does, where its code declares no test, or for a project
    /// with no such list. A worker's: it reads the folder.</summary>
    public static Words? WithoutRunner(TestAssembly assembly) => assembly.Project.Listed is { Count: > 0 } listed && assembly.Adapters.Count == 0 && assembly.Declared?.None != true
        && TestFrameworks.Listed(listed) is (var framework, var package) && framework.AdapterOf(package.Version) is { } adapter && !HasAdapter(assembly)
            ? TestingWords.NoRunnerListed(project: assembly.Project.Name, framework: $"{package.Id} {package.Version}", list: ClassicPackages.FileName, adapter: adapter) : null;

    /// <summary>The run settings file an evaluation names, a relative one from its project's folder; null for none.</summary>
    private static string? SettingsOf(ProjectModel project, PropertiesAnswer answer) =>
        answer.Values.GetValueOrDefault(MSBuildNames.RunSettingsFilePath) is { Length: > 0 } named
            ? PathNames.Canonical(System.IO.Path.GetFullPath(named.Trim(), project.Folder))
            : null;
}
