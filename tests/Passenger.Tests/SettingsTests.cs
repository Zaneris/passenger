using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.TestTables;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Settings: a search narrows the pages to those with an option whose words match and shows only those options;
/// a change is in force the moment it is applied, in every editor (one a split makes later too), a window that keeps its
/// settings opens on them again, and another Passenger's change to them is followed even where the watcher lost it.</summary>
[AboutMacOS]
public sealed class SettingsTests : IDisposable
{
    /// <summary>Settings previews a change in every window and editor and applies it to the next window too, the font the
    /// size actions and the zoom wheel it turns on change as well, and a close unapplied or Cancel puts back the last
    /// apply, as one flow, each step the check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void Settings_previews_applies_and_cancels_each_change_where_a_person_sees_it()
    {
        Flow.StepApart<SettingsTests>("visual edits preview without saving and cancel restores the last apply", t => t.Visual_edits_preview_without_saving_and_cancel_restores_the_last_apply());
        Flow.StepApart<SettingsTests>("a pages restore defaults puts back the settings its rows show and greys while none differs", t => t.A_pages_Restore_Defaults_puts_back_the_settings_its_rows_show_and_greys_while_none_differs());
        Flow.StepApart<SettingsTests>("preview overlays other windows and external changes without undoing them on close", t => t.Preview_overlays_other_windows_and_external_changes_without_undoing_them_on_close());
        Flow.StepApart<SettingsTests>("soft wrap and the terminals size and cursor show as changed in settings and go back as it closes unapplied", t => t.Soft_wrap_and_the_terminals_size_and_cursor_show_as_changed_in_settings_and_go_back_as_it_closes_unapplied());
        Flow.StepApart<SettingsTests>("a change reaches every editor and the next window opens on it", t => t.A_change_reaches_every_editor_and_the_next_window_opens_on_it());
        Flow.StepApart<SettingsTests>("the font size actions and the zoom wheel change the editor's font the consoles follow it until given their own and the next window opens on both", t => t.The_font_size_actions_and_the_zoom_wheel_change_the_editors_font_the_consoles_follow_it_until_given_their_own_and_the_next_window_opens_on_both());
        Flow.StepApart<SettingsTests>("terminal preferences apply to the view and are kept for the next window", t => t.Terminal_preferences_apply_to_the_view_and_are_kept_for_the_next_window());
        Flow.StepApart<SettingsTests>("the language chosen is in force at once and the words shown follow it in place", t => t.The_language_chosen_is_in_force_at_once_and_the_words_shown_follow_it_in_place());
        Flow.StepApart<SettingsTests>("a tool windows and a dialogs drop-downs say their choices in the language put in force closed and open", t => t.A_tool_windows_and_a_dialogs_drop_downs_say_their_choices_in_the_language_put_in_force_closed_and_open());
    }

