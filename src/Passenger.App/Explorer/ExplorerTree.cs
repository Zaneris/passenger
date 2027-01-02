using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Passenger.App.Migrations;
using Passenger.Core;
using Passenger.Host;
using Passenger.Packages;
using Passenger.Vcs;
using Passenger.Workspace;

namespace Passenger.App.Explorer;

/// <summary>What a row of the Explorer stands for.</summary>
public enum NodeKind
{
    Folder,
    File,
    Solution,
    SolutionFolder,
    Project,
    Dependencies,
    Framework,
    Package,
    ProjectReference,

    /// <summary>An assembly a project references by itself (its file, or its name alone), under its Dependencies.</summary>
    AssemblyReference,

    /// <summary>A shared project a project imports the items of, under its Dependencies.</summary>
    SharedProject,

    /// <summary>Under a project's Dependencies (a framework's, where it has several), what its source generators make now:
    /// each generator, and under it each document it makes by its hint name.</summary>
    Generators,
    Generator,
    GeneratedFile,

    /// <summary>Under a project's Dependencies, the code its build wrote for it to compile of no file the project shows
    /// (its global usings, its assembly's attributes), each a file's row under it.</summary>
    BuildsCode,

    /// <summary>Under the Dependencies of a project in a folder not trusted, what offers to trust it, as they are read only
    /// then.</summary>
    TrustOffer,
}

/// <summary>A folder at a project's top that the .NET SDK reads by its name, in the order the Explorer lists them before
/// the project's other folders: none is renamed, deleted or moved, as what reads it would no longer find it.</summary>
public enum SdkFolder
{
    /// <summary>Properties, which holds the project's launch and publish profiles.</summary>
    Properties,

    /// <summary>A web project's wwwroot, its web root, whose files ASP.NET Core serves.</summary>
    WebRoot,
}

/// <summary>The Explorer's tree, in either of its two views: the Solution (its folders with their files, and projects,
/// each project's dependencies and its files, a file's dependents nested under it, <see cref="FileNesting"/>) or the
/// File System. Flattened into the rows currently visible, so a virtualizing list draws only what is on screen; a
/// node's children are made the first time it opens.</summary>
public sealed class ExplorerTree
{
    /// <summary>Never listed: version control's own store, which nobody edits by hand (and the system's own files,
    /// <see cref="PathNames.IsSystemFile"/>). The other folders the walks pass over are listed dimmed
    /// (<see cref="IgnoredFolders"/>).</summary>
    private const string GitStore = ".git";

    private IReadOnlyDictionary<string, ChangeKind> changes = new Dictionary<string, ChangeKind>();

    public TreeRows<ExplorerNode> Rows { get; } = [];

    private ErrorFiles? errors;

    /// <summary>Marks the files with errors and what holds them, as <paramref name="files"/> has them from now on: the rows
    /// shown marked again only where a file came to have errors or no longer has.</summary>
    public void FollowErrors(ErrorFiles files)
    {
        errors = files;
        files.Changed += (_, _) =>
        {
            foreach (ExplorerNode row in Rows)
            {
                Mark(row);
            }
        };
    }

    /// <summary>Colours the rows of what version control says changed: a file's, and a project's or the solution's by its
    /// own file (<see cref="ChangeOf"/>), never by the files it holds.</summary>
    public void SetChanges(IReadOnlyDictionary<string, ChangeKind> changed)
    {
        changes = changed;
        foreach (ExplorerNode row in Rows)
        {
            Mark(row);
        }
    }

    private void Mark(ExplorerNode node)
    {
        node.Change = node.Kind is NodeKind.File or NodeKind.Project or NodeKind.Solution && node.Path is { } path ? ChangeOf(node.Kind, path) : null;
        node.HasErrors = errors?.Marks(node) == true;
        node.WaitsIn = waiting.Database is { } database && node.Migration is not null && node.Path is { } file && waiting.Files.Contains(file) ? database : null;
        node.IsCut = cut.Count > 0 && node.Kind is NodeKind.File or NodeKind.Folder && node.Path is { } at && IsCut(at);
    }

    /// <summary>How version control says a row's own file changed: a shared project's row, which stands for its items file
    /// too, as its items file did where its .shproj did not, the Solution view listing neither.</summary>
    private ChangeKind? ChangeOf(NodeKind kind, string path)
    {
        if (changes.TryGetValue(path, out ChangeKind own))
        {
            return own;
        }
        return kind == NodeKind.Project && SharedProjects.Is(path) && shared.FirstOrDefault(s => PathNames.Same(s.Value, path)).Key is { } items
            && changes.TryGetValue(items, out ChangeKind held) ? held : null;
    }

    /// <summary>Whether a path was cut or is inside a folder that was, found by its own folders: every row is marked, and
    /// compared with each of thousands of files cut, each row would cost them all.</summary>
    private bool IsCut(string path)
    {
        for (string? at = path; at is not null; at = Path.GetDirectoryName(at))
        {
            if (cut.Contains(at))
            {
                return true;
            }
        }
        return false;
    }

    private HashSet<string> cut = new(PathNames.Comparer);

    /// <summary>The migrations' files a database does not have yet, and that database; none where no database was read.</summary>
    private (IReadOnlySet<string> Files, Words? Database) waiting = (new HashSet<string>(), null);

    /// <summary>Marks the migrations a database has not got yet.</summary>
    public void SetWaiting(IReadOnlySet<string> files, Words? database)
    {
        if (Equals(waiting.Database, database) && waiting.Files.SetEquals(files))
        {
            return;
        }
        waiting = (files, database);
        foreach (ExplorerNode row in Rows)
        {
            Mark(row);
        }
    }

    /// <summary>Dims what was cut and waits to be pasted, and what it holds.</summary>
    public void SetCut(IReadOnlyList<string> paths)
    {
        cut = new HashSet<string>(paths, PathNames.Comparer);
        foreach (ExplorerNode row in Rows)
        {
            Mark(row);
        }
    }

    public ExplorerNode? Root { get; private set; }

    public bool IsSolutionView { get; private set; }

    /// <summary>The solution shown, whose projects say which one a file is revealed in.</summary>
    private SolutionModel? solution;

    /// <summary>The file-based programs beside the solution shown: no solution lists one, so each is a project of the
    /// folder's after the solution's own, as a folder with no solution has its programs beside its projects.</summary>
    private IReadOnlyList<ProjectModel> programs = [];

    /// <summary>The folders of the Godot projects the folder's walk found with no C# project in them (<see
    /// cref="WorkspaceModel.GodotGames"/>): those no project shown builds the game of are games of GDScript alone, which no
    /// solution lists, each a row of its own after the solution's projects (<see cref="ScriptGames"/>).</summary>
    private IReadOnlyList<string> godotGames = [];

    /// <summary>The games of GDScript alone the solution's top lists as last read.</summary>
    private List<string> scriptGamesShown = [];

    /// <summary>A folder's files, the projects among them telling which of its folders the SDK reads (<see cref="SdkFolder"/>).</summary>
    public void LoadFileSystem(string folder, IReadOnlyList<ProjectModel> within)
    {
        IsSolutionView = false;
        solution = null;
        programs = [];
        Take(within);
        Show(Folder(PathNames.Canonical(folder), 0, dimmed: false));
    }

    /// <summary>A solution: its folders, projects and items, then the programs beside it, then the Godot games of GDScript
    /// alone in the folder (<paramref name="games"/>, <see cref="godotGames"/>), each by name.</summary>
    public void LoadSolution(SolutionModel solution, IReadOnlyList<ProjectModel> beside, IReadOnlyList<string> games)
    {
        IsSolutionView = true;
        this.solution = solution;
        programs = beside;
        godotGames = games;
        Take([.. solution.Projects, .. beside]);
        int count = solution.Projects.Count() + beside.Count;
        ExplorerNode root = new(NodeKind.Solution, solution.Name, solution.Path, 0, false,
            node =>
            {
                scriptGamesShown = ScriptGames();
                return [.. Entries(solution.Entries, node.Depth + 1, null),
                    .. beside.OrderBy(p => p.Name, NameOrder.Instance).Select(p => Project(p, node.Depth + 1)),
                    .. scriptGamesShown.Select(g => ScriptGame(g, node.Depth + 1))];
            },
            ExplorerWords.Projects(count));
        Show(root);
    }

    /// <summary>The Godot games found that are of GDScript alone as the projects shown are evaluated now: those whose
    /// folder no project builds a game of (<see cref="ProjectModel.GodotFolder"/>), whose project row lists it instead.</summary>
    private List<string> ScriptGames() =>
        [.. godotGames.Where(g => !projects.Values.Any(p => p.GodotFolder is { } built && PathNames.Same(built, g))).OrderBy(g => Path.GetFileName(g), NameOrder.Instance)];

    /// <summary>A Godot game of GDScript alone's row: its folder, drawn as a Godot project, listing its files as a C# game's
    /// project row lists its Godot folder's (<see cref="ProjectFiles"/>).</summary>
    private ExplorerNode ScriptGame(string folder, int depth)
    {
        ProjectModel game = ProjectModel.OfScriptGame(folder);
        return new(NodeKind.Folder, Path.GetFileName(folder), folder, depth, false, node => HeldIn(game, string.Empty, node.Depth + 1)) { ProjectKind = ProjectKind.GodotGame };
    }

    /// <summary>A project opened alone: the project at the top, its dependencies and files under it.</summary>
    public void LoadProject(ProjectModel project)
    {
        IsSolutionView = true;
        solution = null;
        Take([project]);
        Show(Project(project, 0));
    }

    /// <summary>The projects shown, as last evaluated, by path: a project's rows read theirs from here as they are made,
    /// so one evaluated again shows anew in the rows already there (<see cref="UpdateProjects"/>).</summary>
    private readonly Dictionary<string, ProjectModel> projects = new(StringComparer.Ordinal);

    /// <summary>Each evaluated project's files by where they show, made the first time they are wanted.</summary>
    private readonly Dictionary<string, ProjectFiles> files = new(StringComparer.Ordinal);

    /// <summary>The shared projects shown, by the items file each imports: each is the home of the files it brings into
    /// the projects importing that file, which their Dependencies name it by.</summary>
    private readonly Dictionary<string, string> shared = new(PathNames.Comparer);

    /// <summary>What each project's source generators make, as last heard (<see cref="ShowGenerated"/>), by its path.</summary>
    private readonly Dictionary<string, IReadOnlyList<Roslyn.Extension.GeneratedFile>> generated = new(PathNames.Comparer);

    /// <summary>A project's Dependencies were opened while what its source generators make is not known: the window lists
    /// it, then says it through <see cref="ShowGenerated"/>, and again as it changes.</summary>
    public event Action<string>? GeneratedAsked;

    /// <summary>What each project's restore resolved, as last read (<see cref="ShowRestored"/>), by its path.</summary>
    private readonly Dictionary<string, RestoredVersions> restored = new(PathNames.Comparer);

    /// <summary>A project's Dependencies were opened while its restore is not read: the window reads it off its thread,
    /// then says it through <see cref="ShowRestored"/>, and again as a restore writes it.</summary>
    public event Action<string>? RestoreAsked;

    /// <summary>The projects whose restores the tree shows, which the window reads again as a restore writes one.</summary>
    public IReadOnlyCollection<string> RestoresShown => restored.Keys;

    /// <summary>What a project's restore resolved now: its packages under its Dependencies, opened or not, open to the
    /// packages each brings, rows made anew only where what one brings changed, every other row kept as it was. A restore
    /// that does not read (<see cref="RestoredVersions.None"/>) leaves the last one read shown, as one being written
    /// reads so for a moment, until the watcher hears it written.</summary>
    public void ShowRestored(string project, RestoredVersions read)
    {
        if (restored.TryGetValue(project, out RestoredVersions? shown) && (ReferenceEquals(shown, read) || ReferenceEquals(read, RestoredVersions.None)))
        {
            return;
        }
        restored[project] = read;
        if (Root is null)
        {
            return;
        }
        List<ExplorerNode> reloaded = [];
        foreach (ExplorerNode node in Loaded(Root, n => n.Kind is NodeKind.Dependencies or NodeKind.Framework or NodeKind.Package
            && n.Owner is { } owner && PathNames.Same(owner, project)))
        {
            if (node.Reload())
            {
                reloaded.Add(node);
            }
        }
        ShowAgain(reloaded);
    }

