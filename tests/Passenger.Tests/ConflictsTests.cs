using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>Merge conflicts resolved through the window, over real working trees: a merge's conflicted files listed
/// under the Commit window's Merge Conflicts and in the Conflicts dialog, one taken whole from a side and the other
/// merged in the three-way window (its non-conflicting changes in one go, the conflict by its arrow, a simple one by
/// the magic wand, all undoable) and written, git marking each resolved and the commit finishing the merge; a rebase's
/// sides named by their branches as Update Project stops on them, and the rebase going on once they are resolved; an
/// unstash's conflict; a file in conflict saying so over its text, its Merge… opening the merge window, and Commit greyed
/// while any is.</summary>
public sealed class ConflictsTests : IDisposable
{
    private const string Shop = "class Shop\n{\n    int count;\n\n    void Add() { count++; }\n}\n";

    private const string Prices = "class Prices\n{\n    int Base() => 10;\n\n    int Tax() => 2;\n\n    int Discount() => 0;\n\n    int Shipping() => 5;\n\n    int Total() => Base() + Tax() - Discount() + Shipping();\n}\n";

    private readonly string folder = TestFolders.Create("conflicts-");

    public ConflictsTests() => TestFolders.Prepare(() =>
    {
        File.WriteAllText(Path.Combine(folder, "Shop.cs"), Shop);
        File.WriteAllText(Path.Combine(folder, "Prices.cs"), Prices);
        TestGit.Init(folder);
    }, folder);

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>The gate's conflicts as one flow: a merge's conflicts listed and resolved whole or in the merge window
    /// with the commit finishing the merge, a file a side deleted kept or deleted whole, Resolve Simple Conflicts
    /// merging a line's different words, Update Project stopped by a rebase's conflict naming each side by its branch,
    /// and an unstash's conflict taking the stashed change, each step the gate test it names in an instance of its
    /// own.</summary>
    [Gate]
    [AvaloniaFact]
    public void Conflicts_of_a_merge_a_rebase_or_an_unstash_are_listed_resolved_and_finished()
    {
        Flow.StepApart<ConflictsTests>("a merges conflicts are listed and resolved whole or in the merge window and the commit finishes the merge", t => t.A_merges_conflicts_are_listed_and_resolved_whole_or_in_the_merge_window_and_the_commit_finishes_the_merge());
        Flow.StepApart<ConflictsTests>("a file a side deleted is kept or deleted whole from the commit window never merged into an empty file", t => t.A_file_a_side_deleted_is_kept_or_deleted_whole_from_the_commit_window_never_merged_into_an_empty_file());
        Flow.StepApart<ConflictsTests>("resolve simple conflicts merges a lines different words undo takes it back and the keys take a side", t => t.Resolve_simple_conflicts_merges_a_lines_different_words_undo_takes_it_back_and_the_keys_take_a_side());
        Flow.StepApart<ConflictsTests>("an edit across two changes of a merge leaves each to be taken and none is counted that is not in", t => t.An_edit_across_two_changes_of_a_merge_leaves_each_to_be_taken_and_none_is_counted_that_is_not_in());
        Flow.StepApart<ConflictsTests>("update project stopped by a rebases conflict names each side by its branch and the rebase goes on once it is resolved", t => t.Update_project_stopped_by_a_rebases_conflict_names_each_side_by_its_branch_and_the_rebase_goes_on_once_it_is_resolved());
        Flow.StepApart<ConflictsTests>("an unstash that conflicts opens the conflicts dialog on the stash and accept theirs takes the stashed change", t => t.An_unstash_that_conflicts_opens_the_conflicts_dialog_on_the_stash_and_accept_theirs_takes_the_stashed_change());
    }

    /// <summary>Conflicts beyond the gate's as one flow, each step one test's check in an instance of its own: a binary
    /// file never merged, a Windows-1252 file written back in 1252 with CRLF, a last line break one side added, a
    /// resolved rebase said, a cherry-pick or revert aborted by its own abort, a side's edits greyed, a file in
    /// conflict saying so, the merge window's panes wrapped by Soft-Wrap, and Commit greyed until it is resolved.</summary>
    [AvaloniaFact]
    public void A_conflict_is_resolved_into_each_sides_bytes_and_nothing_is_committed_or_changed_until_it_is()
    {
        Flow.StepApart<ConflictsTests>("a binary files conflict is never merged and accept yours or theirs keeps that sides bytes", t => t.A_binary_files_conflict_is_never_merged_and_accept_yours_or_theirs_keeps_that_sides_bytes());
        Flow.StepApart<ConflictsTests>("a Windows 1252 file merged under core autocrlf shows each sides letters and is written in 1252 with CRLF", t => t.A_Windows_1252_file_merged_under_core_autocrlf_shows_each_sides_letters_and_is_written_in_1252_with_CRLF());
        Flow.StepApart<ConflictsTests>("a last line break one side added is a change the merge window takes into the file it writes", t => t.A_last_line_break_one_side_added_is_a_change_the_merge_window_takes_into_the_file_it_writes());
        Flow.StepApart<ConflictsTests>("a rebase whose conflict is resolved is said in the commit window whose commit never goes beside it", t => t.A_rebase_whose_conflict_is_resolved_is_said_in_the_commit_window_whose_commit_never_goes_beside_it());
        Flow.StepApart<ConflictsTests>("a cherry pick or a revert stopped for conflicts is aborted by its own abort and head is as it was", t => t.A_cherry_pick_or_a_revert_stopped_for_conflicts_is_aborted_by_its_own_abort_and_head_is_as_it_was());
        Flow.StepApart<ConflictsTests>("every action of the edit menu that would change a merges side greys saying the result takes changes", t => t.Every_action_of_the_edit_menu_that_would_change_a_merges_side_greys_saying_the_result_takes_changes());
        Flow.StepApart<ConflictsTests>("a file in conflict says so over its text and its Merge opens the merge window in the editors size writing nothing until applied", t => t.A_file_in_conflict_says_so_over_its_text_and_its_Merge_opens_the_merge_window_in_the_editors_size_writing_nothing_until_applied());
        Flow.StepApart<ConflictsTests>("a merges Soft Wrap wraps its three panes with each change still facing itself by its Settings menu and the keys", t => t.A_merges_Soft_Wrap_wraps_its_three_panes_with_each_change_still_facing_itself_by_its_Settings_menu_and_the_keys());
        Flow.StepApart<ConflictsTests>("a merge is aborted though a solved file was changed since, the question naming what goes and Local History keeping it", t => t.A_merge_is_aborted_though_a_solved_file_was_changed_since_the_question_naming_what_goes_and_Local_History_keeping_it());
        Flow.StepApart<ConflictsTests>("Apply Changes with a conflict open goes back to it by Enter and a solved one opens again until the merge is committed", t => t.Apply_Changes_with_a_conflict_open_goes_back_to_it_by_Enter_and_a_solved_one_opens_again_until_the_merge_is_committed());
        Flow.StepApart<ConflictsTests>("commit is greyed saying why while a file is in conflict and takes a press once it is resolved", t => t.Commit_is_greyed_saying_why_while_a_file_is_in_conflict_and_takes_a_press_once_it_is_resolved());
    }

