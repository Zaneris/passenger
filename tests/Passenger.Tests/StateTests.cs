using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Docking;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>The IDE's own state, in one store in its state folder: a file that does not read is set aside, said in
/// the status bar and logged, never written over, and one read again that does not read said too; a value of the wrong
/// kind is passed over alone; a later build's values and a hand edit out of range stay in the file while the window
/// uses what it can; two windows' changes are both kept; what a person kept before the store is there on the first
/// run; a folder's tabs (whatever was open before it), breakpoints and bookmarks come back with it; and every folder opens
/// on the person's one layout.</summary>
public sealed class StateTests : IDisposable
{
    private readonly string folder = TestFolders.Create("folder-");
    private readonly string settings = TestFolders.Create("settings-");

    public void Dispose()
    {
        TestFolders.Delete(folder);
        TestFolders.Delete(settings);
    }

    /// <summary>The gate's seven checks of what the state keeps, as one flow: a hand edit set aside, values out of
    /// range kept, a dotfiles link followed, breakpoints, bookmarks and tabs coming back with their folder, every folder
    /// on the person's one layout, and a layout reaching every window.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_kept_state_holds_as_one_flow()
    {
        Flow.StepApart<StateTests>("a settings file a hand edit left not reading is set aside by the next change and the status bar says where it went", t => t.A_settings_file_a_hand_edit_left_not_reading_is_set_aside_by_the_next_change_and_the_status_bar_says_where_it_went());
        Flow.StepApart<StateTests>("a later builds values and a hand edit out of range stay in the file while the window uses what it can", t => t.A_later_builds_values_and_a_hand_edit_out_of_range_stay_in_the_file_while_the_window_uses_what_it_can());
        Flow.StepApart<StateTests>("Settings kept in a dotfiles folder through a symlink take each change there and the link stays", t => t.Settings_kept_in_a_dotfiles_folder_through_a_symlink_take_each_change_there_and_the_link_stays());
        Flow.StepApart<StateTests>("breakpoints and bookmarks come back when the folder opens again and go when another opens", t => t.Breakpoints_and_bookmarks_come_back_when_the_folder_opens_again_and_go_when_another_opens());
        Flow.StepApart<StateTests>("a folder opens with its own tabs whatever was open before it which stays beside them", t => t.A_folder_opens_with_its_own_tabs_whatever_was_open_before_it_which_stays_beside_them());
        Flow.StepApart<StateTests>("every folder opens on the persons one layout and one an earlier Passenger kept for a folder is passed over", t => t.Every_folder_opens_on_the_persons_one_layout_and_one_an_earlier_Passenger_kept_for_a_folder_is_passed_over());
        Flow.StepApart<StateTests>("a layout kept for a screen no longer there or by a later build opens every tool window where it can be reached", t => t.A_layout_kept_for_a_screen_no_longer_there_or_by_a_later_build_opens_every_tool_window_where_it_can_be_reached());
    }

    /// <summary>A settings file a crash cut short is set aside and never written over, a value of the wrong kind passed
    /// over alone, a change made while the file is held reaching it once let go, even as Passenger closes, and what was
    /// kept before the store there on the first run, as one flow, each step the check one test made in an instance of
    /// its own.</summary>
    [AvaloniaFact]
    public void Settings_and_state_never_lose_a_change_or_a_hand_edit()
    {
        Flow.StepApart<StateTests>("the project caches set serialize nothing on the windows thread keep another windows changes and read older files",
            t => t.The_project_caches_set_serialize_nothing_on_the_windows_thread_keep_another_windows_changes_and_read_older_files());
        Flow.StepApart<StateTests>("a settings file a crash cut short is set aside said in the status bar and logged and never written over", t => t.A_settings_file_a_crash_cut_short_is_set_aside_said_in_the_status_bar_and_logged_and_never_written_over());
        Flow.StepApart<StateTests>("a settings value of the wrong kind is passed over alone and a hand edit that does not read is said as it is read again", t => t.A_settings_value_of_the_wrong_kind_is_passed_over_alone_and_a_hand_edit_that_does_not_read_is_said_as_it_is_read_again());
        Flow.StepApart<StateTests>("a change made while settings json is held reaches the file once it is let go", t => t.A_change_made_while_settings_json_is_held_reaches_the_file_once_it_is_let_go());
        Flow.StepApart<StateTests>("changes written at once while the file is held each reach it once let go", t => t.Changes_written_at_once_while_the_file_is_held_each_reach_it_once_let_go());
        Flow.StepApart<StateTests>("a change lands at once while another program reads the file sharing its deletion", t => t.A_change_lands_at_once_while_another_program_reads_the_file_sharing_its_deletion());
        Flow.StepApart<StateTests>("a change refused as Passenger closes lands as it ends once the file is let go", t => t.A_change_refused_as_Passenger_closes_lands_as_it_ends_once_the_file_is_let_go());
        Flow.StepApart<StateTests>("what a person kept before the store is there on the first run", t => t.What_a_person_kept_before_the_store_is_there_on_the_first_run());
        Flow.StepApart<StateTests>("two passengers asking different first time questions of one folder each keep the other's asked", t => t.Two_passengers_asking_different_first_time_questions_of_one_folder_each_keep_the_others_asked());
    }

    /// <summary>A folder's tabs, splits and carets come back as it opens again, its documents read off the window's
    /// thread and let go once no window has it, its tests' results kept, as one flow, each step in an instance of its
    /// own.</summary>
    [AvaloniaFact]
    public void A_folders_tabs_documents_and_tests_come_back_as_it_opens_again()
    {
        Flow.StepApart<StateTests>("a folders tabs splits and carets come back when it opens again after another in the same window and a new one", t => t.A_folders_tabs_splits_and_carets_come_back_when_it_opens_again_after_another_in_the_same_window_and_a_new_one());
        Flow.StepApart<StateTests>("a folders documents leave the store once no window has the folder open", t => t.A_folders_documents_leave_the_store_once_no_window_has_the_folder_open());
        Flow.StepApart<StateTests>("a folders kept documents are read off the windows thread as it opens and all come back", t => t.A_folders_kept_documents_are_read_off_the_windows_thread_as_it_opens_and_all_come_back());
        Flow.StepApart<StateTests>("a kept tests code read otherwise goes and its results stay", t => t.A_kept_tests_code_read_otherwise_goes_and_its_results_stay());
        Flow.StepApart<StateTests>("numbered bookmarks are set and gone to by their digits and come back with the folder", t => t.Numbered_bookmarks_are_set_and_gone_to_by_their_digits_and_come_back_with_the_folder());
    }

