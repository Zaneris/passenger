using System.Globalization;

namespace Passenger.WindowsForms.Build;

/// <summary>Finds the .sql scripts an app's database is made by, wherever in its repository they lie, for the server in the app to run one where a
/// person would on Windows. What is found is mirrored in a folder of the build's, each below the folders it is in: two of one name are
/// both there, and one that is gone from the sources is gone from it.</summary>
internal static class ScriptFiles
{
    /// <summary>What a list's lines begin with, so that one another version wrote isn't taken for this one's.</summary>
    private const string Form = "2";

    /// <summary>Folders of what is built, published or fetched, and no part of the sources.</summary>
    private static readonly HashSet<string> Passed = new(StringComparer.OrdinalIgnoreCase) { "bin", "obj", "node_modules", "artifacts", "packages", "Passenger.WindowsForms.SqlServer.scripts" };

    /// <summary>Brings the mirror up to date with the sources; the scripts that are new in it, and those that couldn't be looked into.</summary>
    /// <param name="project">The project's folder.</param>
    /// <param name="solution">The solution's, where the build knows one.</param>
    /// <param name="into">The mirror.</param>
    /// <param name="beside">The folder beside the app the build copies the mirror to next.</param>
    public static (IReadOnlyList<string> New, IReadOnlyList<string> Unread) Mirror(string project, string solution, string into, string beside)
    {
        into = Path.GetFullPath(into);
        // A build before this one may have left copies there that are read-only as their scripts are, which MSBuild writes over no more than it deletes them.
        ReadOnlyMarks.TakeOff(beside);
        ReadOnlyMarks.TakeOff(into);
        string root = Root(project, solution), list = into + ".list";
        Dictionary<string, (string Stamp, bool Makes)> before = Read(list), now = new(StringComparer.Ordinal);
        List<string> fresh = [], unread = [];
        foreach (FileInfo file in Under(new DirectoryInfo(root), into))
        {
            string name = Path.GetRelativePath(root, file.FullName), copy = Path.Combine(into, name);
            string stamp = string.Create(CultureInfo.InvariantCulture, $"{file.Length}-{file.LastWriteTimeUtc.Ticks}");
            bool isKnown = before.TryGetValue(name, out (string Stamp, bool Makes) known) && known.Stamp == stamp;
            ScriptText? script = isKnown ? null : ScriptText.Read(file);
            if (!isKnown && script is null)
            {
                // Not in the list, so that it is looked into again once it can be.
                unread.Add(name);
                continue;
            }
            bool makes = script is null ? known.Makes : script.Made.Count > 0;
            now[name] = (stamp, makes);
            if (makes && !(isKnown && File.Exists(copy)))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                // What it says alone, as of now: a copy has the script's read-only mark, and a build passes over one older than what it stands in for.
                File.Delete(copy);
                using FileStream from = file.OpenRead(), to = File.Create(copy);
                from.CopyTo(to);
                fresh.Add(name);
            }
        }
        Directory.CreateDirectory(into);
        foreach (string gone in Directory.EnumerateFiles(into, "*", SearchOption.AllDirectories).Where(each => !(now.TryGetValue(Path.GetRelativePath(into, each), out (string Stamp, bool Makes) still) && still.Makes)).ToList())
        {
            File.Delete(gone);
        }
        File.WriteAllLines(list, now.Select(each => $"{Form}\t{each.Value.Stamp}\t{(each.Value.Makes ? 1 : 0)}\t{each.Key}"));
        return (fresh, unread);
    }

    /// <summary>The folder looked in: the repository's, else the solution's, else the project's alone. Never a person's home or a disk's root,
    /// which hold what is no part of the app.</summary>
    public static string Root(string project, string solution)
    {
        project = Path.GetFullPath(project);
        for (DirectoryInfo? at = new(project); at is not null; at = at.Parent)
        {
            if (Path.Exists(Path.Combine(at.FullName, ".git")))
            {
                return IsOwn(at.FullName) ? at.FullName : project;
            }
        }
        if (solution.Length == 0 || !Directory.Exists(solution))
        {
            return project;
        }
        string whole = Path.TrimEndingDirectorySeparator(Path.GetFullPath(solution));
        return IsOwn(whole) && project.StartsWith(whole + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? whole : project;

        static bool IsOwn(string folder) => Path.GetDirectoryName(folder) is not null && !Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).Equals(folder, StringComparison.Ordinal);
    }

    private static IEnumerable<FileInfo> Under(DirectoryInfo folder, string into)
    {
        EnumerationOptions options = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, MatchCasing = MatchCasing.CaseInsensitive };
        return folder.EnumerateFiles("*.sql", options).Concat(folder.EnumerateDirectories("*", options).Where(each => !each.Name.StartsWith('.') && !Passed.Contains(each.Name) && each.FullName != into).SelectMany(each => Under(each, into)));
    }

    private static Dictionary<string, (string Stamp, bool Makes)> Read(string list)
    {
        Dictionary<string, (string Stamp, bool Makes)> known = new(StringComparer.Ordinal);
        foreach (string line in File.Exists(list) ? File.ReadLines(list) : [])
        {
            if (line.Split('\t', 4) is [Form, { } stamp, { } makes, { } name])
            {
                known[name] = (stamp, makes == "1");
            }
        }
        return known;
    }
}
