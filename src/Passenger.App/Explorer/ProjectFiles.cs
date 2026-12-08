using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.App.Explorer;

/// <summary>An evaluated project's files by where the Solution view shows them: each file the project holds (its item
/// types that are files, Visible but for false) in its folder under the project's, a file from elsewhere at its Link or
/// else at the project's top (a NuGet package's own only at a Link its package wrote, the rest under the package's row in
/// Dependencies), and its Folder items; a file the project leaves out (a Remove, an Exclude) is not there, nor its folder
/// unless something of the project is in it. A folder on disk with nothing in it at all shows too, since MSBuild has
/// nothing to say of it and one just made would otherwise vanish; once shown, it shows until the project is evaluated
/// again, a file come into it since being that evaluation's to judge, so its row stays the row it was. A Godot game's
/// Godot folder shows Godot's own files too (<see cref="godot"/>), in a row of its own outside the project's folder; a
/// Docker Compose project's are the items its text names (<see cref="Containers.ContainerConfigurations.ItemsOf"/>), a
/// shared project's its items file's and what its folders hold that it leaves out (<see cref="UnlistedIn"/>).</summary>
internal sealed class ProjectFiles
{
    private readonly string root;

    /// <summary>Whether its folder on disk is not its own (a file-based program's, a Docker Compose project's), so it holds
    /// only what it names.</summary>
    private readonly bool program;

    /// <summary>How the places in the project and the names in each compare, as its folder tells case.</summary>
    private readonly StringComparer names;
    private readonly Dictionary<string, List<(string Name, string Path)>> files;
    private readonly Dictionary<string, HashSet<string>> folders;

    /// <summary>The places of the folders shown with nothing in them, which <see cref="FoldersIn"/> shows while they are
    /// on disk.</summary>
    private readonly HashSet<string> shownEmpty;

    /// <summary>Where each file the project holds shows, by its path: the place's folders and its name there.</summary>
    private readonly Dictionary<string, (string Folder, string Name)> places = new(PathNames.Comparer);

    /// <summary>A shared project's items file, whose folders show every folder and file on disk, those it leaves out
    /// apart (<see cref="UnlistedIn"/>); null for any other project.</summary>
    public string? Items { get; }

    /// <summary>The Godot project folder it builds the game of (<see cref="ProjectModel.GodotFolder"/>), whose scenes,
    /// scripts, resources and project.godot no item names (Godot.NET.Sdk takes no None items): there every file and folder
    /// on disk shows beside what it holds, as the Files view lists them, but what <see cref="GodotsIn"/> and
    /// <see cref="FoldersIn"/> leave out; null for a project building no game, or one whose Godot folder has no place.</summary>
    private readonly string? godot;

    /// <summary>Where its Godot folder shows ('/' between folders): its place in the project's folder where it lies there ("" for
    /// that folder itself), else a row of its own name at the project's top, the files it holds of it shown there too
    /// (<see cref="godotApart"/>); null where it builds no game, or a folder of that name lies at its top.</summary>
    private readonly string? godotPlace;

    /// <summary>Whether its Godot folder lies outside the project's folder, beside or above it, so its place in the project
    /// stands for that folder (<see cref="PathOf"/>).</summary>
    private readonly bool godotApart;

    /// <summary>The files it holds that say they depend on another (DependentUpon, relative to the file's own folder), each
    /// with that file's path.</summary>
    public Dictionary<string, string> DependentUpon { get; } = new(PathNames.Comparer);

    /// <summary>The code its build wrote for it to compile (<see cref="EvaluatedItem.Made"/>), by its files' paths: each
    /// shows beside the file it is made from, in that file's place wherever it lies itself, else is kept apart
    /// (<see cref="MadeAlone"/>).</summary>
    private readonly HashSet<string> made = new(PathNames.Comparer);

    /// <summary>The code its build made of no file the project shows (its global usings, its assembly's attributes), by its
    /// files' paths in the build's order: what its Dependencies list, as no file's row holds it.</summary>
    public List<string> MadeAlone { get; } = [];

    /// <summary>Whether a file is code the project's build wrote for it to compile.</summary>
    public bool IsMade(string path) => made.Contains(path);

