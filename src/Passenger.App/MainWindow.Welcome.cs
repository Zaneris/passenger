using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Passenger.App.Settings;
using Passenger.App.Welcome;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Opening a workspace: File, Open Solution (a solution or project) and Open Folder, with Open File for a file in
/// the editor, and the recent folders, solutions and projects, kept in the store's recentSolutions.json by the window a
/// person uses as each opens, listed by the Welcome screen (in the editor area while nothing is open), File, Recent
/// Solutions and the toolbar's project widget, and those open as Passenger quit reopened on a start that names nothing.
/// Each opens here or in a window of its own (MainWindow.ProjectWindows). Clone Repository is beside them.</summary>
public partial class MainWindow
{
    /// <summary>The Welcome screen while it is shown or asked for: let go of while a folder is open, made again as it shows.</summary>
    private WelcomeView? welcome;

    /// <summary>What the Welcome screen says (a recent one gone, a file that would not open), kept while it is not made.</summary>
    private Words? welcomeSays;

    /// <summary>What the Welcome screen says of the window's folder gone, whether it offers to open it where it is now, and the
    /// worktrees it offers for it, under their heading; kept while it is not made.</summary>
    private (Words? Gone, bool Moved, Words? Heading, IReadOnlyList<Vcs.WorktreeRow> Rows) welcomeLeft = (null, false, null, []);

    /// <summary>Why the Welcome screen's New Solution greys, as the action does; null where it runs. Kept while it is not made.</summary>
    private string? newSolutionWhyNot;

    /// <summary>What Open Solution's panel offers, and all it offers: the files that open as the workspace.</summary>
    private static FilePickerFileType SolutionsAndProjects => Pickers.Type(WindowWords.SolutionsAndProjects, WorkspaceModel.OpenedExtensions.Select(e => "*" + e));

    /// <summary>Asks the person for a folder, by a title, in the system's own panel, starting in the folder given, else beside
    /// the folder opened last.</summary>
    public Func<Words, string?, Task<string?>> PickFolder
    {
        get => pickFolder ?? PickFolderAsync;
        set => pickFolder = value;
    }

    private Func<Words, string?, Task<string?>>? pickFolder;

    /// <summary>The Welcome screen, which the editor area shows until a folder opens: made as it is first asked for, with the
    /// recent ones, what it says and New Solution's state.</summary>
    public WelcomeView Welcome => welcome ??= MadeWelcome();

    private void AddWelcome()
    {
        NotReopenedBanner.Link(WindowWords.HideBanner, () => NotReopenedBanner.Say(null));
        Activated += (_, _) => IdeErrors.Observe(LookAtRecentAsync());
        Editors.ShowWelcome(Welcome);
        AddNewProjectActions();
        // The system's panels ask the person, never an agent.
        Func<ActionContext, Words?> persons = c => c.ByAgent ? Refusals.AsksThePerson : null;
        actions!.Add(new IdeAction(AppActions.OpenSolution, ActionTitles.OpenSolution, ActionGroups.Ide, _ => IdeErrors.Observe(PickSolutionAsync()))
        {
            WhyNot = persons,
            Menus = [new MenuPlace("File", 0, -1)],
            KeepsMenuOrder = true,
            Words = ["Open Project"],
        });
        actions.Add(new IdeAction(AppActions.OpenFolder, ActionTitles.OpenFolder, ActionGroups.Ide, _ => IdeErrors.Observe(OpenPickedFolderAsync()))
        {
            WhyNot = persons,
            Menus = [new MenuPlace("File", 0, 0)],
            KeepsMenuOrder = true,
        });
        actions.Add(new IdeAction(AppActions.OpenFile, ActionTitles.OpenFile, ActionGroups.Ide, _ => IdeErrors.Observe(PickFileAsync()))
        {
            WhyNot = persons,
            Menus = [new MenuPlace("File", 0, 1)],
            KeepsMenuOrder = true,
        });
        actions.Add(new IdeAction(AppActions.CloneRepository, ActionTitles.CloneRepository, ActionGroups.Git, _ => ShowCloneRepository())
        {
            Menus = [new MenuPlace("File", 0, 2), new MenuPlace("Git", 4, 0)],
        });
    }

