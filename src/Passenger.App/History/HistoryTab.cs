using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Editors;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App.History;

/// <summary>What the window lends a history: its editors, whose document of a file the diff's right side is (borrowed
/// when the file is not open, so a change put back there is the file's), the revert of files to versions, made under
/// an activity's name, and how its diffs are made.</summary>
public sealed record HistoryHost(EditorArea Editors, Func<IReadOnlyList<(string Path, string? Version)>, Words, Task> Revert, DiffPanes Diffs,
    Action<DiffView, OpenDocument?> Wire)
{
    /// <summary>The folder's Git, whose Group by Directory a folder's changed files follow.</summary>
    public required Func<VcsController> Vcs { get; init; }

    /// <summary>Opens a file as it is now.</summary>
    public required Action<string> Open { get; init; }

    /// <summary>Shows a file as it was, named so, beside the file now, where Settings opens diffs.</summary>
    public required Action<HistoryDifference, Words> ShowDiff { get; init; }

    /// <summary>Asks for an IDE action by its id.</summary>
    public required Action<string> Request { get; init; }
}

/// <summary>One of the Local History window's tabs: what a file or folder went through, newest first, each change set
/// with its name and time and the labels among them, narrowed by content (a file's) or by file name (a folder's). A
/// file's chosen row shows the file before it beside the file now, whose arrows put a change back; a folder's lists its
/// files that are not now what they were then, each shown so as it is chosen. Revert Selected and Later Changes puts back
/// what the chosen row's version was; a folder's Revert Selection, only the files chosen.</summary>
public sealed class HistoryTab : DockPanel
{
    private const double RowHeight = ListRow.Height;

    private readonly LocalHistory store;
    private readonly HistoryHost host;
    private readonly ListBox list;
    private readonly EmptyState placeholder;
    private readonly TextBox filter;
    private readonly ContentControl diffHost = new();
    private readonly EmptyState diffPlaceholder;
    private readonly ChangedFileList? fileList;
    private readonly Button revert;
    private readonly Button? revertSelection;
    private readonly ConcurrentDictionary<(string Hash, FileEncoding? Now, string Path), string> texts = [];

    /// <summary>The lines between two versions counted, by their hashes; null where either is not text.</summary>
    private readonly ConcurrentDictionary<(string? Then, string? Now), LinesChanged?> lines = [];
    private readonly EventHandler onStoreChanged;
    private IReadOnlyList<HistoryEvent> events = [];
    private IReadOnlyDictionary<string, string?> known = new Dictionary<string, string?>();
    private IReadOnlyList<HistoryRow> all = [];
    private IReadOnlyList<HistoryRow> rows = [];
    private IReadOnlyList<HistoryDifference> files = [];
    private (string Path, OpenDocument Document, IDisposable Hold)? borrowed;
    private (long Set, string Path, string? Version)? shownDiff;

    /// <summary>The document beside a version, whose encoding chosen anew has the version read again.</summary>
    private OpenDocument? beside;
    private int loads;

    /// <summary>The newest event of the history read, which the moves since are read from.</summary>
    private HistoryEvent? last;
    private int filtering;
    private int shows;
    private bool closed;
    private bool away;

    /// <summary>The change set asked for before the history listing it was read.</summary>
    private long? sought;

