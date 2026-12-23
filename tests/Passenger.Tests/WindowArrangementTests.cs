using System.Text;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Editors;
using Passenger.App.Navigation;
using Passenger.App.Settings;

namespace Passenger.Tests;

/// <summary>The window's arrangement as a person meets it: each a setting whose default a theme may give and the person's
/// own choice wins over. The editor's tabs down a side, gone between by a click, a drag and the keys.</summary>
[AboutMacOS]
public sealed class WindowArrangementTests : IDisposable
{
    private readonly string folder = TestFolders.Create("arrangement-");

    public WindowArrangementTests()
    {
        foreach (string name in (string[])["One.cs", "Two.cs", "Three.cs"])
        {
            File.WriteAllText(Path.Combine(folder, name), $"class {Path.GetFileNameWithoutExtension(name)} {{ }}\n");
        }
    }

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Editor tabs down a side, titled tabs naming a place's windows, a hidden place a click away, and a
    /// theme's look and places taken whole while what the person moved stays, as one flow, each step the check one test
    /// made in an instance of its own.</summary>
    [AvaloniaFact]
    public void Editor_tabs_and_titled_tabs_stand_where_the_theme_or_the_person_puts_them()
    {
        Flow.StepApart<WindowArrangementTests>("editor tabs set down a side stand in a column there where a click a drag and the next tabs keys go between them", t => t.Editor_tabs_set_down_a_side_stand_in_a_column_there_where_a_click_a_drag_and_the_next_tabs_keys_go_between_them());
        Flow.StepApart<WindowArrangementTests>("a themes editor tabs place is the default the Settings row overrides and Theme default follows again", t => t.A_themes_editor_tabs_place_is_the_default_the_Settings_row_overrides_and_Theme_default_follows_again());
        Flow.StepApart<WindowArrangementTests>("Titled tabs name the windows docked in a place where a click opens one and a drag takes it to another side leaving the tab beside it open", t => t.Titled_tabs_name_the_windows_docked_in_a_place_where_a_click_opens_one_and_a_drag_takes_it_to_another_side_leaving_the_tab_beside_it_open());
        Flow.StepApart<WindowArrangementTests>("Under titled tabs no stripe stands and a window docked beside another or opened again is named by a tab or its header", t => t.Under_titled_tabs_no_stripe_stands_and_a_window_docked_beside_another_or_opened_again_is_named_by_a_tab_or_its_header());
        Flow.StepApart<WindowArrangementTests>("every window of a place hidden is a click away by its icon or by its tab along the edge which opens it over the editors", t => t.Every_window_of_a_place_hidden_is_a_click_away_by_its_icon_or_by_its_tab_along_the_edge_which_opens_it_over_the_editors());
        Flow.StepApart<WindowArrangementTests>("a theme choosing either look gets that look whole", t => t.A_theme_choosing_either_look_gets_that_look_whole());
        Flow.StepApart<WindowArrangementTests>("each carried themes default layout names every window and stands no edge for one of an open place", t => t.Each_carried_themes_default_layout_names_every_window_and_stands_no_edge_for_one_of_an_open_place());
        Flow.StepApart<WindowArrangementTests>("a theme chosen moves each window still where the theme before put it and keeps the one the person moved", t => t.A_theme_chosen_moves_each_window_still_where_the_theme_before_put_it_and_keeps_the_one_the_person_moved());
    }

    /// <summary>A tool window closed by its x, dragged among the editors or placed there by a theme comes back where it
    /// was through a restart, Find in Files keeps its matches in the Find window, and an agent's call docks a hidden
    /// window behind, as one flow, each step in an instance of its own.</summary>
    [AvaloniaFact]
    public void Tool_windows_closed_hidden_or_among_the_editors_come_back_where_they_were()
    {
        Flow.StepApart<WindowArrangementTests>("a tool window closed by its x leaves its stripe through a restart until its action opens it and keeping icons changes only the x", t => t.A_tool_window_closed_by_its_x_leaves_its_stripe_through_a_restart_until_its_action_opens_it_and_keeping_icons_changes_only_the_x());
        Flow.StepApart<WindowArrangementTests>("Unit Tests dragged onto the editors is a tab among the files through a restart and docks again by its menu and by a drag", t => t.Unit_Tests_dragged_onto_the_editors_is_a_tab_among_the_files_through_a_restart_and_docks_again_by_its_menu_and_by_a_drag());
        Flow.StepApart<WindowArrangementTests>("a themes layout places a tool window among the editors", t => t.A_themes_layout_places_a_tool_window_among_the_editors());
        Flow.StepApart<WindowArrangementTests>("Find in Files matches are kept in the Find window once one is gone to Open in Find Windows keys put them there and they follow their file renamed", t => t.Find_in_Files_matches_are_kept_in_the_Find_window_once_one_is_gone_to_Open_in_Find_Windows_keys_put_them_there_and_they_follow_their_file_renamed());
        Flow.StepApart<WindowArrangementTests>("an agents call for a window whose place is hidden docks it behind never over the editors with the persons keys", t => t.An_agents_call_for_a_window_whose_place_is_hidden_docks_it_behind_never_over_the_editors_with_the_persons_keys());
    }

    /// <summary>Cubicle arranges the window as an enterprise IDE does, an edge tab opening its window over the editors
    /// without the keys until a click keeps it, and a header's pin sending its place to the edge, as one flow, each
    /// step in an instance of its own.</summary>
    [AvaloniaFact]
    public void Cubicle_arranges_the_window_and_its_edge_tabs_open_over_the_editors()
    {
        Flow.StepApart<WindowArrangementTests>("Cubicle arranges the window as an enterprise IDE does", t => t.Cubicle_arranges_the_window_as_an_enterprise_IDE_does());
        Flow.StepApart<WindowArrangementTests>("Under Cubicle a places foot lists the windows open there each joining as it opens and leaving on its close", t => t.Under_Cubicle_a_places_foot_lists_the_windows_open_there_each_joining_as_it_opens_and_leaving_on_its_close());
        Flow.StepApart<WindowArrangementTests>("Under Cubicle and Passengers own theme the tool window with the keys is marked along its header", t => t.Under_Cubicle_and_Passengers_own_theme_the_tool_window_with_the_keys_is_marked_along_its_header());
        Flow.StepApart<WindowArrangementTests>("Under Cubicle an edge tab opens its window on a click or the keys never as the pointer rests and a tabs right click opens its Options", t => t.Under_Cubicle_an_edge_tab_opens_its_window_on_a_click_or_the_keys_never_as_the_pointer_rests_and_a_tabs_right_click_opens_its_Options());
        Flow.StepApart<WindowArrangementTests>("Under Cubicle a docked headers pin sends its place to the edge and the pin turned over the editors docks it while stripe icons keep Hide", t => t.Under_Cubicle_a_docked_headers_pin_sends_its_place_to_the_edge_and_the_pin_turned_over_the_editors_docks_it_while_stripe_icons_keep_Hide());
        Flow.StepApart<WindowArrangementTests>("Under Cubicle a places foot fills its width keeps its tabs in place as one is chosen and Auto Hide names along the edge what it named", t => t.Under_Cubicle_a_places_foot_fills_its_width_keeps_its_tabs_in_place_as_one_is_chosen_and_Auto_Hide_names_along_the_edge_what_it_named());
        Flow.StepApart<WindowArrangementTests>("Under Cubicle a bottom place showing none is named at the other bottom places foot never in a row of the edge", t => t.Under_Cubicle_a_bottom_place_showing_none_is_named_at_the_other_bottom_places_foot_never_in_a_row_of_the_edge());
        Flow.StepApart<WindowArrangementTests>("Under Cubicle a layout kept with Problems beside Build stands so and Restore Default Layout lays the bottom as one place", t => t.Under_Cubicle_a_layout_kept_with_Problems_beside_Build_stands_so_and_Restore_Default_Layout_lays_the_bottom_as_one_place());
        Flow.StepApart<WindowArrangementTests>("a window dragged to a place is outlined where it lands with room between the panels or none", t => t.A_window_dragged_to_a_place_is_outlined_where_it_lands_with_room_between_the_panels_or_none());
    }

