using System.Net;
using System.Net.Sockets;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Vcs;
using Passenger.App.Welcome;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>Recent solutions and the Welcome screen, in the run's own state folder: the window a person uses keeps each
/// folder it opens, and a start that names nothing reopens the last unless Settings says not to. The Welcome screen
/// lists them newest first, narrowed as a search is typed, opened by Up, Down and Enter, removed for good by Delete; one
/// gone from disk is marked and refused with why. Clone Repository clones and opens, says why it could not, and stops
/// when canceled; File, Recent Solutions opens one with its recent files. The window's Open takes the solution or project
/// chosen as the workspace, of a folder's several, kept and reopened as itself, and refuses anything else with why; File
/// and the Welcome screen's Open Solution, Open Folder and Open File ask the system's panel (a stand-in here) and open a
/// workspace, a folder, and a file in the editor.</summary>
public sealed class WelcomeTests : IClassFixture<WelcomeTests.Workspaces>, IDisposable
{
    private readonly Workspaces workspaces;
    private readonly string settings = TestFolders.Create("settings-");
    private readonly string alpha = TestFolders.Create("alpha-");
    private readonly string beta = TestFolders.Create("beta-");

    public WelcomeTests(Workspaces workspaces)
    {
        this.workspaces = workspaces;
        workspaces.Reset();
    }

    public void Dispose()
    {
        TestFolders.Delete(settings);
        TestFolders.Delete(alpha);
        TestFolders.Delete(beta);
    }

    /// <summary>A start reopens the folder left, or with reopening off the Welcome screen offers the recent ones, a
    /// removed one gone for good and one deleted marked, the screen let go while a folder is open, and Close Solution
    /// saving and coming back to it, as one flow, each step the check one test made in an instance of its
    /// own.</summary>
    [AvaloniaFact]
    public void A_start_reopens_the_last_folder_or_offers_the_recent_ones_on_the_Welcome_screen()
    {
        Flow.StepApart("a start that names nothing reopens the folder opened last as it was left", () => new WelcomeTests(workspaces), t => t.A_start_that_names_nothing_reopens_the_folder_opened_last_as_it_was_left());
        Flow.StepApart("a start asking for a new window reopens nothing and shows the Welcome screen", () => new WelcomeTests(workspaces), t => t.A_start_asking_for_a_new_window_reopens_nothing_and_shows_the_Welcome_screen());
        Flow.StepApart("with reopening off the Welcome screen lists the recent ones newest first narrowed by a search and opens one by its keys", () => new WelcomeTests(workspaces), t => t.With_reopening_off_the_Welcome_screen_lists_the_recent_ones_newest_first_narrowed_by_a_search_and_opens_one_by_its_keys());
        Flow.StepApart("the Welcome screen is let go while a folder is open and made again with the recent ones as it closes", () => new WelcomeTests(workspaces), t => t.The_Welcome_screen_is_let_go_while_a_folder_is_open_and_made_again_with_the_recent_ones_as_it_closes());
        Flow.StepApart("one removed from the Welcome screen is gone for good and one deleted on disk is marked and says so when opened", () => new WelcomeTests(workspaces), t => t.One_removed_from_the_Welcome_screen_is_gone_for_good_and_one_deleted_on_disk_is_marked_and_says_so_when_opened());
        Flow.StepApart("one gone is marked alike on the Welcome screen and in the project menu and Remove Missing forgets every one", () => new WelcomeTests(workspaces), t => t.One_gone_is_marked_alike_on_the_Welcome_screen_and_in_the_project_menu_and_Remove_Missing_forgets_every_one());
        Flow.StepApart("a worktrees entry is forgotten once git no longer lists it", () => new WelcomeTests(workspaces), t => t.A_worktrees_entry_is_forgotten_once_git_no_longer_lists_it());
        Flow.StepApart("what a start could not reopen stays said over the others it opened until hidden", () => new WelcomeTests(workspaces), t => t.What_a_start_could_not_reopen_stays_said_over_the_others_it_opened_until_hidden());
        Flow.StepApart("recent ones of one name are told apart alike in every list", () => new WelcomeTests(workspaces), t => t.Recent_ones_of_one_name_are_told_apart_alike_in_every_list());
        Flow.StepApart("Close Solution saves its files ends what it runs and shows the Welcome screen with it first among the recent ones", () => new WelcomeTests(workspaces), t => t.Close_Solution_saves_its_files_ends_what_it_runs_and_shows_the_Welcome_screen_with_it_first_among_the_recent_ones());
        Flow.StepApart("with recent solutions not kept the list is cleared once applied and no open is kept shown or reopened", () => new WelcomeTests(workspaces), t => t.With_recent_solutions_not_kept_the_list_is_cleared_once_applied_and_no_open_is_kept_shown_or_reopened());
    }

    /// <summary>With Keep recent solutions off the list is cleared as the change is applied, an open is kept nowhere, File,
    /// Recent Solutions lists none, Reopen projects on startup greys saying why, and the next start reopens nothing, its
    /// Welcome screen saying the recent ones aren't kept (#3056).</summary>
    private void With_recent_solutions_not_kept_the_list_is_cleared_once_applied_and_no_open_is_kept_shown_or_reopened()
    {
        MainWindow first = Started(LaunchOptions.Empty);
        first.OpenFolder(alpha);
        Ui.Settle();
        Assert.NotEmpty(first.RecentSolutions);
        first.ApplySettings(first.Settings with { KeepRecentSolutions = false });
        Ui.Settle();
        first.OpenFolder(beta);
        Ui.Settle();
        Assert.True(first.RecentSolutions.Count == 0, $"With recent solutions not kept, the list holds {string.Join(", ", first.RecentSolutions.Select(r => r.Title.Shown))}");
        NativeMenu recent = Ui.Submenu(Ui.Submenu(first.MenuBar, "File"), MainMenu.RecentSolutions);
        Assert.True(!recent.Items.OfType<NativeMenuItem>().Any(i => i.Header == MainWindow.NativeWords($"{Name(alpha)} – {RecentRow.Home(PathNames.Canonical(alpha))}")),
            "File | Recent Solutions still lists the folder opened before recent solutions stopped being kept");
        // The menu says the recent ones aren't kept, greyed, in the Welcome screen's words, its tip saying where they are kept again.
        string listedOnce = Passenger.App.Welcome.WelcomeWords.RecentListedOnce(Passenger.App.Settings.SettingsDialog.PlaceOf(
            Passenger.App.Settings.SettingsDialog.GeneralPage, Passenger.App.Settings.SettingsWords.KeepRecentSolutionsLabel)).Shown;
        Assert.True(recent.Items.OfType<NativeMenuItem>().ToList() is [{ IsEnabled: false } unkept]
            && unkept.Header == MainWindow.NativeWords(Passenger.App.Welcome.WelcomeWords.RecentNotKeptTitle.Shown) && unkept.ToolTip == listedOnce,
            $"File | Recent Solutions holds [{string.Join(", ", recent.Items.OfType<NativeMenuItem>().Select(i => $"{i.Header} {i.IsEnabled} {i.ToolTip}"))}], "
            + "not one greyed item saying the recent ones aren't kept and where they are kept again");
        ContextMenu widget = first.ShowProjectMenu();
        MenuItem[] widgets = [.. widget.Items.OfType<MenuItem>().SkipWhile(i => i.Tag is null && i.Header as string != Passenger.App.Welcome.WelcomeWords.RecentNotKeptTitle.Shown)];
        widget.Close();
        Assert.True(widgets is [{ IsEnabled: false } widgetUnkept] && ShownWords.Of(widgetUnkept, ToolTip.TipProperty)?.Shown == listedOnce,
            $"The project widget lists [{string.Join(", ", widgets.Select(i => i.Header))}] past its actions, not the one greyed item File, Recent Solutions shows while the recent ones aren't kept");
        Passenger.App.Settings.SettingsDialog dialog = first.ShowSettings();
        dialog.Page = Passenger.App.Settings.SettingsDialog.GeneralPage;
        Ui.Settle();
        Assert.Equal(Passenger.App.Settings.SettingsWords.RecentSolutionsUnkept.Shown, dialog.WhyGreyed("Reopen projects on startup")?.Shown);
        dialog.Close();
        first.Close();

        MainWindow window = Started(LaunchOptions.Empty);
        Assert.True(window.Folder is null, $"Recent solutions are not kept, yet the start reopened {window.Folder}");
        Assert.True(Shown(window) && window.Welcome.Rows.Count == 0, "Nothing is open, yet the Welcome screen is not shown or lists a recent one");
        Assert.True(window.Welcome.Empty?.StartsWith(Passenger.App.Welcome.WelcomeWords.RecentNotKeptTitle.Shown, StringComparison.Ordinal) == true,
            $"The Welcome screen says \"{window.Welcome.Empty}\" in the list's place, not that recent solutions aren't kept");
        Assert.True(!window.Welcome.Search.IsEnabled && ToolButtons.WhyGreyed(window.Welcome.Search) == Passenger.App.Welcome.WelcomeWords.RecentNotKeptTitle,
            $"The Welcome screen's search is {(window.Welcome.Search.IsEnabled ? "lit" : "greyed")} saying {ToolButtons.WhyGreyed(window.Welcome.Search)?.English}, with no recent solutions kept to search");
        window.Close();
    }