    /// <summary>Ctrl+Shift and a digit sets that digit's bookmark on the caret's line, taking it from where it was, its digit
    /// drawn in the gutter; Ctrl and the digit goes to it from any file, and the numbered bookmarks come back with their
    /// folder (#2313).</summary>
    private void Numbered_bookmarks_are_set_and_gone_to_by_their_digits_and_come_back_with_the_folder()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One\n{\n    void M()\n    {\n    }\n}\n");
        File.WriteAllText(Path.Combine(folder, "Two.cs"), "class Two\n{\n}\n");
        MainWindow first = Keeping(folder);
        first.OpenFile(Path.Combine(folder, "One.cs"));
        Ui.Settle();
        first.EditorArea.CodeEditor.Focus();
        first.EditorArea.CodeEditor.GoTo(new TextPosition(1, 0));
        Ui.Press(first, "control shift 1");
        first.EditorArea.CodeEditor.GoTo(new TextPosition(2, 4));
        Ui.Press(first, "control shift 1");
        Assert.True(first.EditorArea.CodeEditor.Decorations.BookmarkMnemonics.SequenceEqual([new KeyValuePair<int, char>(2, '1')]),
            $"Bookmark 1 set on line 2 then on line 3 left the gutter's digits {string.Join(", ", first.EditorArea.CodeEditor.Decorations.BookmarkMnemonics)}, where it moves to line 3 alone");
        first.OpenFile(Path.Combine(folder, "Two.cs"));
        Ui.Settle();
        first.EditorArea.CodeEditor.GoTo(new TextPosition(1, 0));
        Ui.Press(first, "control shift 2");
        Ui.Press(first, "control 1");
        Assert.Equal(("One.cs", 2), (first.EditorArea.Active!.Name, first.EditorArea.CodeEditor.CaretPosition.Line));
        first.Close();