    private void Editor_tabs_set_down_a_side_stand_in_a_column_there_where_a_click_a_drag_and_the_next_tabs_keys_go_between_them()
    {
        MainWindow window = Open();
        try
        {
            window.ApplySettings(window.Settings with { EditorTabs = EditorTabsPlace.Left });
            Ui.Settle();
            EditorGroup group = window.EditorArea.ActiveGroup;
            Rect strip = Placed(window, group.TabStrip);
            Rect editor = Placed(window, group.Editor);
            Assert.True(strip.Right <= editor.X + 1 && strip.Height >= editor.Height - 1,
                $"Set to the left, the tabs stand at {strip}, beside the editor at {editor} rather than down its left side");
            Assert.True(Tabs(group).Select(t => Placed(window, t).Y).Order().SequenceEqual(Tabs(group).Select(t => Placed(window, t).Y)) && Tabs(group).Select(t => Placed(window, t).X).Distinct().Count() == 1,
                $"The tabs down the side are not one column: {string.Join(", ", Tabs(group).Select(t => Placed(window, t)))}");

            Ui.Click(Tab(group, "One.cs"));
            Assert.Equal("One.cs", group.Active?.Name);
            Ui.Press(window, window.Actions.Keymap.ShortcutsFor(AppActions.NextTab)[0].Notation());
            Assert.Equal("Two.cs", group.Active?.Name);

            Rect one = Placed(window, Tab(group, "One.cs"));
            Rect three = Placed(window, Tab(group, "Three.cs"));
            Ui.Drag(window, one.Center, new Point(three.Center.X, three.Bottom - 2));
            Assert.True(group.Tabs.Select(t => t.Document.Name).SequenceEqual(["Two.cs", "Three.cs", "One.cs"]),
                $"One.cs dragged down past Three.cs left the column as {string.Join(", ", group.Tabs.Select(t => t.Document.Name))}");

            window.ApplySettings(window.Settings with { EditorTabs = EditorTabsPlace.Right });
            Ui.Settle();
            strip = Placed(window, group.TabStrip);
            editor = Placed(window, group.Editor);
            Assert.True(strip.X >= editor.Right - 1, $"Set to the right, the tabs stand at {strip}, not right of the editor at {editor}");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    private void A_themes_editor_tabs_place_is_the_default_the_Settings_row_overrides_and_Theme_default_follows_again()
    {
        string name = Kept("""{"editorTabs": "right"}""");
        MainWindow window = Open();
        try
        {
            window.ApplySettings(window.Settings with { Look = new SourcedTheme(ThemeSource.Added.Name, name) });
            Ui.Settle();
            EditorGroup group = window.EditorArea.ActiveGroup;
            Assert.True(group.TabsPlace == EditorTabsPlace.Right && Placed(window, group.TabStrip).X >= Placed(window, group.Editor).Right - 1,
                $"The theme gives the tabs the right, where they stand {group.TabsPlace} at {Placed(window, group.TabStrip)}");

            SettingsDialog dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.LayoutPage;
            Ui.Settle();
            ComboBox row = SettingsTests.Editor<ComboBox>(dialog, "Editor tabs");
            Assert.Equal("Theme default (Right)", SettingsTests.Chosen(row));
            SettingsTests.Choose(row, "Top");
            dialog.Ok();
            Ui.Settle();
            Assert.True(window.Settings.EditorTabs == EditorTabsPlace.Top && group.TabsPlace == EditorTabsPlace.Top,
                $"The person chose Top in Settings over the theme's right, and the tabs stand {group.TabsPlace}");

            dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.LayoutPage;
            Ui.Settle();
            SettingsTests.Editor<ComboBox>(dialog, "Editor tabs").SelectedIndex = 0;
            dialog.Ok();
            Ui.Settle();
            Assert.True(window.Settings.EditorTabs is null && group.TabsPlace == EditorTabsPlace.Right,
                $"Theme default chosen again, the tabs stand {group.TabsPlace} where the theme gives the right");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    private void Titled_tabs_name_the_windows_docked_in_a_place_where_a_click_opens_one_and_a_drag_takes_it_to_another_side_leaving_the_tab_beside_it_open()
    {
        MainWindow window = Open();
        try
        {
            DockHost dock = window.DockHost;
            dock.Show(ToolWindowIds.Build);
            Ui.Settle();
            ToolAnchor place = dock[ToolWindowIds.Build].Anchor;
            Assert.Empty(ToolTabs(window));

            window.ApplySettings(window.Settings with { ToolWindowLook = ToolWindowLook.TitledTabs });
            Ui.Settle();
            string[] docked = [.. dock.Windows.Where(w => w.Anchor == place && w is { Mode: ToolMode.Docked, Unserved: null }).OrderBy(w => w.Order).Select(w => w.Id)];
            string[] named = [.. ToolTabs(window).Select(t => (string)t.Tag!).Where(id => dock[id] is { Mode: ToolMode.Docked } tool && tool.Anchor == place)];
            Assert.True(named.SequenceEqual(docked), $"The tabs along the place's foot name {string.Join(", ", named)}, where {string.Join(", ", docked)} dock there");
            Assert.True(ToolTab(window, ToolWindowIds.Build).Classes.Contains(StyleClasses.Active), "Build, open, has no open tab");
            // A title that changes (Problems counting its problems) names the tab to a screen reader as to the eye.
            ToolWindow problems = dock[ToolWindowIds.Problems];
            problems.Title = ToolWindowTitles.ProblemsCounted(3);
            Ui.Settle();
            Assert.True(Avalonia.Automation.AutomationProperties.GetName(ToolTab(window, ToolWindowIds.Problems)) == problems.Title.Shown,
                $"Problems' tab, its title now {problems.Title.Shown}, is named {Avalonia.Automation.AutomationProperties.GetName(ToolTab(window, ToolWindowIds.Problems))} to a screen reader");
            problems.Title = ToolWindowTitles.Problems;

            Ui.Click(ToolTab(window, ToolWindowIds.Run));
            Assert.True(dock.IsShown(ToolWindowIds.Run) && !dock.IsShown(ToolWindowIds.Build), "A click on Run's tab did not open Run in Build's place");

            string[] tabbed = [.. dock.Windows.Where(w => w.Anchor == place && w is { Mode: ToolMode.Docked, Unserved: null, IsClosed: false }).OrderBy(w => w.Order).Select(w => w.Id)];
            string beside = tabbed.SkipWhile(id => id != ToolWindowIds.Run).Skip(1).FirstOrDefault() ?? tabbed.TakeWhile(id => id != ToolWindowIds.Run).Last();
            Ui.Drag(window, Ui.Centre(ToolTab(window, ToolWindowIds.Run), window), new Point(window.Bounds.Width - 20, 120));
            Assert.True(dock[ToolWindowIds.Run] is { Anchor: ToolAnchor.RightTop, IsShown: true },
                $"Run's tab dragged to the right side left it {dock[ToolWindowIds.Run].Anchor}");
            Assert.True(Ui.Centre(ToolTab(window, ToolWindowIds.Run), window).X > window.Bounds.Width / 2,
                "Run's tab did not go with it to the place it was dragged to, at the right");
            // The place Run left stays open on the tab beside it, as a close leaves it, Run keeping the keys' turn.
            string[] left = [.. dock.Windows.Where(w => w.Anchor == place && w.IsShown).Select(w => w.Id)];
            Assert.True(left.SequenceEqual([beside]) && dock[beside].Content.IsEffectivelyVisible && ToolTab(window, beside).Classes.Contains(StyleClasses.Active) && dock.Active == dock[ToolWindowIds.Run],
                $"Run dragged out of its place left it showing {(left.Length == 0 ? "nothing, the place gone to the edge" : string.Join(", ", left))} where {beside}, beside it, was to stay open, "
                + $"the window last shown {dock.Active?.Id}");

            window.ApplySettings(window.Settings with { ToolWindowLook = ToolWindowLook.StripeIcons });
            Ui.Settle();
            Assert.Empty(ToolTabs(window));
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    private void A_tool_window_closed_by_its_x_leaves_its_stripe_through_a_restart_until_its_action_opens_it_and_keeping_icons_changes_only_the_x()
    {
        string state = TestFolders.Create("arrangement-state-");
        try
        {
            // A key no setting reads (stripeIcons) is passed over, the rest read as written.
            File.WriteAllText(Path.Combine(state, Passenger.App.State.StateStore.SettingsFile), """{ "version": 5, "closedToolWindows": "LeaveStripe", "stripeIcons": "Untabbed" }""");
            MainWindow window = Keeping(state);
            try
            {
                window.DockHost.Show(ToolWindowIds.Run);
                Ui.Settle();
                Assert.True(StripeButton(window, ToolWindowIds.Run) is not null, "Run has no stripe icon before it was closed");
                Ui.Click(window.DockHost.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.CloseToolWindow && b.IsEffectivelyVisible
                    && b.FindAncestorOfType<Border>() is { } header && header.Classes.Contains(StyleClasses.ToolHeader)
                    && header.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Classes.Contains(StyleClasses.ToolTitle) && t.Text == "Run")));
                Assert.True(!window.DockHost.IsShown(ToolWindowIds.Run) && StripeButton(window, ToolWindowIds.Run) is null,
                    "Run closed by its × kept its stripe icon, where closed windows leave the stripe");
                Assert.True(StripeButton(window, ToolWindowIds.Debug) is not null, "Debug, hidden but never closed, lost its stripe icon");
            }
            finally
            {
                window.Close();
                Ui.Settle();
            }

            MainWindow again = Keeping(state);
            try
            {
                Assert.True(StripeButton(again, ToolWindowIds.Run) is null, "Run, closed, came back to its stripe at the next start");
                Ui.Run(again, AppActions.ShowRun);
                Assert.True(again.DockHost.IsShown(ToolWindowIds.Run) && StripeButton(again, ToolWindowIds.Run) is not null,
                    "Run opened by its action did not come back to its stripe, open");

                again.DockHost.Show(ToolWindowIds.Debug);
                Ui.Settle();
                Assert.True(again.Perform(AppActions.CloseToolWindow), "Close Active Tool Window was refused with Debug open");
                Ui.Settle();
                Assert.True(StripeButton(again, ToolWindowIds.Debug) is null, "Close Active Tool Window left Debug's stripe icon");
                again.ApplySettings(again.Settings with { ClosedToolWindows = ClosedToolWindows.KeepIcons });
                Ui.Settle();
                // The setting says what × does: a window off its stripe stays off until opened or checked on the stripe again.
                Assert.True(StripeButton(again, ToolWindowIds.Debug) is null && again.Actions.WhyNot(AppActions.CloseToolWindow, again.Actions.Context())?.Shown == Refusals.ClosedKeepIcons.Shown,
                    "Keeping icons chosen, the closed Debug window came back to its stripe unasked, or Close was not greyed for it");
                Assert.DoesNotContain(again.DockHost.GetVisualDescendants().OfType<Button>(), b => b.Name == AppActions.CloseToolWindow && b.IsEffectivelyVisible);
            }
            finally
            {
                again.ApplySettings(new AppSettings());
                again.Close();
            }
        }
        finally
        {
            TestFolders.Delete(state);
        }
    }

    private void Find_in_Files_matches_are_kept_in_the_Find_window_once_one_is_gone_to_Open_in_Find_Windows_keys_put_them_there_and_they_follow_their_file_renamed()
    {
        MainWindow window = Open();
        try
        {
            FindInFilesPopup popup = window.ShowFindInFiles(replace: false)!;
            Ui.Search(popup, "class");
            Assert.Equal(3, popup.Matches.Count);
            Ui.Press(window, "ENTER");
            Assert.False(window.DockHost.IsShown(ToolWindowIds.Find), "A match gone to put the matches in the Find window, where they stay in the popup");

            window.ApplySettings(window.Settings with { FindResults = FindResults.FindWindow });
            Ui.Settle();
            popup = window.ShowFindInFiles(replace: false)!;
            Ui.Search(popup, "class");
            string second = popup.Matches[1].Name;
            Ui.Press(window, "DOWN");
            Ui.Press(window, "ENTER");
            Assert.Equal(second, window.EditorArea.Active?.Name);
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Find) && window.Find.Shown == "Occurrences of 'class'"
                && window.Find.Rows.Count(r => r.Usage is not null) == 3,
                $"Kept in the Find window, the matches show there as {window.Find.Shown} with {window.Find.Rows.Count(r => r.Usage is not null)} rows");
            Assert.True(window.EditorArea.CodeEditor.IsKeyboardFocusWithin, "The match gone to does not have the keys, the Find window having taken them");

            popup = window.ShowFindInFiles(replace: false)!;
            Ui.Search(popup, "Two");
            Ui.Press(window, OperatingSystem.IsMacOS() ? "meta ENTER" : "control ENTER");
            Assert.True(window.Find.Shown == "Occurrences of 'Two'" && window.Find.IsKeyboardFocusWithin,
                $"Open in Find Window's keys left {window.Find.Shown} in the Find window, its keys {(window.Find.IsKeyboardFocusWithin ? "there" : "elsewhere")}");

            // A file renamed while open takes its matches along: named anew, following its edits and gone to there.
            Assert.Null(Ui.Await(window.RenameAsync(Path.Combine(folder, "Two.cs"), "Second.cs"), "the rename of Two.cs"));
            string renamed = Passenger.Core.PathNames.Canonical(Path.Combine(folder, "Second.cs"));
            Assert.Null(window.OpenFile(renamed));
            Ui.Settle();
            window.EditorArea.CodeEditor.GoTo(new Passenger.Text.TextPosition(0, 0));
            Ui.Press(window, "ENTER");
            Passenger.App.ToolWindows.FindRow match = window.Find.Rows.Single(r => r.Usage is not null);
            Assert.True(match.Usage!.Path == renamed && match.Usage.Line == 1 && match.Detail == "2" && window.Find.Rows.Any(r => r.Label == "Second.cs")
                && !window.Find.Rows.Any(r => r.Label == "Two.cs"),
                $"The match in Two.cs, renamed Second.cs and pushed a line down, is listed at {match.Usage.Path}:{match.Detail} under [{string.Join(", ", window.Find.Rows.Where(r => r.Usage is null).Select(r => r.Label))}]");
            window.Find.Selected = match;
            window.Find.FocusRows();
            Ui.Press(window, "ENTER");
            Assert.True(window.EditorArea.Active?.Path == renamed && window.EditorArea.CodeEditor.CaretPosition.Line == 1,
                $"Going to the match in Second.cs opened {window.EditorArea.Active?.Path} at line {window.EditorArea.CodeEditor.CaretPosition.Line + 1}");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    private void Cubicle_arranges_the_window_as_an_enterprise_IDE_does()
    {
        MainWindow window = Open();
        try
        {
            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
            Ui.Settle();
            DockHost dock = window.DockHost;
            Assert.True(window.EditorArea.ActiveGroup.TabsPlace == EditorTabsPlace.Top && dock.TitledTabs && dock.ClosesOffStripe
                && window.Settings.FindResultsIn() == FindResults.FindWindow && ToolTabs(window).Length > 0,
                $"Cubicle arranges the tabs {window.EditorArea.ActiveGroup.TabsPlace}, titled tabs {dock.TitledTabs}, closed windows leaving {dock.ClosesOffStripe}, "
                + $"Find in Files' results {window.Settings.FindResultsIn()}, {ToolTabs(window).Length} tool tabs shown");
            // The open tab, joined to the editor under it, has the one mark, along its top.
            Border open = window.EditorArea.ActiveGroup.TabStrip.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains(StyleClasses.Tab) && b.Classes.Contains(StyleClasses.Active));
            ChosenMark mark = open.GetVisualDescendants().OfType<ChosenMark>().Single();
            Assert.True(mark is { IsEffectivelyVisible: true, Side: Dock.Top } && Enumerable.Range(0, open.BoxShadow.Count).All(i => !open.BoxShadow[i].IsInset),
                $"Cubicle's open tab shows its chosen mark {(mark.IsEffectivelyVisible ? $"along its {mark.Side}" : "nowhere")} and {open.BoxShadow} inside it, where one line says which is open");

            // Each panel stands apart, the frame between it and the next, a line round it; under Passenger's own theme they meet.
            Rect editors = Placed(window, window.EditorArea.ActiveGroup);
            Rect side = Placed(window, BottomOf(window, ToolWindowIds.Explorer));
            Rect under = Placed(window, BottomOf(window, ToolWindowIds.Problems));
            double gap = window.TryFindResource(TokenKeys.PanelGap, window.ActualThemeVariant, out object? room) && room is double given ? given : 0;
            Assert.True(gap > 0 && Math.Abs(side.Left - editors.Right - gap) < 0.5 && Math.Abs(under.Top - editors.Bottom - gap) < 0.5 && dock.Background is ISolidColorBrush shows && shows.Color == Token(window, TokenKeys.Frame),
                $"Cubicle's panels, {gap} apart, stand with the editors at {editors}, the Explorer at {side} and Problems at {under}, on {dock.Background}");

            // The frame shows between the panels alone, never through what a tab leaves clear.
            IBrush? behind = (window.EditorArea.ActiveGroup.GetVisualParent() as Panel)?.Background;
            Assert.True(behind is ISolidColorBrush own && own.Color == Token(window, TokenKeys.Editor_Background), $"Behind an editor group stands {behind}, so a diff's clear parts show the frame");

            // What a panel holds starts one inset in from its edge, title, filter and tab alike, its first tab at the edge itself.
            Rect title = Placed(window, Header(window, dock[ToolWindowIds.Explorer].Title.English)!);
            Rect filter = Placed(window, window.ExplorerView.GetVisualDescendants().OfType<TextBox>().First());
            Border foot = FootTabOf(window, ToolWindowIds.Explorer, ToolWindowIds.Explorer);
            Border first = window.EditorArea.ActiveGroup.TabStrip.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.Tab));
            Assert.True(Math.Abs(title.Left - side.Left - Gaps.Normal) < 0.5 && Math.Abs(filter.Left - side.Left - Gaps.Normal) < 0.5 && Math.Abs(foot.Padding.Left - Gaps.Normal) < 0.5
                && Math.Abs(Placed(window, foot).Left - side.Left) < 0.5 && Math.Abs(Placed(window, first).Left - editors.Left) < 0.5,
                $"In the Explorer, from {side.Left}, the title starts at {title.Left}, the filter at {filter.Left} and the foot's first tab at {Placed(window, foot).Left}, its words {foot.Padding.Left} in; "
                + $"the editors, from {editors.Left}, have their first tab at {Placed(window, first).Left}");

            // Wide, the right side's lower tabs stand on the bottom's line, else above it, never one tab over another.
            dock.Show(ToolWindowIds.Structure);
            foreach ((double width, double height, bool wide) in ((double, double, bool)[])[(2560, 1080, true), (1200, 800, false)])
            {
                (window.Width, window.Height) = (width, height);
                Ui.Settle();
                Rect problems = Placed(window, ToolTab(window, ToolWindowIds.Problems));
                Rect view = Placed(window, dock[ToolWindowIds.Problems].Content);
                Rect structure = Placed(window, ToolTab(window, ToolWindowIds.Structure));
                Rect explorer = Placed(window, ToolTab(window, ToolWindowIds.Explorer));
                bool lined = explorer.Bottom <= structure.Top
                    && (wide ? Math.Abs(structure.Bottom - problems.Bottom) < 1 && view.Right <= structure.Left : structure.Bottom <= view.Top);
                // A tab with no room in its row stands clipped past its end, as its row's More lists it.
                Border[] tabs = [.. ToolTabs(window).Where(t => Placed(window, t).Right <= Placed(window, (Visual)t.Parent!).Right + 0.5)];
                string[] over = [.. tabs.SelectMany((a, i) => tabs.Skip(i + 1).Where(b => Placed(window, a).Deflate(0.5).Intersects(Placed(window, b).Deflate(0.5))).Select(b => $"{a.Tag} and {b.Tag}"))];
                Assert.True(dock.IsWide == wide && lined && over.Length == 0,
                    $"At {width} by {height}, {(dock.IsWide ? "wide" : "not wide")}, Cubicle's tabs stand: Problems {problems}, its view {view}, Structure {structure}, Explorer {explorer}; "
                    + $"overlapping: {(over.Length == 0 ? "none" : string.Join("; ", over))}");
                Assert.True(AcrossTheBottom(window, ToolWindowIds.Problems),
                    $"At {width} by {height} Cubicle's Problems stands {view.Width:0.#} wide in a bottom {BottomOf(window, ToolWindowIds.Problems).Bounds.Width:0.#} wide, beside another place there");
            }
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    private void Unit_Tests_dragged_onto_the_editors_is_a_tab_among_the_files_through_a_restart_and_docks_again_by_its_menu_and_by_a_drag()
    {
        string state = TestFolders.Create("arrangement-state-");
        try
        {
            MainWindow window = Keeping(state);
            try
            {
                window.OpenFile(Path.Combine(folder, "One.cs"));
                Ui.Settle();
                DockHost dock = window.DockHost;
                Ui.Drag(window, Ui.Centre(StripeButton(window, ToolWindowIds.Tests)!, window), Ui.Centre(window.EditorArea.CodeEditor, window));
                Assert.True(dock[ToolWindowIds.Tests] is { Mode: ToolMode.Editor, IsShown: true } && window.EditorArea.ActiveGroup.Active?.Tool?.Window == dock[ToolWindowIds.Tests],
                    $"Unit Tests dropped on the editors stands {dock[ToolWindowIds.Tests].Mode}, the editors showing {window.EditorArea.ActiveGroup.Active?.Title}");
                Assert.True(dock[ToolWindowIds.Tests].Content.IsEffectivelyVisible && EditorTab(window, "Unit Tests") is not null,
                    "Unit Tests' view is not shown among the editors under a tab of its name");
                Assert.Contains(window.EditorArea.ActiveGroup.Tabs, t => t.Document.Name == "One.cs");
                // Under its header as in its place, and no file: Problems' File tab keeps the file shown before it.
                string fileTab = (string)window.ProblemsWindow.Tabs.GetVisualDescendants().OfType<ToggleButton>().First(b => b.Content is string title && title.StartsWith("File", StringComparison.Ordinal)).Content!;
                Button? docks = window.EditorArea.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => ToolTip.GetTip(b) is "Dock" && b.IsEffectivelyVisible);
                Assert.True(window.EditorArea.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Classes.Contains(StyleClasses.ToolTitle) && t.Text == "Unit Tests" && t.IsEffectivelyVisible)
                    && docks is not null && fileTab.StartsWith("File: One.cs", StringComparison.Ordinal),
                    $"Unit Tests' editor tab shows {(docks is null ? "no Dock" : "Dock")} in a header naming it, Problems' File tab saying \"{fileTab}\"");
                Ui.Click(docks!);
                Assert.True(dock[ToolWindowIds.Tests] is { Mode: ToolMode.Docked, IsShown: true } && EditorTab(window, "Unit Tests") is null,
                    $"Dock in Unit Tests' editor tab left it {dock[ToolWindowIds.Tests].Mode}, its tab {(EditorTab(window, "Unit Tests") is null ? "gone" : "still there")}");
                dock.SetMode(dock[ToolWindowIds.Tests], ToolMode.Editor);
                Ui.Settle();
            }
            finally
            {
                window.Close();
                Ui.Settle();
            }

            MainWindow again = Keeping(state);
            try
            {
                DockHost dock = again.DockHost;
                Assert.True(dock[ToolWindowIds.Tests].Mode == ToolMode.Editor && EditorTab(again, "Unit Tests") is not null,
                    $"Unit Tests, an editor tab when the window closed, stands {dock[ToolWindowIds.Tests].Mode} at the next start, its tab {(EditorTab(again, "Unit Tests") is null ? "gone" : "there")}");

                Ui.Click(EditorTab(again, "Unit Tests")!);
                Assert.True(again.Perform(AppActions.DockToolWindow), "Dock Tool Window was refused on Unit Tests' tab");
                Ui.Settle();
                Assert.True(dock[ToolWindowIds.Tests] is { Mode: ToolMode.Docked, IsShown: true } && EditorTab(again, "Unit Tests") is null,
                    $"Dock Tool Window left Unit Tests {dock[ToolWindowIds.Tests].Mode}, its editor tab {(EditorTab(again, "Unit Tests") is null ? "gone" : "still there")}");

                dock.SetMode(dock[ToolWindowIds.Tests], ToolMode.Editor);
                Ui.Settle();
                Ui.Drag(again, Ui.Centre(EditorTab(again, "Unit Tests")!, again), new Point(again.Bounds.Width - 20, 120));
                Assert.True(dock[ToolWindowIds.Tests] is { Mode: ToolMode.Docked, Anchor: ToolAnchor.RightTop, IsShown: true } && EditorTab(again, "Unit Tests") is null,
                    $"Unit Tests' tab dragged to the right stripe left it {dock[ToolWindowIds.Tests].Mode} in {dock[ToolWindowIds.Tests].Anchor}");

                Ui.Click(StripeButton(again, ToolWindowIds.Tests)!);
                dock.SetMode(dock[ToolWindowIds.Tests], ToolMode.Editor);
                Ui.Settle();
                Assert.Null(EditorTab(again, "Unit Tests"));
                Ui.Click(StripeButton(again, ToolWindowIds.Tests)!);
                Assert.True(EditorTab(again, "Unit Tests") is not null && dock.IsShown(ToolWindowIds.Tests), "Unit Tests' icon did not open its editor tab");
                Ui.Click(EditorTab(again, "Unit Tests")!.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains(StyleClasses.TabClose)));
                Assert.True(!dock.IsShown(ToolWindowIds.Tests) && StripeButton(again, ToolWindowIds.Tests) is { IsChecked: false },
                    "Unit Tests' editor tab closed by its × left the window shown");
            }
            finally
            {
                again.Close();
            }
        }
        finally
        {
            TestFolders.Delete(state);
        }
    }