    private WelcomeView MadeWelcome()
    {
        WelcomeView made = new();
        made.NewSolutionRequested += (_, _) => Request(AppActions.NewSolution);
        made.OpenSolutionRequested += (_, _) => Request(AppActions.OpenSolution);
        made.OpenFolderRequested += (_, _) => Request(AppActions.OpenFolder);
        made.OpenFileRequested += (_, _) => Request(AppActions.OpenFile);
        made.CloneRequested += (_, _) => Request(AppActions.CloneRepository);
        made.Chosen += (_, row) => OpenRecent(row.Path);
        made.RemoveRequested += (_, row) => ForgetRecent(row.Path);
        made.RemoveMissingRequested += (_, _) => ForgetRecent(RecentSolutions.Where(row => row.Missing).Select(row => row.Path));
        made.RevealRequested += (_, row) => ShowInFileManager(row.Path);
        made.Unkept = RecentUnkept;
        made.WorktreeChosen += (_, row) => TakeWorktree(row.Worktree, newWindow: false);
        made.Show(RecentSolutions);
        made.Say(welcomeSays);
        made.MovedRequested += (_, _) => IdeErrors.Observe(OpenMovedAsync());
        made.Offer(welcomeLeft.Gone, welcomeLeft.Moved, welcomeLeft.Heading, welcomeLeft.Rows);
        GreyNewSolution(made);
        return made;
    }

    /// <summary>What the Welcome screen says, now where it is made and as it is made next.</summary>
    private void SayOnWelcome(Words? text)
    {
        welcomeSays = text;
        welcome?.Say(text);
    }

    /// <summary>What the Welcome screen says of the window's folder gone and offers for it, now where it is made and as it is
    /// made next, until another folder opens.</summary>
    private void LeftOnWelcome(Words? gone, bool moved, Words? heading, IReadOnlyList<Vcs.WorktreeRow> rows)
    {
        welcomeLeft = (gone, moved, heading, rows);
        welcome?.Offer(gone, moved, heading, rows);
    }

    /// <summary>The Welcome screen's New Solution greys as the action does, saying why on its tip.</summary>
    private void GreyNewSolution(WelcomeView shown)
    {
        ToolButtons.Grey(shown.NewSolutionButton, newSolutionWhyNot);
    }

    /// <summary>Opens what File, Open Solution or Open Folder chose (a recent one, the system's, a new solution, a clone): a
    /// solution (.sln, .slnx) or project (.csproj, .vbproj, .fsproj, .sqlproj) as the workspace over its folder, or a folder, here or in another window
    /// as Settings says or the person answers (<see cref="Asking"/>); a file-based program with no folder open, its folder
    /// with it in a tab; any other file in a tab here. Null once open or asked where, else why not, said in the status bar
    /// and on the Welcome screen; <paramref name="then"/> is told the window a workspace opened in once begun.</summary>
    public string? Open(string path, Action<MainWindow>? then = null)
    {
        if (ShareFiles.Is(path))
        {
            OpenFromShare(path, Navigation.OpenedAs.Whole, chosen: found => OpenPlace(found.Path, then));
            return null;
        }
        return OpenPlace(PathNames.Canonical(path), then);
    }

    /// <summary>Opens a place by its canonical path as <see cref="Open(string, Action{MainWindow}?)"/> does.</summary>
    private string? OpenPlace(string full, Action<MainWindow>? then)
    {
        if (File.Exists(full) && Folder is null && WorkspaceModel.OpensAsProgram(full))
        {
            // Its folder makes it a project of its own, which runs and which the language server loads.
            SayOnWelcome(null);
            OpenChosen(Path.GetDirectoryName(full)!, window =>
            {
                window.OpenFile(full);
                then?.Invoke(window);
            });
            return null;
        }
        if (File.Exists(full) && !WorkspaceModel.Opens(full))
        {
            Words? problem = OpenFound(full, Navigation.OpenedAs.Whole);
            SayOnWelcome(problem);
            return problem?.English;
        }
        Words? why = Directory.Exists(full) || File.Exists(full) ? null : WindowWords.NotOpenedMissing(RecentRow.Home(full));
        SayOnWelcome(why);
        if (why is not null)
        {
            status.Text = why;
            return why.English;
        }
        OpenChosen(full, then);
        return null;
    }