    public ProjectFiles(ProjectModel project)
        : this(project.Folder, project.ShownItems.Where(i => !(i.Packaged && i.Link is null)), project.IsProgram, game: project.GodotFolder)
    {
    }

    /// <summary>The files of the items a project in a folder holds; <paramref name="onlyItems"/> where its folder on disk is
    /// not its own; <paramref name="game"/> the Godot folder it builds the game of.</summary>
    public ProjectFiles(string projectFolder, IEnumerable<EvaluatedItem> items, bool onlyItems, string? shared = null, string? game = null)
    {
        root = projectFolder;
        Items = shared;
        program = onlyItems;
        names = PathNames.NamesIn(root);
        if (game is not null && GodotPlace(game) is { } place)
        {
            (godot, godotPlace, godotApart) = (game, place, PathNames.Relative(game, root) is null);
        }
        files = new(names);
        folders = new(names);
        shownEmpty = new(names);
        HashSet<string> seen = new(PathNames.Comparer);
        foreach (EvaluatedItem item in items)
        {
            if (item.DependentUpon is { } parent)
            {
                DependentUpon.TryAdd(item.Path, Path.GetFullPath(Path.Combine(Path.GetDirectoryName(item.Path)!, parent.Replace('\\', '/'))));
            }
            string logical;
            if (item.Made)
            {
                if (!made.Add(item.Path))
                {
                    continue;
                }
                if (!DependentUpon.TryGetValue(item.Path, out string? source) || !places.TryGetValue(source, out (string Folder, string Name) from))
                {
                    DependentUpon.Remove(item.Path);
                    MadeAlone.Add(item.Path);
                    continue;
                }
                logical = Joined(from.Folder, Path.GetFileName(item.Path));
            }
            else
            {
                logical = Logical(item);
            }
            if (item.Type == MSBuildNames.Folder)
            {
                AddFolder(logical);
                continue;
            }
            int slash = logical.LastIndexOf('/');
            string folder = slash < 0 ? string.Empty : logical[..slash];
            string name = logical[(slash + 1)..];
            if (name.Length == 0 || PathNames.IsSystemFile(name) || !seen.Add(item.Path))
            {
                continue;
            }
            AddFolder(folder);
            if (!files.TryGetValue(folder, out List<(string, string)>? held))
            {
                files[folder] = held = [];
            }
            held.Add((name, item.Path));
            places.TryAdd(item.Path, (folder, name));
        }
    }

    /// <summary>Where an item shows, relative to the project's folder with '/' between folders: where it lies in its Godot
    /// folder's own row, whatever Link it has (the SDK links a file outside the project's folder by its name); else at its
    /// Link, else where it lies in the project's folder, else at the project's top.</summary>
    private string Logical(EvaluatedItem item)
    {
        string full = Path.TrimEndingDirectorySeparator(item.Path);
        if (godotApart && !PathNames.IsUnder(full, root) && PathNames.IsUnder(full, godot!) && PathNames.Relative(full, godot!) is { } inGame)
        {
            return $"{godotPlace}/{inGame}";
        }
        if (item.Link is { Length: > 0 } link)
        {
            return link.Replace('\\', '/').Trim('/');
        }
        return PathNames.IsUnder(full, root) && PathNames.Relative(full, root) is { } below ? below : Path.GetFileName(full);
    }

    /// <summary>Where a Godot folder shows in the project: at its place in the project's folder, else at its top by its own
    /// name, but where a folder of that name lies there, whose place it would take.</summary>
    private string? GodotPlace(string game)
    {
        if (PathNames.Relative(game, root) is { } below)
        {
            return below == "." ? string.Empty : below;
        }
        string name = Path.GetFileName(game);
        return name.Length > 0 && !Directory.Exists(Path.Combine(root, name)) ? name : null;
    }

    private void AddFolder(string relative)
    {
        while (relative.Length > 0)
        {
            int slash = relative.LastIndexOf('/');
            string parent = slash < 0 ? string.Empty : relative[..slash];
            if (!folders.TryGetValue(parent, out HashSet<string>? held))
            {
                folders[parent] = held = new(names);
            }
            if (!held.Add(relative[(slash + 1)..]))
            {
                return;
            }
            relative = parent;
        }
    }

