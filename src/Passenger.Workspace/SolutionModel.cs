using System.Collections.Frozen;
using System.Globalization;
using System.Xml.Linq;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace.WinForms;
using System.Runtime.CompilerServices;

namespace Passenger.Workspace;

/// <summary>A solution as its file says it is: its folders, their files and its projects from the .slnx or .sln, read
/// directly. What each project holds is MSBuild's evaluation of it, in the project host (<see cref="ProjectModels"/>),
/// which <see cref="WithProjects"/> puts in place of the projects read here.</summary>
public sealed record SolutionModel(string Path, string Name, IReadOnlyList<SolutionEntry> Entries)
{
    /// <summary>How deep folders stand inside one another: past what any solution is written to, and short of what a walk of
    /// them reaches on a thread's stack or their paths take of memory, each holding those above it.</summary>
    private const int DeepestNesting = 256;

    public IEnumerable<ProjectModel> Projects => Entries.SelectMany(Flatten);

    /// <summary>The projects it lists that its build leaves out without a word (<see cref="SlnxBuilds"/>).</summary>
    public IReadOnlyList<PassedOver> PassedOver { get; init; } = [];

    /// <summary>The web sites of no project file it lists, wherever in its folders.</summary>
    public IEnumerable<WebSite> WebSites => Entries.SelectMany(SitesIn);

    /// <summary>The same solution with each project as <paramref name="map"/> gives it (evaluated), its folders kept.</summary>
    public SolutionModel WithProjects(Func<ProjectModel, ProjectModel> map) => this with { Entries = Mapped(Entries, map) };

    /// <summary>The entries each mapped, into a list of their size: a batch of evaluations landing maps every one.</summary>
    private static List<SolutionEntry> Mapped(IReadOnlyList<SolutionEntry> entries, Func<ProjectModel, ProjectModel> map)
    {
        List<SolutionEntry> mapped = new(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            mapped.Add(entries[i] switch
            {
                ProjectModel project => map(project),
                SolutionFolder folder => folder with { Children = Mapped(folder.Children, map) },
                _ => entries[i],
            });
        }
        return mapped;
    }

    /// <summary>Reads a solution, its own path and its projects' named as the file system names them
    /// (<see cref="PathNames.Canonical"/>), whatever letter case or links the solution's lines use.</summary>
    public static SolutionModel? Load(string path) => Load(path, out _);

    /// <summary>Reads a solution as <see cref="Load(string)"/> does; null with why in <paramref name="unread"/> for one that
    /// does not read (a .slnx that is not well-formed XML, a file that cannot be opened).</summary>
    public static SolutionModel? Load(string path, out UnreadSolution? unread)
    {
        path = PathNames.Canonical(path);
        unread = null;
        try
        {
            return System.IO.Path.GetExtension(path).Equals(".slnx", StringComparison.OrdinalIgnoreCase) ? LoadSlnx(path) : LoadSln(path);
        }
        catch (System.Xml.XmlException error)
        {
            unread = UnreadSolution.Of(path, error);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            unread = new UnreadSolution(path, error.Message, 0, 0);
            return null;
        }
    }

    /// <summary>Why a .slnx's text does not read as XML, where its reader stopped; null for text that reads.</summary>
    public static UnreadSolution? Unread(string path, string text)
    {
        try
        {
            XDocument.Parse(text);
            return null;
        }
        catch (System.Xml.XmlException error)
        {
            return UnreadSolution.Of(path, error);
        }
    }

    /// <summary>The solution at a folder's top: the one named for the folder if there are several, and of a .sln and a
    /// .slnx alike the .slnx, which <c>dotnet sln migrate</c> writes beside the .sln it leaves; none in a folder that is
    /// gone (deleted under the window) or cannot be read. The window asks <see cref="WorkspaceModel"/>, never this.</summary>
    public static string? Find(string folder) => Find(folder, out _);

