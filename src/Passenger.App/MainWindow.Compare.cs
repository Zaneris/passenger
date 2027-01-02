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
    /// (<see cref="WorkingFile"/>), so an edit there is the file's. In their place it is said how binary ones differ, which have
    /// no lines, or why one could not be read.</summary>
    public async Task<IDiffHost> CompareFilesAsync(string left, string right)
    {
        if (await WithoutLinesAsync(left, right) is { } said)
        {
            return ShowDiff(DiffContent.Waiting(VcsWords.FilesCompared(Path.GetFileName(left), Path.GetFileName(right)), DiffKey(InFolder(left), left, right), right,
                async () => await CompareFilesAsync(left, right)).Saying(said));
        }
        string before = Editors.TextOf(left)?.ToString() ?? string.Empty;
        return await CompareTextAsync(before, InFolder(left), right, left, async () => await CompareFilesAsync(left, right), FilePlace(left));
    }

    /// <summary>What two files are to each other where either is binary, its bytes compared, or why one could not be read; null where
    /// both are text, as an open file's is as the editor has it.</summary>
    private async Task<Words?> WithoutLinesAsync(string left, string right)
    {
        (string, TextSnapshot?)[] sides = [.. ((string[])[left, right]).Select(path => (path, Editors.Find(path) is { HoldsText: true } open ? open.Text.Snapshot : null))];
        (Words first, Words second) = (Words.Verbatim(InFolder(left)), Words.Verbatim(InFolder(right)));
        return await BackgroundWork.Run(async () =>
        {
            string reading = left;
            try
            {
                List<Stream> read = [];
                try
                {
                    foreach ((string path, TextSnapshot? held) in sides)
                    {
                        reading = path;
                        read.Add(held is null ? FileText.OpenRead(path) : new MemoryStream(System.Text.Encoding.UTF8.GetBytes(held.ToString())));
                    }
                    return await StoredRead.CompareAsync(read[0], read[1]) is not { } binary ? null
                        : binary.Same ? VcsWords.BinaryFilesSame(left: first, right: second)
                        : VcsWords.BinaryFilesDiffer(left: first, leftSize: Sizes.Words(binary.Before ?? 0), right: second, rightSize: Sizes.Words(binary.After ?? 0));
                }
                finally
                {
                    read.ForEach(stream => stream.Dispose());
                }
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                return VcsWords.ComparedUnread(reading == left ? first : second, SystemFailures.Of(unread));
            }
        });
    }

    /// <summary>A text a file had before, named by <paramref name="version"/>, beside the file as it is now, where an edit is
    /// the file's own.</summary>
    private Task<IDiffHost> CompareWithTextAsync(string before, string version, string path) =>
        CompareTextAsync(before, version, path, null, async () => await CompareWithTextAsync(before, version, path), null);

    private async Task<IDiffHost> CompareTextAsync(string before, string version, string path, string? other, Func<Task<IDiffHost?>> again, string? leftPlace)
    {
        (OpenDocument? open, IDisposable? lent) = WorkingFile(path);
        using IDisposable? lending = lent;
        TextDocument mine = open?.Text ?? new TextDocument(EditorArea.ReadText(path) ?? string.Empty);
        TextSnapshot text = mine.Snapshot;
        FileDiff diff = await ComparedAsync(before, text);
        return OpenLocalDiff(path, open, mine, diff, version, other: other, again: again, leftPlace: leftPlace);
    }

    /// <summary>A file by its path in the open folder, as the Explorer shows it; one outside it by its whole path.</summary>
    private string InFolder(string path) => PathNames.Shown(path, Folder);
}
