using Passenger.Core;

namespace Passenger.App.State;

/// <summary>A folder of the state's cache as the file system names it (<see cref="PathNames.Canonical"/>), for any thread to
/// ask whether a path lies in it: made again only when the state folder in force changes, swapped whole.</summary>
/// <param name="name">The cache's folder under the state's cache ("ddl").</param>
public sealed class CacheFolder(string name)
{
    private (string Root, string Folder)? known;

    public string Folder
    {
        get
        {
            string root = StateStore.DefaultRoot;
            if (known is not { } kept || kept.Root != root)
            {
                known = kept = (root, PathNames.Canonical(StateStore.CacheIn(root, name)));
            }
            return kept.Folder;
        }
    }
}