    /// <summary>What a look at the disk found is kept with each recent one, and one whose worktree Git no longer lists leaves
    /// the list.</summary>
    [Fact]
    public void What_a_look_found_is_kept_with_each_and_one_removed_leaves_the_list()
    {
        RecentSolutionsState recent = new() { Solutions = { ["/shop/App.slnx"] = new() { Name = "App" }, ["/orders/App.slnx"] = new() { Name = "App" }, ["/notes"] = new() { Name = "notes" } } };
        RecentSolutionsState found = recent.Found(new Dictionary<string, RecentPlace>
        {
            ["/shop/App.slnx"] = new(Missing: false, "/shop/.git"),
            ["/orders/App.slnx"] = new(Missing: true, "/shop/.git", "/orders", Removed: true),
            ["/notes"] = new(Missing: true),
        });
        Assert.Equal(["/notes", "/shop/App.slnx"], found.Solutions.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("/shop/.git", found.Solutions["/shop/App.slnx"].Repository);
        Assert.Same(found, found.Found(new Dictionary<string, RecentPlace> { ["/shop/App.slnx"] = new(Missing: false, "/shop/.git") }));
    }

    /// <summary>Open, its panels and Recent Solutions open the solution, project, folder or file chosen, a binary file
    /// read only and a path not there refused, as one flow, each step in an instance of its own.</summary>
    [AvaloniaFact]
    public void Open_and_Recent_Solutions_open_the_workspace_folder_or_file_chosen()
    {
        Flow.StepApart("File Recent Solutions lists the others and opens the one chosen with its recent files", () => new WelcomeTests(workspaces), t => t.File_Recent_Solutions_lists_the_others_and_opens_the_one_chosen_with_its_recent_files());
        Flow.StepApart("the project widgets recent ones give the recent lists menu and Remove takes one off every list leaving its files", () => new WelcomeTests(workspaces), t => t.The_project_widgets_recent_ones_give_the_recent_lists_menu_and_Remove_takes_one_off_every_list_leaving_its_files());
        Flow.StepApart("Open takes the solution chosen of a folders several and Recent Solutions keeps and reopens that one", () => new WelcomeTests(workspaces), t => t.Open_takes_the_solution_chosen_of_a_folders_several_and_Recent_Solutions_keeps_and_reopens_that_one());
        Flow.StepApart("Open takes a project beside a folders solutions as the workspace alone and Recent Solutions reopens it", () => new WelcomeTests(workspaces), t => t.Open_takes_a_project_beside_a_folders_solutions_as_the_workspace_alone_and_Recent_Solutions_reopens_it());
        Flow.StepApart("Open opens any other file in an editor a binary one as its bytes read only and refuses a path that is not there", () => new WelcomeTests(workspaces), t => t.Open_opens_any_other_file_in_an_editor_a_binary_one_as_its_bytes_read_only_and_refuses_a_path_that_is_not_there());
        Flow.StepApart("File Open Solution Open Folder and Open File ask their panels and open a workspace a folder and a file", () => new WelcomeTests(workspaces), t => t.File_Open_Solution_Open_Folder_and_Open_File_ask_their_panels_and_open_a_workspace_a_folder_and_a_file());
        Flow.StepApart("the Welcome screens Open Solution Open Folder and Open File open a workspace a folder and a file on its own", () => new WelcomeTests(workspaces), t => t.The_Welcome_screens_Open_Solution_Open_Folder_and_Open_File_open_a_workspace_a_folder_and_a_file_on_its_own());
    }

    /// <summary>Clone Repository clones into the folder chosen and opens it, asks for a login the remote asks for, and
    /// says why a URL could not be cloned or stops when cancelled, leaving nothing behind, as one flow, each step in an
    /// instance of its own.</summary>
    [AvaloniaFact]
    public void Clone_Repository_clones_and_opens_or_says_why_and_leaves_nothing_behind()
    {
        Flow.StepApart("Clone Repository clones into the folder chosen and opens the clone, asking whether to trust it", () => new WelcomeTests(workspaces), t => t.Clone_Repository_clones_into_the_folder_chosen_and_opens_the_clone_asking_whether_to_trust_it());
        Flow.StepApart("Clone Repository asks for the login a remote asks for and clones once signed in", () => new WelcomeTests(workspaces), t => t.Clone_Repository_asks_for_the_login_a_remote_asks_for_and_clones_once_signed_in());
        Flow.StepApart("Clone Repository says why a URL could not be cloned and leaves nothing behind", () => new WelcomeTests(workspaces), t => t.Clone_Repository_says_why_a_URL_could_not_be_cloned_and_leaves_nothing_behind());
        Flow.StepApart("Cancel stops a clone under way and removes what it made", () => new WelcomeTests(workspaces), t => t.Cancel_stops_a_clone_under_way_and_removes_what_it_made());
    }

    private void A_start_that_names_nothing_reopens_the_folder_opened_last_as_it_was_left()
    {
        using IDisposable theme = TestsTheme();
        File.WriteAllText(Path.Combine(alpha, "One.cs"), "class One { }\n");
        File.WriteAllText(Path.Combine(beta, "Two.cs"), "class Two { }\n");
        MainWindow first = Started(LaunchOptions.Empty);
        Assert.True(first.Folder is null && Shown(first), "A first start with nothing to reopen did not show the Welcome screen");
        // Each open reads the folder's documents off the window's thread before it begins: settled, it has.
        first.OpenFolder(alpha);
        Ui.Settle();
        first.OpenFile("One.cs");
        first.OpenFolder(beta);
        Ui.Settle();
        first.OpenFile("Two.cs");
        Ui.Settle();
        first.Close();

        MainWindow second = Started(LaunchOptions.Empty);
        Assert.True(second.Folder == PathNames.Canonical(beta), $"The start reopened {second.Folder ?? "nothing"} rather than {beta}, opened last");
        Assert.Equal("Two.cs", second.EditorArea.Active?.Name);
        Assert.False(Shown(second), "The Welcome screen shows over the folder reopened");

        second.Close();

        // Until its folder is open the start shows no Welcome screen, which would flash by; with nothing left to reopen it does.
        MainWindow starting = Started(LaunchOptions.Empty, settle: false);
        Assert.False(starting.Welcome.IsVisible, "The start shows the Welcome screen before the folder it reopens");
        Ui.Settle();
        Assert.Equal(PathNames.Canonical(beta), starting.Folder);
        starting.Close();
        MainWindow third = Started(LaunchOptions.Empty with { Folder = alpha });
        Assert.Equal(PathNames.Canonical(alpha), third.Folder);
        third.Close();
    }

    private void A_start_asking_for_a_new_window_reopens_nothing_and_shows_the_Welcome_screen()
    {
        using IDisposable theme = TestsTheme();
        MainWindow first = Started(LaunchOptions.Empty);
        first.OpenFolder(alpha);
        Ui.Settle();
        first.Close();

        MainWindow window = Started(LaunchOptions.Parse([LaunchOptions.NewWindowFlag]));

        Assert.True(window.Folder is null && Shown(window),
            $"The taskbar's New Window, starting Passenger, was to show a window with nothing open; it opened {window.Folder ?? "nothing"}, the Welcome screen {(Shown(window) ? "shown" : "not shown")}");
        Assert.Equal([Name(alpha)], window.Welcome.Rows.Select(r => r.Title.Shown));
        // At the window's least width, German's longest tile words wrap whole beside their icons, never ending in an ellipsis.
        UiLanguage.Put(UiLanguage.Of("de", Passenger.App.Settings.LanguageSetting.Carried)!);
        try
        {
            window.Width = MainWindow.SmallestWidth;
            Ui.Settle();
            string[] cut = [.. window.Welcome.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains(StyleClasses.WelcomeAction))
                .SelectMany(b => b.GetVisualDescendants().OfType<TextBlock>()).Where(t => t.TextLayout.TextLines.Any(l => l.HasCollapsed)).Select(t => t.Text ?? string.Empty)];
            Assert.True(cut.Length == 0, $"At {MainWindow.SmallestWidth} wide in German the Welcome screen's tiles cut [{string.Join(" | ", cut)}] short, where they wrap whole");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
        }
        window.Close();
    }

