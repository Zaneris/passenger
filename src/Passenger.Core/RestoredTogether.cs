using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace Passenger.Core;

/// <summary>Projects restored by one file of Passenger's own: those of a solution that its configuration doesn't build, which
/// NuGet's restore of the solution passes over, though they are read, and edited, as the others are.</summary>
public static class RestoredTogether
{
    private const string Folder = "restored-together";

    private const string Name = "projects.proj";

    /// <summary>What a restore of these projects of a solution is given: the project itself where it is one, else a file that restores
    /// them as one graph, written below <paramref name="folder"/> by <paramref name="write"/> where it isn't there as it has to be.</summary>
    public static string PathOf(string solution, IReadOnlyList<string> projects, string folder, Action<string, string> write)
    {
        if (projects is [{ } only])
        {
            return only;
        }
        string text = new XElement("Project",
            new XElement("PropertyGroup", new XElement("RestoreGraphProjectInput", string.Join(';', projects.Select(Escaped)))),
            new XElement("Import", new XAttribute("Project", "$(MSBuildToolsPath)/NuGet.targets"))).ToString();
        string beside = Path.Combine(folder, Folder, FileNames.Hash(solution, 16)), path = Path.Combine(beside, Name);
        Directory.CreateDirectory(beside);
        GlobalJsonBeside.Bring(Path.GetDirectoryName(solution)!, beside, write);
        if (!File.Exists(path) || File.ReadAllText(path) != text)
        {
            write(path, text);
        }
        return path;
    }

    /// <summary>A path or value as MSBuild reads it literally: its list separator, wildcards and property, item and metadata marks escaped.</summary>
    public static string Escaped(string path)
    {
        StringBuilder escaped = new(path.Length);
        foreach (char c in path)
        {
            if (c is '%' or '$' or '@' or '\'' or ';' or '?' or '*' or '(' or ')')
            {
                escaped.Append('%').Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
            }
            else
            {
                escaped.Append(c);
            }
        }
        return escaped.ToString();
    }

    /// <summary>What a program says of a restore that it names by file alone, with the <paramref name="solution"/> in place of such a file
    /// or of a filter that stands for it (<see cref="GoneProjects"/>), as nobody else knows either.</summary>
    public static string Named(string said, string solution) =>
        said.Replace(Name, Path.GetFileName(solution), StringComparison.Ordinal).Replace(GoneProjects.NameOf(solution), Path.GetFileName(solution), StringComparison.Ordinal);

    /// <summary>Whether a path is such a file's, which stands for the projects in it wherever a program names it.</summary>
    public static bool IsOne(string path) => Path.GetExtension(path) == ".proj" && Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(path))) == Folder;
}