    private void A_merges_conflicts_are_listed_and_resolved_whole_or_in_the_merge_window_and_the_commit_finishes_the_merge()
    {
        // Both branches change Base and count; main changes Discount too, the feature Shipping.
        Git("switch", "-q", "-c", "feature");
        Write("Shop.cs", Shop.Replace("int count", "short count", StringComparison.Ordinal));
        Write("Prices.cs", Prices.Replace("Base() => 10", "Base() => 12", StringComparison.Ordinal).Replace("Shipping() => 5", "Shipping() => 7", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Feature prices");
        Git("switch", "-q", "main");
        Write("Shop.cs", Shop.Replace("int count", "long count", StringComparison.Ordinal));
        Write("Prices.cs", Prices.Replace("Base() => 10", "Base() => 11", StringComparison.Ordinal).Replace("Discount() => 0", "Discount() => 1", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Main prices");
        Conflicting("merge", "feature");

        MainWindow window = Open();
        CommitView commit = window.CommitView;
        Ui.Landed(() => commit.Rows.OfType<CommitGroup>().Any(g => g.Name == "Merge Conflicts"), "the Merge Conflicts group");
        CommitGroup conflicts = commit.Rows.OfType<CommitGroup>().Single(g => g.Name == "Merge Conflicts");
        Assert.Equal(["Prices.cs", "Shop.cs"], conflicts.Rows.Select(r => r.Change.Name));
        Assert.DoesNotContain(commit.Chosen, c => c.Kind == ChangeKind.Conflicted);
        Assert.Equal("Merge branch 'feature'", commit.Message);
        Assert.Equal(Refusals.CommitWithConflicts.Shown, CommitRefused(window));

        Assert.True(window.Perform(AppActions.ResolveConflicts), window.Status);
        Ui.Settle();
        ConflictsDialog dialog = DialogButtonsTests.Check(Assert.IsType<ConflictsDialog>(window.Frontmost));
        Assert.Equal("Merging branch feature into branch main", dialog.Description);
        Assert.Equal(["Name", "Yours (main)", "Theirs (feature)"], dialog.Columns);
        Assert.Equal(["Prices.cs Modified Modified", "Shop.cs Modified Modified"], dialog.Rows.Select(r => $"{r.Conflict.Name} {r.Yours} {r.Theirs}"));

        dialog.Chosen = [dialog.Rows.Single(r => r.Conflict.Name == "Shop.cs")];
        Press(dialog, "Accept Theirs");
        Ui.Landed(() => dialog.Rows.Count == 1, "Shop.cs gone from the dialog's list");
        Assert.Equal(Shop.Replace("int count", "short count", StringComparison.Ordinal), Read("Shop.cs"));
        Assert.Equal(["Prices.cs"], Unmerged());

        dialog.Chosen = [dialog.Rows.Single()];
        Press(dialog, "Merge…");
        Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window");
        MergeWindow merge = DialogButtonsTests.Check((MergeWindow)window.Frontmost);
        MergeView view = merge.View;
        Assert.Equal("Merge Revisions for Prices.cs", merge.Title);
        Assert.Equal(("Your version, branch main", "Changes from branch feature"), (view.Texts.Sides.LeftTitle.English, view.Texts.Sides.RightTitle.English));
        Assert.Equal(Prices, view.ResultText);
        Assert.Equal([true, false, false], view.Changes.Select(c => c.IsConflict));
        Assert.Equal((2, 1), (view.UnresolvedChanges, view.UnresolvedConflicts));

        Press(merge, "Apply All Non-Conflicting Changes");
        Assert.Contains("Discount() => 1;", view.ResultText, StringComparison.Ordinal);
        Assert.Contains("Shipping() => 7;", view.ResultText, StringComparison.Ordinal);
        Assert.Equal((0, 1), (view.UnresolvedChanges, view.UnresolvedConflicts));

        Click(merge, view, view.IconAt(0, MergeSide.Left, ignore: false));
        string merged = Prices.Replace("Base() => 10", "Base() => 11", StringComparison.Ordinal).Replace("Discount() => 0", "Discount() => 1", StringComparison.Ordinal)
            .Replace("Shipping() => 5", "Shipping() => 7", StringComparison.Ordinal);
        Assert.Equal(merged, view.ResultText);
        Assert.Equal((0, 1), (view.UnresolvedChanges, view.UnresolvedConflicts));
        Assert.Null(view.IconAt(0, MergeSide.Left, ignore: false));
        Click(merge, view, view.IconAt(0, MergeSide.Right, ignore: true));
        Assert.Equal(merged, view.ResultText);
        Assert.Equal((0, 0), (view.UnresolvedChanges, view.UnresolvedConflicts));
        Assert.Null(view.IconAt(0, MergeSide.Right, ignore: false));

        Press(merge, "Apply Changes");
        Ui.Landed(() => !merge.IsVisible && !dialog.IsVisible && window.ConflictsWindow is null, "the merge window and the dialog closed");
        Assert.True(merge.Resolved);
        Assert.Equal(merged, Read("Prices.cs"));
        Assert.Empty(Unmerged());
        Assert.DoesNotContain(window.Vcs.Changes, c => c.Kind == ChangeKind.Conflicted);

        Assert.Equal("Merge branch 'feature'", commit.Message);
        Task<bool> committed = commit.CommitAsync(push: false);
        Assert.True(Ui.Landed(committed, "the merge committed"), window.Status);
        Assert.Equal(3, Git("rev-list", "--parents", "-n", "1", "HEAD").Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.False(File.Exists(Path.Combine(folder, ".git", "MERGE_HEAD")), "The merge was still under way after its commit");
        Assert.Equal("Merge branch 'feature'", Git("log", "-1", "--format=%s").Trim());
        string left = Git("status", "--porcelain").Trim();
        Assert.True(left.Length == 0, $"The merge's commit left changes behind: {left}\n{Git("diff")}");
        window.Close();
    }

    /// <summary>Apply Changes with a conflict not solved says which line would have neither side's change (#3597): Enter goes
    /// back to that conflict, nothing written, and Save Anyway writes it. Marked solved so, the file is opened again in
    /// conflict with both sides whole, its text on disk as it was saved, until the merge's commit.</summary>
    private void Apply_Changes_with_a_conflict_open_goes_back_to_it_by_Enter_and_a_solved_one_opens_again_until_the_merge_is_committed()
    {
        string mine = Prices.Replace("Base() => 10", "Base() => 11", StringComparison.Ordinal).Replace("Discount() => 0", "Discount() => 1", StringComparison.Ordinal);
        Git("switch", "-q", "-c", "feature");
        Write("Prices.cs", Prices.Replace("Base() => 10", "Base() => 12", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Feature prices");
        Git("switch", "-q", "main");
        Write("Prices.cs", mine);
        Git("commit", "-q", "-am", "Main prices");
        Conflicting("merge", "feature");
        string marked = Read("Prices.cs");

        MainWindow window = Open();
        string prices = PathNames.Canonical(Path.Combine(folder, "Prices.cs"));
        Ui.Landed(() => window.Vcs.Conflicts.Any(c => c.Path == prices), "Prices.cs in conflict");
        Assert.False(window.Perform(AppActions.ReopenConflict), "Reopen Conflict ran with no conflict solved");
        Task<bool> merging = window.MergeAsync(prices);
        MergeWindow merge = Merging();
        Press(merge, "Apply Changes");
        ConfirmDialog question = DialogButtonsTests.Check(Assert.IsType<ConfirmDialog>(window.Frontmost));
        string asked = VcsWords.ConflictLeftAsBefore(line: 3, lines: 1, changes: 1).Shown;
        Assert.True(question.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == asked), $"The question before a conflict is saved unsolved does not say: {asked}");
        Ui.Press(question, "ENTER");
        Assert.True(!question.IsVisible && merge.IsVisible && Read("Prices.cs") == marked && Unmerged() is ["Prices.cs"], "Enter saved a conflict with neither side's change in it");
        Assert.True(merge.View.Result.IsFocused && merge.View.Result.CaretPosition.Line == 2, $"Going back to the conflict left the caret on line {merge.View.Result.CaretPosition.Line + 1}, not the conflict's");

        Press(merge, "Apply Changes");
        Press(Assert.IsType<ConfirmDialog>(window.Frontmost), VcsWords.SaveAnyway.Shown);
        Assert.True(Ui.Landed(merging, "the conflict saved as it was"), window.Status);
        Assert.True(Read("Prices.cs") == Prices && Unmerged().Length == 0, "Save Anyway did not write the lines as they were before both changes, or left the conflict");

        window.OpenFile(prices);
        Ui.Landed(() => window.Vcs.SolvedConflicts.Contains(prices), "Prices.cs among the conflicts solved");
        Assert.True(window.Perform(AppActions.ReopenConflict), window.Status);
        merge = Merging();
        Assert.True(Read("Prices.cs") == Prices && Unmerged() is ["Prices.cs"], "Opened again, the conflict is not Git's, or the file saved was written over");
        Assert.True(merge.View.Texts.Left == mine && merge.View.UnresolvedConflicts == 1, "Opened again, the conflict lacks yours or is solved");
        Press(merge, "Accept Left");
        Ui.Landed(() => !merge.IsVisible && Unmerged().Length == 0 && window.Vcs.SolvedConflicts.Contains(prices), "yours taken");
        Assert.Equal(mine, Read("Prices.cs"));

        Git("commit", "-q", "--no-edit");
        Ui.Await(window.Vcs.RefreshAsync(), "Git read after the merge's commit");
        Assert.True(window.Vcs.SolvedConflicts.Count == 0 && !window.Perform(AppActions.ReopenConflict), "A conflict of a merge already committed can still be opened again");
        window.Close();

        MergeWindow Merging()
        {
            Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window over Prices.cs");
            return (MergeWindow)window.Frontmost!;
        }
    }

    /// <summary>A file one side deleted, or that both renamed apart, has nothing to merge: the Commit window's double-click
    /// and its Merge... show it chosen in the Conflicts dialog, the status bar saying which side keeps it, and there it is
    /// kept or deleted whole, never written as an empty file.</summary>
    private void A_file_a_side_deleted_is_kept_or_deleted_whole_from_the_commit_window_never_merged_into_an_empty_file()
    {
        const string Old = "class Old\n{\n}\n";
        Write("Old.cs", Old);
        Git("add", "Old.cs");
        Git("commit", "-q", "-m", "Old");
        // The feature deletes Shop.cs, changes Prices.cs and renames Old.cs; main the other way round, and renames it apart.
        Git("switch", "-q", "-c", "feature");
        Git("rm", "-q", "Shop.cs");
        Write("Prices.cs", Prices.Replace("Base() => 10", "Base() => 12", StringComparison.Ordinal));
        Git("mv", "Old.cs", "Feature.cs");
        Git("commit", "-q", "-am", "Feature");
        Git("switch", "-q", "main");
        string mainShop = Shop.Replace("int count", "long count", StringComparison.Ordinal);
        Write("Shop.cs", mainShop);
        Git("rm", "-q", "Prices.cs");
        Git("mv", "Old.cs", "Main.cs");
        Git("commit", "-q", "-am", "Main");
        Conflicting("merge", "feature");

        MainWindow window = Open();
        window.Perform(AppActions.ShowCommit);
        CommitView commit = window.CommitView;
        ListBox changes = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(commit).OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, commit.Rows));
        Ui.Landed(() => commit.Rows.OfType<CommitGroup>().Any(g => g.Name == "Merge Conflicts" && g.Rows.Count == 5), "the five files in conflict under Merge Conflicts");

        Ui.DoubleClick(Ui.Row(changes, Row(commit, "Shop.cs")));
        ConflictsDialog dialog = Chosen(window, "Shop.cs", "Modified Deleted");
        Assert.Equal("Shop.cs is only in yours, so there is nothing to merge: Accept Yours keeps it, Accept Theirs deletes it", window.Status);
        Press(dialog, "Accept Yours");
        Ui.Landed(() => !Unmerged().Contains("Shop.cs"), "Shop.cs resolved");
        Assert.Equal(mainShop, Read("Shop.cs"));
        Press(dialog, "Close");

        changes.SelectedItem = Row(commit, "Prices.cs");
        Ui.ChooseFromMenu(changes, "Merge…");
        dialog = Chosen(window, "Prices.cs", "Deleted Modified");
        Assert.Equal("Prices.cs is only in theirs, so there is nothing to merge: Accept Theirs keeps it, Accept Yours deletes it", window.Status);
        Press(dialog, "Accept Yours");
        Ui.Landed(() => !Unmerged().Contains("Prices.cs"), "Prices.cs resolved");
        Assert.False(File.Exists(Path.Combine(folder, "Prices.cs")), "Accept Yours of a file yours deleted left it on disk");
        Press(dialog, "Close");

        Ui.DoubleClick(Ui.Row(changes, Row(commit, "Old.cs")));
        dialog = Chosen(window, "Old.cs", "Deleted Deleted");
        Assert.Equal("Old.cs is in neither side, so there is nothing to merge: Accept Yours or Accept Theirs deletes it", window.Status);
        Press(dialog, "Accept Theirs");
        Ui.Landed(() => !Unmerged().Contains("Old.cs"), "Old.cs resolved");
        Assert.False(File.Exists(Path.Combine(folder, "Old.cs")), "Resolving a file both sides deleted brought it back");

        dialog.Chosen = [.. dialog.Rows];
        Press(dialog, "Accept Yours");
        Ui.Landed(() => window.ConflictsWindow is null, "the dialog closed with nothing left in conflict");
        Assert.Empty(Unmerged());
        Assert.True(window.Frontmost is not MergeWindow, "A merge window opened on a file a side lacks");

        Task<bool> committed = commit.CommitAsync(push: false);
        Assert.True(Ui.Landed(committed, "the merge committed"), window.Status);
        Assert.Equal(["Main.cs", "Shop.cs"], Git("ls-files").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(Old, Git("show", "HEAD:Main.cs"));
        window.Close();
    }

    /// <summary>A binary file both sides changed has no lines to merge: Merge… is off for it and, asked for, shows it chosen
    /// in the Conflicts dialog saying so, and Accept Theirs or Accept Yours keeps that side's bytes, staged as they are.</summary>
    private void A_binary_files_conflict_is_never_merged_and_accept_yours_or_theirs_keeps_that_sides_bytes()
    {
        static byte[] Image(byte mark) => [0x89, (byte)'P', (byte)'N', (byte)'G', 0, 1, 2, mark, 0];
        string image = Path.Combine(folder, "image.png");
        string icon = Path.Combine(folder, "icon.png");
        File.WriteAllBytes(image, Image(0));
        File.WriteAllBytes(icon, Image(0));
        Git("add", "-A");
        Git("commit", "-q", "-m", "Images");
        Git("switch", "-q", "-c", "feature");
        File.WriteAllBytes(image, Image(2));
        File.WriteAllBytes(icon, Image(2));
        Git("commit", "-q", "-am", "Feature images");
        Git("switch", "-q", "main");
        File.WriteAllBytes(image, Image(1));
        File.WriteAllBytes(icon, Image(1));
        Git("commit", "-q", "-am", "Main images");
        Conflicting("merge", "feature");

        MainWindow window = Open();
        Ui.Landed(() => window.Vcs.Conflicts.Count == 2 && window.Vcs.Conflicts.All(c => c.IsBinary), "the two images in conflict, binary");
        Assert.False(Ui.Await(window.MergeAsync(PathNames.Canonical(image)), "Merge… on image.png"), "image.png was merged");
        ConflictsDialog dialog = Chosen(window, "image.png", "Modified Modified");
        Assert.Equal("image.png is binary, so it has no lines to merge: Accept Yours or Accept Theirs keeps that side's file whole", window.Status);
        Assert.True(window.Frontmost is not MergeWindow, "A merge window opened on a binary file");
        // Enter in the dialog says the same of another, and that several are not merged at once.
        ListBox listed = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog).OfType<ListBox>().Single();
        Ui.Click(Ui.Row(listed, dialog.Rows.Single(r => r.Conflict.Name == "icon.png")));
        Assert.Equal(string.Empty, dialog.Problem);
        Ui.Press(dialog, "ENTER");
        Assert.Equal(VcsWords.BinaryNoLinesToMerge("icon.png").Shown, dialog.Problem);
        dialog.Chosen = [.. dialog.Rows];
        Ui.Press(dialog, "ENTER");
        Assert.Equal(VcsWords.MergesOneFile.Shown, dialog.Problem);
        dialog.Chosen = [dialog.Rows.Single(r => r.Conflict.Name == "image.png")];

        Press(dialog, "Accept Theirs");
        Ui.Landed(() => !Unmerged().Contains("image.png"), "image.png resolved");
        Assert.Equal(Image(2), File.ReadAllBytes(image));
        Assert.Equal(Git("hash-object", "image.png").Trim(), Git("rev-parse", ":image.png").Trim());

        dialog.Chosen = [dialog.Rows.Single()];
        Press(dialog, "Accept Yours");
        Ui.Landed(() => window.ConflictsWindow is null, "the dialog closed with nothing left in conflict");
        Assert.Equal(Image(1), File.ReadAllBytes(icon));
        Assert.Equal(Git("hash-object", "icon.png").Trim(), Git("rev-parse", ":icon.png").Trim());
        window.Close();
    }

    private void A_Windows_1252_file_merged_under_core_autocrlf_shows_each_sides_letters_and_is_written_in_1252_with_CRLF()
    {
        // Git keeps the file with LF and checks it out with CRLF; its letters are Windows-1252's, € and “ ” among them.
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        System.Text.Encoding cp1252 = System.Text.Encoding.GetEncoding(1252);
        const string Menu = "Café: 5 €\r\nTea: 2 €\r\nCake: 3 €\r\n";
        string mine = Menu.Replace("Café: 5", "Café “noir”: 6", StringComparison.Ordinal);
        string theirs = Menu.Replace("Café: 5", "Café – au lait: 7", StringComparison.Ordinal).Replace("Cake: 3", "Cake: 4", StringComparison.Ordinal);
        string menu = Path.Combine(folder, "Menu.txt");
        Git("config", "core.autocrlf", "true");
        File.WriteAllBytes(menu, cp1252.GetBytes(Menu));
        Git("add", "Menu.txt");
        Git("commit", "-q", "-m", "Menu");
        Git("switch", "-q", "-c", "feature");
        File.WriteAllBytes(menu, cp1252.GetBytes(theirs));
        Git("commit", "-q", "-am", "Feature menu");
        Git("switch", "-q", "main");
        File.WriteAllBytes(menu, cp1252.GetBytes(mine));
        Git("commit", "-q", "-am", "Main menu");
        Conflicting("merge", "feature");

        MainWindow window = Open();
        Ui.Landed(() => window.Vcs.Conflicts.Any(c => c.Path == PathNames.Canonical(menu)), "Menu.txt in conflict");
        Task<bool> merging = window.MergeAsync(PathNames.Canonical(menu));
        Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window");
        MergeWindow merge = (MergeWindow)window.Frontmost;
        MergeView view = merge.View;
        Assert.Equal((mine, Menu, theirs), (view.Texts.Left, view.ResultText, view.Texts.Right));
        // Each change's arrow and X say what they do, the arrow with the keys that accept the change at the caret.
        Assert.Empty(UiRulesTests.Untold(view));
        string[] tips = [.. view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => ToolTip.GetTip(b) as string ?? string.Empty)];
        Assert.Contains(tips, t => t.StartsWith("Accept Left Side (", StringComparison.Ordinal));
        Assert.Contains("Ignore Right Side", tips);

        Press(merge, "Apply All Non-Conflicting Changes");
        Click(merge, view, view.IconAt(0, MergeSide.Left, ignore: false));
        Click(merge, view, view.IconAt(0, MergeSide.Right, ignore: true));
        Press(merge, "Apply Changes");
        Assert.True(Ui.Landed(merging, "the merge window closed"), window.Status);
        string merged = mine.Replace("Cake: 3", "Cake: 4", StringComparison.Ordinal);
        Assert.True(File.ReadAllBytes(menu).AsSpan().SequenceEqual(cp1252.GetBytes(merged)),
            $"The merge's result was not written in Windows-1252 with CRLF: {Convert.ToHexString(File.ReadAllBytes(menu))}");
        Assert.Empty(Unmerged());
        window.Close();
    }

    private void Resolve_simple_conflicts_merges_a_lines_different_words_undo_takes_it_back_and_the_keys_take_a_side()
    {
        // One line, changed by each side in a different word.
        Git("switch", "-q", "-c", "feature");
        Write("Shop.cs", Shop.Replace("int count", "int total", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Total");
        Git("switch", "-q", "main");
        Write("Shop.cs", Shop.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Long");
        Conflicting("merge", "feature");

        MainWindow window = Open();
        ConflictsDialog dialog = window.ShowConflicts()!;
        Ui.Settle();
        dialog.Chosen = [dialog.Rows.Single()];
        Press(dialog, "Merge…");
        Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window");
        MergeWindow merge = (MergeWindow)window.Frontmost;
        MergeView view = merge.View;
        Assert.Equal(1, view.UnresolvedConflicts);

        Press(merge, "Resolve Simple Conflicts");
        Assert.Equal(Shop.Replace("int count", "long total", StringComparison.Ordinal), view.ResultText);
        Assert.Equal(0, view.UnresolvedConflicts);

        view.Result.Focus();
        Ui.Press(merge, OperatingSystem.IsMacOS() ? "meta Z" : "control Z");
        Assert.Equal(Shop, view.ResultText);
        Assert.Equal(1, view.UnresolvedConflicts);

        // F7 goes to the conflict; Accept Right Side, then Left Side, by Rider's keys, resolve it.
        view.Result.GoTo(new Passenger.Text.TextPosition(0, 0));
        Assert.Equal(VcsWords.NoChangeToAccept, window.Actions.WhyNot(AppActions.AcceptLeftSide, window.Actions.Context()));
        Ui.Press(merge, "F7");
        Assert.Equal(2, view.Result.CaretPosition.Line);
        Assert.Null(window.Actions.WhyNot(AppActions.AcceptLeftSide, window.Actions.Context()));
        Ui.Press(merge, OperatingSystem.IsMacOS() ? "control meta LEFT" : "control alt A");
        Assert.Equal(VcsWords.NoChangeToAccept, window.Actions.WhyNot(AppActions.AcceptRightSide, window.Actions.Context()));
        Assert.Equal(Shop.Replace("int count", "int total", StringComparison.Ordinal), view.ResultText);
        Assert.Equal(1, view.UnresolvedConflicts);
        Ui.Press(merge, OperatingSystem.IsMacOS() ? "control meta RIGHT" : "control alt R");
        Assert.Equal(Shop.Replace("    int count;\n", "    int total;\n    long count;\n", StringComparison.Ordinal), view.ResultText);
        Assert.Equal(0, view.UnresolvedConflicts);

        List<string> asked = [];
        window.Confirm = (title, text, yes) =>
        {
            asked.Add(title);
            return Task.FromResult(true);
        };
        Press(merge, "Cancel");
        Ui.Landed(() => !merge.IsVisible, "the merge window closed");
        Assert.Equal(["Cancel File Merge"], asked);
        Assert.False(merge.Resolved);
        Assert.Equal(["Shop.cs"], Unmerged());
        Assert.True(dialog.IsVisible, "Cancelling the merge closed the Conflicts dialog");
        window.Close();
    }

    private void An_edit_across_two_changes_of_a_merge_leaves_each_to_be_taken_and_none_is_counted_that_is_not_in()
    {
        const string Lines = "one\ntwo\nthree\nfour\nfive\nsix\nseven\neight\n";
        Write("Lines.txt", Lines);
        Git("add", "Lines.txt");
        Git("commit", "-q", "-m", "Lines");
        Git("switch", "-q", "-c", "feature");
        Write("Lines.txt", Lines.Replace("three", "three theirs", StringComparison.Ordinal).Replace("eight", "eight theirs", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Theirs");
        Git("switch", "-q", "main");
        Write("Lines.txt", Lines.Replace("five", "five mine", StringComparison.Ordinal).Replace("eight", "eight mine", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Mine");
        Conflicting("merge", "feature");

        MainWindow window = Open();
        string path = PathNames.Canonical(Path.Combine(folder, "Lines.txt"));
        Ui.Landed(() => window.Vcs.Conflicts.Any(c => c.Path == path), "Lines.txt in conflict");
        Task<bool> merging = window.MergeAsync(path);
        Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window");
        MergeWindow merge = (MergeWindow)window.Frontmost;
        MergeView view = merge.View;
        Assert.Equal((Lines, 2, 1), (view.ResultText, view.UnresolvedChanges, view.UnresolvedConflicts));
        view.Result.Focus();
        // From inside the one's line to inside the other's, typed over.
        view.Result.Selections = Passenger.Text.SelectionSet.Single(new Passenger.Text.Selection(Lines.IndexOf("ree", StringComparison.Ordinal), Lines.IndexOf("ve", StringComparison.Ordinal)));
        merge.KeyTextInput("X");
        Ui.Settle();
        Assert.Equal(("one\ntwo\nthXve\nsix\nseven\neight\n", 2), (view.ResultText, view.UnresolvedChanges));
        Press(merge, "Apply All Non-Conflicting Changes");
        Assert.Equal(("one\ntwo\nthree theirs\nfive mine\nsix\nseven\neight\n", 0, 1), (view.ResultText, view.UnresolvedChanges, view.UnresolvedConflicts));
        // Taken back, both are to be taken again, whatever is typed elsewhere then.
        view.Result.Focus();
        Ui.Press(merge, Ui.Command("Z"));
        Assert.Equal(("one\ntwo\nthXve\nsix\nseven\neight\n", 2), (view.ResultText, view.UnresolvedChanges));
        Ui.Press(merge, Ui.Shortcut(Passenger.Editor.EditorActions.Redo));
        Assert.Equal(("one\ntwo\nthree theirs\nfive mine\nsix\nseven\neight\n", 0), (view.ResultText, view.UnresolvedChanges));
        Ui.Press(merge, Ui.Command("Z"));
        Assert.Equal(2, view.UnresolvedChanges);
        view.Result.GoTo(new Passenger.Text.TextPosition(0, 0));
        merge.KeyTextInput("X");
        Ui.Settle();
        Assert.Equal(("Xone\ntwo\nthXve\nsix\nseven\neight\n", 2, 1), (view.ResultText, view.UnresolvedChanges, view.UnresolvedConflicts));
        window.Confirm = (_, _, _) => Task.FromResult(true);
        Press(merge, "Cancel");
        Assert.False(Ui.Landed(merging, "the merge window closed"), "A merge cancelled says that it resolved the file");
        window.Close();
    }

    private void Update_project_stopped_by_a_rebases_conflict_names_each_side_by_its_branch_and_the_rebase_goes_on_once_it_is_resolved()
    {
        string clone = TestFolders.Create("conflicts-clone-");
        Git("clone", "-q", "-c", "core.autocrlf=false", folder, clone);
        TestGit.Run(clone, "config", GitConfigKeys.UserEmail, "tests@passenger.invalid");
        TestGit.Run(clone, "config", "user.name", "Passenger Tests");
        TestGit.Run(clone, "config", "pull.rebase", "true");
        File.WriteAllText(Path.Combine(clone, "Shop.cs"), Shop.Replace("int count", "short count", StringComparison.Ordinal));
        TestGit.Run(clone, "commit", "-q", "-am", "Short");
        string rebased = TestGit.Run(clone, "rev-parse", "HEAD").Trim()[..8];
        Write("Shop.cs", Shop.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Long");

        MainWindow window = Ui.OpenFolder(clone);
        window.OpenFile(Path.Combine(clone, "Shop.cs"));
        Ui.Settle();
        bool asked = false;
        window.Confirm = (title, text, yes) =>
        {
            asked = text == "All conflicts have been resolved. Do you want to continue rebase?" && yes == "Continue Rebase";
            return Task.FromResult(true);
        };

        window.Perform(AppActions.UpdateProject);
        Ui.Landed(() => window.ConflictsWindow is not null, "the Conflicts dialog");
        Assert.StartsWith("Rebase stopped due to conflicts", window.Status, StringComparison.Ordinal);
        ConflictsDialog dialog = window.ConflictsWindow!;
        Assert.Equal($"Rebasing branch main onto branch origin/main, stopped at {rebased} Short", dialog.Description);
        Assert.Equal(["Name", "Yours (main)", "Theirs (origin/main)"], dialog.Columns);
        Assert.Contains("<<<<<<<", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);

        // Yours is the commit being rebased, git's "theirs", on the left.
        dialog.Chosen = [dialog.Rows.Single()];
        Press(dialog, "Merge…");
        Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window");
        MergeWindow merge = (MergeWindow)window.Frontmost;
        Assert.Equal($"Rebasing {rebased} from main", merge.View.Texts.Sides.LeftTitle.English);
        Assert.Equal("Already rebased commits and commits from origin/main", merge.View.Texts.Sides.RightTitle.English);
        Assert.Contains("short count", merge.View.Left.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Contains("long count", merge.View.Right.Document.Snapshot.ToString(), StringComparison.Ordinal);

        Press(merge, "Accept Left");
        Ui.Landed(() => window.ConflictsWindow is null && asked, "the question to continue the rebase");
        Ui.Landed(() => window.Status == "Rebase successful", "the rebase's end");
        Assert.Equal(["Short", "Long", "First"], TestGit.Run(clone, "log", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(Shop.Replace("int count", "short count", StringComparison.Ordinal), File.ReadAllText(Path.Combine(clone, "Shop.cs")));
        Assert.Equal(MergeOperation.None, window.Vcs.Merge.Operation);
        Ui.Landed(() => window.EditorArea.Active!.Text.Snapshot.ToString() == Shop.Replace("int count", "short count", StringComparison.Ordinal), "the open file as rebased");
        window.Close();
    }

    /// <summary>A file whose last line break one side added, with a conflict elsewhere, is merged with that break: the merge
    /// window has a change at the end, and taking it with the conflict's side writes and stages the file ending as yours.</summary>
    private void A_last_line_break_one_side_added_is_a_change_the_merge_window_takes_into_the_file_it_writes()
    {
        Write("Ends.txt", "x\na\nb");
        Git("add", "Ends.txt");
        Git("commit", "-q", "-m", "Ends");
        Git("switch", "-q", "-c", "feature");
        Write("Ends.txt", "X2\na\nb");
        Git("commit", "-q", "-am", "Feature");
        Git("switch", "-q", "main");
        Write("Ends.txt", "X1\na\nb\n");
        Git("commit", "-q", "-am", "Main");
        Conflicting("merge", "feature");

        MainWindow window = Open();
        Assert.True(window.Perform(AppActions.ResolveConflicts), window.Status);
        Ui.Settle();
        ConflictsDialog dialog = Assert.IsType<ConflictsDialog>(window.Frontmost);
        dialog.Chosen = [dialog.Rows.Single(r => r.Conflict.Name == "Ends.txt")];
        Press(dialog, "Merge…");
        Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window");
        MergeWindow merge = (MergeWindow)window.Frontmost!;
        MergeView view = merge.View;
        Assert.True((view.UnresolvedChanges, view.UnresolvedConflicts) == (1, 1),
            $"The merge window found {view.UnresolvedChanges} changes and {view.UnresolvedConflicts} conflicts, where yours added the last line break and both changed the first line");
        Press(merge, "Apply All Non-Conflicting Changes");
        Click(merge, view, view.IconAt(0, MergeSide.Left, ignore: false));
        Click(merge, view, view.IconAt(0, MergeSide.Right, ignore: true));
        Assert.Equal("X1\na\nb\n", view.ResultText);
        Press(merge, "Apply Changes");
        Ui.Landed(() => !merge.IsVisible, "the merge window closed");
        Assert.Equal("X1\na\nb\n", Read("Ends.txt"));
        Assert.Equal("X1\na\nb\n", Git("show", ":Ends.txt"));
        window.Close();
    }

    /// <summary>A rebase stopped on a conflict, resolved, is still said in the Commit window, whose Commit refuses to commit
    /// beside it on its detached head, naming Continue Rebase, and whose Continue Rebase goes on with it.</summary>
    private void A_rebase_whose_conflict_is_resolved_is_said_in_the_commit_window_whose_commit_never_goes_beside_it()
    {
        Git("switch", "-q", "-c", "feature");
        Write("Shop.cs", Shop.Replace("int count", "short count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Short");
        Write("Notes.md", "notes\n");
        Git("add", "Notes.md");
        Git("commit", "-q", "-m", "Notes");
        Git("switch", "-q", "main");
        Write("Shop.cs", Shop.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Long");
        Git("switch", "-q", "feature");
        Conflicting("rebase", "main");

        MainWindow window = Open();
        CommitView commit = window.CommitView;
        window.Perform(AppActions.Commit);
        Ui.Landed(() => commit.UnderWay?.StartsWith("Rebasing feature onto main", StringComparison.Ordinal) == true, "the rebase said in the Commit window");

        // The branch is named, and what can be done of the rebase stands where the message and Commit did (#3614).
        string rebasing = VcsWords.BranchRebasing(Words.Verbatim("feature")).Shown;
        Assert.True(window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == rebasing), $"The window nowhere names the branch being rebased as {rebasing}");
        Button go = Step(ActionTitles.ContinueRebase);
        Assert.True(!go.IsEnabled && go.Classes.Contains(StyleClasses.Primary) && Ui.WordsOf(go, ToolTip.TipProperty)?.Contains(VcsWords.ResolveToContinue.Shown, StringComparison.Ordinal) == true,
            $"Continue Rebase with a file in conflict is {(go.IsEnabled ? "offered" : "greyed")}, its tip \"{Ui.WordsOf(go, ToolTip.TipProperty)}\"");
        Assert.True(Step(ActionTitles.SkipRebase).IsEnabled && Step(ActionTitles.AbortRebase).IsEnabled, "Skip Commit or Abort Rebase is greyed while the rebase waits");
        Assert.False(commit.GetVisualDescendants().OfType<Control>().Any(c => c.IsEffectivelyVisible && c is TextBox { AcceptsReturn: true }),
            "The message box or its options stand while a rebase waits, which takes no commit");
        Assert.True(window.Perform(AppActions.ResolveConflicts), window.Status);
        Ui.Settle();
        ConflictsDialog dialog = Assert.IsType<ConflictsDialog>(window.Frontmost);
        window.Confirm = (_, _, _) => Task.FromResult(false);
        dialog.Chosen = [dialog.Rows.Single()];
        Press(dialog, "Accept Yours");
        Ui.Landed(() => window.ConflictsWindow is null && window.Vcs.Conflicts.Count == 0, "the conflict resolved and the dialog closed");
        Assert.True(commit.UnderWay?.StartsWith("Rebasing feature onto main", StringComparison.Ordinal) == true,
            $"Once its conflict was resolved the Commit window said \"{commit.UnderWay}\" of the rebase still in progress");

        Assert.True(Step(ActionTitles.ContinueRebase).IsEnabled, "Continue Rebase stays greyed once every conflict is resolved");

        string head = Git("rev-parse", "HEAD").Trim();
        commit.Message = "A commit of my own";
        string refused = CommitRefused(window);
        Assert.Contains("Continue Rebase", refused, StringComparison.Ordinal);
        Assert.Equal(head, Git("rev-parse", "HEAD").Trim());
        Assert.Equal(MergeOperation.Rebase, window.Vcs.Merge.Operation);

        Press(window, "Continue Rebase");
        Ui.Landed(() => window.Status == "Rebase successful", "the rebase's end");
        Assert.Equal(["Notes", "Short", "Long", "First"], Git("log", "--format=%s").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.Null(commit.UnderWay);
        window.Close();

        Button Step(Words title) => commit.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && b.Content as string == title.Shown);
    }

    private void An_unstash_that_conflicts_opens_the_conflicts_dialog_on_the_stash_and_accept_theirs_takes_the_stashed_change()
    {
        Write("Shop.cs", Shop.Replace("int count", "short count", StringComparison.Ordinal));
        Git("stash", "push", "-m", "Short count");
        Write("Shop.cs", Shop.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Long");

        MainWindow window = Open();
        Task<UnstashPopup?> showing = window.ShowUnstashAsync();
        Task popping = Ui.Landed(showing, "the stashes")!.PopAsync();
        Ui.Landed(() => popping.IsCompleted && window.ConflictsWindow is not null, "the Conflicts dialog");
        Assert.Equal("Unstashed with conflicts: Shop.cs", window.Status);
        ConflictsDialog dialog = window.ConflictsWindow!;
        Assert.Equal("Conflicts during unstashing stash@{0}", dialog.Description);
        Assert.Equal(["Name", "Yours (main)", "Theirs"], dialog.Columns);
        Assert.Contains(">>>>>>>", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);

        dialog.Chosen = [dialog.Rows.Single()];
        Press(dialog, "Accept Theirs");
        Ui.Landed(() => window.ConflictsWindow is null, "the dialog closed with nothing left in conflict");
        string stashed = Shop.Replace("int count", "short count", StringComparison.Ordinal);
        Assert.Equal(stashed, Read("Shop.cs"));
        Assert.Equal(stashed, window.EditorArea.Active!.Text.Snapshot.ToString());
        Assert.Empty(Unmerged());
        // Git keeps a stash whose pop stopped for conflicts.
        Assert.Single(Git("stash", "list").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        window.Close();
    }

    /// <summary>A cherry-pick stopped for its conflict is aborted by Abort Cherry-Pick once agreed to, and a revert stopped
    /// so by Abort Revert: each time HEAD and the file are as they were before it and nothing is under way. While one is
    /// under way, the other aborts and Abort Merge are greyed saying none of theirs is.</summary>
    private void A_cherry_pick_or_a_revert_stopped_for_conflicts_is_aborted_by_its_own_abort_and_head_is_as_it_was()
    {
        string longer = Shop.Replace("int count", "long count", StringComparison.Ordinal);
        Git("switch", "-q", "-c", "feature");
        Write("Shop.cs", Shop.Replace("int count", "short count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Short");
        string shorter = Git("rev-parse", "HEAD").Trim();
        Git("switch", "-q", "main");
        Write("Shop.cs", longer);
        Git("commit", "-q", "-am", "Long");
        Write("Shop.cs", Shop.Replace("int count", "ulong count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Unsigned");
        string head = Git("rev-parse", "HEAD").Trim();
        string unsigned = Read("Shop.cs");
        Conflicting("cherry-pick", shorter);

        MainWindow window = Open();
        List<string> asked = [];
        window.Confirm = (title, text, yes) =>
        {
            asked.Add($"{title} | {text} | {yes}");
            return Task.FromResult(true);
        };
        Ui.Landed(() => window.Vcs.Merge.Operation == MergeOperation.CherryPick, "the cherry-pick under way");
        Assert.Equal("No merge in progress", window.Actions.WhyNot(AppActions.AbortMerge, window.Actions.Context())?.Shown);
        Assert.Equal("No revert in progress", window.Actions.WhyNot(AppActions.AbortRevert, window.Actions.Context())?.Shown);
        Assert.True(window.Perform(AppActions.AbortCherryPick), window.Status);
        Ui.Landed(() => window.Vcs.Merge.Operation == MergeOperation.None, "the cherry-pick aborted");
        Assert.Equal(["Abort Cherry-Pick | Abort cherry-pick? | Abort"], asked);
        Assert.Equal("Abort cherry-pick succeeded", window.Status);
        Assert.Equal(head, Git("rev-parse", "HEAD").Trim());
        Assert.Equal(unsigned, Read("Shop.cs"));
        Assert.Empty(Unmerged());
        Ui.Landed(() => window.EditorArea.Active!.Text.Snapshot.ToString() == unsigned, "the open file as HEAD has it");

        // The revert of Long conflicts with Unsigned, which changed the same line after it.
        Conflicting("revert", "--no-edit", "HEAD~1");
        Ui.WaitFor(() => window.Vcs.Merge.Operation == MergeOperation.Revert, "the revert under way");
        Assert.Equal("No cherry-pick in progress", window.Actions.WhyNot(AppActions.AbortCherryPick, window.Actions.Context())?.Shown);
        Assert.True(window.Perform(AppActions.AbortRevert), window.Status);
        Ui.Landed(() => window.Vcs.Merge.Operation == MergeOperation.None, "the revert aborted");
        Assert.Equal("Abort Revert | Abort revert? | Abort", asked[^1]);
        Assert.Equal("Abort revert succeeded", window.Status);
        Assert.Equal(head, Git("rev-parse", "HEAD").Trim());
        Assert.Equal(unsigned, Read("Shop.cs"));
        Assert.Empty(Unmerged());
        window.Close();
    }

    /// <summary>A conflict solved and its file changed after, one more file the merge brought in changed too: git refuses to
    /// abort over them (#3601). The question says how many solved conflicts go and where, Enter keeps the merge, and once
    /// agreed the tree is as before it, a change the merge never touched kept, and what was written in Local History.</summary>
    private void A_merge_is_aborted_though_a_solved_file_was_changed_since_the_question_naming_what_goes_and_Local_History_keeping_it()
    {
        const string Loads = "class Loads\n{\n    int Most() => 1;\n}\n";
        Write("Loads.cs", Loads);
        Git("add", "Loads.cs");
        Git("commit", "-q", "-m", "Loads");
        Git("switch", "-q", "-c", "feature");
        Write("Shop.cs", Shop.Replace("int count", "short count", StringComparison.Ordinal));
        Write("Prices.cs", Prices.Replace("Base() => 10", "Base() => 12", StringComparison.Ordinal));
        Write("Loads.cs", Loads.Replace("=> 1", "=> 2", StringComparison.Ordinal));
        Write("Brought.cs", "class Brought\n{\n}\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Feature");
        Git("switch", "-q", "main");
        string mine = Shop.Replace("int count", "long count", StringComparison.Ordinal);
        string prices = Prices.Replace("Base() => 10", "Base() => 11", StringComparison.Ordinal);
        Write("Shop.cs", mine);
        Write("Prices.cs", prices);
        Write("Notes.txt", "one\n");
        Git("add", "-A");
        Git("commit", "-q", "-m", "Main");
        Write("Notes.txt", "one\ntwo\n");
        Conflicting("merge", "feature");
        // Solved as one's own, which leaves nothing staged, and by hand, each edited since; Loads.cs, merged by itself, edited too.
        Write("Shop.cs", mine);
        Write("Prices.cs", Prices.Replace("Base() => 10", "Base() => 15", StringComparison.Ordinal));
        Git("add", "Shop.cs", "Prices.cs");
        string later = mine + "// written after\n";
        Write("Shop.cs", later);
        Write("Prices.cs", Read("Prices.cs") + "// by hand, and after\n");
        Write("Loads.cs", Read("Loads.cs") + "// and here\n");

        MainWindow window = Open();
        Ui.Landed(() => window.Vcs.SolvedConflicts.Count == 2 && window.Vcs.Changes.Any(c => c.Name == "Loads.cs" && c.Staged is StagedState.Part), "the merge with its two solved conflicts and the files changed since");
        string[] held = [.. Standing()];
        // It says Local History keeps them only where that is so: not with it off, nor of a file it keeps nothing of.
        window.ApplySettings(window.Settings with { KeepLocalHistory = false });
        Ui.Settle();
        Asks(VcsWords.CannotBeUndone);
        window.ApplySettings(window.Settings with { KeepLocalHistory = true });
        Ui.Settle();
        string loads = Read("Loads.cs");
        Write("Loads.cs", loads + "\0");
        Asks(VcsWords.CannotBeUndone);
        Write("Loads.cs", loads);
        Asks(VcsWords.LocalHistoryKeeps);
        Assert.True(window.Vcs.Merge.Operation == MergeOperation.Merge && Standing().SequenceEqual(held), "Enter aborted the merge, or changed a file of it");

        Assert.True(window.Perform(AppActions.AbortMerge), window.Status);
        Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), "the question again");
        Press(window.OwnedWindows.OfType<ConfirmDialog>().Single(), VcsWords.AbortAnswer.Shown);
        Ui.Landed(() => window.Vcs.Merge.Operation == MergeOperation.None, "the merge aborted");
        // What the question says goes is gone from disk, and what it doesn't name stands as it was.
        Cases.Each<(string Name, string? Before)>(
            [("Shop.cs", mine), ("Prices.cs", prices), ("Loads.cs", Loads), ("Brought.cs", null), ("Notes.txt", "one\ntwo\n")],
            row => Assert.True((File.Exists(Path.Combine(folder, row.Name)) ? Read(row.Name) : null) == row.Before, $"The abort did not leave {row.Name} as it was before the merge"));
        IEnumerable<string> Standing() => ((string[])["Shop.cs", "Prices.cs", "Loads.cs", "Brought.cs", "Notes.txt"]).Select(Read);

        void Asks(Words keeps)
        {
            Assert.True(window.Perform(AppActions.AbortMerge), window.Status);
            Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), "the question before the merge is aborted");
            ConfirmDialog question = DialogButtonsTests.Check(window.OwnedWindows.OfType<ConfirmDialog>().Single());
            string asked = Clauses.Apart(VcsWords.AbortLosesSolved(VcsWords.AbortMergeAsked, 2, FewNames.Of(["Prices.cs", "Shop.cs"]), nameof(MergeOperation.Merge), 1, FewNames.Of(["Loads.cs"])), keeps).Shown;
            Assert.True(question.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == asked), $"The question before an abort does not say: {asked}");
            Ui.Press(question, "ENTER");
        }

        Passenger.App.History.LocalHistory history = window.LocalHistory!;
        Ui.WaitFor(() => history.Snapshot().Events.Any(e => e.Path?.EndsWith("Shop.cs", StringComparison.Ordinal) == true
            && new[] { e.Before, e.After }.OfType<string>().Any(hash => history.Content(hash) is { } bytes && System.Text.Encoding.UTF8.GetString(bytes) == later)),
            "what was written after the conflict was solved in Local History");
        window.Close();
    }

    private MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder);
        window.OpenFile(Path.Combine(folder, "Shop.cs"));
        Ui.Settle();
        return window;
    }

    /// <summary>The merge window's sides are read-only: every action of the Edit menu that would change one greys saying
    /// so and that the result between them takes changes, and what is typed there and those actions' keys say it in the
    /// status bar, changing nothing; Copy and Select All stay enabled there, and the result takes the changes.</summary>
    private void Every_action_of_the_edit_menu_that_would_change_a_merges_side_greys_saying_the_result_takes_changes()
    {
        Git("switch", "-q", "-c", "feature");
        Write("Shop.cs", Shop.Replace("int count", "int total", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Total");
        Git("switch", "-q", "main");
        Write("Shop.cs", Shop.Replace("int count", "long count", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Long");
        Conflicting("merge", "feature");

        MainWindow window = Open();
        ConflictsDialog dialog = window.ShowConflicts()!;
        Ui.Settle();
        dialog.Chosen = [dialog.Rows.Single()];
        Press(dialog, "Merge…");
        Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window");
        MergeWindow merge = (MergeWindow)window.Frontmost;
        MergeView view = merge.View;
        (string Left, string Right) sides = (view.Left.Document.Snapshot.ToString(), view.Right.Document.Snapshot.ToString());
        foreach ((Passenger.Editor.CodeEditor side, string where) in new[] { (view.Left, "the merge's left side, yours"), (view.Right, "the merge's right side, theirs") })
        {
            side.Focus();
            Ui.Settle();
            Assert.Same(side, window.Actions.Context().Focused);
            ReadOnlyFilesTests.AssertChangesGreyed(window, Refusals.MergeSideReadOnly.Shown, where);
        }

        // Save's key in the main window says something of its own, so the status bar holds other words before each.
        Ui.Press(window, Ui.Shortcut(AppActions.Save));
        Assert.NotEqual(Refusals.MergeSideReadOnly.Shown, window.Status);
        merge.KeyTextInput("x");
        Ui.Settle();
        Assert.Equal(Refusals.MergeSideReadOnly.Shown, window.Status);
        view.Left.Focus();
        Ui.Press(window, Ui.Shortcut(AppActions.Save));
        Assert.NotEqual(Refusals.MergeSideReadOnly.Shown, window.Status);
        Ui.Run(merge, Passenger.Editor.EditorActions.Duplicate);
        Assert.Equal(Refusals.MergeSideReadOnly.Shown, window.Status);
        Assert.Equal(sides, (view.Left.Document.Snapshot.ToString(), view.Right.Document.Snapshot.ToString()));

        view.Result.Focus();
        Ui.Settle();
        Assert.Null(window.Actions.WhyNot(Passenger.Editor.EditorActions.Duplicate, window.Actions.Context())?.Shown);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        Press(merge, "Cancel");
        Ui.Landed(() => !merge.IsVisible, "the merge window closed");
        window.Close();
    }

    /// <summary>A file Git has in conflict, opened in the editor, says so over its text with Merge…, which opens the merge
    /// window on it, its panes at the editor's font size, and writes nothing there until the merge is applied; a file in no
    /// conflict says nothing, and once the merge resolves the file its banner goes.</summary>
    private void A_file_in_conflict_says_so_over_its_text_and_its_Merge_opens_the_merge_window_in_the_editors_size_writing_nothing_until_applied()
    {
        ConflictingPrices();
        string prices = Path.Combine(folder, "Prices.cs");
        byte[] conflicted = File.ReadAllBytes(prices);

        MainWindow window = Open();
        window.ApplySettings(window.Settings with { EditorFontSize = 17 });
        EditorGroup group = window.EditorArea.ActiveGroup;
        Assert.True(group.BannerText is null && !group.MergeLink.IsEffectivelyVisible, $"Shop.cs, in no conflict, has a banner saying \"{group.BannerText}\"");
        window.OpenFile(prices);
        Ui.WaitFor(() => group.BannerText == EditorWords.Conflicted.English && group.MergeLink.IsEffectivelyVisible,
            () => $"Prices.cs's banner saying it has conflicts, with Merge… (it says \"{group.BannerText}\")");

        Ui.Click(group.MergeLink);
        MergeWindow merge = Merging(window);
        Assert.Equal(conflicted, File.ReadAllBytes(prices));
        Press(merge, "Cancel");
        Ui.Landed(() => !merge.IsVisible, "the merge window closed by Cancel");
        Assert.Equal(conflicted, File.ReadAllBytes(prices));
        Assert.Equal(["Prices.cs"], Unmerged());
        Assert.Equal(EditorWords.Conflicted.English, group.BannerText);

        Ui.Click(group.MergeLink);
        merge = Merging(window);
        Press(merge, "Accept Left");
        Ui.WaitFor(() => !merge.IsVisible && group.BannerText is null && !group.MergeLink.IsEffectivelyVisible,
            () => $"Prices.cs's banner gone once Accept Left resolved it (it says \"{group.BannerText}\")");
        Assert.Empty(Unmerged());
        Assert.Equal(Prices.Replace("Base() => 10", "Base() => 11", StringComparison.Ordinal), Read("Prices.cs"));
        window.Close();

        static MergeWindow Merging(MainWindow window)
        {
            Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window over Prices.cs");
            MergeWindow merge = (MergeWindow)window.Frontmost!;
            Assert.Equal("Merge Revisions for Prices.cs", merge.Title);
            double[] sizes = [merge.View.Left.FontSize, merge.View.Result.FontSize, merge.View.Right.FontSize];
            Assert.True(sizes.All(size => size == 17), $"The merge's panes are at {string.Join(", ", sizes)} where the editor's font size is 17");
            return merge;
        }
    }

    /// <summary>A merge of a file with a line wider than its panes: Diff Settings' keys open the merge window's Settings
    /// menu, whose Soft-Wrap wraps the three panes, none scrolling sideways, a change scrolled to from any pane still at one
    /// height in all three; the Soft-Wrap action's keys turn it off again, Settings untouched, and a new merge starts as
    /// Settings' Version Control page says.</summary>
    private void A_merges_Soft_Wrap_wraps_its_three_panes_with_each_change_still_facing_itself_by_its_Settings_menu_and_the_keys()
    {
        string text = "class Prices\n{\n    int Base() => 10;\n\n    int Tax() => 2; // " + string.Join(' ', Enumerable.Repeat("wrapped", 150)) + "\n"
            + string.Concat(Enumerable.Range(0, 120).Select(i => $"    int f{i};\n")) + "    int Total() => Base() + Tax();\n}\n";
        const int Total = 125;
        Write("Prices.cs", text);
        Git("commit", "-q", "-am", "Wide prices");
        Git("switch", "-q", "-c", "feature");
        // Their side alone has a second wide line, so the panes wrap to different heights above the last change.
        Write("Prices.cs", text.Replace("Base() => 10", "Base() => 12", StringComparison.Ordinal)
            .Replace("int f10;", "int f10; // " + string.Join(' ', Enumerable.Repeat("theirs", 300)), StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Feature prices");
        Git("switch", "-q", "main");
        Write("Prices.cs", text.Replace("Base() => 10", "Base() => 11", StringComparison.Ordinal).Replace("Base() + Tax()", "Tax() + Base()", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Main prices");
        Conflicting("merge", "feature");

        MainWindow window = Open();
        EditorGroup group = window.EditorArea.ActiveGroup;
        window.OpenFile(Path.Combine(folder, "Prices.cs"));
        Ui.WaitFor(() => group.MergeLink.IsEffectivelyVisible, "Prices.cs's banner with Merge…");
        Ui.Click(group.MergeLink);
        Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window over Prices.cs");
        MergeWindow merge = (MergeWindow)window.Frontmost!;
        MergeView view = merge.View;
        Ui.Settle();
        Assert.True(!view.Looks.SoftWrap && Panes(view).All(p => !p.SoftWrap && p.RowsShown == p.Document.Snapshot.LineCount && Sideways(p)),
            $"A merge opened with Soft-Wrap off in Settings is {Rows(view)}");

        view.Result.Focus();
        Ui.Press(merge, Ui.Shortcut(AppActions.DiffSettings));
        Assert.True(view.SettingsButton.ContextMenu?.IsOpen, "Diff Settings' keys did not open the merge window's Settings menu");
        view.SettingsButton.ContextMenu!.Close();
        Ui.ChooseFromMenu(view.SettingsButton, "Soft-Wrap");
        Wrapped(view, "Soft-Wrap chosen in the merge's Settings menu");
        OpenDiffs.Banded(view, 3, "Wrapped with nothing scrolled");
        foreach (Passenger.Editor.CodeEditor scrolled in Panes(view))
        {
            scrolled.ScrollTo(new Vector(0, scrolled.HeightOf(Total - 5)));
            Ui.Settle();
            double[] tops = [.. Panes(view).Select(p => p.HeightOf(Total) - p.ScrollOffset.Y)];
            Assert.True(tops.All(top => Math.Abs(top - tops[0]) < 1 && top >= 0 && top < scrolled.Bounds.Height),
                $"Wrapped, with one pane scrolled to the changed last line, it begins {string.Join(", ", tops.Select(t => t.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)))} down the three panes, so the change no longer faces itself");
            OpenDiffs.Banded(view, 3, "Wrapped, with one pane scrolled to the changed last line and the changes above it out of sight", inSight: 2);
            scrolled.ScrollTo(default);
            Ui.Settle();
        }

        view.Left.Focus();
        Ui.Run(merge, AppActions.SoftWrap);
        Ui.Settle();
        OpenDiffs.Banded(view, 3, "Unwrapped by the Soft-Wrap action's keys with nothing scrolled");
        Assert.True(!view.Looks.SoftWrap && Panes(view).All(p => !p.SoftWrap && p.RowsShown == p.Document.Snapshot.LineCount && Sideways(p)),
            $"After the Soft-Wrap action's keys in a wrapped merge it is {Rows(view)}");
        Ui.Run(merge, AppActions.ShowWhitespaces);
        Assert.True(Panes(view).All(p => p.ShowWhitespaces), "Show Whitespaces in a merge didn't show it in its three panes");
        Assert.False(window.Settings.DiffSoftWrap, "A merge's own Soft-Wrap changed Settings' choice for new merges");
        Press(merge, "Cancel");
        Ui.Landed(() => !merge.IsVisible, "the merge window closed by Cancel");

        window.ApplySettings(window.Settings with { DiffSoftWrap = true });
        Ui.Click(group.MergeLink);
        Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window over Prices.cs again");
        merge = (MergeWindow)window.Frontmost!;
        Wrapped(merge.View, "Soft-wrap diffs and merges on in Settings as the merge opened");
        OpenDiffs.Banded(merge.View, 3, "In a merge opened wrapped by Settings");
        Press(merge, "Cancel");
        Ui.Landed(() => !merge.IsVisible, "the second merge window closed by Cancel");
        window.Close();

        static Passenger.Editor.CodeEditor[] Panes(MergeView view) => [view.Left, view.Result, view.Right];

        static string Rows(MergeView view) => string.Join(", ", Panes(view).Select(p =>
            $"{p.RowsShown} rows for {p.Document.Snapshot.LineCount} lines{(p.SoftWrap ? ", wrapping" : string.Empty)}{(Sideways(p) ? ", scrolling sideways" : string.Empty)}"));

        // Whether a pane scrolls sideways, tried and put back.
        static bool Sideways(Passenger.Editor.CodeEditor pane)
        {
            Vector was = pane.ScrollOffset;
            pane.ScrollTo(new Vector(400, was.Y));
            bool moved = pane.ScrollOffset.X > 0;
            pane.ScrollTo(was);
            return moved;
        }

        static void Wrapped(MergeView view, string after)
        {
            Ui.Settle();
            Assert.True(view.Looks.SoftWrap && Panes(view).All(p => p.SoftWrap && p.RowsShown > p.Document.Snapshot.LineCount && !Sideways(p)),
                $"After {after} the merge's panes are {Rows(view)}, where each wraps its wide line and none scrolls sideways");
        }
    }

    /// <summary>The Commit window's Commit and Commit and Push… are greyed while a file is in conflict, the merge's message
    /// written, their tip saying why as a press would; once the conflict is resolved they take a press, and with the
    /// message emptied they are greyed again, saying so.</summary>
    private void Commit_is_greyed_saying_why_while_a_file_is_in_conflict_and_takes_a_press_once_it_is_resolved()
    {
        ConflictingPrices();
        MainWindow window = Open();
        CommitView commit = window.CommitView;
        window.Perform(AppActions.ShowCommit);
        Ui.Landed(() => commit.Rows.OfType<CommitGroup>().Any(g => g.Name == "Merge Conflicts"), "the Merge Conflicts group");
        Assert.Equal("Merge branch 'feature'", commit.Message);
        Button[] buttons = [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(commit).OfType<Button>().Where(b => b.Content is "Commit" or "Commit and Push…")];
        Assert.Equal(2, buttons.Length);
        Assert.All(buttons, b => Assert.True(!b.IsEffectivelyEnabled && ToolTip.GetTip(b) as string == Refusals.CommitWithConflicts.Shown,
            $"With Prices.cs in conflict, {b.Content} is {(b.IsEffectivelyEnabled ? "on" : "greyed")}, its tip saying \"{ToolTip.GetTip(b)}\""));

        Assert.True(window.Perform(AppActions.ResolveConflicts), window.Status);
        Ui.Settle();
        ConflictsDialog dialog = Assert.IsType<ConflictsDialog>(window.Frontmost);
        dialog.Chosen = [dialog.Rows.Single()];
        Press(dialog, "Accept Theirs");
        Ui.WaitFor(() => window.ConflictsWindow is null && window.Vcs.Conflicts.Count == 0 && buttons.All(b => b.IsEffectivelyEnabled),
            () => $"Commit to take a press once Prices.cs was resolved (its tip says \"{ToolTip.GetTip(buttons[0])}\")");
        Assert.All(buttons, b => Assert.Null(ToolTip.GetTip(b)));

        commit.Message = string.Empty;
        Ui.Settle();
        Assert.All(buttons, b => Assert.True(!b.IsEffectivelyEnabled && ToolTip.GetTip(b) as string == Refusals.EmptyCommitMessage.Shown,
            $"With no message, {b.Content} is {(b.IsEffectivelyEnabled ? "on" : "greyed")}, its tip saying \"{ToolTip.GetTip(b)}\""));
        window.Close();
    }

    /// <summary>A merge of the feature stopped on Prices.cs, which both branches changed on one line.</summary>
    private void ConflictingPrices()
    {
        Git("switch", "-q", "-c", "feature");
        Write("Prices.cs", Prices.Replace("Base() => 10", "Base() => 12", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Feature prices");
        Git("switch", "-q", "main");
        Write("Prices.cs", Prices.Replace("Base() => 10", "Base() => 11", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Main prices");
        Conflicting("merge", "feature");
    }

    /// <summary>What the Commit window's Commit answered when pressed: why it would not commit.</summary>
    private static string CommitRefused(MainWindow window)
    {
        Task<bool> committing = window.CommitView.CommitAsync(push: false);
        Assert.False(Ui.Landed(committing, "the commit's answer"), "A commit was made with files still in conflict");
        return window.Status ?? string.Empty;
    }

    /// <summary>A file's row in the Commit window's Merge Conflicts.</summary>
    private static CommitRow Row(CommitView commit, string name)
    {
        Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == name && r.Change.Kind == ChangeKind.Conflicted), $"{name} under Merge Conflicts");
        return commit.Rows.OfType<CommitRow>().First(r => r.Change.Name == name && r.Change.Kind == ChangeKind.Conflicted);
    }

    /// <summary>The Conflicts dialog in front with one file chosen, its sides as said, and no Merge... to press for it.</summary>
    private static ConflictsDialog Chosen(MainWindow window, string name, string sides)
    {
        Ui.Landed(() => window.ConflictsWindow is not null, $"the Conflicts dialog on {name}");
        ConflictsDialog dialog = window.ConflictsWindow!;
        Assert.True(window.Frontmost == dialog, $"The Conflicts dialog is not in front of the window, {window.Frontmost?.Title} is");
        ConflictRow row = Assert.Single(dialog.Chosen);
        Assert.Equal($"{name} {sides}", $"{row.Conflict.Name} {row.Yours} {row.Theirs}");
        Button merge = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog).OfType<Button>().First(b => (b.Content as string) == "Merge…");
        Assert.False(merge.IsEffectivelyEnabled, $"The Conflicts dialog offers Merge… for {name}, which a side lacks");
        return dialog;
    }

    /// <summary>On Windows the merge window's Apply into a file another program holds waits for it before git marks it
    /// resolved: while it is held the status bar says it waits for that file and git still has it in conflict, and once the
    /// program lets go the file holds the result, resolved.</summary>
    [AvaloniaFact]
    public void Merge_apply_into_a_file_another_program_holds_says_it_waits_and_resolves_it_once_the_file_is_let_go()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace or write a file another program holds");
        Git("switch", "-q", "-c", "feature");
        Write("Prices.cs", Prices.Replace("Base() => 10", "Base() => 12", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Feature prices");
        Git("switch", "-q", "main");
        Write("Prices.cs", Prices.Replace("Base() => 10", "Base() => 11", StringComparison.Ordinal));
        Git("commit", "-q", "-am", "Main prices");
        Conflicting("merge", "feature");

        MainWindow window = Open();
        Assert.True(window.Perform(AppActions.ResolveConflicts), window.Status);
        Ui.Settle();
        ConflictsDialog dialog = Assert.IsType<ConflictsDialog>(window.Frontmost);
        dialog.Chosen = [dialog.Rows.Single(r => r.Conflict.Name == "Prices.cs")];
        Press(dialog, "Merge…");
        Ui.Landed(() => window.Frontmost is MergeWindow, "the merge window");
        MergeWindow merge = (MergeWindow)window.Frontmost!;
        MergeView view = merge.View;
        Click(merge, view, view.IconAt(0, MergeSide.Left, ignore: false));
        Click(merge, view, view.IconAt(0, MergeSide.Right, ignore: true));
        Assert.Equal((0, 0), (view.UnresolvedChanges, view.UnresolvedConflicts));
        string merged = Prices.Replace("Base() => 10", "Base() => 11", StringComparison.Ordinal);
        List<string> said = [];
        using IDisposable following = Ui.FollowStatus(window, said);
        using (new FileStream(Path.Combine(folder, "Prices.cs"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Button apply = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(merge).OfType<Button>().First(b => (b.Content as string) == "Apply Changes");
            Ui.Click(apply, settle: false);
            Ui.PumpUntil(() => said.Any(s => s.StartsWith("Waiting", StringComparison.Ordinal) || s.EndsWith("resolved", StringComparison.Ordinal)),
                "Apply to say it waits for the held Prices.cs");
            Assert.Equal(["Prices.cs"], Unmerged());
        }
        Ui.Landed(() => !merge.IsVisible, "the merge window closed once Prices.cs was let go");
        Assert.Equal(["Waiting for Prices.cs to be saved…", "Prices.cs resolved"],
            said.Where(s => s.StartsWith("Waiting", StringComparison.Ordinal) || s.StartsWith("Prices.cs", StringComparison.Ordinal)));
        Assert.Equal(merged, Read("Prices.cs"));
        Assert.Empty(Unmerged());
        window.Close();
    }

    /// <summary>Clicks a merge window where its view draws something (a change's arrow or X), as the person clicks it.</summary>
    private static void Click(MergeWindow merge, MergeView view, Point? at)
    {
        Assert.True(at is not null, "The merge window draws no arrow or X there");
        Ui.Click(view, at.Value);
    }

    /// <summary>Presses a button of a window by its words or its tooltip, as the person clicks it.</summary>
    private static void Press(Window window, string button)
    {
        Button? found = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Button>()
            .FirstOrDefault(b => (b.Content as string) == button || ToolTip.GetTip(b) as string == button);
        Assert.True(found is { IsEffectivelyEnabled: true }, $"{window.Title} has no {button} to press{(found is null ? string.Empty : " that is on")}");
        Ui.Click(found!);
    }

    /// <summary>The files git still has in conflict, by name.</summary>
    private string[] Unmerged() => [.. Git("diff", "--name-only", "--diff-filter=U").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(Path.GetFileName)!];

    /// <summary>A git command that is to stop for conflicts, as a merge or a pull does.</summary>
    private void Conflicting(params string[] arguments)
    {
        ChildResult result = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("git", arguments, folder), limit: TimeSpan.FromMinutes(1))),
            $"git {string.Join(' ', arguments)}");
        Assert.True(!result.Succeeded && Unmerged().Length > 0, $"git {string.Join(' ', arguments)} was to stop for conflicts: {result.Error}{result.Output}");
    }

    private void Write(string name, string text) => TestFolders.Write(folder, name, text);

    private string Read(string name) => File.ReadAllText(Path.Combine(folder, name));

    private string Git(params string[] arguments) => TestGit.Run(folder, arguments);
}