    /// <summary>File, Open Solution: the system's panel offering only the solutions and projects that open as the workspace
    /// (<see cref="SolutionsAndProjects"/>), the one chosen opened as it.</summary>
    private async Task PickSolutionAsync()
    {
        if ((await PickFiles(ActionTitles.OpenSolution.TrimmedEnd('…'), [SolutionsAndProjects], false)) is [{ } path])
        {
            Open(path);
        }
    }

    private async Task OpenPickedFolderAsync()
    {
        if (await PickFolder(ActionTitles.OpenFolder.TrimmedEnd('…'), null) is { } path)
        {
            Open(path);
        }
    }

    private Task<string?> PickFolderAsync(Words title, string? start) => Pickers.FolderAsync(this, title, start ?? BesideLast());

    /// <summary>File, Open File: any file in the system's panel, with no filter, opened in the editor
    /// (<see cref="OpenInEditor"/>).</summary>
    private async Task PickFileAsync()
    {
        if ((await PickFiles(ActionTitles.OpenFile.TrimmedEnd('…'), null, false)) is [{ } path])
        {
            OpenInEditor(path);
        }
    }

    /// <summary>Opens a file in the editor, never as the workspace: a solution or project as its text, a file-based program
    /// alone. In this window, a file of its folder where it lies inside, else on its own; why not, where it does not open,
    /// said on the status bar and the Welcome screen.</summary>
    private void OpenInEditor(string path)
    {
        if (ShareFiles.Is(path))
        {
            OpenFile(path, Navigation.OpenedAs.Whole);
            return;
        }
        string full = PathNames.Canonical(path);
        if (!File.Exists(full))
        {
            Words gone = WindowWords.NotOpenedMissing(RecentRow.Home(full));
            status.Text = gone;
            SayOnWelcome(gone);
            return;
        }
        SayOnWelcome(OpenFile(full, Navigation.OpenedAs.Whole));
    }