    /// <summary>What a project's source generators make now: its Dependencies' Source Generators, opened or not, show it,
    /// their documents' rows made anew where it changed, every other row kept as it was.</summary>
    public void ShowGenerated(string project, IReadOnlyList<Roslyn.Extension.GeneratedFile> made)
    {
        generated[project] = made;
        if (Root is null)
        {
            return;
        }
        List<ExplorerNode> reloaded = [];
        foreach (ExplorerNode node in Loaded(Root, n => n.Kind is NodeKind.Dependencies or NodeKind.Framework or NodeKind.Generators or NodeKind.Generator
            && n.Owner is { } owner && PathNames.Same(owner, project)))
        {
            if (node.Reload(n => n.Kind == NodeKind.GeneratedFile))
            {
                reloaded.Add(node);
            }
        }
        ShowAgain(reloaded);
    }

    private void Take(IEnumerable<ProjectModel> shown)
    {
        projects.Clear();
        files.Clear();
        shared.Clear();
        HashSet<string> kept = new(PathNames.Comparer);
        foreach (ProjectModel project in shown)
        {
            kept.Add(project.Path);
            projects[project.Path] = project;
            if (SharedProjects.Is(project.Path))
            {
                shared.TryAdd(SharedProjects.ItemsFileOf(project.Path), project.Path);
            }
        }
        // Kept with a project shown again, as neither is told again unchanged, so a refresh opens their rows again too.
        foreach (string gone in generated.Keys.Where(p => !kept.Contains(p)).ToList())
        {
            generated.Remove(gone);
        }
        foreach (string gone in restored.Keys.Where(p => !kept.Contains(p)).ToList())
        {
            restored.Remove(gone);
        }
    }

    private ProjectModel Current(ProjectModel project) => projects.GetValueOrDefault(project.Path, project);

    /// <summary>The folder's Node packages by their folders, which a folder's row names with its package manager.</summary>
    private Dictionary<string, NodePackage> packages = new(PathNames.Comparer);

    private IReadOnlyList<NodePackage> packagesRead = [];

    /// <summary>Takes the folder's Node packages as last read: each folder row shown now and made from now names its own.</summary>
    public void ShowPackages(IReadOnlyList<NodePackage> read)
    {
        packagesRead = read;
        packages = read.ToDictionary(p => p.Folder, PathNames.Comparer);
        if (Root is not null)
        {
            foreach (ExplorerNode node in Loaded(Root, n => n.Kind == NodeKind.Folder))
            {
                Packaged(node);
            }
        }
    }

    /// <summary>The Git submodules the folder's repository declares, by their full paths, which a folder's row marks.</summary>
    private HashSet<string> submodules = new(PathNames.Comparer);

    /// <summary>Takes the repository's submodules as last read: each folder row shown now and made from now marks its own.</summary>
    public void ShowSubmodules(IReadOnlyList<string> read)
    {
        if (submodules.SetEquals(read))
        {
            return;
        }
        submodules = new HashSet<string>(read, PathNames.Comparer);
        if (Root is not null)
        {
            foreach (ExplorerNode node in Loaded(Root, n => n.Kind == NodeKind.Folder))
            {
                Packaged(node);
            }
        }
    }

    /// <summary>A folder's row with its package's words, else a submodule's, or none where it is neither.</summary>
    private ExplorerNode Packaged(ExplorerNode node)
    {
        NodePackage? package = node.Path is { } folder ? packages.GetValueOrDefault(folder) : null;
        (node.Detail, node.Tip) = package is not null ? PackageWords(package, node.Name, packagesRead)
            : node.Path is { } path && submodules.Contains(path) ? (ExplorerWords.Submodule, ExplorerWords.SubmoduleTip) : (null, null);
        return node;
    }

    /// <summary>A file's row with its NuGet package's words, where it is a package's: the package and its version beside its
    /// name where the row stands among the project's own (<paramref name="named"/>), and on hover that it is read-only.</summary>
    private static ExplorerNode OfPackage(ExplorerNode node, bool named = true)
    {
        if (node.Path is { } path && Packages.PackageFolders.PackageOf(path) is { } package)
        {
            (node.Detail, node.Tip) = (named ? Words.Verbatim(package) : null, Refusals.PackagesFileReadOnly(package));
        }
        return node;
    }

    /// <summary>What a package's folder row says beside its name (its package manager, its own name where the folder's
    /// differs, a workspace's root as one) and on hover (what said its manager, and its scripts the run configurations).</summary>
    internal static (Words Detail, Words Tip) PackageWords(NodePackage package, string folder, IReadOnlyList<NodePackage> all)
    {
        Words manager = Words.Verbatim(NodeProjects.ProgramOf(package.Manager));
        int members = all.Count(p => p.Root is { } root && PathNames.Same(root, package.Manifest));
        Words kind = members > 0 ? ExplorerWords.PackageWorkspace(manager, members) : manager;
        Words detail = package.Name == folder ? kind : ExplorerWords.NamedPackage(Words.Verbatim(package.Name), kind);
        string[] scripts = [.. package.Runnable.Select(s => s.Name)];
        Words runs = scripts.Length == 0 ? ExplorerWords.NoScripts : ExplorerWords.ScriptsRun(scripts.Length, Plural.Listed(Words.Names(scripts)));
        return (detail, ExplorerWords.PackageTip(Words.Verbatim(package.Name), manager, Words.Verbatim(package.ManagerSource), runs));
    }

    private ProjectFiles? FilesOf(ProjectModel project)
    {
        if (Containers.ContainerConfigurations.IsComposeProject(project.Path))
        {
            // Never evaluated: what it holds is read again from its text and its folder each time, as cheap as reading a folder.
            return AsRead(project, () => new ProjectFiles(project.Folder, Containers.ContainerConfigurations.ItemsOf(project.Path), onlyItems: true));
        }
        if (SharedProjects.Is(project.Path) || SharedProjects.IsItemsFile(project.Path))
        {
            // Never evaluated either: its items file's, read again each time; a folder made in its own shows as one empty.
            string items = SharedProjects.Is(project.Path) ? SharedProjects.ItemsFileOf(project.Path) : project.Path;
            return AsRead(project, () => new ProjectFiles(project.Folder, SharedProjects.ItemsOf(items), onlyItems: false, shared: items));
        }
        if (!project.IsEvaluated && !project.IsScriptGame)
        {
            return null;
        }
        if (!files.TryGetValue(project.Path, out ProjectFiles? held))
        {
            files[project.Path] = held = new ProjectFiles(project);
        }
        return held;
    }

    /// <summary>The files read so far of the projects never evaluated while the rows are narrowed, by their paths; null outside
    /// that.</summary>
    private Dictionary<string, ProjectFiles>? narrowing;

    /// <summary>A project never evaluated as read now, or for all the rows a filter asks about, once.</summary>
    private ProjectFiles AsRead(ProjectModel project, Func<ProjectFiles> read)
    {
        if (narrowing?.TryGetValue(project.Path, out ProjectFiles? held) == true)
        {
            return held;
        }
        ProjectFiles now = read();
        narrowing?.Add(project.Path, now);
        return now;
    }

    /// <summary>Projects evaluated again: their rows read them anew, every row still there kept as it was (open, chosen,
    /// focused), and the rows that came or went put in their places; in the File System view, the folders of those whose
    /// web root came or went.</summary>
    public void UpdateProjects(IEnumerable<ProjectModel> updated)
    {
        if (Root is null)
        {
            return;
        }
        if (!IsSolutionView)
        {
            List<string> served = [];
            foreach (ProjectModel project in updated)
            {
                if (projects.TryGetValue(project.Path, out ProjectModel? before))
                {
                    projects[project.Path] = project;
                    if (before.IsWeb != project.IsWeb)
                    {
                        served.Add(project.Folder);
                    }
                }
            }
            RefreshFolders(served);
            return;
        }
        HashSet<string> changed = new(StringComparer.Ordinal);
        foreach (ProjectModel project in updated)
        {
            if (projects.ContainsKey(project.Path))
            {
                projects[project.Path] = project;
                files.Remove(project.Path);
                changed.Add(project.Path);
            }
            // A project evaluated again after a shared project's items file changed: that shared project shows it too.
            changed.UnionWith(SharedImports(project).Select(s => s.Project).OfType<string>());
        }
        if (solution is not null)
        {
            solution = solution.WithProjects(Current);
            programs = [.. programs.Select(Current)];
        }
        List<ExplorerNode> reloaded = [];
        if (solution is not null && Root.LoadedChildren is not null && !ScriptGames().SequenceEqual(scriptGamesShown, PathNames.Comparer) && Root.Reload())
        {
            // A game's folder its project now says it builds goes under that project's row, or comes back to the top.
            reloaded.Add(Root);
        }
        foreach (ExplorerNode node in Loaded(Root, n => n.Kind == NodeKind.Project && n.Path is { } path && changed.Contains(path)))
        {
            ProjectModel project = projects[node.Path!];
            node.Detail = Unloaded.Contains(project.Path) ? ExplorerWords.Unloaded : DetailOf(project);
            node.Tip = Unloaded.Contains(project.Path) ? null : TipOf(project);
            node.ProjectKind = KindOf(project);
            foreach (ExplorerNode below in Loaded(node, _ => true))
            {
                if (below.Reload())
                {
                    reloaded.Add(below);
                }
            }
        }
        // A reference to a project evaluated again shows its kind as its own row does.
        foreach (ExplorerNode reference in Loaded(Root, n => n.Kind == NodeKind.ProjectReference && n.Referenced is { } named && changed.Contains(named)))
        {
            reference.ProjectKind = KindOf(reference.Referenced!);
        }
        ShowAgain(reloaded);
    }

    public void Toggle(ExplorerNode node)
    {
        if (node.IsExpanded)
        {
            Collapse(node);
        }
        else
        {
            Expand(node);
        }
    }

    public void Expand(ExplorerNode node)
    {
        if (!node.HasChildren || node.IsExpanded)
        {
            return;
        }
        node.IsExpanded = true;
        List<ExplorerNode> shown = [.. Visible(node)];
        foreach (ExplorerNode child in shown)
        {
            Mark(child);
        }
        Rows.Open(node, shown);
    }

    public void Collapse(ExplorerNode node)
    {
        if (!node.IsExpanded)
        {
            return;
        }
        node.IsExpanded = false;
        Rows.Close(node);
    }

    /// <summary>The most projects a solution's first look opens (<see cref="OpenFirstLook"/>): one of more shows them closed
    /// under its folders, a list of its projects to choose from rather than a wall of their files.</summary>
    public const int MostProjectsOpened = 9;

    /// <summary>Opens the rows a first look at a solution wants, as it shows with no rows kept: its folders down to its
    /// projects and, where it has at most <see cref="MostProjectsOpened"/> (the programs beside it counted), each project to
    /// its Dependencies and its top files and folders, which stay closed; a project opened alone stands open already, as the
    /// top always does, and the folder's files open no further.</summary>
    public void OpenFirstLook()
    {
        if (Root is not { Kind: NodeKind.Solution } || solution is null)
        {
            return;
        }
        bool few = OpensProjects(solution);
        // Down the rows as they open: a folder's rows come in after it, so each is reached once its holder is open.
        for (int at = 0; at < Rows.Count; at++)
        {
            ExplorerNode row = Rows[at];
            if (FirstLookOpens(row, few))
            {
                Expand(row);
            }
        }
    }

    /// <summary>Opens a row put in the solution shown (a project New Project or Add Existing Project added) as a first look at
    /// the solution opens it (<see cref="OpenFirstLook"/>), so it stands as its siblings did at theirs.</summary>
    public void OpenAsFirstLook(ExplorerNode row)
    {
        if (Root is { Kind: NodeKind.Solution } && solution is not null && FirstLookOpens(row, OpensProjects(solution)))
        {
            Expand(row);
        }
    }

    /// <summary>Whether a first look at a solution opens its projects: at most <see cref="MostProjectsOpened"/>, the programs
    /// beside it counted.</summary>
    private bool OpensProjects(SolutionModel shown) => shown.Projects.Count() + programs.Count <= MostProjectsOpened;