    private void With_reopening_off_the_Welcome_screen_lists_the_recent_ones_newest_first_narrowed_by_a_search_and_opens_one_by_its_keys()
    {
        using IDisposable theme = TestsTheme();
        MainWindow first = Started(LaunchOptions.Empty);
        first.OpenFolder(alpha);
        Ui.Settle();
        first.OpenFolder(beta);
        Ui.Settle();
        first.ApplySettings(first.Settings with { ReopenProjectsOnStartup = false });
        first.Close();

        MainWindow window = Started(LaunchOptions.Empty);
        Assert.True(window.Folder is null, $"Reopening is off, yet the start opened {window.Folder}");
        Assert.True(Shown(window), "Nothing is open, and the Welcome screen is not shown");
        Assert.Equal([Name(beta), Name(alpha)], window.Welcome.Rows.Select(r => r.Title.Shown));
        Assert.Equal([RecentRow.Home(PathNames.Canonical(beta)), RecentRow.Home(PathNames.Canonical(alpha))], window.Welcome.Rows.Select(r => r.Shown));

        Type(window, "alpha");
        Assert.Equal([Name(alpha)], window.Welcome.Rows.Select(r => r.Title.Shown));
        Ui.Press(window, "ESCAPE");
        Assert.Equal(2, window.Welcome.Rows.Count);
        Ui.Press(window, "UP");
        Assert.Equal(Name(beta), window.Welcome.Selected?.Title.Shown);
        Ui.Press(window, "DOWN");
        Assert.Equal(Name(alpha), window.Welcome.Selected?.Title.Shown);
        // Enter on the row a click gave the keys opens it, as Enter in the search does.
        ListBox list = window.Welcome.GetVisualDescendants().OfType<ListBox>().Single(l => l.IsVisible);
        Ui.Click(Ui.Row(list, window.Welcome.Selected!));
        Ui.Press(window, "ENTER");
        Assert.True(window.Folder == PathNames.Canonical(alpha), $"Down and Enter on {Name(alpha)}'s row opened {window.Folder ?? "nothing"}");
        window.Close();
    }

