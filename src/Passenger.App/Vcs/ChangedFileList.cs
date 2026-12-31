using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>A list of the files a revision changed as the Git window shows one (a commit's, a branch's beside the working
/// tree): a <see cref="ChangedFileRow"/> each, its folder from the repository's top, or under its folders while Group by
/// Directory is on (the folder's one setting, the Commit window's too, chosen from <see cref="GroupBy"/>, which its owner
/// puts in the bar over the list); Enter, a double click or Show Diff's keys ask for the chosen file's diff, F4 for the file
/// as it is now (none for a file deleted), and its menu offers those, what its owner adds after Show Diff, and Copy Path.</summary>
public sealed class ChangedFileList
{
    private readonly Func<VcsController> vcs;
    private readonly TreeRows<ITreeRow> rows = [];

    /// <summary>The folders the person closed, by their paths, kept closed as the list is filled again.</summary>
    private readonly HashSet<string> closed = new(StringComparer.Ordinal);
    private IReadOnlyList<FileChange> files = [];

    /// <summary>Whether the list was last filled grouped by directory.</summary>
    private bool grouped;

    /// <summary>The two versions of each file its lines are counted between.</summary>
    private Func<FileChange, FileVersions?> versions = _ => null;

    /// <summary>Each file's lines where its owner counts them, in <see cref="versions"/>' place.</summary>
    private Func<FileChange, (bool Known, LinesChanged? Lines)>? countedBy;

    private readonly Func<string, string>? relative;

    /// <summary>The folder's Git whose Group by Directory the list follows while shown.</summary>
    private VcsController? following;

    /// <param name="vcs">The folder's Git, as it stands when the list is filled.</param>
    /// <param name="beside">What the menu offers after Show Diff for the chosen file, its owner's own.</param>
    /// <param name="several">Whether several files are chosen together, for what its owner does with them.</param>
    /// <param name="relative">A file's path as its folder is said and grouped by; null for the repository's.</param>
    public ChangedFileList(Func<VcsController> vcs, Func<FileChange, IEnumerable<Control>>? beside = null, bool several = false, Func<string, string>? relative = null)
    {
        this.vcs = vcs;
        this.relative = relative;
        List = new TreeList { Classes = { StyleClasses.Tree }, ItemsSource = rows, SelectionMode = several ? SelectionMode.Multiple : SelectionMode.Single };
        ReusedRows.Use(List, Row);
        TreeKeys.Attach<ITreeRow>(List, Toggle, row =>
        {
            if (row is ChangedFile file)
            {
                DiffRequested?.Invoke(this, file.Change);
            }
            return row is ChangedFile;
        }, new ListActs
        {
            Files = row => (row as ChangedFile)?.Change.Path,
            Copied = row => (row as ChangedFile)?.Change.Path,
            CopyTitle = SharedWords.CopyPath,
            Source = () =>
            {
                if (Chosen is { Kind: not ChangeKind.Deleted } shown)
                {
                    OpenRequested?.Invoke(this, shown.Path);
                }
            },
            Keys = e =>
            {
                bool diff = AppActions.Presses(AppActions.ShowDiff, e) && Chosen is not null;
                if (diff)
                {
                    DiffRequested?.Invoke(this, Chosen!);
                }
                return diff;
            },
        });
        ListMenus.Attach(List, () => Chosen is not { } change ? [] :
            ChangedFileTree.Menu(change, () => DiffRequested?.Invoke(this, change), () => OpenRequested?.Invoke(this, change.Path), beside?.Invoke(change)));
        GroupBy = new GroupByButton(() => vcs().GroupsByDirectory, action => ActionRequested?.Invoke(this, action));
        List.AttachedToVisualTree += (_, _) => Follow();
        List.DetachedFromVisualTree += (_, _) => Unfollow();
        LinesText.Follow(List, WantLines);
    }

    /// <summary>Has the lines of every file listed counted, the names standing without them until they are.</summary>
    private void WantLines()
    {
        if (countedBy is null && LinesText.AreShown(List))
        {
            vcs().Lines.Want(this, [.. files.Select(versions).OfType<FileVersions>()], ShowLines);
        }
        ShowLines();
    }

    private void ShowLines()
    {
        foreach (ChangedFolder folder in rows.OfType<ChangedFolder>())
        {
            folder.Total(LinesText.AreShown(List) ? LinesOf : _ => (false, null));
        }
        ReusedRows.ShowAgain(List);
    }

    /// <summary>A file's lines, and whether they are known: counted, or none to count.</summary>
    private (bool Known, LinesChanged? Lines) LinesOf(FileChange change) => countedBy is not null ? countedBy(change) :
        versions(change) is not { } of ? (true, null) : vcs().Lines.Of(of) is { } counted ? (true, counted.Lines) : (false, null);

    /// <summary>The list, its rows the folders and files shown, for its owner to lay out.</summary>
    public TreeList List { get; }

    /// <summary>Group By, whose button its owner puts in the bar over the list.</summary>
    public GroupByButton GroupBy { get; }

    /// <summary>The files listed, in the order the owner gave them.</summary>
    public IReadOnlyList<FileChange> Files => files;

    /// <summary>The file chosen, if any.</summary>
    public FileChange? Chosen => (List.SelectedItem as ChangedFile)?.Change;

    /// <summary>The files chosen, in the list's order, where several are; those under a folder chosen among them.</summary>
    public IReadOnlyList<FileChange> ChosenAll => [.. rows.Where(r => List.SelectedItems?.Contains(r) == true)
        .SelectMany(r => r is ChangedFolder folder ? folder.Files : r is ChangedFile file ? [file.Change] : []).Distinct()];

    /// <summary>The chosen file's diff asked for.</summary>
    public event EventHandler<FileChange>? DiffRequested;

    /// <summary>A file asked for as it is now, by its path.</summary>
    public event EventHandler<string>? OpenRequested;

    /// <summary>An IDE action asked for by its id (Group by Directory).</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>Lists these files, the file chosen before kept chosen where it is among them, each file's lines counted
    /// between its two <paramref name="versions"/>, as its diff shows them.</summary>
    public void Show(IReadOnlyList<FileChange> changes, Func<FileChange, FileVersions?> versions)
    {
        files = changes;
        this.versions = versions;
        countedBy = null;
        Follow();
        Fill();
        WantLines();
    }

    /// <summary>Lists these files, each one's lines as their owner counts them, who says when more are (<see cref="CountAgain"/>).</summary>
    public void Show(IReadOnlyList<FileChange> changes, Func<FileChange, (bool Known, LinesChanged? Lines)> lines)
    {
        files = changes;
        countedBy = lines;
        Follow();
        Fill();
        ShowLines();
    }

    /// <summary>Has the lines of the files listed counted again, the same files' contents having changed.</summary>
    public void CountAgain() => WantLines();

    /// <summary>Chooses the rows of files, those not listed passed over.</summary>
    private void Choose(IReadOnlyCollection<FileChange> changes)
    {
        List.SelectedItem = null;
        foreach (ChangedFile row in rows.OfType<ChangedFile>().Where(r => changes.Contains(r.Change)))
        {
            if (List.SelectionMode == SelectionMode.Single)
            {
                List.SelectedItem = row;
                return;
            }
            List.SelectedItems!.Add(row);
        }
    }

    /// <summary>Chooses a file's row, or none.</summary>
    public void Choose(FileChange? change) => List.SelectedItem = change is null ? null : rows.OfType<ChangedFile>().FirstOrDefault(r => r.Change == change);

    /// <summary>The first file as the list shows them, under its folders where they are; null where it shows none.</summary>
    public FileChange? First => rows.OfType<ChangedFile>().FirstOrDefault()?.Change;

    /// <summary>A file's row as the list holds it, for a test to click.</summary>
    public object RowOf(FileChange change) => rows.OfType<ChangedFile>().First(r => r.Change == change);

    /// <summary>Show Diff's keys while the list has the keys and a file is chosen, ahead of what they run elsewhere
    /// (<see cref="AppActions.KeysIn"/>).</summary>
    public bool TakesKey(KeyEventArgs e) => List.IsKeyboardFocusWithin && Chosen is not null && AppActions.Presses(AppActions.ShowDiff, e);

    /// <summary>Follows the folder's Group by Directory while shown, listing the files again as it turns.</summary>
    private void Follow()
    {
        if (TopLevel.GetTopLevel(List) is null || following == vcs())
        {
            return;
        }
        Unfollow();
        following = vcs();
        following.KeptChanged += OnKept;
        if (grouped != following.GroupsByDirectory)
        {
            Fill();
        }
    }

    private void Unfollow()
    {
        if (following is not null)
        {
            following.KeptChanged -= OnKept;
            following = null;
        }
    }

    private void OnKept(object? sender, EventArgs e)
    {
        if (grouped != vcs().GroupsByDirectory)
        {
            Fill();
        }
    }

    /// <summary>Lists the files (<see cref="ChangedFileTree.Rows"/>).</summary>
    private void Fill()
    {
        FileChange[] chosen = [.. ChosenAll];
        grouped = vcs().GroupsByDirectory;
        rows.Show([.. TreeRows<ITreeRow>.Shown(ChangedFileTree.Rows(files, grouped, RelativeOf, closed, LinesOf), ChangedFileTree.ChildrenOf)]);
        Choose(chosen);
    }

    /// <summary>A file's path as its folder is read from it: from the repository's top, unless its owner says from where.</summary>
    private string RelativeOf(string path) => relative?.Invoke(path) ?? vcs().Repository?.Relative(path) ?? path;

    /// <summary>Opens or closes a folder, kept so as the list is filled again.</summary>
    private void Toggle(ITreeRow row)
    {
        if (row is not ChangedFolder folder)
        {
            return;
        }
        ChangedFileTree.Turn(folder, closed);
        rows.Follow(folder, () => TreeRows<ITreeRow>.Shown(folder.Children, ChangedFileTree.ChildrenOf));
        ShowLines();
    }

    private Control Row()
    {
        ChangedFileTreeRow row = new(Toggle);
        return row.Row.Showing<ITreeRow>(item => row.Show(item, grouped, grouped, f => ChangedFileRow.Folder(RelativeOf(f.Path)), vcs().Repository, f => LinesOf(f).Lines));
    }
}
