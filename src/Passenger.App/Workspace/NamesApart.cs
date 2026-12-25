using Passenger.Core;

namespace Passenger.App.Workspace;

/// <summary>What tells a file apart from the others of its name in one list, one way wherever files are listed by name
/// (the editor's tabs and the window's title, the Switcher, Recent Locations, the Bookmarks window, Find in Files' and Show
/// Usages' popups, the system's recent lists outside the window): its project, where each of theirs is another project;
/// else the end of its folder's path that none of theirs ends with ("Models", "Shop/Models").</summary>
public static class NamesApart
{
    /// <summary>What tells <paramref name="path"/> apart from the files of its name among <paramref name="listed"/> (itself
    /// among them or not), by the project <paramref name="projectOf"/> names for each; null where none of them shares its name,
    /// its file's or the one <paramref name="nameOf"/> lists it by.</summary>
    public static string? Of(string path, IEnumerable<string> listed, Func<string, string?>? projectOf, Func<string, string>? nameOf = null)
    {
        nameOf ??= file => Path.GetFileName(file);
        string name = nameOf(path);
        List<string> named = [.. listed.Where(other => !PathNames.Same(other, path)
            && string.Equals(nameOf(other), name, StringComparison.OrdinalIgnoreCase)).Distinct(PathNames.Comparer)];
        if (named.Count == 0)
        {
            return null;
        }
        if (projectOf?.Invoke(path) is { } project
            && named.All(other => projectOf(other) is { } theirs && !string.Equals(theirs, project, StringComparison.OrdinalIgnoreCase)))
        {
            return project;
        }
        string[] folders = Folders(Path.GetDirectoryName(path));
        return NamesTelling(folders, named.Select(other => Folders(Path.GetDirectoryName(other)))) is int names ? string.Join('/', folders[^names..]) : null;
    }

    /// <summary>What tells each of a list's files apart from the others of its name (<see cref="Of"/>), by its path, for the
    /// files that share a name; the others are not in it.</summary>
    public static IReadOnlyDictionary<string, string> OfEach(IEnumerable<string> listed, Func<string, string?>? projectOf)
    {
        Dictionary<string, string> apart = new(PathNames.Comparer);
        foreach (IGrouping<string, string> named in listed.Distinct(PathNames.Comparer).GroupBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            foreach (string path in named)
            {
                if (Of(path, named, projectOf) is { } told)
                {
                    apart[path] = told;
                }
            }
        }
        return apart;
    }

    /// <summary>How few of a folder's last names (<paramref name="folder"/>'s, from its root) none of the other folders ends
    /// with; null where every one of its names leaves it like another, as a folder whose path another's ends with.</summary>
    public static int? NamesTelling(IReadOnlyList<string> folder, IEnumerable<IReadOnlyList<string>> others)
    {
        List<IReadOnlyList<string>> theirs = [.. others];
        for (int names = 1; names <= folder.Count; names++)
        {
            if (theirs.All(other => !EndsAlike(folder, other, names)))
            {
                return names;
            }
        }
        return null;
    }

    /// <summary>A folder's names from its root, written with either separator.</summary>
    public static string[] Folders(string? folder) => folder?.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries) ?? [];

    /// <summary>Whether a folder's last <paramref name="names"/> names read as another's last as many (all of another with fewer).</summary>
    private static bool EndsAlike(IReadOnlyList<string> folder, IReadOnlyList<string> other, int names)
    {
        int theirs = Math.Min(names, other.Count);
        if (theirs != names)
        {
            return false;
        }
        for (int i = 1; i <= names; i++)
        {
            if (!string.Equals(folder[^i], other[^i], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>What tells each of a list apart that is listed by a name of its own rather than its file's (a recent
    /// solution), by its path as shown and that name: null where no other has the name, else the folder it is in, as few of
    /// the folder's last names as tell it from the other folders (<see cref="NamesTelling"/>), with its file's name after it
    /// where another is in the same folder.</summary>
    public static string?[] OfNamed(IReadOnlyList<(string Shown, string Name)> listed)
    {
        string?[] told = new string?[listed.Count];
        foreach (int[] alike in Enumerable.Range(0, listed.Count).GroupBy(i => listed[i].Name, StringComparer.Ordinal).Select(same => same.ToArray()).Where(same => same.Length > 1))
        {
            string[] paths = [.. alike.Select(i => listed[i].Shown)];
            string[] folders = [.. paths.Select(FolderOf)];
            string[] wheres = new string[alike.Length];
            for (int each = 0; each < alike.Length; each++)
            {
                string folder = folders[each];
                string[][] elsewhere = [.. folders.Where(other => !string.Equals(other, folder, StringComparison.Ordinal)).Select(Folders)];
                bool beside = folders.Length - elsewhere.Length > 1;
                wheres[each] = NamesTelling(Folders(folder), elsewhere) is int names
                    ? beside ? Tail(paths[each], names + 1) : Tail(folder, names)
                    : beside ? paths[each] : folder;
            }
            for (int each = 0; each < alike.Length; each++)
            {
                // A folder's last names can read as another's path's; their whole paths never do.
                told[alike[each]] = wheres.Where((where, other) => other != each && where == wheres[each]).Any() ? paths[each] : wheres[each];
            }
        }
        return told;
    }

    /// <summary>The last <paramref name="names"/> names of a path as it writes them, or the whole of one with no more.</summary>
    private static string Tail(string path, int names)
    {
        int end = path.Length;
        while (end > 1 && IsSeparator(path[end - 1]))
        {
            end--;
        }
        int start = end;
        for (int taken = 0; taken < names; taken++)
        {
            start = path.AsSpan(0, start).LastIndexOfAny(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (start <= 0)
            {
                return path;
            }
        }
        return path[(start + 1)..end];
    }

    /// <summary>The folder a path is in, as written, or the path itself at a root.</summary>
    private static string FolderOf(string path) =>
        Path.GetDirectoryName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) is { Length: > 0 } folder ? folder : path;

    private static bool IsSeparator(char c) => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar;
}