    /// <summary>The Welcome screen is let go of while a folder is open, and made again as the folder closes, the folder
    /// among its recent ones.</summary>
    private void The_Welcome_screen_is_let_go_while_a_folder_is_open_and_made_again_with_the_recent_ones_as_it_closes()
    {
        MainWindow window = Started(LaunchOptions.Empty);
        try
        {
            Ui.Collected(HiddenByFolder(window, alpha), "the Welcome screen to be let go while a folder is open: hidden behind the folder, "
                + "it would keep its rows and controls for as long as the folder stays open");
            Assert.Null(window.CloseSolution());
            Ui.Settle();
            Assert.True(TopLevel.GetTopLevel(window.Welcome) == window, "Closing the folder showed no Welcome screen");
            Assert.True(window.Welcome.Rows.Any(r => r.Title.Shown == Name(alpha)),
                $"The Welcome screen made again lists [{string.Join(", ", window.Welcome.Rows.Select(r => r.Title.Shown))}], not the folder just closed");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The Welcome screen shown, then a folder opened over it: the screen held only weakly here.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference<WelcomeView> HiddenByFolder(MainWindow window, string folder)
    {
        WeakReference<WelcomeView> shown = new(window.Welcome);
        Assert.True(TopLevel.GetTopLevel(window.Welcome) == window, "The window started on nothing shows no Welcome screen");
        window.OpenFolder(folder);
        Ui.Settle();
        Assert.Equal(PathNames.Canonical(folder), window.Folder);
        return shown;
    }

    private void One_removed_from_the_Welcome_screen_is_gone_for_good_and_one_deleted_on_disk_is_marked_and_says_so_when_opened()
    {
        using IDisposable theme = TestsTheme();
        string gamma = TestFolders.Create("gamma-");
        MainWindow first = Started(LaunchOptions.Empty);
        first.OpenFolder(alpha);
        Ui.Settle();
        first.OpenFolder(beta);
        Ui.Settle();
        first.ApplySettings(first.Settings with { ReopenProjectsOnStartup = false });
        first.Close();

        // Another window opened on the same state before the removal, which it writes over after it.
        MainWindow window = Started(LaunchOptions.Empty);
        MainWindow other = Started(LaunchOptions.Empty);
        RecentRow removed = window.Welcome.Rows.Single(r => r.Title.Shown == Name(alpha));
        Ui.Click(window.Welcome.RowControl(removed)!, new Point(12, 12));
        Ui.Press(window, "DELETE");
        Assert.Equal([Name(beta)], window.Welcome.Rows.Select(r => r.Title.Shown));
        window.Close();
        other.OpenFolder(gamma);
        Ui.Settle();
        other.Close();

        MainWindow next = Started(LaunchOptions.Empty);
        Assert.True(next.Welcome.Rows.Select(r => r.Title.Shown).SequenceEqual([Name(gamma), Name(beta)]),
            $"{Name(alpha)} was removed, yet the next start lists [{string.Join(", ", next.Welcome.Rows.Select(r => r.Title.Shown))}]");
        next.Close();

        string gone = PathNames.Canonical(beta);
        TestFolders.Delete(beta);
        MainWindow last = Started(LaunchOptions.Empty);
        RecentRow missing = last.Welcome.Rows.Single(r => r.Path == gone);
        Assert.True(missing.Missing, $"{gone} is gone from disk, and the Welcome screen does not mark it");
        Assert.False(last.Welcome.Rows.Single(r => r.Title.Shown == Name(gamma)).Missing);
        Ui.Press(last, "DOWN");
        Ui.Press(last, "ENTER");
        Assert.Null(last.Folder);
        Assert.Contains($"{RecentRow.Home(gone)} no longer exists", last.Welcome.Notice);
        Assert.Contains("no longer exists", last.Status);
        last.Close();
    }

    /// <summary>The project widget's recent ones each give the recent list's menu at a right-click, in the Welcome screen's
    /// words and greying, the one it is for staying chosen under it, one gone from disk muted and said Missing: Show in File
    /// Manager shows one where the Welcome screen does and greys for one gone, Remove from Recent Solutions (or Delete on
    /// it) takes one off the widget at once and off the Welcome screen's list, its files left; a click still opens one (#3078).</summary>
    private void The_project_widgets_recent_ones_give_the_recent_lists_menu_and_Remove_takes_one_off_every_list_leaving_its_files()
    {
        using IDisposable theme = TestsTheme();
        string gamma = TestFolders.Create("gamma-");
        string delta = TestFolders.Create("delta-");
        MainWindow window = Started(LaunchOptions.Empty);
        foreach (string folder in (string[])[alpha, gamma, delta, beta])
        {
            window.OpenFolder(folder);
            Ui.Settle();
        }
        string gone = PathNames.Canonical(gamma);
        TestFolders.Delete(gamma);
        // Switch Solution opens the title bar's list; an agent is not shown the person's other work.
        Assert.Equal(Refusals.SwitchSolutionIsThePersons, window.Actions.RunForAgent(AppActions.SwitchSolution));
        Assert.Null(window.OpenContextMenu);
        Assert.Null(window.Actions.Run(AppActions.SwitchSolution)?.Shown);
        ContextMenu widget = window.OpenContextMenu ?? throw new Xunit.Sdk.XunitException("Switch Solution opened no list");
        Ui.Settle();
        MenuItem? Recent(string folder) => widget.Items.OfType<MenuItem>().SingleOrDefault(i => i.Tag is RecentRow row && PathNames.Same(row.Path, folder));
        string[] Headers(ContextMenu menu) => [.. menu.Items.OfType<MenuItem>().Select(i => i.Header as string ?? string.Empty)];
        string[] welcomes = [Passenger.App.Welcome.WelcomeWords.Open.Shown, FileManager.Showing.Shown, SharedWords.CopyPath.Shown, Passenger.App.Welcome.WelcomeWords.RemoveFromRecent.Shown];

        Assert.True(Recent(gone)!.Header is ShrinkingRow { Children: [TextBlock goneName, TextBlock goneSaid] } && goneName.Classes.Contains(StyleClasses.Muted)
            && ShownWords.Of(goneSaid, TextBlock.TextProperty) == WelcomeWords.Missing && Recent(alpha)!.Header is string,
            $"{Name(gamma)}, gone from disk, reads {Recent(gone)!.Header} in the widget, not muted and said Missing as the Welcome screen's list has it");
        Ui.RightClick(Recent(gone)!);
        ContextMenu goneMenu = Recent(gone)!.ContextMenu!;
        MenuItem show = goneMenu.Items.OfType<MenuItem>().ElementAt(1);
        Ui.Hover(goneMenu.Items.OfType<MenuItem>().First());
        Assert.True(Recent(gone)!.IsSelected, $"With its menu open and the pointer on the menu, {Name(gamma)} is not marked chosen in the widget, though Remove acts on it");
        Assert.True(goneMenu.IsOpen && Headers(goneMenu).SequenceEqual(welcomes) && !show.IsEnabled && ShownWords.Of(show, ToolTip.TipProperty) == Refusals.RecentGone,
            $"A right-click on {Name(gamma)}, gone from disk, {(goneMenu.IsOpen ? "opened" : "did not open")} [{string.Join(", ", Headers(goneMenu))}], {show.Header} "
            + $"{(show.IsEnabled ? "lit" : "greyed")} saying {ShownWords.Of(show, ToolTip.TipProperty)?.English}, where the Welcome screen's list offers [{string.Join(", ", welcomes)}] greyed so");
        goneMenu.Close();
        Ui.Settle();

        Ui.RightClick(Recent(alpha)!);
        ContextMenu alphaMenu = Recent(alpha)!.ContextMenu!;
        Ui.Click(alphaMenu.Items.OfType<MenuItem>().ElementAt(1));
        Assert.True(window.ShownInFileManager.Count > 0 && PathNames.Same(window.ShownInFileManager[^1], alpha) && !widget.IsOpen,
            $"Show in File Manager on {Name(alpha)} showed [{string.Join(", ", window.ShownInFileManager)}] and left the widget {(widget.IsOpen ? "open" : "closed")}");

        widget = window.ShowProjectMenu();
        Ui.Settle();
        Ui.RightClick(Recent(alpha)!);
        Ui.Click(Recent(alpha)!.ContextMenu!.Items.OfType<MenuItem>().Last());
        Assert.True(Recent(alpha) is null && Recent(delta) is not null && Directory.Exists(alpha) && !window.RecentSolutions.Any(r => PathNames.Same(r.Path, alpha)),
            $"Remove from Recent Solutions on {Name(alpha)} left the widget listing [{string.Join(", ", widget.Items.OfType<MenuItem>().Where(i => i.Tag is RecentRow).Select(i => i.Header))}], "
            + $"the recent ones [{string.Join(", ", window.RecentSolutions.Select(r => r.Title.Shown))}], its folder {(Directory.Exists(alpha) ? "kept" : "deleted")}");
        widget.Close();
        widget = window.ShowProjectMenu();
        Ui.Settle();
        Recent(gone)!.Focus();
        Ui.Press(window, "DELETE");
        Assert.True(Recent(gone) is null && !window.RecentSolutions.Any(r => r.Path == gone),
            $"Delete on {Name(gamma)} in the widget left it among [{string.Join(", ", window.RecentSolutions.Select(r => r.Title.Shown))}]");

        widget.Close();
        widget = window.ShowProjectMenu();
        Ui.Settle();
        Ui.Click(Recent(delta)!);
        Ui.Settle();
        InThisWindow(window);
        Assert.Equal(PathNames.Canonical(delta), window.Folder);
        window.Close();
        TestFolders.Delete(delta);
    }

    private void One_gone_is_marked_alike_on_the_Welcome_screen_and_in_the_project_menu_and_Remove_Missing_forgets_every_one()
    {
        string gamma = TestFolders.Create("gamma-");
        MainWindow window = Started(LaunchOptions.Empty);
        foreach (string folder in (string[])[gamma, beta, alpha])
        {
            window.OpenFolder(folder);
            Ui.Settle();
        }
        Assert.Null(window.CloseSolution());
        Ui.Settle();
        Assert.False(window.Welcome.RemoveMissingButton.IsVisible, "Remove Missing is offered with nothing missing");
        Assert.DoesNotContain(window.RecentSolutions, row => row.Missing);

        string there = RecentRow.Home(PathNames.Canonical(alpha));
        RecentRow[] away = [.. window.RecentSolutions.Where(row => row.Shown != there)];
        TestFolders.Delete(beta);
        TestFolders.Delete(gamma);
        // Opened before the disk was looked at again, the menu marks them as the look lands.
        ContextMenu menu = window.ShowProjectMenu();
        Ui.WaitFor(() => Lines(menu).Count(line => away.Any(row => line == (row.Title.Shown, WelcomeWords.Missing.Shown))) == 2,
            () => $"the two gone from disk marked in the project menu, which lists {string.Join(", ", Lines(menu))}");
        Assert.Contains((window.RecentSolutions.Single(row => row.Shown == there).Title.Shown, (string?)null), Lines(menu));
        menu.Close();
        Ui.Settle();
        Assert.Equal(2, window.Welcome.Rows.Count(row => row.Missing));

        Ui.Click(window.Welcome.RemoveMissingButton);
        Assert.Equal([there], window.Welcome.Rows.Select(row => row.Shown));
        Assert.False(window.Welcome.RemoveMissingButton.IsVisible, "Remove Missing stays offered once nothing is missing");
        window.Close();

        MainWindow next = Started(LaunchOptions.Empty);
        Assert.Equal([there], next.RecentSolutions.Select(row => row.Shown));
        next.Close();

        // An item's words, one gone followed by the muted word that says so.
        static IReadOnlyList<(string? Name, string? Said)> Lines(ContextMenu menu) => [.. menu.Items.OfType<MenuItem>()
            .Select(item => item.Header is ShrinkingRow { Children: [TextBlock name, TextBlock said] } ? (name.Text, said.Text) : (item.Header as string, null))];
    }

    /// <summary>Four solutions of one name, in folders that differ only near their ends and are long: the Welcome screen, the
    /// project menu, File, Recent Solutions and the system's lists title each alike, and the menu, which leaves out the one
    /// open, shows what tells each of the rest apart whole.</summary>
    private void Recent_ones_of_one_name_are_told_apart_alike_in_every_list()
    {
        string[] places = [.. Enumerable.Range(1, 4).Select(i => $"repositories/shop-of-a-customer-with-a-long-name-and-as-long-an-address-orders-{i}/src")];
        MainWindow window = Started(LaunchOptions.Empty);
        foreach (string place in places)
        {
            window.OpenFolder(TestFolders.Write(alpha, $"{place}/Shop.slnx", "<Solution />\n"));
            Ui.Settle();
        }
        string[] titles = [.. window.RecentSolutions.Select(row => row.Title.Shown)];
        Assert.True(titles.Distinct().Count() == 4 && Enumerable.Range(1, 4).All(i => titles[4 - i].Contains($"-orders-{i}", StringComparison.Ordinal)), $"Four solutions of one name read {string.Join(", ", titles)}");
        Assert.Equal(titles, window.Shortcuts.Select(each => each.Shortcut.Title));

        // The one open is left out of the menus, and the rest read as they do everywhere.
        NativeMenu file = Ui.Submenu(Ui.Submenu(window.MenuBar, "File"), MainMenu.RecentSolutions);
        Assert.Equal(titles.Skip(1).Select(MainWindow.NativeWords), file.Items.OfType<NativeMenuItem>().Select(item => item.Header));
        ContextMenu menu = window.ShowProjectMenu();
        Ui.Settle();
        MenuItem[] items = [.. menu.Items.OfType<MenuItem>().Where(item => titles.Contains(item.Header as string))];
        Assert.Equal(titles.Skip(1), items.Select(item => (string)item.Header!));
        string[] drawn = [.. items.Select(item => Ui.Drawn(item.GetVisualDescendants().OfType<TextBlock>().First(words => words.Text == (string)item.Header!)))];
        Assert.True(drawn.Distinct().Count() == 3 && drawn.Zip([3, 2, 1]).All(each => each.First.Contains($"-orders-{each.Second}", StringComparison.Ordinal) && each.First.Contains('…')),
            $"The project menu cuts its recent ones where they differ: {string.Join(", ", drawn)}");
        menu.Close();

        Assert.Null(window.CloseSolution());
        Ui.Settle();
        Assert.Equal(titles, window.Welcome.Rows.Select(row => row.Title.Shown));
        window.Close();
    }

    private void A_worktrees_entry_is_forgotten_once_git_no_longer_lists_it()
    {
        TestFolders.Write(alpha, "App.slnx", "<Solution />\n");
        TestGit.Init(alpha);
        string orders = Path.Combine(PathNames.Canonical(beta), "orders");
        TestGit.Run(alpha, "worktree", "add", "-q", "-b", "orders", orders);
        MainWindow window = Started(LaunchOptions.Empty);
        window.OpenFolder(Path.Combine(orders, "App.slnx"));
        Ui.Settle();
        window.OpenFolder(Path.Combine(alpha, "App.slnx"));
        Ui.WaitFor(() => window.Vcs.Branch is not null, "the repository read");
        Assert.Equal(2, window.RecentSolutions.Count);

        // Its folder gone alone, Git lists it still: marked, as it may come back.
        string away = orders + "-away";
        Directory.Move(orders, away);
        Ui.Await(window.LookAtRecentAsync(), "the recent ones looked at");
        Assert.True(window.RecentSolutions is [{ Missing: false }, { Missing: true }], $"The worktree's solution is to be marked gone: {string.Join(", ", window.RecentSolutions)}");
        Directory.Move(away, orders);

        TestGit.Run(alpha, "worktree", "remove", orders);
        Ui.WaitFor(() => window.RecentSolutions is [{ Missing: false }], () => $"the removed worktree's solution forgotten as the window reads its repository: {string.Join(", ", window.RecentSolutions)}");
        window.Close();
    }

    private void What_a_start_could_not_reopen_stays_said_over_the_others_it_opened_until_hidden()
    {
        MainWindow first = Started(LaunchOptions.Empty);
        first.OpenFolder(alpha);
        Ui.Settle();
        MainWindow second = PassengerApp.OpenProject(beta, OpenTarget.NewWindow, first);
        Ui.Settle();
        Assert.Equal(PathNames.Canonical(beta), second.Folder);
        string gone = PathNames.Canonical(alpha);
        Ui.CloseAsQuit(second);
        Ui.CloseAsQuit(first);
        TestFolders.Delete(alpha);

        MainWindow window = Started(LaunchOptions.Empty);
        Ui.WaitFor(() => window.Folder == PathNames.Canonical(beta), () => $"the folder that is there reopened: {window.Folder ?? "nothing"} is open");
        Assert.Equal(WindowWords.NotReopened(Name(alpha), RecentRow.Home(gone)).Shown, window.NotReopenedSaid);
        Ui.ClickButton(window, WindowWords.HideBanner.Shown);
        Assert.Null(window.NotReopenedSaid);
        window.Close();
    }

    private void File_Recent_Solutions_lists_the_others_and_opens_the_one_chosen_with_its_recent_files()
    {
        using IDisposable theme = TestsTheme();
        File.WriteAllText(Path.Combine(alpha, "One.cs"), "class One { }\n");
        File.WriteAllText(Path.Combine(alpha, "Three.cs"), "class Three { }\n");
        MainWindow window = Started(LaunchOptions.Empty);
        window.OpenFolder(alpha);
        Ui.Settle();
        window.OpenFile("One.cs");
        window.OpenFile("Three.cs");
        window.OpenFolder(beta);
        Ui.Settle();

        NativeMenu recent = Ui.Submenu(Ui.Submenu(window.MenuBar, "File"), MainMenu.RecentSolutions);
        NativeMenuItem[] items = [.. recent.Items.OfType<NativeMenuItem>()];
        Assert.Equal([MainWindow.NativeWords(Name(alpha))], items.Select(i => i.Header));
        items[0].Command!.Execute(null);
        Ui.Settle();
        InThisWindow(window);
        Assert.Equal(PathNames.Canonical(alpha), window.Folder);

        Passenger.App.Navigation.SymbolPopup files = window.ShowRecentFiles();
        Ui.WaitFor(() => files.Rows.Count > 0, "the recent files");
        Assert.Equal("Three.cs", window.EditorArea.Active?.Name);
        Assert.Equal(["One.cs"], files.Rows.Select(r => r.Name));
        window.Close();
    }

    private void Open_takes_the_solution_chosen_of_a_folders_several_and_Recent_Solutions_keeps_and_reopens_that_one()
    {
        using IDisposable theme = TestsTheme();
        string folder = Solutions();
        string a = PathNames.Canonical(Path.Combine(folder, "A.sln"));
        string b = PathNames.Canonical(Path.Combine(folder, "B.slnx"));
        MainWindow window = Started(LaunchOptions.Empty, workspaces.Server);

        // Named for its folder, A.sln is what the folder opens as on its own: only the choice makes B the workspace.
        Assert.Null(window.Open(folder));
        Ui.Settle();
        OpenedAs(window, a, "A", ["AppA"]);
        Assert.Null(window.Open(b));
        Ui.Settle();
        OpenedAs(window, b, "B", ["AppB"]);

        window.Open(beta);
        Ui.Settle();
        InThisWindow(window);
        NativeMenuItem[] items = [.. Ui.Submenu(Ui.Submenu(window.MenuBar, "File"), MainMenu.RecentSolutions).Items.OfType<NativeMenuItem>()];
        Assert.Equal([MainWindow.NativeWords("B"), MainWindow.NativeWords("A")], items.Select(i => i.Header));
        items[0].Command!.Execute(null);
        Ui.Settle();
        InThisWindow(window);
        OpenedAs(window, b, "B", ["AppB"]);
        window.Close();

        MainWindow next = Started(LaunchOptions.Empty, workspaces.Server);
        OpenedAs(next, b, "B", ["AppB"]);
        next.Close();
    }

    private void Open_takes_a_project_beside_a_folders_solutions_as_the_workspace_alone_and_Recent_Solutions_reopens_it()
    {
        using IDisposable theme = TestsTheme();
        string tool = PathNames.Canonical(Path.Combine(Solutions(), "Tool.csproj"));
        MainWindow window = Started(LaunchOptions.Empty, workspaces.Server);

        Assert.Null(window.Open(tool));
        Ui.Settle();
        OpenedAs(window, tool, "Tool", ["Tool"]);
        ExplorerTree tree = window.ExplorerView.Tree;
        Assert.True(tree.IsSolutionView && tree.Rows[0].Kind == NodeKind.Project && tree.Rows.Any(r => r.Depth == 1 && r.Name == "Tool.cs"),
            $"The Solution view was to show Tool, its files under it; it shows [{string.Join(", ", tree.Rows.Select(r => $"{r.Kind} {r.Name}"))}]");
        Assert.Equal(("Tool", tool), (window.RecentSolutions[0].Title.Shown, window.RecentSolutions[0].Path));
        window.Close();

        MainWindow next = Started(LaunchOptions.Empty, workspaces.Server);
        OpenedAs(next, tool, "Tool", ["Tool"]);
        next.Close();
    }

    private void Open_opens_any_other_file_in_an_editor_a_binary_one_as_its_bytes_read_only_and_refuses_a_path_that_is_not_there()
    {
        using IDisposable theme = TestsTheme();
        string notes = Path.Combine(alpha, "notes.txt");
        File.WriteAllText(notes, "No solution\n");
        string blob = Path.Combine(alpha, "blob.bin");
        byte[] bytes = [(byte)'P', 0, (byte)'K', (byte)'\r', (byte)'\n', 0x7F, 0x90, 0xE9];
        File.WriteAllBytes(blob, bytes);
        MainWindow window = Started(LaunchOptions.Empty);

        string? why = window.Open(notes);
        Assert.True(why is null && window.EditorArea.Active?.Path == PathNames.Canonical(notes) && window.Folder is null,
            $"notes.txt was to open in an editor with no folder; Open said '{why}', shows {window.EditorArea.Active?.Path ?? "nothing"} and opened {window.Folder ?? "no folder"}");
        Assert.Equal("No solution\n", window.EditorArea.Active!.Text.Snapshot.ToString());

        why = window.Open(blob);
        Assert.True(why is null && window.EditorArea.Active?.Path == PathNames.Canonical(blob),
            $"blob.bin, a binary file, was to open as its bytes' text; Open said '{why}'");
        Assert.Equal("P\u2400K\u240D\n\u2421\u00B7\u00E9", window.EditorArea.Active!.Text.Snapshot.ToString());
        Assert.True(window.EditorArea.Active.IsReadOnly, "A binary file's tab should be read-only, since its text is no longer its bytes");
        window.Perform(AppActions.SaveAll);
        Ui.Settle();
        Assert.True(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(blob)), "A binary file shown as text should never be written over");

        why = window.Open(Path.Combine(alpha, "Gone.sln"));
        Assert.True(why?.EndsWith("Gone.sln was not opened: it does not exist", StringComparison.Ordinal) == true && window.Folder is null,
            $"Gone.sln, which is not there, was to be refused with the reason; Open said '{why}' and opened {window.Folder ?? "nothing"}");
        Assert.True(window.Status == why && window.Welcome.Notice == why, $"The status bar says '{window.Status}' and the Welcome screen '{window.Welcome.Notice}', not why");
        window.Close();
    }

    /// <summary>File lists Open Solution, Open Folder and Open File in that order after New Solution, as the project
    /// widget's menu does and Find Action finds them. Open Solution's panel offers the solutions and projects alone and
    /// opens the one chosen as the workspace; Open Folder's takes a folder, which opens; Open File's offers every file and
    /// opens the one chosen in the editor, a file of the folder where it lies inside it, a project outside it as its text,
    /// the folder staying the workspace.</summary>
    private void File_Open_Solution_Open_Folder_and_Open_File_ask_their_panels_and_open_a_workspace_a_folder_and_a_file()
    {
        using IDisposable theme = TestsTheme();
        string folder = Solutions();
        string b = PathNames.Canonical(Path.Combine(folder, "B.slnx"));
        string tool = PathNames.Canonical(Path.Combine(folder, "Tool.csproj"));
        string notes = Path.Combine(beta, "notes.txt");
        File.WriteAllText(notes, "Notes\n");
        MainWindow window = Started(LaunchOptions.Empty, workspaces.Server);
        Panels panels = new(window);
        try
        {
            string[] menu = [.. Ui.Submenu(window.MenuBar, "File").Items.OfType<NativeMenuItem>().Select(i => i.Header ?? string.Empty)];
            Assert.True(menu.Take(5).SequenceEqual(["New Solution…", "Open Solution…", "Open Folder…", "Open File…", "Clone Repository…"]),
                $"The File menu begins [{string.Join(", ", menu)}]");
            ContextMenu widget = window.ShowProjectMenu();
            string[] widgets = [.. widget.Items.OfType<Avalonia.Controls.MenuItem>().Select(i => i.Header as string ?? string.Empty)];
            widget.Close();
            Assert.True(widgets.Take(5).SequenceEqual(["New Solution…", "Open Solution…", "Open Folder…", "Open File…", "Clone Repository…"]),
                $"The project widget's menu begins [{string.Join(", ", widgets)}]");
            foreach (IReadOnlyList<IdeAction> found in (IReadOnlyList<IdeAction>[])[window.Actions.All, window.Actions.Find("open"), window.Actions.Find("open f")])
            {
                string[] opens = [.. found.Select(a => a.Id).Where(id => id is AppActions.OpenSolution or AppActions.OpenFolder or AppActions.OpenFile)];
                string[] expected = [.. ((string[])[AppActions.OpenSolution, AppActions.OpenFolder, AppActions.OpenFile]).Where(opens.Contains)];
                Assert.True(opens.Length >= 2 && opens.SequenceEqual(expected), $"Find Action lists the open actions as [{string.Join(", ", opens)}]");
            }

            panels.Next = b;
            MenuItem(window, "File", "Open Solution…").Command!.Execute(null);
            Ui.Settle();
            Assert.Equal(("file", "Open Solution", "Solutions and Projects: *.sln *.slnx *.slnf *.csproj *.vbproj *.fsproj *.sqlproj"), panels.Asked[^1]);
            OpenedAs(window, b, "B", ["AppB"]);

            panels.Next = beta;
            MenuItem(window, "File", "Open Folder…").Command!.Execute(null);
            Ui.Settle();
            Assert.Equal(("folder", "Open Folder", ""), panels.Asked[^1]);
            InThisWindow(window);
            Ui.Settle();
            Assert.Equal(PathNames.Canonical(beta), window.Folder);

            panels.Next = notes;
            MenuItem(window, "File", "Open File…").Command!.Execute(null);
            Ui.Settle();
            Assert.Equal(("file", "Open File", ""), panels.Asked[^1]);
            Assert.True(window.EditorArea.Active?.Path == PathNames.Canonical(notes) && window.Folder == PathNames.Canonical(beta),
                $"notes.txt was to open in the editor in the folder it lies in; the editor shows {window.EditorArea.Active?.Path ?? "nothing"} and the folder open is {window.Folder}");

            panels.Next = tool;
            MenuItem(window, "File", "Open File…").Command!.Execute(null);
            Ui.Settle();
            Assert.True(window.EditorArea.Active?.Path == tool && window.Folder == PathNames.Canonical(beta) && window.Asking is null && window.WorkspaceModel?.ProjectFile is null,
                $"Tool.csproj, outside the folder, was to open in the editor as its text; the editor shows {window.EditorArea.Active?.Path ?? "nothing"}, the folder open is "
                + $"{window.Folder}, {(window.Asking is null ? "nothing asked where" : "asked where to open it")}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The Welcome screen's tiles are New Solution, Open Solution, Open Folder, Open File and Clone Repository; with
    /// nothing open, Open Solution's opens the solution its panel takes, Open Folder's the folder, and Open File's a project
    /// as a file in the editor on its own, opening no workspace.</summary>
    private void The_Welcome_screens_Open_Solution_Open_Folder_and_Open_File_open_a_workspace_a_folder_and_a_file_on_its_own()
    {
        using IDisposable theme = TestsTheme();
        string folder = Solutions();
        string a = PathNames.Canonical(Path.Combine(folder, "A.sln"));
        string tool = PathNames.Canonical(Path.Combine(folder, "Tool.csproj"));
        File.WriteAllText(Path.Combine(alpha, "One.cs"), "class One { }\n");
        (string Tile, string Panel, string Title, string Types, string Picked, Action<MainWindow> Opened)[] tiles =
        [
            ("Open Solution", "file", "Open Solution", "Solutions and Projects: *.sln *.slnx *.slnf *.csproj *.vbproj *.fsproj *.sqlproj", a, w => OpenedAs(w, a, "A", ["AppA"])),
            ("Open Folder", "folder", "Open Folder", "", alpha, w => Assert.Equal(PathNames.Canonical(alpha), w.Folder)),
            ("Open File", "file", "Open File", "", tool, w => Assert.True(w.EditorArea.Active?.Path == tool && w.Folder is null,
                $"Tool.csproj was to open in the editor on its own; the editor shows {w.EditorArea.Active?.Path ?? "nothing"}, the folder open is {w.Folder ?? "none"}")),
        ];
        foreach ((string tile, string panel, string title, string types, string picked, Action<MainWindow> opened) in tiles)
        {
            // A new window's start, so it reopens nothing the window before it opened.
            MainWindow window = Started(LaunchOptions.Parse([LaunchOptions.NewWindowFlag]), workspaces.Server);
            Panels panels = new(window) { Next = picked };
            try
            {
                Button[] shown = [.. window.Welcome.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains(StyleClasses.WelcomeAction))];
                Assert.Equal(["New Solution", "Open Solution", "Open Folder", "Open File", "Clone Repository"], shown.Select(TileName));
                Ui.Click(shown.Single(b => TileName(b) == tile));
                Ui.Settle();
                Assert.Equal((panel, title, types), Assert.Single(panels.Asked));
                opened(window);
            }
            finally
            {
                window.Close();
            }
        }

        static string TileName(Button tile) =>
            tile.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains(StyleClasses.WelcomeActionTitle)).Text ?? string.Empty;
    }

    private void Clone_Repository_clones_into_the_folder_chosen_and_opens_the_clone_asking_whether_to_trust_it()
    {
        using IDisposable theme = TestsTheme();
        string source = TestFolders.Create("source-");
        File.WriteAllText(Path.Combine(source, "Readme.md"), "# Shared\n");
        TestGit.Init(source);
        string remotes = TestFolders.Create("remotes-");
        string bare = Path.Combine(remotes, "shared.git");
        TestGit.Run(remotes, "clone", "--bare", "-q", source, bare);
        string clones = TestFolders.Create("clones-");
        using IDisposable asked = WorkspaceTrust.Ask(PathNames.Canonical(clones));
        MainWindow window = Started(LaunchOptions.Empty);

        Assert.True(window.Perform(AppActions.CloneRepository));
        Ui.Settle();
        CloneDialog dialog = Assert.Single(window.OwnedWindows.OfType<CloneDialog>());
        dialog.Folder = clones;
        Type(dialog, bare);
        Assert.Equal(Path.Combine(clones, "shared"), dialog.Destination);
        Ui.Press(dialog, "ENTER");
        Ui.Settle();

        string cloned = PathNames.Canonical(Path.Combine(clones, "shared"));
        Assert.True(dialog.Problem is null, $"The clone failed: {dialog.Problem}");
        Assert.False(dialog.IsVisible, "The dialog stayed open over the clone made");
        Assert.True(window.Folder == cloned, $"The clone was made, but the window opened {window.Folder ?? "nothing"} rather than it");
        Assert.True(File.Exists(Path.Combine(cloned, "Readme.md")), "The clone does not hold the repository's file");
        Ui.WaitFor(() => window.Vcs.Repository is not null, "the clone's repository");
        Assert.Equal(cloned, window.RecentSolutions[0].Path);
        Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the clone's trust asked for");
        Assert.False(WorkspaceTrust.Trusts(cloned), "A clone was trusted with nobody asked");
        Ui.ClickButton(window.AskingTrust!, WindowWords.Trust.English);
        Ui.WaitFor(() => WorkspaceTrust.Trusts(cloned), "the clone trusted once the person says so");
        window.Close();
    }

    /// <summary>Clone Repository from a remote that asks for a login asks the person over the dialog, and clones once they
    /// sign in.</summary>
    private void Clone_Repository_asks_for_the_login_a_remote_asks_for_and_clones_once_signed_in()
    {
        using IDisposable theme = TestsTheme();
        string source = TestFolders.Create("source-");
        File.WriteAllText(Path.Combine(source, "Readme.md"), "# Shared\n");
        TestGit.Init(source);
        string served = TestFolders.Create("served-");
        using StandInGitRemote remote = new(served);
        TestGit.Run(served, "clone", "--bare", "-q", source, remote.Repository);
        string clones = TestFolders.Create("clones-");
        MainWindow window = Started(LaunchOptions.Empty);
        CloneDialog dialog = window.ShowCloneRepository();
        Ui.Settle();
        dialog.Folder = clones;
        Type(dialog, remote.Url);
        Ui.Press(dialog, "ENTER");

        Ui.PumpUntil(() => dialog.Question is { IsVisible: true }, $"the clone's question for the login {remote.Url} asks for");
        GitQuestionDialog asked = DialogButtonsTests.Check(dialog.Question!);
        Assert.Equal($"Sign in to {remote.Place}", asked.Title);
        asked.KeyTextInput(StandInGitRemote.User);
        Ui.Press(asked, "TAB");
        asked.KeyTextInput(StandInGitRemote.Password);
        Ui.Press(asked, "ENTER", settle: false);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.True(BackgroundWork.Pending > 0, "Once signed in, the clone's work was let go while git still cloned, so a wait for the IDE to settle could end before the clone");
        Ui.Settle();
        Assert.True(dialog.Problem is null, $"The clone failed once signed in: {dialog.Problem}");
        Assert.True(File.Exists(Path.Combine(clones, "repo", "Readme.md")), "The clone made once signed in does not hold the repository's file");
        window.Close();
    }

    private void Clone_Repository_says_why_a_URL_could_not_be_cloned_and_leaves_nothing_behind()
    {
        using IDisposable theme = TestsTheme();
        string clones = TestFolders.Create("clones-");
        MainWindow window = Started(LaunchOptions.Empty);
        CloneDialog dialog = window.ShowCloneRepository();
        Ui.Settle();
        dialog.Folder = clones;

        Button clone = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.IsDefault);
        Point stood = clone.TranslatePoint(default, dialog)!.Value;
        Ui.Click(clone);
        Assert.Equal(VcsWords.UrlNeeded.Shown, dialog.Problem);
        Assert.True(clone.TranslatePoint(default, dialog) == stood, $"Saying what is missing moved Clone from {stood} to {clone.TranslatePoint(default, dialog)}, from under the pointer that pressed it");
        Type(dialog, "h");
        Assert.True(dialog.Url == "h" && dialog.Problem is null, $"The keys typed after the refusal left the URL at \"{dialog.Url}\", the dialog saying {dialog.Problem ?? "nothing"}, where the empty field takes them and the problem goes");
        dialog.Folder = Path.Combine(clones, string.Join(Path.DirectorySeparatorChar, Enumerable.Repeat("a folder of some length", 8)));
        dialog.Url = "https://example.com/shared.git";
        Ui.Settle();
        TextBlock into = dialog.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == VcsWords.ClonesInto(Words.Verbatim(dialog.Destination!)).Shown);
        string shown = string.Concat(into.TextLayout.TextLines.SelectMany(l => l.TextRuns).Select(r => r.Text.ToString()));
        string before = into.Text![..into.Text!.IndexOf(dialog.Destination!, StringComparison.Ordinal)];
        Assert.True(shown.StartsWith(before, StringComparison.Ordinal) && shown.EndsWith("shared", StringComparison.Ordinal) && shown.Length < into.Text!.Length,
            $"Where a long folder's clone goes is said as '{shown}', where its words stay and its path gives way");
        dialog.Folder = clones;
        dialog.Url = string.Empty;

        string missing = Path.Combine(clones, "missing.git");
        Type(dialog, missing);
        Ui.Press(dialog, "ENTER");
        Ui.Settle();
        Assert.True(dialog.Problem?.Contains("does not exist", StringComparison.Ordinal) == true,
            $"Cloning {missing}, which is not there, was to say it does not exist; it says: {dialog.Problem ?? "nothing"}");
        Assert.True(dialog.IsVisible, "The dialog closed on a clone that failed, taking the URL to correct with it");
        Assert.Null(window.Folder);
        Assert.Empty(Directory.EnumerateFileSystemEntries(clones));
        dialog.Close();
        window.Close();
    }

