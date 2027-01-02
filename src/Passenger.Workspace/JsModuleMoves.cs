using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>A project that serves scripts as a move follows it: its project file where it is now, and where it was before.</summary>
public sealed record ScriptProject(string Path, string Was)
{
    public string Folder { get; } = System.IO.Path.GetDirectoryName(Path)!;
}

/// <summary>The paths a page's C# and Razor give JavaScript's modules ("./Components/Pages/Map.razor.js"), followed as the scripts they
/// name move (#4261). Each is read as JS interop's imports are (<see cref="JsFunctions.ModuleFiles"/>), wherever a string
/// holds it whole: an import, a constant it's kept in, a script's tag.</summary>
public static partial class JsModuleMoves
{
    private const string WebRoot = "wwwroot/";

    /// <summary>The edits a file takes once <paramref name="scripts"/> have moved, and the paths it goes on giving that name one now in another
    /// project, which serves it by an address of its own. <paramref name="serving"/> are the projects whose scripts the file
    /// reaches, its own first, <paramref name="all"/> every project, and <paramref name="exists"/> says what is there now.</summary>
    public static (IReadOnlyList<TextEdit> Edits, IReadOnlyList<string> Left) Followed(string text, IReadOnlyDictionary<string, string> scripts, IReadOnlyList<ScriptProject> serving,
        IReadOnlyList<ScriptProject> all, Func<string, bool> exists)
    {
        List<TextEdit> edits = [];
        List<string> left = [];
        foreach (Match match in Quoted().Matches(text))
        {
            Group path = match.Groups["path"];
            string module = match.Groups["before"].Value + path.Value;
            // The first that is there is the one the page is given.
            string? from = JsFunctions.ModuleFiles(module, [.. serving.Select(p => p.Was)]).FirstOrDefault(f => scripts.ContainsKey(f) || exists(f));
            if (from is null || !scripts.TryGetValue(from, out string? to) || Owner(from, all, was: true) is not { } project)
            {
                continue;
            }
            if (Owner(to, all, was: false) != project || PathNames.Relative(to, project.Folder) is not { } now)
            {
                left.Add(module);
                continue;
            }
            now = now.StartsWith(WebRoot, StringComparison.Ordinal) ? now[WebRoot.Length..] : now;
            if (now != path.Value)
            {
                edits.Add(new TextEdit(path.Index, path.Length, now));
            }
        }
        return (edits, [.. left.Distinct(StringComparer.Ordinal)]);
    }

    /// <summary>The project a file is in, the nearest above it.</summary>
    private static ScriptProject? Owner(string file, IReadOnlyList<ScriptProject> projects, bool was) =>
        projects.Where(p => PathNames.IsUnder(file, was ? Path.GetDirectoryName(p.Was)! : p.Folder)).MaxBy(p => (was ? Path.GetDirectoryName(p.Was)! : p.Folder).Length);

    /// <summary>A script's path whole between double quotes: what it begins with (<c>./</c>, <c>/</c>, <c>_content/Name/</c>), the path, and
    /// a query after it.</summary>
    [GeneratedRegex("""
        "(?<before>(?:\./)*/?(?:_content/[^/"\r\n]+/)?)(?<path>[^"\\?#:\r\n]+\.[mc]?js)(?:[?#][^"\r\n]*)?"
        """, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
    private static partial Regex Quoted();
}