    /// <summary>Whether a first look opens a row: a solution folder leading to a project, and a project where the solution's
    /// first look opens its projects (<paramref name="few"/>).</summary>
    private static bool FirstLookOpens(ExplorerNode row, bool few) =>
        row.Kind == NodeKind.SolutionFolder && row.Projects.Count > 0 || row.Kind == NodeKind.Project && few;

    /// <summary>What names a row from one showing of the tree to the next: its file or folder, a solution folder's place in
    /// the solution, else where it stands under its project.</summary>
    public static string KeyOf(ExplorerNode row) =>
        (row.Kind == NodeKind.SolutionFolder ? row.SolutionPath : row.Path) ?? string.Create(CultureInfo.InvariantCulture, $"{row.Owner}/{row.Depth}/{row.Kind}/{row.Name}");

    /// <summary>The keys of the rows open, in their order, as they stand without the filter: neither those it opened over
    /// them nor those open out of sight under a closed one.</summary>
    public List<string> OpenKeys()
    {
        List<string> open = [];
        if (Root is not null)
        {
            Walk(Root);
        }
        return open;

        void Walk(ExplorerNode node)
        {
            if (!openings.OpenUnfiltered(node))
            {
                return;
            }
            open.Add(KeyOf(node));
            foreach (ExplorerNode child in node.LoadedChildren ?? [])
            {
                Walk(child);
            }
        }
    }

    /// <summary>Opens the rows <paramref name="open"/> names (<see cref="KeyOf"/>) down from the top, the top itself closed
    /// where it is not among them: a tree shown anew, open as it was.</summary>
    public void OpenAgain(IReadOnlySet<string> open)
    {
        if (Root is null)
        {
            return;
        }
        if (!open.Contains(KeyOf(Root)))
        {
            Collapse(Root);
            return;
        }
        for (int at = 0; at < Rows.Count; at++)
        {
            if (Rows[at] is { HasChildren: true, IsExpanded: false } row && open.Contains(KeyOf(row)))
            {
                Expand(row);
            }
        }
    }

    /// <summary>Closes every row but the top one, the rows out of sight under a closed one too, so none opens again with
    /// its own rows open.</summary>
    public void CollapseAll()
    {
        if (Root is null)
        {
            return;
        }
        foreach (ExplorerNode row in Rows.Reverse().Where(r => r != Root && r.IsExpanded).ToList())
        {
            Collapse(row);
        }
        foreach (ExplorerNode hidden in Loaded(Root, n => n != Root && n.IsExpanded))
        {
            hidden.IsExpanded = false;
        }
    }

    /// <summary>Reads again only the folders (and projects) that hold these, keeping the rows still there as they were (open,
    /// chosen), and puts the rows that came or went in their places.</summary>
    public void RefreshFolders(IEnumerable<string> folders)
    {
        if (Root is null)
        {
            return;
        }
        HashSet<string> changed = new(folders, StringComparer.Ordinal);
        List<ExplorerNode> reloaded = [];
        foreach (ExplorerNode node in Loaded(Root, n => n.Kind switch
        {
            NodeKind.Folder => n.Path is { } folder && changed.Contains(folder),
            NodeKind.Project => n.Path is { } project && Path.GetDirectoryName(project) is { } holds && changed.Contains(holds),
            _ => false,
        }))
        {
            if (node.Reload())
            {
                reloaded.Add(node);
            }
            else if (node.LoadedChildren is null)
            {
                node.ProbeAgain();
            }
        }
        ShowAgain(reloaded);
    }

    /// <summary>Projects unloaded or loaded again: each one's row made anew in its place, every other row kept as it was;
    /// false where one is the root, the project opened alone, which only showing the tree again remakes.</summary>
    public bool ShowProjectsAgain(IReadOnlyCollection<string> paths)
    {
        if (Root is null)
        {
            return true;
        }
        if (Root is { Kind: NodeKind.Project, Path: { } top } && paths.Contains(top))
        {
            return false;
        }
        bool Picked(ExplorerNode node) => node is { Kind: NodeKind.Project, Path: { } project } && paths.Contains(project);
        List<ExplorerNode> reloaded = [];
        foreach (ExplorerNode node in Loaded(Root, n => n.LoadedChildren?.Any(Picked) == true))
        {
            if (node.Reload(Picked))
            {
                reloaded.Add(node);
            }
        }
        ShowAgain(reloaded);
        return true;
    }

    /// <summary>The rows under each node read again made anew from it as it now is, where it is shown open: those still
    /// there kept, the rest taken out or put in, and every other row left as it was.</summary>
    private void ShowAgain(List<ExplorerNode> reloaded)
    {
        foreach (ExplorerNode node in reloaded.Where(n => n.IsExpanded))
        {
            List<ExplorerNode> wanted = [.. Visible(node)];
            foreach (ExplorerNode row in wanted)
            {
                Mark(row);
            }
            Rows.ShowUnder(node, wanted);
        }
    }

    /// <summary>Those of the node and the nodes under it whose children have been read that are picked, all found before
    /// any is read again, by a walk that makes nothing for the nodes it passes.</summary>
    private static List<ExplorerNode> Loaded(ExplorerNode node, Func<ExplorerNode, bool> picked)
    {
        List<ExplorerNode> found = [];
        Walk(node);
        return found;

        void Walk(ExplorerNode at)
        {
            if (picked(at))
            {
                found.Add(at);
            }
            if (at.LoadedChildren is { } children)
            {
                foreach (ExplorerNode child in children)
                {
                    Walk(child);
                }
            }
        }
    }

    /// <summary>Opens every node down to <paramref name="path"/> and returns its row, so a file can be shown where it
    /// lives: in its folder, or in the solution, in the project it belongs to (<see cref="ProjectModel.Owning"/>), the
    /// nearest of those whose folders hold it rather than the first listed. Opens none where the view does not show it.</summary>
    public ExplorerNode? Reveal(string path)
    {
        List<ExplorerNode> above = [];
        ExplorerNode? found = Find(PathNames.Canonical(path), above.Add);
        if (found is not null)
        {
            above.ForEach(Expand);
        }
        return found;
    }

    /// <summary>A file's node where the view shows it, as <see cref="Reveal"/> finds it, by its canonical path
    /// (<see cref="PathNames.Canonical"/>), each node above it handed to <paramref name="through"/> before its children
    /// are read; null where the view does not show it.</summary>
    private ExplorerNode? Find(string full, Action<ExplorerNode> through)
    {
        if (Root is null)
        {
            return null;
        }
        string? owner = solution is null ? null : ProjectModel.Owning([.. solution.Projects, .. programs], full)?.Path;
        // A file a project takes from elsewhere shows at its Link in the project holding it, a package's own else under its row.
        string? linked = null;
        string? packaged = null;
        if (owner is null && solution is not null)
        {
            (string Folder, string Id, string Version)? package = Packages.PackageFolders.VersionOf(full);
            foreach (ProjectModel project in solution.Projects.Concat(programs))
            {
                if (FilesOf(Current(project))?.LogicalOf(full) is { } logical)
                {
                    (owner, linked) = (project.Path, logical);
                    break;
                }
                if (package is { } of && PackagesOwn(project.Path, of.Id).Any(f => f.LogicalOf(full) is not null))
                {
                    (owner, packaged) = (project.Path, of.Id);
                    break;
                }
            }
        }
        ExplorerNode node = Root;
        while (node.Path != full)
        {
            through(node);
            if (linked is not null && node.Kind == NodeKind.Project && node.Path == owner)
            {
                return FindLinked(node, linked, full, through);
            }
            if (packaged is not null && node.Kind == NodeKind.Project && node.Path == owner)
            {
                return FindPackaged(node, packaged, full, through);
            }
            if (node.Toward(full, owner) is not { } next)
            {
                return null;
            }
            node = next;
        }
        return node;
    }

    /// <summary>The node of a file a project takes from elsewhere, down its folders by where it shows, each handed to
    /// <paramref name="through"/> on the way.</summary>
    private static ExplorerNode? FindLinked(ExplorerNode project, string logical, string full, Action<ExplorerNode> through)
    {
        ExplorerNode node = project;
        string[] folders = logical.Split('/');
        foreach (string folder in folders[..^1])
        {
            through(node);
            if (node.Children?.FirstOrDefault(c => c.Kind == NodeKind.Folder && c.Name == folder) is not { } next)
            {
                return null;
            }
            node = next;
        }
        through(node);
        return node.Children?.FirstOrDefault(c => c.Path == full);
    }

    /// <summary>The node of a package's own file under the package's row in a project's Dependencies, the nearest such row
    /// first (a package referenced before one brought), down the package's folders, each node above it handed to
    /// <paramref name="through"/> on the way.</summary>
    private ExplorerNode? FindPackaged(ExplorerNode project, string id, string full, Action<ExplorerNode> through)
    {
        Dictionary<ExplorerNode, ExplorerNode> above = [];
        Queue<ExplorerNode> rows = new(project.Children?.Where(c => c.Kind == NodeKind.Dependencies) ?? []);
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        while (rows.TryDequeue(out ExplorerNode? row))
        {
            if (row.Kind == NodeKind.Package && row.Name.Equals(id, StringComparison.OrdinalIgnoreCase))
            {
                List<ExplorerNode> path = [project];
                for (ExplorerNode? at = row; at is not null; at = above.GetValueOrDefault(at))
                {
                    path.Insert(1, at);
                }
                path.ForEach(through);
                return FindIn(row, full, through);
            }
            if (row.Kind != NodeKind.Package || seen.Add(row.Name))
            {
                foreach (ExplorerNode child in row.Children?.Where(c => c.Kind is NodeKind.Framework or NodeKind.Package) ?? [])
                {
                    above[child] = row;
                    rows.Enqueue(child);
                }
            }
        }
        return null;
    }

    /// <summary>The node of a file under a row, down the folders on disk holding it.</summary>
    private static ExplorerNode? FindIn(ExplorerNode row, string full, Action<ExplorerNode> through)
    {
        ExplorerNode node = row;
        while (node.Children?.FirstOrDefault(c => c.Path == full || c.Kind == NodeKind.Folder && c.Path is { } folder && PathNames.IsUnder(full, folder)) is { } next)
        {
            if (next.Path == full)
            {
                return next;
            }
            through(next);
            node = next;
        }
        return null;
    }

    /// <summary>The rows the Explorer's filter lets through: the files it matched and every node above one; null while
    /// none is set, every row shown as its holder's opening shows it.</summary>
    private HashSet<ExplorerNode>? passing;

    /// <summary>The nodes the filter opened, those open before it was set open again (and only they) once it is cleared.</summary>
    private readonly FilterOpenings<ExplorerNode, ExplorerNode> openings = new(n => n, n => n.IsExpanded, (n, open) => n.IsExpanded = open);

    /// <summary>Whether the filter narrows the rows.</summary>
    public bool IsFiltered => passing is not null;

    /// <summary>Narrows the rows to these files where the view shows them and the nodes above them, those opened: the
    /// Explorer's filter, given the canonical paths of the files whose names match it (<see cref="PathNames.Canonical"/>,
    /// resolved where the disk's answers cost the window nothing). Rows opened or closed while it is set show only what it
    /// lets through.</summary>
    public void Filter(IEnumerable<string> canonical)
    {
        if (Root is null)
        {
            return;
        }
        HashSet<ExplorerNode> through = new(ReferenceEqualityComparer.Instance);
        passing = new(ReferenceEqualityComparer.Instance) { Root };
        narrowing = new(StringComparer.Ordinal);
        try
        {
            foreach (string file in canonical)
            {
                List<ExplorerNode> above = [];
                if (Find(file, above.Add) is { IsFile: true } found)
                {
                    passing.Add(found);
                    passing.UnionWith(above);
                    through.UnionWith(above);
                }
            }
        }
        finally
        {
            narrowing = null;
        }
        openings.Filter(Loaded(Root, n => n.Opens), through.Where(n => n.HasChildren));
        ShowAll();
    }

    /// <summary>Every row again, open as it was before the filter was set.</summary>
    public void Unfilter()
    {
        if (Root is null || passing is null)
        {
            passing = null;
            openings.Forget();
            return;
        }
        passing = null;
        openings.Clear(Loaded(Root, n => n.Opens));
        ShowAll();
    }