    private void Cancel_stops_a_clone_under_way_and_removes_what_it_made()
    {
        using IDisposable theme = TestsTheme();
        string clones = TestFolders.Create("clones-");
        // A server that takes git's request and never answers it, as one far away and stuck would.
        using TcpListener server = new(IPAddress.Loopback, 0);
        server.Start();
        List<TcpClient> asked = [];
        Task<TcpClient> accepted = server.AcceptTcpClientAsync(TestContext.Current.CancellationToken).AsTask();
        int? git = null;
        EventHandler<ChildStart> started = (_, child) => git = child.Command.Contains(" clone --progress ", StringComparison.Ordinal) ? child.ProcessId : git;
        ChildProcesses.Started += started;
        MainWindow window = Started(LaunchOptions.Empty);
        try
        {
            CloneDialog dialog = window.ShowCloneRepository();
            Ui.Settle();
            dialog.Folder = clones;
            Type(dialog, $"http://127.0.0.1:{((IPEndPoint)server.LocalEndpoint).Port}/stuck.git");
            // Pressed without waiting for the clone, which waits for the server.
            dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
            dialog.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
            asked.Add(Ui.AwaitPumped(accepted, "git to ask the server for the repository"));
            Assert.True(dialog.IsCloning, "git asked the server, but the dialog does not say it is cloning");
            Assert.True(Directory.Exists(Path.Combine(clones, "stuck")), "git asked the server before making the clone's folder");
            int[] running = [git!.Value, .. Processes.Descendants(git.Value)];

            // The dialog Escape closes takes no key's release.
            dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
            Ui.Settle();
            Assert.False(dialog.IsVisible, "Cancel left the dialog open");
            Assert.Null(window.Folder);
            Assert.All(running, id => Assert.True(Processes.Gone(id), $"Cancel left git running: {Processes.Describe(id)}"));
            Assert.False(Directory.Exists(Path.Combine(clones, "stuck")), "Cancel left the folder the clone had begun");

            // What a link of the clone leads to is no part of it, which a read-only file there tells.
            string begun = Path.Combine(clones, "begun"), beside = Path.Combine(clones, "beside"), own = Path.Combine(beside, "own.txt");
            Directory.CreateDirectory(begun);
            Directory.CreateDirectory(beside);
            File.WriteAllText(own, "own");
            File.SetAttributes(own, FileAttributes.ReadOnly);
            if (!OperatingSystem.IsWindows())
            {
                Directory.CreateSymbolicLink(Path.Combine(begun, "linked"), beside);
                Ui.Await(CloneDialog.RemoveAsync(begun, existed: false), "what the clone made to go");
                Assert.False(Directory.Exists(begun), "Cancel left the folder the clone had begun where it holds a link");
                Assert.True(File.GetAttributes(own).HasFlag(FileAttributes.ReadOnly), "Cancel changed a file beside the clone, through a link the clone holds");
            }
            File.SetAttributes(own, FileAttributes.Normal);
        }
        finally
        {
            ChildProcesses.Started -= started;
            foreach (TcpClient client in asked)
            {
                client.Dispose();
            }
            window.Close();
        }
    }

