using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Host;

namespace Passenger.Workspace;

/// <summary>The SQL Server databases an app keeps without a server, as its connection strings name them: LocalDB's, and a file that a connection attaches.</summary>
/// <param name="First">Where one is named first, its line from 1.</param>
/// <param name="Missing">The files attached that aren't in the project's folder, each where it is named first; none where the app makes its database itself.</param>
public sealed partial record LocalDatabases((string Path, int Line) First, IReadOnlyList<(string File, string Path, int Line)> Missing)
{
    /// <summary>What a project's code and settings say of them; null for a project that names none.</summary>
    /// <param name="read">A file's text; null for none.</param>
    /// <param name="holds">Whether the project's folder has a file of this name.</param>
    public static LocalDatabases? In(IEnumerable<string> files, Func<string, string?> read, Func<string, bool> holds)
    {
        (string, int)? first = null;
        Dictionary<string, (string File, string Path, int Line)> attached = new(StringComparer.OrdinalIgnoreCase);
        bool makes = false;
        foreach (string path in files)
        {
            if (read(path) is not { } text)
            {
                continue;
            }
            makes |= Making().IsMatch(text);
            int line = 0;
            foreach (ReadOnlySpan<char> each in text.AsSpan().EnumerateLines())
            {
                line++;
                if (!Named().IsMatch(each) || each.TrimStart().StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }
                first ??= (path, line);
                if (Attached().Match(each.ToString()) is { Success: true } match && match.Groups["file"].Value.Trim().Replace(@"\\", @"\", StringComparison.Ordinal) is { Length: > 0 } file)
                {
                    attached.TryAdd(NameOf(file), (file, path, line));
                }
            }
        }
        return first is { } at ? new LocalDatabases(at, makes ? [] : [.. attached.Values.Where(each => !holds(NameOf(each.File)))]) : null;
    }

    /// <summary>The files of a project that may name one: its code, and the settings beside it.</summary>
    public static IEnumerable<string> FilesOf(ProjectModel project) => (project.Evaluated?.Items ?? []).Where(item => !item.Made && (item.Type == MSBuildNames.Compile
        ? item.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) : PathNames.HasExtension(item.Path, [".config", ".settings", ".json"]))).Select(item => item.Path).Distinct(PathNames.Comparer);

    /// <summary>A file's own name, of a path written as Windows writes it.</summary>
    private static string NameOf(string file) => file[(file.LastIndexOfAny(['\\', '/']) + 1)..];

    [GeneratedRegex(@"\(localdb\)|attachdbfilename\s*=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Named();

    [GeneratedRegex(@"attachdbfilename\s*=\s*(?<file>[^;""'<>&{]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Attached();

    /// <summary>Code that makes a database: by SQL, or by Entity Framework.</summary>
    [GeneratedRegex(@"create\s+database|\bEnsureCreated|\bCreateIfNotExists|\bCreateDatabaseIfNotExists|\bDatabase\s*\.\s*Migrate", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Making();
}
