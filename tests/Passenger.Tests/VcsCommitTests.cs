using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.History;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>What a commit takes and what is put back: the files, lines and message the person chose, one commit at a
/// time; Rollback, which loses nothing another program wrote; a new repository, and what .gitignore leaves
/// out.</summary>
[AboutMacOS]
public sealed class VcsCommitTests : VcsRig
{
    /// <summary>Rollback Lines and Rollback as one flow, each step one test's check in an instance of its own: the
    /// change at the caret put back, a file another program reads or adds kept safe, an unversioned file trashed and
    /// brought back by Undo, blank lines at the end, a name with brackets, a file chosen through a refresh, and a
    /// save's temporary file never listed.</summary>
    [AvaloniaFact]
    public void Rollback_puts_changes_back_as_the_last_commit_has_them_losing_nothing_another_program_holds_or_added()
    {
        using SharedScope<VcsCommitTests> scope = new();
        scope.Step("rollback lines puts the change under the caret back as the last commit has it", t => t.Rollback_lines_puts_the_change_under_the_caret_back_as_the_last_commit_has_it(scope));
        scope.Step("rollback puts back a file another program was reading and deletes a new one it held once they are let go", t => t.Rollback_puts_back_a_file_another_program_was_reading_and_deletes_a_new_one_it_held_once_they_are_let_go(scope));
        scope.Step("one undo takes a rollback back whole and the question says so", t => t.One_undo_takes_a_rollback_back_whole_and_the_question_says_so(scope));
        scope.Step("undo of a rollback gives an open file its bytes again and one that stood where git has a link", t => t.Undo_of_a_rollback_gives_an_open_file_its_bytes_again_and_one_that_stood_where_git_has_a_link(scope));
        scope.Step("a rollback gives back each name something else took since and one undo brings that back", t => t.A_rollback_gives_back_each_name_something_else_took_since_and_one_undo_brings_that_back(scope));
        scope.Step("rollback keeps a new file another program added to git on disk and says so first", t => t.Rollback_keeps_a_new_file_another_program_added_to_git_on_disk_and_says_so_first(scope));
        scope.Step("blank lines added at the end of a file show an added bar and a difference and roll back", t => t.Blank_lines_added_at_the_end_of_a_file_show_an_added_bar_and_a_difference_and_roll_back(scope));
        scope.Step("a file name with brackets is that file alone to roll back and to commit", t => t.A_file_name_with_brackets_is_that_file_alone_to_roll_back_and_to_commit(scope));
        scope.Step("a file chosen in the commit window stays chosen through a refresh and rollback names and rolls back it alone", t => t.A_file_chosen_in_the_commit_window_stays_chosen_through_a_refresh_and_rollback_names_and_rolls_back_it_alone(scope));
        scope.Step("go to ignoring line says of a tracked file a line matches that it is not ignored", t => t.Go_to_Ignoring_Line_says_of_a_tracked_file_a_line_matches_that_it_is_not_ignored(scope));
        scope.Step("a changed files row has what every file has and a files keys act on the rows chosen", t => t.A_changed_files_row_has_what_every_file_has_and_a_files_keys_act_on_the_rows_chosen(scope));
        scope.Step("a file saved as git reads the folder is listed as changed and its saves temporary file never is", t => t.A_file_saved_as_git_reads_the_folder_is_listed_as_changed_and_its_saves_temporary_file_never_is(scope));
    }

    /// <summary>The Commit window as one flow, each step one test's check in an instance of its own: git started off
    /// the window's thread, the diff's keys, renames by git mv or the Explorer committed as renames, a git add outside
    /// moving nothing and its staged part what a commit takes, Amend rewording alone and keeping what was typed, a message file another program holds, a hook's job holding git's output
    /// done within seconds, the messages committed offered again, and the Git keys of VCS Operations, Commit and Push and
    /// New Branch.</summary>
    [AvaloniaFact]
    public void A_commit_takes_what_the_person_chose_and_typed_as_renames_where_files_moved_never_held_by_another_program()
    {
        using (SharedScope<VcsCommitTests> scope = new())
        {
            scope.Step("the git commands the window asks for start off its thread", t => t.The_git_commands_the_window_asks_for_start_off_its_thread(scope));
            scope.Step("the commit windows Show Diff and a diffs Settings name and take the keys of the keymap in force", t => t.The_commit_windows_Show_Diff_and_a_diffs_Settings_name_and_take_the_keys_of_the_keymap_in_force(scope));
            scope.Step("a file git mv renamed elsewhere is compared with where the last commit has it", t => t.A_file_git_mv_renamed_elsewhere_is_compared_with_where_the_last_commit_has_it(scope));
            scope.Step("amend with no file chosen rewords the last commit and leaves a rename out of it", t => t.Amend_with_no_file_chosen_rewords_the_last_commit_and_leaves_a_rename_out_of_it(scope));
            scope.Step("a file renamed in the Explorer is committed as a rename", t => t.A_file_renamed_in_the_Explorer_is_committed_as_a_rename(scope));
            scope.Step("a git add outside leaves the commit window as it was and the commit takes what is staged of a file staged in part", t => t.A_git_add_outside_leaves_the_commit_window_as_it_was_and_the_commit_takes_what_is_staged_of_a_file_staged_in_part(scope));
            scope.Step("a copy made at the name an undone rename gave its file is new and compared with nothing", t => t.A_copy_made_at_the_name_an_undone_rename_gave_its_file_is_new_and_compared_with_nothing(scope));
            scope.Step("amends last message read late keeps what was typed meanwhile and lands nowhere once amend is off", t => t.Amends_last_message_read_late_keeps_what_was_typed_meanwhile_and_lands_nowhere_once_amend_is_off(scope));
            scope.Step("a commit whose message file another program holds is made and the file goes once let go", t => t.A_commit_whose_message_file_another_program_holds_is_made_and_the_file_goes_once_let_go(scope));
        }
        Flow.StepApart<VcsCommitTests>("a commit whose hook leaves a job holding gits output is done within seconds", t => t.A_commit_whose_hook_leaves_a_job_holding_gits_output_is_done_within_seconds());
        Flow.StepApart<VcsCommitTests>("the commit windows message history offers each message committed newest first to change and commit again", t => t.The_commit_windows_message_history_offers_each_message_committed_newest_first_to_change_and_commit_again());
        Flow.StepApart<VcsCommitTests>("vcs operations commit and push and new branch run from their keys", t => t.Vcs_operations_commit_and_push_and_new_branch_run_from_their_keys());
    }

    /// <summary>Create Git Repository and Add to .gitignore as one flow, each step the check one test made in an
    /// instance of its own: a new repository leaving build output out of the changes, Add to .gitignore keeping a
    /// file's byte order mark, Windows line breaks and an unsaved edit, making the file as its .editorconfig asks with
    /// Undo and Redo putting back the same bytes, having git ignore the chosen file and no other whatever its name
    /// holds, and a .gitignore read as git reads it, from the Explorer's Add to .gitignore and Go to Ignoring Line.</summary>
    [AvaloniaFact]
    public void A_new_repository_and_gitignore_leave_out_what_the_person_chose_keeping_the_files_bytes()
    {
        Flow.Step("create git repository from the commit windows empty state leaves build output out of the changes", Create_git_repository_from_the_commit_windows_empty_state_leaves_build_output_out_of_the_changes);
        using SharedScope<VcsCommitTests> scope = new();
        scope.Step("add to gitignore keeps the files byte order mark its windows line breaks and an unsaved edit to it", t => t.Add_to_gitignore_keeps_the_files_byte_order_mark_its_windows_line_breaks_and_an_unsaved_edit_to_it(scope));
        scope.Step("add to gitignore making the file as its editorconfig asks and Undo then Redo put it back in the same bytes", t => t.Add_to_gitignore_making_the_file_as_its_editorconfig_asks_and_Undo_then_Redo_put_it_back_in_the_same_bytes(scope));
        scope.Step("add to gitignore has git ignore the chosen file and no other whatever its name holds", t => t.Add_to_gitignore_has_git_ignore_the_chosen_file_and_no_other_whatever_its_name_holds(scope));
        scope.Step("the explorer adds to gitignore and goes to the ignoring line and a gitignore says what each line ignores as git answers", t => t.The_explorer_adds_to_gitignore_and_goes_to_the_ignoring_line_and_a_gitignore_says_what_each_line_ignores_as_git_answers(scope));
    }

    /// <summary>Windows' files another program holds as one flow, every step Windows' alone: a commit made while a held
    /// file's save lands waiting for it and committing the saved text, and Add to .gitignore into a .gitignore another
    /// program holds saying it waits and adding once the file is let go, each in an instance of its own.</summary>
    [AvaloniaFact]
    public void A_file_another_program_holds_on_Windows_delays_no_commit_or_gitignore_and_loses_nothing()
    {
        Flow.Step("a commit made while a held files save lands waits for it and commits the saved text", A_commit_made_while_a_held_files_save_lands_waits_for_it_and_commits_the_saved_text);
        Flow.StepApart<VcsCommitTests>("add to gitignore into a gitignore another program holds says it waits and added once the file is let go", t => t.Add_to_gitignore_into_a_gitignore_another_program_holds_says_it_waits_and_added_once_the_file_is_let_go());
    }

    /// <summary>A changed file's menu in the Commit window ends in what every file's has: its path, where else it opens, its Local
    /// History and its Git; and with rows chosen the keys of Copy Path are about them, one or several, never the file shown,
    /// what takes one file alone greyed for several, and Rollback asking of just those.</summary>
    private void A_changed_files_row_has_what_every_file_has_and_a_files_keys_act_on_the_rows_chosen(SharedScope scope)
    {
        string root = PathNames.Canonical(folder);
        string shop = Path.Combine(root, "Shop.cs"), notes = Path.Combine(root, "notes.txt"), shown = Path.Combine(root, "shown.txt");
        File.AppendAllText(shop, "// changed\n");
        File.WriteAllText(notes, "new\n");
        File.WriteAllText(shown, "new too\n");
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(shown);
        window.Perform(AppActions.ShowCommit);
        ListBox list = Find(window.CommitView, window.CommitView.Rows);
        Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Count() == 3, "the three files listed as changed");
        Ui.Click(Ui.Row(list, Listed(shop)));
        string[] offered = [.. Ui.MenuOf(list).Select(i => Ui.WordsOf(i))];
        Ui.Click(Ui.Row(list, Listed(shop)));
        Assert.Equal([ActionTitles.CopyPath.English, MenuTitles.OpenIn.English, MenuTitles.LocalHistory.English, MenuTitles.Git.English], offered[^4..]);
        Assert.Equal(Refusals.TrackedNotIgnored, window.Actions.WhyNot(AppActions.GoToIgnoringLine, window.Actions.Context()));
        Ui.Press(window, Ui.Shortcut(AppActions.CopyPath));
        Ui.WaitFor(() => Ui.Clipboard(window) == shop, () => $"the row's path on the clipboard, which holds {Ui.Clipboard(window)}");