    private void Close_Solution_saves_its_files_ends_what_it_runs_and_shows_the_Welcome_screen_with_it_first_among_the_recent_ones()
    {
        using IDisposable theme = TestsTheme();
        // A step of the build that would run for ten minutes, writing its process's id.
        string app = Path.Combine(alpha, "App");
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(app, "App.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>{TestProjects.Framework}</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
              <Target Name="Linger" BeforeTargets="Build" Condition="'$(DesignTimeBuild)' != 'true'">
                <Exec Condition="'$(OS)' != 'Windows_NT'" Command="echo $$ &gt; build.pid; exec sleep 600" />
                <Exec Condition="'$(OS)' == 'Windows_NT'" Command="powershell -NoProfile -Command &quot;Set-Content -Path build.pid -Value $PID; Start-Sleep -Seconds 600&quot;" />
              </Target>
            </Project>
            """);
        string program = Path.Combine(app, "Program.cs");
        File.WriteAllText(program, "Console.WriteLine(\"Hello\");\n");
        string solution = PathNames.Canonical(Path.Combine(alpha, "App.slnx"));
        File.WriteAllText(solution, "<Solution>\n  <Project Path=\"App/App.csproj\" />\n</Solution>\n");
        MainWindow window = Started(LaunchOptions.Empty with { Workspace = solution });
        OwnProcess step = default;
        try
        {
            window.OpenFile(program);
            Ui.Settle();
            int server = window.CSharpService?.Session?.Server.ProcessId ?? throw new InvalidOperationException("The language server did not start");

            // A build under way, and an edit made since it saved the files.
            window.Perform(AppActions.Build);
            step = OwnProcess.Of(Processes.WrittenId(Path.Combine(app, "build.pid"), "the build's step to start"));
            window.KeyTextInput("// edited ");
            Assert.True(window.EditorArea.Active!.IsModified, "The edit typed did not reach the file");

            NativeMenuItem close = Ui.Submenu(window.MenuBar, "File").Items.OfType<NativeMenuItem>().Single(i => i.Header == "Close Solution");
            Assert.True(close.IsEnabled, "File > Close Solution cannot run with a solution open");
            close.Command!.Execute(null);
            Ui.Settle();

            Assert.True(window.Folder is null && Shown(window), $"Close Solution left {window.Folder ?? "no folder"} open, the Welcome screen {(Shown(window) ? "shown" : "not shown")}");
            Assert.Equal("Welcome to Passenger", window.Title);
            Assert.Equal(solution, window.Welcome.Rows.FirstOrDefault()?.Path);
            Assert.Empty(window.EditorArea.Documents);
            Assert.Empty(window.ExplorerView.Tree.Rows);
            Assert.Equal("// edited Console.WriteLine(\"Hello\");\n", File.ReadAllText(program));
            Assert.False(window.IsBuilding, "The build still runs once its solution is closed");
            Assert.True(Processes.Gone(step.Id), $"The build's step went on running once its solution was closed: {Processes.Describe(step.Id)}");
            Assert.Null(window.CSharpService);
            Assert.True(Processes.Gone(server), "The language server went on running once its solution was closed");
            Assert.False(MenuItem(window, "File", "Close Solution").IsEnabled, "Close Solution can still run with nothing open");

            File.Delete(Path.Combine(app, "build.pid"));
            window.OpenRecent(solution);
            Ui.Settle();
            Assert.Equal(PathNames.Canonical(alpha), window.Folder);
            Assert.Equal("Program.cs", window.EditorArea.Active?.Name);
            Assert.False(Shown(window), "The Welcome screen shows over the solution opened again");
        }
        finally
        {
            step.Kill();
            window.Close();
        }
    }

    private static NativeMenuItem MenuItem(MainWindow window, string menu, string title) =>
        Ui.Submenu(window.MenuBar, menu).Items.OfType<NativeMenuItem>().Single(i => i.Header == title);

    /// <summary>The window a person starts, as the app makes it: its layout and settings kept in the test's state folder,
    /// then the command line taken; on a warm server when given one, which it takes up only for what it opens.</summary>
    private MainWindow Started(LaunchOptions options, Passenger.App.CSharp.WarmServer? warm = null, bool settle = true)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, WarmServer = warm };
        window.Show();
        window.KeepLayout();
        window.KeepSettings();
        window.Start(options);
        if (settle)
        {
            Ui.Settle();
        }
        return window;
    }

    private static string Name(string folder) => Path.GetFileName(folder);

    /// <summary>The Open Solution question, asked as another folder or solution opens over the one open, answered This
    /// Window by its button.</summary>
    private static void InThisWindow(MainWindow window)
    {
        OpenProjectDialog asked = window.Asking ?? throw new InvalidOperationException("Opening another folder over one open did not ask where");
        Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(asked).OfType<Button>().First(b => (string?)b.Content == WindowWords.ThisWindow.English));
    }

    /// <summary>The class's folder named A holding A.sln (AppA), B.slnx (AppB) and, beside them, the project Tool.csproj.</summary>
    private string Solutions() => PathNames.Canonical(workspaces.PathOf("A"));

    /// <summary>A folder of several workspaces, the class's own, restored once for the tests that open them, which only
    /// read it; and the warm server their windows share. All.slnx, beside A, is only what restores its three projects.</summary>
    public sealed class Workspaces : SharedProject
    {
        public Workspaces()
            : base("solutions-")
        {
            string folder = PathOf("A");
            string project = TestProjects.Library();
            Directory.CreateDirectory(Path.Combine(folder, "AppA"));
            Directory.CreateDirectory(Path.Combine(folder, "AppB"));
            File.WriteAllText(Path.Combine(folder, "AppA", "AppA.csproj"), project);
            File.WriteAllText(Path.Combine(folder, "AppB", "AppB.csproj"), project);
            File.WriteAllText(Path.Combine(folder, "Tool.csproj"), project);
            File.WriteAllText(Path.Combine(folder, "Tool.cs"), "class Tool { }\n");
            File.WriteAllText(Path.Combine(folder, "A.sln"),
                "Microsoft Visual Studio Solution File, Format Version 12.00\n" +
                "Project(\"{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}\") = \"AppA\", \"AppA\\AppA.csproj\", \"{0F7C6F3B-9D31-4B0B-8B9C-3E2B1D3F0A11}\"\nEndProject\n");
            File.WriteAllText(Path.Combine(folder, "B.slnx"), "<Solution>\n  <Project Path=\"AppB/AppB.csproj\" />\n</Solution>\n");
            File.WriteAllText(PathOf("All.slnx"), "<Solution>\n  <Project Path=\"A/AppA/AppA.csproj\" />\n  <Project Path=\"A/AppB/AppB.csproj\" />\n  <Project Path=\"A/Tool.csproj\" />\n</Solution>\n");
            // A build makes each project's bin, which a reset would take for a file the test added: made now, the folders stay as reset.
            foreach (string made in (string[])[folder, Path.Combine(folder, "AppA"), Path.Combine(folder, "AppB")])
            {
                Directory.CreateDirectory(Path.Combine(made, "bin"));
            }
        }
    }

    /// <summary>That the window has a solution or project as its workspace, as a person sees it and the language server
    /// loads it: its folder open, its name at the Explorer's top and in the title, its projects, and those the server
    /// opens (the solution, or the project alone).</summary>
    private static void OpenedAs(MainWindow window, string path, string name, string[] projects)
    {
        Lsp.RoslynSession? server = window.CSharpService?.Session;
        string has = $"the folder {window.Folder}, {window.ExplorerView.Tree.Rows.FirstOrDefault()?.Name} at the Explorer's top, the title " +
            $"'{window.Title}', the projects [{string.Join(", ", window.WorkspaceModel?.Projects.Select(p => p.Name) ?? [])}], and the language " +
            $"server opened {server?.Solution ?? string.Join(", ", server?.Projects ?? [])}";
        bool solution = path.EndsWith(".sln", StringComparison.Ordinal) || path.EndsWith(".slnx", StringComparison.Ordinal);
        Assert.True(window.Folder == Path.GetDirectoryName(path) && window.ExplorerView.Tree.Rows.FirstOrDefault()?.Name == name && window.Title == name
            && window.WorkspaceModel?.Projects.Select(p => p.Name).SequenceEqual(projects) == true
            && (solution ? server?.Solution == path : server is { Solution: null } && server.Projects.SequenceEqual([path])),
            $"{Path.GetFileName(path)} was to be the workspace; the window has {has}");
    }

    /// <summary>Whether the window shows its Welcome screen: in it, and not hidden.</summary>
    private static bool Shown(MainWindow window) => TopLevel.GetTopLevel(window.Welcome) == window && window.Welcome.IsEffectivelyVisible;

    /// <summary>Text typed where the keys are.</summary>
    private static void Type(TopLevel window, string text)
    {
        window.KeyTextInput(text);
        Ui.Settle();
    }

    /// <summary>The system's file and folder panels a window asks, answered for the person: each ask kept as the panel's
    /// kind, its title and the types it offers ("" for every file), and <see cref="Next"/> given as chosen.</summary>
    private sealed class Panels
    {
        public Panels(MainWindow window)
        {
            window.PickFiles = (title, types, _) =>
            {
                Asked.Add(("file", title.English, string.Join("; ", (types ?? []).Select(t => $"{t.Name}: {string.Join(" ", t.Patterns ?? [])}"))));
                return Task.FromResult<IReadOnlyList<string>>(Next is { } next ? [next] : []);
            };
            window.PickFolder = (title, _) =>
            {
                Asked.Add(("folder", title.English, string.Empty));
                return Task.FromResult(Next);
            };
        }

        public List<(string Panel, string Title, string Types)> Asked { get; } = [];

        /// <summary>What the person chooses in the next panel, or null to cancel it.</summary>
        public string? Next { get; set; }
    }

    /// <summary>Puts the tests' theme back once a window that keeps its settings has put the person's in force.</summary>
    private static IDisposable TestsTheme() => new ThemeBack(Avalonia.Application.Current!.RequestedThemeVariant);

    private sealed class ThemeBack(Avalonia.Styling.ThemeVariant? theme) : IDisposable
    {
        public void Dispose() => Avalonia.Application.Current!.RequestedThemeVariant = theme;
    }
}