    /// <summary>Where a file of the project shows in it, the folders down to it separated by '/'; null for a file the
    /// project does not hold, but one of a Godot folder lying outside its own (<see cref="godotApart"/>).</summary>
    public string? LogicalOf(string path) =>
        places.TryGetValue(path, out (string Folder, string Name) place) ? Joined(place.Folder, place.Name)
        : godotApart && Path.GetDirectoryName(path) is { } folder && GodotPlaceOf(folder) is { } at ? Joined(at, Path.GetFileName(path))
        : null;

    private static string Joined(string folder, string name) => folder.Length == 0 ? name : $"{folder}/{name}";

    /// <summary>The place a file of the project shows at, the folders down to it separated by '/' ("" at the project's top),
    /// as <see cref="FilesIn"/> takes it; null for a file the project does not hold, but one of its Godot folder's.</summary>
    public string? PlaceOf(string path) => places.TryGetValue(path, out (string Folder, string Name) place) ? place.Folder
        : Path.GetDirectoryName(path) is { } folder ? GodotPlaceOf(folder)
        : null;

    /// <summary>The place a folder of its Godot folder shows at: in the project's folder where it lies there, else in the
    /// Godot folder's own row; null for a folder outside its Godot folder.</summary>
    private string? GodotPlaceOf(string folder) =>
        !InGodot(folder) ? null
        : PathNames.Relative(folder, root) is { } below ? below == "." ? string.Empty : below
        : PathNames.Relative(folder, godot!) is { } inGame ? inGame == "." ? godotPlace : $"{godotPlace}/{inGame}"
        : null;

    /// <summary>Whether a file lies in its Godot folder, whose files are the game's own wherever they lie.</summary>
    public bool InGodotFolder(string path) => Path.GetDirectoryName(path) is { } folder && InGodot(folder);

    /// <summary>Whether a place in the project lies in its Godot folder, where its files and folders are read from the disk.</summary>
    public bool IsGodots(string relative) => InGodot(PathOf(relative));

    /// <summary>Whether a folder on disk is its Godot folder or lies in it.</summary>
    private bool InGodot(string folder) => godot is { } game && (PathNames.Same(folder, game) || PathNames.IsUnder(folder, game));

    /// <summary>A place in the project as a path on disk, whether or not a folder is there: in its Godot folder where the
    /// place is that folder's own row or below it (<see cref="godotApart"/>).</summary>
    public string PathOf(string relative) =>
        godotApart && Below(godotPlace!, relative) is { } inGame ? On(godot!, inGame) : On(root, relative);

    private static string On(string folder, string relative) =>
        relative.Length == 0 ? folder : Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>What of a place lies below another, "" for that place itself; null for a place neither it nor below it.</summary>
    private static string? Below(string place, string relative) =>
        place.Length == 0 ? relative
        : relative == place ? string.Empty
        : relative.StartsWith(place + "/", StringComparison.Ordinal) ? relative[(place.Length + 1)..]
        : null;

