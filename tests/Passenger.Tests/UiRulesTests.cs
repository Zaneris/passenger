using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using System.Buffers.Binary;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;
using static Passenger.Tests.UiRuleSources;
using Syntax = Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Tests;

/// <summary>Rules the whole window keeps, each decided once in a shared piece and held here across what the tests open:
/// a menu's current value checked and still enabled (MenuChoice); every tool window's tabs one look (ToolTabs,
/// Shell.axaml's panelTab), a lone one that closes nothing shown nowhere (ToolTabs.Strip); every popup's width from one scale, its title one size and its rows one height
/// (PopupFrame); a menu opening against its widget; the scrollbars, thin and arrowless; the open editor tab's ×; the
/// focus ring; every list's rows made once (ReusedRows); every Settings page a message names one the dialog lists
/// (SettingsDialog.PlaceOfPage); every window's icon the icon file's (AppIcon, which Shell.axaml's Window style gives);
/// and the window at half a 1920-wide screen with nothing cut, a stripe putting what has no room behind More. Each rule
/// that a look could break is held under both looks in one window, the look switched in place as Settings switches
/// it.</summary>
public sealed class UiRulesTests : IClassFixture<UiRulesTests.Project>, IAsyncLifetime
{
    private readonly Project project;

    public UiRulesTests(Project project)
    {
        this.project = project;
    }

    /// <summary>The project as written for the test, on whichever thread it runs (a window test's, or one of its own).</summary>
    public ValueTask InitializeAsync() => new(project.ResetAsync());

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>The looks a window's rules are held under, in the order a window wears them: Passenger's and Harbour's, whose
    /// shapes are every other theme's (tools/themes.py gives each one or the other's), the rest's colours held by the rules
    /// of tokens alone (<see cref="EveryLook"/>) and their grounds' steps checked as tools/themes.py writes them.</summary>
    private static readonly SourcedTheme?[] Looks = [null, SourcedTheme.Repository("Harbour")];

    /// <summary>#3104: a path too long for its label keeps as many of its last names as fit after an ellipsis, so two theme
    /// folders differing only before their ends read apart, one of names in another script too, the whole in the tip; one
    /// that fits is whole; a feed's address keeps its start, where its host is, and a Godot project's path its last names;
    /// every path's label is cut this one way, none at its end; and a folder source that is gone is named once.</summary>
    [AvaloniaFact]
    public void A_path_too_long_keeps_its_last_names_that_fit_and_two_folders_differing_inside_read_apart()
    {
        string[] paths = ["/Users/someone/Projects/themes/first/kept/dark", "/Users/someone/Projects/themes/second/kept/dark", "/Users/誰か/プロジェクト/themes/third/kept/dark"];
        const string Feed = "https://pkgs.example.com/someone/project/_packaging/feed/nuget/v3/index.json";
        const string Godot = "res://scenes/levels/forest/clearing/";
        TextBlock[] labels = [.. paths.Select(p => new TextBlock { Text = p, TextTrimming = PathTrimming.LastNames, Width = 150, HorizontalAlignment = HorizontalAlignment.Left })];
        TextBlock whole = new() { Text = paths[0], TextTrimming = PathTrimming.LastNames, HorizontalAlignment = HorizontalAlignment.Left };
        TextBlock address = new() { Text = Feed, TextTrimming = PathTrimming.LastNames, Width = 150, HorizontalAlignment = HorizontalAlignment.Left };
        TextBlock resource = new() { Text = Godot, TextTrimming = PathTrimming.LastNames, Width = 150, HorizontalAlignment = HorizontalAlignment.Left };
        Window window = new() { Width = 800, Height = 200, Content = new StackPanel { Children = { labels[0], labels[1], labels[2], whole, address, resource } } };
        window.Show();
        try
        {
            Ui.Settle();
            string[] shown = [.. labels.Select(Shown)];
            Assert.True(shown.All(s => s.StartsWith("…/", StringComparison.Ordinal)) && shown.Distinct().Count() == paths.Length
                && shown.Zip(paths).All(p => p.Second.EndsWith(p.First[1..], StringComparison.Ordinal)) && labels.All(TrimmedTip.IsCutShort),
                $"Folders differing inside were shown as [{string.Join(", ", shown)}], where each keeps its last names whole after an ellipsis");
            Assert.True(!TrimmedTip.IsCutShort(whole) && Shown(whole) == paths[0], $"A path with room for it was shown as '{Shown(whole)}'");
            Assert.True(Shown(address).StartsWith("https://pkgs.", StringComparison.Ordinal) && Shown(address).EndsWith('…') && TrimmedTip.IsCutShort(address),
                $"A feed's address was shown as '{Shown(address)}', where its host, at its start, tells it from another feed's and its last names are every feed's");
            Assert.True(Shown(resource).StartsWith("…/", StringComparison.Ordinal) && Shown(resource).Length > 3 && Godot.EndsWith(Shown(resource)[1..], StringComparison.Ordinal)
                && TrimmedTip.IsCutShort(resource), $"A Godot project's path was shown as '{Shown(resource)}', where its last names tell it from another's");
        }
        finally
        {
            window.Close();
        }
        List<string> otherwise = SourceFiles.Lines(@"\bPathSegmentEllipsis\b");
        Assert.True(otherwise.Count == 0, $"A path's label is cut by PathTrimming.LastNames, every path's one rule, not Avalonia's first and last names:\n{string.Join("\n", otherwise)}");
        List<string> atTheirEnd = PathLabelsCutAtTheirEnd();
        Assert.True(atTheirEnd.Count == 0, "A label showing a path is cut to its last names (ListRow.BesideText(path: true), DetailText(path: true), "
            + $"PathTrimming.LastNames), not at its end, where paths alike at their start read the same:\n{string.Join("\n", atTheirEnd)}");
        ThemeSource gone = new(ThemeSourceKind.Folder, paths[0]);
        string said = ThemePicker.Unread(gone, Passenger.App.Theme.ThemeWords.NoFolderHere(gone.Name)).English;
        Assert.True(said.Split(gone.Name).Length == 2, $"A folder source that is gone was said as '{said}', naming it more than once");

        static string Shown(TextBlock label) => string.Concat(label.TextLayout.TextLines.SelectMany(l => l.TextRuns).Select(r => r.Text.ToString()));
    }

    /// <summary>A list of recent solutions takes them as <see cref="Passenger.App.Welcome.RecentRow"/> words and marks them:
    /// the name kept with one is read only where the rows are made and the list is kept, so a list added later has no other
    /// to word one by.</summary>
    [Fact]
    public void Recent_solutions_are_worded_only_where_their_rows_are_made()
    {
        System.Reflection.MethodInfo name = typeof(Passenger.App.Welcome.RecentSolution).GetProperty(nameof(Passenger.App.Welcome.RecentSolution.Name))!.GetMethod!;
        Type[] own = [typeof(Passenger.App.Welcome.RecentRow), typeof(Passenger.App.Welcome.RecentSolutionsState), typeof(Passenger.App.Welcome.RecentSolution)];
        List<string> readers = [.. typeof(Passenger.App.Welcome.RecentRow).Assembly.GetTypes()
            .Where(type => BuiltCalls.Declared(type).Any(method => BuiltCalls.Of(method).Any(call => call.Called == name))).Select(type => BuiltCalls.Outermost(type)).Distinct().Select(type => type.Name)];
        Assert.Contains(nameof(Passenger.App.Welcome.RecentRow), readers);
        string[] elsewhere = [.. readers.Except(own.Select(type => type.Name))];
        Assert.True(elsewhere.Length == 0, $"{string.Join(", ", elsewhere)} words a recent solution by the name kept with it, where RecentRow.Title tells it from the others in every list");
    }

    /// <summary>The lines of src's C# giving a label cut at its end (ListRow's beside or detail words given no path, or one
    /// cut by a character's or a word's ellipsis) words the line shows to be a path: what Passenger shows a path by, a
    /// file's folder, or a value named a folder.</summary>
    private static List<string> PathLabelsCutAtTheirEnd()
    {
        const string AtEnd = @"TextTrimming = TextTrimming\.(?:Character|Word)Ellipsis";
        Regex cut = new($@"\b(\w+) = (?:ListRow\.(?:BesideText|DetailText)\(\)|new(?: TextBlock)?\(\)\s*\{{.*{AtEnd})|\b(\w+)\.{AtEnd}");
        Regex path = new(@"RecentRow\.Home\(|PathNames\.(?:Shown|FromHome|Relative)\(|Path\.GetDirectoryName\(|AgentMachine\.Shown\(|\.Folder\b(?!\s*\()");
        List<string> found = [];
        foreach ((string relative, string file) in SourceFiles.CSharp())
        {
            string[] lines = File.ReadAllLines(file);
            string labels = string.Join("|", lines.SelectMany(l => cut.Matches(l)).Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Distinct());
            Regex? giving = labels.Length == 0 ? null
                : new($@"\b(?:{labels})\.Text = (.*)|ShownWords\.Set\((?:{labels}), TextBlock\.TextProperty, (.*)|\b(?:{labels})\[ShownWords\.TextProperty\] = (.*)");
            for (int at = 0; at < lines.Length; at++)
            {
                string line = lines[at];
                bool given = giving?.Match(line) is { Success: true } words && path.IsMatch(string.Concat(words.Groups.Values.Skip(1).Select(g => g.Value)));
                bool made = Regex.IsMatch(line, AtEnd) && Regex.Match(line, @"\bText = ([^,}]*)|\[ShownWords\.TextProperty\] = ([^,}]*)") is { Success: true } text && path.IsMatch(text.Value);
                if (!line.TrimStart().StartsWith("//", StringComparison.Ordinal) && (given || made))
                {
                    found.Add($"{relative}:{at + 1}: {line.Trim()}");
                }
            }
        }
        return found;
    }

    /// <summary>#3104: a found line that fits its row shows whole at every length from 60 to 170 characters, at a scale of 1
    /// as at 2, where a width a hair past a whole half pixel was rounded down to it and the line ended in an ellipsis.</summary>
    [AvaloniaFact]
    public void A_found_line_that_fits_its_row_ends_in_no_ellipsis_at_any_length_or_scale()
    {
        List<string> cut = [];
        foreach (double scale in (double[])[1, 1.5, 2])
        {
            StackPanel rows = new();
            List<(int Length, MarkedCode Code)> made = [];
            for (int length = 60; length <= 170; length++)
            {
                MarkedCode code = new();
                code.Show("marker " + string.Concat(Enumerable.Range(0, length - 7).Select(i => "abcdefghij klmnopqrstuvwxyz.()"[i % 30])), [new Passenger.Text.TextRange(0, 6)]);
                TextBlock where = ListRow.DetailText();
                where.Text = "Program.cs:12";
                ShrinkingRow.SetKeepsWidth(where, true);
                rows.Children.Add(new ShrinkingRow { Height = ListRow.Height, Margin = ListRow.Inset, HorizontalAlignment = HorizontalAlignment.Left, Children = { code.Words, where } });
                made.Add((length, code));
            }
            Window window = new() { Width = 2400, Height = 800, Content = new ScrollViewer { Content = rows } };
            window.SetRenderScaling(scale);
            window.Show();
            try
            {
                Ui.Settle();
                cut.AddRange(made.Where(m => m.Code.Words.TextLayout.TextLines.Any(l => l.HasCollapsed)).Select(m => FormattableString.Invariant($"{m.Length} at {scale}")));
            }
            finally
            {
                window.Close();
            }
        }
        Assert.True(cut.Count == 0, $"Lines that fit their rows ended in an ellipsis: {string.Join(", ", cut)}");
    }

    /// <summary>The gate's rules of menus, editor tabs, tool window tabs, areas, scrollbars and rounded corners, held
    /// across both looks on one window.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_chrome_menus_tabs_and_areas_hold_across_both_looks()
    {
        MainWindow window = Open(1200, 800);
        try
        {
            window.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
            Flow.Step("Containers and Aspire share their tabs order and their toolbars service group", () =>
            {
                The_Containers_and_Aspire_windows_share_their_tabs_order_and_their_toolbars_service_group(window);
                ResetWindow(window, 1200, 800);
            });
            UnderEachLook(window, () =>
            {
                Flow.Step("A menus current value is checked with Riders tick and can still be chosen", () =>
                {
                    A_menus_current_value_is_checked_with_Rider_s_tick_and_can_still_be_chosen(window);
                    ResetWindow(window, 1200, 800);
                });
                Flow.Step("The open editor tab shows its close button and the others only under the pointer", () =>
                {
                    The_open_editor_tab_shows_its_close_button_as_Rider_s_does_and_the_others_only_under_the_pointer(window);
                    ResetWindow(window, 1200, 800);
                });
                Flow.Step("The windows areas are told apart by shade with a line only where two tool windows meet", () =>
                {
                    The_windows_areas_are_told_apart_by_shade_with_a_line_only_where_two_tool_windows_meet(window);
                    ResetWindow(window, 1200, 800);
                });
                Flow.Step("Every scrollbar is Riders thin and arrowless and a sideways one shows only for what is wider", () =>
                {
                    Every_scrollbar_is_Rider_s_thin_and_arrowless_and_a_sideways_one_shows_only_for_what_is_wider(window);
                    ResetWindow(window, 1200, 800);
                });
                Flow.Step("Every rounded corner is one of the looks radii", () =>
                {
                    Every_rounded_corner_is_one_of_the_looks_radii(window);
                    ResetWindow(window, 1200, 800);
                });
                Flow.Step("Every tool windows tabs have one look the open one underlined under a larger title", () =>
                {
                    window.OpenFile(project.PathOf("Program.cs"));
                    Ui.Settle();
                    ToolWindowTabs(window);
                    ResetWindow(window, 1200, 800);
                });
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The gate's rules of popups, focus rings, status bar links, half-screen and narrow panes, held across
    /// both looks.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_popups_focus_and_narrow_layouts_hold_across_both_looks()
    {
        string other = TestFolders.Create("ui-rules-other-");
        MainWindow window = Open(1200, 800);
        try
        {
            window.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
            UnderEachLook(window, () =>
            {
                Flow.Step("A tooltip and a drop downs list are the themes popups and a field stands on the fields ground", () =>
                {
                    PopupGrounds(window);
                    ResetWindow(window, 1200, 800);
                });
                Flow.Step("Focus is Riders rounded ring centred on what has the keys a check boxs round its box alone", () =>
                {
                    FocusRings(window, other);
                    ResetWindow(window, 1200, 800);
                });
                Flow.Step("a drop-down the keys reach wears the ring and a popup taking the keys opens on what shows them", () =>
                {
                    DropDownsAndPopupsShowTheirKeys(window);
                    ResetWindow(window, 1200, 800);
                });
                Flow.Step("The status bars words are a link under the pointer only while they have a place to go", () =>
                {
                    The_status_bars_words_are_a_link_under_the_pointer_only_while_they_have_a_place_to_go(window);
                    ResetWindow(window, MainWindow.SmallestWidth, 768);
                });
                Flow.Step("At half a 1920 wide screen the window cuts nothing and a stripe puts the rest behind More", () =>
                {
                    window.OpenFile(project.PathOf("Program.cs"));
                    Ui.Settle();
                    HalfScreen(window);
                    ResetWindow(window, MainWindow.SmallestWidth, 768);
                });
                Flow.Step("In narrow panes words with no room end in an ellipsis and nothing draws over anything", () =>
                {
                    window.OpenFile(project.PathOf(Project.Deep));
                    Ui.Settle();
                    NarrowPanes(window);
                    ResetWindow(window, 1200, 800);
                });
            });
            Flow.Step("Every popup takes a width of the scale one title size and rows of one height", () =>
            {
                MainWindow popups = Open(1400, 900);
                try
                {
                    popups.OpenFile(project.PathOf("Program.cs"));
                    Ui.Settle();
                    UnderEachLook(popups, () => Popups(popups));
                }
                finally
                {
                    popups.Close();
                }
            });
        }
        finally
        {
            window.Close();
            TestFolders.Delete(other);
        }
    }

    /// <summary>The gate's rules of the status bar at smallest width, toolbars and ellipsis labels, held on one window.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_toolbars_status_bar_and_labels_hold()
    {
        MainWindow window = Open(MainWindow.SmallestWidth, MainWindow.SmallestHeight);
        try
        {
            window.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
            Flow.Step("At the smallest width the status bars path never draws under its widgets", () =>
            {
                At_the_smallest_width_the_status_bars_path_never_draws_under_its_widgets(window);
                ResetWindow(window, 1400, 880);
            });
            Flow.Step("The debug windows toolbar fits inside it and puts what has no room behind More", () =>
            {
                The_debug_windows_toolbar_fits_inside_it_and_puts_what_has_no_room_behind_More(window);
                ResetWindow(window, 1400, 880);
            });
            Flow.Step("Every tool windows toolbar buttons have the one icon size and never take the keys", () =>
            {
                Every_tool_windows_toolbar_buttons_have_the_one_icon_size_and_never_take_the_keys(window);
                ResetWindow(window, 1400, 880);
            });
            Flow.Step("A press on any button or edge of the window leaves the keys where they are and Tab still reaches it", () =>
            {
                A_press_on_any_button_or_edge_of_the_window_leaves_the_keys_where_they_are_and_Tab_still_reaches_it(window);
                ResetWindow(window, 1400, 880);
            });
            Flow.Step("Every label that asks more ends in the one ellipsis never three dots", () =>
            {
                Every_label_that_asks_more_ends_in_the_one_ellipsis_never_three_dots(window);
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The report lane's rules of menus, template corners and popups, held across both looks on one window.</summary>
    [AvaloniaFact]
    public void The_report_menus_corners_and_popups_hold_across_both_looks()
    {
        MainWindow window = Open(1200, 800);
        try
        {
            window.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
            UnderEachLook(window, () =>
            {
                Flow.Step("A right click menu opens with its frames corner at the pointer", () =>
                {
                    A_right_click_menu_opens_with_its_frames_corner_at_the_pointer(window);
                    ResetWindow(window, 1200, 800);
                });
                Flow.Step("A submenus chevron is every chevrons shape and size on its items middle", () =>
                {
                    A_submenus_chevron_is_every_chevrons_shape_and_size_on_its_items_middle(window);
                    ResetWindow(window, 1200, 800);
                });
                Flow.Step("A menu rows icon and tick take the colour of its words", () =>
                {
                    A_menu_rows_icon_and_tick_take_the_colour_of_its_words(window);
                    ResetWindow(window, 1200, 800);
                });
                Flow.Step("A menus heading is muted words its values are ticked and every greyed item says why", () =>
                {
                    A_menus_heading_is_muted_words_its_values_are_ticked_and_every_greyed_item_says_why(window);
                    ResetWindow(window, 1200, 800);
                });
                Flow.Step("Every controls corner in its template is one of the looks radii", () =>
                {
                    Every_controls_corner_in_its_template_is_one_of_the_looks_radii(window);
                    ResetWindow(window, MainWindow.SmallestWidth, 600);
                });
                Flow.Step("A popup is framed and kept inside the window however it is built", () =>
                {
                    A_popup_is_framed_and_kept_inside_the_window_however_it_is_built(window);
                    ResetWindow(window, 1400, 900);
                });
                Flow.Step("Every popup made apart from the searches takes a width of the scale and the frames room", () =>
                {
                    Every_popup_made_apart_from_the_searches_takes_a_width_of_the_scale_and_the_frames_room(window);
                    ResetWindow(window, 1200, 800);
                });
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The report lane's rules of owned windows, icons, popup keys, reused rows, tabs and disabled buttons, held
    /// on one window.</summary>
    [AvaloniaFact]
    public void The_report_windows_icons_keys_and_rows_hold()
    {
        MainWindow window = Open(1200, 800);
        try
        {
            window.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
            Flow.Step("Every window the IDE opens fits its owners screen and a dialog larger than it opens wholly on it", () =>
            {
                Every_window_the_IDE_opens_fits_its_owners_screen_and_a_dialog_larger_than_it_opens_wholly_on_it(window);
                ResetWindow(window, 1200, 800);
            });
            Flow.Step("Every window wears the icon files own pictures at the sizes Windows draws never one scaled down", () =>
            {
                Every_window_wears_the_icon_files_own_pictures_at_the_sizes_Windows_draws_never_one_scaled_down(window);
                ResetWindow(window, 1400, 900);
            });
            Flow.Step("Tab and Shift+Tab keep the keys in every popup and reach each of its options", () =>
            {
                Tab_and_Shift_Tab_keep_the_keys_in_every_popup_and_reach_each_of_its_options(window);
                ResetWindow(window, 1400, 880);
            });
            Flow.Step("A reused row is heard by the words it shows never a line it hides or leaves empty or a badges letter", () =>
            {
                A_reused_row_is_heard_by_the_words_it_shows_never_a_line_it_hides_or_leaves_empty_or_a_badges_letter(window);
                ResetWindow(window, 1200, 800);
            });
            Flow.Step("A press on the open tab or the chosen segment leaves it chosen and one on another chooses it alone", () =>
            {
                A_press_on_the_open_tab_or_the_chosen_segment_leaves_it_chosen_and_one_on_another_chooses_it_alone(window);
                ResetWindow(window, 1200, 800);
            });
            Flow.Step("A disabled Stop is drawn as every disabled toolbar button under every look dark and light", () =>
            {
                A_disabled_Stop_is_drawn_as_every_disabled_toolbar_button_under_every_look_dark_and_light(window);
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The report lane's rules of action tips, buttons, fields, rows and Settings, held on one window.</summary>
    [AvaloniaFact]
    public void The_report_action_tips_buttons_fields_and_Settings_hold()
    {
        MainWindow window = Open(1400, 880);
        try
        {
            window.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
            Flow.Step("Every action buttons tip names the keys the keymap in force gives its action", () =>
            {
                Every_action_buttons_tip_names_the_keys_the_keymap_in_force_gives_its_action(window);
                ResetWindow(window, 1400, 880);
            });
            Buttons_fields_rows_actions_and_Settings(window);
        }
        finally
        {
            window.Close();
        }
    }

    private void A_menus_current_value_is_checked_with_Rider_s_tick_and_can_still_be_chosen(MainWindow window)
    {
        Ui.WaitFor(() => window.Configurations.Any(c => c.Name == "Hello"), "the project's run configuration");
        window.OpenFile(project.PathOf("Notes.txt"));
        Ui.Settle();
        Current(window, "BranchButton", "main", "the branch menu");
        Current(window, "RunConfigButton", "Hello", "the run configuration menu");
        Current(window, "LineSeparatorButton", "LF - Unix and macOS (\\n)", "the line separator menu");
        Current(window, "EncodingButton", "UTF-8", "the encoding menu");
    }

    /// <summary>A menu item's submenu chevron is every chevron's, under each look: the IDE's own shape, as tall as a
    /// widget's, its middle on its item's middle.</summary>
    private void A_submenus_chevron_is_every_chevrons_shape_and_size_on_its_items_middle(MainWindow window)
    {
        window.OpenFile(project.PathOf("Notes.txt"));
        Ui.Settle();
        PathIcon widget = Named<Button>(window, "BranchButton").GetVisualDescendants().OfType<PathIcon>().Single(i => i.Classes.Contains(StyleClasses.Chevron));
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, AppActions.ShowContextMenu);
        Ui.WaitFor(() => window.OpenContextMenu is not null, "the editor's menu");
        Ui.Settle();
        MenuItem[] parents = [.. window.OpenContextMenu!.Items.OfType<MenuItem>().Where(i => i.ItemCount > 0)];
        Assert.NotEmpty(parents);
        foreach (MenuItem parent in parents)
        {
            Avalonia.Controls.Shapes.Path chevron = parent.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Single(p => p.Name == "PART_ChevronPath");
            Rect at = Placed(window, chevron);
            Rect row = Placed(window, parent);
            Assert.True(ReferenceEquals(chevron.Data, window.FindResource(IconKeys.ChevronRight)), $"{Header(parent)}'s chevron is a shape of its own, not the IDE's chevron");
            Assert.True(Math.Abs(at.Height - widget.Bounds.Height) <= 0.5,
                $"{Header(parent)}'s chevron is {at.Height:0.#} tall, where every other chevron (the branch widget's) is {widget.Bounds.Height:0.#}");
            Assert.True(Math.Abs(at.Center.Y - row.Center.Y) <= 0.5,
                $"{Header(parent)}'s chevron's middle is at {at.Center.Y:0.#}, off its item's middle at {row.Center.Y:0.#}");
        }
        window.OpenContextMenu.Close();
        Ui.Settle();
    }

    /// <summary>What stands before a menu row's words, its icon and its tick, is in their colour on the chosen row and where
    /// the row is greyed, dark and light, whether the menu opened over the code or from the title bar, whose own icons are
    /// drawn for its ground; at rest an icon is in the menus' icon colour and a tick in its words'.</summary>
    private static void A_menu_rows_icon_and_tick_take_the_colour_of_its_words(MainWindow window) => UnderEachVariant(window, variant =>
    {
        foreach (Control from in (Control[])[window.EditorArea, Named<Button>(window, "BranchButton")])
        {
            Passenger.Core.Words name = Passenger.Core.Words.Verbatim("Row");
            ContextMenu menu = new()
            {
                ItemsSource = (MenuItem[])
                [
                    Passenger.App.ToolWindows.ListMenus.Item(name, () => { }, icon: IconKeys.Save),
                    Passenger.App.ToolWindows.ListMenus.Toggle(name, on: true, _ => { }, icon: IconKeys.Save),
                    MenuChoice.Of(name, current: true, () => { }),
                    Passenger.App.ToolWindows.ListMenus.Toggle(name, on: true, _ => { }, whyNot: name, icon: IconKeys.Save),
                ],
            };
            menu.Open(from);
            Ui.Settle();
            string where = $"In a menu opened from {(from is Button ? "the title bar" : "the code")}, {variant}";
            foreach (MenuItem item in menu.Items.OfType<MenuItem>())
            {
                Color words = Ink(item.GetVisualDescendants().OfType<ContentPresenter>().Single(p => p.Name == "PART_HeaderPresenter").GetVisualDescendants().OfType<TextBlock>().First().Foreground);
                PathIcon[] marks = [.. item.GetVisualDescendants().OfType<PathIcon>().Where(i => i.IsEffectivelyVisible)];
                Assert.Equal((item.Icon is null ? 0 : 1) + (item.IsChecked ? 1 : 0), marks.Length);
                foreach (PathIcon mark in marks)
                {
                    Color rest = item.IsEnabled && mark == item.Icon ? Brush(window, TokenKeys.Icon) : words;
                    Assert.True(Ink(mark.Foreground) == rest, $"{where}, the {Kind(mark)} of {(item.IsEnabled ? "a row" : "a greyed row")} is {Ink(mark.Foreground)}, not {rest}");
                }
                if (item.IsEnabled)
                {
                    Ui.Hover(item);
                    Assert.True(item.IsSelected, $"{where}, the pointer over a row chose nothing");
                    words = Ink(item.GetVisualDescendants().OfType<ContentPresenter>().Single(p => p.Name == "PART_HeaderPresenter").GetVisualDescendants().OfType<TextBlock>().First().Foreground);
                    Assert.Equal(Brush(window, TokenKeys.Menu_SelectedText), words);
                    Assert.All(marks, mark => Assert.True(Ink(mark.Foreground) == words, $"{where}, the {Kind(mark)} of the chosen row is {Ink(mark.Foreground)} beside words in {words}"));
                }

                string Kind(PathIcon mark) => mark == item.Icon ? "icon" : "tick";
            }
            menu.Close();
            Ui.Settle();
        }

        static Color Ink(IBrush? brush) => (brush as ISolidColorBrush)?.Color ?? default;
    });

    /// <summary>A menu's words that are no command (the heading over the branch menu's branches) stand at the caption's step
    /// in the muted colour under each look, greyed for the keys and the pointer but never drawn as a greyed command; a value
    /// among several (a tool window's view mode and place) is ticked and still offered, never greyed; and every greyed item
    /// of these menus says why (ListMenus).</summary>
    private void A_menus_heading_is_muted_words_its_values_are_ticked_and_every_greyed_item_says_why(MainWindow window)
    {
        window.OpenFile(project.PathOf("Notes.txt"));
        Ui.Settle();
        Ui.Click(Named<Button>(window, "BranchButton"));
        Ui.WaitFor(() => window.OpenContextMenu is not null, "the branch menu");
        ContextMenu branches = window.OpenContextMenu!;
        MenuItem[] items = [.. branches.Items.OfType<MenuItem>()];
        Ui.GreyedSayWhy(items, "The branch menu");
        MenuItem local = items.Single(i => Header(i) == "Local");
        ContentPresenter words = local.GetVisualDescendants().OfType<ContentPresenter>().Single(p => p.Name == "PART_HeaderPresenter");
        Color? drawn = (words.Foreground as ISolidColorBrush)?.Color;
        Assert.True(!local.IsEffectivelyEnabled && local.InputGesture is null && words.FontSize == TypeRamp.Caption && drawn == Brush(window, TokenKeys.TextMuted),
            $"The branch menu's Local heading is {(local.IsEffectivelyEnabled ? "a command the keys stop on" : "passed over")}, at {words.FontSize} in {drawn}, "
            + $"where a heading is words the keys pass over, at the caption's {TypeRamp.Caption} in the muted {Brush(window, TokenKeys.TextMuted)}, never a greyed command");
        branches.Close();
        Ui.Settle();

        Control pane = window.ExplorerView.GetVisualAncestors().OfType<Control>().First(a => a.GetType().Name == "ToolPane");
        Ui.Click(pane.GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) as string == "Options"));
        MenuFlyout options = window.DockHost.OpenOptions ?? throw new Xunit.Sdk.XunitException("The Explorer's Options opened no menu");
        MenuItem[] made = [.. options.Items.OfType<MenuItem>()];
        Ui.GreyedSayWhy(made, "The Explorer's Options");
        string place = Passenger.App.Docking.ToolWindow.Name(window.DockHost.Windows.Single(w => w.Id == ToolWindowIds.Explorer).Anchor).English;
        foreach ((string sub, string current) in (ReadOnlySpan<(string, string)>)[("View Mode", "Dock"), ("Move to", place)])
        {
            MenuItem parent = made.Single(i => Header(i) == sub);
            Ui.Click(parent);
            MenuItem[] values = [.. parent.Items.OfType<MenuItem>()];
            Ui.GreyedSayWhy(values, sub);
            MenuItem[] ticked = [.. values.Where(v => v.IsChecked)];
            Assert.True(ticked is [{ IsEnabled: true }] && Header(ticked[0]) == current && values.All(v => v.IsEnabled && v.ToggleType == MenuItemToggleType.Radio),
                $"{sub} offers [{string.Join(", ", values.Select(v => $"{Header(v)}{(v.IsChecked ? " ticked" : "")}{(v.IsEnabled ? "" : " greyed")}"))}], "
                + $"where {current}, the one in force, is ticked and still offered as every menu's value is (MenuChoice)");
        }
        options.Hide();
        Ui.Settle();
    }

    /// <summary>A right-click menu opens with its frame's corner at the pointer, however it is made, under each look: the
    /// editor's, the Explorer's, an editor tab's and the console's, each opened for the first time, and the editor's by the
    /// window's far corner, where it opens up and to the left with its far corner there, its shadow round it either way.</summary>
    private void A_right_click_menu_opens_with_its_frames_corner_at_the_pointer(MainWindow window)
    {
        window.OpenFile(project.PathOf("Notes.txt"));
        Assert.True(window.Perform(AppActions.ShowBuild), "The Build window did not show");
        Ui.Settle();
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        AtPointer(editor, new Point(120, 40), () => window.OpenContextMenu, "The editor");
        AtPointer(editor, new Point(editor.Bounds.Width - 20, editor.Bounds.Height - 20), () => window.OpenContextMenu, "The editor, by the window's far corner,", far: true);
        ListBox rows = window.ExplorerView.Rows();
        AtPointer(rows.ContainerFromIndex(1)!, new Point(60, ListRow.Height / 2), () => window.ExplorerView.OpenMenu, "The Explorer's row");
        Control tab = window.EditorArea.ActiveGroup.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.Text == "Notes.txt" && t.Classes.Contains(StyleClasses.TabName)).FindAncestorOfType<Border>()!;
        AtPointer(tab, new Point(12, tab.Bounds.Height / 2), () => tab.ContextMenu is { IsOpen: true } open ? open : null, "The editor tab");
        Passenger.App.ToolWindows.OutputView console = window.BottomPanel.Build;
        AtPointer(console.Editor, new Point(60, 12), () => console.Menu, "The Build console");

        void AtPointer(Control control, Point at, Func<ContextMenu?> open, string what, bool far = false)
        {
            Point pointer = control.TranslatePoint(at, window)!.Value;
            Ui.RightClick(control, at);
            ContextMenu menu = open() ?? throw new Xunit.Sdk.XunitException($"{what} opened no menu on a right click");
            Rect drawn = Placed(window, menu.GetVisualDescendants().OfType<Border>().First(b => b.BoxShadow.Count > 0));
            Point corner = far ? drawn.BottomRight : drawn.TopLeft;
            Assert.True(Math.Abs(corner.X - pointer.X) <= 1.5 && Math.Abs(corner.Y - pointer.Y) <= 1.5,
                $"{what}'s menu opened with its frame at {drawn}, its {(far ? "far" : "near")} corner off the pointer at {pointer}, by the room round it for its shadow");
            menu.Close();
            Ui.Settle();
        }
    }

    /// <summary>A widget's menu opens beside the widget and never over it, wherever it stands: every tool window's Options, the
    /// toolbar's and the status bar's widgets. Nor does a tip by the window's foot cover what it names, so a click as it shows
    /// reaches the widget: the status bar's open above the bar, a stripe's beside the stripe, any other at the pointer above
    /// what it names where no room is left below, or at a press's place where no move came before it.</summary>
    [AvaloniaFact]
    public void A_widgets_menu_or_tip_never_covers_the_widget()
    {
        MainWindow window = Open(1200, 800);
        try
        {
            window.OpenFile(project.PathOf("Notes.txt"));
            Ui.Settle();
        List<string> covered = [];
        void Beside(Button widget, string what, Action close)
        {
            Ui.Click(widget);
            Ui.WaitFor(() => OpenFrame(window) is not null, $"{what}'s menu");
            Rect drawn = Placed(window, OpenFrame(window)!);
            Rect at = Placed(window, widget);
            if (drawn.Intersects(at))
            {
                covered.Add($"{what}'s menu at {drawn} over it at {at}");
            }
            close();
            Ui.Settle();
        }
        Passenger.App.Docking.DockHost dock = window.DockHost;
        foreach (Passenger.App.Docking.ToolWindow tool in dock.Windows.ToList())
        {
            // A window that starts among the editors has its header once docked.
            dock.SetMode(tool, Passenger.App.Docking.ToolMode.Docked);
            dock.Show(tool.Id);
            Ui.Settle();
            Button options = tool.Content.GetVisualAncestors().OfType<DockPanel>().First(p => p.Classes.Contains(StyleClasses.ToolPane))
                .GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.ToolHeader))
                .GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) as string == "Options");
            Beside(options, $"{tool.Title}'s Options", () => dock.OpenOptions?.Hide());
        }
        foreach (string name in (string[])["MenuButton", "ProjectButton", "BranchButton", "RunConfigButton", "GitBranchButton", "LineSeparatorButton", "EncodingButton"])
        {
            Button widget = Named<Button>(window, name);
            if (widget.IsEffectivelyVisible && widget.IsHitTestVisible)
            {
                Beside(widget, name, () => Ui.Press(window, "ESCAPE"));
            }
        }
        Assert.True(covered.Count == 0, $"A menu covers the widget that opened it, so a second click there lands on the menu: {string.Join("; ", covered)}");

        // Each tip of the status bar, and of each stripe's lowest button, by the bar, where a tip under the pointer finds no room.
        Border bar = Named<Border>(window, "StatusBarFrame");
        Rect barAt = Placed(window, bar);
        List<Control> tipped = [.. bar.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && ToolTip.GetTip(c) is not null)];
        tipped.AddRange(dock.GetVisualDescendants().OfType<ToggleButton>().Where(b => b.Classes.Contains(StyleClasses.Stripe) && b.IsEffectivelyVisible)
            .GroupBy(b => b.Classes.Contains(StyleClasses.Left)).Select(side => side.MaxBy(b => Placed(window, b).Bottom)!));
        Assert.True(tipped.Count >= 5, $"Only {tipped.Count} tips were found at the window's foot: {string.Join(", ", tipped.Select(c => ToolTip.GetTip(c)))}");
        foreach (Control widget in tipped)
        {
            string what = $"{widget.Name ?? widget.GetType().Name} \"{ToolTip.GetTip(widget)}\"";
            Ui.Hover(widget);
            Ui.WaitFor(() => ToolTip.GetIsOpen(widget) && TipOf(widget) is { Bounds.Height: > 0 }, $"{what}'s tip");
            Rect drawn = Placed(window, TipOf(widget)!);
            Rect at = Placed(window, widget);
            if (drawn.Intersects(at) || (bar.IsVisualAncestorOf(widget) && drawn.Bottom > barAt.Top + 0.5))
            {
                covered.Add($"{what}'s tip at {drawn} over it at {at}");
            }
        }

        // A tip at the pointer by a bottom tool window's foot, as More's in a short Debug window, opens above it (#2803).
        dock.Apply(dock.Capture() with { BottomHeight = 140 });
        dock.Show(ToolWindowIds.Debug);
        Ui.Settle();
        Button more = dock[ToolWindowIds.Debug].Content.GetVisualDescendants().OfType<Passenger.App.ToolWindows.ToolColumn>().First().More;
        Ui.WaitFor(() => more.IsEffectivelyVisible && Placed(window, more) is { Height: > 0 } shown && new Rect(window.Bounds.Size).Contains(shown),
            () => $"the Debug window's toolbar to put its last buttons behind More in a short bottom area, More at {Placed(window, more)}");
        Ui.Hover(more);
        Ui.WaitFor(() => ToolTip.GetIsOpen(more) && TipOf(more) is { Bounds.Height: > 0 }, "the tip of More at the foot of the Debug window's toolbar");
        Rect tip = Placed(window, TipOf(more)!);
        Rect under = Placed(window, more);
        if (tip.Bottom > under.Top + 0.5)
        {
            covered.Add($"The tip of More at the foot of the Debug window's toolbar at {tip}, where it stands above More at {under}");
        }
        bool reached = false;
        EventHandler<Avalonia.Interactivity.RoutedEventArgs> onMore = (_, _) => reached = true;
        more.Click += onMore;
        try
        {
            Ui.Click(more);
        }
        finally
        {
            more.Click -= onMore;
        }
        Assert.True(reached, "A click on More at the foot of the Debug window's toolbar, as its tip showed, did not reach it");
        window.GetVisualDescendants().OfType<ContextMenu>().FirstOrDefault(menu => menu.IsOpen)?.Close();
        Ui.Settle();
        Assert.True(covered.Count == 0, $"A tip covers what it names, so a click meant for it as the tip shows lands on the tip: {string.Join("; ", covered)}");
        }
        finally
        {
            window.Close();
        }

        // Pressed with no move there first, as a pen put down or a program presses: the tip stands by the press, not where the pointer last moved.
        Button pressed = new() { Width = 90, Height = 28, [ToolTip.TipProperty] = "Pressed" };
        Window small = new() { Width = 700, Height = 400, Content = new Panel { Children = { pressed } } };
        small.Show();
        try
        {
            Ui.Settle();
            small.MouseMove(new Point(20, 20), RawInputModifiers.None);
            Point at = Placed(small, pressed).Center;
            small.MouseDown(at, MouseButton.Left, RawInputModifiers.None);
            small.MouseUp(at, MouseButton.Left, RawInputModifiers.None);
            ToolTip? Shown() => small.GetVisualDescendants().OfType<ToolTip>().FirstOrDefault(t => t.Bounds.Height > 0);
            Ui.WaitFor(() => ToolTip.GetIsOpen(pressed) && Shown() is not null, "the pressed button's tip");
            Rect stands = Placed(small, Shown()!);
            Assert.True(Math.Abs(stands.Left - at.X) < 40 && stands.Top >= at.Y && stands.Top < at.Y + 60, $"The tip of a button pressed at {at}, the pointer last moved at 20, 20, stands at {stands}");
        }
        finally
        {
            small.Close();
        }

        // The tip a control shows, laid in the window's overlay.
        ToolTip? TipOf(Control widget) => window.GetVisualDescendants().OfType<ToolTip>()
            .FirstOrDefault(t => t.Parent is Avalonia.Controls.Primitives.Popup { PlacementTarget: { } owner } && owner == widget);

        // The frame of the menu open over the window: a context menu's, or a menu flyout's (Options, the main menu).
        static Border? OpenFrame(MainWindow window) =>
            (window.OpenContextMenu is { IsOpen: true } menu ? menu : window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().FirstOrDefault(p => p.IsEffectivelyVisible) as Control)
                ?.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.BoxShadow.Count > 0);
    }

    private void The_open_editor_tab_shows_its_close_button_as_Rider_s_does_and_the_others_only_under_the_pointer(MainWindow window)
    {
        window.OpenFile(project.PathOf("Program.cs"));
        window.OpenFile(project.PathOf("Notes.txt"));
        Ui.Settle();
        Border[] tabs = [.. window.EditorArea.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains(StyleClasses.Tab) && b.IsEffectivelyVisible)];
        Assert.Equal(2, tabs.Length);
        foreach (Border tab in tabs)
        {
            bool open = tab.Classes.Contains(StyleClasses.Active);
            Button close = tab.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains(StyleClasses.TabClose));
            Assert.True(close.Opacity == (open ? 1 : 0),
                $"The {(open ? "open" : "other")} tab's × has an opacity of {close.Opacity}, where Rider shows it on the open tab alone until the pointer is over another");
        }
        // Come to by Tab it shows too, in place of the dot of a file with unsaved changes.
        window.EditorArea.CodeEditor.Focus();
        Ui.Type(window, "X", "x");
        window.OpenFile(project.PathOf("Program.cs"));
        Ui.Settle();
        Border changed = tabs.Single(tab => !tab.Classes.Contains(StyleClasses.Active));
        Button keyed = changed.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains(StyleClasses.TabClose));
        Avalonia.Controls.Shapes.Ellipse dot = changed.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>().Single(e => e.Classes.Contains(StyleClasses.Modified));
        foreach (bool keys in (bool[])[true, false])
        {
            (keys ? keyed : (Control)window.EditorArea.CodeEditor).Focus(NavigationMethod.Tab);
            Ui.Settle();
            Assert.True(keyed.Opacity == (keys ? 1 : 0) && dot is { IsVisible: true } && dot.Opacity == (keys ? 0 : 1),
                $"With the keys {(keys ? "on it" : "in the editor")} the × of a changed file's tab has an opacity of {keyed.Opacity} and its dot of {dot.Opacity}");
        }
        window.OpenFile(project.PathOf("Notes.txt"));
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
    }

    private static void ToolWindowTabs(MainWindow window)
    {
        Color mark = Brush(window, TokenKeys.ChosenMark);
        (string Where, double Height, double Size, Thickness Padding, Thickness Border)? first = null;
        int seen = 0;
        foreach (string action in (string[])[AppActions.ShowProblems, AppActions.ShowGit, AppActions.ShowDebug, AppActions.ShowTerminal, AppActions.ShowLocalHistory, AppActions.ShowAspire])
        {
            Assert.True(window.Perform(action), $"{action} did not run");
            Ui.Settle();
            if (action == AppActions.ShowTerminal)
            {
                Ui.WaitFor(() => window.TerminalPanel.Active is { IsRunning: true }, "the shell to start");
            }
            Assert.False(ToolWindowParts(window).OfType<Border>().Any(b => b.Classes.Contains(StyleClasses.Tab)),
                $"{action}'s window has an editor tab's look among its tabs, where every tool window's tab is a panelTab");
            // Its title larger than every word in it (14 over the window's 13), under a header of one height.
            foreach (TextBlock title in ToolWindowParts(window).OfType<TextBlock>().Where(t => t.Classes.Contains(StyleClasses.ToolTitle)))
            {
                Control header = title.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.ToolHeader));
                Assert.True(title.FontSize == 14 && title.FontWeight == FontWeight.SemiBold && Math.Abs(header.Bounds.Height - 38) < 0.5,
                    $"{action}'s window has its title '{title.Text}' in {title.FontSize} pt {title.FontWeight} under a header {header.Bounds.Height:0.#} tall, "
                    + "where every tool window's title is 14 pt semibold under a header 38 tall");
            }
            // Every row a person picks from is one height.
            foreach (ListBoxItem row in ToolWindowParts(window).OfType<ListBoxItem>().Where(r => r.Bounds.Height > 0))
            {
                Assert.True(Math.Abs(row.Bounds.Height - ListRow.Height) < 0.5,
                    $"A row of {action}'s window is {row.Bounds.Height:0.#} px tall, where every list's row is {ListRow.Height}");
            }
            // Read while the window is shown: one hidden leaves the tree, and its tabs their styles with it.
            foreach (ToggleButton tab in ToolWindowParts(window).OfType<ToggleButton>().Where(t => t.Classes.Contains(StyleClasses.PanelTab)))
            {
                seen++;
                string where = $"{action}'s tab '{Words(tab)}'";
                first ??= (where, tab.Bounds.Height, tab.FontSize, tab.Padding, tab.BorderThickness);
                Assert.True(tab.Bounds.Height == first.Value.Height && tab.FontSize == first.Value.Size && tab.Padding == first.Value.Padding
                    && tab.BorderThickness == first.Value.Border && tab.CornerRadius == default,
                    $"{where} is {tab.Bounds.Height:0.#} px tall in {tab.FontSize} pt with padding {tab.Padding} and a border of {tab.BorderThickness}, "
                    + $"where {first.Value.Where} is {first.Value.Height:0.#} px in {first.Value.Size} pt: tool windows' tabs differ");
                ChosenMark underline = tab.GetVisualDescendants().OfType<ChosenMark>().Single();
                Assert.True(underline.IsEffectivelyVisible == (tab.IsChecked == true) && underline.Side == Dock.Bottom
                    && underline.Fill is ISolidColorBrush ink && ink.Color == mark && (tab.IsChecked != true || Math.Abs(underline.Bar.Width - tab.Bounds.Width) < 0.5),
                    $"{where} is {(tab.IsChecked == true ? "open" : "closed")} and its chosen mark {(underline.IsEffectivelyVisible ? "shows" : "is hidden")} "
                    + $"along its {underline.Side} {underline.Bar.Width:0.#} wide, where the open tab alone is underlined across its width in the chosen mark");
            }
            // A strip of one tab that closes nothing offers nothing, and says only what the window shows under it.
            foreach (IGrouping<Visual?, ToggleButton> strip in ToolWindowParts(window).OfType<ToggleButton>().Where(t => t.Classes.Contains(StyleClasses.PanelTab))
                .GroupBy(t => t.GetVisualAncestors().FirstOrDefault(row => row is WrapPanel or ShrinkingRow)))
            {
                Assert.False(strip.Count() == 1 && !strip.Single().GetVisualDescendants().OfType<Button>().Any(b => b.Classes.Contains(StyleClasses.TabClose)),
                    $"{action}'s window shows a strip of its one tab '{Words(strip.First())}', which closes nothing and takes a line to say what the window shows under it");
            }
        }
        Assert.True(seen >= 5, $"Only {seen} tool window tabs were found in Problems, Git, Debug, the Terminal and Aspire");
    }

    /// <summary>A press on the open tab or the chosen segment leaves it chosen, as a press on another chooses that one
    /// alone: the Debug window's Debugger and Console tabs, and Find in Files' scopes.</summary>
    private void A_press_on_the_open_tab_or_the_chosen_segment_leaves_it_chosen_and_one_on_another_chooses_it_alone(MainWindow window)
    {
        window.OpenFile(project.PathOf("Program.cs"));
        Ui.Settle();
        Assert.True(window.Perform(AppActions.ShowDebug), $"{AppActions.ShowDebug} did not run");
        Ui.Settle();
        Chooses([.. ToolWindowParts(window).OfType<ToggleButton>().Where(t => t.Classes.Contains(StyleClasses.PanelTab) && TabName(t) is "Debugger" or "Console")],
            "the Debug window's tabs");
        Passenger.App.Navigation.FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
        Ui.Settle();
        Chooses([.. popup.GetVisualDescendants().OfType<ToggleButton>().Where(t => t.Classes.Contains(StyleClasses.Segment) && t.IsEffectivelyVisible)], "Find in Files' scopes");

        static void Chooses(ToggleButton[] row, string what)
        {
            Assert.True(row.Length >= 2 && row.Count(t => t.IsChecked == true) == 1, $"{what} are [{string.Join(", ", row.Select(TabName))}], {row.Count(t => t.IsChecked == true)} of them chosen");
            ToggleButton chosen = row.Single(t => t.IsChecked == true);
            Ui.Click(chosen);
            Assert.True(chosen.IsChecked == true && row.Count(t => t.IsChecked == true) == 1,
                $"A press on {what}' chosen '{TabName(chosen)}' let it go, leaving {row.Count(t => t.IsChecked == true)} chosen, where it stays chosen");
            ToggleButton other = row.First(t => t != chosen);
            Ui.Click(other);
            Assert.True(other.IsChecked == true && row.Count(t => t.IsChecked == true) == 1,
                $"A press on {what}' '{TabName(other)}' left {string.Join(", ", row.Where(t => t.IsChecked == true).Select(TabName))} chosen, where it alone is");
        }
    }

    /// <summary>Every row of tabs gives way one way, as a tool window header's do: a window's pages, a pane's and a dialog's
    /// tabs stand on one row however narrow their place, the open one whole and those with no room behind Hidden Tabs,
    /// never wrapped a tab a line nor scrolled out of sight. A ChoiceRow of tabs of its own, whose toggles wrap, or a
    /// ToolTabs.Strip a scroller holds, fails here, naming its line; and a Strip given a few tabs' room in a pane's bar, in
    /// a tool window's bar beside a tool and in a dialog's grid keeps its tabs on one row, none of words alone drawn cut.</summary>
    [AvaloniaFact]
    public void Every_row_of_tabs_gives_way_on_one_row_never_wrapping_a_tab_a_line_or_scrolling()
    {
        List<string> rows = SourceFiles.Lines(@":\s*ChoiceRow<", homes: ["src/Passenger.App/Segments.cs", "src/Passenger.App/ToolWindows/ToolTabs.cs"]);
        Assert.True(rows.Count == 0, $"{rows.Count} rows of choices are of a kind of their own, whose toggles wrap onto lines of their own in a narrow "
            + $"place: make a row of tabs a ToolTabs.Strip, which gives way as a header's tabs do, and a few choices side by side Segments:\n{string.Join("\n", rows)}");
        Regex strip = new(@"\bStrip<[\w.<>, ?]+>\s+(\w+)");
        Regex scrolled = new(@"\bnew\s+ScrollViewer\s*\{[^{}]*?\bContent\s*=\s*(\w+)");
        List<string> held = [];
        foreach ((string relative, string file) in SourceFiles.CSharp())
        {
            string text = File.ReadAllText(file);
            HashSet<string> strips = [.. strip.Matches(text).Select(m => m.Groups[1].Value)];
            held.AddRange(scrolled.Matches(text).Where(m => strips.Contains(m.Groups[1].Value))
                .Select(m => $"{relative}:{LineOf(text, m.Index)}: {text.Split('\n')[LineOf(text, m.Index) - 1].Trim()}"));
        }
        Assert.True(held.Count == 0, $"{held.Count} rows of tabs scroll, so in a narrow place a window's pages go out of sight with nothing saying they "
            + $"are there: give the Strip its place's width, a window's pages its header through ToolWindow.Tools:\n{string.Join("\n", held)}");
        Assert.Matches(strip, "    private readonly ToolTabs.Strip<PartRun> partTabs = new();");
        Assert.Equal("partTabs", scrolled.Match("        partBar = ToolBars.Top(new ScrollViewer { Content = partTabs, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto });").Groups[1].Value);

        List<(string Where, Passenger.App.ToolWindows.ToolTabs.Strip<int> Tabs)> placed = [];
        Control Placed(string where, Func<Passenger.App.ToolWindows.ToolTabs.Strip<int>, Control> place)
        {
            Passenger.App.ToolWindows.ToolTabs.Strip<int> tabs = new();
            foreach (string name in (string[])["Structured Logs", "Traces", "Paths to Roots", "Key Paths", "Environment", "Ports"])
            {
                // Every other one closes, as a search's or a session's tab does, its × a button's icon, not the tab's.
                tabs.Add(tabs.Keys.Count, Passenger.Core.Words.Verbatim(name), tabs.Keys.Count % 2 == 1 ? () => { } : null);
            }
            tabs.Choice = 3;
            placed.Add((where, tabs));
            return place(tabs);
        }
        Button after = ToolButtons.Of(IconKeys.Run, Passenger.Core.Words.Verbatim("Run"), () => { });
        StackPanel shown = new()
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Spacing = Gaps.Wide,
            Children =
            {
                new Border { Width = 260, Child = Placed("a header's tabs with a button after them", tabs => new ShrinkingRow { Spacing = Gaps.Tight, Children = { tabs, after } }) },
                new Border { Width = 220, Child = Placed("a tool window's bar beside a tool", tabs => Passenger.App.ToolWindows.ToolBars.Top(Passenger.App.ToolWindows.ToolBars.Flow(tabs,
                    ToolButtons.Of(IconKeys.Filter, Passenger.Core.Words.Verbatim("Filter"), () => { })))) },
                new Border { Width = 220, Child = Placed("a dialog's grid", tabs => new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Children = { tabs } }) },
            },
        };
        // Widths a few pixels apart, so some leave the next tab an icon's room and more at the row's end.
        for (int width = 150; width <= 330; width += 15)
        {
            shown.Children.Add(new Border { Width = width, Child = Placed($"a pane's bar {width} wide", Passenger.App.ToolWindows.ToolBars.Top) });
        }
        Window window = new() { Width = 400, Height = 900, Content = shown };
        window.Show();
        try
        {
            Ui.Settle();
            foreach ((string where, Passenger.App.ToolWindows.ToolTabs.Strip<int> tabs) in placed)
            {
                ShrinkingRow row = Assert.IsType<ShrinkingRow>(tabs.Toggles[0].GetVisualParent());
                ToggleButton[] standing = [.. tabs.Toggles.Where(tab => !row.GoneWhole.Contains(tab))];
                double[] tops = [.. standing.Select(tab => Math.Round(tab.TranslatePoint(default, window)?.Y ?? double.NaN))];
                Assert.True(tops.Distinct().Count() == 1 && standing.All(tab => tab.Bounds.Width >= tab.DesiredSize.Width - 0.5),
                    $"In {where}, the tabs stand at [{string.Join(", ", tops)}], [{string.Join(", ", standing.Select(t => $"{t.Bounds.Width:0.#} of {t.DesiredSize.Width:0.#}"))}] "
                    + "wide: a row of tabs short of room stands on one row, each tab whole or gone behind Hidden Tabs");
                Assert.True(standing.Contains(tabs[3]) && row.GoneWhole.Count > 0 && row.Lister is { IsEffectivelyVisible: true },
                    $"In {where}, {row.GoneWhole.Count} of six tabs went behind Hidden Tabs ({(row.Lister?.IsEffectivelyVisible == true ? "shown" : "not shown")}) and the open "
                    + $"one {(standing.Contains(tabs[3]) ? "stands" : "went")}: in a few tabs' room the rest go behind a Hidden Tabs that shows, the open one staying");
                ToggleButton[] cut = [.. tabs.Toggles.Where(tab => tab.Opacity > 0 && (row.GoneWhole.Contains(tab) || tab.Clip is not null))];
                Assert.True(cut.Length == 0, $"In {where}, {cut.Length} tab of words alone is drawn cut at the row's end, its words stopping mid-letter with no "
                    + "ellipsis: a tab with no icon to show stands whole or goes behind Hidden Tabs");
            }
            Control lister = ((ShrinkingRow)placed[0].Tabs.Toggles[0].GetVisualParent()!).Lister!;
            double listed = lister.TranslatePoint(new Point(lister.Bounds.Width, 0), window)?.X ?? double.NaN;
            double button = after.TranslatePoint(default, window)?.X ?? double.NaN;
            Assert.True(Math.Abs(button - listed - Gaps.Tight) < 1, $"The button after a header's tabs stands at {button:0.#}, where their Hidden Tabs ends at {listed:0.#}: "
                + "a row of tabs gone short hands back the room it leaves, so what follows it stands right after it");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Every_choice_shows_the_chosen_mark_beside_its_ground_and_none_is_drawn_by_a_ground_of_its_own()
    {
        MainWindow window = Open(1200, 800);
        try
        {
            Flow.Step("Every chosen row tab stripe button and toolbar toggle shows the chosen mark beside its ground and nothing else does", () =>
            {
                Every_chosen_row_tab_stripe_button_and_toolbar_toggle_shows_the_chosen_mark_beside_its_ground_and_nothing_else_does(window);
                window.RequestedThemeVariant = null;
                window.ApplySettings(new AppSettings());
                ResetWindow(window, 1200, 800);
            });
            Flow.Step("A places open titled tab joins its window marked along its foot and an edge tabs mark stands beside its words", () =>
            {
                A_places_open_titled_tab_joins_its_window_marked_along_its_foot_and_an_edge_tabs_mark_stands_beside_its_words(window);
            });
        }
        finally
        {
            window.RequestedThemeVariant = null;
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>Every choice the window shows (a list's or a tree's chosen row, the open editor tab, a tool window's open
    /// tab, a stripe's open window's button, a toolbar's toggle that is on: Problems' severities, Mute Breakpoints) is shown by
    /// the one chosen mark beside its ground, in the chosen mark's colour on the side its kind takes, and nothing unchosen
    /// shows one, under each look dark and light; every row, tab, stripe button and toolbar toggle holds exactly one mark, so
    /// none draws its choice another way, by a ground alone a person with low vision may not tell from the page.</summary>
    private void Every_chosen_row_tab_stripe_button_and_toolbar_toggle_shows_the_chosen_mark_beside_its_ground_and_nothing_else_does(MainWindow window)
    {
        window.OpenFile(project.PathOf("Program.cs"));
        window.OpenFile(project.PathOf("Notes.txt"));
        Assert.True(window.Perform(AppActions.ShowProblems), "Problems did not show");
        Ui.Settle();
        Ui.Click(Toggle(window, "Show Warnings"));
        window.ExplorerView.Choose(window.ExplorerView.Tree.Rows.First(r => r.Name == "Notes.txt"));
        Ui.Settle();
        UnderEachVariant(window, variant => ChoicesMarked(window, variant, ["row", "stripe button", "tool window tab", "editor tab", "toolbar toggle"], ["toolbar toggle"]));

        Assert.True(window.Perform(AppActions.ShowDebug), "Debug did not show");
        Ui.Settle();
        ToggleButton mute = Toggle(window, "Mute Breakpoints");
        Ui.Click(mute);
        Assert.True(mute.IsChecked == true, "Mute Breakpoints did not turn on");
        UnderEachVariant(window, variant => ChoicesMarked(window, variant, ["toolbar toggle"], []));
        Ui.Click(mute);
        Assert.True(mute.IsChecked == false, "Mute Breakpoints did not turn off");
        UnderEachVariant(window, variant => ChoicesMarked(window, variant, [], ["toolbar toggle"]));
    }

    /// <summary>Under titled tabs, under each look and every carried one, dark and light: a place's tabs stand on the frame's
    /// ground under its window, a band of the frame under them before the window below, the open one on the window's ground
    /// joined to it and marked along its foot; an open edge tab is marked along its start down a side, as a stripe button
    /// is, and under it across the foot; no mark lies over its words or icon.</summary>
    private void A_places_open_titled_tab_joins_its_window_marked_along_its_foot_and_an_edge_tabs_mark_stands_beside_its_words(MainWindow window)
    {
        window.OpenFile(project.PathOf("Program.cs"));
        window.ApplySettings(window.Settings with { ToolWindowLook = ToolWindowLook.TitledTabs });
        SourcedTheme?[] looks = [.. Looks, .. ThemeSource.Carried.Select(SourcedTheme.BuiltIn)];
        UnderEachVariant(window, variant =>
        {
            // A look's own layout may have put either away.
            window.DockHost.Show(ToolWindowIds.Explorer);
            window.DockHost.Show(ToolWindowIds.Build);
            Ui.Settle();
            FootTabsJoined(window, variant);
            window.DockHost.Peek(ToolWindowIds.Bookmarks);
            Ui.Settle();
            ChoicesMarked(window, variant, ["titled tab", "edge tab down a side"], ["titled tab", "edge tab down a side"]);
            window.DockHost.Hide(ToolWindowIds.Bookmarks);
            Ui.Settle();
        }, looks);

        UnderEachVariant(window, variant =>
        {
            // The foot's edge stands while neither bottom place shows a window; one that shows names the other's.
            foreach (Passenger.App.Docking.ToolWindow shown in window.DockHost.Windows.Where(w => w is { Anchor: Passenger.App.Docking.ToolAnchor.BottomLeft or Passenger.App.Docking.ToolAnchor.BottomRight, IsShown: true, Mode: Passenger.App.Docking.ToolMode.Docked }).ToList())
            {
                window.DockHost.Hide(shown.Id);
            }
            Ui.Settle();
            window.DockHost.Peek(ToolWindowIds.Build);
            Ui.Settle();
            ChoicesMarked(window, variant, ["edge tab across the foot"], ["edge tab across the foot"]);
            window.DockHost.Hide(ToolWindowIds.Build);
            Ui.Settle();
        }, looks);
    }

    /// <summary>The Explorer's place's tabs on the frame's ground, meeting the Explorer beside the tabs with no line between but
    /// the panels' own where a look stands them apart, a band of the frame under them, or the look's room between panels,
    /// right above Build, and its open tab on the Explorer's own ground at the strip's top, joined to it with no line or room
    /// between.</summary>
    private static void FootTabsJoined(MainWindow window, ThemeVariant variant)
    {
        Control pane = Pane(window.ExplorerView);
        Border strip = pane.GetVisualChildren().OfType<Border>().Single(b => b.Classes.Contains(StyleClasses.ToolTabStrip));
        Border band = pane.GetVisualChildren().OfType<Border>().Single(b => b.Classes.Contains(StyleClasses.ToolFootBand));
        Border open = strip.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains(StyleClasses.Tab) && b.Classes.Contains(StyleClasses.Active));
        double gap = Panels.GetGap(pane);
        Rect at = Placed(window, strip);
        Rect foot = gap > 0 ? new Rect(at.BottomLeft, new Size(at.Width, gap)) : Placed(window, band);
        Rect tab = Placed(window, open);
        Point clear = new(at.Right - 12, at.Top);
        Rect[] panes = [.. window.DockHost.GetVisualDescendants().OfType<Control>().Where(c => c != pane && c.IsEffectivelyVisible && c.Classes.Contains(StyleClasses.ToolPane))
            .Select(c => Placed(window, c))];
        Rect[] below = [.. panes.Where(p => Math.Abs(p.Top - foot.Bottom) <= 2 && p.Left <= clear.X && p.Right >= clear.X)];
        Assert.True(strip.IsEffectivelyVisible && band.IsEffectivelyVisible == (gap == 0) && Math.Abs(foot.Top - at.Bottom) < 0.5 && below.Length == 1,
            $"{variant}: the Explorer's place shows {(strip.IsEffectivelyVisible ? "" : "no ")}tabs at its foot at {at}, the frame under them at {foot}, its band {(band.IsEffectivelyVisible ? "shown" : "hidden")}, "
            + $"with {below.Length} windows right below them, the other windows at {string.Join("; ", panes)}");
        Color panel = Brush(window, TokenKeys.Panel);
        using (Picture picture = new(window))
        {
            picture.Meets("the Explorer and its place's tabs", clear, across: false, panel, Brush(window, TokenKeys.Frame), line: gap > 0 ? Brush(window, TokenKeys.PanelEdge) : null);
            picture.Meets("the Explorer and its open tab", new Point(tab.Left + 4, at.Top), across: false, panel, panel);
        }
        Assert.True(Math.Abs(tab.Top - at.Top) < 0.5, $"{variant}: the Explorer's open tab stands {tab.Top - at.Top} below the top of its strip, where it meets the window it names");
    }

    /// <summary>A toolbar's toggle shown in the window, by the name a screen reader says for it.</summary>
    private static ToggleButton Toggle(MainWindow window, string name) =>
        window.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(t => t.IsEffectivelyVisible && AutomationProperties.GetName(t) == name)
        ?? throw new Xunit.Sdk.XunitException($"No toggle named {name} shows");

    /// <summary>Holds the window to a check under each look (<see cref="Looks"/>, or those given), dark and light.</summary>
    private static void UnderEachVariant(MainWindow window, Action<ThemeVariant> check, IReadOnlyList<SourcedTheme?>? looks = null)
    {
        foreach (ThemeVariant variant in (ThemeVariant[])[ThemeVariant.Dark, ThemeVariant.Light])
        {
            window.RequestedThemeVariant = variant;
            UnderEachLook(window, () => check(variant), looks);
        }
    }

    /// <summary>Holds every choice shown to the chosen mark, on its kind's side and clear of its words and icons, failing
    /// where a kind <paramref name="chosen"/> names was seen nowhere chosen, or one <paramref name="unchosen"/> names nowhere
    /// unchosen, so it went unchecked.</summary>
    private static void ChoicesMarked(MainWindow window, ThemeVariant variant, string[] chosen, string[] unchosen)
    {
        Color ink = Brush(window, TokenKeys.ChosenMark);
        // The edge of the open editor tab its look says.
        Dock tabEdge = window.TryFindResource(TokenKeys.TabMark, variant, out object? edge) && edge is Thickness { Top: > 0 } ? Dock.Top : Dock.Bottom;
        ILookup<Control?, ChosenMark> marks = window.GetVisualDescendants().OfType<ChosenMark>()
            .ToLookup(m => m.TemplatedParent as Control ?? m.GetVisualParent()?.GetVisualParent() as Control);
        List<string> wrong = [];
        HashSet<string> seen = [];
        HashSet<string> passed = [];
        foreach (Control host in window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0))
        {
            (string What, bool Chosen, Dock Side)? kind = host switch
            {
                ListBoxItem row => ("row", row.IsSelected, Dock.Left),
                ToggleButton stripe when stripe.Classes.Contains(StyleClasses.Stripe) => ("stripe button", stripe.IsChecked == true, Dock.Left),
                ToggleButton tab when tab.Classes.Contains(StyleClasses.PanelTab) || tab.Classes.Contains(StyleClasses.Segment) => ("tool window tab", tab.IsChecked == true, Dock.Bottom),
                ToggleButton toggle when toggle.Classes.Contains(StyleClasses.Tool) || toggle.Classes.Contains(StyleClasses.Outcome) => ("toolbar toggle", toggle.IsChecked == true, Dock.Bottom),
                Border tab when tab.Classes.Contains(StyleClasses.Tab) => TabsOf(tab) switch
                {
                    { } tabs when tabs.Classes.Contains(StyleClasses.ToolTabStrip) => ("titled tab", tab.Classes.Contains(StyleClasses.Active), Dock.Bottom),
                    { } tabs when tabs.Classes.Contains(StyleClasses.EdgeTabsDown) => ("edge tab down a side", tab.Classes.Contains(StyleClasses.Active), Dock.Left),
                    { } tabs when tabs.Classes.Contains(StyleClasses.EdgeTabs) => ("edge tab across the foot", tab.Classes.Contains(StyleClasses.Active), Dock.Bottom),
                    _ => ("editor tab", tab.Classes.Contains(StyleClasses.Active), tabEdge),
                },
                Border row when row.Classes.Contains(StyleClasses.Chosen) => ("row laid out by hand", true, Dock.Left),
                _ => null,
            };
            if (kind is not { } k)
            {
                continue;
            }
            string where = $"{variant}: a {k.What} ({Words(host)})";
            ChosenMark[] own = [.. marks[host]];
            if (own.Length != 1)
            {
                wrong.Add($"{where} holds {own.Length} chosen marks, so its choice is drawn another way");
                continue;
            }
            ChosenMark mark = own[0];
            if (!k.Chosen)
            {
                passed.Add(k.What);
            }
            if (mark.IsEffectivelyVisible != k.Chosen)
            {
                wrong.Add($"{where} is {(k.Chosen ? "chosen and shows no" : "not chosen and shows its")} chosen mark");
            }
            else if (k.Chosen)
            {
                seen.Add(k.What);
                Rect bar = mark.Bar;
                if (mark.Side != k.Side || mark.Fill is not ISolidColorBrush { Color: Color fill } || fill != ink || Math.Min(bar.Width, bar.Height) < ChosenMark.Breadth
                    || !new Rect(mark.Bounds.Size).Contains(bar))
                {
                    wrong.Add($"{where} shows its mark along its {mark.Side} as {bar} in {mark.Fill}, where a {k.What}'s is {ChosenMark.Breadth} broad along its {k.Side} "
                        + $"in the chosen mark's {ink}");
                }
                foreach (Control part in host.GetVisualDescendants().OfType<Control>().Where(c => c is TextBlock { Text.Length: > 0 } or PathIcon or RowIcon && c.IsEffectivelyVisible))
                {
                    // Words turned to run down a side are measured by what turns them, which lays them out as drawn.
                    Control laid = part.FindAncestorOfType<LayoutTransformControl>() is { } turned && host.IsVisualAncestorOf(turned) ? turned : part;
                    Rect drawn = laid.TransformToVisual(mark) is { } into ? new Rect(laid.Bounds.Size).TransformToAABB(into) : default;
                    if (drawn.Intersects(bar))
                    {
                        wrong.Add($"{where} draws its mark at {bar} over its {(part is TextBlock words ? $"'{words.Text}'" : "icon")} at {drawn}, where it stands beside them");
                    }
                }
            }
        }
        foreach (ChosenMark stray in marks.Where(g => g.Key is null).SelectMany(g => g).Where(m => m.IsEffectivelyVisible))
        {
            wrong.Add($"{variant}: a chosen mark shows in {stray.GetVisualParent()?.GetType().Name} with no row, tab, stripe button or toggle it marks");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} choices are drawn otherwise than by the chosen mark beside their ground, so a person may not tell what is chosen:\n"
            + string.Join("\n", wrong));
        Assert.True(chosen.All(seen.Contains), $"{variant}: only {string.Join(", ", seen)} were seen chosen of {string.Join(", ", chosen)}, so the rest went unchecked");
        Assert.True(unchosen.All(passed.Contains), $"{variant}: only {string.Join(", ", passed)} were seen unchosen of {string.Join(", ", unchosen)}, so the rest went unchecked");
    }

    /// <summary>The two windows that list a run's services, Containers and Aspire, have one layout: their tabs are of one
    /// vocabulary in one order, Log first and shown at first, and their toolbars' service actions are one group in one order
    /// right after their Refresh, as their rows' menus begin with them.</summary>
    private static void The_Containers_and_Aspire_windows_share_their_tabs_order_and_their_toolbars_service_group(MainWindow window)
    {
        string[] services = [.. Passenger.App.ToolWindows.RunWindows.ServiceActions.Select(service => service.Action)];
        foreach ((string action, Control view, string refresh) in (ReadOnlySpan<(string, Control, string)>)[
            (AppActions.ShowContainers, window.ContainersWindow, AppActions.ContainersRefresh), (AppActions.ShowAspire, window.AspireWindow, AppActions.AspireRefresh)])
        {
            Assert.True(window.Perform(action), $"{action} did not run");
            Ui.Settle();
            // Every tab the window has, those its chosen row does not show too.
            ToggleButton[] tabs = [.. view.GetVisualDescendants().OfType<ToggleButton>().Where(tab => tab.Classes.Contains(StyleClasses.PanelTab)
                && Passenger.App.ToolWindows.RunWindows.Tabs.Contains(TabName(tab)))];
            string[] names = [.. tabs.Select(TabName)];
            Assert.True(names.Length >= 3, $"{action}'s window has only the tabs [{string.Join(", ", names)}]");
            Assert.Equal([.. Passenger.App.ToolWindows.RunWindows.Tabs.Where(names.Contains)], names);
            Assert.True(names[0] == "Log" && tabs[0].IsChecked == true, $"{action}'s window opens on {names.FirstOrDefault(n => tabs[Array.IndexOf(names, n)].IsChecked == true)}, where both open on Log");
            string[] toolbar = [.. view.GetVisualDescendants().OfType<Button>().Where(button => button.Classes.Contains(StyleClasses.Tool) && ActionButtons.GetAction(button) is not null)
                .Select(button => ActionButtons.GetAction(button)!)];
            int at = Array.IndexOf(toolbar, refresh) + 1;
            Assert.True(at > 0 && toolbar.Skip(at).Take(services.Length).SequenceEqual(services),
                $"{action}'s toolbar is [{string.Join(", ", toolbar)}], where both have the service actions [{string.Join(", ", services)}] right after their Refresh");
            foreach (string service in services)
            {
                Button button = view.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains(StyleClasses.Tool) && ActionButtons.GetAction(b) == service);
                Assert.Equal(window.Actions[service]!.Title.English, ActionTips.Of(button) ?? ToolTip.GetTip(button) as string);
            }
        }
    }

    private static void Popups(MainWindow window)
    {
        List<(string What, Border Frame)> seen = [];
        void Popup(string what, Action open)
        {
            open();
            Ui.Settle();
            Ui.WaitFor(() => window.IsPopupOpen, what);
            Border frame = window.Popup!.GetSelfAndVisualDescendants().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.Popup));
            HoldsToPopupRules(what, frame);
            seen.Add((what, frame));
            Ui.Press(window, "ESCAPE");
        }
        Popup("Find Action", () => window.Perform(AppActions.FindAction));
        Popup("Go to File", () => window.Perform(AppActions.GoToFile));
        Popup("Go to Symbol", () => window.Perform(AppActions.GoToSymbol));
        Popup("Recent Files", () => window.ShowRecentFiles());
        Popup("Switcher", () => window.Perform(AppActions.Switcher));
        Popup("Recent Locations", () => window.Perform(AppActions.RecentLocations));
        Popup("Find in Files", () => window.ShowFindInFiles(false));
        Popup("Stash Changes", () => window.Perform(AppActions.Stash));
        Popup("IDE Internal Errors", () => window.ShowErrors());

        TextBlock[] titles = [.. seen.SelectMany(s => s.Frame.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains(StyleClasses.PaneTitle)))];
        Assert.True(titles.Length >= seen.Count - 2, $"Only {titles.Length} of {seen.Count} popups have a title of the popups' look");
        Assert.True(titles.All(t => t.FontSize == titles[0].FontSize && t.FontWeight == titles[0].FontWeight),
            "Popups' titles differ in size or weight: " + string.Join(", ", titles.Select(t => $"'{t.Text}' {t.FontSize} {t.FontWeight}")));
    }

    /// <summary>A list's rows as every list's are, <see cref="ListRow.Height"/> tall: a dialog's check rows
    /// (<see cref="CheckRows"/>) are held to it here, but one whose detail has no room beside its name and wraps under it,
    /// whole: no word of a check row is cut short.</summary>
    internal static void HoldsToRowHeight(string what, Visual within)
    {
        foreach (ListBoxItem row in within.GetVisualDescendants().OfType<ListBoxItem>().Where(r => r.IsEffectivelyVisible))
        {
            bool under = row.GetVisualDescendants().OfType<Passenger.App.ToolWindows.ToolFlow>().Any(flow => flow.Children.Where(c => c.IsVisible).ToArray() is [var name, .., var detail] && detail.Bounds.Y > name.Bounds.Bottom - 0.5);
            Assert.True(under ? row.Bounds.Height > ListRow.Height : Math.Abs(row.Bounds.Height - ListRow.Height) < 0.5,
                $"A row of {what} is {row.Bounds.Height:0.#} px tall, where every list's row is {ListRow.Height}, taller only where its detail wraps under its name");
            string[] cut = [.. row.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.TextLayout.TextLines.Any(l => l.HasCollapsed)).Select(t => t.Text ?? string.Empty)];
            Assert.True(cut.Length == 0, $"A row of {what} cuts [{string.Join(" | ", cut)}] short, where a check row's words wrap whole");
        }
        if (within is Window dialog)
        {
            HoldsBoxesInLine(what, dialog);
        }
    }

    /// <summary>Each check row's box and its name on one middle line, to a pixel of the screen, at the display scales people
    /// use; the dialog is left at its own.</summary>
    private static void HoldsBoxesInLine(string what, Window dialog)
    {
        double own = dialog.RenderScaling;
        try
        {
            foreach (double scale in (double[])[1, 1.25, 2])
            {
                dialog.SetRenderScaling(scale);
                Ui.Settle();
                int held = 0;
                foreach (ListBoxItem row in dialog.GetVisualDescendants().OfType<ListBoxItem>().Where(r => r.IsEffectivelyVisible))
                {
                    if (row.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault() is not { } box)
                    {
                        continue;
                    }
                    Rect square = Placed(dialog, box.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "NormalRectangle"));
                    TextBlock name = row.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text));
                    double words = Placed(dialog, name).Top + (name.TextLayout.TextLines[0].Height / 2);
                    Assert.True(Math.Abs(square.Center.Y - words) <= 1 / scale,
                        $"In {what} at {scale:0%}, {name.Text}'s box has its middle at {square.Center.Y:0.##} and its name at {words:0.##}, so the box stands out of its line");
                    held++;
                }
                Assert.True(held > 0, $"{what} shows no check row to hold to its line");
            }
        }
        finally
        {
            dialog.SetRenderScaling(own);
            Ui.Settle();
        }
    }

    /// <summary>A popup's frame as every popup's is: a width of the popups' scale (<see cref="PopupFrame"/>), the frame's
    /// room (none where its rows reach its sides and its parts set their own), its rows <see cref="ListRow.Height"/> tall,
    /// and no word cut nor anything drawn over another in it (LayoutFaults); a popup that lives elsewhere (the debugger's
    /// hover card) is held to it here too.</summary>
    internal static void HoldsToPopupRules(string what, Border frame)
    {
        Assert.True(frame.Classes.Contains(StyleClasses.Popup), $"{what} is not framed as the popups are (Border.popup)");
        List<string> faults = LayoutFaults.Of((Visual?)TopLevel.GetTopLevel(frame) ?? frame, frame, what);
        Assert.True(faults.Count == 0, string.Join("\n", faults));
        Assert.True(PopupFrame.Widths.Any(w => Math.Abs(frame.Bounds.Width - w) < 0.5),
            $"{what} is {frame.Bounds.Width:0.#} px wide, not one of the popups' widths ({string.Join(", ", PopupFrame.Widths)})");
        Thickness[] rooms = [PopupFrame.Inset, PopupFrame.CardInset, ListRow.PopupList, default];
        Assert.True(rooms.Contains(frame.Padding),
            $"{what} keeps {frame.Padding} round what it holds, where a popup's frame keeps PopupFrame.Inset (a card's CardInset, a list's ListRow.PopupList)");
        foreach (ListBoxItem row in frame.GetVisualDescendants().OfType<ListBoxItem>().Where(r => r.IsEffectivelyVisible))
        {
            Assert.True(Math.Abs(row.Bounds.Height - ListRow.Height) < 0.5,
                $"A row of {what} is {row.Bounds.Height:0.#} px tall, where every popup's row is {ListRow.Height}");
        }
    }

    /// <summary>The popups' host frames a popup and keeps it inside the window whatever it is handed: a bare frame, a frame
    /// of its own Border type, a popup of its own template with no width set, the colour picker, or a panel with no frame,
    /// opened by the window's foot and right edge or centred under its top.</summary>
    private static void A_popup_is_framed_and_kept_inside_the_window_however_it_is_built(MainWindow window)
    {
        List<string> wrong = [];
        Check("A bare Border.popup", () => new Border { Classes = { StyleClasses.Popup }, Padding = new Thickness(10), Child = Words() });
        Check("A popup of its own Border type", () => new OwnFrame { Classes = { StyleClasses.Popup }, Padding = new Thickness(10), Child = Words() });
        Check("A UserControl with no width", () => new UserControl { Content = new Border { Classes = { StyleClasses.Popup }, Padding = new Thickness(10), Child = Words() } });
        Check("The colour picker", () => new Passenger.App.Xaml.ColourPicker(new Passenger.Xaml.Features.Argb(255, 200, 40, 40)));
        Check("A panel with no frame", () => new StackPanel { Children = { Words() } });
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));

        void Check(string what, Func<Control> make)
        {
            Color ground = Brush(window, TokenKeys.Popup);
            foreach (bool atEdge in (bool[])[true, false])
            {
                string where = atEdge ? "opened by the window's foot and right edge" : "centred under the window's top";
                Control popup = make();
                window.Popups.Show(popup, atEdge ? window.Popups.PointIn(window, new Point(window.Bounds.Width - 10, window.Bounds.Height - 10)) : null);
                Ui.Settle();
                Border? frame = PopupFrame.FrameOf(popup);
                Rect placed = frame is null ? default : Placed(window, frame);
                Rect inside = new Rect(window.Bounds.Size).Deflate(4);
                if (frame is null || frame.Background is not ISolidColorBrush { Color: Color drawn } || drawn != ground)
                {
                    wrong.Add($"{what} {where} shows on {(frame?.Background as ISolidColorBrush)?.Color.ToString() ?? "no ground"}, where every popup stands in the popups' frame on {ground}");
                }
                else if (frame.GetVisualDescendants().OfType<Border>().Any(b => b.Classes.Contains(StyleClasses.Popup)))
                {
                    wrong.Add($"{what} {where} shows a frame inside its frame, drawing two edges and two shadows");
                }
                else if (placed.Width < 200 || placed.Height < 20 || !inside.Contains(placed))
                {
                    wrong.Add($"{what} {where} is drawn at {placed} in a window of {window.Bounds.Size}, cut or outside it, where a popup is kept whole inside the window");
                }
                Assert.True(window.Popup == popup, $"{what} {where} is not the popup the window says is open ({window.Popup?.GetType().Name ?? "none"})");
                window.Popups.Close();
                Ui.Settle();
            }
        }

        static TextBlock Words() => new() { Text = "A popup's words, long enough to need room of their own by the edge" };
    }

    /// <summary>A popup's frame of a type of its own, as the colour picker and the code assist popups are.</summary>
    private sealed class OwnFrame : Border;

    /// <summary>A list row's name stays whole while its row has room for it, its detail standing at the row's end and giving
    /// way first (#2802): Open Worktree…'s branch beside its folder, a choice popup's words beside what it says, and Go to
    /// File's file beside its folder, cut among its middle folders, each in its popup at the narrowest window.</summary>
    [AvaloniaFact]
    public void Every_list_rows_detail_gives_way_before_its_name()
    {
        string folder = TestFolders.Create("detail-gives-way-");
        string file = "CheckoutRedesignOrderSummaryViewModelTests.cs";
        string deep = string.Join('/', "src", "Greenhouse.Orders.Checkout", "Redesign", "Presentation", "ViewModels", "OrderSummary");
        TestFolders.Write(folder, Path.Combine(deep, file), "class Tests;\n");
        TestFolders.Write(folder, "Notes.txt", "notes\n");
        MainWindow window = Ui.OpenFolder(folder, width: MainWindow.SmallestWidth, height: 768, languageServer: false, autosaves: false);
        try
        {
            string branch = "feature/checkout-redesign-order-summary";
            string worktree = "greenhouse-orders-checkout-redesign-worktree-folder";
            Shown("Open Worktree…", new Passenger.App.Vcs.WorktreesPopup(Passenger.Core.Words.Verbatim("Open Worktree"),
            [
                new(Passenger.Core.Words.Verbatim("main"), Passenger.Core.Words.Verbatim("greenhouse"), new Passenger.Vcs.WorktreeInfo(folder, null, "refs/heads/main", IsMain: true), Here: true),
                new(Passenger.Core.Words.Verbatim(branch), Passenger.Core.Words.Verbatim(worktree), new Passenger.Vcs.WorktreeInfo(Path.Combine(folder, worktree), null, $"refs/heads/{branch}", IsMain: false), Here: false),
            ], _ => Task.FromResult<IReadOnlyList<Passenger.App.Vcs.WorktreeRow>?>(null)), branch, worktree);
            string choice = "Check out feature/checkout-redesign as a new branch";
            string beside = "tracking origin/feature/checkout-redesign-order-summary";
            Shown("A choice popup", new Passenger.App.Vcs.ChoicePopup(Passenger.Core.Words.Verbatim("Check Out"), Passenger.Core.Words.Verbatim("A branch"),
                [new Passenger.App.Vcs.Choice(Passenger.Core.Words.Verbatim(choice), Passenger.Core.Words.Verbatim(beside), 1)], Passenger.Core.Words.Verbatim("No branch")), choice, beside);

            // Go to File lists the file opened before the one shown.
            window.OpenFile(Path.Combine(folder, deep, file));
            window.OpenFile(Path.Combine(folder, "Notes.txt"));
            Ui.Settle();
            window.Perform(AppActions.GoToFile);
            Ui.WaitFor(() => window.IsPopupOpen, "Go to File");
            Holds("Go to File", window.Popup!, file, deep.Replace('/', Path.DirectorySeparatorChar));
            Ui.Press(window, "ESCAPE");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }

        void Shown(string what, Control popup, string name, string detail)
        {
            window.Popups.Show(popup);
            Ui.Settle();
            Holds(what, popup, name, detail);
            window.Popups.Close();
            Ui.Settle();
        }

        static void Holds(string what, Control popup, string name, string detail)
        {
            TextBlock[] words = [.. popup.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible)];
            TextBlock named = words.FirstOrDefault(t => t.Text == name) ?? throw new Xunit.Sdk.XunitException($"{what} shows no row named {name}");
            TextBlock said = words.FirstOrDefault(t => t.Text == detail) ?? throw new Xunit.Sdk.XunitException($"{what} shows {name} with no detail {detail}");
            Assert.True(!TrimmedTip.IsCutShort(named) && TrimmedTip.IsCutShort(said),
                $"In {what} at the narrowest window, the row's name {(TrimmedTip.IsCutShort(named) ? "is cut" : "is whole")} and its detail {(TrimmedTip.IsCutShort(said) ? "cut" : "whole")}, "
                + "where the name a person picks by stays whole and its detail gives way first");
            Visual row = said.GetVisualParent()!;
            double end = said.Bounds.Right + said.Margin.Right;
            Assert.True(Math.Abs(row.Bounds.Width - end) < 1, $"In {what}, the row's detail ends at {end:0.#} of its row's {row.Bounds.Width:0.#}, where it stands at the row's end");
        }
    }

    /// <summary>The popups made apart from the searches hold to the popups' rules as the searches do (HoldsToPopupRules):
    /// Rename's box, a list of fixes, a change's lines, the colour picker, and Godot's resource picker, items form and keep
    /// preview, Read as Text's view, each at a width of the scale with the frame's room, a list sized by what it holds at the
    /// narrowest width that holds it, and no taller than the rows it holds (the resource picker listing none here).</summary>
    private void Every_popup_made_apart_from_the_searches_takes_a_width_of_the_scale_and_the_frames_room(MainWindow window)
    {
        Check("Rename's box", () => new Passenger.App.CSharp.RenameBox("Greeter"));
        Check("A short list of fixes", () => new Passenger.App.CSharp.ChoicePopup("Fixes", [new("Add using System;", string.Empty, 1), new("Fully qualify", string.Empty, 2)]), PopupFrame.Narrow);
        Check("A list of fixes with long words", () => new Passenger.App.CSharp.ChoicePopup("Fixes",
            [new($"Generate the method '{new string('x', 60)}' in the class it is called on", "the class", 1)]), PopupFrame.Wide);
        Check("A change's lines", () => new Passenger.App.Vcs.ChangePopup("var greeting = \"Hello\";\n", false, () => { }, () => { }, () => { }, () => { }, _ => { }));
        Check("The colour picker", () => new Passenger.App.Xaml.ColourPicker(new Passenger.Xaml.Features.Argb(255, 200, 40, 40)));
        Check("Godot's resource picker", () => new Passenger.App.Godot.GodotResourcePicker(project.Folder, ["Texture2D"], null));
        Check("Godot's items form", () => new Passenger.App.Godot.GodotItemsEditor("waves", Passenger.Workspace.GodotType.Array,
            new Passenger.App.Godot.GodotArray([1L, 2L]) { Element = Passenger.App.Godot.GodotElement.Of(Passenger.Workspace.GodotType.Int) },
            new Passenger.App.Godot.GodotHint(Passenger.App.Godot.GodotEditing.Items) { Element = Passenger.Workspace.GodotType.Int },
            new SilentTuner(), value => Task.FromResult(value), () => { }, (_, _) => new Border()));
        Check("Godot's keep preview", () => new Passenger.App.Godot.GodotKeepPreview("Keep in the scene", [], ["position: the node is made by a script"]));
        Check("Read as Text's view", () => new PlainTextView("Last message", "No errors or warnings in this file", () => { }), PopupFrame.Widest);

        void Check(string what, Func<Control> make, double? width = null)
        {
            Control popup = make();
            window.Popups.Show(popup, window.Popups.PointIn(window, new Point(100, 100)));
            Ui.Settle();
            Border frame = PopupFrame.FrameOf(popup) ?? throw new Xunit.Sdk.XunitException($"{what} shows in no popup's frame");
            HoldsToPopupRules(what, frame);
            Assert.True(width is null || Math.Abs(frame.Bounds.Width - width.Value) < 0.5,
                $"{what} is {frame.Bounds.Width:0.#} px wide, where the narrowest of the popups' widths holding it is {width}");
            foreach (ListBox list in frame.GetVisualDescendants().OfType<ListBox>().Where(l => l.IsEffectivelyVisible))
            {
                double rows = list.GetVisualDescendants().OfType<ListBoxItem>().Count(r => r.IsEffectivelyVisible) * ListRow.Height
                    + list.Padding.Top + list.Padding.Bottom + list.BorderThickness.Top + list.BorderThickness.Bottom;
                Assert.True(list.Bounds.Height <= rows + 1, $"A list of {what} is {list.Bounds.Height:0.#} px tall for {rows:0.#} px of rows, where a popup's list is as tall as what it holds");
            }
            window.Popups.Close();
            Ui.Settle();
        }
    }

    /// <summary>The searches with a switch and without, Find in Files, Stash Changes, Rename's box offering its files, and a
    /// list of choices placed at the caret's line, each pressed round with Tab, then Shift+Tab, a few more times than it has
    /// stops.</summary>
    private void Tab_and_Shift_Tab_keep_the_keys_in_every_popup_and_reach_each_of_its_options(MainWindow window)
    {
        List<string> wrong = [];
        window.OpenFile(project.PathOf("Program.cs"));
        Ui.Settle();
        Held("Find Action", () => window.Perform(AppActions.FindAction), () => window.Popup);
        Held("Recent Files", () => window.ShowRecentFiles(), () => window.Popup);
        Held("Recent Locations", () => window.Perform(AppActions.RecentLocations), () => window.Popup);
        Held("Find in Files", () => window.ShowFindInFiles(false), () => window.Popup);
        Held("Stash Changes", () => window.Perform(AppActions.Stash), () => window.Popup);
        Held("Rename's box offering its files", () =>
        {
            Passenger.App.CSharp.RenameBox box = new("Greeter");
            box.OfferFiles([project.PathOf("Program.cs")], on: true);
            window.Popups.Show(box);
        }, () => window.Popup);
        Held("A list of fixes at the caret's line", () => window.Assist.OfferAtCaret(Passenger.Core.Words.Verbatim("Fixes"),
            [new("Add using System;", string.Empty, 1), new("Fully qualify", string.Empty, 2)], _ => Task.CompletedTask),
            () => window.GetVisualDescendants().OfType<Passenger.App.CSharp.ChoicePopup>().FirstOrDefault(p => p.IsEffectivelyVisible));
        Assert.True(wrong.Count == 0, $"{wrong.Count} popups let the keys go to the window behind them or keep an option from them:\n{string.Join("\n", wrong)}");

        void Held(string what, Action open, Func<Control?> shown)
        {
            open();
            Ui.Settle();
            Control popup = shown() ?? throw new Xunit.Sdk.XunitException($"{what} did not open");
            int stops = popup.GetVisualDescendants().OfType<Control>().Count(c => c.Focusable && c.IsEffectivelyVisible && KeyboardNavigation.GetIsTabStop(c) && c is not ListBoxItem);
            HashSet<object> reached = [];
            foreach (string key in (string[])["TAB", "shift TAB"])
            {
                for (int i = 0; i <= stops + 1; i++)
                {
                    Ui.Press(window, key);
                    object? focused = window.FocusManager?.GetFocusedElement();
                    if (focused is not Visual at || !(at == popup || popup.IsVisualAncestorOf(at)))
                    {
                        wrong.Add($"{what}: {key}, pressed {i + 1} times, gave the keys to {(focused as Control)?.GetType().Name ?? "nothing"} {(focused as Control)?.Name} behind it");
                        Ui.Press(window, "ESCAPE");
                        return;
                    }
                    reached.Add(at);
                }
            }
            foreach (PopupOption option in popup.GetVisualDescendants().OfType<PopupOption>().Where(o => o.IsEffectivelyVisible && !reached.Contains(o)))
            {
                wrong.Add($"{what}: its option \"{option.Content}\" is no stop of Tab or Shift+Tab, so it can't be turned by keys");
            }
            Ui.Press(window, "ESCAPE");
            Ui.WaitFor(() => shown() is not { IsEffectivelyVisible: true }, $"{what} to close at Escape");
        }
    }

    /// <summary>A Godot form's tuner that hears nothing: the form is shown, not used.</summary>
    private sealed class SilentTuner : Passenger.App.Godot.IGodotTuner
    {
        public void Settled(long element)
        {
        }

        public void Keep(Passenger.App.Godot.GodotTuned tuned, Control from)
        {
        }

        public void ShowPopup(Control popup, Control from)
        {
        }

        public void ClosePopup()
        {
        }

        public void Refuse(Passenger.Core.Words why)
        {
        }
    }

    private void Every_scrollbar_is_Rider_s_thin_and_arrowless_and_a_sideways_one_shows_only_for_what_is_wider(MainWindow window)
    {
        window.OpenFile(project.PathOf("Program.cs"));
        window.Perform(AppActions.ShowProblems);
        Ui.Settle();
        Scrollbars(window);
    }

    private static void Scrollbars(MainWindow window)
    {
        ScrollBar[] bars = [.. window.GetVisualDescendants().OfType<ScrollBar>().Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 0)];
        Assert.Contains(bars, b => b.Orientation == Orientation.Vertical && b.FindAncestorOfType<Passenger.Editor.CodeEditor>() is not null);
        foreach (ScrollBar bar in bars)
        {
            string where = bar.FindAncestorOfType<Passenger.Editor.CodeEditor>() is not null ? "The editor's" : $"A {bar.Parent?.GetType().Name}'s";
            Assert.False(bar.GetVisualDescendants().OfType<RepeatButton>().Any(b => b.Name is "PART_LineUpButton" or "PART_LineDownButton"),
                $"{where} {bar.Orientation} scrollbar has arrows, where Rider's has none");
            double across = bar.Orientation == Orientation.Vertical ? bar.Bounds.Width : bar.Bounds.Height;
            Assert.True(across <= 14, $"{where} {bar.Orientation} scrollbar is {across:0.#} px across, where Rider's are thin");
            Thumb thumb = bar.GetVisualDescendants().OfType<Thumb>().Single();
            double thumbAcross = bar.Orientation == Orientation.Vertical ? thumb.Bounds.Width : thumb.Bounds.Height;
            Assert.True(thumb.CornerRadius.TopLeft > 0 && thumbAcross < across, $"{where} {bar.Orientation} scrollbar's thumb is not Rider's thin rounded one");
            if (bar.Orientation == Orientation.Horizontal && bar.TemplatedParent is ScrollViewer viewer)
            {
                Assert.True(viewer.Extent.Width > viewer.Viewport.Width, $"{where} sideways scrollbar shows for what is no wider than its view");
                Rect shown = Placed(window, Presenter(viewer));
                Assert.True(shown.Bottom <= Placed(window, bar).Top + 0.5, $"{where} sideways scrollbar lies over the last of what it scrolls, where it takes a row of its own");
            }
            if (bar.Orientation == Orientation.Vertical && bar.TemplatedParent is ScrollViewer lines && lines.TemplatedParent is TextBox)
            {
                Rect shown = Placed(window, Presenter(lines));
                Assert.True(shown.Right <= Placed(window, bar).Left + 0.5, "A text box's upright scrollbar lies over its lines' ends, where it takes a column of its own");
            }
        }
    }

    private static ScrollContentPresenter Presenter(ScrollViewer viewer) =>
        viewer.GetVisualDescendants().OfType<ScrollContentPresenter>().First(p => p.TemplatedParent == viewer);

    private static void HalfScreen(MainWindow window)
    {
        // Each look from half a 1920-wide screen, the window's least width, as the last left it shorter.
        window.Width = MainWindow.SmallestWidth;
        window.Height = 768;
        Ui.Settle();
        Assert.True(Math.Abs(window.Bounds.Width - MainWindow.SmallestWidth) < 0.5, $"The window is {window.Bounds.Width:0.#} wide at half a 1920-wide screen: its least width is wider");
        Control end = Named<Control>(window, "ToolbarEnd");
        Control start = Named<Control>(window, "ToolbarStart");
        foreach (Button button in end.GetVisualDescendants().OfType<Button>().Where(b => b.IsVisible))
        {
            Rect at = Placed(window, button);
            Assert.True(at.Right <= window.Bounds.Width + 0.5, $"The toolbar's {ToolTip.GetTip(button)} is cut off at the window's right edge");
        }
        Assert.True(Placed(window, start).Right <= Placed(window, end).Left + 0.5,
            "The toolbar's project and branch widgets run under its run widget, where Rider's give way, ending in an ellipsis");
        TextBlock project = Named<TextBlock>(window, "ProjectName");
        Assert.True(project.TextTrimming == TextTrimming.CharacterEllipsis, "The project's name is cut rather than ending in an ellipsis");
        StripeButtonsFit(window);
        Assert.True(window.EditorArea.Bounds.Width > 200, $"The editor keeps {window.EditorArea.Bounds.Width:0.#} px beside the tool windows");

        Assert.True(window.Perform(AppActions.ShowNuGet), "NuGet did not show");
        Ui.Settle();
        CheckBox prerelease = window.DockHost.GetVisualDescendants().OfType<CheckBox>().First(c => c.Content as string == "Prerelease" && c.IsEffectivelyVisible);
        Rect nuget = Placed(window, prerelease.FindAncestorOfType<Passenger.App.ToolWindows.NuGetView>()!);
        foreach (Control part in ((Panel)prerelease.Parent!).Children.Where(c => c.IsVisible))
        {
            Rect at = Placed(window, part);
            Assert.True(at.Right <= nuget.Right + 0.5 && at.Width > 0, $"NuGet's {part.GetType().Name} is cut off at its window's right edge ({at.Right:0.#} past {nuget.Right:0.#})");
        }

        foreach (string action in (string[])[AppActions.ShowTests, AppActions.ShowFind, AppActions.ShowDebug, AppActions.ShowProfiler, AppActions.ShowLocalHistory])
        {
            Assert.True(window.Perform(action), $"{action} did not run");
            Ui.Settle();
            foreach (TextBlock empty in window.DockHost.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains(StyleClasses.EmptyText) && t.IsEffectivelyVisible))
            {
                Rect text = Placed(window, empty);
                Rect room = Placed(window, (Visual)empty.Parent!);
                Assert.True(text.Left >= room.Left - 0.5 && text.Right <= room.Right + 0.5,
                    $"After {action}, '{empty.Text}' runs past its pane ({text.Left:0.#} to {text.Right:0.#} in {room.Left:0.#} to {room.Right:0.#})");
            }
        }

        window.Height = MainWindow.SmallestHeight;
        Ui.Settle();
        StripeButtonsFit(window);
        ToggleButton more = window.DockHost.GetVisualDescendants().OfType<ToggleButton>().First(b => Equals(ToolTip.GetTip(b), Passenger.App.Docking.DockingWords.MoreToolWindows.Shown) && b.IsEffectivelyVisible);
        string[] hidden = [.. window.DockHost.GetVisualDescendants().OfType<ToggleButton>().Where(b => b.Tag is string && !b.IsVisible).Select(b => (string)b.Tag!)];
        Assert.NotEmpty(hidden);
        Ui.Click(more);
        ContextMenu menu = window.DockHost.WindowsMenu ?? throw new Xunit.Sdk.XunitException("More opened no menu of the tool windows it holds");
        string[] listed = [.. menu.Items.OfType<MenuItem>().Select(i => MenuChoice.NameOf(i)!)];
        Assert.All(hidden, id => Assert.Contains(window.DockHost[id].Title.Shown, listed));
        menu.Close();
        Ui.Settle();
    }

    /// <summary>A window opens inside the working area of a screen smaller than its default size: centred when new, by
    /// the frame the platform reports, whether its content is the title bar or the system's frame stays round it; one
    /// placed past the area's edge is brought onto it.</summary>
    [Gate]
    [AvaloniaFact]
    public void A_window_opens_inside_a_small_screens_working_area_centred_and_one_placed_past_its_edge_is_brought_onto_it()
    {
        PixelRect area = new(0, 0, 3000, 1660);
        MainWindow window = new() { Autosaves = false };
        MainWindow placed = new() { Autosaves = false, Width = 2400, Height = 1400, Position = new PixelPoint(2900, 1500) };
        LargeWindow framed = new() { Width = 2400, Height = 1400 };
        try
        {
            window.FitWithin(area, 2, keepPlace: false);
            window.Show();
            placed.FitWithin(area, 2, keepPlace: true);
            placed.Show();
            framed.FitWithin(area, 2, keepPlace: false);
            framed.Show();
            Ui.Settle();
            foreach ((MainWindow shown, string what) in (IEnumerable<(MainWindow, string)>)[(window, "A new window"), (placed, "A window placed past the screen's edge")])
            {
                PixelRect at = Frame(shown);
                Assert.True(area.Contains(at), $"{what} opened at {at}, {shown.ClientSize} large, past the screen's working area {area}");
                Assert.True(shown.ClientSize.Width >= MainWindow.SmallestWidth && shown.ClientSize.Height >= MainWindow.SmallestHeight,
                    $"{what} opened {shown.ClientSize} large, under the window's smallest");
            }
            foreach ((Window shown, string what) in (IEnumerable<(Window, string)>)[(window, "A new window"), (framed, "A new window in the system's frame")])
            {
                PixelRect centred = Frame(shown);
                Assert.True(area.Contains(centred) && Math.Abs(centred.Center.X - area.Center.X) <= 2 && Math.Abs(centred.Center.Y - area.Center.Y) <= 2,
                    $"{what} opened at {centred}, not centred on the screen's working area {area}");
            }
        }
        finally
        {
            window.Close();
            placed.Close();
            framed.Close();
        }

        static PixelRect Frame(Window shown) => new(shown.Position, PixelSize.FromSize(shown.FrameSize ?? shown.ClientSize, 2));
    }

    /// <summary>Every window the IDE opens is an IdeWindow, fitted by one rule to the working area of its owner's screen as it
    /// shows: a dialog larger than the screen, whether it is sized by hand or by its content, opens no larger than the area
    /// and wholly on it, centred over its owner where it can be, its title bar and its buttons in reach.</summary>
    private static void Every_window_the_IDE_opens_fits_its_owners_screen_and_a_dialog_larger_than_it_opens_wholly_on_it(MainWindow window)
    {
        string[] unfitted = [.. typeof(MainWindow).Assembly.GetTypes()
            .Where(t => typeof(Window).IsAssignableFrom(t) && !typeof(IdeWindow).IsAssignableFrom(t)).Select(t => t.Name)];
        Assert.True(unfitted.Length == 0,
            $"{string.Join(", ", unfitted)} {(unfitted.Length == 1 ? "is a window" : "are windows")} the shared fit never reaches (IdeWindow): on a small screen its title bar or its buttons open out of reach");

        Screen screen = window.Screens.ScreenFromWindow(window) ?? throw new Xunit.Sdk.XunitException("The window stands on no screen");
        PixelRect area = screen.WorkingArea;
        Size room = area.Size.ToSize(screen.Scaling);
        LargeWindow large = new() { Width = room.Width * 2, Height = room.Height * 2, MinWidth = 320, MinHeight = 200 };
        ConfirmDialog tall = new("A long question", string.Join("\n\n", Enumerable.Repeat("A paragraph that goes on long enough to wrap.", 120)), "Go On") { Lasting = false };
        try
        {
            large.Show(window);
            _ = tall.ShowDialog<bool>(window);
            Ui.Settle();
            foreach ((Window shown, string what) in (IEnumerable<(Window, string)>)[(large, "A window asking for twice the screen"), (tall, "A question taller than the screen")])
            {
                PixelRect at = new(shown.Position, PixelSize.FromSize(shown.FrameSize ?? shown.ClientSize, screen.Scaling));
                Assert.True(area.Contains(at), $"{what} opened at {at}, past the screen's working area {area}");
                Assert.True(shown.ClientSize.Width >= shown.MinWidth && shown.ClientSize.Height >= shown.MinHeight, $"{what} opened {shown.ClientSize}, under its least");
            }
            Button answer = tall.GetVisualDescendants().OfType<Button>().First(b => b.IsDefault);
            Rect button = new(answer.TranslatePoint(default, tall)!.Value, answer.Bounds.Size);
            Assert.True(button.Bottom <= tall.ClientSize.Height && button.Height > 0,
                $"The question's {answer.Content} stands at {button}, below its window's {tall.ClientSize.Height:0.#} units: out of reach");
            Assert.Same(answer, tall.InputHitTest(button.Center) is Visual hit ? hit.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault() : null);
        }
        finally
        {
            tall.Close();
            large.Close();
        }
    }

    /// <summary>A window of the IDE's that asks for whatever size it is given.</summary>
    private sealed class LargeWindow : IdeWindow
    {
        public LargeWindow()
        {
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Content = new Border();
        }
    }

    /// <summary>Every window Passenger opens (the main window, a dialog, editors in a window, a tool window in its own)
    /// wears the one icon, AppIcon's, made from the icon file, whose own pictures at the sizes Windows draws a window's icon
    /// (16, 24 and 32 pixels) it takes as they are; and the file reads as one picture large enough for Linux's.</summary>
    private void Every_window_wears_the_icon_files_own_pictures_at_the_sizes_Windows_draws_never_one_scaled_down(MainWindow window)
    {
        int[] sizes = PicturesIn(AppIcon.File);
        Assert.True(new[] { 16, 24, 32 }.All(sizes.Contains),
            $"The windows' icon holds pictures {string.Join(", ", sizes)} pixels wide, not 16, 24 and 32: Windows scales a larger one down to its title bar's 16 and taskbar's 24, blurred and fringed");
        using (Stream file = AssetLoader.Open(AppIcon.File))
        {
            using Avalonia.Media.Imaging.Bitmap picture = new(file);
            Assert.True(picture.PixelSize.Width >= 128,
                $"The icon file reads as a picture {picture.PixelSize} large, smaller than the 128 pixels Linux takes a window's icon at");
        }

        List<Window> opened = [];
        using IDisposable watching = Window.WindowOpenedEvent.AddClassHandler<Window>((shown, _) => opened.Add(shown));
        try
        {
            WearsTheIcon(window);
            Assert.True(window.Perform(AppActions.About), $"About could not run: {window.Status}");
            Ui.WaitFor(() => window.OwnedWindows.OfType<AboutDialog>().Any(w => w.IsVisible), "the About dialog");
            AboutDialog about = window.OwnedWindows.OfType<AboutDialog>().Single(w => w.IsVisible);
            WearsTheIcon(about);
            about.Close();
            window.OpenFile(project.PathOf("Notes.txt"));
            window.OpenFile(project.PathOf("Program.cs"));
            Ui.Settle();
            Assert.True(window.Perform(AppActions.OpenInNewWindow), $"Open Tab in New Window could not run: {window.Status}");
            window.DockHost.Show(ToolWindowIds.Debug);
            window.DockHost.SetMode(window.DockHost[ToolWindowIds.Debug], Passenger.App.Docking.ToolMode.Windowed);
            Ui.Settle();
            Window[] apart = [.. opened.Where(w => w != window && w != about && w.IsVisible)];
            WearsTheIcon(apart.FirstOrDefault(w => w.GetVisualDescendants().OfType<Passenger.App.Editors.EditorGroup>().Any())
                ?? throw new Xunit.Sdk.XunitException("Open Tab in New Window opened no window of editors"));
            WearsTheIcon(apart.FirstOrDefault(w => w.GetVisualDescendants().Contains(window.DebugWindow))
                ?? throw new Xunit.Sdk.XunitException("The Debug window, set to a window of its own, opened none"));
        }
        finally
        {
            window.DockHost.SetMode(window.DockHost[ToolWindowIds.Debug], Passenger.App.Docking.ToolMode.Docked);
            foreach (Window other in opened.Where(w => w != window && w.IsVisible))
            {
                other.Close();
            }
        }

        static void WearsTheIcon(Window shown) =>
            Assert.True(ReferenceEquals(AppIcon.Window, shown.Icon),
                $"The {shown.GetType().Name} \"{shown.Title}\" wears {(shown.Icon is null ? "no icon" : "an icon of its own")}, not the icon file's every window wears: Windows draws a picture scaled down in its title bar and taskbar");
    }

    /// <summary>The widths of the pictures an icon file holds, read from its directory: an entry of 16 bytes each, its first
    /// byte its width, 256 written as 0.</summary>
    private static int[] PicturesIn(Uri iconFile)
    {
        using Stream file = AssetLoader.Open(iconFile);
        using MemoryStream read = new();
        file.CopyTo(read);
        byte[] bytes = read.ToArray();
        Assert.True(bytes.Length >= 6 && BinaryPrimitives.ReadUInt16LittleEndian(bytes) == 0 && BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2)) == 1,
            $"{iconFile} is not an icon file, so Windows takes it as one picture and scales it");
        return [.. Enumerable.Range(0, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4))).Select(i => bytes[6 + 16 * i] is 0 ? 256 : (int)bytes[6 + 16 * i])];
    }

    /// <summary>Every corner Passenger rounds is one of the look's radii (Shell.axaml's kindBadge, tag and box on them), so
    /// either look's reach it.</summary>
    private static void Every_rounded_corner_is_one_of_the_looks_radii(MainWindow window)
    {
        Assert.True(window.Perform(AppActions.ShowGit), "Git did not show");
        Ui.WaitFor(
            () => window.GitLog.GetVisualDescendants()
                .OfType<Border>()
                .Any(b => b.IsEffectivelyVisible && b.Classes.Contains(StyleClasses.Tag) && Tags.WordsOf(b).Text == "+2"),
            "the Git log's badge for the other branch and the v1.0 tag");
        Radii(window, "the window with the Git log");
        SettingsDialog settings = window.ShowSettings();
        try
        {
            settings.Page = SettingsDialog.KeymapPage;
            Ui.Settle();
            Radii(settings, "Settings' Keymap page");
            settings.Page = SettingsDialog.AgentsPage;
            Ui.Settle();
            Radii(settings, "Settings' Agents page");
        }
        finally
        {
            settings.Close();
            Ui.Settle();
        }
    }

    /// <summary>Every control's own corners, and its template's parts', are one of the look's radii too: a style giving a
    /// button or a toggle a radius of its own (a tab's × and pin once had 3) is drawn by its template, which the rule over
    /// the window's Borders passes by. Held over a pinned editor tab, the Git log, the Unit Tests window's filters and NuGet's
    /// search, under each look.</summary>
    private void Every_controls_corner_in_its_template_is_one_of_the_looks_radii(MainWindow window)
    {
        window.OpenFile(project.PathOf("Notes.txt"));
        Assert.True(window.Perform(AppActions.PinTab), "Pin Tab did not run");
        Ui.Settle();
        foreach (string shown in (string[])[AppActions.ShowGit, AppActions.ShowTests, AppActions.ShowNuGet])
        {
            Assert.True(window.Perform(shown), $"{shown} did not show");
            Ui.Settle();
            Radii(window, $"the window with {shown}", templates: true);
        }
    }

    /// <summary>Holds every Border Passenger made in a window (not a control template's) to the look's radii; with
    /// <paramref name="templates"/>, every control's own corners and its template's Borders and presenters instead.</summary>
    private static void Radii(Window window, string what, bool templates = false)
    {
        HashSet<double> radii = [0];
        foreach (string key in (string[])["ControlRadius", "ToolRadius", "PopupRadius", "CardRadius", "BadgeRadius", "ChipRadius", "TabRadius"])
        {
            if (window.TryFindResource($"Passenger.{key}", window.ActualThemeVariant, out object? found) && found is CornerRadius corners)
            {
                radii.UnionWith([corners.TopLeft, corners.TopRight, corners.BottomRight, corners.BottomLeft]);
            }
        }
        if (templates)
        {
            // The scrollbar's thumb is the look's own shape, rounder than its width allows a control's radius.
            if (window.TryFindResource(TokenKeys.ScrollThumbRadius, window.ActualThemeVariant, out object? thumb) && thumb is CornerRadius thumbs)
            {
                radii.Add(thumbs.TopLeft);
            }
            foreach (Visual drawn in window.GetVisualDescendants().Where(v => v.IsEffectivelyVisible))
            {
                (CornerRadius r, string kind) = drawn switch
                {
                    TemplatedControl control => (control.CornerRadius, control.GetType().Name),
                    Border { TemplatedParent: Control parent } part => (part.CornerRadius, $"{parent.GetType().Name}'s {part.Name ?? "Border"}"),
                    ContentPresenter { TemplatedParent: Control parent } part => (part.CornerRadius, $"{parent.GetType().Name}'s {part.Name ?? "presenter"}"),
                    _ => (default, string.Empty),
                };
                if (drawn is Control shown && !((double[])[r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft]).All(radii.Contains))
                {
                    Assert.Fail($"In {what}, a {string.Join(".", [kind, .. shown.Classes.Where(c => !c.StartsWith(':'))])} named '{AutomationProperties.GetName(shown)}' "
                        + $"has corners of {r}, none of the look's radii ({string.Join(", ", radii.Order())})");
                }
            }
            return;
        }
        foreach (Border border in window.GetVisualDescendants().OfType<Border>().Where(b => b.IsEffectivelyVisible && b.TemplatedParent is null))
        {
            CornerRadius r = border.CornerRadius;
            Assert.True(((double[])[r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft]).All(radii.Contains),
                $"In {what}, a {string.Join(".", ["Border", .. border.Classes.Where(c => !c.StartsWith(':'))])} round '{(border.Child as TextBlock)?.Text ?? border.Child?.GetType().Name}' "
                + $"has corners of {r}, none of the look's radii ({string.Join(", ", radii.Order())})");
        }
    }

    /// <summary>The Debug window's toolbar down its left keeps every button inside the window; a window too short for them
    /// all puts the rest behind More, which lists them.</summary>
    private static void The_debug_windows_toolbar_fits_inside_it_and_puts_what_has_no_room_behind_More(MainWindow window)
    {
        Assert.True(window.Perform(AppActions.ShowDebug), "Debug did not show");
        Ui.Settle();
        Passenger.App.ToolWindows.DebugView debug = window.DockHost.GetVisualDescendants().OfType<Passenger.App.ToolWindows.DebugView>().First(v => v.IsEffectivelyVisible);
        // The window's own side bar, not its console's.
        Passenger.App.ToolWindows.ToolColumn tools = debug.GetVisualDescendants().OfType<Passenger.App.ToolWindows.ToolColumn>().Single(c => c.Parent?.Parent == debug);
        // A button with no room is put above the column, which clips it away.
        static bool Drawn(Control button) => button.IsVisible && button.Bounds.Bottom > 0;
        void Fits()
        {
            Rect room = Placed(window, debug);
            foreach (Button button in tools.Children.OfType<Button>().Where(Drawn))
            {
                Rect at = Placed(window, button);
                Assert.True(at.Bottom <= room.Bottom + 0.5, $"The Debug window's {ToolTip.GetTip(button)} reaches {at.Bottom:0.#}, past the window's foot at {room.Bottom:0.#}");
            }
        }
        Fits();
        Assert.Equal(tools.Overflowing.Count > 0, Drawn(tools.More));

        // The bottom tool windows dragged short, as a small screen leaves them.
        window.DockHost.Apply(window.DockHost.Capture() with { BottomHeight = 150 });
        Ui.Settle();
        Fits();
        Assert.NotEmpty(tools.Overflowing);
        Assert.True(Drawn(tools.More), "The Debug window's toolbar has buttons with no room and no More to reach them");
        // Each by its name, the keys its action's tip names (a greyed one's says why after them) in the menu's column of keys.
        (string Name, bool Keyed)[] cut = [.. tools.Overflowing.Select(b => (AutomationProperties.GetName(b)!, (ActionTips.Of(b) ?? ToolTip.GetTip(b) as string) is string tip && tip.EndsWith(')')))];
        Ui.Click(tools.More);
        ContextMenu menu = window.GetVisualDescendants().OfType<ContextMenu>().FirstOrDefault(m => m.IsOpen)
            ?? throw new Xunit.Sdk.XunitException("More opened no menu of the buttons it holds");
        Assert.Equal(cut, menu.Items.OfType<MenuItem>().Select(i => ((string)i.Header!, i.InputGesture is not null)));
        menu.Close();
    }

    /// <summary>A press leaves the keys in the code on every button of the window, a stripe's, a tab pressed as one, a link and
    /// an edge between panels among them, each tool window's own too, so a Space typed for the code or a program never
    /// presses it again (#3583, #3573, #3555); Tab reaches each all the same. A check box and a radio button are fields, which
    /// take the keys (<see cref="PressedKeys"/>).</summary>
    private void A_press_on_any_button_or_edge_of_the_window_leaves_the_keys_where_they_are_and_Tab_still_reaches_it(MainWindow window)
    {
        window.OpenFile(project.PathOf("Program.cs"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        HashSet<Control> seen = [];
        SortedDictionary<string, int> kinds = new(StringComparer.Ordinal);
        List<string> faults = [];
        foreach (Passenger.App.Docking.ToolWindow tool in window.DockHost.Windows.Where(w => w.Unserved is null).ToList())
        {
            window.DockHost.Show(tool.Id);
            Ui.Settle();
            foreach (Control control in window.GetVisualDescendants().OfType<Control>().Where(c => c.Focusable && c.IsEffectivelyVisible && c.IsEffectivelyEnabled).ToList().Where(seen.Add))
            {
                if (control is CheckBox or RadioButton || !(control is Button or GridSplitter
                    || ControlAutomationPeer.CreatePeerForElement(control).GetAutomationControlType() is AutomationControlType.Button or AutomationControlType.Hyperlink or AutomationControlType.SplitButton))
                {
                    continue;
                }
                kinds[control.GetType().Name] = kinds.GetValueOrDefault(control.GetType().Name) + 1;
                string what = $"{control.GetType().Name} {control.Name ?? AutomationProperties.GetName(control)} ({tool.Title} shown)";
                // The code has them, or, behind a tool window shown among the editors, whatever had them last.
                editor.Focus();
                IInputElement? held = window.FocusManager?.GetFocusedElement();
                control.Focus(NavigationMethod.Pointer);
                if (window.FocusManager?.GetFocusedElement() != held)
                {
                    faults.Add($"{what} takes the keys as it is pressed");
                }
                if (!control.Focus(NavigationMethod.Tab))
                {
                    faults.Add($"{what} takes no keys by Tab");
                }
            }
        }
        editor.Focus();
        Assert.True(faults.Count == 0, string.Join("\n", faults));
        Assert.True(kinds.Values.Sum() >= 40 && kinds.ContainsKey(nameof(HairlineSplitter)) && kinds.ContainsKey(nameof(ToggleButton)) && kinds.ContainsKey(nameof(Button)),
            $"Only {string.Join(", ", kinds.Select(k => $"{k.Value} {k.Key}"))} were found to press in the window");
    }

    /// <summary>Every tool window's toolbar buttons are made one way (ToolButtons): each icon of the one size every icon has,
    /// and none taking the keys from the list or editor it acts on; only a glyph's (ToolButtons.Glyph: the frame's own Options
    /// and Hide in a header, a row's ×) is smaller, and one inside a field (a list's Sort and Filter) a row icon's.</summary>
    private void Every_tool_windows_toolbar_buttons_have_the_one_icon_size_and_never_take_the_keys(MainWindow window)
    {
        window.OpenFile(project.PathOf("Program.cs"));
        Ui.Settle();
        int seen = 0;
        foreach (Passenger.App.Docking.ToolWindow tool in window.DockHost.Windows.ToList())
        {
            window.DockHost.Show(tool.Id);
            Ui.Settle();
            foreach (Button button in ToolWindowParts(window).OfType<Button>().Where(b => b.Classes.Contains(StyleClasses.Tool) && b.Bounds.Width > 0))
            {
                if (button.GetVisualDescendants().OfType<PathIcon>().FirstOrDefault() is not { } icon)
                {
                    continue;
                }
                seen++;
                double size = icon.Classes.Contains(StyleClasses.Small) ? RowIcon.GlyphSize : button.Classes.Contains(StyleClasses.InField) ? RowIcon.Size : 16;
                string what = $"{tool.Title}'s {ToolTip.GetTip(button)}";
                Assert.False(button.Focusable, $"{what} takes the keys when clicked, where a toolbar's button leaves them with what it acts on");
                Assert.True(icon.Bounds.Width == size && icon.Bounds.Height == size,
                    $"{what} has an icon {icon.Bounds.Width:0.#} by {icon.Bounds.Height:0.#}, where every toolbar icon is {size}");
            }
        }
        Assert.True(seen >= 20, $"Only {seen} toolbar buttons were found in the tool windows");
    }

    /// <summary>Holds every button, field, list row, refresh/expand/collapse/new-session action and Settings page across one
    /// pass over the tool windows and one Settings dialog.</summary>
    private void Buttons_fields_rows_actions_and_Settings(MainWindow window)
    {
        double height = (double)window.FindResource(TokenKeys.ControlHeight)!;
        string[] kinds = ["Refresh", "Expand All", "Collapse All", "New Terminal Session"];
        double[] mosts = [OptionRow.EditorWidth, OptionRow.NumberWidth];
        double dropDown = (double)window.FindResource(TokenKeys.DropDownWidth)!;
        window.OpenFile(project.PathOf("Program.cs"));
        Ui.Settle();
        window.Perform(AppActions.Find);
        Ui.Settle();

        List<string> unheard = [];
        HashSet<Control> seenParts = [];
        HashSet<Button> seenButtons = [];
        List<string> fieldFaults = [];
        HashSet<TextBox> seenFields = [];
        List<string> rowFaults = [];
        HashSet<Control> seenRows = [];
        List<string> bareActions = [];
        HashSet<string> seenKinds = [];

        void CheckFields(string where, Visual within)
        {
            foreach (TextBox box in within.GetVisualDescendants().OfType<TextBox>().Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 0 && b.TemplatedParent is null).Where(seenFields.Add))
            {
                string shown = $"{where}'s {box.GetType().Name} {box.Name} \"{box.PlaceholderText}\" in {box.GetVisualParent()?.GetType().Name}";
                if (!box.AcceptsReturn && box is not ValueField && !box.Classes.Contains(StyleClasses.Cell) && Math.Abs(box.Bounds.Height - height) > 0.5)
                {
                    fieldFaults.Add($"{shown}: {box.Bounds.Height:0.#} tall");
                }
            }
        }

        void CheckRows(string where, Visual within)
        {
            foreach (ListBoxItem item in within.GetVisualDescendants().OfType<ListBoxItem>().Where(i => i.IsEffectivelyVisible && i.Bounds.Width > 0))
            {
                if (item.Presenter?.Child is Control row && ReusedRows.Holds(row) && seenRows.Add(row) && HeardFault(row) is { } fault)
                {
                    rowFaults.Add($"{where}: {fault}");
                }
            }
        }

        Flow.Step("Nothing to press choose or type in goes unnamed in the window or a tool window and every tool window action runs through the registry", () =>
        {
            foreach (Passenger.App.Docking.ToolWindow tool in window.DockHost.Windows.ToList())
            {
                window.DockHost.Show(tool.Id);
                Ui.Settle();
                seenButtons.UnionWith(window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 0));
                unheard.AddRange(HeardFaults.Of(window, $"The window with {tool.Title} shown", seenParts));
                foreach (Button button in ToolWindowParts(window).OfType<Button>().Where(b => b.Classes.Contains(StyleClasses.Tool)))
                {
                    if (ToolTip.GetTip(button) is not string tip || kinds.FirstOrDefault(k => tip.StartsWith(k, StringComparison.Ordinal)) is not { } kind)
                    {
                        continue;
                    }
                    seenKinds.Add(kind);
                    if (button.Name is not { } name || window.Actions[name] is null || Passenger.App.ActionButtons.GetAction(button) != name)
                    {
                        bareActions.Add($"{tool.Title}'s {tip}");
                    }
                }
                CheckFields(tool.Title.English, window);
                CheckRows(tool.Title.English, window);
            }
            Assert.True(seenButtons.Count >= 40, $"Only {seenButtons.Count} buttons were found in the window and its tool windows");
            Assert.True(unheard.Count == 0, $"{unheard.Count} controls are heard without a name that says what they are: give each its words (ToolButtons.Tip, FormRows, "
                + $"SearchBox, ShownWords.SetName):\n{string.Join("\n", unheard)}");
            Assert.True(bareActions.Count == 0, $"These buttons run no action, so Find Action, the keymap and agents cannot reach them: {string.Join(", ", bareActions)}");
            Assert.True(seenKinds.Count == kinds.Length, $"Only {string.Join(", ", seenKinds)} were found among the tool windows' buttons");
        });

        SettingsDialog settings = window.ShowSettings();
        try
        {
            Ui.Settle();
            Flow.Step("Every message that sends a person to Settings names a page the dialog lists", () =>
                Every_message_that_sends_a_person_to_Settings_names_a_page_the_dialog_lists(settings.Pages));
            Flow.Step("Every field, list row and row width in Settings holds its rules", () =>
            {
                List<string> held = [];
                int rows = 0;
                foreach (string page in settings.Pages.ToList())
                {
                    settings.Page = page;
                    Ui.Settle();
                    CheckFields($"Settings | {page}", settings);
                    unheard.AddRange(HeardFaults.Of(settings, $"Settings | {page}", seenParts));
                    CheckRows($"Settings | {page}", settings);
                    foreach (OptionRow row in settings.GetVisualDescendants().OfType<OptionRow>())
                    {
                        rows++;
                        IEnumerable<Control> parts = row.Editor.GetSelfAndLogicalDescendants().OfType<Control>()
                            .Where(c => !c.GetSelfAndLogicalAncestors().OfType<ThemeExplorer>().Any());
                        foreach (Control part in row.Note is null ? parts : parts.Append(row.Note))
                        {
                            string what = $"{page}, {row.Label.Text}: a {part.GetType().Name}";
                            // A field held to a width by a style (as every form's drop-down was) stands past a page narrower than it.
                            if (double.IsFinite(part.Width) && (part is ComboBox or TextBox or NumericUpDown
                                || Avalonia.Diagnostics.AvaloniaObjectExtensions.GetDiagnostic(part, Layoutable.WidthProperty).Priority == Avalonia.Data.BindingPriority.LocalValue))
                            {
                                held.Add($"{what} given a Width of {part.Width:0}");
                            }
                            if (double.IsFinite(part.MaxWidth) && !mosts.Contains(part.MaxWidth) && !(part is FormDropDown && part.MaxWidth == dropDown))
                            {
                                held.Add($"{what} given a MaxWidth of {part.MaxWidth:0}");
                            }
                            if (part is NarrowingField { Most: double most } && double.IsFinite(most) && !mosts.Contains(most) && most != dropDown)
                            {
                                held.Add($"{what} whose field is given a most of {most:0}");
                            }
                        }
                    }
                }
                Assert.True(seenFields.Count >= 20, $"Only {seenFields.Count} fields were found in the window, its tool windows and Settings");
                Assert.True(unheard.Count == 0, $"{unheard.Count} controls of Settings are heard without a name that says what they are: give each its label "
                    + $"(FormRows, AutomationProperties.LabeledBy, SearchBox):\n{string.Join("\n", unheard)}");
                Assert.True(fieldFaults.Count == 0, $"{fieldFaults.Count} fields stand at a height of their own: leave each the base TextBox's:\n{string.Join("\n", fieldFaults)}");
                Assert.True(seenRows.Count >= 40, $"Only {seenRows.Count} list rows were found in the window, its tool windows and Settings");
                Assert.True(rowFaults.Count == 0, $"{rowFaults.Count} list rows are heard by words they don't show: name a row by what it shows (ReusedRows.Names), never a label it hides:\n{string.Join("\n", rowFaults)}");
                Assert.True(rows >= 100, $"Only {rows} rows of Settings were found: the search no longer reads them");
                Assert.True(held.Count == 0, $"These parts of Settings' rows hold widths of their own, so they stand at widths their neighbours don't and "
                    + $"never narrow with the page: give each a MaxWidth of OptionRow.EditorWidth (a number box OptionRow.NumberWidth), or a field "
                    + $"and its button a NarrowingField:\n{string.Join("\n", held.Distinct().Take(60))}");
            });
            Flow.Step("Every control Tab reaches in Settings shows the ring or the accent edge while it has the keys", () =>
                Every_control_Tab_reaches_shows_the_ring_or_the_accent_edge_while_it_has_the_keys(window, settings));
            Flow.Step("Every page of Settings scrolled to its end keeps the same room above the footer", () =>
                Every_settings_page_ends_the_same_room_above_the_footer(settings));
            Flow.Step("Every row's label of Settings stands level with its editor's first line", () => Every_settings_label_stands_level_with_its_editors_first_line(settings));
        }
        finally
        {
            settings.Close();
            Ui.Settle();
        }
    }

    /// <summary>Every row's label beside its editor stands its first line level with the editor's, whatever the editor is:
    /// the first words it draws (a field's, a box's of several lines, a table's titles, a column's first choice), or its
    /// middle where it draws none (a lone check box).</summary>
    private static void Every_settings_label_stands_level_with_its_editors_first_line(SettingsDialog settings)
    {
        int beside = 0;
        List<string> off = [];
        foreach (string page in settings.Pages.ToList())
        {
            settings.Page = page;
            Ui.Settle();
            foreach (OptionRow row in settings.GetVisualDescendants().OfType<OptionRow>().Where(r => r is { IsStacked: false, Editor.IsVisible: true }))
            {
                beside++;
                double label = Lines(row.Label, row).First();
                double editor = row.Editor.GetSelfAndVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Height > 0).SelectMany(c => Lines(c, row))
                    .DefaultIfEmpty(Ui.Centre(row.Editor, row).Y).Min();
                if (Math.Abs(label - editor) > 1)
                {
                    off.Add($"{page}, {row.Label.Text}: its label's first line at {label:0.#}, the first of its {row.Editor.GetType().Name} at {editor:0.#}");
                }
            }
        }
        Assert.True(beside >= 100, $"Only {beside} rows of Settings stand beside their editors: the search no longer reads them");
        Assert.True(off.Count == 0, $"These rows of Settings stand their label off their editor's first line, which OptionRow.FirstLine finds for every "
            + $"row: teach it the editor's shape:\n{string.Join("\n", off)}");

        // The middle of the first line a control draws of words of its own, none for one that draws no words.
        static IEnumerable<double> Lines(Control control, OptionRow row) => control switch
        {
            TextBlock { TextLayout.TextLines: [{ Length: > 0 } line, ..] } words => [words.TranslatePoint(new Point(0, words.Padding.Top + line.Height / 2), row)!.Value.Y],
            TextPresenter { TextLayout.TextLines: [{ } line, ..] } typed => [typed.TranslatePoint(new Point(0, line.Height / 2), row)!.Value.Y],
            _ => [],
        };
    }

    /// <summary>A reused row is heard by the words it shows, as the shared rows ask: never a line it hides for its item, one it
    /// leaves empty, a kind's letter on a badge or a count docked at its end, but its marked name after a line's number;
    /// and the rule above finds a row labelled by words it hides.</summary>
    private static void A_reused_row_is_heard_by_the_words_it_shows_never_a_line_it_hides_or_leaves_empty_or_a_badges_letter(MainWindow window)
    {
        (string Kind, string Heard)[] rows = [("hidden", "Util.cs"), ("empty", "Util.cs"), ("badge", "Customer"), ("count", "Boom"), ("number", "var x = 1;")];
        ListBox list = new() { Classes = { StyleClasses.Tree }, ItemsSource = rows.Select(r => r.Kind).ToArray() };
        ReusedRows.Use(list, () =>
        {
            TextBlock folder = new() { Text = "Lib/Deep" };
            Border badge = Tags.Kind(out TextBlock letter);
            letter.Text = "C";
            TextBlock number = new() { Text = "12" };
            TextBlock file = new();
            TextBlock name = ReusedRows.Names(new TextBlock());
            TextBlock count = new() { Text = "3 times", [DockPanel.DockProperty] = Avalonia.Controls.Dock.Right };
            DockPanel line = new() { Children = { count, badge, number, file, name } };
            foreach (Control part in (Control[])[badge, number, file])
            {
                DockPanel.SetDock(part, Avalonia.Controls.Dock.Left);
            }
            Panel row = new() { Height = ListRow.Height, Children = { folder, line } };
            return row.Showing<string>(kind =>
            {
                // The folder's line first, hidden for a file but for one whose line shows and says nothing.
                folder.IsVisible = kind == "empty";
                folder.Text = kind == "empty" ? " " : "Lib/Deep";
                badge.IsVisible = kind == "badge";
                count.IsVisible = kind == "count";
                number.IsVisible = name.IsVisible = kind == "number";
                file.Text = kind switch { "badge" => "Customer", "count" => "Boom", "number" => null, _ => "Util.cs" };
                name.Text = "var x = 1;";
            });
        });
        window.Popups.Show(new Border { Width = PopupFrame.Medium, Child = list });
        Ui.Settle();
        foreach ((string kind, string heard) in rows)
        {
            Control row = ((ListBoxItem)list.ContainerFromItem(kind)!).Presenter!.Child!;
            string said = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(row).GetName();
            Assert.True(said == heard && HeardFault(row) is null, $"The row of a {kind} line is heard as \"{said}\", where it shows {heard}");
        }
        Control labelled = ((ListBoxItem)list.ContainerFromItem("hidden")!).Presenter!.Child!;
        TextBlock hidden = labelled.GetLogicalDescendants().OfType<TextBlock>().First(t => t.Text == "Lib/Deep");
        AutomationProperties.SetLabeledBy(labelled, hidden);
        Assert.True(HeardFault(labelled) is not null, "A row labelled by a line it hides passes the rule of rows heard by what they show");
        window.Popups.Close();
    }

    /// <summary>Why a reused row is heard by words it doesn't show, or null where it is heard by what it shows: by its own name
    /// given whole, a label of its own it shows, or the words ReusedRows names it by.</summary>
    internal static string? HeardFault(Control row)
    {
        if (row is TextBlock || AutomationProperties.GetName(row) is { Length: > 0 })
        {
            return null;
        }
        string heard = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(row).GetName();
        if (AutomationProperties.GetLabeledBy(row) is { } label && label != row.GetVisualParent())
        {
            return ReusedRows.ShownIn(label, row) ? null : $"a row is heard as \"{heard}\" by its {label.GetType().Name}, which it hides";
        }
        string[] shown = [.. row.GetLogicalDescendants().OfType<TextBlock>().Where(t => ReusedRows.ShownIn(t, row))
            .Select(t => t.Inlines is { Count: > 0 } runs ? runs.Text : t.Text).OfType<string>().Where(w => !string.IsNullOrWhiteSpace(w))];
        return shown.Contains(heard) || (heard.Length == 0 && shown.Length == 0) ? null
            : $"a row is heard as \"{heard}\", where it shows {(shown.Length == 0 ? "no words" : string.Join(", ", shown.Select(w => $"\"{w}\"")))}";
    }

    /// <summary>In the pseudo-locale every word Passenger says is accented, longer and bracketed, so English left in the window
    /// shows as plain letters outside brackets: every tool window, every page of Settings and the dialogs a person opens from
    /// the menus are opened in turn on the project, and what each shows is read for English (<see cref="PseudoEnglish"/>),
    /// the project's own names, its Git history's, paths, code and the products' names apart.</summary>
    [AvaloniaFact]
    public void In_the_pseudo_locale_no_English_shows_in_a_tool_window_a_page_of_Settings_or_a_dialog()
    {
        // A run folder whose number once read as English (#2507): names standing inside its words cut it into none.
        PseudoEnglish run = new();
        foreach (string name in (string[])["ui-rules-f7edde24", "Program.cs", "index", "85", "81"])
        {
            run.Name(name);
        }
        const string Held = "/private/tmp/prun-85364/passenger-run-85581.noindex/ui-rules-f7edde24/Program.cs";
        string read = run.English(Held);
        Assert.True(read.Length == 0, $"A tip naming {Held} read as the English \"{read}\": a name inside a longer word or number was taken out of it");
        // A commit's hash, its letters as random as its digits, is a name wherever it shows (New Tag's commit).
        run.Name("First");
        Assert.True(run.English("778759ef First").Length == 0, $"A commit's hash read as the English \"{run.English("778759ef First")}\"");
        // No container engine, so the Containers window lists no machine's containers, which are their own names.
        MainWindow window = Ui.OpenFolder(project.Folder, width: 1400, height: 880, languageServer: false, autosaves: false,
            engine: new Passenger.App.Containers.ContainerEngine(cli: Path.Combine(project.Folder, "no-docker")));
        Ui.ServeEveryWindow(window);
        SettingsDialog? settings = null;
        string lists = TestFolders.Create("pseudo-lists-");
        Passenger.Core.UiLanguage.Put(Passenger.Core.UiLanguage.Of(Passenger.Core.UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        try
        {
            window.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
            window.OpenFile(project.PathOf("Program.cs"));
            Ui.Settle();
            PseudoEnglish english = new();
            // Git's own files under .git are no names the window shows.
            string git = Path.Combine(project.Folder, ".git");
            foreach (string name in Directory.EnumerateFileSystemEntries(project.Folder, "*", SearchOption.AllDirectories).Where(p => !Passenger.Core.PathNames.Within(p, git)).Append(project.Folder)
                .SelectMany(p => (string?[])[Path.GetFileName(p), Path.GetFileNameWithoutExtension(p)]).OfType<string>()
                .Concat(TestGit.Run(project.Folder, "log", "--all", "--format=%s%n%an%n%D").Split('\n').SelectMany(line => line.Split(", ").Append(line)))
                .Concat(TestGit.Run(project.Folder, "for-each-ref", "--format=%(refname:short)").Split('\n'))
                .Concat(SettingsDialog.KeymapChoices.Select(Passenger.Editor.DefaultKeymaps.NameOf))
                .Concat(Passenger.App.Database.DatabaseKinds.Offered)
                .Concat(Avalonia.Media.FontManager.Current.SystemFonts.Select(f => f.Name))
                .Concat(ShownAsWritten))
            {
                english.Name(name);
            }
            List<(string Words, Avalonia.Automation.AutomationLiveSetting Live)> heard = AccessibilityTests.Listen(window);
            foreach (Passenger.App.Docking.ToolWindow tool in window.DockHost.Windows.ToList())
            {
                window.DockHost.Show(tool.Id);
                Ui.Settle();
                english.Read(tool.Title.English, window);
            }
            settings = window.ShowSettings();
            Ui.Settle();
            foreach (string page in settings.Pages.ToList())
            {
                settings.Page = page;
                Ui.Settle();
                // A live template's row is heard by its abbreviation too, a keyword as often as not.
                english.Read($"Settings | {page}", settings, page == SettingsDialog.LiveTemplatesPage ? Passenger.App.CSharp.LiveTemplates.BuiltIn.Select(t => t.Abbreviation) : []);
            }
            settings.Close();
            settings = null;
            Ui.Settle();
            int dialogs = 0;
            foreach (string action in PseudoDialogs)
            {
                HashSet<Window> before = [.. window.OwnedWindows];
                Assert.True(window.Perform(action), $"{action} did not run: {Ui.Said(window)}");
                Ui.Settle();
                foreach (Window dialog in window.OwnedWindows.Where(w => !before.Contains(w)).ToList())
                {
                    dialogs++;
                    if (dialog is Passenger.App.Templates.NewItemDialog newItem)
                    {
                        // Passenger's own templates are named in its words, dotnet new's as their packages name them.
                        foreach (Passenger.App.Templates.ProjectTemplate own in newItem.Listed.Where(t => t.Own is not null))
                        {
                            english.Read($"{action}'s {own.Name}", newItem.Row(own.ShortName) ?? throw new Xunit.Sdk.XunitException($"New Item lists no row of its own {own.Name}"));
                        }
                        foreach (string heading in Passenger.App.Templates.ItemKinds.HeadingsAsWritten)
                        {
                            english.Name(heading);
                        }
                        // A row names dotnet new's template as its heading leaves it, its forms by their brackets.
                        foreach (Passenger.App.Templates.ProjectTemplate theirs in newItem.Listed.Where(t => t.Own is null))
                        {
                            english.Name(theirs.Name);
                            english.Name(theirs.Family);
                            english.Name(theirs.TypeName);
                            foreach (string shortName in theirs.ShortNames)
                            {
                                english.Name(shortName);
                            }
                        }
                    }
                    english.Read(action, dialog);
                    dialog.Close();
                    Ui.Settle();
                }
            }
            ReadCompletionLists(window, lists, english);
            english.Hear(heard.Select(h => h.Words));
            A_merged_logs_words_give_way_before_its_sources_toggles();
            Assert.True(dialogs == PseudoDialogs.Length, $"Only {dialogs} of the {PseudoDialogs.Length} dialogs opened");
            Assert.True(english.Found.Count == 0, $"{english.Found.Count} places show English in the pseudo-locale, where every word of Passenger's "
                + $"reads accented and bracketed: say each through a resource's Words, or a name the code shows as written as Words.Verbatim:\n{string.Join("\n", english.Found)}");
        }
        finally
        {
            settings?.Close();
            Passenger.Core.UiLanguage.Put(LanguageSetting.InForce(null));
            Ui.Settle();
            window.Close();
            TestFolders.Delete(lists);
        }
    }

    /// <summary>Reads for English what each completion list of Passenger's own items says beside every name, shown or
    /// scrolled away, and its card: one list a language that needs no server, each file with where its list is asked for (<c>|</c>).</summary>
    private static void ReadCompletionLists(MainWindow window, string folder, PseudoEnglish english)
    {
        // The types and the program a detail names as code writes them.
        PseudoEnglish listed = new();
        foreach (string code in (string[])["git", "bool", "int", "float", "void", "func", "String", "StringName", "Array", "Dictionary", "Signal", "Error"])
        {
            listed.Name(code);
        }
        TestFolders.Write(folder, "project.godot", "config_version=5\n");
        foreach ((string name, string text) in ((string, string)[])
        [
            (".editorconfig", "root = true\n\n[*.md]\n|\n"), (".gitattributes", "[attr]drawn -text\n*.png |\n"), ("water.gdshader", "shader_type |;\n"),
            ("plant.gdshader", "shader_type spatial;\nuniform float height = 1.0;\nvoid fragment() {\n    |\n}\n"), ("bench.gd", "extends Node\n\n|\n"), ("rack.gd", "extends Node\n\n@|\n"),
            ("tray.gd", "extends Node\n\nvar held: |\n"), ("shelf.gd", "extends RefCounted\n\nfunc fill() -> void:\n\t|\n"),
            ("Shed.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>|</OutputType>\n  </PropertyGroup>\n</Project>\n"),
        ])
        {
            string path = TestFolders.Write(folder, name, text.Replace("|", string.Empty, StringComparison.Ordinal));
            window.OpenFile(path);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.GoTo(editor.Document.Snapshot.GetPosition(text.IndexOf('|', StringComparison.Ordinal)));
            Assert.True(window.Perform(AppActions.Complete), $"Complete did not run in {name}: {Ui.Said(window)}");
            Ui.Landed(() => window.Assist.CompletionDetails.Count > 0, $"{name}'s completion list");
            foreach ((string label, string detail) in window.Assist.CompletionDetails)
            {
                if (listed.English(detail) is { Length: > 0 } said)
                {
                    english.Found.Add($"{name}'s completion list: \"{detail}\" beside {label} ({said})");
                }
            }
            Ui.Press(window, "ESCAPE");
        }
    }

    /// <summary>Over a narrow log of several sources (an AppHost's resources, a Compose project's services) its words end in
    /// an ellipsis before any source's toggle gives a letter, and toggles with no room in one row take another.</summary>
    private static void A_merged_logs_words_give_way_before_its_sources_toggles()
    {
        TextBlock note = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, [ShownWords.TextProperty] = Passenger.App.Aspire.AspireWords.LiveBounded };
        Passenger.App.ToolWindows.MergedLog log = new("pseudoLogFind", note);
        Window shown = new() { Width = 310, Height = 300, Content = log };
        shown.Show();
        try
        {
            foreach (string[] sources in (string[][])[["api", "sensors"], ["api", "sensors", "messaging", "frontend", "warehouse", "scheduler"]])
            {
                log.Offer([.. sources.Select(source => (source, source))], forget: true);
                Ui.Settle();
                string[] cut = [.. log.Toggles.Where(t => t.GetVisualDescendants().OfType<TextBlock>().Any(w => w.Bounds.Width < 1 || w.TextLayout.TextLines.Any(line => line.HasCollapsed))
                    || Placed(shown, t).Right > shown.Width || Placed(shown, t).Width < 1).Select(t => $"{t.Content} at {Placed(shown, t)}")];
                Assert.True(cut.Length == 0 && log.Toggles.Count == sources.Length, $"Over a log {shown.Width} wide of {sources.Length} sources, their toggles are cut "
                    + $"({string.Join("; ", cut)}), where its words ({note.Text}, given {note.Bounds.Width:0.#}) give way first and a row takes those with no room");
            }
        }
        finally
        {
            shown.Close();
        }
    }

    /// <summary>The dialogs the pseudo-locale's run opens, by the actions a person opens them with.</summary>
    private static readonly string[] PseudoDialogs =
    [
        AppActions.About, AppActions.EditConfigurations, AppActions.DatabaseAdd, AppActions.CloneRepository, AppActions.NewTag,
        AppActions.NewWorktree, AppActions.ManageRemotes, AppActions.CommitSigning, AppActions.NewItem,
    ];

    /// <summary>Names a window shows as their makers write them, no words of Passenger's: products, the agents' names and
    /// setups as their entries write them (<see cref="Passenger.App.Agents.AgentSurface.All"/>), the carried fonts,
    /// configurations, encodings and a licence's name and notice, which stay as written in every language.</summary>
    private static readonly string[] ShownAsWritten =
    [
        "Passenger", "Compose", "Inter", "JetBrains Mono", "Debug", "Release", "Any CPU", "MIT License", "Copyright", "English",
        .. Passenger.App.Agents.AgentSurface.All.SelectMany(agent => agent.Setups.Select(shown => shown.Title).Prepend(agent.Name))
            .Where(name => name.IsVerbatim).Select(name => name.English).Distinct(StringComparer.Ordinal),
    ];

    /// <summary>Every button that runs one of the window's actions (a link, in its words) names in its tip the keys the keymap in
    /// force gives that action, under every keymap Settings offers, and every tool window's Hide its own or none. Each names its
    /// action by the registry's title, as Find Action or the menu where the window stands does, never in words of its own but
    /// those of a program's (<see cref="Passenger.App.Run.ProgramButton"/>) and of a diff's change (<see cref="Passenger.App.Vcs.DiffStrip.SaidBy"/>).
    /// Local History and the editors show a diff each, as the buttons of one are met only while one shows.</summary>
    private void Every_action_buttons_tip_names_the_keys_the_keymap_in_force_gives_its_action(MainWindow window)
    {
        string notes = project.PathOf("Tips.txt"), other = project.PathOf("Tips.md");
        File.WriteAllText(other, "one\nthree\n");
        try
        {
            Ui.WrittenElsewhere(window, notes, "one\n");
            Ui.WrittenElsewhere(window, notes, "one\ntwo\n");
            Passenger.App.Vcs.IDiffHost compared = Ui.Await(window.CompareFilesAsync(other, notes), "two files compared");
            Assert.IsNotType<Passenger.App.Vcs.DiffWindow>(compared);
            Passenger.App.History.HistoryTab history = window.ShowLocalHistory(notes) ?? throw new Xunit.Sdk.XunitException($"No history was shown: {window.Status}");
            Ui.WaitFor(() => history.Diff is { Hunks.Count: > 0 }, () => $"Local History to show what changed in {notes}: {history.Rows.Count} rows, '{history.Placeholder}'");
            List<string> ownWords = [];
            List<string> unnamed = [];
            foreach (Passenger.Editor.KeymapPreset preset in SettingsDialog.KeymapChoices)
            {
                window.ApplySettings(window.Settings with { Keymap = preset });
                Ui.Settle();
                Passenger.Editor.Keymap keymap = AppActions.Keymap();
                string? KeysOf(string action) => keymap.ShortcutsFor(AppActions.KeysIn(action)).FirstOrDefault()?.Display().Shown;
                HashSet<Button> seen = [];
                int hides = 0;
                foreach (Passenger.App.Docking.ToolWindow tool in window.DockHost.Windows.ToList())
                {
                    window.DockHost.Show(tool.Id);
                    Ui.Settle();
                    foreach (Button button in window.GetVisualDescendants().OfType<Button>().Where(seen.Add))
                    {
                        string tip = ToolTip.GetTip(button) as string ?? string.Empty;
                        if (button.Name == AppActions.HideToolWindow)
                        {
                            hides++;
                            string? hide = KeysOf(AppActions.HideToolWindow);
                            Assert.True(tip == ActionTips.Named("Hide", hide).English,
                                $"Under {preset}'s keymap, {tool.Title}'s Hide says \"{tip}\", where the keys that hide it are {hide ?? "none"}");
                        }
                        else if ((ActionButtons.GetAction(button) ?? ActionTips.ActionOf(button)) is { } action)
                        {
                            // A link offering an action names it and its keys in its own words (an empty state's).
                            string said = button.Classes.Contains(StyleClasses.Link) ? button.Content as string ?? tip : tip;
                            // An empty state's link is named by its action, as every button asking for one is.
                            if (button.FindAncestorOfType<Passenger.App.ToolWindows.EmptyState>() is not null && button.Name != action)
                            {
                                unnamed.Add($"{tool.Title}'s link to {action} is named {button.Name ?? "nothing"}");
                            }
                            if (KeysOf(action) is { } keys)
                            {
                                Assert.True(said.Contains($"({keys})", StringComparison.Ordinal),
                                    $"Under {preset}'s keymap, {tool.Title}'s button for {action} says \"{said}\", never the {keys} that runs it");
                            }
                            // Passed over: a tab (its page's words), a tool window's own Close, a layout's toggle in force (what a press turns).
                            Words? ofChange = button.FindAncestorOfType<Passenger.App.Vcs.DiffStrip>()?.SaidBy(button);
                            if (preset == SettingsDialog.KeymapChoices[0] && (ofChange is null || !said.StartsWith(ofChange.Shown, StringComparison.Ordinal)) && window.Actions[action] is { } named && said.Length > 0 && button.Name != AppActions.CloseToolWindow
                                && button is not Avalonia.Controls.Primitives.ToggleButton { IsChecked: true }
                                && named.TitleWhere(window.Actions.Context()).Shown.TrimEnd('…') is string title && !said.StartsWith(title, StringComparison.Ordinal)
                                && !said.StartsWith(named.Title.Shown.TrimEnd('…'), StringComparison.Ordinal)
                                && !(action switch
                                {
                                    AppActions.RunWindowRerun or AppActions.DebugWindowRerun => Passenger.App.Run.ProgramButton.Rerun(action, null),
                                    AppActions.RunWindowStop or AppActions.DebugWindowStop => Passenger.App.Run.ProgramButton.Stop(action, null),
                                    _ => null,
                                } is { } shows && said.StartsWith(shows.Said.Shown, StringComparison.Ordinal)))
                            {
                                ownWords.Add($"{tool.Title}'s button for {action} says \"{said}\", where the action is {title}");
                            }
                        }
                    }
                }
                foreach (string inDiff in (string[])[AppActions.DiffSettings, AppActions.RollbackLines])
                {
                    int met = seen.Count(button => ActionTips.ActionOf(button) == inDiff);
                    Assert.True(met >= 2, $"{met} buttons for {inDiff} were met under {preset}'s keymap, where Local History and the editors show a diff each");
                }
                Assert.True(hides >= 4, $"Only {hides} tool windows' Hide buttons were found under {preset}'s keymap");
                Button run = Named<Button>(window, "RunButton");
                Assert.True(seen.Contains(run) && ToolTip.GetTip(run) is string runTip && runTip.Contains($"({KeysOf(AppActions.RunProgram)})", StringComparison.Ordinal),
                    $"The toolbar's Run says \"{ToolTip.GetTip(run)}\" under {preset}'s keymap");
            }
            Assert.True(unnamed.Count == 0, $"Empty states' links are not named by the action they offer, as every button asking for one is, so a screenshot's "
                + $"--click-name and a reader's automation id find none:\n{string.Join("\n", unnamed.Distinct())}");
            Assert.True(ownWords.Count == 0, $"{ownWords.Count} buttons name their action in words of their own, where each names it by the registry's title "
                + $"as Find Action and the menus do:\n{string.Join("\n", ownWords.Distinct())}");
        }
        finally
        {
            File.Delete(notes);
            File.Delete(other);
            window.ApplySettings(new AppSettings());
        }
    }

    /// <summary>A label that asks more before it acts ends in one ellipsis everywhere, "…": every action's title, as the
    /// menus, Find Action and the keymap list it and as a menu opened where it runs words it, macOS's application menu, a
    /// row's menu in the Explorer, and every button and menu item the tool windows show.</summary>
    private void Every_label_that_asks_more_ends_in_the_one_ellipsis_never_three_dots(MainWindow window)
    {
        window.OpenFile(project.PathOf("Program.cs"));
        Ui.Settle();
        List<string> dotted = [];
        void Check(string where, string? words)
        {
            if (words?.Contains("...", StringComparison.Ordinal) == true)
            {
                dotted.Add($"{where}: '{words}'");
            }
        }
        ActionContext here = window.Actions.Context();
        foreach (IdeAction action in window.Actions.All)
        {
            Check(action.Id, action.Title.English);
            Check($"{action.Id} in the editor", action.TitleWhere(here).English);
        }
        foreach (NativeMenuItem item in MainWindow.ApplicationMenu is { } application ? Native(application) : [])
        {
            Check("the application menu", item.Header);
        }
        // A project's row: its menu has the most of the Explorer's.
        window.ExplorerView.Reveal(Passenger.Core.PathNames.Canonical(project.PathOf("Hello.csproj")));
        Ui.Settle();
        window.ExplorerView.Rows().RaiseEvent(new ContextRequestedEventArgs());
        Ui.Settle();
        ContextMenu menu = window.ExplorerView.OpenMenu ?? throw new Xunit.Sdk.XunitException("No menu opened on the project's row");
        foreach (MenuItem item in Items(menu.Items.OfType<MenuItem>()))
        {
            Check("the Explorer's menu", item.Header as string);
        }
        menu.Close();
        Ui.Settle();
        foreach (Passenger.App.Docking.ToolWindow tool in window.DockHost.Windows.ToList())
        {
            window.DockHost.Show(tool.Id);
            Ui.Settle();
            foreach (Visual part in ToolWindowParts(window))
            {
                Check($"{tool.Title}'s window", part switch
                {
                    Button { Content: string words } => words,
                    MenuItem { Header: string words } => words,
                    Control control => ToolTip.GetTip(control) as string,
                    _ => null,
                });
            }
        }
        Assert.True(dotted.Count == 0, $"Labels with three dots, where every label has the one ellipsis, '…': {string.Join("; ", dotted)}");

        static IEnumerable<NativeMenuItem> Native(NativeMenu menu) =>
            menu.Items.OfType<NativeMenuItem>().SelectMany(i => (IEnumerable<NativeMenuItem>)[i, .. i.Menu is { } sub ? Native(sub) : []]);

        static IEnumerable<MenuItem> Items(IEnumerable<MenuItem> items) =>
            items.SelectMany(i => (IEnumerable<MenuItem>)[i, .. Items(i.Items.OfType<MenuItem>())]);
    }

    private void At_the_smallest_width_the_status_bars_path_never_draws_under_its_widgets(MainWindow window)
    {
        window.OpenFile(project.PathOf(Project.Deep));
        Ui.Settle();
        Rect widgets = Placed(window, (Visual)Named<Button>(window, "CaretButton").Parent!);
        Button[] crumbs = [.. Named<Control>(window, "BreadcrumbHost").GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible)];
        Assert.NotEmpty(crumbs);
        foreach (Button crumb in crumbs)
        {
            Rect seen = Visible(window, crumb);
            Assert.True(seen.Width <= 0 || seen.Right <= widgets.Left + 0.5,
                $"The status bar's path shows {crumb.Content} under its widgets ({seen.Left:0.#} to {seen.Right:0.#}, the widgets from {widgets.Left:0.#})");
        }
    }

    /// <summary>Narrow panes cut no word mid-letter and draw nothing over anything, each held where it comes from: a tool
    /// window's header gives its tabs' room up before its title's and never lays them under its buttons, a tab's name ends in
    /// an ellipsis, the Git log's files end theirs, a sideways scrollbar lies under the last row rather than over it and a
    /// text box's upright one beside its lines.</summary>
    private static void NarrowPanes(MainWindow window)
    {
        // Two programs debugged, each a tab in the Debug window's header, wider together than its room.
        System.Collections.ObjectModel.ObservableCollection<Passenger.App.ToolWindows.DebugTab> sessions = window.BottomPanel.Debug.Sessions;
        // The second comes once the first is shown, as a second program's start brings it.
        sessions.Add(new Passenger.App.ToolWindows.DebugTab("Greenhouse.AppHost: apiservice", new Passenger.App.ToolWindows.OutputView(toolbar: false)));
        try
        {
            Assert.True(window.Perform(AppActions.ShowDebug), "Debug did not show");
            Ui.Settle();
            sessions.Add(new Passenger.App.ToolWindows.DebugTab("Greenhouse.AppHost: sensors", new Passenger.App.ToolWindows.OutputView(toolbar: false)));
            Ui.Settle();
            Visual debug = PaneOf(window.DebugWindow);
            FitsItsRoom(window, debug, "The Debug window");
            ToggleButton[] tabs = [.. debug.GetVisualDescendants().OfType<ToggleButton>().Where(t => t.Classes.Contains(StyleClasses.PanelTab) && Words(t).Contains("Greenhouse", StringComparison.Ordinal))];
            Assert.True(tabs.Length == 2 && tabs.All(t => Visible(window, t).Width >= 40),
                $"The Debug window shows {tabs.Count(t => Visible(window, t).Width >= 40)} of its two programs' tabs in its header's room");
            Rect room = Placed(window, (Visual)tabs[0].GetVisualAncestors().OfType<ContentControl>().First(c => c.ClipToBounds));
            Assert.True(Placed(window, tabs[1]).Right >= room.Right - 1,
                $"The Debug window's tabs end at {Placed(window, tabs[1]).Right:0.#}, their names cut, though the header has room to {room.Right:0.#}");
        }
        finally
        {
            sessions.Clear();
        }

        // The Git log's one commit chosen beside a short, narrow log: its files, one deep in folders, and its details, which scroll.
        window.DockHost.Apply(window.DockHost.Capture() with { BottomHeight = 300 });
        Assert.True(window.Perform(AppActions.ShowGit), "Git did not show");
        Passenger.App.ToolWindows.GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Count == 1, "the log's commit");
        Ui.Click(log.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "First" && t.IsEffectivelyVisible).FindAncestorOfType<ListBoxItem>()!);
        Ui.Landed(() => log.Files.Count >= 4 && log.Details.Contains("tests@passenger.invalid", StringComparison.Ordinal), "the commit's files and details");
        FitsItsRoom(window, PaneOf(log), "The Git window");
        TextBlock? deep = log.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.IsEffectivelyVisible && t.Text?.EndsWith("Processing", StringComparison.Ordinal) == true);
        Assert.True(deep is not null && deep.TextTrimming == TextTrimming.CharacterEllipsis,
            $"The Git log's file row {(deep is null ? "of RefundCalculator.cs is not shown" : "cuts its folder rather than ending it in an ellipsis")}");
        Scrollbars(window);
        window.DockHost.RestoreDefault();
        Ui.Settle();
    }

    /// <summary>At the window's least width every tool window, shown in turn where its layout docks it, cuts no word and
    /// draws nothing over anything, in it or round it (the toolbar, the stripes, the status bar), at display scales 1 and
    /// 2, dark and light, under each look; each finding is fixed where it comes from, never in the one window.</summary>
    [AvaloniaFact]
    public void At_the_least_width_every_tool_window_cuts_no_word_and_lays_nothing_over_anything() =>
        At_the_least_width_every_tool_window_holds_under(Looks[0]);

    [AvaloniaFact]
    public void At_the_least_width_every_tool_window_cuts_no_word_and_lays_nothing_over_anything_under_Harbour() =>
        At_the_least_width_every_tool_window_holds_under(Looks[1]);

    private void At_the_least_width_every_tool_window_holds_under(SourcedTheme? look)
    {
        MainWindow window = Open(MainWindow.SmallestWidth, MainWindow.SmallestHeight + 268);
        List<string> found = [];
        try
        {
            window.OpenFile(project.PathOf("Program.cs"));
            Ui.Settle();
            UnderEachLook(window, () =>
            {
                foreach (ThemeChoice variant in (ThemeChoice[])[ThemeChoice.Dark, ThemeChoice.Light])
                {
                    window.ApplySettings(window.Settings with { Theme = variant });
                    foreach (double scale in (double[])[1, 2])
                    {
                        window.SetRenderScaling(scale);
                        Ui.Settle();
                        foreach (Passenger.App.Docking.ToolWindow tool in window.DockHost.Windows.ToList())
                        {
                            window.DockHost.Show(tool.Id);
                            Ui.Settle();
                            found.AddRange(LayoutFaults.Of(window, window, $"Under {window.Settings.Look?.Name ?? CarriedThemes.Own}, {variant}, at scale {scale}, with {tool.Title} shown, the window"));
                        }
                    }
                }
            }, looks: [look]);
        }
        finally
        {
            window.SetRenderScaling(1);
            window.ApplySettings(new AppSettings());
            window.Close();
        }
        Assert.True(found.Count == 0, $"At the window's least width:\n{string.Join("\n", found.Distinct().Take(60))}");
    }

    [AvaloniaFact]
    public void The_layout_faults_check_finds_words_cut_and_controls_drawn_over_each_other_and_a_placeholder_cut_inside_its_scroller() => Cases.All(
        ("The layout faults check finds words cut and controls drawn over each other", The_layout_faults_check_finds_words_cut_and_controls_drawn_over_each_other),
        ("A fields long placeholder ends in an ellipsis and the check finds one cut inside its scroller", A_fields_long_placeholder_ends_in_an_ellipsis_and_the_check_finds_one_cut_inside_its_scroller),
        ("A button narrower than its words ends them in an ellipsis and says them whole in its tip", A_button_narrower_than_its_words_ends_them_in_an_ellipsis_and_says_them_whole_in_its_tip));

    /// <summary>The layout faults' check finds what it is for, so its silence means something: words wider than their room
    /// with no ellipsis, laid past a row narrower than them, past their part's room or past the window's edge by a row
    /// wider than it; a fixed-width field past a scroller that scrolls no way sideways, a field squeezed to too little
    /// room to type in, and two buttons in one cell, are each found; words ending in an ellipsis, and a field's own
    /// options inside it, are not.</summary>
    private void The_layout_faults_check_finds_words_cut_and_controls_drawn_over_each_other()
    {
        TextBlock cut = new() { Text = "Words far wider than their room", Width = 60 };
        TextBlock trimmed = new() { Text = "Words far wider than their room", Width = 60, TextTrimming = TextTrimming.CharacterEllipsis };
        Border held = new()
        {
            Width = 60, HorizontalAlignment = HorizontalAlignment.Left,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = "Words wider than their row" } } },
        };
        ShrinkingRow parts = new()
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Children =
            {
                new Border
                {
                    Width = 60,
                    Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = "Words wider than their part" } } } } },
                },
            },
        };
        ScrollViewer narrow = new() { Width = 120, HorizontalAlignment = HorizontalAlignment.Left, Content = new ComboBox { Width = 200, HorizontalAlignment = HorizontalAlignment.Left } };
        TextBox squeezed = new() { Width = 40, MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Left };
        StackPanel wider = new()
        {
            Orientation = Orientation.Horizontal, Width = 800, HorizontalAlignment = HorizontalAlignment.Left,
            Children = { new TextBlock { Text = "Words past the window", Margin = new Thickness(500, 0, 0, 0) } },
        };
        Grid laidOver = new() { Children = { new Button { Content = "First" }, new Button { Content = "Second" } } };
        Window window = new() { Width = 400, Height = 300, Content = new StackPanel { Children = { cut, trimmed, held, parts, narrow, squeezed, wider, laidOver } } };
        window.Show();
        try
        {
            Ui.Settle();
            List<string> found = LayoutFaults.Of(window, window, "The test window");
            Assert.True(found.Count(f => f.Contains("cuts", StringComparison.Ordinal)) == 1 && found.Count(f => f.Contains("past the side", StringComparison.Ordinal)) == 2
                && found.Any(f => f.Contains("their part", StringComparison.Ordinal)) && found.Count(f => f.Contains("past the edge", StringComparison.Ordinal)) == 1
                && found.Count(f => f.Contains("to type in", StringComparison.Ordinal)) == 1 && found.Count(f => f.Contains("past the window's edge", StringComparison.Ordinal)) == 1
                && found.Any(f => f.Contains("one over the other", StringComparison.Ordinal)),
                $"The check found {found.Count} faults where one cut word, words laid past their row, words laid past their part's room, a field past its scroller's edge and two buttons laid over each other stand:\n{string.Join("\n", found)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A row of parts lays itself out again as a part grows, however the row was measured: a status widget's counts
    /// (Git's incoming and outgoing), then a widget's name (a run configuration's), growing in a full ShrinkingRow, whose
    /// last widget gives way for them, in one measured with no bound, and in a tool window's bar (ToolFlow) alike, are each
    /// given the room they now ask, the name shown whole and no word drawn past its room (LayoutFaults), where a
    /// ShrinkingRow held the counts' widget to its old width, unheard, and drew them past it.</summary>
    [AvaloniaFact]
    public void A_row_lays_itself_out_again_as_a_part_grows_whether_full_or_measured_with_no_bound()
    {
        List<(string What, Panel Row, TextBlock Name, TextBlock Count, Control? Last)> rows = [];
        StackPanel shown = new() { Spacing = Gaps.Wide };
        foreach (string what in (string[])["A full row", "A row measured with no bound", "A tool window's bar", "A tool window's bar measured with no bound"])
        {
            bool flows = what.StartsWith("A tool window's bar", StringComparison.Ordinal);
            bool bounded = !what.EndsWith("no bound", StringComparison.Ordinal);
            TextBlock name = new() { Text = "Debug", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Button widget = new()
            {
                Classes = { StyleClasses.Widget }, MinWidth = 52,
                Content = new DockPanel { Children = { new PathIcon { Classes = { StyleClasses.Chevron }, Data = Icon(IconKeys.ChevronDown), [DockPanel.DockProperty] = Dock.Right }, name } },
            };
            TextBlock count = new() { Text = "9", Classes = { StyleClasses.Status } };
            Button counts = new()
            {
                Classes = { StyleClasses.StatusItem },
                // As the status bar's widgets, which never give way.
                [ShrinkingRow.KeepsWidthProperty] = true,
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = Gaps.Normal,
                    Children = { Counted(new TextBlock { Text = "2", Classes = { StyleClasses.Status } }), Counted(count) },
                },
            };
            Button? last = flows ? null : new()
            {
                Classes = { StyleClasses.Widget }, MinWidth = 76,
                Content = new TextBlock { Text = "feature/a-branch-whose-name-is-long-enough-to-give-way-for-the-others", TextTrimming = TextTrimming.CharacterEllipsis },
            };
            Panel row = flows ? new Passenger.App.ToolWindows.ToolFlow { Children = { widget, counts } } : new ShrinkingRow { Children = { widget, counts, last! } };
            rows.Add((what, row, name, count, last));
            shown.Children.Add(bounded ? new Border { HorizontalAlignment = HorizontalAlignment.Left, Child = row } : new StackPanel { Orientation = Orientation.Horizontal, Children = { row } });
        }
        Window window = new() { Width = 900, Height = 400, Content = shown };
        window.Show();
        try
        {
            Ui.Settle();
            // The full row held 40 px short of what its parts ask, so its last widget has given way; the bar given room to grow in.
            foreach (Panel row in rows.Select(r => r.Row).Where(r => r.Parent is Border))
            {
                double asked = row.Children.Sum(c => c.DesiredSize.Width) + ((row as Passenger.App.ToolWindows.ToolFlow)?.Spacing ?? 0) * (row.Children.Count - 1);
                ((Border)row.Parent!).Width = asked + (row is ShrinkingRow ? -40 : 160);
            }
            Ui.Settle();
            // The counts grow first, alone: a name growing is heard by chance where its ellipsis moves its width.
            List<string> wrong = [];
            double[] before = [.. rows.Select(r => r.Last?.Bounds.Width ?? 0)];
            foreach ((_, _, _, TextBlock count, _) in rows)
            {
                count.Text = "1000";
            }
            Ui.Settle();
            Grew("its counts");
            before = [.. rows.Select(r => r.Last?.Bounds.Width ?? 0)];
            foreach ((_, _, TextBlock name, _, _) in rows)
            {
                name.Text = "Debug with every test";
            }
            Ui.Settle();
            Grew("its widget's name");
            foreach ((string what, _, TextBlock name, _, _) in rows.Where(r => r.Name.TextLayout.TextLines.Any(l => l.HasCollapsed)))
            {
                wrong.Add($"{what} cuts the widget's grown name to {name.Bounds.Width:0.#} px of its {name.TextLayout.WidthIncludingTrailingWhitespace:0.#}, where the row gives it the room it now asks");
            }
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));

            // What growing did to each row: the full row's last widget gave way for it, and no word stands past its room.
            void Grew(string what)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    (string row, Panel panel, _, _, Control? last) = rows[i];
                    if (last is not null && panel.Parent is Border && last.Bounds.Width > before[i] - 1)
                    {
                        wrong.Add($"{row}, {what} grown, left its last widget {last.Bounds.Width:0.#} px wide, as before, where it gives way for them");
                    }
                    wrong.AddRange(LayoutFaults.Of(window, panel, $"{row}, {what} grown,"));
                }
            }
        }
        finally
        {
            window.Close();
        }

        // A count after its icon, as the status bar's Git counts stand.
        static StackPanel Counted(TextBlock count) => new()
        {
            Orientation = Orientation.Horizontal, Spacing = Gaps.Tight,
            Children = { new PathIcon { Width = 11, Height = 11, Data = Icon(IconKeys.ArrowDown) }, count },
        };

        static Geometry Icon(string key) => (Geometry)Application.Current!.FindResource(key)!;
    }

    /// <summary>A field's placeholder too long for it ends in an ellipsis, where the field's scroller, which only follows
    /// its caret, would have cut it mid-letter; and the layout check finds a word cut inside a scroller the person can't
    /// scroll to it: a placeholder laid out wider than its field, as every one was, words wider than a scroller that
    /// scrolls no way sideways, and words wider than a menu's scroller, which has no sideways bar. A field's own typed
    /// text, which its caret scrolls to, and words in a scroller with its bar, are not cuts.</summary>
    private void A_fields_long_placeholder_ends_in_an_ellipsis_and_the_check_finds_one_cut_inside_its_scroller()
    {
        const string Long = "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome";
        TextBox field = new() { Width = 160, PlaceholderText = Long, HorizontalAlignment = HorizontalAlignment.Left };
        TextBox typed = new() { Width = 160, Text = Long, HorizontalAlignment = HorizontalAlignment.Left };
        TextBox scrolledPlaceholder = new() { Width = 160, PlaceholderText = Long, HorizontalAlignment = HorizontalAlignment.Left };
        // The field's scroller scrolling sideways while its placeholder shows, as every field's did.
        scrolledPlaceholder.Styles.Add(new Style(x => x.OfType<TextBox>().Class(":empty").Template().OfType<ScrollViewer>().Name("PART_ScrollViewer"))
        {
            Setters = { new Setter(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden) },
        });
        ScrollViewer barred = new()
        {
            Width = 160, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalAlignment = HorizontalAlignment.Left,
            Content = new TextBlock { Text = "Words in a scroller with its bar, wider than it" },
        };
        ScrollViewer unscrolled = new()
        {
            Width = 160, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalAlignment = HorizontalAlignment.Left,
            Content = new TextBlock { Text = "Words in a scroller that scrolls no way sideways", Width = 400, HorizontalAlignment = HorizontalAlignment.Left },
        };
        ScrollViewer menus = new()
        {
            Width = 160, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalAlignment = HorizontalAlignment.Left,
            Theme = (ControlTheme)Application.Current!.FindResource("FluentMenuScrollViewer")!,
            Content = new TextBlock { Text = "Words in a menu's scroller, which has no sideways bar" },
        };
        Window window = new() { Width = 400, Height = 400, Content = new StackPanel { Spacing = 8, Children = { field, typed, scrolledPlaceholder, barred, unscrolled, menus } } };
        window.Show();
        try
        {
            Ui.Settle();
            TextBlock placeholder = field.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "PART_Placeholder");
            Assert.True(placeholder.TextLayout.TextLines.Any(l => l.HasCollapsed) && placeholder.Bounds.Width <= field.Bounds.Width,
                $"A field {field.Bounds.Width:0} px wide lays its placeholder out {placeholder.Bounds.Width:0} px wide, untrimmed: it is cut mid-letter at the field's edge, where words with no room end in an ellipsis");
            List<string> found = LayoutFaults.Of(window, window, "The test window");
            string[] cut = [.. found.Where(f => f.Contains("scroller", StringComparison.Ordinal))];
            Assert.True(cut.Length == 3 && cut.Any(f => f.Contains(Long, StringComparison.Ordinal)) && cut.Any(f => f.Contains("scrolls no way", StringComparison.Ordinal))
                && cut.Any(f => f.Contains("no sideways bar", StringComparison.Ordinal)) && found.Count == cut.Length,
                $"The check found {found.Count} faults where a placeholder cut inside its field's scroller, words cut by a scroller that scrolls no way sideways and words cut by a menu's scroller stand, and nothing else:\n{string.Join("\n", found)}");

            // Typed into, the field scrolls again to keep its caret, at the end of the words, in view.
            Ui.WaitFor(() => field.Focus() && field.IsFocused, "the field to take the keys");
            window.KeyTextInput(Long);
            Ui.Settle();
            ScrollViewer scroller = field.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.Name == "PART_ScrollViewer");
            Assert.True(field.Text == Long && scroller.Extent.Width > scroller.Viewport.Width && scroller.Offset.X >= scroller.Extent.Width - scroller.Viewport.Width - 1,
                $"Typed into, a field {scroller.Viewport.Width:0} px wide holding words {scroller.Extent.Width:0} px wide stands scrolled {scroller.Offset.X:0} px: its caret at their end is out of sight");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A button narrower than its words (a form's in a narrow dialog, as Add Aspire Orchestration's Install Aspire
    /// Templates in a longer language) ends them in an ellipsis, where it cut them mid-letter at its edge, and says them
    /// whole in its tip as the pointer rests on them.</summary>
    private void A_button_narrower_than_its_words_ends_them_in_an_ellipsis_and_says_them_whole_in_its_tip()
    {
        const string Long = "Install the templates this dialog would add";
        Button button = new() { Content = Long, Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
        Window window = new() { Width = 400, Height = 200, Content = new StackPanel { Children = { button } } };
        window.Show();
        try
        {
            Ui.Settle();
            TextBlock words = button.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == Long);
            Assert.True(TrimmedTip.IsCutShort(words), $"A button {button.Bounds.Width:0} px wide cuts its words at its edge, where words with no room end in an ellipsis");
            List<string> found = LayoutFaults.Of(window, window, "The test window");
            Assert.True(found.Count == 0, $"The check found faults in a button whose words end in an ellipsis:\n{string.Join("\n", found)}");
            Ui.Hover(words);
            Ui.WaitFor(() => ToolTip.GetIsOpen(words), "the tip of the button's words, cut short");
            Assert.Equal(TrimmedTip.Parted(Long), Ui.TipWords(words).Text);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A row of a list of what runs (RunRows) narrower than the parts at its right gives them way from the last,
    /// their words ending in an ellipsis, where they ran past the list's edge, which scrolls no way sideways.</summary>
    [AvaloniaFact]
    public void A_narrow_run_row_gives_way_at_its_right_rather_than_cutting_its_words()
    {
        Passenger.App.ToolWindows.RunRow drawn = new(0, "master")
        {
            State = Passenger.App.ToolWindows.RunState.Stopped, Health = "healthy", Links = [new("58370→5200", null), new("58371→4433/udp", null)], Trailing = "exited(2)",
        };
        ListBox list = new() { Width = 150, ItemsSource = new System.Collections.ObjectModel.ObservableCollection<Passenger.App.ToolWindows.RunItem<Passenger.App.ToolWindows.RunRow>> { new("master", drawn) } };
        Passenger.App.ToolWindows.RunRows.Use<Passenger.App.ToolWindows.RunRow>(list, row => row, _ => { }, _ => { }, "port");
        Window window = new() { Width = 400, Height = 200, Content = list };
        window.Show();
        try
        {
            Ui.Settle();
            Assert.True(list.GetVisualDescendants().OfType<Passenger.App.ToolWindows.RunRowView>().Any(), "The list draws no run row");
            List<string> found = LayoutFaults.Of(window, window, "A run row 150 px wide");
            Assert.True(found.Count == 0, string.Join("\n", found));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The tool window a view is shown in, its header and all.</summary>
    private static Visual PaneOf(Visual view) =>
        view.GetVisualAncestors().OfType<DockPanel>().FirstOrDefault(p => p.Classes.Contains(StyleClasses.ToolPane))
            ?? throw new Xunit.Sdk.XunitException($"The {view.GetType().Name} is in no tool window");

    /// <summary>A part of a window kept as every part is however narrow: words wider than their room end in an ellipsis
    /// rather than being cut, and nothing a person reads or presses lies over another, each as far as what clips it shows
    /// it.</summary>
    internal static void FitsItsRoom(Visual window, Visual part, string what)
    {
        List<string> found = LayoutFaults.Of(window, part, what);
        Assert.True(found.Count == 0, string.Join("\n", found));
    }

    [AvaloniaFact]
    public void A_greyed_button_check_box_or_drop_down_shows_its_tooltip_under_the_pointer() => Cases.All(
        ("A greyed button shows its tooltip under the pointer", A_greyed_button_shows_its_tooltip_under_the_pointer),
        ("A greyed check box shows its tooltip under the pointer", A_greyed_check_box_shows_its_tooltip_under_the_pointer),
        ("A greyed drop-down shows its tooltip under the pointer", A_greyed_drop_down_shows_its_tooltip_under_the_pointer));

    /// <summary>A greyed drop-down shows its tooltip under the pointer, which says why it is greyed: Find in Files' file mask,
    /// greyed while its switch is off, says to tick it.</summary>
    private void A_greyed_drop_down_shows_its_tooltip_under_the_pointer()
    {
        MainWindow window = Open(1200, 800);
        try
        {
            Ui.Press(window, Ui.Shortcut(AppActions.FindInFiles));
            Ui.WaitFor(() => window.Popup is Passenger.App.Navigation.FindInFilesPopup, "Find in Files open");
            Control find = window.Popup!;
            CheckBox maskOn = find.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Content as string == "File mask:");
            Assert.False(maskOn.IsChecked == true, "Find in Files opened with its file mask on, in a window that never set one");
            ComboBox mask = find.GetVisualDescendants().OfType<ComboBox>().Single(b => b.IsEditable && !b.IsEnabled);
            Rest(window, mask, "Tick File mask to search only the files the mask matches");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A greyed button shows its tooltip under the pointer, which says why it is greyed: Live Templates' Delete,
    /// greyed for a built-in template, says how one is turned off instead.</summary>
    private void A_greyed_button_shows_its_tooltip_under_the_pointer()
    {
        MainWindow window = Open(1200, 800);
        SettingsDialog? dialog = null;
        try
        {
            dialog = window.ShowSettings();
            Ui.Settle();
            dialog.Query = "live templates";
            Ui.Settle();
            Assert.True(dialog.Templates.Choose("cw"), "The Live Templates page does not list cw");
            Ui.Settle();
            Button delete = dialog.Templates.DeleteButton;
            Assert.False(delete.IsEnabled, "Delete is not greyed for cw, a built-in template");
            Rest(dialog, delete, "Delete Template: A built-in template is turned off by its check box, so it can be turned on again");
        }
        finally
        {
            dialog?.Close();
            window.Close();
        }
    }

    /// <summary>A greyed check box shows its tooltip under the pointer: in NuGet's Sources, a feed of the machine's
    /// nuget.config, which NuGet never writes, has its check box greyed, its tip saying what it is and why it is greyed, a
    /// screen reader naming it all the same. On Linux alone, where NuGet takes the machine's folder from the run
    /// (NUGET_COMMON_APPLICATION_DATA).</summary>
    private void A_greyed_check_box_shows_its_tooltip_under_the_pointer()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "NuGet reads the machine's nuget.config from the system's own folder here, which a test does not write");
        string machine = Directory.CreateDirectory(Path.Combine(Environment.GetEnvironmentVariable("NUGET_COMMON_APPLICATION_DATA")!, "NuGet", "Config")).FullName;
        // Its feed turned off, so a restore beside the test uses none of it.
        File.WriteAllText(Path.Combine(machine, "Team.config"), """
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <add key="team" value="https://team.invalid/v3/index.json" />
              </packageSources>
              <disabledPackageSources>
                <add key="team" value="true" />
              </disabledPackageSources>
            </configuration>
            """);
        MainWindow window = Open(1200, 800);
        try
        {
            window.Perform(AppActions.ShowNuGet);
            // Read as files: the run's own nuget.config above the folder clears the machine's feed from those in effect.
            Ui.Landed(() => window.NuGet.PackageSources.Files.Count > 0, "the package sources read");
            Ui.Click(((Passenger.App.ToolWindows.ToolTabs.Strip<string>)window.NuGet.Tabs)["Sources"], settle: false);
            Ui.WaitFor(() => window.NuGet.ShowsSources && window.NuGet.Sources.Files.Any(f => f.Place == Passenger.Packages.ConfigPlace.Machine),
                () => $"the Sources tab with the machine's nuget.config, where it lists [{string.Join(", ", window.NuGet.Sources.Files.Select(f => $"{f.Path} ({f.Place})"))}]");
            Passenger.Packages.ConfigFile file = window.NuGet.Sources.Files.Single(f => f.Place == Passenger.Packages.ConfigPlace.Machine);
            Ui.Click(Ui.Row(window.NuGet.Sources.GetVisualDescendants().OfType<ListBox>().First(l => l.Items.Contains(file)), file));
            CheckBox? toggle = null;
            Ui.WaitFor(() => (toggle = window.NuGet.Sources.GetVisualDescendants().OfType<Grid>().FirstOrDefault(g => g.Tag as string == "team")?.Children.OfType<CheckBox>().FirstOrDefault()) is not null,
                "the machine's feed team, listed with its check box");
            Assert.False(toggle!.IsEnabled, "The check box of a feed of the machine's nuget.config, which NuGet never writes, is not greyed");
            Rest(window, toggle, $"Enabled: {Passenger.App.ToolWindows.NuGetSourcesView.MachineWide.Shown}");
            Assert.Equal("Enabled", AutomationProperties.GetName(toggle));
        }
        finally
        {
            window.Close();
            File.Delete(Path.Combine(machine, "Team.config"));
        }
    }

    /// <summary>Every control of a diff a person presses that shows no words of its own says what it does under the pointer
    /// and to a screen reader (<see cref="ToolButtons.Tip"/>): the arrow of each change that rolls it back, the box that
    /// takes it into the commit, the toolbar's and Find's. In the Commit window's diff, the pointer resting on the first
    /// change's arrow and its box shows their tips; a bare icon button put among them is found by the rule.</summary>
    [AvaloniaFact]
    public void Every_icon_control_in_a_diff_says_what_it_does_under_the_pointer_and_to_a_screen_reader()
    {
        string folder = TestFolders.Create("diff-tips-");
        string notes = Path.Combine(Passenger.Core.PathNames.Canonical(folder), "Notes.txt");
        TestFolders.Prepare(() =>
        {
            File.WriteAllText(notes, "one\ntwo\nthree\nfour\nfive\n");
            TestGit.Init(folder);
            File.WriteAllText(notes, "ONE\ntwo\nthree\nfour\nFIVE\n");
        }, folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            // Open, so its diff can roll its changes back.
            window.OpenFile(notes);
            window.Perform(AppActions.ShowCommit);
            Ui.Landed(() => window.CommitView.Rows.OfType<Passenger.App.ToolWindows.CommitRow>().Any(), "the changed file");
            Passenger.App.Vcs.IDiffHost host = Ui.Landed(window.ShowDiffAsync(notes), "the diff")!;
            Passenger.App.Vcs.DiffView view = OpenDiffs.ViewOf(host);
            view.ShowFind(replace: false);
            Ui.Settle();
            Button[] icons = [.. view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.TemplatedParent is null && !Worded(b))];
            Assert.True(icons.Length >= 8, $"Only {icons.Length} controls of no words were found in the diff: {string.Join(", ", icons.Select(b => ToolTip.GetTip(b)))}");
            List<string> untold = Untold(view);
            Assert.True(untold.Count == 0, $"{untold.Count} controls of the diff say nothing of what they do: give each ToolButtons.Tip:\n{string.Join("\n", untold)}");

            // The arrow's tip names Rollback Lines' keys, which do its work to the change at the caret.
            string rollBack = ActionTips.Named("Roll back change 1 to HEAD", ActionTips.Keys(AppActions.RollbackLines)).English;
            Button arrow = icons.Single(b => ToolTip.GetTip(b) as string == rollBack);
            CheckBox box = icons.OfType<CheckBox>().Single(b => ToolTip.GetTip(b) as string == "Include change 1 in commit");
            Assert.Equal("Roll back change 1 to HEAD", Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(arrow).GetName());
            Assert.Equal("Include change 1 in commit", Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(box).GetName());
            TopLevel top = TopLevel.GetTopLevel(view)!;
            Rest(top, arrow, rollBack);
            Rest(top, box, "Include change 1 in commit");

            Button bare = new() { Content = new PathIcon() };
            Panel boxes = (Panel)box.GetVisualParent()!;
            boxes.Children.Add(bare);
            Ui.Settle();
            try
            {
                Assert.True(Untold(view).Count == 1, "The rule finds no bare icon button put among the diff's");
            }
            finally
            {
                boxes.Children.Remove(bare);
            }
            host.Close();
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>Each control a person presses under <paramref name="within"/> that shows no words of its own (an icon, a bare
    /// check box) and lacks a tip or the name a screen reader says, which <see cref="ToolButtons.Tip"/> gives both.</summary>
    internal static List<string> Untold(Visual within)
    {
        List<string> untold = [];
        foreach (Button button in within.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.TemplatedParent is null && !Worded(b)))
        {
            string? tip = ToolTip.GetTip(button) as string;
            string? name = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(button).GetName();
            if (string.IsNullOrWhiteSpace(tip) || string.IsNullOrWhiteSpace(name))
            {
                untold.Add($"{button.GetType().Name} {button.Name} in {button.GetVisualParent()?.GetType().Name}: tip \"{tip}\", name \"{name}\"");
            }
        }
        return untold;
    }

    /// <summary>Whether a button shows words of its own, which name it.</summary>
    private static bool Worded(Button button) =>
        button.Content is string { Length: > 0 } || button.GetVisualDescendants().OfType<TextBlock>().Any(t => !string.IsNullOrWhiteSpace(t.Text));

    /// <summary>Rests the pointer on a control and waits for the tooltip it opens to say what is given.</summary>
    private static void Rest(TopLevel top, Control control, string tip)
    {
        top.MouseMove(control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), top)!.Value);
        Ui.WaitFor(() => Shown(top) == tip, () => $"\"{tip}\" shown with the pointer resting on the {(control.IsEffectivelyEnabled ? string.Empty : "greyed ")}{control.GetType().Name}, where it shows {Shown(top) ?? "no tooltip"}",
            TimeSpan.FromSeconds(5));

        static string? Shown(TopLevel top) => top.GetVisualDescendants().OfType<ToolTip>().FirstOrDefault(t => t.IsEffectivelyVisible)?.Content as string;
    }

    /// <summary>The status bar's words are a link while they have a place to go (an internal error's, IDE Internal Errors):
    /// the hand, a key's reach, and the link's colour underlined under the pointer, from the shared style in every look;
    /// words that go nowhere stay the bar's muted words under the pointer, and the keys pass them by.</summary>
    private static void The_status_bars_words_are_a_link_under_the_pointer_only_while_they_have_a_place_to_go(MainWindow window)
    {
        Button said = Named<Button>(window, "StatusMessage");
        TextBlock words = Named<TextBlock>(window, "StatusText");
        Ui.Press(window, Ui.Shortcut(AppActions.ApplyHotReloadChanges));
        Hover(window, said);
        Assert.True(window.StatusPlace is null && !said.Focusable && said.Cursor is null && Colour(words) == Brush(window, TokenKeys.TextMuted) && !Underlined(words),
            $"\"{window.Status}\", which goes nowhere, is drawn in {Colour(words)} {(Underlined(words) ? "underlined" : "")} under the pointer with the cursor {said.Cursor}, "
            + "where the status bar's words that go nowhere stay its muted words");

        Avalonia.Threading.Dispatcher.UIThread.Post(() => throw new InvalidOperationException("A status bar link's own error"));
        try
        {
            Ui.Settle();
            Assert.True(window.Status == "IDE error: A status bar link's own error" && window.StatusPlace is not null, $"The status bar says \"{window.Status}\" with no place, not the IDE error going to IDE Internal Errors");
            window.MouseMove(new Point(1, 1));
            Hover(window, said);
            Assert.True(said.Focusable && said.Cursor?.ToString() == "Hand" && Colour(words) == Brush(window, TokenKeys.Link) && Underlined(words),
                $"\"{window.Status}\", which goes to IDE Internal Errors, is drawn in {Colour(words)} {(Underlined(words) ? "underlined" : "not underlined")} under the pointer "
                + $"with the cursor {said.Cursor}, {(said.Focusable ? "" : "out of the keys' reach, ")}not a link in the link's colour ({Brush(window, TokenKeys.Link)}) underlined, with the hand");
            Ui.Click(said);
            Assert.True(window.Popup is ErrorsPopup, $"A click on \"{window.Status}\" showed {window.Popup?.GetType().Name ?? "nothing"}, not IDE Internal Errors");
            Ui.Press(window, "ESCAPE");
            window.MouseMove(new Point(1, 1));
        }
        finally
        {
            // Thrown on purpose: the check that fails a test over a caught error is not to see it.
            IdeErrors.Clear();
        }

        static void Hover(MainWindow window, Control control)
        {
            window.MouseMove(control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value);
            Ui.Settle();
        }

        static Color? Colour(TextBlock words) => (words.Foreground as ISolidColorBrush)?.Color;

        static bool Underlined(TextBlock words) => words.TextDecorations?.Any(d => d.Location == TextDecorationLocation.Underline) == true;
    }

    /// <summary>What of a control is drawn: its place cut to each ancestor that clips what it holds.</summary>
    private static Rect Visible(Visual window, Visual control)
    {
        Rect seen = Placed(window, control);
        for (Visual? up = control.GetVisualParent(); up is not null && up != window; up = up.GetVisualParent())
        {
            if (up.ClipToBounds)
            {
                seen = seen.Intersect(Placed(window, up));
            }
        }
        return seen;
    }

    /// <summary>A drop-down the keys reach wears the ring round itself, an editable one too where its text has them, and the
    /// Breakpoints popup, which takes the keys, opens on a control showing them, by the rule a dialog's follow (#3439).</summary>
    private static void DropDownsAndPopupsShowTheirKeys(MainWindow window)
    {
        ComboBox plain = new FormDropDown { ItemsSource = DropDown.Choices([SharedWords.Ok, SharedWords.Cancel]), SelectedIndex = 0 };
        ComboBox editable = new() { IsEditable = true, ItemsSource = new[] { "Debug", "Release" } };
        ConfirmDialog asked = new(SharedWords.Ok, SharedWords.Ok, SharedWords.Ok, detail: new StackPanel { Spacing = Gaps.Group, Children = { plain, editable } }) { Lasting = false };
        Task<bool> answered = asked.ShowDialog<bool>(window);
        Ui.WaitFor(() => asked.IsVisible, "the question holding the drop-downs");
        foreach (Control keys in new Control[] { plain, editable.GetVisualDescendants().OfType<TextBox>().First() })
        {
            keys.Focus(NavigationMethod.Tab);
            Ui.Settle();
            ComboBox box = keys as ComboBox ?? (ComboBox)keys.TemplatedParent!;
            FocusRing ring = AdornerLayer.GetAdornerLayer(keys)?.Children.OfType<FocusRing>().SingleOrDefault(r => r.IsVisible && AdornerLayer.GetAdornedElement(r) == keys)
                ?? throw new Xunit.Sdk.XunitException($"A{(box.IsEditable ? "n editable" : string.Empty)} drop-down the keys reached wears no ring, only its edge, so the keys seem to vanish there");
            (Rect edge, _) = ring.Surrounds();
            Assert.True(Math.Abs(edge.Width - box.Bounds.Width) < 0.5 && Math.Abs(edge.Height - box.Bounds.Height) < 0.5,
                $"A{(box.IsEditable ? "n editable" : string.Empty)} drop-down's ring surrounds {edge.Width:0.#} by {edge.Height:0.#}, not the drop-down's {box.Bounds.Width:0.#} by {box.Bounds.Height:0.#}");
        }
        asked.Close();
        Ui.Await(answered, "the question to close");

        Assert.True(window.Perform(AppActions.ViewBreakpoints), window.Status);
        Ui.WaitFor(() => window.Popup is Passenger.App.Debugging.BreakpointsWindow, "the Breakpoints popup");
        Ui.Settle();
        Control popup = window.Popup!;
        Assert.True(window.FocusManager?.GetFocusedElement() is Control taken && (ReferenceEquals(taken, popup) || taken.GetVisualAncestors().Contains(popup))
            && (taken is TextBox || taken.Classes.Contains(":focus-visible")),
            $"The Breakpoints popup opened with the keys on {window.FocusManager?.GetFocusedElement()}, showing nowhere in it where they are");
        Ui.Press(window, "ESCAPE");
        Ui.Settle();
    }

    private static void FocusRings(MainWindow window, string other)
    {
        window.Open(other);
        Ui.Settle();
        Window dialog = window.Asking ?? throw new Xunit.Sdk.XunitException("Opening another folder over one open did not ask where");
        bool sawBox = false;
        bool sawButton = false;
        for (int i = 0; i < 8 && !(sawBox && sawButton); i++)
        {
            Ui.Press(dialog, "TAB");
            if (dialog.FocusManager?.GetFocusedElement() is not Control focused || AdornerLayer.GetAdornerLayer(focused) is not { } layer)
            {
                continue;
            }
            FocusRing ring = layer.Children.OfType<FocusRing>().SingleOrDefault(r => r.IsVisible)
                ?? throw new Xunit.Sdk.XunitException($"{focused.GetType().Name} has the keys from Tab and no focus ring round it");
            (Rect edge, double radius) = ring.Surrounds();
            Point centre = ring.TranslatePoint(edge.Center, dialog)!.Value;
            if (focused is CheckBox box)
            {
                Control square = box.GetVisualDescendants().OfType<Control>().First(c => c.Name == "NormalRectangle");
                Point boxCentre = square.TranslatePoint(new Point(square.Bounds.Width / 2, square.Bounds.Height / 2), dialog)!.Value;
                Assert.True(Math.Abs(edge.Width - square.Bounds.Width) < 0.5 && Off(centre, boxCentre) < 0.5,
                    $"The check box's focus ring surrounds {edge.Width:0.#} px centred {Off(centre, boxCentre):0.#} px off its box, where Rider's rings the box alone");
                sawBox = true;
            }
            else if (focused is Button button)
            {
                Point buttonCentre = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), dialog)!.Value;
                Assert.True(Math.Abs(edge.Width - button.Bounds.Width) < 0.5 && Off(centre, buttonCentre) < 0.5 && radius == button.CornerRadius.TopLeft && radius > 0,
                    $"'{button.Content}''s focus ring is not centred on it with its corners, as Rider's rounded ring is");
                sawButton = true;
            }
        }
        Assert.True(sawBox && sawButton, "Tab never reached the dialog's check box and a button");
        dialog.Close();
        Ui.Settle();
    }

    /// <summary>A field of one line is one height whatever it says: empty under its placeholder, with a letter typed and with
    /// words of the language typed, in every language Passenger carries, a tool window's filter, a dialog's search, a
    /// form's field and a table's cell alike, so nothing under one moves as a person types (#3110).</summary>
    [AvaloniaFact]
    public void A_field_of_one_line_is_as_high_empty_as_filled_in_every_language()
    {
        List<string> grown = [];
        try
        {
            foreach (string tag in (string[])["en", .. LanguageSetting.Carried.Select(c => c.Name)])
            {
                UiLanguage.Put(UiLanguage.Of(tag, LanguageSetting.Carried)!);
                Words filter = Passenger.App.ToolWindows.ToolWindowWords.FilterProblems;
                string said = filter.Shown;
                (string Kind, TextBox Field)[] fields =
                [
                    ("a tool window's filter", SearchBox.Finding(filter)),
                    ("a dialog's search", SearchBox.Of(filter)),
                    ("a popup's search", SearchBox.InPopup(filter, filter)),
                    ("a form's field", new TextBox { PlaceholderText = said }),
                    ("a table's cell", new TextBox { PlaceholderText = said, Classes = { StyleClasses.Cell } }),
                ];
                StackPanel page = new() { Width = 400 };
                page.Children.AddRange(fields.Select(f => f.Field));
                Window window = new() { Width = 500, Height = 400, Content = page };
                window.Show();
                Ui.Settle();
                double[] empty = [.. fields.Select(f => f.Field.Bounds.Height)];
                foreach (string typed in (string[])["a", said])
                {
                    foreach ((_, TextBox field) in fields)
                    {
                        field.Text = typed;
                    }
                    Ui.Settle();
                    grown.AddRange(fields.Zip(empty).Where(f => Math.Abs(f.First.Field.Bounds.Height - f.Second) > 0.01 || Math.Abs(f.Second - 28) > 0.01)
                        .Select(f => $"{tag}: {f.First.Kind} is {f.Second:0.##} high empty and {f.First.Field.Bounds.Height:0.##} with '{typed}' typed"));
                }
                window.Close();
            }
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
        }
        Assert.True(grown.Count == 0, $"{grown.Count} fields change height as a person types, moving what stands under them:\n{string.Join("\n", grown)}");
    }

    /// <summary>Every control Tab reaches in Settings, on every page, shows it has the keys: the ring round it, or its edge
    /// in the accent as a field's (a text box, a drop-down, a number box), so a person moving by the keys sees where
    /// they are.</summary>
    private static void Every_control_Tab_reaches_shows_the_ring_or_the_accent_edge_while_it_has_the_keys(MainWindow window, SettingsDialog settings)
    {
        Color[] marks = [Brush(window, TokenKeys.Accent), Brush(window, TokenKeys.Focus)];
        HashSet<string> kinds = new(StringComparer.Ordinal);
        List<string> unmarked = [];
        foreach (string page in settings.Pages.ToList())
        {
            settings.Page = page;
            Ui.Settle();
            TextBox search = settings.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible);
            search.Focus();
            Ui.Settle();
            for (int i = 0; i < 80; i++)
            {
                Ui.Press(settings, "TAB");
                if (settings.FocusManager?.GetFocusedElement() is not Control focused || focused == search)
                {
                    break;
                }
                kinds.Add(focused.GetType().Name);
                if (!Ringed(focused) && !AccentEdged(focused, marks))
                {
                    unmarked.Add($"{page}: {focused.GetType().Name} '{focused.GetSelfAndVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => !string.IsNullOrEmpty(t.Text))?.Text}'");
                }
            }
        }
        Assert.True(unmarked.Count == 0, $"These controls have the keys from Tab with nothing drawn to say so, neither the ring nor the accent edge:\n{string.Join("\n", unmarked.Distinct())}");
        Assert.True(new[] { "ComboBox", "CheckBox", "Button", "TextBox" }.All(kinds.Contains), $"Tab reached only {string.Join(", ", kinds)} in Settings");

        static bool Ringed(Control focused) => AdornerLayer.GetAdornerLayer(focused) is { } layer
            && layer.Children.OfType<FocusRing>().Any(r => r.IsVisible && AdornerLayer.GetAdornedElement(r) == focused);

        // A part of another control (a number box's text) shows its edge on that control.
        static bool AccentEdged(Control focused, Color[] marks)
        {
            Control owner = focused.TemplatedParent as Control ?? focused;
            return owner.GetSelfAndVisualDescendants().Any(v => v.IsEffectivelyVisible && v switch
            {
                Border { BorderBrush: ISolidColorBrush edge } border => marks.Contains(edge.Color) && border.BorderThickness != default,
                ContentPresenter { BorderBrush: ISolidColorBrush edge } presenter => marks.Contains(edge.Color) && presenter.BorderThickness != default,
                _ => false,
            });
        }
    }

    private void The_windows_areas_are_told_apart_by_shade_with_a_line_only_where_two_tool_windows_meet(MainWindow window)
    {
        window.OpenFile(project.PathOf("Notes.txt"));
        Assert.True(window.Perform(AppActions.ShowProblems), "Problems did not show");
        Assert.True(window.Perform(AppActions.ShowStructure), "Structure did not show");
        // The editor has the keys, so no tool window's header is marked as having them.
        window.EditorArea.CodeEditor.Focus();
        Ui.Settle();
        Areas(window);
    }

    private static void Areas(MainWindow window)
    {
        Color frame = Brush(window, TokenKeys.Frame);
        Color panel = Brush(window, TokenKeys.Panel);
        Color editor = Brush(window, TokenKeys.Editor_Background);
        Color line = Brush(window, TokenKeys.Divider);

        // The frame one ground with no rule round it; the tool windows a step lighter; the editor a step from both.
        foreach (Border part in window.GetVisualDescendants().OfType<Border>().Where(b => b.IsEffectivelyVisible
            && b.Classes.Any(c => c is StyleClasses.TitleBar or StyleClasses.StripeBar or StyleClasses.TabStrip or StyleClasses.StatusBar)))
        {
            string what = part.Classes.First(c => c is StyleClasses.TitleBar or StyleClasses.StripeBar or StyleClasses.TabStrip or StyleClasses.StatusBar);
            Assert.True(part.BorderThickness == default, $"The {what} has a rule of {part.BorderThickness} along it, where the window's areas are told apart by shade");
            Assert.True(what == "titleBar" || (part.Background is ISolidColorBrush ground && ground.Color == frame),
                $"The {what} is drawn on {(part.Background as ISolidColorBrush)?.Color}, not the frame's ground {frame}, as the stripes, the tabs' strip and the status bar are");
        }
        // The title bar's words and icons in its own colours (white on Passenger's blue), whatever the window's are.
        Border bar = Named<Border>(window, "Toolbar");
        Color[] own = [.. ((string[])["Text", "Icon", "Run", "Debug", "Stop", "HotReload", "BadgeText"]).Select(k => Brush(window, $"Passenger.TitleBar.{k}"))];
        foreach (TextBlock words in bar.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)))
        {
            Assert.True(words.Foreground is ISolidColorBrush ink && own.Contains(ink.Color),
                $"The title bar's '{words.Text}' is drawn {(words.Foreground as ISolidColorBrush)?.Color}, not in the title bar's own colours");
        }
        foreach (PathIcon icon in bar.GetVisualDescendants().OfType<PathIcon>().Where(i => i.IsEffectivelyVisible))
        {
            string where = icon.FindAncestorOfType<Button>() is { } button ? ToolTip.GetTip(button) as string ?? button.Name ?? "a button" : "the bar";
            Assert.True(icon.Foreground is ISolidColorBrush ink && own.Contains(ink.Color),
                $"An icon on the title bar ({where}) is drawn {(icon.Foreground as ISolidColorBrush)?.Color}, not in the title bar's own colours");
        }
        // A greyed widget (its words quieter, or itself disabled) in the bar's quieter words, which WCAG's rule holds on the bar.
        Color quieter = Brush(window, TokenKeys.TitleBar_TextMuted);
        TextBlock configuration = Named<TextBlock>(window, "RunConfigName");
        Button branch = Named<Button>(window, "BranchButton");
        configuration.Classes.Set(StyleClasses.Muted, true);
        branch.IsEnabled = false;
        try
        {
            Ui.Settle();
            foreach (TextBlock greyed in (TextBlock[])[configuration, Named<TextBlock>(window, "BranchName")])
            {
                Assert.True(greyed.Foreground is ISolidColorBrush ink && ink.Color == quieter,
                    $"The greyed '{greyed.Text}' on the title bar is drawn {(greyed.Foreground as ISolidColorBrush)?.Color}, not in its quieter words {quieter}, so it may not read on the bar");
            }
            // Its icon and chevron dim as a disabled tool's icon on the bar does (Stop, with nothing running).
            double dimmed = Named<Button>(window, "StopButton").GetVisualDescendants().OfType<PathIcon>().First().Opacity;
            Assert.True(dimmed < 1 && branch.GetVisualDescendants().OfType<PathIcon>().All(i => i.Opacity == dimmed),
                $"The disabled branch widget's icons stand at {string.Join(", ", branch.GetVisualDescendants().OfType<PathIcon>().Select(i => i.Opacity))}, not dimmed to {dimmed} as a disabled tool's, so it reads as one that acts");
        }
        finally
        {
            configuration.Classes.Set(StyleClasses.Muted, false);
            branch.IsEnabled = true;
            Ui.Settle();
        }
        Assert.True(Step(frame, panel) >= MinimumStep && Step(panel, editor) >= MinimumStep && Step(frame, editor) >= MinimumStep,
            $"The frame ({frame}), the tool windows ({panel}) and the editor ({editor}) are {Step(frame, panel):0.#}, {Step(panel, editor):0.#} and "
            + $"{Step(frame, editor):0.#} apart in lightness, where each must be at least {MinimumStep} apart for a person to tell the areas apart without a rule");

        Rect explorer = Placed(window, Pane(window.ExplorerView));
        Rect structure = Placed(window, Pane(window.DockHost.GetVisualDescendants().OfType<Passenger.App.ToolWindows.StructureView>().First(v => v.IsEffectivelyVisible)));
        Rect problems = Placed(window, Pane(window.DockHost.GetVisualDescendants().OfType<Passenger.App.ToolWindows.ProblemsView>().First(v => v.IsEffectivelyVisible)));
        Rect code = Placed(window, window.EditorArea.CodeEditor);
        Rect status = Placed(window, window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.StatusBar)));
        using Picture picture = new(window);
        // Where two grounds meet, nothing but the two.
        picture.Meets("the left stripe and the Explorer", new Point(explorer.Left, explorer.Top + (explorer.Height * 0.8)), across: true, frame, panel);
        picture.Meets("the Explorer and the editor", new Point(explorer.Right, code.Top + (code.Height * 0.7)), across: true, panel, editor);
        // The caret's line, the file's first, lit across the editor.
        picture.Meets("the tabs' strip and the editor", new Point(code.Right - 60, code.Top), across: false, frame, Brush(window, TokenKeys.Editor_CurrentLine));
        picture.Meets("the editor and Problems", new Point(code.Left + 6, problems.Top), across: false, editor, panel);
        picture.Meets("Problems and the status bar", new Point(problems.Left + (problems.Width * 0.6), status.Top), across: false, panel, frame);
        // Where two tool windows of one ground meet, a line shows the edge.
        picture.Seam("the Explorer and Structure", new Point(explorer.Left + (explorer.Width / 2), structure.Top), panel, line);
        picture.Seam("Structure and Problems", new Point(structure.Left + (structure.Width / 2), problems.Top), panel, line);
    }

    private static void PopupGrounds(MainWindow window)
    {
        SettingsDialog? settings = null;
        try
        {
            Color popup = Brush(window, TokenKeys.Popup);
            Color edge = Brush(window, TokenKeys.PopupBorder);
            Color text = Brush(window, TokenKeys.Text);
            Color field = Brush(window, TokenKeys.Field);
            Color chosenRow = Brush(window, TokenKeys.RowSelected);
            ToggleButton stripe = window.DockHost.GetVisualDescendants().OfType<ToggleButton>().First(b => b.Classes.Contains(StyleClasses.Stripe) && b.IsEffectivelyVisible);
            ToolTip.SetIsOpen(stripe, true);
            Ui.Settle();
            ToolTip tip = window.GetVisualDescendants().OfType<ToolTip>().FirstOrDefault(t => t.IsEffectivelyVisible)
                ?? throw new Xunit.Sdk.XunitException($"The stripe button's tooltip '{ToolTip.GetTip(stripe)}' did not open");
            Assert.True(tip.Background is ISolidColorBrush tipGround && tipGround.Color == popup && tip.BorderBrush is ISolidColorBrush tipEdge && tipEdge.Color == edge
                && tip.Foreground is ISolidColorBrush tipWords && tipWords.Color == text,
                $"A tooltip is drawn on {(tip.Background as ISolidColorBrush)?.Color} with an edge of {(tip.BorderBrush as ISolidColorBrush)?.Color}, "
                + $"where it is the popup's ground ({popup}) and edge ({edge}) with the window's words, not Fluent's greys");
            ToolTip.SetIsOpen(stripe, false);

            settings = window.ShowSettings();
            Ui.Settle();
            ComboBox combo = settings.GetVisualDescendants().OfType<ComboBox>().First(c => c.IsEffectivelyVisible);
            Border ground = combo.GetVisualDescendants().OfType<Border>().First(b => b.Name == "Background");
            Assert.True(ground.Background is ISolidColorBrush comboGround && comboGround.Color == field,
                $"A drop-down is drawn on {(ground.Background as ISolidColorBrush)?.Color}, where a field's ground is {field}");
            TextBox search = settings.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible);
            combo.Focus();
            Ui.Settle();
            Border searchGround = search.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_BorderElement");
            Assert.True(searchGround.Background is ISolidColorBrush searchColour && searchColour.Color == field,
                $"A text field without the keys is drawn on {(searchGround.Background as ISolidColorBrush)?.Color}, where a field's ground is {field}");

            combo.IsDropDownOpen = true;
            Ui.Settle();
            Border list = combo.GetVisualDescendants().OfType<Popup>().First().Child as Border ?? throw new Xunit.Sdk.XunitException("The drop-down's list has no frame");
            Assert.True(list.Background is ISolidColorBrush listGround && listGround.Color == popup && list.BorderBrush is ISolidColorBrush listEdge && listEdge.Color == edge,
                $"A drop-down's list is drawn on {(list.Background as ISolidColorBrush)?.Color} with an edge of {(list.BorderBrush as ISolidColorBrush)?.Color}, "
                + $"where it is the popup's ground ({popup}) and edge ({edge}), as a menu is");
            ComboBoxItem chosen = (ComboBoxItem)combo.ContainerFromIndex(combo.SelectedIndex)!;
            ContentPresenter band = chosen.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
            object? radius = window.TryFindResource(TokenKeys.ControlRadius, window.ActualThemeVariant, out object? found) ? found : null;
            Assert.True(band.Background is ISolidColorBrush row && row.Color == chosenRow && radius is CornerRadius rounded && chosen.CornerRadius == rounded
                && Math.Abs(chosen.Bounds.Height - ListRow.Height) < 0.5 && chosen.Margin.Left > 0,
                $"A drop-down's chosen item is drawn on {(band.Background as ISolidColorBrush)?.Color} with corners of {chosen.CornerRadius}, {chosen.Bounds.Height:0.#} px tall, "
                + $"where it is a list's chosen row ({chosenRow}) on a band inset from the frame with the controls' corners, {ListRow.Height} tall, as a menu's item is");
            combo.IsDropDownOpen = false;
            Ui.Settle();
        }
        finally
        {
            settings?.Close();
            Ui.Settle();
        }
    }

    /// <summary>A toolbar button that cannot run is dimmed in the title bar's own icon colour, whatever colour its action
    /// takes while it can: a disabled Stop reads as unavailable just as a disabled Settings does, under Passenger's own theme,
    /// every theme it carries and every theme of its themes repository, Dark and Light.</summary>
    private static void A_disabled_Stop_is_drawn_as_every_disabled_toolbar_button_under_every_look_dark_and_light(MainWindow window)
    {
        Button stop = Named<Button>(window, "StopButton");
        Button settings = Named<Button>(window, "SettingsButton");
        try
        {
            Assert.False(stop.IsEnabled, "Stop can run with nothing running");
            List<string> unlike = [];
            foreach (string look in (string[])[CarriedThemes.Own, .. CarriedThemes.BuiltInNames, .. CarriedThemes.ThemeNames])
            {
                using IDisposable worn = CarriedThemes.Wearing(look);
                foreach (ThemeVariant variant in (ThemeVariant[])[ThemeVariant.Dark, ThemeVariant.Light])
                {
                    window.RequestedThemeVariant = variant;
                    Ui.Settle();
                    // Greyed anew, as a look that moves the toolbar has each button stand as its action does.
                    settings.IsEnabled = false;
                    Ui.Settle();
                    (Color, double) drawn = Drawn(stop);
                    if (drawn != Drawn(settings))
                    {
                        unlike.Add($"{look} {variant}: Stop is {drawn}, a disabled Settings {Drawn(settings)}");
                    }
                }
            }
            Assert.True(unlike.Count == 0, $"A disabled Stop is not drawn as a disabled toolbar button is, so it reads as one that runs:\n{string.Join("\n", unlike)}");
        }
        finally
        {
            settings.IsEnabled = true;
            window.RequestedThemeVariant = null;
        }

        static (Color, double) Drawn(Button button) => button.Content is PathIcon { Foreground: ISolidColorBrush ink } icon ? (ink.Color, icon.Opacity) : default;
    }

    /// <summary>Passenger's own theme, every theme it carries, every theme of its themes repository and the VS Code colour
    /// themes the tests carry as Passenger makes them, for a rule held of its tokens alone, which costs no window.</summary>
    private static string[] EveryLook => [CarriedThemes.Own, .. CarriedThemes.BuiltInNames, .. CarriedThemes.ThemeNames, .. CarriedThemes.VsCodeNames];

    /// <summary>Holds what each colour is drawn on to WCAG AA, and the words of the theme of high contrast to AAA's 7:1.</summary>
    [Gate]
    [AvaloniaFact]
    public void Text_icons_and_focus_rings_meet_WCAG_AA_on_what_they_are_drawn_on_dark_and_light() => Cases.Each(EveryLook, MeetsWcag);

    /// <summary>Each level's indentation guide, its brackets' colour at <see cref="CodeEditor.QuietGuide"/>, stands apart
    /// from the editor's ground in every look, dark and light, for every level the look gives: quieter than the brackets,
    /// yet as plain as the whitespace shown is meant to be.</summary>
    [AvaloniaFact]
    public void Each_levels_guide_stands_apart_from_the_editors_ground_in_every_look_dark_and_light() => Cases.Each(EveryLook, look =>
    {
        const double Least = 12;
        using IDisposable worn = CarriedThemes.Wearing(look);
        List<string> faint = [];
        foreach (ThemeVariant variant in (ThemeVariant[])[ThemeVariant.Dark, ThemeVariant.Light])
        {
            Color ground = Over(Colours(TokenKeys.Editor_Background, variant)[0], Colours(TokenKeys.Panel, variant)[0]);
            for (int level = 0; level < BraceLevels.InForce; level++)
            {
                Color brace = Colours("Passenger.Syntax." + BraceLevels.Kinds[level], variant)[0];
                double step = Step(Over(Color.FromArgb((byte)Math.Round(brace.A * CodeEditor.QuietGuide), brace.R, brace.G, brace.B), ground), ground);
                if (step < Least)
                {
                    faint.Add($"{variant}: level {level + 1}'s guide is {step:0.0} apart in lightness");
                }
            }
        }
        Assert.True(faint.Count == 0, $"In {look}, guides by level fade into the editor's ground, under {Least} steps of lightness from it, so a block's line can hardly be seen:\n" + string.Join("\n", faint));
    });

    /// <summary>The colour-blind safe palette laid over every look keeps what each state's colour is drawn on as readable as
    /// the look's own colours must be.</summary>
    [AvaloniaFact]
    public void The_colour_blind_safe_palette_over_every_look_meets_WCAG_on_what_it_is_drawn_on_dark_and_light()
    {
        Themes.UseStates(Application.Current!, StatePalette.ColourBlindSafe);
        try
        {
            Cases.Each(EveryLook, MeetsWcag);
        }
        finally
        {
            Themes.UseStates(Application.Current!, StatePalette.Theme);
        }
    }

    /// <summary>With the colour-blind safe palette over every look, passed and failed, added against changed and against in
    /// conflict, and a good and a bad signature stay plainly apart to eyes without red cones or green ones (protanopia,
    /// deuteranopia), as Machado's model sees them, and apart to eyes without blue ones (tritanopia), where Passenger's own
    /// colours for these come as close as 0.02.</summary>
    [AvaloniaFact]
    public void The_colour_blind_safe_palette_over_every_look_keeps_states_apart_to_eyes_without_red_or_green() => Cases.Each(EveryLook, look =>
    {
        (string, string)[] pairs =
        [
            (TokenKeys.Test_Passed, TokenKeys.Test_Failed), (TokenKeys.Vcs_Added, TokenKeys.Vcs_Modified), (TokenKeys.Vcs_Added, TokenKeys.Vcs_Conflict),
            (TokenKeys.Vcs_File_Added, TokenKeys.Vcs_File_Modified),
            (TokenKeys.Vcs_File_Added, TokenKeys.Vcs_File_Conflicted), (TokenKeys.Vcs_Signature_Good, TokenKeys.Vcs_Signature_Bad),
        ];
        Themes.UseStates(Application.Current!, StatePalette.ColourBlindSafe);
        List<string> close = [];
        try
        {
            using IDisposable worn = CarriedThemes.Wearing(look);
            foreach (ThemeVariant variant in (ThemeVariant[])[ThemeVariant.Dark, ThemeVariant.Light])
            {
                foreach ((string name, double[,] matrix) in ColourVision.Kinds)
                {
                    // Red and green are what the palette stands in for; blue cones' loss is rarer and asked less of it.
                    double least = name == "tritanopia" ? 0.05 : 0.08;
                    foreach ((string one, string other) in pairs)
                    {
                        double apart = ColourVision.Apart(ColourVision.Seen(Colours(one, variant)[0], matrix), ColourVision.Seen(Colours(other, variant)[0], matrix));
                        if (apart < least)
                        {
                            close.Add($"{variant}, {name}: {one} and {other} are {apart:0.000} apart, under {least}");
                        }
                    }
                }
            }
        }
        finally
        {
            Themes.UseStates(Application.Current!, StatePalette.Theme);
        }
        Assert.True(close.Count == 0, $"Over {look}, the colour-blind safe palette leaves states a colour-blind eye can hardly tell apart:\n" + string.Join("\n", close));
    });

    private static void MeetsWcag(string look)
    {
        using IDisposable worn = CarriedThemes.Wearing(look);
        // A VS Code theme's edges round its fields are its author's (input.border), so read:Edge holds Passenger's own alone.
        bool own = !look.StartsWith(CarriedThemes.VsCodePrefix, StringComparison.Ordinal);
        double words = look == ThemeSource.HighContrast ? 7 : 4.5;
        List<string> below = [];
        foreach (ThemeVariant variant in (ThemeVariant[])[ThemeVariant.Dark, ThemeVariant.Light])
        {
            foreach (ReadOn pair in ReadOnPairs.Where(p => own || !p.Edge))
            {
                // The fourth to sixth brace colours are held where a theme gives them.
                if (ThemeFiles.Optional.ContainsKey(pair.Fore["Passenger.".Length..]) && !Application.Current!.TryGetResource(pair.Fore, variant, out _))
                {
                    continue;
                }
                Color[] under = Colours(pair.Under, variant);
                Color[] grounds = Colours(pair.Ground, variant);
                // A ground a look gives none of is the one it follows, held as that one is.
                if (Followed(pair.Fore) is null && Followed(pair.Ground) is { } from && grounds.SequenceEqual(Colours(from, variant)))
                {
                    continue;
                }
                double worst = pair.Apart
                    ? (from f in Colours(pair.Fore, variant) from g in grounds from u in under select Step(Over(f, Over(g, u)), Over(g, u))).Min()
                    : (from f in Colours(pair.Fore, variant) from g in grounds from u in under select Ratio(f, Over(g, u))).Min();
                double least = pair.Least == 4.5 ? words : pair.Least;
                if (worst < least)
                {
                    below.Add(pair.Apart ? $"{variant}: {pair.Fore} on {pair.Ground} is {worst:0.0} apart in lightness, under {least}" : $"{variant}: {pair.Fore} on {pair.Ground} is {worst:0.00}:1, under {least}:1");
                }
            }
        }
        Assert.True(below.Count == 0, $"In {look}, {below.Count} pairs fall below WCAG {(words > 4.5 ? "AAA" : "AA")}, so what they draw is hard to read or to find (text {words}:1, icons, focus rings, the caret and a field's edge 3:1, a tag's ground {MinimumStep} steps of lightness from its row's):\n" + string.Join("\n", below));
    }

    /// <summary>The colour whose value one takes where a theme gives it none; null for one that follows no other.</summary>
    private static string? Followed(string key) => ThemeFiles.Follows.FirstOrDefault(f => $"Passenger.{f.Token}" == key).From is { } from ? $"Passenger.{from}" : null;

    /// <summary>Passenger's themes repository and the source Passenger carries read whole: each theme an index lists reads
    /// with no problem, named as its file, giving every token Tokens.axaml gives in Dark and Light but those a theme may leave out, and each code colour
    /// scheme every colour of the code but the editor's ground, and no other; the source Passenger carries lists the themes
    /// it names (<see cref="ThemeSource.Carried"/>), Passenger's own theme being Tokens.axaml.</summary>
    [Gate]
    [AvaloniaFact]
    public void Every_theme_of_the_repository_reads_whole_and_gives_every_colour_in_Dark_and_Light_and_the_code_colour_scheme_only_the_codes()
    {
        ResourceDictionary passenger = Dictionary("Tokens.axaml");
        Assert.Equal(Keys(passenger, ThemeVariant.Dark), Keys(passenger, ThemeVariant.Light));
        string[] keys = Named(Keys(passenger, ThemeVariant.Dark));
        string[] shapes = [.. Named(passenger.Keys).Order(StringComparer.Ordinal)];
        ThemeRead<ThemeIndex> builtIn = BuiltInThemes.Index;
        Assert.True(builtIn.Read is { CodeColours: [] } && builtIn.Problems.Count == 0, $"The built-in source does not read whole: {builtIn.Refused}");
        Assert.Equal([.. CarriedThemes.BuiltInNames.Select(n => $"{n}.json")], builtIn.Read.Themes);
        ThemeRead<ThemeIndex> index = CarriedThemes.Index;
        Assert.True(index.Read is not null && index.Problems.Count == 0, $"The themes repository's index does not read whole: {index.Refused}{string.Join("\n", index.Problems)}");
        Assert.Equal([.. ThemeSource.FormerlyCarried.Select(n => $"{n}.json")], index.Read.Themes);
        Assert.Equal([$"{ThemeSource.FormerScheme}.json"], index.Read.CodeColours);
        List<(string, ResourceDictionary)> files = [("Tokens.axaml", passenger)];
        foreach (string look in (string[])[.. CarriedThemes.BuiltInNames, .. CarriedThemes.ThemeNames])
        {
            ThemeRead<ThemeFile> read = CarriedThemes.ReadTheme(look);
            Assert.True(read.Read is not null && read.Problems.Count == 0 && read.Read.Name == look,
                $"{look}.json does not read whole as {look}, so choosing {look} would fail: {read.Refused}{string.Join("\n", read.Problems)}");
            // A theme laid over a VS Code theme gives its colours through its base.
            ResourceDictionary theme = ThemeResources.Dictionary(CarriedThemes.Theme(look)!);
            files.Add(($"{look}.json", theme));
            // A theme over a VS Code theme gives its base's colours for both.
            string[] Given(ThemeVariant variant) => [.. Named(theme.Keys).Where(k => !shapes.Contains(k))
                .Concat(theme.ThemeDictionaries.TryGetValue(variant, out IThemeVariantProvider? held) ? Named(((ResourceDictionary)held).Keys) : []).Distinct().Order(StringComparer.Ordinal)];
            Assert.True(keys.SequenceEqual(Given(ThemeVariant.Dark)) && keys.SequenceEqual(Given(ThemeVariant.Light)),
                $"{look} does not give every colour Tokens.axaml gives, in Dark and Light, and no other: a colour it lacks shows Passenger's own under it");
            Assert.True(shapes.SequenceEqual(Named(theme.Keys).Where(k => !keys.Contains(k)).Order(StringComparer.Ordinal)), $"{look} does not give every shape Tokens.axaml gives");
        }
        foreach (string choice in index.Read.CodeColours.Select(Path.GetFileNameWithoutExtension).OfType<string>())
        {
            ThemeRead<ThemeFile> read = CarriedThemes.ReadScheme(choice);
            Assert.True(read.Read is not null && read.Problems.Count == 0 && read.Read.Name == choice,
                $"{choice}.json does not read whole as {choice}, so choosing it would fail: {read.Refused}{string.Join("\n", read.Problems)}");
            ResourceDictionary scheme = ThemeResources.Dictionary(read.Read);
            files.Add(($"{choice}.json", scheme));
            // The code's colours, which the scheme gives in the theme's place; the editor's ground, gutter and cards stay the theme's.
            string[] code = [.. keys.Where(k => (k.StartsWith("Passenger.Editor.", StringComparison.Ordinal) && k is not (TokenKeys.Editor_Background or TokenKeys.Editor_Gutter or TokenKeys.Editor_PopupBorder))
                || k.StartsWith("Passenger.Syntax.", StringComparison.Ordinal) || k.StartsWith("Passenger.SyntaxStyle.", StringComparison.Ordinal) || k.StartsWith("Passenger.Diff.", StringComparison.Ordinal))];
            Assert.Equal(code, Keys(scheme, ThemeVariant.Dark));
            Assert.Equal(code, Keys(scheme, ThemeVariant.Light));
            Assert.Empty(scheme.Keys);
        }
        // A theme is tokens alone: Fluent's own keys are FluentKeys.axaml's, once for every theme.
        foreach ((string file, ResourceDictionary theme) in files)
        {
            string[] others = [.. theme.Keys.Concat(theme.ThemeDictionaries.Values.SelectMany(v => ((ResourceDictionary)v).Keys)).Select(k => k.ToString()!)
                .Where(k => !k.StartsWith("Passenger.", StringComparison.Ordinal)).Distinct().Order(StringComparer.Ordinal)];
            Assert.True(others.Length == 0, $"{file} gives {string.Join(", ", others)}, which are not Passenger's tokens: name Fluent's keys once for every theme in FluentKeys.axaml");
        }

        // The tokens a theme must give: Passenger's but those it may leave out (ThemeFiles.Optional).
        static string[] Named(IEnumerable<object> held) => [.. held.Select(k => k.ToString()!).Where(k => k.StartsWith("Passenger.", StringComparison.Ordinal) && !ThemeFiles.Optional.ContainsKey(k["Passenger.".Length..]))];
    }

    /// <summary>Every colour, brush and corner Fluent gives is the look's own token in either look, Dark and Light
    /// (FluentKeys.axaml), so a control left to Fluent never shows another theme's colours or Fluent's greys. A key is left
    /// to Fluent only by the reasons below; an Avalonia update that adds one fails here until it is mapped.</summary>
    [Gate]
    [AvaloniaFact]
    public void Every_colour_and_corner_Fluent_gives_is_the_looks_own_token_dark_and_light()
    {
        Application app = Application.Current!;
        FluentTheme fluent = app.Styles.OfType<FluentTheme>().Single();
        HashSet<string> keys = new(StringComparer.Ordinal);
        KeysOf(fluent.Resources, keys);
        foreach (Styles child in ((IEnumerable<IStyle>)fluent).OfType<Styles>())
        {
            KeysOf(child.Resources, keys);
        }
        string source = UiSource();
        List<string> unmapped = [];
        List<string> wrong = [];
        List<string> mapped = [];
        foreach (string key in keys.Order(StringComparer.Ordinal))
        {
            object? dark = fluent.TryGetResource(key, ThemeVariant.Dark, out object? d) ? d : null;
            object? light = fluent.TryGetResource(key, ThemeVariant.Light, out object? l) ? l : null;
            if (!Painted(dark) && !Painted(light))
            {
                continue;
            }
            if (Clear(dark) && Clear(light))
            {
                continue;
            }
            if (LeftToFluent(key, dark ?? light, source) is { } why)
            {
                Assert.True(!why.StartsWith('!'), $"{key} is left to Fluent, but {why[1..]}");
                continue;
            }
            if (!FluentKeys.Tokens.TryGetValue(key, out string? token))
            {
                unmapped.Add(key);
                continue;
            }
            mapped.Add(key);
        }
        Assert.True(unmapped.Count == 0, $"Fluent gives {unmapped.Count} keys Passenger's controls can reach that no theme answers for, each showing Fluent's own colour "
            + $"under every look: name each in FluentKeys.axaml as the token it is, or say in this test why no control of Passenger's reads it:\n{string.Join("\n", unmapped)}");
        foreach (string look in (string[])[CarriedThemes.Own, .. CarriedThemes.BuiltInNames, .. CarriedThemes.ThemeNames])
        {
            using IDisposable worn = CarriedThemes.Wearing(look);
            foreach (ThemeVariant variant in (ThemeVariant[])[ThemeVariant.Dark, ThemeVariant.Light])
            {
                foreach ((string key, string token) in FluentKeys.Tokens)
                {
                    bool has = app.TryGetResource(token, variant, out object? own);
                    if (!has || !app.TryGetResource(key, variant, out object? found) || !ReferenceEquals(found, own))
                    {
                        wrong.Add($"{look} {variant}: {key} is not {token}{(has ? "" : ", which the look lacks")}");
                    }
                }
            }
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} of Fluent's keys are not the look's own token:\n{string.Join("\n", wrong)}");
        string[] stale = [.. FluentKeys.Tokens.Keys.Where(k => !keys.Contains(k)).Order(StringComparer.Ordinal)];
        Assert.True(stale.Length == 0, $"FluentKeys.axaml names {string.Join(", ", stale)}, which Fluent no longer gives");
    }

    /// <summary>Why a key Fluent gives is left to it, or null when a control of Passenger's can reach it; a reason that
    /// does not hold starts with '!'.</summary>
    private static string? LeftToFluent(string key, object? value, string source)
    {
        // Fluent's palette colours, read only into its own brushes: nothing of Passenger's asks for a colour by name.
        if (value is Color)
        {
            return Regex.IsMatch(source, $@"\b{key}\b") ? $"!Passenger's source reads {key}, a colour Fluent's palette gives" : "a palette colour";
        }
        // ControlThemes.axaml's scrollbar is Passenger's whole, so Fluent's scrollbar keys are never read.
        if (key.StartsWith("ScrollBar", StringComparison.Ordinal))
        {
            Application.Current!.TryGetResource(typeof(ScrollBar), null, out object? ours);
            FluentTheme fluent = Application.Current.Styles.OfType<FluentTheme>().Single();
            fluent.TryGetResource(typeof(ScrollBar), null, out object? theirs);
            return ReferenceEquals(ours, theirs) ? "!the scrollbar's control theme is Fluent's, not ControlThemes.axaml's" : "Passenger's own scrollbar";
        }
        // Fluent's Button.accent alone reads these; Passenger's emphasised button is Button.primary (Shell.axaml).
        if (key.StartsWith("AccentButton", StringComparison.Ordinal))
        {
            return Regex.IsMatch(source, "\"accent\"") ? "!a control of Passenger's takes Fluent's accent class" : "Fluent's accent button";
        }
        // Controls Passenger never shows: none of its windows names one.
        foreach ((string prefix, string[] controls) in Unshown)
        {
            if (key.StartsWith(prefix, StringComparison.Ordinal))
            {
                // A role a control is met by to a screen reader is no control of that name.
                string? shown = controls.FirstOrDefault(c => Regex.IsMatch(source, $@"(?<!AutomationControlType\.)\b{c}\b"));
                return shown is null ? $"no {controls[0]}" : $"!Passenger shows a {shown}, whose {prefix} keys must be named in FluentKeys.axaml";
            }
        }
        return null;
    }

    private static readonly (string Prefix, string[] Controls)[] Unshown =
    [
        ("AutoCompleteBox", ["AutoCompleteBox"]),
        ("Calendar", ["Calendar", "CalendarDatePicker"]),
        ("DatePicker", ["DatePicker", "CalendarDatePicker"]),
        ("TimePicker", ["TimePicker"]),
        ("DateTime", ["DatePicker", "TimePicker"]),
        ("ToggleSwitch", ["ToggleSwitch"]),
        ("Slider", ["Slider"]),
        ("TreeView", ["TreeView", "TreeViewItem"]),
        ("TabItem", ["TabItem", "TabControl"]),
        ("TabControl", ["TabControl"]),
        ("TabbedPage", ["TabbedPage"]),
        ("SplitButton", ["SplitButton", "ToggleSplitButton"]),
        ("SplitView", ["SplitView"]),
        ("HyperlinkButton", ["HyperlinkButton"]),
        ("HyperlinkVisited", ["HyperlinkButton"]),
        ("Expander", ["Expander"]),
        ("GroupBox", ["GroupBox"]),
        ("NotificationCard", ["NotificationCard", "WindowNotificationManager"]),
        ("PipsPager", ["PipsPager"]),
        ("TableView", ["TableView"]),
        ("RefreshVisualizer", ["RefreshContainer", "RefreshVisualizer"]),
        ("NavigationBar", ["NavigationPage", "DrawerPage"]),
        ("NavigationControl", ["NavigationPage", "DrawerPage"]),
        ("Flyout", ["Flyout", "FlyoutPresenter"]),
    ];

    private static bool Painted(object? value) => value is Color or IBrush or CornerRadius;

    private static bool Clear(object? value) => value is ISolidColorBrush { Color.A: 0 } or Color { A: 0 };

    private static void KeysOf(IResourceProvider provider, HashSet<string> keys)
    {
        if (provider is ResourceInclude include)
        {
            KeysOf(include.Loaded, keys);
            return;
        }
        if (provider is IResourceDictionary dictionary)
        {
            keys.UnionWith(dictionary.Keys.OfType<string>());
            foreach (IThemeVariantProvider variant in dictionary.ThemeDictionaries.Values)
            {
                KeysOf(variant, keys);
            }
            foreach (IResourceProvider merged in dictionary.MergedDictionaries)
            {
                KeysOf(merged, keys);
            }
        }
    }

    /// <summary>Every theme key and icon the code names (TokenKeys and IconKeys, a literal still shaped like one in C#, a
    /// resource in XAML) is one the app's resources give, dark and light: a misspelt or missing one finds nothing, drawn as
    /// nothing (Transparent, no icon) with no error. A literal of that shape naming something else (a project's assembly, a
    /// diagnostic's source) is passed over; a key made at run time ($"Icon.{kind}") is its own code's to check. An icon is
    /// named in XAML as a dynamic resource, which a theme's own icon of its key replaces.</summary>
    [Gate]
    [AvaloniaFact]
    public void Every_theme_key_and_icon_the_code_names_is_one_the_resources_give_dark_and_light()
    {
        Application app = Application.Current!;
        Regex literal = new(@"""((?:Passenger|Icon)(?:\.[A-Z][A-Za-z0-9]*)+)""");
        Regex resource = new(@"\{(?:DynamicResource|StaticResource)\s+((?:Passenger|Icon)\.[\w.]+)\}");
        string root = Passenger.Tests.Debugging.Helpers.Debuggees.Root;
        List<string> missing = [];
        List<string> held = [];
        int named = 0;
        foreach (System.Reflection.FieldInfo key in typeof(TokenKeys).GetFields().Concat(typeof(IconKeys).GetFields()))
        {
            named++;
            string value = (string)key.GetRawConstantValue()!;
            if (!app.TryGetResource(value, ThemeVariant.Dark, out _) || !app.TryGetResource(value, ThemeVariant.Light, out _))
            {
                missing.Add($"{key.DeclaringType!.Name}.{key.Name}: {value}");
            }
        }
        foreach ((string path, string text) in UiFiles(theme: true))
        {
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }
                foreach (Match match in (path.EndsWith(".cs", StringComparison.Ordinal) ? literal : resource).Matches(line))
                {
                    string key = match.Groups[1].Value;
                    // An assembly or a type of it, or a diagnostic's source, shaped like a key but none.
                    if (Assembly(key) || line.Contains("DiagnosticSource", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    named++;
                    if (!app.TryGetResource(key, ThemeVariant.Dark, out _) || !app.TryGetResource(key, ThemeVariant.Light, out _))
                    {
                        missing.Add($"{path}:{i + 1}: {key}");
                    }
                    // A theme may give an icon of its own, which a control resolving its key once never takes.
                    if (match.Value.StartsWith("{StaticResource Icon.", StringComparison.Ordinal))
                    {
                        held.Add($"{path}:{i + 1}: {key}");
                    }
                }
            }
        }
        Assert.True(named > 500, $"Only {named} keys were found named in the code: the search no longer reads it");
        Assert.True(missing.Count == 0, $"{missing.Count} keys the code names are no resource, dark or light, so what reads them draws nothing: give each in "
            + $"the theme (Tokens.axaml and every look, or Icons.axaml) or name the one that is there:\n{string.Join("\n", missing)}");
        Assert.True(held.Count == 0, $"{held.Count} icons are named as static resources, so a theme's own icon for them never shows: name each as a DynamicResource:\n{string.Join("\n", held)}");

        bool Assembly(string name) => Enumerable.Range(2, name.Count(c => c == '.')).Any(parts =>
            Directory.Exists(Path.Combine(root, "src", string.Join('.', name.Split('.').Take(parts)))));
    }

    /// <summary>A message that sends a person to Settings names a page the dialog lists, as the dialog names it: through
    /// SettingsDialog.PlaceOf (a page's place, or a row's on it) or PlaceOfPage (its English), given one of the dialog's page
    /// constants, so its path is the tree's. Words written after "Settings |" by hand, or a page the dialog does not list,
    /// fail here, naming the line.</summary>
    private static void Every_message_that_sends_a_person_to_Settings_names_a_page_the_dialog_lists(IReadOnlyList<string> pages)
    {
        Regex byHand = new(@"\bSettings \|(?!\|)");
        Regex placed = new(@"\b(?:SettingsDialog\.PlaceOf|PlaceOfPage)\(\s*(?:SettingsDialog\.)?([\w.]+?)\s*[,)]");
        List<string> found = [];
        int named = 0;
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal)))
        {
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal) || lines[i].Contains("static string PlaceOfPage(string page)", StringComparison.Ordinal))
                {
                    continue;
                }
                if (byHand.IsMatch(lines[i]))
                {
                    found.Add($"{path}:{i + 1}: a Settings page named by hand");
                }
                foreach (Match place in placed.Matches(lines[i]))
                {
                    named++;
                    // A declared setting's row names the page it is on, which the dialog lists as it makes the row.
                    if (place.Groups[1].Value is "Row.Page" or "row.Page" && (path.EndsWith("Setting.cs", StringComparison.Ordinal) || path.EndsWith("EditorConfigKnown.cs", StringComparison.Ordinal)
                        || path.EndsWith("MainWindow.Questions.cs", StringComparison.Ordinal)))
                    {
                        continue;
                    }
                    string? page = typeof(SettingsDialog).GetField(place.Groups[1].Value, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                        is { IsLiteral: true } constant ? constant.GetRawConstantValue() as string : null;
                    if (page is null || !pages.Contains(page))
                    {
                        found.Add($"{path}:{i + 1}: {place.Value} names {(page is null ? "none of the dialog's page constants" : $"'{page}', a page the dialog does not list")}");
                    }
                }
            }
        }
        Assert.True(named >= 4, $"Only {named} messages were found naming a Settings page: the search no longer reads them");
        Assert.True(found.Count == 0, $"{found.Count} messages send a person to a place in Settings that may not be there: name the page with "
            + $"SettingsDialog.PlaceOfPage and the dialog's constant for it, one of {string.Join(", ", pages)}:\n{string.Join("\n", found)}");
    }

    /// <summary>Every page of Settings, scrolled to its end, keeps the one room between its last row and the footer's bar
    /// (SettingsDialog.Edge), whatever the row is: an option's, a setup the dialog builds, a table or a page's own list.
    /// The dialog stands at its least height, so every page of more than a few rows scrolls.</summary>
    private static void Every_settings_page_ends_the_same_room_above_the_footer(SettingsDialog settings)
    {
        settings.Height = settings.MinHeight;
        Ui.Settle();
        ScrollViewer rows = settings.Rows;
        List<string> scrolled = [];
        List<string> off = [];
        foreach (string page in settings.Pages.ToList())
        {
            settings.Page = page;
            Ui.Settle();
            rows.Offset = new Vector(0, Math.Max(0, rows.Extent.Height - rows.Viewport.Height));
            Ui.Settle();
            Control last = ((Panel)rows.Content!).Children.Last(row => row.IsVisible);
            double room = rows.Bounds.Height - last.TranslatePoint(new Point(0, last.Bounds.Height), rows)!.Value.Y;
            bool scrolls = rows.Extent.Height > rows.Viewport.Height + 0.5;
            if (scrolls)
            {
                scrolled.Add(page);
            }
            // A page with room to spare ends further from the bar; one that scrolls ends exactly the page's room above it.
            if (scrolls ? Math.Abs(room - SettingsDialog.Edge) > 0.5 : room < SettingsDialog.Edge - 0.5)
            {
                off.Add($"{page}: {room:0.#} under its last row, a {last.GetType().Name}");
            }
        }
        Assert.True(scrolled.Count >= 10 && scrolled.Contains(SettingsDialog.AgentsPage) && scrolled.Contains(SettingsDialog.KeymapPage),
            $"Only {scrolled.Count} pages of Settings scroll in a dialog {settings.Bounds.Height:0} high ({string.Join(", ", scrolled)}), so their ends are not looked at");
        Assert.True(off.Count == 0, $"These pages of Settings, scrolled to their end, keep another room than {SettingsDialog.Edge:0} between their last row and the "
            + $"footer's bar, so a row stands flush against the bar, or further from it than the other pages' do: every page's rows go in the dialog's "
            + $"one panel (SettingsDialog.Rows), whose margin keeps the room:\n{string.Join("\n", off)}");
    }

    /// <summary>Words a person reads that wrap are WrappingWords, breaking only between words and ending one wider than their
    /// room in an ellipsis, whole in its tip, where Avalonia's TextBlock breaks it inside: Wrap or WrapWithOverflow given in
    /// code to any control but a field, SelectableWords and WrappingWords, or in XAML to any but a field, fails, naming its
    /// line, as does a control Passenger shows whose template lays the words it is given in a TextBlock that wraps, or a check
    /// box's or radio button's in any but WrappingWords (#2470, #2472). Code shown to read (the code class) shows whole.</summary>
    [AvaloniaFact]
    public void Every_wrapping_words_are_WrappingWords()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        Dictionary<string, Type[]> types = StyledTypes();
        Regex wraps = new(@"\bTextWrapping\.(?:Wrap|WrapWithOverflow)\b");
        // A control whose own wrapping is for what it holds: a field's typed text, words to select, and the wrapping words.
        bool OwnWrapping(string? type) => type is not null && types.TryGetValue(type, out Type[]? kinds)
            && kinds.All(t => typeof(TextBox).IsAssignableFrom(t) || typeof(SelectableTextBlock).IsAssignableFrom(t) || t == typeof(WrappingWords));
        SortedSet<string> found = new(StringComparer.Ordinal);
        int read = 0;
        foreach ((string path, string text, Syntax.CompilationUnitSyntax? root) in UiParsed(theme: true))
        {
            if (root is null)
            {
                foreach (Match given in Regex.Matches(text, @"<(?:\w+:)?(\w+)\b[^>]*\bTextWrapping=""(?:Wrap|WrapWithOverflow)"""))
                {
                    read++;
                    if (given.Groups[1].Value != nameof(TextBox))
                    {
                        found.Add($"{path}:{LineOf(text, given.Index)}: a {given.Groups[1].Value} wraps");
                    }
                }
                foreach (Match style in Regex.Matches(text, @"<Style\s[^>]*Selector=""([^""]*)""[^>]*>((?:(?!</?Style\b).)*)", RegexOptions.Singleline))
                {
                    if (Regex.IsMatch(style.Groups[2].Value, @"<Setter\s+Property=""TextWrapping""\s+Value=""(?:Wrap|WrapWithOverflow)"""))
                    {
                        read++;
                        if (!Regex.IsMatch(style.Groups[1].Value, @"(?:^|[\s>/])TextBox\b[^\s>/]*$"))
                        {
                            found.Add($"{path}:{LineOf(text, style.Index)}: {style.Groups[1].Value} wraps");
                        }
                    }
                }
                continue;
            }
            Dictionary<string, HashSet<string>> declared = DeclaredTypes(root);
            foreach (Syntax.AssignmentExpressionSyntax set in root.DescendantNodes().OfType<Syntax.AssignmentExpressionSyntax>())
            {
                if (!wraps.IsMatch(set.Right.ToString()))
                {
                    continue;
                }
                Syntax.BaseObjectCreationExpressionSyntax? made = (set.Parent as Syntax.InitializerExpressionSyntax)?.Parent as Syntax.BaseObjectCreationExpressionSyntax;
                string? type;
                if (set.Left is Syntax.IdentifierNameSyntax { Identifier.ValueText: nameof(TextBlock.TextWrapping) })
                {
                    type = made is not null ? MadeType(made) : OwnerType(null, set, declared);
                }
                else if (set.Left is Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(TextBlock.TextWrapping) } member)
                {
                    type = OwnerType(member.Expression, set, declared);
                }
                else
                {
                    continue;
                }
                read++;
                bool code = made?.Initializer?.Expressions.OfType<Syntax.AssignmentExpressionSyntax>().Any(a => a is { Left: Syntax.IdentifierNameSyntax { Identifier.ValueText: "Classes" }, Right: Syntax.InitializerExpressionSyntax classes }
                    && classes.Expressions.Any(c => c is Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax { Identifier.ValueText: nameof(StyleClasses) }, Name.Identifier.ValueText: nameof(StyleClasses.Code) })) == true;
                if (!OwnWrapping(type) && !code)
                {
                    int line = set.GetLocation().GetLineSpan().StartLinePosition.Line;
                    found.Add($"{path}:{line + 1}: {(type is null ? "a control of a type not read" : $"a {type}")} wraps: {set.SyntaxTree.GetText(token).Lines[line].ToString().Trim()}");
                }
            }
        }
        Assert.True(read > 10, $"Only {read} controls given wrapping were read: the search no longer finds them");
        string[] laid = TemplatesWords(found);
        Assert.True(laid.Length > 5, $"Only {laid.Length} of Avalonia's controls laid out words given them ({string.Join(", ", laid)}): the search no longer finds them");
        Assert.True(found.Count == 0, $"{found.Count} controls wrap words as Avalonia's TextBlock does, breaking a word wider than its line inside it: make the words "
            + $"each holds a WrappingWords, which breaks only between words and ends a word too wide in an ellipsis, whole in its tip:\n{string.Join("\n", found)}");
    }

    /// <summary>Each of Avalonia's controls Passenger's source names that takes words as its content or header, made with
    /// words wider than a narrow room and laid out as its theme's compiled template lays them; one laying them in a TextBlock
    /// that wraps is added to <paramref name="found"/>, as is a check box or radio button laying them in any but WrappingWords.
    /// A tip's words wrap at their parts (TrimmedTip.Parted) and stay a tip's. Answers the controls that laid them out.</summary>
    private static string[] TemplatesWords(SortedSet<string> found)
    {
        const string Said = "Words a person reads, given a control whose template lays them out in a narrow room";
        string source = UiSource();
        StackPanel room = new() { Width = 120 };
        List<(Type Type, Control Made)> made = [];
        foreach (Type type in typeof(ContentControl).Assembly.GetExportedTypes().Where(t => typeof(TemplatedControl).IsAssignableFrom(t) && !t.IsAbstract
            && !t.ContainsGenericParameters && !typeof(TopLevel).IsAssignableFrom(t) && t != typeof(ToolTip) && t.GetConstructor(Type.EmptyTypes) is not null
            && Regex.IsMatch(source, $@"\b{t.Name}\b")).OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            AvaloniaProperty[] given = [.. AvaloniaPropertyRegistry.Instance.GetRegistered(type).Where(p => p.Name is "Content" or "Header" && p.PropertyType == typeof(object))];
            if (given.Length == 0)
            {
                continue;
            }
            Control control = (Control)Activator.CreateInstance(type)!;
            foreach (AvaloniaProperty property in given)
            {
                control.SetValue(property, Said);
            }
            room.Children.Add(control);
            made.Add((type, control));
        }
        Window window = new() { Width = 400, Height = 400, Content = new ScrollViewer { Content = room } };
        try
        {
            window.Show();
            Ui.Settle();
            List<string> laid = [];
            foreach ((Type type, Control control) in made)
            {
                TextBlock[] words = [.. control.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == Said)];
                if (words.Length > 0)
                {
                    laid.Add(type.Name);
                }
                foreach (TextBlock wrapping in words.Where(t => t.TextWrapping != TextWrapping.NoWrap && t is not WrappingWords and not SelectableTextBlock))
                {
                    found.Add($"Avalonia's {type.Name} lays the words it is given in a {wrapping.GetType().Name} that wraps ({wrapping.TextWrapping}), as its template's TextWrapping reaches it");
                }
                if (control is CheckBox or RadioButton && (words.Length == 0 || words.Any(t => t is not WrappingWords)))
                {
                    found.Add($"A {type.Name}'s words are {(words.Length == 0 ? "laid out in no TextBlock" : $"a {words[0].GetType().Name}")}, not WrappingWords");
                }
            }
            Assert.True(made.Any(m => m.Type == typeof(CheckBox)) && made.Any(m => m.Type == typeof(RadioButton)),
                $"No check box or radio button was given words among {string.Join(", ", made.Select(m => m.Type.Name))}: the search no longer finds them");
            return [.. laid];
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Words are shown as written, a name's underscores too, since Passenger gives no access keys: every kind of
    /// control that holds words (a button's, a check box's, a menu item's, a tab's, a label's, a group's header), made with
    /// a file's names under the window's theme, draws them whole, and no code makes access-key text of its own; a kind that
    /// takes an underscore for an access key's mark fails here, naming what it drew.</summary>
    [AvaloniaFact]
    public void Every_control_draws_a_names_underscores_never_taking_one_for_an_access_keys_mark()
    {
        const string name = "test_spinner.gd __init__.py";
        StackPanel panel = new();
        Window window = new() { Width = 900, Height = 900, Content = new ScrollViewer { Content = panel } };
        List<(string Kind, Control Made)> made = [];
        foreach (Type kind in typeof(Control).Assembly.GetExportedTypes().Where(Holds).OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            Control control = (Control)Activator.CreateInstance(kind)!;
            switch (control)
            {
                case HeaderedContentControl headed:
                    (headed.Header, headed.Content) = (name, name);
                    break;
                case ContentControl content:
                    content.Content = name;
                    break;
                case HeaderedItemsControl headed:
                    headed.Header = name;
                    break;
                case HeaderedSelectingItemsControl headed:
                    headed.Header = name;
                    break;
            }
            panel.Children.Add(control switch
            {
                MenuItem item => new Menu { Items = { item } },
                TabItem tab => new TabControl { Items = { tab } },
                _ => control,
            });
            made.Add((kind.Name, control));
        }
        window.Show();
        try
        {
            Ui.Settle();
            List<string> taken = [];
            List<string> shown = [];
            foreach ((string kind, Control control) in made)
            {
                TextBlock[] words = [.. control.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == name)];
                if (words.Length > 0)
                {
                    shown.Add(kind);
                }
                taken.AddRange(words.Where(t => t is AccessText || Ui.Drawn(t) != name).Select(t => $"{kind} draws '{Ui.Drawn(t)}'"));
            }
            Assert.True(taken.Count == 0, $"{taken.Count} kinds of control take a name's underscore for an access key's mark, so the name loses it: "
                + $"Shell.axaml's ContentPresenter style shows words as written:\n{string.Join("\n", taken)}");
            string[] unseen = [.. ((string[])["Button", "CheckBox", "Label", "MenuItem", "RadioButton", "SplitButton", "TabItem", "ToggleButton"]).Except(shown)];
            Assert.True(unseen.Length == 0, $"{string.Join(", ", unseen)} showed none of the words given them: the rule no longer reads them");
        }
        finally
        {
            window.Close();
        }

        Regex own = new(@"\bnew\s+AccessText\b|<AccessText\b|\bRecognizesAccessKey\b");
        string[] found = [.. UiFiles(theme: true).SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => own.IsMatch(l.Text) && !(l.Path.EndsWith("Theme/Shell.axaml", StringComparison.Ordinal) && l.Text.Contains("Property=\"RecognizesAccessKey\" Value=\"False\"", StringComparison.Ordinal)))
            .Select(l => $"{l.Path}:{l.Line}")];
        Assert.True(found.Length == 0, $"{found.Length} places make access-key text, which takes a name's underscore for an access key's mark: show words in a TextBlock:\n{string.Join("\n", found)}");

        // A public kind of control that holds words of its own, made alone (a window and a list's rows aside).
        static bool Holds(Type kind) => !kind.IsAbstract && kind.GetConstructor(Type.EmptyTypes) is not null
            && (typeof(ContentControl).IsAssignableFrom(kind) || typeof(HeaderedItemsControl).IsAssignableFrom(kind) || typeof(HeaderedSelectingItemsControl).IsAssignableFrom(kind))
            && !typeof(TopLevel).IsAssignableFrom(kind) && !typeof(ListBoxItem).IsAssignableFrom(kind) && !typeof(TreeViewItem).IsAssignableFrom(kind);
    }

    private static double Step(Color one, Color other) => Math.Abs(Lightness(one) - Lightness(other));

    private static double Lightness(Color colour)
    {
        double y = Luminance(colour);
        return y > 216.0 / 24389 ? (116 * Math.Cbrt(y)) - 16 : y * 24389 / 27;
    }

    private static double Luminance(Color colour)
    {
        static double Channel(byte value) => value / 255.0 <= 0.04045 ? value / 255.0 / 12.92 : Math.Pow(((value / 255.0) + 0.055) / 1.055, 2.4);
        return (0.2126 * Channel(colour.R)) + (0.7152 * Channel(colour.G)) + (0.0722 * Channel(colour.B));
    }

    private static double Ratio(Color fore, Color ground)
    {
        double a = Luminance(Over(fore, ground));
        double b = Luminance(ground);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static Color Over(Color fore, Color ground)
    {
        double a = fore.A / 255.0;
        byte Mix(byte f, byte g) => (byte)Math.Round((f * a) + (g * (1 - a)));
        return Color.FromRgb(Mix(fore.R, ground.R), Mix(fore.G, ground.G), Mix(fore.B, ground.B));
    }

    /// <summary>A token's colours in a theme variant, its opacity in their alpha: one, or a gradient's every stop.</summary>
    private static Color[] Colours(string key, ThemeVariant variant)
    {
        if (!Application.Current!.TryGetResource(key, variant, out object? found))
        {
            throw new Xunit.Sdk.XunitException($"The theme has no {key} in {variant}");
        }
        return found switch
        {
            ISolidColorBrush solid => [Color.FromArgb((byte)Math.Round(solid.Color.A * solid.Opacity), solid.Color.R, solid.Color.G, solid.Color.B)],
            IGradientBrush gradient => [.. gradient.GradientStops.Select(s => s.Color)],
            _ => throw new Xunit.Sdk.XunitException($"{key} is a {found?.GetType().Name}, not a brush"),
        };
    }

    private static ResourceDictionary Dictionary(string file) =>
        (ResourceDictionary)Avalonia.Markup.Xaml.AvaloniaXamlLoader.Load(new Uri($"avares://Passenger/Theme/{file}"));

    private static string[] Keys(ResourceDictionary dictionary, ThemeVariant variant) =>
        [.. ((ResourceDictionary)dictionary.ThemeDictionaries[variant]).Keys.Select(k => k.ToString()!).Where(k => k.StartsWith("Passenger.", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    /// <summary>The tool window's pane a view is shown in.</summary>
    private static Control Pane(Control view) => view.GetVisualAncestors().OfType<Control>().First(a => a.Classes.Contains(StyleClasses.ToolPane));

    /// <summary>The window as the compositor last drew it, read pixel by pixel.</summary>
    private sealed class Picture : IDisposable
    {
        private readonly Avalonia.Media.Imaging.WriteableBitmap frame;
        private readonly double scale;

        public Picture(TopLevel window)
        {
            frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("The window has drawn no frame.");
            scale = window.RenderScaling;
        }

        public void Dispose() => frame.Dispose();

        public Color At(Point at)
        {
            byte[] pixel = new byte[4];
            System.Runtime.InteropServices.GCHandle pinned = System.Runtime.InteropServices.GCHandle.Alloc(pixel, System.Runtime.InteropServices.GCHandleType.Pinned);
            try
            {
                PixelPoint point = PixelPoint.FromPoint(at, scale);
                frame.CopyPixels(new PixelRect(point.X, point.Y, 1, 1), pinned.AddrOfPinnedObject(), 4, 4);
            }
            finally
            {
                pinned.Free();
            }
            return frame.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? Color.FromRgb(pixel[0], pixel[1], pixel[2]) : Color.FromRgb(pixel[2], pixel[1], pixel[0]);
        }

        /// <summary>Two grounds meet at an edge, read across it (left to right, or top to bottom): the first before it, the
        /// second after it, and nothing else between, no rule but the one said.</summary>
        public void Meets(string what, Point edge, bool across, Color before, Color after, Color? line = null)
        {
            Point Off(double by) => across ? edge + new Point(by, 0) : edge + new Point(0, by);
            Color[] seen = [.. Enumerable.Range(-4, 9).Select(by => At(Off(by)))];
            Assert.True(Near(seen[0], before) && Near(seen[^1], after) && seen.All(c => Near(c, before) || Near(c, after) || (line is { } rule && Near(c, rule)))
                && (line is not { } drawn || seen.Any(c => Near(c, drawn))),
                $"Where {what} meet, the window draws {string.Join(" ", seen)} across the edge, where it would draw {before} then {after} and {(line is null ? "no rule" : $"a line of {line}")} between");
        }

        /// <summary>Two panes of one ground meet at an edge, read top to bottom: the ground, a line of the divider's colour,
        /// the ground again.</summary>
        public void Seam(string what, Point edge, Color ground, Color line)
        {
            Color[] seen = [.. Enumerable.Range(-4, 9).Select(by => At(edge + new Point(0, by)))];
            Assert.True(Near(seen[0], ground) && Near(seen[^1], ground) && seen.Any(c => Near(c, line)),
                $"Where {what} meet, both on {ground}, the window draws {string.Join(" ", seen)} across the edge, where a line of {line} would show it");
        }

        private static bool Near(Color one, Color other) => Math.Abs(one.R - other.R) <= 3 && Math.Abs(one.G - other.G) <= 3 && Math.Abs(one.B - other.B) <= 3;
    }

    /// <summary>Each stripe button shown lies wholly inside its stripe, above the status bar.</summary>
    private static void StripeButtonsFit(MainWindow window)
    {
        Rect dock = Placed(window, window.DockHost);
        foreach (ToggleButton button in window.DockHost.GetVisualDescendants().OfType<ToggleButton>().Where(b => b.Classes.Contains(StyleClasses.Stripe) && b.IsEffectivelyVisible))
        {
            Rect at = Placed(window, button);
            Assert.True(at.Top >= dock.Top - 0.5 && at.Bottom <= dock.Bottom + 0.5,
                $"The stripe's {ToolTip.GetTip(button)} button is cut off at {at.Bottom:0.#}, past the stripe's foot at {dock.Bottom:0.#}");
        }
    }

    /// <summary>Opens a status bar or toolbar widget's menu with a click and holds it to the rule: the current value
    /// checked and enabled, the others not checked.</summary>
    private static void Current(MainWindow window, string widget, string current, string what)
    {
        Button button = Named<Button>(window, widget);
        Ui.Click(button);
        Ui.WaitFor(() => window.OpenContextMenu is not null, what);
        ContextMenu menu = window.OpenContextMenu!;
        MenuItem[] items = [.. menu.Items.OfType<MenuItem>()];
        MenuItem[] checkedOnes = [.. items.Where(i => i.IsChecked)];
        Assert.True(checkedOnes.Length == 1 && Header(checkedOnes[0]) == current,
            $"In {what}, [{string.Join(", ", checkedOnes.Select(Header))}] are checked, where {current}, the one in force, alone is");
        Assert.True(checkedOnes[0].IsEnabled, $"In {what}, {current}, the one in force, is greyed where Rider checks it");
        Assert.True(checkedOnes[0].ToggleType is MenuItemToggleType.Radio or MenuItemToggleType.CheckBox, $"In {what}, {current} shows no tick");
        DropsFrom(button, menu, what);
        menu.Close();
        Ui.Settle();
    }

    /// <summary>A widget's menu opens against it, its frame's edge meeting the widget's and one of its sides in line with
    /// the widget's, wherever the room for its shadow puts the menu's popup (Passenger.MenuShadowRoom).</summary>
    private static void DropsFrom(Control widget, ContextMenu menu, string what)
    {
        Border frame = menu.GetVisualDescendants().OfType<Border>().First(b => b.BoxShadow.Count > 0);
        PixelPoint w = widget.PointToScreen(default);
        PixelPoint f = frame.PointToScreen(default);
        double scale = TopLevel.GetTopLevel(widget)!.RenderScaling;
        Rect at = new(w.X / scale, w.Y / scale, widget.Bounds.Width, widget.Bounds.Height);
        Rect drawn = new(f.X / scale, f.Y / scale, frame.Bounds.Width, frame.Bounds.Height);
        bool meets = Math.Abs(drawn.Top - at.Bottom) <= 2 || Math.Abs(drawn.Bottom - at.Top) <= 2;
        bool lined = Math.Abs(drawn.Left - at.Left) <= 2 || Math.Abs(drawn.Right - at.Right) <= 2;
        Assert.True(meets && lined, $"{what}'s frame is drawn at {drawn}, not against its widget at {at}: the menu opens away from what opened it");
    }

    private static string? Header(MenuItem item) => item.Header switch
    {
        string words => words.Replace("__", "_", StringComparison.Ordinal),
        Control control => string.Concat(control.GetSelfAndLogicalDescendants().OfType<TextBlock>().Take(1).Select(t => t.Text)),
        _ => null,
    };

    private static IEnumerable<Visual> ToolWindowParts(MainWindow window) =>
        window.DockHost.GetVisualDescendants().Where(v => v.IsEffectivelyVisible && !window.EditorArea.IsVisualAncestorOf(v) && v != window.EditorArea);

    /// <summary>The strip a tab stands in: an editor's, a place's foot or an edge of the frame.</summary>
    private static Border? TabsOf(Border tab) =>
        tab.GetVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(StyleClasses.TabStrip) || b.Classes.Contains(StyleClasses.EdgeTabs));

    private static string Words(Control host) => string.Join(" ", host.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));

    /// <summary>A tab's name, read from what it shows whether it is shown now or not (a hidden one has no template applied).</summary>
    private static string TabName(ToggleButton tab) => tab.Content is TextBlock { Text: { } text } ? text : tab.Content as string ?? string.Empty;

    private static Color Brush(MainWindow window, string key) =>
        window.TryFindResource(key, window.ActualThemeVariant, out object? found) && found is ISolidColorBrush brush ? brush.Color : default;

    private static T Named<T>(MainWindow window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name) ?? throw new Xunit.Sdk.XunitException($"The window has no {name}");

    private static double Off(Point a, Point b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    private static Rect Placed(Visual window, Visual control) =>
        new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    /// <summary>A window on the class's project, with no C# language server: the rules are the window's, whatever C# says.</summary>
    private MainWindow Open(double width, double height)
    {
        MainWindow window = Ui.OpenFolder(project.Folder, width: width, height: height, languageServer: false, autosaves: false);
        // The rules hold every tool window, whatever this folder's projects bring.
        Ui.ServeEveryWindow(window);
        return window;
    }

    /// <summary>Returns a shared window to a fresh size, layout and empty editor between independent rule steps.</summary>
    private static void ResetWindow(MainWindow window, double width, double height)
    {
        window.OpenContextMenu?.Close();
        window.DockHost.OpenOptions?.Hide();
        window.Popups.Close();
        foreach (ContextMenu menu in window.GetVisualDescendants().OfType<ContextMenu>().Where(m => m.IsOpen).ToList())
        {
            menu.Close();
        }
        window.EditorArea.FindBar.Close();
        foreach (Passenger.App.Workspace.OpenDocument doc in window.EditorArea.Documents.ToList())
        {
            doc.Text.MarkSaved();
        }
        window.EditorArea.CloseAll();
        window.DockHost.RestoreDefault();
        window.Width = width;
        window.Height = height;
        window.MouseMove(new Point(1, 1));
        Ui.Settle();
    }

    /// <summary>Holds a window to a check under each look (<see cref="Looks"/>, or those given), switched in place as Settings
    /// switches it (the window's settings put in force, so it is restyled where it stands), a failure naming the look;
    /// Passenger's own put back after it.</summary>
    private static void UnderEachLook(MainWindow window, Action check, IReadOnlyList<SourcedTheme?>? looks = null)
    {
        try
        {
            foreach (SourcedTheme? look in looks ?? Looks)
            {
                window.ApplySettings(window.Settings with { Look = look });
                Ui.Settle();
                try
                {
                    check();
                }
                catch (Xunit.Sdk.XunitException failed)
                {
                    throw new Xunit.Sdk.XunitException($"Under the {look?.Name ?? CarriedThemes.Own} look: {failed.Message}", failed);
                }
            }
        }
        finally
        {
            Themes.Apply(Application.Current!, null, null);
        }
    }

    /// <summary>A small project in a Git repository (main, a branch other, the tag v1.0), each test starting on it as
    /// written: a file long and wide enough to scroll both ways, a text file, and a file deep enough that its path fills the
    /// status bar at the window's smallest.</summary>
    public sealed class Project : SharedProject
    {
        public const string Deep = "Source/Features/Payments/Processing/RefundCalculator.cs";

        public Project()
            : base("ui-rules-")
        {
            File.WriteAllText(PathOf("Hello.csproj"),
                TestProjects.Console());
            File.WriteAllText(PathOf("Program.cs"),
                string.Concat(Enumerable.Range(1, 120).Select(i => $"// Line {i} of a file long enough to scroll, and wide enough to scroll sideways too: {new string('x', 160)}\n")));
            File.WriteAllText(PathOf("Notes.txt"), "one\ntwo\n");
            Directory.CreateDirectory(Path.GetDirectoryName(PathOf(Deep))!);
            File.WriteAllText(PathOf(Deep), "class RefundCalculator\n{\n}\n");
        }

        /// <summary>A repository with a branch and a tag beside main; never restored, since no window of the class starts a
        /// language server or builds, and the rules are the window's.</summary>
        public override async ValueTask InitializeAsync()
        {
            await TestFolders.PrepareAsync(async () =>
            {
                await TestGit.InitAsync(Folder);
                await TestGit.RunAsync(Folder, "branch", "other");
                await TestGit.RunAsync(Folder, "tag", "v1.0");
            }, Folder);
            await PrepareAsync(restore: false);
        }
    }
}

/// <summary>Gate and platform-specific UI source rules that need no window or project fixture, run beside the window tests.</summary>
[Collection(Beside.Name)]
public sealed class UiRulesTestsGate
{
    /// <summary>Every AppBuilder that shows a window takes DesktopPlatform, whose X11 options keep each window's framebuffer
    /// from frame to frame on the software path, and whose Windows options draw by software alone where the session shows
    /// no window (session 0, a window station with no display), saying why, and are Avalonia's own, GPU first, where it
    /// shows them: a platform chosen, or X11's or Windows' options given, anywhere else in src fails here, naming its line.
    /// Read from the code as written, comments passed over.</summary>
    [Fact]
    public void Every_window_shown_draws_on_DesktopPlatform_which_keeps_X11s_framebuffer_and_draws_by_software_where_Windows_shows_nothing()
    {
        // A Windows Forms app's own windows, in a package that takes nothing of the IDE's, so they give X11 the same option themselves.
        const string FormsWindows = "src/Passenger.FormsWindows/Starting.cs";
        List<string> found = SourceFiles.Lines(@"\bUsePlatformDetect\(|\bUseX11\(|\bUseWin32\(|\bX11PlatformOptions\b|\bWin32PlatformOptions\b", homes: ["src/Passenger.App/DesktopPlatform.cs", FormsWindows]);
        Assert.True(found.Count == 0, "An AppBuilder choosing its platform, or giving X11's or Windows' options, outside DesktopPlatform draws on X11's "
            + "software path into a framebuffer made anew at every frame, or on Windows tries the GPU in a session that shows nothing, which fails at "
            + $"every frame: take DesktopPlatform.UseDesktopPlatform:\n{string.Join('\n', found)}");
        Assert.True(DesktopPlatform.X11().UseRetainedFramebuffer == true, "On X11's software path every window's framebuffer is made anew at every frame, "
            + "so each frame copies the whole window into it and has the GC collect its gen 2: DesktopPlatform's X11 options keep it (UseRetainedFramebuffer)");
        Assert.True(SourceFiles.Lines(@"\bUseRetainedFramebuffer = true\b").Any(line => line.StartsWith(FormsWindows, StringComparison.Ordinal)),
            $"On X11's software path a Windows Forms app's windows are copied whole at every frame: {FormsWindows}'s X11 options keep the framebuffer (UseRetainedFramebuffer)");
        foreach ((int session, bool interactive, string? why) in new (int, bool, string?)[]
        {
            (0, true, "session 0"),
            (2, false, "window station has no display"),
            (2, true, null),
        })
        {
            string? unshown = DesktopPlatform.Unshown(session, interactive);
            IReadOnlyList<Win32RenderingMode> modes = DesktopPlatform.Win32(unshown).RenderingMode;
            if (why is null)
            {
                Assert.True(unshown is null && modes.SequenceEqual(new Win32PlatformOptions().RenderingMode) && modes[^1] == Win32RenderingMode.Software,
                    $"A Windows session that shows its windows lost Avalonia's own rendering modes, the GPU first and software last ({string.Join(", ", modes)}): "
                    + $"its windows draw by software, or by nothing where the GPU fails at its start ({unshown})");
            }
            else
            {
                Assert.True(unshown?.Contains(why, StringComparison.Ordinal) == true && modes.SequenceEqual([Win32RenderingMode.Software]),
                    $"A Windows session that shows no window (session {session}, interactive {interactive}) draws by '{string.Join(", ", modes)}': there ANGLE's "
                    + $"device starts but no window's surface can be made, so its windows never draw and the log takes two exceptions every 350 ms, "
                    + $"where the log should say once why it draws by software ('{why}'): {unshown}");
            }
        }
    }

    /// <summary>No colour and no rounded corner is written outside the theme files (Theme/): each is a token of the look in
    /// force, so a look draws the whole window. Where a colour is the content's, not the window's, it is allowed below,
    /// saying why.</summary>
    [Gate]
    [Fact]
    public void No_colour_or_rounded_corner_is_written_outside_the_theme_files()
    {
        Regex colour = new(@"#[0-9A-Fa-f]{6}(?:[0-9A-Fa-f]{2})?\b|\bColor\.(?:FromRgb|FromArgb|FromUInt32|FromHsl|FromHsv|Parse)\b|\bColors\.\w+|\bBrushes\.(?!Transparent\b)\w+|new SolidColorBrush\(\s*(?:Color|Colors)\.");
        Regex corners = new(@"new CornerRadius\(\s*([0-9.,\s]+)\)|CornerRadius\s*=\s*([0-9.]+)\b|CornerRadius=""([0-9.,\s]+)""");
        List<string> found = [];
        foreach ((string path, string text) in UiFiles())
        {
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("<!--", StringComparison.Ordinal))
                {
                    continue;
                }
                foreach (Match match in colour.Matches(line))
                {
                    if (!ContentsColour(path, match.Value))
                    {
                        found.Add($"{path}:{i + 1}: {match.Value}");
                    }
                }
                foreach (Match match in corners.Matches(line))
                {
                    string numbers = string.Concat(match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value);
                    if (numbers.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries).Any(n => double.Parse(n, System.Globalization.CultureInfo.InvariantCulture) != 0))
                    {
                        found.Add($"{path}:{i + 1}: {match.Value}");
                    }
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} colours or rounded corners are written outside Theme/, so one look's would show under another: give each a token "
            + $"(Tokens.axaml and every built-in theme's file, Dark and Light) or a radius resource, and read that:\n{string.Join("\n", found)}");
    }

    /// <summary>Every list's rows, a drop-down's choices and a strip's tabs are made once by ReusedRows and handed each item
    /// shown there, so scrolling builds no row again, each hearing its item through Showing: rows from an item template
    /// (ItemTemplate, a data template of any kind), a container's template of its own, or a row hearing its DataContext
    /// change by hand (OnDataContextChanged) fail here, naming the line.</summary>
    [Gate]
    [Fact]
    public void Every_lists_rows_are_made_once_by_ReusedRows_never_by_an_item_template()
    {
        Regex made = new(@"\b(?:FuncDataTemplate|FuncTreeDataTemplate|IDataTemplate|IRecyclingDataTemplate|ITreeDataTemplate|DataTemplates)\b(?:<(?:[^<>]|<[^<>]*>)+>)?|<(?:DataTemplate|TreeDataTemplate)\b|\bFuncControlTemplate<(?:ListBoxItem|ComboBoxItem|TreeViewItem)>");
        Regex given = new(@"\b(?:SelectionBox)?ItemTemplate\s*=\s*""?[\w.{} ]*(?:<(?:[^<>]|<[^<>]*>)+>)?|<\w+\.(?:SelectionBox)?ItemTemplate>");
        Regex heard = new(@"\boverride\s+void\s+OnDataContextChanged\b");
        // The theme's own row template with its chosen mark (ChosenMark.Rows) shows the item as the theme's does.
        Regex container = new(@"<Style Selector=""[^""]*(?:ListBoxItem|ComboBoxItem)""[^>]*>(?:(?!</Style>).)*?Property=""(?:Content)?Template""(?!\s+Value=""\{x:Static app:ChosenMark\.)", RegexOptions.Singleline);
        List<string> found = [];
        foreach ((string path, string text) in UiFiles(theme: true).Where(f => !f.Path.EndsWith("/ReusedRows.cs", StringComparison.Ordinal)))
        {
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].TrimStart();
                if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("<!--", StringComparison.Ordinal))
                {
                    continue;
                }
                Match template = made.Match(lines[i]) is { Success: true } kind ? kind : given.Match(lines[i]) is { Success: true } set ? set : heard.Match(lines[i]);
                if (template.Success)
                {
                    found.Add($"{path}:{i + 1}: {template.Value.Trim()}");
                }
            }
            foreach (Match match in container.Matches(text))
            {
                found.Add($"{path}:{text.AsSpan(0, match.Index).Count('\n') + 1}: a ListBoxItem's Template");
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} lists make their rows from an item template, building a row for every item scrolled into view: "
            + $"give each a row made once through ReusedRows.Use, showing its DataContext (Showing):\n{string.Join("\n", found)}");
    }

    /// <summary>A peer of Passenger's tells a screen reader of a change only through PeerChanges.Tell, which tells a pattern's
    /// property only while the peer gives that pattern, as macOS's bridge asks the pattern as it hears the change and a
    /// refusal there ends Passenger: a RaisePropertyChangedEvent written anywhere else fails here, naming its line, as does a
    /// pattern's property of Avalonia's that PeerChanges cannot tell the pattern of.</summary>
    [Fact]
    public void Every_peers_change_is_told_through_PeerChanges_which_tells_a_patterns_only_while_the_peer_gives_it()
    {
        List<string> found = [];
        int told = 0;
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal)))
        {
            told += Regex.Count(text, @"\bPeerChanges\.Tell\(");
            if (!path.EndsWith("/PeerChanges.cs", StringComparison.Ordinal))
            {
                found.AddRange(Regex.Matches(text, @"\bRaisePropertyChangedEvent\b").Select(m => $"{path}:{LineOf(text, m.Index)}"));
            }
        }
        List<string> unknown = [];
        foreach (Type identifiers in typeof(AutomationProperty).Assembly.GetExportedTypes().Where(t => t.Namespace == "Avalonia.Automation" && t.Name.EndsWith("PatternIdentifiers", StringComparison.Ordinal)))
        {
            string provider = $"Avalonia.Automation.Provider.I{identifiers.Name[..^"PatternIdentifiers".Length]}Provider";
            foreach (PropertyInfo property in identifiers.GetProperties(BindingFlags.Public | BindingFlags.Static).Where(p => p.PropertyType == typeof(AutomationProperty)))
            {
                if (PeerChanges.PatternOf((AutomationProperty)property.GetValue(null)!)?.FullName != provider)
                {
                    unknown.Add($"{identifiers.Name}.{property.Name}");
                }
            }
        }
        Assert.True(told >= 3, $"The rule found {told} changes told through PeerChanges, so it no longer reads how peers tell one");
        Assert.True(found.Count == 0, $"{found.Count} changes are told to a reader past PeerChanges.Tell, which may tell a pattern's change while the peer "
            + $"refuses the pattern, so macOS's bridge asks it and ends Passenger:\n{string.Join("\n", found)}");
        Assert.True(unknown.Count == 0, $"PeerChanges tells these properties as of no pattern, so a change of one is told while the peer may refuse its pattern: {string.Join(", ", unknown)}");
    }

    /// <summary>A row a list reuses draws its icons with RowIcon, one control where a PathIcon is five that the list styles
    /// again whole each time it brings the row back into view: a PathIcon made in a row's factory (the body that hands back
    /// the row Showing its item) or in a row's own class fails here, naming its line; a button's glyph is the button's.</summary>
    [Gate]
    [Fact]
    public void A_reused_rows_icons_are_RowIcons_never_PathIcons()
    {
        Regex rowClass = new(@"\bclass \w*Row\w*\s*:\s*(?:StackPanel|DockPanel|Grid|Panel|ShrinkingRow)\b");
        List<string> found = [];
        int rows = 0;
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal)))
        {
            HashSet<int> seen = [];
            IEnumerable<int> starts = Regex.Matches(text, @"\.Showing<").Select(m => Enclosing(text, m.Index))
                .Concat(rowClass.Matches(text).Select(m => text.IndexOf('{', m.Index)));
            foreach (int open in starts.Where(o => o >= 0 && seen.Add(o)))
            {
                rows++;
                int close = Closing(text, open);
                foreach (Match icon in Regex.Matches(text[open..close], @"\bPathIcon\b"))
                {
                    int at = open + icon.Index;
                    int lineStart = text.LastIndexOf('\n', at) + 1;
                    int lineEnd = text.IndexOf('\n', at);
                    if (!text[lineStart..(lineEnd < 0 ? text.Length : lineEnd)].Contains(".Content", StringComparison.Ordinal))
                    {
                        found.Add($"{path}:{text.AsSpan(0, at).Count('\n') + 1}");
                    }
                }
            }
        }
        Assert.True(rows > 40, $"Only {rows} rows a list reuses were found: the search no longer reads them");
        Assert.True(found.Count == 0, $"{found.Count} PathIcons are made in rows a list reuses, each five controls styled again as its row comes back into view: "
            + $"draw each with RowIcon:\n{string.Join("\n", found.Distinct())}");

        // The opening brace of the innermost block holding a place, or -1.
        static int Enclosing(string text, int at)
        {
            int depth = 0;
            for (int i = at - 1; i >= 0; i--)
            {
                if (text[i] == '}')
                {
                    depth++;
                }
                else if (text[i] == '{' && depth-- == 0)
                {
                    return i;
                }
            }
            return -1;
        }

        static int Closing(string text, int open)
        {
            int depth = 0;
            for (int i = open; i < text.Length; i++)
            {
                depth += text[i] switch { '{' => 1, '}' => -1, _ => 0 };
                if (depth == 0)
                {
                    return i;
                }
            }
            return text.Length;
        }
    }

    /// <summary>Muted words are made one way, by the muted class (MutedText, or the class on a TextBlock of its own), so a
    /// change to how muted words look is made once: a TextBlock's foreground bound by hand to the muted colour fails here.</summary>
    [Gate]
    [Fact]
    public void Muted_words_take_the_muted_class_never_the_colour_bound_by_hand()
    {
        Regex byHand = new(@"Bind\(TextBlock\.ForegroundProperty, \w+\.GetResourceObservable\(TokenKeys\.TextMuted\)\)");
        string[] found = [.. UiFiles().SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => byHand.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}")];
        Assert.True(found.Length == 0, $"{found.Length} TextBlocks bind the muted colour by hand: give each the muted class (MutedText.Of, or Classes.Add(StyleClasses.Muted)):\n"
            + string.Join("\n", found));
    }

    /// <summary>Every tool window's bars are the shared pieces, ToolBars.Top along its top and ToolBars.Side down its left,
    /// so each is one height, one width and one rule, and a banner over what it speaks of is Banner: a bar built by hand (a
    /// fixed height over a rule or docked at the top, a strip down the left beside one, a ToolColumn of its own) fails here,
    /// naming its line.</summary>
    [Gate]
    [Fact]
    public void Every_tool_windows_bars_are_the_shared_top_and_side_bars()
    {
        Regex made = new(@"\bnew(?:\s+[\w.]+)?\s*(?:\(\))?\s*\{");
        Regex column = new(@"\bToolColumn\s+\w+\s*=\s*new\b|\bnew\s+ToolColumn\b");
        List<string> found = [];
        foreach ((string path, string text) in UiFiles())
        {
            // A dialog has no tool bars: its bands over a list's columns are its own.
            if (!path.EndsWith(".cs", StringComparison.Ordinal) || path.EndsWith("/ToolBars.cs", StringComparison.Ordinal) || path.EndsWith("Dialog.cs", StringComparison.Ordinal))
            {
                continue;
            }
            foreach (Match match in made.Matches(text))
            {
                string own = Initializer(text, match.Index + match.Length);
                Match width = Regex.Match(own, @"\bWidth\s*=\s*(\d+)\b");
                bool narrow = !width.Success || int.Parse(width.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) <= 48;
                // Over a rule with a height or docked with no padding (a table's band has some), or docked with a height of its own.
                bool docked = own.Contains("Dock.Top", StringComparison.Ordinal);
                bool high = Regex.IsMatch(own, @"\bHeight\s*=\s*\d");
                bool top = (own.Contains("Thickness(0, 0, 0, 1)", StringComparison.Ordinal) && (high || (docked && !own.Contains("Padding", StringComparison.Ordinal))))
                    || (docked && high);
                bool side = own.Contains("Dock.Left", StringComparison.Ordinal) && narrow
                    && (own.Contains("Thickness(0, 0, 1, 0)", StringComparison.Ordinal) || (width.Success && own.Contains("Child", StringComparison.Ordinal)));
                if (top || side)
                {
                    found.Add($"{path}:{LineOf(text, match.Index)}: a {(top ? "top" : "side")} bar built by hand");
                }
            }
            foreach (Match match in column.Matches(text).Where(_ => !path.EndsWith("/ToolColumn.cs", StringComparison.Ordinal)))
            {
                found.Add($"{path}:{LineOf(text, match.Index)}: a ToolColumn of its own");
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} tool window bars are built by hand, so their heights, widths and rules drift apart: make each with "
            + $"ToolBars.Top or ToolBars.Side (ToolBars.OverEditor over an editor, Banner for a line of words on the banner's tint):\n{string.Join("\n", found)}");
    }

    /// <summary>A table's column titles are one piece, ColumnTitles, so every table's are one size and height over one rule:
    /// a grid of titles or a title docked at a table's top over a rule of its own, or a grid of columns given two muted
    /// words or more as titles over rows, fails here, naming its line.</summary>
    [Gate]
    [Fact]
    public void Every_tables_column_titles_are_ColumnTitles()
    {
        Regex made = new(@"\bnew(?:\s+Border)?\s*(?:\(\))?\s*\{");
        List<string> found = [];
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/ColumnTitles.cs", StringComparison.Ordinal)))
        {
            foreach (Match match in made.Matches(text))
            {
                string own = Initializer(text, match.Index + match.Length);
                if (!own.Contains("Thickness(0, 0, 0, 1)", StringComparison.Ordinal) || Regex.Match(own, @"\bChild\s*=\s*(\w+)") is not { Success: true } child)
                {
                    continue;
                }
                // What it holds is titles: a Grid or a TextBlock, made there or declared before it.
                string held = child.Groups[1].Value;
                bool titles = Regex.IsMatch(own, @"\bChild\s*=\s*new\s+(?:Grid|TextBlock)\b")
                    || Regex.IsMatch(text, $@"\b(?:Grid|TextBlock)\s+{Regex.Escape(held)}\s*=");
                // Docked at the top there, or by its name after.
                Match named = Regex.Match(text[..match.Index], @"(\w+)\s*=\s*$");
                bool docked = own.Contains("Dock.Top", StringComparison.Ordinal)
                    || (named.Success && Regex.IsMatch(text, $@"(?:SetDock|Docked)\(\s*{Regex.Escape(named.Groups[1].Value)}\s*,\s*Dock\.Top\)"));
                if (titles && docked)
                {
                    found.Add($"{path}:{LineOf(text, match.Index)}");
                }
            }
        }
        // A grid of columns with muted words in them, as titles are, made in a member.
        Regex columns = new(@"\bGrid\s+(\w+)\s*=\s*new(?:\s+Grid)?\s*(?:\(\))?\s*\{[^;]*?\bColumnDefinitions\b");
        Regex muted = new(@"\bTextBlock\s+(\w+)\s*=\s*new(?:\s+TextBlock)?\s*(?:\(\))?\s*\{(?=[^;]*ShownWords\.TextProperty)(?=[^;]*StyleClasses\.Muted)[^;]*\};");
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/ColumnTitles.cs", StringComparison.Ordinal)))
        {
            foreach (Match grid in columns.Matches(text))
            {
                int end = text.IndexOf("\n    }\n", grid.Index, StringComparison.Ordinal);
                string member = text[grid.Index..(end < 0 ? text.Length : end)];
                int titled = muted.Matches(member).Count(title => Regex.IsMatch(member, $@"\b{Regex.Escape(grid.Groups[1].Value)}\.Children\.Add\(\s*{Regex.Escape(title.Groups[1].Value)}\s*\)"));
                if (titled >= 2)
                {
                    found.Add($"{path}:{LineOf(text, grid.Index)}: {titled} muted words as its columns' titles");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} tables' column titles are built by hand over a rule, so their sizes, heights and rules drift apart: "
            + $"make each with ColumnTitles.Of:\n{string.Join("\n", found)}");
    }
}

/// <summary>Platform-independent UI source and theme rules that need no window or project fixture, run beside the window tests.</summary>
[Collection(Beside.Name)]
[SameOnEverySystem]
public sealed class UiRulesTestsSource
{
    /// <summary>The grounds a choice stands on (a chosen row's, the open tab's and the open window's stripe button's) are named
    /// by the theme's styles alone, which draw the chosen mark beside them: a row or tab chosen by hand takes the chosen
    /// class, never its ground bound by hand without its mark.</summary>
    [Fact]
    public void No_list_or_tab_draws_its_choice_by_a_ground_of_its_own()
    {
        Regex ground = new(@"\bTokenKeys\.(?:RowSelected|Tab_Active|Stripe_Selected)\b|Passenger\.(?:RowSelected|Tab\.Active|Stripe\.Selected)\b");
        // ChosenMark draws the ground of a row a control draws itself with the mark beside it, its one way (DrawRow).
        string[] found = [.. from file in UiFiles(theme: false).Where(f => !f.Path.EndsWith("/ChosenMark.cs", StringComparison.Ordinal))
                             from line in file.Text.Split('\n').Select((text, at) => (Text: text, At: at + 1))
                             where ground.IsMatch(line.Text)
                             select $"{file.Path}:{line.At}: {line.Text.Trim()}"];
        Assert.True(found.Length == 0, $"{found.Length} places draw a choice by its ground alone, with no chosen mark beside it: give the row the chosen class "
            + $"(ChosenMark.Hold), or the list its rows through the theme's template:\n{string.Join("\n", found)}");
    }

    /// <summary>How Tab goes round a part is set only in PopupFrame (<see cref="PopupFrame.HoldKeys"/>), a popup or page that
    /// set its own keeping the keys some other way, in PartsRow, which has Tab pass over what a part out of sight holds, and in
    /// ReplaceBoxes, whose bar stands in the window among all else that takes Tab: its fields' order is its own, or Tab past
    /// its last button would go to the window's first.</summary>
    [Fact]
    public void Nothing_but_PopupFrame_sets_how_Tab_goes_round_a_part()
    {
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/PopupFrame.cs", StringComparison.Ordinal) && !f.Path.EndsWith("/PartsRow.cs", StringComparison.Ordinal)
                && !f.Path.EndsWith("/ReplaceBoxes.cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, at) => (f.Path, Line: at + 1, Text: line)))
            .Where(l => l.Text.Contains("TabNavigation", StringComparison.Ordinal))
            .Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(found.Length == 0, $"{found.Length} places set how Tab goes round a part of their own, where a popup keeps its keys through PopupFrame.HoldKeys and a row hides a part through PartsRow.Show:\n{string.Join("\n", found)}");
    }

    /// <summary>A card that gives way in height (IGivesWayInHeight) scrolls what gives way through PopupFrame.Scrolled, whose
    /// words wrap clear of its bar: a ScrollViewer such a card makes of its own fails here, naming its line, as does the
    /// scroller's class given anywhere else.</summary>
    [Fact]
    public void Every_card_that_gives_way_in_height_scrolls_through_PopupFrame()
    {
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/PopupFrame.cs", StringComparison.Ordinal)).SelectMany(f => OwnScrollers(f.Path, f.Text))];
        Assert.True(found.Length == 0, $"{found.Length} cards that give way in height scroll by a ScrollViewer of their own, so their words may run under "
            + $"its bar: take PopupFrame.Scrolled:\n{string.Join("\n", found)}");
        Assert.Single(OwnScrollers("a.cs", "internal sealed class Card(Words called) : InfoCard(called), IGivesWayInHeight\n{\n    private readonly ScrollViewer scroller = new() { Content = parts };\n}"));
        Assert.Single(OwnScrollers("a.cs", "internal sealed class Card : Border, IGivesWayInHeight\n{\n    public Card()\n    {\n        Child = new ScrollViewer { Content = parts };\n    }\n}"));
        Assert.Single(OwnScrollers("a.cs", "Child = new ScrollViewer { Classes = { StyleClasses.ClearOfBar } };"));
        Assert.Empty(OwnScrollers("a.cs", "internal sealed class Card : Border, IGivesWayInHeight\n{\n    private readonly ScrollViewer scroller = PopupFrame.Scrolled();\n}\nChild = new ScrollViewer();"));

        static IEnumerable<string> OwnScrollers(string path, string text)
        {
            Regex made = new(@"\bnew\s+ScrollViewer\b|\bScrollViewer\s+\w+\s*=\s*new\s*\(");
            foreach (Match card in Regex.Matches(text, @"\bclass\s+\w+[^{;]*\bIGivesWayInHeight\b[^{;]*\{"))
            {
                int start = card.Index + card.Length - 1;
                int end = start;
                for (int depth = 0; end < text.Length; end++)
                {
                    depth += text[end] == '{' ? 1 : text[end] == '}' ? -1 : 0;
                    if (depth == 0)
                    {
                        break;
                    }
                }
                foreach (Match own in made.Matches(text[start..end]))
                {
                    yield return $"{path}:{LineOf(text, start + own.Index)}: {text.Split('\n')[LineOf(text, start + own.Index) - 1].Trim()}";
                }
            }
            foreach (Match byHand in Regex.Matches(text, @"\bStyleClasses\.ClearOfBar\b|Classes=""[^""]*\bclearOfBar\b"))
            {
                yield return $"{path}:{LineOf(text, byHand.Index)}: the scroller's class given by hand";
            }
        }
    }

    /// <summary>A popup's frame takes its room and width from PopupFrame (Inset, CardInset, a width of its scale, Fitting, a
    /// FittingFrame) or a list popup's ListRow.PopupList, never a number of its own: a frame whose own Padding, Width,
    /// MinWidth or MaxWidth names neither fails here, naming its line, as does an option of a popup's made of its own.</summary>
    [Fact]
    public void Every_popups_frame_takes_its_room_and_width_from_PopupFrame()
    {
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/PopupFrame.cs", StringComparison.Ordinal) && !f.Path.EndsWith("/PopupHost.cs", StringComparison.Ordinal))
            .SelectMany(f => OwnRoom(f.Path, f.Text))];
        Assert.True(found.Length == 0, $"{found.Length} popups give their frame a room or width of its own, or make an option of their own, so they stand "
            + $"apart from every other popup: take PopupFrame's (Inset, CardInset, a width, Fitting or a FittingFrame, Option) or ListRow.PopupList:\n{string.Join("\n", found)}");
        Assert.Single(OwnRoom("a.cs", "Border popup = new()\n{\n    Width = 320,\n    Padding = PopupFrame.Inset,\n    Classes = { StyleClasses.Popup },\n    Child = new StackPanel { Width = 40 },\n};"));
        Assert.Single(OwnRoom("a.cs", "    {\n        Classes.Add(StyleClasses.Popup);\n        Width = PopupFrame.Narrow;\n        Padding = new Thickness(Gaps.Normal);\n        x = new TextBox { MinWidth = 220 };\n    }"));
        Assert.Empty(OwnRoom("a.cs", "Content = new Border { Classes = { StyleClasses.Popup }, Padding = PopupFrame.Inset, Child = content };"));
        Assert.Single(OwnRoom("a.cs", "option = new CheckBox { Content = shown, Focusable = false };"));

        static IEnumerable<string> OwnRoom(string path, string text)
        {
            Regex sized = new(@"^\s*(Padding|Width|MinWidth|MaxWidth)\s*=\s*(.+?)\s*[,;]?\s*$");
            if (path.EndsWith(".axaml", StringComparison.Ordinal))
            {
                foreach (Match tag in Regex.Matches(text, @"<[\w:]+[^>]*\bClasses=""popup""[^>]*>"))
                {
                    foreach (Match own in Regex.Matches(tag.Value, @"\b(?:Padding|Width|MinWidth|MaxWidth)=""([^""]*)""").Where(a => !Named(a.Groups[1].Value)))
                    {
                        yield return $"{path}:{LineOf(text, tag.Index)}: {own.Value}";
                    }
                }
                yield break;
            }
            foreach (Match popup in Regex.Matches(text, @"\bStyleClasses\.Popup\b"))
            {
                (int start, int end) = FrameBlock(text, popup.Index);
                int depth = 0;
                int line = start + 1;
                int lineDepth = 0;
                for (int i = start + 1; i <= end; i++)
                {
                    char c = i < end ? text[i] : '\n';
                    if (c == '\n')
                    {
                        // Each member the line gives at the block's own depth, one-line initializers' too.
                        foreach (string member in AtDepth(text[line..i], lineDepth))
                        {
                            if (sized.Match(member) is { Success: true } own && !Named(own.Groups[2].Value))
                            {
                                yield return $"{path}:{LineOf(text, line)}: {member.Trim()}";
                            }
                        }
                        line = i + 1;
                        lineDepth = depth;
                    }
                    depth += c is '{' or '(' or '[' ? 1 : c is '}' or ')' or ']' ? -1 : 0;
                }
            }
            foreach (Match option in Regex.Matches(text, @"(?:\bnew\s+CheckBox\b|\bCheckBox\s+\w+\s*=\s*new\s*\(\s*\))[^;]*\bFocusable\s*=\s*false"))
            {
                yield return $"{path}:{LineOf(text, option.Index)}: an option's check box of its own";
            }
        }

        // A line's pieces, split at its commas, that stand at the block's own depth (the line starting at depth).
        static IEnumerable<string> AtDepth(string line, int depth)
        {
            int at = depth;
            int from = 0;
            for (int i = 0; i <= line.Length; i++)
            {
                char c = i < line.Length ? line[i] : ',';
                if (c == ',' && at == 0)
                {
                    yield return line[from..i];
                    from = i + 1;
                }
                at += c is '{' or '(' or '[' ? 1 : c is '}' or ')' or ']' ? -1 : 0;
                if (at < 0)
                {
                    yield break;
                }
            }
        }

        static bool Named(string value) => value.Contains("PopupFrame.", StringComparison.Ordinal) || value.Contains("ListRow.PopupList", StringComparison.Ordinal);

        // The braces whose members a frame's class is given among: an object's initializer, or the body that adds the class to itself.
        static (int Start, int End) FrameBlock(string text, int at)
        {
            int start = Enclosing(text, at);
            if (Regex.IsMatch(text[..start], @"\bClasses\s*=\s*$"))
            {
                start = Enclosing(text, start);
            }
            int depth = 0;
            for (int i = start; i < text.Length; i++)
            {
                depth += text[i] == '{' ? 1 : text[i] == '}' ? -1 : 0;
                if (depth == 0)
                {
                    return (start, i);
                }
            }
            return (start, text.Length);
        }

        static int Enclosing(string text, int at)
        {
            int depth = 0;
            for (int i = at - 1; i >= 0; i--)
            {
                depth += text[i] == '}' ? 1 : text[i] == '{' ? -1 : 0;
                if (depth < 0)
                {
                    return i;
                }
            }
            return 0;
        }
    }

    /// <summary>A tool window's tab is ToolTabs' own, and a window's tabs are a ToolTabs.Strip, which keeps one open and
    /// says each press: the tabs' class given anywhere else fails here, naming its line, as does a tab ToolTabs.Tab makes
    /// for anything but a list's row (a session's tab, which its list makes and its model keeps one open). Such a list
    /// stands in a tool window's header, so it lays its tabs in ToolTabs.Row, as a Strip lays its own, or they go whole
    /// there with no Hidden Tabs to reach them.</summary>
    [Fact]
    public void Every_tool_windows_tab_is_ToolTabs_own_and_a_windows_tabs_are_a_strip()
    {
        Regex byHand = new(@"\bStyleClasses\.PanelTab\b|Classes=""[^""]*\bpanelTab\b");
        Regex lone = new(@"\bToolTabs\.Tab\(");
        Regex row = new(@"\bItemsPanel\s*=\s*new\s+FuncTemplate<Panel\?>\(\s*ToolTabs\.Row\s*\)");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/ToolTabs.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Concat(lone.Matches(f.Text).Where(m => !MemberAfter(f.Text, m.Index).Contains(".Showing<", StringComparison.Ordinal)))
                .Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: {f.Text.Split('\n')[LineOf(f.Text, m.Index) - 1].Trim()}"))];
        Assert.True(found.Length == 0, $"{found.Length} tool window tabs are made by hand, so each keeps one open its own way or lets the open one go: "
            + $"make a window's tabs a ToolTabs.Strip:\n{string.Join("\n", found)}");
        string[] unrowed = [.. UiFiles().Where(f => !f.Path.EndsWith("/ToolTabs.cs", StringComparison.Ordinal) && !row.IsMatch(f.Text))
            .SelectMany(f => lone.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: {f.Text.Split('\n')[LineOf(f.Text, m.Index) - 1].Trim()}"))];
        Assert.True(unrowed.Length == 0, $"{unrowed.Length} lists' tabs stand in a panel of their own, so in a header they narrow, go or wrap otherwise than "
            + $"every header's tabs and none goes behind Hidden Tabs: give the list ItemsPanel = new FuncTemplate<Panel?>(ToolTabs.Row):\n{string.Join("\n", unrowed)}");
        Assert.Matches(byHand, "            ToggleButton button = new() { Classes = { StyleClasses.PanelTab } };");
        Assert.Matches(lone, "        consoleTab = ToolTabs.Tab(\"Console\", true);");
        Assert.Matches(row, "            ItemsPanel = new FuncTemplate<Panel?>(ToolTabs.Row),");
        Assert.DoesNotMatch(row, "            ItemsPanel = new FuncTemplate<Panel?>(() => new ShrinkingRow { Spacing = Gaps.Hair }),");
    }

    /// <summary>A few choices side by side, or one thing turned on or off by its words, are Segments, so each looks, keeps
    /// one chosen and says each press one way: the segments' class given anywhere else fails here, naming its line.</summary>
    [Fact]
    public void Every_choice_side_by_side_is_a_Segments()
    {
        Regex byHand = new(@"\bStyleClasses\.Segment\b|Classes=""[^""]*\bsegment\b");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/Segments.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} segments are made by hand, so each looks and keeps its choice its own way: make each row a "
            + $"Segments, a lone one Segments.Toggle:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "            ToggleButton tab = new() { Classes = { StyleClasses.Segment, StyleClasses.Caption }, Content = name };");
    }

    /// <summary>A search's option (Match case, Words, Regex, Recursively) is OptionToggles', so the find bar and Find in
    /// Files share its look, its tip and its key: the options' class given anywhere else fails here, naming its line.</summary>
    [Fact]
    public void Every_search_option_is_OptionToggles_own_with_its_key()
    {
        Regex byHand = new(@"\bStyleClasses\.Option\b|Classes=""[^""]*\boption\b");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/OptionToggles.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} search options are made by hand, so their looks, tips and keys drift from the find bar's and "
            + $"Find in Files': make each through OptionToggles:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "<ToggleButton Name=\"MatchCase\" Classes=\"option\" ToolTip.Tip=\"Match case\">");
        Assert.DoesNotMatch(byHand, "        OptionRow row = new(StyleClasses.OptionRow);");
    }

    /// <summary>A number box is NumberBoxes' (Counting, a port's Naming), so each writes and reads its number as the language
    /// in force writes numbers, as its note does: a NumericUpDown made anywhere else, or a format given one by hand, fails
    /// here, naming its line.</summary>
    [Fact]
    public void Every_number_box_writes_its_number_as_the_language_in_force_through_NumberBoxes()
    {
        Regex byHand = new(@"(?<!NumberBoxes\.(?:Counting|Naming)\()\bnew NumericUpDown\b|\bNumericUpDown\s+\w+\s*=\s*new\s*\(|\bFormatString\s*=|<NumericUpDown\b");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/NumberBoxes.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} number boxes are made by hand, so each writes 10000 where its note and the language say "
            + $"10,000: make each through NumberBoxes.Counting, a port's NumberBoxes.Naming:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "    private readonly NumericUpDown port = new() { Name = \"DatabasePort\", Minimum = 1, Maximum = 65535 };");
        Assert.Matches(byHand, "        Timeout = new NumericUpDown { Minimum = 1, Maximum = 600, FormatString = \"0\" };");
        Assert.DoesNotMatch(byHand, "        CopiesBox = NumberBoxes.Counting(new NumericUpDown { Minimum = 1, Name = \"CopiesBox\" });");
    }

    /// <summary>A scrollbar's thumb is a ScrollThumb, whose track leaves the drag to it, so every thumb stays under the
    /// pointer to the release: a Thumb or Track made anywhere else, or a track that drags its thumb itself, fails here,
    /// naming its line.</summary>
    [Fact]
    public void Every_scrollbars_thumb_is_a_ScrollThumb_whose_track_leaves_the_drag_to_it()
    {
        Regex byHand = new(@"^\s*<Thumb\b|\bnew (?:Thumb|Track)\b|^\s*<Track(?![^>]*\bIgnoreThumbDrag=""True"")[\s>]", RegexOptions.Multiline);
        string[] found = [.. UiFiles(theme: true).SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} thumbs or tracks are made by hand, so their drag adds each move's step to the value, which runs "
            + $"ahead of the pointer when two moves come before a layout and stops following it after a move across the bar alone: give a track "
            + $"IgnoreThumbDrag=\"True\" and a ScrollThumb, as ControlThemes.axaml's ScrollBar does:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "                            <Thumb Theme=\"{StaticResource Passenger.ScrollThumbTheme}\"");
        Assert.Matches(byHand, "                        <Track Minimum=\"{TemplateBinding Minimum}\"\n                               Maximum=\"{TemplateBinding Maximum}\">");
        Assert.DoesNotMatch(byHand, "                        <Track Minimum=\"{TemplateBinding Minimum}\"\n                               IgnoreThumbDrag=\"True\">");
        Assert.DoesNotMatch(byHand, "                            <Track.DecreaseButton>");
        Assert.DoesNotMatch(byHand, "    private Track? BarTrack() => vertical.GetVisualDescendants().OfType<Track>().FirstOrDefault();");
    }

    /// <summary>A button that reads something again or refreshes it, reruns or stops something, turns a page, applies or
    /// clears a filter, lays a picture out again, expands or collapses all, or begins a new session runs one of the window's
    /// actions, so Find Action, the keymap and an agent's ide_action reach what it does: one made by its icon and words alone
    /// (ToolButtons.Of with no action), known by what its words say it does, outside a dialog, fails here, naming its line,
    /// wherever it stands (a tool window, a console's toolbar, a table's or a diagram's tab).</summary>
    [Fact]
    public void Every_button_that_reads_again_reruns_stops_pages_or_filters_runs_one_of_the_windows_actions()
    {
        Regex bare = new(@"\bToolButtons\.(?:Of|Toggle)\(\s*IconKeys\.\w+\s*,\s*(?:[\w.]+\.)?(\w+)\b");
        Regex does = new(@"^(?:Read\w*Again|Refresh\w*|Rerun\w*|Stop\w*|Previous\w*Page|Next\w*Page|ApplyFilter|ClearFilter|LayOutAgain|ExpandAll|CollapseAll|NewSession)$");
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("Dialog.cs", StringComparison.Ordinal))
            .SelectMany(f => bare.Matches(f.Text).Where(m => does.IsMatch(m.Groups[1].Value)).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: {m.Value}"))];
        Assert.True(found.Length == 0, $"{found.Length} buttons run what they do by hand, so Find Action, the keymap and agents cannot reach it: make each "
            + $"with ToolButtons.Of(action, …) over an action of the window's:\n{string.Join("\n", found)}");
        Assert.Matches(bare, "        Button refresh = ToolButtons.Of(IconKeys.Rerun, DatabaseWords.ReadAgain);");
        Assert.Matches(does, bare.Match("            ToolButtons.Of(IconKeys.Rerun, MapWords.ReadAgain, () => IdeErrors.Observe(RefreshAsync())))));").Groups[1].Value);
        Assert.Matches(does, bare.Match("        stop = ToolButtons.Of(IconKeys.Stop, ActionTitles.Stop, () => StopClicked?.Invoke(this, EventArgs.Empty));").Groups[1].Value);
        Assert.Matches(does, bare.Match("                ToolButtons.Of(IconKeys.Rerun, ToolWindowWords.Refresh, () => IdeErrors.Observe(LoadAsync())),").Groups[1].Value);
    }

    /// <summary>A button bound to one of the window's actions (ActionButtons.Bind: the toolbar's, the Explorer's view switch)
    /// greys only as its action does, through ActionButtons.Follow, its tip saying the action's own why: one greyed by hand
    /// (ToolButtons.Grey, or its IsEnabled set) anywhere in the window's code fails here, naming its line.</summary>
    [Fact]
    public void A_button_bound_to_an_action_greys_only_as_its_action_does()
    {
        Regex bindsOne = new(@"ActionButtons\.Bind\(\s*(?:\w+\.)*(\w+)\s*,");
        Regex bindsListed = new(@"\((\w+Button),\s*A\.\w+\)");
        Regex greyed = new(@"ToolButtons\.Grey\(\s*(?:\w+\.)*(?<name>\w+)\s*,|(?:\w+\.)*(?<name>\w+)\.IsEnabled\s*=[^=]");
        (string Path, string Text)[] files = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal))];
        // A button's own name, a field or a property; a local (the loop over the toolbar's) names whatever it is handed.
        HashSet<string> bound = [.. files.SelectMany(f => bindsOne.Matches(f.Text).Select(m => m.Groups[1].Value)
            .Concat(f.Text.Contains("ActionButtons.Bind(button", StringComparison.Ordinal) ? bindsListed.Matches(f.Text).Select(m => m.Groups[1].Value) : []))
            .Where(name => char.IsUpper(name[0]))];
        Assert.True(bound.IsSupersetOf(["BuildButton", "RunButton", "StopButton", "BackButton", "ViewSwitchButton"]),
            $"The rule found only these bound buttons, where the toolbar's and the Explorer's view switch are bound: {string.Join(", ", bound)}");
        string[] found = [.. files.SelectMany(f => greyed.Matches(f.Text).Where(m => bound.Contains(m.Groups["name"].Value))
            .Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: {f.Text.Split('\n')[LineOf(f.Text, m.Index) - 1].Trim()}"))];
        Assert.True(found.Length == 0, $"{found.Length} buttons bound to an action are greyed by hand, where each follows its action's own why through "
            + $"ActionButtons.Follow, asked again where what greys the action changes:\n{string.Join("\n", found)}");
        Assert.Matches(greyed, "        ToolButtons.Grey(StopButton, buildRun.WhyNotStop(), ActionTips.Said(StopButton));");
        Assert.Equal("HotReloadButton", greyed.Match("        HotReloadButton.IsEnabled = !debugged;").Groups["name"].Value);
    }

    /// <summary>Words the window shows that trail off end in the one ellipsis, "…", however they are written: a status,
    /// a console's line, a note. An agent's words (Mcp/) and code shown as code (GDScript's varargs, a YAML document's end)
    /// are not the window's words; three dots inside words ("do...while") are not their end.</summary>
    [Fact]
    public void No_words_the_window_shows_trail_off_in_three_dots()
    {
        Regex trailing = new(@"[A-Za-z ]\.\.\.(?:\\n)?""");
        string[] found = [.. from file in UiFiles()
            where !file.Path.Contains("/Mcp/", StringComparison.Ordinal)
            from line in file.Text.Split('\n').Select((text, i) => (Text: text, Number: i + 1))
            where !line.Text.TrimStart().StartsWith("//", StringComparison.Ordinal) && trailing.IsMatch(line.Text)
            select $"{file.Path}:{line.Number}: {line.Text.Trim()}"];
        Assert.True(found.Length == 0, $"Words that trail off in three dots, where every one ends in the one ellipsis, '…':\n{string.Join("\n", found)}");
    }

    /// <summary>A folded region's placeholder is written one way in every language and for the person's own folds, by
    /// FoldPlaceholder: the one ellipsis beside what stays in sight of the fold. A string holding three dots or an ellipsis
    /// in any source that makes a fold (one naming FoldRegion) fails here, naming its line.</summary>
    [Fact]
    public void Every_folds_placeholder_is_FoldPlaceholders()
    {
        Regex dots = new(@"""[^""\n]*(?:\.\.\.|…)[^""\n]*""");
        string src = Path.Combine(Passenger.Tests.Debugging.Helpers.Debuggees.Root, "src");
        List<string> found = [];
        int folding = 0;
        foreach (string file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(src, f).Replace('\\', '/').Contains("/obj/", StringComparison.Ordinal) && Path.GetFileName(f) != "Decorations.cs"))
        {
            string text = File.ReadAllText(file);
            if (!text.Contains("FoldRegion", StringComparison.Ordinal))
            {
                continue;
            }
            folding++;
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (!lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal) && dots.IsMatch(lines[i]))
                {
                    found.Add($"{Path.GetRelativePath(src, file).Replace('\\', '/')}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }
        Assert.True(folding > 5, $"Only {folding} sources name FoldRegion: the search no longer finds the folds' makers");
        Assert.True(found.Count == 0, $"{found.Count} folds write their placeholder themselves, so one fold reads '...' and another '…': "
            + $"give each FoldPlaceholder's:\n{string.Join("\n", found)}");
        Assert.Matches(dots, "found.Add(new FoldRegion(text.GetLine(first).End, end, \"...\", Kind: FoldKind.FileHeader));");
    }

    /// <summary>Every empty state reads in one form: words with no full stop, a second clause after a colon, never two
    /// sentences; and its words name no action, whose title or keys they are not given, as an action it offers is its link
    /// (EmptyState.Offer). Its words are those an EmptyState is given where it is made or told them (its constructor, Say),
    /// read from the resources the code names there (a words class's member), every branch of a message alike, and followed
    /// where they pass through a variable (<see cref="WordsGiven"/>); an empty state is known by its declaration's type, in its file.</summary>
    [Fact]
    public void Every_empty_state_reads_as_words_with_no_full_stop_a_second_clause_after_a_colon_and_names_an_action_only_as_its_link()
    {
        string src = Path.Combine(Passenger.Tests.Debugging.Helpers.Debuggees.Root, "src");
        Dictionary<string, string> words = new(StringComparer.Ordinal);
        foreach (string resx in Directory.EnumerateFiles(src, "*.resx", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(src, f).Replace('\\', '/').Contains("/obj/", StringComparison.Ordinal)))
        {
            foreach (XElement data in XDocument.Load(resx).Root!.Elements("data"))
            {
                words[$"{Path.GetFileNameWithoutExtension(resx)}.{(string?)data.Attribute("name")}"] = (string?)data.Element("value") ?? string.Empty;
            }
        }
        // A full stop that ends the words, a sentence before another, or a message's branch.
        Regex stop = new(@"\.(?=\s|\}|$)");
        // An action's title of two words or more, as the registry has it, a title that asks more without its ellipsis.
        Regex titled = new($@"(?<!\w)(?:{string.Join("|", words.Where(w => w.Key.StartsWith("ActionTitles.", StringComparison.Ordinal) && !w.Value.Contains('{', StringComparison.Ordinal))
            .Select(w => w.Value.TrimEnd('…')).Where(t => t.Contains(' ', StringComparison.Ordinal)).Distinct().OrderByDescending(t => t.Length).Select(Regex.Escape))})(?!\w)");
        HashSet<string> read = [];
        List<string> found = [];
        List<string> naming = [];
        IReadOnlyList<(string Path, Microsoft.CodeAnalysis.SyntaxNode Root)> files = UiSyntax(TestContext.Current.CancellationToken);
        WordsGiven given = new(files);
        foreach ((string path, Microsoft.CodeAnalysis.SyntaxNode root) in files)
        {
            HashSet<string> states = [.. root.DescendantNodes().OfType<Syntax.VariableDeclarationSyntax>().Where(v => Last(v.Type) == "EmptyState")
                .SelectMany(v => v.Variables.Select(d => d.Identifier.ValueText))];
            foreach (Microsoft.CodeAnalysis.SyntaxNode told in root.DescendantNodes().Where(n => n switch
            {
                Syntax.ObjectCreationExpressionSyntax made => Last(made.Type) == "EmptyState",
                Syntax.ImplicitObjectCreationExpressionSyntax made => made.Parent switch
                {
                    Syntax.EqualsValueClauseSyntax { Parent: Syntax.VariableDeclaratorSyntax { Parent: Syntax.VariableDeclarationSyntax declared } } => Last(declared.Type) == "EmptyState",
                    Syntax.AssignmentExpressionSyntax { Left: var to } => states.Contains(Last(to)),
                    _ => false,
                },
                Syntax.InvocationExpressionSyntax { Expression: Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Say", Expression: var on } } => states.Contains(Last(on)),
                _ => false,
            }))
            {
                Syntax.ArgumentListSyntax? arguments = told switch
                {
                    Syntax.BaseObjectCreationExpressionSyntax made => made.ArgumentList,
                    Syntax.InvocationExpressionSyntax call => call.ArgumentList,
                    _ => null,
                };
                foreach (Syntax.MemberAccessExpressionSyntax named in (arguments?.Arguments.Select(a => a.Expression) ?? []).SelectMany(given.Sources)
                    .SelectMany(e => e.DescendantNodesAndSelf().OfType<Syntax.MemberAccessExpressionSyntax>()))
                {
                    string key = $"{Last(named.Expression)}.{named.Name.Identifier.ValueText}";
                    string place = $"{path}:{told.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
                    if (Last(named.Expression) is "ActionTitles" or "ActionTips")
                    {
                        naming.Add($"{place}: {named}");
                    }
                    if (!words.TryGetValue(key, out string? said) || !read.Add(key))
                    {
                        continue;
                    }
                    if (stop.IsMatch(said))
                    {
                        found.Add($"{place}: {key} \"{said}\"");
                    }
                    if (titled.Match(said) is { Success: true } title)
                    {
                        naming.Add($"{place}: {key} \"{said}\" names {title.Value}");
                    }
                }
            }
        }
        Assert.True(read.Count >= 60, $"Only {read.Count} empty states' words were found: the search no longer reads them");
        Assert.True(found.Count == 0, $"{found.Count} empty states end in a full stop or run two sentences, where every one reads as words with no full stop, "
            + $"a second clause after a colon (\"No tests found: none references xUnit, NUnit or MSTest\"):\n{string.Join("\n", found)}");
        Assert.True(naming.Count == 0, $"{naming.Count} empty states name an action in their words, where each offers it as its link, its title and keys "
            + $"under the words (EmptyState.Offer):\n{string.Join("\n", naming)}");

        static string Last(Microsoft.CodeAnalysis.SyntaxNode node) => node switch
        {
            Syntax.MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
            Syntax.QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            Syntax.SimpleNameSyntax name => name.Identifier.ValueText,
            Syntax.NullableTypeSyntax nullable => Last(nullable.ElementType),
            _ => node.ToString(),
        };
    }

    /// <summary>Where words given as a value come from, read from the code alone: the value itself, and, where it is a
    /// variable, what it was given (a local's value, a parameter's argument at each call of its method, by its own type or
    /// through a variable, field or property of that type, a deconstructed local's element of each tuple its method returns),
    /// and where it is a member read off a variable, what each made object of the variable's type was given for it (a named
    /// argument, an initializer's), followed a few steps deep.</summary>
    private sealed class WordsGiven
    {
        private readonly Dictionary<(string Type, string Name), List<Syntax.BaseMethodDeclarationSyntax>> methods = [];
        private readonly Dictionary<(string Type, string Name), Syntax.TypeSyntax> members = [];
        private readonly List<Syntax.InvocationExpressionSyntax> calls = [];
        private readonly List<Syntax.BaseObjectCreationExpressionSyntax> made = [];

        public WordsGiven(IEnumerable<(string Path, Microsoft.CodeAnalysis.SyntaxNode Root)> files)
        {
            foreach ((string _, Microsoft.CodeAnalysis.SyntaxNode root) in files)
            {
                foreach (Syntax.TypeDeclarationSyntax type in root.DescendantNodes().OfType<Syntax.TypeDeclarationSyntax>())
                {
                    string name = type.Identifier.ValueText;
                    foreach (Syntax.MethodDeclarationSyntax method in type.Members.OfType<Syntax.MethodDeclarationSyntax>())
                    {
                        (string, string) key = (name, method.Identifier.ValueText);
                        methods[key] = [.. methods.GetValueOrDefault(key) ?? [], method];
                    }
                    foreach (Syntax.FieldDeclarationSyntax field in type.Members.OfType<Syntax.FieldDeclarationSyntax>())
                    {
                        foreach (Syntax.VariableDeclaratorSyntax variable in field.Declaration.Variables)
                        {
                            members[(name, variable.Identifier.ValueText)] = field.Declaration.Type;
                        }
                    }
                    foreach (Syntax.PropertyDeclarationSyntax property in type.Members.OfType<Syntax.PropertyDeclarationSyntax>())
                    {
                        members[(name, property.Identifier.ValueText)] = property.Type;
                    }
                }
                calls.AddRange(root.DescendantNodes().OfType<Syntax.InvocationExpressionSyntax>());
                made.AddRange(root.DescendantNodes().OfType<Syntax.BaseObjectCreationExpressionSyntax>());
            }
        }

        /// <summary>The value and every expression it was given from.</summary>
        public IEnumerable<Syntax.ExpressionSyntax> Sources(Syntax.ExpressionSyntax value)
        {
            HashSet<Syntax.ExpressionSyntax> seen = [];
            Queue<(Syntax.ExpressionSyntax Value, int Depth)> next = new([(value, 0)]);
            while (next.TryDequeue(out (Syntax.ExpressionSyntax Value, int Depth) at))
            {
                if (!seen.Add(at.Value))
                {
                    continue;
                }
                yield return at.Value;
                if (at.Depth < 5)
                {
                    foreach (Syntax.ExpressionSyntax from in From(at.Value))
                    {
                        next.Enqueue((from, at.Depth + 1));
                    }
                }
            }
        }

        private IEnumerable<Syntax.ExpressionSyntax> From(Syntax.ExpressionSyntax value) => value switch
        {
            Syntax.ParenthesizedExpressionSyntax inner => [inner.Expression],
            Syntax.ConditionalExpressionSyntax chosen => [chosen.WhenTrue, chosen.WhenFalse],
            Syntax.BinaryExpressionSyntax { RawKind: (int)Microsoft.CodeAnalysis.CSharp.SyntaxKind.CoalesceExpression } coalesced => [coalesced.Left, coalesced.Right],
            Syntax.PostfixUnaryExpressionSyntax forgiven => [forgiven.Operand],
            Syntax.IdentifierNameSyntax named => Variable(named),
            Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax owner } read when TypeOf(owner) is { } type => Given(type, read.Name.Identifier.ValueText),
            _ => [],
        };

        /// <summary>What a variable was given: a parameter its argument at each call, a local its value and what it is assigned.</summary>
        private IEnumerable<Syntax.ExpressionSyntax> Variable(Syntax.IdentifierNameSyntax named)
        {
            string name = named.Identifier.ValueText;
            if (named.Ancestors().OfType<Syntax.BaseMethodDeclarationSyntax>().FirstOrDefault() is not { } member)
            {
                yield break;
            }
            if (member.ParameterList.Parameters.Select((p, i) => (p, i)).FirstOrDefault(p => p.p.Identifier.ValueText == name) is { p: not null } parameter
                && member is Syntax.MethodDeclarationSyntax method && method.Ancestors().OfType<Syntax.TypeDeclarationSyntax>().FirstOrDefault() is { } type)
            {
                foreach (Syntax.InvocationExpressionSyntax call in Calls(type.Identifier.ValueText, method.Identifier.ValueText))
                {
                    Syntax.ArgumentSyntax? argument = call.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == name)
                        ?? (call.ArgumentList.Arguments.ElementAtOrDefault(parameter.i) is { NameColon: null } positional ? positional : null);
                    if (argument is not null)
                    {
                        yield return argument.Expression;
                    }
                }
                yield break;
            }
            foreach (Syntax.VariableDeclaratorSyntax local in member.DescendantNodes().OfType<Syntax.VariableDeclaratorSyntax>().Where(v => v.Identifier.ValueText == name && v.Initializer is not null))
            {
                yield return local.Initializer!.Value;
            }
            foreach (Syntax.AssignmentExpressionSyntax assigned in member.DescendantNodes().OfType<Syntax.AssignmentExpressionSyntax>())
            {
                if (assigned.Left is Syntax.IdentifierNameSyntax { Identifier.ValueText: var to } && to == name)
                {
                    yield return assigned.Right;
                }
                else if (Element(assigned.Left, name) is int place && assigned.Right is Syntax.InvocationExpressionSyntax { Expression: Syntax.IdentifierNameSyntax called }
                    && member.Ancestors().OfType<Syntax.TypeDeclarationSyntax>().FirstOrDefault() is { } holder)
                {
                    foreach (Syntax.ExpressionSyntax returned in Returns(holder.Identifier.ValueText, called.Identifier.ValueText).SelectMany(Branches))
                    {
                        if (returned is Syntax.TupleExpressionSyntax tuple && tuple.Arguments.ElementAtOrDefault(place) is { } element)
                        {
                            yield return element.Expression;
                        }
                    }
                }
            }
        }

        /// <summary>The place of a local among those a deconstruction declares; null where it declares no such local.</summary>
        private static int? Element(Syntax.ExpressionSyntax left, string name)
        {
            IReadOnlyList<string?> names = left switch
            {
                Syntax.DeclarationExpressionSyntax { Designation: Syntax.ParenthesizedVariableDesignationSyntax designated } =>
                    [.. designated.Variables.Select(v => (v as Syntax.SingleVariableDesignationSyntax)?.Identifier.ValueText)],
                Syntax.TupleExpressionSyntax tuple => [.. tuple.Arguments.Select(a => a.Expression switch
                {
                    Syntax.DeclarationExpressionSyntax { Designation: Syntax.SingleVariableDesignationSyntax single } => single.Identifier.ValueText,
                    Syntax.IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
                    _ => null,
                })],
                _ => [],
            };
            int at = names.ToList().IndexOf(name);
            return at < 0 ? null : at;
        }

        /// <summary>The calls of a type's method: by its name alone in the type, or through a variable, field or property of the type.</summary>
        private IEnumerable<Syntax.InvocationExpressionSyntax> Calls(string type, string method) => calls.Where(call => call.Expression switch
        {
            Syntax.IdentifierNameSyntax { Identifier.ValueText: var name } => name == method && call.Ancestors().OfType<Syntax.TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText == type,
            Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: var name, Expression: var on } => name == method
                && (on is Syntax.ThisExpressionSyntax ? call.Ancestors().OfType<Syntax.TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText == type
                    : on is Syntax.IdentifierNameSyntax owner && TypeOf(owner) == type),
            _ => false,
        });

        /// <summary>The values an expression may be: each branch of a choice (?:), else itself.</summary>
        private static IEnumerable<Syntax.ExpressionSyntax> Branches(Syntax.ExpressionSyntax value) => value switch
        {
            Syntax.ParenthesizedExpressionSyntax inner => Branches(inner.Expression),
            Syntax.ConditionalExpressionSyntax chosen => Branches(chosen.WhenTrue).Concat(Branches(chosen.WhenFalse)),
            _ => [value],
        };

        /// <summary>What a type's method returns: its body's expression and each return's.</summary>
        private IEnumerable<Syntax.ExpressionSyntax> Returns(string type, string method) => (methods.GetValueOrDefault((type, method)) ?? []).SelectMany(Returned);

        private static IEnumerable<Syntax.ExpressionSyntax> Returned(Syntax.BaseMethodDeclarationSyntax method) => method.ExpressionBody is { } body ? [body.Expression]
            : method.Body?.DescendantNodes().OfType<Syntax.ReturnStatementSyntax>().Select(r => r.Expression).OfType<Syntax.ExpressionSyntax>() ?? [];

        /// <summary>What each object of a type made was given for a member of it: a named argument, an initializer's value.</summary>
        private IEnumerable<Syntax.ExpressionSyntax> Given(string type, string member) => made.Where(m => MadeOf(m) == type).SelectMany(m =>
            (m.ArgumentList?.Arguments.Where(a => a.NameColon?.Name.Identifier.ValueText == member).Select(a => a.Expression) ?? [])
                .Concat(m.Initializer?.Expressions.OfType<Syntax.AssignmentExpressionSyntax>()
                    .Where(a => a.Left is Syntax.IdentifierNameSyntax { Identifier.ValueText: var set } && set == member).Select(a => a.Right) ?? []));

        /// <summary>The type an object is made of: written, or a target-typed new()'s, by what it is returned as or declared as.</summary>
        private static string? MadeOf(Syntax.BaseObjectCreationExpressionSyntax made) => made switch
        {
            Syntax.ObjectCreationExpressionSyntax written => Named(written.Type),
            _ => made.Parent switch
            {
                Syntax.ArrowExpressionClauseSyntax { Parent: Syntax.MethodDeclarationSyntax method } => Named(method.ReturnType),
                Syntax.ReturnStatementSyntax returned when returned.Ancestors().OfType<Syntax.MethodDeclarationSyntax>().FirstOrDefault() is { } method => Named(method.ReturnType),
                Syntax.EqualsValueClauseSyntax { Parent: Syntax.VariableDeclaratorSyntax { Parent: Syntax.VariableDeclarationSyntax declared } } => Named(declared.Type),
                _ => null,
            },
        };

        /// <summary>A variable's type by its declaration where it is read: a local, a parameter, a pattern's (by what it tests), or
        /// its type's field or property.</summary>
        private string? TypeOf(Syntax.IdentifierNameSyntax named)
        {
            string name = named.Identifier.ValueText;
            Microsoft.CodeAnalysis.SyntaxNode? member = named.Ancestors().OfType<Syntax.BaseMethodDeclarationSyntax>().FirstOrDefault()
                ?? (Microsoft.CodeAnalysis.SyntaxNode?)named.Ancestors().OfType<Syntax.BasePropertyDeclarationSyntax>().FirstOrDefault();
            if (member is not null)
            {
                if (member is Syntax.BaseMethodDeclarationSyntax method && method.ParameterList.Parameters.FirstOrDefault(p => p.Identifier.ValueText == name) is { Type: { } parameter })
                {
                    return Named(parameter);
                }
                if (member.DescendantNodes().OfType<Syntax.VariableDeclarationSyntax>().FirstOrDefault(d => d.Variables.Any(v => v.Identifier.ValueText == name)) is { } local)
                {
                    return Named(local.Type);
                }
                foreach (Syntax.SingleVariableDesignationSyntax designated in member.DescendantNodes().OfType<Syntax.SingleVariableDesignationSyntax>().Where(d => d.Identifier.ValueText == name))
                {
                    if (designated.Parent is Syntax.DeclarationPatternSyntax { Type: var declared })
                    {
                        return Named(declared);
                    }
                    if (designated.Parent is Syntax.RecursivePatternSyntax { Type: null } && designated.Ancestors().OfType<Syntax.IsPatternExpressionSyntax>().FirstOrDefault() is { Expression: Syntax.IdentifierNameSyntax tested })
                    {
                        return TypeOf(tested);
                    }
                }
            }
            return named.Ancestors().OfType<Syntax.TypeDeclarationSyntax>().FirstOrDefault() is { } type && members.GetValueOrDefault((type.Identifier.ValueText, name)) is { } kept
                ? Named(kept) : null;
        }

        private static string? Named(Syntax.TypeSyntax type) => type switch
        {
            Syntax.NullableTypeSyntax nullable => Named(nullable.ElementType),
            Syntax.QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            Syntax.SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => null,
        };
    }

    /// <summary>No words a person reads are written in a XAML file of Passenger's: a control's text, content, header, title,
    /// placeholder, tip or accessible name, as an attribute, a style's setter, a binding's format or fallback or an element's
    /// own text, is given through ShownWords in markup (<c>editor:ShownWords.Tip="{x:Static app:WindowWords.Minimize}"</c>), so
    /// it is said in the person's language and again as that changes. What has no letter (a symbol) is no words, nor is a
    /// resource's own value or a shape's path; a test app's XAML lies outside src/.</summary>
    [Fact]
    public void No_words_a_person_reads_are_written_in_a_XAML_file()
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        XNamespace compatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        Regex formats = new(@"\b(?:StringFormat|FallbackValue|TargetNullValue)\s*=\s*(?:'(?<said>[^']*)'|(?<said>[^,}]*))");
        Regex holes = new(@"\{\}|\{\d+(?:[,:][^}]*)?\}");
        string src = Path.Combine(Passenger.Tests.Debugging.Helpers.Debuggees.Root, "src");
        List<string> found = [];
        foreach (string file in Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".axaml", StringComparison.Ordinal) || f.EndsWith(".xaml", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            string path = Passenger.Core.PathNames.Relative(file, src)!;
            if (path.Contains("/obj/", StringComparison.Ordinal) || path.Contains("/bin/", StringComparison.Ordinal))
            {
                continue;
            }
            XElement root = XDocument.Load(file, LoadOptions.SetLineInfo).Root!;
            HashSet<XNamespace> ignored = [xaml, .. ((string?)root.Attribute(compatibility + "Ignorable") ?? string.Empty)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(prefix => root.GetNamespaceOfPrefix(prefix) ?? XNamespace.None)];
            foreach (XElement element in root.DescendantsAndSelf())
            {
                foreach (XAttribute attribute in element.Attributes().Where(a => !a.IsNamespaceDeclaration && !ignored.Contains(a.Name.Namespace) && Worded(a.Name.LocalName)))
                {
                    if (Written(attribute.Value))
                    {
                        found.Add($"src/{path}:{((System.Xml.IXmlLineInfo)attribute).LineNumber}: {attribute.Name.LocalName}=\"{attribute.Value}\"");
                    }
                }
                if (element.Name.LocalName == "Setter" && (string?)element.Attribute("Property") is { } property && Worded(property)
                    && (string?)element.Attribute("Value") is { } value && Written(value))
                {
                    found.Add($"src/{path}:{((System.Xml.IXmlLineInfo)element).LineNumber}: Setter {property}=\"{value}\"");
                }
                bool data = element.Attribute(xaml + "Key") is not null || element.Name.LocalName.EndsWith("Geometry", StringComparison.Ordinal)
                    || element.Name.LocalName.EndsWith(".Data", StringComparison.Ordinal);
                foreach (XText text in element.Nodes().OfType<XText>().Where(t => !data && t.Value.Any(char.IsLetter)))
                {
                    found.Add($"src/{path}:{((System.Xml.IXmlLineInfo)element).LineNumber}: <{element.Name.LocalName}>{text.Value.Trim()}");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} words a person reads are written in XAML, so they read in English whatever language is in force: give each "
            + $"through ShownWords in markup (editor:ShownWords.Tip=\"{{x:Static app:WindowWords.Minimize}}\"), the words in the nearest *Words.resx:\n{string.Join("\n", found)}");

        // A control's property that takes words: its own, owner-qualified or not, or the tip, accessible name and help any control is given.
        static bool Worded(string property) => property.Split('.') switch
        {
            [string bare] => bare is "Text" or "Content" or "Header" or "Title" or "PlaceholderText" or "Watermark" or "OnContent" or "OffContent",
            [string owner, string name] => name is "Text" or "Content" or "Header" or "Title" or "PlaceholderText" or "Watermark" or "OnContent" or "OffContent" or "Tip" or "HelpText"
                || (name == "Name" && owner is "AutomationProperties" or "ShownWords"),
            _ => false,
        };

        // A value written as it is, a letter in it: a literal, or a markup extension's format or fallback.
        bool Written(string value) => value.StartsWith("{}", StringComparison.Ordinal) ? value[2..].Any(char.IsLetter)
            : !value.StartsWith('{') ? value.Any(char.IsLetter)
            : formats.Matches(value).Any(m => holes.Replace(m.Groups["said"].Value, string.Empty).Any(char.IsLetter));
    }

    /// <summary>A control's words are given one way: a property ShownWords gives a control (in code, in markup, or through a
    /// method that makes it so) is set no other way anywhere (its own setter, SetValue, a binding, ToolTip.SetTip, an
    /// initializer), or the words given last can stay stale. A control is known by its name where it is declared: a local
    /// in its function, else a field of its type. C# is read by its syntax, a maker by what it returns. No tip is set by
    /// hand at all: each is given through ShownWords, and a label cut short shows its whole words through TrimmedTip.</summary>
    [Fact]
    public void A_property_ShownWords_gives_a_control_is_set_no_other_way()
    {
        IReadOnlyList<(string Path, string Text)> files = UiFiles(theme: true);
        IReadOnlyList<(string Path, Syntax.CompilationUnitSyntax Root)> code = UiCSharp(theme: true);
        // Each method returning a control ShownWords gives words, by its type's name and its own, with the properties it gives.
        Dictionary<string, HashSet<string>> makers = new(StringComparer.Ordinal);
        for (bool more = true; more;)
        {
            more = false;
            foreach (Syntax.MethodDeclarationSyntax method in code.SelectMany(f => f.Root.DescendantNodes().OfType<Syntax.MethodDeclarationSyntax>()))
            {
                IEnumerable<Syntax.ExpressionSyntax> returned = method.ExpressionBody is { } body ? [body.Expression]
                    : method.Body?.DescendantNodes(n => !Function(n)).OfType<Syntax.ReturnStatementSyntax>().Select(r => r.Expression).OfType<Syntax.ExpressionSyntax>() ?? [];
                HashSet<string> given = [.. returned.SelectMany(r => Made(Unwrapped(r), method))];
                string key = $"{method.Ancestors().OfType<Syntax.BaseTypeDeclarationSyntax>().First().Identifier.ValueText}.{method.Identifier.ValueText}";
                if (given.Count > 0 && (!makers.TryGetValue(key, out HashSet<string>? known) || !given.IsSubsetOf(known)))
                {
                    makers[key] = [.. given, .. known ?? []];
                    more = true;
                }
            }
        }
        Dictionary<(string Scope, string Control, string Property), List<string>> gives = [];
        Dictionary<(string Scope, string Control, string Property), List<string>> sets = [];
        foreach ((string path, Syntax.CompilationUnitSyntax root) in code)
        {
            foreach (Microsoft.CodeAnalysis.SyntaxNode node in root.DescendantNodes())
            {
                switch (node)
                {
                    case Syntax.InvocationExpressionSyntax { Expression: Syntax.MemberAccessExpressionSyntax called, ArgumentList.Arguments: var arguments } call:
                        string owner = Last(called.Expression);
                        string name = called.Name.Identifier.ValueText;
                        if (owner == "ShownWords" && name == "Set" && arguments.Count == 3)
                        {
                            Add(gives, arguments[0].Expression, call, Property(arguments[1].Expression).Name, path);
                        }
                        else if (owner == "ShownWords" && name.StartsWith("Set", StringComparison.Ordinal) && arguments.Count == 2)
                        {
                            Add(gives, arguments[0].Expression, call, name[3..], path);
                        }
                        else if ((owner, name) is ("ToolTip", "SetTip") or ("AutomationProperties", "SetName") or ("AutomationProperties", "SetHelpText") && arguments.Count == 2)
                        {
                            Add(sets, arguments[0].Expression, call, name[3..], path);
                        }
                        else if (name is "SetValue" or "SetCurrentValue" or "ClearValue" or "Bind" && arguments.Count > 0 && Property(arguments[0].Expression) is { Shown: false, Name: { } property })
                        {
                            Add(sets, called.Expression, call, property, path);
                        }
                        break;
                    case Syntax.AssignmentExpressionSyntax { Left: Syntax.ElementAccessExpressionSyntax { ArgumentList.Arguments: [var key] } element } assigned:
                        (string? keyed, bool shown) = Property(key.Expression);
                        Add(shown ? gives : sets, element.Expression, assigned, keyed, path);
                        break;
                    case Syntax.AssignmentExpressionSyntax { Left: Syntax.MemberAccessExpressionSyntax member } assigned when Own(member.Name.Identifier.ValueText):
                        Add(sets, member.Expression, assigned, member.Name.Identifier.ValueText, path);
                        break;
                    case Syntax.AssignmentExpressionSyntax { Left: Syntax.IdentifierNameSyntax { Identifier.ValueText: var bare } } assigned
                        when Own(bare) && assigned.Parent is not Syntax.InitializerExpressionSyntax:
                        Add(sets, Microsoft.CodeAnalysis.CSharp.SyntaxFactory.ThisExpression(), assigned, bare, path);
                        break;
                    case Syntax.AssignmentExpressionSyntax { Parent: Syntax.InitializerExpressionSyntax { Parent: Syntax.BaseObjectCreationExpressionSyntax made } } assigned
                        when Holder(made) is { } holder:
                        if (assigned.Left is Syntax.ImplicitElementAccessSyntax { ArgumentList.Arguments: [var implicitKey] })
                        {
                            (string? implied, bool impliedShown) = Property(implicitKey.Expression);
                            Add(impliedShown ? gives : sets, holder, made, implied, path);
                        }
                        else if (assigned.Left is Syntax.IdentifierNameSyntax { Identifier.ValueText: var set } && Own(set))
                        {
                            Add(sets, holder, made, set, path);
                        }
                        break;
                }
                if (node is Syntax.InvocationExpressionSyntax making && Holder(making) is { } held && Maker(making) is { } madeWith)
                {
                    foreach (string property in madeWith)
                    {
                        Add(gives, held, making, property, path);
                    }
                }
            }
        }
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        foreach ((string path, string text) in files.Where(f => f.Path.EndsWith(".axaml", StringComparison.Ordinal)))
        {
            XElement top = XDocument.Parse(text, LoadOptions.SetLineInfo).Root!;
            if ((string?)top.Attribute(xaml + "Class") is not { } type)
            {
                continue;
            }
            foreach (XElement element in top.DescendantsAndSelf())
            {
                if (((string?)element.Attribute("Name") ?? (string?)element.Attribute(xaml + "Name")) is not { } named)
                {
                    continue;
                }
                foreach (XAttribute attribute in element.Attributes())
                {
                    (bool shown, string? property) = attribute.Name.LocalName.Split('.') switch
                    {
                        ["ShownWords", var given] => (true, given),
                        [var bare] when Own(bare) => (false, bare),
                        ["ToolTip", "Tip"] => (false, "Tip"),
                        ["AutomationProperties", var automation] when automation is "Name" or "HelpText" => (false, automation),
                        _ => (false, (string?)null),
                    };
                    if (property is not null)
                    {
                        Kept(shown ? gives : sets, ($"type {type.Split('.')[^1]}", named, property), $"{path}:{((System.Xml.IXmlLineInfo)attribute).LineNumber}");
                    }
                }
            }
        }
        Assert.True(makers.Count >= 40 && gives.Count >= 500, $"Only {makers.Count} makers and {gives.Count} controls' words given through ShownWords were found: the search no longer reads them");
        string[] found = [.. sets.Where(s => gives.ContainsKey(s.Key)).SelectMany(s => s.Value.Select(at => $"{at}: {s.Key.Control}'s {s.Key.Property}, given through ShownWords at {gives[s.Key][0]}"))
            .Order(StringComparer.Ordinal)];
        Assert.True(found.Length == 0, $"{found.Length} controls' words are set both through ShownWords and another way, so words given again as they were "
            + $"given last can stay stale, or not follow a change of language: give each through ShownWords alone, a name or a value as verbatim words "
            + $"(Words.Verbatim), or make the control one way where it is made:\n{string.Join("\n", found)}");

        // A tip is given through ShownWords alone (ToolButtons.Tip for an icon's), a cut label's whole words by TrimmedTip.
        Regex handTips = new(@"ToolTip\.SetTip\s*\(|(?:Bind|SetValue|SetCurrentValue)\(\s*ToolTip\.TipProperty|\[\s*ToolTip\.TipProperty\s*\]\s*=|\bToolTip\.Tip\s*=\s*""\{");
        string[] tips = [.. files.Where(f => !f.Path.EndsWith("/TrimmedTip.cs", StringComparison.Ordinal) && !f.Path.EndsWith("/ShownWords.cs", StringComparison.Ordinal))
            .SelectMany(f => handTips.Matches(f.Text).Select(m => $"{f.Path}:{f.Text.AsSpan(0, m.Index).Count('\n') + 1}: {m.Value}"))];
        Assert.True(tips.Length == 0, $"{tips.Length} tips are set by hand, so they say a name as a string or words in the language of that moment, never "
            + $"again: give each through ShownWords (ShownWords.Set(control, ToolTip.TipProperty, words), ToolButtons.Tip for an icon), a name or a path as "
            + $"Words.Verbatim, and leave a label cut short to TrimmedTip:\n{string.Join("\n", tips)}");

        // Where a control's property is given or set, under the control's scope and name.
        static void Kept(Dictionary<(string, string, string), List<string>> into, (string, string, string) key, string at)
        {
            if (!into.TryGetValue(key, out List<string>? list))
            {
                into[key] = list = [];
            }
            list.Add(at);
        }

        // A given or set place of a control named where it is declared; one made or found in place is passed over.
        static void Add(Dictionary<(string, string, string), List<string>> into, Syntax.ExpressionSyntax? control, Microsoft.CodeAnalysis.SyntaxNode at, string? property, string path)
        {
            if (property is not null && control is not null && Named(control) is { } named)
            {
                Kept(into, (ScopeOf(named, at), named, property), $"{path}:{at.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
            }
        }

        // Whether a control's own property of that name is one ShownWords gives.
        static bool Own(string property) => property is "Text" or "Content" or "Header" or "Title" or "PlaceholderText";

        // What a property names: ShownWords' own (Shown), or a control's that ShownWords gives (a tip, a name, a help); null else.
        static (string? Name, bool Shown) Property(Syntax.ExpressionSyntax property)
        {
            Syntax.ExpressionSyntax read = property is Syntax.PrefixUnaryExpressionSyntax bound ? bound.Operand : property;
            string named = read is Syntax.MemberAccessExpressionSyntax access ? access.Name.Identifier.ValueText : read is Syntax.IdentifierNameSyntax plain ? plain.Identifier.ValueText : string.Empty;
            if (!named.EndsWith("Property", StringComparison.Ordinal))
            {
                return (null, false);
            }
            string name = named[..^"Property".Length];
            return (read is Syntax.MemberAccessExpressionSyntax { Expression: var by } ? Last(by) : string.Empty) switch
            {
                "ShownWords" => (name, true),
                "ToolTip" => (name == "Tip" ? name : null, false),
                "AutomationProperties" => (name is "Name" or "HelpText" ? name : null, false),
                _ => (Own(name) ? name : null, false),
            };
        }

        // The last name of a dotted expression: a type's own however it is qualified.
        static string Last(Syntax.ExpressionSyntax expression) => expression switch
        {
            Syntax.MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
            Syntax.SimpleNameSyntax name => name.Identifier.ValueText,
            _ => expression.ToString(),
        };

        // A control as the code names it (a name, names after dots, this), without the this. before it; null for one made in place.
        static string? Named(Syntax.ExpressionSyntax control) => control switch
        {
            Syntax.ThisExpressionSyntax => "this",
            Syntax.IdentifierNameSyntax name => name.Identifier.ValueText,
            Syntax.MemberAccessExpressionSyntax { Expression: Syntax.ThisExpressionSyntax, Name: Syntax.IdentifierNameSyntax name } => name.Identifier.ValueText,
            Syntax.MemberAccessExpressionSyntax { Name: Syntax.IdentifierNameSyntax name } access when Named(access.Expression) is { } before => $"{before}.{name.Identifier.ValueText}",
            _ => null,
        };

        // Whether a node is a function of its own, whose parameters and locals nothing outside it names.
        static bool Function(Microsoft.CodeAnalysis.SyntaxNode node) => node is Syntax.BaseMethodDeclarationSyntax or Syntax.LocalFunctionStatementSyntax
            or Syntax.AnonymousFunctionExpressionSyntax or Syntax.AccessorDeclarationSyntax or Syntax.ArrowExpressionClauseSyntax { Parent: Syntax.PropertyDeclarationSyntax or Syntax.IndexerDeclarationSyntax };

        // The names of the types a node is inside, outermost first.
        static string TypeOf(Microsoft.CodeAnalysis.SyntaxNode node) => string.Join('.', node.Ancestors().OfType<Syntax.BaseTypeDeclarationSyntax>().Reverse().Select(t => t.Identifier.ValueText));

        // Where a control is named: the function declaring its first name (a local, a parameter), else its type (a field).
        static string ScopeOf(string control, Microsoft.CodeAnalysis.SyntaxNode at)
        {
            string first = control.Split('.')[0];
            foreach (Microsoft.CodeAnalysis.SyntaxNode function in at.AncestorsAndSelf().Where(Function))
            {
                bool parameter = function switch
                {
                    Syntax.BaseMethodDeclarationSyntax method => method.ParameterList.Parameters.Any(p => p.Identifier.ValueText == first),
                    Syntax.LocalFunctionStatementSyntax local => local.ParameterList.Parameters.Any(p => p.Identifier.ValueText == first),
                    Syntax.SimpleLambdaExpressionSyntax lambda => lambda.Parameter.Identifier.ValueText == first,
                    Syntax.ParenthesizedLambdaExpressionSyntax lambda => lambda.ParameterList.Parameters.Any(p => p.Identifier.ValueText == first),
                    Syntax.AnonymousMethodExpressionSyntax anonymous => anonymous.ParameterList?.Parameters.Any(p => p.Identifier.ValueText == first) == true,
                    Syntax.AccessorDeclarationSyntax accessor => first == "value" && accessor.Keyword.ValueText is "set" or "init",
                    _ => false,
                };
                if (parameter || function.DescendantNodes(n => n == function || !Function(n)).Any(n => n switch
                {
                    Syntax.VariableDeclaratorSyntax variable => variable.Identifier.ValueText == first,
                    Syntax.SingleVariableDesignationSyntax designation => designation.Identifier.ValueText == first,
                    Syntax.ForEachStatementSyntax each => each.Identifier.ValueText == first,
                    Syntax.CatchDeclarationSyntax caught => caught.Identifier.ValueText == first,
                    _ => false,
                }))
                {
                    return $"{TypeOf(function)} {function.SpanStart}";
                }
            }
            return $"type {TypeOf(at)}";
        }

        // What holds what an expression makes: the variable, field or property it is declared or assigned as.
        static Syntax.ExpressionSyntax? Holder(Syntax.ExpressionSyntax made)
        {
            Microsoft.CodeAnalysis.SyntaxNode at = made;
            while (at.Parent is Syntax.ParenthesizedExpressionSyntax or Syntax.CastExpressionSyntax)
            {
                at = at.Parent;
            }
            return at.Parent switch
            {
                Syntax.EqualsValueClauseSyntax { Parent: Syntax.VariableDeclaratorSyntax variable } => Microsoft.CodeAnalysis.CSharp.SyntaxFactory.IdentifierName(variable.Identifier),
                Syntax.EqualsValueClauseSyntax { Parent: Syntax.PropertyDeclarationSyntax property } => Microsoft.CodeAnalysis.CSharp.SyntaxFactory.IdentifierName(property.Identifier),
                Syntax.AssignmentExpressionSyntax assigned when assigned.Right == at && assigned.Left is Syntax.IdentifierNameSyntax or Syntax.MemberAccessExpressionSyntax => assigned.Left,
                _ => null,
            };
        }

        // What a maker's control is read through: past a Showing, which returns its row.
        static Syntax.ExpressionSyntax Unwrapped(Syntax.ExpressionSyntax returned) =>
            returned is Syntax.InvocationExpressionSyntax { Expression: Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Showing", Expression: var row } } ? Unwrapped(row) : returned;

        // The properties ShownWords gives what a call returns, where it calls a maker of its own type's or the type it names.
        HashSet<string>? Maker(Syntax.InvocationExpressionSyntax call)
        {
            string? name = call.Expression switch
            {
                Syntax.MemberAccessExpressionSyntax access => $"{Last(access.Expression)}.{access.Name.Identifier.ValueText}",
                Syntax.SimpleNameSyntax plain => call.Ancestors().OfType<Syntax.BaseTypeDeclarationSyntax>().Select(t => $"{t.Identifier.ValueText}.{plain.Identifier.ValueText}").FirstOrDefault(makers.ContainsKey),
                _ => null,
            };
            return name is not null && makers.TryGetValue(name, out HashSet<string>? given) ? given : null;
        }

        // The properties ShownWords gives a returned control: where it is made, through another maker, or by its name in the method.
        IEnumerable<string> Made(Syntax.ExpressionSyntax returned, Syntax.MethodDeclarationSyntax method)
        {
            if (returned is Syntax.BaseObjectCreationExpressionSyntax { Initializer: { } initializer })
            {
                return initializer.Expressions.OfType<Syntax.AssignmentExpressionSyntax>()
                    .Select(a => a.Left is Syntax.ImplicitElementAccessSyntax { ArgumentList.Arguments: [var key] } ? Property(key.Expression) : (Name: (string?)null, Shown: false))
                    .Where(p => p.Shown && p.Name is not null).Select(p => p.Name!);
            }
            if (returned is Syntax.InvocationExpressionSyntax call)
            {
                return Maker(call) ?? [];
            }
            if (returned is not Syntax.IdentifierNameSyntax { Identifier.ValueText: var held } || method.Body is null)
            {
                return [];
            }
            List<string> given = [];
            foreach (Microsoft.CodeAnalysis.SyntaxNode node in method.Body.DescendantNodes())
            {
                switch (node)
                {
                    case Syntax.VariableDeclaratorSyntax { Initializer.Value: var value } variable when variable.Identifier.ValueText == held:
                        given.AddRange(Made(value, method));
                        break;
                    case Syntax.InvocationExpressionSyntax { Expression: Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Set", Expression: var owner }, ArgumentList.Arguments: [var target, var property, _] }
                        when Last(owner) == "ShownWords" && target.Expression.ToString() == held && Property(property.Expression).Name is { } name:
                        given.Add(name);
                        break;
                    case Syntax.AssignmentExpressionSyntax { Left: Syntax.ElementAccessExpressionSyntax { Expression: var target, ArgumentList.Arguments: [var key] } }
                        when target.ToString() == held && Property(key.Expression) is { Shown: true, Name: { } name }:
                        given.Add(name);
                        break;
                }
            }
            return given;
        }
    }

    /// <summary>Every colour Tokens.axaml gives says on Dark's what it is read on, is a ground another is read on, or says
    /// why it needs neither (read:None), each ground it names a colour Tokens.axaml gives; Light's say nothing of their own,
    /// as Dark's hold for both. So a colour added there is held to what it is drawn on from its first build.</summary>
    [Fact]
    public void Every_colour_says_what_it_is_read_on_or_why_it_needs_nothing()
    {
        XDocument tokens = TokensSource();
        (string Key, XElement Colour)[] dark = [.. SourceColours(tokens, "Dark")];
        HashSet<string> keys = [.. dark.Select(c => c.Key)];
        HashSet<string> grounds = [.. ReadOnPairs.SelectMany(p => (string[])[p.Ground, p.Under])];
        List<string> wrong = [];
        foreach ((string key, XElement colour) in dark)
        {
            XAttribute[] said = [.. colour.Attributes().Where(a => a.Name.Namespace == ReadNamespace)];
            wrong.AddRange(said.Where(a => a.Name.LocalName is not ("Text" or "Mark" or "Edge" or "Apart" or "None")).Select(a => $"{key} says read:{a.Name.LocalName}, which no rule reads"));
            if (said.Length == 0 && !grounds.Contains(key))
            {
                wrong.Add($"{key} says neither what it is read on (read:Text, read:Mark, read:Edge, read:Apart) nor why it needs nothing (read:None), and nothing is read on it");
            }
        }
        wrong.AddRange(grounds.Where(g => !keys.Contains(g)).Order(StringComparer.Ordinal).Select(g => $"{g} is named as a ground but is no colour Tokens.axaml gives"));
        wrong.AddRange(SourceColours(tokens, "Light").Where(c => c.Colour.Attributes().Any(a => a.Name.Namespace == ReadNamespace)).Select(c => $"{c.Key} says in Light what it is read on, which Dark's says for both"));
        Assert.True(wrong.Count == 0, $"{wrong.Count} colours are held to no contrast, or to one that cannot be read, so they may be unreadable unseen:\n" + string.Join("\n", wrong));
    }

    /// <summary>Every colour a list's row draws its words or icons in is declared read on the chosen row's ground and the
    /// hovered one's, so the WCAG rule holds it there in every look: each a row's code names (its theme key, a key made of a
    /// prefix, a style class's colour as Shell.axaml gives it) and the words' and icons' own (Text, Icon), but a colour it
    /// draws on a ground of its own it names too (a tag's, a kind's badge); and that ground, where nothing is drawn on it
    /// alone, is declared apart from both rows' grounds (read:Apart). One undeclared fails here, naming the rows.</summary>
    [Fact]
    public void Every_colour_a_lists_row_draws_is_read_on_the_chosen_and_hovered_rows_grounds_too()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        IReadOnlyList<(string Path, Microsoft.CodeAnalysis.SyntaxNode Root)> files = UiSyntax(token);
        Dictionary<Microsoft.CodeAnalysis.SyntaxTree, string> pathOf = files.ToDictionary(f => f.Root.SyntaxTree, f => f.Path);
        Dictionary<string, string[]> readOn = ReadOnPairs.Where(p => !p.Edge && !p.Apart).GroupBy(p => p.Fore).ToDictionary(g => g.Key, g => g.Select(p => p.Ground).Distinct().ToArray());
        Dictionary<string, string[]> apart = ReadOnPairs.Where(p => p.Apart).GroupBy(p => p.Fore).ToDictionary(g => g.Key, g => g.Select(p => p.Ground).Distinct().ToArray());
        string[] rowGrounds = [TokenKeys.RowSelected, TokenKeys.Hover];
        string[] areas = readOn[TokenKeys.Text];
        string[] colours = [.. SourceColours(TokensSource(), "Dark").Select(c => c.Key)];
        // Each style class's colours, of a style naming the control's own classes alone.
        Dictionary<string, HashSet<string>> classColours = [];
        XDocument shell = XDocument.Load(Path.Combine(Passenger.Tests.Debugging.Helpers.Debuggees.Root, "src", "Passenger.App", "Theme", "Shell.axaml"));
        foreach (XElement style in shell.Descendants().Where(e => e.Name.LocalName == "Style" && e.Attribute("Selector") is not null))
        {
            string own = ((string)style.Attribute("Selector")!).Split(" /template/ ")[0];
            string[] given = [.. style.Elements().Where(s => s.Name.LocalName == "Setter" && (string?)s.Attribute("Property") is "Foreground" or "Fill" or "Stroke")
                .Select(s => Regex.Match((string?)s.Attribute("Value") ?? string.Empty, @"^\{DynamicResource (Passenger\.[\w.]+)\}$").Groups[1].Value).Where(k => k.Length > 0)];
            if (given.Length > 0 && !own.Contains(' ', StringComparison.Ordinal) && !own.Contains('>', StringComparison.Ordinal))
            {
                foreach (string named in Regex.Matches(own, @"\.(\w+)").Select(m => m.Groups[1].Value))
                {
                    if (!classColours.TryGetValue(named, out HashSet<string>? some))
                    {
                        classColours[named] = some = [];
                    }
                    some.UnionWith(given);
                }
            }
        }
        string? Constant(Type home, string name) => home.GetField(name, BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as string;
        SortedDictionary<string, SortedSet<string>> undeclared = new(StringComparer.Ordinal);
        HashSet<string> seen = [];
        Dictionary<Microsoft.CodeAnalysis.SyntaxNode, RowCode> rows = RowsCode(files, deep: true);
        foreach ((Microsoft.CodeAnalysis.SyntaxNode row, (HashSet<Microsoft.CodeAnalysis.SyntaxNode> code, bool strip)) in rows)
        {
            if (strip)
            {
                continue;
            }
            HashSet<string> drawn = [TokenKeys.Text];
            foreach (Microsoft.CodeAnalysis.SyntaxNode node in code.SelectMany(part => part.DescendantNodesAndSelf()))
            {
                switch (node)
                {
                    case Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax { Identifier.ValueText: nameof(TokenKeys) }, Name: { } key }
                        when Constant(typeof(TokenKeys), key.Identifier.ValueText) is { } named:
                        drawn.Add(named);
                        break;
                    case Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax { Identifier.ValueText: nameof(StyleClasses) }, Name: { } style }
                        when Constant(typeof(StyleClasses), style.Identifier.ValueText) is { } named && classColours.TryGetValue(named, out HashSet<string>? given):
                        drawn.UnionWith(given);
                        break;
                    case Syntax.IdentifierNameSyntax { Identifier.ValueText: nameof(RowIcon) or nameof(RowGlyphs) or nameof(RowExpander) or nameof(ToolButtons) }:
                        drawn.Add(TokenKeys.Icon);
                        break;
                    // A key made of a prefix and a name: every colour of that prefix, written whole or as ThemeResources.KeyOf takes it.
                    case Syntax.InterpolatedStringExpressionSyntax { Contents: [Syntax.InterpolatedStringTextSyntax { TextToken.ValueText: { } start }, ..] } made:
                        string? prefix = start.StartsWith("Passenger.", StringComparison.Ordinal) ? start
                            : made.Parent is Syntax.ArgumentSyntax { Parent.Parent: Syntax.InvocationExpressionSyntax { Expression: Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(ThemeResources.KeyOf) } } }
                                ? "Passenger." + start : null;
                        drawn.UnionWith(prefix is null ? [] : colours.Where(c => c.StartsWith(prefix, StringComparison.Ordinal)));
                        break;
                }
            }
            seen.UnionWith(drawn);
            // A ground of the row's own: a colour another it draws is read on.
            HashSet<string> grounds = [.. drawn.Where(g => drawn.Any(d => readOn.GetValueOrDefault(d)?.Contains(g) == true))];
            IEnumerable<string> unread = drawn.Where(c => readOn.TryGetValue(c, out string[]? on) && !rowGrounds.All(on.Contains) && !grounds.Contains(c) && !on.Any(grounds.Contains));
            // A ground of the row's own read on nothing itself and no area's, the words' (a tag's), set apart from the chosen and hovered rows' grounds.
            IEnumerable<string> unapart = grounds.Where(g => !readOn.ContainsKey(g) && !areas.Contains(g) && !rowGrounds.All(apart.GetValueOrDefault(g, []).Contains));
            foreach (string colour in unread.Concat(unapart))
            {
                if (!undeclared.TryGetValue(colour, out SortedSet<string>? drawing))
                {
                    undeclared[colour] = drawing = new(StringComparer.Ordinal);
                }
                drawing.Add($"{pathOf[row.SyntaxTree]}:{row.GetLocation().GetLineSpan().StartLinePosition.Line + 1}");
            }
        }
        Assert.True(undeclared.Count == 0, $"{undeclared.Count} colours a list's row draws are read on no chosen or hovered row, so such a row may draw them unreadably or lose a tag's ground: declare "
            + "each read on RowSelected and Hover in Tokens.axaml (a tag's ground read:Apart) and work it out against those rows in tools/themes.py and ThemePalettes:\n"
            + string.Join("\n", undeclared.Select(u => $"{u.Key}, drawn by the rows at {string.Join(", ", u.Value.Take(3))}{(u.Value.Count > 3 ? $" and {u.Value.Count - 3} more" : "")}")));
        Assert.True(rows.Count > 80 && seen.IsSupersetOf([TokenKeys.Syntax_Constant, TokenKeys.Test_Failed, TokenKeys.FileIcon_Red, TokenKeys.Link]),
            $"Only {rows.Count} rows were read, drawing {string.Join(", ", seen.Order(StringComparer.Ordinal))}: the search no longer reads what a row draws");
    }

    /// <summary>No margin, padding, spacing or border is given a number of its own outside the theme files: each is a step
    /// of the one scale (Gaps) or a line of Hairlines, so like things stand alike in every window, and Theme/'s styles
    /// write only the steps' numbers. A number that is content's own drawing, not the window's spacing, is allowed below,
    /// saying why.</summary>
    [Fact]
    public void No_margin_padding_spacing_or_border_is_a_number_of_its_own_but_a_step_of_the_one_scale()
    {
        Regex number = new(@"(?<![\w.])\d+(?:\.\d+)?(?![\w.])");
        Regex thickness = new(@"new Thickness\(|\bThickness\s+\w+\s*(?:=>|=)\s*new\(|\b(?:Margin|Padding|BorderThickness)\s*=\s*new\(|Thickness\.Parse\(");
        Regex spacing = new(@"\b(?:Spacing|ItemSpacing|LineSpacing|RowSpacing|ColumnSpacing)\s*=\s*");
        Regex named = new(@"const double (\w*(?:Gap|Gutter|Inset|Pad|Padding|Margin|Spacing|Indent)\w*)\s*=\s*([^;]+);");
        Regex attribute = new(@"\b(?:Margin|Padding|BorderThickness|Spacing|ItemSpacing|LineSpacing|RowSpacing|ColumnSpacing)=""([^""{][^""]*)""");
        Regex setter = new(@"Property=""(Margin|Padding|Spacing|ItemSpacing|LineSpacing|RowSpacing|ColumnSpacing)""\s+Value=""([^""{][^""]*)""");
        Regex selector = new(@"<Style Selector=""([^""]*)""");
        double[] steps = [.. typeof(Gaps).GetFields().Where(f => f.IsLiteral).Select(f => (double)f.GetRawConstantValue()!)];
        // Halving (a mark centred in its column) names no room of its own.
        bool HasNumber(string written) => number.Matches(Regex.Replace(written, @"/\s*2(?![\d.])", "/ half"))
            .Any(m => double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture) != 0);
        List<string> found = [];
        foreach ((string path, string text) in UiFiles(theme: true))
        {
            if (path.Contains("/Theme/", StringComparison.Ordinal))
            {
                if (path.EndsWith(".axaml", StringComparison.Ordinal))
                {
                    string[] themeLines = text.Split('\n');
                    string styled = string.Empty;
                    for (int i = 0; i < themeLines.Length; i++)
                    {
                        if (selector.Match(themeLines[i]) is { Success: true } style)
                        {
                            styled = style.Groups[1].Value;
                        }
                        // A rendered Markdown document's own type and spacing, as its page draws it.
                        if (styled.Contains(".md", StringComparison.Ordinal) || styled.Contains("MarkdownBlocks", StringComparison.Ordinal))
                        {
                            continue;
                        }
                        foreach (Match match in setter.Matches(themeLines[i]))
                        {
                            if (!number.Matches(match.Groups[2].Value).Select(m => Math.Abs(double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture)))
                                .Any(n => n != 0 && !steps.Contains(n)))
                            {
                                continue;
                            }
                            found.Add($"{path}:{i + 1}: {match.Value} (each number one of Gaps' steps: {string.Join(", ", steps.Distinct())})");
                        }
                    }
                }
                continue;
            }
            List<(int At, string What)> own = [];
            if (path.EndsWith(".axaml", StringComparison.Ordinal))
            {
                foreach (Match match in attribute.Matches(text))
                {
                    if (HasNumber(match.Groups[1].Value))
                    {
                        own.Add((match.Index, match.Value));
                    }
                }
                foreach (Match match in setter.Matches(text))
                {
                    if (HasNumber(match.Groups[2].Value))
                    {
                        own.Add((match.Index, match.Value));
                    }
                }
            }
            else
            {
                string code = string.Join('\n', text.Split('\n').Select(l => l.TrimStart().StartsWith("//", StringComparison.Ordinal) ? string.Empty : l));
                foreach (Match match in thickness.Matches(code))
                {
                    string written = Bracketed(code, match.Index + match.Length - 1);
                    if (HasNumber(written))
                    {
                        own.Add((match.Index, match.Value + written + ")"));
                    }
                }
                foreach (Match match in spacing.Matches(code))
                {
                    string written = Expression(code, match.Index + match.Length);
                    if (HasNumber(written))
                    {
                        own.Add((match.Index, match.Value + written));
                    }
                }
                foreach (Match match in named.Matches(code))
                {
                    if (HasNumber(match.Groups[2].Value))
                    {
                        own.Add((match.Index, match.Value));
                    }
                }
            }
            foreach ((int at, string what) in own.Where(o => !ContentsSpacing(path, o.What)).OrderBy(o => o.At))
            {
                found.Add($"{path}:{LineOf(text, at)}: {what}");
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} margins, paddings, spacings or borders are given numbers of their own, so they stand otherwise than their "
            + $"like elsewhere: give each a step of Gaps (Gaps.Normal, new Thickness(Gaps.Wide, 0)) or a line of Hairlines, through the shared piece it "
            + $"belongs to where there is one:\n{string.Join("\n", found)}");
    }

    /// <summary>No view scrolls by a wheel's turn a step of its own: each that moves with the wheel takes its rows from
    /// WheelSteps.Rows, so a notch moves what the system or Settings says everywhere (#3251). A wheel's delta multiplied by a
    /// number, or a step kept by name (a WheelStep), fails, naming its line.</summary>
    [Fact]
    public void No_view_scrolls_by_a_wheel_step_of_its_own()
    {
        Regex own = new(@"\bDelta\b(?:\.[XY])?\)?\s*\*\s*\d|\b\d+(?:\.\d+)?\s*\*\s*\(?\s*(?:\w+\.)*Delta\b|\b\w*WheelStep\w*\s*=");
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/WheelSteps.cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => !l.Text.TrimStart().StartsWith("//", StringComparison.Ordinal) && own.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(found.Length == 0, $"{found.Length} views move with the wheel by a step of their own, so a notch moves them otherwise than the system "
            + $"or Settings says and otherwise than every other view: take the rows from WheelSteps.Rows:\n{string.Join("\n", found)}");
        Assert.Matches(own, "            Offset += new Vector(e.Delta.X, e.Delta.Y) * 40;");
        Assert.Matches(own, "        wheelLines += e.Delta.Y * 3;");
        Assert.Matches(own, "    private const double WheelStep = 50;");
        Assert.DoesNotMatch(own, "        Vector rows = WheelSteps.Rows(e, new Size(ListRow.Height, ListRow.Height), strip.Viewport.Width / ListRow.Height);");
    }

    /// <summary>Every timeline's time is TimeAxis's (Passenger.App.Charts): where a time stands across, the stretch shown and
    /// chosen, the ticks' round steps and words, the wheel's zoom and pan and the keys' meaning, so the profiler's timeline and
    /// the Debug window's overview and plot place time alike. A drawn control laying round steps of its own (Math.Log10), or
    /// placing a time across a run's span or a slot's spread by hand, fails here, naming its line; each timeline holds the axis.</summary>
    [Fact]
    public void Every_timelines_time_axis_is_TimeAxis()
    {
        Regex byHand = new(@"Math\.Log10\(|/\s*\(\s*[\w.]*EndMs\s*-\s*[\w.]*StartMs\s*\)|\bSpread\(\w+\)\s*/|/\s*Spread\(");
        List<(string Path, string Text)> drawn = [.. UiFiles().Where(f => f.Path.StartsWith("src/Passenger.App/", StringComparison.Ordinal) && f.Path.EndsWith(".cs", StringComparison.Ordinal)
            && f.Text.Contains("override void Render(DrawingContext", StringComparison.Ordinal))];
        string[] found = [.. drawn.SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: {m.Value}"))];
        string[] apart = [.. drawn.Where(f => Path.GetFileName(f.Path).Contains("Timeline", StringComparison.Ordinal) && !f.Text.Contains("TimeAxis.", StringComparison.Ordinal)).Select(f => f.Path)];
        Assert.True(drawn.Count >= 10, $"Only {drawn.Count} sources draw themselves: the search no longer finds the drawn controls");
        Assert.True(found.Length == 0, $"{found.Length} drawn controls place time or lay its ticks by hand, so one timeline's axis differs from another's: "
            + $"place each on a TimeAxis (X, TimeAt, Across, DrawTicks):\n{string.Join("\n", found)}");
        Assert.True(apart.Length == 0, $"These timelines draw time without a TimeAxis: {string.Join(", ", apart)}");
        Assert.Matches(byHand, "    private double X(double ms, double width) => Label + ((ms - whole.StartMs) / (whole.EndMs - whole.StartMs) * width);");
        Assert.Matches(byHand, "        double power = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(rough, 0.001))));");
        Assert.Matches(byHand, "        at >= moments ? width - LiveSlot / 2 : (at + 0.5) * Spread(width) / Math.Max(1, moments);");
        Assert.DoesNotMatch(byHand, "        at >= moments ? width - LiveSlot / 2 : TimeAxis.Across(at + 0.5, 0, Math.Max(1, moments), Spread(width));");
        Assert.True(typeof(Passenger.App.Profiling.Timeline).GetProperty(nameof(Passenger.App.Profiling.Timeline.TimeAxis))?.PropertyType == typeof(Passenger.App.Charts.TimeAxis),
            "The profiler's timeline holds no TimeAxis");
    }

    /// <summary>No word is given a size of its own outside the theme files: each takes a step of the one type ramp
    /// (TypeRamp) through the class that says its role (caption, code, badgeText, a heading's), or the body's, so like words
    /// stand alike in every window; Theme/'s styles write only the ramp's sizes, and the body's resource is its Body.</summary>
    [Fact]
    public void No_font_size_is_a_number_of_its_own_but_a_step_of_the_type_ramp()
    {
        Regex number = new(@"(?<![\w.])\d+(?:\.\d+)?(?![\w.])");
        Regex assigned = new(@"(?<!\w)FontSize\s*=(?!=)");
        Regex attribute = new(@"(?<![\w.])FontSize=""([^""{][^""]*)""");
        Regex setter = new(@"Property=""(?:TextElement\.)?FontSize""\s+Value=""([^""{][^""]*)""");
        Regex selector = new(@"<Style Selector=""([^""]*)""");
        Regex body = new(@"<x:Double x:Key=""Passenger\.BodySize"">([^<]*)</x:Double>");
        double[] steps = [.. typeof(TypeRamp).GetFields().Where(f => f.IsLiteral).Select(f => (double)f.GetRawConstantValue()!).Distinct().Order()];
        bool HasNumber(string written) => number.IsMatch(written);
        List<string> found = [];
        bool bodyGiven = false;
        foreach ((string path, string text) in UiFiles(theme: true))
        {
            string[] lines = text.Split('\n');
            if (path.Contains("/Theme/", StringComparison.Ordinal))
            {
                if (!path.EndsWith(".axaml", StringComparison.Ordinal))
                {
                    continue;
                }
                string styled = string.Empty;
                for (int i = 0; i < lines.Length; i++)
                {
                    if (selector.Match(lines[i]) is { Success: true } style)
                    {
                        styled = style.Groups[1].Value;
                    }
                    if (body.Match(lines[i]) is { Success: true } bodySize)
                    {
                        bodyGiven = true;
                        if (double.Parse(bodySize.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) != TypeRamp.Body)
                        {
                            found.Add($"{path}:{i + 1}: {bodySize.Value} (the body is TypeRamp.Body, {TypeRamp.Body})");
                        }
                    }
                    // A rendered Markdown document's own type, as its page draws it.
                    if (styled.Contains(".md", StringComparison.Ordinal) || styled.Contains("MarkdownBlocks", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    foreach (Match match in setter.Matches(lines[i]))
                    {
                        if (!double.TryParse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, out double size) || !steps.Contains(size))
                        {
                            found.Add($"{path}:{i + 1}: {match.Value} (each size one of TypeRamp's steps: {string.Join(", ", steps)})");
                        }
                    }
                }
                continue;
            }
            List<(int At, string What)> own = [];
            if (path.EndsWith(".axaml", StringComparison.Ordinal))
            {
                foreach (Match match in attribute.Matches(text).Concat(setter.Matches(text)))
                {
                    if (HasNumber(match.Groups[1].Value))
                    {
                        own.Add((match.Index, match.Value));
                    }
                }
            }
            else
            {
                string code = string.Join('\n', lines.Select(l => l.TrimStart().StartsWith("//", StringComparison.Ordinal) ? string.Empty : l));
                foreach (Match match in assigned.Matches(code))
                {
                    string written = Expression(code, match.Index + match.Length);
                    if (HasNumber(written))
                    {
                        own.Add((match.Index, match.Value + written));
                    }
                }
            }
            foreach ((int at, string what) in own.OrderBy(o => o.At))
            {
                found.Add($"{path}:{LineOf(text, at)}: {what.Trim()}");
            }
        }
        Assert.True(bodyGiven, "Shell.axaml names no Passenger.BodySize, so the window's words take Fluent's size, which no step of the ramp says");
        Assert.True(found.Count == 0, $"{found.Count} words are given a size of their own, so they stand otherwise than their like elsewhere: give each the "
            + $"class of its role on the type ramp (StyleClasses.Caption, Code, BadgeText, PaneTitle, PageTitle, HeroTitle; MutedText.Caption), or TypeRamp's "
            + $"step where a control draws its own text, and in Theme/ one of TypeRamp's sizes:\n{string.Join("\n", found)}");
    }

    /// <summary>No word is made bold or semibold outside the theme files but a run inside running text (a match, a
    /// Markdown span): a heading takes its class (paneTitle, pageTitle, heroTitle, toolTitle, DialogFooter's title) and a
    /// name standing out in its row <c>strong</c>, so every heading and every row's emphasis is one weight.</summary>
    [Fact]
    public void No_font_weight_is_given_outside_the_theme_but_to_a_run_inside_running_text()
    {
        Regex assigned = new(@"(?<!\w)FontWeight\s*=(?!=)");
        Regex attribute = new(@"<(\w+)\b[^<>]*?\bFontWeight=""[^""]*""");
        Regex run = new(@"\bRun\s*(?:\(|\{|\w+\s*=)|(?<!\w)run\.FontWeight");
        List<string> found = [];
        foreach ((string path, string text) in UiFiles())
        {
            if (path.EndsWith(".axaml", StringComparison.Ordinal))
            {
                found.AddRange(attribute.Matches(text).Where(m => m.Groups[1].Value != "Run").Select(m => $"{path}:{LineOf(text, m.Index)}: {m.Value}"));
                continue;
            }
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (!lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal) && assigned.IsMatch(lines[i]) && !run.IsMatch(lines[i]))
                {
                    found.Add($"{path}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} words are given a weight of their own, so one heading or row stands bolder or lighter than its like: "
            + $"give a heading its class (StyleClasses.PaneTitle, PageTitle, HeroTitle; a dialog's through DialogFooter.Headed or Question) and a "
            + $"name standing out in its row StyleClasses.Strong (Classes.Set where a row is shown again):\n{string.Join("\n", found)}");
    }

    [Fact]
    public void Every_style_class_the_code_names_and_every_setter_of_the_theme_takes_effect() => Cases.All(
        ("Every style class the code names is one a style takes", Every_style_class_the_code_names_is_one_a_style_takes),
        ("No setter of the theme is undone by a broader style after it", No_setter_of_the_theme_is_undone_by_a_broader_style_after_it));

    /// <summary>Every style class the code names is one a style takes: StyleClasses holds each class the theme's selectors
    /// name, C# names a class from there (or takes it by a parameter marked [IdentifierOf] StyleClasses), and XAML's
    /// Classes name only those. A class written as text in C#, or one in XAML no style takes, fails here naming its line:
    /// misspelt or unstyled, it changes nothing, with no error.</summary>
    private static void Every_style_class_the_code_names_is_one_a_style_takes()
    {
        string root = Passenger.Tests.Debugging.Helpers.Debuggees.Root;
        HashSet<string> styled = new(StringComparer.Ordinal);
        foreach (string theme in (string[])["Shell.axaml", "ControlThemes.axaml"])
        {
            foreach (Match selector in Regex.Matches(File.ReadAllText(Path.Combine(root, "src", "Passenger.App", "Theme", theme)), @"<Style\s[^>]*Selector=""([^""]*)"""))
            {
                styled.UnionWith(Regex.Matches(Regex.Replace(selector.Groups[1].Value, @"\[[^\]]*\]", string.Empty), @"\.([A-Za-z_][\w-]*)").Select(m => m.Groups[1].Value));
            }
        }
        string[] named = [.. typeof(StyleClasses).GetFields().Select(f => (string)f.GetRawConstantValue()!)];
        Assert.True(styled.Count > 100, $"Only {styled.Count} classes were found styled: the search no longer reads the theme's selectors");
        Assert.True(styled.SetEquals(named), $"StyleClasses is not the classes the styles take: it lacks {string.Join(", ", styled.Except(named))} "
            + $"and holds {string.Join(", ", named.Except(styled))}");

        Regex given = new(@"\bClasses\s*=\s*\{([^}]*)\}|\bClasses\.(?:Add|Contains|Set|Remove|Insert)\(\s*([^,)]*)|\bClasses:\s*\[([^\]]*)\]");
        Regex written = new(@"\bClasses=""([^""{]*)""|\bClasses\.([A-Za-z_][\w-]*)=");
        List<string> found = [];
        int checkedCount = 0;
        foreach ((string path, string text) in UiFiles(theme: true))
        {
            bool code = path.EndsWith(".cs", StringComparison.Ordinal);
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.TrimStart().StartsWith(code ? "//" : "<!--", StringComparison.Ordinal))
                {
                    continue;
                }
                foreach (Match match in (code ? given : written).Matches(line))
                {
                    string classes = string.Concat(match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value);
                    foreach (string one in code ? classes.Split(',') : classes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    {
                        string shown = one.Trim();
                        checkedCount++;
                        if (code && shown.Contains('"', StringComparison.Ordinal))
                        {
                            found.Add($"{path}:{i + 1}: {shown} is written as text");
                        }
                        else if (code && Regex.IsMatch(shown, @"^\w+$")
                            && !Regex.IsMatch(text, $@"\[IdentifierOf\(typeof\(StyleClasses\)\)\]\s*string\??\s+{Regex.Escape(shown)}\b"))
                        {
                            found.Add($"{path}:{i + 1}: {shown} is taken from somewhere other than StyleClasses");
                        }
                        else if (!code && !styled.Contains(shown))
                        {
                            found.Add($"{path}:{i + 1}: {shown} is no class a style takes");
                        }
                    }
                }
            }
        }
        Assert.True(checkedCount > 500, $"Only {checkedCount} classes were found named in the code: the search no longer reads it");
        Assert.True(found.Count == 0, $"{found.Count} classes the code names may be none a style takes, so a control given one looks as if it had none: "
            + $"name each from StyleClasses (a parameter that takes one marked [IdentifierOf(typeof(StyleClasses))]), and in XAML write only a class "
            + $"Shell.axaml or ControlThemes.axaml styles:\n{string.Join("\n", found)}");
    }

    /// <summary>No style of Shell.axaml sets a property that a broader style after it sets too: where both match, the later
    /// one's value stands, so the narrower one's (its selector the broader's with more classes, or with what it stands in
    /// before it) never shows, with no error. A selector the check cannot read part by part (:is, :not, a nesting) is passed
    /// over.</summary>
    private static void No_setter_of_the_theme_is_undone_by_a_broader_style_after_it()
    {
        string text = File.ReadAllText(Path.Combine(Passenger.Tests.Debugging.Helpers.Debuggees.Root, "src", "Passenger.App", "Theme", "Shell.axaml"));
        Regex compound = new(@"^([\w|]*)((?:\.[\w-]+|#[\w-]+|:[\w-]+|\[[^\]]*\])*)$");
        List<(int Line, string Selector, (string Before, string Type, string[] Parts)[] Chain, HashSet<string> Sets)> styles = [];
        foreach (Match style in Regex.Matches(text, @"<Style\s[^>]*Selector=""([^""]*)""[^>]*>(.*?)</Style>", RegexOptions.Singleline))
        {
            HashSet<string> sets = [.. Regex.Matches(style.Groups[2].Value, @"<Setter\s+Property=""([^""]+)""").Select(m => m.Groups[1].Value)];
            foreach (string alternative in style.Groups[1].Value.Split(','))
            {
                string selector = Regex.Replace(alternative.Trim(), @"\s+", " ");
                if (sets.Count > 0 && Chain(selector) is { } chain)
                {
                    styles.Add((LineOf(text, style.Index), selector, chain, sets));
                }
            }
        }
        // Each part after its combinator (" ", ">", "/template/"), by its type and the rest it names; null where one reads otherwise.
        (string Before, string Type, string[] Parts)[]? Chain(string selector)
        {
            string[] split = Regex.Split(selector, @"(\s*/template/\s*|\s*>\s*|\s)");
            List<(string Before, string Type, string[] Parts)> chain = [];
            for (int i = 0; i < split.Length; i += 2)
            {
                if (compound.Match(split[i]) is not { Success: true } read)
                {
                    return null;
                }
                string before = i == 0 ? string.Empty : split[i - 1].Trim() is { Length: > 0 } between ? between : " ";
                chain.Add((before, read.Groups[1].Value, [.. Regex.Matches(read.Groups[2].Value, @"\.[\w-]+|#[\w-]+|:[\w-]+|\[[^\]]*\]").Select(m => m.Value)]));
            }
            return [.. chain];
        }
        // Whether every control the broad selector's last parts match, the narrow one's do too.
        static bool Covers((string Before, string Type, string[] Parts)[] broad, (string Before, string Type, string[] Parts)[] narrow) =>
            broad.Length <= narrow.Length
            && Enumerable.Range(1, broad.Length).All(k => (broad[^k].Type.Length == 0 || broad[^k].Type == narrow[^k].Type) && broad[^k].Parts.All(narrow[^k].Parts.Contains)
                && (k == broad.Length ? broad.Length == narrow.Length || narrow[^k].Before is " " or ">" : broad[^k].Before == narrow[^k].Before));
        string[] found = [.. from narrow in styles.Index()
                             from broad in styles.Skip(narrow.Index + 1)
                             where broad.Line != narrow.Item.Line && Covers(broad.Chain, narrow.Item.Chain)
                             let both = narrow.Item.Sets.Intersect(broad.Sets).ToArray()
                             where both.Length > 0
                             select $"Shell.axaml:{narrow.Item.Line}: {narrow.Item.Selector} sets {string.Join(", ", both)}, which {broad.Selector} at line {broad.Line} sets after it"];
        Assert.True(styles.Count > 250, $"Only {styles.Count} styles were read: the check no longer reads Shell.axaml's selectors");
        Assert.True(found.Length == 0, $"{found.Length} setters of the theme never show, a broader style after each setting the same property: put the narrower "
            + $"style after the broader one:\n{string.Join("\n", found)}");
    }

    [Fact]
    public void Every_lists_keys_double_click_and_chosen_row_are_heard_through_ListKeys() => Cases.All(
        ("Every lists keys and double click are heard through ListKeys", Every_lists_keys_and_double_click_are_heard_through_ListKeys),
        ("A list takes the keys on its chosen row only through ListKeys Hold", A_list_takes_the_keys_on_its_chosen_row_only_through_ListKeys_Hold));

    /// <summary>A list hears what its chosen row does by the keys and a double click only through ListKeys.Act (TreeKeys
    /// for a tree, which takes it), ahead of its rows, which take Enter and Space for their choice before a handler of the
    /// list hears them, so Enter does what a double click does in every list: a list's key or double click heard any other
    /// way (its KeyDown or DoubleTapped, a handler added for them, an override, or a XAML attribute) fails here, naming its
    /// line.</summary>
    private void Every_lists_keys_and_double_click_are_heard_through_ListKeys()
    {
        Regex declared = new(@"\b(?:ListBox|TreeList)\??\s+(\w+)\b(?!\s*\()|\b(\w+)\s*=\s*new\s+(?:ListBox|TreeList)\b|<(?:ListBox|app:TreeList)\b[^>]*\bName=""(\w+)""");
        Regex subclass = new(@"\bclass\s+\w+\s*:\s*(?:ListBox|TreeList)\b");
        Regex heard = new(@"(?:\b([\w.]+)\.)?(?:(?:KeyDown|KeyUp|DoubleTapped)\s*[+-]=|AddHandler\(\s*(?:[\w.]+\.)?(?:KeyDownEvent|KeyUpEvent|DoubleTappedEvent)\b|override\s+void\s+(?:OnKeyDown|OnKeyUp|OnDoubleTapped)\()");
        Regex attribute = new(@"<(?:ListBox|app:TreeList)\b[^>]*\b(?:KeyDown|KeyUp|DoubleTapped)=""");
        (string Path, string Text)[] files = [.. UiFiles()];
        Dictionary<string, HashSet<string>> lists = files.ToDictionary(f => f.Path,
            f => declared.Matches(f.Text).SelectMany(m => m.Groups.Values.Skip(1)).Where(g => g.Success).Select(g => g.Value).ToHashSet(StringComparer.Ordinal));
        HashSet<string> anywhere = [.. lists.Values.SelectMany(n => n)];
        List<string> found = [];
        foreach ((string path, string text) in files.Where(f => !f.Path.EndsWith("/ListKeys.cs", StringComparison.Ordinal)))
        {
            bool isList = subclass.IsMatch(text);
            foreach (Match match in heard.Matches(text))
            {
                string line = text.Split('\n')[LineOf(text, match.Index) - 1].TrimStart();
                string? on = match.Groups[1].Success ? match.Groups[1].Value : null;
                bool list = on is null or "this" ? isList : on.Contains('.') ? anywhere.Contains(on[(on.LastIndexOf('.') + 1)..]) : lists[path].Contains(on);
                if (list && !line.StartsWith("//", StringComparison.Ordinal))
                {
                    found.Add($"{path}:{LineOf(text, match.Index)}: {match.Value.Trim()}");
                }
            }
            found.AddRange(attribute.Matches(text).Select(m => $"{path}:{LineOf(text, m.Index)}: {m.Value.Trim()}"));
        }
        Assert.True(anywhere.Count > 30 && files.Sum(f => Regex.Count(f.Text, @"\b(?:ListKeys\.Act|TreeKeys\.Attach<)")) > 40,
            $"The rule found {anywhere.Count} lists declared and few taking ListKeys, so it no longer reads how lists are written");
        Assert.True(found.Count == 0, $"{found.Count} lists hear their keys or double click by a handler of their own, which the rows' own Enter and Space go "
            + $"ahead of, or which does other than Enter does: give each its acts through ListKeys.Act (TreeKeys.Attach for a tree):\n{string.Join("\n", found)}");
    }

    /// <summary>A list takes the keys on its chosen row only through ListKeys.Hold (TreeKeys moving them as a tree's rows
    /// move): a ListBox refuses Focus(), so a list given the keys that way gets none, and a row's container given them by
    /// hand misses a row out of sight or none chosen. Focus() on a ListBox, a TreeList or a class of theirs, or on a row
    /// taken from one by ContainerFromIndex or ContainerFromItem, fails here, naming its line.</summary>
    private void A_list_takes_the_keys_on_its_chosen_row_only_through_ListKeys_Hold()
    {
        (string Path, string Text)[] files = [.. UiFiles()];
        HashSet<string> kinds = ["ListBox", "TreeList"];
        Regex subclass = new(@"\bclass\s+(\w+)\s*:\s*(\w+)\b");
        for (int before = 0; before != kinds.Count;)
        {
            before = kinds.Count;
            kinds.UnionWith(files.SelectMany(f => subclass.Matches(f.Text)).Where(m => kinds.Contains(m.Groups[2].Value)).Select(m => m.Groups[1].Value));
        }
        string kind = string.Join("|", kinds.Order(StringComparer.Ordinal));
        Regex declared = new($@"\b(?:{kind})\??\s+(\w+)\b(?!\s*\()|\b(\w+)\s*=\s*new\s+(?:{kind})\b|<(?:\w+:)?(?:{kind})\b[^>]*\bName=""(\w+)""");
        Regex isList = new($@"\bclass\s+\w+\s*:\s*(?:{kind})\b");
        Regex focused = new(@"(?:\b([\w.]+?)\??\.(?:Container(?:FromIndex|FromItem)\((?:[^()]|\([^()]*\))*\)\??\.)?|(?<![\w.?]))Focus\(");
        Dictionary<string, HashSet<string>> lists = files.ToDictionary(f => f.Path,
            f => declared.Matches(f.Text).SelectMany(m => m.Groups.Values.Skip(1)).Where(g => g.Success).Select(g => g.Value).ToHashSet(StringComparer.Ordinal));
        HashSet<string> anywhere = [.. lists.Values.SelectMany(n => n)];
        List<string> found = [];
        foreach ((string path, string text) in files.Where(f => !f.Path.EndsWith("/ListKeys.cs", StringComparison.Ordinal) && !f.Path.EndsWith("/TreeKeys.cs", StringComparison.Ordinal)))
        {
            // A view's code names the lists its XAML declares.
            HashSet<string> here = path.EndsWith(".axaml.cs", StringComparison.Ordinal) && lists.TryGetValue(path[..^3], out HashSet<string>? xaml) ? [.. lists[path], .. xaml] : lists[path];
            string[] lines = text.Split('\n');
            foreach (Match match in focused.Matches(text))
            {
                string line = lines[LineOf(text, match.Index) - 1].TrimStart();
                string? on = match.Groups[1].Success ? match.Groups[1].Value : null;
                bool list = on is null or "this" ? isList.IsMatch(text) && !Regex.IsMatch(line, @"\b(?:void|bool)\s+Focus\(")
                    : on.Contains('.') ? anywhere.Contains(on[(on.LastIndexOf('.') + 1)..]) : here.Contains(on);
                if (list && !line.StartsWith("//", StringComparison.Ordinal))
                {
                    found.Add($"{path}:{LineOf(text, match.Index)}: {line.Trim()}");
                }
            }
        }
        Assert.True(anywhere.Count > 30 && files.Sum(f => Regex.Count(f.Text, @"\bListKeys\.Hold\(")) > 15,
            $"The rule found {anywhere.Count} lists declared and few given the keys through ListKeys.Hold, so it no longer reads how lists are written");
        Assert.True(found.Count == 0, $"{found.Count} lists are given the keys by Focus(), which a ListBox refuses and a row's container takes only where "
            + $"it is laid out and chosen, leaving the keys nowhere: give each its chosen row the keys through ListKeys.Hold:\n{string.Join("\n", found)}");
    }

    /// <summary>A path in the state's cache is StateStore.Cache's (CacheIn's for a window's state folder), so every cache
    /// lives in the one folder a clean-up or a portable copy finds: a cache path built from a state folder by hand fails
    /// here, naming its line.</summary>
    [Fact]
    public void Every_path_in_the_states_cache_is_StateStores_Cache()
    {
        Regex byHand = new(@"Path\.Combine\(\s*[^,;]*\b(?:StateFolder|DefaultRoot|stateFolder|root)\b[^,;]*,\s*""cache""");
        string[] found = [.. UiFiles().Where(f => f.Path.StartsWith("src/Passenger.App/", StringComparison.Ordinal) && !f.Path.EndsWith("/State/StateStore.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} cache paths are built from a state folder by hand, so one cache may drift from the state's: "
            + $"name each with StateStore.Cache or StateStore.CacheIn:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "    private static string Folder => Path.Combine(State.StateStore.DefaultRoot, \"cache\", \"godot\");");
        Assert.Matches(byHand, "        string cache = System.IO.Path.Combine(stateFolder(), \"cache\", \"containers\");");
    }

    /// <summary>The open files' texts read off the window's thread are taken as OpenTexts (EditorArea.Texts), so every reader
    /// passes over a tab holding no text of its file (an asset's, a workbook's) and finds a path however it is spelled: a
    /// dictionary of the open files' snapshots made anywhere else fails here, naming its line. Those of a set of files alone
    /// are kept apart: MSBuild's files changed since saved, which an evaluation reads in the disk's place, the XAML service's
    /// own files, and the GDScript files a Godot project's read takes as strings.</summary>
    [Fact]
    public void Every_read_of_the_open_files_texts_is_OpenTexts()
    {
        Regex byHand = new(@"\b\w+(?:\.TryAdd\(\s*\w+\.Path\s*,|\[\s*\w+\.Path\s*\]\s*=)\s*\w+\.Text\.Snapshot\b");
        string[] apart = ["/Editors/OpenTexts.cs", "/MSBuild/MSBuildService.cs", "/Xaml/XamlService.cs", "/CSharp/CodeActions.GDScript.cs"];
        string[] found = [.. UiFiles().Where(f => !apart.Any(a => f.Path.EndsWith(a, StringComparison.Ordinal)))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} places gather the open files' texts by hand, so one reads a tab's stand-in as its file's text or "
            + $"misses a path spelled otherwise: take them as Editors.Texts():\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "            open.TryAdd(document.Path, document.Text.Snapshot);");
    }

    /// <summary>A tab of no file (a diff's, a tool window's, DB Deck's table or diagram) is told by OpenDocument.OfNoFile, and
    /// the file shown asked of EditorArea.ActiveFile, so every place asking for the file shown passes over the same tabs and
    /// none takes a made-up path for one: those kinds listed by hand, two together, fail here, naming the line, as does the
    /// shown tab's Path asked where OpenDocument.FilePath says whether it names a file.</summary>
    [Fact]
    public void Every_tab_of_no_file_is_told_by_OfNoFile()
    {
        Regex byHand = new(@"\b(?:Diff|Tool|DatabaseTab)(?::\s*null|\s+is\s+null)\s*(?:,|&&)\s*(?:\w+\.)*(?:Diff|Tool|DatabaseTab)(?::\s*null|\s+is\s+null)");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/Workspace/OpenDocument.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} places tell a tab of no file by hand, so one may take a table's or a tool window's tab for a file "
            + $"and name its made-up path: ask OfNoFile, or EditorArea.ActiveFile for the file shown:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        Editors.Active is { Diff: null, Tool: null } shown");
        Assert.Matches(byHand, "        if (document.Tool is null && document.DatabaseTab is null)");
        Regex pathOfShown = new(@"\bActive\?\.Path\b");
        string[] asked = [.. UiFiles().SelectMany(f => pathOfShown.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(asked.Length == 0, $"{asked.Length} places take the path of whatever tab is shown for a file's, a table's made up one too: "
            + $"ask Active?.FilePath, null where the tab is of no file and no diff, or EditorArea.ActiveFile:\n{string.Join("\n", asked)}");
        Assert.Matches(pathOfShown, "        string? shown = Editors.Active?.Path;");
    }

    /// <summary>A handler of a session's parts acts only while that session is the window's through MainWindow.WhileBound,
    /// so none acts on a window that took another: a handler guarding itself by hand fails here, naming its line. One with
    /// more to it than the session (a debugger's own, a session not ended) says both in its own guard.</summary>
    [Fact]
    public void Every_handler_of_a_sessions_parts_acts_while_bound_through_WhileBound()
    {
        Regex byHand = new(@"\+=\s*\(\w+,\s*\w+\)\s*=>\s*\{\s*if\s*\(\s*session\s*==\s*next\s*\)\s*\{");
        string[] found = [.. UiFiles().Where(f => f.Path.StartsWith("src/Passenger.App/MainWindow.", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} handlers of a session's parts guard themselves by hand, so one may act on a window that took another: "
            + $"run each through WhileBound(next, ...):\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        next.HoldsChanged += (_, _) =>\n        {\n            if (session == next)\n            {");
    }

    /// <summary>What follows a tool window's view while it shows follows it through ToolWindow.FollowShown, so each takes the
    /// view's build and every show and hide alike: a window's Built and IsShown heard by hand together fails here, naming
    /// its line.</summary>
    [Fact]
    public void Every_follow_of_a_tool_windows_shown_state_is_FollowShown()
    {
        Regex byHand = new(@"\.Built\s*\+=[^;]*;\s*[\w.]+\.PropertyChanged\s*\+=");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/Docking/ToolWindow.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} places follow a tool window's build and shown state by hand, so one may miss its first show: "
            + $"follow each with ToolWindow.FollowShown:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        window.Built += (_, _) => Follow();\n        window.PropertyChanged += (_, change) =>");
    }

    /// <summary>A graph's edge is drawn by GraphEdges, so every graph's curves and heads are one shape: a curve bent through
    /// two points drawn anywhere else fails here, naming its line. A diff's bands between its two sides are no edges, kept
    /// apart.</summary>
    [Fact]
    public void Every_graphs_edge_is_drawn_by_GraphEdges()
    {
        Regex byHand = new(@"\bCubicBezierTo\(");
        string[] apart = ["/GraphEdges.cs", "/Vcs/DiffStrip.cs"];
        string[] found = [.. UiFiles().Where(f => !apart.Any(a => f.Path.EndsWith(a, StringComparison.Ordinal)))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} graph edges are drawn by hand, so one graph's curves and heads differ from another's: "
            + $"draw each with GraphEdges.Curve and one of its heads (Open, Filled, Hollow):\n{string.Join("\n", found)}");
    }

    /// <summary>A chart's scale is ValueScale's (its range, a value's place, its axis's words), every chart a ValueChart (its
    /// tip, its peer) and a pane's charts share one AxisColumn: a drawn control fitting a value to its room by hand, (value -
    /// low) / (high - low), or drawing a value's words outside the charts' files, a chart of the four kinds that is no
    /// ValueChart, or one of several a source makes sharing no column fails here, naming its line. A timeline's time is
    /// TimeAxis's (Every_timelines_time_axis_is_TimeAxis).</summary>
    [Fact]
    public void Every_charts_scale_is_ValueScales_and_every_chart_a_ValueChart()
    {
        Regex fitted = new(@"\(\s*[A-Za-z_][\w.]*\s*-\s*[A-Za-z_][\w.]*\s*\)\s*/\s*\(\s*[A-Za-z_][\w.]*\s*-\s*[A-Za-z_][\w.]*\s*\)");
        Regex labelled = new(@"\b(?:Numbers\.(?:Words|Column|Percent)|Durations\.Words|Sizes\.Words|ProfilingWords\.Milliseconds)\([^;]*\)\.Shown");
        string[] apart = ["/Charts/ValueScale.cs"];
        List<(string Path, string Text)> drawn = [.. UiFiles().Where(f => f.Path.StartsWith("src/Passenger.App/", StringComparison.Ordinal) && f.Path.EndsWith(".cs", StringComparison.Ordinal)
            && f.Text.Contains("override void Render(DrawingContext", StringComparison.Ordinal) && !apart.Any(a => f.Path.EndsWith(a, StringComparison.Ordinal)))];
        string[] found = [.. drawn.SelectMany(f => fitted.Matches(f.Text).Concat(labelled.Matches(f.Text)).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: {m.Value}"))];
        Type[] charts = [typeof(Sparkline), typeof(Passenger.App.Profiling.FrameChart), typeof(Passenger.App.Profiling.FlameGraph), typeof(Passenger.App.ToolWindows.TimelineTrend).GetNestedType("Chart", System.Reflection.BindingFlags.NonPublic)!];
        string[] apartFromIt = [.. charts.Where(chart => !chart.IsAssignableTo(typeof(Passenger.App.Charts.ValueChart))).Select(chart => chart.Name)];
        Assert.True(drawn.Count >= 10, $"Only {drawn.Count} sources outside the charts' own draw themselves: the search no longer finds the drawn controls");
        Assert.True(found.Length == 0, $"{found.Length} drawn controls fit a value to their room or draw a value's words by hand, so one chart's range, axis "
            + $"and words differ from another's: draw each on a ValueScale (At, DrawAxis, DrawMark) as a ValueChart:\n{string.Join("\n", found)}");
        Assert.True(apartFromIt.Length == 0, $"These charts are no ValueChart, so they say nothing at the pointer or to a screen reader: {string.Join(", ", apartFromIt)}");
        string kinds = string.Join("|", typeof(Passenger.App.Charts.ValueChart).Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(Passenger.App.Charts.ValueChart)) && !type.IsNested).Select(type => type.Name));
        Regex made = new($@"\bnew\s+(?:{kinds})\s*\(|\b(?:{kinds})\s+\w+\s*=\s*new\s*\(");
        string[] apartInPane = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal))
            .Select(f => (f.Path, f.Text, Made: made.Matches(f.Text)))
            .Where(f => f.Made.Count > 1)
            .SelectMany(f => f.Made.Where(m => !f.Text[m.Index..f.Text.IndexOf(';', m.Index)].Contains("Column =", StringComparison.Ordinal))
                .Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: {m.Value}"))];
        Assert.True(apartInPane.Length == 0, $"{apartInPane.Length} charts of a pane of several share no axis column, so their plots begin at different places "
            + $"and one moment stands apart on each: give the pane's charts one AxisColumn (Column):\n{string.Join("\n", apartInPane)}");
    }

    /// <summary>A connection string's secrets are marked by DatabaseKinds.MarkSecrets, so every one found, typed or kept is
    /// masked by the same keys: a connection string's keys walked for secrets by hand fails here, naming its line.</summary>
    [Fact]
    public void Every_connection_strings_secrets_are_marked_by_DatabaseKinds()
    {
        Regex byHand = new(@"foreach\s*\(\s*string\s+\w+\s+in\s+\w+\.Keys\s*\)\s*\{\s*if\s*\(\s*(?:Containers\.)?ContainerSecrets\.Secret\(\w+\)\s*\)");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/Database/DatabaseKinds.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} connection strings' secrets are marked by hand, so one may leave a secret unmasked another masks: "
            + $"mark each with DatabaseKinds.MarkSecrets:\n{string.Join("\n", found)}");
    }

    /// <summary>A popup or list removes its chosen row on the keymap's Delete (ListKeys.Removes: a search popup's with nothing
    /// searched for through SearchPopup.Remove, a list's through ListActs.Remove, which takes a lone Backspace too), so every
    /// one takes one rule: a popup or a list's own keys matching the Delete or Backspace key by hand fails here, naming its line.</summary>
    [Fact]
    public void Every_popup_and_list_removes_its_chosen_row_on_the_keymaps_Delete()
    {
        Regex byHand = new(@"\bKey\.(?:Delete|Back)\b");
        Regex list = new(@"\bListKeys\.Act\(|\bTreeKeys\.Attach\b|:\s*SearchPopup<");
        string[] found = [.. UiFiles().Where(f => f.Path.StartsWith("src/Passenger.App/", StringComparison.Ordinal) && !f.Path.EndsWith("/ListKeys.cs", StringComparison.Ordinal)
                && (f.Path.EndsWith("Popup.cs", StringComparison.Ordinal) || list.IsMatch(f.Text)))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} places in popups and lists match Delete or Backspace by hand, so one removes a row on keys another "
            + $"leaves alone (a Mac's ⌘⌫, a lone ⌫): take the keymap's Delete through ListKeys.Removes, SearchPopup.Remove or ListActs.Remove:\n{string.Join("\n", found)}");
    }

    /// <summary>The other Passengers running are found by Updater.OthersRunning, each by its executable as the system started
    /// it: a look among the processes named Passenger made anywhere else in the App fails here, naming its line.</summary>
    [Fact]
    public void Every_look_for_the_other_Passengers_running_is_Updater_OthersRunning()
    {
        Regex byHand = new(@"GetProcessesByName\(\s*""Passenger""\s*\)");
        string[] found = [.. UiFiles().Where(f => f.Path.StartsWith("src/Passenger.App/", StringComparison.Ordinal) && !f.Path.EndsWith("/Updates/Updater.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} places look for the other Passengers by hand, so one may take a process another passes over: "
            + $"find them with Updater.OthersRunning:\n{string.Join("\n", found)}");
    }

    /// <summary>Marks on a file's lines that come off once a line's text changes follow an edit through AnchoredLine.Edited,
    /// so each list of them follows and drops one way: a mark's anchor followed and its line read again by hand fails here,
    /// naming its line.</summary>
    [Fact]
    public void Every_line_mark_follows_an_edit_through_AnchoredLine_Edited()
    {
        Regex byHand = new(@"\.At\.Follow\(\);\s*if\s*\(\s*!AnchoredLine\.Reads\(");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/Workspace/AnchoredLine.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} lists of line marks follow an edit by hand, so one may keep a mark another drops: "
            + $"follow each with AnchoredLine.Edited:\n{string.Join("\n", found)}");
    }

    /// <summary>A tree's row opened or closed shows the rows under it through TreeRows.Follow, so every tree opens and closes
    /// its rows one way: a row's rows put in on one branch and taken out on the other by hand fails here, naming its line.</summary>
    [Fact]
    public void Every_trees_row_opens_and_closes_through_TreeRows_Follow()
    {
        Regex byHand = new(@"\.Open\((\w+),[^;]*;\s*\}\s*else[^{]*\{[^}]*\.Close\(\1\)|\.Close\((\w+)\);\s*\}\s*else[^{]*\{[^}]*\.Open\(\2,");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/TreeRows.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} trees open and close a row's rows by hand, so one may leave its rows as they were: "
            + $"show them with TreeRows.Follow:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "            rows.Open(row, row.Children);\n        }\n        else\n        {\n            rows.Close(row);");
        Assert.Matches(byHand, "            rows.Close(row);\n        }\n        else if (row.Expands)\n        {\n            row.IsExpanded = true;\n            rows.Open(row, row.Below);");
    }

    /// <summary>What a second ask for an action under way is told comes from ActionWork.Busy(id), so every refusal names the
    /// work's stage one way: the work found and told by hand fails here, naming its line.</summary>
    [Fact]
    public void Every_busy_action_is_told_by_ActionWork_Busy()
    {
        Regex byHand = new(@"ActionWork\.Busy\([^()]*\.Of\(");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/ActionWork.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} busy actions are told by hand: tell each with the work's Busy(id):\n{string.Join("\n", found)}");
    }

    /// <summary>The element a designer's picture has chosen is outlined by ElementOutline, so the XAML preview's and a form's
    /// outlines stand alike: an outline sized round a box by hand fails here, naming its line.</summary>
    [Fact]
    public void Every_chosen_elements_outline_is_an_ElementOutline()
    {
        Regex byHand = new(@"\.Width\s*=\s*\w+\.Width\s*\+\s*\(2\s*\*\s*\w+\)");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/ElementOutline.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} outlines are sized round a box by hand, so one designer's outline drifts from another's: "
            + $"draw each with ElementOutline.Around:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        outline.Width = box.Width + (2 * OutlineWidth);");
    }

    /// <summary>A name made of another's words with hyphens (an id, a service's name) is Hyphenated's, so every such name is
    /// made one way: a run of hyphens collapsed by hand fails here, naming its line.</summary>
    [Fact]
    public void Every_hyphenated_name_is_Hyphenateds()
    {
        Regex byHand = new(@"\[\^1\]\s*!=\s*'-'");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/Hyphenated.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} names are hyphenated by hand, so two of one name may differ: make each with Hyphenated.Of:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "            else if (made.Length > 0 && made[^1] != '-')");
    }

    /// <summary>A tool window's tab, atop its pane or along an edge, is made by WindowTabs, so every one shows, reads to a
    /// screen reader and follows its window's title one way: a window's tab made anywhere else fails here, naming its
    /// line.</summary>
    [Fact]
    public void Every_tool_windows_tab_is_made_by_WindowTabs()
    {
        Regex byHand = new(@"\bnew\s*(?:Border)?\s*\(\)\s*\{\s*Classes\s*=\s*\{\s*StyleClasses\.Tab\s*\}\s*,\s*Tag\s*=");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/Docking/WindowTabs.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} tool windows' tabs are made by hand, so their look, keys and screen reader's name drift from the others': "
            + $"make each with WindowTabs.Of:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        Border tab = new() { Classes = { StyleClasses.Tab }, Tag = window.Id, Focusable = true };");
    }

    /// <summary>Every tool window's filter is the one piece: given its keys over its list by ListFilter (Down into the list,
    /// Enter acting there, Escape emptying it, typing on the list going on in it) and placed in its bar by ToolBars, held to
    /// its room in a bar at the bar's inset, named anew only by SearchBox.Rename. A filter of Find's keys not given to ListFilter,
    /// or one given keys, a margin, a place, a placeholder or a name of its own, and text typed on a list handed to a field by
    /// hand, each fails here, naming its line.</summary>
    [Fact]
    public void Every_tool_windows_filter_is_the_one_ListFilter_in_the_one_bar()
    {
        Regex finding = new(@"\b(\w+)\s*=\s*(?:Passenger\.App\.)?SearchBox\.Finding\(");
        Regex over = new(@"\bListFilter\.Over\(\s*(\w+)\s*,");
        Regex typedOn = new(@"\.Text\s*\+=\s*e\.Text\b");
        List<string> found = [];
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/ListFilter.cs", StringComparison.Ordinal)))
        {
            HashSet<string> given = [.. over.Matches(text).Select(m => m.Groups[1].Value)];
            foreach (Match made in finding.Matches(text))
            {
                if (!given.Contains(made.Groups[1].Value))
                {
                    found.Add($"{path}:{LineOf(text, made.Index)}: {made.Groups[1].Value} is a filter of Find's keys no ListFilter.Over gives its keys");
                }
            }
            foreach (string filter in given.Concat(finding.Matches(text).Select(m => m.Groups[1].Value)).Distinct())
            {
                found.AddRange(Own(filter).Matches(text).Select(m => $"{path}:{LineOf(text, m.Index)}: {m.Value}"));
                if (!text.Contains($"ToolBars.Filter({filter})", StringComparison.Ordinal) && !text.Contains("ToolBars.Flow(", StringComparison.Ordinal))
                {
                    found.Add($"{path}: {filter} stands in a bar not made by ToolBars.Filter or ToolBars.Flow");
                }
            }
            found.AddRange(typedOn.Matches(text).Select(m => $"{path}:{LineOf(text, m.Index)}: {m.Value}"));
        }
        Assert.True(found.Count == 0, $"{found.Count} tool windows' filters are their own, so their room, their keys, their placeholder and what typing on "
            + $"their list does drift from the others': give each its keys by ListFilter.Over, its place by ToolBars.Filter or ToolBars.Flow and a new name by "
            + $"SearchBox.Rename:\n{string.Join("\n", found)}");
        Assert.Matches(typedOn, "                search.Text += e.Text;");
        Assert.Matches(Own("momentsFilter"), "        momentsFilter[ShownWords.PlaceholderTextProperty] = filtering;");

        // What a filter is given by hand: keys, a margin, a place, a placeholder or a name.
        static Regex Own(string filter) => new($@"\b{filter}\.(?:Margin\s*=|KeyDown\s*\+=|AddHandler\(|PlaceholderText\s*=)|\bToolBars\.Top\(\s*{filter}\s*\)"
            + $@"|\b{filter}\[(?:Grid\.|ShownWords\.(?:PlaceholderText|Name)Property\])|\bActionTips\.SetWords\(\s*{filter}\b");
    }

    /// <summary>Every tree indents its rows one way, ListRow.Indent's step a level from where a list's rows start, with no
    /// inset of its own: a level's indent worked out anywhere else fails here, naming its line.</summary>
    [Fact]
    public void Every_trees_indent_is_ListRows_one_step_a_level_from_one_inset()
    {
        Regex byHand = new(@"\*\s*Gaps\.Indent\b|\bGaps\.Indent\s*\*|\bRowExpander\.Column\s*\*|\*\s*RowExpander\.Column\b");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/ListRow.cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => byHand.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(found.Length == 0, $"{found.Length} trees indent their rows by hand, so a level steps and a tree starts otherwise than every "
            + $"other tree: give each row ListRow.Indent(depth):\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "            line.Margin = new Thickness(Gaps.Normal + (row.Depth * Gaps.Indent), 0, Gaps.Normal, 0);");
        Assert.Matches(byHand, "            line.Margin = new Thickness(RowExpander.Column * node.Depth, 0, Gaps.Normal, 0);");
    }

    /// <summary>A row's detail beside its name (a framework, a kind and uses, the member a clone is in) is ListRow.BesideText,
    /// muted at the caption's size a normal step after the name: muted words given a step before them by hand fail here,
    /// naming their line.</summary>
    [Fact]
    public void Every_rows_detail_beside_its_name_is_ListRows_beside_text()
    {
        Regex stepBefore = new(@"\bMargin\s*=\s*new Thickness\(Gaps\.\w+, 0, 0, 0\)");
        Regex mutedThenStep = new(@"TextBlock (\w+) = MutedText\.(?:Of|Caption)\([^;]*;\s*\1\.Margin\s*=\s*new Thickness\(Gaps\.\w+, 0, 0, 0\)");
        static bool Caption(string statement) => statement.Contains("StyleClasses.Muted", StringComparison.Ordinal) && statement.Contains("StyleClasses.Caption", StringComparison.Ordinal);
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/ListRow.cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split(';').Where(statement => Caption(statement) && stepBefore.IsMatch(statement)).Select(statement => $"{f.Path}: {statement.Trim()}")
                .Concat(mutedThenStep.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}")))];
        Assert.True(found.Length == 0, $"{found.Length} rows make the detail beside their name by hand, so its size and its step from the name drift "
            + $"from every other row's: make each with ListRow.BesideText:\n{string.Join("\n", found)}");
        Assert.Matches(mutedThenStep, "        TextBlock detail = MutedText.Of(string.Empty);\n        detail.Margin = new Thickness(Gaps.Normal, 0, 0, 0);");
    }

    /// <summary>Every kind of code symbol a language server names takes a lettered badge of its kind (an F# or Visual Basic
    /// module its own, a namespace a server names a module, written with modifiers or none, a namespace's), as do a scene's
    /// GameObject or node and a component, each its own, so no row of Structure, the breadcrumbs or Go to Symbol stands
    /// behind a blank dot or the wrong letter: a kind that falls to the blank badge fails here, naming it.</summary>
    [Fact]
    public void Every_kind_of_code_symbol_takes_a_badge_of_its_kind()
    {
        Passenger.Lsp.SymbolKind[] data = [Passenger.Lsp.SymbolKind.File, Passenger.Lsp.SymbolKind.Package, Passenger.Lsp.SymbolKind.String, Passenger.Lsp.SymbolKind.Number,
            Passenger.Lsp.SymbolKind.Boolean, Passenger.Lsp.SymbolKind.Array, Passenger.Lsp.SymbolKind.Object, Passenger.Lsp.SymbolKind.Key, Passenger.Lsp.SymbolKind.Null];
        string[] blank = [.. Enum.GetValues<Passenger.Lsp.SymbolKind>().Where(k => !data.Contains(k) && KindBadges.Of(k) == BadgeKind.Other).Select(k => k.ToString())];
        Assert.True(blank.Length == 0, $"{blank.Length} kinds of code symbol show the blank badge, where each reads as its kind: give each its badge in KindBadges:\n{string.Join("\n", blank)}");
        (string Letter, string Brush) node = Passenger.App.Navigation.SymbolPopup.Badge(Passenger.App.Navigation.SymbolRow.NodeKind);
        (string Letter, string Brush) component = Passenger.App.Navigation.SymbolPopup.Badge(Passenger.App.Navigation.SymbolRow.ComponentKind);
        Assert.True(node.Letter != component.Letter && node.Brush != component.Brush,
            "A scene's GameObject and a component it holds show one badge, its letter or its colour, so Structure cannot tell them apart at a glance");
        // TypeScript's server and F#'s name a namespace a module: its declaration's keyword says which it is.
        string[] declared = ["namespace Shapes {}", "export namespace Round {}", "declare namespace Ambient {}", "namespace rec Shop", "declare module \"shop\" {}", "module Pricing ="];
        string[] names = ["Shapes", "Round", "Ambient", "Shop", "\"shop\"", "Pricing"];
        Passenger.Text.TextSnapshot written = Passenger.Text.TextSnapshot.From(string.Join('\n', declared));
        Passenger.Lsp.DocumentSymbol[] symbols = [.. names.Select((name, line) => new Passenger.Lsp.DocumentSymbol(name, null, Passenger.Lsp.SymbolKind.Module,
            new(new(line, 0), new(line, declared[line].Length)), new(new(line, declared[line].IndexOf(name, StringComparison.Ordinal)), new(line, declared[line].IndexOf(name, StringComparison.Ordinal) + name.Length))))];
        Passenger.Lsp.SymbolKind[] read = [.. Passenger.App.ToolWindows.StructureView.OutlineOf(symbols, "shapes.ts", Passenger.Lsp.ServerLines.Of(written), cancel: TestContext.Current.CancellationToken).Rows.Select(r => r.Kind)];
        Assert.Equal([Passenger.Lsp.SymbolKind.Namespace, Passenger.Lsp.SymbolKind.Namespace, Passenger.Lsp.SymbolKind.Namespace, Passenger.Lsp.SymbolKind.Namespace,
            Passenger.Lsp.SymbolKind.Module, Passenger.Lsp.SymbolKind.Module], read);
    }

    /// <summary>Passenger's own templates (a Unity project, a WinUI app) word their options and the choices they make in the
    /// language in force, as a template's own are named as it names them, so New Project shows no English of Passenger's
    /// under another language: an option or choice of theirs left unworded fails here, naming it.</summary>
    [Fact]
    public void Passenger_own_templates_word_their_options_and_choices()
    {
        Passenger.App.Templates.TemplateVariant[] variants = [.. Passenger.App.Templates.OwnTemplates.UnityProject([]).Variants,
            .. Passenger.App.Templates.OwnTemplates.WinUIApp(["net11.0-windows10.0.19041.0"], null).Variants];
        string[] unworded = [.. variants.SelectMany(v => v.Options).SelectMany(o => (IEnumerable<string>)[.. o.Worded is null ? [o.Label] : Array.Empty<string>(),
            .. o.Choices.Where(c => c.Worded is null).Select(c => $"{o.Label}: {c.Label}")])];
        Assert.True(unworded.Length == 0, $"{unworded.Length} options or choices of Passenger's own templates show their English in every language: give each its Worded:\n{string.Join("\n", unworded)}");
    }

    /// <summary>Every list of code symbols marks each with its kind's badge one way (SymbolBadge shown by KindBadges, or the
    /// symbol popups' own row Structure lists by), so a type reads as a type in Coverage, Code Metrics, the dependency map
    /// and Hierarchy as it does in Structure and Go to Symbol: such a list without it fails here, naming the list.</summary>
    [Fact]
    public void Every_list_of_code_symbols_marks_each_with_its_kinds_badge()
    {
        string[] lists = ["/ToolWindows/CoverageView.cs", "/ToolWindows/CodeMetricsView.cs", "/DependencyMap/DependencyMapView.cs", "/ToolWindows/HierarchyView.cs"];
        Regex badged = new(@"\bSymbolBadge\s+(\w+)\s*=\s*SymbolBadge\.Of\(\);[\s\S]*\b\1\.Show\([^;]*\bKindBadges\.Of\(");
        // A MeasuredTree shows its rows' badges from its look's Badge, which such a list gives from KindBadges.
        Regex looked = new(@"\bnew\s+MeasuredTree<[\s\S]*\bBadge\s*=[^;]*?\bKindBadges\.Of\(");
        (string Path, string Text)[] files = [.. UiFiles()];
        Assert.Contains(files, f => f.Path.EndsWith("/ToolWindows/MeasuredTree.cs", StringComparison.Ordinal)
            && Regex.IsMatch(f.Text, @"\bSymbolBadge\?\s+(\w+)\s*=[^;]*SymbolBadge\.Of\(\);[\s\S]*\b\1\?\.Show\(look\.Badge"));
        string[] found = [.. lists.Where(list => !files.Any(f => f.Path.EndsWith(list, StringComparison.Ordinal) && (badged.IsMatch(f.Text) || looked.IsMatch(f.Text))))
            .Select(list => $"{list} lists code symbols with no SymbolBadge shown by KindBadges")];
        Assert.True(found.Length == 0, $"{found.Length} lists of code symbols mark their kinds otherwise than Structure and Go to Symbol, or not at all: "
            + $"give each row a SymbolBadge shown by KindBadges:\n{string.Join("\n", found)}");
        Assert.Contains(files, f => f.Path.EndsWith("/ToolWindows/StructureView.cs", StringComparison.Ordinal) && f.Text.Contains("SymbolPopup.ReusedRow", StringComparison.Ordinal));
        Assert.Matches(badged, "        SymbolBadge badge = SymbolBadge.Of();\n        x\n            badge.Show(row.Kind is { } kind ? KindBadges.Of(kind) : null);");
    }

    /// <summary>A menu's item is made by the shared pieces (ListMenus, MenuChoice, and the window's action menus in
    /// MainWindow.Menu), so every item shows only keys the keymap gives its action or its list's row does it by, and greys
    /// saying why: a MenuItem made anywhere else, or keys set beside an item by hand, fails here, naming its line. The
    /// terminal's menu stays its own: its keys are the terminal's, which no keymap gives, in a project without the App's.</summary>
    [Fact]
    public void Every_menu_item_is_made_by_the_shared_menu_pieces_and_shows_no_keys_written_by_hand()
    {
        string[] pieces = ["/ToolWindows/ListMenus.cs", "/MenuChoice.cs", "/MainWindow.Menu.cs"];
        string[] apart = ["src/Passenger.Terminal/TerminalView.cs"];
        Regex made = new(@"\bnew\s+MenuItem\b|\bMenuItem\s+\w+\s*=\s*new\s*\(|\bMenuItem\s+\w+\([^)]*\)\s*=>\s*new\s*\(");
        // The keymap's keys for an action are shown by ActionRegistry.ShowKeys, a list act's by ListMenus.
        Regex keys = new(@"\bInputGesture\s*=");
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !pieces.Any(p => f.Path.EndsWith(p, StringComparison.Ordinal)) && !apart.Contains(f.Path))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line.TrimStart())))
            .Where(l => !l.Text.StartsWith("//", StringComparison.Ordinal) && (made.IsMatch(l.Text) || (keys.IsMatch(l.Text) && !l.Path.EndsWith("/ActionRegistry.cs", StringComparison.Ordinal))))
            .Select(l => $"{l.Path}:{l.Line}: {l.Text}")];
        Assert.True(found.Length == 0, $"{found.Length} menu items are made, or given keys, by hand, so their keys are written beside them rather than taken from "
            + $"the keymap or the list's acts, and one greyed may say nothing of why: make each through ListMenus (Item, Keyed, Open, Source, Edit, Remove, "
            + $"Toggle, Sub, Heading, Notice) or MenuChoice:\n{string.Join("\n", found)}");
        Assert.Matches(made, "            MenuItem item = new() { Header = name };");
        Assert.Matches(made, "        static MenuItem Heading(string text) => new() { Header = text, IsEnabled = false };");
        Assert.Matches(made, "menu.Items.Add(new MenuItem { Header = \"Local\", IsEnabled = false });");
        Assert.DoesNotMatch(made, "        MenuItem item = ListMenus.Item(header, run);");
    }

    /// <summary>Every key the window names in words (a tip, a placeholder, a status, a label, a note) is the keymap's for an
    /// action (ActionTips) or KeyWords' for a key no action owns, so a person on another keymap or system reads their own
    /// keys: a key written as words by hand (a modifier's symbol, a modifier's name before a + or held for something, a
    /// function key in brackets, a key pressed or held by its name) and a key turned into words anywhere but KeyWords fail
    /// here, naming the line. The formatter itself (Keymap.cs) is apart.</summary>
    [Fact]
    public void Every_key_named_in_words_is_the_keymaps_or_KeyWords()
    {
        Regex byHand = new(@"[⌘⌥⇧⌃⏎⎋⇥⌫⌦↩]|\b(?:Ctrl|Control|Alt|Option|Shift|Cmd|Command|Win|Meta)\+|\((?:Shift\+)?F\d{1,2}\)"
            + @"|\b(?:Ctrl|Alt|Shift|Cmd|Option)\s+for\s"
            + @"|\b(?:[Pp]ress|[Hh]old|by|or|and|with)\s+(?:Escape|Esc|Enter|Return|Tab|Backspace|Space|Ctrl|Alt|Shift|Cmd)\b(?!\s*(?:key|bar)s?\b)"
            + @"|\b(?:Escape|Esc|Enter|Return|Tab|Backspace)\s+to\s+(?!the\b)[a-z]");
        Regex formatted = new(@"\.Display\(\)|\bKeystroke\.Shown\(");
        string[] apart = ["/KeyWords.cs", "src/Passenger.Editor/Keymap.cs"];
        string[] found = [.. UiFiles().Where(f => !apart.Any(a => f.Path.EndsWith(a, StringComparison.Ordinal)))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line.Trim())))
            .Where(l => !l.Text.StartsWith("//", StringComparison.Ordinal) && !l.Text.StartsWith("<!--", StringComparison.Ordinal)
                && (byHand.IsMatch(l.Text) || formatted.IsMatch(l.Text)))
            .Select(l => $"{l.Path}:{l.Line}: {l.Text}")];
        Assert.True(found.Length == 0, $"{found.Length} keys are named in words by hand, so a person on another keymap or system reads keys that "
            + $"are not theirs: name an action's keys through ActionTips and any other key through KeyWords:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "    private static string Keys(string key) => OperatingSystem.IsMacOS() ? $\"⌘{key}\" : $\"Ctrl+{key}\";");
        Assert.Matches(byHand, "        ToolTip.SetTip(maskOn, \"File mask (Alt+K)\");");
        Assert.Matches(byHand, "        Button jump = ToolButtons.Of(IconKeys.Edit, \"Jump to Source (F4)\", AskForSource);");
        Assert.Matches(byHand, "        ToolTip.SetTip(label, \"Drag left or right to change it: Shift for faster, Alt for finer\");");
        Assert.Matches(byHand, "            parts.Say($\"Select Element: point at a control in {live.Name} and click it, or press Escape there\");");
        Assert.Matches(byHand, "        Message?.Invoke(this, \"Smart Step Into: choose a call with the arrow keys or Tab, Enter to step into it, Escape to leave\");");
        Assert.Matches(byHand, "            \"A plain click on a file's row opens it, the keys staying in the Explorer. Off, a double-click or Enter opens it. \"");
        Assert.Matches(formatted, "            string keys = AppActions.Keymap().ShortcutsFor(AppActions.HighlightUsages).FirstOrDefault()?.Display() ?? \"the action\";");
        Assert.DoesNotMatch(byHand, "        ToolTip.SetTip(maskOn, ActionTips.Named(\"File mask\", KeyWords.Of(MaskKey)));");
        Assert.DoesNotMatch(byHand, "        new(D.EditorPage, \"Show whitespaces\", \"whitespace spaces tabs dots arrows invisible characters appearance\"));");
        Assert.DoesNotMatch(byHand, "        new(D.EditorPage, \"Vim mode's Ctrl keys\", \"vim keys ctrl control conflict keymap\",");
    }

    /// <summary>Parts side by side lie in a ShrinkingRow, whose words end in an ellipsis where it has no room for them, whole
    /// in their tip: a horizontal StackPanel in a row a list reuses (round its Showing, a row's class or method a list makes
    /// it with, a method of the App's that code calls) fails here, naming its line, as does one anywhere holding words set
    /// to trim, as it lays each part at its whole width, the row's edge cutting the last mid-letter (#2462, #2464).</summary>
    [Fact]
    public void Every_rows_parts_side_by_side_are_a_ShrinkingRow_never_a_horizontal_StackPanel()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        IReadOnlyList<(string Path, Microsoft.CodeAnalysis.SyntaxNode Root)> files = UiSyntax(token);
        Dictionary<Microsoft.CodeAnalysis.SyntaxTree, string> pathOf = files.ToDictionary(f => f.Root.SyntaxTree, f => f.Path);
        HashSet<Microsoft.CodeAnalysis.SyntaxNode> rows = [.. RowsCode(files, deep: false).Values.SelectMany(row => row.Code)];
        SortedSet<string> found = new(StringComparer.Ordinal);
        foreach (Microsoft.CodeAnalysis.SyntaxNode row in rows)
        {
            Syntax.TypeDeclarationSyntax? type = row.AncestorsAndSelf().OfType<Syntax.TypeDeclarationSyntax>().FirstOrDefault();
            bool stacks = type?.BaseList?.Types.Any(t => TypeName(t.Type) == nameof(StackPanel)) == true;
            foreach (Syntax.AssignmentExpressionSyntax set in row.DescendantNodes().OfType<Syntax.AssignmentExpressionSyntax>())
            {
                Syntax.BaseObjectCreationExpressionSyntax? made = (set.Parent as Syntax.InitializerExpressionSyntax)?.Parent as Syntax.BaseObjectCreationExpressionSyntax;
                if (set is { Left: Syntax.IdentifierNameSyntax { Identifier.ValueText: "Orientation" }, Right: Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Horizontal" } }
                    && (made is null ? stacks : MadeType(made) == nameof(StackPanel)))
                {
                    int line = ((Microsoft.CodeAnalysis.SyntaxNode?)made ?? set).GetLocation().GetLineSpan().StartLinePosition.Line;
                    found.Add($"{pathOf[set.SyntaxTree]}:{line + 1}: {set.SyntaxTree.GetText(token).Lines[line].ToString().Trim()}");
                }
            }
        }
        Assert.True(rows.Count > 60, $"Only {rows.Count} rows a list reuses were found: the search no longer reads them");
        Assert.True(found.Count == 0, $"{found.Count} rows lay their parts side by side in a horizontal StackPanel, which lays each at its whole width, "
            + $"so the row's edge cuts the last mid-letter with no ellipsis: lay each out in a ShrinkingRow, what must stay whole kept so (KeepsWidth):\n{string.Join("\n", found)}");

        // Anywhere else in the App, words set to trim among a horizontal StackPanel's parts, made in it or added to it by name.
        SortedSet<string> untrimmed = new(StringComparer.Ordinal);
        foreach ((string path, Microsoft.CodeAnalysis.SyntaxNode root) in files)
        {
            foreach (Syntax.TypeDeclarationSyntax type in root.DescendantNodes().OfType<Syntax.TypeDeclarationSyntax>())
            {
                HashSet<string> trimmed = Named(type, made => MadeType(made) == nameof(TextBlock) && Sets(made, nameof(TextBlock.TextTrimming), v => v is not Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "None" }));
                trimmed.UnionWith(type.DescendantNodes().OfType<Syntax.AssignmentExpressionSyntax>()
                    .Where(a => a.Left is Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax, Name.Identifier.ValueText: nameof(TextBlock.TextTrimming) }
                        && a.Right is not Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "None" })
                    .Select(a => ((Syntax.IdentifierNameSyntax)((Syntax.MemberAccessExpressionSyntax)a.Left).Expression).Identifier.ValueText));
                HashSet<string> stacks = Named(type, Across);
                bool Trims(Syntax.ExpressionSyntax part) => part switch
                {
                    Syntax.IdentifierNameSyntax name => trimmed.Contains(name.Identifier.ValueText),
                    // A card's link, whose words trim by its style.
                    Syntax.InvocationExpressionSyntax { Expression: Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax { Identifier.ValueText: nameof(PopupFrame) }, Name.Identifier.ValueText: nameof(PopupFrame.Action) } } => true,
                    Syntax.ObjectCreationExpressionSyntax made => TypeName(made.Type) == nameof(TextBlock) && Sets(made, nameof(TextBlock.TextTrimming), v => v is not Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "None" }),
                    _ => false,
                };
                foreach (Syntax.BaseObjectCreationExpressionSyntax made in type.DescendantNodes().OfType<Syntax.BaseObjectCreationExpressionSyntax>().Where(Across))
                {
                    if (made.Initializer!.Expressions.OfType<Syntax.AssignmentExpressionSyntax>().Any(a => a is { Left: Syntax.IdentifierNameSyntax { Identifier.ValueText: "Children" }, Right: Syntax.InitializerExpressionSyntax parts } && parts.Expressions.Any(Trims)))
                    {
                        untrimmed.Add(Place(path, made));
                    }
                }
                foreach (Syntax.InvocationExpressionSyntax call in type.DescendantNodes().OfType<Syntax.InvocationExpressionSyntax>())
                {
                    if (call.Expression is Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add" or "Insert", Expression: Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Children", Expression: Syntax.IdentifierNameSyntax stack } }
                        && stacks.Contains(stack.Identifier.ValueText) && call.ArgumentList.Arguments.Any(a => Trims(a.Expression)))
                    {
                        untrimmed.Add(Place(path, call));
                    }
                }
            }
        }
        Assert.True(untrimmed.Count == 0, $"{untrimmed.Count} horizontal StackPanels hold words set to trim, which a StackPanel lays at their whole width, so they never "
            + $"end in an ellipsis and run on past their room: lay each out in a ShrinkingRow, what must stay whole kept so (KeepsWidth):\n{string.Join("\n", untrimmed)}");

        // A row's detail (ListRow.DetailText) laid anywhere but last in its ShrinkingRow, as a DockPanel measures it before the name (#2802).
        SortedSet<string> before = new(StringComparer.Ordinal);
        int details = 0;
        foreach ((string path, Microsoft.CodeAnalysis.SyntaxNode root) in files)
        {
            foreach (Syntax.TypeDeclarationSyntax type in root.DescendantNodes().OfType<Syntax.TypeDeclarationSyntax>().Where(t => t.Parent is not Syntax.TypeDeclarationSyntax))
            {
                HashSet<string> named = [.. type.DescendantNodes().OfType<Syntax.VariableDeclaratorSyntax>().Where(v => IsDetail(v.Initializer?.Value)).Select(v => v.Identifier.ValueText)
                    .Concat(type.DescendantNodes().OfType<Syntax.AssignmentExpressionSyntax>().Where(a => a.Left is Syntax.IdentifierNameSyntax && IsDetail(a.Right))
                        .Select(a => ((Syntax.IdentifierNameSyntax)a.Left).Identifier.ValueText))];
                details += named.Count;
                bool Detail(Syntax.ExpressionSyntax part) => IsDetail(part) || part is Syntax.IdentifierNameSyntax name && named.Contains(name.Identifier.ValueText);
                foreach (Syntax.BaseObjectCreationExpressionSyntax made in type.DescendantNodes().OfType<Syntax.BaseObjectCreationExpressionSyntax>())
                {
                    if (made.Initializer?.Expressions.OfType<Syntax.AssignmentExpressionSyntax>().FirstOrDefault(a => a.Left is Syntax.IdentifierNameSyntax { Identifier.ValueText: "Children" })?.Right
                        is Syntax.InitializerExpressionSyntax parts && parts.Expressions.Any(Detail)
                        && (MadeType(made) != nameof(ShrinkingRow) || !parts.Expressions.SkipWhile(p => !Detail(p)).All(Detail)))
                    {
                        before.Add(Place(path, made));
                    }
                }
                foreach (Syntax.InvocationExpressionSyntax call in type.DescendantNodes().OfType<Syntax.InvocationExpressionSyntax>())
                {
                    if (call.Expression is Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add" or "Insert" } added
                        && added.Expression is Syntax.IdentifierNameSyntax { Identifier.ValueText: "Children" } or Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Children" }
                        && call.ArgumentList.Arguments.Any(a => Detail(a.Expression)))
                    {
                        before.Add(Place(path, call));
                    }
                }
            }
        }
        Assert.True(details > 12, $"Only {details} rows' details were found: the search no longer reads them");
        Assert.True(before.Count == 0, $"{before.Count} rows' details (ListRow.DetailText) are laid other than last in a ShrinkingRow, so the row cuts its name before "
            + $"its detail: lay each last in its row's ShrinkingRow, which gives it way first:\n{string.Join("\n", before)}");

        static bool IsDetail(Syntax.ExpressionSyntax? made) => made is Syntax.InvocationExpressionSyntax
        {
            Expression: Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax { Identifier.ValueText: nameof(ListRow) }, Name.Identifier.ValueText: nameof(ListRow.DetailText) },
        };

        static bool Sets(Syntax.BaseObjectCreationExpressionSyntax made, string property, Func<Syntax.ExpressionSyntax, bool> value) =>
            made.Initializer?.Expressions.OfType<Syntax.AssignmentExpressionSyntax>().Any(a => a.Left is Syntax.IdentifierNameSyntax named && named.Identifier.ValueText == property && value(a.Right)) == true;

        static bool Across(Syntax.BaseObjectCreationExpressionSyntax made) => MadeType(made) == nameof(StackPanel)
            && Sets(made, nameof(StackPanel.Orientation), v => v is Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Horizontal" });

        // The variables and fields of a type given a control so made, by name.
        static HashSet<string> Named(Syntax.TypeDeclarationSyntax type, Func<Syntax.BaseObjectCreationExpressionSyntax, bool> made) =>
            [.. type.DescendantNodes().OfType<Syntax.VariableDeclaratorSyntax>().Where(v => v.Initializer?.Value is Syntax.BaseObjectCreationExpressionSyntax given && made(given)).Select(v => v.Identifier.ValueText)
                .Concat(type.DescendantNodes().OfType<Syntax.AssignmentExpressionSyntax>().Where(a => a is { Left: Syntax.IdentifierNameSyntax, Right: Syntax.ObjectCreationExpressionSyntax given } && made(given))
                    .Select(a => ((Syntax.IdentifierNameSyntax)a.Left).Identifier.ValueText))];

        string Place(string path, Microsoft.CodeAnalysis.SyntaxNode node)
        {
            int line = node.GetLocation().GetLineSpan().StartLinePosition.Line;
            return $"{path}:{line + 1}: {node.SyntaxTree.GetText(token).Lines[line].ToString().Trim()}";
        }
    }

    /// <summary>Every tag, symbol kind's badge, solution's initials and filter chip is made by Tags or FilterChip, so a tag's
    /// words stand at one step and colour, a badge at one size, and a filter clears one way everywhere: their classes named
    /// anywhere else fail here, naming the line. The title bar's project badge, made in its XAML, wears the initials' class.</summary>
    [Fact]
    public void Every_tag_badge_and_chip_is_made_by_Tags_or_FilterChip()
    {
        Regex byHand = new(@"\bStyleClasses\.(?:Tag|KindBadge|Initials|Chip)\b|Classes=""[^""]*\b(?:tag|kindBadge|initials|chip)\b");
        string[] owners = ["/Tags.cs", "/FilterChip.cs"];
        string[] found = [.. UiFiles().Where(f => !owners.Any(o => f.Path.EndsWith(o, StringComparison.Ordinal)))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => byHand.IsMatch(l.Text) && !(l.Path.EndsWith("/MainWindow.axaml", StringComparison.Ordinal) && l.Text.Contains("Name=\"ProjectBadge\"", StringComparison.Ordinal)))
            .Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(found.Length == 0, $"{found.Length} tags, badges or chips are made by hand, so their words' size, colour and room drift from every "
            + $"other's: make each with Tags (Of, Method, Kind, Initials) or a FilterChip:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        return new Border { Classes = { StyleClasses.Tag }, Child = text };");
        Assert.Matches(byHand, "                <Border Classes=\"kindBadge\" Width=\"16\">");
        Assert.DoesNotMatch(byHand, "        Border tag = Tags.Of(words);");
    }

    /// <summary>A link stands at the size of the words beside it, by the type ramp's class, and takes the keys as every other
    /// does (its shortcut, where it has one, still its own): a link given a font size or kept off the keys fails here,
    /// naming its line.</summary>
    [Fact]
    public void Every_link_takes_a_step_of_the_ramp_and_the_keys()
    {
        Regex link = new(@"\bStyleClasses\.Link\b|Classes=""[^""]*\blink\b");
        Regex own = new(@"\bFontSize\b|\bFocusable\s*=\s*false\b|\bFocusable=""False""");
        string[] found = [.. UiFiles().SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => link.IsMatch(l.Text) && own.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(found.Length == 0, $"{found.Length} links take a size of their own or are kept off the keys, so they stand or answer apart from "
            + $"every other: give each the ramp's class of the words it sits in, and leave it the keys:\n{string.Join("\n", found)}");
        Assert.Matches(link, "        Button open = new() { Classes = { StyleClasses.Link }, Focusable = false };");
    }

    /// <summary>A ShrinkingRow's part names the least it gives way to by ShrinkingRow.Least, never by a MinWidth, which pads
    /// a shorter part to it, so a short name (a branch, a run configuration) stands apart from the part after it: a MinWidth
    /// on a ShrinkingRow's part in the window's XAML fails here, naming its line (#2954).</summary>
    [Fact]
    public void A_ShrinkingRows_parts_give_way_to_their_ShrinkingRow_Least_never_a_MinWidth()
    {
        List<string> found = [];
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith(".axaml", StringComparison.Ordinal)))
        {
            foreach (XElement row in XDocument.Parse(text, LoadOptions.SetLineInfo).Root!.DescendantsAndSelf().Where(e => e.Name.LocalName == nameof(ShrinkingRow)))
            {
                found.AddRange(row.Elements().Where(part => part.Attribute("MinWidth") is not null)
                    .Select(part => $"{path}:{((System.Xml.IXmlLineInfo)part).LineNumber}: {part.Name.LocalName} {(string?)part.Attribute("Name")}"));
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} parts of a ShrinkingRow give their least as a MinWidth, which pads a shorter name to it and leaves a gap "
            + $"wider than the row's others after it: give each its least as ShrinkingRow.Least:\n{string.Join("\n", found)}");
    }

    /// <summary>What a list or a pane says while it has nothing to show is an EmptyState, so its words stand, wrap and link
    /// to what would fill it one way everywhere: the empty words' class given anywhere else fails here, naming its line.</summary>
    [Fact]
    public void Every_empty_state_is_an_EmptyState()
    {
        Regex byHand = new(@"\bStyleClasses\.EmptyText\b|Classes=""[^""]*\bemptyText\b");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/EmptyState.cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => byHand.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}")];
        Assert.True(found.Length == 0, $"{found.Length} empty states are made by hand, so their words, room and offer drift from every other's: "
            + $"make each an EmptyState:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        placeholder = new TextBlock { Classes = { StyleClasses.EmptyText } };");
        Assert.Matches(byHand, "                <TextBlock Name=\"Hint\" Classes=\"emptyText\" Text=\"Nothing open\" />");
    }

    /// <summary>A view telling its side the height it keeps and the most it has to show (IWantsHeight) reads them as it would
    /// stand whole, measured at an infinite height: read from what its place cut, a want shrinks with its place, which then
    /// never grows back. A view so telling that measures nothing whole fails here, naming its file.</summary>
    [Fact]
    public void Every_view_telling_its_side_a_height_reads_it_whole()
    {
        Regex tells = new(@"\bclass\s+\w+\s*:[^{]*\bIWantsHeight\b");
        Regex whole = new(@"\.Measure\(new Size\([^;]*double\.PositiveInfinity\)\)");
        string[] views = [.. UiFiles().Where(f => tells.IsMatch(f.Text)).Select(f => f.Path)];
        string[] found = [.. UiFiles().Where(f => tells.IsMatch(f.Text) && !whole.IsMatch(f.Text)).Select(f => f.Path)];
        Assert.True(views.Length >= 3 && found.Length == 0, $"{found.Length} of the {views.Length} views telling their side a height read it from what their "
            + $"place cut, so a short side shrinks them for good: measure what each tells at double.PositiveInfinity first:\n{string.Join("\n", found)}");
        Assert.Matches(tells, "public sealed class PropertiesView : Panel, Docking.IWantsWidth, Docking.IWantsHeight");
        Assert.Matches(whole, "        heading.Measure(new Size(availableSize.Width, double.PositiveInfinity));");
    }

    /// <summary>Words to read and copy are SelectableWords, laid out whole at the width they measured at every display
    /// scale: a SelectableTextBlock made or derived from anywhere else fails here, naming its line (#2046).</summary>
    [Fact]
    public void Every_selectable_text_is_SelectableWords()
    {
        Regex byHand = new(@"\bnew SelectableTextBlock\b|:\s*SelectableTextBlock\b|\bSelectableTextBlock\s+\w+\s*=\s*new\(|<SelectableTextBlock\b");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/SelectableWords.cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => byHand.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(found.Length == 0, $"{found.Length} selectable texts are Avalonia's own, which at a display scale where their width falls on a pixel "
            + $"wrap their last word out of sight: make each a SelectableWords:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        text = new SelectableTextBlock");
        Assert.Matches(byHand, "public sealed class MarkdownText : SelectableTextBlock");
        Assert.Matches(byHand, "        SelectableTextBlock words = new()");
        Assert.DoesNotMatch(byHand, "    <Style Selector=\"SelectableTextBlock.mdText\">");
    }

    /// <summary>A tree row's chevron is a RowExpander, one column wide in every tree, turned while its row is open and kept
    /// for a row with nothing under it: a chevron of a row's own (RowIcon.Chevron or a chevron's key given to a RowIcon,
    /// swapped Right for Down) fails here, naming its line. A fold of a form's (FormFold) is no tree's row.</summary>
    [Fact]
    public void Every_tree_rows_chevron_is_a_RowExpander()
    {
        Regex byHand = new(@"\bRowIcon\.Chevron\(\)|\bDataKey\s*=[^;]*\bIconKeys\.Chevron(?:Down|Right)\b");
        string[] owners = ["/RowIcon.cs", "/RowExpander.cs", "/RowGlyphs.cs", "/FormFold.cs"];
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !owners.Any(o => f.Path.EndsWith(o, StringComparison.Ordinal)))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => byHand.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(found.Length == 0, $"{found.Length} tree rows draw a chevron of their own, so it stands, turns and takes a press otherwise than "
            + $"every other tree's: give each row a RowExpander:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "            chevron.DataKey = row.IsExpanded ? IconKeys.ChevronDown : IconKeys.ChevronRight;");
        Assert.Matches(byHand, "        RowIcon chevron = RowIcon.Chevron();");
    }

    /// <summary>The Explorer lists its names as NameOrder puts them, punctuation before digits before letters, alike on every
    /// machine: a sort of the Explorer's or file nesting's by a string comparer or comparison of its own fails here, naming
    /// its line, as OrdinalIgnoreCase puts a folder begun with an underscore after the letters (#2396).</summary>
    [Fact]
    public void Every_name_the_Explorer_lists_is_put_in_NameOrder()
    {
        Regex byHand = new(@"\.(?:Order|OrderBy|OrderByDescending|ThenBy|ThenByDescending|Sort)\(.*\bString(?:Comparer|Comparison)\.|\bSorted\w*<.*\bStringComparer\.");
        string[] found = [.. UiFiles().Where(f => f.Path.StartsWith("src/Passenger.App/Explorer/", StringComparison.Ordinal) && f.Path.EndsWith(".cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => byHand.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(found.Length == 0, $"{found.Length} of the Explorer's sorts compare names their own way, so a folder named to lead the list "
            + $"lands after the letters, or the order differs from machine to machine: sort each by NameOrder.Instance:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)");
        Assert.Matches(byHand, "            .Order(StringComparer.CurrentCultureIgnoreCase)];");
        Assert.Matches(byHand, "        names.Sort((a, b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase));");
        Assert.DoesNotMatch(byHand, "        .. beside.OrderBy(p => p.Name, NameOrder.Instance).Select(p => Project(p, node.Depth + 1))],");
    }

    /// <summary>A RowIcon is one of two sizes, never one of its own: a row's or a tab's icon beside words (RowIcon.Size, its
    /// own) or a glyph (RowIcon.Glyph: a chevron, a tab's close), so like icons stand alike in every list. A RowIcon given a
    /// width or height outside RowIcon.cs fails here, naming its line.</summary>
    [Fact]
    public void A_rows_icon_is_a_RowIcons_size_never_one_of_its_own()
    {
        Regex made = new(@"(?:\bRowIcon\s+(\w+)\s*=\s*new\(\)|\b(\w+)\s*=\s*new RowIcon\b)\s*\{");
        Regex named = new(@"\bRowIcon\s+(\w+)\s*[=;]");
        Regex sized = new(@"(?<![\w.])(?:Width|Height)\s*=(?!=)");
        List<string> found = [];
        int icons = 0;
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/RowIcon.cs", StringComparison.Ordinal)))
        {
            foreach (Match match in made.Matches(text))
            {
                icons++;
                int open = match.Index + match.Length - 1;
                if (sized.IsMatch(Braced(text, open)))
                {
                    found.Add($"{path}:{LineOf(text, match.Index)}");
                }
            }
            foreach (string name in named.Matches(text).Select(m => m.Groups[1].Value).Distinct())
            {
                foreach (Match set in Regex.Matches(text, $@"\b{name}\.(?:Width|Height)\s*=(?!=)"))
                {
                    // A test's state mark, each sized to its glyph's weight in the column of the marks.
                    if (!(path.EndsWith("ToolWindows/TestsView.cs", StringComparison.Ordinal) && name == "state"))
                    {
                        found.Add($"{path}:{LineOf(text, set.Index)}");
                    }
                }
            }
        }
        Assert.True(icons > 20, $"Only {icons} RowIcons were found made: the search no longer reads them");
        Assert.True(found.Count == 0, $"{found.Count} RowIcons are given a size of their own, so like icons stand larger or smaller from list to list: "
            + $"leave each its own size (RowIcon.Size), or make a glyph with RowIcon.Glyph:\n{string.Join("\n", found.Distinct())}");

        static string Braced(string text, int open)
        {
            int depth = 0;
            for (int i = open; i < text.Length; i++)
            {
                depth += text[i] switch { '{' => 1, '}' => -1, _ => 0 };
                if (depth == 0)
                {
                    return text[open..i];
                }
            }
            return text[open..];
        }
    }

    /// <summary>A row, or a part of one, that is there but off (can't be chosen, a feed not used, a file cut, a style that
    /// does not apply) is drawn faint one way, ListRow.Dim: an opacity of a number of its own outside the theme (but none or
    /// whole, a part hidden or shown) fails here, naming its line.</summary>
    [Fact]
    public void A_faint_row_is_dimmed_by_ListRow_never_an_opacity_of_its_own()
    {
        Regex assigned = new(@"(?<!\w)Opacity\s*=(?![=>])");
        Regex attribute = new(@"(?<![\w.])Opacity=""([^""{][^""]*)""");
        Regex number = new(@"(?<![\w.])\d+(?:\.\d+)?(?![\w.])");
        bool OwnNumber(string written) => number.Matches(written).Any(m => m.Value is not ("0" or "1"));
        List<string> found = [];
        foreach ((string path, string text) in UiFiles().Where(f => !f.Path.EndsWith("/ListRow.cs", StringComparison.Ordinal)))
        {
            if (path.EndsWith(".axaml", StringComparison.Ordinal))
            {
                found.AddRange(attribute.Matches(text).Where(m => OwnNumber(m.Groups[1].Value)).Select(m => $"{path}:{LineOf(text, m.Index)}: {m.Value}"));
                continue;
            }
            string code = string.Join('\n', text.Split('\n').Select(l => l.TrimStart().StartsWith("//", StringComparison.Ordinal) ? string.Empty : l));
            foreach (Match match in assigned.Matches(code))
            {
                string written = Expression(code, match.Index + match.Length);
                if (OwnNumber(written))
                {
                    found.Add($"{path}:{LineOf(text, match.Index)}: {match.Value}{written.Trim()}");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} controls are made faint by an opacity of their own, so an off row stands fainter or bolder "
            + $"from list to list: dim each with ListRow.Dim (or name the faintness once where it is no row's):\n{string.Join("\n", found)}");
    }

    /// <summary>A row's detail at its end (a path, a kind, keys, when) is ListRow.DetailText, muted at the caption's size
    /// and cut where the row has no room: the detail's margin given to words made by hand fails here, naming its line.</summary>
    [Fact]
    public void Every_rows_detail_at_its_end_is_ListRows_detail()
    {
        Regex byHand = new(@"\bListRow\.Detail\b(?!Text)");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/ListRow.cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => byHand.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}")];
        Assert.True(found.Length == 0, $"{found.Length} rows make their detail by hand, so its size, colour and cut drift from every other row's: "
            + $"make each with ListRow.DetailText:\n{string.Join("\n", found)}");
    }

    /// <summary>No font family is written by name outside the theme files (WindowFonts), but the code font Passenger carries
    /// (CodeEditor.CodeFont, CodeFonts' fallback, carried through FallbackFonts): the window's words take the typeface Settings
    /// puts in force and code the code font, so a family named anywhere else draws in a font no setting reaches.</summary>
    [Fact]
    public void No_font_family_is_named_outside_the_theme_files_but_the_carried_code_font()
    {
        Regex named = new(@"\bnew\s+(?:FontFamily|Typeface)\s*\(\s*""|\b(?:FontFamily|Typeface)\s+\w+\s*=\s*new\s*\(\s*""|\bFontFamily\s*=\s*""|\bFontFamily\.Parse\s*\(\s*""|\bFontFamily=""(?!\{)");
        string[] found = [.. UiFiles().SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => !l.Text.TrimStart().StartsWith("//", StringComparison.Ordinal) && named.IsMatch(l.Text)
                && !(l.Path.EndsWith("/CodeEditor.cs", StringComparison.Ordinal) && l.Text.Contains("CodeFont = FallbackFonts.Carry(new FontFamily(", StringComparison.Ordinal)))
            .Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(found.Length == 0, $"{found.Length} font families are named outside Theme/, drawing in a font no setting reaches: take the window's "
            + $"(TextElement.GetFontFamily, the font a control inherits) or the code font in force (CodeFonts):\n{string.Join("\n", found)}");
    }

    /// <summary>Code shown in a pane, a list or a popup takes the code class (Shell.axaml's <c>.code</c>), the code's face at
    /// the pane's step: a control given the code font by hand keeps the window's size and reads apart from every other
    /// code shown. A FontFamily bound or set to the code font in force outside the theme fails here, naming its line; a
    /// control drawing its own text reads it (CellGrid's TryFindResource).</summary>
    [Fact]
    public void Code_shown_in_the_window_takes_the_code_class_never_the_code_font_alone()
    {
        Regex byHand = new(@"FontFamilyProperty\b[^;\n]*\bCodeFonts\.Key\b");
        string[] found = [.. UiFiles().SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => !l.Text.TrimStart().StartsWith("//", StringComparison.Ordinal) && byHand.IsMatch(l.Text))
            .Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(found.Length == 0, $"{found.Length} controls take the code font by hand, at the window's size, where code shown in the window takes "
            + $"the code class's face and step: give each StyleClasses.Code:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        line.Bind(TextBlock.FontFamilyProperty, line.GetResourceObservable(CodeFonts.Key));");
    }

    /// <summary>A refusal reaches the status bar one way, through MainWindow.Refuse, which a screen reader hears at once as
    /// every refusal is heard: one of Refusals' words told the status bar otherwise in the window's own code (its words set,
    /// said politely, or said as an error) fails here, naming its line.</summary>
    [Fact]
    public void Every_refusal_the_status_bar_says_is_said_through_Refuse()
    {
        Regex past = new(@"\bstatus\.(?:Text\s*=|Say\(|Tell\()\s*Refusals\.|(?<![.\w])Say\(\s*Refusals\.");
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && f.Text.Contains("partial class MainWindow", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => !l.Text.TrimStart().StartsWith("//", StringComparison.Ordinal) && past.IsMatch(l.Text))
            .Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(found.Length == 0, $"{found.Length} refusals reach the status bar past Refuse, so a screen reader hears them politely, after what it "
            + $"was saying, where every refusal is heard at once: say each through Refuse:\n{string.Join("\n", found)}");
        Assert.Matches(past, "            status.Text = Refusals.UsagesUnread(word.Name, failed.Why);");
        Assert.DoesNotMatch(past, "            Refuse(Refusals.UsagesUnread(word.Name, failed.Why));");
    }

    /// <summary>A control's accessible name is words a person hears, in their language: one named by an identifier the code
    /// keeps (a tab's id, a const string) reads the id to a screen reader in every language and fails here, naming its line.</summary>
    [Fact]
    public void No_accessible_name_is_an_identifier_the_code_keeps()
    {
        List<(string Path, string Text)> files = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal))];
        HashSet<string> constants = [.. files.SelectMany(f => Regex.Matches(f.Text, @"\bconst\s+string\s+(\w+)\s*=").Select(m => m.Groups[1].Value))];
        Regex named = new(@"\bAutomationProperties\.SetName\(\s*[^,]+,\s*(\w+)\s*\)");
        string[] found = [.. files.SelectMany(f => named.Matches(f.Text).Where(m => constants.Contains(m.Groups[1].Value)).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: {m.Value}"))];
        Assert.True(constants.Count > 100, $"Only {constants.Count} constants were found: the search no longer reads them");
        Assert.True(found.Length == 0, $"{found.Length} controls are named for a screen reader by an identifier the code keeps, which reads the same in "
            + $"every language: name each in words through ShownWords:\n{string.Join("\n", found)}");
        Assert.Matches(named, "        Avalonia.Automation.AutomationProperties.SetName(snapshots, SnapshotsTab);");
    }

    /// <summary>What work came to is told in the status bar (Working.Tell, a refusal through Refuse), and what a list or a
    /// page of rows comes to is said at its top (MutedText.Summary): a muted line docked at a tool window's or a tab's foot
    /// repeats the status bar, or says a summary where no other says one, and goes stale beside it. One outside a dialog or
    /// a popup fails here, naming its line.</summary>
    [Fact]
    public void No_muted_line_stands_at_a_panes_foot_beside_the_status_bar()
    {
        Regex docked = new(@"\bSetDock\(\s*(\w+)\s*,\s*Dock\.Bottom\s*\)");
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !Regex.IsMatch(f.Path, @"(?:Dialog|Popups?)\.cs$"))
            .SelectMany(f => docked.Matches(f.Text).Where(m => Muted(m.Groups[1].Value).IsMatch(f.Text)).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: {m.Value}"))];
        Assert.True(found.Length == 0, $"{found.Length} panes keep a muted line at their foot beside the status bar: tell what work came to through "
            + $"Working.Tell or Refuse, and say a list's summary at its top through MutedText.Summary:\n{string.Join("\n", found)}");
        Assert.Matches(Muted("status"), "    private readonly TextBlock status = new WrappingWords { Classes = { StyleClasses.Muted }, Margin = new Thickness(Gaps.Normal, Gaps.Tight) };");
        Assert.Matches(Muted("said"), "    private readonly TextBlock said = MutedText.Wrapped(string.Empty);");

        // A control of that name made as muted words.
        static Regex Muted(string name) => new($@"\b{name}\s*=\s*(?:MutedText\.\w+\(|new\s+(?:WrappingWords|TextBlock)\s*(?:\(\))?\s*\{{[^;]*StyleClasses\.Muted)");
    }

    /// <summary>Every zoomed view (a picture's preview, a schema's diagram, the dependency map) takes its zoom one way, from
    /// ZoomBar: its buttons with the zoom shown after them, and its keys read by the one handler. A zoom's button made
    /// anywhere else, or its keys read by a view's own handler, fails here, naming its line.</summary>
    [Fact]
    public void Every_zoomed_views_bar_and_keys_are_ZoomBars()
    {
        Regex own = new(@"\bIconKeys\.(?:ZoomIn|ZoomOut|ActualSize|ZoomFit)\b|\bZoomKeyOf\(|\bZoom(?:In|Out)Key\b|\bActualSizeKey\b");
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/ZoomBar.cs", StringComparison.Ordinal))
            .SelectMany(f => own.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: {m.Value}"))];
        Assert.True(found.Length == 0, $"{found.Length} zoomed views make a zoom's buttons or read its keys themselves, so one shows the zoom and another "
            + $"not, and their keys drift apart: take ZoomBar.Of for the bar and ZoomBar.CommandFor for the keys:\n{string.Join("\n", found)}");
    }

    /// <summary>Every grid in an editor tab (a table's data, a console's results, a CSV's or a workbook's table) stands on one
    /// page, TablePage: its bars all of one kind, shaded over the editor, and the grid under them edge to edge. A source making
    /// a grid outside a dialog that frames it, or lays a bar over it other than TablePage's, fails here, naming its line.</summary>
    [Fact]
    public void Every_grid_in_an_editor_tab_stands_on_a_TablePage()
    {
        Regex makes = new(@"\bnew\s+CellGrid\b|\bCellGrid\s+\w+\s*(?:\{\s*get;\s*\}\s*)?=\s*new\b");
        Regex own = new(@"\bStyleClasses\.Framed\b|\bToolBars\.(?:Top|OverEditor)\(");
        List<(string Path, string Text)> grids = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("Dialog.cs", StringComparison.Ordinal)
            && !f.Path.EndsWith("/CellGrid.cs", StringComparison.Ordinal) && makes.IsMatch(f.Text))];
        string[] found = [.. grids.SelectMany(f => own.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: {m.Value}"))];
        Assert.True(grids.Count >= 3, $"Only {grids.Count} sources make a grid outside a dialog: the search no longer finds the table tab, the console and the table viewer");
        Assert.True(found.Length == 0, $"{found.Length} grids of an editor tab are framed or under a bar of their own kind, so one grid runs edge to edge "
            + $"and another sits in a frame, one bar shaded and the next not: lay each out with TablePage.Of and its bars with TablePage.Bar:\n{string.Join("\n", found)}");
    }

    /// <summary>Words saying what is wrong are coloured one way, by the error class, so a change to how they look is made
    /// once: a TextBlock's foreground bound by hand to the error colour fails here.</summary>
    [Fact]
    public void Error_words_take_the_error_class_never_the_colour_bound_by_hand()
    {
        Regex byHand = new(@"Bind\(\w+\.ForegroundProperty, \w+\.GetResourceObservable\(TokenKeys\.Error\)\)");
        string[] found = [.. UiFiles().SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => byHand.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}")];
        Assert.True(found.Length == 0, $"{found.Length} TextBlocks bind the error colour by hand: give each the error class (Classes.Add(StyleClasses.Error)):\n"
            + string.Join("\n", found));
    }

    /// <summary>A run configuration reads the same in every list of them: its name with whether it runs or is paused, whether it
    /// is the one chosen, and why it cannot run here come from the window's one maker (ListedConfiguration), and the lists
    /// stand in its order. The words of its state written elsewhere, a second maker, or the configurations listed by their
    /// bare names, but in a refusal naming those there are or a set of the names taken, fail here, naming the line.</summary>
    [Fact]
    public void Every_list_of_run_configurations_takes_its_rows_from_the_windows_one_maker()
    {
        List<string> made = SourceFiles.Lines(@"\bLaunchWords\.(RunningRow|PausedRow|AppsRunningRow)\b|\bnew ListedConfiguration\(", homes: ["src/Passenger.App/Run/ListedConfiguration.cs"]);
        Assert.True(made is [string one] && one.StartsWith("src/Passenger.App/MainWindow.Run.cs:", StringComparison.Ordinal),
            $"A run configuration's state said anywhere but in MainWindow.Listed is a list that reads otherwise than the toolbar's: take Listed's:\n{string.Join('\n', made)}");
        List<string> bare = [.. SourceFiles.Lines(@"\b[Cc]onfigurations(\.All)?\b[^;]*\.Select\((\w+) => (Words\.Verbatim\()?\2\.Name\)|\bnew RunOffer\(Words\.Verbatim\(\w+\.Name\)", under: ["src/Passenger.App/"])
            .Where(line => !Regex.IsMatch(line, @"No run configuration|\.WhyNot\(|\bConfigurationNames =>|^[^ ]+ HashSet<string> \w+ = new\("))];
        Assert.True(bare.Count == 0, $"A list of run configurations by their names alone says neither which runs nor why one cannot run here: take MainWindow.Listed's rows:\n{string.Join('\n', bare)}");
    }

    /// <summary>A view saying words with no property to hold them (drawn, measured, or a row's) says them again one way as
    /// the language changes, through ShownWords.Follow, which hears of a change made while the view was in no window too: a
    /// tool window's tab not shown, a page of Settings. UiLanguage.Changed is heard only by what lives as long as the app,
    /// its window or its server and is no part of a window's tree; heard anywhere else, it fails here, naming its line.</summary>
    [Fact]
    public void A_view_follows_the_language_in_force_through_ShownWords_alone()
    {
        List<string> found = SourceFiles.Lines(@"\bUiLanguage\.Changed\s*\+=", homes: ["src/Passenger.Editor/ShownWords.cs", "src/Passenger.App/MainWindow.Menu.cs",
            "src/Passenger.App/IdeWindow.cs", "src/Passenger.App/App.axaml.cs", "src/Passenger.App/Templates/NewProjectDialog.cs", "src/Passenger.App/CSharp/CSharpService.cs"]);
        Assert.True(found.Count == 0, "A view hearing UiLanguage.Changed itself, while it is in a window, keeps the words of the language before where the change comes "
            + $"while it is hidden: take ShownWords.Follow:\n{string.Join('\n', found)}");
    }

    /// <summary>What can be done with a file is offered from one place (MainWindow.FileMenu.cs), which every list whose rows name
    /// files takes by saying which (ListActs.Files): an item for one of its actions made elsewhere is a menu that differs again.</summary>
    [Fact]
    public void A_files_menu_is_made_in_one_place()
    {
        List<string> found = SourceFiles.Lines(@"\b(Item|Items|Keyed|MenuEntry|new)\([^;]*\bA(ppActions)?\.(RevealInFileManager|OpenInTerminal|ShowLocalHistory|CompareWithRevision|CompareWithBranch|GetFromBranch|ShowHistory)\b",
            under: ["src/Passenger.App/"], homes: ["src/Passenger.App/MainWindow.FileMenu.cs"]);
        found.RemoveAll(line => line.Contains("new IdeAction(", StringComparison.Ordinal));
        found.AddRange(SourceFiles.Lines(@"\(SharedWords\.CopyPath\b", under: ["src/Passenger.App/"],
            homes: ["src/Passenger.App/ToolWindows/ModulesView.cs", "src/Passenger.App/Welcome/RecentMenu.cs"]));
        Assert.True(found.Count == 0, $"A file's menu made apart from MainWindow.FileMenu.cs offers other things than the rest: give the list its files (ListActs.Files):\n{string.Join('\n', found)}");
    }

    /// <summary>A banner is put away by one word wherever it stands, Hide (WindowWords.HideBanner).</summary>
    [Fact]
    public void A_banner_is_put_away_by_Hide()
    {
        List<string> found = SourceFiles.Lines(@"\bBanner\w*\.Link\((SharedWords|WindowWords)\.Close\b", under: ["src/Passenger.App/"]);
        Assert.True(found.Count == 0, $"A banner whose link says Close where every other says Hide: take WindowWords.HideBanner:\n{string.Join('\n', found)}");
    }

    /// <summary>Branches stand in one order and are found one way in every list of them (BranchLists), and changed files are listed by one
    /// tree (ChangedFileTree) with one menu: a list ordering, narrowing or drawing its own differs from the rest again.</summary>
    [Fact]
    public void Branches_and_changed_files_are_each_listed_from_one_place()
    {
        List<string> found = SourceFiles.Lines(@"\b[Ff]avorites\.Holds\(|\bFit\((b|branch|ref)\.Name\)|\bRefNamesAsync\(", under: ["src/Passenger.App/"],
            // The order; a row's star and its button; the popup's star.
            homes: ["src/Passenger.App/Vcs/BranchLists.cs", "src/Passenger.App/ToolWindows/BranchesPanel.cs", "src/Passenger.App/MainWindow.Vcs.cs"]);
        found.AddRange(SourceFiles.Lines(@"\bChangedFileRow \w+ = new\(|\bnew ChangedFileRow\(|\bFolderTree<FileChange>\.Of\(", under: ["src/Passenger.App/"],
            homes: ["src/Passenger.App/Vcs/ChangedFileTree.cs", "src/Passenger.App/ToolWindows/CommitView.cs"]));
        Assert.True(found.Count == 0, $"A list of branches or of changed files made apart from BranchLists and ChangedFileTree:\n{string.Join('\n', found)}");
    }

    /// <summary>The recent files are one list (RecentFiles.Listed, PlaceOf), whichever popup shows them, and an open tab is named in one
    /// place (ListedTab.Of) for every list of the tabs: one made by itself lists, names or marks them otherwise.</summary>
    [Fact]
    public void The_recent_files_and_the_open_tabs_are_each_listed_from_one_place()
    {
        // Kept with the folder's state, searched as a scope, and the Switcher's order of tabs not used yet.
        List<string> found = SourceFiles.Lines(@"\bRecent\.Paths\b", under: ["src/Passenger.App/"],
            homes: ["src/Passenger.App/MainWindow.axaml.cs", "src/Passenger.App/MainWindow.Search.cs", "src/Passenger.App/MainWindow.Switcher.cs"]);
        found.AddRange(SourceFiles.Lines(@"\bnew (ListedTab|FileHit)\(|\bListedTitle\(", under: ["src/Passenger.App/"],
            homes: ["src/Passenger.App/Editors/HiddenTabsPopup.cs", "src/Passenger.App/Editors/EditorArea.cs", "src/Passenger.App/Navigation/GoToFilePopup.cs"]));
        Assert.True(found.Count == 0, $"A list of recent files or of open tabs made apart from RecentFiles.Listed and ListedTab.Of:\n{string.Join('\n', found)}");
    }

    /// <summary>A breakpoint's mark comes from its state in one place (BreakpointStates.MarkOf), for the gutter and the Breakpoints
    /// window alike, and what can be done with a test from one list (TestActs), for every menu that offers it.</summary>
    [Fact]
    public void A_breakpoints_mark_and_a_tests_acts_are_each_made_in_one_place()
    {
        List<string> marked = SourceFiles.Lines(@"\bLineMarkKind\.Breakpoint(Bound|Invalid|Disabled)\b", under: ["src/Passenger.App/"],
            homes: ["src/Passenger.App/Debugging/BreakpointStates.cs", "src/Passenger.App/Debugging/LineMarks.cs"]);
        Assert.True(marked.Count == 0, $"A breakpoint's mark worked out apart from BreakpointStates.MarkOf says another state than the rest:\n{string.Join('\n', marked)}");
        List<string> acts = SourceFiles.Lines(@"\bTestingWords\.(RunNamed|DebugNamed|RunNamedUntilFailure|RunNamedWithCoverage)\b|\b[Ii]tem\((A|AppActions)\.(RunTests|DebugTests|RunTestsUntilFailure|CoverTests)\)",
            under: ["src/Passenger.App/"], homes: ["src/Passenger.App/Testing/TestActs.cs"]);
        Assert.True(acts.Count == 0, $"A menu offering a test's acts by itself offers others than the rest: take TestActs' items or actions:\n{string.Join('\n', acts)}");
    }

    /// <summary>A theme's colour the code takes follows the theme in force, one way, so a change of dark or light or of theme
    /// reaches every colour shown at once: a property takes a token by a binding to its resource (a style class,
    /// GetResourceObservable, ReusedRows.Resource), and code drawing for itself reads it through Tokens as it draws, from a
    /// control that follows the theme through Tokens.Follow. A token's brush read in a type that follows no change (nor
    /// one it lies in), one given to a control's property, or one found by hand as a brush, fails here, naming its line.</summary>
    [Fact]
    public void Every_colour_the_code_takes_follows_the_theme_in_force()
    {
        // The accent a game outlines the node chosen in, sent with each choice, never kept in the window.
        string[] apart = ["src/Passenger.App/LiveTree/LiveTreeController.cs"];
        string[] brushes = ["Background", "Foreground", "BorderBrush", "Fill", "Stroke", "CaretBrush", "SelectionBrush", "SelectionForegroundBrush", "OpacityMask"];
        Microsoft.CodeAnalysis.SyntaxNode[] roots = [.. UiCSharp(theme: true).Select(f => (Microsoft.CodeAnalysis.SyntaxNode)f.Root)];
        static bool Calls(Syntax.InvocationExpressionSyntax call, params string[] names) =>
            call.Expression is Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax { Identifier.ValueText: "Tokens" } } member
            && names.Contains(member.Name.Identifier.ValueText);
        // A type by its namespace and the types it lies in, one for all its partial parts.
        static string TypeOf(Syntax.BaseTypeDeclarationSyntax type) => string.Join(".", type.AncestorsAndSelf().Select(node => node switch
        {
            Syntax.BaseTypeDeclarationSyntax declared => declared.Identifier.ValueText,
            Syntax.BaseNamespaceDeclarationSyntax space => space.Name.ToString(),
            _ => null,
        }).OfType<string>().Reverse());
        HashSet<string> following = [.. roots.SelectMany(root => root.DescendantNodes().OfType<Syntax.InvocationExpressionSyntax>())
            .Where(call => Calls(call, "Follow")).Select(call => call.Ancestors().OfType<Syntax.BaseTypeDeclarationSyntax>().FirstOrDefault()).OfType<Syntax.BaseTypeDeclarationSyntax>().Select(TypeOf)];
        // A type deriving from one that follows (each chart from ValueChart) follows through it.
        following.UnionWith([.. roots.SelectMany(root => root.DescendantNodes().OfType<Syntax.BaseTypeDeclarationSyntax>())
            .Where(type => type.BaseList?.Types.Any(based => based.Type.ToString() is var name && following.Any(f => f.EndsWith("." + name[(name.LastIndexOf('.') + 1)..], StringComparison.Ordinal))) == true)
            .Select(TypeOf)]);
        List<string> found = [];
        foreach (Microsoft.CodeAnalysis.SyntaxNode root in roots.Where(r => !apart.Contains(r.SyntaxTree.FilePath)))
        {
            string path = root.SyntaxTree.FilePath;
            foreach (Syntax.InvocationExpressionSyntax read in root.DescendantNodes().OfType<Syntax.InvocationExpressionSyntax>().Where(call => Calls(call, "Brush", "Find")))
            {
                string line = $"{path}:{read.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
                if (!read.Ancestors().OfType<Syntax.BaseTypeDeclarationSyntax>().Any(type => following.Contains(TypeOf(type))))
                {
                    found.Add($"{line}: read in a type that follows no change of theme (Tokens.Follow)");
                }
                if (read.Ancestors().OfType<Syntax.AssignmentExpressionSyntax>().FirstOrDefault()?.Left is { } given
                    && brushes.Contains((given as Syntax.MemberAccessExpressionSyntax)?.Name.Identifier.ValueText ?? (given as Syntax.IdentifierNameSyntax)?.Identifier.ValueText))
                {
                    found.Add($"{line}: given to a control's {given} once, which keeps it as the theme changes (bind it to the token's resource)");
                }
            }
        }
        Regex byHand = new(@"\bTry(?:Find|Get)Resource\(\s*TokenKeys\.\w+[^;]*?\bis\s+I(?:SolidColor)?Brush\b");
        found.AddRange(UiFiles().Where(f => !apart.Contains(f.Path)).SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: a token's brush found by hand (Tokens.Find)")));
        Assert.True(found.Count == 0, $"{found.Count} of the theme's colours are taken once and kept, so a change of dark or light or of theme leaves them in the colours before:\n"
            + string.Join("\n", found));
        Assert.Contains("Passenger.Editor.CodeEditor", following);
        Assert.Matches(byHand, "        if (this.TryFindResource(TokenKeys.Icon, ActualThemeVariant, out object? found) && found is IBrush brush)");
    }

    /// <summary>A dialog's OK and Cancel are made one way, by DialogFooter (Default, Cancel, OkCancel, Popup), so each
    /// stands in the platform's order and Cancel takes Escape where it should: a button worded OK or Cancel, or made the
    /// default or the one Escape clicks, anywhere else fails here, naming its line.</summary>
    [Fact]
    public void A_dialogs_OK_and_Cancel_are_made_by_DialogFooter()
    {
        Regex byHand = new(@"\bContent\s*=\s*""(?:OK|Cancel)""|\bIs(?:Default|Cancel)\s*=\s*(?:true\b|""True"")");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/DialogFooter.cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => byHand.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}")];
        Assert.True(found.Length == 0, $"{found.Length} OK or Cancel buttons are made by hand, so their order and keys drift from every other dialog's: "
            + $"make each with DialogFooter (Default, Cancel, OkCancel, or Popup in a popup):\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        Button close = new() { [ShownWords.ContentProperty] = SharedWords.Close, IsCancel = true };");
        Assert.DoesNotMatch(byHand, "            Primary.IsCancel = update.PromptTerminal is not null;");
    }

    [Fact]
    public void Every_drop_down_is_one_of_Passengers_own_and_says_its_words_in_the_language_in_force() => Cases.All(
        ("Every forms drop-down is a FormDropDown narrowing with its room", Every_forms_drop_down_is_a_FormDropDown_narrowing_with_its_room),
        ("Every tool windows drop-down is a ToolDropDown", Every_tool_windows_drop_down_is_a_ToolDropDown),
        ("Every drop-downs and lists words of Passengers own are said in the language in force", Every_drop_downs_and_lists_words_of_Passengers_own_are_said_in_the_language_in_force));

    /// <summary>A form's drop-down is a FormDropDown, which narrows with its room up to the form's most, so none stands past
    /// a form narrower than it and every form's end where the others' do: the form's class given to a drop-down by hand,
    /// which held it to a width of its own, or a plain drop-down made in a dialog's file, fails here, naming its line (a
    /// table's cell is a CellDropDown).</summary>
    private void Every_forms_drop_down_is_a_FormDropDown_narrowing_with_its_room()
    {
        Regex byHand = new(@"\bStyleClasses\.Form\b");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/FormDropDown.cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => byHand.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}")];
        Assert.True(found.Length == 0, $"{found.Length} drop-downs are given a form's class by hand, so they keep no form's width: make each a FormDropDown:\n{string.Join("\n", found)}");

        // A request line's method stands as wide as its words before the address it begins, no form's field.
        string[] apart = ["Endpoints/InteractiveTestDialog.cs:Method"];
        Regex plain = new(@"\b(?:(\w+)\s*=\s*new\s+ComboBox\b|ComboBox\s+(\w+)\s*=\s*new\s*\(\s*\))\s*\{?");
        List<string> plainOnes = [];
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith("Dialog.cs", StringComparison.Ordinal) || f.Path.EndsWith("Dialogs.cs", StringComparison.Ordinal)))
        {
            foreach (Match match in plain.Matches(text))
            {
                string name = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
                string own = match.Value.EndsWith('{') ? Whole(text, match.Index + match.Length) : string.Empty;
                if (!apart.Any(a => path.EndsWith(a.Split(':')[0], StringComparison.Ordinal) && a.EndsWith(":" + name, StringComparison.Ordinal)))
                {
                    plainOnes.Add($"{path}:{LineOf(text, match.Index)}: {name}");
                }
            }
        }
        Assert.True(plainOnes.Count == 0, $"{plainOnes.Count} drop-downs of a dialog's form are plain ones, stretched to the dialog's edge or held to a width of their own, "
            + $"where every form's drop-down ends where the others' do: make each a FormDropDown (a table's cell a CellDropDown):\n{string.Join("\n", plainOnes)}");
        Assert.Matches(plain, "        From = new ComboBox { Name = \"ScriptFrom\" };");
        Assert.Matches(plain, "    private readonly ComboBox stepBox = new() { HorizontalAlignment = HorizontalAlignment.Stretch };");
        Assert.DoesNotMatch(plain, "    private readonly ComboBox stepBox = new FormDropDown();");
    }

    [Fact]
    public void Every_field_is_the_one_field_and_hears_the_persons_typing_through_TypedText() => Cases.All(
        ("Every search field is a SearchBox and every other field the one field", Every_search_field_is_a_SearchBox_and_every_other_field_the_one_field),
        ("Every text boxs change is heard through TypedText", Every_text_boxs_change_is_heard_through_TypedText));

    /// <summary>Every search field is a SearchBox, its magnifier, name and words at the dense step one way in every tool
    /// window, dialog and page, and every other field takes the one field look of the base TextBox: the search class given
    /// anywhere but SearchBox and the find bar's XAML fails here, naming its line.</summary>
    private void Every_search_field_is_a_SearchBox_and_every_other_field_the_one_field()
    {
        Regex byHand = new(@"\bStyleClasses\.Search\b|Classes=""[^""]*\bsearch\b");
        string[] owners = ["/SearchBox.cs", "/Editors/FindBar.axaml"];
        string[] found = [.. UiFiles().Where(f => !owners.Any(o => f.Path.EndsWith(o, StringComparison.Ordinal)))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => byHand.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(found.Length == 0, $"{found.Length} fields are given the search class by hand, so a search stands without its magnifier or name, "
            + $"or a form's field at a search's size: make a search a SearchBox (SearchBox.InPopup in a popup that is a search), and leave any other "
            + $"field the base TextBox's:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        search = new TextBox { Classes = { StyleClasses.Search }, PlaceholderText = \"Search packages\" };");
        Assert.Matches(byHand, "            <TextBox Name=\"Query\" Classes=\"search\" />");
    }

    /// <summary>A text box's change is heard only through TypedText.Hear, one way in every field: a TextBox tells of a change
    /// a moment after it, so a handler of its own takes text the code gave the box (TypedText.Set) for the person's typing
    /// once what the code did next has landed, undoing it. A TextChanged handler, its event or override, or a TextBox's Text
    /// property heard as it changes, anywhere but TypedText, fails here, naming its line.</summary>
    private void Every_text_boxs_change_is_heard_through_TypedText()
    {
        Regex heard = new(@"(?<!\w)TextChanged\s*[+-]=|(?:\bTextBox\.|\bAddHandler\(\s*)TextChangedEvent\b|\boverride\s+void\s+OnTextChanged\(\s*TextChangedEventArgs\b|<TextBox\b[^>]*\bTextChanged=""|"
            + @"\b(?:GetObservable|GetPropertyChangedObservable)\(\s*TextBox\.TextProperty\b|\bProperty\s*[!=]=\s*TextBox\.TextProperty\b|\bTextBox\.TextProperty\.Changed\b");
        (string Path, string Text)[] files = [.. UiFiles()];
        string[] found = [.. files.Where(f => !f.Path.EndsWith("/TypedText.cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => heard.IsMatch(l.Text) && !l.Text.TrimStart().StartsWith("//", StringComparison.Ordinal)).Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(files.Sum(f => Regex.Count(f.Text, @"\bTypedText\.Hear\(")) > 80,
            "The rule found few fields heard through TypedText.Hear, so it no longer reads how a text box's change is heard");
        Assert.True(found.Length == 0, $"{found.Length} text boxes are heard by a handler of their own, which hears text the code gave the box a moment "
            + $"later as the person's typing: hear each through TypedText.Hear, and give it text from code through TypedText.Set:\n{string.Join("\n", found)}");
        Assert.Matches(heard, "        search.TextChanged += (_, _) => Filter();");
        Assert.Matches(heard, "        box.GetObservable(TextBox.TextProperty).Subscribe(_ => Filter());");
        Assert.Matches(heard, "            if (e.Property == TextBox.TextProperty)");
        Assert.Matches(heard, "            <TextBox Name=\"Query\" TextChanged=\"OnQueryChanged\" />");
        Assert.DoesNotMatch(heard, "        model.EmptyTextChanged += (_, _) => ShowPlaceholder();");
        Assert.DoesNotMatch(heard, "            if (e.Property == ComboBox.TextProperty)");
        Assert.DoesNotMatch(heard, "            Tell(Uia.TextChangedEvent);");
    }

    /// <summary>Every tool window's drop-down is a ToolDropDown: a bar's, a popup's scope, a value chosen in a row, each at
    /// the dense step, one height and one least width, named where words stand before it. One given the compact class by
    /// hand, or a plain drop-down made in a tool window's or a pane's file (but a form's FormDropDown and Settings' theme
    /// picker, which narrows as a Settings row does; a table's cell is a CellDropDown), fails here, naming its line.</summary>
    private void Every_tool_windows_drop_down_is_a_ToolDropDown()
    {
        Regex made = new(@"\b(?:(\w+)\s*=\s*new\s+ComboBox\b|ComboBox\s+(\w+)\s*(?:\{\s*get;\s*\}\s*)?=\s*new\s*\(\s*\))\s*\{?");
        string[] apart = ["/Settings/ThemePicker.cs"];
        List<string> found = [];
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal)))
        {
            bool form = path.EndsWith("Dialog.cs", StringComparison.Ordinal) || path.EndsWith("Dialogs.cs", StringComparison.Ordinal) || apart.Any(a => path.EndsWith(a, StringComparison.Ordinal));
            foreach (Match match in made.Matches(text))
            {
                string name = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
                string own = match.Value.EndsWith('{') ? Whole(text, match.Index + match.Length) : string.Empty;
                if (own.Contains("StyleClasses.Compact", StringComparison.Ordinal) || !form)
                {
                    found.Add($"{path}:{LineOf(text, match.Index)}: {name}");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} tool windows' drop-downs are made by hand, so they stand at a size, height or width of their own "
            + $"beside the search field and buttons of their bar: make each a ToolDropDown (ToolDropDown.Labelled for words before it; a table's cell a CellDropDown):\n{string.Join("\n", found)}");
        Assert.Matches(made, "        chooser = new ComboBox { Classes = { StyleClasses.Compact }, MinWidth = 130 };");
        Assert.Matches(made, "    public ComboBox OrderBox { get; } = new() { Width = 120 };");
        Assert.DoesNotMatch(made, "        ComboBox chooser = new ToolDropDown { Name = name };");
    }

    /// <summary>A drop-down's words of Passenger's own are its choices made by DropDown.Choices, said again as the language
    /// changes, the chosen one closed too, and a list's rows say theirs through ShownWords: a fill (an ItemsSource, an Items'
    /// Add, read through what holds it) of Words said once (Shown), or of Words listed where no row of its own says them,
    /// fails here, naming its line. A name a person typed or a program gave (an environment, a remote, a launch profile) is
    /// no Words, so it is listed as it is.</summary>
    private void Every_drop_downs_and_lists_words_of_Passengers_own_are_said_in_the_language_in_force()
    {
        CancellationToken token = TestContext.Current.CancellationToken;
        HashSet<string> homes = [.. Directory.EnumerateFiles(Path.Combine(Passenger.Tests.Debugging.Helpers.Debuggees.Root, "src"), "*.resx", SearchOption.AllDirectories)
            .Select(f => Path.GetFileName(f).Split('.')[0])];
        IReadOnlyList<(string Path, Microsoft.CodeAnalysis.SyntaxNode Root)> files = UiSyntax(token);
        FilledWords filled = new(homes, files.Select(f => f.Root));
        List<string> found = [.. files.SelectMany(f => filled.Fixed(f.Path, f.Root))];
        Assert.True(filled.Fills > 150, $"Only {filled.Fills} fills of a drop-down's or a list's items were found: the search no longer reads them");
        Assert.True(found.Count == 0, $"{found.Count} drop-downs and lists are filled with words of Passenger's own said once, which stay in the language "
            + "they were filled in when it changes: make a drop-down's choices of words with DropDown.Choices, beside the names a person or a program gave, "
            + $"and give a list's rows their words through ShownWords (a row of its own, ReusedRows):\n{string.Join("\n", found)}");

        // Words said once, listed as they are or held by what fills a list fail; names, choices and words a row says pass.
        Assert.NotEmpty(Read("box.ItemsSource = (string[])[EndpointWords.NoEnvironment.Shown, .. names];"));
        Assert.NotEmpty(Read("box.ItemsSource = new[] { ToolWindowWords.LittleEndian, ToolWindowWords.BigEndian };"));
        Assert.NotEmpty(Read("box.ItemsSource = Said;", "static IReadOnlyList<string> Said => [LaunchWords.PartStart.Shown];"));
        Assert.NotEmpty(Read("box.ItemsSource = sizes;", "Words[] sizes = [];"));
        Assert.NotEmpty(Read("List<Choice> choices = []; choices.Add(new(null, SettingsWords.SameAsTheme.Shown)); box.ItemsSource = choices;"));
        Assert.Empty(Read("box.ItemsSource = (object[])[.. DropDown.Choices([EndpointWords.NoEnvironment]), .. names];"));
        Assert.Empty(Read("box.ItemsSource = remotes.Select(r => r.Name).ToList();"));
        Assert.Empty(Read("box.ItemsSource = (object[])[.. projects, LaunchWords.NotLoaded(name)]; ReusedRows.Use(box, Row);"));

        List<string> Read(string body, string members = "")
        {
            Microsoft.CodeAnalysis.SyntaxNode root = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText($"class Box {{ void Fill() {{ {body} }} {members} }}", cancellationToken: token).GetRoot(token);
            return [.. new FilledWords(homes, [root]).Fixed("Box.cs", root)];
        }
    }

    /// <summary>What a drop-down or a list is filled with, read from the UI's syntax for Words of Passenger's own said once or
    /// listed where nothing says them again: a fill's items followed through what holds them, a local, a parameter, a field
    /// or a property of its own type or one another type of the UI declares (<c>Type.Member</c>).</summary>
    private sealed class FilledWords(HashSet<string> homes, IEnumerable<Microsoft.CodeAnalysis.SyntaxNode> roots)
    {
        /// <summary>The methods that hand on the items of what they are called on, a projection's being its lambda's.</summary>
        private static readonly HashSet<string> Passing = ["ToList", "ToArray", "AsEnumerable", "Cast", "OfType", "Take", "Skip", "Where", "Order", "OrderBy",
            "OrderByDescending", "ThenBy", "Distinct", "Reverse", "Concat", "Append", "Prepend", "Union"];

        private readonly Dictionary<(string Type, string Member), Microsoft.CodeAnalysis.SyntaxNode> members = Members(roots);

        /// <summary>How many fills were read.</summary>
        public int Fills { get; private set; }

        /// <summary>Each fill of a file holding words said once, by its place, line and why.</summary>
        public IEnumerable<string> Fixed(string path, Microsoft.CodeAnalysis.SyntaxNode root)
        {
            foreach (Microsoft.CodeAnalysis.SyntaxNode node in root.DescendantNodes())
            {
                (Syntax.ExpressionSyntax Items, string? Target)? fill = node switch
                {
                    Syntax.AssignmentExpressionSyntax { Left: Syntax.IdentifierNameSyntax { Identifier.ValueText: "ItemsSource" }, Parent: Syntax.InitializerExpressionSyntax { Parent: { } made } } set =>
                        (set.Right, Assigned(made)),
                    Syntax.AssignmentExpressionSyntax { Left: Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ItemsSource" } member } set => (set.Right, NameOf(member.Expression)),
                    Syntax.InvocationExpressionSyntax
                    {
                        Expression: Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add" or "Insert" or "AddRange", Expression: Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Items" } items },
                        ArgumentList.Arguments: [.., var last],
                    } => (last.Expression, NameOf(items.Expression)),
                    _ => null,
                };
                // A native menu filled as it opens says its words in the language then in force.
                if (fill is not { } each || node.Ancestors().OfType<Syntax.AssignmentExpressionSyntax>().Any(a => a.Left is Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "NeedsUpdate" }))
                {
                    continue;
                }
                Fills++;
                Microsoft.CodeAnalysis.SyntaxNode? type = node.Ancestors().OfType<Syntax.TypeDeclarationSyntax>().FirstOrDefault();
                bool rowed = each.Target is { } target && type is not null
                    && Regex.IsMatch(type.ToString(), $@"\bReusedRows\.Use\(\s*{Regex.Escape(target)}\b|\b{Regex.Escape(target)}\.(?:ItemTemplate|SelectionBoxItemTemplate)\s*=");
                if (Why(each.Items, rowed, 0) is { } why)
                {
                    int line = node.GetLocation().GetLineSpan().StartLinePosition.Line;
                    yield return $"{path}:{line + 1}: {why}: {node.SyntaxTree.GetText().Lines[line].ToString().Trim()}";
                }
            }
        }

        /// <summary>Why items hold words said once, or null where they hold none: Words said into a string, or listed as
        /// they are where no row says them (<paramref name="rowed"/> where one does).</summary>
        private string? Why(Syntax.ExpressionSyntax items, bool rowed, int depth)
        {
            if (depth > 4)
            {
                return null;
            }
            switch (items)
            {
                case Syntax.ParenthesizedExpressionSyntax inner:
                    return Why(inner.Expression, rowed, depth);
                case Syntax.PostfixUnaryExpressionSyntax suppressed:
                    return Why(suppressed.Operand, rowed, depth);
                case Syntax.CastExpressionSyntax cast:
                    return !rowed && HoldsWords(cast.Type) ? ListedAsIs : Why(cast.Expression, rowed, depth);
                case Syntax.CollectionExpressionSyntax collected:
                    return collected.Elements.Select(e => e switch
                    {
                        Syntax.ExpressionElementSyntax one => Why(one.Expression, rowed, depth),
                        Syntax.SpreadElementSyntax spread => Why(spread.Expression, rowed, depth),
                        _ => null,
                    }).FirstOrDefault(w => w is not null);
                case Syntax.ArrayCreationExpressionSyntax array:
                    return !rowed && HoldsWords(array.Type.ElementType) ? ListedAsIs : array.Initializer?.Expressions.Select(e => Why(e, rowed, depth)).FirstOrDefault(w => w is not null);
                case Syntax.ImplicitArrayCreationExpressionSyntax array:
                    return array.Initializer.Expressions.Select(e => Why(e, rowed, depth)).FirstOrDefault(w => w is not null);
                case Syntax.ConditionalExpressionSyntax chosen:
                    return Why(chosen.WhenTrue, rowed, depth) ?? Why(chosen.WhenFalse, rowed, depth);
                case Syntax.BinaryExpressionSyntax { RawKind: (int)Microsoft.CodeAnalysis.CSharp.SyntaxKind.CoalesceExpression } coalesced:
                    return Why(coalesced.Left, rowed, depth) ?? Why(coalesced.Right, rowed, depth);
                case Syntax.InvocationExpressionSyntax { Expression: Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax { Identifier.ValueText: "DropDown" }, Name.Identifier.ValueText: "Choices" } }:
                    return null;
                case Syntax.InvocationExpressionSyntax { Expression: Syntax.MemberAccessExpressionSyntax called } call:
                    string method = called.Name.Identifier.ValueText;
                    if (IsWords(call, call))
                    {
                        return rowed ? null : ListedAsIs;
                    }
                    if (method is "Select" && call.ArgumentList.Arguments is [{ Expression: Syntax.LambdaExpressionSyntax { ExpressionBody: { } projected } }])
                    {
                        return Why(projected, rowed, depth);
                    }
                    return Passing.Contains(method)
                        ? Why(called.Expression, rowed, depth) ?? call.ArgumentList.Arguments.Select(a => Why(a.Expression, rowed, depth)).FirstOrDefault(w => w is not null)
                        : SaidWithin(call);
                case Syntax.InvocationExpressionSyntax { Expression: Syntax.IdentifierNameSyntax } call when IsWords(call, call):
                    return rowed ? null : ListedAsIs;
                case Syntax.MemberAccessExpressionSyntax member:
                    if (SaidOnce(member))
                    {
                        return SaidNow;
                    }
                    if (IsWords(member, member))
                    {
                        return rowed ? null : ListedAsIs;
                    }
                    return member.Expression is Syntax.IdentifierNameSyntax home && members.TryGetValue((home.Identifier.ValueText, member.Name.Identifier.ValueText), out Microsoft.CodeAnalysis.SyntaxNode? declared)
                        ? Held(declared, rowed, depth) : null;
                case Syntax.IdentifierNameSyntax named:
                    return Declared(named) is { } declaration ? Held(declaration, rowed, depth) : null;
                default:
                    return SaidWithin(items);
            }
        }

        private const string SaidNow = "Words said once into a string (Shown)";

        private const string ListedAsIs = "Words listed as items, shown as they read when the list was filled";

        /// <summary>Why what a declaration holds is words said once: its type Words, or what it is given.</summary>
        private string? Held(Microsoft.CodeAnalysis.SyntaxNode declaration, bool rowed, int depth)
        {
            Syntax.TypeSyntax? type = TypeOf(declaration);
            if (type is not null && HoldsWords(type))
            {
                return rowed ? null : ListedAsIs;
            }
            foreach (Syntax.ExpressionSyntax given in Given(declaration))
            {
                if (Why(given, rowed, depth + 1) is { } why)
                {
                    return why;
                }
            }
            return null;
        }

        /// <summary>Words said into a string anywhere in an expression but a lambda's body, which runs later.</summary>
        private string? SaidWithin(Microsoft.CodeAnalysis.SyntaxNode node) =>
            node.DescendantNodesAndSelf(n => n is not Syntax.AnonymousFunctionExpressionSyntax).OfType<Syntax.MemberAccessExpressionSyntax>().Any(SaidOnce) ? SaidNow : null;

        /// <summary>Whether a member access says Words into a string: Shown read (not called) of Words certainly, a words
        /// resource's member, something declared Words, or another Shown (a string has none).</summary>
        private bool SaidOnce(Syntax.MemberAccessExpressionSyntax member) =>
            member is { Name.Identifier.ValueText: "Shown" } && !(member.Parent is Syntax.InvocationExpressionSyntax called && called.Expression == member)
            && (member.Expression is Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Shown" } || IsWords(member.Expression, member));

        /// <summary>Whether an expression is Words: a words resource's member or call, Words' own (Words.Verbatim), or a name
        /// declared Words where <paramref name="at"/> reads it.</summary>
        private bool IsWords(Syntax.ExpressionSyntax expression, Microsoft.CodeAnalysis.SyntaxNode at) => expression switch
        {
            Syntax.ParenthesizedExpressionSyntax inner => IsWords(inner.Expression, at),
            Syntax.PostfixUnaryExpressionSyntax suppressed => IsWords(suppressed.Operand, at),
            Syntax.InvocationExpressionSyntax { Expression: Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax home } } => Home(home),
            Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax home } member => Home(home)
                || members.TryGetValue((home.Identifier.ValueText, member.Name.Identifier.ValueText), out Microsoft.CodeAnalysis.SyntaxNode? declared) && TypeOf(declared) is { } type && IsWordsType(type),
            Syntax.IdentifierNameSyntax named => Declared(named) is { } declaration && TypeOf(declaration) is { } type && IsWordsType(type),
            Syntax.InvocationExpressionSyntax { Expression: Syntax.IdentifierNameSyntax method } => Declared(method) is Syntax.MethodDeclarationSyntax made && IsWordsType(made.ReturnType),
            _ => false,
        };

        private bool Home(Syntax.IdentifierNameSyntax name) => name.Identifier.ValueText == "Words" || homes.Contains(name.Identifier.ValueText);

        /// <summary>Whether a type is Words itself, maybe null.</summary>
        private static bool IsWordsType(Syntax.TypeSyntax type) => TypeName(type) == "Words";

        /// <summary>Whether a type is or holds Words: Words, an array or a collection of them.</summary>
        private static bool HoldsWords(Syntax.TypeSyntax type) => type.DescendantNodesAndSelf().OfType<Syntax.IdentifierNameSyntax>().Any(n => n.Identifier.ValueText == "Words")
            && !type.DescendantNodesAndSelf().OfType<Syntax.GenericNameSyntax>().Any(g => g.Identifier.ValueText is "Func" or "Action" or "Dictionary" or "IReadOnlyDictionary");

        /// <summary>The local, parameter, field, property or method a name reads where it is read: its own member's first,
        /// then its types', inner to outer.</summary>
        private static Microsoft.CodeAnalysis.SyntaxNode? Declared(Syntax.IdentifierNameSyntax name)
        {
            string wanted = name.Identifier.ValueText;
            foreach (Microsoft.CodeAnalysis.SyntaxNode around in name.Ancestors())
            {
                switch (around)
                {
                    case Syntax.BaseMethodDeclarationSyntax or Syntax.LocalFunctionStatementSyntax or Syntax.AccessorDeclarationSyntax or Syntax.PropertyDeclarationSyntax:
                        IEnumerable<Microsoft.CodeAnalysis.SyntaxNode> locals = around.DescendantNodes().Where(n => n is Syntax.VariableDeclaratorSyntax { Identifier.ValueText: var v } && v == wanted
                            || n is Syntax.ParameterSyntax { Identifier.ValueText: var p } && p == wanted || n is Syntax.ForEachStatementSyntax { Identifier.ValueText: var f } && f == wanted);
                        if (locals.FirstOrDefault() is { } local)
                        {
                            return local;
                        }
                        break;
                    case Syntax.TypeDeclarationSyntax type:
                        foreach (Syntax.MemberDeclarationSyntax member in type.Members)
                        {
                            if (Named(member, wanted) is { } own)
                            {
                                return own;
                            }
                        }
                        break;
                }
            }
            return null;
        }

        /// <summary>A type's member of a name: a field's variable, a property or a method.</summary>
        private static Microsoft.CodeAnalysis.SyntaxNode? Named(Syntax.MemberDeclarationSyntax member, string name) => member switch
        {
            Syntax.FieldDeclarationSyntax field => field.Declaration.Variables.FirstOrDefault(v => v.Identifier.ValueText == name),
            Syntax.PropertyDeclarationSyntax property when property.Identifier.ValueText == name => property,
            Syntax.MethodDeclarationSyntax method when method.Identifier.ValueText == name => method,
            _ => null,
        };

        /// <summary>Every member each type of the UI declares, by the type's name and its own.</summary>
        private static Dictionary<(string Type, string Member), Microsoft.CodeAnalysis.SyntaxNode> Members(IEnumerable<Microsoft.CodeAnalysis.SyntaxNode> roots)
        {
            Dictionary<(string Type, string Member), Microsoft.CodeAnalysis.SyntaxNode> declared = [];
            foreach (Syntax.TypeDeclarationSyntax type in roots.SelectMany(r => r.DescendantNodes().OfType<Syntax.TypeDeclarationSyntax>()))
            {
                foreach (Syntax.MemberDeclarationSyntax member in type.Members)
                {
                    IEnumerable<(string Name, Microsoft.CodeAnalysis.SyntaxNode Node)> named = member switch
                    {
                        Syntax.FieldDeclarationSyntax field => field.Declaration.Variables.Select(v => (v.Identifier.ValueText, (Microsoft.CodeAnalysis.SyntaxNode)v)),
                        Syntax.PropertyDeclarationSyntax property => [(property.Identifier.ValueText, property)],
                        _ => [],
                    };
                    foreach ((string name, Microsoft.CodeAnalysis.SyntaxNode node) in named)
                    {
                        declared.TryAdd((type.Identifier.ValueText, name), node);
                    }
                }
            }
            return declared;
        }

        /// <summary>The type a declaration names; null where it names none (a var, a lambda's parameter).</summary>
        private static Syntax.TypeSyntax? TypeOf(Microsoft.CodeAnalysis.SyntaxNode declaration) => declaration switch
        {
            Syntax.VariableDeclaratorSyntax { Parent: Syntax.VariableDeclarationSyntax variables } => variables.Type,
            Syntax.ParameterSyntax parameter => parameter.Type,
            Syntax.ForEachStatementSyntax each => each.Type,
            Syntax.PropertyDeclarationSyntax property => property.Type,
            Syntax.MethodDeclarationSyntax method => method.ReturnType,
            _ => null,
        };

        /// <summary>What a declaration is given: its initializer or body, and for a local, what is added to it after.</summary>
        private static IEnumerable<Syntax.ExpressionSyntax> Given(Microsoft.CodeAnalysis.SyntaxNode declaration)
        {
            switch (declaration)
            {
                case Syntax.VariableDeclaratorSyntax { Initializer.Value: { } initial } variable:
                    yield return initial;
                    if (variable.Ancestors().FirstOrDefault(a => a is Syntax.BlockSyntax) is { } block)
                    {
                        foreach (Syntax.InvocationExpressionSyntax added in block.DescendantNodes().OfType<Syntax.InvocationExpressionSyntax>())
                        {
                            if (added is { Expression: Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add" or "Insert" or "AddRange", Expression: Syntax.IdentifierNameSyntax list }, ArgumentList.Arguments: [.., var last] }
                                && list.Identifier.ValueText == variable.Identifier.ValueText)
                            {
                                yield return last.Expression;
                            }
                        }
                    }
                    break;
                case Syntax.PropertyDeclarationSyntax property:
                    if (property.ExpressionBody?.Expression is { } bodied)
                    {
                        yield return bodied;
                    }
                    if (property.Initializer?.Value is { } value)
                    {
                        yield return value;
                    }
                    if (property.AccessorList?.Accessors.FirstOrDefault(a => a.Keyword.ValueText == "get")?.ExpressionBody?.Expression is { } got)
                    {
                        yield return got;
                    }
                    break;
            }
        }

        /// <summary>The name of what a fill's object creation is given to: a variable, a field or a property.</summary>
        private static string? Assigned(Microsoft.CodeAnalysis.SyntaxNode made) => made.Parent switch
        {
            Syntax.EqualsValueClauseSyntax { Parent: Syntax.VariableDeclaratorSyntax variable } => variable.Identifier.ValueText,
            Syntax.EqualsValueClauseSyntax { Parent: Syntax.PropertyDeclarationSyntax property } => property.Identifier.ValueText,
            Syntax.AssignmentExpressionSyntax { Left: var target } => NameOf(target),
            _ => null,
        };

        /// <summary>The last name an expression reads: a variable's, a member's.</summary>
        private static string? NameOf(Syntax.ExpressionSyntax expression) => expression switch
        {
            Syntax.IdentifierNameSyntax name => name.Identifier.ValueText,
            Syntax.MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            _ => null,
        };
    }

    /// <summary>A value typed over in its row is a ValueField, one height and one look in the debugger's values, the Live
    /// Visual Tree's and a Godot scene's properties: the in-row class given anywhere but ValueField fails here, naming its
    /// line, as does code shown through the code font alone, which stands at the body's size, a third size of code beside
    /// the editor's and a pane's: code takes the code step (StyleClasses.Code), and InCodeFont only a run in running text or
    /// an element given its step (a badge's letters, TypeRamp.Code).</summary>
    [Fact]
    public void A_value_typed_in_its_row_is_a_ValueField_and_code_shown_takes_the_code_step()
    {
        Regex inRow = new(@"\bStyleClasses\.InRow\b");
        string[] typed = [.. UiFiles().Where(f => !f.Path.EndsWith("/ValueField.cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => inRow.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(typed.Length == 0, $"{typed.Length} values are typed over in a row of their own making: make each a ValueField:\n{string.Join("\n", typed)}");

        Regex codeFont = new(@"\.InCodeFont\(\)|\bFontFamily\s*=\s*[\w.]*\bCodeFont\b");
        Regex stepped = new(@"\bStyleClasses\.BadgeText\b|\bTypeRamp\.\w+|^\s*run\.InCodeFont\(\)");
        string[] alone = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => codeFont.IsMatch(l.Text) && !stepped.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}: {l.Text.Trim()}")];
        Assert.True(alone.Length == 0, $"{alone.Length} places show code in the code font at the body's size, a third size of code: give each "
            + $"StyleClasses.Code:\n{string.Join("\n", alone)}");
        Assert.Matches(codeFont, "        TextBlock code = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis }.InCodeFont();");
        Assert.Matches(codeFont, "        FontFamily = Passenger.Editor.CodeEditor.CodeFont,");
        Assert.Matches(stepped, "        TextBlock text = new TextBlock { Classes = { StyleClasses.BadgeText }, Text = method }.InCodeFont();");
    }

    /// <summary>A dialog opens at one of the widths <see cref="DialogWidths"/> gives a kind of dialog, so a form is one width
    /// wherever it opens: a dialog's width written as a number of its own, or one handed to a refactoring's frame, fails
    /// here, naming its line, as does a size fixed by hand rather than by <see cref="DialogWidths.Fix"/>.</summary>
    [Fact]
    public void Every_dialog_opens_at_one_of_the_widths_of_its_kind()
    {
        Regex dialog = new(@"\bclass\s+\w+Dialog\b[^{]*:\s*(?:IdeWindow|RefactoringDialog)\b");
        Regex own = new(@"^\s+Width\s*=\s*\d+(?:\.\d+)?\s*;|(?:^\s+|""\s*,\s*)\d{3,4}\)\s*$", RegexOptions.Multiline);
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && dialog.IsMatch(f.Text))
            .SelectMany(f => own.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: {m.Value.Trim()}"))];
        Assert.True(found.Length == 0, $"{found.Length} dialogs open at a width of their own, so like dialogs open at unlike widths: give each the width of its kind "
            + $"from DialogWidths (Question, Form, Wide, Workspace):\n{string.Join("\n", found)}");
        Assert.Matches(own, "        Width = 600;");
        Assert.Matches(own, "            720)");
        Assert.Matches(own, "            \"Specify a new name\", 720)");
        Assert.DoesNotMatch(own, "        Width = DialogWidths.Form;");
        Regex fixedByHand = new(@"\bCanResize\s*=\s*(?:false|""False"")");
        string[] byHand = [.. UiFiles().Where(f => !f.Path.EndsWith("/DialogWidths.cs", StringComparison.Ordinal))
            .SelectMany(f => fixedByHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(byHand.Length == 0, $"{byHand.Length} dialogs fix their size by hand, so one may grow, start elsewhere or take a width of its own "
            + $"where the others do not: fix each through DialogWidths.Fix:\n{string.Join("\n", byHand)}");
        Assert.Matches(fixedByHand, "        CanResize = false;");
    }

    /// <summary>Work under way in a dialog is drawn as one line (Shell.axaml's ProgressBar), so a progress bar given a
    /// height of its own fails here, naming its line.</summary>
    [Fact]
    public void Every_progress_bar_is_the_one_line_of_the_theme()
    {
        Regex bar = new(@"\bnew\s+ProgressBar\b\s*\{|\bProgressBar\s+\w+\s*=\s*new\s*\(\s*\)\s*\{");
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal))
            .SelectMany(f => bar.Matches(f.Text).Where(m => Regex.IsMatch(Initializer(f.Text, m.Index + m.Length), @"\b(?:Min)?Height\s*="))
                .Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} progress bars are given a height of their own, so work under way is drawn unlike in each dialog: "
            + $"leave the height to Shell.axaml's ProgressBar:\n{string.Join("\n", found)}");
    }

    /// <summary>A folder's or file's field and its Browse… button are a BrowseRow, which makes the button, so every one
    /// stands, reads and spaces one way: a Browse… button made anywhere else fails here, naming its line.</summary>
    [Fact]
    public void Every_Browse_button_is_a_BrowseRows_own()
    {
        Regex byHand = new(@"\bContent\s*=\s*""Browse(?:…|\.\.\.)""");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/BrowseRow.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} Browse… buttons are made by hand beside their fields: make each row with BrowseRow.Of(field, pick):\n{string.Join("\n", found)}");
    }

    /// <summary>The system's panel for a folder or file is asked through Pickers, so every one is titled, opens where it was
    /// given, names its kinds of file and answers a path one way: a panel asked, a start folder looked up or a kind of file
    /// made anywhere else fails here, naming its line.</summary>
    [Fact]
    public void Every_folder_or_file_the_person_picks_is_asked_through_Pickers()
    {
        Regex byHand = new(@"\b(?:OpenFolderPickerAsync|OpenFilePickerAsync|OpenFilePickerWithResultAsync|SaveFilePickerAsync|SaveFilePickerWithResultAsync|TryGetFolderFromPathAsync)\b|\bnew\s+FilePickerFileType\b");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/Pickers.cs", StringComparison.Ordinal) && !f.Path.EndsWith("/SavePanel.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} panels are asked by hand, so their titles, start folders and answers drift apart: ask each through "
            + $"Pickers.FolderAsync, FileAsync, FilesAsync or SaveAsync, its kinds of file Pickers.Type:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        IReadOnlyList<IStorageFolder> picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = t });");
        Assert.Matches(byHand, "    private static FilePickerFileType Kind => new FilePickerFileType(\"x\") { Patterns = [\"*.x\"] };");
    }

    /// <summary>The window's clipboard is written and read through ClipboardText, so every copy lands one way and a control
    /// shown in no window copies nothing: a clipboard reached anywhere else in the App, the editor or the terminal fails here,
    /// naming its line.</summary>
    [Fact]
    public void Every_copy_and_read_of_the_clipboard_goes_through_ClipboardText()
    {
        Regex byHand = new(@"\.Clipboard\b|\bClipboard\s+is\b|\bClipboardExtensions\b|\bIClipboard\b");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/ClipboardText.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} places reach the clipboard by hand, so a copy from a control shown in no window throws or is lost "
            + $"unlike every other: copy with ClipboardText.CopyAsync and read with ClipboardText.ReadAsync:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)");
        Assert.Matches(byHand, "        if (Clipboard is { } clipboard)");
    }

    /// <summary>This build is named one way wherever it is named, Product.Named (its version and its commit's first
    /// characters), or by its commit alone through Product.ShortCommit, as the log, a crash, a report and About each named
    /// it their own way: the commit read anywhere else in the App, the editor or the terminal fails here, naming its line.</summary>
    [Fact]
    public void This_build_is_named_one_way_through_Product_Named()
    {
        Regex byHand = new(@"\bProduct\.Commit\b");
        string[] found = [.. UiFiles().SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} places name this build by its commit by hand, so the log, a crash, a report or About name it "
            + $"otherwise than the rest: name it with Product.Named, its commit alone with Product.ShortCommit:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        IdeErrors.Write($\"Passenger {Product.Version} ({Product.Commit ?? \"no commit\"}) on {RuntimeInformation.OSDescription}\");");
    }

    /// <summary>A button that copies words for the person to paste elsewhere, then says Copied, is a CopyButton (Copy
    /// Command beside a refusal, each agent's setup in Settings), so every one copies and says so one way: a button worded
    /// Copy, Copy and a name, or Copied by hand fails here, naming its line.</summary>
    [Fact]
    public void Every_button_that_copies_then_says_Copied_is_a_CopyButton()
    {
        Regex byHand = new(@"\bContent\s*=\s*[^;,}]*""Cop(?:y(?: [A-Z]\w*)?|ied)""");
        string[] found = [.. UiFiles().Where(f => !f.Path.EndsWith("/CopyButton.cs", StringComparison.Ordinal))
            .SelectMany(f => f.Text.Split('\n').Select((line, i) => (f.Path, Line: i + 1, Text: line)))
            .Where(l => byHand.IsMatch(l.Text)).Select(l => $"{l.Path}:{l.Line}")];
        Assert.True(found.Length == 0, $"{found.Length} buttons copy and say so by hand, so their words and clipboard drift from every other copy's: "
            + $"make each a CopyButton:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        other.Content = other == copy ? \"Copied\" : \"Copy\";");
        Assert.Matches(byHand, "    Button copyCommand = new() { Content = \"Copy Command\", IsVisible = false };");
        Assert.DoesNotMatch(byHand, "        Button copy = new() { Content = \"Copy and Close\" };");
    }

    /// <summary>A tool window's two panes, and an editor and its file's own pane (a preview), are a PaneSplit, so a side
    /// dock's width or a narrow window's editors stand them one over the other: panes side by side over a divider of their
    /// own stay that way however narrow, the Git window's log a line of letters. The dock's areas, an editor's splits and a
    /// dialog's panes are no two panes of one thing.</summary>
    [Fact]
    public void Every_tool_windows_two_panes_are_a_PaneSplit()
    {
        string[] found = [.. UiFiles()
            .Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/PaneSplit.cs", StringComparison.Ordinal) && !f.Path.EndsWith("/HairlineSplitter.cs", StringComparison.Ordinal)
                && !f.Path.EndsWith("Dialog.cs", StringComparison.Ordinal) && !f.Path.Contains("/Docking/", StringComparison.Ordinal))
            .SelectMany(f => Regex.Matches(f.Text, @"HairlineDivider\(GridResizeDirection\.Columns").Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} tool windows' panes stand side by side however narrow the window: make each a PaneSplit:\n{string.Join("\n", found)}");
        Regex leastByHand = new(@"\.RowDefinitions\[\d+\]\.MinHeight\s*=");
        string[] least = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/PaneSplit.cs", StringComparison.Ordinal) && !f.Path.Contains("/Docking/", StringComparison.Ordinal))
            .SelectMany(f => leastByHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(least.Length == 0, $"{least.Length} panes' least heights are set by hand, which PaneSplit lays again at its first measure, so the pane can be "
            + $"dragged shut: give each through PaneSplit.FirstLeastHigh and SecondLeastHigh:\n{string.Join("\n", least)}");
    }

    /// <summary>A press becomes a drag at one distance wherever something is dragged (DragGesture.Drags), so a Toolbox item, a
    /// form's component and a diagram's box start moving as a tab or a tool window does: a distance of a drag's own, or a
    /// press's move measured against a number by hand, fails here, naming its line.</summary>
    [Fact]
    public void Every_drag_begins_at_DragGestures_one_distance()
    {
        Regex byHand = new(@"\bconst\s+double\s+\w*(?:Drag|Threshold)\w*\s*=|Math\.Abs\(\w+\.[XY]\)(?:\s*\+\s*Math\.Abs\(\w+\.[XY]\))?\s*[<>]=?\s*\w");
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/Docking/DragGesture.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} drags begin at a distance of their own, so one moves at a press another takes for a click: "
            + $"ask DragGesture.Drags of each:\n{string.Join("\n", found)}");
        Assert.Matches(byHand, "        if (press.Dragging || Math.Abs(moved.X) >= DragThreshold || Math.Abs(moved.Y) >= DragThreshold)");
        Assert.Matches(byHand, "        dragged |= Math.Abs(by.X) + Math.Abs(by.Y) > 4;");
    }

    /// <summary>Every icon button is made by ToolButtons (the title bar's and the find bar's declared in XAML and given their
    /// look there, a glyph's small one inside a chip, a field or a tab), so each is one size, one radius and named, coloured
    /// and greyed one way: the tool button's, a counted filter's, the small button's and the in-field button's classes named
    /// elsewhere (a tab's × its tabs' own), a button's icon coloured by hand rather than by ToolButtons.Coloured, and a
    /// control of the App greyed by hand with its tip set beside it, fail here, naming the line.</summary>
    [Fact]
    public void Every_icon_button_is_made_and_greyed_with_why_by_ToolButtons()
    {
        (Regex Named, string[] Owners)[] owned =
        [
            (new(@"\bStyleClasses\.(?:Tool|Outcome)\b|Classes=""[^""]*\b(?:tool|outcome)\b"), ["/ToolButtons.cs"]),
            (new(@"\bnew\s+Button\b[^;]*\bStyleClasses\.Small\b|\bButton\s+\w+\s*=\s*new\(\)\s*\{[^;]*\bStyleClasses\.Small\b|<Button\b[^>]*\bClasses=""[^""]*\bsmall\b"), ["/ToolButtons.cs"]),
            (new(@"\bStyleClasses\.TabClose\b|Classes=""[^""]*\btabClose\b"), ["/ToolWindows/ToolTabs.cs", "/Editors/EditorGroup.cs"]),
            (new(@"\bStyleClasses\.InField\b|Classes=""[^""]*\binField\b"), ["/ToolWindows/FilterMenu.cs"]),
            (new(@"\(PathIcon\)\s*[\w.\[\]]+\.Content\b[^;]*\bForeground|\.Content\s+as\s+PathIcon\b[^;]*\bForeground"), ["/ToolButtons.cs"]),
        ];
        // A menu's item is greyed by its own piece, ListMenus.Grey.
        string[] greyers = ["/ToolButtons.cs", "/ToolWindows/ListMenus.cs"];
        // The App's alone: the libraries under it (the terminal's menu) reach no ToolButtons.
        Regex greyed = new(@"\b([\w.\[\]]+)\.IsEnabled\s*=(?!=)");
        List<string> found = [];
        foreach ((string path, string text) in UiFiles())
        {
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                foreach ((Regex named, string[] owners) in owned)
                {
                    if (named.IsMatch(lines[i]) && !owners.Any(o => path.EndsWith(o, StringComparison.Ordinal)))
                    {
                        found.Add($"{path}:{i + 1}: {lines[i].Trim()}");
                    }
                }
                if (greyed.Match(lines[i]) is { Success: true } grey && path.StartsWith("src/Passenger.App/", StringComparison.Ordinal)
                    && !greyers.Any(o => path.EndsWith(o, StringComparison.Ordinal))
                    && lines.Skip(Math.Max(0, i - 3)).Take(7).Any(l => l.Contains($"ToolTip.SetTip({grey.Groups[1].Value},", StringComparison.Ordinal)))
                {
                    found.Add($"{path}:{i + 1}: greyed by hand with its tip set beside it: {lines[i].Trim()}");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} icon buttons are made or greyed by hand, so their size, radius, keys and tips drift from every other's: "
            + $"make each with ToolButtons (Of, Glyph, Small, Toggle, Counted, Coloured for an icon in a colour of its own, or Give for one declared elsewhere) "
            + $"and grey it with ToolButtons.Grey:\n{string.Join("\n", found)}");
        Assert.Matches(greyed, "        updateAll.IsEnabled = CanUpdateAll;");
        Assert.Matches(greyed, "            WriteButton.IsEnabled = writable is null;");
        Assert.DoesNotMatch(greyed, "        targetBox.IsEnabled &= idle;");
        Assert.DoesNotMatch(greyed, "        if (button.IsEnabled == false)");
        Assert.Matches(owned[0].Named, "            Button = new Button { Classes = { StyleClasses.Tool }, Content = glyph };");
        Assert.Matches(owned[0].Named, "                    <Button Name=\"PreviousButton\" Classes=\"tool\" ToolTip.Tip=\"Previous occurrence\">");
        Assert.DoesNotMatch(owned[0].Named, "                    <Border Classes=\"toolbarRule\" />");
        Assert.Matches(owned[1].Named, "        Button set = new() { Classes = { StyleClasses.Small }, Content = plus };");
        Assert.DoesNotMatch(owned[1].Named, "        PathIcon glyph = new() { Classes = { StyleClasses.Small } };");
        Assert.Matches(owned[4].Named, "        ((PathIcon)button.Content!).Bind(PathIcon.ForegroundProperty, button.GetResourceObservable(TokenKeys.HotReload));");
        Assert.Matches(owned[4].Named, "        (run.Content as PathIcon)!.Foreground = Brushes.Green;");
        Assert.DoesNotMatch(owned[4].Named, "        UpdateIcon.Bind(PathIcon.ForegroundProperty, UpdateIcon.GetResourceObservable(shown.Brush));");
        Assert.Matches(greyed, "        SaveAsProfileButton.IsEnabled = why is null;");
    }

    /// <summary>A control of the App greyed is greyed saying why, its tip naming the reason as it greys
    /// (ToolButtons.Grey; a Settings row through the setting it follows, SettingRow.When): a bare <c>IsEnabled = false</c>,
    /// or <c>IsEnabled="False"</c> in XAML, fails here, naming its line. A menu's heading (ListMenus), a list's heading row
    /// (ListRow) and a native menu's placeholder, none a control that acts, pass, as does what lies under the first start's
    /// page, taken out of reach while it asks.</summary>
    [Fact]
    public void Every_control_greyed_says_why()
    {
        Regex bare = new(@"\bIsEnabled\s*=\s*false\b|\bIsEnabled=""False""");
        string[] greyers = ["/ToolButtons.cs", "/ToolWindows/ListMenus.cs", "/ListRow.cs", "/MainWindow.FirstStart.cs"];
        List<string> found = [];
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.StartsWith("src/Passenger.App/", StringComparison.Ordinal)
            && !greyers.Any(g => f.Path.EndsWith(g, StringComparison.Ordinal))))
        {
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (bare.IsMatch(line) && !line.StartsWith("//", StringComparison.Ordinal) && !line.Contains("NativeMenuItem", StringComparison.Ordinal))
                {
                    found.Add($"{path}:{i + 1}: {line}");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} controls are greyed without saying why, so a person meets a dead button with no reason: grey each "
            + $"with ToolButtons.Grey and its reason in Refusals' or its area's words (a Settings row through SettingRow.When):\n{string.Join("\n", found)}");
        Assert.Matches(bare, "        create.IsEnabled = false;");
        Assert.Matches(bare, "        Second = new StrokeField(passesDialogKeys: false) { IsEnabled = false };");
        Assert.Matches(bare, "                    <Button Name=\"StopButton\" IsEnabled=\"False\" />");
        Assert.DoesNotMatch(bare, "        create.IsEnabled = chosen is not null;");
    }

    /// <summary>A drop-down of the App greys through ToolButtons.Grey, its tip saying why as a greyed button's does: one whose
    /// IsEnabled is set by hand, its name declared last as a ComboBox or a DropDown of Passenger's, fails here, naming its line.</summary>
    [Fact]
    public void Every_drop_down_greyed_says_why_in_its_tip()
    {
        Regex declared = new(@"\b([A-Z]\w*)(?:<[^>]*>)?\??\s+(\w+)\s*(?:=(?!=)|;|,|\))");
        Regex greyed = new(@"\b(\w+)\.IsEnabled\s*=(?!=)");
        List<string> found = [];
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.StartsWith("src/Passenger.App/", StringComparison.Ordinal) && f.Path.EndsWith(".cs", StringComparison.Ordinal)
            && !f.Path.EndsWith("/ToolButtons.cs", StringComparison.Ordinal)))
        {
            Dictionary<string, bool> dropDowns = [];
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (Match declaration in declared.Matches(lines[i]))
                {
                    string type = declaration.Groups[1].Value;
                    dropDowns[declaration.Groups[2].Value] = type.EndsWith("ComboBox", StringComparison.Ordinal) || type.EndsWith("DropDown", StringComparison.Ordinal);
                }
                if (greyed.Match(lines[i]) is { Success: true } grey && dropDowns.GetValueOrDefault(grey.Groups[1].Value))
                {
                    found.Add($"{path}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} drop-downs are greyed by hand, so a person meets one greyed with no reason under the pointer: grey each with "
            + $"ToolButtons.Grey and its reason in Refusals' or its area's words:\n{string.Join("\n", found)}");
        Assert.Matches(declared, "        ComboBox modifiers = new CellDropDown { HorizontalAlignment = HorizontalAlignment.Stretch };");
        Assert.Matches(declared, "    private readonly ComboBox profileBox = new FormDropDown();");
        Assert.Matches(greyed, "            projects.IsEnabled = controller.Projects.Count > 1;");
        Assert.DoesNotMatch(greyed, "        if (projects.IsEnabled == false)");
    }

    /// <summary>A part of the App the window lends its status bar to (a controller's parts, a pane made with the window's
    /// words) is lent the window's Refuse beside it, so a refusal said there is heard at once, as an action's is: a
    /// construction handed the status bar's words (a lambda setting status.Text or calling Say) and no Refuse fails here,
    /// naming its file.</summary>
    [Fact]
    public void Every_part_lent_the_status_bar_is_lent_Refuse()
    {
        Regex made = new(@"\bnew\s+[\w.]+\s*\(");
        Regex sink = new(@"\b\w+\s*=>\s*(?:status\.Text\s*=|Say\()");
        List<string> found = [];
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.StartsWith("src/Passenger.App/", StringComparison.Ordinal) && f.Path.EndsWith(".cs", StringComparison.Ordinal)))
        {
            foreach (string statement in text.Split(';'))
            {
                if (made.IsMatch(statement) && sink.IsMatch(statement) && !statement.Contains("Refuse(", StringComparison.Ordinal))
                {
                    string said = string.Join(' ', statement.Split((char[])[' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries));
                    found.Add($"{path}: {said[..Math.Min(160, said.Length)]}");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} parts are lent the status bar without Refuse, so their refusals are heard as calmly as news: "
            + $"lend each the window's Refuse beside its Say:\n{string.Join("\n", found)}");
        Assert.Matches(sink, "new OverlaysParts(Bottom, actions!, text => status.Text = text)");
        Assert.Matches(sink, "new OverlaysParts(Bottom, actions!, text => Say(text))");
        Assert.DoesNotMatch(sink, "Editors.SaveFailed += (_, problem) => status.Text = problem");
    }

    /// <summary>A style class is given only to a control a style of it takes: a selector of Shell.axaml or ControlThemes.axaml
    /// naming it on the type the control is styled as (its own or its StyleKeyOverride's), a base of it by <c>:is()</c>, or
    /// any control. A class borrowed from another kind of control, or given to a Passenger control styled as itself (a
    /// Border's on a Border of its own), styles nothing: each fails here, naming its line. C# is read by its syntax, the type
    /// taken from what makes the control, the declared type of what holds it, a cast or the class whose own it is.</summary>
    [Fact]
    public void Every_style_class_is_given_to_a_control_of_a_type_its_styles_name()
    {
        Dictionary<string, HashSet<string>> styledOn = ClassesStyledOn();
        Dictionary<string, Type[]> types = StyledTypes();
        IReadOnlyList<(string Path, string Text, Syntax.CompilationUnitSyntax? Root)> files = UiParsed();
        // Each of Passenger's controls styled as another, by the type its StyleKeyOverride names; any other as itself.
        Dictionary<string, string> styledAs = new(StringComparer.Ordinal);
        foreach (Syntax.PropertyDeclarationSyntax key in files.SelectMany(f => f.Root?.DescendantNodes().OfType<Syntax.PropertyDeclarationSyntax>() ?? []))
        {
            if (key.Identifier.ValueText == "StyleKeyOverride" && key.ExpressionBody?.Expression is Syntax.TypeOfExpressionSyntax typeOf
                && key.Parent is Syntax.ClassDeclarationSyntax owner && TypeName(typeOf.Type) is { } styled)
            {
                styledAs[owner.Identifier.ValueText] = styled;
            }
        }
        // A control of Passenger's is styled as the nearest of its own kinds that says, else as itself.
        string StyledAs(Type type)
        {
            for (Type? kind = type; kind is not null && kind.Assembly.GetName().Name?.StartsWith("Passenger", StringComparison.Ordinal) == true; kind = kind.BaseType)
            {
                if (styledAs.TryGetValue(kind.Name, out string? key))
                {
                    return key;
                }
            }
            return type.Name.Split('`')[0];
        }
        bool Takes(string on, Type[] given) => on.StartsWith(":is ", StringComparison.Ordinal)
            ? types.TryGetValue(on[4..], out Type[]? bases) && bases.Any(t => given.Any(t.IsAssignableFrom))
            : given.Any(g => StyledAs(g) == on);
        Dictionary<string, string> classOf = typeof(StyleClasses).GetFields().ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!, StringComparer.Ordinal);
        List<string> found = [];
        int checkedCount = 0;
        void Check(string path, int line, string? type, string style)
        {
            // A control held as any control may be of any kind.
            if (type is null or nameof(Control) or nameof(Visual) or nameof(StyledElement) || !types.TryGetValue(type, out Type[]? given))
            {
                return;
            }
            checkedCount++;
            HashSet<string> on = styledOn.GetValueOrDefault(style) ?? [];
            if (!on.Contains("*") && !on.Any(s => Takes(s, given)))
            {
                found.Add($"{path}:{line}: {style} given to a {type}, where a style takes it on {(on.Count == 0 ? "nothing" : string.Join(", ", on.Order(StringComparer.Ordinal)))}");
            }
        }
        foreach ((string path, string text, Microsoft.CodeAnalysis.SyntaxNode? root) in files)
        {
            if (root is null)
            {
                foreach (Match element in Regex.Matches(text, @"<(?:\w+:)?(\w+)\b[^>]*>"))
                {
                    foreach (Match given in Regex.Matches(element.Value, @"\sClasses=""([^""{]*)""|\sClasses\.([\w-]+)="))
                    {
                        foreach (string style in given.Groups[1].Success ? given.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries) : [given.Groups[2].Value])
                        {
                            Check(path, LineOf(text, element.Index), element.Groups[1].Value, style);
                        }
                    }
                }
                continue;
            }
            Dictionary<string, HashSet<string>> declared = DeclaredTypes(root);
            foreach (Microsoft.CodeAnalysis.SyntaxNode node in root.DescendantNodes())
            {
                (string? type, Syntax.ExpressionSyntax? named) = node switch
                {
                    Syntax.AssignmentExpressionSyntax
                    {
                        Left: Syntax.IdentifierNameSyntax { Identifier.ValueText: "Classes" },
                        Right: Syntax.InitializerExpressionSyntax,
                        Parent: Syntax.InitializerExpressionSyntax { Parent: Syntax.BaseObjectCreationExpressionSyntax made },
                    } => (MadeType(made), null),
                    Syntax.InvocationExpressionSyntax { Expression: Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add" or "Set" or "Insert" } call } invocation
                        when ClassesOwner(call.Expression, out Syntax.ExpressionSyntax? owner)
                        => (OwnerType(owner, node, declared), invocation.ArgumentList.Arguments.ElementAtOrDefault(call.Name.Identifier.ValueText == "Insert" ? 1 : 0)?.Expression),
                    _ => (null, null),
                };
                IEnumerable<Syntax.ExpressionSyntax> styles = named is not null ? [named]
                    : node is Syntax.AssignmentExpressionSyntax { Right: Syntax.InitializerExpressionSyntax list } ? list.Expressions : [];
                foreach (Syntax.ExpressionSyntax style in styles)
                {
                    if (style is Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax { Identifier.ValueText: "StyleClasses" }, Name.Identifier.ValueText: string constant }
                        && classOf.TryGetValue(constant, out string? value))
                    {
                        Check(path, node.GetLocation().GetLineSpan().StartLinePosition.Line + 1, type, value);
                    }
                }
            }
        }
        Assert.True(checkedCount > 500, $"Only {checkedCount} classes given to a control of a known type were found: the search no longer reads the code");
        Assert.True(found.Count == 0, $"{found.Count} classes are given to a control no style of theirs takes, so it looks as if it had none: give each "
            + $"a class its own kind of control is styled by, or none:\n{string.Join("\n", found)}");
    }

    /// <summary>A bar's top, its rules and a banner are the shared pieces (ToolBars.Top, ToolBars.Rule, Banner): a panel docked
    /// at a tool window's top holding its icon buttons, with neither a bar's height nor its rule; a line a pixel wide and
    /// some high between a bar's groups; and a Border docked at the top on the banner's tint, each built by hand, fail here,
    /// naming the line.</summary>
    [Fact]
    public void Every_bars_top_rule_and_banner_is_the_shared_piece()
    {
        Regex border = new(@"(?:\bnew\s+Border\b|\bBorder\s+\w+\s*=\s*new\(\))\s*\{");
        List<string> found = [];
        foreach ((string path, string text, Syntax.CompilationUnitSyntax? parsed) in UiParsed().Where(f => f.Root is not null))
        {
            if (path.EndsWith("/ToolBars.cs", StringComparison.Ordinal) || path.EndsWith("/Banner.cs", StringComparison.Ordinal))
            {
                continue;
            }
            foreach (Match match in border.Matches(text))
            {
                string own = Initializer(text, match.Index + match.Length);
                if (Regex.IsMatch(own, @"\bWidth\s*=\s*(?:1\b|Hairlines\.Width\b)") && Regex.IsMatch(own, @"\bHeight\s*="))
                {
                    found.Add($"{path}:{LineOf(text, match.Index)}: a bar's rule built by hand");
                }
            }
            foreach (Match banner in Regex.Matches(text, @"\b(\w+)\.Bind\(Border\.BackgroundProperty, \1\.GetResourceObservable\(TokenKeys\.Banner\)\)"))
            {
                string name = Regex.Escape(banner.Groups[1].Value);
                if (Regex.IsMatch(text, $@"\b{name}\s*=\s*new\b[^;]*\bDock\.Top\b|SetDock\({name}, Dock\.Top\)"))
                {
                    found.Add($"{path}:{LineOf(text, banner.Index)}: a banner built by hand");
                }
            }
            if (path.EndsWith("Dialog.cs", StringComparison.Ordinal))
            {
                continue;
            }
            Microsoft.CodeAnalysis.SyntaxNode root = parsed!;
            HashSet<string> buttons = [.. root.DescendantNodes().OfType<Syntax.VariableDeclaratorSyntax>()
                .Where(v => v.Initializer?.Value.ToString().StartsWith("ToolButtons.", StringComparison.Ordinal) == true).Select(v => v.Identifier.ValueText)];
            bool Button(Syntax.ExpressionSyntax held) => held.ToString().StartsWith("ToolButtons.", StringComparison.Ordinal)
                || held is Syntax.IdentifierNameSyntax { Identifier.ValueText: string named } && buttons.Contains(named);
            HashSet<string> dockedTop = [];
            HashSet<string> holdsButton = [];
            foreach (Syntax.InvocationExpressionSyntax call in root.DescendantNodes().OfType<Syntax.InvocationExpressionSyntax>())
            {
                if (call.Expression is Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax { Identifier.ValueText: "DockPanel" }, Name.Identifier.ValueText: "SetDock" }
                    && call.ArgumentList.Arguments is [{ Expression: Syntax.IdentifierNameSyntax docked }, _]
                    && call.ToString() == $"DockPanel.SetDock({docked.Identifier.ValueText}, Dock.Top)")
                {
                    dockedTop.Add(docked.Identifier.ValueText);
                }
                else if (call.ArgumentList.Arguments.Count == 1
                    && call.Expression is Syntax.MemberAccessExpressionSyntax
                    {
                        Name.Identifier.ValueText: "Add",
                        Expression: Syntax.MemberAccessExpressionSyntax
                        {
                            Name.Identifier.ValueText: "Children",
                            Expression: Syntax.IdentifierNameSyntax holder,
                        },
                    }
                    && call.Expression.ToString() == $"{holder.Identifier.ValueText}.Children.Add"
                    && Button(call.ArgumentList.Arguments[0].Expression))
                {
                    holdsButton.Add(holder.Identifier.ValueText);
                }
            }
            foreach (Syntax.VariableDeclaratorSyntax panel in root.DescendantNodes().OfType<Syntax.VariableDeclaratorSyntax>())
            {
                string name = panel.Identifier.ValueText;
                Syntax.InitializerExpressionSyntax? own = (panel.Initializer?.Value as Syntax.BaseObjectCreationExpressionSyntax)?.Initializer;
                bool top = own?.ToString().Contains("Dock.Top", StringComparison.Ordinal) == true
                    || dockedTop.Contains(name);
                bool holds = own?.Expressions.OfType<Syntax.AssignmentExpressionSyntax>()
                        .Any(a => a.Left.ToString() == "Children" && a.Right is Syntax.InitializerExpressionSyntax children && children.Expressions.Any(Button)) == true
                    || holdsButton.Contains(name);
                if (top && holds)
                {
                    found.Add($"{path}:{panel.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: a top bar of {name} built by hand, with neither a bar's height nor its rule");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} bars, rules or banners are built by hand, so their heights, rules and room drift from every other's: "
            + $"make each with ToolBars.Top, ToolBars.Rule or Banner (Banner.Wrapping for words read whole):\n{string.Join("\n", found)}");
    }

    /// <summary>A graph is one picture, GraphPicture, so every graph pans, zooms, routes its edges, steps between its nodes,
    /// tips, is heard and copies as Mermaid one way: a PanAndZoom made outside it, or a graph's edge drawn or routed
    /// (GraphEdges) in a file whose picture is not one, fails here, naming its line.</summary>
    [Fact]
    public void Every_graph_is_drawn_on_GraphPicture()
    {
        Regex apart = new(@"\bnew\s+PanAndZoom\s*\(|\bGraphEdges\.\w+\s*\(");
        List<string> found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/GraphPicture.cs", StringComparison.Ordinal)
                && !f.Path.EndsWith("/GraphEdges.cs", StringComparison.Ordinal))
            .SelectMany(f => apart.Matches(f.Text).Where(match => match.Value.StartsWith("new", StringComparison.Ordinal) || !f.Text.Contains(": GraphPicture<", StringComparison.Ordinal))
                .Select(match => $"{f.Path}:{LineOf(f.Text, match.Index)}"))];
        Assert.True(found.Count == 0, $"{found.Count} graphs are drawn apart from GraphPicture, so they pan, zoom, route and key their own way: "
            + $"draw each on a GraphPicture:\n{string.Join("\n", found)}");
    }

    /// <summary>A commit's words are one piece, ShownCommit, so every list of commits shows its hash, subject, author and date
    /// one way: a row setting a text to a commit's subject or short hash itself fails here, naming its line.</summary>
    [Fact]
    public void Every_list_of_commits_shows_its_words_through_ShownCommit()
    {
        Regex byHand = new(@"\bText\s*=\s*[\w.?]*\.(?:Subject|Short)\s*[;,}]");
        List<string> found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/ShownCommit.cs", StringComparison.Ordinal))
            .SelectMany(f => byHand.Matches(f.Text).Select(match => $"{f.Path}:{LineOf(f.Text, match.Index)}"))];
        Assert.True(found.Count == 0, $"{found.Count} rows show a commit's words by hand, so their hashes, subjects and merges read apart from every other list's: "
            + $"show each through ShownCommit:\n{string.Join("\n", found)}");
    }

    /// <summary>A record's details read as tables of its fields (DetailsTables), never its JSON written into a console:
    /// a JSON text appended to an OutputView fails here, naming its line.</summary>
    [Fact]
    public void Every_records_details_are_tables_never_its_JSON_in_a_console()
    {
        Regex dumped = new(@"\.Append\(\s*JsonSerializer\.Serialize\(");
        List<string> found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal))
            .SelectMany(f => dumped.Matches(f.Text).Select(match => $"{f.Path}:{LineOf(f.Text, match.Index)}"))];
        Assert.True(found.Count == 0, $"{found.Count} details are a record's JSON written into a console, read field by field by nobody: "
            + $"show each as DetailsTables' sections:\n{string.Join("\n", found)}");
    }

    /// <summary>A form's rows of a label and the field it names are FormRows, so a screen reader hears each field by its
    /// label and every form's labels stand, wrap and align one way: a grid of an Auto column and a star column given words
    /// for its first column (a TextBlock added to it, or a helper handed the grid and the words), or a label of a width of
    /// its own docked at its field's left, fails here, naming its line; DialogButtonsTests.Check fails a label a dialog
    /// shows beside or over a field that does not name it.</summary>
    [Fact]
    public void Every_forms_rows_of_a_label_and_its_field_are_FormRows()
    {
        Regex labelGrid = new(@"\bGrid\s+(\w+)\s*=\s*new(?:\s+Grid)?\s*(?:\(\))?\s*\{[^;]*?\bColumnDefinitions\s*=\s*new\s+ColumnDefinitions\(\s*""Auto,\s*\*""\s*\)");
        List<string> found = [];
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/FormRows.cs", StringComparison.Ordinal)))
        {
            foreach (Match match in labelGrid.Matches(text))
            {
                string grid = Regex.Escape(match.Groups[1].Value);
                if (Regex.IsMatch(text, $@"\b{grid}\.Children\.Add\(\s*new\s+TextBlock\b") || Regex.IsMatch(text, $@"\b\w+\(\s*{grid}\s*,[^;\n]*""[^""\n]+"""))
                {
                    found.Add($"{path}:{LineOf(text, match.Index)}");
                }
            }
        }
        // A label of a width of its own docked beside its field (a refactoring's rows were), or one stacked over it.
        Regex docked = new(@"\bTextBlock\s+(\w+)\s*=\s*new(?:\s+TextBlock)?\s*(?:\(\))?\s*\{[^;]*?\bText\s*=\s*\w+[^;]*?\bWidth\s*=\s*\w+");
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/FormRows.cs", StringComparison.Ordinal)))
        {
            foreach (Match match in docked.Matches(text))
            {
                if (Regex.IsMatch(text, $@"DockPanel\.SetDock\(\s*{Regex.Escape(match.Groups[1].Value)}\s*,\s*Dock\.Left\s*\)"))
                {
                    found.Add($"{path}:{LineOf(text, match.Index)}: a label of a width of its own docked beside its field");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} forms lay out their labels beside their fields by hand, so a screen reader hears none of those fields by its label "
            + $"and their labels drift from every other form's: make each row with FormRows.Of, its form marked by FormRows.Scope:\n{string.Join("\n", found)}");
    }

    /// <summary>A label row of words to read, not a field (a question's servers, a migration's database), is FormRows.Read,
    /// and a question's rows of them FormRows.Asked, so each wraps whole with its label at its first line, one spacing apart,
    /// heard as the label then the words: FormRows.Of handed words (a TextBlock, SelectableWords, WrappingWords or a
    /// paragraph made there), or FormRows.Read in a method that asks a question (one naming ConfirmDialog, ChoiceDialog or
    /// the window's ConfirmAsync), fails here, naming its line (#3245).</summary>
    [Fact]
    public void Every_questions_rows_of_words_are_FormRows_Asked()
    {
        string[] words = ["TextBlock", "SelectableWords", "WrappingWords", "SelectableTextBlock"];
        string[] questions = ["ConfirmDialog", "ChoiceDialog", "ConfirmAsync"];
        List<string> found = [];
        int rows = 0;
        foreach ((string path, Microsoft.CodeAnalysis.SyntaxNode root) in UiSyntax(TestContext.Current.CancellationToken).Where(f => !f.Path.EndsWith("/FormRows.cs", StringComparison.Ordinal)))
        {
            foreach (Syntax.InvocationExpressionSyntax call in root.DescendantNodes().OfType<Syntax.InvocationExpressionSyntax>())
            {
                if (call.Expression is not Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax { Identifier.ValueText: "FormRows" }, Name.Identifier.ValueText: var made })
                {
                    continue;
                }
                rows += made is "Read" or "Asked" ? 1 : 0;
                Microsoft.CodeAnalysis.SyntaxNode? field = call.ArgumentList.Arguments.ElementAtOrDefault(1)?.Expression;
                bool ofWords = made == "Of" && (field is Syntax.ObjectCreationExpressionSyntax { Type: var type } && words.Contains(type.ToString())
                    || field is Syntax.InvocationExpressionSyntax { Expression: Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax { Identifier.ValueText: "DialogFooter" }, Name.Identifier.ValueText: "Paragraph" } });
                Microsoft.CodeAnalysis.SyntaxNode? method = call.Ancestors().FirstOrDefault(a => a is Syntax.BaseMethodDeclarationSyntax or Syntax.LocalFunctionStatementSyntax or Syntax.PropertyDeclarationSyntax);
                bool inQuestion = made == "Read" && method is not null && method.DescendantNodes().OfType<Syntax.IdentifierNameSyntax>()
                    .Any(n => questions.Contains(n.Identifier.ValueText));
                if (ofWords || inQuestion)
                {
                    found.Add($"{path}:{call.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {call.ToString().Split('\n')[0]}");
                }
            }
        }
        Assert.True(rows >= 2, $"Only {rows} rows of words to read were found: the search no longer reads them");
        Assert.True(found.Count == 0, $"{found.Count} label rows of words to read are made otherwise than FormRows.Read, or a question's otherwise than FormRows.Asked, "
            + $"so their words cut at the dialog's edge or their labels stand and space apart as no other question's do:\n{string.Join("\n", found)}");
    }

    /// <summary>Every question, however its constructor is written (a target-typed new() too, #3272), says whether what it
    /// agrees to lasts past Undo (ConfirmDialog.Lasting, ConfirmAsync's lasting by name), so Enter never does what Undo can't
    /// take back: one saying nothing fails here, naming its line, as does one of the actions that lasts (a remote's branch or
    /// tag deleted or replaced, a force push, a hard reset, a remote removed, a merge or rebase aborted, a container pruned or
    /// replaced, a container, volume or connection removed, a file replaced past Undo, Godot's unsaved scene written over) not saying so (#3234).</summary>
    [Fact]
    public void Every_question_says_whether_what_it_agrees_to_lasts_past_Undo()
    {
        string[] lastingWords = ["VcsWords.DeleteRemoteBranchTitle", "VcsWords.DeleteRemoteTagTitle", "VcsWords.ReplaceRemoteTagTitle", "VcsWords.ForcePushTitle",
            "VcsWords.ResetToHereTitle", "VcsWords.RemoveRemoteTitle", "VcsWords.AbortAnswer", "ContainerWords.PruneTitle",
            "ContainerWords.RemoveTitle", "ContainerWords.NotMadeTitle", "DatabaseWords.RemoveConnectionTitle", "WindowWords.ReplacingForGoodAsked", "GodotWording.WriteOverAsked",
            "UnityWording.WriteOverAsked"];
        List<string> found = [];
        HashSet<string> seen = [];
        int questions = 0;
        foreach ((string path, Microsoft.CodeAnalysis.SyntaxNode root) in UiSyntax(TestContext.Current.CancellationToken))
        {
            foreach (Microsoft.CodeAnalysis.SyntaxNode node in root.DescendantNodes())
            {
                string? said = LastingSaid(node);
                if (said == "-")
                {
                    continue;
                }
                questions++;
                string at = $"{path}:{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}";
                if (said is null)
                {
                    found.Add($"{at}: says nothing of whether Undo takes back what it agrees to");
                }
                else if (lastingWords.FirstOrDefault(w => node.ToString().Contains(w, StringComparison.Ordinal)) is { } lasts)
                {
                    seen.Add(lasts);
                    if (said != "true")
                    {
                        found.Add($"{at}: {lasts} asks before what lasts past Undo, saying {said}");
                    }
                }
            }
        }
        Assert.True(questions > 40, $"Only {questions} questions were found: the search no longer reads them");
        Assert.True(seen.SetEquals(lastingWords), $"Questions before what lasts were not found: {string.Join(", ", lastingWords.Except(seen))}");
        Microsoft.CodeAnalysis.SyntaxNode targetTyped = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText("""
            class Asks
            {
                ConfirmDialog Force() => new(VcsWords.ForcePushTitle, VcsWords.ForcePushAsks, VcsWords.ForcePush) { Lasting = false };
                void Reset() { asked = new(VcsWords.ResetToHereTitle, VcsWords.ResetAsks, VcsWords.Reset) { Lasting = false, EnterAgrees = false }; }
            }
            """, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken);
        string?[] read = [.. targetTyped.DescendantNodes().OfType<Syntax.ImplicitObjectCreationExpressionSyntax>().Select(LastingSaid)];
        Assert.True(read is ["false", "false"], $"Target-typed questions, returned and assigned, were read as [{string.Join(", ", read)}], where the rule reads each one's Lasting as written");
        // ConfirmDialog alone declares Lasting, so a target-typed new() setting it is a question whatever it is assigned to.
        string[] declaring = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/ConfirmDialog.cs", StringComparison.Ordinal)
            && Regex.IsMatch(f.Text, @"\bbool\s+Lasting\s*\{")).Select(f => f.Path)];
        Assert.True(declaring.Length == 0, $"A Lasting property other than ConfirmDialog's is declared, so the rule could take its target-typed new() for a question: {string.Join(", ", declaring)}");
        Assert.True(found.Count == 0, $"{found.Count} questions would let Enter do what Undo cannot take back, or say nothing of it:\n{string.Join("\n", found)}");

        // A question's lasting as written, null where it says none, "-" for no question (a target-typed one by the Lasting it sets).
        static string? LastingSaid(Microsoft.CodeAnalysis.SyntaxNode node) => node switch
        {
            Syntax.InvocationExpressionSyntax { Expression: Syntax.IdentifierNameSyntax { Identifier.ValueText: "ConfirmAsync" }, ArgumentList.Arguments.Count: >= 4 } call =>
                call.ArgumentList.Arguments.FirstOrDefault(a => a.NameColon?.Name.Identifier.ValueText == "lasting")?.Expression.ToString(),
            Syntax.BaseObjectCreationExpressionSyntax created when (created is Syntax.ObjectCreationExpressionSyntax { Type: var type } ? type.ToString() == "ConfirmDialog"
                : created.Parent is Syntax.EqualsValueClauseSyntax { Parent.Parent: Syntax.VariableDeclarationSyntax { Type: var declared } } && declared.ToString() == "ConfirmDialog"
                    || SetsLasting(created) is not null) =>
                SetsLasting(created)?.Right.ToString(),
            _ => "-",
        };

        static Syntax.AssignmentExpressionSyntax? SetsLasting(Syntax.BaseObjectCreationExpressionSyntax created) =>
            created.Initializer?.Expressions.OfType<Syntax.AssignmentExpressionSyntax>().FirstOrDefault(a => a.Left.ToString() == "Lasting");
    }

    /// <summary>A form's label is its words alone, with no colon after them, as every Settings row's and run configuration's
    /// is: a label ending in a colon handed to a form's row (FormRows.Of, a dialog's Row) fails here, naming its line, as
    /// DialogButtonsTests.Check fails one a dialog shows.</summary>
    [Fact]
    public void No_forms_label_ends_in_a_colon()
    {
        Regex colon = new(@"\b(?:FormRows\.Of|Row)\(\s*(?:[^""(),;\n]*\?\s*)?""[^""\n]*:""");
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal))
            .SelectMany(f => colon.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}: {m.Value}"))];
        Assert.True(found.Length == 0, $"{found.Length} form labels end in a colon, where every form's labels are their words alone:\n{string.Join("\n", found)}");
        Assert.Matches(colon, "                Row(\"Name:\", NameBox),");
        Assert.Matches(colon, "        Options = Row(toFile ? \"Target file name:\" : \"Target namespace:\", TargetBox);");
        Assert.DoesNotMatch(colon, "                Row(\"Name\", NameBox),");
    }

    /// <summary>The lists a table's titles stand over that keep a list box of their own, each with why the grid
    /// (CellGrid.Under) does not take them, by their source and the list's name.</summary>
    private static readonly Dictionary<(string File, string List), string> ListsKeptUnderTitles = new()
    {
        [("/ToolWindows/DebugView.Calls.cs", "calls")] = "its titles plot a column as they are pressed, and its first and last rows stand for the calls read before and after, read as they are chosen",
        [("/Debugging/AttachToProcessDialog.cs", "rows")] = "its processes stand under headings, those attached to before and each container's",
        [("/Vcs/ConflictsDialog.cs", "list")] = "its files are chosen apart, any of them, where the grid chooses a run of rows",
        [("/Settings/SettingsDialog.Keymap.cs", "keymapList")] = "its rows hold each shortcut in a box of its own, wrapping onto more lines, and a button, where the grid's cells are one line of words",
        [("/Profiling/MemoryView.cs", "snapshotList")] = "the kept snapshots stand under no titles",
    };

    /// <summary>A table of rows and columns is the grid (CellGrid, a tool window's under its titles through CellGrid.Under), so
    /// every table scrolls, chooses, copies and is read by a screen reader one way: a list box made where column titles
    /// are made fails here, naming its line, unless ListsKeptUnderTitles says why it keeps its own; a tree stays a TreeList.</summary>
    [Fact]
    public void Every_table_of_rows_under_column_titles_is_the_grid()
    {
        Regex titled = new(@"\bColumnTitles\.(?:Of|OfNumbers)\(");
        Regex made = new(@"(\w+)\s*=\s*new\s+ListBox\b|\bListBox\s+(\w+)\s*=\s*new\s*\(|(\w+)\s*=\s*List\(\s*\(\)");
        List<string> found = [];
        HashSet<(string File, string List)> met = [];
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && titled.IsMatch(f.Text)))
        {
            foreach (Match list in made.Matches(text))
            {
                string name = list.Groups.Values.Skip(1).First(g => g.Success).Value;
                (string File, string List)? kept = ListsKeptUnderTitles.Keys.FirstOrDefault(k => path.EndsWith(k.File, StringComparison.Ordinal) && k.List == name);
                if (kept is { File: not null } known)
                {
                    met.Add(known);
                }
                else
                {
                    found.Add($"{path}:{LineOf(text, list.Index)}: {name}");
                }
            }
        }
        Assert.True(found.Count == 0, $"{found.Count} tables lay their rows in a list box of their own under their column titles, so each scrolls, chooses, copies and "
            + $"is read its own way: show each in CellGrid.Under(titles), or say in ListsKeptUnderTitles why it keeps its own:\n{string.Join("\n", found)}");
        string[] stale = [.. ListsKeptUnderTitles.Keys.Where(k => !met.Contains(k)).Select(k => $"{k.File}: {k.List}")];
        Assert.True(stale.Length == 0, $"ListsKeptUnderTitles names lists no source makes under column titles any more: take them out:\n{string.Join("\n", stale)}");
    }

    /// <summary>A tree with columns is MeasuredTree, so every such tree sorts by any column, copies its rows, opens or closes
    /// every row and lays its numbers one way: a tree made where column titles are made fails here, naming its line.</summary>
    [Fact]
    public void Every_tree_with_columns_is_the_measured_tree()
    {
        Regex titled = new(@"\bColumnTitles\.(?:Of|OfNumbers)\(");
        Regex made = new(@"(\w+)\s*=\s*(?:new\s+TreeList\b|List<TreeList>\()");
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/MeasuredTree.cs", StringComparison.Ordinal) && titled.IsMatch(f.Text))
            .SelectMany(f => made.Matches(f.Text).Select(tree => $"{f.Path}:{LineOf(f.Text, tree.Index)}: {tree.Groups[1].Value}"))];
        Assert.True(found.Length == 0, $"{found.Length} trees lay their rows in columns of their own, so each sorts, copies and opens its own way, or not at all: "
            + $"make each a MeasuredTree of its columns:\n{string.Join("\n", found)}");
        string[] moved = ["/ToolWindows/CoverageView.cs", "/ToolWindows/CodeMetricsView.cs", "/Profiling/FramesView.cs", "/Profiling/GameFramesView.cs", "/Profiling/AsyncView.cs",
            "/Profiling/MemoryView.cs", "/Profiling/ProfilerView.cs"];
        Assert.All(moved, view => Assert.Contains(UiFiles(), f => f.Path.EndsWith(view, StringComparison.Ordinal) && f.Text.Contains("new MeasuredTree<", StringComparison.Ordinal)));
        Assert.Matches(made, "        paths = new TreeList { ItemsSource = rows };");
    }

    /// <summary>A table's rows edited in place are ColumnTitles' ruled rows, so every such table's rows are one height over
    /// one rule, in the titles' columns: a rule under a row bound by hand to the separator's colour fails here, naming its line.</summary>
    [Fact]
    public void Every_editable_tables_rows_are_ColumnTitles_ruled_rows()
    {
        Regex ruled = new(@"\.Bind\(\s*(?:Border\.)?BorderBrushProperty\s*,\s*\w+\.GetResourceObservable\(\s*TokenKeys\.Separator\s*\)\s*\)");
        string[] found = [.. UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.EndsWith("/ColumnTitles.cs", StringComparison.Ordinal))
            .SelectMany(f => ruled.Matches(f.Text).Select(m => $"{f.Path}:{LineOf(f.Text, m.Index)}"))];
        Assert.True(found.Length == 0, $"{found.Length} table rows are ruled by hand, so their heights, columns and rules drift from every other table's: make each "
            + $"with its titles' ColumnTitles.Ruled (an EditableTable's Ruled):\n{string.Join("\n", found)}");
    }

    /// <summary>A native menu's item takes its words through MainWindow.NativeWords, which doubles their underscores, since
    /// the platform's menu (macOS's bar, a Linux desktop's global menu) takes a lone one for an access key's mark: a
    /// NativeMenuItem made or given words otherwise (a literal with no underscore aside) fails here, naming its line.</summary>
    [Fact]
    public void Every_native_menu_items_words_come_through_NativeWords()
    {
        Regex made = new(@"\bnew\s+NativeMenuItem\s*\(|\bNativeMenuItem\s+\w+\s*=\s*new\s*\(|\bNativeMenuItem\s+\w+\(.*\)\s*=>\s*new\s*\(");
        Regex given = new(@"\b(\w+)\.Header\s*=\s*");
        List<string> found = [];
        int items = 0;
        foreach ((string path, string text) in UiFiles().Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && f.Text.Contains("NativeMenuItem", StringComparison.Ordinal)))
        {
            foreach (Match match in made.Matches(text))
            {
                items++;
                if (!Words(text, match.Index + match.Length))
                {
                    found.Add($"{path}:{LineOf(text, match.Index)}");
                }
            }
            foreach (Match match in given.Matches(text).Where(m => Native(text, m.Groups[1].Value, m.Index)))
            {
                items++;
                if (!Words(text, match.Index + match.Length))
                {
                    found.Add($"{path}:{LineOf(text, match.Index)}");
                }
            }
        }
        Assert.True(items >= 8, $"Only {items} native menu items were found: the search no longer reads them");
        Assert.True(found.Count == 0, $"{found.Count} native menu items are given words a name's underscore could lose itself in, the platform's menu taking it "
            + $"for an access key's mark: give each through MainWindow.NativeWords:\n{string.Join("\n", found)}");

        // Whether a variable is a NativeMenuItem where its words are given: its nearest declaration before says so.
        static bool Native(string text, string variable, int at) =>
            Regex.Matches(text[..at], $@"\b([\w.]+)\s+{Regex.Escape(variable)}\s*(?:=|\bin\b)").LastOrDefault() is { } declared && declared.Groups[1].Value == "NativeMenuItem";

        // Words given through NativeWords, or a literal with no underscore.
        static bool Words(string text, int at) => text.AsSpan(at).StartsWith("NativeWords(", StringComparison.Ordinal)
            || Regex.Match(text[at..], @"^""([^""\\]*)""") is { Success: true } literal && !literal.Groups[1].Value.Contains('_', StringComparison.Ordinal);
    }

    /// <summary>A kind's badge is one letter on one colour wherever it shows, Go to Symbol's and completion's alike: each
    /// is drawn from KindBadges, the one map from a kind to its badge, never a letter and colour written beside each other
    /// elsewhere, which would let one kind read two ways.</summary>
    [Fact]
    public void Every_kinds_badge_is_drawn_from_the_one_map()
    {
        Regex pair = new(@"\(\s*""[^""]{1,2}"",\s*TokenKeys\.[A-Za-z_]+\s*\)", RegexOptions.NonBacktracking);
        string[] written = [.. UiFiles().Where(f => f.Path != "src/Passenger.App/KindBadges.cs")
            .SelectMany(f => pair.Matches(f.Text).Select(m => $"{f.Path}: {m.Value}"))];
        Assert.True(written.Length == 0, $"A badge's letter and colour written outside KindBadges, so its kind may read otherwise there than elsewhere:\n{string.Join("\n", written)}");
    }
}

/// <summary>Cached UI source files, parsed Roslyn syntax trees and theme metadata shared by the UI rule tests.</summary>
internal static class UiRuleSources
{
    private static readonly Lazy<IReadOnlyList<(string Path, string Text)>> AllUiFiles = new(LoadUiFiles, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<IReadOnlyList<(string Path, string Text)>> NonThemeUiFiles = new(
        () => [.. AllUiFiles.Value.Where(f => !f.Path.Contains("/Theme/", StringComparison.Ordinal))], LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<string> JoinedUiSource = new(
        () => string.Join("\n", NonThemeUiFiles.Value.Select(f => f.Text)), LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<IReadOnlyList<(string Path, string Text, Syntax.CompilationUnitSyntax? Root)>> AllUiParsed = new(
        () => [.. AllUiFiles.Value.AsParallel().AsOrdered().Select(f => (f.Path, f.Text, f.Path.EndsWith(".cs", StringComparison.Ordinal)
            ? (Syntax.CompilationUnitSyntax)Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(f.Text, path: f.Path).GetRoot()
            : null))],
        LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<IReadOnlyList<(string Path, string Text, Syntax.CompilationUnitSyntax? Root)>> NonThemeUiParsed = new(
        () => [.. AllUiParsed.Value.Where(f => !f.Path.Contains("/Theme/", StringComparison.Ordinal))], LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<IReadOnlyList<(string Path, Syntax.CompilationUnitSyntax Root)>> AllUiCSharp = new(
        () => [.. AllUiParsed.Value.Where(f => f.Root is not null).Select(f => (f.Path, f.Root!))], LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<IReadOnlyList<(string Path, Syntax.CompilationUnitSyntax Root)>> NonThemeUiCSharp = new(
        () => [.. NonThemeUiParsed.Value.Where(f => f.Root is not null).Select(f => (f.Path, f.Root!))], LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<IReadOnlyList<(string Path, Microsoft.CodeAnalysis.SyntaxNode Root)>> NonThemeUiSyntax = new(
        () => [.. NonThemeUiCSharp.Value.Select(f => (f.Path, (Microsoft.CodeAnalysis.SyntaxNode)f.Root))], LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<Dictionary<string, HashSet<string>>> StyledOnCache = new(BuildClassesStyledOn, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<Dictionary<string, Type[]>> StyledTypesCache = new(BuildStyledTypes, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<XDocument> TokensCache = new(
        () => XDocument.Load(Path.Combine(Passenger.Tests.Debugging.Helpers.Debuggees.Root, "src", "Passenger.App", "Theme", "Tokens.axaml")),
        LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<ReadOn[]> ReadOnCache = new(DeclaredReadOn, LazyThreadSafetyMode.ExecutionAndPublication);

    internal static string UiSource() => JoinedUiSource.Value;

    /// <summary>The C# and XAML of the projects that draw the window, less the theme files unless <paramref name="theme"/>.</summary>
    internal static IReadOnlyList<(string Path, string Text)> UiFiles(bool theme = false) => theme ? AllUiFiles.Value : NonThemeUiFiles.Value;

    /// <summary>The C# and XAML of the projects that draw the window, each C# file parsed once with its relative path.</summary>
    internal static IReadOnlyList<(string Path, string Text, Syntax.CompilationUnitSyntax? Root)> UiParsed(bool theme = false) => theme ? AllUiParsed.Value : NonThemeUiParsed.Value;

    /// <summary>The parsed C# compilation units of the projects that draw the window, cached once per test process.</summary>
    internal static IReadOnlyList<(string Path, Syntax.CompilationUnitSyntax Root)> UiCSharp(bool theme = false) => theme ? AllUiCSharp.Value : NonThemeUiCSharp.Value;

    /// <summary>The C# files of the projects that draw the window, each parsed once and cached.</summary>
    internal static IReadOnlyList<(string Path, Microsoft.CodeAnalysis.SyntaxNode Root)> UiSyntax(CancellationToken _ = default) => NonThemeUiSyntax.Value;

    /// <summary>The types each style class is styled on by Shell.axaml's and ControlThemes.axaml's selectors.</summary>
    internal static Dictionary<string, HashSet<string>> ClassesStyledOn() => StyledOnCache.Value;

    /// <summary>Every styled element type of Avalonia's and Passenger's assemblies, cached once per test process.</summary>
    internal static Dictionary<string, Type[]> StyledTypes() => StyledTypesCache.Value;

    /// <summary>Tokens.axaml as written, its colours' declarations being attributes the compiler passes over.</summary>
    internal static XDocument TokensSource() => TokensCache.Value;

    /// <summary>What each colour is read on, as Tokens.axaml declares it on its Dark dictionary's colours.</summary>
    internal static ReadOn[] ReadOnPairs => ReadOnCache.Value;

    private static IReadOnlyList<(string Path, string Text)> LoadUiFiles()
    {
        string root = Passenger.Tests.Debugging.Helpers.Debuggees.Root;
        List<(string Path, string Text)> loaded = [];
        foreach (string project in (string[])["Passenger.App", "Passenger.Editor", "Passenger.Terminal", "Passenger.Profiler"])
        {
            string folder = Path.Combine(root, "src", project);
            foreach (string file in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if ((file.EndsWith(".cs", StringComparison.Ordinal) || file.EndsWith(".axaml", StringComparison.Ordinal))
                    && !relative.Contains("/obj/", StringComparison.Ordinal) && !relative.Contains("/bin/", StringComparison.Ordinal))
                {
                    loaded.Add((relative, File.ReadAllText(file)));
                }
            }
        }
        return loaded;
    }

    private static Dictionary<string, Type[]> BuildStyledTypes()
    {
        foreach (Assembly root in (Assembly[])[typeof(UiRuleSources).Assembly, typeof(MainWindow).Assembly])
        {
            foreach (AssemblyName reference in root.GetReferencedAssemblies())
            {
                if (reference.Name is { } name && (name.StartsWith("Avalonia", StringComparison.Ordinal) || name.StartsWith("Passenger", StringComparison.Ordinal)))
                {
                    Assembly.Load(reference);
                }
            }
        }
        IEnumerable<Type> Of(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException partly)
            {
                return partly.Types.OfType<Type>();
            }
        }
        return AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => a.GetName().Name is { } name && (name.StartsWith("Avalonia", StringComparison.Ordinal) || name.StartsWith("Passenger", StringComparison.Ordinal)))
            .SelectMany(Of).Where(t => typeof(StyledElement).IsAssignableFrom(t))
            .GroupBy(t => t.Name.Split('`')[0], StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
    }

    /// <summary>The types each style class is styled on by Shell.axaml's and ControlThemes.axaml's selectors, by name (":is "
    /// before a type whose kinds all take it, "*" for a class any control takes); a control theme's <c>^</c> is its target
    /// type.</summary>
    private static Dictionary<string, HashSet<string>> BuildClassesStyledOn()
    {
        Dictionary<string, HashSet<string>> on = new(StringComparer.Ordinal);
        foreach (string theme in (string[])["Shell.axaml", "ControlThemes.axaml"])
        {
            string target = "*";
            string text = File.ReadAllText(Path.Combine(Passenger.Tests.Debugging.Helpers.Debuggees.Root, "src", "Passenger.App", "Theme", theme));
            foreach (Match tag in Regex.Matches(text, @"<ControlTheme\b[^>]*\bTargetType=""(?:\w+:)?(\w+)""|<Style\s[^>]*Selector=""([^""]*)"""))
            {
                if (tag.Groups[1].Success)
                {
                    target = tag.Groups[1].Value;
                    continue;
                }
                string selector = Regex.Replace(tag.Groups[2].Value, @"\[[^\]]*\]|:not\([^)]*\)", string.Empty).Replace("^", target, StringComparison.Ordinal);
                foreach (string part in Regex.Split(selector, @"\s*,\s*|\s*/template/\s*|\s*>\s*|\s+"))
                {
                    Match compound = Regex.Match(part, @"^(?::is\((?:\w+\|)?(\w+)\)|(?:\w+\|)?(\w+))?(.*)$");
                    string type = compound.Groups[1].Success ? $":is {compound.Groups[1].Value}" : compound.Groups[2].Success ? compound.Groups[2].Value : "*";
                    foreach (Match style in Regex.Matches(compound.Groups[3].Value, @"\.([A-Za-z_][\w-]*)"))
                    {
                        if (!on.TryGetValue(style.Groups[1].Value, out HashSet<string>? types))
                        {
                            on[style.Groups[1].Value] = types = new HashSet<string>(StringComparer.Ordinal);
                        }
                        types.Add(type);
                    }
                }
            }
        }
        return on;
    }

    /// <summary>The rest of the member a place in a C# file stands in, to its closing brace at a member's indent.</summary>
    internal static string MemberAfter(string text, int at)
    {
        int end = text.IndexOf("\n    }\n", at, StringComparison.Ordinal);
        return end < 0 ? text[at..] : text[at..end];
    }

    /// <summary>The text between the bracket at <paramref name="open"/> and the one closing it.</summary>
    internal static string Bracketed(string text, int open)
    {
        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            depth += text[i] switch { '(' => 1, ')' => -1, _ => 0 };
            if (depth == 0)
            {
                return text[(open + 1)..i];
            }
        }
        return text[(open + 1)..];
    }

    /// <summary>The expression starting at <paramref name="start"/>, up to the comma, semicolon or bracket that ends it.</summary>
    internal static string Expression(string text, int start)
    {
        int depth = 0;
        for (int i = start; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '(' or '[' or '{':
                    depth++;
                    break;
                case ')' or ']' or '}' when depth == 0:
                    return text[start..i];
                case ')' or ']' or '}':
                    depth--;
                    break;
                case ',' or ';' when depth == 0:
                    return text[start..i];
            }
        }
        return text[start..];
    }

    /// <summary>A number that is content's own drawing, not the window's spacing, so no step of the scale stands for it.</summary>
    internal static bool ContentsSpacing(string path, string what) => path switch
    {
        // The code editor's own rows and gutter, drawn to the code's metrics.
        _ when path.StartsWith("src/Passenger.Editor/", StringComparison.Ordinal) => true,
        // The terminal's cells, round which it draws to the program's grid.
        _ when path.StartsWith("src/Passenger.Terminal/", StringComparison.Ordinal) => true,
        // The longest pause between a trace's events, a time, not a space.
        _ when path.EndsWith("Profiler/Snapshot.cs", StringComparison.Ordinal) && what.Contains("LongestGap", StringComparison.Ordinal) => true,
        // A flame graph's bars and a frame chart's columns, drawn to the trace's own scale.
        _ when path.EndsWith("Profiling/FlameGraph.cs", StringComparison.Ordinal) || path.EndsWith("Profiling/FrameChart.cs", StringComparison.Ordinal) => true,
        // The Aspire graph's nodes and edges, laid out as a drawing of the resources.
        _ when path.EndsWith("Aspire/AspireGraph.cs", StringComparison.Ordinal) => true,
        // The room a popup's shadow is drawn in round its frame, as far as the shadow's blur reaches.
        _ when path.EndsWith("App/PopupHost.cs", StringComparison.Ordinal) && what.EndsWith("(32, 24, 32, 40)", StringComparison.Ordinal) => true,
        _ => false,
    };

    /// <summary>The types a file declares each name of (a local, a field, a property, a parameter, a pattern's), by the
    /// type's own name.</summary>
    internal static Dictionary<string, HashSet<string>> DeclaredTypes(Microsoft.CodeAnalysis.SyntaxNode root)
    {
        Dictionary<string, HashSet<string>> declared = new(StringComparer.Ordinal);
        void Add(string name, Syntax.TypeSyntax? type)
        {
            if (TypeName(type) is { } named)
            {
                if (!declared.TryGetValue(name, out HashSet<string>? types))
                {
                    declared[name] = types = new HashSet<string>(StringComparer.Ordinal);
                }
                types.Add(named);
            }
        }
        foreach (Microsoft.CodeAnalysis.SyntaxNode node in root.DescendantNodes())
        {
            switch (node)
            {
                case Syntax.VariableDeclarationSyntax variables:
                    foreach (Syntax.VariableDeclaratorSyntax each in variables.Variables)
                    {
                        Add(each.Identifier.ValueText, variables.Type);
                    }
                    break;
                case Syntax.ParameterSyntax parameter:
                    Add(parameter.Identifier.ValueText, parameter.Type);
                    break;
                case Syntax.PropertyDeclarationSyntax property:
                    Add(property.Identifier.ValueText, property.Type);
                    break;
                case Syntax.ForEachStatementSyntax each:
                    Add(each.Identifier.ValueText, each.Type);
                    break;
                case Syntax.DeclarationPatternSyntax { Designation: Syntax.SingleVariableDesignationSyntax single } pattern:
                    Add(single.Identifier.ValueText, pattern.Type);
                    break;
            }
        }
        return declared;
    }

    /// <summary>The code of each row a list reuses, by where it is made (round its Showing, a factory a list is given by name,
    /// a row's class a factory makes, a list's item made by hand), with the methods of the App that code calls to make its
    /// parts, its own type's by name and another's through its type; <paramref name="deep"/>, those they call in turn too,
    /// and the theme keys its items hand it (a property named …Key), but for what a button or an event runs (a lambda
    /// handed to a call or to <c>+=</c>); each said to be a strip's (an ItemsControl's, whose items no choice marks) or not.</summary>
    internal static Dictionary<Microsoft.CodeAnalysis.SyntaxNode, RowCode> RowsCode(
        IReadOnlyList<(string Path, Microsoft.CodeAnalysis.SyntaxNode Root)> files, bool deep)
    {
        Dictionary<(string Type, string Name), List<Microsoft.CodeAnalysis.SyntaxNode>> members = [];
        Dictionary<string, List<Microsoft.CodeAnalysis.SyntaxNode>> keys = [];
        foreach ((string _, Microsoft.CodeAnalysis.SyntaxNode root) in files)
        {
            foreach (Syntax.TypeDeclarationSyntax type in root.DescendantNodes().OfType<Syntax.TypeDeclarationSyntax>())
            {
                foreach (Syntax.MethodDeclarationSyntax method in type.Members.OfType<Syntax.MethodDeclarationSyntax>())
                {
                    (string, string) key = (type.Identifier.ValueText, method.Identifier.ValueText);
                    members[key] = [.. members.GetValueOrDefault(key) ?? [], method];
                }
                foreach (Syntax.PropertyDeclarationSyntax key in type.Members.OfType<Syntax.PropertyDeclarationSyntax>().Where(p => p.Identifier.ValueText.EndsWith("Key", StringComparison.Ordinal)))
                {
                    keys[key.Identifier.ValueText] = [.. keys.GetValueOrDefault(key.Identifier.ValueText) ?? [], key];
                }
            }
        }
        HashSet<Microsoft.CodeAnalysis.SyntaxNode> roots = [];
        HashSet<Microsoft.CodeAnalysis.SyntaxNode> strips = [];
        foreach ((string _, Microsoft.CodeAnalysis.SyntaxNode root) in files)
        {
            foreach (Syntax.InvocationExpressionSyntax call in root.DescendantNodes().OfType<Syntax.InvocationExpressionSyntax>())
            {
                if (call.Expression is Syntax.MemberAccessExpressionSyntax { Name: Syntax.GenericNameSyntax { Identifier.ValueText: "Showing" } })
                {
                    roots.Add(call.Ancestors().First(a => a is Syntax.BlockSyntax or Syntax.MemberDeclarationSyntax));
                }
                else if (call.Expression is Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax { Identifier.ValueText: "ReusedRows" }, Name.Identifier.ValueText: "Use" }
                    && call.ArgumentList.Arguments.ElementAtOrDefault(1)?.Expression is { } factory)
                {
                    Syntax.TypeDeclarationSyntax? at = call.Ancestors().OfType<Syntax.TypeDeclarationSyntax>().FirstOrDefault();
                    if (factory is Syntax.IdentifierNameSyntax named && at is not null)
                    {
                        List<Microsoft.CodeAnalysis.SyntaxNode> made = members.GetValueOrDefault((at.Identifier.ValueText, named.Identifier.ValueText)) ?? [];
                        roots.UnionWith(made);
                        if (call.ArgumentList.Arguments[0].Expression is Syntax.IdentifierNameSyntax list && at.DescendantNodes().OfType<Syntax.VariableDeclarationSyntax>()
                            .Any(v => TypeName(v.Type) == nameof(ItemsControl) && v.Variables.Any(d => d.Identifier.ValueText == list.Identifier.ValueText)))
                        {
                            strips.UnionWith(made);
                        }
                    }
                    else if (factory is Syntax.LambdaExpressionSyntax { Body: Syntax.ObjectCreationExpressionSyntax made } && TypeName(made.Type) is { } kind
                        && files.SelectMany(f => f.Root.DescendantNodes().OfType<Syntax.ClassDeclarationSyntax>()).FirstOrDefault(c => c.Identifier.ValueText == kind) is { } row)
                    {
                        roots.Add(row);
                    }
                }
            }
            roots.UnionWith(root.DescendantNodes().OfType<Syntax.ObjectCreationExpressionSyntax>().Where(made => TypeName(made.Type) == nameof(ListBoxItem))
                .Select(made => made.Ancestors().OfType<Syntax.MemberDeclarationSyntax>().First()));
        }
        Dictionary<Microsoft.CodeAnalysis.SyntaxNode, RowCode> rows = [];
        // A row made inside another (a factory's Showing) is that row.
        foreach (Microsoft.CodeAnalysis.SyntaxNode row in roots.Where(r => !r.Ancestors().Any(roots.Contains)))
        {
            HashSet<Microsoft.CodeAnalysis.SyntaxNode> code = [row];
            Queue<Microsoft.CodeAnalysis.SyntaxNode> calling = new([row]);
            while (calling.TryDequeue(out Microsoft.CodeAnalysis.SyntaxNode? part))
            {
                string? type = part.AncestorsAndSelf().OfType<Syntax.TypeDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText;
                foreach (Syntax.ExpressionSyntax used in part.DescendantNodes().OfType<Syntax.ExpressionSyntax>().Where(e => e is Syntax.InvocationExpressionSyntax
                    || (deep && e is Syntax.MemberAccessExpressionSyntax { Parent: not Syntax.InvocationExpressionSyntax } read && read.Name.Identifier.ValueText.EndsWith("Key", StringComparison.Ordinal))))
                {
                    if (deep && used.Ancestors().TakeWhile(a => a != part).Any(a => a is Syntax.AnonymousFunctionExpressionSyntax
                        { Parent: Syntax.ArgumentSyntax { Parent.Parent: Syntax.InvocationExpressionSyntax { Expression: not Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Showing" } } }
                            or Syntax.AssignmentExpressionSyntax { RawKind: (int)Microsoft.CodeAnalysis.CSharp.SyntaxKind.AddAssignmentExpression } }))
                    {
                        continue;
                    }
                    (string? owner, Syntax.SimpleNameSyntax? name) = used switch
                    {
                        Syntax.InvocationExpressionSyntax { Expression: Syntax.SimpleNameSyntax own } => (type, own),
                        Syntax.InvocationExpressionSyntax { Expression: Syntax.MemberAccessExpressionSyntax { Expression: Syntax.IdentifierNameSyntax other, Name: { } member } } => (other.Identifier.ValueText, member),
                        _ => (null, null),
                    };
                    IEnumerable<Microsoft.CodeAnalysis.SyntaxNode> reached = used is Syntax.MemberAccessExpressionSyntax given ? keys.GetValueOrDefault(given.Name.Identifier.ValueText) ?? []
                        : owner is not null && name is not null ? members.GetValueOrDefault((owner, name.Identifier.ValueText)) ?? [] : [];
                    foreach (Microsoft.CodeAnalysis.SyntaxNode called in reached)
                    {
                        if (code.Add(called) && deep)
                        {
                            calling.Enqueue(called);
                        }
                    }
                }
            }
            rows[row] = new RowCode(code, row.AncestorsAndSelf().Any(strips.Contains));
        }
        return rows;
    }

    /// <summary>A row's code, and whether it is a strip's, whose items no choice marks.</summary>
    internal sealed record RowCode(HashSet<Microsoft.CodeAnalysis.SyntaxNode> Code, bool Strip);

    /// <summary>A type's own name, its namespace, generic arguments and nullability left off; null for a var, a tuple or an array.</summary>
    internal static string? TypeName(Syntax.TypeSyntax? type) => type switch
    {
        Syntax.NullableTypeSyntax nullable => TypeName(nullable.ElementType),
        Syntax.QualifiedNameSyntax qualified => TypeName(qualified.Right),
        Syntax.AliasQualifiedNameSyntax alias => TypeName(alias.Name),
        Syntax.GenericNameSyntax generic => generic.Identifier.ValueText,
        Syntax.IdentifierNameSyntax { IsVar: false } name => name.Identifier.ValueText,
        _ => null,
    };

    /// <summary>The type an object creation makes: its own, or for <c>new()</c> the type of the variable or property it is
    /// given to.</summary>
    internal static string? MadeType(Syntax.BaseObjectCreationExpressionSyntax made) => made switch
    {
        Syntax.ObjectCreationExpressionSyntax explicitly => TypeName(explicitly.Type),
        { Parent: Syntax.EqualsValueClauseSyntax { Parent: Syntax.VariableDeclaratorSyntax { Parent: Syntax.VariableDeclarationSyntax variables } } } => TypeName(variables.Type),
        { Parent: Syntax.EqualsValueClauseSyntax { Parent: Syntax.PropertyDeclarationSyntax property } } => TypeName(property.Type),
        _ => null,
    };

    /// <summary>Whether an expression is a control's Classes, <paramref name="owner"/> the control (null for the class's
    /// own, <c>Classes</c> alone).</summary>
    internal static bool ClassesOwner(Syntax.ExpressionSyntax expression, out Syntax.ExpressionSyntax? owner)
    {
        owner = (expression as Syntax.MemberAccessExpressionSyntax)?.Expression;
        return expression is Syntax.IdentifierNameSyntax { Identifier.ValueText: "Classes" }
            or Syntax.MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Classes" };
    }

    /// <summary>The type of a control whose Classes are named: the class's own for <c>this</c>, a cast's, or the one type
    /// the file declares its name of.</summary>
    internal static string? OwnerType(Syntax.ExpressionSyntax? owner, Microsoft.CodeAnalysis.SyntaxNode at, Dictionary<string, HashSet<string>> declared)
    {
        while (owner is Syntax.ParenthesizedExpressionSyntax inner)
        {
            owner = inner.Expression;
        }
        return owner switch
        {
            null or Syntax.ThisExpressionSyntax => at.Ancestors().OfType<Syntax.ClassDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText,
            Syntax.CastExpressionSyntax cast => TypeName(cast.Type),
            Syntax.IdentifierNameSyntax name when declared.TryGetValue(name.Identifier.ValueText, out HashSet<string>? types) && types.Count == 1 => types.Single(),
            _ => null,
        };
    }

    /// <summary>An object initializer's own settings, from after its brace to its end, less the initializers inside it.</summary>
    internal static string Initializer(string text, int from)
    {
        System.Text.StringBuilder own = new();
        int depth = 1;
        for (int i = from; i < text.Length && depth > 0; i++)
        {
            depth += text[i] switch { '{' => 1, '}' => -1, _ => 0 };
            if (depth == 1 && text[i] != '}')
            {
                own.Append(text[i]);
            }
        }
        return own.ToString();
    }

    /// <summary>An object initializer's whole text from just after its opening brace, what its own initializers set
    /// inside it too (a class list's).</summary>
    internal static string Whole(string text, int from)
    {
        int depth = 1;
        int at = from;
        for (; at < text.Length && depth > 0; at++)
        {
            depth += text[at] switch { '{' => 1, '}' => -1, _ => 0 };
        }
        return text[from..Math.Max(from, at - 1)];
    }

    internal static int LineOf(string text, int at) => text.AsSpan(0, at).Count('\n') + 1;

    /// <summary>A colour that is the content's own, not the window's, so no look has a token for it.</summary>
    internal static bool ContentsColour(string path, string match) => (path, match) switch
    {
        // The colour being chosen in the colour picker, and the shades of it its square and slider show.
        (_, _) when path.EndsWith("Xaml/ColourPicker.cs", StringComparison.Ordinal) => true,
        // A colour written in the XAML being edited, which the editor shows beside it.
        (_, _) when path.EndsWith("Xaml/XamlService.cs", StringComparison.Ordinal) => true,
        // A named colour's swatch in XAML completion: the colour the name means.
        (_, "Color.FromArgb" or "new SolidColorBrush(Color.") when path.EndsWith("CSharp/CodeAssist.cs", StringComparison.Ordinal) => true,
        // A colour written in the CSS or HTML being edited, as its server reads it.
        (_, "Color.FromArgb") when path.EndsWith("Web/WebDocument.cs", StringComparison.Ordinal) => true,
        // A Godot Color's swatch beside its row in the debugger's values: the colour the program holds.
        (_, "Color.FromArgb") when path.EndsWith("Godot/GodotValues.cs", StringComparison.Ordinal) => true,
        // A colour a running Godot game's node holds, shown as its swatch in the Live Visual Tree's properties.
        (_, "Color.FromArgb" or "new SolidColorBrush(Color.") when path.EndsWith("Godot/GodotValueCells.cs", StringComparison.Ordinal) => true,
        // A colour a property holds (a form's component's), shown as its swatch in the Properties window.
        (_, "Color.FromUInt32" or "new SolidColorBrush(Color.") when path.EndsWith("LiveTree/ValueEditors.cs", StringComparison.Ordinal) => true,
        // The ground of a web page setting none of its own: a browser's white, in every look.
        (_, "Brushes.White") when path.EndsWith("Editors/HtmlPreview.cs", StringComparison.Ordinal) => true,
        // A colour the program in the terminal names: xterm's 24-bit colours, its 256-colour cube and grey ramp.
        (_, "new SolidColorBrush(Color.") when path.EndsWith("TerminalView.cs", StringComparison.Ordinal) => true,
        // A colour a highlighter's look names of its own: a program's 24-bit or 256-colour text in a console.
        (_, "Color.FromUInt32") when path.EndsWith("Editor/CodeEditor.Render.cs", StringComparison.Ordinal) => true,
        // A token's own colour, made see-through over the token it was chosen on.
        (_, "Color.FromArgb") when path.EndsWith("Editor/SeenThrough.cs", StringComparison.Ordinal) => true,
        _ => false,
    };

    /// <summary>The least step in lightness (CIELAB's L*) between two grounds side by side that tells them apart.</summary>
    internal const double MinimumStep = 2;

    internal static readonly XNamespace ReadNamespace = "urn:passenger:contrast";

    internal static readonly XNamespace XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>A colour, the ground it is read on and what that ground is laid over, the least contrast asked (or step of
    /// lightness), and whether it is a control's edge or a ground of its own set apart.</summary>
    internal sealed record ReadOn(string Fore, string Ground, string Under, double Least, bool Edge, bool Apart = false);

    /// <summary>The colours of one variant's dictionary in Tokens.axaml, each by its key.</summary>
    internal static IEnumerable<(string Key, XElement Colour)> SourceColours(XDocument tokens, string variant) =>
        from dictionary in tokens.Descendants()
        where dictionary.Name.LocalName == "ResourceDictionary" && (string?)dictionary.Attribute(XamlNamespace + "Key") == variant
        from colour in dictionary.Elements()
        where colour.Name.LocalName is "SolidColorBrush" or "LinearGradientBrush"
        select ((string)colour.Attribute(XamlNamespace + "Key")!, colour);

    internal static ReadOn[] DeclaredReadOn()
    {
        List<ReadOn> pairs = [];
        foreach ((string key, XElement colour) in SourceColours(TokensSource(), "Dark"))
        {
            foreach ((string kind, double least) in (ReadOnlySpan<(string, double)>)[("Text", 4.5), ("Mark", 3), ("Edge", 3), ("Apart", MinimumStep)])
            {
                foreach (string ground in ((string?)colour.Attribute(ReadNamespace + kind) ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] laid = ground.Split('/');
                    pairs.Add(new ReadOn(key, "Passenger." + laid[0], "Passenger." + (laid.Length > 1 ? laid[1] : "Panel"), least, kind == "Edge", kind == "Apart"));
                }
            }
        }
        // The icons' tint is a wash over each icon's own colour, a guide a line behind the code; one Tokens.axaml gives says there what it is read on.
        HashSet<string> declared = [.. SourceColours(TokensSource(), "Dark").Select(c => c.Key["Passenger.".Length..])];
        foreach (string optional in ThemeFiles.Optional.Where(o => o.Value == ThemeTokenKind.Colour && o.Key != IconLook.TintToken && !ThemeFiles.Guides.Contains(o.Key) && !declared.Contains(o.Key)).Select(o => o.Key))
        {
            Assert.True(optional.StartsWith("Syntax.Brace", StringComparison.Ordinal), $"{optional} is a colour a theme may give that no rule says what it is read on");
            pairs.AddRange(pairs.Where(p => p.Fore == TokenKeys.Syntax_Brace1).ToArray().Select(p => p with { Fore = "Passenger." + optional }));
        }
        return [.. pairs];
    }
}
