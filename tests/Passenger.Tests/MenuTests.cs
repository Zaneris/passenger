using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.Testing;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>The main menu: its menus from the action catalog, each item with the shortcut the keymap gives it now and
/// disabled where it cannot run; an item chosen runs its action, an editing one where the focus is. The toolbar's menus,
/// opened by a click, take the keys. A submenu opens beside its item, never over it.</summary>
[AboutMacOS]
public sealed class MenuTests : IDisposable
{
    private readonly string folder = TestFolders.Create("menu-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Every menu shows its actions' keys, greys what cannot run and runs what is chosen, a toolbar menu and
    /// the main menu bar take the keys and give them back, and macOS's application menu holds its items, as one flow,
    /// each step the check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void The_menus_show_each_actions_keys_run_what_is_chosen_and_give_the_keys_back()
    {
        Flow.StepApart<MenuTests>("the menus show each actions shortcut disable what cannot run and run what is chosen", t => t.The_menus_show_each_actions_shortcut_disable_what_cannot_run_and_run_what_is_chosen());
        Flow.StepApart<MenuTests>("the editors menu shows a chord for an action whose keys are all chords", t => t.The_editors_menu_shows_a_chord_for_an_action_whose_keys_are_all_chords());
        Flow.StepApart<MenuTests>("an editor tabs menu copies its files path and opens it in the file manager or a terminal", t => t.An_editor_tabs_menu_copies_its_files_path_and_opens_it_in_the_file_manager_or_a_terminal());
        Flow.StepApart<MenuTests>("a toolbar menu opened by a click takes the keys so escape closes it and the arrows and enter choose", t => t.A_toolbar_menu_opened_by_a_click_takes_the_keys_so_escape_closes_it_and_the_arrows_and_enter_choose());
        Flow.StepApart<MenuTests>("the main menu bar takes the keys as a menu bar does and gives them back to the editor", t => t.The_main_menu_bar_takes_the_keys_as_a_menu_bar_does_and_gives_them_back_to_the_editor());
        Flow.StepApart<MenuTests>("the main menu as a bar shows the menus the toolbar has room for and the rest behind its button", t => t.The_main_menu_as_a_bar_shows_the_menus_the_toolbar_has_room_for_and_the_rest_behind_its_button());
        Flow.StepApart<MenuTests>("Settings applied again keep the menu bar macOS was given with each menu once", t => t.Settings_applied_again_keep_the_menu_bar_macOS_was_given_with_each_menu_once());
    }

    /// <summary>Every kind of menu is as wide as its own words and keys need, a name in it giving way, a submenu opens beside its item, and the pointer
    /// crossing to it or resting in its shadow keeps it open, as one flow, each step in an instance of its
    /// own.</summary>
    [AvaloniaFact]
    public void Menus_and_submenus_open_within_their_width_and_stay_open_under_the_pointer()
    {
        Flow.StepApart<MenuTests>("every kind of menu stops at one width for a name its words giving way inside it and stands wider for the menus own words", t => t.Every_kind_of_menu_stops_at_one_width_for_a_name_its_words_giving_way_inside_it_and_stands_wider_for_the_menus_own_words());
        Flow.StepApart<MenuTests>("items naming one long test keep their own words in every language and none is cut beside room", t => t.Items_naming_one_long_test_keep_their_own_words_in_every_language_and_none_is_cut_beside_room());
        Flow.StepApart<MenuTests>("no menu of the main menu cuts a title or its keys in any language in the smallest window", t => t.No_menu_of_the_main_menu_cuts_a_title_or_its_keys_in_any_language_in_the_smallest_window());
        Flow.StepApart<MenuTests>("a menu in less room than its words and keys need ends its keys before a title", t => t.A_menu_in_less_room_than_its_words_and_keys_need_ends_its_keys_before_a_title());
        Flow.StepApart<MenuTests>("a submenu opens beside its item its shadow over none of it whichever side it opens", t => t.A_submenu_opens_beside_its_item_its_shadow_over_none_of_it_whichever_side_it_opens());
        Flow.StepApart<MenuTests>("a pointer in a submenus shadow along its edge keeps it open with no close and open again", t => t.A_pointer_in_a_submenus_shadow_along_its_edge_keeps_it_open_with_no_close_and_open_again());
        Flow.StepApart<MenuTests>("a pointer carried from an item across the gap into its submenu keeps it open and reaches its items", t => t.A_pointer_carried_from_an_item_across_the_gap_into_its_submenu_keeps_it_open_and_reaches_its_items());
        Flow.StepApart<MenuTests>("a menus room and shadow stand only in a window the desktop draws see through", t => t.A_menus_room_and_shadow_stand_only_in_a_window_the_desktop_draws_see_through());
        Flow.StepApart<MenuTests>("under Hyprland every popup is its frame alone with nothing see through round it", t => t.Under_Hyprland_every_popup_is_its_frame_alone_with_nothing_see_through_round_it());
        Flow.StepApart<MenuTests>("the pointer over a menu a submenu or a flyout is the arrow whatever it was opened over", t => t.The_pointer_over_a_menu_a_submenu_or_a_flyout_is_the_arrow_whatever_it_was_opened_over());
    }

    private void Settings_applied_again_keep_the_menu_bar_macOS_was_given_with_each_menu_once()
    {
        MainWindow window = Ui.OpenFolder(folder);
        NativeMenu given = NativeMenu.GetMenu(window)!;
        int menus = given.Items.Count;

        // As a start and Settings' OK apply them.
        window.ApplySettings(window.Settings);
        window.ApplySettings(window.Settings);
        Ui.Settle();

        Assert.True(ReferenceEquals(given, NativeMenu.GetMenu(window)),
            "The window was given a second menu bar, which macOS's menu exporter refuses, ending Passenger at start");
        Assert.Equal(menus, given.Items.Count);
        Assert.Equal(given.Items.OfType<NativeMenuItem>().Select(i => i.Header).Distinct().Count(), given.Items.OfType<NativeMenuItem>().Count());
        window.Close();
    }

    /// <summary>macOS's application menu is the one the application holds as its setup ends, where the platform takes it
    /// before any window (with none, macOS shows Avalonia's own About): About Passenger, Check for Updates and Settings…
    /// on ⌘,, each running its action in the window in front, a second window adding none of them again.</summary>
    [AvaloniaFact]
    public void The_application_menu_macOS_takes_at_start_holds_About_Passenger_Check_for_Updates_and_Settings_each_run_in_the_window_in_front()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The application menu is macOS's");
        NativeMenu taken = TestApp.ApplicationMenuAtSetup
            ?? throw new Xunit.Sdk.XunitException("The application had no menu as its setup ended, where macOS takes it, so macOS's menu bar shows Avalonia's About and none of Passenger's");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Assert.True(ReferenceEquals(taken, MainWindow.ApplicationMenu),
            "The window gave the application another menu than the one macOS took as Passenger started, which macOS never shows");
        string[] Shown() => [.. taken.Items.Select(i => (i as NativeMenuItem)?.Header ?? "-")];
        Assert.Equal(["About Passenger", "Check for Updates", "-", "Settings…"], Shown());
        NativeMenuItem Item(string title) => taken.Items.OfType<NativeMenuItem>().Single(i => i.Header == title);
        Assert.True(new KeyGesture(Key.OemComma, KeyModifiers.Meta).Equals(Item("Settings…").Gesture),
            $"Settings… shows {Item("Settings…").Gesture?.ToString() ?? "no keys"} in the application menu, not ⌘,");

        Item("About Passenger").Command!.Execute(null);
        Ui.Settle();
        Assert.IsType<AboutDialog>(window.Frontmost).Close();
        Ui.Settle();
        Item("Settings…").Command!.Execute(null);
        Ui.Settle();
        Assert.IsType<Passenger.App.Settings.SettingsDialog>(window.Frontmost).Close();
        Ui.Settle();
        Item("Check for Updates").Command!.Execute(null);
        Ui.Settle();
        // The run's release feed is a closed port, so the check that ran says it could not ask.
        Assert.StartsWith("Could not check for updates: ", window.Status);

        MainWindow second = PassengerApp.NewWindow(window);
        Ui.Settle();
        Assert.Equal(["About Passenger", "Check for Updates", "-", "Settings…"], Shown());
        Item("About Passenger").Command!.Execute(null);
        Ui.Settle();
        Assert.True(second.Frontmost is AboutDialog && window.Frontmost is not AboutDialog,
            "About Passenger chosen from the application menu did not open over the window in front, the newer one");
        second.Frontmost.Close();
        second.Close();
        window.Close();
    }