    /// <summary>The project widget: New Solution, Open Solution, Open Folder, Open File and Clone Repository, then with
    /// another window open the Open Solutions (this one checked), then the Recent Solutions to open, each with the recent
    /// list's menu (<see cref="RecentMenu"/>) at a right-click or the menu key, and Delete taking it off.</summary>
    public ContextMenu ShowProjectMenu()
    {
        ContextMenu menu = new();
        menu.ItemsSource = ProjectMenuItems(menu);
        menu.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (ListKeys.Removes(e) && e.Source is MenuItem { Tag: RecentRow row })
            {
                e.Handled = true;
                ForgetRecentIn(menu, row);
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Open(menu, ProjectButton);
        IdeErrors.Observe(MarkListedAsync(menu));
        return menu;
    }

    /// <summary>The project widget's items, as it opens and again once one of its recent ones is taken off.</summary>
    private List<Control> ProjectMenuItems(ContextMenu menu)
    {
        ActionContext context = actions!.Context();
        List<Control> items = [.. ((string[])[AppActions.NewSolution, AppActions.OpenSolution, AppActions.OpenFolder, AppActions.OpenFile, AppActions.CloneRepository])
            .Select(id => FlyoutEntry(new MenuEntry(id), context))];
        IReadOnlyList<ListedItem> windows = SolutionWindows();
        if (windows.Count > 1)
        {
            items.Add(new Separator());
            items.Add(ToolWindows.ListMenus.Heading(WindowWords.OpenSolutions));
            items.AddRange(windows.Select(FlyoutListed));
        }
        IReadOnlyList<RecentRow> recent = RecentListed();
        if (RecentListedOnce is { } once)
        {
            // As File, Recent Solutions says it while they aren't kept: greyed, its tip where they are kept again.
            items.Add(new Separator());
            items.Add(ToolWindows.ListMenus.Item(WelcomeWords.RecentNotKeptTitle, () => { }, once));
        }
        else if (recent.Count > 0)
        {
            items.Add(new Separator());
            if (windows.Count > 1)
            {
                items.Add(ToolWindows.ListMenus.Heading(MenuTitles.RecentSolutions));
            }
            items.AddRange(recent.Select(row => WidgetItem(menu, row)));
        }
        return items;
    }

    /// <summary>A recent one in the project widget: a click opens it; its menu is the recent list's, the item staying chosen
    /// under it, its acts closing the widget's but Remove, which takes it off the widget as from every list.</summary>
    private MenuItem WidgetItem(ContextMenu menu, RecentRow row)
    {
        MenuItem item = FlyoutListed(RecentItem(row));
        ContextMenu own = new();
        // Chosen while its menu is open, whatever the pointer leaving it for the menu would make of it.
        own.Opened += (_, _) => item.IsSelected = true;
        item.PropertyChanged += (_, e) =>
        {
            if (e.Property == MenuItem.IsSelectedProperty && e.NewValue is false && own.IsOpen)
            {
                item.IsSelected = true;
            }
        };
        item.ContextMenu = own;
        ShowOn(menu, item, row);
        return item;
    }

    /// <summary>A recent one's item in the project widget shown as the last look at the disk found it: one gone as the Welcome
    /// screen's list shows it, its name muted and said Missing, its menu's Show in File Manager greyed.</summary>
    private void ShowOn(ContextMenu menu, MenuItem item, RecentRow row)
    {
        item.Tag = row;
        if (row.Missing)
        {
            MenuChoice.Detailed(item, row.Title, WelcomeWords.Missing, gone: true);
        }
        else
        {
            ShownWords.Set(item, MenuItem.HeaderProperty, row.Title);
        }
        item.ContextMenu!.ItemsSource = RecentMenu.Of(row, this,
            () => Closed(() => OpenRecent(row.Path)), () => Closed(() => ShowInFileManager(row.Path)), () => ForgetRecentIn(menu, row));

        void Closed(Action act)
        {
            menu.Close();
            act();
        }
    }

    /// <summary>What a look at the disk finds shown in the project widget's menu open, where a drive went since the last.</summary>
    private async Task MarkListedAsync(ContextMenu menu)
    {
        await LookAtRecentAsync();
        foreach (RecentRow row in RecentSolutions)
        {
            if (menu.Items.OfType<MenuItem>().FirstOrDefault(each => each.Tag is RecentRow was && was.Path == row.Path && was.Missing != row.Missing) is { } item)
            {
                ShowOn(menu, item, row);
            }
        }
    }

    /// <summary>A recent one taken off the list for good from the project widget, which lists the rest at once.</summary>
    private void ForgetRecentIn(ContextMenu menu, RecentRow row)
    {
        ForgetRecent(row.Path);
        menu.ItemsSource = ProjectMenuItems(menu);
    }

    /// <summary>The recent folders, solutions and projects, the newest first, each marked where the last look found it gone
    /// from disk (<see cref="LookAtRecentAsync"/>); none in a window that keeps no state.</summary>
    public IReadOnlyList<RecentRow> RecentSolutions =>
        KeepsRecent ? RecentRow.Of(state!.Recent.Value, RecentPlaces.IsMissing) : [];

    /// <summary>Whether the window keeps the recent list: one that keeps state, while Keep recent solutions is on.</summary>
    private bool KeepsRecent => keepsWorkspace && settings.KeepRecentSolutions;

    /// <summary>What the Welcome screen says in the list's place while Keep recent solutions is off; null while it is on.</summary>
    private Words? RecentUnkept => RecentListedOnce is { } once ? Words.Joined("\n", WelcomeWords.RecentNotKeptTitle, once) : null;

    /// <summary>Where the recent list would be kept again, as the Welcome page and File | Recent Solutions say it while Keep
    /// recent solutions is off; null while it is on.</summary>
    private Words? RecentListedOnce => keepsWorkspace && !settings.KeepRecentSolutions
        ? WelcomeWords.RecentListedOnce(SettingsDialog.PlaceOf(SettingsDialog.GeneralPage, SettingsWords.KeepRecentSolutionsLabel))
        : null;

    /// <summary>The recent list cleared while Keep recent solutions is off, as it is turned off and at a start that finds one
    /// kept (another Passenger's on the same state, or a hand edit), then shown, the system's lists following.</summary>
    private void FollowRecentKept()
    {
        if (keepsWorkspace && !settings.KeepRecentSolutions && state!.Recent.Value.Solutions.Count > 0)
        {
            state.Recent.Set(new RecentSolutionsState());
        }
        ShowRecent();
    }

    /// <summary>Looks at each recent one on disk off the window's thread (<see cref="RecentPlaces"/>), as the list changes, the
    /// window comes in front, the project menu opens and Git's worktrees change: each marked where it is gone, in every
    /// window's lists, and one whose worktree Git no longer lists forgotten. Done once every place answered.</summary>
    public Task LookAtRecentAsync() =>
        KeepsRecent ? Task.WhenAll(RecentPlaces.Look(state!.Recent.Value.Newest()).Select(TakePlacesAsync)) : Task.CompletedTask;

    private async Task TakePlacesAsync(Task<IReadOnlyDictionary<string, RecentPlace>> look)
    {
        IReadOnlyDictionary<string, RecentPlace> places = await look;
        if (Ended is not null || !KeepsRecent)
        {
            return;
        }
        RecentSolutionsState kept = state!.Recent.Value;
        RecentSolutionsState found = kept.Found(places);
        if (found != kept)
        {
            state.Recent.Set(found);
        }
        IReadOnlyList<RecentRow> rows = RecentSolutions;
        if (recentShown.SequenceEqual(rows))
        {
            return;
        }
        recentShown = rows;
        foreach (WelcomeView shown in PassengerApp.Windows.Append(this).Distinct().Where(window => window.keepsWorkspace).Select(window => window.welcome).OfType<WelcomeView>())
        {
            shown.Show(rows);
        }
        RecentShortcuts.Follow(this);
    }

    /// <summary>The recent ones as this window's lists last showed them.</summary>
    private IReadOnlyList<RecentRow> recentShown = [];

    /// <summary>Opens a recent folder, solution or project, as the Welcome screen and File, Recent Solutions do, once its
    /// place was looked at off the window's thread; one gone is said on the status bar and the Welcome screen.</summary>
    public void OpenRecent(string path) => IdeErrors.Observe(OpenRecentAsync(path));

    /// <summary>How long a recent one's drive or share may take to answer before the status bar says it is being opened.</summary>
    private static readonly TimeSpan SaysOpening = TimeSpan.FromSeconds(0.5);

    private async Task OpenRecentAsync(string path)
    {
        Task<bool> there = BackgroundWork.Run(() => Directory.Exists(path) || File.Exists(path));
        if (await Task.WhenAny(there, Task.Delay(SaysOpening)) != there)
        {
            status.Text = WindowWords.OpeningFolder(Path.GetFileName(path));
        }
        if (await there)
        {
            Open(path);
            return;
        }
        Words gone = WindowWords.RecentGone(RecentRow.Home(path));
        status.Text = gone;
        SayOnWelcome(gone);
        await LookAtRecentAsync();
    }

    /// <summary>Takes folders, solutions and projects off the recent ones for good: one, or Remove Missing's.</summary>
    public void ForgetRecent(params IEnumerable<string> paths)
    {
        if (KeepsRecent)
        {
            state!.Recent.Set(state.Recent.Value.Without(paths));
            SayOnWelcome(null);
            ShowRecent();
        }
    }

    /// <summary>Puts the workspace just opened among the recent ones as what it was opened as (its solution, the project
    /// opened alone, or the folder without either), by the name the toolbar shows, as opened when it was
    /// <paramref name="asked"/> for (<see cref="AskedAt"/>).</summary>
    private void Remember(DateTimeOffset asked)
    {
        if (!KeepsRecent || session.Workspace is not { } workspace)
        {
            return;
        }
        RememberOpen(workspace.OpenedAs);
        state!.Recent.Set(state.Recent.Value.Opened(workspace.OpenedAs, workspace.Name, asked));
        ShowRecent();
    }

    /// <summary>The latest time an open was asked for at in this process (<see cref="AskedAt"/>).</summary>
    private static DateTimeOffset lastAsked;

    /// <summary>When an open asked for now is kept among the recent ones as opened (<see cref="RecentSolutionsState.Next"/>),
    /// later than every open asked for before it, so opens that land out of turn (a start's windows reopening at once) keep
    /// the order they were asked for in, which the next start reopens them in.</summary>
    private DateTimeOffset AskedAt() => keepsWorkspace ? lastAsked = state!.Recent.Value.Next(DateTimeOffset.UtcNow, lastAsked) : DateTimeOffset.UtcNow;

    /// <summary>The recent ones on the Welcome screen, and in the system's lists outside the window
    /// (<see cref="RecentShortcuts"/>), which only a Passenger a person sees sets.</summary>
    private void ShowRecent()
    {
        recentShown = RecentSolutions;
        welcome?.Unkept = RecentUnkept;
        welcome?.Show(recentShown);
        if (keepsWorkspace)
        {
            RecentShortcuts.Follow(this);
            IdeErrors.Observe(LookAtRecentAsync());
        }
    }

    /// <summary>The recent list this window keeps, or null where it keeps no state.</summary>
    internal State.StateDocument<RecentSolutionsState>? RecentKept => keepsWorkspace ? state!.Recent : null;

    /// <summary>The recent folders, solutions and projects as the system's lists outside the window give them, the newest
    /// first, those the last look found gone left out, each with its path; none in a window that keeps no state.</summary>
    public IEnumerable<(string Path, RecentShortcut Shortcut)> Shortcuts => RecentShortcut.Recent(RecentSolutions);

    /// <summary>Forgets the recent ones the person took off the taskbar's jump list, as Forget on the Welcome screen does,
    /// leaving that list to the change under way.</summary>
    internal void ForgetRemoved(IReadOnlyList<string> paths)
    {
        if (!KeepsRecent)
        {
            return;
        }
        state!.Recent.Set(state.Recent.Value.Without(paths));
        welcome?.Show(RecentSolutions);
    }

    /// <summary>How long a start waits for a drive or a share to say whether what was open there is there, before it opens
    /// the rest: those that answer later open then.</summary>
    private static readonly TimeSpan ReopensWithin = TimeSpan.FromSeconds(2);

    /// <summary>Started with nothing named, the window that keeps state reopens what was open as Passenger last quit,
    /// unless Reopen projects on startup is off: the oldest here and each other in a window of its own, the newest last
    /// and so in front, each once its place was looked at off the window's thread, the Welcome screen shown only where none
    /// opens here. Those gone are said until read (<see cref="SayNotReopened"/>).</summary>
    private async Task ReopenLastAsync()
    {
        if (!settings.ReopenProjectsOnStartup || !KeepsRecent || state!.Recent.Value.StillOpen() is not { Count: > 0 } open)
        {
            return;
        }
        Dictionary<string, RecentRow> rows = RecentSolutions.ToDictionary(row => row.Path);
        (RecentRow Row, Task<bool> There)[] looked = [.. open.Select(path => (rows[path], BackgroundWork.Run(() => Directory.Exists(path) || File.Exists(path))))];
        // Shown now, it would flash by before the first project.
        Welcome.IsVisible = false;
        await BackgroundWork.Run(() => Task.WhenAny(Task.WhenAll(looked.Select(one => one.There)), Task.Delay(ReopensWithin)));
        List<RecentRow> gone = [];
        (RecentRow Row, Task<bool> There)[] late = [.. looked.Where(one => !one.There.IsCompleted)];
        foreach ((RecentRow Row, Task<bool> There) one in looked.Except(late))
        {
            await TakeAsync(one);
        }
        if (FolderHeld is null && Ended is null)
        {
            Welcome.IsVisible = true;
            Welcome.FocusSearch();
        }
        // Said once the rest opened, as beside them no Welcome screen says it.
        SayNotReopened(gone);
        foreach ((RecentRow Row, Task<bool> There) one in late)
        {
            await TakeAsync(one);
            SayNotReopened(gone);
        }

        async Task TakeAsync((RecentRow Row, Task<bool> There) one)
        {
            if (!await one.There)
            {
                gone.Add(one.Row);
            }
            else if (Ended is null)
            {
                PassengerApp.OpenProject(one.Row.Path, FolderHeld is null ? OpenTarget.ThisWindow : OpenTarget.NewWindow, this);
            }
        }
    }

    /// <summary>What the start could not reopen, in a banner over the window's middle until the person hides it, where
    /// another project opened here; else on the Welcome screen, which stands until one does.</summary>
    private void SayNotReopened(IReadOnlyList<RecentRow> gone)
    {
        if (gone.Count == 0)
        {
            return;
        }
        Words said = gone.Select(row => WindowWords.NotReopened(row.Title, row.Shown)).Aggregate(Clauses.Below);
        bool opened = FolderHeld is not null;
        NotReopenedBanner.Say(opened ? said : null);
        SayOnWelcome(opened ? null : said);
        status.Text = said;
    }

    /// <summary>What the banner of what a start could not reopen says, null while it says nothing.</summary>
    public string? NotReopenedSaid => NotReopenedBanner.Said;

    /// <summary>Clone Repository: the dialog over this window, and the clone opened once it is made, as any folder is: its trust
    /// is asked for, as to clone says where the code goes, not that it may run.</summary>
    public Vcs.CloneDialog ShowCloneRepository()
    {
        Vcs.CloneDialog dialog = new(BesideLast());
        dialog.Closed += (_, _) =>
        {
            if (dialog.Cloned is { } cloned)
            {
                Open(cloned);
            }
        };
        IdeErrors.Observe(dialog.ShowDialog(this));
        return dialog;
    }

    /// <summary>Beside the folder opened last, else the home folder: where a clone goes unless the person says otherwise,
    /// where Open Folder's panel starts, and a file panel with no folder open. On a share the home folder too unless its host
    /// answers at once, never asked on the window's thread, as every start asks for it.</summary>
    private string BesideLast()
    {
        string? last = RecentSolutions.FirstOrDefault(row => !row.Missing)?.Path;
        string? lastFolder = last is null ? null : WorkspaceModel.Opens(last) ? Path.GetDirectoryName(Path.GetDirectoryName(last)) : Path.GetDirectoryName(last);
        using IDisposable? asking = lastFolder is null ? null : RemoteVolume.Of(lastFolder)?.Work();
        return lastFolder is not null && RemoteVolume.FolderThere(lastFolder) ? lastFolder : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    /// <summary>A recent one's item in a menu, its tip saying where it is.</summary>
    private ListedItem RecentItem(RecentRow row) => new(row.Line, () => OpenRecent(row.Path)) { Tip = Words.Verbatim(row.Shown) };

    /// <summary>File, Recent Solutions, and the project widget's: each but those open in a window, newest first.</summary>
    private IReadOnlyList<RecentRow> RecentListed() =>
        [.. RecentSolutions.Where(r => !PassengerApp.Windows.Append(this).Distinct().Any(w => w.Folder is { } open
                && (PathNames.Same(r.Path, open) || PathNames.Same(r.Path, w.WorkspaceModel?.OpenedAs ?? string.Empty))))];
}
