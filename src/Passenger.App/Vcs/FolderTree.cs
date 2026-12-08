namespace Passenger.App.Vcs;

/// <summary>Changed files by their folders from the repository's top, as Group by Directory lists them in the Commit window
/// and a revision's files (<see cref="ChangedFileList"/>): each folder's names in ordinal order, a folder holding one folder
/// and no file shown as one with it ("src/App").</summary>
public sealed class FolderTree<T>
{
    public SortedDictionary<string, FolderTree<T>> Folders { get; } = new(StringComparer.Ordinal);

    public List<T> Files { get; } = [];

    /// <summary>Every file under it, however deep, folders' first.</summary>
    public IEnumerable<T> All() => Folders.Values.SelectMany(f => f.All()).Concat(Files);

    /// <summary>The folders right under it as they are shown: each with the folders it holds alone joined to its name by
    /// '/', and the folder whose files and folders go under that row.</summary>
    public IEnumerable<(string Name, FolderTree<T> Folder)> Shown()
    {
        foreach ((string name, FolderTree<T> folder) in Folders)
        {
            string shown = name;
            FolderTree<T> inner = folder;
            while (inner.Files.Count == 0 && inner.Folders.Count == 1)
            {
                (string only, inner) = inner.Folders.First();
                shown += "/" + only;
            }
            yield return (shown, inner);
        }
    }

    /// <param name="folderOf">A file's folder from the repository's top, its names apart by '/' (<see cref="ChangedFileRow.Folder"/>).</param>
    public static FolderTree<T> Of(IEnumerable<T> files, Func<T, string> folderOf)
    {
        FolderTree<T> top = new();
        foreach (T file in files)
        {
            FolderTree<T> at = top;
            foreach (string name in folderOf(file).Split('/', StringSplitOptions.RemoveEmptyEntries))
            {
                at = at.Folders.TryGetValue(name, out FolderTree<T>? next) ? next : at.Folders[name] = new FolderTree<T>();
            }
            at.Files.Add(file);
        }
        return top;
    }
}
