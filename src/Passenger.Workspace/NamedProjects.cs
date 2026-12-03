namespace Passenger.Workspace;

/// <summary>How a person names a project in words: by its name as the Solution view shows it (with its assembly's where that
/// differs, <see cref="ProjectModel.From"/>), else by its file's name, with or without its extension; written as it is, else
/// with its letters' case aside. A path names it otherwise, as the caller resolves one.</summary>
public static class NamedProjects
{
    /// <summary>The paths of those of <paramref name="projects"/> (each its file's path and its shown name) that
    /// <paramref name="asked"/> names, by the first way above that names any: one, none, or several where it is ambiguous.</summary>
    public static IReadOnlyList<string> Of(IReadOnlyList<(string Path, string Shown)> projects, string asked)
    {
        foreach (Func<(string Path, string Shown), bool> names in (Func<(string Path, string Shown), bool>[])
        [
            p => p.Shown.Equals(asked, StringComparison.Ordinal),
            p => p.Shown.Equals(asked, StringComparison.OrdinalIgnoreCase),
            p => FileNamed(p.Path, asked, StringComparison.Ordinal),
            p => FileNamed(p.Path, asked, StringComparison.OrdinalIgnoreCase),
        ])
        {
            if (projects.Where(names).Select(p => p.Path).ToList() is { Count: > 0 } named)
            {
                return named;
            }
        }
        return [];
    }

    private static bool FileNamed(string path, string asked, StringComparison comparison) =>
        Path.GetFileName(path).Equals(asked, comparison) || Path.GetFileNameWithoutExtension(path).Equals(asked, comparison);
}
