using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App.Docking;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App.Explorer;

/// <summary>Files and folders dragged onto a row: moved into the folder it stands for, or copied with the platform's
/// copy key held (Option on the Mac, Ctrl elsewhere); parts of the solution (<see cref="ExplorerNode.Place"/>), into a solution
/// folder or to its top.</summary>
public sealed record ExplorerDrop(IReadOnlyList<ExplorerNode> Items, ExplorerNode Target, bool Copy);

/// <summary>The Explorer's views: the solution's projects (or the project opened alone), or the folder as it is on disk.</summary>
public enum ExplorerViewKind
{
    Solution,
    Files,
}

public partial class ExplorerView : UserControl
{
    /// <summary>The room round the Explorer's own header: its title in from the pane's edge, its widget clear of it.</summary>
    public static readonly Thickness HeaderMargin = new(Gaps.Wide, Gaps.Small, Gaps.Normal, Gaps.Hair);

    private readonly DropOverlay drop = new();
    private readonly DragGesture<IReadOnlyList<ExplorerNode>> drag;
    private bool copyHeld;

    /// <summary>A plain left press on a file's row while one click opens files, which opens it once let go there.</summary>
    private (ExplorerNode Row, Point At)? clicked;

    /// <summary>How long typing in the filter pauses before the rows follow it.</summary>
    private static readonly TimeSpan FilterPause = TimeSpan.FromMilliseconds(150);

    private readonly TextBox filter = SearchBox.Finding(ExplorerWords.FilterFiles);
    private readonly Border filterBar;
    private readonly Debounce filtering;

    /// <summary>Under the rows, how many more files a filter matched than the tree shows.</summary>
    private readonly EmptyState more = new() { IsVisible = false };

    /// <summary>Filters asked for, numbering each: only the newest one's answer lands.</summary>
    private int asked;

    /// <summary>The filter whose answer landed last, by its number.</summary>
    private int answered;

    /// <summary>The newest answer landed, its files by full path, which the rows are narrowed to again as they are made
    /// anew; null while the filter is empty.</summary>
    private ExplorerFilter.Matches? matched;

    /// <summary>What Down or Enter pressed in the filter before its answer landed does once it has.</summary>
    private Action? onLanded;

