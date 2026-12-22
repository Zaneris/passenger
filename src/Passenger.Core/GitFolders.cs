namespace Passenger.Core;

/// <summary>The folders git keeps a working tree in, read from its own files, never asked of git. A file that cannot be
/// read throws as its read does.</summary>
public static class GitFolders
{
    /// <summary>The folder git keeps a working tree's own state in (its HEAD, its index): the <c>.git</c> folder at its top,
    /// or the one its <c>.git</c> file names (a linked worktree's, a submodule's); null where it has neither. The path as
    /// written there, made full from the working tree.</summary>
    public static string? Of(string tree)
    {
        string dotGit = Path.Combine(tree, ".git");
        return Directory.Exists(dotGit) ? dotGit
            : File.Exists(dotGit) && File.ReadAllText(dotGit).Trim() is { } link && link.StartsWith("gitdir:", StringComparison.Ordinal)
                ? Path.GetFullPath(link["gitdir:".Length..].Trim(), tree)
                : null;
    }

    /// <summary>The folder git keeps what every working tree of a repository shares in (its refs, its objects): the one a
    /// linked worktree's Git folder names in its commondir file, and any other's its Git folder itself.</summary>
    public static string CommonOf(string git)
    {
        string named = Path.Combine(git, "commondir");
        return File.Exists(named) ? Path.GetFullPath(File.ReadAllText(named).Trim(), git) : git;
    }
}
