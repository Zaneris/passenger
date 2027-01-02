using Avalonia;
using Avalonia.Controls;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>A folder of the files, by its path from the repository's top; a folder holding only one folder is one row
/// with it ("src/App").</summary>
public sealed class ChangedFolder(string key, string name, int depth, IReadOnlyList<FileChange> files, IReadOnlyList<ITreeRow> children, object? of) : Observable, ITreeRow
{
    private bool isExpanded = true;

    public string Key { get; } = key;

    /// <summary>What its files are changes of, in a list of several (a stash); null in a list of one.</summary>
    public object? Of { get; } = of;

    public string Name { get; } = name;

    public int Depth { get; } = depth;

    /// <summary>The files under it, however deep.</summary>
    public IReadOnlyList<FileChange> Files { get; } = files;

    /// <summary>The lines they add and remove together; null until each one's are known.</summary>
    public LinesChanged? Lines { get; private set; }

    public void Total(Func<FileChange, (bool Known, LinesChanged? Lines)> of)
    {
        LinesChanged total = default;
        foreach (FileChange file in Files)
        {
            (bool known, LinesChanged? its) = of(file);
            if (!known)
            {
                Lines = null;
                return;
            }
            total += its ?? default;
        }
        Lines = total;
    }

    /// <summary>The folders and files right under it, folders first.</summary>
    public IReadOnlyList<ITreeRow> Children { get; } = children;

    public bool Expands => true;

    public bool IsExpanded
    {
        get => isExpanded;
        set => Set(ref isExpanded, value);
    }
}

/// <summary>A changed file's row in a tree of them.</summary>
public sealed class ChangedFile(FileChange change, int depth, object? of) : ITreeRow
{
    public FileChange Change { get; } = change;

    /// <summary>What it is a change of, in a list of several (a stash); null in a list of one.</summary>
    public object? Of { get; } = of;

    public int Depth { get; } = depth;

    public bool Expands => false;

    public bool IsExpanded => false;
}

/// <summary>The rows of changed files as every list of them has them (a commit's, a comparison's, a stash's, a folder's Local
/// History): flat by their paths, or while Group by Directory is on under their folders, folders before files, each by name;
/// and the row that shows whichever of them its container is handed.</summary>
public static class ChangedFileTree
{
    /// <param name="relative">A file's path as its folders are read from it: from the repository's top, or a history's folder.</param>
    /// <param name="closed">The folders closed, by their keys, which begin with <paramref name="key"/>.</param>
    /// <param name="lines">A file's lines, and whether they are known.</param>
    public static IReadOnlyList<ITreeRow> Rows(IReadOnlyList<FileChange> files, bool grouped, Func<string, string> relative, IReadOnlySet<string> closed,
        Func<FileChange, (bool Known, LinesChanged? Lines)> lines, int depth = 0, string key = "", object? of = null)
    {
        IEnumerable<FileChange> ordered = files.OrderBy(f => f.Path, NameOrder.Instance);
        return grouped ? Folders(key, FolderTree<FileChange>.Of(ordered, f => ChangedFileRow.Folder(relative(f.Path))), depth) : [.. ordered.Select(f => new ChangedFile(f, depth, of))];

        IReadOnlyList<ITreeRow> Folders(string within, FolderTree<FileChange> tree, int at)
        {
            List<ITreeRow> children = [];
            foreach ((string name, FolderTree<FileChange> inner) in tree.Shown())
            {
                string path = within + "/" + name;
                ChangedFolder folder = new(path, name, at, [.. inner.All()], Folders(path, inner, at + 1), of) { IsExpanded = !closed.Contains(path) };
                folder.Total(lines);
                children.Add(folder);
            }
            children.AddRange(tree.Files.Select(f => new ChangedFile(f, at, of)));
            return children;
        }
    }

    /// <summary>What stands under a folder's row; null for a file's.</summary>
    public static IReadOnlyList<ITreeRow>? ChildrenOf(ITreeRow row) => (row as ChangedFolder)?.Children;

    /// <summary>Turns a folder open or closed, kept in <paramref name="closed"/> so as the list is filled again.</summary>
    public static void Turn(ChangedFolder folder, HashSet<string> closed)
    {
        folder.IsExpanded = !folder.IsExpanded;
        if (folder.IsExpanded)
        {
            closed.Remove(folder.Key);
        }
        else
        {
            closed.Add(folder.Key);
        }
    }

    /// <summary>What a changed file's menu offers wherever it is listed, before what every file's has (<see cref="ListActs.Files"/>): Show
    /// Diff, what its list adds, and Go to Source, greyed for one deleted.</summary>
    public static IReadOnlyList<Control> Menu(FileChange change, Action diff, Action open, IEnumerable<Control>? beside = null) =>
    [
        ListMenus.Open(ActionTitles.ShowDiff, diff, action: AppActions.ShowDiff),
        .. beside ?? [],
        ListMenus.Source(open, change.Kind is ChangeKind.Deleted ? Refusals.FileDeleted : null),
    ];
}

/// <summary>The row of a tree of changed files: a folder's chevron, icon, name and count, or a file's line; set in by its depth, and
/// with no chevron's column where no row of the list opens.</summary>
internal sealed class ChangedFileTreeRow
{
    private readonly RowExpander toggle;
    private readonly FolderLine folderLine = new();
    private readonly ChangedFileRow shown = new();
    private readonly Thickness inset;

    public ChangedFileTreeRow(Action<ITreeRow> toggled)
    {
        toggle = RowExpander.Of(toggled);
        inset = shown.Line.Margin;
        DockPanel.SetDock(toggle, Dock.Left);
        Row = new DockPanel { Height = ListRow.Height, Children = { toggle, new Panel { Children = { folderLine.Line, shown.Line } } } };
    }

    public DockPanel Row { get; }

    /// <summary>Shows a folder's or a file's row, <paramref name="opens"/> where rows of the list open; a file by its
    /// <paramref name="folder"/>, which goes unsaid under it.</summary>
    public void Show(ITreeRow item, bool opens, bool grouped, Func<FileChange, string> folder, Git? repository, Func<FileChange, LinesChanged?> lines)
    {
        toggle.IsVisible = opens;
        Row.Margin = opens ? ListRow.Indent(item.Depth) : default;
        shown.Line.Margin = opens ? default : inset;
        toggle.Expands = item.Expands;
        toggle.IsOpen = item.IsExpanded;
        folderLine.ShowIn(shown, item is ChangedFolder);
        if (item is ChangedFolder at)
        {
            folderLine.ShowFolder(at.Name, at.IsExpanded, at.Files.Count, at.Lines);
        }
        else if (item is ChangedFile file)
        {
            shown.Show(file.Change, repository, grouped ? string.Empty : folder(file.Change), lines(file.Change));
        }
    }
}
