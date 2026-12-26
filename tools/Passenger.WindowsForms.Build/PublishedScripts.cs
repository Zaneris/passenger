using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

namespace Passenger.WindowsForms.Build;

/// <summary>What a publish does with the scripts an app's database is made by: it goes to others, and a script may hold rows and passwords that
/// aren't for them, so that none is carried unasked. Which one the app will lack is said, with what is in it and how it is carried.</summary>
internal static class PublishedScripts
{
    private const string Property = "PassengerWindowsFormsScripts";

    /// <summary>What is to be said of the scripts carried and left out, and the databases an app will lack, each with its script's file name.</summary>
    /// <param name="mirror">Every script of the sources that makes a database (<see cref="ScriptFiles"/>).</param>
    /// <param name="project">The project's folder, which the paths of the carried are from, beside the solution's where there is one.</param>
    /// <param name="carried">The files the project says are to be carried.</param>
    /// <param name="files">The app's own assemblies and its configuration.</param>
    public static (IReadOnlyList<(bool IsWarning, string Text)> Said, IReadOnlyList<(string Database, string Script)> Lacks) Of(string mirror, (string Folder, string Solution) project, IReadOnlyList<string> carried, IReadOnlyList<string> files)
    {
        List<(bool, string)> said = [];
        List<(string, string)> lacks = [];
        HashSet<string> made = new(StringComparer.OrdinalIgnoreCase), names = new(StringComparer.OrdinalIgnoreCase);
        foreach (string path in carried)
        {
            FileInfo file = new(Path.GetFullPath(path.Replace('\\', Path.DirectorySeparatorChar), project.Folder));
            ScriptText? script = file.Exists ? ScriptText.Read(file) : null;
            if (script is null)
            {
                throw new EditException($"{Property} names {path}, which can't be read");
            }
            if (!names.Add(file.Name))
            {
                throw new EditException($"{Property} names two files called {file.Name}, and they go in one folder");
            }
            made.UnionWith(script.Made);
            said.Add((false, $"{path} goes with the published app, as {Property} says{script.Holds}"));
        }
        string root = ScriptFiles.Root(project.Folder, project.Solution);
        Lazy<List<string>> texts = new(() => [.. files.SelectMany(Texts)]);
        foreach (FileInfo file in Directory.CreateDirectory(mirror).EnumerateFiles("*", SearchOption.AllDirectories).OrderBy(each => each.FullName, StringComparer.Ordinal))
        {
            string name = Path.GetRelativePath(mirror, file.FullName), path = Path.GetRelativePath(project.Folder, Path.Combine(root, name)).Replace(Path.DirectorySeparatorChar, '/');
            ScriptText script = ScriptText.Read(file)!;
            foreach (string database in script.Made.Where(each => !made.Contains(each) && Asks(texts.Value, each)))
            {
                lacks.Add((database, file.Name));
                said.Add((true, $"the app asks for the database {database}, which {name} makes{script.Holds}. A publish goes to others and leaves that script out, so off Windows they have no such database: <{Property}>{path}</{Property}> in the project carries it, and <NoWarn>$(NoWarn);PWF0003</NoWarn> leaves it out without this warning"));
            }
        }
        return (said, lacks);
    }

    /// <summary>Whether an app's texts name a database as a connection's, or as a word alone that may be put in one.</summary>
    private static bool Asks(List<string> texts, string database)
    {
        Regex asks = new($@"\b(initial\s+catalog|database)\s*=\s*[""']?{Regex.Escape(database)}\s*([;""'<]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return texts.Exists(each => each.Equals(database, StringComparison.OrdinalIgnoreCase) || asks.IsMatch(each));
    }

    /// <summary>The texts written out in an assembly's code, or the whole of another file.</summary>
    private static IEnumerable<string> Texts(string file)
    {
        if (!File.Exists(file))
        {
            yield break;
        }
        if (Path.GetExtension(file) is not (".dll" or ".exe"))
        {
            yield return File.ReadAllText(file);
            yield break;
        }
        using PEReader image = new(File.OpenRead(file));
        if (!image.HasMetadata)
        {
            yield break;
        }
        MetadataReader metadata = image.GetMetadataReader();
        for (UserStringHandle at = metadata.GetNextHandle(MetadataTokens.UserStringHandle(0)); !at.IsNil; at = metadata.GetNextHandle(at))
        {
            yield return metadata.GetUserString(at);
        }
    }
}