    public ExplorerView()
    {
        InitializeComponent();
        ShownWords.Set(ViewSwitch, ToolTip.TipProperty, ActionTitles.SwitchExplorerView);
        ShownWords.Set(ViewName, TextBlock.TextProperty, ExplorerWords.SolutionView);
        ShownWords.Set(OwnTitle, TextBlock.TextProperty, ToolWindowTitles.Explorer);
        Hint.Say(ExplorerWords.NothingOpen);
        filterBar = ToolWindows.ToolBars.Filter(filter);
        filterBar.IsVisible = false;
        Body.Children.Add(filterBar);
        more.Margin = new Thickness(Gaps.Group, Gaps.Small);
        Grid.SetRow(more, 2);
        Body.Children.Add(more);
        filtering = new Debounce(FilterPause, MatchAsync);
        TypedText.Hear(filter, Filtered);
        Rows.ItemsSource = Tree.Rows;
        ToolWindows.ListFilter.Over(filter, Rows, () => Tree.Rows.FirstOrDefault(r => r.IsFile), WhenLanded);
        ReusedRows.Use(Rows, Row);
        // Every key the keymap gives an action (Rename, Delete, the clipboard's) is the window's, run on the chosen row.
        TreeKeys.Attach<ExplorerNode>(Rows, Tree.Toggle, Open);
        Surface.Children.Add(drop);
        drag = new DragGesture<IReadOnlyList<ExplorerNode>>(Surface, drop, DropZoneAt, (items, at) =>
        {
            if (OutsideAt(at) is { } outside)
            {
                DroppedOutside?.Invoke(this, (items, outside));
            }
            else if (TargetAt(items, at) is { } target)
            {
                Dropped?.Invoke(this, new ExplorerDrop(items, target, copyHeld));
            }
        });
        // Seen before a row takes the press for its selection, which the drag leaves as it is.
        Rows.AddHandler(PointerPressedEvent, OnRowsPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        Rows.AddHandler(PointerMovedEvent, OnRowsMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        Rows.AddHandler(PointerReleasedEvent, OnRowsReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        ToolWindows.ListMenus.Own(Rows);
        Rows.ContextRequested += (_, e) =>
        {
            if (Rows.SelectedItem is ExplorerNode node && MenuFor?.Invoke(node) is { Count: > 0 } items)
            {
                ContextMenu menu = new();
                foreach (Control item in items)
                {
                    menu.Items.Add(item);
                }
                OpenMenu?.Close();
                OpenMenu = menu;
                menu.Closed += (_, _) => OpenMenu = OpenMenu == menu ? null : OpenMenu;
                if (!e.TryGetPosition(Rows, out Avalonia.Point _) && Rows.ContainerFromItem(node) is { } row)
                {
                    ToolWindows.ListMenus.PlaceForKeys(menu, row);
                }
                menu.Open(Rows);
                e.Handled = true;
            }
        };
    }

    /// <summary>The row's right-click menu while it is open.</summary>
    public ContextMenu? OpenMenu { get; private set; }

    /// <summary>A file chosen with a double-click or Enter, or a project's file where <see cref="OpensProjectFiles"/>.</summary>
    public event EventHandler<string>? FileOpened;

    /// <summary>Whether a double-click or Enter on a project's row opens its project file, its arrow left to expand it;
    /// otherwise either expands or collapses the row.</summary>
    public bool OpensProjectFiles { get; set; } = true;

    /// <summary>A source generator's document chosen with a double-click or Enter, or clicked once while <see
    /// cref="OpensOnClick"/>, by the URI the C# language server names it by.</summary>
    public event EventHandler<string>? GeneratedOpened;

    /// <summary>The offer to trust the folder clicked, or opened by a key.</summary>
    public event EventHandler? TrustAsked;

    /// <summary>Opens a row that opens: a file on disk, a document a source generator makes, a project's file where
    /// <see cref="OpensProjectFiles"/>, or the offer to trust the folder; false for any other.</summary>
    private bool Open(ExplorerNode node)
    {
        if (OpensProjectFiles && node is { Kind: NodeKind.Project, Path: { } project } && File.Exists(project))
        {
            FileOpened?.Invoke(this, project);
            return true;
        }
        if (node is { Kind: NodeKind.GeneratedFile, Referenced: { } made })
        {
            GeneratedOpened?.Invoke(this, made);
            return true;
        }
        if (node.Kind == NodeKind.TrustOffer)
        {
            TrustAsked?.Invoke(this, EventArgs.Empty);
            return true;
        }
        if (!node.IsFile || node.Path is not { } path)
        {
            return false;
        }
        FileOpened?.Invoke(this, path);
        return true;
    }

    /// <summary>A file clicked once while <see cref="OpensOnClick"/>: to be shown, the keys left on its row.</summary>
    public event EventHandler<string>? FileClicked;

    /// <summary>Open Files with Single Click: a plain click on a file's row opens it, as a double-click does.</summary>
    public bool OpensOnClick { get; set; }

    /// <summary>A row's right-click menu, which the window makes of its actions run on that row; none for a row with
    /// nothing to do.</summary>
    public Func<ExplorerNode, IReadOnlyList<Control>?>? MenuFor { get; set; }

    /// <summary>Files and folders dragged onto a folder, a project or a file's folder.</summary>
    public event EventHandler<ExplorerDrop>? Dropped;

    /// <summary>The row chosen, if any.</summary>
    public ExplorerNode? Selected => Rows.SelectedItem as ExplorerNode;

    /// <summary>Every row chosen: several with Shift or Cmd (Ctrl).</summary>
    public IReadOnlyList<ExplorerNode> SelectedNodes => [.. Rows.SelectedItems?.OfType<ExplorerNode>() ?? []];

    /// <summary>Chooses rows, as clicks with Cmd (Ctrl) held would.</summary>
    public void Choose(params ExplorerNode[] nodes)
    {
        Rows.SelectedItems?.Clear();
        foreach (ExplorerNode node in nodes)
        {
            Rows.SelectedItems?.Add(node);
        }
    }

    /// <summary>Reads the folder again in the view asked for, keeping the folders that were open open and the chosen row
    /// chosen, and the filter as it was; a tree under another top than before (a solution come or gone) opens as that top
    /// was left, else as a first look.</summary>
    public void Refresh()
    {
        // The rows open are those open before the filter, which it opens again over them.
        Tree.Unfilter();
        string? top = Tree.Root is { } before ? ExplorerTree.KeyOf(before) : null;
        List<string> open = Tree.OpenKeys();
        string? chosen = Selected is { } selected ? ExplorerTree.KeyOf(selected) : null;
        Show(viewAsked == ExplorerViewKind.Solution);
        if (Tree.Root is { } root && ExplorerTree.KeyOf(root) == top)
        {
            Tree.OpenAgain(new HashSet<string>(open, StringComparer.Ordinal));
        }
        else
        {
            if (top is not null)
            {
                left[top] = open;
            }
            OpenAsLeft();
        }
        if (chosen is not null && Tree.Rows.FirstOrDefault(r => ExplorerTree.KeyOf(r) == chosen) is { } again)
        {
            Rows.SelectedItem = again;
        }
        Narrow();
        if (revealing is { } waiting)
        {
            Reveal(waiting);
        }
    }

    /// <summary>Opens the solution folders down to one (by its path in the solution) and chooses it, or what it holds at a
    /// path, opening it for that, or when asked to.</summary>
    public void RevealSolutionFolder(string path, bool open = false, string? child = null)
    {
        if (Tree.RevealSolutionFolder(path) is not { } node)
        {
            return;
        }
        if (open || child is not null)
        {
            Tree.Expand(node);
        }
        ExplorerNode chosen = child is not null && node.Children?.FirstOrDefault(c => c.Path == child) is { } row ? row : node;
        Rows.SelectedItem = chosen;
        Rows.ScrollIntoView(chosen);
    }

    /// <summary>Shows what was just put in the solution, in its solution folder (by its path in the solution) or at the
    /// solution's top, each opened as a first look at the solution opens it (<see cref="ExplorerTree.OpenAsFirstLook"/>), so a
    /// project stands as its siblings did at theirs, and the last chosen.</summary>
    public void RevealAdded(string? into, IReadOnlyList<string> added)
    {
        foreach (string path in added)
        {
            if (into is null)
            {
                Reveal(path);
            }
            else
            {
                RevealSolutionFolder(into, child: path);
            }
            if (Selected is { } chosen && chosen.Path == path)
            {
                Tree.OpenAsFirstLook(chosen);
            }
        }
    }

    /// <summary>Shows what just moved in the solution where it is now, in a solution folder (by its path in the solution) or at the
    /// solution's top, the last chosen.</summary>
    public void RevealMoved(string? into, IReadOnlyList<SolutionPlace> moved)
    {
        foreach (SolutionPlace place in moved)
        {
            if (place.Kind == SolutionPlaceKind.Folder)
            {
                RevealSolutionFolder($"{into ?? "/"}{Path.GetFileName(place.Path.TrimEnd('/'))}/");
            }
            else if (into is null)
            {
                Reveal(place.Path);
            }
            else
            {
                RevealSolutionFolder(into, child: place.Path);
            }
        }
    }

    public ExplorerTree Tree { get; } = new();

    private string? folder;
    private SolutionModel? solution;

    /// <summary>The folder's projects, by which the File System view knows the folders the SDK reads.</summary>
    private IReadOnlyList<ProjectModel> projects = [];

    /// <summary>The file-based programs beside the solution, which the Solution view lists after its own.</summary>
    private IReadOnlyList<ProjectModel> programs = [];

    /// <summary>The folder's Godot projects with no C# project in them, those of GDScript alone among which the Solution view
    /// lists after the programs.</summary>
    private IReadOnlyList<string> games = [];

    /// <summary>The project opened alone, which the Solution view shows at its top.</summary>
    private ProjectModel? project;

    /// <summary>The view asked for, which a read finding no solution shows the folder's files in place of, until a read
    /// finds one again.</summary>
    private ExplorerViewKind viewAsked = ExplorerViewKind.Solution;

    /// <summary>The rows open under each top the Explorer showed in the folder, by its key and theirs
    /// (<see cref="ExplorerTree.KeyOf"/>): what the folder kept as it opened, and each top as it was last left.</summary>
    private Dictionary<string, List<string>> left = new(StringComparer.Ordinal);

    /// <summary>The rows open under each top the Explorer showed in the folder (its solution, a project opened alone, its
    /// files), the one shown now as it stands, which the window keeps with the folder and gives back as it opens it again.</summary>
    public Dictionary<string, List<string>> OpenRows()
    {
        Leave();
        return new(left, StringComparer.Ordinal);
    }

    /// <summary>Takes the rows open under the top shown as it is left, for that top to open on as it shows again.</summary>
    private void Leave()
    {
        if (Tree.Root is { } root)
        {
            left[ExplorerTree.KeyOf(root)] = Tree.OpenKeys();
        }
    }

    /// <summary>The tree just shown opened as its top was left, else as a first look at it opens.</summary>
    private void OpenAsLeft()
    {
        if (Tree.Root is not { } root)
        {
            return;
        }
        if (left.TryGetValue(ExplorerTree.KeyOf(root), out List<string>? open))
        {
            Tree.OpenAgain(new HashSet<string>(open, StringComparer.Ordinal));
        }
        else
        {
            Tree.OpenFirstLook();
        }
    }

    /// <summary>Shows a workspace in the view asked for: its folder's files, or the Solution view where it has a solution
    /// (or was opened as a project), else its files; open as the folder <paramref name="kept"/> its rows (<see
    /// cref="OpenRows"/>), else as the folder open was left.</summary>
    public void Load(WorkspaceModel workspace, ExplorerViewKind view, IReadOnlyDictionary<string, List<string>>? kept = null)
    {
        if (kept is null)
        {
            Leave();
        }
        else
        {
            left = new(kept, StringComparer.Ordinal);
        }
        folder = workspace.Folder;
        viewAsked = view;
        Take(workspace);
        Show(solutionView: view == ExplorerViewKind.Solution);
        OpenAsLeft();
        Rows.IsVisible = true;
        filterBar.IsVisible = true;
        ShowHint();
        Refilter();
    }

    /// <summary>Shows nothing, its hint in its place, as it did before a folder opened: the solution was closed.</summary>
    public void Unload()
    {
        folder = null;
        solution = null;
        programs = [];
        projects = [];
        project = null;
        left = new(StringComparer.Ordinal);
        ViewSwitch.IsVisible = false;
        Tree.Clear();
        Rows.IsVisible = false;
        filterBar.IsVisible = false;
        answered = ++asked;
        matched = null;
        more.IsVisible = false;
        ShowHint();
    }

    /// <summary>Reads again only the folders that changed on disk, the rows open and chosen kept.</summary>
    public void RefreshFolders(IEnumerable<string> folders)
    {
        Tree.RefreshFolders(folders);
        Narrow();
    }

    /// <summary>A project unloaded or loaded again: its row made anew, chosen again if it was, and every other row as it
    /// was.</summary>
    public void ShowProjectAgain(string project)
    {
        bool chosen = Selected is { Kind: NodeKind.Project, Path: { } path } && path == project;
        if (!Tree.ShowProjectsAgain([project]))
        {
            Refresh();
            Refilter();
            return;
        }
        Narrow();
        Refilter();
        if (chosen && Tree.Rows.FirstOrDefault(r => r.Kind == NodeKind.Project && r.Path == project) is { } again)
        {
            Rows.SelectedItem = again;
        }
    }

    /// <summary>The folder's solution read again (a project added or changed on disk), the rows open kept.</summary>
    public void Reload(WorkspaceModel workspace)
    {
        Take(workspace);
        Refresh();
        Refilter();
    }

    /// <summary>The folder's Node packages as last read, which their folders' rows name.</summary>
    public void ShowPackages(IReadOnlyList<Passenger.Workspace.NodePackage> packages) => Tree.ShowPackages(packages);

    /// <summary>The Git submodules the folder's repository declares, whose folders' rows say so.</summary>
    public void ShowSubmodules(IReadOnlyList<string> submodules) => Tree.ShowSubmodules(submodules);

    /// <summary>Projects MSBuild evaluated again, or Docker Compose projects whose text was written: their rows show them
    /// anew, every other row as it was (open, chosen, focused), and a file waiting to be chosen is chosen once it shows.</summary>
    public void UpdateProjects(WorkspaceModel workspace, IEnumerable<ProjectModel> updated)
    {
        // A row made again takes the keys with it: they stay the Explorer's, on the row chosen, for the next Paste.
        bool keys = Rows.IsKeyboardFocusWithin;
        Take(workspace);
        Tree.UpdateProjects(updated);
        Narrow();
        // What the projects hold beside the folder's files is matched anew, as they hold it now.
        Refilter();
        if (revealing is { } waiting)
        {
            Reveal(waiting);
        }
        if (keys && !Rows.IsKeyboardFocusWithin)
        {
            FocusRows();
        }
    }

    private void Take(WorkspaceModel workspace)
    {
        solution = workspace.Solution;
        programs = [.. workspace.Programs];
        games = workspace.GodotGames;
        projects = workspace.Projects;
        project = workspace.ProjectFile is null ? null : workspace.Projects.FirstOrDefault();
        ViewSwitch.IsVisible = HasSolutionView;
    }

    private void Show(bool solutionView)
    {
        if (solutionView && solution is not null)
        {
            Tree.LoadSolution(solution, programs, games);
            ShownWords.Set(ViewName, TextBlock.TextProperty, ExplorerWords.SolutionView);
        }
        else if (solutionView && project is not null)
        {
            Tree.LoadProject(project);
            ShownWords.Set(ViewName, TextBlock.TextProperty, ExplorerWords.SolutionView);
        }
        else if (folder is not null)
        {
            Tree.LoadFileSystem(folder, projects);
            ShownWords.Set(ViewName, TextBlock.TextProperty, ExplorerWords.FilesView);
        }
    }

    /// <summary>Its view switch, for a tool window's header to carry, and its own title row gone: in a tool window the
    /// header names it.</summary>
    public Control TakeHeaderTools()
    {
        OwnHeader.Children.Remove(ViewSwitch);
        OwnHeader.IsVisible = false;
        return ViewSwitch;
    }

    /// <summary>The view switch in its header, which the window binds to Switch Explorer View.</summary>
    public Button ViewSwitchButton => ViewSwitch;

    /// <summary>Whether a solution or project is open, so it has a Solution view to switch to.</summary>
    public bool HasSolutionView => solution is not null || project is not null;

    /// <summary>The view it shows; the Files view with nothing open.</summary>
    public ExplorerViewKind ViewShown => Tree.IsSolutionView ? ExplorerViewKind.Solution : ExplorerViewKind.Files;

    /// <summary>Shows a view, its rows made anew and narrowed to the filter's files, the keys kept on the rows if they had
    /// them; nothing while it shows already, or with no Solution view to switch to, the view asked for kept even
    /// then.</summary>
    public void ShowView(ExplorerViewKind view)
    {
        viewAsked = view;
        if (folder is null || !HasSolutionView || view == ViewShown)
        {
            return;
        }
        bool keys = Rows.IsKeyboardFocusWithin;
        Leave();
        Show(solutionView: view == ExplorerViewKind.Solution);
        OpenAsLeft();
        Narrow();
        // The Solution view's filter takes what the projects hold beside the folder's files, the Files view's not.
        Refilter();
        if (keys && !Rows.IsKeyboardFocusWithin)
        {
            FocusRows();
        }
    }

    /// <summary>"Show files with the same names as nested": the Solution view nests by name as well as by
    /// DependentUpon; the rows are made again as it changes, those open kept open.</summary>
    public bool NestFiles
    {
        get => Tree.NestFiles;
        set
        {
            if (Tree.NestFiles == value)
            {
                return;
            }
            Tree.NestFiles = value;
            if (Tree.Root is not null)
            {
                Refresh();
            }
        }
    }

    /// <summary>File Nesting... chosen in the Explorer's options: the window asks how files nest.</summary>
    public event EventHandler? NestingAsked;

    /// <summary>Its view's items among its header's options: Appearance, with File Nesting... while the Solution view
    /// shows.</summary>
    public IReadOnlyList<Control> Options()
    {
        if (!Tree.IsSolutionView)
        {
            return [];
        }
        return [ToolWindows.ListMenus.Sub(MenuTitles.Appearance, ToolWindows.ListMenus.Item(ExplorerWords.FileNesting, () => NestingAsked?.Invoke(this, EventArgs.Empty)))];
    }

    /// <summary>Gives the tree the keys on its chosen row (the first when none is): the view itself cannot take the
    /// focus, only a row.</summary>
    public void FocusRows()
    {
        if (!Rows.IsVisible || Tree.Rows.Count == 0)
        {
            return;
        }
        ListKeys.Hold(Rows, chooseFirst: true);
    }

    /// <summary>The folder's indexed files by their paths from its root, as the window's index has them now, and its projects
    /// loaded, which the filter reads off the window's thread: the index leaves out build output and what the walks pass
    /// over, and the Solution view shows beside it what the projects hold there and elsewhere.</summary>
    public Func<(string Root, IReadOnlyList<string> Files, IReadOnlyList<ProjectModel> Projects)?>? IndexedFiles { get; set; }

    /// <summary>The filter's text: the rows narrowed to the files whose names hold it, with their folders.</summary>
    public string FilterText
    {
        get => filter.Text ?? string.Empty;
        set => filter.Text = value;
    }

    /// <summary>What the line under the rows says of the files the filter matched beyond those the tree shows; null while
    /// it shows them all.</summary>
    public string? MoreMatched => more.IsVisible ? more.Text : null;

    /// <summary>The filter matched again among the folder's files as they now are (walked, or files came and went), while
    /// it has text.</summary>
    public void Refilter()
    {
        if (!string.IsNullOrWhiteSpace(filter.Text))
        {
            IdeErrors.Observe(MatchAsync());
        }
    }

    /// <summary>The files the filter's text names found off the window's thread, then the rows narrowed to them, unless a
    /// newer filter was asked for meanwhile; its text gone, every row again as it was open before, the row chosen meanwhile
    /// shown where it is.</summary>
    private async Task MatchAsync()
    {
        int ask = ++asked;
        string text = FilterText.Trim();
        if (text.Length == 0)
        {
            answered = ask;
            matched = null;
            onLanded = null;
            Unnarrow();
            return;
        }
        ExplorerFilter.Matches found = new([], 0);
        if (IndexedFiles?.Invoke() is ({ } root, { } files, { } loaded))
        {
            IReadOnlyList<ProjectModel> holding = Tree.IsSolutionView ? loaded : [];
            found = await BackgroundWork.Run(() =>
            {
                ExplorerFilter.Matches named = ExplorerFilter.Of(files, text, beside: FolderWalk.HeldBeside(holding, root));
                // The index's by their paths from the folder, made canonical; the projects' as they hold them, as their rows do.
                return named with { Files = [.. named.Files.Select(f => Path.IsPathRooted(f) ? f : PathNames.Canonical(Path.Combine(root, f)))] };
            });
        }
        if (ask != asked)
        {
            return;
        }
        answered = ask;
        matched = found;
        Narrow();
        if (onLanded is { } then)
        {
            onLanded = null;
            then();
        }
    }

    /// <summary>The rows narrowed to the files of the answer landed, as the tree now is; nothing while none has.</summary>
    private void Narrow()
    {
        if (matched is not { } found)
        {
            return;
        }
        Tree.Filter(found.Files);
        more.Say(ExplorerWords.MoreMatch(found.More));
        more.IsVisible = found.More > 0;
        ShowHint();
    }

    /// <summary>Every row again, as it was open before the filter, the row chosen meanwhile kept in sight.</summary>
    private void Unnarrow()
    {
        more.IsVisible = false;
        if (!Tree.IsFiltered)
        {
            return;
        }
        string? chosen = Selected?.Path;
        Tree.Unfilter();
        if (chosen is not null && Selected is null)
        {
            Reveal(chosen);
        }
        else if (Selected is { } still)
        {
            Rows.ScrollIntoView(still);
        }
        ShowHint();
    }

    /// <summary>The hint over the rows: nothing open, or a filter that leaves no file.</summary>
    private void ShowHint()
    {
        bool none = Rows.IsVisible && Tree.IsFiltered && !Tree.Rows.Any(r => r.IsFile);
        Hint.Say(none ? ExplorerWords.NoFileMatches : ExplorerWords.NothingOpen);
        Hint.IsVisible = none || !Rows.IsVisible;
    }

    /// <summary>The filter's text changed: emptied, every row again at once; else the files it names once typing pauses.</summary>
    private void Filtered()
    {
        if (string.IsNullOrWhiteSpace(filter.Text))
        {
            filtering.Stop();
            IdeErrors.Observe(MatchAsync());
        }
        else
        {
            filtering.Restart();
        }
    }

    /// <summary>Runs what comes next once the rows follow the filter's text: at once where they do, else once its answer
    /// lands, asked for now where typing has yet to pause.</summary>
    private void WhenLanded(Action then)
    {
        if (!filtering.IsWaiting && answered == asked)
        {
            then();
            return;
        }
        onLanded = then;
        if (filtering.IsWaiting)
        {
            filtering.Stop();
            IdeErrors.Observe(MatchAsync());
        }
    }

    /// <summary>Opens the folders down to a file and selects its row. A file the Solution view does not show yet (one just
    /// made, moved or copied into a project, before MSBuild has evaluated the project again) is chosen once it does.</summary>
    public void Reveal(string path)
    {
        if (Tree.Reveal(path) is { } node)
        {
            revealing = null;
            Rows.SelectedItem = node;
            Rows.ScrollIntoView(node);
        }
        else
        {
            revealing = Tree.IsSolutionView && (File.Exists(path) || Directory.Exists(path)) ? path : null;
        }
    }

    /// <summary>A file or folder to choose once the Solution view shows it.</summary>
    private string? revealing;

    /// <summary>Chooses a file's or folder's row and scrolls to it, as Select Opened File asks: in the Solution view, else in
    /// the Files view, switched to, where only the folder holds it; false, the view left as it was, where neither shows it.</summary>
    public bool Locate(string path)
    {
        string full = PathNames.Canonical(path);
        ExplorerNode? node = Tree.Reveal(full);
        if (node is null && Tree.IsSolutionView && folder is not null && PathNames.IsUnder(full, folder) && (File.Exists(full) || Directory.Exists(full)))
        {
            Show(solutionView: false);
            node = Tree.Reveal(full);
        }
        if (node is null)
        {
            return false;
        }
        revealing = null;
        Rows.SelectedItem = node;
        Rows.ScrollIntoView(node);
        return true;
    }

    private void OnChevronPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: ExplorerNode { HasChildren: true } node })
        {
            clicked = null;
            Tree.Toggle(node);
            e.Handled = true;
        }
    }

