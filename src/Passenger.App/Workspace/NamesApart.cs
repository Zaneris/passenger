using Passenger.Core;

namespace Passenger.App.Workspace;

/// <summary>What tells a file apart from the others of its name in one list, one way wherever files are listed by name
/// (the editor's tabs and the window's title, Find in Files' and Show Usages' popups): its project, where each of theirs is
/// another project; else the end of its folder's path that none of theirs ends with ("Models", "Shop/Models").</summary>
public static class NamesApart
{
    /// <summary>What tells <paramref name="path"/> apart from the files of its name among <paramref name="listed"/> (itself
    /// among them or not), by the project <paramref name="projectOf"/> names for each; null where none of them shares its name.</summary>
    public static string? Of(string path, IEnumerable<string> listed, Func<string, string?>? projectOf)
    {
        string name = Path.GetFileName(path);
        List<string> named = [.. listed.Where(other => !PathNames.Same(other, path)
            && string.Equals(Path.GetFileName(other), name, StringComparison.OrdinalIgnoreCase)).Distinct(PathNames.Comparer)];
        if (named.Count == 0)
        {
            return null;
        }
        if (projectOf?.Invoke(path) is { } project
            && named.All(other => projectOf(other) is { } theirs && !string.Equals(theirs, project, StringComparison.OrdinalIgnoreCase)))
        {
            return project;
        }
        string[] folders = Folders(path);
        List<string[]> others = [.. named.Select(Folders)];
        for (int ending = 1; ending <= folders.Length; ending++)
        {
            string mine = string.Join('/', folders[^ending..]);
            if (others.All(o => !string.Equals(string.Join('/', o[^Math.Min(ending, o.Length)..]), mine, StringComparison.OrdinalIgnoreCase)))
            {
                return mine;
            }
        }
        return null;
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

    private static string[] Folders(string path) => Path.GetDirectoryName(path)?.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries) ?? [];
}
