using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>Where Find in Files looks: the whole solution, one project, a directory, or a named scope (open files, the
/// files chosen in the Solution view).</summary>
public enum SearchScopeKind
{
    Solution,
    Project,
    Directory,
    Scope,
}

/// <summary>A search's scope as the popup has it: its kind, what each kind names (the project's file, the directory and
/// whether its subdirectories are searched, the named scope), and the file mask, null while it is off.</summary>
public sealed record SearchScope(SearchScopeKind Kind, string? Project, string? Directory, bool Recursive, string? Named, string? Mask)
{
    /// <summary>Why the scope cannot be searched as it stands, or null.</summary>
    public Words? Problem() => Kind switch
    {
        SearchScopeKind.Project when string.IsNullOrEmpty(Project) => WorkspaceWords.NoProjectToSearch,
        SearchScopeKind.Directory when string.IsNullOrWhiteSpace(Directory) || !System.IO.Directory.Exists(Directory) => WorkspaceWords.DirectoryNotFound,
        SearchScopeKind.Scope when string.IsNullOrEmpty(Named) => WorkspaceWords.NoScopeToSearch,
        _ => Mask is null ? null : FileMask.Problem(Mask),
    };
}

/// <summary>What of a project a search in it covers.</summary>
public enum ProjectCover
{
    /// <summary>The files it holds.</summary>
    Whole,

    /// <summary>Unloaded, the files of its folder alone: what it holds from elsewhere is only known of a project loaded.</summary>
    Folder,

    /// <summary>None: the scope names it, and the open folder has no such project.</summary>
    Gone,
}

/// <summary>A project as Find in Files' Project scope lists it, with what of it is searched.</summary>
public sealed record SearchedProject(ProjectModel Model, ProjectCover Cover)
{
    public string Path => Model.Path;

    /// <summary>It as Find in Files' list has it, told apart from another of its name; null outside that list.</summary>
    public ListedProject? Listed { get; init; }

    /// <summary>What its row says after its name; null for a project searched whole.</summary>
    public Words? Detail => Cover switch
    {
        ProjectCover.Folder => WorkspaceWords.SearchedByFolder,
        ProjectCover.Gone => Explorer.ExplorerWords.NotFound,
        _ => null,
    };

    /// <summary>Why it cannot be searched, or null.</summary>
    public Words? Problem => Cover == ProjectCover.Gone ? WorkspaceWords.ProjectNotHere(Model.Name) : null;

    /// <summary>Its name, by which a letter typed in the drop-down finds it.</summary>
    public override string ToString() => Model.Name;
}

/// <summary>A file mask: wildcards (<c>*</c>, <c>?</c>) separated by commas that a file's name must match, letter case
/// aside; one after a <c>!</c> leaves the files it matches out, and exclusions alone leave the rest in.</summary>
public sealed class FileMask
{
    private readonly Regex? included;
    private readonly Regex? excluded;

    private FileMask(Regex? included, Regex? excluded)
    {
        this.included = included;
        this.excluded = excluded;
    }

    /// <summary>Why a mask does not read, or null.</summary>
    public static Words? Problem(string mask) =>
        mask.Trim().Length == 0 ? WorkspaceWords.EmptyFileMask
        : mask.Contains(';', StringComparison.Ordinal) ? WorkspaceWords.FileMasksCommas
        : null;

    /// <summary>The mask written, or null for one with nothing in it.</summary>
    public static FileMask? Parse(string? mask)
    {
        if (mask is null || Problem(mask) is not null)
        {
            return null;
        }
        List<string> included = [];
        List<string> excluded = [];
        foreach (string part in mask.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.StartsWith('!'))
            {
                excluded.Add(Pattern(part[1..].Trim()));
            }
            else
            {
                included.Add(Pattern(part));
            }
        }
        return new FileMask(Compiled(included), Compiled(excluded));
    }

    /// <summary>Whether a file's name passes the mask.</summary>
    public bool Matches(string name) => (included?.IsMatch(name) ?? true) && !(excluded?.IsMatch(name) ?? false);

    /// <summary>The wildcards as one pattern, on the linear engine: a mask of many stars matches a long name at once.</summary>
    private static Regex? Compiled(List<string> patterns) =>
        patterns.Count == 0 ? null : new Regex($"^(?:{string.Join('|', patterns)})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>A wildcard as a pattern: every character itself but * and ?.</summary>
    private static string Pattern(string wildcard)
    {
        StringBuilder pattern = new();
        foreach (char c in wildcard)
        {
            pattern.Append(c switch
            {
                '*' => ".*",
                '?' => ".",
                _ => Regex.Escape(c.ToString()),
            });
        }
        return pattern.ToString();
    }
}

/// <summary>The files a search reads, as the window resolves a scope: every file of the folder's index, or those under
/// any of the folders (only a folder's own files unless recursive) but those under a folder left out, then the files
/// named (a project's walked as the search reads them); each must pass the mask. A folder the index holds none of, outside
/// the open folder or in one it passes over (node_modules, bin), is walked for its files, the latter whole, the folders below
/// it that the open folder's walk passes over entered too (a package's own node_modules).</summary>
public sealed record SearchPlace(bool All, IReadOnlyList<string> Folders, bool Recursive, IReadOnlyList<string> LeftOut, IEnumerable<string> Files, FileMask? Mask)
{
    /// <summary>Every file of the folder's index, and <paramref name="beside"/> (those its projects hold from elsewhere).</summary>
    public static SearchPlace Everything(FileMask? mask, IEnumerable<string> beside) => new(true, [], true, [], beside, mask);

    /// <summary>The files to read, in order, the index's first, in its order: each by its folder's canonical path and its
    /// own name, as a walk lists it, the folder a link in it may lead out of (the open folder, or a folder walked outside
    /// it; null for a file named, read by the path given), and whether it lies in a folder the open folder's walk passes
    /// over, searched whole. Made canonical by <see cref="Resolve"/>, as many at once as a search reads; a file listed
    /// twice is found once, where first listed. A worker's, as what is walked is read from the disk.</summary>
    internal List<(string Path, string? Within, bool PassedOver)> Listing(string root, IReadOnlyList<string> indexed, CancellationToken cancel)
    {
        List<(string Path, string? Within, bool PassedOver)> listed = [];
        string top = PathNames.Canonical(root);
        foreach (string relative in indexed)
        {
            string full = Path.Combine(top, relative);
            if ((All || Holds(full)) && Passes(full))
            {
                listed.Add((full, top, false));
            }
        }
        foreach (string folder in Folders.Where(f => !PathNames.Within(f, root) || IgnoredFolders.AnyIn(root, PathNames.Below(f, root))))
        {
            cancel.ThrowIfCancellationRequested();
            string walked = PathNames.Canonical(folder);
            string within = PathNames.Within(walked, top) ? top : walked;
            foreach (string relative in FileIndex.Walk(walked, everything: within == top))
            {
                string full = Path.Combine(walked, relative);
                if (Holds(full) && Passes(full))
                {
                    // No summary is kept of a file there: a package manager or a build writes it at times of its own choosing.
                    listed.Add((full, within, within == top));
                }
            }
        }
        foreach (string file in Files)
        {
            if (Passes(file))
            {
                listed.Add((file, null, false));
            }
        }
        return listed;
    }

    /// <summary>A file listed (<see cref="Listing"/>) as it is read, canonical but for a file named, and whether a link
    /// listed inside the open folder (or inside a folder walked outside it) leads out of it, as a walk of the folders never
    /// goes: such a file is searched, but no Replace writes it. A walk lists a file by its folder's canonical path, so only
    /// a link's own path is asked of the system where it leads.</summary>
    internal static (string Path, bool Outside) Resolve((string Path, string? Within, bool PassedOver) listed, string root)
    {
        if (listed.Within is { } within)
        {
            string path = FileLinks.Is(new FileInfo(listed.Path)) ? PathNames.Canonical(listed.Path) : listed.Path;
            return (path, !PathNames.Within(path, within));
        }
        return (listed.Path, PathNames.IsUnder(listed.Path, root) && !PathNames.IsUnder(PathNames.Canonical(listed.Path), root));
    }

    /// <summary>Whether a file lies in a build's output (obj, bin) below the folder searched: the directory chosen that holds
    /// it, else the open folder <paramref name="root"/> (<see cref="IgnoredFolders.InBuildOutput"/>), so a directory chosen
    /// inside one is the person's to replace in.</summary>
    internal bool Generated(string path, string root) => IgnoredFolders.InBuildOutput(path, Folders.FirstOrDefault(f => PathNames.IsUnder(path, f)) ?? root);

    private bool Holds(string path) =>
        Folders.Any(f => Recursive ? PathNames.IsUnder(path, f) : PathNames.Same(Path.GetDirectoryName(path) ?? string.Empty, f))
        && !LeftOut.Any(f => PathNames.IsUnder(path, f));

    private bool Passes(string path) => Mask?.Matches(Path.GetFileName(path)) ?? true;
}

/// <summary>What Find in Files and Find Usages keep for every folder, in the store's find.json: the file mask (null while
/// it is off), the masks used lately, the latest first, whether a directory is searched with its subdirectories, and the
/// side of a search's usages the Find window shows alone (null for both).</summary>
public sealed record FindSettingsState : IStateDocument<FindSettingsState>
{
    /// <summary>The most masks kept.</summary>
    public const int RecentLimit = 15;

    public string? FileMask { get; init; }

    public List<string> RecentFileMasks { get; init; } = [];

    public bool Recursive { get; init; } = true;

    public ToolWindows.UsageSide? UsagesAlone { get; init; }

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    /// <summary>A blank mask is none, a recent one blank or twice is left out, and a side this build does not have is both.</summary>
    public FindSettingsState Clamped() => this with
    {
        FileMask = string.IsNullOrWhiteSpace(FileMask) ? null : FileMask,
        RecentFileMasks = [.. (RecentFileMasks ?? []).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct(StringComparer.Ordinal).Take(RecentLimit)],
        UsagesAlone = UsagesAlone is { } side && Enum.IsDefined(side) ? side : null,
    };
}

/// <summary>What Find in Files keeps for a folder: the scope chosen, the project, directory and named scope the popup
/// showed, the directories searched lately, the latest first, and what was looked for last (null for nothing yet), which is
/// the person's own and kept in the state folder, as a directory on a share is (<see cref="Split"/>).</summary>
public sealed record FindScopeState : IStateDocument<FindScopeState>
{
    public const int RecentLimit = 15;

    public SearchScopeKind Scope { get; init; }

    [KeptPath]
    public string? Project { get; init; }

    [KeptPath]
    public string? Directory { get; init; }

    public string? Named { get; init; }

    [KeptPath]
    public List<string> RecentDirectories { get; init; } = [];

    public SearchQuery? Query { get; init; }

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    /// <summary>The scope whole, as its project, directory and name go with it, and the directories searched lately.</summary>
    public static FindScopeState Joined(FindScopeState own, FindScopeState shared, FindScopeState last, Joining joining) =>
        Joining.Value(own with { RecentDirectories = [] }, shared with { RecentDirectories = [] }, last with { RecentDirectories = [] }) with
        {
            RecentDirectories = Joining.Members(own.RecentDirectories, shared.RecentDirectories, last.RecentDirectories),
        };

    /// <summary>The state in two, where the folder keeps its scope in its .passenger: the scope for there, and for the state
    /// folder what the person looked for, and the directory where it is on a share.</summary>
    public (FindScopeState Shared, FindScopeState Apart) Split()
    {
        string? share = Directory is { } directory && FoundPaths.IsShares(directory) ? directory : null;
        return (this with { Query = null, Directory = share is null ? Directory : null }, new FindScopeState { Query = Query, Directory = share });
    }

    /// <summary>What the folder's .passenger and the state folder keep, whole again: a directory on a share is the state
    /// folder's alone, never one the .passenger names.</summary>
    public static FindScopeState Joined(FindScopeState shared, FindScopeState apart) => shared with
    {
        Query = apart.Query,
        Directory = apart.Directory is { } own && FoundPaths.IsShares(own) ? own : shared.Directory is { } named && FoundPaths.IsShares(named) ? null : shared.Directory,
    };

    /// <summary>A scope this build does not have is the solution, a recent directory blank or twice is left out, and a search
    /// for nothing is none.</summary>
    public FindScopeState Clamped() => this with
    {
        Scope = Enum.IsDefined(Scope) ? Scope : SearchScopeKind.Solution,
        RecentDirectories = [.. (RecentDirectories ?? []).Where(d => !string.IsNullOrWhiteSpace(d)).Distinct(StringComparer.Ordinal).Take(RecentLimit)],
        Query = Query is { Text.Length: > 0 } ? Query : null,
    };
}