    private void A_themes_layout_places_a_tool_window_among_the_editors()
    {
        string name = Kept("""{"places": {"editor": ["tests"]}, "open": ["explorer", "tests"]}""");
        string state = TestFolders.Create("arrangement-state-");
        try
        {
            File.WriteAllText(Path.Combine(state, Passenger.App.State.StateStore.SettingsFile),
                $$"""{ "version": 5, "look": { "source": "{{ThemeSource.Added.Name}}", "name": "{{name}}" } }""");
            MainWindow window = Keeping(state);
            try
            {
                Assert.True(window.DockHost[ToolWindowIds.Tests] is { Mode: ToolMode.Editor, IsShown: true } && EditorTab(window, "Unit Tests") is not null,
                    $"The theme puts Unit Tests among the editors, where it stands {window.DockHost[ToolWindowIds.Tests].Mode}");
            }
            finally
            {
                window.ApplySettings(new AppSettings());
                window.Close();
            }
        }
        finally
        {
            TestFolders.Delete(state);
        }
    }

    /// <summary>An editor tab by its title, among every group's; null for none.</summary>
    private static Border? EditorTab(MainWindow window, string title) =>
        window.EditorArea.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(StyleClasses.Tab) && b.IsEffectivelyVisible
            && b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == title));

    /// <summary>A window that keeps its state, settings and layout in a folder, over the test's project.</summary>
    private MainWindow Keeping(string state)
    {
        MainWindow window = new() { Width = 1400, Height = 900, StateFolder = state };
        window.Show();
        window.KeepSettings();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    /// <summary>A window's stripe icon, shown or behind More for want of room; null for none.</summary>
    private static ToggleButton? StripeButton(MainWindow window, string id) =>
        window.DockHost.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(b => Equals(b.Tag, id));

    private void Under_titled_tabs_no_stripe_stands_and_a_window_docked_beside_another_or_opened_again_is_named_by_a_tab_or_its_header()
    {
        MainWindow window = Open();
        try
        {
            window.ApplySettings(window.Settings with { ToolWindowLook = ToolWindowLook.TitledTabs, ClosedToolWindows = ClosedToolWindows.LeaveStripe });
            Ui.Settle();
            DockHost dock = window.DockHost;
            Assert.True(Unnamed(window).Length == 0 && StripeButtons(window).Length == 0,
                $"Under titled tabs {string.Join(", ", Unnamed(window))} are named by no tab or header, {StripeButtons(window).Length} stripe icons standing");
            Assert.True(EdgeTab(window, ToolWindowIds.Bookmarks) is not null && Header(window, "Explorer") is not null,
                "Bookmarks, hidden, has no tab along the left edge, or the Explorer, alone in its place, no header naming it");

            Ui.Drag(window, Ui.Centre(EdgeTab(window, ToolWindowIds.Bookmarks)!, window), new Point(Placed(window, dock[ToolWindowIds.Explorer].Content).X + 60, 80));
            Assert.True(dock[ToolWindowIds.Bookmarks].Anchor == ToolAnchor.LeftTop && FootTab(window, ToolWindowIds.Explorer) is not null && FootTabs(window).Any(t => Equals(t.Tag, ToolWindowIds.Bookmarks)),
                $"Bookmarks' edge tab dragged into the Explorer's place left it in {dock[ToolWindowIds.Bookmarks].Anchor}, the place's foot naming {string.Join(", ", FootTabs(window).Select(t => t.Tag))}");
            Assert.True(Unnamed(window).Length == 0 && StripeButtons(window).Length == 0,
                $"With Bookmarks docked beside the Explorer, {string.Join(", ", Unnamed(window))} are named by nothing, {StripeButtons(window).Length} stripe icons standing");

            dock.Close(ToolWindowIds.Explorer);
            Ui.Settle();
            Assert.True(window.Perform(AppActions.FocusExplorer), "View | Tool Windows | Explorer was refused");
            Ui.Settle();
            Assert.True(dock.IsShown(ToolWindowIds.Explorer) && FootTab(window, ToolWindowIds.Explorer) is not null && Unnamed(window).Length == 0 && StripeButtons(window).Length == 0,
                $"The Explorer opened again beside Bookmarks: shown {dock.IsShown(ToolWindowIds.Explorer)}, {string.Join(", ", Unnamed(window))} named by nothing, {StripeButtons(window).Length} stripe icons");

            // Four windows at the foot, then four more opened and closed again in turn: with room for them all, none is hidden.
            dock.Show(ToolWindowIds.Build);
            string[] others = [.. dock.Windows.Where(w => w is { Anchor: ToolAnchor.BottomLeft, IsClosed: false, Unserved: null } && w.Id != ToolWindowIds.Build).Select(w => w.Id)];
            string[] opened = [.. others.Skip(3)];
            foreach (string id in opened)
            {
                dock.Close(id);
            }
            Ui.Settle();
            AllAtFoot(4, "the others closed");
            for (int i = 0; i < 4; i++)
            {
                dock.Show(opened[i]);
                Ui.Settle();
                AllAtFoot(5 + i, $"{opened[i]} opened");
            }
            dock.Close(opened[3]);
            Ui.Settle();
            AllAtFoot(7, $"{opened[3]} closed");
            foreach (string id in opened)
            {
                dock.Show(id);
            }

            // The bottom's many windows: each tab whole or behind the strip's last button, none cut.
            dock.Show(ToolWindowIds.Build);
            window.Width = MainWindow.SmallestWidth;
            Ui.Settle();
            Button more = window.DockHost.GetVisualDescendants().OfType<Button>().First(b => ToolTip.GetTip(b) is "Hidden Tool Windows" && b.FindAncestorOfType<Border>() is { } strip
                && strip.Classes.Contains(StyleClasses.ToolTabStrip) && strip.GetVisualDescendants().OfType<Border>().Any(t => Equals(t.Tag, ToolWindowIds.Build)));
            // Short of room the row fills its width: one tab cut at its end against Hidden Tool Windows, the rest whole or gone.
            Border[] cut = [.. FootTabs(window).Where(t => dock[(string)t.Tag!].Anchor == ToolAnchor.BottomLeft && Seen(t) is not null && !Whole(t))];
            Assert.True(cut.Length == 1 && Math.Abs(Placed(window, cut[0]).X + cut[0].Clip!.Bounds.Width - Placed(window, more).X) < 1,
                $"At {MainWindow.SmallestWidth} wide the bottom's tabs cut are {string.Join(", ", cut.Select(t => $"{t.Tag} at {Placed(window, t)} drawn {t.Clip?.Bounds}"))}, where one is cut at the row's end against Hidden Tool Windows at {Placed(window, more)}");
            string[] gone = [.. FootTabs(window).Where(t => dock[(string)t.Tag!].Anchor == ToolAnchor.BottomLeft && !Whole(t)).Select(t => dock[(string)t.Tag!].Title.English)];
            Assert.True(gone.Length > 0 && Seen(more) is not null, $"At {MainWindow.SmallestWidth} wide the bottom's tabs all fit, or no button lists those gone ({string.Join(", ", gone)})");
            Avalonia.Automation.Peers.AutomationPeer morePeer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(more);
            Avalonia.Automation.Peers.AutomationPeer tabPeer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(FootTab(window, ToolWindowIds.Build)!);
            Assert.True(more.Focusable && morePeer.GetName() == "Hidden Tool Windows" && tabPeer.GetName() == "Build"
                && tabPeer.GetAutomationControlType() == Avalonia.Automation.Peers.AutomationControlType.Button && FootTab(window, ToolWindowIds.Build)!.Focusable,
                $"The strip's last button takes the keys {more.Focusable}, heard as \"{morePeer.GetName()}\"; Build's tab heard as \"{tabPeer.GetName()}\", a {tabPeer.GetAutomationControlType()}");
            Ui.Click(more);
            string[] listed = [.. (dock.HiddenTabsMenu?.Items.OfType<MenuItem>() ?? []).Select(i => i.Header as string ?? "")];
            Assert.True(listed.Order().SequenceEqual(gone.Order()), $"The strip's last button lists {string.Join(", ", listed)}, where {string.Join(", ", gone)} have no room whole");
            dock.HiddenTabsMenu?.Close();
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }

        void AllAtFoot(int count, string done)
        {
            string shown = window.DockHost.Windows.Single(w => w is { IsShown: true, Mode: ToolMode.Docked, Anchor: ToolAnchor.BottomLeft }).Id;
            Border strip = FootStrip(window, shown);
            Border[] tabs = [.. strip.GetVisualDescendants().OfType<Border>().Where(t => t.Classes.Contains(StyleClasses.Tab) && t.Tag is string id && window.DockHost[id].Anchor == ToolAnchor.BottomLeft)];
            double wanted = tabs.Sum(t => t.DesiredSize.Width);
            Assert.True(tabs.Length == count && wanted < strip.Bounds.Width, $"With {done}, the foot's {tabs.Length} tabs, {count} looked for, want {wanted} of its {strip.Bounds.Width}, so they show nothing of a foot with room to spare");
            Assert.True(tabs.All(Whole), $"With {done}, the foot hides {string.Join(", ", tabs.Where(t => !Whole(t)).Select(t => t.Tag))}, its {count} tabs wanting {wanted} of its {strip.Bounds.Width}");
        }
    }

    private void Every_window_of_a_place_hidden_is_a_click_away_by_its_icon_or_by_its_tab_along_the_edge_which_opens_it_over_the_editors()
    {
        MainWindow window = Open();
        try
        {
            DockHost dock = window.DockHost;
            dock.Show(ToolWindowIds.Build);
            Ui.Settle();
            dock.Hide(ToolWindowIds.Build);
            Ui.Settle();
            string[] bottom = [.. dock.Windows.Where(w => w.Anchor == ToolAnchor.BottomLeft && w is { IsClosed: false, Unserved: null }).Select(w => w.Id)];
            Assert.True(bottom.All(id => StripeButton(window, id) is not null), $"Hidden, {string.Join(", ", bottom.Where(id => StripeButton(window, id) is null))} have no stripe icon");
            Ui.Click(StripeButton(window, ToolWindowIds.Run)!);
            Assert.True(dock.IsShown(ToolWindowIds.Run), "Run's icon did not open it");
            dock.Hide(ToolWindowIds.Run);

            window.ApplySettings(window.Settings with { ToolWindowLook = ToolWindowLook.TitledTabs });
            Ui.Settle();
            Assert.True(bottom.All(id => EdgeTab(window, id) is not null), $"Hidden, {string.Join(", ", bottom.Where(id => EdgeTab(window, id) is null))} have no tab along the edge");
            double editors = Placed(window, window.EditorArea).Height;
            Ui.Click(EdgeTab(window, ToolWindowIds.Run)!);
            Assert.True(dock.Peeked == dock[ToolWindowIds.Run] && dock[ToolWindowIds.Run].Content.IsEffectivelyVisible && dock[ToolWindowIds.Run].Content.IsKeyboardFocusWithin
                && Placed(window, window.EditorArea).Height == editors && EdgeTab(window, ToolWindowIds.Run)!.Classes.Contains(StyleClasses.Active),
                $"Run's edge tab opened it over the editors {dock.Peeked?.Id}, shown {dock[ToolWindowIds.Run].Content.IsEffectivelyVisible}, with the keys {dock[ToolWindowIds.Run].Content.IsKeyboardFocusWithin}, "
                + $"the editors {Placed(window, window.EditorArea).Height} high where they were {editors}");
            Rect over = Placed(window, dock[ToolWindowIds.Run].Content);
            Assert.True(over.Intersects(Placed(window, window.EditorArea)), $"Run, open from its edge tab at {over}, is not over the editors at {Placed(window, window.EditorArea)}");

            Ui.Click(window.EditorArea.CodeEditor);
            Assert.True(dock.Peeked is null && !dock.IsShown(ToolWindowIds.Run) && EdgeTab(window, ToolWindowIds.Run) is not null,
                "A click in the editor left Run over it, or took its edge tab away");

            // In the wide layout, it opens over the editors between the sides, as its area stands.
            window.ApplySettings(window.Settings with { WideLayout = WideLayout.Always });
            Ui.Settle();
            Ui.Click(EdgeTab(window, ToolWindowIds.Run)!);
            Rect between = Placed(window, dock[ToolWindowIds.Run].Content);
            Rect explorer = Placed(window, dock[ToolWindowIds.Explorer].Content);
            Assert.True(dock.Peeked == dock[ToolWindowIds.Run] && between.Left >= explorer.Right,
                $"In the wide layout, Run's edge tab opened it {(dock.Peeked == dock[ToolWindowIds.Run] ? "over the editors" : "elsewhere")} at {between}, not right of the Explorer at {explorer}");
            Ui.Click(window.EditorArea.CodeEditor);
            window.ApplySettings(window.Settings with { WideLayout = WideLayout.OnceWide });
            Ui.Settle();

            Ui.Click(EdgeTab(window, ToolWindowIds.Run)!);
            Ui.Click(dock.GetVisualDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) is "Options" && b.IsEffectivelyVisible && b.GetVisualAncestors().OfType<Border>().Any(a => a.Classes.Contains(StyleClasses.ToolPeek))));
            string[] options = [.. (dock.OpenOptions?.Items.OfType<MenuItem>() ?? []).Select(i => i.Header as string ?? "")];
            dock.OpenOptions?.Hide();
            Assert.True(options.Contains("Dock") && dock.Peeked == dock[ToolWindowIds.Run], $"Run's Options over the editors offer {string.Join(", ", options)}, no Dock, or put it away");
            Ui.Click(window.DockHost.GetVisualDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) is "Dock" && b.IsEffectivelyVisible));
            Assert.True(dock.Peeked is null && dock.IsShown(ToolWindowIds.Run) && FootTab(window, ToolWindowIds.Run) is not null && EdgeTab(window, ToolWindowIds.Run) is null
                && Placed(window, window.EditorArea).Height < editors,
                $"Run's Dock left it over the editors {dock.Peeked?.Id}, shown {dock.IsShown(ToolWindowIds.Run)}, the editors {Placed(window, window.EditorArea).Height} high");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    private void An_agents_call_for_a_window_whose_place_is_hidden_docks_it_behind_never_over_the_editors_with_the_persons_keys()
    {
        MainWindow window = Open();
        try
        {
            window.ApplySettings(window.Settings with { ToolWindowLook = ToolWindowLook.TitledTabs });
            window.EditorArea.CodeEditor.Focus();
            Ui.Settle();
            DockHost dock = window.DockHost;
            Assert.True(!dock.IsShown(ToolWindowIds.Bookmarks) && EdgeTab(window, ToolWindowIds.Bookmarks) is not null, "Bookmarks is not hidden along the edge to begin with");
            Assert.Null(window.Actions.RunForAgent(AppActions.ShowBookmarks)?.English);
            Ui.Settle();
            Assert.True(dock.Peeked is null && dock.IsShown(ToolWindowIds.Bookmarks) && Header(window, "Bookmarks") is not null && window.EditorArea.CodeEditor.IsKeyboardFocusWithin,
                $"An agent's call for Bookmarks left it over the editors {dock.Peeked?.Id}, shown in its place {Header(window, "Bookmarks") is not null}, "
                + $"the person's keys {(window.EditorArea.CodeEditor.IsKeyboardFocusWithin ? "in the editor" : "taken")}");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>Under Cubicle an edge tab opens its window over the editors on a click or by the keys, never as the pointer
    /// rests on it, and shows no tip repeating its name; a second click puts it away. A right click on it, or on a tab at a
    /// place's foot, opens that window's Options, the menu its header's Options open: Dock for a hidden place's window, Auto
    /// Hide for one whose place shows, as the header's Options say it too, which sends the place to the edge.</summary>
    private void Under_Cubicle_an_edge_tab_opens_its_window_on_a_click_or_the_keys_never_as_the_pointer_rests_and_a_tabs_right_click_opens_its_Options()
    {
        MainWindow window = Open();
        try
        {
            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
            window.EditorArea.CodeEditor.Focus();
            Ui.Settle();
            DockHost dock = window.DockHost;
            Ui.Hover(EdgeTab(window, ToolWindowIds.Structure)!);
            Ui.Hold(TimeSpan.FromSeconds(1), "the pointer resting on Structure's edge tab");
            Assert.True(dock.Peeked is null && ToolTip.GetTip(EdgeTab(window, ToolWindowIds.Structure)!) is null,
                $"The pointer resting on Structure's edge tab opened {dock.Peeked?.Id} over the editors, its tip saying {ToolTip.GetTip(EdgeTab(window, ToolWindowIds.Structure)!)}");
            Ui.Click(EdgeTab(window, ToolWindowIds.Structure)!);
            Assert.True(dock.Peeked == dock[ToolWindowIds.Structure] && dock[ToolWindowIds.Structure].Content.IsKeyboardFocusWithin,
                $"A click on Structure's edge tab opened {dock.Peeked?.Id} over the editors, its keys {(dock[ToolWindowIds.Structure].Content.IsKeyboardFocusWithin ? "in it" : "elsewhere")}");
            Border? line = dock.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(StyleClasses.ToolPeek))?.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains(StyleClasses.PanelEdge));
            Assert.True(line is { IsEffectivelyVisible: true, BorderThickness: { Left: > 0, Top: > 0, Right: > 0, Bottom: > 0 } },
                $"Over the editors Structure has the panels' line {(line is null ? "nowhere" : $"{line.BorderThickness} round it")}, where it is a panel as the others are");
            Ui.Click(EdgeTab(window, ToolWindowIds.Structure)!);
            Assert.True(dock.Peeked is null, $"A second click on Structure's edge tab left {dock.Peeked?.Id} over the editors");
            EdgeTab(window, ToolWindowIds.Bookmarks)!.Focus(NavigationMethod.Tab);
            Ui.Press(window, "ENTER");
            Assert.True(dock.Peeked == dock[ToolWindowIds.Bookmarks], $"Enter on Bookmarks' edge tab opened {dock.Peeked?.Id} over the editors");
            Ui.Press(window, "ESCAPE");
            Assert.Null(dock.Peeked);

            Ui.RightClick(EdgeTab(window, ToolWindowIds.Structure)!);
            string[] edge = Items(dock.OpenOptions);
            dock.OpenOptions?.Hide();
            Ui.RightClick(FootTabOf(window, ToolWindowIds.Explorer, ToolWindowIds.Commit));
            string[] foot = Items(dock.OpenOptions);
            Assert.True(edge.Contains("Dock") && !edge.Contains("Auto Hide") && foot.Contains("Auto Hide") && !foot.Contains("Dock") && !foot.Contains("Hide")
                && ((string[])["View Mode", "Move to", "Close"]).All(item => edge.Contains(item) && foot.Contains(item)),
                $"Structure's edge tab's right click lists [{string.Join(", ", edge)}] and Commit's foot tab's [{string.Join(", ", foot)}]");
            Ui.Choose(dock.OpenOptions, "Auto Hide");
            Assert.True(!dock.IsShown(ToolWindowIds.Explorer) && EdgeTab(window, ToolWindowIds.Commit) is not null,
                $"Auto Hide from Commit's tab left the Explorer shown {dock.IsShown(ToolWindowIds.Explorer)}, Commit with no tab along the edge");

            Ui.Click(Header(window, "Problems")!.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.ToolHeader))
                .GetVisualDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) is "Options"));
            string[] header = Items(dock.OpenOptions);
            dock.OpenOptions?.Hide();
            Assert.True(header.Contains("Auto Hide") && !header.Contains("Hide"), $"Problems' header Options list [{string.Join(", ", header)}], not Auto Hide as its pin says");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }

        static string[] Items(MenuFlyout? menu) => [.. (menu?.Items.OfType<MenuItem>() ?? []).Select(i => i.Header as string ?? string.Empty)];
    }

    private void Under_Cubicle_a_docked_headers_pin_sends_its_place_to_the_edge_and_the_pin_turned_over_the_editors_docks_it_while_stripe_icons_keep_Hide()
    {
        MainWindow window = Open();
        try
        {
            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
            Ui.Settle();
            DockHost dock = window.DockHost;
            Button pin = HideButton(window, "Explorer")!;
            Assert.True(ToolTip.GetTip(pin) is string tip && tip.StartsWith("Auto Hide", StringComparison.Ordinal) && pin.Content is PathIcon { RenderTransform: RotateTransform },
                $"Cubicle's docked Explorer header offers {ToolTip.GetTip(pin)}, not Auto Hide's pin");
            Ui.Click(pin);
            Assert.True(!dock.IsShown(ToolWindowIds.Explorer) && EdgeTab(window, ToolWindowIds.Explorer) is not null && EdgeTab(window, ToolWindowIds.Commit) is not null,
                $"Auto Hide left the Explorer shown {dock.IsShown(ToolWindowIds.Explorer)}, or it and Commit with no tab along the edge");

            Ui.Click(EdgeTab(window, ToolWindowIds.Explorer)!);
            Assert.True(dock.Peeked == dock[ToolWindowIds.Explorer] && HideButton(window, "Explorer") is null, "Over the editors the Explorer's header still offers Hide beside its pin");
            Ui.Click(dock.GetVisualDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) is "Dock" && b.IsEffectivelyVisible));
            Assert.True(dock.Peeked is null && dock.IsShown(ToolWindowIds.Explorer) && HideButton(window, "Explorer") is { } again && ToolTip.GetTip(again) is string pinned && pinned.StartsWith("Auto Hide", StringComparison.Ordinal),
                $"The pin over the editors left the Explorer over them {dock.Peeked?.Id}, docked {dock.IsShown(ToolWindowIds.Explorer)}");

            window.ApplySettings(new AppSettings());
            Ui.Settle();
            Assert.True(HideButton(window, "Explorer") is { } hide && ToolTip.GetTip(hide) is string plain && plain.StartsWith("Hide", StringComparison.Ordinal) && hide.Content is PathIcon { RenderTransform: null },
                $"Under stripe icons the Explorer's header offers {(HideButton(window, "Explorer") is { } shown ? ToolTip.GetTip(shown) : "nothing")}, not Hide");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>Cubicle names Explorer and Commit at its right top foot, Problems, Build, Run, Debug, Unit Tests, Terminal and
    /// Find at its one bottom place's, the open tab on its window's ground at the strip's top, the strip the
    /// frame's, its mark along its foot; the rest closed: one chosen from a right click beside the tabs, which lists the
    /// side's closed windows, and one opened by its action join their foot, one closed by its × leaves it, and Restore
    /// Default Layout names the theme's alone again.</summary>
    private void Under_Cubicle_a_places_foot_lists_the_windows_open_there_each_joining_as_it_opens_and_leaving_on_its_close()
    {
        MainWindow window = Open();
        try
        {
            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
            Ui.Settle();
            DockHost dock = window.DockHost;
            string[] named = [ToolWindowIds.Explorer, ToolWindowIds.Commit];
            string[] bottom = [ToolWindowIds.Problems, ToolWindowIds.Build, ToolWindowIds.Run, ToolWindowIds.Debug, ToolWindowIds.Tests, ToolWindowIds.Terminal, ToolWindowIds.Find];
            Assert.True(Footed(window, ToolAnchor.RightTop).SequenceEqual(named) && Footed(window, ToolAnchor.BottomLeft).SequenceEqual(bottom),
                $"Cubicle's right top foot names {string.Join(", ", Footed(window, ToolAnchor.RightTop))} and its bottom foot {string.Join(", ", Footed(window, ToolAnchor.BottomLeft))}, "
                + $"where it names {string.Join(", ", named)} and {string.Join(", ", bottom)}");

            Border strip = FootStrip(window, ToolWindowIds.Explorer);
            Border open = FootTabOf(window, ToolWindowIds.Explorer, ToolWindowIds.Explorer);
            Border band = strip.FindAncestorOfType<DockPanel>()!.Children.OfType<Border>().Single(b => b.Classes.Contains(StyleClasses.ToolFootBand));
            ChosenMark mark = open.GetVisualDescendants().OfType<ChosenMark>().Single();
            Assert.True(Ground(open) == Token(window, TokenKeys.Panel) && Ground(strip) == Token(window, TokenKeys.Frame) && Ground(band) == Token(window, TokenKeys.Frame)
                && Ground(FootTabOf(window, ToolWindowIds.Explorer, ToolWindowIds.Commit)) != Token(window, TokenKeys.Panel)
                && Math.Abs(Placed(window, open).Top - Placed(window, strip).Top) < 0.5 && !band.IsEffectivelyVisible
                && mark is { IsEffectivelyVisible: true, Side: Dock.Bottom },
                $"The Explorer's open tab at its foot stands on {Ground(open)} at {Placed(window, open)} in a strip on {Ground(strip)} at {Placed(window, strip)}, the band under it, whose room the panels' own takes, "
                + $"{(band.IsEffectivelyVisible ? $"at {Placed(window, band)}" : "hidden")}, its mark {(mark.IsEffectivelyVisible ? mark.Side.ToString() : "hidden")}, "
                + $"where the window's ground is {Token(window, TokenKeys.Panel)} and the frame's {Token(window, TokenKeys.Frame)}");

            Ui.RightClick(strip, new Point(strip.Bounds.Width - 4, strip.Bounds.Height / 2));
            string[] closed = [.. dock.Windows.Where(w => w is { Anchor: ToolAnchor.RightTop, IsClosed: true, Unserved: null }).OrderBy(w => w.Order).Select(w => w.Title.English)];
            MenuItem[] listed = [.. (dock.ClosedMenu?.Items.OfType<MenuItem>() ?? []).Take(closed.Length)];
            Assert.True(closed.Length > 0 && listed.Select(i => i.Header as string).SequenceEqual(closed),
                $"A right click beside the right place's tabs listed {string.Join(", ", listed.Select(i => i.Header))}, where its closed windows are {string.Join(", ", closed)}");
            string chosen = dock.Windows.Single(w => w.Anchor == ToolAnchor.RightTop && w.Title.English == (string)listed[0].Header!).Id;
            Ui.Click(listed[0]);
            Ui.Settle();
            Assert.True(dock.IsShown(chosen) && Footed(window, ToolAnchor.RightTop).SequenceEqual([.. named, chosen]),
                $"{chosen} chosen from the closed windows shows {dock.IsShown(chosen)}, the foot naming {string.Join(", ", Footed(window, ToolAnchor.RightTop))}");

            Ui.Click(CloseButton(window, dock[chosen].Title.English)!);
            Assert.True(!dock.IsShown(chosen) && Footed(window, ToolAnchor.RightTop).SequenceEqual(named),
                $"{chosen} closed by its × shows {dock.IsShown(chosen)}, the foot naming {string.Join(", ", Footed(window, ToolAnchor.RightTop))}");
            ToolWindow acted = dock.Windows.First(w => w is { Anchor: ToolAnchor.RightTop, IsClosed: true, Unserved: null, Action: not null });
            window.Actions.Run(acted.Action!);
            Ui.Settle();
            Assert.True(dock.IsShown(acted.Id) && Footed(window, ToolAnchor.RightTop).Contains(acted.Id),
                $"{acted.Id} opened by its action shows {dock.IsShown(acted.Id)}, the foot naming {string.Join(", ", Footed(window, ToolAnchor.RightTop))}");

            window.Actions.Run(AppActions.RestoreDefaultLayout);
            Ui.Settle();
            Assert.True(Footed(window, ToolAnchor.RightTop).SequenceEqual(named) && dock[acted.Id].IsClosed,
                $"Restore Default Layout left the right top foot naming {string.Join(", ", Footed(window, ToolAnchor.RightTop))}, {acted.Id} closed {dock[acted.Id].IsClosed}");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>Under Cubicle and Passenger's own theme alike, the tool window with the keys has its header on the chosen
    /// ground with the chosen mark along its top, and no other: the Explorer given them, then the editor.</summary>
    private void Under_Cubicle_and_Passengers_own_theme_the_tool_window_with_the_keys_is_marked_along_its_header()
    {
        MainWindow window = Open();
        try
        {
            foreach (SourcedTheme? look in (SourcedTheme?[])[SourcedTheme.BuiltIn("Cubicle"), null])
            {
                window.ApplySettings(window.Settings with { Look = look });
                window.DockHost.Show(ToolWindowIds.Problems);
                window.DockHost.Activate(ToolWindowIds.Explorer);
                Ui.Settle();
                string theme = look?.Name ?? CarriedThemes.Own;
                Assert.True(Marked(window, ToolWindowIds.Explorer) && !Marked(window, ToolWindowIds.Problems),
                    $"Under {theme} with the keys in the Explorer its header is marked {Marked(window, ToolWindowIds.Explorer)} and Problems' {Marked(window, ToolWindowIds.Problems)}");
                window.EditorArea.CodeEditor.Focus();
                Ui.Settle();
                Assert.False(Marked(window, ToolWindowIds.Explorer), $"Under {theme} with the keys in the editor the Explorer's header is still marked");
            }
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }

        static bool Marked(MainWindow window, string id) => window.DockHost[id].Content.GetVisualAncestors().OfType<DockPanel>().First(p => p.Classes.Contains(StyleClasses.ToolPane))
            .Children.OfType<Border>().First(b => b.Classes.Contains(StyleClasses.ToolHeader)) is { } header && Ground(header) == Token(window, TokenKeys.ToolHeaderActive) && header.GetVisualDescendants().OfType<ChosenMark>().Any(m => m is { IsEffectivelyVisible: true, Side: Dock.Top });
    }

    /// <summary>The windows the foot of a place showing one names, whole or listed by its Hidden Tool Windows, in their order.</summary>
    private static string[] Footed(MainWindow window, ToolAnchor place) =>
        [.. FootStrip(window, window.DockHost.Windows.Single(w => w is { IsShown: true, Mode: ToolMode.Docked } && w.Anchor == place).Id).GetVisualDescendants().OfType<Border>()
            .Where(t => t.Classes.Contains(StyleClasses.Tab) && t.Tag is string id && window.DockHost[id].Anchor == place).Select(t => (string)t.Tag!)];

    /// <summary>The colour a Border is drawn on, none where it is clear.</summary>
    private static Color? Ground(Border border) => border.Background is ISolidColorBrush { Color.A: > 0 } brush ? brush.Color : null;

    /// <summary>A token's colour in the window's theme as it stands.</summary>
    private static Color? Token(MainWindow window, string key) => window.TryFindResource(key, window.ActualThemeVariant, out object? found) && found is ISolidColorBrush brush ? brush.Color : null;

    /// <summary>A pane's × shown in the header naming a window; null for none.</summary>
    private static Button? CloseButton(MainWindow window, string title) =>
        window.DockHost.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == AppActions.CloseToolWindow && b.IsEffectivelyVisible
            && b.FindAncestorOfType<DockPanel>() is { } pane && pane.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Classes.Contains(StyleClasses.ToolTitle) && t.Text == title));

    /// <summary>Cubicle's right side shows the Explorer with more windows than its foot has room for: the foot fills its
    /// width, its tabs whole and the next cut at its end against Hidden Tool Windows; choosing each whole tab moves none, and
    /// one chosen from Hidden Tool Windows comes in, the one chosen before it staying. Auto Hide then names along the right
    /// edge what the foot had whole and no other, the rest behind the edge's Hidden Tool Windows, and the place docked again
    /// names at its foot what it did.</summary>
    private void Under_Cubicle_a_places_foot_fills_its_width_keeps_its_tabs_in_place_as_one_is_chosen_and_Auto_Hide_names_along_the_edge_what_it_named()
    {
        MainWindow window = Open();
        try
        {
            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
            Ui.Settle();
            DockHost dock = window.DockHost;
            // Each window of the side opened joins its foot, which then has no room for them all.
            foreach (ToolWindow closed in dock.Windows.Where(w => w is { Anchor: ToolAnchor.RightTop, IsClosed: true, Unserved: null }).ToList())
            {
                dock.Show(closed.Id);
            }
            dock.Show(ToolWindowIds.Explorer);
            Ui.Settle();
            string[] place = [.. dock.Windows.Where(w => w is { Anchor: ToolAnchor.RightTop, IsClosed: false, Unserved: null }).OrderBy(w => w.Order).Select(w => w.Id)];
            (string Id, double X)[] whole = WholeAtFoot(window, ToolWindowIds.Explorer);
            Border strip = FootStrip(window, ToolWindowIds.Explorer);
            Border cut = Assert.Single(strip.GetVisualDescendants().OfType<Border>(), t => t.Classes.Contains(StyleClasses.Tab) && t.Tag is string && Seen(t) is not null && !Whole(t));
            Button more = strip.GetVisualDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) is "Hidden Tool Windows" && Seen(b) is not null);
            double reached = Placed(window, cut).X + (cut.Clip?.Bounds.Width ?? Placed(window, cut).Width);
            Assert.True(whole.Length >= 2 && whole.Length < place.Length && Math.Abs(reached - Placed(window, more).X) < 1,
                $"Cubicle's right place's foot shows {string.Join(", ", whole.Select(w => w.Id))} whole of {place.Length}, its cut tab {cut.Tag} reaching {reached} where Hidden Tool Windows begins at {Placed(window, more).X}");

            string open = ToolWindowIds.Explorer;
            foreach ((string id, _) in whole)
            {
                Ui.Click(FootTabOf(window, open, id));
                open = id;
                (string Id, double X)[] now = WholeAtFoot(window, id);
                Assert.True(dock.IsShown(id) && now.SequenceEqual(whole),
                    $"Choosing {id} at the foot showed it {dock.IsShown(id)}, the foot's whole tabs {string.Join(", ", now)} where they stood {string.Join(", ", whole)}");
            }
            string last = whole[^1].Id;
            Ui.Click(more);
            string[] listed = [.. (dock.HiddenTabsMenu?.Items.OfType<MenuItem>() ?? []).Select(i => i.Header as string ?? "")];
            string[] notWhole = [.. place.Except(whole.Select(w => w.Id)).Select(id => dock[id].Title.English)];
            Assert.True(listed.Order().SequenceEqual(notWhole.Order()), $"Hidden Tool Windows lists {string.Join(", ", listed)}, where {string.Join(", ", notWhole)} are not whole at the foot");
            MenuItem chosen = dock.HiddenTabsMenu!.Items.OfType<MenuItem>().Last();
            string brought = place.Single(id => dock[id].Title.English == (string)chosen.Header!);
            Ui.Click(chosen);
            Ui.Settle();
            string[] after = [.. WholeAtFoot(window, brought).Select(w => w.Id)];
            Assert.True(dock.IsShown(brought) && after.Contains(brought) && after.Contains(last),
                $"{brought} chosen from Hidden Tool Windows shown {dock.IsShown(brought)}, the foot's whole tabs {string.Join(", ", after)}, {last}, chosen before it, among them {after.Contains(last)}");

            Ui.Click(HideButton(window, dock[brought].Title.English)!);
            Ui.Settle();
            ToolWindow[] edged = [.. EdgeTabs(window).Where(t => Whole(t)).Select(t => dock[(string)t.Tag!]).Where(w => w.Anchor == ToolAnchor.RightTop)];
            Assert.True(!dock.IsShown(brought) && edged.Select(w => w.Id).SequenceEqual(place.Where(after.Contains)),
                $"Auto Hide left {brought} shown {dock.IsShown(brought)}, the right edge naming {string.Join(", ", edged.Select(w => w.Id))} where the foot had {string.Join(", ", after)} whole");
            Button edgeMore = EdgeTabs(window).First(t => Equals(t.Tag, brought)).FindAncestorOfType<Panel>()!.Children.OfType<Button>().Single();
            Ui.Click(edgeMore);
            string[] edgeListed = [.. (dock.HiddenTabsMenu?.Items.OfType<MenuItem>() ?? []).Select(i => i.Header as string ?? "")];
            dock.HiddenTabsMenu?.Close();
            Assert.True(edgeListed.Order().SequenceEqual(place.Except(after).Select(id => dock[id].Title.English).Order()),
                $"The edge's Hidden Tool Windows lists {string.Join(", ", edgeListed)}, where the rest of the place is {string.Join(", ", place.Except(after))}");

            Ui.Click(EdgeTab(window, brought)!);
            Ui.Click(dock.GetVisualDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) is "Dock" && b.IsEffectivelyVisible));
            string[] back = [.. WholeAtFoot(window, brought).Select(w => w.Id)];
            Assert.True(dock.IsShown(brought) && back.SequenceEqual(after), $"Docked again, the foot has {string.Join(", ", back)} whole, where it had {string.Join(", ", after)}");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>Under Cubicle, Problems moved by hand to the bottom right and hidden there while Build shows at the bottom
    /// left: Problems is named at the end of Build's foot, the frame's foot standing no row of its own; its tab opens it over
    /// the editors above Build, the tab still whole beneath it, and Dock puts it back in its place.</summary>
    private void Under_Cubicle_a_bottom_place_showing_none_is_named_at_the_other_bottom_places_foot_never_in_a_row_of_the_edge()
    {
        MainWindow window = Open();
        try
        {
            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
            Ui.Settle();
            DockHost dock = window.DockHost;
            dock.Move(dock[ToolWindowIds.Problems], ToolAnchor.BottomRight);
            dock.Show(ToolWindowIds.Build);
            dock.Show(ToolWindowIds.Problems);
            Ui.Settle();
            Rect frame = Placed(window, dock);
            Rect build = Placed(window, dock[ToolWindowIds.Build].Content);
            dock.Hide(ToolWindowIds.Problems);
            Ui.Settle();
            Border? problems = FootStrip(window, ToolWindowIds.Build).GetVisualDescendants().OfType<Border>().FirstOrDefault(t => Equals(t.Tag, ToolWindowIds.Problems) && Seen(t) is not null);
            Rect strip = Placed(window, FootStrip(window, ToolWindowIds.Build));
            Assert.True(problems is not null && EdgeTab(window, ToolWindowIds.Problems) is null && Math.Abs(Placed(window, problems).Right - strip.Right) < 40
                && Math.Abs(Placed(window, dock[ToolWindowIds.Build].Content).Bottom - build.Bottom) < 1 && Placed(window, FootStrip(window, ToolWindowIds.Build).FindAncestorOfType<DockPanel>()!).Bottom >= frame.Bottom - Panels.GetGap(dock) - 1,
                $"Problems hidden is named {(problems is null ? "nowhere at Build's foot" : $"at {Placed(window, problems)} in Build's foot at {strip}")}, "
                + $"along the frame's edge {EdgeTab(window, ToolWindowIds.Problems) is not null}, Build's view ending at {Placed(window, dock[ToolWindowIds.Build].Content).Bottom} where it ended at {build.Bottom}");
            Ui.Click(problems!);
            Ui.Click(problems!);
            Assert.True(dock.Peeked is null, $"A second click on Problems' tab at Build's foot left {dock.Peeked?.Id} over the editors, where it puts it away as an edge tab does");
            Ui.Click(problems!);
            Rect over = Placed(window, dock[ToolWindowIds.Problems].Content);
            Assert.True(dock.Peeked == dock[ToolWindowIds.Problems] && over.Bottom <= Placed(window, dock[ToolWindowIds.Build].Content).Top && Whole(problems!),
                $"Problems' tab at Build's foot opened {dock.Peeked?.Id} over the editors, at {over}, not above Build at {Placed(window, dock[ToolWindowIds.Build].Content)}, "
                + $"its tab {(Whole(problems!) ? "whole" : "covered")}");
            Ui.Click(dock.GetVisualDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) is "Dock" && b.IsEffectivelyVisible));
            Assert.True(dock.IsShown(ToolWindowIds.Problems) && Header(window, "Problems") is not null && FootStrip(window, ToolWindowIds.Build).GetVisualDescendants().OfType<Border>().All(t => !Equals(t.Tag, ToolWindowIds.Problems) || Seen(t) is null),
                "Problems docked again from over the editors is not in its place, or still named at Build's foot");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>A layout kept as Cubicle's default once had it, Problems open at the bottom right beside Build, placed and
    /// opened by no one's hand: the next start stands so, as a theme's default is never laid over a kept layout, and Restore
    /// Default Layout lays Cubicle's bottom as one place, Problems open across its whole width, Build a tab at its foot
    /// (#3280).</summary>
    private void Under_Cubicle_a_layout_kept_with_Problems_beside_Build_stands_so_and_Restore_Default_Layout_lays_the_bottom_as_one_place()
    {
        string state = TestFolders.Create("arrangement-kept-");
        try
        {
            MainWindow window = Keeping(state);
            try
            {
                window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
                window.DockHost.Move(window.DockHost[ToolWindowIds.Problems], ToolAnchor.BottomRight);
                window.DockHost.Show(ToolWindowIds.Problems);
                window.DockHost.Show(ToolWindowIds.Build);
                Ui.Settle();
            }
            finally
            {
                window.Close();
                Ui.Settle();
            }
            string kept = Path.Combine(state, "layout.json");
            JsonNode layout = JsonNode.Parse(File.ReadAllText(kept))!;
            JsonObject problems = layout["windows"]![ToolWindowIds.Problems]!.AsObject();
            (problems["placedByHand"], problems["openedByHand"]) = (false, false);
            File.WriteAllText(kept, layout.ToJsonString());

            MainWindow again = Keeping(state);
            try
            {
                DockHost dock = again.DockHost;
                Assert.True(dock[ToolWindowIds.Problems] is { Anchor: ToolAnchor.BottomRight, IsShown: true } && dock[ToolWindowIds.Build] is { Anchor: ToolAnchor.BottomLeft, IsShown: true },
                    $"A layout kept with Problems open beside Build starts with Problems {(dock.IsShown(ToolWindowIds.Problems) ? "open" : "hidden")} in {dock[ToolWindowIds.Problems].Anchor} "
                    + $"and Build {(dock.IsShown(ToolWindowIds.Build) ? "open" : "hidden")} in {dock[ToolWindowIds.Build].Anchor}: Cubicle's default was laid over the person's layout");
                Assert.True(again.Perform(AppActions.RestoreDefaultLayout), "Restore Default Layout was refused");
                Ui.Settle();
                Assert.True(dock[ToolWindowIds.Problems] is { Anchor: ToolAnchor.BottomLeft, IsShown: true } && !dock.IsShown(ToolWindowIds.Build)
                    && AcrossTheBottom(again, ToolWindowIds.Problems) && FootTabOf(again, ToolWindowIds.Problems, ToolWindowIds.Build) is { } tab && Seen(tab) is not null,
                    $"Restore Default Layout left Problems {(dock.IsShown(ToolWindowIds.Problems) ? "open" : "hidden")} in {dock[ToolWindowIds.Problems].Anchor} and Build "
                    + $"{(dock.IsShown(ToolWindowIds.Build) ? $"open {Placed(again, BottomOf(again, ToolWindowIds.Build)).Width:0.#} wide" : "hidden")}, where Cubicle's bottom is one place, "
                    + "Problems open across it and Build a tab at its foot");
            }
            finally
            {
                again.ApplySettings(new AppSettings());
                again.Close();
            }
        }
        finally
        {
            Themes.Apply(Application.Current!, null, null);
            TestFolders.Delete(state);
        }
    }

    /// <summary>What stands as the Explorer is dragged: where from and to, the places showing a window of their own, those
    /// naming one hidden (by an edge tab under titled tabs, else by its stripe icon), whether the one dragged leaves a
    /// window beside it that opens among the editors, and whether the layout is the wide one.</summary>
    private readonly record struct Landing(ToolAnchor From, ToolAnchor To, ToolAnchor[] Open, ToolAnchor[] Named, bool Leaves = false, bool Wide = false);

    /// <summary>A window held over a place is outlined where it stands once let go there, the areas open or closed, whole or
    /// split, the sides the frame's whole height or over the bottom, under titled tabs with room between the panels and under
    /// stripe icons with none, the stripes and the edges' tabs standing before it lands, after, both or neither.</summary>
    private void A_window_dragged_to_a_place_is_outlined_where_it_lands_with_room_between_the_panels_or_none()
    {
        ToolAnchor[] none = [];
        List<Landing> landings =
        [
            new(ToolAnchor.RightTop, ToolAnchor.BottomLeft, [ToolAnchor.BottomLeft], none), new(ToolAnchor.RightTop, ToolAnchor.BottomRight, [ToolAnchor.BottomLeft, ToolAnchor.BottomRight], none),
            new(ToolAnchor.RightTop, ToolAnchor.LeftTop, [ToolAnchor.BottomLeft], none), new(ToolAnchor.LeftTop, ToolAnchor.RightBottom, [ToolAnchor.RightTop, ToolAnchor.BottomLeft], none),
            new(ToolAnchor.LeftTop, ToolAnchor.RightTop, [ToolAnchor.RightTop, ToolAnchor.RightBottom, ToolAnchor.BottomLeft], none),
            // The strip of the place's other half stays, but the foot's, whose tabs the place opened names; it stands once that one closes.
            new(ToolAnchor.RightTop, ToolAnchor.LeftTop, none, [ToolAnchor.LeftBottom]), new(ToolAnchor.LeftTop, ToolAnchor.BottomRight, none, [ToolAnchor.BottomLeft]),
            new(ToolAnchor.BottomLeft, ToolAnchor.RightBottom, none, [ToolAnchor.BottomRight]),
            new(ToolAnchor.RightTop, ToolAnchor.BottomLeft, none, [ToolAnchor.BottomLeft], Wide: true), new(ToolAnchor.LeftTop, ToolAnchor.BottomRight, none, none, Leaves: true, Wide: true),
        ];
        foreach (ToolAnchor to in Enum.GetValues<ToolAnchor>())
        {
            ToolAnchor from = to is ToolAnchor.RightTop or ToolAnchor.RightBottom or ToolAnchor.BottomRight ? ToolAnchor.LeftTop : ToolAnchor.RightTop;
            // A strip that closes as its place opens, and one that opens as the place left closes.
            landings.AddRange([new(from, to, none, [to]), new(from, to, none, none, Leaves: true)]);
        }
        MainWindow window = Open();
        try
        {
            List<string> astray = [];
            foreach (string? look in (string?[])["Cubicle", null])
            {
                window.ApplySettings(window.Settings with { Look = look is null ? null : SourcedTheme.BuiltIn(look) });
                Ui.Settle();
                Assert.True(Panels.GetGap(window.DockHost) > 0 == look is not null, $"{look ?? "Passenger's own theme"} gives {Panels.GetGap(window.DockHost)} between its panels");
                foreach (Landing landing in landings)
                {
                    if (Outlined(window, landing) is { } wrong)
                    {
                        astray.Add($"under {look ?? "Passenger's own theme"}{(window.DockHost.IsWide ? " in the wide layout" : string.Empty)} with {Listed(landing.Open)} open "
                            + $"and {Listed(landing.Named)} naming a hidden window, {wrong}");
                    }
                }
            }
            Assert.True(astray.Count == 0, $"A window dragged is outlined where it does not land:\n{string.Join('\n', astray)}");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }

        static string Listed(ToolAnchor[] places) => places.Length == 0 ? "no other place" : string.Join(" and ", places);
    }

    /// <summary>What is wrong with the outline of the Explorer dragged from one place to another by its header; null where it
    /// is the place it lands in.</summary>
    private static string? Outlined(MainWindow window, Landing landing)
    {
        (ToolAnchor from, ToolAnchor to, ToolAnchor[] open, ToolAnchor[] named, bool leaves, bool wide) = landing;
        DockHost dock = window.DockHost;
        dock.Wide = wide ? WideLayout.Always : WideLayout.Never;
        // Every other window is closed, at the far side from where the Explorer starts, so its stripe folds as it leaves.
        ToolAnchor rest = from == ToolAnchor.LeftTop ? ToolAnchor.RightTop : ToolAnchor.LeftTop;
        Dictionary<string, DockedWindow> placed = dock.Windows.Select((shut, order) => (shut.Id, order)).ToDictionary(shut => shut.Id, shut => new DockedWindow(rest, shut.order, false) { Closed = true });
        foreach ((ToolAnchor place, string id) in open.Zip((string[])[ToolWindowIds.Problems, ToolWindowIds.Build, ToolWindowIds.Bookmarks]))
        {
            placed[id] = new DockedWindow(place, 0, true);
        }
        foreach (ToolAnchor place in named)
        {
            placed[ToolWindowIds.Structure] = new DockedWindow(place, 1, false);
        }
        if (leaves)
        {
            placed[ToolWindowIds.Structure] = new DockedWindow(from, 1, false) { Mode = ToolMode.Editor };
        }
        placed[ToolWindowIds.Explorer] = new DockedWindow(from, 0, true);
        dock.Apply(dock.Capture() with { Windows = placed });
        Ui.Settle();
        Rect frame = Placed(window, dock);
        Rect editors = Placed(window, window.EditorArea);
        Rect across = wide ? editors : frame;
        Point at = to switch
        {
            ToolAnchor.BottomLeft => new Point(across.X + across.Width * 0.3, frame.Y + frame.Height * 0.85),
            ToolAnchor.BottomRight => new Point(across.X + across.Width * 0.7, frame.Y + frame.Height * 0.85),
            ToolAnchor.LeftTop or ToolAnchor.LeftBottom => new Point(editors.X + 40, frame.Y + frame.Height * (to == ToolAnchor.LeftTop ? 0.2 : 0.6)),
            _ => new Point((open.Contains(ToolAnchor.RightTop) ? editors.Right + frame.Right : 2 * editors.Right - 80) / 2, frame.Y + frame.Height * (to == ToolAnchor.RightTop ? 0.2 : 0.6)),
        };
        Rect outline = default;
        Ui.DragHeld(window, Ui.Centre(Header(window, dock[ToolWindowIds.Explorer].Title.English)!, window), at, () =>
        {
            if (dock.GetVisualDescendants().OfType<DropOverlay>().SingleOrDefault(lit => lit.IsVisible) is { } lit)
            {
                outline = Placed(window, lit.Children.OfType<Border>().Single()).Inflate(2);
            }
        });
        Rect landed = Placed(window, BottomOf(window, ToolWindowIds.Explorer));
        bool fits = Math.Abs(outline.Left - landed.Left) <= 1 && Math.Abs(outline.Top - landed.Top) <= 1
            && Math.Abs(outline.Right - landed.Right) <= 1 && Math.Abs(outline.Bottom - landed.Bottom) <= 1;
        return fits && dock[ToolWindowIds.Explorer].Anchor == to ? null
            : $"the Explorer dragged from {from}{(leaves ? ", which names a window of the editors' then," : string.Empty)} to {to} was outlined at {outline} and landed in {dock[ToolWindowIds.Explorer].Anchor} at {landed}";
    }

    /// <summary>The place a docked window shows in, a pane of its side's area.</summary>
    private static DockPanel BottomOf(MainWindow window, string id) =>
        window.DockHost[id].Content.GetVisualAncestors().OfType<DockPanel>().First(p => p.Classes.Contains(StyleClasses.ToolPane));

    /// <summary>Whether a window docked at the bottom has the bottom's whole width, no other place standing beside it.</summary>
    private static bool AcrossTheBottom(MainWindow window, string id) =>
        BottomOf(window, id) is { } place && place.GetVisualParent() is Grid area && Math.Abs(place.Bounds.Width - area.Bounds.Width) < 1;

    /// <summary>The titled tabs strip at the foot of the place showing a window.</summary>
    private static Border FootStrip(MainWindow window, string shown) =>
        window.DockHost[shown].Content.GetVisualAncestors().OfType<DockPanel>().First(p => p.Classes.Contains(StyleClasses.ToolPane))
            .GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.ToolTabStrip));

    /// <summary>A window's tab at the foot of the place showing another.</summary>
    private static Border FootTabOf(MainWindow window, string shown, string id) =>
        FootStrip(window, shown).GetVisualDescendants().OfType<Border>().Single(t => t.Classes.Contains(StyleClasses.Tab) && Equals(t.Tag, id));

    /// <summary>The tabs whole at the foot of the place showing a window, in their order, each with where it stands.</summary>
    private static (string Id, double X)[] WholeAtFoot(MainWindow window, string shown) =>
        [.. FootStrip(window, shown).GetVisualDescendants().OfType<Border>().Where(t => t.Classes.Contains(StyleClasses.Tab) && t.Tag is string && Whole(t))
            .Select(t => ((string)t.Tag!, Placed(window, t).X)).OrderBy(t => t.Item2)];

    /// <summary>Whether a person sees all of a control, nothing clipping it.</summary>
    private static bool Whole(Control control) => control.Clip is null && Seen(control) is { } part && TopLevel.GetTopLevel(control) is { } top && part == Placed(top, control);

    /// <summary>A pane's Hide (Auto Hide under titled tabs) shown in the header naming a window; null for none.</summary>
    private static Button? HideButton(MainWindow window, string title) =>
        window.DockHost.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == AppActions.HideToolWindow && b.IsEffectivelyVisible
            && b.FindAncestorOfType<DockPanel>() is { } pane && pane.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Classes.Contains(StyleClasses.ToolTitle) && t.Text == title));

    private void A_theme_choosing_either_look_gets_that_look_whole()
    {
        string icons = Kept("""{"toolWindows": "icons"}""");
        MainWindow window = Open();
        try
        {
            window.DockHost.Show(ToolWindowIds.Build);
            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
            Ui.Settle();
            Assert.True(window.DockHost.TitledTabs && StripeButtons(window).Length == 0 && FootTabs(window).Length > 0 && EdgeTabs(window).Length > 0 && Unnamed(window).Length == 0,
                $"Cubicle, choosing titled tabs, shows {StripeButtons(window).Length} stripe icons, {FootTabs(window).Length} tabs at places' feet, {EdgeTabs(window).Length} along the edges, "
                + $"{string.Join(", ", Unnamed(window))} named by nothing");

            window.ApplySettings(window.Settings with { Look = new SourcedTheme(ThemeSource.Added.Name, icons) });
            Ui.Settle();
            Assert.True(!window.DockHost.TitledTabs && Iconless(window).Length == 0 && ToolTabs(window).Length == 0,
                $"A theme choosing icons leaves {string.Join(", ", Iconless(window))} without stripe icons and {ToolTabs(window).Length} tabs naming windows");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>Passenger's own theme and each it carries chosen in turn, the default layout each lays: every window is
    /// named but those it closes, and no edge of the frame stands for a window whose place shows one, so the Dependency Map,
    /// among the editors at first, is closed as Cubicle closes the windows it leaves, or a tab at its place's foot beside
    /// Build, never a row of its own under the open bottom places.</summary>
    private void Each_carried_themes_default_layout_names_every_window_and_stands_no_edge_for_one_of_an_open_place()
    {
        MainWindow window = Open();
        try
        {
            DockHost dock = window.DockHost;
            foreach (SourcedTheme? look in (SourcedTheme?[])[null, .. CarriedThemes.BuiltInNames.Select(SourcedTheme.BuiltIn)])
            {
                window.ApplySettings(window.Settings with { Look = look });
                Ui.Settle();
                string theme = look?.Name ?? CarriedThemes.Own;
                ToolWindow map = dock[ToolWindowIds.DependencyMap];
                Assert.True(map is { Mode: ToolMode.Editor, IsShown: false }, $"Under {theme} the Dependency Map starts {map.Mode}, shown {map.IsShown}, where it starts among the editors, closed");
                string[] beside = [.. EdgeTabs(window).Select(t => dock[(string)t.Tag!])
                    .Where(w => dock.Windows.Any(o => o.Anchor == w.Anchor && o is { IsShown: true, Mode: ToolMode.Docked })).Select(w => $"{w.Id} ({w.Anchor})")];
                string[] unnamed = dock.TitledTabs ? Unnamed(window) : Iconless(window);
                Assert.True(beside.Length == 0 && unnamed.Length == 0,
                    $"Under {theme}'s default layout the frame's edges name {(beside.Length == 0 ? "no window" : string.Join(", ", beside))} of a place showing a window, "
                    + $"each a row of its own beside that place's tabs, and {(unnamed.Length == 0 ? "none" : string.Join(", ", unnamed))} named by nothing");
                Assert.True(!dock.TitledTabs || (map.IsClosed ? dock.Default().Windows[ToolWindowIds.DependencyMap].Closed : FootTabs(window).Any(t => Equals(t.Tag, ToolWindowIds.DependencyMap))),
                    $"Under {theme}'s titled tabs the Dependency Map, closed {map.IsClosed}, is not among its place's tabs at the foot, where Build stands open beside it, nor closed as the theme closes it");
            }
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    private void A_theme_chosen_moves_each_window_still_where_the_theme_before_put_it_and_keeps_the_one_the_person_moved()
    {
        MainWindow window = Open();
        try
        {
            DockHost dock = window.DockHost;
            dock.Move(dock[ToolWindowIds.Terminal], ToolAnchor.RightBottom);
            dock.Show(ToolWindowIds.Run);
            Ui.Settle();
            DockLayout passengers = dock.Default();

            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
            Ui.Settle();
            DockLayout cubicles = dock.Default();
            string[] astray = [.. Astray(dock, cubicles, ToolWindowIds.Terminal)];
            Assert.True(astray.Length == 0 && dock[ToolWindowIds.Explorer] is { Anchor: ToolAnchor.RightTop, IsShown: true },
                $"Cubicle chosen left {string.Join(", ", astray)} where Cubicle does not put them, the Explorer in {dock[ToolWindowIds.Explorer].Anchor}");
            Assert.True(dock[ToolWindowIds.Terminal].Anchor == ToolAnchor.RightBottom && dock.IsShown(ToolWindowIds.Run) && !dock.IsShown(ToolWindowIds.Problems),
                $"Cubicle took the Terminal the person moved to {dock[ToolWindowIds.Terminal].Anchor}, or Run they opened shown {dock.IsShown(ToolWindowIds.Run)} lost its place to Problems, which Cubicle opens there");
            DockLayout kept = dock.Capture();
            Assert.True((kept.RightWidth, kept.BottomHeight) == (cubicles.RightWidth, cubicles.BottomHeight),
                $"The areas nobody resized stand {kept.RightWidth} wide and {kept.BottomHeight} high, where Cubicle gives {cubicles.RightWidth} and {cubicles.BottomHeight}");

            window.ApplySettings(window.Settings with { Look = null });
            Ui.Settle();
            astray = [.. Astray(dock, passengers, ToolWindowIds.Terminal)];
            Assert.True(astray.Length == 0 && dock[ToolWindowIds.Explorer].Anchor == ToolAnchor.LeftTop && dock[ToolWindowIds.Terminal].Anchor == ToolAnchor.RightBottom && dock.IsShown(ToolWindowIds.Run),
                $"Passenger's own theme chosen again left {string.Join(", ", astray)} where Cubicle put them, the Terminal the person moved in {dock[ToolWindowIds.Terminal].Anchor}, Run shown {dock.IsShown(ToolWindowIds.Run)}");
        }
        finally
        {
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>The windows serving the folder, but those named, that do not stand docked in the place a default layout gives
    /// them.</summary>
    private static IEnumerable<string> Astray(DockHost dock, DockLayout layout, params string[] but) =>
        dock.Windows.Where(w => w.Unserved is null && !but.Contains(w.Id) && (w.Anchor, w.Mode) != (layout.Windows[w.Id].Anchor, layout.Windows[w.Id].Mode)).Select(w => $"{w.Id} in {w.Anchor}");

    /// <summary>The windows on the stripes (closed off them by none, serving the folder) with no stripe icon, shown or behind
    /// More.</summary>
    private static string[] Iconless(MainWindow window) =>
        [.. window.DockHost.Windows.Where(w => w is { IsClosed: false, Unserved: null } && StripeButton(window, w.Id) is not { IsEffectivelyVisible: true } && !(StripeButton(window, w.Id) is { } hidden && hidden.FindAncestorOfType<Border>() is { IsEffectivelyVisible: true }))
            .Select(w => w.Id)];

    /// <summary>The stripe icons a person sees.</summary>
    private static ToggleButton[] StripeButtons(MainWindow window) =>
        [.. window.DockHost.GetVisualDescendants().OfType<ToggleButton>().Where(b => b.Tag is string && b.IsEffectivelyVisible)];

    /// <summary>The windows docked or among the editors named by nothing a person sees: no tab along an edge or at a
    /// place's foot (whole, or listed by its strip's last button for want of room), no header, and for one among the
    /// editors no editor tab; those closed, or serving nothing in the folder, are left out.</summary>
    private static string[] Unnamed(MainWindow window) =>
        [.. window.DockHost.Windows.Where(w => !w.IsClosed && w is { Mode: ToolMode.Docked or ToolMode.Editor, Unserved: null } && EdgeTab(window, w.Id) is null
            && !FootTabs(window).Any(t => Equals(t.Tag, w.Id))
            && !(w.IsShown && (w.Mode == ToolMode.Docked ? Header(window, w.Title.English) is not null : EditorTab(window, w.Title.English) is not null))).Select(w => w.Id)];

    /// <summary>A shown pane's header naming a window by its title.</summary>
    private static TextBlock? Header(MainWindow window, string title) =>
        window.DockHost.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Classes.Contains(StyleClasses.ToolTitle) && t.Text == title && t.IsEffectivelyVisible);

    /// <summary>The tabs along the frame's edges.</summary>
    private static Border[] EdgeTabs(MainWindow window) =>
        [.. ToolTabs(window).Where(t => t.FindAncestorOfType<Border>() is { } edge && edge.GetVisualAncestors().Prepend(edge).OfType<Border>().Any(b => b.Classes.Contains(StyleClasses.EdgeTabs)))];

    private static Border? EdgeTab(MainWindow window, string id) => EdgeTabs(window).FirstOrDefault(t => Equals(t.Tag, id));

    /// <summary>The tabs at the places' feet a person sees, each whole: one with no room is in none.</summary>
    private static Border[] FootTabs(MainWindow window) =>
        [.. ToolTabs(window).Where(t => t.GetVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains(StyleClasses.ToolTabStrip)))];

    private static Border? FootTab(MainWindow window, string id) => FootTabs(window).FirstOrDefault(t => Equals(t.Tag, id) && Seen(t) is not null);

    /// <summary>The part of a control a person sees inside what clips it, in the window's coordinates; null for none.</summary>
    private static Rect? Seen(Control control)
    {
        if (TopLevel.GetTopLevel(control) is not { } top)
        {
            return null;
        }
        Rect part = Placed(top, control);
        foreach (Visual clip in control.GetVisualAncestors().Where(a => a.ClipToBounds))
        {
            part = part.Intersect(Placed(top, clip));
        }
        return part.Width >= 1 && part.Height >= 1 ? part : null;
    }

    private static Border[] ToolTabs(MainWindow window) =>
        [.. window.DockHost.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains(StyleClasses.Tab) && b.Tag is string && b.IsEffectivelyVisible)];

    private static Border ToolTab(MainWindow window, string id) => ToolTabs(window).Single(t => Equals(t.Tag, id));

    /// <summary>A theme kept as one a person added, its layout as given; its name.</summary>
    private static string Kept(string layout)
    {
        string name = $"Arranged {Guid.NewGuid():N}";
        string json = $$$"""{"format": 1, "name": "{{{name}}}", "layout": {{{layout}}} }""";
        Assert.Null(KeptThemes.Keep(ThemeSource.Added, false, name, Encoding.UTF8.GetBytes(json)));
        return name;
    }

    private MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder);
        foreach (string name in (string[])["One.cs", "Two.cs", "Three.cs"])
        {
            window.OpenFile(Path.Combine(folder, name));
        }
        Ui.Settle();
        return window;
    }

    private static Border[] Tabs(EditorGroup group) =>
        [.. group.TabStrip.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains(StyleClasses.Tab) && b.IsEffectivelyVisible)];

    private static Border Tab(EditorGroup group, string name) =>
        Tabs(group).Single(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == name));

    private static Rect Placed(Visual within, Visual control) => new(control.TranslatePoint(default, within) ?? default, control.Bounds.Size);
}