    /// <summary>The solution at a folder's top as <see cref="Find(string)"/> finds it; where there is none, why in
    /// <paramref name="none"/>, as the listing found it: the folder could not be listed, or it lists no solution (its first
    /// few files named).</summary>
    public static string? Find(string folder, out string? none)
    {
        none = null;
        List<string> files;
        try
        {
            files = [.. Directory.EnumerateFiles(folder)];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            none = $"{folder} could not be listed: {error.Message}";
            return null;
        }
        List<string> found = [.. files.Where(f => System.IO.Path.GetExtension(f).ToLowerInvariant() is ".sln" or ".slnx")];
        if (found.Count == 0)
        {
            none = $"{folder} lists no .sln or .slnx at its top, {Listed(files)}";
            return null;
        }
        string name = System.IO.Path.GetFileName(folder);
        return found
            .OrderBy(f => System.IO.Path.GetFileNameWithoutExtension(f).Equals(name, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(f => f.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(f => f, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    /// <summary>The files a folder's top lists, by name, the first ten of them in order.</summary>
    private static string Listed(List<string> files)
    {
        const int Named = 10;
        if (files.Count == 0)
        {
            return "where it lists no file";
        }
        List<string> names = [.. files.Select(System.IO.Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).Take(Named)];
        return $"where it lists {string.Join(", ", names)}{(files.Count > Named ? string.Create(CultureInfo.InvariantCulture, $" and {files.Count - Named} more") : string.Empty)}";
    }

    private static SolutionModel LoadSlnx(string path)
    {
        string root = System.IO.Path.GetDirectoryName(path)!;
        XElement solution = SharedRead.Xml(path, LoadOptions.SetLineInfo).Root!;
        List<SolutionEntry> entries = [];
        foreach (XElement element in solution.Elements())
        {
            AddSlnx(element, path, root, entries);
        }
        return new SolutionModel(path, System.IO.Path.GetFileNameWithoutExtension(path), Placed(entries, "/"))
        {
            PassedOver = [.. SlnxBuilds.PassedOver(solution).Select(p => new PassedOver(NamedPaths.Canonical(System.IO.Path.Combine(root, p.Path.Replace('\\', '/')), path), p.At))],
        };
    }

    private static void AddSlnx(XElement first, string solution, string root, List<SolutionEntry> top)
    {
        Stack<(XElement Element, List<SolutionEntry> Into)> left = new();
        left.Push((first, top));
        while (left.TryPop(out (XElement Element, List<SolutionEntry> Into) next))
        {
            (XElement element, List<SolutionEntry> into) = next;
            if (element.Name.LocalName == "Project" && element.Attribute("Path")?.Value is { } relative)
            {
                into.Add(ProjectModel.Unevaluated(System.IO.Path.Combine(root, relative.Replace('\\', '/')), solution));
            }
            else if (element.Name.LocalName == "File" && element.Attribute("Path")?.Value is { } file)
            {
                into.Add(SolutionItem.At(System.IO.Path.Combine(root, file.Replace('\\', '/')), solution));
            }
            else if (element.Name.LocalName == "Folder" && element.Attribute("Name")?.Value is { } name
                && name.Split('/', StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 } parts)
            {
                // A folder named "/src/tools/" is "tools" inside "src": slnx writes the whole path on each.
                List<SolutionEntry> level = into;
                foreach (string part in parts)
                {
                    SolutionFolder? folder = level.OfType<SolutionFolder>().FirstOrDefault(f => f.Name == part);
                    if (folder is null)
                    {
                        folder = new SolutionFolder(part, string.Empty, []);
                        level.Add(folder);
                    }
                    level = folder.Children;
                }
                foreach (XElement child in element.Elements().Reverse())
                {
                    left.Push((child, level));
                }
            }
        }
    }

    /// <summary>The folders given their paths in the solution ("/src/tools/"), known only once the whole file is read; what
    /// folders nested past <see cref="DeepestNesting"/> hold stands in the deepest, so no project of the file is lost.</summary>
    private static List<SolutionEntry> Placed(List<SolutionEntry> entries, string parent, int depth = 1) =>
        [.. entries.Select(entry => entry is SolutionFolder folder
            ? folder with
            {
                Path = $"{parent}{folder.Name}/",
                Children = depth < DeepestNesting && RuntimeHelpers.TryEnsureSufficientExecutionStack() ? Placed(folder.Children, $"{parent}{folder.Name}/", depth + 1) : Unfoldered(folder),
            }
            : entry)];

    /// <summary>The projects and files a folder holds, those of the folders in it too, in the file's order.</summary>
    private static List<SolutionEntry> Unfoldered(SolutionFolder folder)
    {
        List<SolutionEntry> held = [];
        Stack<SolutionEntry> left = new(Enumerable.Reverse(folder.Children));
        while (left.TryPop(out SolutionEntry? entry))
        {
            if (entry is not SolutionFolder inner)
            {
                held.Add(entry);
                continue;
            }
            foreach (SolutionEntry child in Enumerable.Reverse(inner.Children))
            {
                left.Push(child);
            }
        }
        return held;
    }

    private static SolutionModel LoadSln(string path)
    {
        string root = System.IO.Path.GetDirectoryName(path)!;
        List<string> lines = [.. SharedRead.Lines(path)];
        Dictionary<string, SolutionEntry> byId = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> parents = SlnLines.Parents(lines);
        List<string> order = [];
        SlnProject[] all = [.. SlnLines.Projects(lines)];
        foreach (SlnProject project in all)
        {
            byId[project.Id] = project.IsFolder
                ? new SolutionFolder(project.Name, string.Empty, [.. ItemsOf(lines, project, path)])
                : project.Type.Equals(WebServing.SiteKind, StringComparison.OrdinalIgnoreCase) && WebSite.Of(project, lines, path, all) is { } site ? site
                : ProjectModel.Unevaluated(System.IO.Path.Combine(root, project.Path.Replace('\\', '/')), path);
            order.Add(project.Id);
        }
        List<SolutionEntry> top = [];
        foreach (string id in order)
        {
            if (parents.TryGetValue(id, out string? parent) && byId.GetValueOrDefault(parent) is SolutionFolder folder)
            {
                folder.Children.Add(byId[id]);
            }
            else
            {
                top.Add(byId[id]);
            }
        }
        return new SolutionModel(path, System.IO.Path.GetFileNameWithoutExtension(path), Placed(top, "/"));
    }

    /// <summary>A folder's Solution Items ("README.md = README.md"), each path relative to the solution on each side.</summary>
    private static IEnumerable<SolutionEntry> ItemsOf(List<string> lines, SlnProject folder, string solution)
    {
        string root = System.IO.Path.GetDirectoryName(solution)!;
        if (SlnLines.ProjectSection(lines, folder, SlnLines.SolutionItems) is not { } items)
        {
            yield break;
        }
        for (int i = items.Start + 1; i < items.End; i++)
        {
            if (SlnLines.ItemPath(lines[i]) is { } file)
            {
                yield return SolutionItem.At(System.IO.Path.Combine(root, file.Replace('\\', '/')), solution);
            }
        }
    }

    private static IEnumerable<WebSite> SitesIn(SolutionEntry entry) => entry switch
    {
        WebSite site => [site],
        SolutionFolder folder => folder.Children.SelectMany(SitesIn),
        _ => [],
    };

    private static IEnumerable<ProjectModel> Flatten(SolutionEntry entry) => entry switch
    {
        ProjectModel project => [project],
        SolutionFolder folder => folder.Children.SelectMany(Flatten),
        _ => [],
    };
}

/// <summary>A solution's file that does not read: its path, why in its reader's words, and the line and column (from 1,
/// as an XML reader counts them) where the reader stopped, 0 where it cannot tell.</summary>
public sealed record UnreadSolution(string Path, string Why, int Line, int Column)
{
    /// <summary>An XML reader's refusal, its words without the place it adds to them.</summary>
    public static UnreadSolution Of(string path, System.Xml.XmlException error)
    {
        string why = error.Message;
        string place = string.Create(CultureInfo.InvariantCulture, $" Line {error.LineNumber}, position {error.LinePosition}.");
        if (error.LineNumber > 0 && why.EndsWith(place, StringComparison.Ordinal))
        {
            why = why[..^place.Length];
        }
        return new UnreadSolution(path, why.TrimEnd('.', ' '), error.LineNumber, error.LinePosition);
    }
}

public abstract record SolutionEntry(string Name);

/// <summary>A folder of the solution's own, which is in no folder on disk: its path in the solution ("/src/tools/", as a
/// .slnx names it), which is how <see cref="SolutionEdits"/> finds it, and the projects, folders and files it holds.</summary>
public sealed record SolutionFolder(string Name, string Path, List<SolutionEntry> Children) : SolutionEntry(Name);

/// <summary>A file a solution folder holds (Visual Studio's Solution Items), by its canonical path.</summary>
public sealed record SolutionItem(string Name, string Path) : SolutionEntry(Name)
{
    /// <summary>The file that the solution <paramref name="by"/> names (<see cref="NamedPaths"/>).</summary>
    public static SolutionItem At(string path, string by)
    {
        string full = NamedPaths.Canonical(path, by);
        return new SolutionItem(System.IO.Path.GetFileName(full), full) { By = by };
    }

    /// <summary>The solution naming it.</summary>
    private string? By { get; init; }

    /// <summary>Whether the file is there, as far as is known: asked of the disk each time, as the disk may be (<see cref="NamedPaths"/>).</summary>
    public bool IsThere => By is { } by ? NamedPaths.IsFile(Path, by) : File.Exists(Path);
}

/// <summary>One project as MSBuild evaluates it (<see cref="Evaluated"/>, from the project host or the folder's cache of
/// its evaluations): its output type, frameworks, packages, project references and files. Until it has been evaluated
/// it is its path and name alone, and the Solution view shows the files in its folder.</summary>
public sealed record ProjectModel(
    string Path,
    string Name,
    string? OutputType,
    IReadOnlyList<string> TargetFrameworks,
    IReadOnlyList<(string Name, string? Version)> Packages,
    IReadOnlyList<string> ProjectReferences,
    bool Exists,
    bool DeclaredTest = false) : SolutionEntry(Name)
{
    private readonly string path = Path;

    /// <summary>Whether it is on another computer that was not asked for it, as its folder isn't trusted, or it is still to be
    /// looked for: it isn't known to be there (<see cref="Exists"/>), nor to be missing.</summary>
    public bool IsElsewhere { get; init; }

    /// <summary>Its project file, by its canonical path.</summary>
    public string Path
    {
        get => path;
        init
        {
            path = value;
            Folder = System.IO.Path.GetDirectoryName(value)!;
        }
    }

    /// <summary>The folder its file is in, taken from its path as it is made rather than at each read: the look-up of a
    /// file's project at each key reads every project's.</summary>
    public string Folder { get; private init; } = System.IO.Path.GetDirectoryName(Path)!;

    /// <summary>What tells it apart from another project of the workspace whose file has its name ("north/Data"); null while
    /// none has (<see cref="WorkspaceModel.ToldApart"/>).</summary>
    public string? Apart { get; init; }

    /// <summary>Its name wherever words name it alone (an action's title, a question, a build's line), so it is never taken
    /// for another of its name: "Data (north/Data)".</summary>
    public string Shown => Apart is null ? Name : $"{System.IO.Path.GetFileNameWithoutExtension(Path)} ({Apart})";

    /// <summary>MSBuild's evaluation it was made from; null until there is one.</summary>
    public EvaluatedProject? Evaluated { get; init; }

    /// <summary>The feature generators' inputs, unknown until the frameworks have all been evaluated.</summary>
    public IReadOnlySet<string>? FeatureFiles { get; private init; }

    /// <summary>The projects compiling a feature, in a stable order for choices such as its editor's language.</summary>
    public static IEnumerable<ProjectModel> CompilingFeature(IEnumerable<ProjectModel> projects, string path) =>
        projects.Where(p => p.FeatureFiles?.Contains(path) == true)
            .OrderBy(p => p.Path, StringComparer.Ordinal);

    /// <summary>Whether what it holds is MSBuild's: evaluated, without a problem.</summary>
    public bool IsEvaluated => Evaluated is { Problem: null };

    /// <summary>Why MSBuild could not evaluate it, when it could not.</summary>
    public string? Problem => Evaluated?.Problem;

    /// <summary>The code its builds at design time wrote under its intermediate output for it to compile, as last known
    /// (<see cref="BuiltProject.Made"/>): no item of its evaluation, each marked <see cref="EvaluatedItem.Made"/>; none
    /// before it is built.</summary>
    public IReadOnlyList<EvaluatedItem> Made { get; init; } = [];

    /// <summary>The items it holds as its evaluation names them, files and Folders, from its folder or from elsewhere (a link,
    /// a NuGet package's own build file's), but those a shared project brings in, which are that project's; none before it is
    /// evaluated.</summary>
    public IEnumerable<EvaluatedItem> HeldItems => Evaluated?.Items.Where(i => i.Shared is null) ?? [];

    /// <summary>The frameworks it is shown as building for: none for a database project, whose SDK names one only because
    /// .NET's asks for it.</summary>
    public IReadOnlyList<string> ShownFrameworks => DatabaseProjects.Is(Path) ? [] : TargetFrameworks;

    /// <summary>What the Solution view shows of it: the items it holds (<see cref="HeldItems"/>), then the code its builds
    /// made (<see cref="Made"/>); none before it is evaluated.</summary>
    public IEnumerable<EvaluatedItem> ShownItems => Evaluated is null ? [] : HeldItems.Concat(Made);

    /// <summary>The assemblies it references by themselves, every framework's, each once by its name, a file's path
    /// canonical; none before it is evaluated.</summary>
    public IReadOnlyList<AssemblyDependency> AssemblyReferences => Evaluated is { } evaluated
        ? [.. evaluated.Dependencies.SelectMany(d => d.Assemblies).DistinctBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .Select(a => a.Path is { } file ? a with { Path = PathNames.Canonical(file) } : a)]
        : [];

    /// <summary>The projects whose builds its compiler loads as analyzers and source generators, every framework's, each
    /// once by its canonical path, as <see cref="ProjectReferences"/> names them; none before it is evaluated. It asks the
    /// disk, so off the window's thread.</summary>
    public IReadOnlyList<string> AnalyzerProjects => Evaluated is { } evaluated
        ? [.. evaluated.Dependencies.SelectMany(d => d.AnalyzerProjects).Select(PathNames.Canonical).Distinct(StringComparer.Ordinal)]
        : [];

    /// <summary>A property its evaluation carries (<see cref="CarriedProperties"/>) as MSBuild evaluated it, wherever it was
    /// set; null when it has no value, or before the project is evaluated.</summary>
    public string? Property(string name) => Evaluated?.Properties?.GetValueOrDefault(name)?.Value;

    /// <summary>A carried property as evaluated when the project's own files set it, not the SDK's or a package's default.</summary>
    public string? OwnProperty(string name) => Evaluated?.Properties?.GetValueOrDefault(name) is { Own: true } set ? set.Value : null;

    /// <summary>The packages it names, by a reference of its own or in its packages.config.</summary>
    public IEnumerable<string> PackageNames => Packages.Select(p => p.Name).Concat(Listed.Select(p => p.Id));

    /// <summary>The packages its packages.config lists (<see cref="EvaluatedProject.Listed"/>).</summary>
    public IReadOnlyList<ClassicPackage> Listed => Evaluated?.Listed ?? [];

    /// <summary>What is said of a project whose tests are of a framework's version only Visual Studio brings
    /// (<see cref="TestFramework.VisualStudios"/>), so nothing here builds them, and what brings it now; null for any other.</summary>
    public Words? TestsOfVisualStudio => OfVisualStudio.Of(this);

    /// <summary><see cref="TestsOfVisualStudio"/>, read once for each model.</summary>
    private static readonly ProjectFact<Words?> OfVisualStudio = new(project => TestFrameworks.All.FirstOrDefault(f => f.VisualStudios is { } library
        && project.Evaluated?.Dependencies.Any(d => d.Assemblies.Any(a => a.Path is null && a.Name.Equals(library, StringComparison.OrdinalIgnoreCase))) == true) is { } framework
        ? ProjectWords.TestsOfVisualStudio(project: project.Name, library: framework.VisualStudios!, framework: framework.Packages[^1], adapter: framework.Adapters[0]) : null);

    /// <summary>What is said of a project of Workflow 3, the .xoml of before .NET Framework 4, which nothing here builds; null for
    /// any other.</summary>
    public Words? WorkflowsUnbuilt => OldWorkflows.Of(this);

    /// <summary><see cref="WorkflowsUnbuilt"/>, read once for each model, by the kinds its ProjectTypeGuids names: Workflow 3's of
    /// C# and of Visual Basic, which SharePoint's projects name too.</summary>
    private static readonly ProjectFact<Words?> OldWorkflows = new(project => project.Property(MSBuildNames.ProjectTypeGuids) is { } kinds && !VisualStudioProjects.IsSharePoint(kinds)
        && ((string[])["{14822709-B5A1-4724-98CA-57A101D1B079}", "{D59BE175-2ED0-4C54-BE3D-CDAA9F3214C8}"]).Any(kind => kinds.Contains(kind, StringComparison.OrdinalIgnoreCase))
        ? ProjectWords.WorkflowsUnbuilt(project.Name) : null);

    /// <summary>What is said of a project deployed as something only Visual Studio's own build steps make (<see cref="VisualStudioProjects"/>);
    /// null for any other.</summary>
    public Words? PackageUnmade => OfVisualStudiosSteps.Of(this);

    /// <summary><see cref="PackageUnmade"/>, read once for each model.</summary>
    private static readonly ProjectFact<Words?> OfVisualStudiosSteps = new(VisualStudioProjects.Unmade);

    /// <summary>What is said of a database project of SQL Server Data Tools' older format that doesn't read the file Passenger
    /// builds one through, so nothing here builds it; null for any other.</summary>
    public Words? DataToolsUnbuilt => OldDatabases.Of(this);

    /// <summary><see cref="DataToolsUnbuilt"/>, read once for each model.</summary>
    private static readonly ProjectFact<Words?> OldDatabases = new(project =>
        DatabaseProjects.Is(project.Path) && project.Evaluated?.IsClassic == true && project.Property(CarriedProperties.PassengerDatabase) != "true" ? ProjectWords.DataToolsUnbuilt(project.Name) : null);

    /// <summary>Whether it holds tests VSTest or Microsoft.Testing.Platform runs: it says so (IsTestProject, MSTest.Sdk), or
    /// references a test SDK, an adapter or a Testing Platform test framework.</summary>
    public bool IsTestProject => Tests.Of(this);

    /// <summary><see cref="IsTestProject"/>, read once for each model: every pass over the projects as evaluations land asks it.</summary>
    private static readonly ProjectFact<bool> Tests = new(project => project.DeclaredTest || project.PackageNames.Any(TestFrameworks.TestPackages.Contains)
        || project.Property(MSBuildNames.ProjectTypeGuids)?.Contains(TestFrameworks.ProjectKind, StringComparison.OrdinalIgnoreCase) == true
        // A list naming a framework and no adapter is one Visual Studio ran by an extension: a run says what it lacks.
        || !string.Equals(project.OutputType, "Exe", StringComparison.OrdinalIgnoreCase) && TestFrameworks.Listed(project.Listed) is not null);

    /// <summary>Whether it is a project Unity generated for a test assembly, whose tests Unity's editor runs, never VSTest.</summary>
    public bool IsUnityTests => Evaluated?.UnityTests == true;

    /// <summary>Whether it builds something that runs: an executable, an Android app (<see cref="IsAndroidApp"/>) or a web
    /// application IIS Express serves (<see cref="IsWebApplication"/>), not a library, a test or a Blazor Web App's client (<see cref="IsBrowserClient"/>).</summary>
    public bool IsRunnable => Runs.Of(this);

    /// <summary><see cref="IsRunnable"/>, read once for each model.</summary>
    private static readonly ProjectFact<bool> Runs = new(project => (string.Equals(project.OutputType, "Exe", StringComparison.OrdinalIgnoreCase)
        || string.Equals(project.OutputType, "WinExe", StringComparison.OrdinalIgnoreCase)
        || project.IsAndroidApp || project.IsWebApplication) && !project.IsTestProject && !project.IsBrowserClient);

    /// <summary>Whether it is an ASP.NET app on .NET Framework in the format from before .NET's SDK, which IIS Express serves
    /// (<see cref="WebServing"/>): its kinds name a web application project.</summary>
    public bool IsWebApplication => Property(MSBuildNames.ProjectTypeGuids)?.Contains(WebServing.ApplicationKind, StringComparison.OrdinalIgnoreCase) == true && NetFrameworkOf() is not null;

    /// <summary>Whether its program runs as a Windows app package, as evaluated: a Windows App SDK project whose build lays
    /// out its MSIX package (<see cref="MSBuildNames.EnableMsixTooling"/>) of a package type other than None.</summary>
    public bool IsPackagedWindowsApp => string.Equals(Property(MSBuildNames.EnableMsixTooling), "true", StringComparison.OrdinalIgnoreCase)
        && !string.Equals(Property(MSBuildNames.WindowsPackageType), MSBuildNames.Unpackaged, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether .NET for Android builds an app of it, as evaluated (<see cref="CarriedProperties.AndroidApplication"/>):
    /// its <see cref="OutputType"/> is then Library, turned from the Exe the project gives.</summary>
    public bool IsAndroidApp => string.Equals(Property(CarriedProperties.AndroidApplication), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether Avalonia's XAML compiler compiles its XAML into its assembly, as its evaluation says
    /// (<see cref="CarriedProperties.EnableAvaloniaXamlCompilation"/>): an Avalonia project that does not turn it off.</summary>
    public bool CompilesAvaloniaXaml =>
        Property(CarriedProperties.EnableAvaloniaXamlCompilation) is { Length: > 0 } compiles && !compiles.Equals("false", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether it is an Azure Functions app (.NET isolated worker), as its evaluation says
    /// (<see cref="CarriedProperties.AzureFunctionsVersion"/>): a program Azure Functions Core Tools' func runs, never alone.</summary>
    public bool IsFunctionsApp => IsRunnable && Property(CarriedProperties.AzureFunctionsVersion) is { Length: > 0 };

    /// <summary>Whether its code runs in the browser on .NET's WebAssembly runtime: it references Blazor's WebAssembly host.</summary>
    public bool RunsInBrowser => Packages.Any(p => p.Name.Equals(BlazorWebAssembly, StringComparison.OrdinalIgnoreCase));

    /// <summary>The projects whose code the pages it serves as a program run in the browser (a Blazor Web App's client and what
    /// that references), through those among <paramref name="projects"/>: a client first (<see cref="RunsInBrowser"/>), itself
    /// where it is one. None for a program that serves no page, whatever it references (a test project, an AppHost).</summary>
    public IReadOnlyList<ProjectModel> InBrowser(IReadOnlyList<ProjectModel> projects) => IsTestProject || !(IsWeb || RunsInBrowser) ? []
        : [.. WithReferenced(projects).Where(p => p.RunsInBrowser).SelectMany(p => p.WithReferenced(projects)).DistinctBy(p => p.Path, PathNames.Comparer)];

    /// <summary>Whether it runs in the browser with no development server of its own to serve it: a Blazor Web App's client,
    /// which the web app referencing it serves, never itself.</summary>
    public bool IsBrowserClient => RunsInBrowser && !Packages.Any(p => BlazorServers.Contains(p.Name));

    private const string BlazorWebAssembly = "Microsoft.AspNetCore.Components.WebAssembly";

    /// <summary>The development servers that serve a standalone Blazor WebAssembly app: before .NET 11, and since.</summary>
    private static readonly HashSet<string> BlazorServers = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft.AspNetCore.Components.WebAssembly.DevServer", "Microsoft.AspNetCore.Components.Gateway",
    };

    /// <summary>The package it references that draws a program's output for a terminal (colours, tables, live progress,
    /// prompts, a full-screen UI), by its id; null where it references none. Such a package reads whether its output and
    /// input are a terminal's, so through a pipe it writes plain text or refuses to prompt.</summary>
    public string? DrawsWith => Packages.Select(p => p.Name).FirstOrDefault(DrawsOnTerminal);

    /// <summary>Whether a package is one of those that draw for a terminal (<see cref="TerminalPackages"/>), or of their
    /// family (Spectre.Console.Cli).</summary>
    public static bool DrawsOnTerminal(string package) => TerminalPackages.Any(family => InFamily(package, family));

    /// <summary>A package with the family's name or one under it, separated by a dot.</summary>
    public static bool InFamily(string package, string family) => package.Equals(family, StringComparison.OrdinalIgnoreCase)
        || (package.Length > family.Length && package[family.Length] == '.' && package.StartsWith(family, StringComparison.OrdinalIgnoreCase));

    /// <summary>The packages, each with its family, that draw a program's output for the terminal it runs in.</summary>
    private static readonly string[] TerminalPackages =
        ["Spectre.Console", "Terminal.Gui", "XenoAtom.Terminal", "Sharprompt", "PrettyPrompt", "Consolonia", "ShellProgressBar", "Kurukuru", "RazorConsole"];

    /// <summary>Itself, then the projects it references among <paramref name="projects"/>, and those they reference, each once.</summary>
    public IReadOnlyList<ProjectModel> WithReferenced(IReadOnlyList<ProjectModel> projects)
    {
        List<ProjectModel> found = [this];
        if (ProjectReferences.Count == 0)
        {
            return found;
        }
        PathPlaces places = PathPlaces.Of(projects);
        // Each path once, itself none, which breaks cycles.
        HashSet<string> seen = new(PathNames.Comparer) { Path };
        for (int i = 0; i < found.Count; i++)
        {
            foreach (string reference in found[i].ProjectReferences)
            {
                if (places.At.TryGetValue(reference, out int at) && seen.Add(reference))
                {
                    found.Add(projects[at]);
                }
            }
        }
        return found;
    }

    /// <summary>Whether two lists hold projects of the same paths at the same places: a workspace before and after a batch of
    /// evaluations lands in it, whose models differ only where the batch's do.</summary>
    public static bool SamePaths(IReadOnlyList<ProjectModel> one, IReadOnlyList<ProjectModel> other)
    {
        if (one.Count != other.Count)
        {
            return false;
        }
        for (int i = 0; i < one.Count; i++)
        {
            if (!ReferenceEquals(one[i].Path, other[i].Path) && !PathNames.Same(one[i].Path, other[i].Path))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Its folder, then those of the projects it references, through those among <paramref name="projects"/>, each
    /// once, a reference that is none of them too.</summary>
    public IReadOnlyList<string> FoldersWithReferenced(IReadOnlyList<ProjectModel> projects) =>
        [.. WithReferenced(projects).SelectMany(p => p.ProjectReferences.Select(r => System.IO.Path.GetDirectoryName(r)!).Prepend(p.Folder)).Distinct(PathNames.Comparer)];

    /// <summary>Whether Aspire's evaluated SDK identifies this project as an AppHost.</summary>
    public bool IsAspireHost => Evaluated?.IsAspireHost == true;

    /// <summary>The folder of the Godot project Godot.NET.Sdk builds it for, where its project.godot is, as evaluated: Godot
    /// runs what it builds. Null for a project of any other SDK, one naming a Godot folder too (<see cref="NamedGodotFolder"/>).</summary>
    public string? GodotFolder => GodotFolders.Of(this);

    /// <summary><see cref="GodotFolder"/>, read once for each model, as evaluated.</summary>
    private static readonly ProjectFact<string?> GodotFolders = new(project => project.IsScriptGame || project.BuiltByGodotSdk ? project.NamedGodotFolder : null);

    /// <summary>The folder of the Godot project its evaluation names (GodotProjectDir), whatever SDK builds it: a Godot.NET.Sdk
    /// game's, or the game a plain .NET project runs as a program of its own (a host loading Godot as a library), whose
    /// scenes and Godot code it shares though Godot never runs it; null where it names none.</summary>
    public string? NamedGodotFolder => IsScriptGame ? Folder
        : Property(CarriedProperties.GodotProjectDir) is { Length: > 0 } folder
            ? System.IO.Path.TrimEndingDirectorySeparator(PathNames.Canonical(System.IO.Path.Combine(Folder, folder.Replace('\\', System.IO.Path.DirectorySeparatorChar))))
            : null;

    /// <summary>Whether Godot.NET.Sdk builds it, as its evaluation says (<see cref="CarriedProperties.UsingGodotNETSdk"/>).</summary>
    private bool BuiltByGodotSdk => string.Equals(Property(CarriedProperties.UsingGodotNETSdk), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>What keeps its build from reaching its Godot folder, as its evaluation says (<see cref="GodotProject.WhyNotBuiltFor"/>);
    /// null for a build that reaches it, and for a project of any other SDK.</summary>
    public string? GodotLayoutProblem => GodotFolder is { } folder && !IsScriptGame && Property(CarriedProperties.GodotProjectDir) is { } written
        ? GodotProject.WhyNotBuiltFor(System.IO.Path.GetFileName(Path), Folder, folder, written, Property(CarriedProperties.GodotProjectDirBase64), Property(CarriedProperties.TargetPath))
        : null;

    /// <summary>Whether it stands for a Godot project of GDScript alone, by its project.godot (<see cref="OfScriptGame"/>):
    /// Godot runs its game as it is, with no C# project to evaluate or build. Run, Debug and Profile alone are given one.</summary>
    public bool IsScriptGame => System.IO.Path.GetFileName(Path) == GodotProject.FileName;

    /// <summary>What stands for a Godot project of GDScript alone among the projects Run, Debug and Profile run (a folder of
    /// <see cref="WorkspaceModel.ScriptGames"/>): its project.godot, named as the project names its game, else by its folder.</summary>
    public static ProjectModel OfScriptGame(string folder)
    {
        string file = System.IO.Path.Combine(folder, GodotProject.FileName);
        string name = GodotProject.Read(folder)?.Name is { Length: > 0 } named ? named : System.IO.Path.GetFileName(folder);
        return new ProjectModel(file, name, null, [], [], [], File.Exists(file));
    }

    /// <summary>The Godot project whose game it builds: its Godot folder's project.godot, read from disk on each call; null
    /// where it has none (<see cref="GodotFolder"/>).</summary>
    public GodotProject? Godot() => GodotFolder is { } folder ? GodotProject.Read(folder) : null;

    /// <summary>Whether a web SDK builds it, as evaluated, serving the files of the wwwroot at its top.</summary>
    public bool IsWeb => Evaluated?.IsWeb == true;

    /// <summary>Whether it is a C# project of the format from before .NET's SDK, which <see cref="ClassicProjects"/> converts.</summary>
    public bool IsClassic => Evaluated?.IsClassic == true && WorkspaceModel.IsCSharpProject(Path);

    /// <summary>Whether the project host evaluates and builds it with EnableWindowsTargeting (off Windows, for a framework
    /// the SDK marks Windows-only that the project does not enable itself), which Passenger's own builds of it give too.</summary>
    public bool WindowsTargeting => Evaluated?.Dependencies.Any(d => d.WindowsTargeting) == true;

    /// <summary>Whether it is built for Windows, as its framework says from .NET 5 on, and before that the desktop it uses.</summary>
    public bool IsForWindows => TargetFrameworks.Any(framework => FrameworkNames.PlatformOf(framework) == "windows"
        || (FrameworkNames.Major(framework) < 5 && DesktopReferences().Any(FrameworkNames.IsWindowsDesktop)));

    /// <summary>Off Windows, its target frameworks whose program runs only on Windows, each with the Windows desktop UI it
    /// references (WPF, Windows Forms, or both: the WindowsDesktop shared framework, which only Windows has), but one of
    /// Windows Forms alone that has the package it runs over here, or can be given it (<see cref="LacksFormsPackage"/>); none
    /// on Windows, where it runs.</summary>
    public IReadOnlyList<(string Framework, string Desktop)> WindowsOnly
    {
        get
        {
            if (OperatingSystem.IsWindows() || Evaluated is null)
            {
                return [];
            }
            List<(string, string)> found = [];
            foreach (FrameworkDependencies framework in Evaluated.Dependencies)
            {
                if ((framework.Framework ?? TargetFrameworks.FirstOrDefault()) is { } name && Desktop(framework.FrameworkReferences) is { } desktop
                    && !(desktop == FormsAlone && (TakesFormsAlong(framework) || FormsPackage.Serves(name))))
                {
                    found.Add((name, desktop));
                }
            }
            return found;
        }
    }

    /// <summary>Whether what Windows Forms runs over elsewhere goes with its app: it names the package, restored or not, or has it by way of a library, as its evaluation then says.</summary>
    private bool TakesFormsAlong(FrameworkDependencies framework) => NamesFormsPackageFor(framework)
        || string.Equals(Property(CarriedProperties.PassengerFormsOwnProgram), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether its program is a Windows Forms app that runs here, off Windows, once it is given the package for it
    /// (<see cref="FormsPackage"/>), for the framework given or <see cref="RunFramework"/>.</summary>
    public bool LacksFormsPackage(string? framework = null)
    {
        string? running = framework is { Length: > 0 } ? framework : RunFramework;
        return !OperatingSystem.IsWindows() && Evaluated?.Dependencies.FirstOrDefault(d => (d.Framework ?? TargetFrameworks.FirstOrDefault()) is { } name
            && (running is null || string.Equals(name, running, StringComparison.OrdinalIgnoreCase)) && FormsPackage.Serves(name)) is { } own
            && Desktop(own.FrameworkReferences) == FormsAlone && !TakesFormsAlong(own);
    }

    /// <summary>What a Windows Forms app that has the package is built with to run here, off Windows, where its project names a
    /// build for Windows of its own (a runtime identifier, .NET along with it, 32 bits), which stays as it is; none for any other.</summary>
    public IReadOnlyDictionary<string, string> BuiltToRunHere()
    {
        Dictionary<string, string> given = [];
        if (OperatingSystem.IsWindows() || !HasFormsPackage)
        {
            return given;
        }
        if (Property(MSBuildNames.RuntimeIdentifier)?.StartsWith("win", StringComparison.OrdinalIgnoreCase) == true)
        {
            given[MSBuildNames.RuntimeIdentifier] = string.Empty;
            given[MSBuildNames.SelfContained] = "false";
        }
        if (Property(MSBuildNames.PlatformTarget) is { Length: > 0 } target && !target.Equals("AnyCPU", StringComparison.OrdinalIgnoreCase))
        {
            given[MSBuildNames.PlatformTarget] = "AnyCPU";
        }
        return given;
    }

    /// <summary>Whether it is a Windows Forms app that takes with it what it runs over on macOS and Linux.</summary>
    public bool HasFormsPackage => Evaluated?.Dependencies.Any(framework => Desktop(framework.FrameworkReferences) == FormsAlone && TakesFormsAlong(framework)) == true;

    /// <summary>Whether the project itself names that package, as its files stand: what its last restore left in obj has no word in it.</summary>
    public bool NamesFormsPackage => Evaluated?.Dependencies.Any(NamesFormsPackageFor) == true;

    private static bool NamesFormsPackageFor(FrameworkDependencies framework) => framework.Packages.Any(each => FormsPackage.Is(each.Name));

    private const string FormsAlone = "Windows Forms";

    /// <summary>Why its program cannot run here, as Run, Debug and Profile say it ("WPF runs only on Windows", ".NET Framework
    /// (net48) runs only on Windows", Windows Forms for a .NET its package doesn't serve), for the framework given or <see cref="RunFramework"/>; null when it can.</summary>
    public Words? RunsOnlyOnWindows(string? framework = null)
    {
        string? running = framework is { Length: > 0 } ? framework : RunFramework;
        if (!OperatingSystem.IsWindows() && NetFrameworkOf(framework) is { } netFramework)
        {
            return ProjectWords.NetFrameworkOnWindowsAlone(netFramework);
        }
        foreach ((string name, string desktop) in WindowsOnly)
        {
            if (running is null || string.Equals(name, running, StringComparison.OrdinalIgnoreCase))
            {
                return desktop == FormsAlone ? ProjectWords.FormsForDotnet(oldest: FormsPackage.Oldest, newest: FormsPackage.Newest, package: FormsPackage.Id) : ProjectWords.RunsOnlyOnWindows(desktop switch { "WPF" => "wpf", _ => "both" });
            }
        }
        return null;
    }

    /// <summary>The target framework chosen for it in the folder, as its code is read; null while none has been.</summary>
    public string? ChosenFramework { get; init; }

    /// <summary>What stands for its target frameworks until one is chosen: its first .NET (CoreCLR) one, .NET Framework's only
    /// where it targets no other; null for none.</summary>
    public string? DefaultFramework => TargetFrameworks.FirstOrDefault(f => !FrameworkNames.IsNetFramework(f)) ?? TargetFrameworks.FirstOrDefault();

    /// <summary>What Passenger runs of its target frameworks where a run names none: the one chosen, while it still targets it
    /// and this machine runs it, else <see cref="DefaultFramework"/>; null for none. The code of every one can be read,
    /// whichever this is.</summary>
    public string? RunFramework => ChosenFramework is { } chosen && TargetFrameworks.FirstOrDefault(f => f.Equals(chosen, StringComparison.OrdinalIgnoreCase)) is { } targeted
        && RunsOnlyOnWindows(targeted) is null ? targeted : DefaultFramework;

    /// <summary>The framework whose build its XAML is previewed from where <paramref name="read"/> is chosen: that one for WPF on
    /// Windows, .NET Framework's too, else .NET's (<see cref="DotnetFor"/>); null where none is chosen.</summary>
    public string? PreviewedFor(string? read) => PreviewsNetFramework ? read : DotnetFor(read);

    /// <summary>Whether its XAML is previewed from a build for .NET Framework too: WPF's, on Windows, where that runs.</summary>
    public bool PreviewsNetFramework => OperatingSystem.IsWindows() && FrameworkNames.UsesWpf(DesktopReferences());

    /// <summary>The framework a tool of .NET's alone (another XAML previewer, dotnet ef, a container) takes where
    /// <paramref name="read"/> is chosen: that one where it is .NET's, else <see cref="DefaultFramework"/>; null where none is
    /// chosen, as for a project of one.</summary>
    public string? DotnetFor(string? read) => read is not null && FrameworkNames.IsNetFramework(read) ? DefaultFramework : read;

    /// <summary>The target frameworks a run on this machine can name, in the project's order: all of them on Windows, .NET
    /// Framework's left out elsewhere.</summary>
    public IReadOnlyList<string> RunFrameworks => OperatingSystem.IsWindows() ? TargetFrameworks : [.. TargetFrameworks.Where(f => !FrameworkNames.IsNetFramework(f))];

    /// <summary>What is said of a project built for a .NET Framework older than Passenger supports
    /// (<see cref="SupportedVersions.NetFramework"/>), which builds and runs all the same; null for any other.</summary>
    public Words? UnsupportedNetFramework
    {
        get
        {
            // Asked of every project as each batch lands, so nothing is made for one of .NET, whose names hold a dot.
            for (int i = 0; i < TargetFrameworks.Count; i++)
            {
                if (!TargetFrameworks[i].Contains('.', StringComparison.Ordinal) && FrameworkNames.NetFrameworkVersion(TargetFrameworks[i])?.TrimStart('v') is { } version
                    && Version.TryParse(version, out Version? built) && built < Version.Parse(SupportedVersions.NetFramework.Least))
                {
                    return ProjectWords.NetFrameworkUnsupported(project: Name, version: version, least: SupportedVersions.NetFramework.Least);
                }
            }
            return null;
        }
    }

    /// <summary>The framework its program runs on (<paramref name="framework"/>, else <see cref="RunFramework"/>) where that
    /// is .NET Framework's; null for .NET's, or none.</summary>
    public string? NetFrameworkOf(string? framework = null) =>
        (framework is { Length: > 0 } ? framework : RunFramework) is { } running && FrameworkNames.IsNetFramework(running) ? running : null;

    /// <summary>The frameworks its target frameworks reference, a .NET Framework one's by the desktop assemblies it references,
    /// for asking whether it draws with WPF or Windows Forms (<see cref="FrameworkNames.UsesWindowsForms"/>).</summary>
    public IReadOnlyList<string> DesktopReferences() => [.. Evaluated?.Dependencies.SelectMany(d => d.FrameworkReferences.Concat(d.NetFrameworkDesktop)) ?? []];

    /// <summary>The Windows desktop UI a framework's references name: WindowsDesktop's WPF or Windows Forms profile, or
    /// the whole of it (both, as UseWPF with UseWindowsForms references it); null for none.</summary>
    private static string? Desktop(IReadOnlyList<string> references) =>
        (FrameworkNames.UsesWpf(references), FrameworkNames.UsesWindowsForms(references)) switch
        {
            (true, true) => "WPF and Windows Forms",
            (true, false) => "WPF",
            (false, true) => FormsAlone,
            _ => null,
        };

    /// <summary>The project a file or folder belongs to: a file-based program whose files it is (<see cref="Holds"/>), else
    /// of the projects whose folders hold it, the one nearest it, as a nested project's files are its own, those
    /// <paramref name="passedOver"/> names (by path) left out; null when none does. Paths are canonical, as the projects'
    /// are. Asked at each key, it makes nothing.</summary>
    public static ProjectModel? Owning(IReadOnlyList<ProjectModel> projects, string path, ISet<string>? passedOver = null)
    {
        ProjectModel? owner = null;
        for (int i = 0; i < projects.Count; i++)
        {
            ProjectModel project = projects[i];
            if (passedOver?.Contains(project.Path) == true)
            {
                continue;
            }
            if (project.IsProgram)
            {
                if (project.Holds(path))
                {
                    return project;
                }
            }
            else if (PathNames.Within(path, project.Folder) && (owner is null || project.Folder.Length > owner.Folder.Length))
            {
                owner = project;
            }
        }
        return owner;
    }

    /// <summary>The projects that reference one, directly or through others, by their paths.</summary>
    public static HashSet<string> Dependents(IReadOnlyList<ProjectModel> projects, string project)
    {
        HashSet<string> found = new(PathNames.Comparer);
        Queue<string> next = new([project]);
        while (next.TryDequeue(out string? at))
        {
            foreach (ProjectModel referrer in projects.Where(p => p.ProjectReferences.Any(r => PathNames.Same(r, at))))
            {
                if (found.Add(referrer.Path))
                {
                    next.Enqueue(referrer.Path);
                }
            }
        }
        return found;
    }

    /// <summary>Whether its code runs with a configuration of its own: a program Run starts (<see cref="IsRunnable"/>), or a
    /// test project, whose tests build theirs.</summary>
    public bool OwnsConfiguration => IsRunnable || IsTestProject;

    /// <summary>Each project's path with the projects among <paramref name="projects"/> that reference it.</summary>
    public static ILookup<string, ProjectModel> Referrers(IReadOnlyList<ProjectModel> projects) =>
        projects.SelectMany(p => p.ProjectReferences.Select(r => (Reference: r, Referrer: p))).ToLookup(r => r.Reference, r => r.Referrer, PathNames.Comparer);

    /// <summary>The projects among <paramref name="projects"/> whose configuration its code runs with: itself where it owns
    /// one (<see cref="OwnsConfiguration"/>), else each program referencing it, directly or through projects that own none,
    /// in their order; none where no program runs it. A test's configuration is its own, so a test project runs none of it.</summary>
    public IReadOnlyList<ProjectModel> ProgramsRunning(IReadOnlyList<ProjectModel> projects)
    {
        if (OwnsConfiguration)
        {
            return [this];
        }
        ILookup<string, ProjectModel> referrers = Referrers(projects);
        HashSet<string> seen = new(PathNames.Comparer) { Path };
        HashSet<string> running = new(PathNames.Comparer);
        Queue<string> next = new([Path]);
        while (next.TryDequeue(out string? at))
        {
            foreach (ProjectModel referrer in referrers[at].Where(p => seen.Add(p.Path)))
            {
                if (referrer.IsRunnable)
                {
                    running.Add(referrer.Path);
                }
                else if (!referrer.OwnsConfiguration)
                {
                    next.Enqueue(referrer.Path);
                }
            }
        }
        return [.. projects.Where(p => running.Contains(p.Path)).DistinctBy(p => p.Path, PathNames.Comparer)];
    }

    /// <summary>The programs among <paramref name="projects"/> a test project tests: those it references, directly or through
    /// projects that are none; none for any other project.</summary>
    public IReadOnlyList<ProjectModel> ProgramsTested(IReadOnlyList<ProjectModel> projects)
    {
        if (!IsTestProject)
        {
            return [];
        }
        ILookup<string, ProjectModel> byPath = projects.ToLookup(p => p.Path, PathNames.Comparer);
        HashSet<string> seen = new(PathNames.Comparer) { Path };
        List<ProjectModel> tested = [];
        Queue<ProjectModel> next = new([this]);
        while (next.TryDequeue(out ProjectModel? at))
        {
            foreach (ProjectModel referenced in at.ProjectReferences.Where(seen.Add).Select(r => byPath[r].FirstOrDefault()).OfType<ProjectModel>())
            {
                if (referenced.IsRunnable)
                {
                    tested.Add(referenced);
                }
                else
                {
                    next.Enqueue(referenced);
                }
            }
        }
        return tested;
    }

    /// <summary>The projects among <paramref name="projects"/> whose code runs with its configuration, as
    /// <see cref="ProgramsRunning"/> has it the other way: itself, then for a program those it references, directly or
    /// through others, that own no configuration; none for a project that owns none.</summary>
    public IReadOnlyList<ProjectModel> CodeItRuns(IReadOnlyList<ProjectModel> projects)
    {
        if (!OwnsConfiguration)
        {
            return [];
        }
        Dictionary<string, ProjectModel> byPath = new(PathNames.Comparer);
        foreach (ProjectModel project in projects)
        {
            byPath.TryAdd(project.Path, project);
        }
        HashSet<string> seen = new(PathNames.Comparer) { Path };
        List<ProjectModel> found = [this];
        for (int i = 0; i < found.Count && IsRunnable; i++)
        {
            foreach (string reference in found[i].ProjectReferences)
            {
                if (byPath.TryGetValue(reference, out ProjectModel? referenced) && !referenced.OwnsConfiguration && seen.Add(referenced.Path))
                {
                    found.Add(referenced);
                }
            }
        }
        return found;
    }

    /// <summary>Whether it is a file-based program, named by its C# file rather than a project file.</summary>
    public bool IsProgram => Host.ProgramFiles.IsProgram(Path);

    /// <summary>Whether a program compiles a file: its own C# file, or one its directives include as its evaluation found
    /// them; for a project, whether its folder holds it.</summary>
    public bool Holds(string path) => !IsProgram ? PathNames.Within(path, Folder) : PathNames.Same(path, Path) || Compiles(path);

    /// <summary>Whether its evaluation compiles a file, asked at each key with nothing made.</summary>
    private bool Compiles(string path)
    {
        IReadOnlyList<EvaluatedItem> items = Evaluated?.Items ?? [];
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Type == MSBuildNames.Compile && PathNames.Same(items[i].Path, path))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The lock file its restore writes when it restores with one (<see cref="LockFileOf"/>).</summary>
    public string LockFile => LockFileOf(Path, Property(Host.CarriedProperties.NuGetLockFilePath), File.Exists);

    /// <summary>The lock file NuGet's restore of a project writes: the one the project names (NuGetLockFilePath, from its
    /// folder), else packages.<i>its name</i>.lock.json beside it where <paramref name="exists"/> finds that, else
    /// packages.lock.json.</summary>
    public static string LockFileOf(string project, string? named, Func<string, bool> exists)
    {
        string folder = System.IO.Path.GetDirectoryName(project)!;
        if (named is { Length: > 0 })
        {
            return System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, named.Replace('\\', '/')));
        }
        string own = System.IO.Path.Combine(folder, $"packages.{System.IO.Path.GetFileNameWithoutExtension(project).Replace(' ', '_')}.lock.json");
        return exists(own) ? own : System.IO.Path.Combine(folder, "packages.lock.json");
    }

    /// <summary>The files of the project that depend on another, as its evaluated DependentUpon says (relative to the
    /// file's own folder, as MSBuild has it), each with that file's path; none before the project is evaluated. Made on
    /// each call from every item, so a folder's nesting asks once for all its files.</summary>
    public Dictionary<string, string> DependentUpon()
    {
        Dictionary<string, string> found = new(PathNames.Comparer);
        foreach (EvaluatedItem item in Evaluated?.Items ?? [])
        {
            if (item.DependentUpon is { } parent && !found.ContainsKey(item.Path))
            {
                found[item.Path] = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(item.Path)!, parent.Replace('\\', '/')));
            }
        }
        return found;
    }

    /// <summary>A project not yet evaluated, by a path known already, as one chosen or shown: its path as the file system names it.</summary>
    public static ProjectModel Unevaluated(string path) => NamedPaths.IsUnasked(path)
        ? new ProjectModel(path, System.IO.Path.GetFileNameWithoutExtension(path), null, [], [], [], false) { IsElsewhere = true } : Unevaluated(path, path);

    /// <summary>A project not yet evaluated: its path as the file system names it, and its name. What gives its path is named by
    /// <paramref name="by"/>, a solution's file or the folder it was found in: one on another computer stands as written there,
    /// <see cref="IsElsewhere"/>, until it may be asked for (<see cref="NamedPaths"/>).</summary>
    public static ProjectModel Unevaluated(string path, string by)
    {
        string named = NamedPaths.Canonical(path, by);
        return new ProjectModel(named, System.IO.Path.GetFileNameWithoutExtension(named), null, [], [], [], NamedPaths.IsFile(path, by)) { IsElsewhere = NamedPaths.IsElsewhere(path, by) };
    }

    /// <summary>A project as MSBuild evaluated it: its name as the Solution view shows it (with its assembly's, when that
    /// differs), every framework's packages (but those the SDK adds of itself) and project references.</summary>
    public static ProjectModel From(
        string path,
        EvaluatedProject evaluated,
        IReadOnlySet<string>? previousFeatures = null)
    {
        string name = System.IO.Path.GetFileNameWithoutExtension(path);
        if (evaluated.AssemblyName is { Length: > 0 } assembly && assembly != name)
        {
            name = $"{name} ({assembly})";
        }
        List<(string, string?)> packages = [.. evaluated.Dependencies
            .SelectMany(d => d.Packages)
            .Where(p => !p.Implicit)
            .DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => (p.Name, p.Version))];
        List<string> references = [.. evaluated.Dependencies
            .SelectMany(d => d.Projects)
            .Select(PathNames.Canonical)
            .Distinct(StringComparer.Ordinal)];
        return new ProjectModel(path, name, evaluated.OutputType, evaluated.TargetFrameworks, packages, references,
            evaluated.Problem is null || File.Exists(path), evaluated.IsTestProject)
        {
            Evaluated = evaluated,
            // The outer evaluation has not seen the frameworks' generator items yet.
            FeatureFiles = !evaluated.Complete ? previousFeatures
                : evaluated.Problem is null ? evaluated.FeatureFiles.ToFrozenSet(PathNames.Comparer) : null,
        };
    }
}

/// <summary>A solution's or project's file read sharing writes, so the read never stands in the way of a program
/// writing it (Windows refuses a write while a reader shares none).</summary>
internal static class SharedRead
{
    public static XDocument Xml(string path, LoadOptions options = LoadOptions.None)
    {
        using FileStream stream = Open(path);
        return XDocument.Load(stream, options);
    }

    public static System.Text.Json.JsonDocument Json(string path)
    {
        using FileStream stream = Open(path);
        return Utf8Json.Read(stream, LenientJson.Document);
    }

    public static IEnumerable<string> Lines(string path)
    {
        using StreamReader reader = new(Open(path));
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }

    private static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
}