    /// <summary>A monospaced font installed beside the carried one is the code font everywhere once chosen, a
    /// proportional one refused, and the terminal's shows as chosen until Settings closes unapplied, as one flow of the
    /// steps that need such a font.</summary>
    [AvaloniaFact]
    public void A_monospaced_font_installed_is_chosen_as_the_code_and_terminal_font()
    {
        IReadOnlyList<string> installed = Ui.Await(CodeFonts.InstalledAsync(), "the installed monospaced fonts");
        Assert.SkipWhen(installed.Count == 0, "No monospaced font is installed beside the one Passenger carries");
        MainWindow window = Open();
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("a terminal font shows as chosen until settings closes unapplied and same as the editor follows the editors font",
                () => A_terminal_font_shows_as_chosen_until_settings_closes_unapplied_and_same_as_the_editor_follows_the_editors_font(window, installed[0], defaults));
            Flow.Step("the editor font family chosen in settings is the code font everywhere and a proportional one is refused",
                () => The_editor_font_family_chosen_in_settings_is_the_code_font_everywhere_and_a_proportional_one_is_refused(window, installed, defaults));
        }
        finally
        {
            window.ApplySettings(defaults);
            window.Close();
        }
    }

    /// <summary>The display scale reaches every window and popup and stays usable however it was kept, and old terminal
    /// settings or a font no longer there keep a usable default, as one flow.</summary>
    [AvaloniaFact]
    public void The_display_scale_chosen_in_Settings_holds_in_every_window()
    {
        Flow.StepApart<SettingsTests>("display scale applies to open windows and popups and is kept", t => t.Display_scale_applies_to_open_windows_and_popups_and_is_kept());
        MainWindow window = Open();
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("a display scale is chosen from a list that closes and every window holds its layout and its screen at each",
                () => A_display_scale_is_chosen_from_a_list_that_closes_and_every_window_holds_its_layout_and_its_screen_at_each(window, defaults));
            Flow.Step("display scale outside its range still opens usable settings (0, 0.75)",
                () => Display_scale_outside_its_range_still_opens_usable_settings(window, 0, Declared.LeastDisplayScale, defaults));
            Flow.Step("display scale outside its range still opens usable settings (10, 3)",
                () => Display_scale_outside_its_range_still_opens_usable_settings(window, 10, 3, defaults));
        }
        finally
        {
            window.ApplySettings(defaults);
            window.Close();
        }
        Flow.StepApart<SettingsTests>("old terminal settings and an unavailable font keep a usable default", t => t.Old_terminal_settings_and_an_unavailable_font_keep_a_usable_default());
    }

    /// <summary>settings.json changed outside the window is followed however the watcher heard it, the window's own
    /// change is not read back, and the keymap, the browser and the shell kept are the ones run, as one flow, each step
    /// in an instance of its own.</summary>
    [AvaloniaFact]
    public void Settings_json_and_the_keymap_follow_whatever_changed_them()
    {
        Flow.StepApart<SettingsTests>("a change to settings json the watcher lost is followed as it overflows and as the window comes in front", t => t.A_change_to_settings_json_the_watcher_lost_is_followed_as_it_overflows_and_as_the_window_comes_in_front());
        Flow.StepApart<SettingsTests>("the windows own change to settings json is not read back as the window comes in front", t => t.The_windows_own_change_to_settings_json_is_not_read_back_as_the_window_comes_in_front());
        Flow.StepApart<SettingsTests>("a file its owner writes is told as moved by no look whenever it comes", t => t.A_file_its_owner_writes_is_told_as_moved_by_no_look_whenever_it_comes());
        Flow.StepApart<SettingsTests>("a change to settings json kept as a link is followed each time the window comes in front", t => t.A_change_to_settings_json_kept_as_a_link_is_followed_each_time_the_window_comes_in_front());
        Flow.StepApart<SettingsTests>("a shortcut set in the keymap runs its action and one taken from another action leaves it", t => t.A_shortcut_set_in_the_keymap_runs_its_action_and_one_taken_from_another_action_leaves_it());
        Flow.StepApart<SettingsTests>("a shortcut kept under an actions former id stays reset once reset and read again", t => t.A_shortcut_kept_under_an_actions_former_id_stays_reset_once_reset_and_read_again());
        Flow.StepApart<SettingsTests>("a shell path naming no program is refused in settings and a terminal tab met with it says why", t => t.A_shell_path_naming_no_program_is_refused_in_settings_and_a_terminal_tab_met_with_it_says_why());
        Flow.StepApart<SettingsTests>("the browser kept for debugging and line numbers kept shown or not are what settings shows and keeps under their names and no program row looks on the windows thread", t => t.The_browser_kept_for_debugging_and_line_numbers_kept_shown_or_not_are_what_settings_shows_and_keeps_under_their_names_and_no_program_row_looks_on_the_windows_thread());
    }

    /// <summary>Every page of Settings at its least width and smallest size cuts no word and runs no row under its
    /// scroll bar, a page's name too long for the tree ends in an ellipsis, its font lists draw every family they offer,
    /// and a search keeps what it matches, as one flow sharing a single window.</summary>
    [AvaloniaFact]
    public void Every_Settings_page_is_whole_at_its_smallest_and_found_by_a_search()
    {
        MainWindow window = Open();
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("every page at the least width cuts no word and lays nothing over anything",
                () => Every_page_at_the_least_width_cuts_no_word_and_lays_nothing_over_anything(window));
            Flow.Step("every page in the pseudo locale at the smallest width cuts no word its name in the tree whole or ending in an ellipsis with its whole words in its tip",
                () => Every_page_in_the_pseudo_locale_at_the_smallest_width_cuts_no_word_its_name_in_the_tree_whole_or_ending_in_an_ellipsis_with_its_whole_words_in_its_tip(window));
            Flow.Step("no row of any page runs under its scroll bar at the dialogs smallest size or its own",
                () => No_row_of_any_page_runs_under_its_scroll_bar_at_the_dialogs_smallest_size_or_its_own(window));
            Flow.Step("every family the font lists offer draws as its row comes into view",
                () => Every_family_the_font_lists_offer_draws_as_its_row_comes_into_view(window));
            Flow.Step("the pages stand in a tree the keys and the pointer open, a page of no rows of its own listing those under it with what each is for, and a search keeps the pages and options it matches under the pages above them, each row made as its page first shows it",
                () => The_pages_stand_in_a_tree_and_a_search_keeps_the_pages_and_options_it_matches_under_the_pages_above_them(window));
            Flow.Step("everyday words find the setting they mean in the person's language and in English, what comes closest is shown where nothing holds them all, and indentation leads to the .editorconfig",
                () => Everyday_words_find_the_setting_they_mean_and_what_comes_closest_where_nothing_holds_them_all(window));
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
            window.ApplySettings(defaults);
            window.Close();
        }
    }

    /// <summary>Every family the code's and the window's font lists offer draws as its row comes into view, each list opened
    /// and scrolled from end to end: a face the renderer cannot read (a Type1 font's, as Linux systems install) is never
    /// offered, where its row threw as it was drawn and the list ignored every click (#2291).</summary>
    private static void Every_family_the_font_lists_offer_draws_as_its_row_comes_into_view(MainWindow window)
    {
        SettingsDialog dialog = window.ShowSettings();
        try
        {
            foreach ((string page, Func<Task<IReadOnlyList<string>>> installed) in new (string, Func<Task<IReadOnlyList<string>>>)[]
                { (SettingsDialog.EditorPage, CodeFonts.InstalledAsync), (SettingsDialog.Appearance, WindowFonts.InstalledAsync) })
            {
                dialog.Page = page;
                Ui.Settle();
                IReadOnlyList<string> offered = Ui.Await(installed(), "the installed fonts");
                ComboBox box = Editor<ComboBox>(dialog, "Font family");
                Ui.WaitFor(() => offered.All(name => box.Items.Cast<object?>().Any(i => i?.ToString() == name)), $"the installed fonts to fill {page}'s list");
                Ui.Click(box);
                Ui.WaitFor(() => box.IsDropDownOpen, $"{page}'s font list to open");
                for (int at = 0; at < box.ItemCount; at += 8)
                {
                    box.ScrollIntoView(at);
                    Ui.Settle();
                }
                box.ScrollIntoView(box.ItemCount - 1);
                Ui.Settle();
                Assert.True(box.ContainerFromIndex(box.ItemCount - 1) is not null, $"{page}'s font list never showed its last family, {box.Items.Cast<object?>().Last()}");
                box.IsDropDownOpen = false;
                Ui.Settle();
            }
        }
        finally
        {
            dialog.Close();
        }
    }

    /// <summary>Settings' Language row lists each language by its own name, heard and searched in the language in force too,
    /// greyed only where no face draws it, its closed box reading its choice in the language then in force; a language put in
    /// force says again in place every word the dialog and MainWindow.axaml show through ShownWords, a page not shown as it
    /// shows again, never a closed window's, a shortcut's keys named as that language's keyboards name them; and English
    /// chosen, or the system's languages followed (the test run's en-US), each in force as it is applied.</summary>
    private void The_language_chosen_is_in_force_at_once_and_the_words_shown_follow_it_in_place()
    {
        // A closed window's fields, still held, which a language change must leave as they are (#2436).
        MainWindow closed = Open();
        TextBox[] closedFields = [.. closed.GetVisualDescendants().OfType<TextBox>().Where(f => ShownWords.Of(f, TextBox.PlaceholderTextProperty) is not null)];
        Assert.True(closedFields.Length > 0, "The window shows no field whose placeholder ShownWords says");
        string?[] closedPlaceholders = [.. closedFields.Select(f => f.PlaceholderText)];
        closed.Close();
        Ui.Settle();
        MainWindow window = Open();
        window.KeepSettings();
        SettingsDialog dialog = window.ShowSettings();
        try
        {
            dialog.Page = SettingsDialog.GeneralPage;
            Ui.Settle();
            ComboBox languages = Editor<ComboBox>(dialog, "Language");
            ComboBoxItem[] choices = [.. languages.Items.Cast<ComboBoxItem>()];
            string?[] offered = Choices(languages);
            // A language no installed face draws (Chinese, Japanese or Punjabi on a Linux without their fonts) is named in the language in force instead.
            string Listed(string value, string own, string english) =>
                ScriptFonts.Lacking(UiLanguage.Of(value, LanguageSetting.Carried)!) is null ? own : english;
            string[] named = ["Deutsch", "Português", "Türkçe", Listed("zh-Hans", "简体中文", "Simplified Chinese"), Listed("ja", "日本語", "Japanese"), Listed("pa", "ਪੰਜਾਬੀ", "Punjabi")];
            Assert.True(offered is ["System (English)", "English", ..] && offered.Length == 2 + LanguageSetting.Carried.Count && named.All(offered.Contains)
                && !offered.Any(o => o?.Contains('—', StringComparison.Ordinal) == true),
                $"The Language row offers [{string.Join(", ", offered)}], where System and English come first and each carried language is named in itself alone "
                + $"({string.Join(", ", named)}), as a person looking for their own reads it");
            // A screen reader hears, and a long list's search finds, each language in the language in force too.
            ComboBoxItem german = choices[LanguageSetting.Values.ToList().IndexOf("de")];
            string?[] heard = [.. ((string[])["en", "de", "zh-Hans"]).Select(v => Avalonia.Automation.AutomationProperties.GetName(choices[LanguageSetting.Values.ToList().IndexOf(v)]))];
            Assert.True(heard.SequenceEqual(["English", "Deutsch — German", "简体中文 — Simplified Chinese"]) && DropDownSearch.Finds(german, "German") && DropDownSearch.Finds(german, "deutsch"),
                $"A screen reader hears English, German and Simplified Chinese as [{string.Join(", ", heard)}], and a search for German or Deutsch finds German's row: "
                + $"{DropDownSearch.Finds(german, "German")}, {DropDownSearch.Finds(german, "deutsch")}");
            // The person's own choices in the row: French, then the system's again, each in force at once, the page's other choices following.
            ComboBox closing = Editor<ComboBox>(dialog, Declared.ConfirmBeforeClosing.Row!.Label.English);
            string? closingInEnglish = Chosen(closing);
            languages.SelectedIndex = LanguageSetting.Values.ToList().IndexOf("fr");
            Ui.Settle();
            Assert.True(UiLanguage.InForce.Tag == "fr" && Chosen(languages) == "Français" && DropDownSearch.Finds(german, "Allemand")
                && Avalonia.Automation.AutomationProperties.GetName(german) == "Deutsch — Allemand",
                $"French chosen puts {UiLanguage.InForce.Tag} in force, the row reads \"{Chosen(languages)}\", and German's row is heard as "
                + $"\"{Avalonia.Automation.AutomationProperties.GetName(german)}\", where a French search for Allemand finds it");
            Assert.True(Chosen(closing) is { } closingInFrench && closingInFrench != closingInEnglish && closingInFrench == Choices(closing)[closing.SelectedIndex],
                $"Confirm before closing reads \"{Chosen(closing)}\" closed and \"{Choices(closing)[closing.SelectedIndex]}\" in its list once French is in force, "
                + $"where it read \"{closingInEnglish}\" in English: its choices are not said again as the language changes");
            languages.SelectedIndex = 0;
            Ui.Settle();
            Assert.True(UiLanguage.InForce.Tag == "en-US" && Chosen(languages) == "System (English)" && Choices(languages)[0] == "System (English)" && Chosen(closing) == closingInEnglish,
                $"The system's language chosen again from French puts {UiLanguage.InForce.Tag} in force, and the closed row reads \"{Chosen(languages)}\" "
                + $"where its list reads \"{Choices(languages)[0]}\", Confirm before closing \"{Chosen(closing)}\": a choice's words, said as it was chosen, "
                + "are not said again as the language changes");
            // macOS and Windows draw every carried language; a Linux greys one no installed face draws, its tip saying why.
            string[] greyed = [.. choices.Zip(LanguageSetting.Values).Where(c => c.First.IsEnabled != (LanguageSetting.WhyNot(c.Second) is null)
                || ToolTip.GetTip(c.First) as string != LanguageSetting.WhyNot(c.Second)?.Shown || (!OperatingSystem.IsLinux() && !c.First.IsEnabled)).Select(c => c.Second ?? "System")];
            Assert.True(greyed.Length == 0, $"The Language row greys [{string.Join(", ", greyed)}] otherwise than an installed face draws them, or without saying why");
            // A number box writes its number as the language in force writes numbers, as its note does ("10,000 at first").
            dialog.Page = SettingsDialog.DebuggerPage;
            Ui.Settle();
            TextBox calls = Editor<NumericUpDown>(dialog, "Calls recorded per method").GetVisualDescendants().OfType<TextBox>().First();
            Assert.True(calls.Text == "10,000", $"Calls recorded per method's box reads \"{calls.Text}\" in English, where its note says 10,000");
            UiLanguage.Put(LanguageSetting.InForce("de"));
            Ui.Settle();
            Assert.True(calls.Text == "10.000", $"Calls recorded per method's box reads \"{calls.Text}\" once German is in force, where German writes 10.000");
            // A shortcut names its keys as German keyboards do (#2650), and a row shown says them again in place as the language changes.
            dialog.Page = SettingsDialog.KeymapPage;
            Ui.Settle();
            string? keysInGerman = dialog.ShortcutsShown(AppActions.Complete).FirstOrDefault();
            UiLanguage.Put(UiLanguage.English);
            Ui.Settle();
            string? keysInEnglish = dialog.ShortcutsShown(AppActions.Complete).FirstOrDefault();
            UiLanguage.Put(LanguageSetting.InForce("de"));
            Ui.Settle();
            string completeInGerman = OperatingSystem.IsMacOS() ? "⌃Leertaste" : "Strg+Leertaste";
            Assert.True(keysInGerman == completeInGerman && keysInEnglish == (OperatingSystem.IsMacOS() ? "⌃Space" : "Ctrl+Space")
                && dialog.ShortcutsShown(AppActions.Complete).FirstOrDefault() == completeInGerman,
                $"Settings' Keymap page shows Complete Code's first keys as {keysInGerman} in German, {keysInEnglish} once English is put in force and "
                + $"{dialog.ShortcutsShown(AppActions.Complete).FirstOrDefault()} in German again, where a German keyboard names them {completeInGerman}");
            dialog.Page = SettingsDialog.GeneralPage;
            Ui.Settle();
            string?[] inGerman = [.. ((string[])["en", "de", "fr"]).Select(v => Avalonia.Automation.AutomationProperties.GetName(choices[LanguageSetting.Values.ToList().IndexOf(v)]))];
            Assert.True(inGerman.SequenceEqual(["English — Englisch", "Deutsch", "Français — Französisch"]) && Choices(languages)[2] == "Deutsch",
                $"In German a screen reader hears English, German and French in the Language row as [{string.Join(", ", inGerman)}], not in themselves and in German, "
                + "German's own once");
            // What the system shows of Passenger outside its words: Windows' file types and, from the next start, macOS's panels.
            (string Extension, string Name)[] types = [.. Installation.FileTypeNames(LanguageSetting.InForce("de"))];
            (string Extension, string Name)[] english = [.. Installation.FileTypeNames(UiLanguage.English)];
            Assert.True(types.Length == 6 && types.Zip(english).All(t => t.First.Name.Length > 0 && t.First.Name != t.Second.Name),
                $"Windows names the file types Passenger registers [{string.Join(", ", types)}] in German, as [{string.Join(", ", english)}] in English: a German Explorer reads them in English");
            string note = Declared.DisplayLanguage.Row!.Note!.Shown;
            Assert.True(note.Contains("Passenger", StringComparison.Ordinal) && OperatingSystem.IsMacOS() == note.Contains("macOS", StringComparison.Ordinal),
                $"The Language row's note reads \"{note}\", where on macOS alone it says the system's own panels take a language at the next start");
            if (OperatingSystem.IsMacOS())
            {
                AppKitLanguage.Follow(LanguageSetting.InForce("de"));
                string? followed = AppKitLanguage.First();
                AppKitLanguage.Follow(null);
                Assert.True(followed == "de" && AppKitLanguage.First() != "de",
                    $"AppKit read {followed ?? "no language"} first once German was chosen, then {AppKitLanguage.First()} once the system's were again, so its Open and Save panels stay in the system's language");
            }
            UiLanguage.Put(LanguageSetting.InForce(null));
            TextBlock label = dialog.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Language");
            Button minimize = window.FindControl<Button>("MinimizeButton")!;

            UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
            Ui.Settle();
            Assert.True(label.Text?.StartsWith("[Ļåñĝûåĝé", StringComparison.Ordinal) == true && label.Text.EndsWith(']'),
                $"The Language row's label reads \"{label.Text}\" under the pseudo-locale: words given through ShownWords are not said again as the language changes");
            Assert.True(ToolTip.GetTip(minimize) is string tip && tip == WindowWords.Minimize.Shown && tip != "Minimize" && Avalonia.Automation.AutomationProperties.GetName(minimize) == tip,
                $"The window's Minimize reads \"{ToolTip.GetTip(minimize)}\" under the pseudo-locale: words MainWindow.axaml gives through ShownWords are not said again as the language changes");
            Assert.True(closedFields.Select(f => f.PlaceholderText).SequenceEqual(closedPlaceholders),
                $"A closed window's fields read [{string.Join(", ", closedFields.Select(f => f.PlaceholderText))}] once the language changed: its controls were set again");
            // The row out of the dialog while another page shows, so its words are said as the page shows again.
            dialog.Page = SettingsDialog.EditorPage;
            Ui.Settle();
            Assert.False(label.IsAttachedToVisualTree(), "The General page's rows stay in the dialog while the Editor page shows");
            UiLanguage.Put(UiLanguage.English);
            Ui.Settle();
            dialog.Page = SettingsDialog.GeneralPage;
            Ui.Settle();
            Assert.True(label.Text == "Language", $"The Language row's label reads \"{label.Text}\" as its page shows again once English is in force");
            Assert.True(ToolTip.GetTip(minimize) as string == "Minimize", $"The window's Minimize reads \"{ToolTip.GetTip(minimize)}\" once English is in force");
            // Words given to a property the control lacks would be seen by nobody: refused at once, as an empty state's text is its own.
            Assert.Throws<InvalidOperationException>(() => ShownWords.Set(new Passenger.App.ToolWindows.EmptyState(), TextBlock.TextProperty, Words.Verbatim("unseen")));

            dialog.Change(s => s with { DisplayLanguage = LanguageSetting.English });
            dialog.Apply();
            Assert.True(UiLanguage.InForce is { IsEnglish: true, Tag: LanguageSetting.English } && window.Settings.DisplayLanguage == LanguageSetting.English,
                $"English chosen puts {UiLanguage.InForce.Tag} in force and keeps {window.Settings.DisplayLanguage ?? "System"}");
            dialog.Change(s => s with { DisplayLanguage = null });
            dialog.Apply();
            Assert.True(UiLanguage.InForce is { IsEnglish: true, Tag: "en-US" },
                $"System puts {UiLanguage.InForce.Tag} in force, where the system's languages (the test run's stand-in) are en-US alone");
        }
        finally
        {
            dialog.Close();
            window.Close();
            UiLanguage.Put(LanguageSetting.InForce(null));
        }
    }

    /// <summary>A drop-down of words in a tool window (the Endpoints window's environment) and in a dialog (New Tag's Then)
    /// say their choices in the language put in force while both are shown, the chosen one in the closed box as in its
    /// list, and again as the language goes back (#2641).</summary>
    private void A_tool_windows_and_a_dialogs_drop_downs_say_their_choices_in_the_language_put_in_force_closed_and_open()
    {
        File.WriteAllText(Path.Combine(folder, "shop.http"), "GET https://shop.invalid/items\n");
        TestGit.Init(folder);
        MainWindow window = Open();
        try
        {
            window.ShowToolWindow(ToolWindowIds.Endpoints);
            ComboBox environments = window.Endpoints.GetVisualDescendants().OfType<ToolDropDown>().Single();
            Ui.WaitFor(() => environments.ItemCount == 1 && environments.SelectedIndex == 0, "the Endpoints window's environments read");
            Assert.True(window.Perform(AppActions.NewTag), window.Status);
            Ui.WaitFor(() => window.TagWindow is { IsVisible: true }, "the New Tag dialog");
            ComboBox then = DialogButtonsTests.Check(window.TagWindow!).PushBox;
            (Words Words, ComboBox Box)[] shown = [(Passenger.App.Endpoints.EndpointWords.NoEnvironment, environments), (Passenger.App.Vcs.VcsWords.KeepInRepository, then)];
            foreach (string? tag in (string?[])["fr", null])
            {
                UiLanguage.Put(LanguageSetting.InForce(tag));
                Ui.Settle();
                string[] read = [.. shown.Where(s => Chosen(s.Box) != s.Words.Shown || Choices(s.Box)[0] != s.Words.Shown).Select(s => $"\"{Chosen(s.Box)}\" closed and \"{Choices(s.Box)[0]}\" open")];
                Assert.True(read.Length == 0 && (tag is null) == (shown[0].Words.Shown == shown[0].Words.English),
                    $"With {UiLanguage.InForce.Tag} in force, the Endpoints window's environment and New Tag's Then read {string.Join(" and ", read)}, "
                    + $"where each reads \"{string.Join("\" and \"", shown.Select(s => s.Words.Shown))}\": a drop-down's choice keeps the words it was filled with as the language changes");
            }
        }
        finally
        {
            window.TagWindow?.Close();
            window.Close();
            UiLanguage.Put(LanguageSetting.InForce(null));
        }
    }

    private void Visual_edits_preview_without_saving_and_cancel_restores_the_last_apply()
    {
        MainWindow window = Open();
        window.KeepSettings();
        StateStore store = StateStore.Open(settings);
        try
        {
            window.ApplySettings(window.Settings with { EditorFontSize = 15 });
            store.Settings.Flush();
            string file = Path.Combine(settings, StateStore.SettingsFile);
            string saved = File.ReadAllText(file);
            File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
            window.OpenFile(Path.Combine(folder, "One.cs"));
            window.Perform(AppActions.SplitRight);
            Ui.Settle();
            SettingsDialog dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.EditorPage;
            Ui.Settle();
            Editor<NumericUpDown>(dialog, "Font size").Value = 19;
            Choose(Editor<ComboBox>(dialog, Declared.LineNumbers.Row!.Label.English), SettingsWords.LineNumbersOff.English);
            dialog.Page = SettingsDialog.AnalysisPage;
            Ui.Settle();
            Assert.True(dialog.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("takes more processor time and memory", StringComparison.Ordinal) == true && t.IsEffectivelyVisible),
                "Solution-wide analysis's row does not say what it costs");
            bool analysed = window.Settings.SolutionWideAnalysis;
            dialog.Change(s => s with { CloseTags = false, TerminalFontSize = 21, SolutionWideAnalysis = !analysed });
            Assert.All(window.EditorArea.Groups, g => Assert.Equal(19, g.Editor.FontSize));
            Assert.Equal(LineNumbering.Off, window.EditorArea.CodeEditor.LineNumbers);
            Assert.True(window.EditorArea.CodeEditor.ClosesTags);
            Assert.Equal(analysed, window.Settings.SolutionWideAnalysis);
            Assert.Equal(15, window.Settings.EditorFontSize);
            store.Settings.Flush();
            Assert.Equal(saved, File.ReadAllText(file));
            dialog.Close();
            Assert.All(window.EditorArea.Groups, g => Assert.Equal(15, g.Editor.FontSize));
            Assert.Equal(LineNumbering.On, window.EditorArea.CodeEditor.LineNumbers);

            // Apply lit by a change alone, greyed again once it is applied or taken back, OK lit throughout (#3060).
            dialog = window.ShowSettings();
            Ui.Settle();
            Button apply = Footer(dialog, "Apply");
            Assert.True(!apply.IsEffectivelyEnabled && Footer(dialog, "OK").IsEffectivelyEnabled, "Apply is lit with nothing changed, or OK greyed, as Settings opens");
            Assert.True(Ui.WordsOf(apply, ToolTip.TipProperty) == SettingsWords.NothingToApply.Shown,
                $"Greyed Apply's tip says \"{Ui.WordsOf(apply, ToolTip.TipProperty)}\", not that nothing has changed, so a person can't tell why it won't act");
            dialog.Change(s => s with { EditorFontSize = 17 });
            Assert.True(apply.IsEffectivelyEnabled, "Apply stays greyed with the font size changed");
            Ui.Click(apply);
            Assert.True(!apply.IsEffectivelyEnabled && window.Settings.EditorFontSize == 17, "Apply stays lit once the change is in force, so it says something still waits");
            dialog.Change(s => s with { EditorFontSize = 22 });
            dialog.Change(s => s with { EditorFontSize = 17 });
            Assert.False(apply.IsEffectivelyEnabled, "Apply is lit for a change taken back, which leaves nothing to apply");
            dialog.Change(s => s with { EditorFontSize = 22 });
            Assert.Equal(22, window.EditorArea.CodeEditor.FontSize);
            Ui.Click(dialog.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == "Cancel"));
            Assert.Equal(17, window.EditorArea.CodeEditor.FontSize);
            Assert.Equal(17, window.Settings.EditorFontSize);

            dialog = window.ShowSettings();
            dialog.Change(s => s with { EditorFontSize = 20 });
            AppSettings taken = dialog.Working;
            // Each refused value greys OK and Apply naming its row, which says why (#3060): a font, a number weighed against another, a list's address.
            foreach ((Setting refused, AppSettings with) in (IEnumerable<(Setting, AppSettings)>)[
                (Declared.SignpostComplexityYellowFrom, taken with { SignpostComplexityYellowFrom = 500, SignpostComplexityRedFrom = 16 }),
                (Declared.SymbolServerAddresses, taken with { SymbolServerAddresses = "http://symbols.example.com" }),
                (Declared.EditorFontFamily, taken with { EditorFontFamily = "Passenger Missing Font" })])
            {
                dialog.Change(_ => with);
                Assert.NotNull(dialog.Refused);
                string label = refused.Row!.Label.English;
                Assert.False(Footer(dialog, "OK").IsEffectivelyEnabled || Footer(dialog, "Apply").IsEffectivelyEnabled, $"OK or Apply could put in force a value of {label} Settings refuses");
                string refusing = SettingsWords.ValueRefusedIn(SettingsDialog.PlaceOf(refused.Row.Page, refused.Row.Label)).Shown;
                Assert.All((string[])["OK", "Apply"], words => Assert.True(Ui.WordsOf(Footer(dialog, words), ToolTip.TipProperty) == refusing,
                    $"Greyed {words}'s tip says \"{Ui.WordsOf(Footer(dialog, words), ToolTip.TipProperty)}\", not the page and row whose value Settings refuses"));
                Assert.True(dialog.RefusalSaid(refused) is { } said && said == refused.RefusalOf(dialog.Working)?.Shown,
                    $"{label}'s row says \"{dialog.RefusalSaid(refused)}\" under its editor, where OK's tip sends the person to read why Settings refuses its value");
            }
            // A greyed number box dims its arrows with its digits, as a greyed button dims its icon.
            SettingRow yellow = Declared.SignpostComplexityYellowFrom.Row!;
            dialog.Page = yellow.Page;
            dialog.Change(s => s with { SignpostComplexity = false });
            Ui.Settle();
            NumericUpDown greyed = Editor<NumericUpDown>(dialog, yellow.Label.English);
            PathIcon[] arrows = [.. greyed.GetVisualDescendants().OfType<RepeatButton>().SelectMany(b => b.GetVisualDescendants().OfType<PathIcon>())];
            Assert.True(!greyed.IsEffectivelyEnabled && arrows.Length > 0 && arrows.All(a => a.Opacity < 1),
                $"The greyed number box of {yellow.Label.English} draws its {arrows.Length} arrows at [{string.Join(", ", arrows.Select(a => a.Opacity))}], as bright as a lit one's beside its dimmed digits");
            Assert.Equal(CodeEditor.CodeFont, window.EditorArea.CodeEditor.FontFamily);
            Ui.Press(dialog, "ESCAPE");
            Assert.False(dialog.IsVisible);
            Assert.Equal(17, window.EditorArea.CodeEditor.FontSize);
        }
        finally
        {
            window.Close();
            store.Release();
        }
    }

    /// <summary>A page's Restore Defaults puts back the settings its rows show, both of a row of two, unapplied until Apply as
    /// any change is, each row showing them again; it greys, saying so, while none differs; the Keymap page's puts back its
    /// shortcuts, and Live Templates' Restore Default a built-in template, the same way; and every page's in turn leaves no
    /// setting Settings shows apart from a fresh Passenger's (#3061).</summary>
    private void A_pages_Restore_Defaults_puts_back_the_settings_its_rows_show_and_greys_while_none_differs()
    {
        MainWindow window = Open();
        try
        {
            AppSettings fresh = new();
            AppSettings before = window.Settings;
            SettingsDialog dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.EditorPage;
            Ui.Settle();
            Button restore = dialog.RestoreDefaultsButton;
            Assert.True(restore.IsEffectivelyVisible && !restore.IsEffectivelyEnabled && Ui.WordsOf(restore, ToolTip.TipProperty) == SharedWords.Refused(SettingsWords.RestoreDefaults, SettingsWords.NothingToRestoreHere).Shown,
                $"Restore Defaults is {(restore.IsEffectivelyVisible ? "lit" : "missing")} on the Editor page with nothing changed, or its tip says \"{Ui.WordsOf(restore, ToolTip.TipProperty)}\"");
            dialog.Change(s => s with { LineNumbers = LineNumbering.Off, EditorFontSize = 19, SoftWrap = true, SoftWrapFiles = "*.md" });
            Assert.True(restore.IsEffectivelyEnabled, "Restore Defaults stays greyed with the Editor page's settings changed");
            // Lit, it gives no tip while its words show, as a button of words gives none, and its words once its icon stands alone.
            ShrinkingButton shrinking = dialog.RestoreDefaultsButton;
            Assert.True(shrinking.WordsShown && ToolTip.GetTip(shrinking) is null, $"Lit Restore Defaults beside its words gives the tip \"{ToolTip.GetTip(shrinking)}\", repeating them");
            shrinking.Measure(new Size(shrinking.LeastWidth, shrinking.DesiredSize.Height));
            Assert.True(!shrinking.WordsShown && Ui.WordsOf(shrinking, ToolTip.TipProperty) == SettingsWords.RestoreDefaults.Shown,
                $"Restore Defaults as its icon alone gives the tip \"{Ui.WordsOf(shrinking, ToolTip.TipProperty)}\", not its words");
            shrinking.GetVisualParent<Control>()!.InvalidateMeasure();
            Ui.Settle();
            // A search narrows what the page shows, never what it restores.
            dialog.Query = "line numbers";
            Ui.Settle();
            Ui.Click(restore);
            Assert.True(dialog.Working.LineNumbers == fresh.LineNumbers && dialog.Working.EditorFontSize == fresh.EditorFontSize
                && dialog.Working.SoftWrap == fresh.SoftWrap && dialog.Working.SoftWrapFiles == fresh.SoftWrapFiles,
                "Restore Defaults under a search left a setting of the Editor page, or the second of its soft wrap row's, apart from a fresh Passenger's");
            Assert.True(Chosen(Editor<ComboBox>(dialog, Declared.LineNumbers.Row!.Label.English)) == SettingsWords.LineNumbersOn.Shown && window.EditorArea.CodeEditor.LineNumbers == fresh.LineNumbers,
                "The row, or the editor's preview, still shows the line numbers as changed once their default was restored");
            Assert.True(!restore.IsEffectivelyEnabled && window.Settings == before, "Restore Defaults stays lit once nothing differs, or put its settings in force before Apply");
            dialog.Query = string.Empty;
            Ui.Settle();
            // The heading's row keeps Restore Defaults' height on a page without it, so no page's rows move.
            Control headingRow = restore.GetVisualParent<Control>()!;
            double withButton = headingRow.Bounds.Height;
            dialog.Page = SettingsDialog.TrustPage;
            Ui.Settle();
            Assert.True(!restore.IsVisible && headingRow.Bounds.Height == withButton,
                $"The heading's row is {headingRow.Bounds.Height} high on a page without Restore Defaults, {withButton} with it, so the rows under it jump between pages");

            dialog.Page = SettingsDialog.KeymapPage;
            Ui.Settle();
            dialog.Rebind(AppActions.SplitRight, "meta shift F12");
            Assert.True(restore.IsEffectivelyEnabled, "The Keymap page's Restore Defaults stays greyed with a shortcut changed");
            Ui.Click(restore);
            Assert.True(dialog.Working.Shortcuts.Count + dialog.Working.VSCodeShortcuts.Count + dialog.Working.IntelliJShortcuts.Count + dialog.Working.EmacsShortcuts.Count == 0
                && !restore.IsEffectivelyEnabled, "The Keymap page's Restore Defaults left the person's shortcut, or stays lit");

            dialog.Page = SettingsDialog.LiveTemplatesPage;
            Ui.Settle();
            LiveTemplatesPane templates = dialog.Templates;
            Assert.True(templates.Choose("while"), "The Live Templates page does not list while");
            string shipped = templates.DescriptionBox.Text ?? string.Empty;
            Assert.False(templates.RestoreButton.IsEffectivelyEnabled, "Restore This Template is lit for a built-in template as it came");
            Assert.True(Ui.WordsOf(templates.RestoreButton, ToolTip.TipProperty)?.StartsWith(SettingsWords.RestoreTemplate.Shown, StringComparison.Ordinal) == true,
                $"The template's restore is named \"{Ui.WordsOf(templates.RestoreButton, ToolTip.TipProperty)}\", a letter from the page's Restore Defaults");
            templates.DescriptionBox.Text = "Loops while it holds";
            Ui.Settle();
            Assert.True(templates.RestoreButton.IsEffectivelyEnabled, "Restore This Template stays greyed for a built-in template changed");
            Ui.Click(templates.RestoreButton);
            Assert.True(templates.DescriptionBox.Text == shipped && !templates.RestoreButton.IsEffectivelyEnabled && dialog.Working.LiveTemplates.Count == 0,
                $"Restore This Template left while described \"{templates.DescriptionBox.Text}\", or a change of it kept, or itself lit");
            // The page's Restore Defaults puts back a carried template changed and keeps one of the person's own, and the choice.
            templates.DescriptionBox.Text = "Loops while it holds";
            Ui.Click(templates.NewButton);
            templates.ShortcutBox.Text = "mine";
            templates.TextBox.Text = "Mine();";
            Ui.Settle();
            Assert.True(templates.Choose("while"), "The Live Templates page no longer lists while");
            // The list scrolled away from the template chosen stays where it is through the restore that makes it again.
            IScrollable listed = templates.GetVisualDescendants().OfType<ListBox>().First().Scroll!;
            listed.Offset = new Vector(0, Math.Max(0, listed.Offset.Y - (2 * ListRow.Height)));
            Ui.Settle();
            Vector scrolled = templates.Scrolled;
            Ui.Click(restore);
            templates = dialog.Templates;
            Assert.True(templates.Chosen?.Abbreviation == "while" && templates.DescriptionBox.Text == shipped && templates.Rows.Any(t => t.Abbreviation == "mine")
                && dialog.Working.LiveTemplates.Count == 1,
                $"Restore Defaults left {templates.Chosen?.Abbreviation ?? "nothing"} chosen, while described \"{templates.DescriptionBox.Text}\", and the person's own template {(templates.Rows.Any(t => t.Abbreviation == "mine") ? "kept" : "gone")}");
            Ui.Settle();
            Assert.True(templates.Scrolled == scrolled, $"The templates' list made again by the restore stands scrolled to {templates.Scrolled}, where it stood at {scrolled}");
            Assert.True(Ui.WordsOf(restore, ToolTip.TipProperty) == SharedWords.Refused(SettingsWords.RestoreDefaults, SettingsWords.TemplatesAsCarried).Shown,
                $"Restore Defaults greyed with the person's own template standing says \"{Ui.WordsOf(restore, ToolTip.TipProperty)}\", not that Passenger's own templates are as it carries them");

            // Every setting moved but those a preview lays on the window, then each page's Restore Defaults: none left moved.
            string[] onScreen = [SettingsDialog.Appearance, SettingsDialog.LayoutPage, SettingsDialog.AccessibilityPage];
            Setting[] moved = [.. Declared.Every.Where(s => s != Declared.DisplayLanguage && !onScreen.Contains(s.Row?.Page)
                && (OperatingSystem.IsWindows() || (s != Declared.OpenFormsInDesigner && s != Declared.ContainerEngine)))];
            dialog.Change(s => moved.Aggregate(s, (away, setting) => setting.Other(away)));
            foreach (string page in SettingsDialog.EveryPage)
            {
                dialog.Page = page;
                Ui.Settle();
                if (restore.IsEffectivelyVisible && restore.IsEffectivelyEnabled)
                {
                    Ui.Click(restore);
                }
            }
            string[] left = [.. moved.Select(s => s.MemberPath).Intersect(SettingMembers.Changed(fresh, dialog.Working))];
            Assert.True(left.Length == 0, $"After every page's Restore Defaults these settings still differ from a fresh Passenger's: {string.Join(", ", left)}");
            dialog.Close();
            Assert.Equal(before, window.Settings);
        }
        finally
        {
            window.Close();
        }
    }

    private void Preview_overlays_other_windows_and_external_changes_without_undoing_them_on_close()
    {
        MainWindow window = Open();
        MainWindow other = Open();
        window.KeepSettings();
        other.KeepSettings();
        StateStore store = StateStore.Open(settings);
        try
        {
            window.ApplySettings(window.Settings with { EditorFontSize = 13 });
            store.Settings.Flush();
            SettingsDialog dialog = window.ShowSettings();
            dialog.Change(s => s with { EditorFontSize = 19 });
            Assert.Equal(19, other.EditorArea.CodeEditor.FontSize);
            other.ApplySettings(other.Settings with { EditorLineSpacing = 1.5 });
            Assert.Equal(19, window.EditorArea.CodeEditor.FontSize);
            Assert.Equal(1.5, window.EditorArea.CodeEditor.LineSpacing);
            store.Settings.Flush();
            WrittenElsewhere(Path.Combine(settings, StateStore.SettingsFile), 21);
            store.Settings.LookAgain();
            Ui.WaitFor(() => window.Settings.EditorFontSize == 21, "the external setting to be read during preview");
            Assert.Equal(19, window.EditorArea.CodeEditor.FontSize);
            dialog.Close();
            Assert.Equal(21, window.EditorArea.CodeEditor.FontSize);
            Assert.Equal(21, other.EditorArea.CodeEditor.FontSize);
            Assert.Equal(1.5, window.EditorArea.CodeEditor.LineSpacing);
        }
        finally
        {
            other.Close();
            window.Close();
            store.Release();
        }
    }

    /// <summary>Settings shows the soft wrap of the files it names and the terminal's size and cursor as they are changed,
    /// before Apply, and the file and the terminal go back as it closes unapplied.</summary>
    private void Soft_wrap_and_the_terminals_size_and_cursor_show_as_changed_in_settings_and_go_back_as_it_closes_unapplied()
    {
        TestFolders.Write(folder, "Long.cs", "class Long { }\n");
        MainWindow window = Open();
        try
        {
            window.OpenFile(Path.Combine(folder, "Long.cs"));
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
            Assert.False(document.SoftWrap);
            Passenger.Terminal.TerminalView view = window.TerminalPanel.View;
            Assert.Equal((13, Passenger.Terminal.CursorShape.Block), (view.FontSize, view.CursorStyle));
            SettingsDialog dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.EditorPage;
            Ui.Settle();
            Editor<TextBox>(dialog, "Soft-wrap these files").Text = AppSettings.DefaultSoftWrapFiles + "; *.cs";
            Ui.Settle();
            Assert.True(document.SoftWrap, "Long.cs is among the files Settings now soft-wraps, but it is not wrapped before Apply");
            dialog.Page = SettingsDialog.TerminalPage;
            Ui.Settle();
            Editor<NumericUpDown>(dialog, "Font size").Value = 21;
            Editor<ComboBox>(dialog, "Cursor style").SelectedIndex = 1;
            Ui.Settle();
            Assert.Equal((21, Passenger.Terminal.CursorShape.Bar), (view.FontSize, view.CursorStyle));
            Assert.Equal((AppSettings.DefaultSoftWrapFiles, 13), (window.Settings.SoftWrapFiles, window.Settings.TerminalFontSize));

            dialog.Close();
            Ui.Settle();
            Assert.False(document.SoftWrap, "Settings closed unapplied, but Long.cs is still soft-wrapped");
            Assert.Equal((13, Passenger.Terminal.CursorShape.Block), (view.FontSize, view.CursorStyle));
        }
        finally
        {
            window.Close();
        }
    }

    private void Display_scale_applies_to_open_windows_and_popups_and_is_kept()
    {
        string file = Path.Combine(folder, "Scale.cs");
        File.WriteAllText(file, "class Scale { }\n");
        MainWindow window = Open();
        try
        {
            window.KeepSettings();
            window.OpenFile(file);
            SettingsDialog dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.Appearance;
            Ui.Settle();
            ComboBox factor = Editor<ComboBox>(dialog, "Display scale");
            Assert.Equal("100%", factor.SelectedItem);
            factor.SelectedItem = "150%";
            Ui.Settle();
            Assert.Equal(1, window.Settings.DisplayScale);
            Assert.True(Scale(window.EditorArea.CodeEditor) == 1.5, "Settings did not show the display scale chosen before Apply");
            dialog.Apply();
            Ui.Settle();
            Assert.Equal(1.5, window.Settings.DisplayScale);
            Assert.Equal(1.5, Scale(factor));
            Assert.Equal(1.5, Scale(window.EditorArea.CodeEditor));
            Assert.Equal(13, window.EditorArea.CodeEditor.FontSize);
            dialog.Close();

            Button target = window.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible);
            Panel host = window.GetVisualDescendants().OfType<Panel>().First();
            foreach (bool overlay in new[] { false, true })
            {
                int clicked = 0;
                Button choice = new() { Content = "Scaled popup choice" };
                choice.Click += (_, _) => clicked++;
                Panel choices = new() { Children = { choice } };
                Popup popup = new() { PlacementTarget = target, Child = choices, ShouldUseOverlayLayer = overlay };
                host.Children.Add(popup);
                try
                {
                    popup.Open();
                    Ui.Settle();
                    Assert.Equal(1.5, Scale(choice));
                    Ui.Click(choice);
                    Assert.Equal(1, clicked);
                    Button nestedChoice = new() { Content = "Nested choice" };
                    Popup nested = new() { PlacementTarget = choice, Child = nestedChoice, ShouldUseOverlayLayer = overlay };
                    choices.Children.Add(nested);
                    try
                    {
                        nested.Open();
                        Ui.Settle();
                        Assert.Equal(1.5, Scale(nestedChoice));
                    }
                    finally
                    {
                        nested.Close();
                        choices.Children.Remove(nested);
                    }
                }
                finally
                {
                    popup.Close();
                    host.Children.Remove(popup);
                }
            }

            window.Close();
            window = Open();
            window.KeepSettings();
            window.OpenFile(file);
            Ui.Settle();
            Assert.Equal(1.5, window.Settings.DisplayScale);
            dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.Appearance;
            Ui.Settle();
            factor = Editor<ComboBox>(dialog, "Display scale");
            Assert.Equal("150%", factor.SelectedItem);
            Assert.Equal(1.5, Scale(factor));
            factor.SelectedItem = "200%";
            Ui.Settle();
            Assert.Equal(2, Scale(window.EditorArea.CodeEditor));
            dialog.Close();
            Ui.Settle();
            Assert.True(Scale(window.EditorArea.CodeEditor) == 1.5, "Settings closed unapplied, but the window keeps the display scale it showed");
            dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.Appearance;
            Ui.Settle();
            factor = Editor<ComboBox>(dialog, "Display scale");
            factor.SelectedItem = "125%";
            dialog.Apply();
            Ui.Settle();
            Assert.Equal(1.25, Scale(factor));
            Assert.Equal(1.25, Scale(window.EditorArea.CodeEditor));
            factor.SelectedItem = "100%";
            dialog.Ok();
            Ui.Settle();
            Assert.Equal(1, Scale(window.EditorArea.CodeEditor));
        }
        finally
        {
            window.ApplySettings(window.Settings with { DisplayScale = 1 });
            window.Close();
        }

        static double Scale(Control control) => control.TransformToVisual(TopLevel.GetTopLevel(control)!)!.Value.M11;
    }

    /// <summary>A display scale is chosen from a list that closes as the pointer chooses one, so the size the window then
    /// takes moves nothing the pointer is on; the list goes down to 75%, where the smallest words still read. At each the
    /// list's popup and the dialog take the scale, the main window holds its layout's least (960 by 500 units of content
    /// however large they are drawn), and Settings stays on its screen by the windows' one rule; at 75% and 150% Settings,
    /// and Live Templates' Availability opened at that scale, hold their content's least as at 100%.</summary>
    private void A_display_scale_is_chosen_from_a_list_that_closes_and_every_window_holds_its_layout_and_its_screen_at_each(MainWindow window, AppSettings defaults)
    {
        string file = Path.Combine(folder, "Scaled.cs");
        File.WriteAllText(file, "class Scaled { }\n");
        try
        {
            window.OpenFile(file);
            SettingsDialog dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.Appearance;
            Ui.Settle();
            Assert.Equal(["75%", "80%", "90%", "100%", "125%", "150%", "175%", "200%", "250%", "300%"], (string[])Editor<ComboBox>(dialog, "Display scale").ItemsSource!);
            string least = SettingsWords.DisplayScaleLeast(Numbers.Percent(Declared.LeastDisplayScale * 100, 0)).English;
            Assert.True(dialog.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains($"It {least}.", StringComparison.Ordinal) == true),
                $"Settings' note under Display scale does not say it {least}");
            Assert.Equal($"Display scale 50% ({SettingsDialog.PlaceOfPage(SettingsDialog.Appearance)}) {least}",
                Declared.DisplayScale.Refused(window.Settings, window.Settings with { DisplayScale = 0.5 }));
            Avalonia.Platform.Screen screen = dialog.Screens.ScreenFromWindow(dialog) ?? dialog.Screens.Primary!;
            Size area = screen.WorkingArea.Size.ToSize(screen.Scaling);
            // Each dialog's least at 100%, where its content and its window are one size.
            Size settingsLeast = new(dialog.MinWidth, dialog.MinHeight);
            AvailabilityDialog availability = Availability();
            Size availabilityLeast = new(availability.MinWidth, availability.MinHeight);
            availability.Close();
            dialog.Page = SettingsDialog.Appearance;
            Ui.Settle();
            double shown = 1;
            foreach ((double size, string chosen) in new[] { (Declared.LeastDisplayScale, "75%"), (1.25, "125%"), (1.5, "150%"), (2.0, "200%"), (3.0, "300%") })
            {
                ComboBox box = Editor<ComboBox>(dialog, "Display scale");
                Ui.Click(box);
                Assert.True(box.IsDropDownOpen, "A click on the display scale's box did not open its list");
                ComboBoxItem item = Assert.IsType<ComboBoxItem>(box.ContainerFromIndex(Array.IndexOf((string[])box.ItemsSource!, chosen)));
                Assert.True(Scale(item) == shown && Scale(box) == shown, $"At {SizeSetting.Percent(shown)} the list's popup was drawn at {Scale(item)} and the dialog at {Scale(box)}");
                Ui.Click(item);
                Assert.False(box.IsDropDownOpen, $"The list stayed open under the pointer after {chosen} was chosen");
                Assert.Equal(size, Scale(window.EditorArea.CodeEditor));
                Assert.Equal(chosen, Editor<ComboBox>(dialog, "Display scale").SelectedItem);
                shown = size;

                Assert.True(window.MinWidth == Math.Min(MainWindow.SmallestWidth * size, area.Width) && window.MinHeight == Math.Min(MainWindow.SmallestHeight * size, area.Height),
                    $"At {chosen} the main window's least size was {window.MinWidth}x{window.MinHeight} on a {area} screen");
                window.Width = window.MinWidth;
                Ui.Settle();
                Control content = window.GetVisualDescendants().OfType<LayoutTransformControl>().First().Child!;
                Assert.True(content.Bounds.Width >= Math.Min(MainWindow.SmallestWidth, Math.Floor(area.Width / size)),
                    $"At {chosen} the main window made its least width, {window.MinWidth}, laid its content out {content.Bounds.Width} units wide");
                PixelRect frame = new(dialog.Position, PixelSize.FromSize(dialog.FrameSize ?? dialog.ClientSize, dialog.DesktopScaling));
                Assert.True(screen.WorkingArea.Contains(frame), $"At {chosen} the Settings dialog's frame {frame} left the screen's working area {screen.WorkingArea}");
                if (window.TitleBarMerged && OperatingSystem.IsMacOS())
                {
                    double barStart = window.FindControl<Control>("ToolbarContent")!.TranslatePoint(default, window)!.Value.X;
                    Assert.True(barStart >= TrafficLights.Button(2).Right,
                        $"At {chosen} the toolbar's widgets began {barStart} points in, under macOS's traffic lights, drawn at the system's scale and ending {TrafficLights.Button(2).Right} in");
                }
                if (size is Declared.LeastDisplayScale or 1.5)
                {
                    AtItsLeast(dialog, settingsLeast, chosen);
                    availability = Availability();
                    AtItsLeast(availability, availabilityLeast, chosen);
                    availability.Close();
                    dialog.Page = SettingsDialog.Appearance;
                    Ui.Settle();
                }
            }
            dialog.Close();
            Ui.Settle();
            Assert.True(window.MinWidth == MainWindow.SmallestWidth && Scale(window.EditorArea.CodeEditor) == 1,
                $"Settings closed unapplied left the window's least width {window.MinWidth} and its scale {Scale(window.EditorArea.CodeEditor)}");

            // Live Templates' Availability for cw, opened from Settings over the scale it shows.
            AvailabilityDialog Availability()
            {
                dialog.Page = SettingsDialog.LiveTemplatesPage;
                Ui.Settle();
                Assert.True(dialog.Templates.Choose("cw"), "The Live Templates page does not list cw");
                Ui.Click(dialog.Templates.AvailabilityButton);
                Ui.WaitFor(() => dialog.OwnedWindows.OfType<AvailabilityDialog>().Any(w => w.IsVisible), "the Availability configuration dialog");
                return dialog.OwnedWindows.OfType<AvailabilityDialog>().Single(w => w.IsVisible);
            }
        }
        finally
        {
            (window.Width, window.Height) = (1200, 800);
            window.ApplySettings(defaults);
            window.EditorArea.CloseAll();
            Ui.Settle();
        }

        static double Scale(Control control) => control.TransformToVisual(TopLevel.GetTopLevel(control)!)!.Value.M11;

        // Made as small as it goes, a dialog lays its content out at the least it is laid out for at 100%, however large the scale draws it.
        static void AtItsLeast(Window shown, Size least, string chosen)
        {
            (double width, double height) = (shown.Width, shown.Height);
            (shown.Width, shown.Height) = (shown.MinWidth, shown.MinHeight);
            Ui.Settle();
            Size laid = shown.GetVisualDescendants().OfType<LayoutTransformControl>().First().Child!.Bounds.Size;
            Assert.True(Math.Abs(laid.Width - least.Width) < 1 && Math.Abs(laid.Height - least.Height) < 1,
                $"At {chosen} {shown.Title} made as small as it goes, {shown.MinWidth:0.#} by {shown.MinHeight:0.#}, laid its content out {laid.Width:0.#} by {laid.Height:0.#} units, "
                + $"where its least is {least.Width:0.#} by {least.Height:0.#} units of content at every scale: a smaller least cuts what it lays out, a larger one keeps the person from narrowing it");
            (shown.Width, shown.Height) = (width, height);
            Ui.Settle();
        }
    }

    private static void Display_scale_outside_its_range_still_opens_usable_settings(MainWindow window, double given, double expected, AppSettings defaults)
    {
        try
        {
            window.ApplySettings(window.Settings with { DisplayScale = given });
            SettingsDialog dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.Appearance;
            Ui.Settle();
            Assert.Equal(expected, window.Settings.DisplayScale);
            Assert.Equal(SizeSetting.Percent(expected), Editor<ComboBox>(dialog, "Display scale").SelectedItem);
            dialog.Close();
        }
        finally
        {
            window.ApplySettings(defaults);
            Ui.Settle();
        }
    }

    private void Terminal_preferences_apply_to_the_view_and_are_kept_for_the_next_window()
    {
        string font = OtherTerminalFont();
        MainWindow window = Open();
        window.KeepSettings();
        SettingsDialog dialog = TerminalDialog(window);
        Assert.Contains("Font family", dialog.Shown);
        Assert.False(Editor<CheckBox>(dialog, "Copy on selection").IsChecked);
        Assert.False(Editor<CheckBox>(dialog, "Cursor blinking").IsChecked);
        Assert.Equal("Block", Chosen(Editor<ComboBox>(dialog, "Cursor style")));
        Assert.Equal(TerminalFollows, FontList(dialog).SelectedItem?.ToString());
        ChooseRow(FontList(dialog), font);
        Ui.Click(Editor<CheckBox>(dialog, "Copy on selection"));
        Ui.Click(Editor<CheckBox>(dialog, "Cursor blinking"));
        Editor<ComboBox>(dialog, "Cursor style").SelectedIndex = 1;
        dialog.Ok();
        Ui.Settle();
        Assert.Equal(font, window.TerminalPanel.View.FontFamily.Name);
        window.Close();

        MainWindow again = Open();
        again.KeepSettings();
        Assert.Equal(font, again.TerminalPanel.View.FontFamily.Name);
        SettingsDialog kept = TerminalDialog(again);
        Assert.Equal(font, FontList(kept).SelectedItem?.ToString());
        Assert.True(Editor<CheckBox>(kept, "Copy on selection").IsChecked);
        Assert.True(Editor<CheckBox>(kept, "Cursor blinking").IsChecked);
        Assert.Equal("Line", Chosen(Editor<ComboBox>(kept, "Cursor style")));
        kept.Close();
        again.Close();
    }

    /// <summary>The terminal's font chosen in Settings | Terminal shows at once and goes back as Settings closes unapplied;
    /// JetBrains Mono applied there stays the terminal's while the editor's font changes, and Same as the editor has it
    /// follow the editor's again.</summary>
    private static void A_terminal_font_shows_as_chosen_until_settings_closes_unapplied_and_same_as_the_editor_follows_the_editors_font(MainWindow window, string font, AppSettings defaults)
    {
        try
        {
            window.TerminalPanel.Shell = (OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh", []);
            Ui.Run(window, AppActions.ShowTerminal);
            Ui.WaitFor(() => window.TerminalPanel.Active is { IsRunning: true }, "the terminal's shell to start");
            Passenger.Terminal.TerminalView view = window.TerminalPanel.View;
            SettingsDialog dialog = TerminalDialog(window);
            ChooseRow(FontList(dialog), font);
            Ui.Settle();
            Assert.Equal(font, view.FontFamily.Name);
            Assert.Null(window.Settings.TerminalFontFamily);
            dialog.Close();
            Assert.Equal(CodeFonts.Carried, view.FontFamily.Name);

            dialog = TerminalDialog(window);
            ChooseRow(FontList(dialog), font);
            dialog.Apply();
            Ui.Settle();
            Assert.Equal(font, view.FontFamily.Name);
            ChooseRow(FontList(dialog), CodeFonts.Carried);
            dialog.Change(s => s with { EditorFontFamily = font });
            dialog.Apply();
            Ui.Settle();
            Assert.Equal(CodeFonts.Carried, view.FontFamily.Name);
            ChooseRow(FontList(dialog), TerminalFollows);
            dialog.Apply();
            Ui.Settle();
            Assert.Null(window.Settings.TerminalFontFamily);
            Assert.Equal(font, view.FontFamily.Name);
            dialog.Close();
        }
        finally
        {
            window.DockHost.Hide(ToolWindowIds.Terminal);
            window.ApplySettings(defaults);
            Ui.Settle();
        }
    }

    private void Old_terminal_settings_and_an_unavailable_font_keep_a_usable_default()
    {
        File.WriteAllText(Path.Combine(settings, "settings.json"), """
            { "version": 1, "terminalFontSize": 15, "terminalFontFamily": "Passenger Missing Font", "terminalCursorStyle": 99 }
            """);
        MainWindow window = Open();
        window.KeepSettings();
        Assert.Equal(15, window.TerminalPanel.View.FontSize);
        Assert.Equal(CodeEditor.CodeFont, window.TerminalPanel.View.FontFamily);
        Assert.Equal("Passenger Missing Font", window.Settings.TerminalFontFamily);
        SettingsDialog dialog = TerminalDialog(window);
        Assert.Contains("Cursor style", dialog.Shown);
        Assert.Equal("Passenger Missing Font (not installed)", FontList(dialog).SelectedItem?.ToString());
        Assert.Null(dialog.Refused);
        Assert.Equal("Block", Chosen(Editor<ComboBox>(dialog, "Cursor style")));
        Assert.False(Editor<CheckBox>(dialog, "Copy on selection").IsChecked);
        Assert.False(Editor<CheckBox>(dialog, "Cursor blinking").IsChecked);
        dialog.Close();
        window.Close();
    }

    /// <summary>A proportional family named for the terminal by settings.json leaves its cells in the code font, and
    /// Settings refuses one chosen there, saying why.</summary>
    [AvaloniaFact]
    public void A_proportional_terminal_font_keeps_the_cell_grid_in_the_code_font_and_settings_refuses_it()
    {
        string? proportional = FontManager.Current.SystemFonts.Select(f => f.Name).FirstOrDefault(name => !name.StartsWith('.') && CodeFonts.Named(name) is null);
        Assert.SkipWhen(proportional is null, "No proportional system font is installed");
        MainWindow window = Open();
        window.ApplySettings(window.Settings with { TerminalFontFamily = proportional });
        Ui.Settle();
        Assert.Equal(CodeEditor.CodeFont, window.TerminalPanel.View.FontFamily);
        Assert.Equal(proportional, window.Settings.TerminalFontFamily);
        window.ApplySettings(window.Settings with { TerminalFontFamily = null });
        SettingsDialog dialog = TerminalDialog(window);
        dialog.Change(s => s with { TerminalFontFamily = proportional });
        Assert.Equal($"Font family {proportional} ({SettingsDialog.PlaceOfPage(SettingsDialog.TerminalPage)}) is not monospaced: code's columns need every character one width", dialog.Refused);
        dialog.Close();
        window.Close();
    }

    private readonly string folder = TestFolders.Create("folder-");
    private readonly string settings = TestFolders.Create("settings-");

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(settings);
    }

    /// <summary>Every page of Settings at the dialog's least width cuts no word and lays nothing over anything
    /// (LayoutFaults): a field's placeholder too long for it, as the Run page's browser where one is found at a long path,
    /// ends in an ellipsis rather than being cut mid-letter at the field's edge.</summary>
    private static void Every_page_at_the_least_width_cuts_no_word_and_lays_nothing_over_anything(MainWindow window)
    {
        SettingsDialog dialog = window.ShowSettings();
        List<string> found = [];
        try
        {
            Ui.Settle();
            dialog.Width = dialog.MinWidth;
            foreach (string page in SettingsDialog.EveryPage)
            {
                dialog.Page = page;
                Ui.Settle();
                found.AddRange(LayoutFaults.Of(dialog, dialog, $"Settings | {page}, at the dialog's least width,"));
            }
        }
        finally
        {
            dialog.Close();
        }
        Assert.True(found.Count == 0, string.Join("\n", found.Distinct()));
    }

    /// <summary>In the pseudo-locale's longer words, with the dialog at its least width, every page cuts no word
    /// and lays nothing over anything (LayoutFaults), each page's name in the tree reading whole or ending in an ellipsis,
    /// its whole words in its tip as the pointer rests on it, where a long name ran on past the tree's column cut
    /// mid-letter (#2461), a theme's name past its drop-down and Open Project In's last choice past the page's edge.</summary>
    private static void Every_page_in_the_pseudo_locale_at_the_smallest_width_cuts_no_word_its_name_in_the_tree_whole_or_ending_in_an_ellipsis_with_its_whole_words_in_its_tip(MainWindow window)
    {
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        SettingsDialog dialog = window.ShowSettings();
        List<string> found = [];
        List<string> cut = [];
        try
        {
            dialog.Width = dialog.MinWidth;
            Ui.Settle();
            foreach (string page in SettingsDialog.EveryPage)
            {
                dialog.Page = page;
                Ui.Settle();
                found.AddRange(LayoutFaults.Of(dialog, dialog, $"Settings | {page}, in the pseudo-locale at {dialog.MinWidth} wide,"));
                string whole = SettingsDialog.NameOf(page).Shown;
                TextBlock name = PageRow(dialog, page).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == whole);
                if (!TrimmedTip.IsCutShort(name))
                {
                    continue;
                }
                cut.Add(whole);
                Ui.Hover(name);
                Ui.WaitFor(() => ToolTip.GetIsOpen(name), $"the tip of {page}'s name, cut short in the tree");
                if (Ui.TipWords(name).Text is not { } said || said != TrimmedTip.Parted(whole))
                {
                    found.Add($"Settings' tree cuts '{whole}' short with its tip saying '{Ui.TipWords(name).Text}', where a name cut short says its whole words in its tip");
                }
            }
        }
        finally
        {
            dialog.Close();
            UiLanguage.Put(LanguageSetting.InForce(null));
            Ui.Settle();
        }
        Assert.True(found.Count == 0, string.Join("\n", found.Distinct()));
        Assert.True(cut.Count > 0, $"Every page's name in the pseudo-locale reads whole in the tree at {dialog.MinWidth} wide, so nothing here holds a name cut short to its ellipsis and its tip");
    }

    private static void The_pages_stand_in_a_tree_and_a_search_keeps_the_pages_and_options_it_matches_under_the_pages_above_them(MainWindow window)
    {
        SettingsDialog dialog = window.ShowSettings();
        try
        {
            Ui.Settle();
            Assert.True(dialog.RowsMade == dialog.Shown.Count, $"Opening Settings made {dialog.RowsMade} rows where its first page shows {dialog.Shown.Count}: "
                + "every page's rows, the Keymap page's hundreds among them, are made as it opens");
            string[] top = ["Appearance", "Accessibility", "General", "Keymap", "Editor", "Explorer", "Terminal", "Version Control", "Build, Run and Debug",
                "Languages and Frameworks", "Agents"];
            Assert.Equal(top, dialog.Listed);
            Assert.Equal(PlacePath.Of("Settings", "Editor", "Code Style", "GDScript").English, SettingsDialog.PlaceOfPage(SettingsDialog.GDScriptCodeStylePage));
            // A page with no rows of its own lists those under it, each saying what it is for.
            string[] unsaid = [.. SettingsDialog.EveryPage.Except(dialog.Pages).SelectMany(group => SettingsDialog.EveryPage.Where(p => SettingsDialog.ParentOf(p) == group))
                .Where(p => SettingsDialog.AboutOf(p) is null)];
            Assert.True(unsaid.Length == 0, $"{string.Join(", ", unsaid)} would be listed under a page of no rows with nothing said of what each is for");

            // The keys: Right opens Build, Run and Debug, Down goes to its first page, Left back to it, Left again closes it.
            Ui.Click(PageRow(dialog, SettingsDialog.BuildRunDebugPage));
            Assert.Equal([.. new[] { SettingsDialog.BuildPage, SettingsDialog.RunPage, SettingsDialog.DebuggerPage, SettingsDialog.HotReloadPage, SettingsDialog.TestsPage }
                .Select(p => (p, SettingsDialog.AboutOf(p)!.English))], dialog.Links);
            Ui.Press(dialog, "RIGHT");
            Assert.Equal([.. top[..9], "  Build", "  Run", "  Debugger", "  Hot Reload", "  Unit Tests", .. top[9..]], dialog.Listed);
            Ui.Press(dialog, "DOWN");
            Assert.True(dialog.Page == SettingsDialog.BuildPage && dialog.Shown.Contains("Open the Build window as a build starts"),
                $"Down from Build, Run and Debug chose {dialog.Page}, showing {string.Join(", ", dialog.Shown)}");
            Ui.Press(dialog, "LEFT");
            Ui.Press(dialog, "LEFT");
            Assert.True(dialog.Page == SettingsDialog.BuildRunDebugPage && dialog.Listed.SequenceEqual(top),
                $"Left twice from Build left {dialog.Page} chosen over {string.Join(", ", dialog.Listed)}");

            // The pointer: a chevron opens a group, whose page lists the pages under it, each going to its own.
            Ui.Click(PageRow(dialog, SettingsDialog.LanguagesPage).GetVisualDescendants().OfType<RowExpander>().Single());
            Ui.Click(PageRow(dialog, SettingsDialog.LanguagesPage));
            Button web = dialog.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, SettingsDialog.WebPage) && b.IsEffectivelyVisible);
            Ui.Click(web);
            Assert.True(dialog.Page == SettingsDialog.WebPage && dialog.Shown.Contains("Runtime") && dialog.Shown.Contains("Allow downloading JSON Schemas from remote sources")
                && dialog.Listed.Contains("  Web"), $"Languages and Frameworks' link to Web chose {dialog.Page}, showing {string.Join(", ", dialog.Shown)}, under {string.Join(", ", dialog.Listed)}");

            dialog.Query = "font";
            Ui.Settle();
            // The Keymap page has Increase, Decrease and Reset Font Size; Run's shows under its group, opened for it.
            Assert.Equal([SettingsDialog.Appearance, SettingsDialog.KeymapPage, SettingsDialog.EditorPage, SettingsDialog.TerminalPage, SettingsDialog.RunPage], dialog.Pages);
            Assert.Equal(["Appearance", "Keymap", "Editor", "Terminal", "Build, Run and Debug", "  Run"], dialog.Listed);
            Assert.Equal(SettingsDialog.Appearance, dialog.Page);
            Assert.Equal(["Font family", "Display scale"], dialog.Shown);
            dialog.Page = SettingsDialog.EditorPage;
            Ui.Settle();
            Assert.Contains("Font size", dialog.Shown);
            Assert.DoesNotContain(Declared.LineNumbers.Row!.Label.English, dialog.Shown);
            // A group a search keeps only for a page under it names what the search found there.
            dialog.Page = SettingsDialog.BuildRunDebugPage;
            Ui.Settle();
            Assert.Equal([(SettingsDialog.RunPage, "Console font size")], dialog.Links);
            dialog.Query = "code style";
            Ui.Settle();
            // The group's name finds the pages under it, whatever their own words.
            Assert.True(string.Join("|", dialog.Listed).Contains("Editor|  Code Style|    C#|    XAML|    GDScript|    SQL", StringComparison.Ordinal),
                $"A search for the pages' group found {string.Join(", ", dialog.Pages)} under {string.Join(", ", dialog.Listed)}");
            dialog.Page = SettingsDialog.XamlCodeStylePage;
            dialog.Query = string.Empty;
            Ui.Settle();
            Assert.True(dialog.Page == SettingsDialog.XamlCodeStylePage && dialog.Listed.Contains("    XAML") && dialog.Listed.Contains("  Web") && !dialog.Listed.Contains("  Build"),
                $"The search cleared left {dialog.Page} chosen under {string.Join(", ", dialog.Listed)}, where the pages opened before it stay open and its page shows");

            int made = dialog.RowsMade;
            dialog.Query = "split right";
            Ui.Settle();
            Assert.Equal([SettingsDialog.KeymapPage], dialog.Pages);
            Assert.Equal(["Split Right"], dialog.Shown);
            Assert.True(dialog.RowsMade == made + 1, $"A search finding one action on the Keymap page, never shown, made {dialog.RowsMade - made} rows: a search makes every row of the page it shows");
            // A setting's row ranks above the actions the Keymap page and the templates Live Templates list of the same words.
            dialog.Query = string.Empty;
            dialog.Page = SettingsDialog.XamlCodeStylePage;
            dialog.Query = "record";
            Ui.Settle();
            Assert.True(dialog.Page == SettingsDialog.DebuggerPage && dialog.Shown.Contains("Record calls") && dialog.Pages.Contains(SettingsDialog.KeymapPage),
                $"A search for record landed on {dialog.Page}, showing {string.Join(", ", dialog.Shown)} of {string.Join(", ", dialog.Pages)}, where Record calls is the setting a person looks for");
            dialog.Page = SettingsDialog.XamlCodeStylePage;
            dialog.Query = "keymap";
            Ui.Settle();
            Assert.True(dialog.Page == SettingsDialog.KeymapPage, $"A search for the keymap landed on {dialog.Page} of {string.Join(", ", dialog.Pages)}, where the Keymap page's own choice matched");
            // A search that keeps nothing says so in the page's place, once, its link emptying the search.
            dialog.Query = "zzzq";
            Ui.Settle();
            Passenger.App.ToolWindows.EmptyState[] said = [.. dialog.GetVisualDescendants().OfType<Passenger.App.ToolWindows.EmptyState>().Where(e => e.IsEffectivelyVisible)];
            Assert.True(said is [{ } nothing] && nothing.Parent == dialog.Rows.Parent && nothing.Offered == "Clear Search",
                $"A search keeping nothing said [{string.Join(", ", said.Select(e => $"{e.Text} {e.Offered}"))}], where the page's place says Nothing matches once with Clear Search under it");
            Ui.Click(said[0].GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible));
            Assert.True(dialog.Query.Length == 0 && dialog.Pages.Count > 1, $"Clear Search left the search '{dialog.Query}' over {dialog.Pages.Count} pages");
            // Every page of its own rows says first, under its heading, what it is for, once: the Keymap page over its keymap's choice.
            string[] silent = [.. dialog.Pages.Where(p => SettingsDialog.AboutOf(p) is null)];
            Assert.True(silent.Length == 0, $"{string.Join(", ", silent)} would open on rows with nothing said of what the page is for");
            Control right = (Control)dialog.Rows.Parent!.Parent!;
            foreach (string page in dialog.Pages)
            {
                dialog.Page = page;
                Ui.Settle();
                string about = SettingsDialog.AboutOf(page)!.Shown;
                TextBlock[] words = [.. right.GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text) && !dialog.RestoreDefaultsButton.IsVisualAncestorOf(t))];
                Assert.True(words.Length > 2 && words[0].Text == SettingsDialog.NameOf(page).Shown && words[1].Text == about && words.Count(t => t.Text == about) == 1,
                    $"{page}'s page begins [{string.Join(" | ", words.Take(3).Select(t => t.Text))}], where it says first under its heading what it is for, once");
            }
        }
        finally
        {
            dialog.Close();
        }
    }

    /// <summary>A setting is found by the words a person has for it, little words passed over, in English whatever the
    /// language and in the person's own; words no setting holds together show those holding most of them, said so; and a
    /// search for indentation finds the row that opens or makes the folder's .editorconfig (#3612).</summary>
    private void Everyday_words_find_the_setting_they_mean_and_what_comes_closest_where_nothing_holds_them_all(MainWindow window)
    {
        string wrap = SettingsWords.SoftWrapFilesLabel.English;
        string idle = SettingsWords.SaveWhenIdleLabel.English;
        string size = SettingsWords.EditorFontSizeLabel.English;
        string indentation = SettingsWords.IndentationLabel.English;
        (string Typed, string Finds)[] english =
        [
            ("word wrap", wrap), ("turn off blame", SettingsWords.SignpostAuthorsLabel.English), ("trailing spaces", indentation), ("indent size", indentation),
            ("tabs or spaces", indentation), ("save automatically", idle), ("make text bigger", size), ("auto save", idle), ("format on save", SettingsWords.ReformatOnSaveLabel.English),
        ];
        (string Language, (string Typed, string Finds)[] Words)[] own =
        [
            ("de", [("zeilen umbrechen", wrap), ("die schrift größer machen", size), ("automatisch speichern", idle), ("leerzeichen am zeilenende", indentation)]),
            ("ru", [("перенос строк", wrap), ("увеличить шрифт", size), ("табы или пробелы", indentation)]),
            ("ja", [("行の折り返し", wrap), ("文字を大きく", size), ("行末の空白", indentation)]),
        ];
        foreach ((string? language, (string Typed, string Finds)[] words) in ((string?, (string, string)[])[])[(null, english), .. own.Select(o => ((string?)o.Language, ((string, string)[])[.. english, .. o.Words]))])
        {
            // A language no installed face draws is never in force.
            if (language is not null && LanguageSetting.FellBack(language) is not null)
            {
                continue;
            }
            UiLanguage.Put(LanguageSetting.InForce(language));
            SettingsDialog dialog = window.ShowSettings();
            foreach ((string typed, string finds) in words)
            {
                string[] found = Found(dialog, typed);
                Assert.True(found.Contains(finds) && !dialog.ShowsClosest, $"In {language ?? "English"} '{typed}' finds [{string.Join(", ", found)}]{(dialog.ShowsClosest ? " as the closest" : string.Empty)}, where it means {finds}");
            }
            dialog.Close();
        }
        UiLanguage.Put(LanguageSetting.InForce(null));

        SettingsDialog shown = window.ShowSettings();
        foreach ((string typed, string closest) in (ReadOnlySpan<(string, string)>)[("wrap zebra", wrap), ("autosaving", idle), ("字号 zebra", string.Empty)])
        {
            string[] near = Found(shown, typed);
            Assert.True(closest.Length == 0 ? near.Length == 0 && !shown.ShowsClosest : near.Contains(closest) && shown.ShowsClosest,
                $"'{typed}', which no setting holds, shows [{string.Join(", ", near)}], {(shown.ShowsClosest ? "said to be" : "not said to be")} the closest, where {(closest.Length == 0 ? "nothing is near" : closest + " is")}");
        }
        string file = Path.Combine(folder, EditorConfig.FileName);
        foreach (bool made in (ReadOnlySpan<bool>)[false, true])
        {
            Assert.Equal(made, File.Exists(file));
            Found(shown, "indent size");
            shown.Page = SettingsDialog.EditorPage;
            Ui.Settle();
            Button open = shown.GetVisualDescendants().OfType<Button>().Single(b => b.Name == SettingsDialog.OpenEditorConfigName);
            Assert.Equal((made ? ActionTitles.OpenRepositoryFile(EditorConfig.FileName) : SettingsWords.MakeFile(EditorConfig.FileName)).Shown, open.Content);
            Ui.Click(open);
            Ui.WaitFor(() => window.EditorArea.Active?.Name == EditorConfig.FileName, () => $"Settings' button to open the folder's .editorconfig, where {window.EditorArea.Active?.Name ?? "nothing"} is shown ({window.Status})");
            Assert.False(shown.IsVisible, "Settings stays over the .editorconfig its button opened, with no change waiting");
            window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Active!);
            shown = window.ShowSettings();
        }
        shown.Close();

        static string[] Found(SettingsDialog dialog, string typed)
        {
            dialog.Query = typed;
            Ui.Settle();
            List<string> found = [];
            foreach (string page in dialog.Pages)
            {
                dialog.Page = page;
                found.AddRange(dialog.Shown);
            }
            Ui.Settle();
            return [.. found];
        }
    }

    /// <summary>The editor's font family chosen in Settings | Editor from the installed monospaced fonts, each row in its
    /// own face, is the code font everywhere: every editor, the terminal, which has none of its own, and code the window
    /// shows elsewhere (the find bar's and Find in Files' regex toggles); a proportional or missing family is refused,
    /// saying why, and the carried font comes back when it is chosen again.</summary>
    private void The_editor_font_family_chosen_in_settings_is_the_code_font_everywhere_and_a_proportional_one_is_refused(MainWindow window, IReadOnlyList<string> installed, AppSettings defaults)
    {
        string font = installed[0];
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        window.OpenFile(Path.Combine(folder, "One.cs"));
        Ui.Settle();
        try
        {
            SettingsDialog dialog = window.ShowSettings();
            dialog.Page = SettingsDialog.EditorPage;
            Ui.Settle();
            ComboBox family = Editor<ComboBox>(dialog, "Font family");
            Ui.WaitFor(() => family.ItemCount == installed.Count + 1, "the installed monospaced fonts to fill Settings' list");
            Assert.Equal(CodeFonts.Carried, family.SelectedItem?.ToString());
            TextBlock row = ChooseRow(family, font);
            Assert.Equal(font, row.FontFamily.Name);
            Ui.Settle();
            Assert.Equal(font, window.EditorArea.CodeEditor.FontFamily.Name);
            Assert.Null(window.Settings.EditorFontFamily);
            dialog.Ok();
            Ui.Settle();
            Assert.Equal(font, window.Settings.EditorFontFamily);
            Assert.Equal(font, window.EditorArea.CodeEditor.FontFamily.Name);
            window.TerminalPanel.Shell = (OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh", []);
            Ui.Run(window, AppActions.ShowTerminal);
            Ui.WaitFor(() => window.TerminalPanel.Active is { IsRunning: true }, "the terminal's shell to start");
            Assert.Equal(font, window.TerminalPanel.View.FontFamily.Name);
            window.EditorArea.CodeEditor.Focus();
            Ui.Press(window, Ui.Shortcut(AppActions.Find));
            Assert.Equal(font, RegexToggle(window.EditorArea.FindBar).FontFamily.Name);
            Ui.Press(window, "ESCAPE");
            Ui.Press(window, Ui.Shortcut(AppActions.FindInFiles));
            Assert.Equal(font, RegexToggle(Assert.IsType<Passenger.App.Navigation.FindInFilesPopup>(window.Popup)).FontFamily.Name);
            Ui.Press(window, "ESCAPE");

            SettingsDialog again = window.ShowSettings();
            Ui.Settle();
            string? proportional = FontManager.Current.SystemFonts.Select(f => f.Name)
                .FirstOrDefault(name => !name.StartsWith('.') && CodeFonts.Named(name) is null);
            if (proportional is not null)
            {
                again.Change(s => s with { EditorFontFamily = proportional });
                Assert.Equal($"Font family {proportional} ({SettingsDialog.PlaceOfPage(SettingsDialog.EditorPage)}) is not monospaced: code's columns need every character one width", again.Refused);
            }
            again.Change(s => s with { EditorFontFamily = "Passenger Missing Font" });
            Assert.Equal($"Font family Passenger Missing Font ({SettingsDialog.PlaceOfPage(SettingsDialog.EditorPage)}) is not a font installed on this computer", again.Refused);
            again.Change(s => s with { EditorFontFamily = null });
            Assert.Null(again.Refused);
            again.Ok();
            Ui.Settle();
            Assert.Equal(CodeEditor.CodeFont, window.EditorArea.CodeEditor.FontFamily);
            Assert.Equal(CodeEditor.CodeFont, window.TerminalPanel.View.FontFamily);
        }
        finally
        {
            window.ApplySettings(defaults);
            Ui.Settle();
        }
    }

    private void A_change_reaches_every_editor_and_the_next_window_opens_on_it()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        MainWindow window = Open();
        window.KeepSettings();
        window.OpenFile(Path.Combine(folder, "One.cs"));
        Ui.Settle();

        SettingsDialog dialog = window.ShowSettings();
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        long restyles = editor.Restyles;
        dialog.Change(s => s with { LineNumbers = LineNumbering.Off, TerminalFontSize = 15 });
        dialog.Apply();
        Ui.Settle();
        Assert.True(editor.Restyles == restyles,
            $"An Apply that changed nothing of how code is drawn laid out the editor's every line again {editor.Restyles - restyles} times");
        dialog.Change(s => s with { EditorFontSize = 17 });
        dialog.Ok();
        Ui.Settle();
        Assert.True(editor.Restyles == restyles + 1, $"An Apply of a new code size laid out the editor's every line {editor.Restyles - restyles} times, where once is all it needs");
        Assert.Equal(17, window.EditorArea.CodeEditor.FontSize);
        Assert.Equal(LineNumbering.Off, window.EditorArea.CodeEditor.LineNumbers);
        Assert.Equal(15, window.TerminalPanel.View.FontSize);
        window.Perform(AppActions.SplitRight);
        Ui.Settle();
        Assert.All(window.EditorArea.Groups, g => Assert.Equal(17, g.Editor.FontSize));
        window.Close();

        MainWindow again = Open();
        again.KeepSettings();
        Assert.Equal(17, again.Settings.EditorFontSize);
        Assert.Equal(17, again.EditorArea.CodeEditor.FontSize);
        again.Close();
    }

    private void The_font_size_actions_and_the_zoom_wheel_change_the_editors_font_the_consoles_follow_it_until_given_their_own_and_the_next_window_opens_on_both()
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepSettings();
        window.OpenFolder(folder);
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        window.OpenFile(Path.Combine(folder, "One.cs"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        window.DockHost.Show(ToolWindowIds.Run);
        Ui.Settle();
        CodeEditor console = window.BottomPanel.Run.Editor;
        Assert.Equal(13, editor.FontSize);
        Assert.Equal(13, console.FontSize);

        MenuEntry view = MainMenu.Build(window.Actions.All).Single(m => m.Title == "View");
        MenuEntry active = view.Items!.Single(m => m.Title == "Active Editor");
        Assert.Equal([AppActions.SoftWrap, null, AppActions.ShowWhitespaces, null, AppActions.IncreaseFontSize, AppActions.DecreaseFontSize, AppActions.ResetFontSize],
            active.Items!.Select(i => i.Action));

        Assert.True(window.RunFromMenu(AppActions.IncreaseFontSize));
        Assert.Equal(14, editor.FontSize);
        Assert.True(console.FontSize == 14, $"The Run console, given no size of its own, is at {console.FontSize} where the editor went to 14");
        Assert.True(window.RunFromMenu(AppActions.DecreaseFontSize));
        Assert.True(window.RunFromMenu(AppActions.DecreaseFontSize));
        Assert.Equal(12, editor.FontSize);
        Assert.True(window.RunFromMenu(AppActions.ResetFontSize));
        Assert.Equal(13, editor.FontSize);

        // Until Settings turns it on, the wheel with Cmd (Ctrl elsewhere) leaves the font as it is.
        Point over = editor.TranslatePoint(new Point(editor.Bounds.Width / 2, editor.Bounds.Height / 2), window)!.Value;
        RawInputModifiers zoom = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        window.MouseWheel(over, new Vector(0, 1), zoom);
        Ui.Settle();
        Assert.Equal(13, editor.FontSize);
        SettingsDialog dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Query = "mouse wheel";
        Ui.Settle();
        Assert.Equal([SettingsWords.WheelLinesLabel.Shown, OperatingSystem.IsMacOS() ? "Change font size with ⌘Mouse Wheel" : "Change font size with Ctrl+Mouse Wheel"], dialog.Shown);
        dialog.Change(s => s with { WheelZoom = true });
        dialog.Ok();
        Ui.Settle();
        for (int notch = 0; notch < 3; notch++)
        {
            window.MouseWheel(over, new Vector(0, 1), zoom);
        }
        window.MouseWheel(over, new Vector(0, -1), zoom);
        Ui.Settle();
        Assert.Equal(15, editor.FontSize);
        Assert.Equal(15, window.Settings.EditorFontSize);

        // The consoles' own size: shown before Apply, kept apart from the editor's and the terminal's, held to the range.
        dialog = window.ShowSettings();
        dialog.Query = "console font size";
        Ui.Settle();
        Assert.Equal(["Console font size"], dialog.Shown);
        CheckBox same = Editor<CheckBox>(dialog, "Console font size");
        Assert.True(same.IsChecked == true && !Editor<NumericUpDown>(dialog, "Console font size").IsEnabled && Editor<NumericUpDown>(dialog, "Console font size").Value == 15,
            "Console font size, never set, is not Same as the editor, greyed at the editor's 15");
        Ui.Click(same);
        Editor<NumericUpDown>(dialog, "Console font size").Value = 18;
        Ui.Settle();
        Assert.True(console.FontSize == 18 && editor.FontSize == 15, $"Console font size 18, unapplied, shows the Run console at {console.FontSize} and the editor at {editor.FontSize}");
        dialog.Ok();
        Ui.Settle();
        Assert.True(window.Settings.ConsoleFontSize == 18 && window.Settings.EditorFontSize == 15 && window.Settings.TerminalFontSize == 13,
            $"Console font size 18 kept the consoles' {window.Settings.ConsoleFontSize}, the editor's {window.Settings.EditorFontSize}, the terminal's {window.Settings.TerminalFontSize}");
        Assert.True(window.RunFromMenu(AppActions.DecreaseFontSize));
        Assert.True(console.FontSize == 18, $"The Run console, given 18, went to {console.FontSize} with the editor's font");
        window.ApplySettings(window.Settings with { ConsoleFontSize = 500 });
        Assert.Equal(AppSettings.MaxFontSize, window.Settings.ConsoleFontSize);
        window.ApplySettings(window.Settings with { ConsoleFontSize = 18, EditorFontSize = 15 });
        window.Close();

        MainWindow again = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        again.Show();
        again.KeepSettings();
        again.OpenFolder(folder);
        again.DockHost.Show(ToolWindowIds.Build);
        Ui.Settle();
        Assert.Equal(15, again.Settings.EditorFontSize);
        Assert.Equal(15, again.EditorArea.CodeEditor.FontSize);
        Assert.True(again.Settings.ConsoleFontSize == 18 && again.BottomPanel.Build.Editor.FontSize == 18,
            $"The next window's consoles are at {again.BottomPanel.Build.Editor.FontSize}, kept as {again.Settings.ConsoleFontSize}, where 18 was set");
        again.ApplySettings(again.Settings with { ConsoleFontSize = null });
        Assert.True(again.BottomPanel.Build.Editor.FontSize == 15, $"Console font size Same as the editor left the Build console at {again.BottomPanel.Build.Editor.FontSize}, the editor at 15");
        again.Close();
    }

    private void A_shortcut_set_in_the_keymap_runs_its_action_and_one_taken_from_another_action_leaves_it()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        MainWindow window = Open();
        window.OpenFile(Path.Combine(folder, "One.cs"));
        Ui.Settle();
        string mine = OperatingSystem.IsMacOS() ? "meta alt shift J" : "control alt shift J";
        try
        {
            SettingsDialog dialog = window.ShowSettings();
            Ui.Settle();
            dialog.Rebind(AppActions.SplitRight, mine);
            string saveAll = Ui.Shortcut(AppActions.SaveAll);
            dialog.Rebind(AppActions.SplitDown, saveAll);
            Assert.Empty(AppActions.Keymap(dialog.Working.Shortcuts).ShortcutsFor(AppActions.SaveAll));
            dialog.Ok();
            Ui.Settle();

            Ui.Press(window, mine);
            Assert.Equal(2, window.EditorArea.Groups.Count);
            Ui.Press(window, saveAll);
            Assert.True(window.EditorArea.Groups.Count == 3, "Save All's old keys, given to Split Down, split nothing");
        }
        finally
        {
            // The keymap in force is the process's; the next test starts on the platform's own.
            window.ApplySettings(new AppSettings());
            window.Close();
        }
    }

    /// <summary>The browser debugging was given, kept as debugBrowser, is Settings' Browser, the one pages open and are
    /// debugged in: Settings | Run shows it there, the system's default browser said where it is empty, and a change to it is
    /// kept under browser alone. Line numbers kept as not shown (showLineNumbers false) are Line numbers' Off, which the
    /// editor and Settings | Editor show, kept under lineNumbers alone, and a main menu kept as a menu bar is one still. The program a row runs when empty is looked for off
    /// the window's thread: Settings opens without a search for Godot there, and shows the Godot found once looked for.</summary>
    private void The_browser_kept_for_debugging_and_line_numbers_kept_shown_or_not_are_what_settings_shows_and_keeps_under_their_names_and_no_program_row_looks_on_the_windows_thread()
    {
        string file = Path.Combine(settings, StateStore.SettingsFile);
        string line = $"\"{Path.Combine(folder, "Chrome Dev", "chrome")}\" --lang=fr";
        File.WriteAllText(file, new JsonObject { ["version"] = AppSettings.Upgrades.Count, ["debugBrowser"] = line, ["showLineNumbers"] = false, ["mainMenuBar"] = true }.ToJsonString());
        MainWindow window = Open();
        try
        {
            window.KeepSettings();
            Assert.Equal(line, window.Settings.Browser);
            Assert.True(window.Settings.LineNumbers == LineNumbering.Off && window.EditorArea.CodeEditor.LineNumbers == LineNumbering.Off,
                $"Line numbers kept as not shown read as {window.Settings.LineNumbers}, the editor numbering {window.EditorArea.CodeEditor.LineNumbers}: the person's choice was lost");
            Assert.Equal(MainMenuLook.MenuBar, window.Settings.MainMenuLook);
            JsonObject unset = new() { ["mainMenuBar"] = false };
            AppSettings.Renamed(unset);
            Assert.True(unset.Count == 0, $"A main menu nobody set as a bar is kept as {unset.ToJsonString()}, so no theme could give it");
            // XAML's choice of applying a save and C#'s became one: as kept, C#'s and XAML's, then what they come to.
            Cases.Each<(bool? Code, bool? Xaml, bool Persons, bool Repositorys)>(
                [(false, true, true, false), (true, true, true, true), (true, false, false, false), (false, false, false, false), (null, false, false, false), (null, null, true, true)], row =>
                {
                    JsonObject kept = [];
                    if (row.Code is { } code)
                    {
                        kept["hotReloadOnSave"] = code;
                    }
                    if (row.Xaml is { } xaml)
                    {
                        kept["xamlHotReloadOnSave"] = xaml;
                    }
                    IReadOnlyDictionary<string, JsonElement> shared = RepositorySettings.Named(kept.ToDictionary(k => k.Key, k => JsonSerializer.SerializeToElement(k.Value)));
                    AppSettings.Renamed(kept);
                    Assert.Equal(row.Persons, kept["hotReloadOnSave"]?.GetValue<bool>() ?? new AppSettings().HotReloadOnSave);
                    Assert.Equal(row.Repositorys, shared.TryGetValue("hotReloadOnSave", out JsonElement repositorys) ? repositorys.GetBoolean() : new AppSettings().HotReloadOnSave);
                    Assert.False(kept.ContainsKey("xamlHotReloadOnSave") || shared.ContainsKey("xamlHotReloadOnSave"), "XAML's own choice is still kept beside the one");
                }, row => $"C# {row.Code}, XAML {row.Xaml}");
            int searched = Passenger.Core.GodotExecutables.SearchedOnThisThread;
            SettingsDialog dialog = window.ShowSettings();
            Ui.Settle();
            dialog.Page = SettingsDialog.GodotPage;
            Ui.Settle();
            Assert.True(Passenger.Core.GodotExecutables.SearchedOnThisThread == searched, "Settings looked for Godot on the window's thread as it opened, "
                + "which walks every PATH folder and the Applications folders while the window draws nothing");
            string godot = GodotLaunch.Found(null) is { Exists: true } found ? found.Executable : "Not found";
            Assert.Equal(godot, Editor<TextBox>(dialog, Declared.GodotExecutable.Row!.Label.English).PlaceholderText);
            dialog.Page = SettingsDialog.EditorPage;
            Ui.Settle();
            ComboBox numbers = Editor<ComboBox>(dialog, Declared.LineNumbers.Row!.Label.English);
            Assert.True(Chosen(numbers) == SettingsWords.LineNumbersOff.Shown && Choices(numbers).Length == 3,
                $"Settings | Editor's Line numbers shows \"{Chosen(numbers)}\" of [{string.Join(", ", Choices(numbers))}], where they were kept as not shown");
            dialog.Page = SettingsDialog.RunPage;
            Ui.Settle();
            TextBox browser = Editor<TextBox>(dialog, PageBrowsers.Row.English);
            Assert.True(browser.Text == line && browser.PlaceholderText == PageBrowsers.SystemDefault.English,
                $"Settings | Run's Browser shows \"{browser.Text}\" over \"{browser.PlaceholderText}\", where the browser kept for debugging is {line}");
            browser.Text = $"{line} --incognito";
            Ui.Settle();
            dialog.Ok();
            Ui.Settle();
            Assert.Equal($"{line} --incognito", window.Settings.Browser);
            StateStore.Open(settings).Settings.Flush();
            JsonObject written = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            Assert.True(written["browser"]?.GetValue<string>() == $"{line} --incognito" && !written.ContainsKey("debugBrowser"),
                $"settings.json keeps the browser so: {written.ToJsonString()}");
            Assert.True(written["lineNumbers"]?.GetValue<string>() == nameof(LineNumbering.Off) && !written.ContainsKey("showLineNumbers"),
                $"settings.json keeps the line numbers so: {written.ToJsonString()}");
            Assert.True(written["mainMenuLook"]?.GetValue<string>() == nameof(MainMenuLook.MenuBar) && !written.ContainsKey("mainMenuBar"),
                $"settings.json keeps the main menu so: {written.ToJsonString()}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A shortcut kept under an action's former id, reset in the keymap, stays reset: settings.json is written with
    /// the former id gone, so the next window, reading it again, gives the action nothing.</summary>
    private void A_shortcut_kept_under_an_actions_former_id_stays_reset_once_reset_and_read_again()
    {
        string file = Path.Combine(settings, StateStore.SettingsFile);
        string keys = OperatingSystem.IsMacOS() ? "meta alt shift K" : "control alt shift K";
        File.WriteAllText(file, new JsonObject
        {
            ["version"] = AppSettings.Upgrades.Count,
            ["shortcuts"] = new JsonObject { ["app.aspire.debug"] = new JsonArray(keys) },
        }.ToJsonString());
        try
        {
            MainWindow window = Open();
            window.KeepSettings();
            Assert.True(Binds(window, keys), "The shortcut kept under app.aspire.debug did not bind Debug Service, so the test showed nothing");
            SettingsDialog dialog = window.ShowSettings();
            Ui.Settle();
            dialog.Query = "debug service";
            Ui.Settle();
            dialog.Page = SettingsDialog.KeymapPage;
            Ui.Settle();
            Ui.ChooseFromRowMenu(dialog.KeymapList, dialog.KeymapRow(AppActions.ServiceDebug), "Reset Shortcuts");
            dialog.Ok();
            Ui.Settle();
            Assert.False(Binds(window, keys), "Reset Shortcuts left Debug Service the shortcut kept under app.aspire.debug");
            window.Close();
            string written = File.ReadAllText(file);
            Assert.True(!written.Contains("app.aspire.debug", StringComparison.Ordinal), $"settings.json still keeps the shortcut under the former id once reset:\n{written}");

            MainWindow again = Open();
            again.KeepSettings();
            Assert.False(Binds(again, keys), $"Read again, settings.json gives Debug Service back the shortcut reset:\n{written}");
            again.Close();
        }
        finally
        {
            ProcessSettings.PutKeymapBack();
        }
    }

    /// <summary>A shell path naming no program ("" alone) is refused where it is set: Settings says why under its box and
    /// greys OK and Apply, putting nothing in force. Met in settings.json, a new terminal tab says why no shell started
    /// (where its start threw, unsaid), Settings shows why under the box, and a shell named there starts. A path to a
    /// program not there is taken, and the tab of the shell it could not start stays, saying so, where it closed unsaid.</summary>
    private void A_shell_path_naming_no_program_is_refused_in_settings_and_a_terminal_tab_met_with_it_says_why()
    {
        string plain = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh";
        MainWindow window = Open();
        try
        {
            SettingsDialog dialog = TerminalPage(window);
            // The shells this machine has are offered, one chosen the setting's line, a line still typed (#3055).
            ComboBox shells = Editor<ComboBox>(dialog, SettingsWords.TerminalShellLabel.Shown);
            string[] installed = OperatingSystem.IsWindows() ? [] : [.. Passenger.Terminal.InstalledShells.Listed(File.ReadAllText(Passenger.Terminal.InstalledShells.ShellsFile), File.Exists)];
            Ui.WaitFor(() => shells.ItemCount > 0, "the installed shells to be offered");
            string[] offered = [.. shells.Items.OfType<string>()];
            Assert.True(OperatingSystem.IsWindows() ? offered.Any(s => s.Contains("cmd.exe", StringComparison.OrdinalIgnoreCase)) : offered.SequenceEqual(installed),
                $"Shell offers [{string.Join(", ", offered)}], not the shells {(OperatingSystem.IsWindows() ? "Windows has" : $"{Passenger.Terminal.InstalledShells.ShellsFile} names: [{string.Join(", ", installed)}]")}");
            shells.SelectedItem = offered[^1];
            Ui.Settle();
            Assert.Equal(offered[^1], dialog.Working.TerminalShell);
            Ui.Click(ShellPath(dialog));
            // An editable drop-down is a field: its row's width, one frame with the keys at every focused field's weight (#3055).
            Thickness focused = (Thickness)dialog.FindResource(TokenKeys.FocusedEdge)!;
            Border frame = shells.GetVisualDescendants().OfType<Border>().First(b => b.Name == "Background");
            Border inner = ShellPath(dialog).GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_BorderElement");
            Assert.True(Math.Abs(shells.Bounds.Width - OptionRow.EditorWidth) < 0.5 && frame.BorderThickness == focused && inner.Background is null or ISolidColorBrush { Color.A: 0 },
                $"The Shell drop-down with the keys is {shells.Bounds.Width} wide, framed {frame.BorderThickness} over its text box's ground {inner.Background}, "
                + $"where a field stands {OptionRow.EditorWidth} wide, framed {focused} alone");
            NumericUpDown size = Editor<NumericUpDown>(dialog, SettingsWords.TerminalFontSizeLabel.Shown);
            Ui.Click(size);
            Assert.True(size.BorderThickness == focused, $"A number box with the keys is framed {size.BorderThickness}, where every focused field's frame is {focused}");
            Ui.Click(ShellPath(dialog));
            Ui.Press(dialog, Ui.Command("A"));
            dialog.KeyTextInput("\"\"");
            Ui.Settle();
            Assert.True(ShellProblem(dialog) == "This names no program to start: the program's path comes first, its arguments after it",
                $"Settings said nothing under a shell path naming no program: {ShellProblem(dialog)}");
            Assert.False(Footer(dialog, "OK").IsEffectivelyEnabled || Footer(dialog, "Apply").IsEffectivelyEnabled,
                "OK and Apply could put in force a shell path naming no program");
            DialogButtonsTests.Check(dialog);
            dialog.Ok();
            Ui.Settle();
            Assert.True(dialog.IsVisible && window.Settings.TerminalShell is null, $"OK took a shell path naming no program: {window.Settings.TerminalShell}");
            dialog.Close();
        }
        finally
        {
            window.Close();
        }

        File.WriteAllText(Path.Combine(settings, StateStore.SettingsFile),
            new JsonObject { ["version"] = AppSettings.Upgrades.Count, ["terminalShell"] = "\"\"" }.ToJsonString());
        MainWindow again = Open();
        try
        {
            again.KeepSettings();
            again.Perform(AppActions.NewTerminalSession);
            Ui.WaitFor(() => again.TerminalPanel.Active is { } shell && TerminalTests.Screen(shell).Contains("could not start", StringComparison.Ordinal),
                () => $"the new terminal tab to say why no shell started: {string.Join(", ", again.TerminalPanel.Tabs.Select(t => t.Name))}");
            string said = TerminalTests.Screen(again.TerminalPanel.Active!);
            string why = Passenger.App.ToolWindows.ToolWindowWords.ShellUnstarted(Passenger.App.ToolWindows.ToolWindowWords.ShellPathNamesNone(SettingsDialog.PlaceOf(SettingsDialog.TerminalPage, SettingsWords.TerminalShellLabel))).Shown;
            Assert.True(said.Replace("\n", string.Empty, StringComparison.Ordinal).Contains(why, StringComparison.Ordinal),
                $"The terminal tab met with a shell path naming no program said:\n{said}");

            SettingsDialog dialog = TerminalPage(again);
            TextBox path = ShellPath(dialog);
            Assert.True(path.Text == "\"\"" && ShellProblem(dialog) is not null, $"Settings showed the kept shell path as {path.Text}, saying {ShellProblem(dialog)}");
            Ui.Click(path);
            path.SelectAll();
            dialog.KeyTextInput(plain);
            Ui.Settle();
            Assert.True(ShellProblem(dialog) is null && Footer(dialog, "OK").IsEffectivelyEnabled, $"Settings refused the shell path {path.Text}: {ShellProblem(dialog)}");
            dialog.Ok();
            Ui.Settle();
            Assert.Equal(plain, again.Settings.TerminalShell);
            again.Perform(AppActions.NewTerminalSession);
            Ui.WaitFor(() => again.TerminalPanel.Active is { IsRunning: true }, () => $"{plain} to start in a new terminal tab");

            // A path to a program not there is taken, as it may come later; the tab of the shell it could not start stays, saying so.
            string missing = OperatingSystem.IsWindows() ? @"C:\no-such-folder\no-such-shell.exe" : "/no-such-folder/no-such-shell";
            dialog = TerminalPage(again);
            path = ShellPath(dialog);
            Ui.Click(path);
            path.SelectAll();
            dialog.KeyTextInput(missing);
            Ui.Settle();
            string notThere = SettingsWords.ShellNotThere(Words.Verbatim(missing)).Shown;
            Ui.WaitFor(() => dialog.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == notThere),
                $"the Shell row to say {missing} is not there, as Godot's and Unity's rows say theirs");
            dialog.Ok();
            Ui.Settle();
            again.Perform(AppActions.NewTerminalSession);
            Ui.WaitFor(() => again.TerminalPanel.Active is { IsRunning: false } shell && TerminalTests.Screen(shell).Contains("Passenger could not start a shell", StringComparison.Ordinal),
                () => $"the tab of {missing}, which is not there, to say no shell started; the tabs: {string.Join(", ", again.TerminalPanel.Tabs.Select(t => t.Name))}");
            Ui.Settle();
            Assert.True(again.TerminalPanel.Tabs.Count == 3 && again.TerminalPanel.ActiveTab is { HasEnded: true },
                $"The tab of a shell that could not start did not stay, muted: {string.Join(", ", again.TerminalPanel.Tabs.Select(t => $"{t.Name} {t.HasEnded}"))}");
        }
        finally
        {
            again.Close();
        }

        static SettingsDialog TerminalPage(MainWindow window)
        {
            SettingsDialog dialog = window.ShowSettings();
            Ui.Settle();
            dialog.Page = SettingsDialog.TerminalPage;
            Ui.Settle();
            return dialog;
        }

        static TextBox ShellPath(SettingsDialog dialog) =>
            ((Visual)dialog.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == SettingsWords.TerminalShellLabel.Shown).Parent!).GetVisualDescendants().OfType<TextBox>().First();

        static string? ShellProblem(SettingsDialog dialog) =>
            dialog.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.IsEffectivelyVisible && t.Text?.Contains("no program to start", StringComparison.Ordinal) == true)?.Text;
    }

    /// <summary>The dialog's footer button of these words.</summary>
    private static Button Footer(SettingsDialog dialog, string words) => dialog.GetVisualDescendants().OfType<Button>().First(b => b.Content as string == words);

    /// <summary>Whether a window's keymap gives Debug Service the keys.</summary>
    private static bool Binds(MainWindow window, string keys) =>
        window.Actions.Keymap.ShortcutsFor(AppActions.ServiceDebug).Any(s => s.First.Notation() == Passenger.Editor.Shortcut.Parse(keys).First.Notation());

    /// <summary>Another Passenger's change to settings.json that the watcher never heard is followed all the same: read again
    /// as the watcher says it overflowed, and, for a change dropped without a word, as the window comes in front. The
    /// watcher stops hearing while the file changes, so each change is lost as a dropped event loses it.</summary>
    private void A_change_to_settings_json_the_watcher_lost_is_followed_as_it_overflows_and_as_the_window_comes_in_front()
    {
        MainWindow window = Open();
        window.KeepSettings();
        StateStore store = StateStore.Open(settings);
        string file = Path.Combine(settings, StateStore.SettingsFile);
        WatchedFile watched = store.Settings.Watched ?? throw new InvalidOperationException($"{file} is not watched");
        IDisposable deaf = watched.Deaf();
        try
        {
            window.ApplySettings(window.Settings with { EditorFontSize = 15 });
            store.Settings.Flush();

            WrittenElsewhere(file, 21);
            watched.Fail();
            Ui.WaitFor(() => window.EditorArea.CodeEditor.FontSize == 21,
                $"the window to follow another Passenger's change to settings.json, lost in the watcher's overflow (its font is {window.EditorArea.CodeEditor.FontSize})");

            WrittenElsewhere(file, 19);
            Ui.Settle();
            Assert.True(window.EditorArea.CodeEditor.FontSize == 21, "settings.json was read again with its watcher deaf and no word of a change");
            window.Activate();
            Ui.WaitFor(() => window.EditorArea.CodeEditor.FontSize == 19,
                $"the window come in front to follow another Passenger's change to settings.json, dropped without a word (its font is {window.EditorArea.CodeEditor.FontSize})");
        }
        finally
        {
            deaf.Dispose();
            store.Release();
            window.Close();
        }
    }

    /// <summary>The window's own change to the settings is never read back from settings.json: neither as the window comes in
    /// front nor as the watcher says it overflowed. The file is changed after the window's write with its last write and
    /// length kept, which only a read would find; the window's next change, which reads the file first, finds it.</summary>
    private void The_windows_own_change_to_settings_json_is_not_read_back_as_the_window_comes_in_front()
    {
        MainWindow window = Open();
        window.KeepSettings();
        StateStore store = StateStore.Open(settings);
        string file = Path.Combine(settings, StateStore.SettingsFile);
        WatchedFile watched = store.Settings.Watched ?? throw new InvalidOperationException($"{file} is not watched");
        // Deaf, so its word of the window's own write, which comes when the system sends it, is no part of the test.
        IDisposable deaf = watched.Deaf();
        try
        {
            window.ApplySettings(window.Settings with { EditorFontSize = 15 });
            store.Settings.Flush();
            ChangedUnstamped(file, 16);

            window.Activate();
            Ui.Settle();
            Assert.True(window.EditorArea.CodeEditor.FontSize == 15, "settings.json was read again as the window came in front, though only the window's own change had moved it");
            watched.Fail();
            Ui.Settle();
            Assert.True(window.EditorArea.CodeEditor.FontSize == 15, "settings.json was read again as its watcher overflowed, though only the window's own change had moved it");

            window.ApplySettings(window.Settings with { LineNumbers = LineNumbering.Off });
            Assert.True(window.EditorArea.CodeEditor.FontSize == 16,
                $"The window's next change did not find the font settings.json was given under its stamp (its font is {window.EditorArea.CodeEditor.FontSize}), so the test showed nothing of what is read");
        }
        finally
        {
            deaf.Dispose();
            store.Release();
            window.Close();
        }
    }

    /// <summary>A watched file its owner puts in place itself is told as moved by no look, neither one that comes between its
    /// saying so and the file's coming, as a watch the system is behind with looks again and again, nor any after; another
    /// program's write of it is told.</summary>
    private void A_file_its_owner_writes_is_told_as_moved_by_no_look_whenever_it_comes()
    {
        string file = TestFolders.Write(TestFolders.Create("watched-file-"), "kept.json", "before\n");
        int told = 0;
        using WatchedFile watched = new(file, "A test's file", _ =>
        {
            Interlocked.Increment(ref told);
            return true;
        }, asSeen: true);
        using IDisposable deaf = watched.Deaf();
        string coming = TestFolders.Write(Path.GetDirectoryName(file)!, "coming.json", "its owner's\n");
        watched.Writing(FileStamp.Of(coming)!.Value);
        Look();
        AtomicFile.Move(coming, file);
        Look();
        Look();
        Assert.True(told == 0, $"A file its owner wrote was told as moved {told} times");
        File.WriteAllText(file, "another program's\n");
        Look();
        Assert.True(told == 1, $"Another program's write of the file was told {told} times, not once");

        void Look()
        {
            watched.Fail();
            Ui.Settle();
        }
    }

    /// <summary>settings.json kept as a link into a dotfiles folder: another Passenger's change, written to the file the link
    /// names, is followed each time the window comes in front, though no watcher of the state folder hears a write there
    /// and the link itself stays as it was made.</summary>
    private void A_change_to_settings_json_kept_as_a_link_is_followed_each_time_the_window_comes_in_front()
    {
        string dotfiles = TestFolders.Create("dotfiles-");
        MainWindow window = Open();
        window.KeepSettings();
        StateStore store = StateStore.Open(settings);
        string file = Path.Combine(settings, StateStore.SettingsFile);
        string kept = Path.Combine(dotfiles, StateStore.SettingsFile);
        try
        {
            window.ApplySettings(window.Settings with { EditorFontSize = 15 });
            store.Settings.Flush();
            File.Move(file, kept);
            TestFolders.Link(file, kept);
            window.Activate();
            Ui.Settle();

            foreach (int size in (int[])[21, 19])
            {
                WrittenElsewhere(kept, size);
                window.Activate();
                Ui.WaitFor(() => window.EditorArea.CodeEditor.FontSize == size,
                    () => $"the window come in front to follow another Passenger's change to the settings.json a link names, to {size} (its font is {window.EditorArea.CodeEditor.FontSize})");
            }
        }
        finally
        {
            store.Release();
            window.Close();
            TestFolders.Delete(dotfiles);
        }
    }

    /// <summary>settings.json with the editor's font changed in place, its last write and length as they were: a change only a
    /// read of the file finds.</summary>
    private static void ChangedUnstamped(string file, int fontSize)
    {
        FileInfo was = new(file);
        (DateTime written, long length) = (was.LastWriteTimeUtc, was.Length);
        string text = Ui.Shared(file);
        string changed = System.Text.RegularExpressions.Regex.Replace(text, @"(""editorFontSize"":\s*)\d\d\b", $"${{1}}{fontSize}");
        Assert.True(changed != text && changed.Length == text.Length, $"settings.json holds no two-digit editorFontSize to change in place:\n{text}");
        File.WriteAllText(file, changed);
        File.SetLastWriteTimeUtc(file, written);
        FileInfo now = new(file);
        Assert.True((now.LastWriteTimeUtc, now.Length) == (written, length), $"settings.json's last write and length moved as it was changed in place: {now.LastWriteTimeUtc:o} {now.Length}, not {written:o} {length}");
    }

    /// <summary>settings.json with the editor's font changed, as another Passenger writes it: a temporary file moved over it.</summary>
    private static void WrittenElsewhere(string file, int fontSize)
    {
        JsonObject changed = (JsonObject)JsonNode.Parse(Ui.Shared(file))!;
        changed["editorFontSize"] = fontSize;
        string written = file + ".other.tmp";
        File.WriteAllText(written, changed.ToJsonString());
        File.Move(written, file, overwrite: true);
    }

    /// <summary>The first row of the terminal's font list, which follows the editor's.</summary>
    private const string TerminalFollows = "Same as the editor";

    private static string OtherTerminalFont()
    {
        IReadOnlyList<string> installed = Ui.Await(CodeFonts.InstalledAsync(), "the installed monospaced fonts");
        Assert.SkipWhen(installed.Count == 0, "No monospaced font is installed beside the one Passenger carries");
        return installed[0];
    }

    /// <summary>The page's Font family drop-down, once the installed fonts fill it.</summary>
    private static ComboBox FontList(SettingsDialog dialog)
    {
        ComboBox box = Editor<ComboBox>(dialog, "Font family");
        IReadOnlyList<string> installed = Ui.Await(CodeFonts.InstalledAsync(), "the installed monospaced fonts");
        Ui.WaitFor(() => installed.All(name => box.Items.Cast<object?>().Any(i => i?.ToString() == name)), "the installed monospaced fonts to fill Settings' list");
        return box;
    }

    /// <summary>Chooses a drop-down's row by the words it shows, as a person does: the list opened, the row scrolled to and
    /// clicked; the row's words, as shown.</summary>
    internal static TextBlock ChooseRow(ComboBox box, string shown)
    {
        Ui.Click(box);
        Ui.WaitFor(() => box.IsDropDownOpen, "the drop-down to open");
        int at = box.Items.Cast<object?>().Select(i => i?.ToString()).ToList().IndexOf(shown);
        Assert.True(at >= 0, $"The drop-down has no row {shown}: {string.Join(", ", box.Items.Cast<object?>())}");
        box.ScrollIntoView(at);
        Ui.Settle();
        Control row = Assert.IsAssignableFrom<Control>(box.ContainerFromIndex(at));
        TextBlock words = row.GetVisualDescendants().OfType<TextBlock>().First();
        Assert.Equal(shown, words.Text);
        Ui.Click(row);
        Assert.False(box.IsDropDownOpen, $"Choosing {shown} left the drop-down open");
        return words;
    }

    private static TextBlock RegexToggle(Visual within) => within.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == ".*");

    /// <summary>At its smallest size, and at its own, no row of any page runs under the page's scroll bar, which shows over
    /// the page's right: every label, editor and note keeps to the left of where the bar stands, so a note's last words are
    /// never drawn under its thumb.</summary>
    private static void No_row_of_any_page_runs_under_its_scroll_bar_at_the_dialogs_smallest_size_or_its_own(MainWindow window)
    {
        SettingsDialog dialog = window.ShowSettings();
        try
        {
            List<string> under = [];
            foreach ((double width, double height) in new[] { (dialog.Width, dialog.Height), (dialog.MinWidth, dialog.MinHeight) })
            {
                dialog.Width = width;
                dialog.Height = height;
                Ui.Settle();
                bool scrolled = false;
                foreach (string page in dialog.Pages.ToList())
                {
                    dialog.Page = page;
                    Ui.Settle();
                    ScrollViewer scroll = dialog.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.Content is StackPanel && s.IsEffectivelyVisible);
                    ScrollBar bar = scroll.GetVisualDescendants().OfType<ScrollBar>().First(b => b.Orientation == Avalonia.Layout.Orientation.Vertical);
                    scrolled |= bar.IsEffectivelyVisible;
                    // Where the bar stands, shown or not: the scroller's right, its own width in.
                    double barLeft = scroll.Bounds.Width - bar.Width;
                    foreach (Control row in ((StackPanel)scroll.Content!).Children.Where(r => r.IsEffectivelyVisible))
                    {
                        Rect at = new Rect(row.Bounds.Size).TransformToAABB(row.TransformToVisual(scroll)!.Value);
                        if (at.Right > barLeft + 0.5)
                        {
                            string words = row.GetSelfAndVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => !string.IsNullOrEmpty(t.Text))?.Text ?? string.Empty;
                            under.Add($"{width:0} wide, {page}: '{words[..Math.Min(words.Length, 40)]}' to {at.Right:0}, the bar from {barLeft:0}");
                        }
                    }
                }
                Assert.True(scrolled, $"At {width:0} by {height:0} no page of Settings scrolled, so none showed its scroll bar to keep clear of");
            }
            Assert.True(under.Count == 0, $"These rows of Settings run under the page's scroll bar, their right drawn under its thumb:\n{string.Join("\n", under.Take(40))}");
        }
        finally
        {
            dialog.Close();
        }
    }

    internal static SettingsDialog TerminalDialog(MainWindow window)
    {
        SettingsDialog dialog = window.ShowSettings();
        dialog.Page = SettingsDialog.TerminalPage;
        Ui.Settle();
        return dialog;
    }

    /// <summary>A page's row in Settings' tree, as listed.</summary>
    private static ListBoxItem PageRow(SettingsDialog dialog, string page) =>
        dialog.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext is SettingsDialog.PageRow row && row.Page == page);

    /// <summary>What edits an option, beside its label in the page shown.</summary>
    internal static T Editor<T>(SettingsDialog dialog, string label) where T : Control =>
        ((Visual)dialog.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == label).Parent!).GetVisualDescendants().OfType<T>().First();

    /// <summary>The words a drop-down shows closed, its choice's, as the person reads them.</summary>
    internal static string? Chosen(ComboBox box) => box.SelectionBoxItem as string;

    /// <summary>The words of each of a drop-down's choices, as its list shows them.</summary>
    internal static string?[] Choices(ComboBox box) => [.. box.Items.Select(i => (i is ContentControl { Content: var words } ? words : i)?.ToString())];

    /// <summary>The drop-down's choice of these words chosen, as a person picks it from its list.</summary>
    internal static void Choose(ComboBox box, string words) => box.SelectedIndex = Array.IndexOf(Choices(box), words) is >= 0 and int at ? at
        : throw new Xunit.Sdk.XunitException($"The drop-down offers [{string.Join(", ", Choices(box))}], no \"{words}\"");

    private MainWindow Open()
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }
}