    /// <summary>A row for whichever file or folder the list hands its container: its chevron, icon, name (waved where it
    /// has errors, quieter and marked where its file is generated code) and detail, the name kept before the detail
    /// (<see cref="ListRow.NameFirst"/>).</summary>
    private Control Row()
    {
        RowGlyphs glyphs = new();
        glyphs.ChevronPressed += OnChevronPressed;
        ErrorName name = new() { VerticalAlignment = VerticalAlignment.Center };
        // The one mark of generated code, a build's own or a source generator's, its row's tip saying what made it.
        RowIcon generated = RowIcon.Glyph(IconKeys.Wand);
        generated.ForegroundKey = TokenKeys.TextMuted;
        generated.Margin = new Thickness(Gaps.Small, 0, 0, 0);
        generated.VerticalAlignment = VerticalAlignment.Center;
        // How version control says the file changed, as its name's colour does (ChangedFileRow's letter).
        TextBlock change = new() { Classes = { StyleClasses.Caption, StyleClasses.Strong }, Margin = new Thickness(Gaps.Small, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        TextBlock detail = ListRow.BesideText();
        ListRow.NameFirst(name, detail);
        // The marks, each of a width of its own, stay whole as the name gives way.
        ShrinkingRow.SetLeast(change, RowIcon.Size);
        // A migration its database has not got yet.
        RowIcon waits = RowIcon.Glyph(IconKeys.Update);
        waits.ForegroundKey = TokenKeys.TextMuted;
        waits.Margin = new Thickness(Gaps.Small, 0, 0, 0);
        waits.VerticalAlignment = VerticalAlignment.Center;
        ShrinkingRow row = new() { Height = ListRow.Height, Children = { glyphs, name, generated, waits, change, detail } };
        return row.Showing<ExplorerNode>(node =>
        {
            row.Margin = node.Indent;
            row.Opacity = node.Opacity;
            ShownWords.Set(row, ToolTip.TipProperty, node.Hover);
            ShownWords.SetName(row, node.Said);
            glyphs.HasChevron = node.HasChildren;
            glyphs.Turned = node.IsExpanded;
            glyphs.IconKey = node.IconKey;
            glyphs.IconBrushKey = node.IconBrushKey;
            ShownWords.Set(name, TextBlock.TextProperty, node.Shown);
            name.Classes.Set(StyleClasses.Muted, node.MadeBy is not null || node.Kind == NodeKind.TrustOffer);
            generated.IsVisible = node.MadeBy is not null;
            waits.IsVisible = node.WaitsIn is not null;
            Words? waiting = node.WaitsIn is { } database ? Migrations.MigrationsWords.WaitsFor(database) : null;
            waits[ShownWords.TipProperty] = waiting;
            waits[ShownWords.NameProperty] = waiting;
            name.HasErrors = node.HasErrors;
            ShownWords.Set(name, AutomationProperties.HelpTextProperty, node.HasErrors ? ExplorerWords.HasErrors : null);
            foreach (TextBlock coloured in (TextBlock[])[name, change])
            {
                coloured.Classes.Set(StyleClasses.VcsModified, node.IsVcsModified);
                coloured.Classes.Set(StyleClasses.VcsAdded, node.IsVcsAdded);
                coloured.Classes.Set(StyleClasses.VcsUnversioned, node.IsVcsUnversioned);
                coloured.Classes.Set(StyleClasses.VcsConflicted, node.IsVcsConflicted);
            }
            change.Text = node.Change is { } kind ? Vcs.ChangedFileRow.LetterOf(kind) : null;
            change.IsVisible = node.Change is not null;
            change[ShownWords.TipProperty] = node.Change is { } said ? Vcs.ChangedFileRow.WordOf(said) : null;
            change[ShownWords.NameProperty] = node.Change is { } named ? Vcs.ChangedFileRow.WordOf(named) : null;
            ShownWords.Set(detail, TextBlock.TextProperty, node.Detail);
        });
    }

    /// <summary>A left press on a file or folder on disk may begin a drag of it, or of the rows chosen with it, and a plain
    /// one on a file a click that opens it (<see cref="OpensOnClick"/>), or on the offer to trust the folder one that asks. The row is the one pressed on, never one the
    /// scrollbar lies over, so a drag of the bar's thumb stays the bar's.</summary>
    private void OnRowsPressed(object? sender, PointerPressedEventArgs e)
    {
        ExplorerNode? pressed = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as ExplorerNode;
        PointerPoint point = e.GetCurrentPoint(Rows);
        // Shift and Cmd (Ctrl) choose rows, and a second press is a double-click's.
        clicked = (OpensOnClick && pressed is { IsFile: true, Path: not null } or { Kind: NodeKind.GeneratedFile } || pressed is { Kind: NodeKind.TrustOffer })
            && point.Properties.IsLeftButtonPressed
            && e.KeyModifiers == KeyModifiers.None && e.ClickCount == 1 ? (pressed, point.Position) : null;
        if (pressed is { IsMovable: true } or { Place: not null })
        {
            // The rows chosen as it was pressed: the list then chooses the row alone.
            IReadOnlyList<ExplorerNode> chosen = SelectedNodes;
            drag.Begin(chosen.Contains(pressed) ? [.. chosen.Where(n => n.IsMovable == pressed.IsMovable && (n.Place is null) == (pressed.Place is null))] : [pressed], e);
        }
    }

    private void OnRowsMoved(object? sender, PointerEventArgs e)
    {
        if (!e.GetCurrentPoint(Rows).Properties.IsLeftButtonPressed)
        {
            // Released outside the rows before it became a drag, which they never heard.
            drag.Cancel();
            return;
        }
        copyHeld = CopyHeld(e.KeyModifiers);
        if (clicked is { } press && DragGesture.Drags(e.GetPosition(Rows) - press.At))
        {
            clicked = null;
        }
        // Once a drag, the pointer is the rows' until the release, wherever it goes.
        if (drag.Continue(e) && e.Pointer.Captured != Rows)
        {
            e.Pointer.Capture(Rows);
        }
    }

    private void OnRowsReleased(object? sender, PointerReleasedEventArgs e)
    {
        copyHeld = CopyHeld(e.KeyModifiers);
        bool dragged = drag.End(e);
        if (dragged)
        {
            e.Handled = true;
        }
        if (e.Pointer.Captured == Rows)
        {
            e.Pointer.Capture(null);
        }
        if (clicked is { } press)
        {
            clicked = null;
            if (!dragged && e.InitialPressMouseButton == MouseButton.Left && RowAt(e.GetPosition(Rows)) == press.Row)
            {
                if (press.Row.Path is { } path)
                {
                    FileClicked?.Invoke(this, path);
                }
                else if (press.Row.Referenced is { } made)
                {
                    GeneratedOpened?.Invoke(this, made);
                }
                else
                {
                    TrustAsked?.Invoke(this, EventArgs.Empty);
                }
            }
        }
    }

    /// <summary>The platform's key for a copy rather than a move as files are dropped: Option on the Mac, Ctrl elsewhere.</summary>
    private static bool CopyHeld(KeyModifiers modifiers) => modifiers.HasFlag(OperatingSystem.IsMacOS() ? KeyModifiers.Alt : KeyModifiers.Control);

    /// <summary>The row drawn under a point of the list.</summary>
    private ExplorerNode? RowAt(Point inRows)
    {
        foreach (Control container in Rows.GetRealizedContainers())
        {
            if (Rows.TranslatePoint(inRows, container) is { } at && new Rect(container.Bounds.Size).Contains(at))
            {
                return container.DataContext as ExplorerNode;
            }
        }
        return null;
    }

    /// <summary>The folder or project what is dragged would go into at a point: the one under it, or a file's; none where
    /// it would not move (all of it there already), a folder would go inside itself, a folder the SDK reads would move, or
    /// it would go into a NuGet package's folder.</summary>
    private ExplorerNode? TargetAt(IReadOnlyList<ExplorerNode> items, Point at)
    {
        if (Surface.TranslatePoint(at, Rows) is not { } inRows || RowAt(inRows) is not { } row)
        {
            return null;
        }
        if (items[0].Place is not null)
        {
            return PlaceAt(items, row);
        }
        // A file's folder holds what is dropped on it, past the file a nested one is shown under.
        ExplorerNode? target = row;
        while (target is { Kind: NodeKind.File })
        {
            target = Tree.Rows.Holder(target);
        }
        if (target?.Into is not { } into || target.KeptOutOf(into) is not null)
        {
            return null;
        }
        if (items.Any(i => i.Kind == NodeKind.Folder && PathNames.Within(into, i.Path!))
            || !copyHeld && (items.All(i => PathNames.Same(Path.GetDirectoryName(i.Path!)!, into)) || items.Any(i => i.Kept is not null)))
        {
            return null;
        }
        return target;
    }

    /// <summary>The solution folder, or the solution's own row, parts of the solution would go into over a row: it, or what holds it; none
    /// where all of them are there already, a folder would go inside itself, or a file to the solution's top.</summary>
    private ExplorerNode? PlaceAt(IReadOnlyList<ExplorerNode> items, ExplorerNode row)
    {
        ExplorerNode? target = row;
        while (target is { HoldsPlaces: false })
        {
            target = Tree.Rows.Holder(target);
        }
        return target is null || items.All(i => Tree.Rows.Holder(i) == target)
            || items.Any(i => i.Kind == NodeKind.SolutionFolder && target.SolutionPath?.StartsWith(i.SolutionPath!, StringComparison.Ordinal) == true)
            || target.Kind == NodeKind.Solution && items.Any(i => i.IsSolutionItem) ? null : target;
    }

    /// <summary>What a drag past the Explorer's own rows is over, by the point on the screen, as the Explorer may be in a window of its own:
    /// where it would open or be typed; null for where nothing takes files. The window's.</summary>
    public Func<IReadOnlyList<ExplorerNode>, PixelPoint, DropZone?>? Outside { get; set; }

    /// <summary>Files dragged out of the Explorer, dropped at a point on the screen.</summary>
    public event EventHandler<(IReadOnlyList<ExplorerNode> Items, PixelPoint At)>? DroppedOutside;

    /// <summary>Where a point of the surface past its edge is on the screen; null within it.</summary>
    private PixelPoint? OutsideAt(Point at) => new Rect(Surface.Bounds.Size).Contains(at) || TopLevel.GetTopLevel(this) is null ? null : Surface.PointToScreen(at);

    /// <summary>Where a drop lights up: the folder's row with the rows under it that show, as one place.</summary>
    private DropZone? DropZoneAt(IReadOnlyList<ExplorerNode> items, Point at)
    {
        return OutsideAt(at) is { } outside ? Outside?.Invoke(items, outside) : TargetAt(items, at) is { } target ? ZoneOf(target) : null;
    }

    /// <summary>The folder or project whose row files from outside the window (the file manager's) are over, which they are copied
    /// into; null over anything else, a file's row too, and where nothing may go in.</summary>
    public ExplorerNode? TakesFiles(DragEventArgs e) =>
        RowAt(e.GetPosition(Rows)) is { Kind: NodeKind.Folder or NodeKind.Project, Into: { } into } row && row.KeptOutOf(into) is null ? row : null;

    /// <summary>Lights the row files from outside would go into, or none.</summary>
    public void Light(ExplorerNode? target)
    {
        if (target is not null && ZoneOf(target) is { Place: { } place })
        {
            drop.Show(place);
        }
        else
        {
            drop.Hide();
        }
    }

    private DropZone? ZoneOf(ExplorerNode target)
    {
        int first = Tree.Rows.IndexOf(target);
        int last = first;
        while (last + 1 < Tree.Rows.Count && Tree.Rows[last + 1].Depth > target.Depth)
        {
            last++;
        }
        Rect? place = null;
        foreach (Control container in Rows.GetRealizedContainers())
        {
            int index = Rows.IndexFromContainer(container);
            if (index >= first && index <= last && container.TranslatePoint(default, Surface) is { } corner)
            {
                Rect bounds = new(corner, container.Bounds.Size);
                place = place is { } so ? so.Union(bounds) : bounds;
            }
        }
        return place is { } lit ? new DropZone(lit.Intersect(new Rect(Surface.Bounds.Size))) : null;
    }
}