    public HistoryTab(LocalHistory store, HistoryHost host, string path, bool isFolder)
    {
        this.store = store;
        this.host = host;
        Path = path;
        IsFolder = isFolder;
        list = new ListBox
        {
            Classes = { StyleClasses.Tree },
        };
        ReusedRows.Use(list, Row);
        list.SelectionChanged += (_, _) => IdeErrors.Observe(ShowAsync());
        ListMenus.Attach(list, () => Selected is null ? [] :
        [
            ListMenus.Item(HistoryWords.RevertSelectedAndLater, () => IdeErrors.Observe(RevertAsync()), WhyNotRevert),
        ]);
        placeholder = new EmptyState();
        diffPlaceholder = new EmptyState(HistoryWords.SelectActivity);
        diffHost.Content = diffPlaceholder;

        filter = SearchBox.Searching(isFolder ? HistoryWords.SearchByFileName : HistoryWords.SearchByContent);
        TypedText.Hear(filter, () => IdeErrors.Observe(FilterAsync()));
        revert = ToolButtons.Of(IconKeys.Rollback, HistoryWords.RevertSelectedAndLater, () => IdeErrors.Observe(RevertAsync()));
        Border top = ToolBars.Top(ToolBars.Flow(filter, revert));
        ListFilter.Over(filter, list);

        Control right = diffHost;
        if (isFolder)
        {
            fileList = new ChangedFileList(host.Vcs, _ => [ListMenus.Item(HistoryWords.RevertSelection, () => IdeErrors.Observe(RevertSelectionAsync()))], several: true,
                relative: file => PathNames.Shown(file, Path));
            fileList.DiffRequested += (_, change) =>
            {
                if (Selected is { } row && files.FirstOrDefault(f => f.Path == change.Path) is { } file)
                {
                    host.ShowDiff(file, Before(row));
                }
            };
            fileList.OpenRequested += (_, file) => host.Open(file);
            fileList.ActionRequested += (_, action) => host.Request(action);
            LinesText.Follow(fileList.List, () => IdeErrors.Observe(CountLinesAsync()));
            fileList.List.SelectionChanged += (_, _) =>
            {
                Grey();
                IdeErrors.Observe(ShowFileAsync());
            };
            revertSelection = ToolButtons.Of(IconKeys.Rollback, HistoryWords.RevertSelection, () => IdeErrors.Observe(RevertSelectionAsync()));
            Border fileBar = ToolBars.Top(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(Gaps.Tight, 0),
                Children = { revertSelection, fileList.GroupBy.Button },
            });
            Grid split = new() { RowDefinitions = new RowDefinitions("*,1,2*") };
            DockPanel changes = new() { Children = { fileBar, fileList.List } };
            HairlineDivider between = new(GridResizeDirection.Rows) { [Grid.RowProperty] = 1 };
            Grid.SetRow(diffHost, 2);
            split.Children.Add(changes);
            split.Children.Add(between);
            split.Children.Add(diffHost);
            right = split;
        }
        Grey();
        Children.Add(top);
        Children.Add(new PaneSplit(new Panel { Children = { list, placeholder } }, right, "2*,1,5*"));