        MainWindow second = Keeping(folder);
        Assert.Equal([("One.cs", 2, (char?)'1'), ("Two.cs", 1, '2')], second.Bookmarks.All.Select(b => (b.Name, b.Line, b.Mnemonic)));
        Ui.Press(second, "control 2");
        Assert.Equal(("Two.cs", 1), (second.EditorArea.Active!.Name, second.EditorArea.CodeEditor.CaretPosition.Line));
        Ui.Press(second, "control shift 2");
        Assert.Null(second.Bookmarks.Numbered('2'));
        second.Close();
    }

    /// <summary>A kept run's code as an earlier build read it compares with nothing read now: left in, every test kept would
    /// read as changed since its run.</summary>
    private void A_kept_tests_code_read_otherwise_goes_and_its_results_stay()
    {
        JsonObject kept = JsonNode.Parse("{\"methods\":{\"Sums.Adds\":{\"ran\":\"2026-11-01T10:00:00+00:00\",\"code\":7,\"results\":[{\"fullyQualifiedName\":\"Sums.Adds\"}]}}}")!.AsObject();
        Passenger.App.Testing.TestResultsState.Upgrades[1](kept);
        JsonObject run = kept["methods"]!["Sums.Adds"]!.AsObject();
        Assert.False(run.ContainsKey("code"), "A kept run still holds a code no read of its test can match");
        Assert.Single(run["results"]!.AsArray());
        Passenger.App.Testing.TestResultsState.Upgrades[1](JsonNode.Parse("{}")!.AsObject());
    }

    private void A_settings_file_a_crash_cut_short_is_set_aside_said_in_the_status_bar_and_logged_and_never_written_over()
    {
        using IDisposable theme = TestsTheme();
        string file = Path.Combine(settings, "settings.json");
        string cut = "{\n  \"version\": 1,\n  \"theme\": \"Light\",\n  \"editorFontSize\": 17,\n  \"shortcuts\": {\n    \"app.editor.spl";
        File.WriteAllText(file, cut);

        MainWindow window = Keeping();
        window.KeepSettings();
        Ui.Settle();
        Assert.Null(window.Settings.EditorFontSize);
        Assert.True(File.Exists(file + ".bad"), "The file that did not read was not set aside: the defaults went over it");
        Assert.Equal(cut, File.ReadAllText(file + ".bad"));
        Assert.False(File.Exists(file), "The defaults were written in place of the file that did not read");
        string log = Ui.IdeLog();
        Assert.Contains("settings.json did not read", log, StringComparison.Ordinal);
        Assert.Contains("set aside as settings.json.bad", log, StringComparison.Ordinal);
        Assert.True(window.Status?.Contains($"settings.json did not read, so its defaults stand: what it held is kept as {file}.bad", StringComparison.Ordinal) == true,
            $"Only the log says the settings were set aside, so the person finds them gone with nothing saying where they went: '{window.Status}'");
        Assert.True(window.StatusPlace?.Name.English == $"show settings.json.bad in {Passenger.App.FileManager.Name.English}",
            $"The status bar's word on the settings set aside goes to '{window.StatusPlace?.Name.English}', not to the file they are kept in");

        window.ApplySettings(window.Settings with { EditorFontSize = 15 });
        window.Close();
        JsonObject written = Read(file);
        Assert.Equal(AppSettings.Upgrades.Count, (int)written["version"]!);
        Assert.Equal(15, (double)written["editorFontSize"]!);
        Assert.Equal(cut, File.ReadAllText(file + ".bad"));
        Assert.Empty(Directory.GetFiles(settings, "*.tmp"));
    }

    private void A_settings_file_a_hand_edit_left_not_reading_is_set_aside_by_the_next_change_and_the_status_bar_says_where_it_went()
    {
        using IDisposable theme = TestsTheme();
        string file = Path.Combine(settings, "settings.json");
        MainWindow window = Keeping();
        window.KeepSettings();
        window.ApplySettings(window.Settings with { EditorFontSize = 15 });
        Ui.WaitFor(() => File.Exists(file), "the settings to be written");

        // Edited by hand while the window is open, a comma too many: the window keeps what it has.
        string broken = "{\n  \"version\": 1,\n  \"editorFontSize\": 18,,\n  \"theme\": \"Light\"\n}\n";
        File.WriteAllText(file, broken);
        Ui.Settle();
        Assert.Equal(15, window.Settings.EditorFontSize);

        window.ApplySettings(window.Settings with { EditorFontSize = 16 });
        Ui.WaitFor(() => File.Exists(file + ".bad"), "the file that did not read to be set aside");
        Assert.Equal(broken, File.ReadAllText(file + ".bad"));
        Ui.WaitFor(() => window.Status?.Contains($"what it held is kept as {file}.bad", StringComparison.Ordinal) == true,
            "the status bar to say the settings were set aside and where");
        window.Close();
    }

    private void A_settings_value_of_the_wrong_kind_is_passed_over_alone_and_a_hand_edit_that_does_not_read_is_said_as_it_is_read_again()
    {
        string file = Path.Combine(settings, "settings.json");
        File.WriteAllText(file, $"{{\n  \"version\": {AppSettings.Upgrades.Count},\n  \"editorFontSize\": \"16\",\n  \"terminalFontSize\": 15,\n  \"editorLineSpacing\": 1.5\n}}\n");
        MainWindow window = Keeping();
        window.KeepSettings();
        Ui.Settle();
        Assert.True((window.Settings.EditorFontSize, window.Settings.TerminalFontSize, window.Settings.EditorLineSpacing) == ((double?)null, 15, 1.5),
            $"A font size written as text took the file's other settings with it: the editor's font {window.Settings.EditorFontSize}, the terminal's {window.Settings.TerminalFontSize}, the line spacing {window.Settings.EditorLineSpacing}");
        Assert.False(File.Exists(file + ".bad"), "settings.json was set aside for one value of the wrong kind");
        Assert.True(window.Status == "settings.json's editorFontSize is \"16\", where a number goes: its default stands",
            $"The status bar says \"{window.Status}\", not which value was passed over and why");
        Assert.True(window.StatusPlace?.Name.English == $"show settings.json in {Passenger.App.FileManager.Name.English}",
            $"The status bar's word on the value passed over goes to '{window.StatusPlace?.Name.English}', not to settings.json");

        // Edited by hand while the window is open, a comma left out: the window keeps what it has, and says why.
        string broken = "{\n  \"version\": 1,\n  \"terminalFontSize\": 17\n  \"editorLineSpacing\": 1.5\n}\n";
        File.WriteAllText(file, broken);
        Ui.WaitFor(() => window.Status?.StartsWith("settings.json does not read (", StringComparison.Ordinal) == true,
            () => $"the status bar to say settings.json, read again, does not read (it says \"{window.Status}\")");
        Assert.True(window.Status!.EndsWith(", at line 4): the values in force stand until it reads", StringComparison.Ordinal),
            $"The status bar says \"{window.Status}\", not where settings.json stops reading and that the values in force stand");
        Assert.Equal(15, window.Settings.TerminalFontSize);

        window.ApplySettings(window.Settings with { EditorFontSize = 16 });
        Ui.WaitFor(() => File.Exists(file + ".bad"), "the file that did not read to be set aside");
        Ui.WaitFor(() => window.Status?.Contains($"settings.json did not read, so what this Passenger has in force is written in its place: what it held is kept as {file}.bad", StringComparison.Ordinal) == true,
            () => $"the status bar to say the values in force were written in place of the file set aside (it says \"{window.Status}\")");
        window.Close();
        JsonObject written = Read(file);
        Assert.True(((double)written["editorFontSize"]!, (double)written["terminalFontSize"]!, (double)written["editorLineSpacing"]!) == (16, 15, 1.5),
            $"settings.json written in place of the one set aside does not hold the values in force: {written.ToJsonString()}");
        Assert.Equal(broken, File.ReadAllText(file + ".bad"));
    }

    private void A_later_builds_values_and_a_hand_edit_out_of_range_stay_in_the_file_while_the_window_uses_what_it_can()
    {
        using IDisposable theme = TestsTheme();
        string file = Path.Combine(settings, "settings.json");
        File.WriteAllText(file, """
            {
              "version": 7,
              "theme": "Sepia",
              "editorFontSize": 1e30,
              "terminalFontSize": 0,
              "minimap": { "side": "right" }
            }
            """);

        MainWindow window = Keeping();
        window.KeepSettings();
        Assert.Equal(ThemeChoice.System, window.Settings.Theme);
        Assert.Equal(AppSettings.MaxFontSize, window.EditorArea.CodeEditor.FontSize);
        Assert.Equal(AppSettings.MinFontSize, window.TerminalPanel.View.FontSize);
        SettingsDialog dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Change(s => s with { EditorLineSpacing = 1.5 });
        dialog.Ok();
        Ui.Settle();
        window.Close();

        JsonObject written = Read(file);
        Assert.Equal(7, (int)written["version"]!);
        Assert.Equal("Sepia", (string)written["theme"]!);
        Assert.Equal("right", (string)written["minimap"]!["side"]!);
        Assert.Equal(1e30, (double)written["editorFontSize"]!);
        Assert.Equal(1.5, (double)written["editorLineSpacing"]!);
    }

    private void Settings_kept_in_a_dotfiles_folder_through_a_symlink_take_each_change_there_and_the_link_stays()
    {
        using IDisposable theme = TestsTheme();
        string file = Path.Combine(settings, "settings.json");
        string kept = Path.Combine(folder, "dotfiles", "passenger.json");
        Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
        File.WriteAllText(kept, "{\n  \"version\": 1,\n  \"editorFontSize\": 15\n}\n");
        TestFolders.Link(file, kept);
        MainWindow window = Keeping();
        window.KeepSettings();
        Assert.Equal(15, window.Settings.EditorFontSize);

        window.ApplySettings(window.Settings with { EditorFontSize = 17 });
        window.Close();
        Assert.True(new FileInfo(file).LinkTarget is not null, "Changing a setting replaced the settings' symlink with a file of its own, the dotfiles' copy left behind");
        Assert.Equal(17, (int)Read(kept)["editorFontSize"]!);
    }

    /// <summary>A change to the settings made while another program holds settings.json without sharing its deletion (on
    /// Windows another Passenger's read or a scanner, which a move over the file waits out; elsewhere, where an open file is
    /// moved over all the same, its folder closed to writes) is tried again until it lands, reaching the file once let go.</summary>
    private void A_change_made_while_settings_json_is_held_reaches_the_file_once_it_is_let_go()
    {
        using IDisposable theme = TestsTheme();
        string file = Path.Combine(settings, "settings.json");
        MainWindow window = Keeping();
        window.KeepSettings();
        window.ApplySettings(window.Settings with { EditorFontSize = 15 });
        Ui.WaitFor(() => FontKept(file) == 15, "the settings to be written");

        using (IDisposable held = Held(file))
        {
            window.ApplySettings(window.Settings with { EditorFontSize = 16 });
            Ui.WaitFor(() => Ui.IdeLog().Contains($"{file} could not be written", StringComparison.Ordinal),
                () => $"the change's write to fail while settings.json is held (it holds font {FontKept(file)})");
            Assert.Equal(15, FontKept(file));
        }
        Ui.WaitFor(() => FontKept(file) == 16,
            () => $"the change made while settings.json was held to reach it once let go: it holds font {FontKept(file)}, so the next start comes up without the change");
        window.Close();
        Assert.Equal(16, FontKept(file));
    }

    /// <summary>Changes written at once (as an update's word kept as the process ends, or Aspire's record of its
    /// containers) made one after another while another program holds the file: each write is refused, and the change after
    /// it keeps it, so every change reaches the file once let go.</summary>
    private void Changes_written_at_once_while_the_file_is_held_each_reach_it_once_let_go()
    {
        StateStore store = StateStore.Open(settings);
        try
        {
            StateDocument<DockLayout> layout = store.Layout;
            layout.ChangeNow(Docking("first"));
            using (IDisposable held = Held(layout.Path))
            {
                layout.ChangeNow(Docking("refused"));
                layout.ChangeNow(Docking("next"));
                Assert.True(Ui.IdeLog().Contains($"{layout.Path} could not be written", StringComparison.Ordinal),
                    "The changes' writes went ahead while layout.json was held, so nothing here was refused");
            }
            Ui.WaitFor(() => Docked(layout.Path).Contains("next"), () => $"the change made after the one refused to reach layout.json once let go: it holds {string.Join(", ", Docked(layout.Path))}");
            Assert.True(Docked(layout.Path).Contains("refused"),
                $"The change whose write was refused was dropped by the change made after it, so it never reaches layout.json: it holds {string.Join(", ", Docked(layout.Path))}");
        }
        finally
        {
            store.Release();
        }
    }

    /// <summary>A change made while another program reads the file sharing its deletion (a scanner, an indexer, a backup)
    /// lands at once, that program reading on in the file it opened, where Windows refused a move over it.</summary>
    private void A_change_lands_at_once_while_another_program_reads_the_file_sharing_its_deletion()
    {
        StateStore store = StateStore.Open(settings);
        try
        {
            StateDocument<DockLayout> layout = store.Layout;
            layout.ChangeNow(Docking("first"));
            using FileStream reading = new(layout.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            layout.ChangeNow(Docking("next"));
            Assert.True(Docked(layout.Path).Contains("next"),
                $"The change was refused while another program read layout.json sharing its deletion, so it waits to be tried again: it holds {string.Join(", ", Docked(layout.Path))}");
            Assert.DoesNotContain($"{layout.Path} could not be written", Ui.IdeLog(), StringComparison.Ordinal);
            using StreamReader opened = new(reading);
            Assert.DoesNotContain("\"next\"", opened.ReadToEnd(), StringComparison.Ordinal);
        }
        finally
        {
            store.Release();
        }
    }

    /// <summary>A change refused at the flush as Passenger closes, while another program holds the file a moment sharing no
    /// deletion, is written again as Passenger ends and lands once that program lets go, where it was lost with the process.</summary>
    private void A_change_refused_as_Passenger_closes_lands_as_it_ends_once_the_file_is_let_go()
    {
        StateStore store = StateStore.Open(settings);
        StateDocument<DockLayout> layout = store.Layout;
        layout.ChangeNow(Docking("first"));
        IDisposable held = Held(layout.Path);
        try
        {
            layout.Set(Docking("closing")(layout.Value));
            store.Release();
            Assert.True(Ui.IdeLog().Contains($"{layout.Path} could not be written as it was flushed", StringComparison.Ordinal),
                "The flush as Passenger closed went ahead while layout.json was held, so nothing here was refused");
            Task lettingGo = Waiting.Apart(() =>
            {
                Waiting.For(TimeSpan.FromMilliseconds(200), "the holder to let go a moment after Passenger's end began");
                held.Dispose();
            });
            StateStore.LandWaiting();
            Assert.True(Docked(layout.Path).Contains("closing"),
                $"Passenger's end did not write again the change refused as it closed, so the next start comes up without it: layout.json holds {string.Join(", ", Docked(layout.Path))}");
            Ui.Await(lettingGo, "the holder to let go");
        }
        finally
        {
            held.Dispose();
        }
    }

    /// <summary>The first-time questions asked are a set: a question another Passenger on the same state asked meanwhile
    /// stays beside the one this one asks, so neither is asked again.</summary>
    private void Two_passengers_asking_different_first_time_questions_of_one_folder_each_keep_the_others_asked()
    {
        StateStore store = StateStore.Open(settings);
        try
        {
            StateDocument<FirstTimeAnswersState> answers = store.FirstTimeAnswers;
            Assert.Empty(answers.Value.Asked);
            File.WriteAllText(answers.Path, "{\n  \"version\": 1,\n  \"answers\": {},\n  \"asked\": [\"lfs\"]\n}\n");
            answers.Set(answers.Value with { Asked = [.. answers.Value.Asked, "gitignore"] });
            answers.Flush();
            Assert.Equal(["gitignore", "lfs"], answers.Peek().Asked.Order(StringComparer.Ordinal));
        }
        finally
        {
            store.Release();
        }
    }

    /// <summary>A project cache set on the window's thread is turned into JSON only as it is written, merged over a file
    /// another window changed meanwhile from this side's own read, and an older file, a field of the wrong kind and another
    /// encoding are read as before (#3065).</summary>
    private void The_project_caches_set_serialize_nothing_on_the_windows_thread_keep_another_windows_changes_and_read_older_files()
    {
        StateStore store = StateStore.Open(settings);
        try
        {
            ProjectState state = store.Hold(folder);
            Directory.CreateDirectory(state.Folder);
            StateDocument<ProjectBuildCache> builds = state.ProjectBuilds;
            int version = ProjectBuildCache.Upgrades.Count;
            File.WriteAllText(builds.Path, $$"""
                { "version": {{version}}, "sdk": "first", "configured": "Debug", }
                """);
            ProjectBuildCache first = builds.Value;
            Assert.Equal("first", first.Sdk);

            // The first window has not written yet. Its baseline must come from its own read, not this later file.
            File.WriteAllText(builds.Path, $$"""
                { "version": {{version}}, "sdk": "other", "configured": "Debug", "unknown": 42 }
                """);
            // A superseded snapshot must not turn its payload into JSON on the window thread.
            long SetBuild(int size)
            {
                long least = long.MaxValue;
                for (int set = 0; set < 3; set++)
                {
                    ProjectBuildCache next = first with { Projects = new() { ["App"] = new KeptBuild { Builds = new string('A', size) } } };
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    builds.Set(next);
                    least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                }
                return least;
            }

            SetBuild(4);
            long small = SetBuild(100);
            long large = SetBuild(100_000);
            Assert.True(large <= small, $"Queuing a snapshot allocated {small:N0} bytes with 100 characters and {large:N0} with 100,000");

            builds.Set(first with { Configured = "Release" });
            builds.Flush();
            JsonObject merged = Read(builds.Path);
            Assert.Equal("other", merged["sdk"]?.GetValue<string>());
            Assert.Equal("Release", merged["configured"]?.GetValue<string>());
            Assert.Equal(42, merged["unknown"]?.GetValue<int>());

            File.WriteAllText(builds.Path, $$"""
                { "version": {{version - 1}}, "sdk": "old", "projects": { "App": { "builds": "obsolete" } } }
                """);
            ProjectBuildCache upgraded = builds.Peek();
            Assert.Equal("old", upgraded.Sdk);
            Assert.Empty(upgraded.Projects);

            StateDocument<ProjectModelCache> models = state.ProjectModels;
            File.WriteAllText(models.Path, $$"""
                { "version": {{ProjectModelCache.Upgrades.Count}}, "sdk": "kept", "projects": false }
                """);
            Assert.Equal("kept", models.Value.Sdk);
            Assert.Empty(models.Value.Projects);
            Assert.False(File.Exists(models.Path + ".bad"));

            File.WriteAllText(models.Path, $$"""
                { "version": {{ProjectModelCache.Upgrades.Count}}, "sdk": "another encoding" }
                """, Encoding.Unicode);
            Assert.Equal("another encoding", models.Peek().Sdk);
        }
        finally
        {
            store.LetGo(folder);
            store.Release();
        }
    }

    private void What_a_person_kept_before_the_store_is_there_on_the_first_run()
    {
        using IDisposable theme = TestsTheme();
        // As the build before the store left them: no versions, and a folder's workspace in one file of its own.
        string kept = "{\n  \"theme\": \"Light\",\n  \"editorFontSize\": 16\n}";
        File.WriteAllText(Path.Combine(settings, "settings.json"), kept);
        File.WriteAllText(Path.Combine(settings, "layout.json"),
            "{\n  \"windows\": {\n    \"tests\": { \"anchor\": \"RightBottom\", \"order\": 0, \"shown\": true }\n  },\n  \"leftWidth\": 0,\n  \"rightWidth\": 0,\n  \"bottomHeight\": 0\n}");
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One\n{\n    int x;\n}\n");
        File.WriteAllText(Path.Combine(folder, "Two.cs"), "class Two\n{\n}\n");
        string canonical = PathNames.Canonical(folder);
        string one = Path.Combine(canonical, "One.cs");
        string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))[..12];
        string former = Path.Combine(settings, "workspaces", $"{Path.GetFileName(canonical)}-{hash}.json");
        Directory.CreateDirectory(Path.GetDirectoryName(former)!);
        File.WriteAllText(former, new JsonObject
        {
            ["editors"] = new JsonObject { ["tabs"] = new JsonArray(new JsonObject { ["path"] = one, ["line"] = 2, ["column"] = 4 }), ["current"] = true },
            ["recentFiles"] = new JsonArray(one),
            ["unloadedProjects"] = new JsonArray(),
        }.ToJsonString());

        MainWindow window = Keeping();
        window.KeepSettings();
        window.OpenFolder(folder);
        Ui.Settle();
        Assert.Equal((ThemeChoice.Light, 16), (window.Settings.Theme, window.Settings.EditorFontSize));
        Assert.Equal(ToolAnchor.RightBottom, window.DockHost[ToolWindowIds.Tests].Anchor);
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Tests));
        Assert.Equal("One.cs", window.EditorArea.Active?.Name);
        Assert.Equal(new TextPosition(2, 4), window.EditorArea.CodeEditor.CaretPosition);
        window.OpenFile(Path.Combine(folder, "Two.cs"));
        window.Close();

        Assert.Equal(kept, File.ReadAllText(Path.Combine(settings, "settings.json")));
        JsonObject workspace = Read(Path.Combine(settings, "workspaces", $"{Path.GetFileName(canonical)}-{hash}", "workspace.json"));
        Assert.Equal(1, (int)workspace["version"]!);
        Assert.Equal(["Two.cs", "One.cs"], workspace["recentFiles"]!.AsArray().Select(f => Path.GetFileName((string)f!)));
        Assert.True(File.Exists(former), "The workspace file an older build reads was taken away");
    }

    private void Breakpoints_and_bookmarks_come_back_when_the_folder_opens_again_and_go_when_another_opens()
    {
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One\n{\n    void M()\n    {\n        int x = 1;\n    }\n}\n");
        File.WriteAllText(Path.Combine(folder, "Two.cs"), "class Two\n{\n}\n");
        MainWindow first = Keeping(folder);
        first.OpenFile(Path.Combine(folder, "One.cs"));
        Ui.Settle();
        first.EditorArea.CodeEditor.GoTo(new TextPosition(4, 8));
        Ui.Run(first, AppActions.ToggleBreakpoint);
        LineBreakpoint set = Assert.Single(first.Debugger.Breakpoints.All);
        first.Debugger.Breakpoints.Update(set, enabled: false, suspend: false, condition: "x > 0", hitCondition: null, logMessage: "x is {x}");
        first.EditorArea.CodeEditor.GoTo(new TextPosition(2, 4));
        Ui.Run(first, AppActions.ToggleBookmark);
        first.OpenFile(Path.Combine(folder, "Two.cs"));
        Ui.Settle();
        first.EditorArea.CodeEditor.GoTo(new TextPosition(1, 0));
        Ui.Run(first, AppActions.ToggleBookmark);
        first.Close();

        MainWindow second = Keeping(folder);
        LineBreakpoint kept = Assert.Single(second.Debugger.Breakpoints.All);
        Assert.Equal(("One.cs", 4, false, false, "x > 0", "x is {x}"),
            (Path.GetFileName(kept.Path), kept.Line, kept.Enabled, kept.Suspend, kept.Condition, kept.LogMessage));
        Assert.Equal([("One.cs", 2), ("Two.cs", 1)], second.Bookmarks.All.Select(b => (b.Name, b.Line)));
        second.OpenFile(Path.Combine(folder, "One.cs"));
        Ui.Settle();
        Assert.Equal([2], second.EditorArea.Active!.Bookmarks);
        Assert.Contains(new LineMark(4, LineMarkKind.BreakpointDisabled, Conditional: true, Tracepoint: true), second.EditorArea.CodeEditor.LineMarks);

        string other = TestFolders.Create("other-");
        // A folder's documents are read off the window's thread as it opens, its restore once they land.
        second.OpenFolder(other);
        Ui.Settle();
        Assert.Empty(second.Debugger.Breakpoints.All);
        Assert.Empty(second.Bookmarks.All);
        second.OpenFolder(folder);
        Ui.Settle();
        Assert.Single(second.Debugger.Breakpoints.All);
        Assert.Equal(2, second.Bookmarks.All.Count);
        second.Close();
    }

    /// <summary>A folder's tabs, splits and carets come back when it opens again after another, read anew from what was
    /// written as it was left: in the window that left it, and in a new window while that one has the other open.</summary>
    private void A_folders_tabs_splits_and_carets_come_back_when_it_opens_again_after_another_in_the_same_window_and_a_new_one()
    {
        string other = TestFolders.Create("other-");
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One\n{\n    int x;\n}\n");
        File.WriteAllText(Path.Combine(folder, "Two.cs"), "class Two\n{\n    int y;\n}\n");
        MainWindow window = Keeping(folder);
        window.OpenFile(Path.Combine(folder, "One.cs"));
        window.OpenFile(Path.Combine(folder, "Two.cs"));
        Ui.Settle();
        window.EditorArea.CodeEditor.GoTo(new TextPosition(2, 8));
        window.Perform(AppActions.SplitDown);
        window.OpenFile(Path.Combine(folder, "One.cs"));
        window.EditorArea.CodeEditor.GoTo(new TextPosition(1, 0));
        Ui.Settle();
        string left = Editors(window);
        Assert.True(window.EditorArea.Groups.Count == 2, $"Split Down made no second split, so the test shows nothing of splits: {left}");

        window.OpenFolder(other);
        Ui.Settle();
        Assert.Empty(window.EditorArea.Documents);
        window.OpenFolder(folder);
        Ui.Settle();
        Assert.True(Editors(window) == left, $"Opened again after another folder in the same window, the folder has {Editors(window)}, not the {left} it was left with");

        window.OpenFolder(other);
        Ui.Settle();
        MainWindow fresh = Keeping(folder);
        Assert.True(Editors(fresh) == left, $"Opened in a new window while the first has another folder open, the folder has {Editors(fresh)}, not the {left} it was left with");
        fresh.Close();
        window.Close();
    }

    /// <summary>A folder's documents are held in the store only while a window has the folder open: left again and again, by
    /// Close Solution and by another folder's open, the store keeps none of them, what the window kept of the folder written
    /// as it goes; two windows on the folder share them until the last lets them go.</summary>
    private void A_folders_documents_leave_the_store_once_no_window_has_the_folder_open()
    {
        string other = TestFolders.Create("other-");
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        string open = PathNames.Canonical(folder);
        string workspace = Path.Combine(ProjectState.FolderOf(settings, open), "workspace.json");
        MainWindow first = Keeping();
        StateStore store = StateStore.Open(settings);
        try
        {
            for (int round = 1; round <= 4; round++)
            {
                first.OpenFolder(folder);
                Ui.Settle();
                Assert.True(store.Folders.Contains(open), $"The folder open in round {round} has no documents in the store");
                first.OpenFile(Path.Combine(folder, "One.cs"));
                Ui.Settle();
                string leaving = round % 2 == 1 ? "Close Solution" : "another folder's open";
                if (round % 2 == 1)
                {
                    Assert.Null(first.CloseSolution());
                }
                else
                {
                    first.OpenFolder(other);
                }
                Assert.True(Ui.Shared(workspace).Contains("One.cs", StringComparison.Ordinal),
                    $"The folder left by {leaving} in round {round} had its editors written a moment later at best, so a close then loses them:\n{Ui.Shared(workspace)}");
                Ui.Settle();
                Assert.True(!store.Folders.Contains(open),
                    $"The folder left by {leaving} in round {round} still has its documents in the store: [{string.Join(", ", store.Folders)}]");
            }

            MainWindow second = Keeping(folder);
            first.OpenFolder(folder);
            Ui.Settle();
            Assert.Null(first.CloseSolution());
            Ui.Settle();
            Assert.True(store.Folders.Contains(open), "The folder's documents left the store while another window still has it open");
            second.Close();
            Ui.Settle();
            Assert.True(!store.Folders.Contains(open), $"The folder's documents stay in the store with no window left on it: [{string.Join(", ", store.Folders)}]");
        }
        finally
        {
            store.Release();
            first.Close();
        }
    }

    /// <summary>A folder's kept documents are read off the window's thread as it opens, so their size never holds the
    /// window: the open's own work on the window's thread allocates no more with 4,000 breakpoints kept than with 40, and
    /// every one comes back once read.</summary>
    private void A_folders_kept_documents_are_read_off_the_windows_thread_as_it_opens_and_all_come_back()
    {
        long Opening(int count)
        {
            string open = PathNames.Canonical(TestFolders.Create("kept-"));
            string kept = Passenger.App.State.ProjectState.FolderOf(settings, open);
            Directory.CreateDirectory(kept);
            JsonArray breakpoints = [.. Enumerable.Range(0, count).Select(i => (JsonNode)new JsonObject
            {
                ["path"] = Path.Combine(open, $"File{i % 100}.cs"),
                ["line"] = i / 100,
                ["condition"] = $"count == {i}",
            })];
            File.WriteAllText(Path.Combine(kept, "breakpoints.json"), new JsonObject { ["breakpoints"] = breakpoints }.ToJsonString());
            MainWindow window = Keeping();
            long before = GC.GetAllocatedBytesForCurrentThread();
            window.OpenFolder(open);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Ui.Settle();
            int restored = window.Debugger.Breakpoints.All.Count();
            Assert.True(restored == count, $"{restored} of the {count} breakpoints kept came back as the folder opened");
            window.Close();
            return allocated;
        }

        // The first open in the process pays for what it loads once, which neither measure should carry.
        Opening(1);
        long few = Opening(40);
        long many = Opening(4000);
        Assert.True(many < few + (256 * 1024),
            $"Opening a folder with 4,000 breakpoints kept allocated {many / 1024} KB on the window's thread, {few / 1024} KB with 40: its documents are read there");
    }

    /// <summary>A file open with no folder never keeps the next folder's tabs from coming back, and leaving that folder keeps
    /// its own tabs, not the file open before it.</summary>
    private void A_folder_opens_with_its_own_tabs_whatever_was_open_before_it_which_stays_beside_them()
    {
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), "class Shop { }\n");
        File.WriteAllText(Path.Combine(folder, "Bank.cs"), "class Bank { }\n");
        MainWindow window = Keeping(folder);
        window.OpenFile(Path.Combine(folder, "Shop.cs"));
        window.OpenFile(Path.Combine(folder, "Bank.cs"));
        Ui.Settle();
        window.Close();
        Ui.Settle();

        window = Keeping();
        AboutDialog about = DialogButtonsTests.Check(window.ShowAbout());
        Ui.ClickButton(about, AboutDialog.LicenseLink);
        string licence = PathNames.Canonical(Path.Combine(AppContext.BaseDirectory, "LICENSE.txt"));
        Assert.Equal(licence, window.EditorArea.Active?.Path);

        window.OpenFolder(folder);
        Ui.Settle();
        string[] tabs = Tabs(window);
        Assert.True(tabs.SequenceEqual(["Shop.cs", "Bank.cs", "LICENSE.txt"]),
            $"The folder opened on [{string.Join(", ", tabs)}], not its own Shop.cs and Bank.cs with the licence open before it after them");
        Assert.Equal(licence, window.EditorArea.Active?.Path);

        Assert.Null(window.CloseSolution());
        Ui.Settle();
        Assert.Empty(window.EditorArea.Documents);
        window.OpenFolder(folder);
        Ui.Settle();
        Assert.True(Tabs(window).SequenceEqual(tabs), $"Opened again, the folder has [{string.Join(", ", Tabs(window))}], not the [{string.Join(", ", tabs)}] it was left with");
        Assert.Equal(licence, window.EditorArea.Active?.Path);
        window.Close();
    }

    /// <summary>Every folder opens on the person's one layout as it was changed last, whichever folder it was changed in, and
    /// a layout an earlier Passenger kept for a folder of its own is passed over, left as it was (#2894).</summary>
    private void Every_folder_opens_on_the_persons_one_layout_and_one_an_earlier_Passenger_kept_for_a_folder_is_passed_over()
    {
        string other = TestFolders.Create("other-");
        string own = Path.Combine(ProjectState.FolderOf(settings, PathNames.Canonical(folder)), "layout.json");
        Directory.CreateDirectory(Path.GetDirectoryName(own)!);
        string earlier = """{ "version": 1, "windows": { "tests": { "anchor": "RightTop", "order": 0, "shown": true } } }""";
        File.WriteAllText(own, earlier);
        MainWindow first = Keeping(folder);
        Assert.True(first.DockHost[ToolWindowIds.Tests].Anchor != ToolAnchor.RightTop, "The folder opened on the layout an earlier Passenger kept for it");
        first.DockHost.Move(first.DockHost[ToolWindowIds.Tests], ToolAnchor.RightBottom);
        first.DockHost.Show(ToolWindowIds.Tests);
        first.OpenFolder(other);
        Ui.Settle();
        Assert.Equal(ToolAnchor.RightBottom, first.DockHost[ToolWindowIds.Tests].Anchor);
        first.DockHost.Move(first.DockHost[ToolWindowIds.Tests], ToolAnchor.LeftBottom);
        first.OpenFolder(folder);
        Ui.Settle();
        Assert.True(first.DockHost[ToolWindowIds.Tests].Anchor == ToolAnchor.LeftBottom,
            $"The folder opened again took the Tests window to {first.DockHost[ToolWindowIds.Tests].Anchor}, not where the person's layout last put it");
        first.Close();
        Assert.Equal(earlier, File.ReadAllText(own));

        MainWindow second = Keeping();
        Assert.Equal(ToolAnchor.LeftBottom, second.DockHost[ToolWindowIds.Tests].Anchor);
        second.OpenFolder(other);
        Ui.Settle();
        Assert.Equal(ToolAnchor.LeftBottom, second.DockHost[ToolWindowIds.Tests].Anchor);
        Assert.True(second.DockHost.IsShown(ToolWindowIds.Tests));
        second.Close();
    }

    private void A_layout_kept_for_a_screen_no_longer_there_or_by_a_later_build_opens_every_tool_window_where_it_can_be_reached()
    {
        File.WriteAllText(Path.Combine(settings, "layout.json"), """
            {
              "version": 1,
              "windows": {
                "debug": { "anchor": "BottomLeft", "order": 0, "shown": true, "mode": "Floating", "bounds": [-40000, -40000, 600, 400] },
                "run": { "anchor": "BottomLeft", "order": 1, "shown": true, "mode": "Floating", "bounds": [100, 100, 700, 90000] },
                "tests": { "anchor": "Sideways", "order": 0, "shown": false },
                "problems": { "anchor": 42, "order": 0, "shown": false },
                "structure": { "anchor": "RightTop", "order": 0, "shown": true, "mode": "Tabbed" },
                "later": { "anchor": "LeftBottom", "order": 0, "shown": true }
              }
            }
            """);

        MainWindow window = Keeping();
        Ui.Settle();
        Avalonia.Platform.Screen[] screens = [.. window.Screens.All];
        foreach (Avalonia.Controls.Window floating in window.OwnedWindows)
        {
            Avalonia.PixelRect at = new(floating.Position, Avalonia.PixelSize.FromSize(floating.Bounds.Size, 1));
            Assert.True(screens.Any(s => s.WorkingArea.Contains(at.TopLeft) && floating.Bounds.Height * s.Scaling <= s.WorkingArea.Height),
                $"{floating.Title} opened at {at}, off every screen: [{string.Join(", ", screens.Select(s => s.WorkingArea))}]");
        }
        Assert.Equal(["Debug", "Run"], window.OwnedWindows.Select(w => w.Title).Order());
        // A place or a mode this build does not have is its default: where the window was added, docked.
        Assert.Equal((ToolAnchor.BottomLeft, ToolAnchor.BottomLeft), (window.DockHost[ToolWindowIds.Tests].Anchor, window.DockHost[ToolWindowIds.Problems].Anchor));
        Assert.Equal((ToolAnchor.RightTop, ToolMode.Docked, true), (window.DockHost[ToolWindowIds.Structure].Anchor, window.DockHost[ToolWindowIds.Structure].Mode, window.DockHost.IsShown(ToolWindowIds.Structure)));
        // A window a later build has is passed over, and kept for it.
        Assert.True(window.DockHost.Capture().Windows.ContainsKey("later"), "The later build's window was dropped from the layout kept");
        window.Close();
    }

    /// <summary>The window a person uses, as the app makes it: one that keeps its layout and folders.</summary>
    private MainWindow Keeping(string? open = null)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings };
        window.Show();
        window.KeepLayout();
        if (open is not null)
        {
            window.OpenFolder(open);
        }
        Ui.Settle();
        return window;
    }

    private static JsonObject Read(string file) => (JsonObject)JsonNode.Parse(File.ReadAllText(file))!;

    /// <summary>A layout with a window of a name docked beside the windows it has.</summary>
    private static Func<DockLayout, DockLayout> Docking(string name) =>
        layout => layout with { Windows = new(layout.Windows) { [name] = new DockedWindow(ToolAnchor.LeftTop, 0, Shown: true) } };

    /// <summary>The windows a layout file holds, read beside a program holding it; none while it holds none.</summary>
    private static IReadOnlyCollection<string> Docked(string file) =>
        Ui.Shared(file) is { Length: > 0 } text && JsonNode.Parse(text)?["windows"] is JsonObject windows ? [.. windows.Select(w => w.Key)] : [];

    /// <summary>The editor's font settings.json holds, read beside a program holding it; none while it holds none.</summary>
    private static double? FontKept(string file) =>
        Ui.Shared(file) is { Length: > 0 } text ? (double?)JsonNode.Parse(text)?["editorFontSize"] : null;

    /// <summary>A file of the settings folder held as another program holds it: on Windows open, so a move over it is
    /// refused; elsewhere, where a move over an open file goes ahead, its folder closed to writes.</summary>
    private IDisposable Held(string file)
    {
        return OperatingSystem.IsWindows() ? new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite) : ClosedToWrites(settings);
    }

    /// <summary>A folder closed to writes until let go.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static IDisposable ClosedToWrites(string folder)
    {
        UnixFileMode was = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        Opened opened = new(folder, was);
        string probe = Path.Combine(folder, "probe");
        try
        {
            File.WriteAllText(probe, string.Empty);
        }
        catch (UnauthorizedAccessException)
        {
            return opened;
        }
        File.Delete(probe);
        opened.Dispose();
        Assert.Skip("A folder closed to writes takes them all the same here (the tests run as root)");
        return opened;
    }

    /// <summary>A folder's mode put back as it is let go.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private sealed class Opened(string folder, UnixFileMode was) : IDisposable
    {
        public void Dispose() => File.SetUnixFileMode(folder, was);
    }

    /// <summary>The editors as a person sees them: each split's tabs, the one shown and its caret, the split with the keys
    /// marked.</summary>
    private static string Editors(MainWindow window) => string.Join(" | ", window.EditorArea.Groups.Select(g =>
        $"{(g == window.EditorArea.ActiveGroup ? "*" : string.Empty)}[{string.Join(", ", g.Tabs.Select(t => t.Document.Name))}] {g.Active?.Name} at {g.Editor.CaretPosition}"));

    /// <summary>Every tab's file name, group after group, as the strips show them.</summary>
    private static string[] Tabs(MainWindow window) => [.. window.EditorArea.Groups.SelectMany(g => g.Tabs).Select(t => t.Document.Name)];

    /// <summary>Puts the tests' theme back once a window that keeps its settings has put the person's in force.</summary>
    private static IDisposable TestsTheme() => new ThemeBack(Avalonia.Application.Current!.RequestedThemeVariant);

    private sealed class ThemeBack(Avalonia.Styling.ThemeVariant? theme) : IDisposable
    {
        public void Dispose() => Avalonia.Application.Current!.RequestedThemeVariant = theme;
    }
}