    /// <summary>An editor tab's menu offers what the Explorer's row offers for its file: Copy Path, and Open In's file
    /// manager and terminal, an HTML page's browser too.</summary>
    private void An_editor_tabs_menu_copies_its_files_path_and_opens_it_in_the_file_manager_or_a_terminal()
    {
        string one = Path.Combine(folder, "One.cs");
        File.WriteAllText(one, "class One { }\n");
        MainWindow window = Ui.OpenFolder(folder);
        window.OpenFile(one);
        Ui.Settle();
        Control tab = window.EditorArea.ActiveGroup.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.Text == "One.cs" && t.Classes.Contains(StyleClasses.TabName)).FindAncestorOfType<Border>()!;
        Ui.ChooseFromMenu(tab, "Copy Path");
        Ui.WaitFor(() => Ui.Clipboard(window) == window.EditorArea.Active!.Path, "the tab's file's path on the clipboard");
        tab.RaiseEvent(new ContextRequestedEventArgs());
        Ui.Settle();
        MenuItem openIn = tab.ContextMenu!.Items.OfType<MenuItem>().FirstOrDefault(i => (string?)i.Header == "Open In")
            ?? throw new Xunit.Sdk.XunitException("The tab's menu has no Open In");
        Assert.Equal([window.Actions[AppActions.RevealInFileManager]!.Title.English, "Open in Terminal"], openIn.Items.OfType<MenuItem>().Select(i => i.Header as string));
        Assert.True(openIn.Items.OfType<MenuItem>().All(i => i.IsEnabled), "Open In's items are greyed on a file shown in a tab");
        tab.ContextMenu.Close();

