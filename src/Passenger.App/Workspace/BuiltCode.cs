using Passenger.Core;

namespace Passenger.App.Workspace;

/// <summary>The code the open folders' builds wrote under their projects' intermediate outputs for them to compile
/// (<see cref="Passenger.Workspace.ProjectModel.Made"/>), whose files an editor opens read-only: the next build writes
/// each again. Read-only in its tab alone, never by where it lies (<see cref="ReadOnlyFiles"/>): a rename or a
/// refactoring across the solution still writes the file, so the code compiles until that build. A file is one whichever
/// window opens it, so the process keeps them, each session's own replaced whole as its builds land.</summary>
public static class BuiltCode
{
    private static readonly Dictionary<object, string[]> ByOwner = [];
    private static readonly Lock Learning = new();
    private static volatile HashSet<string> files = new(PathNames.Comparer);

    /// <summary>The files an owner's builds made now, in place of those it named before (none: it lets go of them);
    /// whether any came or went.</summary>
    public static bool Learn(object owner, IEnumerable<string> made)
    {
        string[] now = [.. made.Distinct(PathNames.Comparer)];
        lock (Learning)
        {
            string[] before = ByOwner.GetValueOrDefault(owner) ?? [];
            if (before.Length == now.Length && new HashSet<string>(before, PathNames.Comparer).SetEquals(now))
            {
                return false;
            }
            if (now.Length == 0)
            {
                ByOwner.Remove(owner);
            }
            else
            {
                ByOwner[owner] = now;
            }
            files = new HashSet<string>(ByOwner.Values.SelectMany(named => named), PathNames.Comparer);
            return true;
        }
    }

    /// <summary>Whether a file (a canonical path) is code a build of an open folder's wrote for its project to compile.</summary>
    public static bool Holds(string path) => files.Contains(path);
}
