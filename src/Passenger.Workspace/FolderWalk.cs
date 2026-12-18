using Passenger.Core;
using Passenger.Host;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>The one walk of the open folder's files: Go to File's and Find in Files' index, Local History's look at a
/// folder made or deleted elsewhere, the projects of a folder with no solution, a project's own files and the XAML a
/// class is declared in; and the files projects hold that it passes over (<see cref="HeldBeside"/>). One rule for what
/// it passes over: <see cref="IgnoredFolders"/>, and where it looks for what a project builds also hidden folders, which
/// MSBuild's own globs leave out (<c>**/.*/**</c>); the system's own files and what is there for a moment alone
/// (<see cref="IsMomentary"/>); a link resolved once, never into a folder twice or out of the walk
/// (<see cref="PathNames.FilesUnder"/>).</summary>
public static class FolderWalk
{
    /// <summary>The files under a folder, nearest first, by their canonical paths. <paramref name="built"/> passes over
    /// hidden folders too, as a walk for what projects build or hold; <paramref name="enters"/> may pass over more, given
    /// each folder's canonical path.</summary>
    public static IEnumerable<string> Files(string top, bool built = false, Func<string, bool>? enters = null) =>
        Folders(top, built, enters).SelectMany(f => f.Files);

    /// <summary>A project's own files (those of <paramref name="extension"/> when one is given, as ".cs"): under its folder,
    /// passing over what a project builds or holds passes over, and a folder holding a project of its own, loaded or not
    /// (<see cref="ProjectFolders.HoldsProject"/>), whose files are that project's; a file-based program's, its C# file and
    /// those its evaluation found it includes. Paths are canonical, as the projects' are.</summary>
    public static IEnumerable<string> ProjectFiles(ProjectModel project, string? extension = null)
    {
        if (project.IsProgram)
        {
            return ((string[])[project.Path, .. project.Evaluated?.Items.Select(i => i.Path) ?? []])
                .Distinct(PathNames.Comparer)
                .Where(file => (extension is null || file.EndsWith(extension, PathNames.Comparison)) && File.Exists(file));
        }
        return Files(project.Folder, built: true, enters: folder => !ProjectFolders.HoldsProject(folder))
            .Where(file => extension is null || file.EndsWith(extension, PathNames.Comparison));
    }

    /// <summary>The files projects hold (<see cref="ProjectModel.HeldItems"/>, Folders aside) that the walk from <paramref name="root"/>
    /// (canonical) passes over, each once by its path as their evaluations give it: outside the folder (a linked file, a NuGet
    /// package's) or in a folder the walk never enters (a package folder, a build's generated code, with <paramref name="built"/>
    /// a hidden one), but the system's own, one on a share, a device or an automounted path (<see cref="FoundPaths.Askable(string)"/>)
    /// and one no search takes (<see cref="IgnoredFolders.Searched"/>: in dependencies, what else a build leaves).</summary>
    public static IReadOnlyList<string> HeldBeside(IEnumerable<ProjectModel> projects, string root, bool built = false)
    {
        HashSet<string> seen = new(PathNames.Comparer);
        List<string> beside = [];
        ReadOnlySpan<char> previous = [];
        bool walked = false;
        foreach (EvaluatedItem item in projects.SelectMany(p => p.HeldItems))
        {
            string path = item.Path;
            if (item.Type == MSBuildNames.Folder)
            {
                continue;
            }

            // A folder's items come together: whether the walk enters it is asked once for them, and only those it passes over are told apart.
            ReadOnlySpan<char> folder = Path.GetDirectoryName(path.AsSpan());
            if (folder.IsEmpty || !folder.SequenceEqual(previous))
            {
                previous = folder;
                walked = PathNames.IsUnder(path, root) && Enters(root, PathNames.Below(folder, root), built);
            }
            if (!walked && !PathNames.IsSystemFile(Path.GetFileName(path.AsSpan())) && seen.Add(path)
                && FoundPaths.Askable(path) && IgnoredFolders.Searched(item, root))
            {
                beside.Add(path);
            }
        }
        return beside;
    }

    /// <summary>The same files folder by folder, for a walk that reads no more than so many folders.</summary>
    public static IEnumerable<(string Folder, IReadOnlyList<string> Files)> Folders(string top, bool built = false, Func<string, bool>? enters = null)
    {
        string root = PathNames.Canonical(top);
        return PathNames.FilesUnder(root, folder => Enters(root, folder, built) && enters?.Invoke(folder) != false, Joined);
    }

    /// <summary>The files of the walk of the open folder <paramref name="root"/> (canonical) under one of its folders
    /// (<paramref name="from"/>, the whole when none), by their paths from the open folder ("src/App/App.cs"), each made
    /// once from the system's entry. A folder under it is entered or passed over as the walk of the whole one does.</summary>
    public static IEnumerable<string> Below(string root, string? from = null) =>
        PathNames.FilesUnder(from ?? root, folder => Enters(root, folder, built: false), (folder, name) => Relative(root, folder, name)).SelectMany(f => f.Files);

    /// <summary>Every file under a folder, by its path from it, entering each folder below whatever its name (a package's
    /// own node_modules), a link resolved as <see cref="Below"/> resolves it: the walk of a folder the open folder's walk
    /// passes over, chosen to be searched whole.</summary>
    public static IEnumerable<string> Everything(string root) =>
        PathNames.FilesUnder(root, _ => true, (folder, name) => Relative(root, folder, name)).SelectMany(f => f.Files);

    /// <summary>Whether a file, by its name, is there for a moment alone, of the work that writes it, which no walk, listing or
    /// watcher of a folder takes for one of its files: a save's temporary file, or the project a WPF build writes beside
    /// its own (<see cref="ProjectFolders.IsMarkupProject"/>).</summary>
    public static bool IsMomentary(ReadOnlySpan<char> name) => FileText.IsSaving(name) || ProjectFolders.IsMarkupProject(name);

    private static string? Joined(string folder, ReadOnlySpan<char> name) => IsMomentary(name) ? null : Path.Join(folder, name);

    private static string? Relative(string root, string folder, ReadOnlySpan<char> name)
    {
        if (IsMomentary(name))
        {
            return null;
        }
        ReadOnlySpan<char> below = PathNames.Below(folder, root);
        return below.IsEmpty ? name.ToString() : string.Concat(below, Separator, name);
    }

    private static readonly string Separator = Path.DirectorySeparatorChar.ToString();

    /// <summary>Whether the walk from <paramref name="root"/> enters a folder under it: none of the names between them is one
    /// passed over, though a link led to it.</summary>
    private static bool Enters(string root, string folder, bool built) => Enters(root, PathNames.Below(folder, root), built);

    /// <summary>Whether the walk from <paramref name="root"/> enters a folder under it, named by its path from the root ("src/App"):
    /// <paramref name="built"/>, the walk for what projects build or hold (the folder's projects, programs and Godot projects).</summary>
    public static bool Enters(string root, ReadOnlySpan<char> names, bool built) => !IgnoredFolders.AnyIn(root, names) && !(built && IgnoredFolders.AnyHidden(names));
}