    /// <summary>The root and the rows its opening shows, as the filter lets them through.</summary>
    private void ShowAll()
    {
        List<ExplorerNode> wanted = [Root!, .. Root!.IsExpanded ? Visible(Root) : Enumerable.Empty<ExplorerNode>()];
        foreach (ExplorerNode row in wanted)
        {
            Mark(row);
        }
        Rows.Show(wanted);
    }

    private void Show(ExplorerNode root)
    {
        passing = null;
        openings.Forget();
        Rows.Clear();
        Root = root;
        Mark(root);
        Rows.Add(root);
        Expand(root);
    }

    /// <summary>Nothing shown, as before a folder opens and once its solution is closed.</summary>
    public void Clear()
    {
        passing = null;
        openings.Forget();
        Rows.Clear();
        Root = null;
        solution = null;
        programs = [];
        IsSolutionView = false;
    }

    /// <summary>The projects unloaded, by path: shown dimmed, with nothing under them. The open folder's own set, which
    /// its session keeps.</summary>
    public ISet<string> Unloaded { get; set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Why the folder has no .NET SDK to evaluate its projects with, which hovering a project's row says; null
    /// while it has one.</summary>
    private Words? noSdk;

    /// <summary>The folder came to have no .NET SDK (<paramref name="why"/>), or has one again (null): each project's
    /// row says "(no SDK)" meanwhile, and once it has one, what it said before.</summary>
    public void ShowSdk(Words? why)
    {
        if (why == noSdk)
        {
            return;
        }
        noSdk = why;
        if (Root is null)
        {
            return;
        }
        foreach (ExplorerNode node in Loaded(Root, n => n.Kind == NodeKind.Project && n.Path is { } path && !Unloaded.Contains(path)))
        {
            ProjectModel project = projects[node.Path!];
            node.Detail = DetailOf(project);
            node.Tip = TipOf(project);
        }
    }

    /// <summary>A level of the solution, whatever order the file declares: its folders, then its projects, then the
    /// files a folder holds, each by name.</summary>
    private List<ExplorerNode> Entries(IEnumerable<SolutionEntry> entries, int depth, string? folder) =>
        [.. entries
            .OrderBy(e => e switch { SolutionFolder => 0, ProjectModel or WebSite => 1, _ => 2 })
            .ThenBy(e => e.Name, NameOrder.Instance)
            .Select(e => Entry(e, depth, folder))];

    private ExplorerNode Entry(SolutionEntry entry, int depth, string? parent) => entry switch
    {
        SolutionFolder folder => new ExplorerNode(NodeKind.SolutionFolder, folder.Name, null, depth, false,
            node => Entries(folder.Children, node.Depth + 1, folder.Path)) { SolutionPath = folder.Path, Projects = [.. ProjectsIn(folder)], Loose = [.. LooseIn(folder)] },
        ProjectModel project => Project(project, depth),
        WebSite site => Folder(site.Folder, depth, dimmed: !Directory.Exists(site.Folder)),
        SolutionItem item => new ExplorerNode(NodeKind.File, item.Name, item.Path, depth, !item.IsThere, null) { SolutionPath = parent },
        _ => throw new UnreachableException($"Unknown solution entry {entry}"),
    };

    /// <summary>The projects a solution folder holds, at any depth, by their files.</summary>
    private static IEnumerable<string> ProjectsIn(SolutionFolder folder) =>
        folder.Children.SelectMany(IEnumerable<string> (child) => child switch { ProjectModel project => [project.Path], SolutionFolder inner => ProjectsIn(inner), _ => [] });

    /// <summary>What a solution folder holds that is no project's, at any depth: its loose files and its web sites' folders.</summary>
    private static IEnumerable<SolutionEntry> LooseIn(SolutionFolder folder) =>
        folder.Children.SelectMany(IEnumerable<SolutionEntry> (child) => child switch { SolutionItem or WebSite => [child], SolutionFolder inner => LooseIn(inner), _ => [] });

    /// <summary>The projects a row stands for: a project, or the loaded ones anywhere under a solution folder; never a shared
    /// project, which builds nothing of its own.</summary>
    public IEnumerable<string> ProjectsOf(ExplorerNode node) => node.Kind switch
    {
        NodeKind.Project when node.Path is { } project && !node.IsShared => [project],
        NodeKind.SolutionFolder => (node.Children ?? []).SelectMany(ProjectsOf).Where(p => !Unloaded.Contains(p)),
        _ => [],
    };

    /// <summary>Opens the solution folders down to one (by its path in the solution) and returns its row.</summary>
    public ExplorerNode? RevealSolutionFolder(string path)
    {
        ExplorerNode? node = Root;
        while (node is not null && node.SolutionPath != path)
        {
            Expand(node);
            node = node.Children?.FirstOrDefault(c => c.Kind == NodeKind.SolutionFolder && path.StartsWith(c.SolutionPath!, StringComparison.Ordinal));
        }
        return node;
    }

    /// <summary>"Show files with the same names as nested": a project's files nest by name as well as by what the
    /// project says they depend on.</summary>
    public bool NestFiles { get; set; } = true;

    /// <summary>How a project's files nest under one another: by its DependentUpon, and by name when asked; and once it
    /// is evaluated, the files it holds.</summary>
    private sealed record Nesting(ProjectModel Project, bool ByName, ProjectFiles? Files = null);

    /// <summary>A project's row: once MSBuild has evaluated it, its files are the ones it holds as evaluated
    /// (<see cref="ProjectFiles"/>); until then, or when it could not be, the files in its folder; a Docker Compose
    /// project's, the files its text names.</summary>
    private ExplorerNode Project(ProjectModel given, int depth) => Unloaded.Contains(given.Path)
        ? new(NodeKind.Project, given.Name, given.Path, depth, dimmed: true, null, ExplorerWords.Unloaded)
        : new(NodeKind.Project, given.Name, given.Path, depth, !given.Exists, node =>
        {
            if (Current(given).IsElsewhere)
            {
                return [];
            }
            // A Docker Compose project, a shared project and a setup project reference nothing, nor does one that is not there: files alone.
            List<ExplorerNode> children = Containers.ContainerConfigurations.IsComposeProject(given.Path) || SharedProjects.Is(given.Path) || VisualStudioProjects.IsSetup(given.Path) || !Current(given).Exists ? []
                : [Dependencies(given, node.Depth + 1)];
            children.AddRange(HeldIn(given, string.Empty, node.Depth + 1));
            return children;
        }, DetailOf(Current(given))) { Tip = TipOf(Current(given)), ProjectKind = KindOf(Current(given)), IsMissing = !given.Exists && !given.IsElsewhere };

    /// <summary>What a project builds as its evaluation says; <see cref="ProjectKind.Other"/> while it is unloaded.</summary>
    private ProjectKind KindOf(ProjectModel project) => Unloaded.Contains(project.Path) ? ProjectKind.Other : ProjectKinds.Of(project);

    /// <summary>What a project a row names builds: one shown as last evaluated, else as its file alone says.</summary>
    private ProjectKind KindOf(string project) => KindOf(projects.TryGetValue(project, out ProjectModel? known) ? known : ProjectModel.Unevaluated(project));

    /// <summary>What a project's row says beside its name: its frameworks, "Browser" before those of one whose code
    /// runs there, and off Windows those that run only on Windows (a WPF or Windows Forms app's); or that its file is not there, the folder has no SDK to evaluate it with,
    /// or MSBuild could not.</summary>
    private Words? DetailOf(ProjectModel project)
    {
        if (project.IsElsewhere)
        {
            return ExplorerWords.Elsewhere;
        }
        if (SharedProjects.Is(project.Path))
        {
            return ExplorerWords.Shared;
        }
        if (!project.Exists)
        {
            return ExplorerWords.NotFound;
        }
        if (noSdk is not null)
        {
            return ExplorerWords.NoSdk;
        }
        if (project.Problem is not null)
        {
            return ExplorerWords.LoadFailed;
        }
        if (project.ShownFrameworks.Count == 0)
        {
            return null;
        }
        Words frameworks = Words.Verbatim(string.Join(", ", project.ShownFrameworks));
        IReadOnlyList<(string Framework, string Desktop)> windowsOnly = project.WindowsOnly;
        // The mark first, so a narrow Solution view still shows it.
        return project.RunsInBrowser ? ExplorerWords.InBrowser(frameworks)
            : windowsOnly.Count == 0 ? frameworks
            : windowsOnly.Count >= project.TargetFrameworks.Count ? ExplorerWords.WindowsOnly(frameworks)
            : ExplorerWords.SomeWindowsOnly(frameworks, Words.Verbatim(string.Join(", ", windowsOnly.Select(w => w.Framework))));
    }

    /// <summary>What hovering a project's row says: where its file was looked for, for one not there; why the folder has no
    /// SDK, or MSBuild could not read it; why a database project of the older format isn't built, or what isn't made of one whose
    /// package only Visual Studio's own steps make; else, for a Windows-only one, why, and what Passenger still does with it here.</summary>
    private Words? TipOf(ProjectModel project) => project.IsElsewhere ? ExplorerWords.ElsewhereTip(Words.Verbatim(project.Name)) : SharedProjects.Is(project.Path) ? SharedTip(project)
        : !project.Exists ? ExplorerWords.NotFoundTip(Words.Verbatim(project.Path))
        : noSdk ?? (project.Problem is { } failed ? Passenger.App.Run.LaunchWords.PublishDidNotLoad(project.Shown, failed) : (project.DataToolsUnbuilt ?? project.PackageUnmade) is { } unbuilt ? unbuilt : project.WindowsOnly is [(string framework, _), ..] && project.RunsOnlyOnWindows(framework) is { } why
            ? ExplorerWords.WindowsOnlyTip(why, Words.Verbatim(project.Name))
            : null);

    /// <summary>What hovering a shared project's row says: whose code its files are, as the projects shown import its items.</summary>
    private Words SharedTip(ProjectModel project)
    {
        List<string> importing = [.. projects.Values.Where(p => SharedImports(p).Any(s => s.Project == project.Path)).Select(p => p.Name)
            .Order(NameOrder.Instance)];
        Words items = Words.Verbatim(Path.GetFileName(SharedProjects.ItemsFileOf(project.Path)));
        return importing.Count == 0 ? ExplorerWords.SharedUnimported(items)
            : ExplorerWords.SharedImported(Plural.Listed(Words.Names(importing)), importing.Count, items);
    }

    /// <summary>The shared projects' items files a project imports, as evaluated, each with the shared project shown for it
    /// (null for one the view shows none for).</summary>
    private IEnumerable<(string Items, string? Project)> SharedImports(ProjectModel project) =>
        (project.Evaluated?.Inputs ?? []).Select(i => i.Path).Where(SharedProjects.IsItemsFile).Distinct(PathNames.Comparer)
            .Select(items => (items, shared.GetValueOrDefault(items)));

    /// <summary>A shared project a project imports, under its Dependencies: a name alone where the view shows that shared
    /// project, else what it holds under it, as nowhere else shows its files.</summary>
    private ExplorerNode SharedLeaf(ProjectModel owner, (string Project, string? Apart) shown, string? project, int depth)
    {
        string named = shown.Project;
        string name = Path.GetFileNameWithoutExtension(named);
        ProjectModel holder = ProjectModel.Unevaluated(named);
        return new(NodeKind.SharedProject, name, null, depth, false, project is null ? node => HeldIn(holder, string.Empty, node.Depth + 1) : null,
            shown.Apart is { } apart ? Clauses.Beside(apart, ExplorerWords.Shared) : ExplorerWords.Shared)
        {
            Owner = owner.Path,
            Referenced = named,
            ProjectKind = ProjectKinds.Of(holder),
        };
    }

    /// <summary>The file a shared project's row under the Dependencies of what imports its items is named for: the shared project the
    /// view shows, else the one beside the items file, else that file.</summary>
    private static string NamedFor(string items, string? project) => project ?? Beside(items) ?? items;

    /// <summary>The shared project beside an items file whose items it is, which no row shows; null for none.</summary>
    private static string? Beside(string items)
    {
        try
        {
            return Directory.EnumerateFiles(Path.GetDirectoryName(items)!, "*" + SharedProjects.Extension).Select(PathNames.Canonical)
                .FirstOrDefault(p => PathNames.Same(SharedProjects.ItemsFileOf(p), items));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A project's dependencies as MSBuild evaluates them: for a project of one framework, it with the
    /// projects and packages it references; for a multi-targeted one, each framework with its own; then the shared
    /// projects it imports the items of. In a folder not trusted nothing evaluates it, which one row says.</summary>
    private ExplorerNode Dependencies(ProjectModel given, int depth) =>
        new(NodeKind.Dependencies, DependenciesName, null, depth, false, node =>
        {
            ProjectModel project = Current(given);
            int below = node.Depth + 1;
            if (Untrusted && project.Evaluated is null)
            {
                return [new ExplorerNode(NodeKind.TrustOffer, ExplorerWords.TrustToRead.English, null, below, false, null) { Owner = given.Path, Shown = ExplorerWords.TrustToRead, Tip = Refusals.Untrusted }];
            }
            List<ExplorerNode> children = [];
            IReadOnlyList<FrameworkDependencies> frameworks = project.Evaluated?.Dependencies ?? [];
            if (frameworks is [{ Framework: not null }, ..])
            {
                children.AddRange(frameworks.Select(f => new ExplorerNode(NodeKind.Framework, f.Framework!, null, below, false, framework =>
                {
                    // Read when opened, so one evaluated again shows its packages as they are now.
                    ProjectModel now = Current(given);
                    FrameworkDependencies? its = now.Evaluated?.Dependencies.FirstOrDefault(d => d.Framework == framework.Name);
                    return [.. Referenced(now, (its?.Projects ?? []).Select(PathNames.Canonical), its?.Assemblies ?? [], its?.Packages ?? [], framework.Depth + 1, framework.Name),
                        .. Generators(now.Path, framework.Name, framework.Depth + 1)];
                })
                {
                    Owner = given.Path,
                }));
            }
            else
            {
                children.AddRange(project.ShownFrameworks.Select(f => Leaf(NodeKind.Framework, f, null, below, project)));
                FrameworkDependencies? single = frameworks is [{ } one] ? one : null;
                children.AddRange(Referenced(project, project.ProjectReferences, single?.Assemblies ?? [], single?.Packages ?? [], below, null));
            }
            if (frameworks is not [{ Framework: not null }, ..])
            {
                children.AddRange(Generators(project.Path, null, below));
            }
            children.AddRange(BuildsCode(given, below));
            (string Items, string? Project)[] imports = [.. SharedImports(project).OrderBy(s => Path.GetFileName(s.Items), NameOrder.Instance)];
            children.AddRange(imports.Zip(ApartOf([.. imports.Select(s => NamedFor(s.Items, s.Project))]), (s, named) => SharedLeaf(project, named, s.Project, below)));
            if (!generated.ContainsKey(project.Path))
            {
                GeneratedAsked?.Invoke(project.Path);
            }
            if (!restored.ContainsKey(project.Path))
            {
                RestoreAsked?.Invoke(project.Path);
            }
            return children;
        }) { Owner = given.Path, Shown = ExplorerWords.Dependencies };

    /// <summary>Whether the folder is not trusted, so none of its projects is evaluated.</summary>
    public bool Untrusted { get; private set; }

    /// <summary>The folder came to be trusted, or no longer is: what stands for the dependencies nothing read goes or comes.</summary>
    public void ShowTrust(bool untrusted)
    {
        if (untrusted == Untrusted)
        {
            return;
        }
        Untrusted = untrusted;
        if (Root is not null)
        {
            ShowAgain([.. Loaded(Root, n => n.Kind == NodeKind.Dependencies).Where(n => n.Reload())]);
        }
    }

    /// <summary>The Dependencies row's name, which its words show in the person's language.</summary>
    public const string DependenciesName = "Dependencies";

    /// <summary>The Source Generators row's name, which its words show in the person's language.</summary>
    [VerbatimWords("the name the row is known by, which its words say in the person's language")]
    public const string GeneratorsName = "Source Generators";

    /// <summary>A project's Source Generators, of one target framework's build where it has several: each generator by its
    /// type's name, its assembly beside it, the documents it makes under it by their hint names; none where its generators
    /// make nothing, or what they make is not known yet. Each row reads what is known as it is made, so one read again
    /// shows it as it is now.</summary>
    private IEnumerable<ExplorerNode> Generators(string project, string? framework, int depth)
    {
        if (!Made(project, framework).Any())
        {
            yield break;
        }
        yield return new ExplorerNode(NodeKind.Generators, GeneratorsName, null, depth, false, node =>
            [.. Made(project, framework).GroupBy(f => (f.Generator, f.Assembly)).OrderBy(g => TypeNames.Short(g.Key.Generator), NameOrder.Instance)
                .Select(g => new ExplorerNode(NodeKind.Generator, TypeNames.Short(g.Key.Generator), null, node.Depth + 1, false, generator =>
                    [.. Made(project, framework).Where(f => (f.Generator, f.Assembly) == g.Key).OrderBy(f => f.Hint, NameOrder.Instance)
                        .Select(f => new ExplorerNode(NodeKind.GeneratedFile, f.Hint, null, generator.Depth + 1, false, null)
                        {
                            Owner = project,
                            Referenced = f.Uri,
                            MadeBy = ExplorerWords.MadeByGenerator(Words.Verbatim(TypeNames.Short(f.Generator))),
                        })],
                    Words.Verbatim(g.Key.Assembly))
                {
                    Owner = project,
                    Referenced = g.Key.Generator,
                    Tip = ExplorerWords.GeneratorTip(Words.Verbatim(g.Key.Generator), Words.Verbatim(g.Key.Assembly)),
                })])
        {
            Owner = project,
            Shown = ExplorerWords.SourceGenerators,
        };
    }

    /// <summary>The code a project's build wrote for it to compile of no file the project shows, by name, under one row of
    /// its Dependencies; none where its builds made none, or none is known yet. Two of one name (a framework's each) say
    /// what tells them apart (<see cref="NamesApart"/>).</summary>
    private IEnumerable<ExplorerNode> BuildsCode(ProjectModel given, int depth)
    {
        if (FilesOf(Current(given)) is not { MadeAlone.Count: > 0 })
        {
            yield break;
        }
        yield return new ExplorerNode(NodeKind.BuildsCode, ExplorerWords.BuildsCode.English, null, depth, false, node =>
        {
            List<string> made = FilesOf(Current(given))?.MadeAlone ?? [];
            IReadOnlyDictionary<string, string> apart = NamesApart.OfEach(made, null);
            return [.. made.OrderBy(path => Path.GetFileName(path), NameOrder.Instance).ThenBy(path => path, NameOrder.Instance)
                .Select(path => new ExplorerNode(NodeKind.File, Path.GetFileName(path), path, node.Depth + 1, false, null,
                    apart.TryGetValue(path, out string? told) ? Words.Verbatim(told) : null)
                {
                    Owner = given.Path,
                    MadeBy = ExplorerWords.MadeByBuild,
                    Built = true,
                })];
        })
        {
            Owner = given.Path,
            Shown = ExplorerWords.BuildsCode,
        };
    }

    /// <summary>What a project's source generators make, of one framework's build where one is named.</summary>
    private IEnumerable<Roslyn.Extension.GeneratedFile> Made(string project, string? framework) =>
        (generated.GetValueOrDefault(project) ?? []).Where(f => framework is null || string.Equals(f.Framework, framework, StringComparison.OrdinalIgnoreCase));

    /// <summary>The projects, assemblies and packages a project (or one framework of it, <paramref name="framework"/>)
    /// references, each project by its kind, with what tells it apart from another of its name (<see cref="ApartOf"/>), each
    /// assembly by its name, its file in its tip; packages the SDK adds of itself are left out.</summary>
    private IEnumerable<ExplorerNode> Referenced(ProjectModel project, IEnumerable<string> referenced, IReadOnlyList<AssemblyDependency> assemblies,
        IReadOnlyList<PackageDependency> packages, int depth, string? framework) =>
        ApartOf([.. referenced]).Select(r => Leaf(NodeKind.ProjectReference, Path.GetFileNameWithoutExtension(r.Project), r.Apart is { } apart ? Words.Verbatim(apart) : null, depth, project, r.Project, KindOf(r.Project)))
            .Concat(assemblies.OrderBy(a => a.Name, NameOrder.Instance).Select(a => AssemblyLeaf(project, a, depth)))
            .Concat((packages.Count > 0 ? packages.Where(p => !p.Implicit).Select(p => (p.Name, p.Version)) : project.Packages)
                .Select(p => PackageNode(project.Path, framework, p.Name, p.Version is { } version ? Words.Verbatim(version) : null, depth, [])));

    /// <summary>Projects a row's children name, each with what tells it apart from another of its name, in the solution or among
    /// them: the folder it is in, by where it differs; null for a name none shares.</summary>
    private IEnumerable<(string Project, string? Apart)> ApartOf(IReadOnlyList<string> named) =>
        named.Zip(NamesApart.OfNamed([.. named.Select(p => (p, Path.GetFileNameWithoutExtension(p)))]), (p, told) => (p, projects.GetValueOrDefault(p)?.Apart ?? told));

    /// <summary>An assembly a project references, by its name, the file it names (from the solution's folder) in its tip.</summary>
    private ExplorerNode AssemblyLeaf(ProjectModel project, AssemblyDependency assembly, int depth)
    {
        string? file = assembly.Path is { } path ? PathNames.Canonical(path) : null;
        ExplorerNode leaf = Leaf(NodeKind.AssemblyReference, assembly.Name, null, depth, project, file);
        leaf.Tip = file is null ? null : Words.Verbatim(PathNames.Shown(file, solution is { } open ? Path.GetDirectoryName(open.Path) : Root?.Path));
        return leaf;
    }

    /// <summary>A package a project gets: one it references by the version it gives, or one a package brings, by the version
    /// its restore resolved, a newer one than asked said so. Once the restore is read, the packages it brings are under it
    /// as their own rows, opened in turn, a package reached twice shown each time; one it is brought through again
    /// (<paramref name="through"/>, the packages above it) stands alone.</summary>
    private ExplorerNode PackageNode(string project, string? framework, string id, Words? detail, int depth, IReadOnlyList<string> through, Words? tip = null)
    {
        IReadOnlyList<RestoredDependency> brings = Brings(project, framework, id, through);
        List<ProjectFiles> own = PackagesOwn(project, id);
        string[] nested = [.. own.SelectMany(f => f.Paths), .. brings.Select(d => d.Id)];
        return new ExplorerNode(NodeKind.Package, id, null, depth, false, nested.Length == 0 ? null : node =>
            [.. PackagesOwn(project, id).SelectMany(files => PackageHeld(files, string.Empty, node.Depth + 1)),
                .. Brings(project, framework, id, through).Select(d => PackageNode(project, framework, d.Id,
                d.Differs ? ExplorerWords.AskedVersion(Words.Verbatim(d.Version), Words.Verbatim(d.AskedBriefly)) : Words.Verbatim(d.Version), node.Depth + 1, [.. through, id],
                d.Differs ? ExplorerWords.AsksForResolved(Words.Verbatim(id), d.AskedSaid, Words.Verbatim(d.Version)) : ExplorerWords.AsksFor(Words.Verbatim(id), d.AskedSaid)))], detail)
        {
            Owner = project,
            Through = through,
            Nested = nested.Length == 0 ? null : string.Join('/', nested),
            Tip = tip,
        };
    }

    /// <summary>The files a project holds of a NuGet package (by its id) that the package's own build file names with no Link
    /// of its own, by where each lies in the package's version folder, one for each version its frameworks take.</summary>
    private List<ProjectFiles> PackagesOwn(string project, string id) =>
        [.. (projects.GetValueOrDefault(project)?.HeldItems ?? [])
            .Where(i => i is { Packaged: true, Link: null })
            .Select(i => (Item: i, Package: Packages.PackageFolders.VersionOf(i.Path)))
            .Where(p => p.Package is { } found && found.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            .GroupBy(p => p.Package!.Value.Folder, PathNames.Comparer)
            .Select(g => new ProjectFiles(g.Key, g.Select(p => p.Item), onlyItems: true))];

    /// <summary>What a package's row holds of its own files at one place in its version folder: the folders, then the files,
    /// each by name, every one the package's and read-only.</summary>
    private static List<ExplorerNode> PackageHeld(ProjectFiles files, string relative, int depth) =>
        [.. files.FoldersIn(relative).Order(NameOrder.Instance).Select(name => relative.Length == 0 ? name : $"{relative}/{name}")
            .Select(inner => new ExplorerNode(NodeKind.Folder, Path.GetFileName(inner), files.PathOf(inner), depth, false, node => PackageHeld(files, inner, node.Depth + 1))),
            .. files.FilesIn(relative).OrderBy(f => f.Name, NameOrder.Instance)
                .Select(f => OfPackage(new ExplorerNode(NodeKind.File, f.Name, f.Path, depth, false, null), named: false))];

    /// <summary>What a package brings in a project's restore as last read, none where it is reached through itself.</summary>
    private IReadOnlyList<RestoredDependency> Brings(string project, string? framework, string id, IReadOnlyList<string> through) =>
        restored.TryGetValue(project, out RestoredVersions? read) && !through.Contains(id, StringComparer.OrdinalIgnoreCase) ? read.DependenciesOf(framework, id) : [];

    private static ExplorerNode Leaf(NodeKind kind, string name, Words? detail, int depth, ProjectModel owner, string? referenced = null, ProjectKind built = ProjectKind.Other) =>
        new(kind, name, null, depth, false, null, detail) { Owner = owner.Path, Referenced = referenced, ProjectKind = built };

    private ExplorerNode Folder(string path, int depth, bool dimmed, Nesting? nesting = null) => Packaged(
        new(NodeKind.Folder, Path.GetFileName(path) is { Length: > 0 } name ? name : path, path, depth, dimmed,
            node => Contents(path, node.Depth + 1, node.IsDimmed, skip: null, nesting)) { SdkFolder = SdkFolderAt(path) });

    /// <summary>What the SDK makes of a folder on disk, as the shown projects whose folder holds it read it; most folders'
    /// names alone say it is none.</summary>
    private SdkFolder? SdkFolderAt(string path)
    {
        string name = Path.GetFileName(path);
        if (!name.Equals(PropertiesFolder, StringComparison.OrdinalIgnoreCase) && !name.Equals(WebRootFolder, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        string? holder = Path.GetDirectoryName(path);
        foreach (ProjectModel project in projects.Values)
        {
            if (holder is not null && PathNames.Same(project.Folder, holder) && SdkFolderOf(project, name) is { } read)
            {
                return read;
            }
        }
        return null;
    }

    private const string PropertiesFolder = "Properties";
    private const string WebRootFolder = "wwwroot";

    /// <summary>What the SDK makes of a folder of a project, by where it is in it ('/' between folders): Properties at the
    /// top of a project (a file-based program and a shared project have their own), the wwwroot at a web project's top.</summary>
    private static SdkFolder? SdkFolderOf(ProjectModel project, string relative) =>
        Names(project, relative, PropertiesFolder) && !project.IsProgram && !project.IsScriptGame && !SharedProjects.Is(project.Path) ? SdkFolder.Properties
        : Names(project, relative, WebRootFolder) && project.IsWeb ? SdkFolder.WebRoot
        : null;

    /// <summary>Whether a place in a project names one of the SDK's folders at its top, in the letter case the project's
    /// folder tells.</summary>
    private static bool Names(ProjectModel project, string relative, string folder) =>
        relative.Equals(folder, StringComparison.OrdinalIgnoreCase) && PathNames.Same(Path.Join(project.Folder, relative), Path.Join(project.Folder, folder));

    /// <summary>Where a row goes among its folder's: the SDK's folders first, in their order, then the rest as they came.</summary>
    private static int Listed(ExplorerNode node) => node.SdkFolder is { } read ? (int)read : int.MaxValue;

    /// <summary>What a project holds at one place in it (its top, or a folder of it), read as it is now: once evaluated,
    /// the files it holds there; until then, or when it could not be, the files on disk there.</summary>
    private List<ExplorerNode> HeldIn(ProjectModel given, string relative, int depth, bool dimmed = false)
    {
        ProjectModel project = Current(given);
        ProjectFiles? files = FilesOf(project);
        Nesting nesting = new(project, NestFiles, files);
        if (files is null && project.IsProgram)
        {
            // Its folder is not its own: until its evaluation says what it includes, its C# file alone.
            return [new ExplorerNode(NodeKind.File, Path.GetFileName(project.Path), project.Path, depth, dimmed, null)];
        }
        if (files is null)
        {
            string folder = relative.Length == 0 ? project.Folder : Path.Combine(project.Folder, relative.Replace('/', Path.DirectorySeparatorChar));
            return Contents(folder, depth, dimmed, skip: relative.Length == 0 ? project.Path : null, nesting, given);
        }
        return Held(given, files, relative, depth, nesting, dimmed);
    }

    /// <summary>A folder of an evaluated project: what the project holds in it, by where each file shows (a linked file at
    /// its Link), whether or not the folder is on disk; dimmed, with all it holds, where the folder's walks pass over it.</summary>
    private ExplorerNode HeldFolder(ProjectModel given, string path, string relative, int depth, bool dimmed, bool? holds = null, string? placedBy = null) => Packaged(
        new(NodeKind.Folder, Path.GetFileName(relative), path, depth, dimmed || IgnoredFolders.Is(path), node => HeldIn(given, relative, node.Depth + 1, node.IsDimmed))
        {
            SdkFolder = SdkFolderOf(Current(given), relative),
            Holds = holds,
            PlacedBy = placedBy,
        });

    /// <summary>Whether an evaluated project holds anything shown at one place in it (<see cref="Held"/>): a folder, a file,
    /// or one its shared items file leaves out.</summary>
    private static bool HoldsAny(ProjectFiles files, string relative) =>
        files.FoldersIn(relative).Any() || files.FilesIn(relative).Any(f => !FolderWalk.IsMomentary(f.Name)) || files.UnlistedIn(relative).Any();

    /// <summary>What an evaluated project holds at one place in it: its folders (the SDK's first), then its files, each by
    /// name, a file's dependents nested under it; a folder on disk with nothing in it at all shows too, as one just made does,
    /// and in a Godot game's Godot folder all Godot's own, each folder's chevron found off the window's thread, as the Files
    /// view finds it.</summary>
    private List<ExplorerNode> Held(ProjectModel given, ProjectFiles files, string relative, int depth, Nesting nesting, bool dimmed)
    {
        List<ExplorerNode> nodes = [.. files.FoldersIn(relative)
            .Order(NameOrder.Instance)
            .Select(name => relative.Length == 0 ? name : $"{relative}/{name}")
            .Select(inner => HeldFolder(given, files.PathOf(inner), inner, depth, dimmed, files.IsGodots(inner) ? null : HoldsAny(files, inner), files.PackagePlacing(inner)))
            .OrderBy(Listed)];
        List<(string Name, string Path)> held = [.. files.FilesIn(relative)
            .Where(f => !FolderWalk.IsMomentary(f.Name))
            .OrderBy(f => f.Name, NameOrder.Instance)];
        IReadOnlyDictionary<string, MigrationFile> migrations = MigrationFile.Among(held, f => f.Path);
        held = MigrationFile.NewestFirst(held, f => f.Path, migrations);
        IReadOnlyDictionary<string, string> parents = FileNesting.Parents([.. held.Select(f => f.Path)], files.DependentUpon, nesting.ByName);
        ILookup<string, string> nestedUnder = NestedUnder(held.Select(f => f.Path), parents);
        List<ExplorerNode> shown = [];
        ProjectModel project = Current(given);
        // A file the project holds from outside its folder, but a package's, its game's or its build's, is a link the project's own row takes out.
        string? Linker(string path) => files.Items is null && !project.IsProgram && !PathNames.IsUnder(path, project.Folder)
            && Packages.PackageFolders.PackageOf(path) is null && !files.InGodotFolder(path) && !files.IsMade(path) ? project.Path : null;
        // The build's own code says what it is made from, the file whose row it is under.
        Words? MadeOf(string path) => !files.IsMade(path) ? MigrationFile.IsEfsOwn(path, migrations) ? ExplorerWords.MadeByEf : null
            : files.DependentUpon.TryGetValue(path, out string? source) ? ExplorerWords.MadeByBuildFrom(Words.Verbatim(Path.GetFileName(source))) : ExplorerWords.MadeByBuild;
        foreach ((string name, string path) in held.Where(f => !parents.ContainsKey(f.Path)))
        {
            List<string> nested = [.. nestedUnder[path]];
            // A framework's each of one piece of the build's code says what tells it apart.
            IReadOnlyDictionary<string, string>? apart = nested.Count > 1 ? NamesApart.OfEach(nested, null) : null;
            shown.Add(OfPackage(nested.Count == 0
                ? new ExplorerNode(NodeKind.File, name, path, depth, dimmed, null) { Shared = files.Items, LinkedBy = Linker(path), MadeBy = MadeOf(path), Built = files.IsMade(path), Migration = migrations.GetValueOrDefault(path) }
                : new ExplorerNode(NodeKind.File, name, path, depth, dimmed, node =>
                    [.. nested.Select(n => OfPackage(new ExplorerNode(NodeKind.File, Path.GetFileName(n), n, node.Depth + 1, dimmed, null, apart is not null && apart.TryGetValue(n, out string? told) ? Words.Verbatim(told) : null)
                    {
                        Shared = files.Items,
                        LinkedBy = Linker(n),
                        MadeBy = MadeOf(n),
                        Built = files.IsMade(n),
                    }))])
                {
                    Nested = string.Join('/', nested.Select(Path.GetFileName)),
                    Shared = files.Items,
                    LinkedBy = Linker(path),
                    MadeBy = MadeOf(path),
                    Built = files.IsMade(path),
                    Migration = migrations.GetValueOrDefault(path),
                }));
        }
        // A shared project's folder shows what its items file leaves out too, dimmed, for Include in Project to take in.
        shown.AddRange(files.UnlistedIn(relative).Select(f => new ExplorerNode(NodeKind.File, f.Name, f.Path, depth, dimmed: true, null)
        {
            Shared = files.Items,
            Unlisted = true,
            Tip = ExplorerWords.Unlisted(Words.Verbatim(Path.GetFileName(files.Items!))),
        }));
        nodes.AddRange(files.Items is null ? shown : shown.OrderBy(n => n.Name, NameOrder.Instance));
        return nodes;
    }

    /// <summary>A folder's entries, folders first (the SDK's first of all), what is there for a moment alone left out, a
    /// save's temporary file or a build's (nothing reads the folder again once the work is done); a project hides its own build output and file, and nests its files under
    /// those they belong to.</summary>
    private List<ExplorerNode> Contents(string folder, int depth, bool dimmed, string? skip, Nesting? nesting, ProjectModel? within = null)
    {
        List<FileSystemInfo> entries;
        IReadOnlyDictionary<string, MigrationFile> migrations;
        try
        {
            entries = [.. new DirectoryInfo(folder).EnumerateFileSystemInfos()
                .Where(ShownEntry)
                .Where(e => skip is null || (e.FullName != skip && !(e is DirectoryInfo && e.Name is "bin" or "obj")))
                .OrderBy(e => e is FileInfo)
                .ThenBy(e => e.Name, NameOrder.Instance)];
            migrations = MigrationFile.Among(entries, e => e is FileInfo ? e.FullName : null);
            if (migrations.Count > 0)
            {
                entries = [.. entries.OfType<DirectoryInfo>(), .. MigrationFile.NewestFirst([.. entries.OfType<FileInfo>()], e => e.FullName, migrations)];
            }
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException)
        {
            return [];
        }
        IReadOnlyDictionary<string, string> parents = nesting is null
            ? new Dictionary<string, string>()
            : FileNesting.Parents([.. entries.OfType<FileInfo>().Select(e => e.FullName)], nesting.Project, nesting.ByName);
        ILookup<string, string> nestedUnder = NestedUnder(entries.OfType<FileInfo>().Select(e => e.FullName), parents);
        List<ExplorerNode> nodes = [];
        foreach (FileSystemInfo entry in entries)
        {
            if (entry is DirectoryInfo)
            {
                // A project's folder reads what it holds when opened, so it shows the project as evaluated once it is.
                bool passed = IgnoredFolders.Is(entry.FullName);
                nodes.Add(within is not null && !passed && PathNames.Relative(entry.FullName, within.Folder) is { } relative
                    ? HeldFolder(within, entry.FullName, relative, depth, dimmed)
                    : Folder(entry.FullName, depth, dimmed || passed, nesting));
            }
            else if (!parents.ContainsKey(entry.FullName))
            {
                List<string> nested = [.. nestedUnder[entry.FullName]];
                nodes.Add(nested.Count == 0
                    ? new ExplorerNode(NodeKind.File, entry.Name, entry.FullName, depth, dimmed, null) { MadeBy = OfEf(entry.FullName), Migration = migrations.GetValueOrDefault(entry.FullName) }
                    : new ExplorerNode(NodeKind.File, entry.Name, entry.FullName, depth, dimmed, node =>
                        [.. nested.Select(n => new ExplorerNode(NodeKind.File, Path.GetFileName(n), n, node.Depth + 1, dimmed, null) { MadeBy = OfEf(n) })])
                    {
                        Nested = string.Join('/', nested.Select(Path.GetFileName)),
                        Migration = migrations.GetValueOrDefault(entry.FullName),
                    });
            }
        }
        return nodes.Any(n => n.SdkFolder is not null) ? [.. nodes.OrderBy(Listed)] : nodes;

        Words? OfEf(string path) => MigrationFile.IsEfsOwn(path, migrations) ? ExplorerWords.MadeByEf : null;
    }

    /// <summary>Whether a folder's listing shows an entry: all but Git's own folder and what is there for a moment alone.</summary>
    private static bool ShownEntry(FileSystemInfo entry) =>
        entry.Name != GitStore && !(entry is FileInfo && (FolderWalk.IsMomentary(entry.Name) || PathNames.IsSystemFile(entry.Name)));

    /// <summary>Whether a folder on disk holds an entry its listing shows, read up to the first (<see cref="ShownEntry"/>); one
    /// that cannot be read is taken to hold something, its chevron kept.</summary>
    internal static bool HoldsListed(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).EnumerateFileSystemInfos().Any(ShownEntry);
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException)
        {
            return true;
        }
    }

    /// <summary>The files nested under each of a folder's files, in the folder's order, grouped once for the folder
    /// rather than looked for in the whole folder for each file.</summary>
    private static ILookup<string, string> NestedUnder(IEnumerable<string> files, IReadOnlyDictionary<string, string> parents) =>
        files.Where(parents.ContainsKey).ToLookup(file => parents[file], PathNames.Comparer);

    /// <summary>A node's descendants as rows, in order, through every node already open, those the filter lets through.</summary>
    private IEnumerable<ExplorerNode> Visible(ExplorerNode node) => TreeRows<ExplorerNode>.Shown(Passing(node.Children), child => Passing(child.Children));

    private IEnumerable<ExplorerNode> Passing(List<ExplorerNode>? rows) => passing is null ? rows ?? [] : (rows ?? []).Where(passing.Contains);
}

/// <summary>One row of the Explorer: a folder or file, or a part of the solution.</summary>
public sealed class ExplorerNode : Observable, ITreeRow
{
    private readonly Func<ExplorerNode, List<ExplorerNode>>? load;
    private List<ExplorerNode>? children;
    private bool isExpanded;

    public ExplorerNode(NodeKind kind, string name, string? path, int depth, bool dimmed, Func<ExplorerNode, List<ExplorerNode>>? load, Words? detail = null)
    {
        Kind = kind;
        Name = name;
        Path = path;
        Depth = depth;
        IsDimmed = dimmed;
        this.detail = detail;
        this.load = load;
    }

    public NodeKind Kind { get; }
    public string Name { get; }

    /// <summary>What the row shows for its name: words of its own where it names no file or project (Dependencies, Source
    /// Generators), else its name as written.</summary>
    public Words Shown
    {
        get => shown ??= Words.Verbatim(Name);
        init => shown = value;
    }

    private Words? shown;

    public string? Path { get; }
    public int Depth { get; }
    public bool IsDimmed { get; }

    /// <summary>A quieter word beside the name: a package's version, a project's frameworks (which an evaluation changes).</summary>
    public Words? Detail
    {
        get => detail;
        set => Set(ref detail, value);
    }

    private Words? detail;

    /// <summary>What hovering the row says, when it says anything: why a project runs only on Windows.</summary>
    public Words? Tip
    {
        get => tip;
        set
        {
            if (Set(ref tip, value))
            {
                Raise(nameof(Hover));
            }
        }
    }

    private Words? tip;

    /// <summary>What the project a row stands for or names (a reference, a shared project's import) builds, which its icon
    /// shows and its <see cref="Said"/> and <see cref="Hover"/> say (an evaluation changes it).</summary>
    public ProjectKind ProjectKind
    {
        get => projectKind;
        set
        {
            if (Set(ref projectKind, value))
            {
                Raise(nameof(IconKey));
                Raise(nameof(Said));
                Raise(nameof(Hover));
            }
        }
    }

    private ProjectKind projectKind;

    /// <summary>What a screen reader names a project's row by: its name and kind; null for a row its words name.</summary>
    public Words? Said => ProjectKind == ProjectKind.Other ? null : ProjectKinds.Said(Name, ProjectKind);

    /// <summary>What hovering the row shows: a project's kind, then its <see cref="Tip"/>, which a shared project's names.</summary>
    public Words? Hover => ProjectKinds.Words(ProjectKind) is not { } words || (ProjectKind == ProjectKind.Shared && Tip is not null) ? Tip
        : Tip is null ? words.Capitalized() : Clauses.Below(words.Capitalized(), Tip);

    /// <summary>Where the row is among the solution's own folders: a solution folder's path in the solution ("/src/tools/"),
    /// or for a file one holds, that folder's; null for every other row.</summary>
    public string? SolutionPath { get; init; }

    /// <summary>A file the solution lists in a solution folder (Solution Items), rather than one of a project or folder.</summary>
    public bool IsSolutionItem => Kind == NodeKind.File && SolutionPath is not null;

    /// <summary>The project a dependency (the Dependencies row and each one under it) belongs to.</summary>
    public string? Owner { get; init; }

    /// <summary>The project a project reference names, or the shared project (else its items file) a shared import names;
    /// for a source generator's row its type's whole name, and for a generated document's its address.</summary>
    public string? Referenced { get; init; }

    /// <summary>For a package its project gets only through others, those above it, the one the project references first; none
    /// for one the project references, and for every other row.</summary>
    public IReadOnlyList<string> Through { get; init; } = [];

    /// <summary>For a file in a shared project's folder, its items file; null for every other row.</summary>
    public string? Shared { get; init; }

    /// <summary>A file in a shared project's folder that its items file leaves out, shown dimmed for Include in Project.</summary>
    public bool Unlisted { get; init; }

    /// <summary>For a file a project holds from outside its own folder (a link), that project's file, out of which Delete
    /// takes the link, the file staying where it is; null for every other row.</summary>
    public string? LinkedBy { get; init; }

    /// <summary>The names of the files nested under a file, or of the packages a package brings, which make it another row
    /// when they change.</summary>
    internal string? Nested { get; init; }

    /// <summary>What made the file a row stands for, where it is generated code (its project's build's own, a source
    /// generator's document): what its tip says, its row marked so and its name quieter; null for every other row.</summary>
    public Words? MadeBy
    {
        get => madeBy;
        init
        {
            madeBy = value;
            tip = value ?? tip;
        }
    }

    private readonly Words? madeBy;

    /// <summary>For an EF Core migration's file, the migration, whose name and time the row shows for its file's name, which its
    /// tip says; null for every other row.</summary>
    public MigrationFile? Migration
    {
        get;
        init
        {
            field = value;
            if (value is not null)
            {
                shown = Words.Verbatim(value.Name);
                detail = value.When;
                tip = Words.Verbatim(Name);
            }
        }
    }

    /// <summary>The database a migration waits to go into, as the Migrations window names it, its row marked so; null for one
    /// it has, or where none was read.</summary>
    public Words? WaitsIn
    {
        get => waitsIn;
        set => Set(ref waitsIn, value);
    }

    private Words? waitsIn;

    /// <summary>Whether the row's file is code its project's build wrote for it to compile, which the next build writes again.</summary>
    public bool Built { get; init; }

    /// <summary>What the SDK reads a folder at a project's top as, which lists it first and keeps it where it is; null for
    /// every other row.</summary>
    public SdkFolder? SdkFolder { get; init; }

    /// <summary>For a folder of a project that is only the place a NuGet package's files show at (<see
    /// cref="ProjectFiles.PackagePlacing"/>), that package as its files' rows name it; null for every other row.</summary>
    public string? PlacedBy { get; init; }

    /// <summary>Why Rename, Delete, Cut and a drag leave the row where it is: a folder the SDK reads by its name, code the
    /// build writes again, a file or folder of a NuGet package, every project's copy, or a folder only the place of one's
    /// files; null for every other row.</summary>
    public Words? Kept => SdkFolder is { } read ? Refusals.ReadBySdk(read, Name)
        : Built ? Refusals.OfBuild(Name)
        : Kind == NodeKind.Folder && PlacedBy is { } placing ? Refusals.OfPackage(Name, placing, folder: true)
        : Kind is NodeKind.File or NodeKind.Folder && Path is { } path && Packages.PackageFolders.PackageOf(path) is { } package
            ? Refusals.OfPackage(Name, package, Kind == NodeKind.Folder)
        : null;

    /// <summary>Why nothing is pasted, dropped or made new in a folder on disk: a NuGet package's, every project's copy;
    /// null where it may be.</summary>
    public static Words? KeptOut(string folder) => Packages.PackageFolders.PackageIn(folder) is { } package
        ? Refusals.OfPackage(System.IO.Path.GetFileName(folder), package, folder: true)
        : null;

    /// <summary>Why nothing is pasted, dropped or made new where this row takes it (<paramref name="into"/>, the folder it
    /// goes in): code the build writes again, whose folder is the build's, a folder only the place of a NuGet package's files,
    /// or a package's folder on disk; null where it may be.</summary>
    public Words? KeptOutOf(string into) => Built ? Refusals.OfBuild(Name)
        : Kind == NodeKind.Folder && PlacedBy is { } placing ? Refusals.OfPackage(Name, placing, folder: true) : KeptOut(into);

    /// <summary>Cut and waiting to be pasted, which dims it.</summary>
    public bool IsCut
    {
        get => isCut;
        set
        {
            if (Set(ref isCut, value))
            {
                Raise(nameof(Opacity));
            }
        }
    }

    private bool isCut;

    /// <summary>The folder on disk what is pasted or dropped onto this row goes into: a folder, a project's folder, or for
    /// a file of either, the folder holding it; null for the solution's own rows and the dependencies.</summary>
    public string? Into => Kind switch
    {
        NodeKind.Folder => Path,
        NodeKind.Project when Path is { } project => System.IO.Path.GetDirectoryName(project),
        NodeKind.File when !IsSolutionItem && Path is { } file => System.IO.Path.GetDirectoryName(file),
        _ => null,
    };

    /// <summary>A file or folder on disk that can be cut, copied or dragged, rather than a part of the solution.</summary>
    public bool IsMovable => Kind is NodeKind.Folder || Kind == NodeKind.File && !IsSolutionItem;

    /// <summary>A part of the solution, a project, a solution folder or a file one lists, by where it stands among the solution's own
    /// folders, which moves from one of them to another, its files staying where they are; null for every other row.</summary>
    public Passenger.Workspace.SolutionPlace? Place => Kind switch
    {
        NodeKind.SolutionFolder => new(Passenger.Workspace.SolutionPlaceKind.Folder, SolutionPath!),
        NodeKind.File when IsSolutionItem => new(Passenger.Workspace.SolutionPlaceKind.File, Path!, SolutionPath),
        NodeKind.Project when Path is not null && !IsProgram => new(Passenger.Workspace.SolutionPlaceKind.Project, Path),
        _ => null,
    };

    /// <summary>Whether parts of the solution go in it: a solution folder, or the solution's own row, its top.</summary>
    public bool HoldsPlaces => Kind is NodeKind.SolutionFolder or NodeKind.Solution;

    /// <summary>A file-based program beside the solution, which is no solution's to rename or take out: its C# file is,
    /// as the row under it.</summary>
    public bool IsProgram => Kind == NodeKind.Project && Path is { } program && ProgramFiles.IsProgram(program);

    /// <summary>A shared project, whose files build in the projects importing its items, never on their own.</summary>
    public bool IsShared => Kind == NodeKind.Project && Path is { } project && SharedProjects.Is(project);

    /// <summary>What Rename renames: what is on disk, but a file only the solution lists and a folder the SDK reads, and a
    /// solution folder.</summary>
    public bool CanRename => Kept is null
        && (Kind is NodeKind.Folder or NodeKind.SolutionFolder || Kind == NodeKind.Project && !IsProgram || Kind == NodeKind.File && !IsSolutionItem);

    /// <summary>What Delete takes away: a file or folder to the Trash (but a folder the SDK reads), or what is the solution's
    /// own out of it, or a project's reference or import out of the project.</summary>
    public bool CanRemove => Kept is null && (Kind is NodeKind.File or NodeKind.Folder or NodeKind.SolutionFolder || Kind == NodeKind.Project && !IsProgram
        || Kind is NodeKind.ProjectReference or NodeKind.SharedProject && Referenced is not null || Kind is NodeKind.AssemblyReference or NodeKind.Package && Owner is not null);

    /// <summary>What Delete only takes out of the solution or its project, its files staying on disk: a project, a
    /// solution folder, a file it lists, a project, assembly or package reference, a shared project's import, a project's link.</summary>
    public bool LeavesFilesBehind => Kind is NodeKind.Project or NodeKind.SolutionFolder or NodeKind.ProjectReference or NodeKind.AssemblyReference or NodeKind.SharedProject or NodeKind.Package
        || IsSolutionItem || LinkedBy is not null;

    /// <summary>Whether a folder holds anything its rows would show, found before its children are read: from its
    /// project's files where it is an evaluated project's, else from the disk off the window's thread (<see cref="Probe"/>),
    /// found again as the folder changes; null until found, a chevron shown meanwhile, and for every other row.</summary>
    public bool? Holds
    {
        get => holds;
        init => holds = value;
    }

    private bool? holds;

    /// <summary>Whether <see cref="Holds"/> was found on the disk, so a change there finds it again.</summary>
    private bool probed;

    /// <summary>A project the solution names whose file is not there, which has under it only what its folder holds, if anything.</summary>
    public bool IsMissing { get; init; }

    /// <summary>The folder on disk whose files are what the row has under it.</summary>
    private string? OnDisk => Kind == NodeKind.Folder ? Path : IsMissing ? System.IO.Path.GetDirectoryName(Path) : null;

    /// <summary>Whether the row has rows under it to open: those read, else a folder that holds anything shown, or may.</summary>
    public bool HasChildren => load is not null && (children is { } read ? read.Count > 0 : holds != false);

    /// <summary>Finds off the window's thread whether each folder on disk among the rows holds anything its listing shows,
    /// one look at the first entry of each, so one holding nothing shows no chevron; those whose children are read, or whose
    /// project's files said, are passed over.</summary>
    internal static void Probe(IEnumerable<ExplorerNode> rows)
    {
        ExplorerNode[] folders = [.. rows.Where(r => r is { OnDisk: not null, children: null, holds: null })];
        if (folders.Length > 0)
        {
            IdeErrors.Observe(ProbeAsync(folders));
        }
    }

    /// <summary>A folder on disk that changed found again, its chevron kept as it was until then.</summary>
    internal void ProbeAgain()
    {
        if (Kind == NodeKind.Folder && Path is { } folder && children is null && (holds is null || probed))
        {
            IdeErrors.Observe(ProbeAsync([this], folder));
        }
    }

    private static async Task ProbeAsync(ExplorerNode[] folders, string? only = null)
    {
        string[] paths = [.. folders.Select(f => only ?? f.OnDisk!)];
        bool[] found = await BackgroundWork.Run(() => paths.Select(ExplorerTree.HoldsListed).ToArray());
        for (int i = 0; i < folders.Length; i++)
        {
            folders[i].probed = true;
            folders[i].Found(found[i]);
        }
    }

    /// <summary>What a look found the folder holds, its chevron following.</summary>
    private void Found(bool holding)
    {
        bool had = HasChildren;
        holds = holding;
        if (HasChildren != had)
        {
            Raise(nameof(HasChildren));
        }
    }

    bool ITreeRow.Expands => HasChildren;

    public bool IsFile => Kind == NodeKind.File;
    public List<ExplorerNode>? Children
    {
        get
        {
            if (load is null)
            {
                return null;
            }
            if (children is null)
            {
                children = load(this);
                Probe(children);
            }
            return children;
        }
    }

    /// <summary>Whether the row may have rows under it, so that it can stand open: no file's but one others nest under.</summary>
    internal bool Opens => load is not null;

    /// <summary>The children by the paths they are found by, made of those last read as one is first looked for.</summary>
    private ChildrenByPath? byPath;

    /// <summary>The first child that is the file or folder at a path or holds it, a project where it is the one that holds the
    /// file (<paramref name="owner"/>), reading the children; null where none does. What a project depends on is passed over.</summary>
    internal ExplorerNode? Toward(string full, string? owner)
    {
        if (Children is not { } read)
        {
            return null;
        }
        if (byPath is null || !ReferenceEquals(byPath.Of, read))
        {
            byPath = new ChildrenByPath(read);
        }
        return byPath.Toward(full, owner);
    }

    /// <summary>The children once read, without reading them.</summary>
    internal List<ExplorerNode>? LoadedChildren => children;

    /// <summary>Reads the children again, keeping each one still there (with what is open under it) but those
    /// <paramref name="remade"/> picks, which are made anew; whether any came or went.</summary>
    internal bool Reload(Func<ExplorerNode, bool>? remade = null)
    {
        if (load is null || children is null)
        {
            return false;
        }
        Dictionary<string, Queue<ExplorerNode>> before = children.GroupBy(Identity).ToDictionary(g => g.Key, g => new Queue<ExplorerNode>(g));
        bool had = HasChildren;
        List<ExplorerNode> fresh = [.. load(this).Select(c => KeptOrFresh(before.TryGetValue(Identity(c), out Queue<ExplorerNode>? alike) && alike.TryDequeue(out ExplorerNode? kept) && remade?.Invoke(kept) != true ? kept : null, c))];
        bool same = fresh.Count == children.Count && fresh.SequenceEqual(children);
        children = fresh;
        Probe(fresh);
        if (HasChildren != had)
        {
            Raise(nameof(HasChildren));
        }
        return !same;
    }

    /// <summary>A row kept as its parent is read again, taking what the fresh one's project files say it holds; else the
    /// fresh row.</summary>
    private static ExplorerNode KeptOrFresh(ExplorerNode? kept, ExplorerNode fresh)
    {
        if (kept is null)
        {
            return fresh;
        }
        if (fresh.holds is { } holding)
        {
            kept.Found(holding);
        }
        return kept;
    }

    /// <summary>What makes a row the same row when its parent is read again: its name is part of it, so a linked file
    /// whose Link changes shows its new name, a package's version, so one updated shows its new version, and what it
    /// brings and holds of its own, so one restored again opens to them, what the SDK reads a folder as, so a web root
    /// found shows as one, whether a shared project leaves a file out, what it stands for by its file or whole type (a project
    /// referenced, a source generator), as two of one short name differ, and the package a folder is only the place of.</summary>
    private static string Identity(ExplorerNode node) =>
        $"{node.Kind}/{node.Name}/{node.Path}/{node.Nested}/{(node.Path is null ? node.Detail?.English : null)}/{node.SdkFolder}/{node.Unlisted}/{(node.Kind is NodeKind.Generator or NodeKind.ProjectReference or NodeKind.SharedProject or NodeKind.AssemblyReference ? node.Referenced : null)}/{node.PlacedBy}/{node.MadeBy?.English}";

    public bool IsExpanded
    {
        get => isExpanded;
        set
        {
            if (Set(ref isExpanded, value))
            {
                Raise(nameof(IconKey));
            }
        }
    }

    /// <summary>How version control says the row's file changed (a project's or the solution's own), or null when it did
    /// not.</summary>
    public ChangeKind? Change
    {
        get => change;
        set
        {
            if (Set(ref change, value))
            {
                Raise(nameof(IsVcsModified));
                Raise(nameof(IsVcsAdded));
                Raise(nameof(IsVcsUnversioned));
                Raise(nameof(IsVcsConflicted));
            }
        }
    }

    private ChangeKind? change;

    /// <summary>Whether the row stands for a file with errors or what holds one (<see cref="ErrorFiles.Marks"/>).</summary>
    public bool HasErrors
    {
        get => hasErrors;
        set => Set(ref hasErrors, value);
    }

    private bool hasErrors;

    /// <summary>A solution folder's projects at any depth, by their files; none for any other row.</summary>
    public IReadOnlyList<string> Projects { get; init; } = [];

    /// <summary>A solution folder's loose files and web sites at any depth; none for any other row.</summary>
    public IReadOnlyList<SolutionEntry> Loose { get; init; } = [];

    public bool IsVcsModified => change is ChangeKind.Modified or ChangeKind.Renamed;
    public bool IsVcsAdded => change is ChangeKind.Added;
    public bool IsVcsUnversioned => change is ChangeKind.Unversioned;
    public bool IsVcsConflicted => change is ChangeKind.Conflicted;

    public Thickness Indent => ListRow.Indent(Depth);
    public double Opacity => IsDimmed || IsCut ? ListRow.Dimmed : 1;
    public string IconKey => FileIcons.KeyFor(this);
    public string IconBrushKey => FileIcons.BrushKeyFor(this);

    /// <summary>Whether a path lies under this node: inside its folder, or its project's folder, or nested under its file.</summary>
    public bool Contains(string path)
    {
        string? folder = Kind switch
        {
            NodeKind.Folder => Path,
            NodeKind.Project => System.IO.Path.GetDirectoryName(Path),
            _ => null,
        };
        if (folder is null)
        {
            foreach (ExplorerNode child in Kind is NodeKind.SolutionFolder or NodeKind.File ? Children ?? [] : [])
            {
                if (child.Path == path || child.Contains(path))
                {
                    return true;
                }
            }
            return false;
        }
        return PathNames.IsUnder(path, folder);
    }

    /// <summary>A row's children as read once, looked up by path, so that the Explorer's filter finds each of its files among
    /// thousands of others at no look at each: a file by its own path or that of one nested under it, and only the folders,
    /// projects and solution folders, which hold what is not read yet, asked in turn.</summary>
    private sealed class ChildrenByPath
    {
        private readonly Dictionary<string, int> files = new(StringComparer.Ordinal);
        private readonly List<int> holders = [];

        public ChildrenByPath(List<ExplorerNode> of)
        {
            Of = of;
            for (int i = 0; i < of.Count; i++)
            {
                if (of[i].Kind is NodeKind.Dependencies or NodeKind.Framework or NodeKind.Package or NodeKind.ProjectReference)
                {
                    continue;
                }
                Add(of[i], i);
                if (of[i].Kind is NodeKind.Folder or NodeKind.Project or NodeKind.SolutionFolder)
                {
                    holders.Add(i);
                }
            }
        }

        /// <summary>The list they were read as, which another takes the place of as the row is read again.</summary>
        public List<ExplorerNode> Of { get; }

        /// <summary>The first of the children that is at a path or holds it (<see cref="ExplorerNode.Toward"/>).</summary>
        public ExplorerNode? Toward(string full, string? owner)
        {
            int at = files.GetValueOrDefault(full, Of.Count);
            foreach (int i in holders)
            {
                if (i >= at)
                {
                    break;
                }
                ExplorerNode child = Of[i];
                // A file no project holds may be one a solution folder does.
                if (child.Kind == NodeKind.Project ? owner is not null && child.Path == owner : child.Contains(child.Kind == NodeKind.SolutionFolder ? owner ?? full : full))
                {
                    return child;
                }
            }
            return at < Of.Count ? Of[at] : null;
        }

        /// <summary>Has a row, and what is nested under a file's, found at one of the children.</summary>
        private void Add(ExplorerNode row, int child)
        {
            if (row.Path is { } path)
            {
                files.TryAdd(path, child);
            }
            foreach (ExplorerNode nested in row.Kind == NodeKind.File ? row.Children ?? [] : [])
            {
                Add(nested, child);
            }
        }
    }
}
