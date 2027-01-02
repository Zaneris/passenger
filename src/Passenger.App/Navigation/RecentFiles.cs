using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Navigation;

/// <summary>The files the person had in front lately, the latest first: which are recent, where each is said to lie and what a typed
/// word matches, for every list of them (Recent Files, Go to File, Go to Everything). One gone from disk is out of the lists while
/// it is, and back in its place as an Undo or a checkout puts it back.</summary>
public sealed class RecentFiles
{
    /// <summary>How many are kept.</summary>
    public const int Limit = 25;

    private readonly List<string> paths = [];
    private readonly HashSet<string> gone = new(PathNames.Comparer);

    /// <summary>The name of the connection a query console runs against, which it is known by; null for any other file.</summary>
    public Func<string, string?>? ConnectionOf { get; set; }

    /// <summary>The files, the latest first, but those gone from disk.</summary>
    public IReadOnlyList<string> Paths => gone.Count == 0 ? paths : [.. paths.Where(p => !gone.Contains(p))];

    /// <summary>A file the person has in front now: the latest.</summary>
    public void Seen(string path)
    {
        gone.Remove(path);
        paths.Remove(path);
        paths.Insert(0, path);
        if (paths.Count > Limit)
        {
            paths.RemoveAt(paths.Count - 1);
        }
    }

    /// <summary>A file or folder moved, whose files stay recent where they are now: one that took the place of another recent file,
    /// gone since, is there once, where the later of the two stood.</summary>
    public void Moved(string from, string to)
    {
        gone.RemoveWhere(path => paths.Any(p => !gone.Contains(p) && PathNames.Within(p, from) && PathNames.Same(PathNames.Moved(p, from, to), path)));
        string[] now = [.. paths.Select(path => PathNames.Moved(path, from, to)).Distinct(PathNames.Comparer)];
        paths.Clear();
        paths.AddRange(now);
    }

    /// <summary>Files came or went on disk: each one listed, or of <paramref name="edited"/>, is gone while no file stands there. Asked
    /// of them all, a few dozen, rather than of those a checkout's thousands name.</summary>
    public void LookAgain(IEnumerable<string> edited)
    {
        // One on a share is never asked of here: its host may take minutes to answer.
        foreach (string path in paths.Concat(edited).Where(p => FoundPaths.Askable(p) && !FoundPaths.IsRemote(p)))
        {
            if (File.Exists(path))
            {
                gone.Remove(path);
            }
            else
            {
                gone.Add(path);
            }
        }
    }

    /// <summary>The files a list shows for a query, the latest first: those it matches, all where nothing is typed, never
    /// <paramref name="shown"/>, the file in front; of <paramref name="among"/> where given (those edited), else of all.</summary>
    public IReadOnlyList<string> Listed(string query, string? shown, string root, IEnumerable<string>? among = null)
    {
        string typed = query.Trim();
        return [.. (among ?? paths).Where(p => !gone.Contains(p) && !(shown is not null && PathNames.Same(p, shown)) && (typed.Length == 0 || Matches(p, typed, root)))];
    }

    /// <summary>Whether a typed word finds a file, as Go to File finds the folder's: by its name and its folders', a query console by
    /// its connection's too.</summary>
    private bool Matches(string path, string typed, string root)
    {
        string named = PathNames.Shown(path, root);
        return GoToRank.OfFile(typed, FuzzyMatch.Wanted(typed), named, PathLetters.Of(named), CodeOrigin.Own) is not null
            || (ConnectionOf?.Invoke(path) is { } connection && FuzzyMatch.Score(typed, connection) is not null);
    }

    /// <summary>Where a file is said to lie beside its name in a list: a query console by its connection, any other by its folder
    /// from the open one.</summary>
    public string PlaceOf(string path, string root) => ConnectionOf?.Invoke(path) ?? Path.GetDirectoryName(PathNames.Shown(path, root)) ?? string.Empty;
}