        string page = Path.Combine(folder, "page.html");
        File.WriteAllText(page, "<p>Hi</p>\n");
        window.OpenFile(page);
        Ui.Settle();
        Control pageTab = window.EditorArea.ActiveGroup.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.Text == "page.html" && t.Classes.Contains(StyleClasses.TabName)).FindAncestorOfType<Border>()!;
        Ui.ChooseFromMenu(pageTab, "Open In", "Open in Browser");
        Assert.Contains(window.Browsed, uri => uri.IsFile && uri.LocalPath.EndsWith("page.html", StringComparison.Ordinal));
        window.Close();
    }

    private void The_menus_show_each_actions_shortcut_disable_what_cannot_run_and_run_what_is_chosen()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        MainWindow window = Ui.OpenFolder(folder);
        window.OpenFile("One.cs");
        Ui.Settle();
        NativeMenu bar = window.MenuBar;
        Assert.Equal(["File", "Edit", "View", "Navigate", "Code", "Refactor", "Build", "Run", "Tests", "Tools", "Git", "Window", "Help"],
            bar.Items.OfType<NativeMenuItem>().Select(i => i.Header));
        // Each entry has a place of its own, so a menu reads in its places' order, never the order its actions were added in.
        string[] shared = [.. MainMenu.SharedPlaces(window.Actions.All).Select(s => $"{s.Place.Path} ({s.Place.Group}, {s.Place.Order}): {string.Join(", ", s.Named)}")];
        Assert.True(shared.Length == 0, $"Menu entries share a place, so their order is their registration's: {string.Join("; ", shared)}");

        NativeMenuItem saveAll = Item(Open(bar, "File"), "Save All");
        Shortcut keys = AppActions.Keymap().ShortcutsFor(AppActions.SaveAll)[0];
        Assert.Equal(new KeyGesture(keys.First.Key, keys.First.Modifiers), saveAll.Gesture);

        // Nothing is being debugged: stepping cannot run; a toggled breakpoint can.
        NativeMenu run = Open(bar, "Run");
        Assert.False(Item(run, "Step Over").IsEnabled);
        Assert.True(Item(run, "Toggle Breakpoint").IsEnabled);

        Item(Open(Open(bar, "Window"), "Editor Tabs"), "Split Right").Command!.Execute(null);
        Ui.Settle();
        Assert.Equal(2, window.EditorArea.Groups.Count);
        NativeMenu toolWindows = Open(Open(bar, "View"), MainMenu.ToolWindows);
        Item(toolWindows, "Problems").Command!.Execute(null);
        Ui.Settle();
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Problems));

        window.EditorArea.CodeEditor.Focus();
        Item(Open(bar, "Edit"), "Select All").Command!.Execute(null);
        Assert.Equal("class One { }\n".Length, window.EditorArea.CodeEditor.Selections.Primary.Length);
        Ui.Run(window, AppActions.GoToFile);
        TextBox query = Assert.IsType<TextBox>(window.FocusManager?.GetFocusedElement());
        query.Text = "One";
        query.CaretIndex = 3;
        Item(Open(bar, "Edit"), "Select All").Command!.Execute(null);
        Assert.Equal(3, query.SelectionEnd - query.SelectionStart);
        window.Close();
    }

    /// <summary>A menu in the window shows an action whose keys are all chords with its first chord ("⌘E, C" for Code
    /// Cleanup), where a gesture could hold only one keystroke.</summary>
    private void The_editors_menu_shows_a_chord_for_an_action_whose_keys_are_all_chords()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        MainWindow window = Ui.OpenFolder(folder);
        window.OpenFile("One.cs");
        Ui.Settle();
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, AppActions.ShowContextMenu);
        Ui.WaitFor(() => window.OpenContextMenu is not null, "the editor's menu");
        Ui.Settle();
        Shortcut chord = AppActions.Keymap().ShortcutsFor(AppActions.CodeCleanup)[0];
        Assert.NotNull(chord.Second);
        MenuItem cleanup = window.OpenContextMenu!.Items.OfType<MenuItem>().First(i => i.Header as string == "Code Cleanup");
        string? shown = cleanup.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "PART_InputGestureText")?.Text;
        Assert.True(shown == chord.Display().Shown, $"Code Cleanup's item shows '{shown}' for its keys, not {chord.Display().Shown}");
        window.OpenContextMenu.Close();
        window.Close();
    }

    private void A_toolbar_menu_opened_by_a_click_takes_the_keys_so_escape_closes_it_and_the_arrows_and_enter_choose()
    {
        MainWindow window = Ui.OpenFolder(folder);
        window.SetConfigurations([new RunConfiguration { Name = "First" }, new RunConfiguration { Name = "Second" }], "First");
        Ui.Settle();

        // The main menu's button is there where the system has no menu bar of its own (not on macOS, where its place is hidden).
        string[] widgets = window.FindControl<Button>("MenuButton")!.IsEffectivelyVisible
            ? ["MenuButton", "ProjectButton", "BranchButton", "RunConfigButton"]
            : ["ProjectButton", "BranchButton", "RunConfigButton"];
        foreach (string widget in widgets)
        {
            ClickOpen(window, widget);
            Ui.Press(window, "ESCAPE");
            Assert.False(MenuOpen(window), $"Escape left the menu a click on {widget} opened still open: it never took the keys");

            // A dialog over the window (an agent's question) answered gives the window back the focus it had before the menu.
            ClickOpen(window, widget);
            ConfirmDialog question = new("Allow app_key?", "An agent wants to press keys in Passenger.", "Allow", "Deny") { Lasting = false };
            _ = question.ShowDialog<bool>(window);
            Ui.Settle();
            question.Close(true);
            Ui.Settle();
            Ui.Press(window, "ESCAPE");
            Assert.False(MenuOpen(window), $"Once a dialog over the window was answered, Escape left the menu a click on {widget} opened still open: the keys went back under it");
        }

        ClickOpen(window, "RunConfigButton");
        Ui.Press(window, "DOWN");
        Ui.Press(window, "DOWN");
        Ui.Press(window, "ENTER");
        Assert.False(MenuOpen(window), "Enter on a run configuration left its menu open");
        Assert.Equal("Second", window.Configuration?.Name);
        ClickOpen(window, "RunConfigButton");
        Ui.Press(window, "UP");
        Ui.Press(window, "UP");
        Ui.Press(window, "UP");
        Ui.Press(window, "ENTER");
        Assert.Equal("First", window.Configuration?.Name);
        window.Close();
    }

    private void The_main_menu_as_a_bar_shows_the_menus_the_toolbar_has_room_for_and_the_rest_behind_its_button()
    {
        // The menu on the toolbar, as on Windows and Linux, rather than in macOS's own menu bar.
        MainWindow.SystemMenuBar = false;
        MainWindow window = Ui.OpenFolder(folder, width: 1800);
        try
        {
            window.ApplySettings(window.Settings with { MainMenuLook = MainMenuLook.MenuBar });
            Ui.Settle();
            MainMenuPlace place = window.FindControl<MainMenuPlace>("MainMenuPlace")!;
            Button button = window.FindControl<Button>("MenuButton")!;
            Button[] titles = [.. place.Children.OfType<Button>().Where(b => b != button)];
            Assert.Equal(["File", "Edit", "View"], titles.Take(3).Select(t => t.Content as string));

            Assert.True(place.MenusShown == titles.Length, $"At 1800 wide the bar shows {place.MenusShown} of its {titles.Length} menus");
            Assert.True(button.Opacity == 0 && !button.IsHitTestVisible, "The main menu's button still shows beside a bar that holds every menu");
            Color words = window.TryFindResource(TokenKeys.TitleBar_Text, window.ActualThemeVariant, out object? token) && token is ISolidColorBrush own
                ? own.Color : throw new Xunit.Sdk.XunitException("The theme has no title bar words");
            Assert.All(titles, t => Assert.True(t.Foreground is ISolidColorBrush ink && ink.Color == words, $"The bar's {t.Content} is not in the title bar's own words"));

            Ui.Click(titles[0]);
            Ui.WaitFor(() => OpenMenuTitles(window).Contains("Open Solution…"), "the File menu");
            Ui.Click(titles[1]);
            Ui.WaitFor(() => OpenMenuTitles(window).Contains("Undo"), "the Edit menu in the File menu's place");
            Assert.False(OpenMenuTitles(window).Contains("Open Solution…"), "The File menu stayed open under the Edit menu");
            Hover(window, titles[2]);
            Ui.WaitFor(() => OpenMenuTitles(window).Contains("Recent Locations"), "the View menu, opened by the pointer moving over its title");
            Hover(window, titles[0]);
            Ui.WaitFor(() => OpenMenuTitles(window).Contains("Open Solution…"), "the File menu again, opened by the pointer moving back over its title");
            Ui.Press(window, "ESCAPE");
            Assert.False(MenuOpen(window), "Escape left the bar's File menu open: it never took the keys");
            Ui.Click(titles[1]);
            Ui.WaitFor(() => OpenMenuTitles(window).Contains("Undo"), "the Edit menu");
            Ui.Click(titles[1]);
            Assert.False(MenuOpen(window), "A click on the open Edit menu's title left it open");
            Ui.Click(titles[1]);
            Ui.WaitFor(() => OpenMenuTitles(window).Contains("Undo"), "the Edit menu, opened again by the next click");
            Ui.Press(window, "ESCAPE");

            window.Width = 1200;
            Ui.Settle();
            int shown = place.MenusShown;
            Assert.True(shown >= 2 && shown < titles.Length, $"At 1200 wide the bar shows {shown} of its {titles.Length} menus, where it has room for some but not all");
            Assert.True(button.Opacity == 1 && button.Bounds.Left >= titles[shown - 1].Bounds.Right, "The menus the bar has no room for are not behind a button after it");
            Assert.True(titles.Skip(shown).All(t => t.Opacity == 0 && !t.IsHitTestVisible), "A menu the bar has no room for still shows on it");
            ClickOpen(window, "MenuButton");
            Assert.Equal(titles.Skip(shown).Select(t => t.Content as string), OpenMenuTitles(window));
            Ui.Press(window, "ESCAPE");
            double project = window.FindControl<Button>("ProjectButton")!.Bounds.Width;

            window.ApplySettings(window.Settings with { MainMenuLook = MainMenuLook.Button });
            Ui.Settle();
            Assert.True(Math.Abs(window.FindControl<Button>("ProjectButton")!.Bounds.Width - project) < 0.5,
                $"Beside the bar the project's name was {project} wide, {window.FindControl<Button>("ProjectButton")!.Bounds.Width} without it: it narrowed while the bar still had menus to put behind its button");
            Assert.True(titles.All(t => t.Opacity == 0) && button.Opacity == 1, "With the main menu behind its button, the bar still shows");
            ClickOpen(window, "MenuButton");
            Assert.Equal(titles.Select(t => t.Content as string), OpenMenuTitles(window));
            Ui.Press(window, "ESCAPE");

            // A theme gives the bar where the person chose neither, and their button stands under it.
            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
            Ui.Settle();
            Assert.False(place.ShowsBar, "Cubicle's menu bar stands where the person chose the main menu behind its button");
            window.ApplySettings(window.Settings with { MainMenuLook = null });
            Ui.Settle();
            Assert.True(place is { ShowsBar: true, MenusShown: > 2 }, $"Cubicle, whose main menu is a menu bar, shows {place.MenusShown} menus on it");
            window.ApplySettings(window.Settings with { Look = null });
            Ui.Settle();
            Assert.False(place.ShowsBar, "Passenger's own theme chosen again left Cubicle's menu bar on the toolbar");
        }
        finally
        {
            MainWindow.SystemMenuBar = OperatingSystem.IsMacOS();
            window.Close();
        }
    }

    /// <summary>The bar takes the keys as a menu bar does: Alt tapped alone takes its first title, Left and Right move
    /// among the titles and, with a menu open, open the next one's, Down opens a menu, the open menu's title shows pressed,
    /// and Escape gives the keys back to the editor.</summary>
    private void The_main_menu_bar_takes_the_keys_as_a_menu_bar_does_and_gives_them_back_to_the_editor()
    {
        MainWindow.SystemMenuBar = false;
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "notes\n");
        MainWindow window = Ui.OpenFolder(folder, width: 1800);
        try
        {
            window.OpenFile("Notes.txt");
            window.ApplySettings(window.Settings with { MainMenuLook = MainMenuLook.MenuBar });
            window.EditorArea.CodeEditor.Focus();
            Ui.Settle();
            MainMenuPlace place = window.FindControl<MainMenuPlace>("MainMenuPlace")!;
            Button[] titles = [.. place.Children.OfType<Button>().Where(b => b.Tag is string)];

            TapAlt(window);
            Assert.True(Focused(window) == titles[0], $"Alt tapped alone gave the keys to {Focused(window)?.GetType().Name}, not the bar's File");
            Ui.Press(window, "RIGHT");
            Assert.True(Focused(window) == titles[1], "Right did not move from File to Edit");
            Ui.Press(window, "LEFT");
            Ui.Press(window, "LEFT");
            Assert.True(Focused(window) == titles[^1], "Left from File did not go round to the last title, Help");
            Ui.Press(window, "RIGHT");
            Assert.True(Focused(window) == titles[0], "Right from Help did not go round to File");

            Ui.Press(window, "DOWN");
            Ui.WaitFor(() => OpenMenuTitles(window).Contains("Open Solution…"), "the File menu, opened by Down");
            Assert.True(Focused(window) is MenuItem, $"The File menu opened by Down left the keys with {Focused(window)?.GetType().Name}");
            Assert.True(titles[0].Classes.Contains(StyleClasses.Open), "The open File menu's title does not show pressed");
            Ui.Press(window, "RIGHT");
            Ui.WaitFor(() => OpenMenuTitles(window).Contains("Undo"), "the Edit menu, opened by Right from File's");
            Assert.False(titles[0].Classes.Contains(StyleClasses.Open), "File's title still shows pressed with Edit's menu open");
            Assert.True(titles[1].Classes.Contains(StyleClasses.Open) && Focused(window) is MenuItem, "Edit's menu opened by Right is not shown pressed with the keys");
            Ui.Press(window, "LEFT");
            Ui.WaitFor(() => OpenMenuTitles(window).Contains("Open Solution…"), "the File menu again, opened by Left from Edit's");

            Ui.Press(window, "ESCAPE");
            Assert.False(MenuOpen(window), "Escape left the bar's menu open");
            Assert.True(Focused(window) == window.EditorArea.CodeEditor, $"Escape gave the keys to {Focused(window)?.GetType().Name}, not back to the editor");
            Assert.False(titles[0].Classes.Contains(StyleClasses.Open), "File's title still shows pressed with its menu closed");
            TapAlt(window);
            TapAlt(window);
            Assert.True(Focused(window) == window.EditorArea.CodeEditor, "Alt tapped again did not give the keys back to the editor");

            // On Cubicle's bar the keys' menus stand though each opening tells of a move where the pointer rests, until it does move.
            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle"), MainMenuLook = null });
            window.EditorArea.CodeEditor.Focus();
            Ui.Settle();
            Assert.True(place.ShowsBar, "Cubicle, whose main menu is a menu bar, shows none");
            Button git = titles.Single(t => t.Tag is "Git");
            Hover(window, git);
            TapAlt(window);
            Ui.Press(window, "RIGHT");
            Ui.Press(window, "RIGHT");
            Ui.Press(window, "DOWN");
            Rest(git);
            Assert.True(OpenTitle() == titles[2], $"With the pointer resting on Git, Alt, Right, Right and Down opened {OpenTitle()?.Tag ?? "no menu"}, not View");
            Ui.Press(window, "LEFT");
            Rest(git);
            Assert.True(OpenTitle() == titles[1], $"With the pointer resting on Git, Left from View's menu opened {OpenTitle()?.Tag ?? "no menu"}, not Edit");
            Hover(window, git);
            Ui.WaitFor(() => OpenTitle() == git, "Git's menu, opened by the pointer moving over its title");
            Ui.Press(window, "ESCAPE");

            // And where View's menu opens over a resting pointer, the keys choose in it, not the item come under the pointer.
            Point under = Ui.Centre(ViewByKeys()[2], window);
            Ui.Press(window, "ESCAPE");
            window.MouseMove(under + new Point(1, 1));
            window.MouseMove(under);
            Ui.Settle();
            MenuItem[] items = ViewByKeys();
            window.MouseMove(under);
            Ui.Settle();
            Assert.True(Ui.Centre(items[2], window) == under && Focused(window) == items[0],
                $"View's menu, opened by Down with {items[2].Header} at {Ui.Centre(items[2], window)} under a pointer resting at {under}, has the keys on {(Focused(window) as MenuItem)?.Header}, not on its first item, {items[0].Header}");
            Ui.Press(window, "DOWN");
            Assert.True(Focused(window) == items[1], $"Down moved from {items[0].Header} to {(Focused(window) as MenuItem)?.Header}, not to {items[1].Header}");
            window.MouseMove(under + new Point(6, 0));
            Ui.Settle();
            Assert.True(Focused(window) == items[2], $"The pointer moved over {items[2].Header}, and the keys stay on {(Focused(window) as MenuItem)?.Header}");
            Ui.Press(window, "ESCAPE");

            window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
            Ui.Press(window, "alt UP");
            window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
            Ui.Settle();
            Assert.False(Focused(window) is Button, "Alt released after another key gave the keys to the bar");
        }
        finally
        {
            MainWindow.SystemMenuBar = OperatingSystem.IsMacOS();
            window.ApplySettings(window.Settings with { Look = null });
            window.Close();
        }

        Button? OpenTitle() => window.FindControl<MainMenuPlace>("MainMenuPlace")!.Children.OfType<Button>().SingleOrDefault(t => t.Classes.Contains(StyleClasses.Open));

        // View's menu opened by Alt, Right, Right and Down: its items that can run.
        MenuItem[] ViewByKeys()
        {
            TapAlt(window);
            Ui.Press(window, "RIGHT");
            Ui.Press(window, "RIGHT");
            Ui.Press(window, "DOWN");
            Ui.WaitFor(() => OpenTitle() == window.FindControl<MainMenuPlace>("MainMenuPlace")!.Children.OfType<Button>().Single(t => t.Tag is "View"), "View's menu, opened by the keys");
            return [.. window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Single(p => p.IsEffectivelyVisible).Items.OfType<MenuItem>().Where(i => i.IsEffectivelyEnabled)];
        }

        void Rest(Button title)
        {
            window.MouseMove(Ui.Centre(title, window));
            Ui.Settle();
        }
    }

    /// <summary>Every kind of menu, a context menu (the editor's, a list's), a menu flyout (a widget's, a run icon's, the
    /// main menu's) and a submenu of each, stops at the one width for an item holding a name (Shell.axaml's
    /// Passenger.MenuWidth), the name giving way inside its frame (MenuTrimming) with nothing cut at its edge, and stands
    /// wider where an item's own words and keys need it, both whole.</summary>
    private void Every_kind_of_menu_stops_at_one_width_for_a_name_its_words_giving_way_inside_it_and_stands_wider_for_the_menus_own_words()
    {
        MainWindow window = OpenOne();
        try
        {
            double named = (double)window.FindResource(TokenKeys.MenuWidth)!;
            string name = string.Concat(Enumerable.Repeat("A_long_name_", 12));
            Words words = TestingWords.RunNamedUntilFailure(name);
            CodeEditor editor = window.EditorArea.CodeEditor;
            List<string> wrong = [];
            foreach (bool wide in (bool[])[false, true])
            {
                ContextMenu context = new() { ItemsSource = Items(wide).Append(Holding(wide)).ToArray() };
                context.Open(editor);
                Ui.Settle();
                Holds("A context menu", context, wide);
                Holds("A context menu's submenu", Submenu(context.Items.OfType<MenuItem>().Last()), wide);
                context.Close();
                Ui.Settle();
                MenuFlyout flyout = new() { ItemsSource = Items(wide).Append(Holding(wide)).ToArray() };
                flyout.ShowAt(editor);
                Ui.Settle();
                Holds("A menu flyout", window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().First(p => p.IsEffectivelyVisible), wide);
                Holds("A menu flyout's submenu", Submenu(flyout.ItemsSource!.OfType<MenuItem>().Last()), wide);
                flyout.Hide();
                Ui.Settle();
            }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));

            // An item of a long name, and with it, wide, one of the menu's own words with the longest keys a keymap gives.
            MenuItem[] Items(bool wide) => wide ? [Naming(words), OwnItem()] : [Naming(words)];

            MenuItem Holding(bool wide) => new() { Header = "More", ItemsSource = Items(wide) };

            void Holds(string what, Control menu, bool wide)
            {
                MenuRows rows = menu.GetVisualDescendants().OfType<MenuRows>().First();
                MenuItem[] items = [.. rows.Children.OfType<MenuItem>()];
                string shown = Shown(Title(items[0]));
                if (wide ? rows.Bounds.Width <= named : Math.Abs(rows.Bounds.Width - named) > 1)
                {
                    wrong.Add($"{what} {(wide ? "with an item of its own words and long keys" : "of a long name")} stands {rows.Bounds.Width:0.#} wide, where a name alone takes {named:0.#}");
                }
                if (!GivesWayInItsName(shown, words, name))
                {
                    wrong.Add($"{what} shows its long item as '{shown}', where its name gives way inside the menu's width and the words after it stand whole");
                }
                wrong.AddRange(items.Skip(1).SelectMany(item => new[] { Title(item), Keys(item) }).Where(Cut).Select(text => $"{what} ends its own words '{text!.Text}' as '{Shown(text)}' with the window {window.Width} wide"));
                wrong.AddRange(LayoutFaults.Of(window, menu, what));
            }
        }
        finally
        {
            window.Close();
        }

        static Control Submenu(MenuItem item)
        {
            item.Open();
            Ui.Settle();
            return item.GetVisualDescendants().OfType<Popup>().Single().Child!;
        }
    }

    /// <summary>The editor's three items for the test at its caret, Run, Debug and Run Until Failure, in every carried language,
    /// whichever quotes it writes round a name and whichever side of it its words stand: a name longer than the menu gives way
    /// inside itself alone, so the three stay told apart, and one that fits in the menu, wide for another item's keys, stands
    /// whole over the room those keys have beside other items (#3458).</summary>
    private void Items_naming_one_long_test_keep_their_own_words_in_every_language_and_none_is_cut_beside_room()
    {
        Border asked = new() { Background = Brushes.Transparent };
        Window window = new() { Width = 1000, Height = 300, Content = asked };
        window.Show();
        List<string> wrong = [];
        try
        {
            foreach (UiLanguage language in (UiLanguage[])[UiLanguage.English, .. LanguageSetting.Carried.Select(c => UiLanguage.Of(c.Name, LanguageSetting.Carried)!)])
            {
                UiLanguage.Put(language);
                foreach (bool beside in (bool[])[false, true])
                {
                    string name = beside ? "A_bigger_tank_lasts_longer" : string.Concat(Enumerable.Repeat("A_long_name_", 12));
                    Words[] words = [TestingWords.RunNamed(name), TestingWords.DebugNamed(name), TestingWords.RunNamedUntilFailure(name)];
                    MenuItem[] naming = [.. words.Select(Naming)];
                    ContextMenu menu = new() { ItemsSource = beside ? [.. naming, OwnItem(ActionTitles.CodeCleanup)] : naming };
                    menu.Open(asked);
                    Ui.Settle();
                    wrong.AddRange(naming.Zip(words).Where(item => beside ? Cut(Title(item.First)) : !GivesWayInItsName(Shown(Title(item.First)), item.Second, name))
                        .Select(item => $"{language.Tag} shows '{item.Second.Shown}' as '{Shown(Title(item.First))}' in a menu {menu.GetVisualDescendants().OfType<MenuRows>().First().Bounds.Width:0} wide"));
                    menu.Close();
                    Ui.Settle();
                }
            }
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
            window.Close();
        }
        Assert.True(wrong.Count == 0, $"A test's items lose the words that tell them apart, or are cut beside room to spare: {string.Join("; ", wrong)}");
    }

    private static MenuItem Naming(Words words) => new() { [ShownWords.HeaderProperty] = words };

    /// <summary>Whether words shown cut keep all that stands before and after the name they hold, the name alone giving way.</summary>
    private static bool GivesWayInItsName(string shown, Words words, string name)
    {
        string whole = words.Shown;
        int at = whole.IndexOf(name, StringComparison.Ordinal);
        return shown.Length < whole.Length && shown.Contains('…', StringComparison.Ordinal)
            && shown.StartsWith(whole[..at], StringComparison.Ordinal) && shown.EndsWith(whole[(at + name.Length)..], StringComparison.Ordinal);
    }

    /// <summary>The menus of the main menu, opened from its button in each carried language and in the pseudo-locale, whose
    /// words are 40% longer: every title and every shortcut stands whole in the smallest window (#3458).</summary>
    private void No_menu_of_the_main_menu_cuts_a_title_or_its_keys_in_any_language_in_the_smallest_window()
    {
        MainWindow.SystemMenuBar = false;
        MainWindow window = OpenOne();
        List<string> wrong = [];
        int widest = 0;
        try
        {
            window.Width = MainWindow.SmallestWidth;
            foreach (string tag in LanguageSetting.Carried.Select(c => c.Name).Append(UiLanguage.PseudoTag))
            {
                UiLanguage.Put(UiLanguage.Of(tag, LanguageSetting.Carried)!);
                Ui.Settle();
                ClickOpen(window, "MenuButton");
                foreach (MenuItem menu in window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().First(p => p.IsEffectivelyVisible).Items.OfType<MenuItem>().ToList())
                {
                    menu.Open();
                    Ui.Settle();
                    MenuRows rows = menu.GetVisualDescendants().OfType<Popup>().Single().Child!.GetVisualDescendants().OfType<MenuRows>().First();
                    widest = Math.Max(widest, (int)rows.Bounds.Width);
                    wrong.AddRange(rows.Children.OfType<MenuItem>().Where(item => !MenuRows.HoldsName(item) && (Cut(Title(item)) || Cut(Keys(item))))
                        .Select(item => $"{tag} {menu.Header}, {rows.Bounds.Width:0} wide, shows '{Shown(Title(item))}' with '{(Keys(item) is { } keys ? Shown(keys) : "no keys")}'"));
                    menu.Close();
                }
                CloseMainMenu(window);
            }
            double named = (double)window.FindResource(TokenKeys.MenuWidth)!;
            Assert.True(widest > named, $"The widest menu stands {widest} wide in every language, within what a name alone takes ({named:0}), so none was seen to grow for its own words");
            Assert.True(wrong.Count == 0, $"{wrong.Count} menu items are cut short with the window {window.Width} wide: {string.Join("; ", wrong.Take(20))}");
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
            Ui.Settle();
            MainWindow.SystemMenuBar = OperatingSystem.IsMacOS();
            window.Close();
        }
    }

    /// <summary>A menu in a window narrower than its words and keys: the keys end in an ellipsis with every title whole, and
    /// a title only once the keys have no room left; as the window widens both stand whole again.</summary>
    private void A_menu_in_less_room_than_its_words_and_keys_need_ends_its_keys_before_a_title()
    {
        Border asked = new() { Background = Brushes.Transparent };
        Window window = new() { Width = 900, Height = 300, Content = asked };
        window.Show();
        try
        {
            List<string> wrong = [];
            double whole = 0;
            foreach ((double less, bool keysCut, bool titleCut) in ((double, bool, bool)[])[(0, false, false), (30, true, false), (400, true, true), (0, false, false)])
            {
                window.Width = less == 0 ? 900 : whole - less;
                Ui.Settle();
                ContextMenu menu = new() { ItemsSource = new[] { OwnItem(), new MenuItem { Header = "One.cs" } } };
                menu.Open(asked);
                Ui.Settle();
                MenuItem item = menu.Items.OfType<MenuItem>().First();
                Rect frame = Placed(window, menu.GetVisualDescendants().OfType<Border>().First(b => b.BoxShadow.Count > 0));
                whole = less == 0 ? frame.Width + menu.Margin.Left + menu.Margin.Right : whole;
                if (Cut(Keys(item)) != keysCut || Cut(Title(item)) != titleCut || frame.Left < -0.5 || frame.Right > window.Width + 0.5)
                {
                    wrong.Add($"in a window {window.Width:0} wide the menu, at {frame}, shows '{Shown(Title(item))}' with '{Shown(Keys(item)!)}'");
                }
                menu.Close();
                Ui.Settle();
            }
            Assert.True(wrong.Count == 0, $"Of an item's keys and its title, the keys give way first and only for want of room: {string.Join("; ", wrong)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>An item of the IDE's own words, a sentence of them unless given, with the longest keys a keymap gives.</summary>
    private static MenuItem OwnItem(Words? words = null) => new()
    {
        [ShownWords.HeaderProperty] = words ?? Refusals.SolutionAnalysisOff,
        InputGesture = new KeyGesture(Key.F11, KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift | KeyModifiers.Meta),
    };

    /// <summary>An item's title, and its keys, as its template draws them.</summary>
    private static TextBlock Title(MenuItem item) => item.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First(p => p.Name == "PART_HeaderPresenter")
        .GetVisualDescendants().OfType<TextBlock>().First();

    private static TextBlock? Keys(MenuItem item) => item.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "PART_InputGestureText" && t.IsEffectivelyVisible);

    /// <summary>Whether words end in an ellipsis, or have no room even for that.</summary>
    private static bool Cut(TextBlock? words) => words is { Text.Length: > 0 } && (words.TextLayout.TextLines.Any(line => line.HasCollapsed) || string.IsNullOrWhiteSpace(Shown(words)));

    private static string Shown(TextBlock words) => string.Concat(words.TextLayout.TextLines.SelectMany(l => l.TextRuns).Select(r => r.Text.ToString()));

    /// <summary>A submenu opens beside its item, never over it, on whichever side it has room, in the editor's menu and the
    /// main menu alike: its frame starts past the item's chevron (or ends before the item, opened to the left), its first
    /// item in line with the item, and its popup, the room its shadow is drawn in too, lies over none of the item, since a
    /// desktop gives a popup the pointer across its whole rect and the item would lose it to the shadow.</summary>
    private void A_submenu_opens_beside_its_item_its_shadow_over_none_of_it_whichever_side_it_opens()
    {
        // The main menu behind the toolbar's button, as on Windows and Linux, rather than in macOS's own menu bar.
        MainWindow.SystemMenuBar = false;
        MainWindow window = OpenOne();
        try
        {
            (string What, Func<MenuItem> Item, Action Close)[] menus =
            [
                ("the editor's menu's Refactor, opened to the right", () => EditorMenuItem(window, left: false), () => window.OpenContextMenu!.Close()),
                ("the editor's menu's Refactor, opened to the left by the window's right edge", () => EditorMenuItem(window, left: true), () => window.OpenContextMenu!.Close()),
                ("the main menu's View", () => MainMenuItem(window, "View"), () => CloseMainMenu(window)),
            ];
            foreach ((string what, Func<MenuItem> open, Action close) in menus)
            {
                MenuItem item = open();
                Border frame = (Border)OpenSubmenu(item).Child!;
                Rect row = Placed(window, item);
                Rect chevron = Placed(window, item.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(p => p.Name == "PART_ChevronPath"));
                Rect drawn = Placed(window, frame);
                Rect whole = Placed(window, (Visual)frame.GetVisualParent()!);
                bool left = drawn.Center.X < row.Center.X;
                Assert.True(left ? drawn.Right <= row.Left + 0.5 : drawn.Left >= chevron.Right - 0.5,
                    $"The submenu of {what} is drawn at {drawn}, over its item at {row} (its chevron at {chevron}), which it covers");
                Assert.False(whole.Intersects(row),
                    $"The submenu of {what} takes {whole} with the room for its shadow, over its item at {row}, so on a desktop the item loses the pointer to the shadow");
                Rect first = Placed(window, frame.GetVisualDescendants().OfType<MenuItem>().First());
                Assert.True(Math.Abs(first.Top - row.Top) <= 0.5, $"The submenu of {what} begins its items at {first.Top:0.#}, out of line with its item at {row.Top:0.#}");
                close();
                Ui.Settle();
            }
        }
        finally
        {
            MainWindow.SystemMenuBar = OperatingSystem.IsMacOS();
            window.Close();
        }
    }

    /// <summary>A menu's frame that a window of its own holds keeps the room round it and its shadow while the window is
    /// see-through, and stands alone, with neither, in one the desktop draws on no see-through ground, where the room would
    /// be a black box (#3187): a context menu's and a menu flyout's frame alike.</summary>
    private void A_menus_room_and_shadow_stand_only_in_a_window_the_desktop_draws_see_through()
    {
        Thickness room = (Thickness)Application.Current!.FindResource(TokenKeys.MenuShadowRoom)!;
        foreach (Func<Control> frame in (Func<Control>[])[() => new ContextMenu { Items = { new MenuItem { Header = "Rename" } } }, () => new MenuFlyoutPresenter { Items = { new MenuItem { Header = "Rename" } } }])
        {
            foreach (bool seeThrough in (bool[])[true, false])
            {
                Control menu = frame();
                Window window = new() { Width = 300, Height = 200, Content = menu, TransparencyLevelHint = [seeThrough ? WindowTransparencyLevel.Transparent : WindowTransparencyLevel.None] };
                window.Show();
                Ui.Settle();
                try
                {
                    Border drawn = menu.GetVisualDescendants().OfType<Border>().First();
                    bool shadowed = Enumerable.Range(0, drawn.BoxShadow.Count).Any(i => drawn.BoxShadow[i].Color.A > 0);
                    Assert.True(window.ActualTransparencyLevel == (seeThrough ? WindowTransparencyLevel.Transparent : WindowTransparencyLevel.None), $"The window drew {window.ActualTransparencyLevel}");
                    Assert.True(seeThrough ? menu.Margin == room && shadowed : menu.Margin == default && !shadowed,
                        $"A {menu.GetType().Name} in a window {(seeThrough ? "drawn see-through" : "drawn on no see-through ground")} has room {menu.Margin} round its frame and {(shadowed ? "a" : "no")} shadow, "
                        + (seeThrough ? "where its shadow is drawn in that room" : "where the room stands as a black box"));
                }
                finally
                {
                    window.Close();
                }
            }
        }
    }

    /// <summary>Hyprland blurs what is behind a window wherever it is see-through (#3818): with its variable set, a menu, a
    /// submenu, a menu button's list, a tip, a drop-down's list and a popup over the window each fill their popup with a
    /// square frame and cast no shadow; without it, the theme's room and shadow are back.</summary>
    private void Under_Hyprland_every_popup_is_its_frame_alone_with_nothing_see_through_round_it()
    {
        Application app = Application.Current!;
        object? room = app.FindResource(TokenKeys.MenuShadowRoom);
        MainWindow window = OpenOne();
        Window apart = new() { Width = 400, Height = 300 };
        try
        {
            BlurredPopups.Follow(app, "v0.57.2_1766900000");
            Ui.Settle();
            MenuItem item = EditorMenuItem(window, left: false);
            Fills("the editor's menu", window.OpenContextMenu!);
            Fills("its submenu", OpenSubmenu(item).Child!);
            window.OpenContextMenu!.Close();
            Ui.Settle();

            Assert.True(window.Perform(AppActions.GoToFile));
            Ui.Settle();
            Border frame = PopupFrame.FrameOf(window.Popup!)!;
            Alone("Go to File", frame);
            Assert.True(frame.Bounds.Size == window.Popup!.Bounds.Size, $"Go to File takes {window.Popup.Bounds.Size} for a frame of {frame.Bounds.Size}");
            Ui.Press(window, "ESCAPE");

            ComboBox choices = new() { ItemsSource = (string[])["Debug", "Release"] };
            Button button = new() { Content = "More", Flyout = new MenuFlyout { Items = { new MenuItem { Header = "Rename" } } } };
            ToolTip.SetTip(button, "Says more");
            apart.Content = new StackPanel { Children = { choices, button } };
            apart.Show();
            Ui.Settle();
            choices.IsDropDownOpen = true;
            Ui.Settle();
            Fills("a drop-down's list", choices.ContainerFromIndex(0)!);
            choices.IsDropDownOpen = false;
            button.Flyout.ShowAt(button);
            Ui.Settle();
            Fills("a menu button's list", (Visual)((MenuFlyout)button.Flyout).Items.OfType<MenuItem>().Single());
            button.Flyout.Hide();
            ToolTip.SetIsOpen(button, true);
            Ui.Settle();
            Fills("a tip", apart.GetVisualDescendants().OfType<ToolTip>().Single());
        }
        finally
        {
            BlurredPopups.Follow(app, null);
            apart.Close();
            window.Close();
        }
        Assert.Equal(room, app.FindResource(TokenKeys.MenuShadowRoom));

        void Fills(string what, Visual shown)
        {
            OverlayPopupHost host = shown.GetSelfAndVisualAncestors().OfType<OverlayPopupHost>().First();
            Border frame = host.GetVisualDescendants().OfType<Border>().First(b => b.Background is ISolidColorBrush { Color.A: 255 });
            Alone(what, frame);
            Rect drawn = Placed(host, frame);
            Assert.True(Math.Abs(drawn.X) + Math.Abs(drawn.Y) + Math.Abs(drawn.Width - host.Bounds.Width) + Math.Abs(drawn.Height - host.Bounds.Height) < 1,
                $"{what}'s frame is drawn at {drawn} in a popup of {host.Bounds.Size}, so Hyprland blurs what is left round it");
        }

        static void Alone(string what, Border frame)
        {
            bool shadowed = Enumerable.Range(0, frame.BoxShadow.Count).Any(i => frame.BoxShadow[i].Color.A > 0);
            Assert.True(!shadowed && frame.CornerRadius == default, $"{what} has {(shadowed ? "a" : "no")} shadow and corners of {frame.CornerRadius}, which Hyprland blurs");
        }
    }

    /// <summary>A pointer resting along a submenu's edge, in the shadow round its frame, beside its item, above, below and
    /// past it, keeps the submenu open past the delay a submenu the pointer left closes after: the shadow is the submenu's
    /// own, so it never closes and opens again under a still pointer.</summary>
    private void A_pointer_in_a_submenus_shadow_along_its_edge_keeps_it_open_with_no_close_and_open_again()
    {
        MainWindow window = OpenOne();
        try
        {
            MenuItem item = EditorMenuItem(window, left: false);
            Popup popup = OpenSubmenu(item);
            Border frame = (Border)popup.Child!;
            Rect drawn = Placed(window, frame);
            Thickness room = frame.Margin;
            Rect row = Placed(window, item);
            int opened = 0;
            int closed = 0;
            popup.Opened += (_, _) => opened++;
            popup.Closed += (_, _) => closed++;
            (string Where, Point At)[] shadow =
            [
                ("beside its item", new Point(drawn.Left - (room.Left / 2), row.Center.Y)),
                ("above it", new Point(drawn.Center.X, drawn.Top - (room.Top / 2))),
                ("past it", new Point(drawn.Right + (room.Right / 2), drawn.Center.Y)),
                ("below it", new Point(drawn.Center.X, drawn.Bottom + (room.Bottom / 2))),
                ("by its corner", new Point(drawn.Left - (room.Left / 2), drawn.Bottom + (room.Bottom / 2))),
            ];
            foreach ((string where, Point at) in shadow)
            {
                window.MouseMove(at);
                Ui.Hold(DefaultMenuInteractionHandler.MenuShowDelay * 2, "past the delay a submenu the pointer left closes after");
                Assert.True(item.IsSubMenuOpen && opened == 0 && closed == 0,
                    $"With the pointer at {at}, in Refactor's submenu's shadow {where} (its frame at {drawn}), the submenu closed {closed} times and opened {opened}, so a pointer resting there makes it flicker or go");
            }
            window.OpenContextMenu!.Close();
            Ui.Settle();
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The pointer carried from an item's middle across the gap into its submenu, 2 px a step at a hand's pace,
    /// slowing in the gap past the delay a menu waits before it acts on a move: straight to the submenu's first item,
    /// and on a slant to a lower one across the item below, which has a submenu of its own (the editor's Local History,
    /// Git below it). The submenu never closes, no other opens, and the item reached takes the pointer: the gap is the
    /// submenu's, so resting there gives the menu back to its item.</summary>
    private void A_pointer_carried_from_an_item_across_the_gap_into_its_submenu_keeps_it_open_and_reaches_its_items()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        TestGit.Init(folder);
        MainWindow window = OpenOne();
        try
        {
            foreach (bool slant in (bool[])[false, true])
            {
                MenuItem item = EditorMenuItem(window, left: false, "Local History");
                MenuItem below = window.OpenContextMenu!.Items.OfType<MenuItem>().Single(i => i.Header as string == "Git");
                Popup popup = OpenSubmenu(item);
                Border frame = (Border)popup.Child!;
                MenuItem[] others = [.. window.OpenContextMenu.Items.OfType<MenuItem>().Where(i => i != item && i.ItemCount > 0)];
                MenuItem target = frame.GetVisualDescendants().OfType<MenuItem>().ElementAt(slant ? 1 : 0);
                Rect row = Placed(window, item);
                Rect reached = Placed(window, target);
                Point from = row.Center;
                Point to = new(reached.Left + 24, reached.Center.Y);
                // Where the path crosses the middle of the gap between the item and the submenu's frame.
                double middle = (row.Right + Placed(window, frame).Left) / 2;
                Point gap = from + ((to - from) * ((middle - from.X) / (to.X - from.X)));
                string path = $"{(slant ? "on a slant" : "straight")} from Local History's middle to {target.Header}";
                bool crossed = false;
                int closed = 0;
                popup.Closed += (_, _) => closed++;
                void Holds(Point at, string where)
                {
                    crossed |= below.IsPointerOver;
                    MenuItem? opened = others.FirstOrDefault(o => o.IsSubMenuOpen);
                    Assert.True(item.IsSubMenuOpen && closed == 0 && opened is null,
                        $"With the pointer carried {path}, at {at} ({where}), Local History's submenu {(closed > 0 ? "closed" : "is open")}{(opened is null ? "" : $" and {opened.Header}'s opened")}, so the pointer never reaches it");
                }
                Carry(window, from, gap, at => Holds(at, "on its way to the gap"));
                Assert.True(crossed == slant, $"The pointer carried {path} {(crossed ? "crossed" : "never crossed")} Git below it");
                Ui.Hold(DefaultMenuInteractionHandler.MenuShowDelay * 2, "a hand slowing in the gap past the delay a menu waits before it acts on a move");
                Holds(gap, "resting in the gap");
                Carry(window, gap, to, at => Holds(at, "on its way into the submenu"));
                Ui.Hold(DefaultMenuInteractionHandler.MenuShowDelay * 2, "past the delay a menu waits before it acts on a move");
                Holds(to, $"resting on {target.Header}");
                Assert.True(target.IsPointerOver && target.IsSelected,
                    $"With the pointer carried {path}, {target.Header} is {(target.IsPointerOver ? "" : "not ")}under it and {(target.IsSelected ? "" : "not ")}chosen");
                window.OpenContextMenu!.Close();
                Ui.Settle();
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What opens over the editor's text (its I-beam) or a tab (its hand) shows the arrow, a menu, its submenu and a
    /// flyout alike, while a field and a link in it show their own; and the layers the window's own popups, lists and cards
    /// stand on take no pointer from what is beneath.</summary>
    private void The_pointer_over_a_menu_a_submenu_or_a_flyout_is_the_arrow_whatever_it_was_opened_over()
    {
        MainWindow window = OpenOne();
        try
        {
            CodeEditor editor = window.EditorArea.CodeEditor;
            Point text = new(editor.Bounds.Width / 2, 10);
            Shows(editor, StandardCursorType.Ibeam, "the editor's text", text);
            Ui.RightClick(editor, text);
            Ui.WaitFor(() => window.OpenContextMenu is not null, "the editor's menu");
            Ui.Settle();
            MenuItem folding = window.OpenContextMenu!.Items.OfType<MenuItem>().First(i => i.Header as string == "Folding");
            Popup submenu = OpenSubmenu(folding);
            Shows(folding, StandardCursorType.Arrow, "an item of the menu opened over the editor's text");
            Shows(submenu.Child!.GetVisualDescendants().OfType<MenuItem>().First(i => i.IsEffectivelyEnabled), StandardCursorType.Arrow, "an item of its submenu");
            window.OpenContextMenu!.Close();
            Ui.Settle();

            Control tab = window.EditorArea.ActiveGroup.GetVisualDescendants().OfType<TextBlock>()
                .First(t => t.Text == "One.cs" && t.Classes.Contains(StyleClasses.TabName)).FindAncestorOfType<Border>()!;
            Shows(tab, StandardCursorType.Hand, "a tab");
            Border words = new() { Background = Brushes.Transparent, Child = new TextBlock { Text = "Words" } };
            TextBox field = new();
            Button link = new() { Classes = { StyleClasses.Link }, Content = "Link" };
            Flyout flyout = new() { Content = new StackPanel { Width = 200, Children = { words, field, link } } };
            flyout.ShowAt(tab);
            Ui.Settle();
            Shows(words, StandardCursorType.Arrow, "the words of a flyout opened over a tab");
            Shows(field, StandardCursorType.Ibeam, "a field in it");
            Shows(link, StandardCursorType.Hand, "a link in it");
            flyout.Hide();
            Ui.Settle();

            foreach (Control layer in (Control[])[window.EditorArea.AssistLayer, window.FindControl<Panel>("Overlay")!])
            {
                Assert.True(layer.Cursor is null, $"The layer {layer.Name ?? layer.GetType().Name} takes the pointer {layer.Cursor}, which every popup, list and card on it shows");
            }
        }
        finally
        {
            window.Close();
        }

        // The pointer the window gives the system: that of what lies topmost under it.
        void Shows(Control over, StandardCursorType pointer, string what, Point? at = null)
        {
            Ui.Hover(over, at);
            InputElement? hit = window.InputHitTest(over.TranslatePoint(at ?? over.Bounds.WithX(0).WithY(0).Center, window)!.Value) as InputElement;
            string shown = (hit?.Cursor ?? Cursor.Default).ToString();
            Assert.True(hit is not null && (hit == over || over.IsVisualAncestorOf(hit)) && shown == pointer.ToString(),
                $"The pointer over {what} is {shown}, not {pointer} (on {hit})");
        }
    }

    /// <summary>The pointer moved from one point to another 2 px a step at a hand's 1,000 px a second, each step when the
    /// hand would reach it, a step already due going at once, so a wait longer than asked slows the hand by no more than
    /// itself. <paramref name="each"/> checks where the pointer is after each step.</summary>
    private static void Carry(MainWindow window, Point from, Point to, Action<Point> each)
    {
        Vector way = to - from;
        double length = Math.Sqrt((way.X * way.X) + (way.Y * way.Y));
        int steps = Math.Max(1, (int)Math.Ceiling(length / 2));
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int step = 1; step <= steps; step++)
        {
            Point at = from + (way * ((double)step / steps));
            window.MouseMove(at);
            each(at);
            TimeSpan due = TimeSpan.FromSeconds(length * step / steps / 1000) - System.Diagnostics.Stopwatch.GetElapsedTime(start);
            if (due > TimeSpan.Zero)
            {
                Ui.Hold(due, "a hand's pace");
            }
        }
    }

    /// <summary>A window on a C# file, with no language server: a menu's place is the window's.</summary>
    private MainWindow OpenOne()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile("One.cs");
        Ui.Settle();
        return window;
    }

    /// <summary>The editor's menu opened, from the keys at the caret, or by a right click by the window's right edge, where
    /// a submenu has no room to its right; its item of a title, Refactor unless named.</summary>
    private static MenuItem EditorMenuItem(MainWindow window, bool left, string title = "Refactor")
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        if (left)
        {
            Ui.RightClick(editor, new Point(editor.Bounds.Width - 30, 30));
        }
        else
        {
            editor.Focus();
            Ui.Run(window, AppActions.ShowContextMenu);
        }
        Ui.WaitFor(() => window.OpenContextMenu is not null, "the editor's menu");
        Ui.Settle();
        return window.OpenContextMenu!.Items.OfType<MenuItem>().First(i => i.Header as string == title);
    }

    /// <summary>The main menu opened by the toolbar's button; its item of a menu's title.</summary>
    private static MenuItem MainMenuItem(MainWindow window, string title)
    {
        ClickOpen(window, "MenuButton");
        return window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Where(p => p.IsEffectivelyVisible)
            .SelectMany(p => p.Items.OfType<MenuItem>()).First(i => i.Header as string == title);
    }

    /// <summary>The main menu closed by Escape, its open submenu by the first press.</summary>
    private static void CloseMainMenu(MainWindow window)
    {
        Ui.Press(window, "ESCAPE");
        if (MenuOpen(window))
        {
            Ui.Press(window, "ESCAPE");
        }
        Assert.False(MenuOpen(window), "Escape left the main menu open");
    }

    /// <summary>An item's submenu opened by the pointer resting on the item; its popup.</summary>
    private static Popup OpenSubmenu(MenuItem item)
    {
        Ui.Hover(item);
        Ui.WaitFor(() => item.IsSubMenuOpen, $"{item.Header}'s submenu, opened by the pointer resting on its item");
        Ui.Settle();
        return item.GetVisualDescendants().OfType<Popup>().Single();
    }

    private static Rect Placed(Visual window, Visual control) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static void TapAlt(MainWindow window)
    {
        window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, null);
        window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, null);
        Ui.Settle();
    }

    private static object? Focused(MainWindow window) => window.FocusManager?.GetFocusedElement();

    /// <summary>The pointer moved over a control, from beside it, as a person's moves.</summary>
    private static void Hover(MainWindow window, Control target)
    {
        window.MouseMove(target.TranslatePoint(new Point(2, target.Bounds.Height / 2), window)!.Value);
        window.MouseMove(target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value);
        Ui.Settle();
    }

    /// <summary>The items of the menu open over the window, by their titles.</summary>
    private static string[] OpenMenuTitles(MainWindow window) =>
        [.. window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Where(p => p.IsEffectivelyVisible).SelectMany(p => p.Items.OfType<MenuItem>()).Select(i => i.Header as string ?? "")];

    /// <summary>A toolbar widget clicked, as a person's pointer clicks it, and its menu waited for.</summary>
    private static void ClickOpen(MainWindow window, string widget)
    {
        Ui.Click(window.FindControl<Button>(widget)!, settle: false);
        Ui.WaitFor(() => MenuOpen(window), $"the menu of the toolbar's {widget}");
    }

    /// <summary>Whether a menu is open over the window: a widget's, or the main menu's.</summary>
    private static bool MenuOpen(MainWindow window) =>
        window.OpenContextMenu is { IsOpen: true } || window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Any(p => p.IsEffectivelyVisible);

    private static NativeMenu Open(NativeMenu parent, string title) => Ui.Submenu(parent, title);

    private static NativeMenuItem Item(NativeMenu menu, string title) =>
        menu.Items.OfType<NativeMenuItem>().First(i => i.Header == title);
}
