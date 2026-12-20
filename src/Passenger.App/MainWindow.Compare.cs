using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>The Explorer's Compare: Compare Files on two files chosen together, Compare With... on one and a file the
/// person picks, each where Settings opens diffs.</summary>
public partial class MainWindow
{
    /// <summary>The two files chosen, or the row's file and one picked: the first on the left, the other on the right.</summary>
    private async Task<IDiffHost?> CompareAsync(ExplorerNode node)
    {
        List<string> files = [.. Explorer.SelectedNodes.Where(n => n is { Kind: NodeKind.File, IsSolutionItem: false, Path: not null }).Select(n => n.Path!)];
        if (files.Count == 2 && files.Contains(node.Path!))
        {
            return await CompareFilesAsync(files[0], files[1]);
        }
        IReadOnlyList<string> picked = await PickFiles(WindowWords.SelectFileToCompare, null, true);
        return picked.Count == 0 ? null : await CompareFilesAsync(node.Path!, PathNames.Canonical(picked[0]));
    }

    /// <summary>Two files side by side in a diff, each change tinted and joined as Show Diff's are, the left's
    /// text as the editor shows it when it is open. The right side is the file's own text, open in a tab or not
    /// (<see cref="WorkingFile"/>), so an edit there is the file's.</summary>
    public async Task<IDiffHost> CompareFilesAsync(string left, string right)
    {
        string before = Editors.TextOf(left)?.ToString() ?? string.Empty;
        (OpenDocument? open, IDisposable? lent) = WorkingFile(right);
        using IDisposable? lending = lent;
        TextDocument mine = open?.Text ?? new TextDocument(EditorArea.ReadText(right) ?? string.Empty);
        TextSnapshot text = mine.Snapshot;
        FileDiff diff = await ComparedAsync(before, text);
        return OpenLocalDiff(right, open, mine, diff, InFolder(left), other: left, again: async () => await CompareFilesAsync(left, right), leftPlace: FilePlace(left));
    }

    /// <summary>A file by its path in the open folder, as the Explorer shows it; one outside it by its whole path.</summary>
    private string InFolder(string path) => PathNames.Shown(path, Folder);
}
