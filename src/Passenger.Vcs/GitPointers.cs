using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.Vcs;

/// <summary>Where a repository's own files would send git beyond this machine: its configuration by a file it names, its .git
/// file, its commondir, its alternates and its worktrees by a folder. Git asks the disk of such a path as it starts, even to
/// list its configuration, and a share's host is then signed in to as the person, so Passenger reads these few files itself,
/// as text, before any git runs in a folder not trusted. What it can't be sure of is taken for such a path.</summary>
internal static partial class GitPointers
{
    /// <summary>The most of each file that is read: git's own are far smaller.</summary>
    private const int Most = 4 * 1024 * 1024;

    /// <summary>How far one repository's alternates lead to another's, as git follows them, and a little more.</summary>
    private const int Deepest = 8;

    /// <summary>Which file of the repository holding a folder leads git away, and by what; null where none does. One that git can't
    /// use it passes over for the next above it, so both are looked at. Reads the disk.</summary>
    public static string? Away(string folder)
    {
        string? at = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        try
        {
            for (; at is not null; at = Path.GetDirectoryName(at))
            {
                string own = Path.Combine(at, ".git");
                if (File.Exists(own))
                {
                    return OfLink(own, at);
                }
                string? git = Directory.Exists(own) ? own : File.Exists(Path.Combine(at, "HEAD")) ? at : null;
                if (git is not null && OfRepository(git) is { } away)
                {
                    return away;
                }
                if (git is not null && IsUsed(git))
                {
                    return null;
                }
            }
            return null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"{at}: {unread.Message}";
        }
    }

    /// <summary>Whether git takes a folder for a repository's, by what it asks of one: a HEAD that names a branch or a commit, and
    /// folders of objects and refs, its own or those it shares.</summary>
    private static bool IsUsed(string git)
    {
        string common = Path.Combine(git, "commondir");
        string kept = File.Exists(common) && Text(common)?.Trim() is { Length: > 0 } shared ? Path.GetFullPath(shared, git) : git;
        string head = Text(Path.Combine(git, "HEAD")) ?? string.Empty;
        return Directory.Exists(Path.Combine(kept, "objects")) && Directory.Exists(Path.Combine(kept, "refs"))
            && (head.StartsWith("ref:", StringComparison.Ordinal) ? head[4..].TrimStart().StartsWith("refs/", StringComparison.Ordinal) : head.TrimEnd() is { Length: 40 or 64 } id && id.All(char.IsAsciiHexDigit));
    }

    private static string? OfLink(string file, string tree)
    {
        if (Text(file) is not { } text)
        {
            return file;
        }
        if (!text.StartsWith("gitdir:", StringComparison.Ordinal))
        {
            return null;
        }
        string named = text["gitdir:".Length..].Trim();
        return Leaves(named) ? file : named.Length > 0 && Path.GetFullPath(named, tree) is var git && Directory.Exists(git) ? OfRepository(git) : null;
    }

    private static string? OfRepository(string git)
    {
        string named = Path.Combine(git, "commondir"), common = git;
        if (File.Exists(named))
        {
            if (Text(named)?.Trim() is not { } shared || Leaves(shared))
            {
                return named;
            }
            common = shared.Length > 0 ? Path.GetFullPath(shared, git) : git;
        }
        foreach (string file in (string[])[Path.Combine(git, "config.worktree"), Path.Combine(common, "config"), Path.Combine(common, "config.worktree")])
        {
            if (File.Exists(file) && (Text(file) is { } settings ? InSettings(settings) : string.Empty) is { } key)
            {
                return $"{file}: {key}";
            }
        }
        string worktrees = Path.Combine(common, "worktrees");
        foreach (string kept in Directory.Exists(worktrees) ? Directory.EnumerateDirectories(worktrees) : [])
        {
            string tree = Path.Combine(kept, "gitdir");
            if (File.Exists(tree) && (Text(tree) is not { } at || Leaves(at.Trim())))
            {
                return tree;
            }
        }
        return OfObjects(Path.Combine(common, "objects"), Deepest);
    }

    /// <summary>Which list of further object folders leads away, a folder's own or that of one it leads to.</summary>
    private static string? OfObjects(string objects, int deep)
    {
        string list = Path.Combine(objects, "info", "alternates");
        if (!File.Exists(list))
        {
            return null;
        }
        if (deep == 0 || Text(list) is not { } text)
        {
            return list;
        }
        foreach (string line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            // One in quotes may write each of its characters by its number.
            if (Leaves(line) || line[0] == '"')
            {
                return list;
            }
            if (line[0] != '#' && OfObjects(Path.GetFullPath(line, objects), deep - 1) is { } further)
            {
                return further;
            }
        }
        return null;
    }

    /// <summary>The key of a configuration, as written, whose value begins as a path on another machine, or "include" where it
    /// includes a file, which may do so in turn; null where neither. Every '=' is taken for a value's, a comment's too, so
    /// no way of writing one passes; but a remote's address is no file git asks of but to fetch, which none does here.</summary>
    internal static string? InSettings(string settings)
    {
        string text = Plain(Continued().Replace(settings, string.Empty));
        if (text.Contains("[include", StringComparison.OrdinalIgnoreCase))
        {
            return "include";
        }
        foreach (Match value in Value().Matches(text))
        {
            string key = value.Groups["key"].Value;
            if (Leaves(value.Groups["value"].Value.Split('\0')[0]) && key.ToLowerInvariant() is not ("url" or "pushurl" or "insteadof" or "pushinsteadof"))
            {
                return key;
            }
        }
        return null;
    }

    /// <summary>Text without git's quotes, a backslash it writes twice once.</summary>
    private static string Plain(string text) => text.Replace("\"", string.Empty, StringComparison.Ordinal).Replace(@"\\", @"\", StringComparison.Ordinal);

    /// <summary>Whether a path begins as one that reaches another machine, or a device's name that may (\\?\UNC\…), and lies in no
    /// folder that Passenger works in already (<see cref="FoundPaths"/>).</summary>
    private static bool Leaves(string path) => path.Length > 0 && !FoundPaths.Askable(path)
        && (path is ['/' or '\\', '/' or '\\' or '?', ..] || FoundPaths.WhyNotAsked(path) is FoundPathRefusal.Automounted);

    /// <summary>A file's text; null where it is none that git writes so: too large, no file as such, or not to be read.</summary>
    private static string? Text(string file)
    {
        try
        {
            return FileKinds.Of(file) is null or FileKind.File && new FileInfo(file).Length <= Most ? File.ReadAllText(file) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"\\\r?\n", RegexOptions.CultureInvariant)]
    private static partial Regex Continued();

    /// <summary>A value that begins with a slash, with the name before its '=', past what git passes over and the mark of a file that needn't
    /// be there; found at every '=' of a line. No more of it is taken than tells what it is.</summary>
    [GeneratedRegex(@"(?<=(?<key>[A-Za-z0-9-]*)[ \t]*=)[ \t\r\f\v]*(?::\(optional\))?(?=(?<value>[/\\][^\r\n]{0,260}))", RegexOptions.CultureInvariant)]
    private static partial Regex Value();
}
