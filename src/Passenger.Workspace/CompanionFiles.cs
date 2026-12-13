using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>The files a game engine keeps beside a file or folder of its project, named after it with an ending of the
/// engine's, for what it knows of it, its id among that: Godot's .uid and .import beside a file, Unity's .meta beside a file
/// or folder of its assets and packages. Each goes wherever its file goes, to the Trash too, as the engine's own editor takes
/// it, and a copy's is made anew as the engine's own duplicate makes one.</summary>
public static class CompanionFiles
{
    /// <summary>The companions of files and folders about to go to the Trash: each there beside one in a project keeping them,
    /// but those among the paths or under one of them, which go anyway.</summary>
    public static IReadOnlyList<string> Of(IReadOnlyList<string> paths, Func<string, CompanionProject?> projectOf)
    {
        HashSet<string> going = new(paths, PathNames.Comparer);
        List<string> found = [];
        foreach (string path in paths)
        {
            if (projectOf(path) is not { } project)
            {
                continue;
            }
            foreach (string ending in project.EndingsOf(Directory.Exists(path)))
            {
                string beside = path + ending;
                if (File.Exists(beside) && !going.Contains(beside) && !paths.Any(p => PathNames.IsUnder(beside, p)) && going.Add(beside))
                {
                    found.Add(beside);
                }
            }
        }
        return found;
    }

    /// <summary>The companions that go with files and folders moved (the moves made, each where it went): each there beside
    /// one whose two ends lie in one project keeping them, to beside where it went; none to where one stands already.</summary>
    public static IReadOnlyList<(string From, string To)> Moving(IReadOnlyList<(string From, string To)> moved, Func<string, CompanionProject?> projectOf)
    {
        List<(string, string)> going = [];
        foreach ((string from, string to) in moved)
        {
            if (projectOf(to) is not { } project || projectOf(from) is not { } was || !project.Is(was))
            {
                continue;
            }
            foreach (string ending in project.EndingsOf(Directory.Exists(to)))
            {
                if (File.Exists(from + ending) && !File.Exists(to + ending))
                {
                    going.Add((from + ending, to + ending));
                }
            }
        }
        return going;
    }

    /// <summary>The line of a Unity .meta naming the id of the asset it stands beside.</summary>
    private const string UnityId = "guid:";

    /// <summary>A Unity .meta's text for a script just made, as Unity 7's editor writes one: its format and an id of its own
    /// (32 hex digits), with no line break after it.</summary>
    public static string UnityMade(Random random)
    {
        byte[] id = new byte[16];
        random.NextBytes(id);
        return $"fileFormatVersion: 2\n{UnityId} {Convert.ToHexStringLower(id)}";
    }

    /// <summary>A Unity .meta's text for a copy of the asset it stands beside: the same import settings under an id of its own
    /// (32 hex digits), as Unity's own copy of an asset gives one; null for a text naming no id.</summary>
    public static string? UnityCopied(string meta, Random random)
    {
        for (int start = 0; start < meta.Length; start = TextNavigation.NextLineStart(meta, start))
        {
            int end = TextNavigation.LineEnd(meta, start);
            if (string.CompareOrdinal(meta, start, UnityId, 0, UnityId.Length) != 0)
            {
                continue;
            }
            byte[] id = new byte[16];
            random.NextBytes(id);
            return $"{meta[..start]}{UnityId} {Convert.ToHexStringLower(id)}{meta[end..]}";
        }
        return null;
    }
}

/// <summary>The game engines whose projects keep companions beside their files (<see cref="CompanionFiles"/>).</summary>
public enum GameEngine
{
    Godot,
    Unity,
}

/// <summary>A project of a game engine keeping companions beside its files (<see cref="CompanionFiles"/>): the engine and the
/// project's folder.</summary>
public sealed record CompanionProject(GameEngine Engine, string Folder)
{
    private static readonly string[] GodotFile = [".uid", ".import"];
    private static readonly string[] UnityMeta = [".meta"];

    /// <summary>The endings of a file's companions, or a folder's: Godot keeps none beside a folder.</summary>
    public IReadOnlyList<string> EndingsOf(bool folder) => Engine switch
    {
        GameEngine.Godot => folder ? [] : GodotFile,
        _ => UnityMeta,
    };

    /// <summary>The file or folder a companion of the project's stands beside, by its ending; null for a path that is none.</summary>
    public string? BesideOf(string path) =>
        EndingsOf(false).Concat(EndingsOf(true)).FirstOrDefault(e => path.EndsWith(e, StringComparison.OrdinalIgnoreCase) && path.Length > e.Length) is { } ending
            ? path[..^ending.Length] : null;

    /// <summary>Whether another is this project, of one engine and one folder.</summary>
    public bool Is(CompanionProject other) => Engine == other.Engine && PathNames.Same(Folder, other.Folder);
}