    /// <summary>The folders at a place: those the project holds something in, and but for a program's, those on disk with
    /// nothing in them, or that had nothing in them when shown before; a shared project's, every one on disk; in its Godot
    /// folder, every one on disk but those never shown and one holding a project of its own, whose files are that project's,
    /// and above its place, the one down to it (at the top, its own row where it lies outside the project's folder).</summary>
    public IEnumerable<string> FoldersIn(string relative)
    {
        HashSet<string> shown = folders.TryGetValue(relative, out HashSet<string>? held) ? new(held, names) : new(names);
        if (program)
        {
            return shown;
        }
        string at = PathOf(relative);
        bool godots = InGodot(at);
        if (godotPlace is { } gamePlace && Below(relative, gamePlace) is { Length: > 0 } below && Directory.Exists(godot))
        {
            shown.Add(below.IndexOf('/') is >= 0 and int first ? below[..first] : below);
        }
        try
        {
            foreach (DirectoryInfo folder in new DirectoryInfo(at).EnumerateDirectories())
            {
                if (LeftOut(folder.Name) || shown.Contains(folder.Name))
                {
                    continue;
                }
                if (godots)
                {
                    if (!ProjectFolders.HoldsProject(folder.FullName))
                    {
                        shown.Add(folder.Name);
                    }
                    continue;
                }
                string place = relative.Length == 0 ? folder.Name : $"{relative}/{folder.Name}";
                if (Items is not null || shownEmpty.Contains(place) || Empty(folder))
                {
                    shown.Add(folder.Name);
                    shownEmpty.Add(place);
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Not on disk (a linked file's place), or gone: only what the project holds is there.
        }
        return shown;
    }

    /// <summary>Whether a folder of a project's is never shown for having nothing in it: a hidden one, or its build's.</summary>
    public static bool LeftOut(string name) => name.StartsWith('.') || name is "bin" or "obj";

    /// <summary>For a shared project, the files on disk at a place that its items file leaves out, each by its name and path,
    /// its items file and .shproj aside; none for any other project.</summary>
    public IEnumerable<(string Name, string Path)> UnlistedIn(string relative)
    {
        if (Items is null)
        {
            return [];
        }
        try
        {
            return [.. new DirectoryInfo(PathOf(relative)).EnumerateFiles()
                .Where(f => !PathNames.IsSystemFile(f.Name) && !FolderWalk.IsMomentary(f.Name) && !SharedProjects.Is(f.FullName) && !SharedProjects.IsItemsFile(f.FullName))
                .Select(f => (f.Name, PathNames.Canonical(f.FullName)))
                .Where(f => !places.ContainsKey(f.Item2))];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Every file it holds, by its path.</summary>
    public IEnumerable<string> Paths => places.Keys;

    /// <summary>The files at a place, each with the name it shows by and its path; in its Godot folder, Godot's own on disk
    /// beside them (<see cref="GodotsIn"/>).</summary>
    public IEnumerable<(string Name, string Path)> FilesIn(string relative)
    {
        IEnumerable<(string Name, string Path)> held = files.TryGetValue(relative, out List<(string, string)>? listed) ? listed : [];
        return IsGodots(relative) ? [.. held, .. GodotsIn(relative)] : held;
    }

    /// <summary>The files on disk at a place in its Godot folder that it holds no item of, each by its name and path, as the
    /// Files view lists them: but a project's file or a solution, which has a row of its own, and the .uid and .import Godot
    /// keeps beside a file there, which go wherever that file goes (<see cref="CompanionFiles"/>).</summary>
    private List<(string Name, string Path)> GodotsIn(string relative)
    {
        try
        {
            FileInfo[] listed = [.. new DirectoryInfo(PathOf(relative)).EnumerateFiles()];
            HashSet<string> named = new(listed.Select(f => f.Name), names);
            return [.. listed
                .Where(f => !PathNames.IsSystemFile(f.Name) && !FolderWalk.IsMomentary(f.Name) && !WorkspaceModel.IsProjectFile(f.Name) && !WorkspaceModel.IsSolution(f.Name)
                    && !(GodotUids.IsBeside(f.Name) && named.Contains(GodotUids.BesideOf(f.Name))))
                .Select(f => (f.Name, f.FullName))
                .Where(f => !places.ContainsKey(f.FullName))];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>The NuGet package a folder of the project is only the place of, named as its files' rows name it: one no
    /// folder on disk stands for, every file under it that package's (a Link it wrote, as dll/x64); null for any other.</summary>
    public string? PackagePlacing(string relative)
    {
        string? package = null;
        string below = relative + "/";
        foreach ((string place, List<(string Name, string Path)> held) in files)
        {
            if (place == relative || place.StartsWith(below, StringComparison.Ordinal))
            {
                foreach ((_, string path) in held)
                {
                    if (Packages.PackageFolders.PackageOf(path) is not { } of || package is not null && of != package)
                    {
                        return null;
                    }
                    package = of;
                }
            }
        }
        return package is null || Directory.Exists(PathOf(relative)) ? null : package;
    }

    private static bool Empty(DirectoryInfo folder)
    {
        try
        {
            return !folder.EnumerateFiles("*", SearchOption.AllDirectories).Any();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
