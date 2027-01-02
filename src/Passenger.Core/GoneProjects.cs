using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Passenger.Core;

/// <summary>A solution that lists a project whose file is gone, as old ones do: NuGet's restore and MSBuild refuse it whole, where
/// Visual Studio marks that project and builds the rest. They are given a solution filter of the others in its place, kept
/// apart from the person's files, which gives each project what the solution itself would.</summary>
public static partial class GoneProjects
{
    private const string Folder = "without-gone";

    private const string SolutionFolder = "{2150E333-8FDC-42A3-9474-1A3956D46DE8}";

    /// <summary>The filter of a solution without the projects whose files are gone, written below <paramref name="folder"/> by
    /// <paramref name="write"/> where it isn't there as it has to be, with the names of those gone; null where each is there, none
    /// is, or the solution isn't read, a filter of it from before then deleted. Off the window's thread.</summary>
    public static (string Path, IReadOnlyList<string> Gone)? Filter(string solution, string folder, Action<string, string> write)
    {
        try
        {
            string root = Path.GetDirectoryName(solution)!, filter = Path.Combine(folder, Folder, FileNames.Hash(solution, 16), NameOf(solution));
            IReadOnlyList<string> all = Written(solution, Read(solution));
            string[] there = [.. all.Where(written => !IsGone(written, root))];
            // A name that isn't UTF-8 reads as no file's, here as in MSBuild.
            if (there.Length == 0 || there.Length == all.Count || all.Any(w => w.Contains('\uFFFD')))
            {
                if (File.Exists(filter))
                {
                    File.Delete(filter);
                }
                return null;
            }
            string text = JsonSerializer.Serialize(new { solution = new { path = solution, projects = there } });
            Directory.CreateDirectory(Path.GetDirectoryName(filter)!);
            GlobalJsonBeside.Bring(root, Path.GetDirectoryName(filter)!, write);
            if (!File.Exists(filter) || Read(filter) != text)
            {
                write(filter, text);
            }
            return (filter, [.. all.Except(there).Select(written => Path.GetFileNameWithoutExtension(written.Replace('\\', '/')))]);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or XmlException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The name such a filter of a solution has.</summary>
    internal static string NameOf(string solution) => Path.GetFileNameWithoutExtension(solution) + ".slnf";

    /// <summary>Whether a path is such a filter's, which stands for its solution wherever a program names it.</summary>
    public static bool IsFilter(string path) => Path.GetExtension(path) == ".slnf" && Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path))) == Folder;

    /// <summary>The projects a solution lists, as it writes their paths.</summary>
    public static IReadOnlyList<string> Written(string solution, string text) => Path.GetExtension(solution).Equals(".slnx", StringComparison.OrdinalIgnoreCase)
        ? [.. XDocument.Parse(text).Descendants("Project").Select(p => (string?)p.Attribute("Path")).OfType<string>()]
        : [.. Listed().Matches(text).Where(m => !m.Groups["kind"].Value.Equals(SolutionFolder, StringComparison.OrdinalIgnoreCase)).Select(m => m.Groups["path"].Value)];

    /// <summary>Only a project's file below or beside the solution is looked for, never one on another computer or a web site's address.</summary>
    private static bool IsGone(string written, string root) => written.EndsWith("proj", StringComparison.OrdinalIgnoreCase) && !Path.IsPathRooted(written) && !written.Contains(':')
        && !written.StartsWith('\\') && !File.Exists(Path.GetFullPath(Path.Combine(root, written.Replace('\\', Path.DirectorySeparatorChar))));

    private static string Read(string path)
    {
        using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(file, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [GeneratedRegex("^\\s*Project\\(\"(?<kind>[^\"]*)\"\\)\\s*=\\s*\"[^\"]*\"\\s*,\\s*\"(?<path>[^\"]*)\"", RegexOptions.Multiline)]
    private static partial Regex Listed();
}
