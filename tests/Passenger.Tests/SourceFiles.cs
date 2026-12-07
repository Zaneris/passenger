using System.Text.RegularExpressions;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests;

/// <summary>src's C# as the rule tests read it, one way for all: each file by its path from the repository's root, with
/// forward slashes, in that order, what a build writes under obj and bin passed over; and the lines a rule refuses, each
/// said with its file and line.</summary>
internal static class SourceFiles
{
    /// <summary>src's C# files, each by its path from the repository's root and its path on disk.</summary>
    public static IEnumerable<(string Relative, string Path)> CSharp()
    {
        string root = Debuggees.Root;
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (!relative.Contains("/obj/", StringComparison.Ordinal) && !relative.Contains("/bin/", StringComparison.Ordinal))
            {
                yield return (relative, file);
            }
        }
    }

    /// <summary>Each line of src's C# matching <paramref name="pattern"/> in a file under a folder <paramref name="under"/>
    /// starts with (every folder where none is given), but <paramref name="homes"/>, comments passed over, as
    /// "path:line: code".</summary>
    public static List<string> Lines(string pattern, string[]? under = null, string[]? homes = null)
    {
        List<string> found = [];
        foreach ((string relative, string file) in CSharp())
        {
            if (under is not null && !under.Any(u => relative.StartsWith(u, StringComparison.Ordinal)) || homes?.Contains(relative) == true)
            {
                continue;
            }
            string[] lines = File.ReadAllLines(file);
            for (int line = 0; line < lines.Length; line++)
            {
                if (!lines[line].TrimStart().StartsWith("//", StringComparison.Ordinal) && Regex.IsMatch(lines[line], pattern))
                {
                    found.Add($"{relative}:{line + 1}: {lines[line].Trim()}");
                }
            }
        }
        return found;
    }
}