        onStoreChanged = (_, _) => IdeErrors.Observe(LoadAsync());
        store.Changed += onStoreChanged;
        host.Editors.Closed += OnFileClosed;
        // A diff that left the window (another tab shown, the tool window hidden or moved) let go of its panes: back, it is shown anew.
        DetachedFromVisualTree += (_, _) => away = true;
        AttachedToVisualTree += (_, _) =>
        {
            if (away && !closed)
            {
                away = false;
                shownDiff = null;
                IdeErrors.Observe(ShowAsync());
            }
        };
        IdeErrors.Observe(LoadAsync());
    }

    /// <summary>The file or folder the history is of, as it is named now.</summary>
    public string Path { get; private set; }

    /// <summary>What it is of was renamed or moved, and it with it.</summary>
    public event EventHandler? Renamed;

    /// <summary>A file or folder moved: the history goes on of what it is of, and of the files it lists, where they are now. Its
    /// rows are read again as the store has kept the move.</summary>
    public void Move(string from, string to)
    {
        if (borrowed is { } held)
        {
            borrowed = (PathNames.Moved(held.Path, from, to), held.Document, held.Hold);
        }
        if (files.Any(f => PathNames.Within(f.Path, from)))
        {
            ListFiles(files = [.. files.Select(f => f with { Path = PathNames.Moved(f.Path, from, to) })]);
        }
        Follow(PathNames.Moved(Path, from, to));
    }

    private void Follow(string now)
    {
        if (now != Path)
        {
            Path = now;
            Renamed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A folder's files listed.</summary>
    private void ListFiles(IReadOnlyList<HistoryDifference> listed) => fileList!.Show([.. listed.Select(f => new FileChange(f.Path, f.Kind))], LinesOf);

    public bool IsFolder { get; }

    /// <summary>The rows listed, after the search.</summary>
    public IReadOnlyList<HistoryRow> Rows => rows;

    public HistoryRow? Selected => list.SelectedItem as HistoryRow;

    /// <summary>A folder's files that are not now what they were before the chosen row.</summary>
    public IReadOnlyList<HistoryDifference> Files => files;

    /// <summary>The diff shown, of the file or of the folder's file chosen.</summary>
    public DiffView? Diff => diffHost.Content as DiffView;

    /// <summary>What the list says when it lists nothing.</summary>
    public string Placeholder => placeholder.IsVisible ? placeholder.Text ?? string.Empty : string.Empty;

    public string FilterText
    {
        get => filter.Text ?? string.Empty;
        set => filter.Text = value;
    }

    /// <summary>Chooses a row, as a click on it does.</summary>
    public void Select(HistoryRow row) => list.SelectedItem = rows.FirstOrDefault(r => r.Set == row.Set);

    /// <summary>Chooses the row of a change set, once the history is read and has it.</summary>
    public void SelectSet(long set)
    {
        HistoryRow? row = rows.FirstOrDefault(r => r.Set == set);
        sought = row is null ? set : null;
        list.SelectedItem = row ?? list.SelectedItem;
    }

    /// <summary>Chooses a file of a folder's chosen change set, as a click on it does.</summary>
    public void SelectFile(HistoryDifference file) => fileList!.Choose(fileList.Files.FirstOrDefault(f => f.Path == file.Path));

    /// <summary>A folder's changed files as listed, for a test to act on; null for a file's history.</summary>
    public ChangedFileList? FileList => fileList;

    /// <summary>The differences of the files chosen.</summary>
    private IReadOnlyList<HistoryDifference> ChosenFiles => fileList?.ChosenAll is { Count: > 0 } chosen ? [.. files.Where(f => chosen.Any(c => c.Path == f.Path))] : [];

    /// <summary>The tab closed: it stops following the history, and lets go of the file it borrowed.</summary>
    public void Close()
    {
        closed = true;
        shows++;
        store.Changed -= onStoreChanged;
        host.Editors.Closed -= OnFileClosed;
        diffHost.Content = null;
        Beside(null);
        Forget();
    }

    /// <summary>Reads the history again, keeping the row chosen while it is still there; a new one opens on the newest.</summary>
    public async Task LoadAsync()
    {
        int load = ++loads;
        (IReadOnlyList<HistoryEvent> readEvents, IReadOnlyDictionary<string, string?> readKnown) = store.Snapshot();
        (string path, HistoryEvent? before) = (Path, last);
        (string now, IReadOnlyList<HistoryRow> read) = await BackgroundWork.Run(() =>
        {
            // Moved by another program (Git), which the history found out.
            string moved = HistoryRows.MovedSince(readEvents, before, path);
            moved = moved != path && !File.Exists(path) && !Directory.Exists(path) && (File.Exists(moved) || Directory.Exists(moved)) ? moved : path;
            return (moved, IsFolder ? HistoryRows.OfFolder(readEvents, moved) : HistoryRows.OfFile(readEvents, readKnown, moved));
        });
        if (load != loads || closed)
        {
            return;
        }
        if (Path == path)
        {
            Follow(now);
        }
        last = readEvents.LastOrDefault();
        events = readEvents;
        known = readKnown;
        all = read;
        await FilterAsync();
        // What the chosen row's version is against may have changed (a revert, a file deleted): it is shown again.
        shownDiff = null;
        await ShowAsync();
    }

    /// <summary>Revert Selected and Later Changes: the file, or every file of the folder that differs, back as it was before
    /// the chosen row's change set.</summary>
    public Task RevertAsync()
    {
        if (Selected is not { } row || WhyNotRevert is not null)
        {
            return Task.CompletedTask;
        }
        Words name = RevertName(row);
        return IsFolder ? host.Revert([.. files.Select(f => (f.Path, f.Then))], name) : host.Revert([(Path, row.Version)], name);
    }

    /// <summary>Why Revert Selected and Later Changes has nothing to put back: no change chosen, or a folder's files all
    /// as they were before it; null where it puts files back.</summary>
    public Words? WhyNotRevert => Selected is null ? Refusals.NoRowChosen
        : IsFolder && files.Count == 0 ? Refusals.NothingToPutBack
        : null;

    /// <summary>Why Revert Selection has nothing to put back: none of the chosen change's files chosen; null where it does.</summary>
    public Words? WhyNotRevertSelection => ChosenFiles.Count == 0 ? Refusals.NoRowChosen : null;

    /// <summary>The revert buttons greyed, their tips saying why, while they would put nothing back.</summary>
    private void Grey()
    {
        ToolButtons.Grey(revert, WhyNotRevert);
        if (revertSelection is not null)
        {
            ToolButtons.Grey(revertSelection, WhyNotRevertSelection);
        }
    }

    /// <summary>What Revert Selected and Later Changes names its activity: the row's label or time.</summary>
    public static Words RevertName(HistoryRow row) =>
        row.Name is not null ? HistoryWords.RevertToNamed(row.Title, Moments.Words(row.Time, MomentParts.Recent)) : HistoryWords.RevertTo(Moments.Words(row.Time, MomentParts.Recent));

    /// <summary>Revert Selection: only the folder's files chosen, back as they were before the chosen row.</summary>
    public Task RevertSelectionAsync()
    {
        if (Selected is not { } row || ChosenFiles is not { Count: > 0 } chosen)
        {
            return Task.CompletedTask;
        }
        Words when = Moments.Words(row.Time, MomentParts.Recent);
        Words name = row.Name is not null ? HistoryWords.RevertNamed(row.Title, when) : HistoryWords.RevertAt(when);
        return host.Revert([.. chosen.Select(f => (f.Path, f.Then))], name);
    }

    /// <summary>Lists the rows the search keeps: a file's whose version holds the text, a folder's that touched a file
    /// whose name has it; the row chosen stays chosen while listed.</summary>
    private async Task FilterAsync()
    {
        int filter = ++filtering;
        string text = FilterText.Trim();
        FileEncoding? now = host.Editors.EncodingOf(Path);
        string path = Path;
        IReadOnlyList<HistoryRow> from = all;
        IReadOnlyList<HistoryRow> kept = text.Length == 0 ? from
            : IsFolder ? [.. from.Where(r => r.Files.Any(f => TypedWords.Of(text).Fit(System.IO.Path.GetFileName(f))))]
            : await BackgroundWork.Run(() => (IReadOnlyList<HistoryRow>)[.. from.Where(r => r.Version is { } version && TextOf(version, now, path).Contains(text, StringComparison.OrdinalIgnoreCase))]);
        if (filter != filtering || closed)
        {
            return;
        }
        long? chosen = sought ?? Selected?.Set;
        rows = kept;
        list.ItemsSource = rows;
        string name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(Path));
        placeholder.Say(text.Length > 0 ? HistoryWords.NoMatchingActivity(Words.Verbatim(name)) : HistoryWords.NoActivity(Words.Verbatim(name)));
        placeholder.IsVisible = rows.Count == 0;
        HistoryRow? again = chosen is { } set ? rows.FirstOrDefault(r => r.Set == set) : null;
        sought = again?.Set == sought ? null : sought;
        list.SelectedItem = again ?? (rows.Count > 0 ? rows[0] : null);
    }

    /// <summary>What the chosen row shows: a file's version beside the file now, or the folder's files that differ since.</summary>
    private async Task ShowAsync()
    {
        if (closed)
        {
            return;
        }
        if (Selected is not { } row)
        {
            files = [];
            fileList?.Show([], _ => (true, null));
            Grey();
            ShowNothing(HistoryWords.SelectActivity);
            return;
        }
        if (!IsFolder)
        {
            Grey();
            await ShowDiffAsync(row.Set, Path, row.Version, Before(row));
            return;
        }
        int show = ++shows;
        IReadOnlyList<HistoryEvent> readEvents = events;
        IReadOnlyDictionary<string, string?> readKnown = known;
        IReadOnlyList<HistoryDifference> found = await BackgroundWork.Run(() => HistoryRows.Since(readEvents, readKnown, row.Set, Path));
        if (show != shows || closed)
        {
            return;
        }
        files = found;
        ListFiles(files);
        Grey();
        if (files.Count == 0)
        {
            ShowNothing(HistoryWords.NoChanges);
            return;
        }
        IdeErrors.Observe(CountLinesAsync());
        if (fileList!.Chosen is null)
        {
            fileList.Choose(fileList.First);
        }
        await ShowFileAsync();
    }

    private async Task ShowFileAsync()
    {
        if (Selected is { } row && ChosenFiles is [{ } file, ..])
        {
            await ShowDiffAsync(row.Set, file.Path, file.Then, Before(row));
        }
    }

    /// <summary>A row's version, as the diff's left side names it.</summary>
    private static Words Before(HistoryRow row) => row.IsLabel || row.IsUnsaved
        ? HistoryWords.LabelVersion(row.Title, Moments.Words(row.Time, MomentParts.Recent))
        : HistoryWords.VersionBefore(row.Title, Moments.Words(row.Time, MomentParts.Recent));

    /// <summary>A version of a file beside the file now: its document, borrowed when it is not open, so an arrow puts a
    /// change back in it; read-only and empty where the file is gone.</summary>
    private async Task ShowDiffAsync(long set, string path, string? version, Words title)
    {
        if (shownDiff == (set, path, version) && Diff is not null)
        {
            return;
        }
        int show = ++shows;
        FileEncoding? now = host.Editors.EncodingOf(path);
        string before = version is null ? string.Empty : await BackgroundWork.Run(() => TextOf(version, now, path));
        if (show != shows || closed)
        {
            return;
        }
        bool open = borrowed is { } shown && PathNames.Same(shown.Path, path) || host.Editors.Find(path) is not null;
        ShareFound? found = null;
        if (!open && ShareFiles.Is(path))
        {
            // Its host may be away, for as long as the system tries it.
            diffPlaceholder.Say(EditorWords.WaitingForShare(ShareFiles.ShareOf(path)));
            diffHost.Content = diffPlaceholder;
            found = await BackgroundWork.UnheldThread(() => ShareFiles.Find(path));
            if (show != shows || closed)
            {
                return;
            }
        }
        (OpenDocument Document, IDisposable Hold)? lent = borrowed is { } held && PathNames.Same(held.Path, path) ? null
            : found is not null ? host.Editors.Borrow(path, found)
            : File.Exists(path) || host.Editors.Documents.Any(d => PathNames.Same(d.Path, path)) ? host.Editors.Borrow(path) : null;
        OpenDocument? document = lent?.Document ?? (borrowed is { } still && PathNames.Same(still.Path, path) ? still.Document : null);
        TextDocument mine = document?.Text ?? new TextDocument(string.Empty);
        TextSnapshot text = mine.Snapshot;
        FileDiff diff = await BackgroundWork.Run(() => FileDiff.Compare(before, text));
        // Out of the window, a diff is made as it comes back.
        if (show != shows || closed || away || document is not null && !host.Editors.Documents.Contains(document))
        {
            lent?.Hold.Dispose();
            return;
        }
        Words right = document is not null ? HistoryWords.Current : found is { Answer: ShareAnswer.Unreached } ? EditorWords.ShareAway(ShareFiles.ShareOf(path)) : HistoryWords.FileGone;
        DiffView view = host.Diffs.ForFile(System.IO.Path.GetFileName(path), diff, mine, document, (version is null ? HistoryWords.FileGone : title, right), path, path,
            (null, document is null ? null : LinePlaces.OfFile(path, host.Editors.Root())), version is null ? MergeSide.Left : document is null ? MergeSide.Right : null);
        host.Wire(view, document);
        diffHost.Content = view;
        shownDiff = (set, path, version);
        Beside(document);
        if (lent is { } taken)
        {
            Forget();
            borrowed = (path, taken.Document, taken.Hold);
        }
        else if (document is null)
        {
            Forget();
        }
    }

    private void Beside(OpenDocument? document)
    {
        beside?.PropertyChanged -= EncodingChosen;
        beside = document;
        beside?.PropertyChanged += EncodingChosen;
    }

    /// <summary>The file reloaded or converted in another encoding: its versions are searched and shown as it reads now.</summary>
    private void EncodingChosen(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OpenDocument.EncodingName) && !closed)
        {
            shownDiff = null;
            IdeErrors.Observe(AgainAsync());
        }

        async Task AgainAsync()
        {
            await FilterAsync();
            await ShowAsync();
        }
    }

    private void ShowNothing(Words why)
    {
        shows++;
        Beside(null);
        shownDiff = null;
        diffPlaceholder.Say(why);
        diffHost.Content = diffPlaceholder;
        Forget();
    }

    /// <summary>Lets go of the file the diff borrowed, which closes unless a tab has it, once it is borrowed no more: its
    /// close is then no file shown going (<see cref="OnFileClosed"/>).</summary>
    private void Forget()
    {
        IDisposable? hold = borrowed?.Hold;
        borrowed = null;
        hold?.Dispose();
    }

    /// <summary>The file the diff shows closed for good (deleted, the folder left): the diff goes with it.</summary>
    private void OnFileClosed(object? sender, OpenDocument document)
    {
        if (borrowed is { } held && held.Document == document)
        {
            borrowed = null;
            shownDiff = null;
            diffHost.Content = diffPlaceholder;
            diffPlaceholder.Say(HistoryWords.FileGone);
        }
    }

    /// <summary>A version's text, read once for the encoding its file has now.</summary>
    private string TextOf(string hash, FileEncoding? now, string path) =>
        texts.GetOrAdd((hash, now, path), of => store.Content(of.Hash) is { } bytes ? FileVersion.Kept(bytes, of.Now, of.Path).Text ?? string.Empty : string.Empty);

    /// <summary>A save's or label's row: its title (a label's strong, after its tag, the IDE's own muted beside the
    /// person's), and when it was at the right.</summary>
    private Control Row()
    {
        DockPanel line = new() { Height = RowHeight, LastChildFill = true };
        TextBlock time = MutedText.Of(string.Empty);
        time[DockProperty] = Dock.Right;
        time.Margin = new Thickness(Gaps.Normal, 0, Gaps.Tight, 0);
        RowIcon tag = new() { Margin = new Thickness(0, 0, Gaps.Small, 0), [DockProperty] = Dock.Left };
        TextBlock title = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        line.Children.Add(time);
        line.Children.Add(tag);
        line.Children.Add(title);
        return line.Showing<HistoryRow>(row =>
        {
            ShownWords.Set(time, TextBlock.TextProperty, Moments.Words(row.Time, MomentParts.Recent));
            tag.IsVisible = row.IsLabel;
            tag.DataKey = row.IsLabel ? IconKeys.Label : null;
            tag.ForegroundKey = row.IsLabel && row.System ? TokenKeys.TextMuted : null;
            ShownWords.Set(title, TextBlock.TextProperty, row.Title);
            title.Classes.Set(StyleClasses.Strong, row.IsLabel);
        });
    }

    /// <summary>A changed file's lines, and whether they are counted yet.</summary>
    private (bool Known, LinesChanged? Lines) LinesOf(FileChange change) =>
        files.FirstOrDefault(f => f.Path == change.Path) is { } file && lines.TryGetValue((file.Then, file.Now), out LinesChanged? counted) ? (true, counted) : (false, null);

    /// <summary>Counts the lines of the files listed between what each held then and now, both as Local History kept them,
    /// each pair of versions once; the rows show theirs once all are.</summary>
    private async Task CountLinesAsync()
    {
        IReadOnlyList<HistoryDifference> listed = files;
        if (listed.Count == 0 || !LinesText.AreShown(this))
        {
            return;
        }
        Dictionary<string, FileEncoding?> read = listed.DistinctBy(f => f.Path).ToDictionary(f => f.Path, f => host.Editors.EncodingOf(f.Path));
        await BackgroundWork.Run(() =>
        {
            foreach (HistoryDifference file in listed)
            {
                if (closed)
                {
                    return;
                }
                lines.GetOrAdd((file.Then, file.Now), of => Text(of.Then, file.Path) is { } then && Text(of.Now, file.Path) is { } now ? LinesChanged.Between(then, now) : null);
            }
        });
        if (listed == files && !closed)
        {
            fileList!.CountAgain();
        }

        // Read past the texts a shown diff keeps, so a folder of thousands holds none of them.
        string? Text(string? hash, string path) => hash is null ? string.Empty : store.Content(hash) is { } bytes ? FileVersion.Kept(bytes, read[path], path).Text : null;
    }
}
