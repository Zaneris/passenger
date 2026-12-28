using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App.Editors;
using Passenger.App.History;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>Git over a real working tree: an edit grows a change bar (blank lines at the end too, and a large rewrite's
/// off the window's thread), which a rename keeps and a commit clears; Rollback Lines and Rollback put changes back; a
/// branch made from the toolbar is checked out, and going back reloads the open file; Commit, Stash and Unstash run one
/// at a time, a drop asked first and the log leaving the stash out; a status never lists a save's temporary file, and the
/// last commit's texts are read again only when HEAD moves.</summary>
[AboutMacOS]
public sealed partial class VcsTests : IDisposable
{
    private const string Original = "class Shop\n{\n    int count;\n\n    void Add() { count++; }\n}\n";

    private static readonly Lock TemplateGate = new();
    private static string? templateFolder;

    private readonly string folder = TestFolders.Create("git-");
    private readonly string trash = TestFolders.Create("trash-");

    public VcsTests()
    {
        TestFolders.Prepare(() => CopyDirectory(TemplateFolder(), folder), folder);
        Trash.Folder = trash;
    }

    public void Dispose()
    {
        Trash.Folder = null;
        TestFolders.Delete(folder);
        TestFolders.Delete(trash);
    }

    /// <summary>Holds one window shared across compatible steps, closing it before deleting any step's folder.</summary>
    private sealed class SharedScope(MainWindow? initial = null) : IDisposable
    {
        private readonly List<VcsTests> created = [];

        public MainWindow? Window { get; set; } = initial;

        public void Step(string name, Action<VcsTests> run) =>
            Flow.Step(name, () =>
            {
                VcsTests instance = new();
                created.Add(instance);
                run(instance);
            });

        public void Dispose()
        {
            Window?.Close();
            Window = null;
            foreach (VcsTests instance in created)
            {
                instance.Dispose();
            }
        }
    }

    private MainWindow OpenOrSwitch(SharedScope scope, bool openShop = true) =>
        OpenOrSwitchFolder(scope, folder, openShop);

    private MainWindow OpenOrSwitchFolder(SharedScope scope, string path, bool openShop)
    {
        Trash.Folder = trash;
        MainWindow? shared = scope.Window;
        if (shared is null)
        {
            shared = Ui.OpenFolder(path, languageServer: false);
            scope.Window = shared;
        }
        else
        {
            foreach (Window owned in shared.OwnedWindows.ToList())
            {
                owned.Close();
            }
            if (shared.IsPopupOpen)
            {
                Ui.Press(shared, "ESCAPE");
            }
            shared.Autosaves = true;
            Ui.ResetPrompts(shared);
            shared.ApplySettings(new Passenger.App.Settings.AppSettings());
            shared.EditorArea.SaveAll();
            shared.EditorArea.CloseAll();
            shared.CommitView.Amend = false;
            shared.CommitView.Message = string.Empty;
            shared.CommitView.MovesFirst = true;
            shared.CommitView.MovesMessage = string.Empty;
            if (shared.CommitView.ShowsStashes)
            {
                shared.CommitView.ShowStashes(false);
            }
            shared.GitLog.FilterText = string.Empty;
            shared.DockHost.Hide(ToolWindowIds.Commit);
            shared.DockHost.Hide(ToolWindowIds.Git);
            shared.DockHost.Show(ToolWindowIds.Explorer);
            Ui.SwitchFolder(shared, path, "the next repository folder to open");
        }
        if (openShop)
        {
            shared.OpenFile(Path.Combine(path, "Shop.cs"));
            Ui.Settle();
        }
        return shared;
    }

    /// <summary>The gate's change bars and commits as one flow: an edit's bar cleared by a commit from the Commit
    /// window, a renamed file's bars against where the last commit has it, a bar's click and the diff's arrow putting a
    /// change back, Commit and Stash one at a time, and a submodule offered only where its commit moved, each step the
    /// gate test it names in an instance of its own.</summary>
    [Gate]
    [AvaloniaFact]
    public void Changes_show_as_bars_that_a_commit_clears_a_rename_keeps_and_a_bar_or_the_diff_puts_back()
    {
        using (SharedScope scope = new(Open()))
        {
            Flow.Step("a click on a change bar shows what the lines were and rolls them back", () => A_click_on_a_change_bar_shows_what_the_lines_were_and_rolls_them_back(scope.Window!));
            scope.Window!.EditorArea.CodeEditor.Focus();
            Flow.Step("show diff puts the last commit beside the open file and its arrow puts a change back", () => Show_diff_puts_the_last_commit_beside_the_open_file_and_its_arrow_puts_a_change_back(scope.Window!));
            scope.Step("an edit shows a change bar and committing it from the commit window clears it", t => t.An_edit_shows_a_change_bar_and_committing_it_from_the_commit_window_clears_it(scope));
            scope.Step("a renamed file keeps its change bars against what the last commit has where it was", t => t.A_renamed_file_keeps_its_change_bars_against_what_the_last_commit_has_where_it_was(scope));
        }
        Flow.StepApart<VcsTests>("commit and stash are off while one runs so a second press makes no second", t => t.Commit_and_stash_are_off_while_one_runs_so_a_second_press_makes_no_second());
        Flow.StepApart<VcsTests>("a submodule whose own files alone changed is not offered for commit and one whose commit moved is", t => t.A_submodule_whose_own_files_alone_changed_is_not_offered_for_commit_and_one_whose_commit_moved_is());
    }

    /// <summary>The gate's branch, update and stash as one flow: a branch made from the toolbar checked out and going
    /// back reloading the open file, Update Project bringing the upstream's commit into the open file, stashing every
    /// change and new file and unstashing them back, and open files saved before a checkout or rollback and taking what
    /// git puts there, each step the gate test it names in an instance of its own.</summary>
    [Gate]
    [AvaloniaFact]
    public void Branches_updates_and_stashes_bring_their_files_in_with_the_open_files_saved_first_and_reloaded()
    {
        using (SharedScope scope = new())
        {
            scope.Step("a new branch from the toolbar is checked out and going back reloads the open file", t => t.A_new_branch_from_the_toolbar_is_checked_out_and_going_back_reloads_the_open_file(scope));
            scope.Step("stashing puts every change away unsaved and new files too and unstashing brings them back", t => t.Stashing_puts_every_change_away_unsaved_and_new_files_too_and_unstashing_brings_them_back(scope));
            scope.Step("open files are saved before a checkout or a rollback and take what git puts there with no question", t => t.Open_files_are_saved_before_a_checkout_or_a_rollback_and_take_what_git_puts_there_with_no_question(scope));
        }
        Flow.StepApart<VcsTests>("update project brings in the upstreams commit and the open file shows it", t => t.Update_project_brings_in_the_upstreams_commit_and_the_open_file_shows_it());
    }

    /// <summary>The gate's log and annotations as one flow: a merge laid out in two lanes with what a commit did to a
    /// file, and each line's commit named in annotations, a typed line marked and a click choosing the commit, each
    /// step the gate test it names in an instance of its own.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_log_and_annotations_show_each_commit_and_what_it_did()
    {
        using SharedScope scope = new();
        scope.Step("the log lays out a merge in two lanes and shows what a commit did to a file", t => t.The_log_lays_out_a_merge_in_two_lanes_and_shows_what_a_commit_did_to_a_file(scope));
        scope.Step("annotations name each lines commit mark a typed line and a click chooses the commit", t => t.Annotations_name_each_lines_commit_mark_a_typed_line_and_a_click_chooses_the_commit(scope));
    }

    /// <summary>Rollback Lines and Rollback as one flow, each step one test's check in an instance of its own: the
    /// change at the caret put back, a file another program reads or adds kept safe, an unversioned file trashed and
    /// brought back by Undo, blank lines at the end, a name with brackets, a file chosen through a refresh, and a
    /// save's temporary file never listed.</summary>
    [AvaloniaFact]
    public void Rollback_puts_changes_back_as_the_last_commit_has_them_losing_nothing_another_program_holds_or_added()
    {
        using SharedScope scope = new();
        scope.Step("rollback lines puts the change under the caret back as the last commit has it", t => t.Rollback_lines_puts_the_change_under_the_caret_back_as_the_last_commit_has_it(scope));
        scope.Step("rollback puts back a file another program was reading and deletes a new one it held once they are let go", t => t.Rollback_puts_back_a_file_another_program_was_reading_and_deletes_a_new_one_it_held_once_they_are_let_go(scope));
        scope.Step("one undo takes a rollback back whole and the question says so", t => t.One_undo_takes_a_rollback_back_whole_and_the_question_says_so(scope));
        scope.Step("rollback keeps a new file another program added to git on disk and says so first", t => t.Rollback_keeps_a_new_file_another_program_added_to_git_on_disk_and_says_so_first(scope));
        scope.Step("blank lines added at the end of a file show an added bar and a difference and roll back", t => t.Blank_lines_added_at_the_end_of_a_file_show_an_added_bar_and_a_difference_and_roll_back(scope));
        scope.Step("a file name with brackets is that file alone to roll back and to commit", t => t.A_file_name_with_brackets_is_that_file_alone_to_roll_back_and_to_commit(scope));
        scope.Step("a file chosen in the commit window stays chosen through a refresh and rollback names and rolls back it alone", t => t.A_file_chosen_in_the_commit_window_stays_chosen_through_a_refresh_and_rollback_names_and_rolls_back_it_alone(scope));
        scope.Step("go to ignoring line says of a tracked file a line matches that it is not ignored", t => t.Go_to_Ignoring_Line_says_of_a_tracked_file_a_line_matches_that_it_is_not_ignored(scope));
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
        using (SharedScope scope = new())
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
        Flow.StepApart<VcsTests>("a commit whose hook leaves a job holding gits output is done within seconds", t => t.A_commit_whose_hook_leaves_a_job_holding_gits_output_is_done_within_seconds());
        Flow.StepApart<VcsTests>("the commit windows message history offers each message committed newest first to change and commit again", t => t.The_commit_windows_message_history_offers_each_message_committed_newest_first_to_change_and_commit_again());
        Flow.StepApart<VcsTests>("vcs operations commit and push and new branch run from their keys", t => t.Vcs_operations_commit_and_push_and_new_branch_run_from_their_keys());
    }

    /// <summary>The log and annotations as one flow, each step in an instance of its own: annotations in a SHA-256
    /// repository, the Commit and Log menus ignoring a file, cherry-picking only what the branch lacks, reverting a commit
    /// and branching from one, a commit's file jumping to its source, a commit made elsewhere reaching the log, and
    /// interactive rebases as previewed and through conflicts and edits.</summary>
    [AvaloniaFact]
    public void The_log_follows_commits_made_anywhere_and_its_menus_act_on_the_commit_or_file_chosen()
    {
        Flow.Step("annotations name each lines commit in a sha256 repository", Annotations_name_each_lines_commit_in_a_sha256_repository);
        using SharedScope scope = new();
        scope.Step("the commit and log menus ignore a file cherry pick only what the branch lacks revert a commit and branch from one", t => t.The_commit_and_log_menus_ignore_a_file_cherry_pick_only_what_the_branch_lacks_revert_a_commit_and_branch_from_one(scope));
        scope.Step("a commits file in the log jumps to its source and copies its path from its menu", t => t.A_commits_file_in_the_log_jumps_to_its_source_and_copies_its_path_from_its_menu(scope));
        scope.Step("a commit made elsewhere reaches the log of the working trees top and of a folder in it", t => t.A_commit_made_elsewhere_reaches_the_log_of_the_working_trees_top_and_of_a_folder_in_it(scope));
        scope.Step("an interactive rebase from the log moves squashes rewords and drops commits making the history its preview showed", t => t.An_interactive_rebase_from_the_log_moves_squashes_rewords_and_drops_commits_making_the_history_its_preview_showed(scope));
        scope.Step("an interactive rebase stops for conflicts and at an edit and goes on by skip commit and continue rebase", t => t.An_interactive_rebase_stops_for_conflicts_and_at_an_edit_and_goes_on_by_skip_commit_and_continue_rebase(scope));
    }

    /// <summary>Tags, submodules and worktrees opened from a branch or folder: a tag made, signed, pushed, moved and
    /// deleted, a submodule's move and update, a worktree's life from a branch's menu, and one opened from Open Worktree
    /// or the branches panel as a folder.</summary>
    [AvaloniaFact]
    public void Tags_submodules_and_worktrees_opened_from_a_branch_act_on_the_tree_chosen()
    {
        Flow.Step("a tag made from the log annotated and signed is pushed moved and deleted here and on the remote as its preview said", A_tag_made_from_the_log_annotated_and_signed_is_pushed_moved_and_deleted_here_and_on_the_remote_as_its_preview_said);
        Flow.StepApart<VcsTests>("a submodules move is told in the commit window and the log its folder marked and update submodules checks out the recorded commit", t => t.A_submodules_move_is_told_in_the_commit_window_and_the_log_its_folder_marked_and_Update_Submodules_checks_out_the_recorded_commit());
        Flow.StepApart<VcsTests>("a worktree made from a branchs menu opens in its own window is committed from and removed once asked", t => t.A_worktree_made_from_a_branchs_menu_opens_in_its_own_window_is_committed_from_and_removed_once_asked());
        Flow.StepApart<VcsTests>("a worktree chosen in Open Worktree or the branches panel opens showing what this window shows of the repository (false)", t => t.A_worktree_chosen_in_Open_Worktree_or_the_branches_panel_opens_showing_what_this_window_shows_of_the_repository(false));
    }

    /// <summary>Open Worktree on solutions and across windows: opening a worktree with the window's solution, removing a
    /// chosen worktree once asked, and listing worktrees last used first while marking and leaving one another window has
    /// open.</summary>
    [AvaloniaFact]
    public void Open_Worktree_opens_solutions_lists_last_used_first_and_deletes_only_closed_worktrees()
    {
        Flow.Step("a worktree chosen in Open Worktree or the branches panel opens showing what this window shows of the repository (true)", () => A_worktree_chosen_in_Open_Worktree_or_the_branches_panel_opens_showing_what_this_window_shows_of_the_repository(true));
        Flow.StepApart<VcsTests>("delete in Open Worktree removes the worktree chosen once asked and keeps the rest listed", t => t.Delete_in_Open_Worktree_removes_the_worktree_chosen_once_asked_and_keeps_the_rest_listed());
        Flow.StepApart<VcsTests>("a worktree being removed says so on its rows until it has gone or why it stayed while the others open", t => t.A_worktree_being_removed_says_so_on_its_rows_until_it_has_gone_or_why_it_stayed_while_the_others_open());
        Flow.StepApart<VcsTests>("Open Worktree lists the worktrees last used first and marks one another window has open which Delete leaves", t => t.Open_Worktree_lists_the_worktrees_last_used_first_and_marks_one_another_window_has_open_which_Delete_leaves());
    }

    /// <summary>Stash and Unstash as one flow, each step the check one test made in an instance of its own: nothing to
    /// stash refused saying so, Backspace in Unstash keeping every stash and Delete asking before dropping the one
    /// chosen, Enter and a double click showing a stash's files beside the working tree's and popping nothing, Unstash
    /// taking the stash chosen though another program stashed or dropped since, and a stash leaving the log as it
    /// was.</summary>
    [AvaloniaFact]
    public void Stash_and_Unstash_keep_every_stash_take_the_one_chosen_and_leave_the_log_as_it_was()
    {
        using SharedScope scope = new();
        scope.Step("stash changes with nothing to stash is refused saying so", t => t.Stash_changes_with_nothing_to_stash_is_refused_saying_so(scope));
        scope.Step("backspace in unstash changes keeps every stash and delete asks before dropping the chosen one once", t => t.Backspace_in_unstash_changes_keeps_every_stash_and_delete_asks_before_dropping_the_chosen_one_once(scope));
        scope.Step("enter or a double click on a stash shows its files beside the working tree and pops nothing", t => t.Enter_or_a_double_click_on_a_stash_shows_its_files_beside_the_working_tree_and_pops_nothing(scope));
        scope.Step("unstash changes takes the stash chosen though another program stashed or dropped since the list was read", t => t.Unstash_changes_takes_the_stash_chosen_though_another_program_stashed_or_dropped_since_the_list_was_read(scope));
        scope.Step("stashing a change and a new file leaves the git log as it was", t => t.Stashing_a_change_and_a_new_file_leaves_the_git_log_as_it_was(scope));
        scope.Step("the commit windows stashes list each stashs files and diffs then apply pop and drop it as said and undo brings a dropped one back", t => t.The_commit_windows_stashes_list_each_stashs_files_and_diffs_then_apply_pop_and_drop_it_as_said_and_undo_brings_a_dropped_one_back(scope));
    }

    /// <summary>Update Project and Push as one flow, each step the check one test made in an instance of its own: Stop
    /// ending an update whose remote stalls with a commit running after it, a diverged branch merged where git is not
    /// told how and rebased where pull.rebase says, an uncommitted edit kept through both, a push asking the person for
    /// a login, a new branch pushed to the only remote or asking which of several, a rewritten branch force pushed under a
    /// lease, and a checkout refused as git busy while an update pulls.</summary>
    [AvaloniaFact]
    public void Update_push_and_pull_bring_the_upstream_in_as_git_is_told_ask_for_a_login_and_stop_when_asked()
    {
        using SharedScope scope = new();
        Flow.Step("stop ends an update whose remote stalls and a commit runs after it", () => Stop_ends_an_update_whose_remote_stalls_and_a_commit_runs_after_it(scope));
        scope.Step("update project merges a diverged branch where git is not told how keeping an uncommitted edit", t => t.Update_project_merges_a_diverged_branch_where_git_is_not_told_how_keeping_an_uncommitted_edit(scope));
        scope.Step("update project with pull rebase rebases onto the upstream keeping an unrelated uncommitted edit", t => t.Update_project_with_pull_rebase_rebases_onto_the_upstream_keeping_an_unrelated_uncommitted_edit(scope));
        scope.Step("push to a remote that asks for a login asks the person and goes once they sign in", t => t.Push_to_a_remote_that_asks_for_a_login_asks_the_person_and_goes_once_they_sign_in(scope));
        scope.Step("push of a new branch goes to the only remote whatever its name and asks which of several", t => t.Push_of_a_new_branch_goes_to_the_only_remote_whatever_its_name_and_asks_which_of_several(scope));
        scope.Step("force push replaces a rewritten branch on the remote once agreed but never what someone pushed since", t => t.Force_push_replaces_a_rewritten_branch_on_the_remote_once_agreed_but_never_what_someone_pushed_since(scope));
        scope.Step("a checkout asked for while update project pulls is refused as git busy and the update lands", t => t.A_checkout_asked_for_while_update_project_pulls_is_refused_as_git_busy_and_the_update_lands(scope));
        scope.Step("remotes are added pushed to renamed repointed and removed as their dialogs said a token in a url masked", t => t.Remotes_are_added_pushed_to_renamed_repointed_and_removed_as_their_dialogs_said_a_token_in_a_url_masked(scope));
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
        using SharedScope scope = new();
        scope.Step("add to gitignore keeps the files byte order mark its windows line breaks and an unsaved edit to it", t => t.Add_to_gitignore_keeps_the_files_byte_order_mark_its_windows_line_breaks_and_an_unsaved_edit_to_it(scope));
        scope.Step("add to gitignore making the file as its editorconfig asks and Undo then Redo put it back in the same bytes", t => t.Add_to_gitignore_making_the_file_as_its_editorconfig_asks_and_Undo_then_Redo_put_it_back_in_the_same_bytes(scope));
        scope.Step("add to gitignore has git ignore the chosen file and no other whatever its name holds", t => t.Add_to_gitignore_has_git_ignore_the_chosen_file_and_no_other_whatever_its_name_holds(scope));
        scope.Step("the explorer adds to gitignore and goes to the ignoring line and a gitignore says what each line ignores as git answers", t => t.The_explorer_adds_to_gitignore_and_goes_to_the_ignoring_line_and_a_gitignore_says_what_each_line_ignores_as_git_answers(scope));
    }

    /// <summary>A diff's window as one flow, each step the check one test made in an instance of its own: the IDE's keys
    /// on the side that has them, Escape closing it, F4 opening the file at the caret's line from either side, the next
    /// and previous difference by the keymap, a closed diff let go by the open file it showed, an edit after the file's tab
    /// closed saved, the sides at the editor's font size, spacing and wheel zoom, both wrapped by Soft-Wrap, and a diff of
    /// a file no tab shows taking Go to Declaration and typing, saved as the file's own edit.</summary>
    [AvaloniaFact]
    public void A_diff_window_takes_the_IDEs_keys_opens_its_file_walks_its_changes_and_loses_no_edit()
    {
        using (SharedScope scope = new(Open()))
        {
            Flow.Step("a closed diff is let go by the open file it showed", () => A_closed_diff_is_let_go_by_the_open_file_it_showed(scope.Window!));
            scope.Window!.EditorArea.CodeEditor.Focus();
            scope.Window!.EditorArea.CodeEditor.ApplyEdits([new TextEdit(0, scope.Window!.EditorArea.Active!.Text.Snapshot.Length, Original)]);
            Ui.Settle();
            Flow.Step("a diffs next and previous difference are F7 and F8 off the Mac and F7 alone on it", () => A_diffs_next_and_previous_difference_are_F7_and_F8_off_the_Mac_and_F7_alone_on_it(scope.Window!));
            scope.Step("the IDEs keys work in a diffs window on the side with them and Escape still closes it", t => t.The_IDEs_keys_work_in_a_diffs_window_on_the_side_with_them_and_Escape_still_closes_it(scope));
            scope.Step("f4 in a diff opens its file at the carets line from either side", t => t.F4_in_a_diff_opens_its_file_at_the_carets_line_from_either_side(scope));
            scope.Step("an edit in a diffs window after the files tab closed is saved with the others and as the window closes", t => t.An_edit_in_a_diffs_window_after_the_files_tab_closed_is_saved_with_the_others_and_as_the_window_closes(scope));
            scope.Step("a diffs sides take the editors font size and spacing follow a change and zoom with the wheel", t => t.A_diffs_sides_take_the_editors_font_size_and_spacing_follow_a_change_and_zoom_with_the_wheel(scope));
            scope.Step("a diffs side of a file no tab shows takes typing saved as the files own edit", t => t.A_diffs_side_of_a_file_no_tab_shows_takes_typing_saved_as_the_files_own_edit(scope));
            scope.Step("a diffs Soft Wrap wraps both sides with each change still facing itself by its menu and the keys and stays as the tab takes another file", t => t.A_diffs_Soft_Wrap_wraps_both_sides_with_each_change_still_facing_itself_by_its_menu_and_the_keys_and_stays_as_the_tab_takes_another_file(scope));
        }
        Flow.StepApart<VcsTests>("go to declaration on a diffs side of a file no tab shows goes to the declaration", t => t.Go_to_Declaration_on_a_diffs_side_of_a_file_no_tab_shows_goes_to_the_declaration());
    }

    /// <summary>Changes made outside the IDE as one flow, each step the check one test made in an instance of its own:
    /// a commit and a branch switch from outside a linked worktree and a folder opened below the repository's top
    /// followed by the bars, colours, commit list and branch, a save leaving the Explorer's chosen rows, the log and Go
    /// to File as they were, coming back to the window reading no last commit's text again while HEAD moved elsewhere
    /// moves every file's bars in one read, and a program writing without pause having the status read now and then.</summary>
    [AvaloniaFact]
    public void Commits_and_branch_switches_made_outside_are_followed_by_the_bars_colours_log_and_branch()
    {
        Flow.Step("a commit and a branch switch from outside a linked worktree are followed by the bars colours commit list and branch", A_commit_and_a_branch_switch_from_outside_a_linked_worktree_are_followed_by_the_bars_colours_commit_list_and_branch);
        Flow.StepApart<VcsTests>("a commit and a branch switch from outside a folder opened below the repositorys top are followed by the bars colours commit list and branch", t => t.A_commit_and_a_branch_switch_from_outside_a_folder_opened_below_the_repositorys_top_are_followed_by_the_bars_colours_commit_list_and_branch());
        using (SharedScope scope = new())
        {
            scope.Step("a save leaves the explorers chosen rows the git log and go to file as they were", t => t.A_save_leaves_the_explorers_chosen_rows_the_git_log_and_go_to_file_as_they_were(scope));
            scope.Step("coming back to the window reads no last commit text again and head moved elsewhere moves every files bars in one read", t => t.Coming_back_to_the_window_reads_no_last_commit_text_again_and_head_moved_elsewhere_moves_every_files_bars_in_one_read(scope));
            scope.Step("a program writing in the folder without pause has the status read a second apart and its writes git ignores none", t => t.A_program_writing_in_the_folder_without_pause_has_the_status_read_a_second_apart_and_its_writes_git_ignores_none(scope));
        }
        Flow.StepApart<VcsTests>("what the window did or read itself shows at once and costs nothing as the system tells of it late", t => t.What_the_window_did_or_read_itself_shows_at_once_and_costs_nothing_as_the_system_tells_of_it_late());
        Flow.StepApart<VcsTests>("a folder holding a second repository lists and commits each from the commit windows tab of it", t => t.A_folder_holding_a_second_repository_lists_and_commits_each_from_the_commit_windows_tab_of_it());
    }

    /// <summary>A reftable repository's changes from outside as one flow, every step needing a git that makes one (2.45
    /// and later): a commit and a branch switch followed by the bars, colours, commit list and branch, from the working
    /// tree's top and from a folder below it, each in an instance of its own.</summary>
    [AvaloniaFact]
    public void Commits_and_branch_switches_made_outside_a_reftable_repository_are_followed()
    {
        Flow.Step("a commit and a branch switch from outside a reftable repository are followed by the bars colours commit list and branch (false)", () => A_commit_and_a_branch_switch_from_outside_a_reftable_repository_are_followed_by_the_bars_colours_commit_list_and_branch(false));
        Flow.StepApart<VcsTests>("a commit and a branch switch from outside a reftable repository are followed by the bars colours commit list and branch (true)", t => t.A_commit_and_a_branch_switch_from_outside_a_reftable_repository_are_followed_by_the_bars_colours_commit_list_and_branch(true));
    }

    /// <summary>Windows' files another program holds as one flow, every step Windows' alone: a commit made while a held
    /// file's save lands waiting for it and committing the saved text, and Add to .gitignore into a .gitignore another
    /// program holds saying it waits and adding once the file is let go, each in an instance of its own.</summary>
    [AvaloniaFact]
    public void A_file_another_program_holds_on_Windows_delays_no_commit_or_gitignore_and_loses_nothing()
    {
        Flow.Step("a commit made while a held files save lands waits for it and commits the saved text", A_commit_made_while_a_held_files_save_lands_waits_for_it_and_commits_the_saved_text);
        Flow.StepApart<VcsTests>("add to gitignore into a gitignore another program holds says it waits and added once the file is let go", t => t.Add_to_gitignore_into_a_gitignore_another_program_holds_says_it_waits_and_added_once_the_file_is_let_go());
    }

    /// <summary>Ticking a commit group of twenty thousand files counts its rows once and allocates in proportion to
    /// them.</summary>
    [AvaloniaFact]
    public void A_large_working_tree_costs_a_tick_what_a_small_one_does() =>
        Flow.Step("ticking a commit group of twenty thousand files counts its rows once and allocates in proportion to them", Ticking_a_commit_group_of_twenty_thousand_files_counts_its_rows_once_and_allocates_in_proportion_to_them);

    /// <summary>A save among five thousand tags allocates on the window's thread what one among five does and reads no
    /// ref.</summary>
    [AvaloniaFact]
    public void A_large_working_tree_costs_a_save_what_a_small_one_does() =>
        Flow.Step("a save among five thousand tags allocates on the ui thread what one among five does and reads no ref", A_save_among_five_thousand_tags_allocates_on_the_ui_thread_what_one_among_five_does_and_reads_no_ref);

    /// <summary>Typing in a 20,000-line file rewritten since the last commit moves its bars off the window's thread and a
    /// bar opens its change at once.</summary>
    [AvaloniaFact]
    public void A_large_working_tree_costs_a_key_what_a_small_one_does() =>
        Flow.Step("typing in a 20000 line file rewritten since the last commit moves its bars and a bar opens its change at once", Typing_in_a_20000_line_file_rewritten_since_the_last_commit_moves_its_bars_and_a_bar_opens_its_change_at_once);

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

    /// <summary>An edit's change bar, and a commit from the Commit window, made by the message's own key (Cmd+Enter, Ctrl+Enter
    /// elsewhere) rather than a new line in it, which clears the bar.</summary>
    private void An_edit_shows_a_change_bar_and_committing_it_from_the_commit_window_clears_it(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Equal("main", window.Vcs.Branch);

        // Line 3 changed, and a line added after the last.
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        Ui.Landed(() => Marks(window).Any(m => m.Kind == ChangeMarkKind.Modified && m.Line == 2), "a modified bar on line 3");

        CommitView commit = window.CommitView;
        window.Perform(AppActions.Commit);
        Ui.Landed(() => commit.Chosen.Any(c => c.Name == "Shop.cs" && c.Kind == ChangeKind.Modified), "Shop.cs listed as modified");
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Commit));
        Ui.Landed(() => window.FocusManager?.GetFocusedElement() is TextBox, "the commit message to have the keys");
        window.KeyTextInput("Count with a long");
        Ui.Press(window, OperatingSystem.IsMacOS() ? "meta Enter" : "control Enter");
        Ui.Landed(() => Git("log", "-1", "--format=%s").Trim() == "Count with a long",
            $"Committing from the message's own key: the log's last commit is '{Git("log", "-1", "--format=%s").Trim()}' and the message reads '{commit.Message}'");

        Assert.Contains("long int count;", File.ReadAllText(Path.Combine(folder, "Shop.cs")), StringComparison.Ordinal);
        Ui.Landed(() => Marks(window).Count == 0 && window.Vcs.Changes.Count == 0, "the bars and the changes cleared");
        Assert.Empty(commit.Rows);
        Assert.Empty(commit.Message);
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

    private void A_renamed_file_keeps_its_change_bars_against_what_the_last_commit_has_where_it_was(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        Ui.Landed(() => Marks(window).Any(m => m.Kind == ChangeMarkKind.Modified && m.Line == 2), "a modified bar on line 3");

        Assert.Null(Ui.Await(window.RenameAsync(PathNames.Canonical(Path.Combine(folder, "Shop.cs")), "Store.cs"), "the rename"));
        editor.GoTo(new TextPosition(0, 0));
        window.KeyTextInput("sealed ");
        Ui.Landed(() => Marks(window).Any(m => m.Line == 0), "a bar for the line typed after the rename, against the last commit's Shop.cs");
        Assert.Equal("Store.cs", window.EditorArea.Active?.Name);
        Assert.Contains(Marks(window), m => m.Kind == ChangeMarkKind.Modified && m.Line == 2);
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

    /// <summary>Ticking the Commit window's Unversioned Files of 20,000 new files counts its rows once, as for 200, and the
    /// window's thread allocates in proportion to the rows, never once more for each row ticked.</summary>
    private void Ticking_a_commit_group_of_twenty_thousand_files_counts_its_rows_once_and_allocates_in_proportion_to_them()
    {
        (long fewCounted, long fewBytes) = Tick(200);
        (long manyCounted, long manyBytes) = Tick(20_000);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Ticking 200 rows counted {fewCounted} and allocated {fewBytes / 1024:N0} KB on the window's thread; 20,000 rows counted {manyCounted} and allocated {manyBytes / 1024:N0} KB");
        Assert.True(manyCounted <= 2 * 20_000,
            $"Ticking a group of 20,000 files had its groups count {manyCounted:N0} rows (200 files: {fewCounted:N0}): each row ticked counted every row again");
        long perRow = (manyBytes - fewBytes) / (20_000 - 200);
        Assert.True(perRow <= 1024, $"Ticking a group allocated {perRow:N0} bytes on the window's thread for each row more ({fewBytes / 1024:N0} KB for 200, {manyBytes / 1024:N0} KB for 20,000)");

        (long Counted, long Bytes) Tick(int files)
        {
            string tree = TestFolders.Create("git-many-");
            try
            {
                File.WriteAllText(Path.Combine(tree, "Shop.cs"), Original);
                TestGit.Init(tree);
                for (int i = 0; i < files; i++)
                {
                    string under = Path.Combine(tree, "new", (i / 1000).ToString("D2", System.Globalization.CultureInfo.InvariantCulture));
                    Directory.CreateDirectory(under);
                    File.WriteAllText(Path.Combine(under, $"File{i:D5}.txt"), "new\n");
                }
                MainWindow window = Ui.OpenFolder(tree, languageServer: false);
                window.Perform(AppActions.Commit);
                CommitView commit = window.CommitView;
                Ui.Landed(() => commit.Rows.OfType<CommitGroup>().Any(g => g.Name == "Unversioned Files" && g.Rows.Count == files), $"the {files} new files under Unversioned Files");
                CommitGroup group = commit.Rows.OfType<CommitGroup>().Single(g => g.Name == "Unversioned Files");
                Assert.False(group.IsChosen);
                CheckBox box = Ui.Row(Find(commit, commit.Rows), group).GetVisualDescendants().OfType<CheckBox>().First(b => b.IsVisible);
                long counted = commit.RowsCounted;
                long before = GC.GetAllocatedBytesForCurrentThread();
                Ui.Click(box);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                counted = commit.RowsCounted - counted;
                Assert.True(group.IsChosen == true && commit.Chosen.Count == files, $"Ticking Unversioned Files chose {commit.Chosen.Count} of its {files} files");
                window.Close();
                return (counted, bytes);
            }
            finally
            {
                TestFolders.Delete(tree);
            }
        }
    }

    /// <summary>In a linked worktree, whose Git folder is under the main one's, a commit and a branch switched from outside
    /// the window (a terminal, an agent) are followed: the change bar and the Explorer's colour go, the Commit window empties
    /// and the branch widget names the new branch.</summary>
    private void A_commit_and_a_branch_switch_from_outside_a_linked_worktree_are_followed_by_the_bars_colours_commit_list_and_branch()
    {
        string worktrees = TestFolders.Create("git-worktree-");
        try
        {
            string tree = Path.Combine(worktrees, "feature");
            Git("worktree", "add", "-q", "-b", "feature", tree);
            FollowsGitFromOutside(PathNames.Canonical(tree), "Shop.cs", "feature");
        }
        finally
        {
            TestFolders.Delete(worktrees);
        }
    }

    /// <summary>In a folder opened below the repository's top, whose Git folder is outside it, a commit and a branch switched
    /// from outside the window are followed as they are at the top.</summary>
    private void A_commit_and_a_branch_switch_from_outside_a_folder_opened_below_the_repositorys_top_are_followed_by_the_bars_colours_commit_list_and_branch()
    {
        TestFolders.Write(folder, "src/Shop.cs", Original);
        Git("add", "-A");
        Git("commit", "-q", "-m", "Shop in src");
        FollowsGitFromOutside(PathNames.Canonical(Path.Combine(folder, "src")), "Shop.cs", "main");
    }

    /// <summary>In a reftable repository (Git 2.45's, whose refs are kept in tables, never in HEAD or refs' files), a commit
    /// and a branch switched from outside the window are followed, at the repository's top as below it, where its Git folder
    /// is outside the folder opened.</summary>
    private void A_commit_and_a_branch_switch_from_outside_a_reftable_repository_are_followed_by_the_bars_colours_commit_list_and_branch(bool below)
    {
        string repository = TestFolders.Create("git-reftable-");
        try
        {
            TestFolders.Write(repository, below ? "src/Shop.cs" : "Shop.cs", Original);
            Passenger.Core.ChildResult made = Ui.AwaitPumped(Waiting.Apart(() => Passenger.Core.ChildProcesses.RunAsync(
                Passenger.Core.ChildProcesses.Command("git", ["init", "-q", "-b", "main", "--ref-format=reftable"], repository), limit: TimeSpan.FromMinutes(1).Scaled())),
                "git to make a reftable repository", TimeSpan.FromMinutes(1).Scaled() + TestFolders.Spare);
            Assert.SkipUnless(made.Succeeded, $"The git here makes no reftable repository (Git 2.45 and later do): {made.Error}{made.Output}");
            TestGit.Author(repository);
            TestGit.Run(repository, "config", "core.autocrlf", "false");
            TestGit.Run(repository, "add", "-A");
            TestGit.Run(repository, "commit", "-q", "-m", "First");
            string top = PathNames.Canonical(repository);
            FollowsGitFromOutside(below ? Path.Combine(top, "src") : top, "Shop.cs", "main");
        }
        finally
        {
            TestFolders.Delete(repository);
        }
    }

    /// <summary>Opens a folder, changes a file there and saves it, then commits it and switches to a new branch with git run
    /// in the folder, as from a terminal, waiting for the window to follow each.</summary>
    private static void FollowsGitFromOutside(string opened, string name, string branch)
    {
        MainWindow window = Ui.OpenFolder(opened, languageServer: false);
        window.OpenFile(Path.Combine(opened, name));
        Ui.Settle();
        Ui.Landed(() => window.Vcs.Branch == branch, $"the branch {branch}");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        window.Perform(AppActions.Save);
        window.Perform(AppActions.Commit);
        CommitView commit = window.CommitView;
        Ui.Landed(() => Marks(window).Count > 0 && commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == name), $"{name}'s change bar and its row in the Commit window");
        Passenger.App.Explorer.ExplorerNode row = window.ExplorerView.Tree.Rows.First(r => r.Name == name);
        Assert.Equal(ChangeKind.Modified, row.Change);
        TextBlock widget = window.FindControl<TextBlock>("BranchName")!;
        Assert.Equal(branch, widget.Text);

        TestGit.Run(opened, "commit", "-q", "-am", "Committed from outside");
        Ui.WaitFor(() => Marks(window).Count == 0 && !commit.Rows.OfType<CommitRow>().Any() && row.Change is null,
            () => $"After a commit from outside the window still shows {Marks(window).Count} change bars, the Commit window lists "
                + $"[{string.Join(", ", commit.Rows.OfType<CommitRow>().Select(r => r.Change.Name))}] and the Explorer colours {name} as {row.Change?.ToString() ?? "unchanged"}");
        TestGit.Run(opened, "switch", "-q", "-c", "switched");
        Ui.WaitFor(() => widget.Text == "switched", () => $"After a branch switched from outside the branch widget still says {widget.Text}");
        window.Close();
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

    private void A_new_branch_from_the_toolbar_is_checked_out_and_going_back_reloads_the_open_file(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        Assert.Equal("main", window.Vcs.Branch);
        window.ShowNewBranch();
        Ui.Settle();
        NamePopup popup = Assert.IsType<NamePopup>(window.Popup);
        popup.Text = "feature/sale";
        Task submitted = popup.SubmitAsync();
        Ui.Landed(() => submitted.IsCompleted && window.Vcs.Branch == "feature/sale", "the new branch checked out");
        Assert.False(window.IsPopupOpen);

        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        window.Vcs.ReloadOpenFiles();
        Ui.Landed(() => Text(window).Contains("count += 2", StringComparison.Ordinal), "the branch's text");
        Task<VcsOutcome> checkout = window.Vcs.CheckoutAsync("main");
        VcsOutcome checkedOut = Ui.Landed(checkout, "the checkout done");
        Assert.True(checkedOut.Succeeded, checkedOut.Message);
        Assert.Equal("main", window.Vcs.Branch);
        Assert.Equal(Original, Text(window));
        Assert.False(window.EditorArea.Active!.IsModified);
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

    private void Show_diff_puts_the_last_commit_beside_the_open_file_and_its_arrow_puts_a_change_back(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.GetLineStart(4), 0, "    int total;\n")]);
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        window.Perform(AppActions.Save);
        _ = window.Vcs.RefreshAsync();
        Ui.Landed(() => window.Vcs.Changes.Count == 1, "Shop.cs listed as changed");
        Passenger.App.Workspace.OpenDocument file = window.EditorArea.Active!;

        Task<IDiffHost?> opening = window.ShowDiffAsync(window.Vcs.Changes[0].Path);
        IDiffHost diff = Ui.Landed(opening, "the diff open")!;
        Assert.True(OpenDiffs.Shown(window) == diff, "Show Diff opened the diff behind what the person sees");
        DiffView view = OpenDiffs.ViewOf(diff);
        Assert.Equal(Original, view.Left.Document.Snapshot.ToString());
        Assert.Same(file.Text, view.Right.Document);
        Assert.Equal([new DiffHunk(2, 1, 2, 1), new DiffHunk(4, 0, 4, 1)], view.Hunks);
        // Below the added line, the left side stands one line higher.
        Assert.Equal(5, view.MapLine(6, toLeft: true));

        view.Revert(view.Hunks[1]);
        Ui.Settle();
        Assert.DoesNotContain("int total;", file.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal([new DiffHunk(2, 1, 2, 1)], view.Hunks);
        Assert.True(file.IsModified, "A change put back from the diff left the file it edits unchanged");
        diff.Close();
    }

    /// <summary>A diff with a line wider than its sides: Soft-Wrap in its Settings menu wraps both sides, neither scrolling
    /// sideways, and scrolled from either side a change still faces itself; the Soft-Wrap action's keys turn it off again,
    /// Settings untouched. A new diff starts as Settings' Version Control page says, an open one staying as it is, and the
    /// Commit window's diff tab keeps its wrapping as it takes another file.</summary>
    private void A_diffs_Soft_Wrap_wraps_both_sides_with_each_change_still_facing_itself_by_its_menu_and_the_keys_and_stays_as_the_tab_takes_another_file(SharedScope scope)
    {
        string wide = "    // " + string.Join(' ', Enumerable.Repeat("wrapped", 150));
        string[] fields = [.. Enumerable.Range(0, 120).Select(i => $"    int f{i};")];
        fields[10] = wide;
        string shop = Path.Combine(folder, "Shop.cs");
        string notes = Path.Combine(folder, "Notes.txt");
        File.WriteAllText(shop, Shop());
        string note = "note " + string.Join(' ', Enumerable.Repeat("wrapped", 40)) + "\n";
        File.WriteAllText(notes, note + "kept\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Fields");
        fields[10] = wide + " and wider";
        fields[100] = "    long f100;";
        File.WriteAllText(shop, Shop());
        File.WriteAllText(notes, "added\n" + note + "edited\n");

        MainWindow window = OpenOrSwitch(scope);
        // A diff that fits its sides, its change a row apart on each by a line added above: the strip follows it as the wide line wraps.
        IDiffHost small = Ui.Landed(window.ShowDiffAsync(notes), "Notes.txt's diff open")!;
        DiffView few = OpenDiffs.ViewOf(small);
        Ui.Landed(() => few.Hunks.Count == 2, "Notes.txt's two changes");
        OpenDiffs.Banded(few, 2, "As a diff that fits its sides opened");
        Ui.ChooseFromMenu(few.SettingsButton, "Soft-Wrap");
        Wrapped(few, "Soft-Wrap chosen in a diff that fits its sides");
        OpenDiffs.Banded(few, 2, "Wrapped with nothing scrolled, in a diff that fits its sides");
        few.Right.Focus();
        Ui.Run(OpenDiffs.KeysOf(small), AppActions.SoftWrap);
        Ui.Settle();
        OpenDiffs.Banded(few, 2, "Unwrapped again with nothing scrolled, in a diff that fits its sides");
        small.Close();

        IDiffHost diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        Ui.Landed(() => view.Hunks.Count == 2, "Shop.cs's two changes");
        Assert.True(!view.SoftWrap && Unwrapped(view.Left) && Unwrapped(view.Right) && Sideways(view.Right), $"A diff opened with Soft-Wrap off in Settings is {Rows(view)}");

        // The Settings menu names Soft-Wrap's keys as the keymap gives them, a chord too.
        Shortcut wrapKeys = AppActions.Keymap().ShortcutsFor(AppActions.SoftWrap)[0];
        view.SettingsButton.RaiseEvent(new Avalonia.Input.ContextRequestedEventArgs());
        Ui.Settle();
        string? wrapShown = view.SettingsButton.ContextMenu!.Items.OfType<MenuItem>().First(i => i.Header as string == "Soft-Wrap")
            .GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "PART_InputGestureText")?.Text;
        view.SettingsButton.ContextMenu.Close();
        Assert.True(wrapKeys.Second is not null && wrapShown == wrapKeys.Display().Shown,
            $"The diff's Settings menu shows '{wrapShown}' beside Soft-Wrap where the keymap gives it {wrapKeys.Display().Shown}, so a person reads no keys for it there");
        Ui.ChooseFromMenu(view.SettingsButton, "Soft-Wrap");
        Wrapped(view, "Soft-Wrap chosen in the diff's Settings menu");
        Faces(view, 0, "with nothing scrolled");
        OpenDiffs.Banded(view, 2, "Wrapped with nothing scrolled");
        view.Right.ScrollTo(new Vector(0, view.Right.HeightOf(view.Hunks[1].NewStart - 5)));
        Ui.Settle();
        Faces(view, 1, "with the right side scrolled to it");
        OpenDiffs.Banded(view, 2, "Wrapped, with the right side scrolled to its second change and its first out of sight", inSight: 1);
        view.Left.ScrollTo(new Vector(0, view.Left.HeightOf(view.Hunks[1].OldStart - 8)));
        Ui.Settle();
        Faces(view, 1, "with the left side scrolled to it");
        view.Right.ScrollTo(default);
        Ui.Settle();

        view.Right.Focus();
        Ui.Run(OpenDiffs.KeysOf(diff), AppActions.SoftWrap);
        Ui.Settle();
        OpenDiffs.Banded(view, 2, "Unwrapped by the Soft-Wrap action's keys with nothing scrolled");
        Assert.True(!view.SoftWrap && Unwrapped(view.Left) && Unwrapped(view.Right) && Sideways(view.Right), $"After the Soft-Wrap action's keys in a wrapped diff it is {Rows(view)}");
        Assert.False(window.Settings.DiffSoftWrap, "A diff's own Soft-Wrap changed Settings' choice for new diffs");
        diff.Close();

        // A new diff starts as Settings says; one already open stays as it is.
        window.ApplySettings(window.Settings with { DiffSoftWrap = true });
        diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff open again")!;
        view = OpenDiffs.ViewOf(diff);
        Wrapped(view, "Soft-wrap diffs and merges on in Settings as the diff opened");
        OpenDiffs.Banded(view, 2, "In a diff opened wrapped by Settings");
        window.ApplySettings(window.Settings with { DiffSoftWrap = false, OpenDiffsIn = Passenger.App.Settings.DiffPlace.Tab });
        Wrapped(view, "Settings' choice turned off while the diff was open");
        diff.Close();

        // The Commit window's tab, wrapped by its menu, stays wrapped as it takes the next file chosen there.
        window.Perform(AppActions.ShowCommit);
        ListBox changes = Find(window.CommitView, window.CommitView.Rows);
        Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Count() == 2, "both files listed as changed");
        Ui.Click(Ui.Row(changes, window.CommitView.Rows.OfType<CommitRow>().First(r => r.Change.Name == "Shop.cs")));
        Ui.Press(window, "ENTER");
        diff = OpenDiffs.Landed(window, "the Commit window's diff of Shop.cs");
        view = OpenDiffs.ViewOf(diff);
        Assert.False(view.SoftWrap, "The Commit window's diff opened wrapped with Soft-Wrap off in Settings");
        Ui.ChooseFromMenu(view.SettingsButton, "Soft-Wrap");
        Ui.DoubleClick(Ui.Row(changes, window.CommitView.Rows.OfType<CommitRow>().First(r => r.Change.Name == "Notes.txt")));
        Ui.Settle();
        Assert.True(diff.Shown.Path == PathNames.Canonical(notes) && diff.View is { Hunks.Count: > 0 },
            $"The tab that follows the Commit window shows {diff.Shown.Path} ({(diff.View is { } taken ? $"{taken.Hunks.Count} changes" : "no view")}) after a double click on {notes}, "
            + $"{(changes.SelectedItem as CommitRow)?.Change.Name ?? "nothing"} chosen, the status bar saying '{window.Status}'");
        Wrapped(OpenDiffs.ViewOf(diff), "the wrapped tab taking Notes.txt");

        // Split, both groups' views of the tab wrap, and Soft-Wrap turned in one turns the other.
        Assert.True(window.Perform(AppActions.SplitRight), $"The diff's tab did not split: {window.Status}");
        Ui.Settle();
        DiffView[] both = [.. window.EditorArea.Groups.Select(g => g.Diff).OfType<DiffView>()];
        Assert.True(both.Length == 2 && both.All(v => v.SoftWrap && v.Left.SoftWrap && v.Right.SoftWrap),
            $"The wrapped diff tab split into {both.Length} views, wrapping: {string.Join(", ", both.Select(v => v.SoftWrap && v.Left.SoftWrap && v.Right.SoftWrap))}, where both groups wrap as the tab does");
        Ui.ChooseFromMenu(both[1].SettingsButton, "Soft-Wrap");
        Ui.Settle();
        Assert.True(both.All(v => !v.SoftWrap && !v.Left.SoftWrap && !v.Right.SoftWrap),
            $"Soft-Wrap turned off in one group of the split diff tab left the views wrapping: {string.Join(", ", both.Select(v => v.SoftWrap))}");
        diff.Close();

        string Shop() => "class Shop\n{\n" + string.Join('\n', fields) + "\n}\n";

        static bool Unwrapped(CodeEditor side) => !side.SoftWrap && side.RowsShown == side.Document.Snapshot.LineCount;

        static string Rows(DiffView view) => string.Join(", ", new[] { view.Left, view.Right }.Select(s =>
            $"{s.RowsShown} rows for {s.Document.Snapshot.LineCount} lines{(s.SoftWrap ? ", wrapping" : string.Empty)}{(Sideways(s) ? ", scrolling sideways" : string.Empty)}"));

        // Whether a side scrolls sideways, tried and put back.
        static bool Sideways(CodeEditor side)
        {
            Vector was = side.ScrollOffset;
            side.ScrollTo(new Vector(400, was.Y));
            bool moved = side.ScrollOffset.X > 0;
            side.ScrollTo(was);
            return moved;
        }

        static void Wrapped(DiffView view, string after)
        {
            Ui.Settle();
            Assert.True(view.SoftWrap && new[] { view.Left, view.Right }.All(s => s.SoftWrap && s.RowsShown > s.Document.Snapshot.LineCount && !Sideways(s)),
                $"After {after} the diff's sides are {Rows(view)}, where each wraps its wide line and none scrolls sideways");
        }

        // A change's first line stands at one height on both sides, in sight.
        static void Faces(DiffView view, int change, string when)
        {
            DiffHunk hunk = view.Hunks[change];
            double left = view.Left.HeightOf(hunk.OldStart) - view.Left.ScrollOffset.Y;
            double right = view.Right.HeightOf(hunk.NewStart) - view.Right.ScrollOffset.Y;
            Assert.True(Math.Abs(left - right) < 1 && left >= 0 && left < view.Left.Bounds.Height,
                $"Wrapped, {when}, change {change + 1} begins {left:0.#} down the left side and {right:0.#} down the right, of {view.Left.Bounds.Height:0.#}, so its lines no longer face each other");
        }
    }

    /// <summary>A diff reads as the editor does: both sides open at the editor's font size and line spacing, follow a change
    /// to them while the diff is open, and with Settings' wheel zoom on, a turn of the wheel with the command key over a
    /// side makes the text bigger, in every editor, as over a file's tab.</summary>
    private void A_diffs_sides_take_the_editors_font_size_and_spacing_follow_a_change_and_zoom_with_the_wheel(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        window.ApplySettings(window.Settings with { EditorFontSize = 18, EditorLineSpacing = 1.5 });
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        window.Perform(AppActions.Save);
        IDiffHost diff = Ui.Landed(window.ShowDiffAsync(window.EditorArea.Active!.Path), "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        Ui.Settle();
        string Sides() => $"left {view.Left.FontSize} pt × {view.Left.LineSpacing}, right {view.Right.FontSize} pt × {view.Right.LineSpacing}";
        Assert.True(view.Left.FontSize == 18 && view.Right.FontSize == 18 && view.Left.LineSpacing == 1.5 && view.Right.LineSpacing == 1.5,
            $"The diff opened at {Sides()} where the editor's text is 18 pt × 1.5");

        window.ApplySettings(window.Settings with { EditorFontSize = 20, EditorLineSpacing = 1.2 });
        Ui.Settle();
        Assert.True(view.Left.FontSize == 20 && view.Right.FontSize == 20 && view.Left.LineSpacing == 1.2 && view.Right.LineSpacing == 1.2,
            $"The open diff stayed at {Sides()} as the editor's text went to 20 pt × 1.2");

        window.ApplySettings(window.Settings with { WheelZoom = true });
        Ui.Settle();
        Window shown = (Window)TopLevel.GetTopLevel(view.Left)!;
        Point over = view.Left.TranslatePoint(new Point(view.Left.Bounds.Width / 2, view.Left.Bounds.Height / 2), shown)!.Value;
        shown.MouseWheel(over, new Vector(0, 1), OperatingSystem.IsMacOS() ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control);
        Ui.Settle();
        Assert.True(view.Left.FontSize == 21 && view.Right.FontSize == 21 && editor.FontSize == 21,
            $"A zooming turn of the wheel over the diff left it at {Sides()} and the file's editor at {editor.FontSize} pt, where both go to 21 pt");
        diff.Close();
    }

    /// <summary>Go to Declaration on a diff's side of a file no tab shows goes where it goes from the file's own editor: the
    /// file is opened at the diff's caret and the caret goes on to the declaration of the name it was on.</summary>
    private void Go_to_Declaration_on_a_diffs_side_of_a_file_no_tab_shows_goes_to_the_declaration()
    {
        string shop = PathNames.Canonical(Path.Combine(folder, "Shop.cs"));
        File.WriteAllText(shop, Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        // A project of its own, so the C# language server reads Shop.cs.
        File.WriteAllText(Path.Combine(folder, "Shop.csproj"), TestProjects.Library());
        MainWindow window = Ui.OpenFolder(folder);
        Ui.Settle();
        IDiffHost diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff of Shop.cs, which no tab shows")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        int use = view.Right.Document.Snapshot.ToString().IndexOf("count +=", StringComparison.Ordinal);
        view.Right.Focus();
        view.Right.GoTo(view.Right.Document.Snapshot.GetPosition(use + 2));
        Ui.Landed(() => view.Right.IsKeyboardFocusWithin, "the diff's side of the file to have the keys");
        Ui.Press(OpenDiffs.KeysOf(diff), Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => window.EditorArea.Active is { Diff: null } file && PathNames.Same(file.Path, shop) && window.EditorArea.CodeEditor.CaretPosition.Line == 2,
            () => $"Go to Declaration on count in the diff to land at its declaration on Shop.cs's line 3, where {window.EditorArea.Active?.Title} is shown, "
                + $"its caret on line {window.EditorArea.CodeEditor.CaretPosition.Line + 1}, the status bar saying {window.Status}");
        window.Close();
    }

    /// <summary>A diff's side of a file no tab shows is the file's own text: what is typed there reaches the disk as the diff
    /// closes, as an edit in the file's own editor is saved; and a diff made before the file is opened shows the very text
    /// the file's tab then edits.</summary>
    private void A_diffs_side_of_a_file_no_tab_shows_takes_typing_saved_as_the_files_own_edit(SharedScope scope)
    {
        string shop = PathNames.Canonical(Path.Combine(folder, "Shop.cs"));
        string changed = Original.Replace("count++", "count += 2", StringComparison.Ordinal);
        File.WriteAllText(shop, changed);
        MainWindow window = OpenOrSwitch(scope, openShop: false);
        Ui.Settle();
        IDiffHost diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff of Shop.cs, which no tab shows")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        Assert.True(view.IsEditable && !view.Right.IsReadOnly, "The diff's side of Shop.cs, which no tab shows, is read-only");
        view.Right.Focus();
        view.Right.GoTo(new TextPosition(4, 4));
        Ui.Landed(() => view.Right.IsKeyboardFocusWithin, "the diff's side of the file to have the keys");
        OpenDiffs.KeysOf(diff).KeyTextInput("public ");
        Ui.Settle();
        string typed = changed.Replace("    void Add()", "    public void Add()", StringComparison.Ordinal);
        Assert.Equal(typed, view.Right.Document.Snapshot.ToString());
        diff.Close();
        Ui.WaitFor(() => File.ReadAllText(shop) == typed, () => $"what was typed in the diff on disk once it closed, where Shop.cs reads [{File.ReadAllText(shop)}]");

        diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff of Shop.cs again, which no tab shows")!;
        TextDocument side = OpenDiffs.ViewOf(diff).Right.Document;
        window.OpenFile(shop);
        Ui.Settle();
        Assert.True(ReferenceEquals(side, window.EditorArea.Active?.Text), "The diff made before Shop.cs was opened shows a text other than the one its tab edits");
        diff.Close();
    }

    /// <summary>The IDE's keys work in a diff's window as in the main one, the diff keeping its own: Find Action opens over
    /// it and Escape closes that first, the keys back on the file's side; F7 is still the diff's next difference; an
    /// editor's key goes to the side with the keys, not to the main window's editor; and Escape then closes the window.
    /// Diffs are set to open in a window of their own, the window being what this holds of.</summary>
    private void The_IDEs_keys_work_in_a_diffs_window_on_the_side_with_them_and_Escape_still_closes_it(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        window.ApplySettings(window.Settings with { OpenDiffsIn = Passenger.App.Settings.DiffPlace.Window });
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        window.Perform(AppActions.Save);
        editor.GoTo(new TextPosition(0, 0));
        Task<IDiffHost?> opening = window.ShowDiffAsync(window.EditorArea.Active!.Path);
        DiffWindow diff = Assert.IsType<DiffWindow>(Ui.Landed(opening, "the diff open"));
        DiffView view = OpenDiffs.ViewOf(diff);
        Ui.Landed(() => view.Right.IsFocused, "the diff's side of the file to have the keys");

        Ui.Run(diff, AppActions.FindAction);
        Control popup = Assert.IsType<Passenger.App.Navigation.ActionPopup>(window.Popup);
        Assert.True(diff.GetVisualDescendants().Contains(popup), "Find Action, pressed in the diff's window, opened over the main window");
        Ui.Press(diff, "ESCAPE");
        Assert.False(window.IsPopupOpen, "Escape left Find Action open over the diff");
        Assert.True(diff.IsVisible, "Escape closed the diff along with Find Action over it");
        Assert.True(view.Right.IsFocused, "Find Action, closed, left the diff's keys away from the file's side");

        Ui.Press(diff, "F7");
        Assert.Equal(2, view.Right.CaretPosition.Line);

        Ui.Run(diff, EditorActions.Duplicate);
        Assert.Equal("class Shop\n{\n    long int count;\n    long int count;\n\n    void Add() { count++; }\n}\n", Text(window));
        Assert.Equal(new TextPosition(0, 0), editor.CaretPosition);

        Ui.Press(diff, "ESCAPE");
        Assert.False(diff.IsVisible, "Escape, with nothing over the diff, left its window open");
    }

    /// <summary>Jump to Source goes from a diff to its file: F4 on the file's side opens it in the main window at the caret,
    /// the file shown in front of the diff; F4 on the last commit's side lands on the line that one stands at now, past
    /// the lines put in above it; and the diff's toolbar names it with its key.</summary>
    private void F4_in_a_diff_opens_its_file_at_the_carets_line_from_either_side(SharedScope scope)
    {
        TestFolders.Write(folder, "Notes.txt", "notes\n");
        TestFolders.Write(folder, "Shop.cs", "// One\n// Two\n" + Original);
        MainWindow window = OpenOrSwitch(scope);
        string shop = window.EditorArea.Active!.Path;
        window.OpenFile(Path.Combine(folder, "Notes.txt"));
        Ui.Settle();

        IDiffHost diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        Ui.Landed(() => view.Right.IsFocused, "the diff's side of the file to have the keys");
        Button jump = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.DiffJumpToSource);
        Assert.Equal("Jump to Source (F4)", Ui.WordsOf(jump, ToolTip.TipProperty));
        view.Right.GoTo(new TextPosition(4, 4));
        Ui.Press(OpenDiffs.KeysOf(diff), "F4");
        Assert.True(OpenDiffs.Shown(window) is null && window.Frontmost == window, "Jump to Source left the diff in front of the file it opened");
        Assert.True(window.EditorArea.Active?.Path == shop, $"Jump to Source opened {window.EditorArea.Active?.Path}, not the diff's file");
        Assert.Equal(new TextPosition(4, 4), window.EditorArea.CodeEditor.CaretPosition);

        window.OpenFile(Path.Combine(folder, "Notes.txt"));
        Ui.Settle();
        diff = Ui.Landed(window.ShowDiffAsync(shop), "the diff open again")!;
        view = OpenDiffs.ViewOf(diff);
        view.Left.Focus();
        view.Left.GoTo(new TextPosition(2, 4));
        Ui.Press(OpenDiffs.KeysOf(diff), "F4");
        Assert.True(OpenDiffs.Shown(window) is null && window.Frontmost == window, "Jump to Source from the last commit's side left the diff in front of the file it opened");
        Assert.True(window.EditorArea.Active?.Path == shop && window.EditorArea.CodeEditor.CaretPosition.Line == 4,
            $"F4 on the last commit's line 3 went to line {window.EditorArea.CodeEditor.CaretPosition.Line + 1} of {window.EditorArea.Active?.Path}, not to line 5 of Shop.cs, where it stands now");
    }

    /// <summary>A diff's Next Difference is F7 everywhere and F8 too off the Mac, as Rider's Visual Studio keymap binds them
    /// there, Shift with either going back; the Mac's keymap leaves F8 to the IDE.</summary>
    private void A_diffs_next_and_previous_difference_are_F7_and_F8_off_the_Mac_and_F7_alone_on_it(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        editor.GoTo(new TextPosition(4, 4));
        window.KeyTextInput("public ");
        window.Perform(AppActions.Save);
        editor.GoTo(new TextPosition(0, 0));
        Task<IDiffHost?> opening = window.ShowDiffAsync(window.EditorArea.Active!.Path);
        IDiffHost diff = Ui.Landed(opening, "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        TopLevel keys = OpenDiffs.KeysOf(diff);
        Ui.Landed(() => view.Right.IsFocused, "the diff's side of the file to have the keys");
        Assert.Equal([2, 4], view.Hunks.Select(h => h.NewStart));
        Assert.Equal(2, view.Right.CaretPosition.Line);

        view.Right.GoTo(new TextPosition(0, 0));
        Ui.Press(keys, "F7");
        Assert.Equal(2, view.Right.CaretPosition.Line);
        Ui.Press(keys, "F8");
        if (OperatingSystem.IsMacOS())
        {
            Assert.True(view.Right.CaretPosition.Line == 2, "F8 stepped in a diff on the Mac, whose keymap leaves it to the IDE");
        }
        else
        {
            Assert.True(view.Right.CaretPosition.Line == 4, $"F8 left a diff's caret on line {view.Right.CaretPosition.Line + 1}, not at the next difference");
            Ui.Press(keys, "shift F8");
            Assert.True(view.Right.CaretPosition.Line == 2, $"Shift+F8 left a diff's caret on line {view.Right.CaretPosition.Line + 1}, not at the previous difference");
        }
        diff.Close();
    }

    private void A_closed_diff_is_let_go_by_the_open_file_it_showed(MainWindow window)
    {
        WeakReference<DiffView> closed = DiffAndClose(window);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(closed.TryGetTarget(out _), "The closed diff (its editors and the last commit's text) is still alive, held by the open file it showed");
    }

    /// <summary>A diff's window outlives its file's tab, holding the file open while it edits it: diffs are set to open in
    /// a window of their own, as a tab closes with its file's last tab.</summary>
    private void An_edit_in_a_diffs_window_after_the_files_tab_closed_is_saved_with_the_others_and_as_the_window_closes(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        window.ApplySettings(window.Settings with { OpenDiffsIn = Passenger.App.Settings.DiffPlace.Window });
        string shop = window.EditorArea.Active!.Path;
        Task<IDiffHost?> opening = window.ShowDiffAsync(shop);
        DiffWindow diff = Assert.IsType<DiffWindow>(Ui.Landed(opening, "the diff open"));

        window.Perform(AppActions.CloseTab);
        Ui.Settle();
        Assert.Null(window.EditorArea.Active);
        CodeEditor right = OpenDiffs.ViewOf(diff).Right;
        right.Focus();
        right.GoTo(new TextPosition(4, 4));
        diff.KeyTextInput("public ");
        Ui.Settle();
        Assert.Contains("    public void Add()", right.Document.Snapshot.ToString(), StringComparison.Ordinal);

        window.Perform(AppActions.SaveAll);
        Assert.Contains("    public void Add()", File.ReadAllText(shop), StringComparison.Ordinal);
        right.GoTo(new TextPosition(2, 4));
        diff.KeyTextInput("long ");
        diff.Close();
        Ui.Settle();
        Assert.Contains("    long int count;", File.ReadAllText(shop), StringComparison.Ordinal);
        Assert.DoesNotContain(window.EditorArea.Documents, d => d.Path == shop);
    }

    private void A_click_on_a_change_bar_shows_what_the_lines_were_and_rolls_them_back(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(4, 4));
        window.KeyTextInput("public ");
        Ui.Landed(() => Marks(window).Count == 1, "a change bar on line 5");

        Ui.Click(editor, editor.GutterColumnPoint(editor.Gutter!.Changes, 4), settle: false);
        Ui.Landed(() => window.Popup is ChangePopup, "the change's popup");
        ChangePopup popup = (ChangePopup)window.Popup!;
        Assert.Equal("    void Add() { count++; }", popup.Before);
        // The bar's click is the change's, not a breakpoint's.
        Assert.Empty(window.Debugger.Breakpoints.In(window.EditorArea.Active!.Path));

        Avalonia.Controls.Button rollback = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(popup)
            .OfType<Avalonia.Controls.Button>()
            .First(b => Avalonia.Controls.ToolTip.GetTip(b) as string == "Rollback");
        Ui.Click(rollback, settle: false);
        Ui.Landed(() => Text(window) == Original, "the line as committed");
        Assert.False(window.IsPopupOpen);
    }

    private void Typing_in_a_20000_line_file_rewritten_since_the_last_commit_moves_its_bars_and_a_bar_opens_its_change_at_once()
    {
        // A generated file of 20,000 lines, every twelfth line of it generated anew since the last commit: 1,667 changes.
        string generated = Path.Combine(folder, "Generated.txt");
        string[] lines = [.. Enumerable.Range(0, 20000).Select(i => $"    int value{i} = {i};")];
        File.WriteAllText(generated, string.Join("\n", lines) + "\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Generated");
        File.WriteAllText(generated, string.Join("\n", lines.Select((l, i) => i % 12 == 5 ? l.Replace(";", " + 1;", StringComparison.Ordinal) : l)) + "\n");
        MainWindow window = Open();
        window.OpenFile(generated);
        CodeEditor editor = window.EditorArea.CodeEditor;
        VcsController vcs = window.Vcs;
        Ui.Landed(() => Marks(window).Count == 1667, "a bar for each line generated anew");

        // Typed in, the file is compared again with the last commit off the window's thread, in a few copies' memory.
        editor.GoTo(new TextPosition(0, 4));
        window.KeyTextInput("const ");
        Ui.Landed(() => Marks(window).Count == 1668, "a bar for the first line typed in");
        editor.GoTo(new TextPosition(8, 4));
        window.KeyTextInput("const ");
        Ui.Landed(() => Marks(window).Count == 1669, "a bar for the second line typed in");
        Assert.Equal([new ChangeMark(0, 1, ChangeMarkKind.Modified), new ChangeMark(5, 1, ChangeMarkKind.Modified), new ChangeMark(8, 1, ChangeMarkKind.Modified)], Marks(window).Take(3));
        Assert.True(vcs.LargestComparison < 16_000_000, $"Comparing the file with the last commit took {vcs.LargestComparison / 1e6:F0} MB");
        // A key's comparison takes the earlier one's lines: a reference a line, its search's room and 1,669 bars, never the text copied and split.
        Assert.True(vcs.LastComparison < 64 * lines.Length,
            $"Comparing the file with the last commit after a key took {vcs.LastComparison / 1024} KB, {vcs.LastComparison / lines.Length} bytes a line: each key copied the file and split it again");
        TestContext.Current.TestOutputHelper?.WriteLine($"The comparison after a key took {vcs.LastComparison / 1024} KB, {vcs.LastComparison / lines.Length} bytes a line; the largest {vcs.LargestComparison / 1024} KB");

        // A click on a bar opens what the lines were from the comparison its bars came from: nothing is compared again.
        int comparisons = vcs.Comparisons;
        Ui.Settle();
        Avalonia.Point at = editor.TranslatePoint(editor.GutterColumnPoint(editor.Gutter!.Changes, 8), window)!.Value;
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        // Pressed raw: Ui.Click's look at the frame before it would count among what the click allocated.
        window.MouseDown(at, Avalonia.Input.MouseButton.Left);
        window.MouseUp(at, Avalonia.Input.MouseButton.Left);
        long clicked = GC.GetAllocatedBytesForCurrentThread() - allocated;
        ChangePopup popup = Assert.IsType<ChangePopup>(window.Popup);
        Assert.Equal("    int value8 = 8;", popup.Before);
        Assert.True(clicked < 4_000_000, $"Opening the bar's popup took {clicked / 1e6:F0} MB on the window's thread");
        Assert.True(vcs.Comparisons == comparisons, $"Opening the bar's popup compared the file {vcs.Comparisons - comparisons} times again");

        Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(popup).OfType<Avalonia.Controls.Button>()
            .First(b => Avalonia.Controls.ToolTip.GetTip(b) as string == "Show Diff"), settle: false);
        IDiffHost diff = OpenDiffs.Landed(window, "the diff from the change bar's popup");
        Assert.Equal(1669, OpenDiffs.ViewOf(diff).Hunks.Count);
        Assert.True(vcs.Comparisons == comparisons, $"Show Diff compared the file {vcs.Comparisons - comparisons} times again");
        diff.Close();

        editor.GoTo(new TextPosition(0, 0));
        window.Perform(AppActions.RollbackLines);
        Assert.StartsWith("    int value0 = 0;\n    int value1 = 1;\n", Text(window), StringComparison.Ordinal);
        Assert.True(vcs.Comparisons == comparisons, $"Rollback Lines compared the file {vcs.Comparisons - comparisons} times again");
        Ui.Landed(() => Marks(window).Count == 1668, "the rolled back line's bar gone");
        window.Close();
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

    private void The_log_lays_out_a_merge_in_two_lanes_and_shows_what_a_commit_did_to_a_file(SharedScope scope)
    {
        string shop = Path.Combine(folder, "Shop.cs");
        Git("switch", "-q", "-c", "side");
        File.WriteAllText(Path.Combine(folder, "Side.cs"), "class Side { }\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Side");
        Git("switch", "-q", "main");
        File.WriteAllText(shop, Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        Git("merge", "-q", "--no-ff", "-m", "Merge side", "side");

        MainWindow window = OpenOrSwitch(scope);
        GitLogView log = window.GitLog;
        window.Perform(AppActions.ShowGit);
        Ui.Landed(() => log.Rows.Count == 4, "the four commits");
        Assert.Equal(Git("log", "--all", "--date-order", "--format=%H").Split('\n', StringSplitOptions.RemoveEmptyEntries), log.Rows.Select(r => r.Commit.Hash));
        GraphRow merge = log.Rows[0];
        Assert.Equal("Merge side", merge.Commit.Subject);
        Assert.Contains("main", merge.Commit.Refs);
        Assert.Equal(2, merge.Below.Count(l => l is not null));
        GraphRow first = log.Rows[^1];
        Assert.Equal(2, first.Above.Count(l => l?.Hash == first.Commit.Hash));
        Assert.Empty(first.Below);

        CommitInfo twice = log.Rows.Select(r => r.Commit).First(c => c.Subject == "Twice");
        log.Select(twice);
        Task reload = log.LoadAsync();
        Ui.Landed(() => reload.IsCompleted, "the log read again");
        Assert.Equal(twice.Hash, log.Selected?.Hash);
        Ui.Landed(() => log.Files.Count == 1, "the commit's file");
        FileChange changed = Assert.Single(log.Files);
        Assert.Equal((PathNames.Canonical(shop), ChangeKind.Modified), (changed.Path, changed.Kind));
        Assert.Contains("Twice", log.Details, StringComparison.Ordinal);
        Task<IDiffHost?> opening = window.ShowCommitDiffAsync(twice, changed);
        IDiffHost shown = Ui.Landed(opening, "the commit's diff")!;
        DiffView diff = OpenDiffs.ViewOf(shown);
        Assert.Equal(Original, diff.Left.Document.Snapshot.ToString());
        Assert.Contains("count += 2", diff.Right.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Single(diff.Hunks);
        Assert.False(diff.IsEditable);
        shown.Close();

        log.FilterText = twice.Hash[..7];
        Ui.Settle();
        Assert.Equal(twice.Hash, Assert.Single(log.Rows).Commit.Hash);
    }

    private void Update_project_brings_in_the_upstreams_commit_and_the_open_file_shows_it()
    {
        string clone = TestFolders.Create("git-clone-");
        Git("clone", "-q", "-c", "core.autocrlf=false", folder, clone);
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Long");

        MainWindow window = Ui.OpenFolder(clone, languageServer: false);
        window.OpenFile(Path.Combine(clone, "Shop.cs"));
        Ui.Settle();
        Assert.Equal("main", window.Vcs.Branch);
        window.Perform(AppActions.UpdateProject);
        Ui.Landed(() => Text(window).Contains("long count", StringComparison.Ordinal), "the upstream's change in the open file");
        Ui.Landed(() => window.Status?.StartsWith("Updated", StringComparison.Ordinal) == true, "the update's end in the status bar");
        Assert.False(window.EditorArea.Active!.IsModified);
        window.Close();
    }

    /// <summary>Update Project whose remote stops answering is ended by Stop, git and all it started with it, and a commit
    /// asked for then runs: the remote holds no change to the tree for good.</summary>
    private void Stop_ends_an_update_whose_remote_stalls_and_a_commit_runs_after_it(SharedScope scope)
    {
        string clone = TestFolders.Create("git-clone-");
        Git("clone", "-q", "-c", "core.autocrlf=false", folder, clone);
        TestGit.Author(clone);
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Long");
        // The remote's side of the fetch says it is there, then stalls until go, a minute at most.
        string fetching = Path.Combine(clone, ".git", "fetching");
        string go = Path.Combine(clone, ".git", "go");
        TestGit.Run(clone, "config", "remote.origin.uploadpack",
            $"touch '{Unix(fetching)}'; i=0; while [ ! -f '{Unix(go)}' ] && [ $i -lt 600 ]; do sleep 0.1; i=$((i + 1)); done; git-upload-pack");
        string before = TestGit.Run(clone, "rev-parse", "origin/main").Trim();

        MainWindow window = OpenOrSwitchFolder(scope, clone, openShop: false);
        Ui.Settle();
        try
        {
            Assert.True(window.Perform(AppActions.UpdateProject), window.Status);
            Ui.PumpUntil(() => File.Exists(fetching), "the update's fetch to reach the remote");
            Assert.True(window.Actions.Work.Of(AppActions.UpdateProject)?.Stoppable == true, "Update Project's work can't be stopped");
            Assert.False(window.Perform(AppActions.Stop), "Stop, which ends programs and builds, was offered for Update Project");
            Assert.True(window.Perform(AppActions.StopWork), "Stop Background Work was not offered while Update Project waited on the remote");
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.UpdateProject) is null && !window.Vcs.IsBusy, "the update to end once stopped");
            Assert.Equal("Update stopped", window.Status);
            Assert.Equal(before, TestGit.Run(clone, "rev-parse", "origin/main").Trim());

            File.WriteAllText(Path.Combine(clone, "Shop.cs"), Original.Replace("count++", "count += 1", StringComparison.Ordinal));
            Task read = window.Vcs.RefreshAsync();
            Ui.Landed(() => read.IsCompleted && window.Vcs.Changes.Count == 1, "Shop.cs listed as changed");
            CommitResult made = Ui.Landed(window.Vcs.CommitAsync([.. window.Vcs.Changes], "After the stop", amend: false, push: false), "the commit after the stop");
            Assert.True(made.Commit.Succeeded, made.Commit.Message);
            Assert.Equal("After the stop", TestGit.Run(clone, "log", "-1", "--format=%s").Trim());
        }
        finally
        {
            File.WriteAllText(go, string.Empty);
        }
    }

    /// <summary>Update Project of a branch with commits of its own and the upstream's, where git's config says neither merge
    /// nor rebase, merges them, saying so, and an uncommitted edit to a file the upstream changed is set aside and put back.</summary>
    private void Update_project_merges_a_diverged_branch_where_git_is_not_told_how_keeping_an_uncommitted_edit(SharedScope scope)
    {
        string clone = Diverged();
        File.WriteAllText(Path.Combine(clone, "Notes.txt"), Notes.Replace("ten", "ten, edited here", StringComparison.Ordinal));

        MainWindow window = OpenOrSwitchFolder(scope, clone, openShop: false);
        Ui.Settle();
        window.Perform(AppActions.UpdateProject);
        Ui.Landed(() => window.Status?.StartsWith("Update", StringComparison.Ordinal) == true && window.Actions.Work.Of(AppActions.UpdateProject) is null, "the update's end in the status bar");
        Assert.Equal("Updated main: merged 1 commit from origin/main, as pull.rebase is not set; local changes set aside and put back", window.Status);
        Assert.Equal("0", TestGit.Run(clone, "rev-list", "--count", "HEAD..origin/main").Trim());
        Assert.Equal(3, TestGit.Run(clone, "rev-list", "--parents", "-1", "HEAD").Trim().Split(' ').Length);
        Assert.Equal(Notes.Replace("one", "one, upstream", StringComparison.Ordinal).Replace("ten", "ten, edited here", StringComparison.Ordinal),
            File.ReadAllText(Path.Combine(clone, "Notes.txt")));
        Assert.Equal(" M Notes.txt", TestGit.Run(clone, "status", "--porcelain").TrimEnd());
        Assert.True(File.Exists(Path.Combine(clone, "Local.cs")), "The branch's own commit was lost");
        Assert.Empty(TestGit.Run(clone, "stash", "list").Trim());
    }

    /// <summary>Update Project where pull.rebase is true rebases the branch's own commit onto the upstream's with an
    /// uncommitted edit to a file the upstream did not change, which it sets aside and puts back.</summary>
    private void Update_project_with_pull_rebase_rebases_onto_the_upstream_keeping_an_unrelated_uncommitted_edit(SharedScope scope)
    {
        string clone = Diverged();
        TestGit.Run(clone, "config", "pull.rebase", "true");
        File.WriteAllText(Path.Combine(clone, "Shop.cs"), Original.Replace("count++", "count += 1", StringComparison.Ordinal));

        MainWindow window = OpenOrSwitchFolder(scope, clone, openShop: false);
        Ui.Settle();
        window.Perform(AppActions.UpdateProject);
        Ui.Landed(() => window.Status?.StartsWith("Update", StringComparison.Ordinal) == true && window.Actions.Work.Of(AppActions.UpdateProject) is null, "the update's end in the status bar");
        Assert.Equal("Updated main: rebased onto 1 commit from origin/main; local changes set aside and put back", window.Status);
        Assert.Equal(TestGit.Run(clone, "rev-parse", "origin/main").Trim(), TestGit.Run(clone, "rev-parse", "HEAD~1").Trim());
        Assert.Equal("Local", TestGit.Run(clone, "log", "-1", "--format=%s").Trim());
        Assert.Equal(Original.Replace("count++", "count += 1", StringComparison.Ordinal), File.ReadAllText(Path.Combine(clone, "Shop.cs")));
        Assert.Equal(Notes.Replace("one", "one, upstream", StringComparison.Ordinal), File.ReadAllText(Path.Combine(clone, "Notes.txt")));
        Assert.Equal(" M Shop.cs", TestGit.Run(clone, "status", "--porcelain").TrimEnd());
    }

    private const string Notes = "one\ntwo\nthree\nfour\nfive\nsix\nseven\neight\nnine\nten\n";

    /// <summary>A clone of the repository with Notes.txt, an author of its own and a commit of its own (Local.cs), and a
    /// commit to Notes.txt's first line in the repository it cloned that it has not fetched.</summary>
    private string Diverged()
    {
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), Notes);
        Git("add", "Notes.txt");
        Git("commit", "-q", "-m", "Notes");
        string clone = TestFolders.Create("git-clone-");
        Git("clone", "-q", "-c", "core.autocrlf=false", folder, clone);
        TestGit.Author(clone);
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), Notes.Replace("one", "one, upstream", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Upstream");
        File.WriteAllText(Path.Combine(clone, "Local.cs"), "class Local { }\n");
        TestGit.Run(clone, "add", "Local.cs");
        TestGit.Run(clone, "commit", "-q", "-m", "Local");
        return clone;
    }

    /// <summary>Push to a remote that asks for a login asks the person in the window (git's askpass helper answering over
    /// the window's own socket): cancelled, the push fails saying so and the remote takes nothing; signed in, the push goes,
    /// and the password is in no log.</summary>
    private void Push_to_a_remote_that_asks_for_a_login_asks_the_person_and_goes_once_they_sign_in(SharedScope scope)
    {
        string served = TestFolders.Create("git-served-");
        using StandInGitRemote remote = new(served);
        TestGit.Run(served, "init", "-q", "--bare", "repo.git");
        Git("remote", "add", "origin", remote.Url);
        MainWindow window = OpenOrSwitchFolder(scope, folder, openShop: false);
        Ui.Settle();

        Ui.Press(PushAsked(window), "ENTER");
        Ui.ClickButton(LoginAsked(window, remote), "Cancel");
        Ui.Landed(() => window.Actions.Work.Of(AppActions.Push) is null, "the push's end once its login was cancelled");
        Assert.Equal($"main was not pushed to origin/main: the login to {remote.Place} was canceled", window.Status);
        Assert.Equal(0, remote.SignedIn);

        Ui.ClickButton(PushAsked(window), "Push");
        GitQuestionDialog asked = LoginAsked(window, remote);
        asked.KeyTextInput(StandInGitRemote.User);
        Ui.Press(asked, "TAB");
        asked.KeyTextInput(StandInGitRemote.Password);
        Ui.Press(asked, "ENTER");
        Ui.Landed(() => window.Status == "Pushed main to origin/main, which it tracks from now on", "the push once signed in");
        Assert.Equal(Git("rev-parse", "HEAD").Trim(), TestGit.Run(remote.Repository, "rev-parse", "main").Trim());
        Assert.True(remote.SignedIn > 0, "The remote heard no request with the login typed");
        Assert.False(Ui.IdeLog().Contains(StandInGitRemote.Password, StringComparison.Ordinal), "The password typed for git is in the IDE's log");
    }

    /// <summary>The window's question for the login a remote asks for, once it shows, held to the dialogs' rule.</summary>
    private static GitQuestionDialog LoginAsked(MainWindow window, StandInGitRemote remote)
    {
        Ui.PumpUntil(() => window.GitQuestion is { IsVisible: true }, $"the window to ask for the login {remote.Url} asks for");
        GitQuestionDialog asked = DialogButtonsTests.Check(window.GitQuestion!);
        Assert.Equal($"Sign in to {remote.Place}", asked.Title);
        return asked;
    }

    /// <summary>A branch rewritten since it was pushed (amended, as a rebase rewrites it) is refused a plain Push, the Push
    /// dialog listing what it sends and saying so; Force Push asks first, leaving the remote as it was when declined, and
    /// replaces the remote's branch once agreed, with a lease: a commit someone else pushed there since it was last fetched
    /// is never replaced. Where the remote's branch has nothing the branch lacks, Force Push is greyed saying so.</summary>
    private void Force_push_replaces_a_rewritten_branch_on_the_remote_once_agreed_but_never_what_someone_pushed_since(SharedScope scope)
    {
        string served = TestFolders.Create("git-served-");
        TestGit.Run(served, "init", "-q", "--bare");
        Git("remote", "add", "origin", served);
        Git("push", "-q", "-u", "origin", "main");
        string pushed = Git("rev-parse", "HEAD").Trim();
        Git("commit", "-q", "--amend", "-m", "Rewritten");
        MainWindow window = OpenOrSwitch(scope);
        List<string> asked = [];
        bool agree = false;
        window.Confirm = (title, _, yes) =>
        {
            asked.Add($"{title}: {yes}");
            return Task.FromResult(agree);
        };

        PushDialog refused = PushAsked(window);
        Assert.Equal(["Rewritten"], refused.Sends.Select(c => c.Subject));
        Assert.Equal(
            [
                "Sends 1 commit to origin/main, as last fetched.",
                VcsWords.RemoteAhead(Passenger.Core.Words.Verbatim("origin/main"), 1, Passenger.Core.Words.Verbatim("main"), others: 0).Shown,
                "main keeps tracking origin/main.",
            ], refused.WhatItDoes);
        Assert.True(refused.ForceButton.IsEnabled, "Force Push is greyed where origin/main has a commit main lacks");
        // The person's own commit, amended: it can be brought back in, but that is no default (#3602).
        Assert.True(Ui.WordsOf(refused.PushButton) == VcsWords.UpdateAndPushButton.Shown && !refused.PushButton.IsDefault && refused.Replaces.Count == 1,
            $"Over one's own amended commit the dialog offers {Ui.WordsOf(refused.PushButton)}, {(refused.PushButton.IsDefault ? "the default" : "no default")}, listing {refused.Replaces.Count} to replace");
        Ui.ClickButton(refused, "Cancel");

        Ui.ClickButton(PushAsked(window), "Force Push");
        Ui.Settle();
        Assert.Equal(["Force Push: Force Push"], asked);
        Assert.Equal(pushed, TestGit.Run(served, "rev-parse", "main").Trim());

        agree = true;
        Ui.ClickButton(PushAsked(window), "Force Push");
        Ui.Landed(() => window.Status == "Force pushed main to origin/main", "the force push once agreed");
        Assert.Equal(Git("rev-parse", "HEAD").Trim(), TestGit.Run(served, "rev-parse", "main").Trim());
        PushDialog even = PushAsked(window);
        Assert.False(even.ForceButton.IsEnabled, "Force Push is offered where origin/main has nothing main lacks");
        Assert.Equal("origin/main has no commit main lacks, as last fetched: Push sends it", Ui.WordsOf(even.ForceButton, ToolTip.TipProperty));
        Ui.ClickButton(even, "Cancel");

        string elsewhere = TestFolders.Create("git-elsewhere-");
        TestGit.Run(elsewhere, "clone", "-q", "-b", "main", served, ".");
        TestGit.Author(elsewhere);
        TestGit.Run(elsewhere, "commit", "-q", "--allow-empty", "--author", "Bo <bo@example.com>", "-m", "Theirs");
        TestGit.Run(elsewhere, "push", "-q", "origin", "main");
        string theirs = TestGit.Run(elsewhere, "rev-parse", "HEAD").Trim();
        Git("commit", "-q", "--amend", "-m", "Rewritten again");
        Ui.ClickButton(PushAsked(window), "Force Push");
        string newer = VcsWords.RemoteHasNewer(Passenger.Core.Words.Verbatim("origin/main"), 2).Shown;
        Ui.Landed(() => window.Status == newer, "the force push refused by its lease, saying what the remote has");
        Assert.Equal(theirs, TestGit.Run(served, "rev-parse", "main").Trim());
        Assert.True(window.StatusPlace is not null, "A push refused for commits on the remote leads nowhere, where Update brings them in");

        // Fetched as it was refused, somebody else's commit is listed with who made it, and bringing it in is the default.
        Git("reset", "-q", "--hard", "origin/main~1");
        Git("commit", "-q", "--allow-empty", "-m", "Mine");
        PushDialog behind = PushAsked(window);
        Assert.True(behind.Replaces is [{ Subject: "Theirs", Author: "Bo" }] && Ui.WordsOf(behind.PushButton) == VcsWords.UpdateAndPushButton.Shown && behind.PushButton.IsDefault,
            $"With somebody else's commit there the dialog lists [{string.Join(", ", behind.Replaces.Select(c => $"{c.Subject} by {c.Author}"))}] and offers {Ui.WordsOf(behind.PushButton)}");
        Git("config", "pull.rebase", "false");
        Ui.Press(behind, "ENTER");
        Ui.Landed(() => TestGit.Run(served, "rev-parse", "main").Trim() == Git("rev-parse", "HEAD").Trim(), "the branch updated, then pushed");
        Assert.Contains("Theirs", Git("log", "--format=%s"), StringComparison.Ordinal);

        // Amend of a commit pushed already warns of the force push it means, and no longer once the last commit is another (#3600).
        window.Perform(AppActions.Commit);
        Ui.Settle();
        CommitView commit = window.CommitView;
        Assert.Null(commit.AmendsPushed);
        commit.Amend = true;
        Ui.WaitFor(() => commit.AmendsPushed is not null, "the warning that the commit Amend changes is pushed");
        Assert.Equal(ToolWindowWords.AmendsPushed(Passenger.Core.Words.Verbatim("origin/main")).Shown, commit.AmendsPushed);
        Assert.True(commit.GetVisualDescendants().OfType<Button>().Any(b => b.Classes.Contains(StyleClasses.Primary) && b.IsEffectivelyVisible && b.Content as string == ToolWindowWords.Amend.Shown),
            "With Amend ticked the button that changes the last commit still says Commit");
        Git("commit", "-q", "--allow-empty", "-m", "Not pushed");
        Task read = window.Vcs.RefreshAsync();
        Ui.WaitFor(() => read.IsCompleted && commit.AmendsPushed is null, "the warning gone once the last commit is one no remote has");
        commit.Amend = false;
    }

    /// <summary>The Push dialog Push… opened, once it shows, held to the dialogs' rule.</summary>
    private static PushDialog PushAsked(MainWindow window)
    {
        Assert.True(window.Perform(AppActions.Push), window.Status);
        Ui.PumpUntil(() => window.PushWindow is { IsVisible: true }, "the Push dialog to show");
        PushDialog asked = DialogButtonsTests.Check(DialogButtonsTests.Keyed(window.PushWindow!));
        Assert.Equal($"Push {window.Vcs.Branch}", asked.Title);
        return asked;
    }

    /// <summary>Push of a branch that tracks none goes to the repository's only remote whatever its name, the branch tracking
    /// it there from then on; with several remotes the Push dialog asks which, and pushes to the one chosen.</summary>
    private void Push_of_a_new_branch_goes_to_the_only_remote_whatever_its_name_and_asks_which_of_several(SharedScope scope)
    {
        string upstream = TestFolders.Create("git-upstream-");
        string other = TestFolders.Create("git-other-");
        TestGit.Run(upstream, "init", "-q", "--bare");
        TestGit.Run(other, "init", "-q", "--bare");
        Git("switch", "-q", "-c", "feature");
        MainWindow window = OpenOrSwitch(scope);
        Assert.Equal("feature", window.Vcs.Branch);

        // With no remote yet nothing in the dialog clears the way, so it says why from the first.
        PushDialog none = PushAsked(window);
        Assert.Equal("The repository has no remote: Manage Remotes…, in the Git menu, adds one", none.Problem);
        Assert.False(none.PushButton.IsEnabled || none.TrackBox.IsEnabled, "Push or its track box was offered with no remote to push to");
        none.Close();
        Ui.PumpUntil(() => window.PushWindow is null, "the Push dialog to close");
        // Nor does Commit and Push commit with nowhere to push: the two go together or not at all.
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        Ui.WaitFor(() => window.Vcs.Changes.Count == 1, "Shop.cs changed");
        string head = Git("rev-parse", "HEAD");
        CommitResult nowhere = Ui.Landed(window.Vcs.CommitAsync([.. window.Vcs.Changes], "Pushed nowhere", amend: false, push: true), "Commit and Push with no remote");
        Assert.Equal((false, "No remote to push feature to: the repository has none"), (nowhere.Commit.Succeeded, nowhere.Commit.Said.English));
        Assert.True(Git("rev-parse", "HEAD") == head, "Commit and Push committed with no remote to push to");
        Git("checkout", "--", "Shop.cs");
        Git("remote", "add", "upstream", upstream);

        PushDialog first = PushAsked(window);
        Assert.Equal("upstream", first.RemoteBox.SelectedItem);
        Assert.Equal(Git("log", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries), first.Sends.Select(c => c.Subject));
        Assert.True(first.GetVisualDescendants().OfType<TextBlock>().Single(words => words.Text == first.Sends[0].Short).Classes.Contains(StyleClasses.Code),
            "A commit a push sends shows its hash otherwise than every list of commits, in the code's font");
        Assert.False(first.ForceButton.IsEnabled, "Force Push is offered where upstream has no branch feature to replace");
        Ui.ClickButton(first, "Push");
        Ui.Landed(() => window.Status == "Pushed feature to upstream/feature, which it tracks from now on", "the push to the only remote, upstream");
        Assert.Equal(Git("rev-parse", "feature").Trim(), TestGit.Run(upstream, "rev-parse", "feature").Trim());
        Assert.Equal("upstream/feature", Git("rev-parse", "--abbrev-ref", "feature@{upstream}").Trim());

        Git("remote", "add", "other", other);
        Git("switch", "-q", "-c", "second");
        Ui.WaitFor(() => window.Vcs.Branch == "second", "the window to follow the checkout of second");
        PushDialog choosing = PushAsked(window);
        Assert.Equal(["other", "upstream"], choosing.RemoteBox.Items);
        Assert.Equal("other", choosing.RemoteBox.SelectedItem);
        choosing.RemoteBox.SelectedItem = "upstream";
        Ui.Landed(() => choosing.WhatItDoes[0] == "Makes the branch second on upstream at second's commit, which upstream has already.", "what a push to upstream does");
        choosing.RemoteBox.SelectedItem = "other";
        Ui.Landed(() => choosing.Sends.Count > 0, "what a push to other sends");
        Ui.ClickButton(choosing, "Push");
        Ui.Landed(() => window.Status == "Pushed second to other/second, which it tracks from now on", "the push to the remote chosen, other");
        Assert.Equal(Git("rev-parse", "second").Trim(), TestGit.Run(other, "rev-parse", "second").Trim());
        Assert.Equal("other/second", Git("rev-parse", "--abbrev-ref", "second@{upstream}").Trim());
    }

    /// <summary>Manage Remotes… adds a remote and fetches it, Push to… sends a branch that tracks origin to it, saying first
    /// which commits it sends and that the branch keeps tracking origin, Edit Remote… renames it and gives it another URL,
    /// and Remove Remote… asks first, naming the branch that goes: each as its dialog's preview said, in its words and git's.
    /// A URL holding a token shows masked in the list, the preview, git's words and the status bar, and an edit leaving its
    /// masked box alone keeps the URL whole; a remote never fetched is listed in the branches panel with its menu.</summary>
    private void Remotes_are_added_pushed_to_renamed_repointed_and_removed_as_their_dialogs_said_a_token_in_a_url_masked(SharedScope scope)
    {
        string origin = TestFolders.Create("git-origin-");
        string backup = TestFolders.Create("git-backup-");
        string moved = TestFolders.Create("git-moved-");
        foreach (string bare in (string[])[origin, backup, moved])
        {
            TestGit.Run(bare, "init", "-q", "--bare", "-b", "main");
        }
        Git("remote", "add", "origin", origin);
        Git("push", "-q", "-u", "origin", "main");
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        string first = GitHashes.Short(Git("rev-parse", "HEAD~1").Trim());
        string twice = GitHashes.Short(Git("rev-parse", "HEAD").Trim());
        MainWindow window = OpenOrSwitch(scope);
        List<string> said = [];
        using IDisposable following = Ui.FollowStatus(window, said);

        Assert.True(window.Perform(AppActions.ManageRemotes), window.Status);
        Ui.WaitFor(() => window.RemotesWindow is { IsVisible: true }, "the Remotes dialog");
        RemotesDialog remotes = DialogButtonsTests.Check(window.RemotesWindow!);
        Ui.Landed(() => remotes.Rows.Count == 1, "the remotes listed");
        Assert.Equal((string[])["origin"], remotes.Rows.Select(r => r.Name));
        Ui.Click(remotes.AddButton);
        Ui.WaitFor(() => window.RemoteWindow is { IsVisible: true }, "the Add Remote dialog");
        RemoteDialog adding = DialogButtonsTests.Check(window.RemoteWindow!);
        Assert.Equal(string.Empty, adding.NameBox.Text);
        Ui.Settle();
        Assert.True(adding.Problem.Length == 0, $"Add Remote said why it will not save before anything was typed: {adding.Problem}");
        adding.KeyTextInput("backup");
        Ui.Click(adding.UrlBox);
        adding.KeyTextInput(backup);
        Ui.Settle();
        Assert.Equal(
            [
                $"Adds the remote backup, which this repository fetches from and pushes to at {backup}.",
                $"Fetches its branches now: they come under {PlacePath.Of("Remote", "backup").English} in the Git log's branches, and nothing of yours changes.",
            ], adding.WhatItDoes);
        Assert.Equal($"git remote add backup {backup}\ngit fetch backup", adding.GitWords);
        Ui.Click(adding.SaveButton);
        Ui.Landed(() => window.RemoteWindow is null && !window.Vcs.IsBusy && remotes.Rows.Count == 2, "the remote added, fetched and listed");
        Assert.Contains($"Added the remote backup, at {backup} and fetched its branches", said);
        Assert.Equal(backup, Git("remote", "get-url", "backup").Trim());

        Assert.True(window.Perform(AppActions.PushTo), window.Status);
        Ui.WaitFor(() => window.PushWindow is { IsVisible: true }, "the Push dialog");
        PushDialog pushing = DialogButtonsTests.Check(window.PushWindow!);
        Assert.Equal("backup", pushing.RemoteBox.SelectedItem);
        Ui.Landed(() => pushing.GitWords.Length > 0, "what a push to backup sends");
        Assert.Equal(
            [
                "Makes the branch main on backup, sending 2 commits it lacks, as last fetched.",
                "main keeps tracking origin/main.",
            ], pushing.WhatItDoes);
        Assert.Equal([$"{twice} Twice", $"{first} First"], pushing.Sends.Select(c => $"{c.Short} {c.Subject}"));
        Assert.False(pushing.ForceButton.IsEnabled, "Force Push is offered where backup has no branch main to replace");
        Assert.Equal("git push backup main", pushing.GitWords);
        Ui.Click(pushing.PushButton);
        Ui.Landed(() => window.PushWindow is null && !window.Vcs.IsBusy, "the push to backup");
        Assert.Contains("Pushed main to backup/main", said);
        Assert.Equal(Git("rev-parse", "main").Trim(), TestGit.Run(backup, "rev-parse", "main").Trim());
        Assert.Equal("origin/main", Git("rev-parse", "--abbrev-ref", "main@{upstream}").Trim());

        Ui.Landed(() => remotes.Rows.Count == 2, "the remotes read again");
        remotes.Chosen = remotes.Rows.Single(r => r.Name == "backup");
        Ui.Click(remotes.EditButton);
        Ui.WaitFor(() => window.RemoteWindow is { IsVisible: true }, "the Edit Remote dialog");
        RemoteDialog editing = DialogButtonsTests.Check(window.RemoteWindow!);
        Assert.Equal("backup", editing.NameBox.Text);
        editing.NameBox.SelectAll();
        editing.KeyTextInput("mirror");
        Ui.Click(editing.UrlBox);
        editing.UrlBox.SelectAll();
        editing.KeyTextInput(moved);
        Ui.Settle();
        Assert.Equal(
            [
                "Renames backup to mirror: its 1 branch here becomes mirror/….",
                $"Fetches from and pushes to {moved} from now on, in place of {backup}; its branches here stay as last fetched until it is fetched again.",
                "The repository it names is not changed.",
            ], editing.WhatItDoes);
        Assert.Equal($"git remote rename backup mirror\ngit remote set-url mirror {moved}", editing.GitWords);
        Ui.Click(editing.SaveButton);
        Ui.Landed(() => window.RemoteWindow is null && !window.Vcs.IsBusy, "the remote renamed and given its new URL");
        Assert.Contains($"Renamed the remote backup to mirror, its branches here and those tracking them following; it fetches from and pushes to {moved} now", said);
        Assert.Equal(moved, Git("remote", "get-url", "mirror").Trim());
        Git("rev-parse", "--verify", "-q", "refs/remotes/mirror/main");

        const string Token = "s3cret-token";
        string url = $"https://alice:{Token}@example.invalid/shop.git";
        Ui.Click(remotes.AddButton);
        Ui.WaitFor(() => window.RemoteWindow is { IsVisible: true }, "the Add Remote dialog again");
        RemoteDialog secret = DialogButtonsTests.Check(window.RemoteWindow!);
        secret.KeyTextInput("hosted");
        Ui.Click(secret.UrlBox);
        secret.KeyTextInput(url);
        secret.ThenBox.SelectedIndex = 1;
        Ui.Settle();
        Assert.DoesNotContain(Token, string.Join('\n', [.. secret.WhatItDoes, secret.GitWords]));
        Assert.Equal("git remote add hosted https://alice:••••••@example.invalid/shop.git", secret.GitWords);
        Ui.Click(secret.SaveButton);
        Ui.Landed(() => window.RemoteWindow is null && !window.Vcs.IsBusy && remotes.Rows.Count == 3, "the remote with a token added and listed");
        Assert.Equal(url, Git("remote", "get-url", "hosted").Trim());
        Assert.DoesNotContain(said, s => s.Contains(Token, StringComparison.Ordinal));
        Assert.Equal("https://alice:••••••@example.invalid/shop.git", RemotesDialog.Said(remotes.Rows.Single(r => r.Name == "hosted")));
        remotes.Chosen = remotes.Rows.Single(r => r.Name == "hosted");
        Ui.Click(remotes.EditButton);
        Ui.WaitFor(() => window.RemoteWindow is { IsVisible: true }, "the Edit Remote dialog of the URL with a token");
        RemoteDialog masked = DialogButtonsTests.Check(window.RemoteWindow!);
        Assert.Equal("https://alice:••••••@example.invalid/shop.git", masked.UrlBox.Text);
        masked.KeyTextInput("server");
        Ui.Settle();
        Assert.Equal("git remote rename hosted server", masked.GitWords);
        Ui.Click(masked.SaveButton);
        Ui.Landed(() => window.RemoteWindow is null && !window.Vcs.IsBusy, "the remote with a token renamed");
        Assert.Equal(url, Git("remote", "get-url", "server").Trim());

        window.Perform(AppActions.ShowGit);
        BranchesPanel panel = window.GitBranches;
        Ui.Landed(() => panel.Rows.Any(r => r.Title == "server"), "the remote never fetched in the branches panel");
        Assert.Equal(["Fetch", "Edit Remote…", "Remove Remote…"], panel.RemoteMenu("server").OfType<MenuItem>().Select(i => i.Header as string));

        List<string> asked = [];
        window.Confirm = (title, text, _) =>
        {
            asked.Add($"{title}: {text}");
            return Task.FromResult(true);
        };
        Ui.Landed(() => remotes.Rows.Any(r => r.Name == "mirror"), "the remotes read again after the rename");
        remotes.Chosen = remotes.Rows.Single(r => r.Name == "mirror");
        // Delete on its row, as Remove Remote… does.
        ListKeys.Hold(remotes.GetVisualDescendants().OfType<ListBox>().Single());
        Ui.Press(remotes, "DELETE");
        Ui.Landed(() => !window.Vcs.IsBusy && remotes.Rows.All(r => r.Name != "mirror"), "the remote removed and the list read again");
        Assert.Equal([$"Remove Remote: Remove the remote mirror? Its 1 branch here goes with it. The repository at {moved} keeps everything: "
            + "adding the remote again and fetching brings its branches back."], asked);
        Assert.Contains("Removed the remote mirror and its branches here: the repository it named keeps everything", said);
        Assert.Equal(["origin", "server"], Git("remote").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        remotes.Close();
        Ui.Settle();
        ListBox rows = panel.GetVisualDescendants().OfType<ListBox>().Single();
        Ui.Click(Ui.Row(rows, panel.Rows.Single(r => r.Title == "server")));
        Ui.Press(window, "DELETE");
        Ui.Landed(() => !window.Vcs.IsBusy && panel.Rows.All(r => r.Title != "server"), "the remote removed by Delete on its row in the branches panel");
        Assert.True(asked.Count == 2, $"Delete on a remote in the branches panel removed it asking [{string.Join("; ", asked.Skip(1))}]");
    }

    /// <summary>Update Project is one of Git's changes to the tree: a checkout asked for while its pull waits on the remote
    /// (as the branches' Checkout asks) is refused as Git still busy, leaving the branch where it was, and the update lands.</summary>
    private void A_checkout_asked_for_while_update_project_pulls_is_refused_as_git_busy_and_the_update_lands(SharedScope scope)
    {
        string clone = TestFolders.Create("git-clone-");
        Git("clone", "-q", "-c", "core.autocrlf=false", folder, clone);
        TestGit.Run(clone, "branch", "feature");
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Long");
        // The remote's side of the pull waits for go, a minute at most, so the update is surely under way while the test acts.
        string pulling = Path.Combine(clone, ".git", "pulling");
        string go = Path.Combine(clone, ".git", "go");
        TestGit.Run(clone, "config", "remote.origin.uploadpack",
            $"touch '{Unix(pulling)}'; i=0; while [ ! -f '{Unix(go)}' ] && [ $i -lt 600 ]; do sleep 0.1; i=$((i + 1)); done; git-upload-pack");

        MainWindow window = OpenOrSwitchFolder(scope, clone, openShop: true);
        List<string> said = [];
        using IDisposable following = Ui.FollowStatus(window, said);
        window.Perform(AppActions.UpdateProject);
        VcsOutcome checkout;
        try
        {
            Ui.PumpUntil(() => File.Exists(pulling), "the update's pull to reach the remote");
            checkout = Ui.AwaitPumped(window.Vcs.CheckoutAsync("feature"), "the checkout asked for during the update");
        }
        finally
        {
            File.WriteAllText(go, string.Empty);
        }
        Assert.True(checkout is { Succeeded: false, Message: "Git is still busy with the last change" },
            $"A checkout asked for while Update Project pulled was answered: {checkout.Message}");
        Assert.Contains("Git is still busy with the last change", said);
        Ui.Landed(() => Text(window).Contains("long count", StringComparison.Ordinal), "the upstream's change in the open file");
        Ui.Landed(() => window.Status?.StartsWith("Updated", StringComparison.Ordinal) == true, "the update's end in the status bar");
        Assert.Equal("main", TestGit.Run(clone, "branch", "--show-current").Trim());
    }

    private void Annotations_name_each_lines_commit_mark_a_typed_line_and_a_click_chooses_the_commit(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        string twice = Git("rev-parse", "HEAD").Trim();
        string first = Git("rev-parse", "HEAD~1").Trim();
        MainWindow window = OpenOrSwitch(scope);
        Passenger.App.Workspace.OpenDocument shop = window.EditorArea.Active!;
        Task annotating = window.ToggleAnnotationsAsync(shop);
        Ui.Landed(() => annotating.IsCompleted, "the blame");
        IReadOnlyList<BlameLine> blame = window.Vcs.BlameOf(shop)!;
        Assert.Equal(first, blame[0].Hash);
        Assert.Equal(twice, blame[4].Hash);
        Assert.Equal("Twice", blame[4].Summary);
        // A block is named at its first line only, by the day its commit was made where the person is.
        Assert.StartsWith(Git("log", "-1", "--format=%ad", "--date=format-local:%Y-%m-%d", first).Trim(), shop.GutterAnnotations[0], StringComparison.Ordinal);
        Assert.Null(shop.GutterAnnotations[1]);
        Assert.NotNull(shop.GutterAnnotations[4]);
        Assert.True(window.EditorArea.CodeEditor.IsOnGutterColumn(window.EditorArea.CodeEditor.Gutter!.Blame, new Point(4, 4)));

        window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(0, 0, "// new\n")]);
        Ui.Landed(() => window.Vcs.BlameOf(shop) is { Count: > 0 } now && !now[0].IsCommitted, "the typed line blamed");
        Assert.Equal("Not committed yet", shop.GutterAnnotations[0]);

        CodeEditor editor = window.EditorArea.CodeEditor;
        // The signposts' authors read the blame Annotate shows: the field's newest commit, the first, chosen by a press on it.
        Ui.WaitFor(() => editor.RowsAbove.Count == 3 && editor.RowsAbove[1].Words[^1].Text == "Passenger Tests",
            () => $"the field's signpost naming its author: {string.Join(", ", editor.RowsAbove.SelectMany(r => r.Words).Select(w => w.Text))}");
        Ui.Click(editor, editor.RowAbovePoint(3, 0, editor.RowsAbove[1].Words.Count - 1)!.Value, settle: false);
        Ui.Landed(() => window.GitLog.Selected?.Hash == first, "the field's newest commit chosen in the log from its signpost");
        Ui.Click(editor, new Point(10, editor.PointOf(editor.Document.Snapshot.GetLineStart(5)).Y + (editor.LineHeight / 2)), settle: false);
        Ui.Landed(() => window.GitLog.Selected?.Hash == twice, "the commit chosen in the log");
        Ui.RightClick(editor, editor.RowAbovePoint(3, 0, editor.RowsAbove[1].Words.Count - 1));
        Ui.Choose(window.OpenContextMenu, Passenger.App.CSharp.AssistWords.SignpostShowCommit.Shown);
        Ui.Landed(() => window.GitLog.Selected?.Hash == first, "the field's newest commit chosen in the log from its signpost's menu");

        Func<ActionContext, bool> annotated = window.Actions[AppActions.Annotate]!.IsChecked!;
        Assert.True(annotated(window.Actions.Context()), "Annotate stands unchecked in the menus with its annotations on");
        Task closing = window.ToggleAnnotationsAsync(shop);
        Ui.Landed(() => closing.IsCompleted, "the annotations closed");
        Assert.Empty(shop.GutterAnnotations);
        Assert.False(annotated(window.Actions.Context()), "Annotate stands checked with its annotations closed");
        Assert.False(editor.IsOnGutterColumn(editor.Gutter!.Blame, new Point(4, 4)));

        // Names drawn wider than the code's cells or cut at a whole character, inside the ground at two sizes, measured once each.
        (string Author, string Shown)[] authors =
        [
            ("张三李四", "张三李四"),
            ("赵钱孙李周吴郑王冯陈褚卫蒋沈", "赵钱孙李周吴郑王冯陈褚卫蒋沈"),
            ("Anna 🦊🦊🦊🦊🦊", "Anna 🦊🦊🦊🦊…"),
            ("Bartholomew-Christopher Featherstonehaugh", "Bartholomew-C…"),
        ];
        string named = Path.Combine(folder, "Named.cs");
        for (int i = 0; i < authors.Length; i++)
        {
            File.AppendAllText(named, $"// by {i}\n");
            Git("add", "Named.cs");
            Git("-c", $"user.name={authors[i].Author}", "commit", "-q", "-m", $"By {i}");
        }
        window.OpenFile(named);
        Passenger.App.Workspace.OpenDocument byNames = window.EditorArea.Active!;
        Task naming = window.ToggleAnnotationsAsync(byNames);
        Ui.Landed(() => naming.IsCompleted && byNames.GutterAnnotations.Count == authors.Length, "the names' blame");
        string[] said = [.. byNames.GutterAnnotations.Select(l => l ?? string.Empty)];
        Assert.True(said.Select((label, i) => label.EndsWith($" {authors[i].Shown}", StringComparison.Ordinal)).All(ends => ends),
            $"The names' annotations read {string.Join(" | ", said)}, where they end {string.Join(" | ", authors.Select(a => a.Shown))}");
        editor = window.EditorArea.CodeEditor;
        InsideTheGround("At the code size");
        long measured = editor.GutterLabelsMeasured;
        try
        {
            window.ApplySettings(window.Settings with { EditorFontSize = 21 });
            Ui.Settle();
            InsideTheGround("At 21");
            Assert.True(editor.GutterLabelsMeasured - measured == authors.Length,
                $"At 21 the annotations' column laid out {editor.GutterLabelsMeasured - measured} labels to measure them, where it shows {authors.Length}");
        }
        finally
        {
            window.ApplySettings(window.Settings with { EditorFontSize = null });
        }

        void InsideTheGround(string size)
        {
            Ui.Settle();
            (double _, double width) = editor.StripOf(editor.Gutter!.Blame);
            foreach (string label in said)
            {
                double drawn = editor.GutterLabel(label, TokenKeys.Editor_LineNumber, 1, false).WidthIncludingTrailingWhitespace;
                Assert.True(Gaps.Normal + drawn <= width - Gaps.Small,
                    $"{size} '{label}' draws {drawn:F1} wide from {Gaps.Normal} into its column's ground of {width - Gaps.Small:F1}: it runs over the line numbers");
            }
        }
    }

    /// <summary>Annotate in a repository whose hashes are SHA-256's 64 hex digits names each line by its commit, as in one
    /// of SHA-1's 40.</summary>
    private void Annotations_name_each_lines_commit_in_a_sha256_repository()
    {
        string tree = TestFolders.Create("git-sha256-");
        try
        {
            File.WriteAllText(Path.Combine(tree, "Shop.cs"), Original);
            TestGit.Run(tree, "init", "-q", "-b", "main", "--object-format=sha256");
            TestGit.Author(tree);
            TestGit.Run(tree, "config", "core.autocrlf", "false");
            TestGit.Run(tree, "add", "-A");
            TestGit.Run(tree, "commit", "-q", "-m", "First");
            File.WriteAllText(Path.Combine(tree, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
            TestGit.Run(tree, "commit", "-q", "-am", "Twice");
            string twice = TestGit.Run(tree, "rev-parse", "HEAD").Trim();
            string first = TestGit.Run(tree, "rev-parse", "HEAD~1").Trim();
            Assert.Equal(64, twice.Length);

            MainWindow window = Ui.OpenFolder(tree, languageServer: false);
            window.OpenFile(Path.Combine(tree, "Shop.cs"));
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument shop = window.EditorArea.Active!;
            Task annotating = window.ToggleAnnotationsAsync(shop);
            Ui.Landed(() => annotating.IsCompleted, "the blame");
            IReadOnlyList<BlameLine> blame = window.Vcs.BlameOf(shop) ?? [];
            Assert.True(blame.Count == 6, $"Annotate blamed {blame.Count} lines of the SHA-256 repository's 6: {window.Status}");
            Assert.Equal(first, blame[0].Hash);
            Assert.Equal(twice, blame[4].Hash);
            Assert.Equal("Twice", blame[4].Summary);
            Assert.NotNull(shop.GutterAnnotations[0]);
            Assert.NotNull(shop.GutterAnnotations[4]);
            window.Close();
        }
        finally
        {
            TestFolders.Delete(tree);
        }
    }

    private static Avalonia.Media.Color Modified() =>
        Avalonia.Controls.ResourceNodeExtensions.TryFindResource(Avalonia.Application.Current!, TokenKeys.Vcs_Modified, Avalonia.Styling.ThemeVariant.Dark, out object? brush) && brush is Avalonia.Media.ISolidColorBrush solid
            ? solid.Color
            : throw new InvalidOperationException("The theme has no modified bar's colour");

    private void Stashing_puts_every_change_away_unsaved_and_new_files_too_and_unstashing_brings_them_back(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        Assert.Equal("main", window.Vcs.Branch);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        string notes = Path.Combine(folder, "Notes.txt");
        File.WriteAllText(notes, "a new file\n");

        NamePopup stash = window.ShowStash()!;
        Ui.Settle();
        stash.Text = "Half-done count";
        Task stashing = stash.SubmitAsync();
        Ui.Landed(() => stashing.IsCompleted, "the stash made");
        Ui.Landed(() => Text(window) == Original, $"the file back as the commit has it ({window.Status})");
        Assert.False(File.Exists(notes));
        Assert.False(window.EditorArea.Active!.IsModified);
        Assert.Contains("Half-done count", Git("stash", "list"), StringComparison.Ordinal);

        Task<UnstashPopup?> showing = window.ShowUnstashAsync();
        UnstashPopup unstash = Ui.Landed(showing, "the stashes")!;
        Assert.Contains("Half-done count", Assert.Single(unstash.Stashes).Message, StringComparison.Ordinal);
        Task popping = unstash.PopAsync();
        Ui.Landed(() => popping.IsCompleted && Text(window).Contains("long int count", StringComparison.Ordinal), "the change back in the open file");
        Assert.True(File.Exists(notes));
        Assert.Empty(Git("stash", "list"));
        Assert.False(window.IsPopupOpen);
    }

    /// <summary>Stash Changes with nothing changed makes no stash and says so, in its popup and the status bar, where git
    /// says nothing failed.</summary>
    private void Stash_changes_with_nothing_to_stash_is_refused_saying_so(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        NamePopup stash = window.ShowStash()!;
        Ui.Settle();
        stash.Text = "Nothing at all";
        Task stashing = stash.SubmitAsync();
        Ui.Landed(() => stashing.IsCompleted, "the stash's answer");
        Assert.Equal("No local changes to save", stash.Problem);
        Assert.Equal("No local changes to save", window.Status);
        Assert.Empty(Stashes());
    }

    private void Backspace_in_unstash_changes_keeps_every_stash_and_delete_asks_before_dropping_the_chosen_one_once(SharedScope scope)
    {
        File.AppendAllText(Path.Combine(folder, "Shop.cs"), "// older\n");
        Git("stash", "push", "-m", "Older");
        File.AppendAllText(Path.Combine(folder, "Shop.cs"), "// newer\n");
        Git("stash", "push", "-m", "Newer");
        MainWindow window = OpenOrSwitch(scope);
        Assert.Equal("main", window.Vcs.Branch);
        List<string> asked = [];
        bool agree = false;
        window.Confirm = (title, text, yes) =>
        {
            asked.Add($"{title} {text}");
            return Task.FromResult(agree);
        };
        Task<UnstashPopup?> showing = window.ShowUnstashAsync();
        UnstashPopup unstash = Ui.Landed(showing, "the stashes")!;
        Assert.Equal(2, unstash.Stashes.Count);
        Ui.Settle();
        Assert.True(window.FocusManager?.GetFocusedElement() is Avalonia.Controls.ListBoxItem { DataContext: StashInfo { Index: 0 } },
            $"Unstash Changes opened with {window.FocusManager?.GetFocusedElement()?.GetType().Name} taking the keys, not the newest stash's row");

        // Backspace, the key a Mac labels delete, does nothing at all.
        Ui.Press(window, "BACK_SPACE");
        Ui.Landed(() => !window.Vcs.IsBusy, "the end of whatever Backspace began");
        Assert.True(Stashes().Length == 2, $"Backspace in Unstash Changes dropped a stash, leaving [{string.Join(", ", Stashes())}]");
        Assert.Empty(asked);
        Assert.True(window.IsPopupOpen, "Backspace closed Unstash Changes");

        // The keymap's Delete, its last key (⌘⌫ on a Mac), asks to drop the stash chosen, as Drop's tip names it.
        IReadOnlyList<Shortcut> deletes = AppActions.Keymap().ShortcutsFor(EditorActions.Delete);
        Ui.Press(window, deletes[^1].First.Notation());
        Ui.Landed(() => !window.Vcs.IsBusy, "the end of whatever Delete began");
        Assert.Equal(2, Stashes().Length);
        string question = Assert.Single(asked);
        Assert.True(question.Contains("stash@{0}", StringComparison.Ordinal) && question.Contains("Newer", StringComparison.Ordinal), $"Drop asked \"{question}\"");
        Assert.True(window.IsPopupOpen, "Answering no to the drop closed Unstash Changes");

        agree = true;
        Avalonia.Controls.Button[] buttons = [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(unstash).OfType<Avalonia.Controls.Button>()];
        Assert.Equal("Drop Apply Pop", string.Join(' ', buttons.Select(b => Ui.WordsOf(b))));
        Assert.Equal($"Drop ({KeyWords.Of(deletes[0]).Shown})", ActionTips.Of(buttons[0]));
        window.KeyPress(Avalonia.Input.Key.Delete, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
        Assert.All(buttons, b => Assert.False(b.IsEnabled, $"{b.Content} could be pressed while a drop ran"));
        window.KeyPress(Avalonia.Input.Key.Delete, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
        // Raised, not clicked: a pointer never reaches a button that is off, and this checks its handler refuses too.
#pragma warning disable RS0030
        buttons[0].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
#pragma warning restore RS0030
        Assert.True(window.IsPopupOpen, "A second drop pressed while the first ran closed Unstash Changes before it ended");
        Ui.Landed(() => !window.IsPopupOpen, "the drop's end");
        Assert.Equal(2, asked.Count);
        Assert.Equal("On main: Older", Assert.Single(Stashes()));
        Assert.StartsWith("Dropped", window.Status, StringComparison.Ordinal);

        // Undo brings it back at once, as the question said, the keys left where the popup leaves them: with a file open, and with none (#3610).
        Undone("with a file open");
        Assert.True(window.EditorArea.CloseAll(), "The open files did not close");
        UnstashPopup more = Ui.Landed(window.ShowUnstashAsync(), "the stashes")!;
        Ui.Settle();
        Ui.Click(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(more).OfType<Avalonia.Controls.Button>().First());
        Ui.Landed(() => !window.IsPopupOpen && Stashes().Length == 1, "the newer stash dropped again");
        Undone("with none");

        void Undone(string where)
        {
            Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
            Ui.Landed(() => Stashes().Length == 2, $"the dropped stash brought back by Undo pressed at once {where}, the keys on {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}");
        }
    }

    /// <summary>Enter on a stash in Unstash Changes, and a double click, apply and drop nothing: the popup closes for a tab
    /// of the Git window listing the files the stash holds, a change and a file git did not track, each opening as the stash
    /// has it beside the working tree's, a second stash's in a tab of its own; Pop alone puts a stash back.</summary>
    private void Enter_or_a_double_click_on_a_stash_shows_its_files_beside_the_working_tree_and_pops_nothing(SharedScope scope)
    {
        string shop = Path.Combine(folder, "Shop.cs");
        string longer = Original.Replace("int count", "long count", StringComparison.Ordinal);
        File.WriteAllText(shop, Original + "// older\n");
        Git("stash", "push", "-m", "Older");
        File.WriteAllText(shop, longer);
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "a new file\n");
        Git("stash", "push", "--include-untracked", "-m", "Half-done count");
        MainWindow window = OpenOrSwitch(scope);

        UnstashPopup unstash = Ui.Landed(window.ShowUnstashAsync(), "the stashes")!;
        Ui.Settle();
        Ui.Press(window, "ENTER");
        Assert.False(window.IsPopupOpen, "Enter on a stash left Unstash Changes open");
        WorkingTreeDiffView files = Assert.IsType<WorkingTreeDiffView>(window.GitWindow.Shown);
        Ui.Landed(() => files.Files.Count == 2, $"the stash's files, where the tab lists [{string.Join(", ", files.Files.Select(f => f.Name))}]");
        Assert.Equal(["Log", "Compare stash@{0} and Working Tree"], window.GitWindow.Titles);
        Assert.Equal(["Notes.txt Unversioned", "Shop.cs Modified"], files.Files.Select(f => $"{f.Name} {f.Kind}"));
        Assert.True(Stashes() is ["On main: Half-done count", "On main: Older"] && File.ReadAllText(shop) == Original && !File.Exists(Path.Combine(folder, "Notes.txt")),
            $"Enter on a stash applied or dropped one, leaving [{string.Join(", ", Stashes())}] and Shop.cs as [{File.ReadAllText(shop)}]");

        foreach ((string name, string stashed, string now) in (ReadOnlySpan<(string, string, string)>)[("Shop.cs", longer, Original), ("Notes.txt", "a new file\n", "")])
        {
            Ui.Click(Ui.Row(files.List, files.RowOf(files.Files.Single(f => f.Name == name))));
            Ui.Press(window, "ENTER");
            IDiffHost diff = OpenDiffs.Landed(window, $"{name} as the stash has it beside the working tree's");
            DiffView view = OpenDiffs.ViewOf(diff);
            Assert.True(view.Left.Document.Snapshot.ToString() == stashed && view.Right.Document.Snapshot.ToString() == now,
                $"{name}'s diff with the stash showed [{view.Left.Document.Snapshot}] beside [{view.Right.Document.Snapshot}]; the status bar says \"{window.Status}\"");
            Assert.Equal($"{name}: stash@{{0}} and your version", OpenDiffs.TitleOf(diff));
            diff.Close();
            Ui.Settle();
        }

        // A double click on the older stash: its own tab, and still nothing applied or dropped.
        UnstashPopup again = Ui.Landed(window.ShowUnstashAsync(), "the stashes again")!;
        Ui.Settle();
        Ui.DoubleClick(Ui.Row(Find(again, again.Stashes), again.Stashes[1]));
        Assert.False(window.IsPopupOpen, "A double click on a stash left Unstash Changes open");
        WorkingTreeDiffView older = Assert.IsType<WorkingTreeDiffView>(window.GitWindow.Shown);
        Ui.Landed(() => older.Files.Count == 1, $"the older stash's files, where its tab lists [{string.Join(", ", older.Files.Select(f => f.Name))}]");
        Assert.Equal(["Log", "Compare stash@{0} and Working Tree", "Compare stash@{1} and Working Tree"], window.GitWindow.Titles);
        Assert.Equal(2, Stashes().Length);
        Assert.Equal(Original, File.ReadAllText(shop));
    }

    /// <summary>Unstash Changes acts on the stash chosen, by its commit: another program stashing while the list is open
    /// moves it down the list, and Drop and Pop still take that one, never the newer stash in its old place; one another
    /// program dropped meanwhile is refused, saying so.</summary>
    private void Unstash_changes_takes_the_stash_chosen_though_another_program_stashed_or_dropped_since_the_list_was_read(SharedScope scope)
    {
        string shop = Path.Combine(folder, "Shop.cs");
        File.AppendAllText(shop, "// older\n");
        Git("stash", "push", "-m", "Older");
        MainWindow window = OpenOrSwitch(scope);
        window.Confirm = (_, _, _) => Task.FromResult(true);

        UnstashPopup dropping = Ui.Landed(window.ShowUnstashAsync(), "the stashes")!;
        Assert.Equal("On main: Older", Assert.Single(dropping.Stashes).Message);
        File.AppendAllText(shop, "// newer\n");
        Git("stash", "push", "-m", "Newer");
        Task dropped = dropping.DropAsync();
        Ui.Landed(() => dropped.IsCompleted, "the drop");
        Assert.True(Stashes() is ["On main: Newer"], $"Drop of Older, after another program stashed Newer, left [{string.Join(", ", Stashes())}]");
        Assert.Equal("Dropped On main: Older", window.Status);

        UnstashPopup popping = Ui.Landed(window.ShowUnstashAsync(), "the stashes again")!;
        Assert.Equal("On main: Newer", Assert.Single(popping.Stashes).Message);
        File.AppendAllText(shop, "// newest\n");
        Git("stash", "push", "-m", "Newest");
        Task popped = popping.PopAsync();
        Ui.Landed(() => popped.IsCompleted, "the pop");
        Assert.True(Stashes() is ["On main: Newest"], $"Pop of Newer, after another program stashed Newest, left [{string.Join(", ", Stashes())}]");
        Assert.Equal(Original + "// newer\n", File.ReadAllText(shop));

        UnstashPopup gone = Ui.Landed(window.ShowUnstashAsync(), "the stashes once more")!;
        Git("stash", "drop");
        Task refused = gone.DropAsync();
        Ui.Landed(() => refused.IsCompleted, "the drop's refusal");
        Assert.Empty(Stashes());
        Assert.Equal("The stash \"On main: Newest\" is no longer in the list: it was popped or dropped since the list was read", window.Status);
    }

    /// <summary>Stash Changes leaves new files in place once its box for them is unticked and puts them away with it ticked;
    /// the Commit window's Stashes tab lists both, newest first, by message, branch and age, opens one to its files (its new
    /// file among them) and a file's diff beside what it was, says what Pop, Apply and Drop do with it in words and git's,
    /// applies one keeping it, pops the other dropping it, and drops the last once asked, whose Undo puts it back.</summary>
    private void The_commit_windows_stashes_list_each_stashs_files_and_diffs_then_apply_pop_and_drop_it_as_said_and_undo_brings_a_dropped_one_back(SharedScope scope)
    {
        string shop = Path.Combine(folder, "Shop.cs");
        string notes = Path.Combine(folder, "Notes.txt");
        MainWindow window = OpenOrSwitch(scope);
        window.EditorArea.CodeEditor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        File.WriteAllText(notes, "a new file\n");
        NamePopup stash = window.ShowStash()!;
        Ui.Settle();
        Assert.Equal(MainWindow.IncludeNewFiles.English, stash.Option!.Content);
        Assert.True(stash.Option.IsChecked, "Stash Changes offered to leave new files out to begin with");
        Ui.Click(stash.Option);
        stash.Text = "Count only";
        Task stashing = stash.SubmitAsync();
        Ui.Landed(() => stashing.IsCompleted && Text(window) == Original, $"the change stashed and the file as the commit has it ({window.Status})");
        Assert.True(File.Exists(notes), "Stash Changes with its new files' box unticked put Notes.txt away");
        stash = window.ShowStash()!;
        Ui.Settle();
        stash.Text = "Notes too";
        stashing = stash.SubmitAsync();
        Ui.Landed(() => stashing.IsCompleted && !File.Exists(notes), "the new file stashed");
        Assert.Equal(["On main: Notes too", "On main: Count only"], Stashes());

        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.Perform(AppActions.ShowCommit);
        CommitView view = window.CommitView;
        Ui.OpenTab(view.StashesTab);
        Assert.True(view.ShowsStashes, "The Stashes tab's click left the changes shown");
        StashesView stashes = view.Stashes;
        Ui.Landed(() => stashes.Stashes.Count == 2, "the stashes listed");
        Assert.Equal(["Notes too", "Count only"], stashes.Rows.Select(r => r.Said.Message));
        Assert.Equal("main", stashes.Rows[0].Said.Branch);
        Ui.Await(stashes.ChooseAsync(1, "Shop.cs"), "Count only's files");
        Assert.Equal(
            [
                "Pop puts the changes to Shop.cs back into your files and drops the stash; Apply puts them back and keeps it.",
                "Where your files changed the same lines since, git stops for the conflicts and the stash stays.",
                "Drop deletes it without putting anything back; Undo brings it back while git keeps its commit.",
            ], stashes.WhatItDoes);
        Assert.Equal("git stash pop stash@{1}\ngit stash apply stash@{1}\ngit stash drop stash@{1}", stashes.GitWords);
        stashes.FocusRows();
        Ui.Press(window, "ENTER");
        IDiffHost diff = OpenDiffs.Landed(window, "the stashed file's diff");
        Assert.Equal(Original, OpenDiffs.ViewOf(diff).Left.Document.Snapshot.ToString());
        Assert.Equal(Original.Replace("int count", "long int count", StringComparison.Ordinal), OpenDiffs.ViewOf(diff).Right.Document.Snapshot.ToString());
        diff.Close();
        Ui.Await(stashes.ChooseAsync(0, "Notes.txt"), "Notes too's files");
        Assert.StartsWith("Pop puts the new file Notes.txt back", stashes.WhatItDoes[0], StringComparison.Ordinal);

        Ui.Await(stashes.ChooseAsync(1), "Count only chosen");
        Ui.Click(stashes.ApplyButton);
        Ui.Landed(() => !window.Vcs.IsBusy && Text(window).Contains("long int count", StringComparison.Ordinal), "the stash applied to the open file");
        Assert.Equal(["On main: Notes too", "On main: Count only"], Stashes());
        Ui.Await(stashes.ChooseAsync(0), "Notes too chosen");
        Ui.Click(stashes.PopButton);
        Ui.Landed(() => !window.Vcs.IsBusy && File.Exists(notes) && stashes.Stashes.Count == 1, "the stash popped and dropped");
        Assert.Equal(["On main: Count only"], Stashes());

        List<string> asked = [];
        window.Confirm = (title, text, _) =>
        {
            asked.Add($"{title}: {text}");
            return Task.FromResult(true);
        };
        string kept = Git("rev-parse", "stash@{0}").Trim();
        Ui.Await(stashes.ChooseAsync(0), "Count only chosen again");
        Ui.Click(stashes.DropButton);
        Ui.Landed(() => !window.Vcs.IsBusy && stashes.Stashes.Count == 0, "the stash dropped");
        Assert.Equal([$"Drop Stash: Drop the stash \"Count only\" without putting its changes back? Undo brings it back while git keeps its commit, {GitHashes.Short(kept)}."], asked);
        Assert.Empty(Stashes());
        Assert.NotNull(stashes.Placeholder);
        Assert.True(stashes.IsKeyboardFocusWithin, "Once its last stash was dropped the Stashes tab let go of the keys, so Undo would take the open file's own step");
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => Stashes() is ["On main: Count only"] && stashes.Stashes.Count == 1, () => $"Undo to put the dropped stash back ({window.Status})");
        Assert.Equal(kept, Git("rev-parse", "stash@{0}").Trim());

        // One an agent drops comes back the same way.
        Ui.Await(new Passenger.App.Mcp.PassengerTools(window).VcsStash("drop"), "an agent's drop of the stash");
        Ui.Landed(() => !window.Vcs.IsBusy && Stashes().Length == 0 && stashes.Stashes.Count == 0, "the stash the agent dropped gone");
        stashes.FocusRows();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => Stashes() is ["On main: Count only"], () => $"Undo to put back the stash an agent dropped ({window.Status})");
    }

    /// <summary>A folder holding another repository below its own: the Commit window has a tab of each, by its name, branch
    /// and how many files changed, its own listing its file alone (the other's top left to it), the status bar's branch
    /// names the folder's repository, a commit from each tab goes to that repository, its files and branch as they were
    /// in the other, and a tab's Push… pushes its repository while another is chosen.</summary>
    private void A_folder_holding_a_second_repository_lists_and_commits_each_from_the_commit_windows_tab_of_it()
    {
        string lib = Path.Combine(folder, "lib");
        Directory.CreateDirectory(lib);
        File.WriteAllText(Path.Combine(lib, "Lib.cs"), "class Lib { }\n");
        TestGit.Init(lib);
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(lib, "Lib.cs"), "class Lib { int size; }\n");
        MainWindow window = Open();
        window.Perform(AppActions.ShowCommit);
        CommitView view = window.CommitView;
        string top = VcsController.NameOf(window.Vcs.Repository!);
        Ui.WaitFor(() => view.RepositoryTabs.Count == 2, "the Commit window's tab of each repository");
        Ui.Landed(() => view.RepositoryTabs.Select(t => t.Content as string).SequenceEqual([$"{top} · main (1)", "lib · main (1)"]),
            $"the tabs of {top} and lib with their branches and changes, where they say [{string.Join(", ", view.RepositoryTabs.Select(t => t.Content))}]");
        Assert.Equal([PathNames.Canonical(Path.Combine(folder, "Shop.cs"))], view.Chosen.Select(c => c.Path));
        Assert.Equal($"{top}: main", window.FindControl<TextBlock>("GitBranchText")?.Text);

        view.Message = "Twice";
        Assert.True(Ui.Await(view.CommitAsync(push: false), "the commit in the folder's repository"), window.Status);
        Assert.Equal("Twice", Git("log", "-1", "--format=%s").Trim());
        Ui.Click(view.RepositoryTabs[1]);
        Ui.Landed(() => view.Vcs.Repository is { } tree && PathNames.Same(tree.Root, PathNames.Canonical(lib)) && view.Chosen.Count == 1, "lib's changed file listed");
        Assert.Equal(PathNames.Canonical(Path.Combine(lib, "Lib.cs")), view.Chosen[0].Path);
        view.Message = "Size";
        Assert.True(Ui.Await(view.CommitAsync(push: false), "the commit in lib"), window.Status);
        Assert.Equal("Size", TestGit.Run(lib, "log", "-1", "--format=%s").Trim());
        Assert.Equal(string.Empty, TestGit.Run(lib, "status", "--porcelain").Trim());
        Assert.Equal("Twice", Git("log", "-1", "--format=%s").Trim());

        // Each repository's tab pushes that repository, whichever is chosen.
        string libOrigin = TestFolders.Create("git-lib-origin-");
        TestGit.Run(libOrigin, "init", "-q", "--bare", "-b", "main");
        TestGit.Run(lib, "remote", "add", "origin", libOrigin);
        Ui.Click(view.RepositoryTabs[0]);
        Ui.ChooseFromMenu(view.RepositoryTabs[1], "Push…");
        Ui.PumpUntil(() => window.PushWindow is { IsVisible: true }, "the Push dialog of lib");
        PushDialog pushing = DialogButtonsTests.Check(window.PushWindow!);
        Assert.Equal(["Size"], pushing.Sends.Take(1).Select(c => c.Subject));
        Ui.ClickButton(pushing, "Push");
        Ui.Landed(() => window.Status == "Pushed main to origin/main, which it tracks from now on", $"lib pushed from its tab's menu, where the status bar says \"{window.Status}\"");
        Assert.Equal(TestGit.Run(lib, "rev-parse", "main").Trim(), TestGit.Run(libOrigin, "rev-parse", "main").Trim());

        // A file of lib is blamed by lib, and its history, which the folder's repository has none of, is not shown empty.
        string libFile = PathNames.Canonical(Path.Combine(lib, "Lib.cs"));
        window.OpenFile(libFile);
        Ui.Settle();
        Ui.AwaitPumped(window.ToggleAnnotationsAsync(window.EditorArea.Active!), "the annotations of lib's file");
        Assert.True(window.Session.VcsFor(libFile).IsAnnotated(window.EditorArea.Active!), $"lib's file shows no annotations: {window.Status}");
        Assert.Null(Ui.Await(window.ShowHistoryAsync(libFile), "the history of lib's file"));
        Assert.Equal(VcsWords.NotInRepository("Lib.cs").Shown, window.Status);

        // One of a repository the folder does not hold is never compared with the folder's, as a file wholly new.
        string beside = TestFolders.Create("git-beside-");
        string besideFile = PathNames.Canonical(TestFolders.Write(beside, "Beside.cs", "class Beside { }\n"));
        TestGit.Init(beside);
        window.OpenFile(besideFile);
        Ui.Settle();
        Ui.Await(window.ShowDiffAsync(besideFile), "the diff of a file beside the folder");
        OpenDiffs.Saying(window, VcsWords.NotInRepository("Beside.cs"), "The diff of a file of a repository beside the folder");
        window.Close();
        TestFolders.Delete(beside);
    }

    private void Stashing_a_change_and_a_new_file_leaves_the_git_log_as_it_was(SharedScope scope)
    {
        MainWindow window = OpenOrSwitch(scope);
        Assert.Equal("main", window.Vcs.Branch);
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Count == 1, "the log");
        string before = Listed(log);
        window.Perform(AppActions.FocusEditor);

        // A stash with a new file in it is three commits of git's own under refs/stash.
        window.EditorArea.CodeEditor.GoTo(new TextPosition(2, 4));
        window.KeyTextInput("long ");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "a new file\n");
        NamePopup stash = window.ShowStash()!;
        Ui.Settle();
        stash.Text = "Half-done count";
        Task stashing = stash.SubmitAsync();
        Ui.Landed(() => stashing.IsCompleted, "the stash made");
        Assert.Single(Stashes());

        Task reading = log.LoadAsync();
        Ui.Landed(() => reading.IsCompleted, "the log read again");
        Assert.True(Listed(log) == before, $"After one stash the log lists\n{Listed(log)}\nwhere it listed\n{before}");

        static string Listed(GitLogView log) => string.Join('\n', log.Rows.Select(r => $"{r.Commit.Subject} ({string.Join(", ", r.Commit.Refs)})"));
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

    /// <summary>The Explorer's row of a path, revealed.</summary>
    private static Passenger.App.Explorer.ExplorerNode Row(MainWindow window, string path)
    {
        window.ExplorerView.Reveal(path);
        Ui.Settle();
        return window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Path is { } at && PathNames.Same(at, path))
            ?? throw new InvalidOperationException($"The Explorer shows no row of {path}: [{string.Join(", ", window.ExplorerView.Tree.Rows.Select(r => r.Name))}]");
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

    /// <summary>Add to .gitignore from the Commit window; the log's Cherry-Pick greyed on a commit main has already, saying
    /// so, and offered on one only another branch has; Revert Commit, Copy Revision Number and New Branch… from the log.</summary>
    private void The_commit_and_log_menus_ignore_a_file_cherry_pick_only_what_the_branch_lacks_revert_a_commit_and_branch_from_one(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        Git("switch", "-q", "-c", "side");
        File.WriteAllText(Path.Combine(folder, "Side.txt"), "side\n");
        Git("add", "Side.txt");
        Git("commit", "-q", "-m", "Side");
        Git("switch", "-q", "main");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "scratch\n");
        MainWindow window = OpenOrSwitch(scope);
        Assert.Equal("main", window.Vcs.Branch);

        window.Perform(AppActions.ShowCommit);
        Avalonia.Controls.ListBox changes = Find(window.CommitView, window.CommitView.Rows);
        Ui.Landed(() => window.CommitView.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "notes.txt"), "the unversioned file listed");
        changes.SelectedItem = window.CommitView.Rows.OfType<CommitRow>().First(r => r.Change.Name == "notes.txt");
        Ui.ChooseFromMenu(changes, "Add to .gitignore");
        Assert.Equal("/notes.txt\n", File.ReadAllText(Path.Combine(folder, ".gitignore")));
        Ui.Landed(() => window.Vcs.Changes.All(c => c.Name != "notes.txt"), "the ignored file gone from the changes");

        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == "Twice"), "the log");
        Avalonia.Controls.ListBox commits = Find(log, log.Rows);
        Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == "Side"), "side's commit in the log");
        CommitInfo had = log.Rows.First(r => r.Commit.Subject == "First").Commit;
        Assert.Equal($"main has {had.Short} already", CherryPickWhyNot(had));
        Assert.Null(CherryPickWhyNot(log.Rows.First(r => r.Commit.Subject == "Side").Commit));
        log.Select(log.Rows.First(r => r.Commit.Subject == "Twice").Commit);
        Ui.ChooseFromMenu(commits, "Revert Commit");
        Ui.Landed(() => Git("log", "-1", "--format=%s").Trim() == "Revert \"Twice\"", "the revert's commit");
        Ui.Landed(() => Text(window).Contains("count++", StringComparison.Ordinal), "the revert in the open file");
        // Git reads what the revert did (slower on Windows) before it takes another change; one asked for meanwhile is refused.
        Ui.Landed(() => !window.Vcs.IsBusy, "the revert's end");

        Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == "First"), "the first commit in the log");
        CommitInfo first = log.Rows.First(r => r.Commit.Subject == "First").Commit;
        log.Select(first);
        Ui.ChooseFromMenu(commits, "Copy Revision Number");
        Ui.WaitFor(() => Ui.Clipboard(window) == first.Hash, "the hash on the clipboard");
        Ui.ChooseFromMenu(commits, "New Branch…");
        NamePopup popup = Assert.IsType<NamePopup>(window.Popup);
        popup.Text = "from-first";
        Task named = popup.SubmitAsync();
        Ui.Landed(() => named.IsCompleted, "the new branch");
        Assert.True(popup.Problem is null, $"The new branch was refused: {popup.Problem}");
        Assert.Equal("from-first", window.Vcs.Branch);
        Assert.Equal(first.Hash, Git("rev-parse", "HEAD").Trim());

        // Why the log's Cherry-Pick is greyed on a commit, as its tip says; null where it is offered.
        string? CherryPickWhyNot(CommitInfo commit)
        {
            log.Select(commit);
            commits.RaiseEvent(new Avalonia.Input.ContextRequestedEventArgs());
            Ui.Settle();
            ContextMenu menu = commits.ContextMenu!;
            MenuItem pick = menu.Items.OfType<MenuItem>().Single(i => MenuChoice.NameOf(i) == "Cherry-Pick");
            string? why = pick.IsEnabled ? null : Ui.WordsOf(pick, ToolTip.TipProperty);
            menu.Close();
            Ui.Settle();
            return why;
        }
    }

    /// <summary>Interactively Rebase from Here plans the commits from the one chosen in the log: one dragged to the bottom,
    /// one squashed by its key, one reworded by typing its message and one dropped from its menu, the preview showing the
    /// history it makes before anything runs; Start Rebasing makes that history, the commits' messages and files as
    /// planned, the dropped commit's file gone under one change of Local History named for the rebase.</summary>
    private void An_interactive_rebase_from_the_log_moves_squashes_rewords_and_drops_commits_making_the_history_its_preview_showed(SharedScope scope)
    {
        foreach (string name in (string[])["One", "Two", "Three", "Four", "Five"])
        {
            File.WriteAllText(Path.Combine(folder, $"{name}.txt"), $"{name}\n");
            Git("add", $"{name}.txt");
            Git("commit", "-q", "-m", name);
        }
        MainWindow window = OpenOrSwitch(scope);
        InteractiveRebaseDialog dialog = PlanRebase(window, "One");
        Assert.Equal(["Five", "Four", "Three", "Two", "One"], dialog.Rows.Select(r => r.Step.Commit.Subject));
        Assert.False(dialog.StartButton.IsEnabled, "Start Rebasing was offered for a plan that changes nothing");
        ListBox commits = Find(dialog, dialog.Rows);

        Ui.Drag(dialog, RowPoint(dialog, commits, 1, 0.5), RowPoint(dialog, commits, 4, 0.8));
        Assert.Equal(["Five", "Three", "Two", "One", "Four"], dialog.Rows.Select(r => r.Step.Commit.Subject));
        Ui.Click(RowView(commits, 1), new Point(300, ListRow.Height / 2));
        Ui.Press(dialog, "S");
        dialog.Chosen = dialog.RowOf("Five");
        Ui.ChooseFromMenu(commits, "Drop");
        dialog.Chosen = dialog.RowOf("One");
        Ui.Click(dialog.MessageBox);
        dialog.MessageBox.SelectAll();
        dialog.KeyTextInput("One, reworded");
        Ui.Settle();
        Assert.Equal([RebaseCommand.Drop, RebaseCommand.Squash, RebaseCommand.Pick, RebaseCommand.Reword, RebaseCommand.Pick], dialog.Rows.Select(r => r.Step.Command));
        Assert.Equal(dialog.RowOf("Two").Step.Commit.Short, dialog.RowOf("Three").Into);

        string[] shown = [.. dialog.History.Where(r => r.Made is not null).Select(r => r.Subject)];
        Assert.Equal(["Two", "One, reworded", "Four"], shown);
        Assert.Equal(["new message, 1 folded in", "new message", "moved"], dialog.History.Where(r => r.Made is not null).Select(r => string.Join(", ", r.Tags)));
        Assert.EndsWith(" First", dialog.History[^1].Subject);
        Assert.Contains("Five", dialog.LeftOut, StringComparison.Ordinal);
        Assert.True(dialog.StartButton.IsEnabled, dialog.Problem);

        Ui.Click(dialog.StartButton);
        Ui.Landed(() => window.InteractiveRebaseWindow is null && !window.Vcs.IsBusy, "the rebase's end");
        Assert.Equal(MergeOperation.None, window.Vcs.Merge.Operation);
        Assert.Equal([.. shown, "First"], Git("log", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("Two\n\nThree", Git("log", "-1", "--format=%B").Trim());
        Assert.False(File.Exists(Path.Combine(folder, "Five.txt")), "The dropped commit's file was still there after the rebase");
        Assert.True(File.Exists(Path.Combine(folder, "Four.txt")), "The moved commit's file was gone after the rebase");
        LocalHistory history = window.LocalHistory!;
        Ui.WaitFor(() => history.Snapshot().Events.Any(e => e.Name == "Git rebase" && e.Path?.EndsWith("Five.txt", StringComparison.Ordinal) == true),
            "the dropped commit's file kept in Local History under the rebase");
        Assert.Single(history.Snapshot().Events.Where(e => e.Name == "Git rebase").Select(e => e.Set).Distinct());

        // A commit made on the branch while the next plan is open: the plan does not run, and the commit stays.
        dialog = PlanRebase(window, "Four");
        dialog.Chosen = dialog.RowOf("Two");
        Ui.ChooseFromMenu(Find(dialog, dialog.Rows), "Drop");
        File.WriteAllText(Path.Combine(folder, "Six.txt"), "Six\n");
        Git("add", "Six.txt");
        Git("commit", "-q", "-m", "Six");
        Ui.Click(dialog.StartButton);
        Ui.Landed(() => window.InteractiveRebaseWindow is null && !window.Vcs.IsBusy, "the refused rebase's end");
        Assert.Equal(RebaseTodo.MovedSince.English, window.Status);
        Assert.Equal(["Six", .. shown, "First"], Git("log", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>An interactive rebase follows git through its stops as a rebase does: a commit moved under the one it builds
    /// on and reworded, its preview foreseeing it stops for conflicts and the one it built on may, stops it for conflicts,
    /// the Conflicts dialog naming the person's commit, never the twin made for its new message; Skip Commit leaves that
    /// commit out and goes on to the edit planned after it, where it stops saying so with Skip Commit refused, and
    /// Continue Rebase finishes it.</summary>
    private void An_interactive_rebase_stops_for_conflicts_and_at_an_edit_and_goes_on_by_skip_commit_and_continue_rebase(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 3", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Thrice");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "notes\n");
        Git("add", "Notes.txt");
        Git("commit", "-q", "-m", "Notes");
        MainWindow window = OpenOrSwitch(scope);
        InteractiveRebaseDialog dialog = PlanRebase(window, "Twice");
        ListBox commits = Find(dialog, dialog.Rows);
        Ui.Click(RowView(commits, 1), new Point(300, ListRow.Height / 2));
        Ui.Press(dialog, "alt DOWN");
        Ui.Click(RowView(commits, 0), new Point(300, ListRow.Height / 2));
        Ui.Press(dialog, "E");
        dialog.Chosen = dialog.RowOf("Thrice");
        Ui.Click(dialog.MessageBox);
        dialog.MessageBox.SelectAll();
        dialog.KeyTextInput("Thrice, reworded");
        Assert.Equal(["Notes", "Twice", "Thrice"], dialog.Rows.Select(r => r.Step.Commit.Subject));
        Assert.Equal([true, false, false], dialog.History.Where(r => r.Made is not null).Select(r => r.Made!.Stops));
        string thrice = dialog.RowOf("Thrice").Step.Commit.Short;
        Ui.WaitFor(() => dialog.History.Any(r => r.Stops is not null),
            () => $"the preview's stops for conflicts, where its rows say {string.Join(" | ", dialog.History.Select(r => $"{r.Subject}: {r.Stops ?? "no stop"}"))}");
        Assert.Equal([null, "may stop for conflicts", "stops for conflicts"], dialog.History.Where(r => r.Made is not null).Select(r => r.Stops));
        Assert.Equal($"Stops at {thrice} Thrice for conflicts in Shop.cs", dialog.History[2].StopsWhy);

        Ui.Click(dialog.StartButton);
        Ui.WaitFor(() => window.ConflictsWindow is not null, "the Conflicts dialog for the moved commit");
        Assert.EndsWith($", stopped at {thrice} Thrice", window.ConflictsWindow!.Description, StringComparison.Ordinal);
        window.ConflictsWindow!.Close();
        Ui.Settle();
        Assert.Equal((MergeOperation.Rebase, (RebaseStop?)null), (window.Vcs.Merge.Operation, window.Vcs.Merge.Stop));
        Assert.True(window.Perform(AppActions.SkipRebase), window.Status);
        Ui.Landed(() => !window.Vcs.IsBusy && window.Vcs.Merge.Stop is { Step: RebaseStep.Edit }, "the rebase stopped at the planned edit");
        Assert.Contains("stopped to edit", window.Status, StringComparison.Ordinal);
        Assert.Contains("Continue Rebase goes on", window.Actions.WhyNot(AppActions.SkipRebase, window.Actions.Context())?.Shown, StringComparison.Ordinal);
        Assert.True(window.Perform(AppActions.ContinueRebase), window.Status);
        Ui.Landed(() => !window.Vcs.IsBusy && window.Vcs.Merge.Operation is MergeOperation.None, "the rebase's end");
        Assert.Equal(["Notes", "Twice", "First"], Git("log", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("count += 2", File.ReadAllText(Path.Combine(folder, "Shop.cs")), StringComparison.Ordinal);
    }

    /// <summary>New Tag… from a commit of the log makes an annotated tag signed with the repository's SSH key and pushes it,
    /// the dialog saying so in words and in git's before anything runs; Move Tag… from the tag's menu moves it to HEAD and
    /// pushes it in place of the remote's; a tag whose remote has its own of the name asks before replacing it; and Delete
    /// on Remote… then Delete take it off the remote and out of the repository, each saying what it means for others.</summary>
    private void A_tag_made_from_the_log_annotated_and_signed_is_pushed_moved_and_deleted_here_and_on_the_remote_as_its_preview_said()
    {
        Assert.SkipWhen(TestSshKeys.WhyNot is not null, TestSshKeys.WhyNot ?? string.Empty);
        string origin = TestFolders.Create("tag-origin-");
        string keys = TestFolders.Create("tag-keys-");
        try
        {
            string key = Ui.AwaitPumped(Waiting.Apart(() => TestSshKeys.MakeAsync(keys, "tagger")), "the key tags are signed with", TimeSpan.FromMinutes(1));
            File.WriteAllText(Path.Combine(keys, "allowed_signers"), $"tests@passenger.invalid {TestSshKeys.Public(key)}\n");
            Git("config", GitConfigKeys.GpgFormat, "ssh");
            Git("config", GitConfigKeys.UserSigningKey, key + ".pub");
            Git("config", GitConfigKeys.GpgSshAllowedSignersFile, Path.Combine(keys, "allowed_signers"));
            TestGit.Run(origin, "init", "-q", "--bare", "-b", "main");
            Git("remote", "add", "origin", origin);
            File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 2", StringComparison.Ordinal));
            Git("commit", "-q", "-am", "Twice");
            string first = Git("rev-parse", "HEAD~1").Trim();
            string twice = Git("rev-parse", "HEAD").Trim();
            MainWindow window = Open();
            window.Perform(AppActions.ShowGit);
            GitLogView log = window.GitLog;
            Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == "First"), "the log");
            log.Select(log.Rows.First(r => r.Commit.Subject == "First").Commit);
            Ui.ChooseFromMenu(Find(log, log.Rows), "New Tag…");
            Ui.WaitFor(() => window.TagWindow is { IsVisible: true }, "the New Tag dialog");
            TagDialog dialog = DialogButtonsTests.Check(window.TagWindow!);
            Assert.Equal(first, dialog.AtBox.Text);
            Ui.Settle();
            Assert.True(dialog.Problem.Length == 0, $"New Tag said why it will not make the tag before anything was typed: {dialog.Problem}");
            dialog.KeyTextInput("v1.0");
            Ui.Click(dialog.KindBox[true]);
            Ui.Click(dialog.MessageBox);
            dialog.KeyTextInput("Release one");
            Ui.Click(dialog.SignBox);
            dialog.PushBox.SelectedIndex = 1;
            Ui.Settle();
            string at = $"{GitHashes.Short(first)} (First)";
            Assert.Equal(
                [
                    $"Makes an annotated tag v1.0 at {at}.",
                    "Keeps the message, you as its tagger and the time with it; signs it with SSH key tagger.pub, so whoever fetches it can check it is yours.",
                    "Pushes it to origin, where whoever fetches from origin gets it.",
                ], dialog.WhatItDoes);
            Assert.Equal($"git tag -a -s -m \"…\" v1.0 {GitHashes.Short(first)}\ngit push origin v1.0", dialog.GitWords);
            Ui.Click(dialog.CreateButton);
            Ui.Landed(() => window.TagWindow is null && !window.Vcs.IsBusy, "the tag made and pushed");
            Assert.Equal($"Tagged {GitHashes.Short(first)} as v1.0, annotated and signed and pushed it to origin, where whoever fetches gets it", window.Status);
            Assert.Equal(first, TestGit.Run(origin, "rev-parse", "v1.0^{commit}").Trim());
            Assert.Equal("Release one", Git("tag", "-l", "--format=%(contents:subject)", "v1.0").Trim());
            Git("tag", "-v", "v1.0");

            BranchesPanel panel = window.GitBranches;
            ListBox branches = Find(panel, panel.Rows);
            Ui.Landed(() => panel.Select("v1.0"), "the tag in the branches panel");
            Ui.ChooseFromMenu(branches, "Move Tag…");
            Ui.WaitFor(() => window.TagWindow is { IsVisible: true }, "the Move Tag dialog");
            dialog = DialogButtonsTests.Check(window.TagWindow!);
            Ui.Landed(() => dialog.MessageBox.Text == "Release one", "the tag's own message to keep");
            Assert.True(dialog.KindBox.Choice, "Move Tag… of an annotated tag offered to make it lightweight");
            dialog.PushBox.SelectedIndex = 1;
            Ui.Settle();
            Assert.Equal(
                [
                    $"Moves v1.0 from {at} to {GitHashes.Short(twice)} (Twice).",
                    "Keeps the message, you as its tagger and the time with it.",
                    "Pushes it to origin in place of the v1.0 there, if it has one: whoever fetched that one keeps it until they fetch tags again with --force.",
                ], dialog.WhatItDoes);
            Assert.Equal("Move Tag", Ui.WordsOf(dialog.CreateButton));
            Ui.Click(dialog.CreateButton);
            Ui.Landed(() => window.TagWindow is null && !window.Vcs.IsBusy, "the tag moved and pushed");
            Assert.Equal($"Moved v1.0 from {GitHashes.Short(first)} to {GitHashes.Short(twice)} here and on origin: whoever fetched it before keeps it where it was", window.Status);
            Assert.Equal(twice, TestGit.Run(origin, "rev-parse", "v1.0^{commit}").Trim());

            Git("tag", "v2", first);
            Git("push", "-q", "origin", "v2");
            Git("tag", "-f", "v2", twice);
            List<string> asked = [];
            window.Confirm = (title, _, _) =>
            {
                asked.Add(title);
                return Task.FromResult(true);
            };
            window.Perform(AppActions.GitLogRefresh);
            Ui.Landed(() => panel.Select("v2"), "the second tag in the branches panel");
            Ui.ChooseFromMenu(branches, "Push…");
            Ui.Landed(() => asked.Count == 1 && !window.Vcs.IsBusy, "the question whether to replace origin's own v2");
            Assert.Equal("Replace origin's Tag v2", asked[0]);
            Assert.Equal(twice, TestGit.Run(origin, "rev-parse", "v2^{commit}").Trim());

            Assert.True(panel.Select("v1.0"));
            Ui.ChooseFromMenu(branches, "Delete on Remote…");
            Ui.Landed(() => asked.Count == 2 && !window.Vcs.IsBusy, "the tag deleted on origin");
            Assert.Equal("Delete Tag on Remote", asked[1]);
            Assert.DoesNotContain("v1.0", TestGit.Run(origin, "tag").Split('\n'));
            Assert.Contains("v1.0", Git("tag").Split('\n'));
            bool agrees = false;
            window.Confirm = (title, _, _) =>
            {
                asked.Add(title);
                return Task.FromResult(agrees);
            };
            Ui.Click(Ui.Row(branches, panel.Selected!));
            Ui.Press(window, "DELETE");
            Ui.Landed(() => asked.Count == 3 && !window.Vcs.IsBusy, "the question before the tag is deleted here");
            Assert.Equal(Passenger.App.Vcs.VcsWords.DeleteTagTitle.Shown, asked[2]);
            Assert.True(Git("tag").Split('\n').Contains("v1.0"), "Delete took the tag though the person said no");
            agrees = true;
            Ui.ChooseFromMenu(branches, "Delete");
            Ui.Landed(() => !Git("tag").Split('\n').Contains("v1.0") && !window.Vcs.IsBusy, "the tag deleted here");
            Assert.StartsWith("Deleted tag v1.0 here: a remote that has it keeps it", window.Status, StringComparison.Ordinal);
            window.Close();
        }
        finally
        {
            TestFolders.Delete(origin);
            TestFolders.Delete(keys);
        }
    }

    /// <summary>New Worktree from a branch's menu checks it out beside the repository, saying so first, in a window of its own
    /// whose commit this window's log shows and its branches say is checked out there, Checkout greyed; Remove Worktree…,
    /// refused while a window shows it, asks once it is closed, its folder going to the Trash off the window's thread, its
    /// stage said and keys answered meanwhile, git forgetting it, the branch kept; one git makes and removes outside
    /// Passenger, moving no ref, the branches panel lists and drops.</summary>
    private void A_worktree_made_from_a_branchs_menu_opens_in_its_own_window_is_committed_from_and_removed_once_asked()
    {
        Git("branch", "feature");
        string beside = Worktrees.Beside(PathNames.Canonical(folder), "feature");
        string elsewhere = TestFolders.Create("git-worktree-");
        try
        {
            MainWindow window = Open();
            window.Perform(AppActions.ShowGit);
            BranchesPanel panel = window.GitBranches;
            ListBox rows = Find(panel, panel.Rows);
            Ui.Landed(() => panel.Select("feature"), "feature in the branches panel");
            Ui.ChooseFromMenu(rows, "New Worktree from 'feature'…");
            Ui.WaitFor(() => window.WorktreeWindow is { IsVisible: true }, "the New Worktree dialog");
            WorktreeDialog dialog = DialogButtonsTests.Check(window.WorktreeWindow!);
            Ui.Settle();
            Assert.False(dialog.KindBox.Choice, "feature, checked out nowhere, was not offered as the branch to check out");
            Assert.Equal(beside, dialog.FolderBox.Text);
            Assert.Equal(
                [
                    $"Checks feature out in {Path.GetFileName(beside)}, a folder beside this repository's: a second working tree of this repository, with files and staged changes of its own, sharing every commit, branch, tag and stash with this one.",
                    "While feature is checked out there, no other worktree can check it out: git keeps a branch in one worktree at a time.",
                    "Opens it in a new window, trusted as this repository is.",
                ], dialog.WhatItDoes);
            Assert.Equal($"git worktree add ../{Path.GetFileName(beside)} feature", dialog.GitWords);
            Ui.Click(dialog.CreateButton);
            Ui.Landed(() => window.WorktreeWindow is null && PassengerApp.Windows.Any(w => w.Folder is { } shown && PathNames.Same(shown, beside)), "the worktree's own window");
            MainWindow other = PassengerApp.Windows.Single(w => w.Folder is { } shown && PathNames.Same(shown, beside));
            Ui.Landed(() => other.Vcs.Branch == "feature", "the worktree's window on feature");
            Ui.Landed(() => panel.Worktrees.Any(w => PathNames.Same(PathNames.Canonical(w.Folder), beside)), "the worktree just made listed in the branches panel, before any commit moves a branch");

            File.WriteAllText(Path.Combine(beside, "Shop.cs"), Original.Replace("count++", "count += 3", StringComparison.Ordinal));
            other.Perform(AppActions.Commit);
            Ui.Landed(() => other.CommitView.Chosen.Any(c => c.Name == "Shop.cs"), "the worktree's change offered to commit");
            Ui.Landed(() => other.FocusManager?.GetFocusedElement() is TextBox, "the commit message to have the keys");
            other.KeyTextInput("Feature");
            Ui.Press(other, OperatingSystem.IsMacOS() ? "meta Enter" : "control Enter");
            Ui.Landed(() => Git("log", "-1", "--format=%s", "feature").Trim() == "Feature", "the commit on feature, made from the worktree's window");
            Assert.Equal("main", window.Vcs.Branch);
            Ui.Landed(() => window.GitLog.Rows.Any(r => r.Commit.Subject == "Feature"), "the worktree's commit in this window's log");

            Ui.Landed(() => panel.Branches.Any(b => b.Name == "feature" && b.Worktree is not null), "feature read as checked out in the worktree");
            MenuItem checkout = panel.Menu(panel.Branches.Single(b => b.Name == "feature")).OfType<MenuItem>().Single(i => i.Header as string == "Checkout");
            Ui.Landed(() => !checkout.IsEnabled, "Checkout of feature greyed");
            Assert.Contains("is checked out in the worktree", Ui.WordsOf(checkout, ToolTip.TipProperty), StringComparison.Ordinal);
            WorktreeInfo made = panel.Worktrees.Single(w => PathNames.Same(PathNames.Canonical(w.Folder), beside));
            MenuItem refused = panel.WorktreeMenu(made).OfType<MenuItem>().Single(i => i.Header as string == "Remove Worktree…");
            Assert.False(refused.IsEnabled, "Remove Worktree… was offered while a window showed the worktree");

            File.WriteAllText(Path.Combine(beside, "Notes.txt"), "notes\n");
            other.Close();
            Ui.Settle();
            List<string> asked = [];
            window.Confirm = (_, text, _) =>
            {
                asked.Add(text);
                return Task.FromResult(true);
            };
            Ui.Click(Ui.Row(rows, panel.Rows.Single(r => r.Worktree is { } w && PathNames.Same(PathNames.Canonical(w.Folder), beside))));
            // The folder's move to the Trash held: the window says the removal's stage and answers a key meanwhile.
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task trashing = window.Vcs.HoldNextTrash(release.Task);
            BranchNode? chosen = panel.Selected;
            Ui.Press(window, "DELETE", settle: false);
            Ui.PumpUntil(() => trashing.IsCompleted, "the worktree's move to the Trash, held");
            Assert.Equal($"Removing the worktree {Path.GetFileName(beside)}…", window.Status);
            window.KeyPress(Avalonia.Input.Key.Up, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
            Ui.PumpUntil(() => panel.Selected != chosen, "Up in the branches panel while the worktree's folder went to the Trash");
            Assert.True(Directory.Exists(beside), "The worktree's folder went to the Trash while its move was held");
            release.SetResult();
            Ui.Landed(() => !Directory.Exists(beside) && !window.Vcs.IsBusy, "the worktree's folder moved to the Trash");
            Assert.Contains("1 file changed there that no commit holds goes to the Trash with it", Assert.Single(asked), StringComparison.Ordinal);
            string trashed = Path.Combine(trash, Path.GetFileName(beside));
            Assert.Equal("notes\n", File.ReadAllText(Path.Combine(trashed, "Notes.txt")));
            Assert.StartsWith($"Moved to the Trash, as {PathNames.Shown(trashed, null)}, the folder of the worktree {Path.GetFileName(beside)}; feature and its commits stay",
                window.Status, StringComparison.Ordinal);
            Assert.DoesNotContain(Path.GetFileName(beside), Git("worktree", "list"), StringComparison.Ordinal);
            Assert.Contains("feature", Git("branch", "--list", "feature"), StringComparison.Ordinal);
            Ui.Landed(() => panel.Worktrees.All(w => w.IsMain) && panel.Branches.Single(b => b.Name == "feature").Worktree is null,
                "the removed worktree gone from the branches panel, and feature read as checked out nowhere");

            // A worktree git makes and removes outside Passenger moves no ref: the panel follows it all the same.
            string outside = PathNames.Canonical(Path.Combine(elsewhere, "outside"));
            string refs = Git("for-each-ref", "--format=%(refname) %(objectname)") + Git("rev-parse", "HEAD");
            Git("worktree", "add", "-q", outside, "feature");
            Ui.WaitFor(() => panel.Worktrees.Any(w => PathNames.Same(PathNames.Canonical(w.Folder), outside)) && panel.Branches.Single(b => b.Name == "feature").Worktree is not null,
                () => $"the worktree git made outside Passenger in the branches panel, which lists [{string.Join(", ", panel.Worktrees.Select(w => w.Name))}]");
            Git("worktree", "remove", outside);
            Ui.WaitFor(() => panel.Worktrees.All(w => w.IsMain) && panel.Branches.Single(b => b.Name == "feature").Worktree is null,
                () => $"the worktree git removed outside Passenger gone from the branches panel, which lists [{string.Join(", ", panel.Worktrees.Select(w => w.Name))}]");
            Assert.Equal(refs, Git("for-each-ref", "--format=%(refname) %(objectname)") + Git("rev-parse", "HEAD"));
            window.Close();
        }
        finally
        {
            TestFolders.Delete(beside);
            TestFolders.Delete(elsewhere);
        }
    }

    /// <summary>Open Worktree…, greyed with no other worktree, lists them by what each has checked out, this window's first,
    /// the next chosen; Enter on this window's only closes it, the command key's opens another in a window of its own, and
    /// Enter where Open project in says, a window that has it brought forward: its folder for a window on the repository's,
    /// with <paramref name="solution"/> the solution at this window's path below its top; the branches panel's Open and Open
    /// in New Window open the same, as Enter and the command key's Enter do.</summary>
    private void A_worktree_chosen_in_Open_Worktree_or_the_branches_panel_opens_showing_what_this_window_shows_of_the_repository(bool solution)
    {
        const string Below = "src/backend/App.slnx";
        TestFolders.Write(folder, Below, "<Solution />\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Solution");
        string worktrees = TestFolders.Create("git-worktree-");
        string twins = TestFolders.Create("git-twin-");
        try
        {
            string tree = PathNames.Canonical(Path.Combine(worktrees, "feature"));
            string expected = solution ? PathNames.Canonical(Path.Combine(tree, Below)) : tree;
            MainWindow window = Ui.OpenFolder(solution ? Path.Combine(folder, Below) : folder, languageServer: false);
            window.ApplySettings(window.Settings with { OpenProjectIn = Passenger.App.Settings.OpenProjectIn.CurrentWindow });
            Ui.Landed(() => window.Vcs.Branch == "main", "the window's repository read");
            Assert.Equal(Refusals.NoOtherWorktree.Shown, window.Actions.WhyNot(AppActions.Worktrees, window.Actions.Context())?.Shown);
            Git("worktree", "add", "-q", "-b", "feature", tree);
            Assert.Null(window.Actions.WhyNot(AppActions.Worktrees, window.Actions.Context())?.Shown);
            string? shown = window.Folder;
            WorktreesPopup Listed(bool elsewhere = false)
            {
                Assert.True(window.Perform(AppActions.Worktrees), window.Status);
                Ui.WaitFor(() => window.Popup is WorktreesPopup, () => $"Open Worktree's list: the status bar says \"{window.Status}\"");
                WorktreesPopup listed = (WorktreesPopup)window.Popup!;
                Assert.Equal([$"main {Path.GetFileName(PathNames.Canonical(folder))} here", "feature feature"], listed.Rows.Select(r => $"{r.Label} {r.Detail}{(r.Here ? " here" : "")}"));
                Assert.Equal(elsewhere ? ["main, this window", "feature, open in another window"] : ["main, this window"], Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(listed).OfType<ShrinkingRow>()
                    .Select(Avalonia.Automation.AutomationProperties.GetName).Where(name => name is not null));
                Assert.Equal([IconKeys.Check, elsewhere ? IconKeys.OtherWindow : null], Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(listed).OfType<ShrinkingRow>()
                    .Where(row => row.Children is [RowIcon, RowIcon, ..]).Select(row => ((RowIcon)row.Children[0]).DataKey));
                Assert.True(listed.Selected is { Here: false, Label.Shown: "feature" }, $"The list opens with {listed.Selected?.Label.Shown} chosen, so Enter would not open the next worktree");
                return listed;
            }
            void OpensApart(Action? chosenAgain = null)
            {
                Ui.WaitFor(() => PassengerApp.Windows.Any(w => w != window && w.WorkspaceModel is { } open && PathNames.Same(open.OpenedAs, expected)),
                    () => $"a window of its own on {expected}: the windows have {string.Join(", ", PassengerApp.Windows.Select(w => w.WorkspaceModel?.OpenedAs ?? w.Folder ?? "nothing"))} open");
                Assert.Null(window.Popup);
                Assert.Equal(shown, window.Folder);
                MainWindow other = PassengerApp.Windows.Single(w => w != window);
                Assert.Equal(solution ? PathNames.Canonical(Path.Combine(tree, "src", "backend")) : tree, other.Folder);
                if (chosenAgain is not null)
                {
                    PassengerApp.BringForward(window);
                    chosenAgain();
                    Ui.WaitFor(() => PassengerApp.Front == other, () => $"the worktree's own window brought forward: {PassengerApp.Front?.Folder ?? "none"} is in front");
                    Assert.Equal(2, PassengerApp.Windows.Count);
                    Assert.Equal(shown, window.Folder);
                }
                other.Close();
                Ui.Settle();
            }

            foreach (string enter in (string[])["ENTER", Ui.Command("ENTER")])
            {
                Listed();
                Ui.Press(window, "UP");
                Ui.Press(window, enter);
                Assert.Null(window.Popup);
                Assert.Equal(shown, window.Folder);
                Assert.Same(window, Assert.Single(PassengerApp.Windows));
            }

            Listed();
            Ui.Press(window, Ui.Command("ENTER"));
            OpensApart(() =>
            {
                Listed(elsewhere: true);
                Ui.Press(window, "ENTER");
            });

            window.ApplySettings(window.Settings with { OpenProjectIn = Passenger.App.Settings.OpenProjectIn.NewWindow });
            WorktreesPopup popup = Listed();
            window.KeyTextInput("feat");
            Ui.Settle();
            Assert.Equal(["feature"], popup.Rows.Select(r => r.Label.Shown));
            Ui.Press(window, "ENTER");
            OpensApart();

            window.Perform(AppActions.ShowGit);
            BranchesPanel panel = window.GitBranches;
            ListBox rows = Find(panel, panel.Rows);
            Ui.Landed(() => panel.Rows.Any(r => r.Worktree is { } w && PathNames.Same(PathNames.Canonical(w.Folder), tree)), "the worktree in the branches panel");
            void ChooseInPanel(string item)
            {
                Ui.Click(Ui.Row(rows, panel.Rows.Single(r => r.Worktree is { } w && PathNames.Same(PathNames.Canonical(w.Folder), tree))));
                Ui.ChooseFromMenu(rows, item);
            }
            ChooseInPanel("Open");
            OpensApart();
            window.ApplySettings(window.Settings with { OpenProjectIn = Passenger.App.Settings.OpenProjectIn.CurrentWindow });
            ChooseInPanel("Open in New Window");
            OpensApart(() => ChooseInPanel("Open"));

            // One that shows something else of the worktree than this window does shows it all the same.
            MainWindow showing = PassengerApp.OpenProject(solution ? tree : Path.Combine(tree, Below), OpenTarget.NewWindow, window);
            Ui.Landed(() => showing.Vcs.Branch == "feature", "the repository of the window on something else of the worktree read");
            PassengerApp.BringForward(window);
            ChooseInPanel("Open");
            Ui.WaitFor(() => PassengerApp.Front == showing, () => $"the window on the worktree brought forward: {PassengerApp.Front?.Folder ?? "none"} is in front");
            Assert.Equal(2, PassengerApp.Windows.Count);
            Assert.Equal(shown, window.Folder);
            showing.Close();
            Ui.Settle();

            ChooseInPanel("Open");
            Ui.WaitFor(() => window.WorkspaceModel is { } open && PathNames.Same(open.OpenedAs, expected),
                () => $"this window on {expected}, as Open project in says: it has {window.WorkspaceModel?.OpenedAs ?? window.Folder ?? "nothing"} open");
            Assert.Same(window, Assert.Single(PassengerApp.Windows));

            // Another worktree whose folder has this one's name is told apart by its folder's path, in the list and the panel.
            Git("worktree", "add", "-q", "-b", "twin", Path.Combine(twins, "feature"));
            string[] apart = [.. ((string[])[$"feature ({Path.GetFileName(worktrees)})", $"feature ({Path.GetFileName(twins)})"]).Order(StringComparer.Ordinal)];
            Assert.True(window.Perform(AppActions.Worktrees), window.Status);
            Ui.WaitFor(() => window.Popup is WorktreesPopup, () => $"Open Worktree's list: the status bar says \"{window.Status}\"");
            Assert.Equal(apart, ((WorktreesPopup)window.Popup!).Rows.Where(r => r.Label.Shown is "feature" or "twin").Select(r => r.Detail.Shown).Order(StringComparer.Ordinal));
            Ui.Press(window, "ESCAPE");
            window.Perform(AppActions.ShowGit);
            BranchesPanel twinned = window.GitBranches;
            Ui.Landed(() => twinned.Rows.Count(r => r.Worktree is { IsMain: false }) == 2, "the second worktree named feature in the branches panel");
            Assert.Equal(apart, twinned.Rows.Where(r => r.Worktree is { IsMain: false }).Select(r => r.Said.Shown).Order(StringComparer.Ordinal));
            window.Close();
        }
        finally
        {
            TestFolders.Delete(worktrees);
            TestFolders.Delete(twins);
        }
    }

    /// <summary>#3489: agreed to, a worktree's removal is said on its row in Open Worktree… and the branches panel for as long
    /// as its folder takes, the popup the person's meanwhile: that row opens nothing, asked for again the list opens with it
    /// marked, and another worktree opens. Gone, the row leaves; one that stays says why in the popup.</summary>
    private void A_worktree_being_removed_says_so_on_its_rows_until_it_has_gone_or_why_it_stayed_while_the_others_open()
    {
        string worktrees = PathNames.Canonical(TestFolders.Create("git-worktree-"));
        foreach (string name in (string[])["one", "two", "three"])
        {
            Git("worktree", "add", "-q", "-b", name, Path.Combine(worktrees, name));
        }
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Ui.Landed(() => window.Vcs.Branch == "main", "the window's repository read");
        window.Perform(AppActions.ShowGit);
        Ui.Landed(() => window.GitBranches.Worktrees.Count == 4, "the worktrees in the branches panel");
        // In sight, so what its row draws is what the person sees.
        Ui.Row((ListBox)Find(window.GitBranches, window.GitBranches.Rows), window.GitBranches.Rows.Single(r => r.Worktree is { Name: "one" }));
        window.Confirm = (_, _, _) => Task.FromResult(true);
        string delete = AppActions.Keymap().ShortcutsFor(EditorActions.Delete)[0].First.Notation();

        WorktreesPopup popup = Listed();
        TaskCompletionSource trashed = Remove(popup, "one");
        Assert.True(Row(popup, "one") is { Going: true }, "The row of the worktree being removed does not say so");
        Assert.Equal(VcsWords.BeingRemoved, WorktreesPopup.Removing(window.Vcs.RemovalOf(window.GitBranches.Worktrees.Single(w => w.Name == "one"))));
        Ui.PumpUntil(() => Drawn(window.GitBranches).Any(words => words.Contains(VcsWords.BeingRemoved.Shown, StringComparison.Ordinal)), "the branches panel's row to say it is being removed");
        Ui.Press(window, "ENTER", settle: false);
        Assert.True(window.Popup == popup && PassengerApp.Windows.Count == 1, "Enter took the worktree being removed");

        // Asked for again, it opens with the row marked and another chosen, which opens.
        Ui.Press(window, "ESCAPE", settle: false);
        popup = Listed();
        Assert.True(Row(popup, "one") is { Going: true } && popup.Selected is { Going: false, Here: false }, $"Open Worktree… opened on {popup.Selected?.Label.Shown}, its row for one going {Row(popup, "one")?.Going}");
        Choose(popup, "two");
        Ui.Press(window, Ui.Command("ENTER"), settle: false);
        Ui.PumpUntil(() => PassengerApp.Windows.Any(w => w != window && w.Folder is { } shown && PathNames.Same(shown, Path.Combine(worktrees, "two"))), "the worktree two in a window of its own while one is going");
        PassengerApp.Windows.Single(w => w != window).Close();
        PassengerApp.BringForward(window);
        popup = Listed();
        trashed.SetResult();
        Ui.WaitFor(() => Row(popup, "one") is null && window.GitBranches.Worktrees.All(w => w.Name != "one"), "the worktree gone from both lists");
        Assert.Null(popup.SaidUnder);

        // The Trash refuses the next, with no popup open: why it stayed is said as one opens, until that one closes.
        trashed = Remove(popup, "three");
        Ui.Press(window, "ESCAPE", settle: false);
        Trash.Folder = Path.Combine(folder, "Shop.cs");
        trashed.SetResult();
        WorktreeInfo three = window.GitBranches.Worktrees.Single(w => w.Name == "three");
        Ui.WaitFor(() => window.Vcs.RemovalOf(three)?.Stayed is not null, "the removal that failed known");
        popup = Listed();
        Assert.True(Row(popup, "three")?.Removal?.Stayed is { } why && popup.SaidUnder == why.Shown, $"The popup says {popup.SaidUnder ?? "nothing"} of the worktree that stayed");
        Assert.True(window.GitBranches.Rows.Single(r => r.Worktree?.Name == "three").Removal is { Stayed: not null }, "The branches panel does not say that it stayed");
        Ui.Press(window, "ESCAPE");
        Assert.Null(window.GitBranches.Rows.Single(r => r.Worktree?.Name == "three").Removal);
        popup = Listed();
        Assert.True(Row(popup, "three") is { Removal: null } && popup.SaidUnder is null, "Seen once, why the worktree stayed is said again");
        window.Close();

        WorktreesPopup Listed()
        {
            Assert.True(window.Perform(AppActions.Worktrees), window.Status);
            Ui.PumpUntil(() => window.Popup is WorktreesPopup, "Open Worktree's list");
            return (WorktreesPopup)window.Popup!;
        }

        static WorktreeRow? Row(WorktreesPopup listed, string name) => listed.Rows.FirstOrDefault(r => r.Label.Shown == name);

        void Choose(WorktreesPopup listed, string name)
        {
            for (int moved = 0; moved < listed.Rows.Count && listed.Selected?.Label.Shown != name; moved++)
            {
                Ui.Press(window, listed.Rows.ToList().FindIndex(r => r.Label.Shown == name) < listed.Rows.ToList().IndexOf(listed.Selected!) ? "UP" : "DOWN", settle: false);
            }
            Assert.Equal(name, listed.Selected?.Label.Shown);
        }

        // Delete on a row, its folder's move to the Trash held until what is given back is set.
        TaskCompletionSource Remove(WorktreesPopup listed, string name)
        {
            Choose(listed, name);
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task trashing = window.Vcs.HoldNextTrash(release.Task);
            Ui.Press(window, delete, settle: false);
            Ui.PumpUntil(() => trashing.IsCompleted, $"the move of {name} to the Trash, held");
            return release;
        }

        static IEnumerable<string> Drawn(Avalonia.Controls.Control view) => view.GetVisualDescendants().OfType<TextBlock>().Select(words => words.Text ?? string.Empty);
    }

    /// <summary>Delete in Open Worktree… (the keymap's Delete, ⌘⌫ too on a Mac, as its hint names it) removes the worktree
    /// chosen as Remove Worktree… asks, its row gone, the rest listed and the search keeping the keys; the main worktree, a
    /// locked one, one another window shows or opens meanwhile, and a window's own are refused saying why, Cancel keeps it,
    /// Delete with text in the search edits it, Backspace removes nothing, and nothing is taken while a removal waits.</summary>
    private void Delete_in_Open_Worktree_removes_the_worktree_chosen_once_asked_and_keeps_the_rest_listed()
    {
        string worktrees = TestFolders.Create("git-worktree-");
        try
        {
            string here = Path.GetFileName(PathNames.Canonical(folder));
            string one = PathNames.Canonical(Path.Combine(worktrees, "one"));
            // Each made an hour before the one listed above it, so the list's order is one, three, two whatever the clock's grain.
            foreach ((string name, int hours) in ((string, int)[])[("one", 0), ("two", 2), ("three", 1)])
            {
                Git("worktree", "add", "-q", "-b", name, Path.Combine(worktrees, name));
                string made = Path.Combine(folder, ".git", "worktrees", name, "gitdir");
                File.SetLastWriteTimeUtc(made, File.GetLastWriteTimeUtc(made).AddHours(-hours));
            }
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            Ui.Landed(() => window.Vcs.Branch == "main", "the window's repository read");
            IReadOnlyList<Shortcut> deletes = AppActions.Keymap().ShortcutsFor(EditorActions.Delete);
            string delete = deletes[0].First.Notation();
            string lastDelete = deletes[^1].First.Notation();
            ConfirmDialog? Asking() => window.OwnedWindows.OfType<ConfirmDialog>().FirstOrDefault(d => d.IsVisible);
            WorktreesPopup Listed()
            {
                Assert.True(window.Perform(AppActions.Worktrees), window.Status);
                Ui.WaitFor(() => window.Popup is WorktreesPopup, () => $"Open Worktree's list: the status bar says \"{window.Status}\"");
                return (WorktreesPopup)window.Popup!;
            }
            string Rows(WorktreesPopup listed) => string.Join(", ", listed.Rows.Select(r => r.Label.Shown));
            string Keys() => $"{window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"} has the keys";
            ConfirmDialog Asked()
            {
                Ui.WaitFor(() => Asking() is not null, () => $"Delete's question for the worktree one: the status bar says \"{window.Status}\" and {Keys()}");
                ConfirmDialog question = DialogButtonsTests.Check(Asking()!);
                string said = question.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty)
                    .FirstOrDefault(t => t.StartsWith("Move the folder of the worktree one, ", StringComparison.Ordinal)) ?? string.Empty;
                Assert.True(question.Title == "Remove Worktree" && said.EndsWith(", to the Trash and have git forget the worktree? 1 file changed there that no "
                    + "commit holds goes to the Trash with it, to be found there. The branch one and its commits stay.", StringComparison.Ordinal),
                    $"Delete asked \"{question.Title}: {said}\", not as Remove Worktree… asks");
                return question;
            }

            WorktreesPopup popup = Listed();
            Assert.Equal($"Open a worktree; {KeyWords.Of(WorktreesPopup.ApartKey).Shown} for a new window, {KeyWords.Of(deletes[0]).Shown} to remove it",
                popup.GetVisualDescendants().OfType<TextBox>().Single().PlaceholderText);
            Assert.Equal("main, one, three, two", Rows(popup));
            Ui.Press(window, "UP");
            Ui.Press(window, delete);
            Ui.Settle();
            Assert.Equal($"{here} is the repository's main worktree, which holds the repository itself", window.Status);
            Assert.Equal("main, one, three, two", Rows(popup));

            // With text in the search the key is the text's own; the search emptied, it is the list's again.
            window.KeyTextInput("tw");
            Ui.Press(window, "LEFT");
            Ui.Press(window, "LEFT");
            Ui.Press(window, "DELETE");
            Ui.Settle();
            Assert.Equal("w", popup.Query);
            Assert.Equal("two", Rows(popup));
            Ui.Press(window, "DELETE");
            Ui.Settle();
            Assert.Equal(string.Empty, popup.Query);
            Assert.True(Asking() is null && Directory.Exists(Path.Combine(worktrees, "two")), "Delete in the search's text asked to remove a worktree");
            Assert.True(popup.Selected is { Label.Shown: "one" }, $"The search emptied, {popup.Selected?.Label.Shown} is chosen");

            Ui.Press(window, Ui.Command("ENTER"));
            Ui.WaitFor(() => PassengerApp.Windows.Any(w => w != window && w.Folder is { } shown && PathNames.Same(shown, one)), "the worktree one in a window of its own");
            MainWindow other = PassengerApp.Windows.Single(w => w != window);
            PassengerApp.BringForward(window);
            popup = Listed();
            Ui.Press(window, delete);
            Ui.Settle();
            Assert.Equal("A window shows one: close it there first", window.Status);
            Assert.True(Asking() is null && Directory.Exists(one), "Delete asked to remove a worktree another window shows");
            Assert.Same(popup, window.Popup);
            Ui.Press(window, "ESCAPE");
            other.Close();
            Ui.Settle();
            popup = Listed();

            File.WriteAllText(Path.Combine(one, "Notes.txt"), "notes\n");
            Ui.Press(window, lastDelete);
            Ui.ClickButton(Asked(), "Cancel");
            Ui.WaitFor(() => Asking() is null, "Delete's question answered");
            Assert.True(Directory.Exists(one), "Cancel to Delete's question removed the worktree");
            Assert.Equal("main, one, three, two", Rows(popup));

            Ui.Press(window, lastDelete);
            Ui.ClickButton(Asked(), "Remove");
            Ui.WaitFor(() => popup.Rows.Count == 3 && !window.Vcs.IsBusy, () => $"the worktree one gone from the list, which has {Rows(popup)}: the status bar says \"{window.Status}\"");
            Assert.Same(popup, window.Popup);
            Assert.Equal("main, three, two", Rows(popup));
            Assert.True(popup.Selected is { Label.Shown: "three" }, $"The row gone, {popup.Selected?.Label.Shown} is chosen, not the row that came into its place");
            Assert.Equal("notes\n", File.ReadAllText(Path.Combine(trash, "one", "Notes.txt")));
            Assert.StartsWith("Moved to the Trash", window.Status, StringComparison.Ordinal);
            Assert.DoesNotContain("/one", Git("worktree", "list").Replace('\\', '/'), StringComparison.Ordinal);
            Assert.Contains("one", Git("branch", "--list", "one"), StringComparison.Ordinal);

            // The search has the keys back from the question: what is typed narrows the list left.
            window.KeyTextInput("tw");
            Ui.Settle();
            Assert.True(Rows(popup) == "two", $"Typed after the question, the list shows {Rows(popup)} and {Keys()}");

            // Backspace only ever edits the search: with nothing left to take, it removes nothing.
            Ui.Press(window, "BACK_SPACE");
            Ui.Press(window, "BACK_SPACE");
            Ui.Press(window, "BACK_SPACE");
            Ui.Settle();
            Assert.Equal(string.Empty, popup.Query);
            Assert.True(Asking() is null && popup.Selected is { Label.Shown: "three" }, "Backspace in an empty search asked to remove a worktree");

            // From here the question is held unanswered, as git reading a large worktree's changes holds it, the list keeping the keys.
            List<string> asked = [];
            TaskCompletionSource<bool> held = new();
            window.Confirm = (title, text, yes) =>
            {
                asked.Add($"{title}: {text} [{yes}]");
                return held.Task;
            };

            // While a removal waits for its answer, a second Delete asks nothing and neither Enter takes the worktree going.
            string three = PathNames.Canonical(Path.Combine(worktrees, "three"));
            Ui.Press(window, delete);
            Ui.WaitFor(() => asked.Count == 1, () => $"Delete's question for the worktree three: the status bar says \"{window.Status}\"");
            Ui.Press(window, delete);
            Ui.Press(window, "ENTER");
            Ui.Press(window, Ui.Command("ENTER"));
            Ui.Settle();
            Assert.Single(asked);
            Assert.True(window.Popup == popup && !popup.InNewWindow && PassengerApp.Windows.Count == 1 && PathNames.Same(window.Folder!, PathNames.Canonical(folder)),
                $"Enter while the worktree three was being removed opened it: {PassengerApp.Windows.Count} windows, this one on {window.Folder}");
            held.SetResult(false);
            Ui.Settle();

            // A window that opens the worktree while the question stands keeps it, whatever the answer.
            held = new TaskCompletionSource<bool>();
            Ui.Press(window, delete);
            Ui.WaitFor(() => asked.Count == 2, () => $"Delete's question for the worktree three again: the status bar says \"{window.Status}\"");
            window.OpenWorktree(three, newWindow: true);
            Ui.WaitFor(() => PassengerApp.Windows.Any(w => w != window && w.Folder is { } shown && PathNames.Same(shown, three)), "the worktree three in a window of its own");
            other = PassengerApp.Windows.Single(w => w != window);
            held.SetResult(true);
            Ui.WaitFor(() => window.Status == "A window shows three: close it there first", () => $"the removal refused once a window showed three: the status bar says \"{window.Status}\"");
            Assert.True(Directory.Exists(three), "A yes to Delete's question threw away a worktree a window had opened meanwhile");

            // A linked worktree's own window refuses it too, as the main worktree's does.
            Ui.Landed(() => other.Vcs.Branch == "three", "the other window's repository read");
            Assert.True(other.Perform(AppActions.Worktrees), other.Status);
            Ui.WaitFor(() => other.Popup is WorktreesPopup, () => $"the other window's list: its status bar says \"{other.Status}\"");
            Ui.Press(other, "UP");
            Ui.Press(other, delete);
            Ui.Settle();
            Assert.Equal("This window shows three: open another to remove it", other.Status);
            Assert.True(asked.Count == 2 && Directory.Exists(three), $"Delete asked to remove the worktree its own window shows: {string.Join("; ", asked.Skip(2))}");
            other.Close();
            Ui.Settle();
            PassengerApp.BringForward(window);
            if (window.Popup is not null)
            {
                Ui.Press(window, "ESCAPE");
            }

            Git("worktree", "lock", Path.Combine(worktrees, "two"));
            popup = Listed();
            Ui.Press(window, "DOWN");
            Assert.True(popup.Selected is { Label.Shown: "two" }, $"{popup.Selected?.Label.Shown} is chosen, not two");
            Ui.Press(window, delete);
            Ui.Settle();
            Assert.Equal("two is locked", window.Status);
            Assert.True(asked.Count == 2 && Directory.Exists(Path.Combine(worktrees, "two")), $"Delete asked to remove a locked worktree: {string.Join("; ", asked.Skip(2))}");
            Git("worktree", "unlock", Path.Combine(worktrees, "two"));
            Ui.Press(window, "ESCAPE");
            window.Close();
        }
        finally
        {
            TestFolders.Delete(worktrees);
        }
    }

    /// <summary>Open Worktree… lists, after this window's, the worktrees last used first: one never opened by when git made
    /// it, which a status, a commit and a checkout there leave alone on every system, and one opened by when it last was;
    /// a worktree another window has open is marked down the left edge, said in its row's name and tip, chosen brings that
    /// window forward and is never removed, whatever each window shows of its worktree: a solution below its top, or its top.</summary>
    private void Open_Worktree_lists_the_worktrees_last_used_first_and_marks_one_another_window_has_open_which_Delete_leaves()
    {
        const string Below = "src/backend/App.slnx";
        TestFolders.Write(folder, Below, "<Solution />\n");
        Git("add", "-A");
        Git("commit", "-q", "--allow-empty", "-m", "Solution");
        string worktrees = TestFolders.Create("git-worktree-");
        string settings = TestFolders.Create("git-worktree-state-");
        try
        {
            string main = PathNames.Canonical(folder);
            string Tree(string name) => PathNames.Canonical(Path.Combine(worktrees, name));
            string MadeFile(string name) => Path.Combine(folder, ".git", "worktrees", name, "gitdir");
            // Two made long ago, the one git lists first the later, so they are listed as git lists them too.
            Git("worktree", "add", "-q", "-b", "one", Path.Combine(worktrees, "one"));
            Git("worktree", "add", "-q", "-b", "two", Path.Combine(worktrees, "two"));
            File.SetLastWriteTimeUtc(MadeFile("one"), File.GetLastWriteTimeUtc(MadeFile("one")).AddHours(-1));
            File.SetLastWriteTimeUtc(MadeFile("two"), File.GetLastWriteTimeUtc(MadeFile("two")).AddHours(-2));
            MainWindow window = Ui.Keeping(folder, settings);
            window.ApplySettings(window.Settings with { OpenProjectIn = Passenger.App.Settings.OpenProjectIn.CurrentWindow });
            Ui.Landed(() => window.Vcs.Branch == "main", "the window's repository read");
            WorktreesPopup Listed()
            {
                Assert.True(window.Perform(AppActions.Worktrees), window.Status);
                Ui.WaitFor(() => window.Popup is WorktreesPopup, () => $"Open Worktree's list: the status bar says \"{window.Status}\"");
                return (WorktreesPopup)window.Popup!;
            }
            string Rows(WorktreesPopup listed) => string.Join(", ", listed.Rows.Select(r => r.Label.Shown));
            void Opens(string tree)
            {
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => window.Folder is { } shown && PathNames.Same(shown, tree) && window.Vcs.Repository is { } read && PathNames.Same(read.Root, tree),
                    () => $"this window on {tree}: it shows {window.Folder ?? "nothing"}");
                Ui.Settle();
            }

            WorktreesPopup popup = Listed();
            Assert.Equal("main, one, two", Rows(popup));

            // One opened in a window of its own, then one made a moment ago and never opened: the new one is second.
            Ui.Press(window, Ui.Command("ENTER"));
            Ui.WaitFor(() => PassengerApp.Windows.Any(w => w != window && w.Folder is { } shown && PathNames.Same(shown, Tree("one"))), "the worktree one in a window of its own");
            MainWindow other = PassengerApp.Windows.Single(w => w != window);
            Git("worktree", "add", "-q", "-b", "three", Path.Combine(worktrees, "three"));
            DateTime made = File.GetLastWriteTimeUtc(MadeFile("three"));
            TestGit.Run(Tree("three"), "status");
            File.WriteAllText(Path.Combine(Tree("three"), "Notes.txt"), "notes\n");
            TestGit.Run(Tree("three"), "add", "-A");
            TestGit.Run(Tree("three"), "commit", "-q", "-m", "Notes");
            TestGit.Run(Tree("three"), "checkout", "-q", "-b", "four");
            TestGit.Run(Tree("three"), "checkout", "-q", "three");
            Assert.True(made == File.GetLastWriteTimeUtc(MadeFile("three")),
                $"A status, a commit and a checkout in a worktree moved its gitdir file's time from {made:O} to {File.GetLastWriteTimeUtc(MadeFile("three")):O}, so worktrees worked in would be listed as just made");
            PassengerApp.BringForward(window);
            popup = Listed();
            Assert.Equal("main, three, one, two", Rows(popup));
            Assert.Equal(["one"], popup.Rows.Where(r => r.Elsewhere).Select(r => r.Label.Shown));
            // Read down the left edge: this window's tick, then a window's mark on the one open elsewhere, said in its name and tip.
            ShrinkingRow[] marked = [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(popup).OfType<ShrinkingRow>().Where(row => row.Children is [RowIcon, RowIcon, ..])];
            Assert.Equal([IconKeys.Check, null, IconKeys.OtherWindow, null], marked.Select(row => ((RowIcon)row.Children[0]).DataKey));
            Assert.Equal(["main, this window", "one, open in another window"], marked.Select(Avalonia.Automation.AutomationProperties.GetName).Where(name => name is not null));
            Assert.Equal(["main, this window", "one, open in another window"], marked.Select(ToolTip.GetTip).OfType<string>());
            Assert.DoesNotContain(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(popup).OfType<TextBlock>(), text => text.Text?.Contains("another window", StringComparison.Ordinal) == true);
            Ui.Press(window, "ESCAPE");
            other.Close();
            Ui.Settle();

            // The oldest opened in this window comes after it by when each was opened or made; left again, it is second.
            popup = Listed();
            window.KeyTextInput("two");
            Ui.Settle();
            Assert.Equal("two", Rows(popup));
            Opens(Tree("two"));
            popup = Listed();
            Assert.Equal("two, three, one, main", Rows(popup));
            window.KeyTextInput("main");
            Ui.Settle();
            Assert.Equal("main", Rows(popup));
            Opens(main);
            popup = Listed();
            Assert.Equal("main, two, three, one", Rows(popup));
            Assert.DoesNotContain(popup.Rows, r => r.Elsewhere);
            Ui.Press(window, "ESCAPE");

            // This window on the solution below the top, another on a worktree's top: the row marked leads to that window.
            other = PassengerApp.OpenProject(Tree("one"), OpenTarget.NewWindow, window);
            Ui.WaitFor(() => other != window && other.Vcs.Repository is { } read && PathNames.Same(read.Root, Tree("one")), () => $"a window of its own on {Tree("one")}: it shows {other.Folder ?? "nothing"}");
            string solution = PathNames.Canonical(Path.Combine(folder, Below));
            PassengerApp.OpenProject(solution, OpenTarget.ThisWindow, window);
            Ui.WaitFor(() => window.WorkspaceModel is { } open && PathNames.Same(open.OpenedAs, solution) && window.Vcs.Repository is { } read && PathNames.Same(read.Root, main),
                () => $"this window on {solution}: it has {window.WorkspaceModel?.OpenedAs ?? window.Folder ?? "nothing"} open");
            Ui.Settle();
            PassengerApp.BringForward(window);
            popup = Listed();
            window.KeyTextInput("one");
            Ui.Settle();
            Assert.Equal(["one"], popup.Rows.Where(r => r.Elsewhere).Select(r => r.Label.Shown));
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => PassengerApp.Front == other, () => $"the window on the worktree brought forward: {PassengerApp.Front?.WorkspaceModel?.OpenedAs ?? PassengerApp.Front?.Folder ?? "none"} is in front");
            Ui.Settle();
            Assert.True(PassengerApp.Windows.Count == 2 && PathNames.Same(window.WorkspaceModel!.OpenedAs, solution) && PathNames.Same(other.Folder!, Tree("one")),
                $"Enter on the row marked open in another window opened the worktree again: the windows have {string.Join(", ", PassengerApp.Windows.Select(w => w.WorkspaceModel?.OpenedAs ?? w.Folder ?? "nothing"))} open");

            // That window on the worktree's solution below its top: still marked, and Delete on its row refused, as at its top.
            string itsSolution = PathNames.Canonical(Path.Combine(Tree("one"), Below));
            PassengerApp.OpenProject(itsSolution, OpenTarget.ThisWindow, other);
            Ui.WaitFor(() => other.WorkspaceModel is { } open && PathNames.Same(open.OpenedAs, itsSolution) && other.Vcs.Repository is { } read && PathNames.Same(read.Root, Tree("one")),
                () => $"the other window on {itsSolution}: it has {other.WorkspaceModel?.OpenedAs ?? other.Folder ?? "nothing"} open");
            Ui.Settle();
            PassengerApp.BringForward(window);
            popup = Listed();
            Assert.True(popup.Selected is { Label.Shown: "one", Elsewhere: true }, $"Open Worktree chose {popup.Selected?.Label.Shown} (elsewhere: {popup.Selected?.Elsewhere}), not one, marked as the other window's");
            Ui.Press(window, AppActions.Keymap().ShortcutsFor(EditorActions.Delete)[0].First.Notation());
            Ui.Settle();
            Assert.True(window.Status == "A window shows one: close it there first" && Directory.Exists(Tree("one")) && !window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible),
                $"Delete on the row of a worktree another window has a solution of open was to be refused as at its top; the status bar says \"{window.Status}\" and its folder {(Directory.Exists(Tree("one")) ? "stands" : "is gone")}");
            Ui.Press(window, "ESCAPE");
            other.Close();
            window.Close();
        }
        finally
        {
            TestFolders.Delete(worktrees);
            TestFolders.Delete(settings);
        }
    }

    /// <summary>The Git log open, the commit with <paramref name="subject"/> chosen and Interactively Rebase from Here taken
    /// from its menu: the dialog it opens.</summary>
    private static InteractiveRebaseDialog PlanRebase(MainWindow window, string subject)
    {
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == subject), "the log");
        log.Select(log.Rows.First(r => r.Commit.Subject == subject).Commit);
        Ui.ChooseFromMenu(Find(log, log.Rows), "Interactively Rebase from Here…");
        Ui.WaitFor(() => window.InteractiveRebaseWindow is { IsVisible: true }, "the Interactive Rebase dialog");
        return DialogButtonsTests.Check(window.InteractiveRebaseWindow!);
    }

    private static Control RowView(ListBox list, int index) => list.ContainerFromIndex(index) ?? throw new InvalidOperationException($"No row {index} is drawn");

    /// <summary>A point of a row, past its box, in the dialog's units: <paramref name="down"/> of the way down it.</summary>
    private static Point RowPoint(Window dialog, ListBox list, int index, double down)
    {
        Control row = RowView(list, index);
        return row.TranslatePoint(new Point(300, row.Bounds.Height * down), dialog) ?? throw new InvalidOperationException($"Row {index} is not in the dialog");
    }

    /// <summary>A commit's file in the Git log offers what a changed file in the Commit window does: its diff, its file
    /// now, its path.</summary>
    private void A_commits_file_in_the_log_jumps_to_its_source_and_copies_its_path_from_its_menu(SharedScope scope)
    {
        string shop = Path.Combine(folder, "Shop.cs");
        File.WriteAllText(shop, Original.Replace("count++", "count += 2", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Twice");
        File.WriteAllText(Path.Combine(folder, "notes.md"), "notes\nmore notes\n");
        Git("add", "notes.md");
        Git("commit", "-q", "-m", "Notes");
        MainWindow window = OpenOrSwitch(scope);
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == "Twice") && log.Rows.Any(r => r.Commit.Subject == "Notes"), "the log");
        log.Select(log.Rows.First(r => r.Commit.Subject == "Twice").Commit);
        Ui.Landed(() => log.Files.Count == 1, "the commit's file");
        Avalonia.Controls.ListBox files = log.FileList.List;
        files.SelectedItem = log.FileList.RowOf(log.Files[0]);
        window.OpenFile(Path.Combine(folder, "notes.md"));
        Ui.Settle();
        Ui.ChooseFromMenu(files, "Copy Path");
        Ui.WaitFor(() => Ui.Clipboard(window) == PathNames.Canonical(shop), "the file's path on the clipboard");
        Ui.ChooseFromMenu(files, "Go to Source");
        Assert.Equal(PathNames.Canonical(shop), window.EditorArea.Active?.Path);

        // The file a commit added, in a diff's window: no line of the parent's, saying so, and every line of it added.
        window.ApplySettings(window.Settings with { OpenDiffsIn = Passenger.App.Settings.DiffPlace.Window });
        CommitInfo notes = log.Rows.First(r => r.Commit.Subject == "Notes").Commit;
        log.Select(notes);
        Ui.Landed(() => log.Files is [{ Kind: ChangeKind.Added }], "the file the Notes commit added");
        DiffWindow added = Assert.IsType<DiffWindow>(Ui.Landed(window.ShowCommitDiffAsync(notes, log.Files[0]), "the added file's diff"));
        OpenDiffs.ShowsNoFile(OpenDiffs.ViewOf(added), MergeSide.Left);
        added.Close();
    }

    private void Open_files_are_saved_before_a_checkout_or_a_rollback_and_take_what_git_puts_there_with_no_question(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, "Notes.cs"), "class Notes { }\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Notes");
        Git("switch", "-q", "-c", "other");
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("count++", "count += 5", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Fives");
        Git("switch", "-q", "main");
        MainWindow window = OpenOrSwitch(scope);
        int asked = 0;
        window.AskConflict = _ => Task.FromResult<bool?>(asked++ < 0);
        window.OpenFile(Path.Combine(folder, "Notes.cs"));
        Ui.Settle();
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
        window.KeyTextInput("sealed ");
        Assert.Equal("main", window.Vcs.Branch);

        Task<VcsOutcome> checkout = window.Vcs.CheckoutAsync("other");
        VcsOutcome checkedOut = Ui.Landed(checkout, "the checkout done");
        Assert.True(checkedOut.Succeeded, checkedOut.Message);
        Assert.Equal("sealed class Notes { }\n", File.ReadAllText(Path.Combine(folder, "Notes.cs")));
        window.OpenFile(Path.Combine(folder, "Shop.cs"));
        Ui.Landed(() => Text(window).Contains("count += 5", StringComparison.Ordinal), "the other branch's text");
        Assert.False(window.EditorArea.Active!.IsModified);

        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
        window.KeyTextInput("// saved\n");
        window.Perform(AppActions.Save);
        window.KeyTextInput("// unsaved\n");
        Ui.Landed(() => window.Vcs.Changes.Any(c => c.Name == "Shop.cs"), "Shop.cs listed as changed");
        Task<VcsOutcome> rollback = window.Vcs.RollbackAsync([.. window.Vcs.Changes.Where(c => c.Name == "Shop.cs")]);
        Ui.Landed(() => rollback.IsCompleted, "the rollback done");
        string head = Git("show", "HEAD:Shop.cs");
        Assert.Equal(head, File.ReadAllText(Path.Combine(folder, "Shop.cs")));
        Ui.Landed(() => Text(window) == head, "the editor at HEAD");
        Assert.Equal(0, asked);
    }

    /// <summary>A submodule whose own files alone changed (a file it does not track put in it) has nothing to commit here:
    /// the Commit window lists it with no box, saying why, and leaves it out; a commit of it is refused, and Rollback leaves
    /// it as it is, each saying why. Once its commit moves it is offered and committed, and its commit moved again is rolled
    /// back by checking the recorded one out in it, the file it does not track kept.</summary>
    private void A_submodule_whose_own_files_alone_changed_is_not_offered_for_commit_and_one_whose_commit_moved_is()
    {
        string library = TestFolders.Create("git-library-");
        File.WriteAllText(Path.Combine(library, "Lib.cs"), "class Lib { }\n");
        TestGit.Init(library);
        Git("-c", "protocol.file.allow=always", "submodule", "add", "-q", library, "lib");
        Git("commit", "-q", "-m", "Lib");
        string lib = Path.Combine(folder, "lib");
        File.WriteAllText(Path.Combine(lib, "Notes.txt"), "notes\n");
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        const string Why = "lib is a submodule: its own untracked files are committed in it, not here";

        MainWindow window = Open();
        window.Perform(AppActions.ShowCommit);
        CommitView commit = window.CommitView;
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "lib"), "lib listed as changed");
        CommitRow content = commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "lib");
        Assert.False(content.CanChoose, "lib, with only a file it does not track, is offered for commit");
        Assert.Equal(Why, content.Change.Uncommittable?.English);
        Assert.Equal(["Shop.cs"], commit.Chosen.Select(c => c.Name));
        Assert.Contains(commit.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == Why && t.IsEffectivelyVisible);

        CommitResult refused = Ui.Landed(window.Vcs.CommitAsync([content.Change], "Lib's notes", amend: false, push: false), "the commit's answer");
        Assert.Equal(Why, refused.Commit.Message);
        VcsOutcome left = Ui.Landed(window.Vcs.RollbackAsync([content.Change]), "the rollback's answer");
        Assert.Equal("lib was left as it is: a submodule's own changes are rolled back in it", left.Message);
        Assert.True(File.Exists(Path.Combine(lib, "Notes.txt")), "Rollback deleted the submodule's own file");

        Library("Lib's own");
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "lib" && r.CanChoose && r.IsChosen), "lib offered and chosen once its commit moved");
        commit.Message = "Lib moved";
        Assert.True(Ui.Landed(commit.CommitAsync(push: false), "the commit"), window.Status);
        string moved = TestGit.Run(lib, "rev-parse", "HEAD").Trim();
        Assert.Equal(moved, Git("rev-parse", "HEAD:lib").Trim());
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().SingleOrDefault() is { CanChoose: false, Change.Name: "lib" }, "lib alone listed again, its untracked file left");

        Library("Again");
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "lib" && r.CanChoose), "lib offered once its commit moved again");
        VcsOutcome back = Ui.Landed(window.Vcs.RollbackAsync([commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "lib").Change]), "the rollback's answer");
        Assert.True(back.Succeeded, back.Message);
        Assert.Equal(moved, TestGit.Run(lib, "rev-parse", "HEAD").Trim());
        Assert.True(File.Exists(Path.Combine(lib, "Notes.txt")), "Rollback deleted the submodule's own file");
        window.Close();

        // A commit in the submodule, whose clone has no author of its own, then the window told of it.
        void Library(string message)
        {
            TestGit.Run(lib, "-c", "user.name=Passenger Tests", "-c", "user.email=tests@passenger.invalid", "commit", "-q", "--allow-empty", "-m", message);
            Task reading = window.Vcs.RefreshAsync();
            Ui.Landed(() => reading.IsCompleted, "Git read again");
        }
    }

    /// <summary>A submodule, its folder marked in the Explorer: its commit moved, the Commit window tags it and tells it moved
    /// from the commit recorded to its own past its new commit, which its diff lists; committed, the log's commit tells the
    /// same move; moved once more, Update Submodules checks the recorded commit out in it, keeping a file it does not track.</summary>
    private void A_submodules_move_is_told_in_the_commit_window_and_the_log_its_folder_marked_and_Update_Submodules_checks_out_the_recorded_commit()
    {
        string library = TestFolders.Create("git-library-");
        File.WriteAllText(Path.Combine(library, "Lib.cs"), "class Lib { }\n");
        TestGit.Init(library);
        Git("-c", "protocol.file.allow=always", "submodule", "add", "-q", library, "lib");
        Git("commit", "-q", "-m", "Lib");
        string lib = Path.Combine(folder, "lib");
        File.WriteAllText(Path.Combine(lib, "Notes.txt"), "notes\n");
        string recorded = Git("rev-parse", "HEAD:lib").Trim();

        MainWindow window = Open();
        Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Any(r => r.Kind == Passenger.App.Explorer.NodeKind.Folder && r.Name == "lib" && r.Detail?.English == "submodule"),
            () => $"lib's folder marked a submodule in the Explorer, where it says {window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Name == "lib")?.Detail?.English ?? "nothing"}");
        window.Perform(AppActions.ShowCommit);
        CommitView commit = window.CommitView;
        Library("Lib's own");
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "lib" && r.CanChoose && r.IsChosen), "lib offered and chosen once its commit moved");
        string ahead = TestGit.Run(lib, "rev-parse", "HEAD").Trim();
        Assert.True(commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "lib").Change.Moved is { From: { } from, To: { } to, Commits: [{ Subject: "Lib's own", Back: false }] }
            && from == recorded && to == ahead, "lib's change was not told as its commit moved from the one recorded to its own past Lib's own");
        Assert.Contains(commit.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == $"{GitHashes.Short(recorded)} → {GitHashes.Short(ahead)}" && t.IsEffectivelyVisible);
        Assert.Contains(commit.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "submodule" && t.IsEffectivelyVisible);
        IDiffHost moving = Ui.Landed(window.ShowDiffAsync(PathNames.Canonical(lib)), "lib's diff")!;
        string listed = OpenDiffs.ViewOf(moving).Right.Document.Snapshot.ToString();
        Assert.True(listed == $"Subproject commit {ahead}\n  > Lib's own\n", $"lib's diff showed '{listed}', where it shows the commit it moved to and the commit it moved past");
        moving.Close();

        commit.Message = "Lib moved";
        Assert.True(Ui.Landed(commit.CommitAsync(push: false), "the commit"), window.Status);
        CommitInfo made = Ui.Landed(window.Vcs.Repository!.HeadAsync(), "the commit made")!;
        FileChange logged = Assert.Single(Ui.Landed(window.Vcs.Repository!.CommitFilesAsync(made), "the commit's files"));
        Assert.True(logged is { Name: "lib", Moved: { Commits: [{ Subject: "Lib's own" }] } } && logged.Moved.From == recorded && logged.Moved.To == ahead,
            $"The log's commit tells lib's change as {logged.Moved?.From ?? "none"} to {logged.Moved?.To ?? "none"}, not its move from the commit recorded to the one committed past Lib's own");

        Library("Once more");
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "lib" && r.CanChoose), "lib offered once its commit moved once more");
        Assert.True(window.Perform(AppActions.UpdateSubmodules), $"Update Submodules did not run: {window.Status}");
        Ui.WaitFor(() => commit.Rows.OfType<CommitRow>().SingleOrDefault() is { CanChoose: false }, () => $"Update Submodules to check the recorded commit out in lib; {window.Status}");
        Assert.Equal(ahead, TestGit.Run(lib, "rev-parse", "HEAD").Trim());
        Assert.True(File.Exists(Path.Combine(lib, "Notes.txt")), "Update Submodules deleted the submodule's own file");
        window.Close();

        // A commit in the submodule, whose clone has no author of its own, then the window told of it.
        void Library(string message)
        {
            TestGit.Run(lib, "-c", "user.name=Passenger Tests", "-c", "user.email=tests@passenger.invalid", "commit", "-q", "--allow-empty", "-m", message);
            Task reading = window.Vcs.RefreshAsync();
            Ui.Landed(() => reading.IsCompleted, "Git read again");
        }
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

    private void A_save_leaves_the_explorers_chosen_rows_the_git_log_and_go_to_file_as_they_were(SharedScope scope)
    {
        Directory.CreateDirectory(Path.Combine(folder, "Models"));
        File.WriteAllText(Path.Combine(folder, "Models", "Order.cs"), "class Order { }\n");
        File.WriteAllText(Path.Combine(folder, "Models", "Line.cs"), "class Line { }\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Models");
        MainWindow window = OpenOrSwitch(scope);
        window.Perform(AppActions.ShowGit);
        Ui.Landed(() => window.GitLog.Rows.Count == 2, "the log");
        Ui.Landed(() => window.FileIndex.Files.Count == 3, "the files for Go to File");
        // The log may be read once before the window's first look at the repository knows its history, and once after.
        Task known = window.Vcs.RefreshAsync();
        Ui.Landed(() => known.IsCompleted, "the repository's history");
        Passenger.App.Explorer.ExplorerTree tree = window.ExplorerView.Tree;
        tree.Expand(tree.Rows.First(r => r.Name == "Models"));
        Passenger.App.Explorer.ExplorerNode[] chosen = [.. tree.Rows.Where(r => r.Name is "Order.cs" or "Line.cs")];
        window.ExplorerView.Choose(chosen);
        int loads = window.GitLog.Loads;

        window.Perform(AppActions.FocusEditor);
        window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
        window.KeyTextInput("sealed ");
        window.Perform(AppActions.Save);
        Ui.Landed(() => window.Vcs.Changes.Any(c => c.Name == "Shop.cs"), "the save seen");
        Ui.Hold(TimeSpan.FromMilliseconds(400), "long enough for a refresh the save might set off to have run");
        Ui.Settle();

        Assert.Equal(chosen, window.ExplorerView.SelectedNodes);
        Assert.Equal(loads, window.GitLog.Loads);
        Assert.Equal(3, window.FileIndex.Files.Count);
        Assert.Empty(Directory.EnumerateFiles(folder, "*" + FileText.SaveSuffix, SearchOption.AllDirectories));
    }

    /// <summary>A save among 5,000 tags costs the UI thread what one among 5 does, the least of three saves each: Git's
    /// refs are not read for a save, which leaves the history where it was.</summary>
    private void A_save_among_five_thousand_tags_allocates_on_the_ui_thread_what_one_among_five_does_and_reads_no_ref()
    {
        string many = PathNames.Canonical(TestFolders.Create("git-tags-"));
        try
        {
            TestFolders.Prepare(() =>
            {
                File.WriteAllText(Path.Combine(many, "Shop.cs"), Original);
                TestGit.Init(many);
            }, many);
            (long few, int fewReads) = Saves(PathNames.Canonical(folder), 5);
            (long lots, int lotsReads) = Saves(many, 5000);
            TestContext.Current.TestOutputHelper?.WriteLine($"A save allocated {few / 1024:N0} KB on the UI thread among 5 tags, {lots / 1024:N0} KB among 5,000");
            Assert.True(fewReads == 0 && lotsReads == 0, $"Three saves read Git's refs {fewReads} times among 5 tags and {lotsReads} among 5,000, where a save leaves the history as it was");
            Assert.True(lots - few < 32 * 1024,
                $"A save among 5,000 tags allocated {lots / 1024:N0} KB on the UI thread against {few / 1024:N0} KB among 5: a save costs the window the repository's refs");
        }
        finally
        {
            TestFolders.Delete(many);
        }

        // The least a save of Shop.cs allocates on the UI thread from the key to its last read landed, and how often Git's
        // refs were read meanwhile.
        static (long Least, int Reads) Saves(string root, int tags)
        {
            string head = TestGit.Run(root, "rev-parse", "HEAD").Trim();
            string stream = string.Concat(Enumerable.Range(0, tags).Select(i => $"reset refs/tags/tag{i:0000}\nfrom {head}\n\n"));
            ChildResult made = Ui.AwaitPumped(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("git", ["fast-import", "--quiet"], root), stream,
                TimeSpan.FromMinutes(1).Scaled())), "git fast-import", TimeSpan.FromMinutes(1) + TestFolders.Spare);
            Assert.True(made.Succeeded, $"git fast-import made no {tags} tags: {made.Error}");
            MainWindow window = Ui.OpenFolder(root, languageServer: false);
            window.OpenFile(Path.Combine(root, "Shop.cs"));
            window.Perform(AppActions.ShowGit);
            window.Perform(AppActions.FocusEditor);
            Ui.Settle();
            bool heard = false;
            window.FolderWatcher!.Changed += (_, changes) => heard |= changes.Paths.Any(p => Path.GetFileName(p) == "Shop.cs");
            int reads = 0;
            void Started(object? sender, ChildStart start)
            {
                if (start.Command.Contains("for-each-ref", StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref reads);
                }
            }
            long least = long.MaxValue;
            ChildProcesses.Started += Started;
            try
            {
                for (int save = 0; save < 3; save++)
                {
                    Ui.Settle();
                    heard = false;
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
                    window.KeyTextInput("// ");
                    window.Perform(AppActions.Save);
                    Ui.WaitFor(() => heard, "the folder watcher to hear of the save");
                    Ui.Settle();
                    least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                }
            }
            finally
            {
                ChildProcesses.Started -= Started;
            }
            Assert.Equal(tags, TestGit.Run(root, "tag", "--list").Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
            window.Close();
            return (least, reads);
        }
    }

    /// <summary>A commit another program makes reaches the log with the window left as it is: the working tree's top open,
    /// as Git's own folder is heard changing; a folder in it open, whose watcher hears nothing of Git's folder, as the
    /// next file is changed there.</summary>
    private void A_commit_made_elsewhere_reaches_the_log_of_the_working_trees_top_and_of_a_folder_in_it(SharedScope scope)
    {
        Directory.CreateDirectory(Path.Combine(folder, "App"));
        File.WriteAllText(Path.Combine(folder, "App", "App.cs"), "class App { }\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "App");
        foreach ((string open, string what) in new[] { (folder, "the working tree's top"), (Path.Combine(folder, "App"), "a folder in it") })
        {
            MainWindow window = OpenOrSwitchFolder(scope, open, openShop: false);
            window.Perform(AppActions.ShowGit);
            int listed = int.Parse(Git("rev-list", "--count", "HEAD").Trim(), System.Globalization.CultureInfo.InvariantCulture);
            Ui.Landed(() => window.GitLog.Rows.Count == listed, $"the log of {what}");
            string subject = $"Made elsewhere with {what} open";
            Git("commit", "-q", "--allow-empty", "-m", subject);
            File.WriteAllText(Path.Combine(open, "Notes.txt"), $"{subject}\n");
            Ui.WaitFor(() => window.GitLog.Rows.Any(r => r.Commit.Subject == subject),
                () => $"the commit made elsewhere in the log of {what}, which lists {string.Join(", ", window.GitLog.Rows.Select(r => r.Commit.Subject))}");
        }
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

    private void Commit_and_stash_are_off_while_one_runs_so_a_second_press_makes_no_second()
    {
        MainWindow window = Open();
        File.AppendAllText(Path.Combine(folder, "Shop.cs"), "// more\n");
        window.Perform(AppActions.ShowCommit);
        CommitView commit = window.CommitView;
        _ = window.Vcs.RefreshAsync();
        Ui.Landed(() => commit.Chosen.Any(c => c.Name == "Shop.cs"), "Shop.cs listed");
        commit.Message = "More";
        Ui.Settle();
        Avalonia.Controls.Button[] buttons = [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(commit).OfType<Avalonia.Controls.Button>()
            .Where(b => b.Content is "Commit" or "Commit and Push…")];
        Assert.Equal(2, buttons.Length);
        Assert.All(buttons, b => Assert.True(b.IsEnabled));

        // Pressed twice, as a double-click does; the pre-commit hook holds the commit until the second press is made.
        string go = Path.Combine(folder, ".git", "go");
        HoldCommits(go);
        Avalonia.Controls.Button press = buttons.First(b => b.Content is "Commit");
        try
        {
            Ui.Click(press, settle: false);
            Assert.All(buttons, b => Assert.False(b.IsEnabled, "A commit can be pressed again while one runs"));
            // Raised, not clicked: a pointer never reaches a button that is off, and this checks its handler refuses too.
#pragma warning disable RS0030
            press.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
#pragma warning restore RS0030
            Assert.True(window.Status?.StartsWith("Already under way: Committing 1 file", StringComparison.Ordinal) == true,
                $"A second press while the commit runs should be told it is under way, but the status bar says: {window.Status}");
        }
        finally
        {
            File.WriteAllText(go, string.Empty);
        }
        Ui.Landed(() => window.Vcs.Changes.Count == 0 && window.Status?.StartsWith("1 file committed", StringComparison.Ordinal) == true, $"the commit ({window.Status})");
        Assert.Equal("2", Git("rev-list", "--count", "HEAD").Trim());
        // Git reads what the commit did (slower on Windows) before it takes another change; one asked for meanwhile is refused.
        Ui.Landed(() => !window.Vcs.IsBusy, "the commit's end");

        File.AppendAllText(Path.Combine(folder, "Shop.cs"), "// stashed\n");
        commit.Message = "Not now";
        NamePopup stash = window.ShowStash()!;
        Ui.Settle();
        stash.Text = "Later";
        Task first = stash.SubmitAsync();
        Task second = stash.SubmitAsync();
        Assert.All(buttons, b => Assert.False(b.IsEnabled, "A commit can be pressed while a stash runs"));
        Ui.Landed(() => first.IsCompleted && second.IsCompleted, "the stash made");
        Assert.Null(stash.Problem);
        Assert.Single(Git("stash", "list").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        window.Close();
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

    private void Coming_back_to_the_window_reads_no_last_commit_text_again_and_head_moved_elsewhere_moves_every_files_bars_in_one_read(SharedScope scope)
    {
        // Prices.cs has characters of more than a byte before its change, and New.cs, open between the others, no commit.
        const string Prices = "// Prix en €, café crème 😀\nclass Prices\n{\n    decimal euro = 1m;\n}\n";
        File.WriteAllText(Path.Combine(folder, "Prices.cs"), Prices);
        File.WriteAllText(Path.Combine(folder, "A.cs"), "class A { }\n");
        File.WriteAllText(Path.Combine(folder, "B.cs"), "class B { }\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "More");
        File.WriteAllText(Path.Combine(folder, "Prices.cs"), Prices.Replace("1m", "2m", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Original.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Dearer");
        File.WriteAllText(Path.Combine(folder, "New.cs"), "class New { }\n");
        MainWindow window = OpenOrSwitch(scope);
        foreach (string name in new[] { "Prices.cs", "A.cs", "New.cs", "B.cs" })
        {
            window.OpenFile(Path.Combine(folder, name));
        }
        Ui.Settle();
        Task opened = window.Vcs.RefreshAsync();
        Ui.Landed(() => opened.IsCompleted && window.Vcs.Branch == "main", "the working tree read");

        int reads = window.Vcs.HeadReads;
        Task back = window.Vcs.RefreshAsync();
        Ui.Landed(() => back.IsCompleted, "the status read again");
        Assert.True(window.Vcs.HeadReads == reads, $"Coming back to the window read last-commit texts {window.Vcs.HeadReads - reads} times though HEAD had not moved");

        // HEAD moved back a commit, as in a terminal.
        Git("reset", "-q", "--soft", "HEAD~1");
        Ui.WaitFor(() => Bars(window, "Shop.cs").Count > 0 && Bars(window, "Prices.cs").Count > 0, "the bars against the commit HEAD moved to");
        Assert.Equal([new ChangeMark(2, 1, ChangeMarkKind.Modified)], Bars(window, "Shop.cs"));
        Assert.Equal([new ChangeMark(3, 1, ChangeMarkKind.Modified)], Bars(window, "Prices.cs"));
        Assert.All(new[] { "A.cs", "B.cs", "New.cs" }, name => Assert.Empty(Bars(window, name)));
        Assert.True(window.Vcs.HeadReads == reads + 1, $"HEAD moving read the five open files' texts in {window.Vcs.HeadReads - reads} reads, not one");
    }

    /// <summary>A program writing a log git ignores, sixty times 50 ms apart, has the status read for none of it; writing a
    /// file git lists as often has it read no more than once a second, where a read followed the last at once and so ran
    /// for every few writes, the file listed once the writes stop; and the first change after a quiet spell is read at
    /// once, waiting for no pause. Each count begins once the window heard of all that changed before it, which a busy Mac
    /// tells of seconds late.</summary>
    private void A_program_writing_in_the_folder_without_pause_has_the_status_read_a_second_apart_and_its_writes_git_ignores_none(SharedScope scope)
    {
        File.WriteAllText(Path.Combine(folder, ".gitignore"), "logs/\n");
        Git("add", ".gitignore");
        Git("commit", "-q", "-m", "Logs ignored");
        string log = Path.Combine(folder, "logs", "app.log");
        Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        File.WriteAllText(log, "started\n");
        MainWindow window = OpenOrSwitch(scope);
        Task opened = window.Vcs.RefreshAsync();
        Ui.Landed(() => opened.IsCompleted && window.Vcs.Branch == "main", "the working tree read");

        HearAll(window, "opened");
        long reads = window.Vcs.StatusReads;
        Write(log, 60);
        Assert.True(window.Vcs.StatusReads == reads, $"Sixty writes of a log git ignores had the status read {window.Vcs.StatusReads - reads} times");

        string notes = Path.Combine(folder, "notes.txt");
        reads = window.Vcs.StatusReads;
        long began = Stopwatch.GetTimestamp();
        Write(notes, 60);
        double seconds = Stopwatch.GetElapsedTime(began).TotalSeconds;
        long made = window.Vcs.StatusReads - reads;
        TestContext.Current.TestOutputHelper?.WriteLine($"Sixty writes of a file git lists, over {seconds:F1} s: {made} status reads, {window.Vcs.PausedReads} paused");
        Assert.True(made <= seconds + 2, $"Sixty writes of a file git lists, over {seconds:F1} s, had the status read {made} times, not a second apart");
        Assert.Contains(window.Vcs.Changes, c => c.Name == "notes.txt");

        string late = Path.Combine(folder, "logs", "late.txt");
        File.WriteAllText(late, "late\n");
        HearAll(window, "written");
        Ui.Hold(TimeSpan.FromSeconds(2), "a quiet spell past the pause between reads");
        (reads, long paused) = (window.Vcs.StatusReads, window.Vcs.PausedReads);
        // Moved in as it is, so it comes as one change, where one made and then written may come as two.
        File.Move(late, Path.Combine(folder, "late.txt"));
        Ui.WaitFor(() => window.Vcs.Changes.Any(c => c.Name == "late.txt"), "the file written after a quiet spell listed");
        Assert.True(window.Vcs.StatusReads > reads && window.Vcs.PausedReads == paused, "The first change after a quiet spell waited for the pause between reads");

        // A program's writes, 50 ms apart, then the window's work landed.
        static void Write(string path, int times)
        {
            for (int write = 0; write < times; write++)
            {
                File.AppendAllText(path, $"line {write}\n");
                Ui.Hold(TimeSpan.FromMilliseconds(50), "a program's next write");
            }
            Ui.Settle();
        }
    }

    /// <summary>With the system's word of changes held back, as a busy machine's comes seconds late, the branches panel has at
    /// once a branch the window made and a worktree another program added, which Open Worktree… just read; the word of both,
    /// once it comes, has nothing read again; and what another program does after it is read, a merge of no file's too, its end
    /// where that alone is written, and its start and end where the window read between them before the system told of either.</summary>
    private void What_the_window_did_or_read_itself_shows_at_once_and_costs_nothing_as_the_system_tells_of_it_late()
    {
        File.WriteAllText(Path.Combine(folder, ".gitignore"), "logs/\n");
        Git("add", ".gitignore");
        Git("commit", "-q", "-m", "Logs ignored");
        string added = Path.Combine(TestFolders.Create("git-late-"), "w");
        MainWindow window = Open();
        try
        {
            window.Perform(AppActions.ShowGit);
            HearAll(window, "opened");
            long reads;
            using (window.FolderWatcher!.HoldBack())
            {
                Assert.True(Ui.Await(window.Vcs.NewBranchAtAsync("late", "HEAD"), "the branch made").Succeeded, window.Status);
                Ui.Landed(() => window.GitBranches.Branches.Any(b => b.Name == "late"), "the branch it made in the branches panel, the system's word of it held back");
                Git("worktree", "add", "-q", "-b", "w", added);
                Assert.True(window.Perform(AppActions.Worktrees), window.Status);
                Ui.WaitFor(() => window.Popup is WorktreesPopup, () => $"Open Worktree's list: the status bar says \"{window.Status}\"");
                Ui.Press(window, "ESCAPE");
                Ui.Landed(() => window.GitBranches.Worktrees.Any(w => !w.IsMain), "the worktree its list just read in the branches panel, the system's word of it held back");
                Ui.WaitFor(() => window.FolderWatcher.HeldBack > 0, "the system to tell of the changes held back");
                reads = window.Vcs.StatusReads;
            }
            IReadOnlyList<FolderChanges> heard = HearAll(window, "late");
            // Changes the system dropped, as a Mac far behind does, may have been anything's: they are read again, rightly.
            Assert.True(window.Vcs.StatusReads == reads || heard.Any(changes => changes.Lost || changes.Overflowed),
                $"The system's late word of what the window had read already had the status read {window.Vcs.StatusReads - reads} times more, told of {string.Join("; ", heard.SelectMany(changes => changes.Paths))}");

            // Another program's change is read, a merge that changes no file and its end too, which leave the index as it was.
            TestGit.Run(added, "commit", "-q", "--allow-empty", "-m", "Made in the worktree");
            Merge();
            Ui.WaitFor(() => window.Vcs.Merge.Operation == MergeOperation.Merge, "another program's merge, which changes no file, to be shown under way");
            Git("merge", "--abort");
            Ui.WaitFor(() => window.Vcs.Merge.Operation == MergeOperation.None, "its end to be shown");
            Merge();
            Ui.WaitFor(() => window.Vcs.Merge.Operation == MergeOperation.Merge, "a second merge to be shown under way");
            Git("merge", "--quit");
            Ui.WaitFor(() => window.Vcs.Merge.Operation == MergeOperation.None, "the end of a merge let go of, which writes neither the index nor a ref, to be shown");
            using (window.FolderWatcher.HoldBack())
            {
                TaskCompletionSource asks = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Task begun = window.Vcs.HoldNextRead(asks.Task);
                Task between = window.Vcs.RefreshAsync();
                Ui.PumpUntil(() => begun.IsCompleted, "the read to begin");
                Merge();
                asks.SetResult();
                Ui.Await(between, "the read of the merge begun under it");
                Assert.True(window.Vcs.Merge.Operation == MergeOperation.Merge, "The read passed over the merge begun before it asked git, so what was to be checked was not");
                Git("merge", "--abort");
                Ui.WaitFor(() => window.FolderWatcher.HeldBack > 0, "the system to tell of the merge and its end, held back");
            }
            Ui.WaitFor(() => window.Vcs.Merge.Operation == MergeOperation.None, "the end of a merge read half way, told of late with its start, to be shown");
            reads = window.Vcs.StatusReads;
            Git("commit", "-q", "--allow-empty", "-m", "Made outside");
            Ui.WaitFor(() => window.Vcs.StatusReads > reads, "another program's commit read as the system tells of it");
        }
        finally
        {
            window.Close();
        }

        // The worktree's branch merged by another program, no file changed, and left uncommitted.
        void Merge() => Git("merge", "-q", "-s", "ours", "--no-commit", "w");
    }

    /// <summary>What changed until now heard of by the window, as the system tells of changes in their order: a file made last
    /// in logs, which git is to ignore. What it heard.</summary>
    private IReadOnlyList<FolderChanges> HearAll(MainWindow window, string last)
    {
        List<FolderChanges> all = [];
        EventHandler<FolderChanges> hears = (_, changes) => all.Add(changes);
        window.FolderWatcher!.Changed += hears;
        Directory.CreateDirectory(Path.Combine(folder, "logs"));
        File.WriteAllText(Path.Combine(folder, "logs", last), "\n");
        Ui.WaitFor(() => all.Any(changes => changes.Lost || changes.Paths.Any(path => Path.GetFileName(path) == last)), $"the window to hear of {last}, and so of all that changed before it");
        Ui.Settle();
        window.FolderWatcher.Changed -= hears;
        return all;
    }

    private static IReadOnlyList<ChangeMark> Bars(MainWindow window, string name) =>
        window.EditorArea.Documents.First(d => d.Name == name).ChangeMarks;

    /// <summary>A path as the hook's shell and git's configuration take it on every system.</summary>
    private static string Unix(string path) => path.Replace('\\', '/');

    private static Avalonia.Controls.ListBox Find(Avalonia.Controls.Control view, object rows) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(view).OfType<Avalonia.Controls.ListBox>().First(l => ReferenceEquals(l.ItemsSource, rows));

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

    private MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(Path.Combine(folder, "Shop.cs"));
        Ui.Settle();
        return window;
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

    /// <summary>Gives the repository a pre-commit hook that holds each commit until <paramref name="go"/> is there, a minute
    /// at most, so a commit is surely under way while a test acts.</summary>
    private void HoldCommits(string go)
    {
        string hook = Path.Combine(folder, ".git", "hooks", "pre-commit");
        Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        // Git runs a hook in the working tree's top folder, so the path from there is the hook's on every system.
        string wait = Path.GetRelativePath(folder, go).Replace('\\', '/');
        File.WriteAllText(hook, $"#!/bin/sh\ni=0\nwhile [ ! -f '{wait}' ] && [ $i -lt 600 ]; do sleep 0.1; i=$((i + 1)); done\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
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

    /// <summary>Shows the open file's diff, typed in on its right side, and closes it: the diff gone, held by nothing here.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference<DiffView> DiffAndClose(MainWindow window)
    {
        Passenger.App.Workspace.OpenDocument file = window.EditorArea.Active!;
        Task<IDiffHost?> opening = window.ShowDiffAsync(file.Path);
        IDiffHost diff = Ui.Landed(opening, "the diff open")!;
        DiffView view = OpenDiffs.ViewOf(diff);
        Assert.Same(file.Text, view.Right.Document);
        view.Right.Focus();
        OpenDiffs.KeysOf(diff).KeyTextInput("// ");
        Ui.Landed(() => view.Hunks.Count == 1, "the difference typed");
        diff.Close();
        Ui.Settle();
        OpenDiffs.None(window, "Closed, the diff stayed");
        return new WeakReference<DiffView>(view);
    }

    private static IReadOnlyList<ChangeMark> Marks(MainWindow window) => window.EditorArea.Active?.ChangeMarks ?? [];

    private static string Text(MainWindow window) => window.EditorArea.Active!.Text.Snapshot.ToString();

    /// <summary>Whether colours give the word at an offset a field's colour.</summary>
    private static bool Field(IHighlighter? colours, TextSnapshot text, int at) =>
        colours?.GetSpans(text, at, 1).Any(s => s.Start == at && s.Kind == TokenKind.Field) == true;

    /// <summary>What each stash says, the newest first.</summary>
    private string[] Stashes() => Git("stash", "list", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private string Git(params string[] arguments) => TestGit.Run(folder, arguments);

    /// <summary>The base Shop.cs repository made once per run and copied into each instance's folder.</summary>
    private static string TemplateFolder()
    {
        lock (TemplateGate)
        {
            if (templateFolder is not null && Directory.Exists(templateFolder))
            {
                return templateFolder;
            }
            string made = TestFolders.Unowned("git-template-");
            TestFolders.Prepare(() =>
            {
                File.WriteAllText(Path.Combine(made, "Shop.cs"), Original);
                TestGit.Init(made);
            }, made);
            templateFolder = made;
            return made;
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }
            string destination = Path.Combine(target, Path.GetFileName(file));
            File.Copy(file, destination, overwrite: true);
            if (OperatingSystem.IsWindows() && (File.GetAttributes(destination) & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(destination, FileAttributes.Normal);
            }
        }
        foreach (string directory in Directory.EnumerateDirectories(source))
        {
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }
}