        Ui.Click(Ui.Row(list, Listed(notes)), modifiers: OperatingSystem.IsMacOS() ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control);
        Assert.Equal(2, list.SelectedItems!.Count);
        Ui.Press(window, Ui.Shortcut(AppActions.CopyPath));
        Ui.WaitFor(() => Ui.Clipboard(window)?.Split(Environment.NewLine) is { Length: 2 } both && both.Contains(shop) && both.Contains(notes), () => $"both rows' paths on the clipboard, which holds {Ui.Clipboard(window)}");
        Assert.Equal(Refusals.OneRowAlone, window.Actions.WhyNot(AppActions.CompareWithRevision, window.Actions.Context()));
        string? asked = null;
        window.Confirm = (_, text, _) =>
        {
            asked = text;
            return Task.FromResult(false);
        };
        Assert.Null(window.Actions.Run(AppActions.Rollback));
        Ui.Landed(() => asked is not null, "Rollback's question");
        Assert.Contains(VcsWords.RollbackAsked(2, "Shop.cs").Shown, asked, StringComparison.Ordinal);

        object Listed(string path) => window.CommitView.Rows.OfType<CommitRow>().First(r => PathNames.Same(r.Change.Path, path));
    }

    /// <summary>Git's commands start off the window's thread, since a fork costs a large process tens of milliseconds: the
    /// working tree's status and branch as it opens, an edit's bars, a commit and the log start none of theirs on
    /// it.</summary>
    private void The_git_commands_the_window_asks_for_start_off_its_thread(SharedScope scope)
    {
        string tree = PathNames.Canonical(folder);
        List<string> onWindow = [];
        int started = 0;
        void Heard(object? sender, ChildStart start)
        {
            if (start.Folder.Length > 0 && PathNames.Canonical(start.Folder) == tree
                && Path.GetFileNameWithoutExtension(start.Command.Split(' ')[0].Trim('"')) == "git")
            {
                Interlocked.Increment(ref started);
                if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
                {
                    lock (onWindow)
                    {
                        onWindow.Add(start.Command);
                    }
                }
            }
        }
        ChildProcesses.Started += Heard;
        try
        {
            MainWindow window = OpenOrSwitch(scope);
            Ui.Landed(() => window.Vcs.Branch == "main", "the branch read as the working tree opened");
            window.EditorArea.CodeEditor.GoTo(new TextPosition(2, 4));
            window.KeyTextInput("long ");
            Ui.Landed(() => Marks(window).Any(m => m.Kind == ChangeMarkKind.Modified && m.Line == 2), "a modified bar on line 3");
            window.Perform(AppActions.Commit);
            Ui.Landed(() => window.FocusManager?.GetFocusedElement() is TextBox, "the commit message to have the keys");
            window.KeyTextInput("Count with a long");
            Ui.Press(window, OperatingSystem.IsMacOS() ? "meta Enter" : "control Enter");
            Ui.Landed(() => Git("log", "-1", "--format=%s").Trim() == "Count with a long", "the commit");
            window.Perform(AppActions.ShowGit);
            Ui.Landed(() => window.GitLog.Rows.Count >= 2, "the log's two commits");
        }
        finally
        {
            ChildProcesses.Started -= Heard;
        }
        Assert.True(started > 0, "No git command was heard starting in the working tree");
        lock (onWindow)
        {
            Assert.True(onWindow.Count == 0, $"{onWindow.Count} of the {started} git commands started on the window's thread: {string.Join("; ", onWindow.Distinct())}");
        }
    }

    /// <summary>The Commit window's Show Diff names the keys it takes there, Compare Files' in Visual Studio's keymap
    /// (Duplicate's off macOS), and a diff's Settings Rider's Ctrl+Shift+D (Cmd+Shift+D); each key opens what it names, and
    /// a key the person sets for either is named and opens it in place of the keymap's.</summary>
    private void The_commit_windows_Show_Diff_and_a_diffs_Settings_name_and_take_the_keys_of_the_keymap_in_force(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        string cmd = OperatingSystem.IsMacOS() ? "meta" : "control";
        MainWindow window = OpenOrSwitch(scope);
        try
        {
            window.Perform(AppActions.ShowCommit);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "Shop.cs"), "Shop.cs listed as changed");
            Button showDiff = commit.GetVisualDescendants().OfType<Button>().Single(b => (ToolTip.GetTip(b) as string)?.StartsWith("Show Diff", StringComparison.Ordinal) == true);
            Assert.Equal($"Show Diff ({Shortcut.Parse($"{cmd} D").Display().Shown})", ToolTip.GetTip(showDiff));

            IDiffHost diff = DiffFromCommit(window, $"{cmd} D");
            Assert.Equal($"Settings ({Shortcut.Parse($"{cmd} shift D").Display().Shown})", ToolTip.GetTip(OpenDiffs.ViewOf(diff).SettingsButton));
            SettingsOpen(diff, $"{cmd} shift D");
            diff.Close();
            Ui.Settle();

            window.ApplySettings(window.Settings with
            {
                Shortcuts = new() { [AppActions.ShowDiff] = [$"{cmd} alt D"], [AppActions.DiffSettings] = [$"{cmd} alt shift D"] },
            });
            Ui.Settle();
            Assert.Equal($"Show Diff ({Shortcut.Parse($"{cmd} alt D").Display().Shown})", ToolTip.GetTip(showDiff));
            diff = DiffFromCommit(window, $"{cmd} alt D");
            DiffView view = OpenDiffs.ViewOf(diff);
            Assert.Equal($"Settings ({Shortcut.Parse($"{cmd} alt shift D").Display().Shown})", ToolTip.GetTip(view.SettingsButton));
            view.Right.Focus();
            Ui.Press(OpenDiffs.KeysOf(diff), $"{cmd} shift D");
            Assert.False(view.SettingsButton.ContextMenu?.IsOpen, $"{cmd} shift D still opened the diff's settings, the person having set {cmd} alt shift D");
            SettingsOpen(diff, $"{cmd} alt shift D");
            diff.Close();
        }
        finally
        {
            window.ApplySettings(new Passenger.App.Settings.AppSettings());
        }

        static IDiffHost DiffFromCommit(MainWindow window, string keys)
        {
            ListBox changes = Find(window.CommitView, window.CommitView.Rows);
            Ui.Click(Ui.Row(changes, window.CommitView.Rows.OfType<CommitRow>().First(r => r.Change.Name == "Shop.cs")));
            Ui.Press(window, keys);
            return OpenDiffs.Landed(window, $"the diff {keys} in the Commit window opens, as its Show Diff names");
        }

        static void SettingsOpen(IDiffHost diff, string keys)
        {
            DiffView view = OpenDiffs.ViewOf(diff);
            view.Right.Focus();
            Ui.Press(OpenDiffs.KeysOf(diff), keys);
            Assert.True(view.SettingsButton.ContextMenu?.IsOpen, $"{keys}, which the diff's Settings names, did not open them");
            view.SettingsButton.ContextMenu!.Close();
        }
    }

    /// <summary>A file git mv renamed in a terminal before the folder opened, then one line of it changed, is measured from
    /// where the last commit has it: one change bar, Show Diff's one difference, and Rollback Lines putting that line back.</summary>
    private void A_file_git_mv_renamed_elsewhere_is_compared_with_where_the_last_commit_has_it(SharedScope scope)
    {
        Git("mv", "Shop.cs", "Store.cs");
        string store = Path.Combine(folder, "Store.cs");
        File.WriteAllText(store, Original.Replace("int count", "long count", StringComparison.Ordinal));
        MainWindow window = OpenOrSwitch(scope, openShop: false);
        window.OpenFile(store);
        Ui.Settle();
        Ui.Landed(() => window.Vcs.Changes.Any(c => c.Name == "Store.cs" && c.Kind == ChangeKind.Renamed), "Store.cs listed as renamed from Shop.cs");
        Ui.Landed(() => Marks(window).Count > 0, "Store.cs's change bars against what the last commit has as Shop.cs");
        Assert.True(Marks(window) is [{ Line: 2, Count: 1, Kind: ChangeMarkKind.Modified }],
            $"Store.cs, git mv'd from Shop.cs with one line changed, shows the bars [{string.Join(", ", Marks(window))}]: compared with nothing, every line is new");

        IDiffHost diff = Ui.Landed(window.ShowDiffAsync(PathNames.Canonical(store)), "Store.cs's diff")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        Assert.Equal(Original, view.Left.Document.Snapshot.ToString());
        Assert.True(view.Hunks.Count == 1, $"Show Diff of the renamed Store.cs found {view.Hunks.Count} differences from the last commit's Shop.cs, not its one line");
        diff.Close();
        Ui.Settle();

        window.EditorArea.CodeEditor.GoTo(new TextPosition(2, 0));
        window.Perform(AppActions.RollbackLines);
        Ui.Landed(() => Text(window) == Original, "Rollback Lines to put line 3 back as the last commit's Shop.cs has it");
        Ui.Landed(() => Marks(window).Count == 0, "the bar gone with the change rolled back");
    }

    /// <summary>Amend with no file chosen changes the last commit's message alone: the rename the Explorer made in the
    /// index goes into no commit and stays listed.</summary>
    private void Amend_with_no_file_chosen_rewords_the_last_commit_and_leaves_a_rename_out_of_it(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        Assert.Null(Ui.Await(window.RenameAsync(PathNames.Canonical(Path.Combine(folder, "Shop.cs")), "Store.cs"), "the rename"));
        CommitView commit = window.CommitView;
        window.Perform(AppActions.Commit);
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "Store.cs" && r.Change.Kind == ChangeKind.Renamed), "the rename in the Commit window");
        foreach (CommitRow row in commit.Rows.OfType<CommitRow>())
        {
            row.IsChosen = false;
        }
        Ui.ClickButton(commit, "Amend");
        Ui.Landed(() => commit.Message == "First", "Amend's message, the last commit's");
        commit.Message = "First, reworded";
        Ui.Click(commit.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains(StyleClasses.Primary) && b.IsEffectivelyVisible));
        Ui.Landed(() => Git("log", "-1", "--format=%s").Trim() == "First, reworded", "the amended commit");

        Assert.Equal("1", Git("rev-list", "--count", "HEAD").Trim());
        string held = Git("show", "--name-status", "--format=", "HEAD").Trim();
        Assert.True(held == "A\tShop.cs", $"Amend with no file chosen took the index's rename into the last commit, which now holds [{held}]");
        string listed = string.Join(", ", window.Vcs.Changes.Select(c => $"{c.Name} ({c.Kind})"));
        Assert.True(window.Vcs.Changes.Any(c => c.Name == "Store.cs" && c.Kind == ChangeKind.Renamed), $"After the amend the rename is no change: Git lists [{listed}]");
    }

    /// <summary>A file renamed in the Explorer, which stages the rename, commits with its change chosen: the old name, which
    /// only the last commit still has, is no pathspec git refuses to add.</summary>
    private void A_file_renamed_in_the_Explorer_is_committed_as_a_rename(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        Assert.Null(Ui.Await(window.RenameAsync(PathNames.Canonical(Path.Combine(folder, "Shop.cs")), "Store.cs"), "the rename"));
        Ui.Landed(() => window.Vcs.Changes.Any(c => c.Name == "Store.cs" && c.Kind == ChangeKind.Renamed), "Store.cs listed as renamed from Shop.cs");

        CommitResult made = Ui.Landed(window.Vcs.CommitAsync([.. window.Vcs.Changes.Where(c => c.Name == "Store.cs")], "Rename Shop", amend: false, push: false), "the commit");

        Assert.True(made.Commit.Succeeded, $"Committing the renamed file failed with: {made.Commit.Message}");
        Assert.Equal("R\tShop.cs\tStore.cs", Git("show", "--name-status", "--format=", "-M", "HEAD").Trim().Replace("R100", "R", StringComparison.Ordinal));
    }

    /// <summary>A git add made outside the window, of two files whole and of one change of a third, leaves the Commit window
    /// as it was: one Changes group in the same order, every box as it was, the files tagged staged and partly staged. A box
    /// unticked leaves git's index as it was, and Commit takes the staged change of the file staged in part and the other
    /// ticked files whole, the index left holding what was staged and not committed.</summary>
    private void A_git_add_outside_leaves_the_commit_window_as_it_was_and_the_commit_takes_what_is_staged_of_a_file_staged_in_part(SharedScope scope)
    {
        const string NotesStaged = "ONE\ntwo\nthree\nfour\nfive\n";
        const string NotesNow = "ONE\ntwo\nthree\nfour\nFIVE\n";
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "one\ntwo\nthree\nfour\nfive\n");
        File.WriteAllText(Path.Combine(folder, "Other.txt"), "old\n");
        File.WriteAllText(Path.Combine(folder, "Kept.txt"), "kept\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Notes");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), NotesNow);
        File.WriteAllText(Path.Combine(folder, "Other.txt"), "new\n");
        File.WriteAllText(Path.Combine(folder, "Kept.txt"), "kept, staged\n");
        File.AppendAllText(Path.Combine(folder, "Shop.cs"), "// changed\n");
        MainWindow window = OpenOrSwitch(scope, openShop: false);
        window.Perform(AppActions.ShowCommit);
        CommitView commit = window.CommitView;
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count() == 4, "the four changed files listed");
        Avalonia.Controls.ListBox list = Find(commit, commit.Rows);
        string before = Layout();
        Assert.True(before == "Changes: Kept.txt+ Notes.txt+ Other.txt+ Shop.cs+", $"The Commit window listed {before}");

        File.WriteAllText(Path.Combine(folder, "Notes.txt"), NotesStaged);
        Git("add", "Notes.txt", "Other.txt", "Kept.txt");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), NotesNow);
        Assert.True(window.Perform(AppActions.CommitRefresh), window.Status);
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count(r => r.Change.HoldsStaged) == 3, "the three files git add staged read as staged");
        Assert.True(Layout() == before, $"A git add outside moved the Commit window's files or turned their boxes: it listed {before}, then {Layout()}");
        Assert.True(TagOf("Notes.txt") == VcsWords.PartlyStagedTag.Shown && TagOf("Other.txt") == VcsWords.StagedTag.Shown && TagOf("Shop.cs") is null,
            $"The rows are tagged Notes.txt [{TagOf("Notes.txt")}], Other.txt [{TagOf("Other.txt")}] and Shop.cs [{TagOf("Shop.cs")}]");

        Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Ui.Row(list, RowOf("Kept.txt"))).OfType<Avalonia.Controls.CheckBox>().First(b => b.IsVisible));
        Ui.Landed(() => RowOf("Kept.txt").CheckState == false, "Kept.txt unticked");
        Assert.Equal("Kept.txt\nNotes.txt\nOther.txt\n", Git("diff", "--cached", "--name-only"));

        commit.Message = "What is ticked";
        Assert.True(Ui.Landed(commit.CommitAsync(false), "the commit"), window.Status);
        Assert.Equal(NotesStaged, Git("show", "HEAD:Notes.txt"));
        Assert.Equal("new\n", Git("show", "HEAD:Other.txt"));
        Assert.EndsWith("// changed\n", Git("show", "HEAD:Shop.cs"), StringComparison.Ordinal);
        Assert.Equal("kept\n", Git("show", "HEAD:Kept.txt"));
        Assert.Equal(NotesNow, File.ReadAllText(Path.Combine(folder, "Notes.txt")));
        Assert.True(Git("diff", "--cached", "--name-only") == "Kept.txt\n" && Git("diff", "--name-only") == "Notes.txt\n",
            $"After the commit git's index holds [{Git("diff", "--cached", "--name-only").Trim()}] apart from the last commit and the working tree [{Git("diff", "--name-only").Trim()}] apart from the index");

        // Each group with its files and their boxes: + ticked, - unticked, ~ in part.
        string Layout() => string.Join("; ", window.CommitView.Rows.OfType<CommitGroup>().Select(g =>
            $"{g.Name}: {string.Join(' ', g.Rows.Select(r => r.Change.Name + (r.CheckState switch { true => "+", false => "-", null => "~" })))}"));

        CommitRow RowOf(string name) => window.CommitView.Rows.OfType<CommitRow>().Single(r => r.Change.Name == name);

        // The staged tag the row shows, if any.
        string? TagOf(string name) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(Ui.Row(Find(window.CommitView, window.CommitView.Rows), RowOf(name)))
            .OfType<Avalonia.Controls.TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text)
            .FirstOrDefault(t => t == VcsWords.StagedTag.Shown || t == VcsWords.PartlyStagedTag.Shown);
    }

    /// <summary>A copy of a file made at the name a rename gave it, once Undo took the rename back, is new: Git lists it
    /// as unversioned, and its diff shows no file of the last commit's beside it, never the original's text (#2287).</summary>
    private void A_copy_made_at_the_name_an_undone_rename_gave_its_file_is_new_and_compared_with_nothing(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        string shop = PathNames.Canonical(Path.Combine(folder, "Shop.cs"));
        string store = Path.Combine(folder, "Store.cs");
        Assert.Null(Ui.Await(window.RenameAsync(shop, "Store.cs"), "the rename"));
        window.ShowToolWindow(ToolWindowIds.Explorer);
        window.ExplorerView.Reveal(PathNames.Canonical(store));
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == PathNames.Canonical(store)));
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.Exists(shop) && !File.Exists(store), () => $"Undo to take the rename back: {window.Status}");

        File.Copy(shop, store);
        store = PathNames.Canonical(store);
        Ui.WaitFor(() => window.Vcs.Changes.Any(c => c.Path == store && c.Kind == ChangeKind.Unversioned),
            () => $"the copy listed as unversioned, where Git lists [{string.Join(", ", window.Vcs.Changes.Select(c => $"{c.Name} ({c.Kind})"))}]");
        IDiffHost diff = Ui.Landed(window.ShowDiffAsync(store), "the copy's diff")!;
        OpenDiffs.ShowsNoFile(OpenDiffs.ViewOf(diff), MergeSide.Left);
        diff.Close();
    }

    /// <summary>Amend's last-commit message, read while the person types or unticks Amend, never replaces what was typed
    /// meanwhile nor lands once Amend is off; and Amend unticked takes away the message it gave, from a box nothing was ever
    /// typed in too, and nothing the person wrote in its place.</summary>
    private void Amends_last_message_read_late_keeps_what_was_typed_meanwhile_and_lands_nowhere_once_amend_is_off(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        CommitView commit = window.CommitView;
        window.Perform(AppActions.Commit);
        Ui.Settle();

        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Vcs.HoldNextLastMessage(answer.Task);
        Ui.ClickButton(commit, "Amend");
        commit.FocusMessage();
        window.KeyTextInput("Typed while git read");
        answer.SetResult();
        Ui.Settle();
        Assert.True(commit.Message == "Typed while git read", $"The last commit's message, read as Amend was ticked, replaced what was typed meanwhile: the box reads \"{commit.Message}\"");

        Ui.ClickButton(commit, "Amend");
        commit.Message = string.Empty;
        Ui.Settle();
        answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Vcs.HoldNextLastMessage(answer.Task);
        Ui.ClickButton(commit, "Amend");
        Ui.ClickButton(commit, "Amend");
        answer.SetResult();
        Ui.Settle();
        Assert.False(commit.Amend);
        Assert.True(commit.Message.Length == 0, $"The last commit's message landed in the box after Amend was unticked: it reads \"{commit.Message}\"");

        string last = Ui.Await(window.Vcs.LastMessageAsync(), "the last commit's message")!;
        // A window just opened has a box with no text at all, not even an empty one.
        commit.Message = null!;
        Ui.ClickButton(commit, "Amend");
        Ui.Landed(() => commit.Message == last, "Amend's message, the last commit's");
        Ui.ClickButton(commit, "Amend");
        Ui.Settle();
        Assert.True(commit.Message.Length == 0, $"Amend unticked left the last commit's message in a box nothing was typed in: it reads \"{commit.Message}\"");

        Ui.ClickButton(commit, "Amend");
        Ui.Landed(() => commit.Message == last, "Amend's message again");
        commit.Message = "Written while amending";
        Ui.ClickButton(commit, "Amend");
        Ui.Settle();
        Assert.True(commit.Message == "Written while amending", $"Amend unticked took what was written since it was ticked: the box reads \"{commit.Message}\"");
    }

    private void Rollback_lines_puts_the_change_under_the_caret_back_as_the_last_commit_has_it(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.GetLineStart(4), 0, "    // added\n")]);
        editor.GoTo(new TextPosition(0, 0));
        window.KeyTextInput("public ");
        Ui.Landed(() => Marks(window).Count == 2, "two change bars");
        Assert.Contains(Marks(window), m => m.Kind == ChangeMarkKind.Added && m.Line == 4 && m.Count == 1);

        editor.GoTo(new TextPosition(4, 2));
        window.Perform(AppActions.RollbackLines);
        Ui.Landed(() => !Text(window).Contains("// added", StringComparison.Ordinal), "the added line gone");
        Assert.StartsWith("public class Shop", Text(window), StringComparison.Ordinal);
        editor.GoTo(new TextPosition(0, 3));
        window.Perform(AppActions.RollbackLines);
        Ui.Landed(() => Text(window) == Original, "the file as committed");
        Ui.Landed(() => Marks(window).Count == 0, "the bars cleared");
    }

    /// <summary>A save writes the new text beside the file and moves it over the file: Git reading the folder in that moment
    /// (a read under way as Save is pressed) lists the file saved as changed, never the temporary file.</summary>
    private void A_file_saved_as_git_reads_the_folder_is_listed_as_changed_and_its_saves_temporary_file_never_is(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        string saving = Path.Combine(folder, "Shop.cs" + FileText.SaveSuffix);
        List<string> listed = [];
        window.Vcs.Changed += (_, _) => listed.AddRange(window.Vcs.Changes.Select(c => c.Name));
        window.EditorArea.CodeEditor.GoTo(new TextPosition(0, 0));
        window.KeyTextInput("sealed ");
        _ = window.Vcs.RefreshAsync();
        window.Perform(AppActions.Save);

        // That read may find the temporary file; one made while it is there, as a save has it, finds it for certain.
        File.WriteAllText(saving, "sealed " + Original);
        _ = window.Vcs.RefreshAsync();
        Ui.Settle();
        Assert.Equal(["Shop.cs"], window.Vcs.Changes.Select(c => c.Name));
        Assert.DoesNotContain(Path.GetFileName(saving), listed);
    }

    /// <summary>Rollback from the Commit window, the new file chosen by hand (unversioned files are not chosen at first),
    /// asks first, saying the new file is deleted, then puts back the changed file and deletes the new one, once another
    /// program reading them lets them go (Windows refuses git meanwhile).</summary>
    private void Rollback_puts_back_a_file_another_program_was_reading_and_deletes_a_new_one_it_held_once_they_are_let_go(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        string shop = Path.Combine(folder, "Shop.cs");
        string added = Path.Combine(folder, "Prices.cs");
        File.WriteAllText(added, "class Prices { }\n");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(0, 0));
        window.KeyTextInput("sealed ");
        window.Perform(AppActions.Save);
        _ = window.Vcs.RefreshAsync();
        Ui.Landed(() => window.Vcs.Changes.Count == 2, "a changed file and a new one listed");
        Assert.DoesNotContain(window.CommitView.Chosen, c => c.Kind == ChangeKind.Unversioned);
        string? asked = null;
        window.Confirm = (title, text, yes) =>
        {
            asked = text;
            return Task.FromResult(true);
        };
        foreach (CommitRow row in window.CommitView.Rows.OfType<CommitRow>())
        {
            row.IsChosen = true;
        }

        // Another program reads both until git has tried once, which Windows refuses (git deletes the old file first).
        FileStream reading = new(shop, FileMode.Open, FileAccess.Read, FileShare.Read);
        FileStream holding = new(added, FileMode.Open, FileAccess.Read, FileShare.Read);
        EventHandler<Passenger.Core.ChildEnd> letGo = (_, end) =>
        {
            if (end.Command.Contains(" restore ", StringComparison.Ordinal))
            {
                reading.Dispose();
                holding.Dispose();
            }
        };
        Passenger.Core.ChildProcesses.Ended += letGo;
        try
        {
            RollbackChosen(window);
            AssertNothingChanged(window);
        }
        finally
        {
            Passenger.Core.ChildProcesses.Ended -= letGo;
            reading.Dispose();
            holding.Dispose();
        }
        Assert.Contains("deleted", asked, StringComparison.Ordinal);
        Assert.Equal(Original, File.ReadAllText(shop));
        Assert.False(File.Exists(added), "The new file stayed after the program holding it let go");
        Ui.Landed(() => Text(window) == Original, "the open file at the last commit's text");
        Assert.Equal("Rolled back 2 files", window.Status);
    }

    /// <summary>Rollback of a changed file, staged in part, and an unversioned one, as its question says first, is one command:
    /// one Undo, asked once, gives the changed one its text again, staged as it was, and brings the unversioned one back out
    /// of the Trash. Of a file open in the editor, Undo there gives its text back (#3598).</summary>
    private void One_undo_takes_a_rollback_back_whole_and_the_question_says_so(SharedScope scope)
    {
        string shop = Path.Combine(folder, "Shop.cs");
        string added = Path.Combine(folder, "Prices.cs");
        File.WriteAllText(shop, "sealed " + Original);
        Git("add", "Shop.cs");
        string stagedThen = Git("diff", "--cached");
        string changed = "public sealed " + Original;
        File.WriteAllText(shop, changed);
        File.WriteAllText(added, "class Prices { }\n");
        MainWindow window = OpenOrSwitch(scope, openShop: false);
        Ui.Landed(() => window.Vcs.Changes.Count == 2, "a changed file and a new one listed");
        List<string> asked = [];
        window.Confirm = (_, text, _) =>
        {
            asked.Add(text);
            return Task.FromResult(true);
        };
        window.ShowToolWindow(ToolWindowIds.Commit);
        Ui.Settle();
        foreach (CommitRow row in window.CommitView.Rows.OfType<CommitRow>())
        {
            row.IsChosen = true;
        }

        RollbackChosen(window);
        Ui.WaitFor(() => window.Status == "Rolled back 2 files" || window.Status?.Contains("could not", StringComparison.Ordinal) == true, () => $"the rollback: {window.Status}");
        Assert.True(asked.Count == 1 && asked[0].Contains(VcsWords.UnversionedToTrash.Shown, StringComparison.Ordinal) && asked[0].Contains(VcsWords.UndoBringsOthersBack.Shown, StringComparison.Ordinal)
            && !asked[0].Contains(VcsWords.CannotBeUndone.Shown, StringComparison.Ordinal), $"Rollback asked: {string.Join(" | ", asked)}");
        Assert.True(Git("diff", "--cached").Length == 0, "The rollback left Shop.cs staged");
        Assert.True(File.ReadAllText(shop) == Original && !File.Exists(added), $"The rollback left Shop.cs changed or Prices.cs there: {window.Status}");
        Assert.True(File.ReadAllText(Path.Combine(trash, "Prices.cs")) == "class Prices { }\n", "Rollback did not move Prices.cs to the Trash");

        asked.Clear();
        window.ShowToolWindow(ToolWindowIds.Explorer);
        window.ExplorerView.Reveal(PathNames.Canonical(shop));
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == PathNames.Canonical(shop)));
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.Exists(added), () => $"one Undo to bring Prices.cs back: {window.Status}");
        Assert.True(asked.Count == 1 && asked[0].Contains("Prices.cs", StringComparison.Ordinal) && asked[0].Contains("Shop.cs", StringComparison.Ordinal), $"Undo of the rollback asked: {string.Join(" | ", asked)}");
        Assert.Equal("class Prices { }\n", File.ReadAllText(added));
        Assert.True(File.ReadAllText(shop) == changed, $"One Undo left Shop.cs as the rollback did: {window.Status}");
        Ui.Settle();
        Assert.True(Git("diff", "--cached") == stagedThen, "Undo did not stage what was staged of Shop.cs before the rollback");
        Assert.Empty(Directory.EnumerateFileSystemEntries(trash));
        Task read = window.Vcs.RefreshAsync();
        Ui.Landed(() => read.IsCompleted, "Git read again");
        string listed = string.Join(", ", window.Vcs.Changes.Select(c => $"{c.Name} ({c.Kind})"));
        Assert.True(listed == "Shop.cs (Modified), Prices.cs (Unversioned)" || listed == "Prices.cs (Unversioned), Shop.cs (Modified)", $"After Undo Git lists [{listed}]");

        window.OpenFile(shop);
        Ui.Settle();
        foreach (CommitRow row in window.CommitView.Rows.OfType<CommitRow>())
        {
            row.IsChosen = row.Change.Name == "Shop.cs";
        }
        asked.Clear();
        RollbackChosen(window);
        Ui.WaitFor(() => Text(window) == Original, () => $"the open file to take its rollback: {window.Status}");
        Ui.Settle();
        Assert.True(asked.Count == 1 && asked[0].Contains(VcsWords.UndoBringsBack.Shown, StringComparison.Ordinal), $"Rollback of the open file asked: {string.Join(" | ", asked)}");
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => Text(window) == changed, () => $"Undo in the editor to give the rolled back text again: {window.Status}");
    }

    /// <summary>A rollback of an open file with a byte order mark and the right to run, and of a file standing where Git tracks a
    /// link (not on Windows, whose Git writes none), is one command: Undo gives the first its bytes and its right again, and
    /// the second its text as a file, nothing written to where the link leads; Redo rolls both back. Where the mark is the
    /// only change, Undo in the editor writes it again (#3925, #3931).</summary>
    private void Undo_of_a_rollback_gives_an_open_file_its_bytes_again_and_one_that_stood_where_git_has_a_link(SharedScope scope)
    {
        const string Text = "put in place of the link\n", Led = "where the link leads\n";
        const UnixFileMode Runs = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        string shop = Path.Combine(folder, "Shop.cs"), link = Path.Combine(folder, "Link.txt"), led = Path.Combine(folder, "Led.txt");
        byte[] marked = [.. System.Text.Encoding.UTF8.Preamble, .. System.Text.Encoding.UTF8.GetBytes(Original)], plain = System.Text.Encoding.UTF8.GetBytes(Original);
        bool links = !OperatingSystem.IsWindows();
        if (links)
        {
            File.WriteAllText(led, Led);
            File.CreateSymbolicLink(link, "Led.txt");
            Git("add", "Led.txt", "Link.txt");
            Git("commit", "-q", "-m", "A link");
            File.Delete(link);
            File.WriteAllText(link, Text);
        }
        File.WriteAllBytes(shop, marked);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(shop, Runs);
        }
        MainWindow window = OpenOrSwitch(scope, openShop: false);
        window.OpenFile(shop);
        int files = links ? 2 : 1;
        Ui.Landed(() => window.Vcs.Changes.Count == files, "the changed files listed");
        window.Confirm = (_, _, _) => Task.FromResult(true);
        RollBack();
        RolledBack();
        window.ShowToolWindow(ToolWindowIds.Explorer);
        window.ExplorerView.Reveal(PathNames.Canonical(shop));
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == PathNames.Canonical(shop)));
        if (links)
        {
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => !FileLinks.Is(new FileInfo(link)) && File.ReadAllBytes(shop).SequenceEqual(marked), () => $"Undo to give both files back: {window.Status}");
            Ui.Settle();
            Assert.Equal(Text, File.ReadAllText(link));
            Assert.Equal(Led, File.ReadAllText(led));
            Assert.True(window.EditorArea.Find(PathNames.Canonical(shop)) is { HasBom: true, IsModified: false }, "the tab of the file holds other bytes than the file");
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(Runs, File.GetUnixFileMode(shop));
            }
            Ui.Run(window, EditorActions.Redo);
            Ui.WaitFor(() => FileLinks.Is(new FileInfo(link)) && File.ReadAllBytes(shop).SequenceEqual(plain), () => $"Redo to roll both back: {window.Status}");
            RolledBack();
        }

        // The mark alone, taken back in the file's own editor.
        File.WriteAllBytes(shop, marked);
        window.OpenFile(shop);
        Task read = window.Vcs.RefreshAsync();
        Ui.Landed(() => read.IsCompleted && window.Vcs.Changes.Count == 1 && window.EditorArea.Active is { HasBom: true }, "the file with its mark alone changed");
        RollBack();
        Ui.WaitFor(() => File.ReadAllBytes(shop).SequenceEqual(plain), () => $"the rollback of the mark: {window.Status}");
        Ui.Settle();
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllBytes(shop).SequenceEqual(marked), () => $"Undo in the editor to write the mark again: {window.Status}");

        void RollBack()
        {
            window.ShowToolWindow(ToolWindowIds.Commit);
            Ui.Settle();
            foreach (CommitRow row in window.CommitView.Rows.OfType<CommitRow>())
            {
                row.IsChosen = true;
            }
            RollbackChosen(window);
        }

        void RolledBack()
        {
            Ui.WaitFor(() => File.ReadAllBytes(shop).SequenceEqual(plain) && !window.Vcs.IsBusy, () => $"the rollback: {window.Status}");
            Ui.Settle();
            Assert.Equal(links, FileLinks.Is(new FileInfo(link)));
            Assert.Equal(links ? Led : string.Empty, links ? File.ReadAllText(led) : string.Empty);
        }
    }

    /// <summary>Go to Ignoring Line opens the .gitignore at the line that matches a path, saying that a file it matches is ignored,
    /// and that one Git tracks is not, though the line matches it.</summary>
    private void Go_to_Ignoring_Line_says_of_a_tracked_file_a_line_matches_that_it_is_not_ignored(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, ".gitignore"), "*.log\nShop.cs\n");
        File.WriteAllText(Path.Combine(folder, "build.log"), "one\n");
        MainWindow window = OpenOrSwitch(scope, openShop: false);
        foreach ((string name, string decides, int line, string pattern) in ((string, string, int, string)[])[("Shop.cs", "tracked", 2, "Shop.cs"), ("build.log", "ignored", 1, "*.log")])
        {
            Task gone = window.GoToIgnoringLineAsync(PathNames.Canonical(Path.Combine(folder, name)));
            Ui.Landed(() => gone.IsCompleted, $"the line that ignores {name}");
            Assert.Equal(VcsWords.IgnoringLine(name, decides, line.ToString(System.Globalization.CultureInfo.InvariantCulture), ".gitignore", pattern).Shown, window.Status);
            Assert.Equal(line - 1, window.EditorArea.CodeEditor.CaretPosition.Line);
        }
    }

    /// <summary>A rollback leaves every file the last commit has as it has it where something else took its name since: a new
    /// file at a renamed file's old name and the file of a removal from the index alone, both rows chosen, and, their rows
    /// not chosen, a folder at a file's name and a file where a folder was. One Undo brings each back with what it held, and
    /// Redo rolls back again (#4224).</summary>
    private void A_rollback_gives_back_each_name_something_else_took_since_and_one_undo_brings_that_back(SharedScope scope)
    {
        string At(params string[] parts) => Path.Combine([folder, .. parts]);
        (string Path, string Text)[] committed = [(At("Order.cs"), "class Order { }\n"), (At("local.json"), "{}\n"), (At("notes"), "notes\n"), (At("docs", "deep", "guide.md"), "a guide\n")];
        foreach ((string path, string text) in committed)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
        Git("add", "-A");
        Git("commit", "-q", "-m", "Names to take");
        Git("mv", "Order.cs", "OrderBase.cs");
        Git("rm", "-q", "--cached", "local.json");
        File.Delete(At("notes"));
        Directory.Delete(At("docs"), recursive: true);
        (string Path, string Text)[] since = [(At("OrderBase.cs"), "class Order { }\n"), (At("Order.cs"), "class Order : OrderBase { }\n"), (At("local.json"), "{ \"mine\": 1 }\n"),
            (At("notes", "today.txt"), "today\n"), (At("docs"), "a file now\n")];
        Directory.CreateDirectory(At("notes"));
        foreach ((string path, string text) in since)
        {
            File.WriteAllText(path, text);
        }
        string before = Git("status", "--porcelain");
        MainWindow window = OpenOrSwitch(scope, openShop: false);
        Ui.Landed(() => window.Vcs.Changes.Count == 8, () => $"the four changes and the four new files listed, not [{Listed()}]");
        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.ShowToolWindow(ToolWindowIds.Commit);
        Ui.Settle();
        foreach (CommitRow row in window.CommitView.Rows.OfType<CommitRow>())
        {
            row.IsChosen = row.Change.Kind is not ChangeKind.Unversioned || row.Change.Name is "Order.cs" or "local.json";
        }

        RollbackChosen(window);
        Ui.Landed(() => Git("status", "--porcelain").Length == 0, () => $"every file as the last commit has it, not [{Git("status", "--porcelain")}]: {window.Status}");
        Rolled();

        window.ShowToolWindow(ToolWindowIds.Explorer);
        window.ExplorerView.Reveal(PathNames.Canonical(At("Shop.cs")));
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == PathNames.Canonical(At("Shop.cs"))));
        Ui.Run(window, EditorActions.Undo);
        Ui.Landed(() => Git("status", "--porcelain") == before, () => $"one Undo to bring back what stood there, not [{Git("status", "--porcelain")}]: {window.Status}");
        Assert.All(since, file => Assert.Equal(file.Text, File.ReadAllText(file.Path)));
        Assert.Empty(Directory.EnumerateFileSystemEntries(trash));

        Ui.Run(window, EditorActions.Redo);
        Ui.Landed(() => Git("status", "--porcelain").Length == 0, () => $"Redo to roll back again, not [{Git("status", "--porcelain")}]: {window.Status}");
        Rolled();

        void Rolled()
        {
            Ui.Settle();
            Assert.All(committed, file => Assert.True(File.Exists(file.Path) && File.ReadAllText(file.Path) == file.Text, $"{file.Path} is not as the last commit has it: {window.Status}"));
            Assert.False(File.Exists(At("OrderBase.cs")), "The rollback of a rename left the file at its new name");
        }

        string Listed() => string.Join(", ", window.Vcs.Changes.Select(c => $"{c.Name} ({c.Kind})"));
    }

    /// <summary>Rollback of a new file another program added to Git (git add, or a merge's), which no commit holds, keeps
    /// it on disk as it is now, unversioned, as the question says first; the changed file beside it goes back.</summary>
    private void Rollback_keeps_a_new_file_another_program_added_to_git_on_disk_and_says_so_first(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        string shop = Path.Combine(folder, "Shop.cs");
        string prices = Path.Combine(folder, "Prices.cs");
        File.WriteAllText(prices, "class Prices { }\n");
        Git("add", "Prices.cs");
        File.AppendAllText(prices, "// changed since the add\n");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(0, 0));
        window.KeyTextInput("sealed ");
        window.Perform(AppActions.Save);
        _ = window.Vcs.RefreshAsync();
        Ui.Landed(() => window.Vcs.Changes.Count == 2 && window.Vcs.Changes.Any(c => c.Name == "Prices.cs" && c.Kind == ChangeKind.Added), "the added file and the changed one listed");
        string? asked = null;
        window.Confirm = (title, text, yes) =>
        {
            asked = text;
            return Task.FromResult(true);
        };

        RollbackChosen(window);
        Ui.Settle();
        Assert.True(asked is not null && asked.Contains("Files added to Git stay on disk", StringComparison.Ordinal) && !asked.Contains("deleted", StringComparison.Ordinal),
            $"Rollback asked \"{asked}\"");
        Assert.True(File.Exists(prices), $"Rollback deleted Prices.cs, which Git was given to add, though it asked \"{asked}\"");
        Assert.Equal("class Prices { }\n// changed since the add\n", File.ReadAllText(prices));
        Assert.Empty(Git("ls-files", "--", "Prices.cs").Trim());
        Assert.Equal(Original, File.ReadAllText(shop));
        string listed = string.Join(", ", window.Vcs.Changes.Select(c => $"{c.Name} ({c.Kind})"));
        Assert.True(listed == "Prices.cs (Unversioned)", $"After the rollback Git lists [{listed}]");
        Assert.Equal("Rolled back 2 files", window.Status);
    }

    private void Blank_lines_added_at_the_end_of_a_file_show_an_added_bar_and_a_difference_and_roll_back(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        CodeEditor editor = window.EditorArea.CodeEditor;

        // Two blank lines after the last, which git diff lists as added.
        editor.GoTo(new TextPosition(6, 0));
        Ui.Press(window, "ENTER");
        Ui.Press(window, "ENTER");
        Assert.Equal(Original + "\n\n", Text(window));
        // The first Enter's bar can land before the second's: the wait is for the bar over both.
        Ui.Landed(() => Marks(window).SequenceEqual([new ChangeMark(6, 2, ChangeMarkKind.Added)]), "a bar over both blank lines");
        Task<IDiffHost?> opening = window.ShowDiffAsync(window.EditorArea.Active!.Path);
        IDiffHost diff = Ui.Landed(opening, "the diff open")!;
        Assert.Equal([new DiffHunk(6, 0, 6, 2)], OpenDiffs.ViewOf(diff).Hunks);
        diff.Close();

        editor.GoTo(new TextPosition(7, 0));
        window.Perform(AppActions.RollbackLines);
        Ui.Landed(() => Text(window) == Original, "the blank lines gone");
        Ui.Landed(() => Marks(window).Count == 0, "the bar gone");
    }

    /// <summary>In a new solution's folder of no repository, the Git window lists no branch, and Create Git Repository from
    /// the Commit window's empty state writes the .NET .gitignore and makes the repository: the Commit window lists the
    /// solution's files and the .gitignore, nothing of bin or obj, as git does, and the action is offered no more.</summary>
    private void Create_git_repository_from_the_commit_windows_empty_state_leaves_build_output_out_of_the_changes()
    {
        string solution = PathNames.Canonical(TestFolders.Create("git-create-"));
        TestFolders.Write(solution, "Shop.slnx", "<Solution>\n  <Project Path=\"Shop/Shop.csproj\" />\n</Solution>\n");
        TestFolders.Write(solution, "Shop/Shop.csproj", TestProjects.Console());
        TestFolders.Write(solution, "Shop/Program.cs", "System.Console.WriteLine(\"Shop\");\n");
        TestFolders.Write(solution, $"Shop/bin/Debug/{TestProjects.Framework}/Shop.dll", string.Empty);
        TestFolders.Write(solution, $"Shop/obj/Debug/{TestProjects.Framework}/Shop.dll", string.Empty);
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        window.Perform(AppActions.ShowGit);
        window.Perform(AppActions.ShowCommit);
        CommitView commit = window.CommitView;
        Ui.Settle();
        Assert.True(window.Vcs.Repository is null && window.GitBranches.Rows.Count == 0,
            $"The Git window of a folder in no repository lists [{string.Join(", ", window.GitBranches.Rows.Select(r => r.Title))}]");
        Assert.Contains(window.GitLog.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && b.Content as string == ActionTitles.CreateRepository.English);

        Ui.ClickButton(commit, ActionTitles.CreateRepository.English);
        string[] Listed() => [.. commit.Rows.OfType<CommitRow>().Select(r => Path.GetRelativePath(solution, r.Change.Path).Replace('\\', '/')).Order(StringComparer.Ordinal)];
        Ui.WaitFor(() => window.Vcs.Repository is not null && Listed().Contains(".gitignore"),
            () => $"the repository made with its .gitignore, where the Commit window lists [{string.Join(", ", Listed())}] and the status bar says '{window.Status}'");
        Assert.Equal([".gitignore", "Shop.slnx", "Shop/Program.cs", "Shop/Shop.csproj"], Listed());
        Assert.Contains("[Bb]in/", File.ReadAllText(Path.Combine(solution, ".gitignore")), StringComparison.Ordinal);
        string untracked = TestGit.Run(solution, "status", "--porcelain", "--untracked-files=all");
        Assert.True(!untracked.Contains("/bin/", StringComparison.Ordinal) && !untracked.Contains("/obj/", StringComparison.Ordinal),
            $"git offers build output for the first commit:\n{untracked}");
        Assert.Equal($"Created a Git repository in {Path.GetFileName(solution)}", window.Status);
        Ui.WaitFor(() => window.GitBranches.Rows.Count > 0, "the Git window to list the new repository's HEAD");
        Assert.Equal(Refusals.InRepository.Shown, window.Actions.WhyNot(AppActions.CreateRepository, window.Actions.Context())?.Shown);
        Assert.DoesNotContain(commit.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && b.Content as string == ActionTitles.CreateRepository.English);
        window.Close();
    }

    private void Add_to_gitignore_keeps_the_files_byte_order_mark_its_windows_line_breaks_and_an_unsaved_edit_to_it(SharedScope scope)
    {
        // As Visual Studio's template writes one: a byte order mark and CRLF, its last line with no break.
        string ignore = Path.Combine(folder, ".gitignore");
        File.WriteAllBytes(ignore, [0xEF, 0xBB, 0xBF, .. "bin/\r\nobj/"u8]);
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "scratch\n");
        MainWindow window = OpenOrSwitch(scope);
        window.OpenFile(ignore);
        Ui.Settle();
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
        window.KeyTextInput("# out ");
        Ui.Settle();

        window.Perform(AppActions.ShowCommit);
        Avalonia.Controls.ListBox changes = Find(window.CommitView, window.CommitView.Rows);
        Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "notes.txt"), "the unversioned file listed");
        changes.SelectedItem = window.CommitView.Rows.OfType<CommitRow>().First(r => r.Change.Name == "notes.txt");
        Ui.ChooseFromMenu(changes, "Add to .gitignore");
        Assert.Equal([0xEF, 0xBB, 0xBF, .. "# out bin/\r\nobj/\r\n/notes.txt\r\n"u8], File.ReadAllBytes(ignore));
        Ui.Landed(() => window.Vcs.Changes.All(c => c.Name != "notes.txt"), "the ignored file gone from the changes");
        Passenger.App.Workspace.OpenDocument shown = window.EditorArea.Documents.Single(d => d.Name == ".gitignore");
        Assert.Equal("# out bin/\r\nobj/\r\n/notes.txt\r\n", shown.Text.Snapshot.ToString());
        Assert.False(shown.IsModified, "The open .gitignore shows unsaved changes it does not have");
    }

    /// <summary>Add to .gitignore with no .gitignore makes one as its .editorconfig asks, a byte order mark and CRLF, and
    /// Undo then Redo in the Solution view puts it back in those same bytes, whether it was closed or open when undone.</summary>
    private void Add_to_gitignore_making_the_file_as_its_editorconfig_asks_and_Undo_then_Redo_put_it_back_in_the_same_bytes(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, ".editorconfig"), "root = true\n\n[*]\nend_of_line = crlf\ncharset = utf-8-bom\n");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "scratch\n");
        string ignore = Path.Combine(PathNames.Canonical(folder), ".gitignore");
        MainWindow window = OpenOrSwitch(scope);
        List<string> asked = [];
        window.Confirm = (_, text, _) =>
        {
            asked.Add(text);
            return Task.FromResult(true);
        };
        window.Perform(AppActions.ShowCommit);
        Avalonia.Controls.ListBox changes = Find(window.CommitView, window.CommitView.Rows);
        Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "notes.txt"), "the unversioned file listed");
        changes.SelectedItem = window.CommitView.Rows.OfType<CommitRow>().First(r => r.Change.Name == "notes.txt");
        Ui.ChooseFromMenu(changes, "Add to .gitignore");
        byte[] made = [0xEF, 0xBB, 0xBF, .. "/notes.txt\r\n"u8];
        Assert.Equal(made, File.ReadAllBytes(ignore));

        foreach (bool open in new[] { false, true })
        {
            if (open)
            {
                window.OpenFile(ignore);
                Ui.Settle();
            }
            Global(window, EditorActions.Undo);
            Assert.True(!File.Exists(ignore), $"Undo left the .gitignore Add to .gitignore made ({(open ? "open" : "closed")}): {window.Status}; asked [{string.Join("; ", asked)}]");
            Global(window, EditorActions.Redo);
            Assert.True(File.Exists(ignore) && File.ReadAllBytes(ignore).AsSpan().SequenceEqual(made),
                $"Redo of Add to .gitignore, undone {(open ? "open" : "closed")}, wrote {(File.Exists(ignore) ? Convert.ToHexString(File.ReadAllBytes(ignore)) : "nothing")}, not {Convert.ToHexString(made)}: {window.Status}");
        }
    }

    /// <summary>The Explorer's Git menu adds an unversioned file to .gitignore and goes to the line ignoring a file, saying
    /// it; the open .gitignore says on hover what a line ignores, fades a line ignoring nothing, marks one a later line takes
    /// back, and completes an untracked folder, each as git answers.</summary>
    private void The_explorer_adds_to_gitignore_and_goes_to_the_ignoring_line_and_a_gitignore_says_what_each_line_ignores_as_git_answers(SharedScope scope)
    {
        string root = PathNames.Canonical(folder);
        string ignore = Path.Combine(root, ".gitignore");
        File.WriteAllText(ignore, "*.log\nnothing-here\n*.tmp\n!keep.tmp\n");
        foreach (string name in (string[])["a.log", "keep.tmp", "notes.txt", "scratch/x.dat"])
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(root, name))!);
            File.WriteAllText(Path.Combine(root, name), "scratch\n");
        }
        MainWindow window = OpenOrSwitch(scope);
        Ui.Landed(() => window.Vcs.Changes.Any(c => c.Name == "notes.txt"), "the unversioned file listed");
        Ui.ChooseFromRowMenu(window, Row(window, Path.Combine(root, "notes.txt")), "Git", "Add to .gitignore");
        Ui.WaitFor(() => File.ReadAllText(ignore).EndsWith("\n/notes.txt\n", StringComparison.Ordinal), () => $"notes.txt added to .gitignore: {window.Status}");

        Ui.ChooseFromRowMenu(window, Row(window, Path.Combine(root, "a.log")), "Git", "Go to Ignoring Line");
        Ui.WaitFor(() => window.Status == "a.log is ignored by line 1 of .gitignore (*.log)", () => $"Go to Ignoring Line said: {window.Status}");
        Passenger.App.Workspace.OpenDocument shown = window.EditorArea.Active!;
        Assert.Equal(ignore, shown.Path);

        string[] marked = ["Unnecessary nothing-here = Ignores nothing in the working tree", "Warning *.tmp = Ignores nothing: line 4 takes back everything it ignores"];
        Ui.WaitFor(() => Marked().SequenceEqual(marked), () => $"The .gitignore's marks are {string.Join("; ", Marked())}");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        Ui.RestOn(editor, 1);
        Ui.WaitFor(() => window.Assist.HoverText?.Contains("Ignores 1 path here: a.log", StringComparison.Ordinal) == true, () => $"The card on *.log says {window.Assist.HoverText}");
        window.MouseMove(new Avalonia.Point(1, 1), Avalonia.Input.RawInputModifiers.None);

        editor.Selections = SelectionSet.Single(editor.Document.Snapshot.Length);
        window.KeyTextInput("scr");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "scratch/", () => $"Completion lists {string.Join(", ", window.Assist.CompletionLabels)} for scr");
        Ui.Press(window, "ENTER");
        Assert.EndsWith("\nscratch/", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        IEnumerable<string> Marked() => shown.Markers.Select(m => $"{m.Kind} {shown.Text.Snapshot.GetText(m.Range.Start, m.Range.Length)} = {m.Message}");
    }

    /// <summary>Undo or Redo of the window's last command of files, run in the Solution view with Shop.cs's row chosen.</summary>
    private void Global(MainWindow window, string action)
    {
        string shop = PathNames.Canonical(Path.Combine(folder, "Shop.cs"));
        Assert.True(window.Perform(AppActions.FocusExplorer), "The Solution view did not come forward");
        window.ExplorerView.Reveal(shop);
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == shop));
        Ui.Run(window, action);
        Ui.Settle();
    }

    /// <summary>Add to .gitignore has Git ignore the chosen file and no other, whatever its name holds: notes.txt at the top
    /// and not docs/notes.txt, [draft].md and not d.md (its brackets a pattern), #todo.txt and !keep.txt (a comment and a
    /// negation written plainly), and where a name can hold them a wildcard and a space it ends with.</summary>
    private void Add_to_gitignore_has_git_ignore_the_chosen_file_and_no_other_whatever_its_name_holds(SharedScope scope)
    {
        // Windows takes no '*' in a name, and drops a space it ends with.
        string[] chosen = ["notes.txt", "[draft].md", "#todo.txt", "!keep.txt", .. OperatingSystem.IsWindows() ? (string[])[] : ["a*b.txt", "end "]];
        string[] others = ["docs/notes.txt", "d.md", "docs/#todo.txt", "keep.txt", .. OperatingSystem.IsWindows() ? (string[])[] : ["aXb.txt", "end"]];
        Directory.CreateDirectory(Path.Combine(folder, "docs"));
        foreach (string name in chosen.Concat(others))
        {
            File.WriteAllText(Path.Combine(folder, name), "scratch\n");
        }
        MainWindow window = OpenOrSwitch(scope);
        window.Perform(AppActions.ShowCommit);
        Avalonia.Controls.ListBox changes = Find(window.CommitView, window.CommitView.Rows);
        foreach (string name in chosen)
        {
            Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Any(r => Unix(window.Vcs.Repository!.Relative(r.Change.Path)) == name), $"{name} listed");
            changes.SelectedItem = window.CommitView.Rows.OfType<CommitRow>().First(r => Unix(window.Vcs.Repository!.Relative(r.Change.Path)) == name);
            Ui.ChooseFromMenu(changes, "Add to .gitignore");
            Assert.Equal($"Added {name} to .gitignore", window.Status);
            Ui.Landed(() => window.Vcs.Changes.All(c => Unix(window.Vcs.Repository!.Relative(c.Path)) != name), $"{name} ignored, gone from the changes");
        }

        // Each path after the line that ignores it ("source:line:pattern", or "::" for none) and a tab.
        Dictionary<string, string> ignoredBy = [];
        foreach (string said in Git(["check-ignore", "-v", "-n", "--", .. chosen, .. others]).Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Contains('\t')))
        {
            ignoredBy[said[(said.IndexOf('\t') + 1)..]] = said[..said.IndexOf('\t')];
        }
        string[] wrong = [.. chosen.Where(n => ignoredBy.GetValueOrDefault(n) is null or "::").Select(n => $"{n} not ignored")
            .Concat(others.Where(n => ignoredBy.GetValueOrDefault(n) is not (null or "::")).Select(n => $"{n} ignored by {ignoredBy[n]}"))];
        Assert.True(wrong.Length == 0, $"After Add to .gitignore on {string.Join(", ", chosen)} alone, Git finds {string.Join("; ", wrong)}; .gitignore holds:\n{File.ReadAllText(Path.Combine(folder, ".gitignore"))}");
    }

    /// <summary>On Windows Add to .gitignore into a .gitignore another program holds waits for it: while it is held the
    /// status bar says it waits for that file, never that it added the line, and once the program lets go the line is in the
    /// file and the status bar says it was added.</summary>
    private void Add_to_gitignore_into_a_gitignore_another_program_holds_says_it_waits_and_added_once_the_file_is_let_go()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace or write a file another program holds");
        string ignore = Path.Combine(folder, ".gitignore");
        File.WriteAllText(ignore, "bin/\nobj/\n");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "scratch\n");
        MainWindow window = Open();
        window.Perform(AppActions.ShowCommit);
        Avalonia.Controls.ListBox changes = Find(window.CommitView, window.CommitView.Rows);
        Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "notes.txt"), "the unversioned file listed");
        changes.SelectedItem = window.CommitView.Rows.OfType<CommitRow>().First(r => r.Change.Name == "notes.txt");
        List<string> said = [];
        using IDisposable following = Ui.FollowStatus(window, said);
        using (new FileStream(ignore, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Ui.ChooseFromMenu(changes, false, "Add to .gitignore");
            Ui.PumpUntil(() => said.Any(s => s.StartsWith("Waiting", StringComparison.Ordinal) || s.StartsWith("Added", StringComparison.Ordinal)),
                "Add to .gitignore to say it waits for the held .gitignore");
            Assert.Equal("bin/\nobj/\n", File.ReadAllText(ignore));
        }
        Ui.PumpUntil(() => said.Any(s => s.StartsWith("Added", StringComparison.Ordinal) || s.StartsWith(".gitignore was not changed", StringComparison.Ordinal)),
            "Add to .gitignore to say it added the line once .gitignore was let go");
        Assert.Equal(["Waiting for .gitignore to be saved…", "Added notes.txt to .gitignore"],
            said.Where(s => s.StartsWith("Waiting", StringComparison.Ordinal) || s.StartsWith("Added", StringComparison.Ordinal) || s.StartsWith(".gitignore", StringComparison.Ordinal)));
        Assert.Equal("bin/\nobj/\n/notes.txt\n", File.ReadAllText(ignore));
        window.Close();
    }

    private void A_file_name_with_brackets_is_that_file_alone_to_roll_back_and_to_commit(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, "[ab].cs"), "class Ab { }\n");
        File.WriteAllText(Path.Combine(folder, "a.cs"), "class A { }\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Brackets");
        File.WriteAllText(Path.Combine(folder, "[ab].cs"), "class Ab { int x; }\n");
        File.WriteAllText(Path.Combine(folder, "a.cs"), "class A { int x; }\n");
        MainWindow window = OpenOrSwitch(scope);
        Ui.Landed(() => window.Vcs.Changes.Count == 2, "both files listed as changed");

        Task<VcsOutcome> rollback = window.Vcs.RollbackAsync([.. window.Vcs.Changes.Where(c => c.Name == "[ab].cs")]);
        Ui.Landed(() => rollback.IsCompleted, "the rollback done");
        Assert.Equal("class Ab { }\n", File.ReadAllText(Path.Combine(folder, "[ab].cs")));
        Assert.Equal("class A { int x; }\n", File.ReadAllText(Path.Combine(folder, "a.cs")));

        File.WriteAllText(Path.Combine(folder, "[ab].cs"), "class Ab { int y; }\n");
        Ui.WaitFor(() => window.Vcs.Changes.Count == 2, "both files changed again");
        Task<CommitResult> commit = window.Vcs.CommitAsync([.. window.Vcs.Changes.Where(c => c.Name == "[ab].cs")], "Only brackets", amend: false, push: false);
        CommitResult made = Ui.Landed(commit, "the commit made");
        Assert.True(made.Succeeded, made.Commit.Message);
        Assert.Equal("[ab].cs", Git("show", "--name-only", "--format=", "HEAD").Trim());
    }

    /// <summary>Windows refuses a save while another program holds the file sharing neither writes nor its deletion, and
    /// a commit is made at once: the commit waits for the save to land, saying so, and commits the saved text, never the
    /// file as it was on disk.</summary>
    private void A_commit_made_while_a_held_files_save_lands_waits_for_it_and_commits_the_saved_text()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace or write a file another program holds");
        string shop = Path.Combine(folder, "Shop.cs");
        File.WriteAllText(shop, "public " + Original);
        MainWindow window = Open();
        Ui.Landed(() => window.Vcs.Changes.Any(c => c.Name == "Shop.cs"), "Shop.cs listed as changed");
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
        window.KeyTextInput("sealed ");
        Ui.Settle();
        Task<CommitResult> commit;
        using (new FileStream(shop, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Ui.Press(window, Ui.Shortcut(AppActions.Save), settle: false);
            Ui.PumpUntil(() => !window.EditorArea.Active!.IsModified, "the window to take the held file's save", TimeSpan.FromSeconds(10));
            commit = window.Vcs.CommitAsync([.. window.Vcs.Changes.Where(c => c.Name == "Shop.cs")], "Sealed", amend: false, push: false);
            Ui.PumpUntil(() => window.Actions.Work.Latest?.Stage.Shown == "Waiting for Shop.cs to be saved…", "the commit to wait for Shop.cs's save", TimeSpan.FromSeconds(10));
        }
        CommitResult made = Ui.Landed(commit, "the commit made once Shop.cs was saved");
        Assert.True(made.Succeeded, made.Commit.Message);
        string committed = Git("show", "HEAD:Shop.cs").ReplaceLineEndings("\n");
        Assert.True(committed == "sealed public " + Original, $"The commit took Shop.cs as it was before the save: '{committed}'");
        window.Close();
    }

    private void A_file_chosen_in_the_commit_window_stays_chosen_through_a_refresh_and_rollback_names_and_rolls_back_it_alone(SharedScope scope)
    {
        foreach (string name in new[] { "A.cs", "B.cs", "C.cs" })
        {
            File.WriteAllText(Path.Combine(folder, name), $"class {name[0]} {{ }}\n");
        }
        Git("add", "-A");
        Git("commit", "-q", "-m", "Three");
        foreach (string name in new[] { "A.cs", "B.cs", "C.cs", "Shop.cs" })
        {
            File.AppendAllText(Path.Combine(folder, name), "// changed\n");
        }
        MainWindow window = OpenOrSwitch(scope);
        window.Perform(AppActions.ShowCommit);
        CommitView commit = window.CommitView;
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count() == 4, "the four changed files listed");
        Assert.Equal(4, commit.Chosen.Count);
        Avalonia.Controls.ListBox changes = Find(commit, commit.Rows);
        CommitRow a = commit.Rows.OfType<CommitRow>().First(r => r.Change.Name == "A.cs");
        changes.SelectedItem = a;

        Task again = window.Vcs.RefreshAsync();
        Ui.Landed(() => again.IsCompleted, "the status read again");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "new\n");
        Task newer = window.Vcs.RefreshAsync();
        Ui.Landed(() => newer.IsCompleted, "the status read with the new file");
        Assert.Contains(commit.Rows.OfType<CommitRow>(), r => r.Change.Name == "Notes.txt");
        Assert.Same(a, commit.Rows.OfType<CommitRow>().First(r => r.Change.Name == "A.cs"));
        Assert.Equal(["A.cs"], changes.SelectedItems!.OfType<CommitRow>().Select(r => r.Change.Name));

        File.Delete(Path.Combine(folder, "A.cs"));
        Task deleted = window.Vcs.RefreshAsync();
        Ui.Landed(() => deleted.IsCompleted, "the status read with A.cs deleted");
        Assert.Equal([("A.cs", ChangeKind.Deleted)], changes.SelectedItems!.OfType<CommitRow>().Select(r => (r.Change.Name, r.Change.Kind)));

        RollbackChosen(window);
        Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), "the Rollback Changes dialog");
        ConfirmDialog dialog = window.OwnedWindows.OfType<ConfirmDialog>().Single();
        string[] shown = [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog).OfType<Avalonia.Controls.TextBlock>().Select(t => t.Text ?? string.Empty)];
        Assert.Contains("A.cs", shown);
        Assert.DoesNotContain(shown, t => t is "B.cs" or "C.cs" or "Shop.cs" or "Notes.txt");
        Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog).OfType<Avalonia.Controls.Button>().First(b => (string?)b.Content == "Rollback"), settle: false);
        Ui.Landed(() => window.Vcs.Changes.All(c => c.Name != "A.cs"), "A.cs rolled back");
        Assert.Equal("class A { }\n", File.ReadAllText(Path.Combine(folder, "A.cs")));
        Assert.Equal(["B.cs", "C.cs", "Notes.txt", "Shop.cs"], window.Vcs.Changes.Select(c => c.Name).Order(StringComparer.Ordinal));
    }

    /// <summary>A commit's message file another program opens as git reads it (a scanner, an indexer; here a handle sharing
    /// neither writes nor its deletion, which Windows then refuses) fails nothing: the commit is made and said, and the file
    /// goes once the program lets go of it.</summary>
    private void A_commit_whose_message_file_another_program_holds_is_made_and_the_file_goes_once_let_go(SharedScope scope)
    {
        string tree = PathNames.Canonical(folder);
        Lock gate = new();
        string? message = null;
        FileStream? holding = null;
        Exception? unheld = null;
        void Heard(object? sender, ChildStart start)
        {
            if (start.Start is not { } given || start.Folder.Length == 0 || PathNames.Canonical(start.Folder) != tree || !given.ArgumentList.Contains("commit")
                || given.ArgumentList.IndexOf("-F") is not (>= 0 and int at) || at + 1 >= given.ArgumentList.Count)
            {
                return;
            }
            lock (gate)
            {
                message = given.ArgumentList[at + 1];
                try
                {
                    holding = new FileStream(message, FileMode.Open, FileAccess.Read, FileShare.Read);
                }
                catch (IOException failed)
                {
                    unheld = failed;
                }
            }
        }
        File.AppendAllText(Path.Combine(tree, "Shop.cs"), "// held\n");
        MainWindow window = OpenOrSwitchFolder(scope, tree, openShop: false);
        CommitView commit = window.CommitView;
        window.Perform(AppActions.ShowCommit);
        Ui.WaitFor(() => commit.Chosen.Any(c => c.Name == "Shop.cs"), () => $"Shop.cs listed to commit, where the Commit window lists {string.Join(", ", commit.Chosen.Select(c => c.Name))}");
        commit.Message = "Held a moment";
        ChildProcesses.Started += Heard;
        try
        {
            Ui.ClickButton(commit, "Commit");
            Ui.WaitFor(() => window.Vcs.Changes.Count == 0 && !window.Vcs.IsBusy, () => $"the commit, where the status bar says '{window.Status}'");
        }
        finally
        {
            ChildProcesses.Started -= Heard;
        }
        lock (gate)
        {
            Assert.True(message is not null && unheld is null, $"The commit's message file was not held as git read it: {unheld?.Message ?? "git was given none"}");
        }
        Assert.Equal("1 file committed: Held a moment", window.Status);
        Assert.Equal("Held a moment", Git("log", "-1", "--format=%s").Trim());
        if (OperatingSystem.IsWindows())
        {
            Assert.True(File.Exists(message), "The message file a program held was deleted under it, where Windows refuses that");
        }
        lock (gate)
        {
            holding!.Dispose();
        }
        Ui.WaitFor(() => !File.Exists(message), () => $"the commit's message file {message} to be deleted once let go");
    }

    private void A_commit_whose_hook_leaves_a_job_holding_gits_output_is_done_within_seconds()
    {
        // A post-commit hook that leaves a job running, as `daemon &` does, holding git's error output while it lives.
        string job = Path.Combine(folder, ".git", "job");
        string hook = Path.Combine(folder, ".git", "hooks", "post-commit");
        Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        File.WriteAllText(hook, "#!/bin/sh\necho 'watching the build'\n(cd / && exec sleep 300) &\necho $! > .git/job\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        MainWindow window = Open();
        File.AppendAllText(Path.Combine(folder, "Shop.cs"), "// more\n");
        window.Perform(AppActions.ShowCommit);
        CommitView commit = window.CommitView;
        _ = window.Vcs.RefreshAsync();
        Ui.Landed(() => commit.Chosen.Any(c => c.Name == "Shop.cs"), "Shop.cs listed");
        commit.Message = "More";
        Task<bool> committed = commit.CommitAsync(push: false);
        Assert.True(Ui.Await(committed, "the commit to be done once git had exited, its hook's job still holding git's errors", TimeSpan.FromSeconds(20)), window.Status);
        Assert.Equal("More", Git("log", "-1", "--format=%s").Trim());
        Ui.Landed(() => !window.Vcs.IsBusy && window.Vcs.Changes.Count == 0, $"the commit's end, with nothing left to commit ({window.Status})");
        // Ended with git's process group; Windows' git hooks run under MSYS, whose ids are its own.
        int left = Processes.ReadId(job);
        if (!OperatingSystem.IsWindows())
        {
            Assert.True(left > 0, "The hook never ran: it wrote no job's id");
            Assert.True(Processes.Gone(left), $"The job the hook left ({Processes.Describe(left)}) outlived the commit that ran it");
        }
        window.Close();
    }

    /// <summary>The Git keys of the keymap in force: VCS Operations lists the Git menu's actions with their keys and runs the
    /// one chosen (Commit…, showing the Commit window); Commit and Push there commits the change and pushes it to the remote;
    /// New Branch's box makes a branch from the head and checks it out.</summary>
    private void Vcs_operations_commit_and_push_and_new_branch_run_from_their_keys()
    {
        string remote = TestFolders.Create("git-remote-");
        TestGit.Run(remote, "init", "-q", "--bare", "-b", "main");
        Git("remote", "add", "origin", remote);
        Git("push", "-q", "-u", "origin", "main");
        MainWindow window = Open();
        try
        {
            window.EditorArea.CodeEditor.Focus();
            Ui.Press(window, Ui.Shortcut(AppActions.VcsOperations));
            Passenger.App.Vcs.ChoicePopup operations = Assert.IsType<Passenger.App.Vcs.ChoicePopup>(window.Popup);
            Assert.True(operations.Rows.FirstOrDefault()?.Label.English == "Commit…" && operations.Rows.Any(r => r.Label.English == "Commit and Push…" && r.Detail.English.Length > 0),
                $"VCS Operations listed [{string.Join("; ", operations.Rows.Select(r => $"{r.Label} {r.Detail}"))}], not the Git menu's actions with their keys");
            Ui.Press(window, "ENTER");
            Ui.Settle();
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Commit), "Commit… chosen in VCS Operations left the Commit window hidden");

            File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 3", StringComparison.Ordinal));
            Assert.True(window.Perform(AppActions.CommitRefresh), window.Status);
            Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "Shop.cs"), "Shop.cs changed in the Commit window");
            window.CommitView.Message = "Three at a time";
            window.CommitView.FocusMessage();
            Ui.Settle();
            Ui.Press(window, Ui.Shortcut(AppActions.CommitAndPush));
            Ui.Landed(() => TestGit.Run(remote, "log", "-1", "--format=%s", "main").Trim() == "Three at a time", "the commit pushed to the remote");

            Ui.Press(window, Ui.Shortcut(AppActions.NewBranch));
            NamePopup branch = Assert.IsType<NamePopup>(window.Popup);
            branch.Text = "feature/keys";
            Task submitted = branch.SubmitAsync();
            Ui.Landed(() => submitted.IsCompleted && window.Vcs.Branch == "feature/keys", "the new branch checked out");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(remote);
        }
    }

    /// <summary>Lets the window's background work land and finds Git listing nothing changed; failing, it says what is
    /// still listed, whether Git is still busy, what the status bar says (git's own words when a rollback failed) and what
    /// git finds on disk.</summary>
    private void AssertNothingChanged(MainWindow window)
    {
        Ui.Settle();
        string listed = string.Join(", ", window.Vcs.Changes.Select(c => $"{c.Name} ({c.Kind})"));
        Assert.True(window.Vcs.Changes.Count == 0, $"Once its work had landed Git still listed {listed} and was {(window.Vcs.IsBusy ? "still busy" : "idle")}, "
            + $"the status bar said \"{window.Status}\" and git status says \"{Git("status", "--porcelain").Trim()}\"");
    }

    /// <summary>Presses the Commit window's Rollback, as the person would, the Commit window shown first.</summary>
    private static void RollbackChosen(MainWindow window)
    {
        window.ShowToolWindow(ToolWindowIds.Commit);
        Ui.Settle();
        Avalonia.Controls.Button rollback = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.CommitView)
            .OfType<Avalonia.Controls.Button>()
            .First(b => Avalonia.Controls.ToolTip.GetTip(b) as string == "Rollback");
        Ui.Click(rollback, settle: false);
    }

    /// <summary>The Commit window keeps the messages committed from it in the folder's state, newest first and each once:
    /// with none, its history is refused saying why; the history's keys in the message box and its button list them, each
    /// by its first line, a longer one saying how many lines more; the one chosen goes in the box in place of what was typed,
    /// is changed and committed again, coming first; and the folder opened again offers them still.</summary>
    private void The_commit_windows_message_history_offers_each_message_committed_newest_first_to_change_and_commit_again()
    {
        string state = TestFolders.Create("messages-state-");
        try
        {
            MainWindow window = OpenWithState(state);
            CommitView commit = window.CommitView;
            Assert.Equal(Refusals.NoCommitMessages.Shown, window.Actions.WhyNot(AppActions.CommitMessageHistory, window.Actions.Context())?.Shown);
            foreach (string message in (string[])["Add the till", "Fix #12: round totals\n\nThe till rounded down.", "Add the till"])
            {
                Committed(window, message);
            }

            commit.Message = "typed meanwhile";
            commit.FocusMessage();
            Ui.Settle();
            string keys = window.Actions.Keymap.ShortcutsFor(AppActions.KeysIn(AppActions.CommitMessageHistory))[0].First.Notation();
            Ui.Press(window, keys);
            ChoicePopup popup = Assert.IsType<ChoicePopup>(window.Popup);
            Assert.True(popup.Rows.Select(r => $"{r.Label}|{r.Detail}").SequenceEqual(["Add the till|", "Fix #12: round totals|+2 lines"]),
                $"{keys} in the commit message listed [{string.Join("; ", popup.Rows.Select(r => $"{r.Label} {r.Detail}"))}], not each message committed once, newest first");
            Ui.Press(window, "DOWN");
            Ui.Press(window, "ENTER");
            Assert.Equal("Fix #12: round totals\n\nThe till rounded down.", commit.Message);
            commit.Message = commit.Message.Replace("#12", "#13", StringComparison.Ordinal);
            Committed(window, null);
            window.Close();

            MainWindow again = OpenWithState(state);
            Ui.Click(again.CommitView.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.CommitMessageHistory));
            ChoicePopup kept = Assert.IsType<ChoicePopup>(again.Popup);
            Assert.True(kept.Rows.Select(r => r.Label.English).SequenceEqual(["Fix #13: round totals", "Add the till", "Fix #12: round totals"]),
                $"The folder opened again offers [{string.Join("; ", kept.Rows.Select(r => r.Label))}], not the messages it kept, newest first");
            Ui.Press(again, "ESCAPE");
            again.Close();
        }
        finally
        {
            TestFolders.Delete(state);
        }

        // A change to Shop.cs, the Commit window's changes read again, committed from it with a message, else the one in its box.
        void Committed(MainWindow window, string? message)
        {
            File.AppendAllText(Path.Combine(folder, "Shop.cs"), $"// {Guid.NewGuid():N}\n");
            CommitView commit = window.CommitView;
            Assert.True(window.Perform(AppActions.CommitRefresh), window.Status);
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "Shop.cs"), "Shop.cs changed in the Commit window");
            commit.Message = message ?? commit.Message;
            string subject = commit.Message.Split('\n')[0];
            Ui.ClickButton(commit, "Commit");
            Ui.Landed(() => Git("log", "-1", "--format=%s").Trim() == subject, $"the commit '{subject}'");
        }
    }
}
