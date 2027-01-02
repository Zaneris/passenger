using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Win32.SafeHandles;
using Passenger.App.Debugging;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>The Explorer's file operations: New Class writes a class in its folder's namespace and opens it; a rename
/// moves the file or folder and its open tabs with it; a delete goes to the Trash, another drive's own on Linux, and
/// closes its tab; each is one command of Undo; a name already there is refused with why.</summary>
[AboutMacOS]
public sealed class ExplorerFilesTests : ExplorerRig
{
    public ExplorerFilesTests() : this(TestFolders.Create("files-"), initialized: false)
    {
    }

    private ExplorerFilesTests(string folder, bool initialized = false)
        : base(folder, initialized)
    {
    }

    /// <summary>The Explorer's New, Rename, Delete, Paste and keys change the disk, the tabs and the tree as one
    /// command of Undo, a delete the Trash refuses keeping the open file and its edit, and a folder's chevron follows what
    /// it holds, as one flow, sharing a window across compatible file-operation steps.</summary>
    [AvaloniaFact]
    public void The_Explorers_new_rename_and_delete_change_the_disk_the_tabs_and_the_tree_as_one_command()
    {
        List<ExplorerFilesTests> toDispose = [];
        ExplorerFilesTests Make()
        {
            ExplorerFilesTests instance = new();
            toDispose.Add(instance);
            return instance;
        }
        MainWindow? shared = null;
        try
        {
            Flow.Step("New class rename and delete change the disk the tabs and the explorer", () => Make().New_class_rename_and_delete_change_the_disk_the_tabs_and_the_explorer(ref shared));
            Flow.Step("New class in a project with its own RootNamespace begins its namespace with it", () => Make().New_class_in_a_project_with_its_own_RootNamespace_begins_its_namespace_with_it(ref shared));
            Flow.Step("a folder made in a project keeps its item until it holds a file or goes each one command of Undo", () => Make().A_folder_made_in_a_project_keeps_its_item_until_it_holds_a_file_or_goes_each_one_command_of_Undo(ref shared));
            Flow.Step("a name with two dots in a row is made and renamed to and only a part climbing out is refused", () => Make().A_name_with_two_dots_in_a_row_is_made_and_renamed_to_and_only_a_part_climbing_out_is_refused(ref shared));
            Flow.Step("Delete on files chosen together asks once and moves them all to the Trash and one chosen alone is asked of by name", () => Make().Delete_on_files_chosen_together_asks_once_and_moves_them_all_to_the_Trash_and_one_chosen_alone_is_asked_of_by_name(ref shared));
            Flow.Step("Delete on a folder chosen with a file inside it moves the folder once with the file", () => Make().Delete_on_a_folder_chosen_with_a_file_inside_it_moves_the_folder_once_with_the_file(ref shared));
            Flow.Step("Delete greys on a project chosen with a file saying the project is removed chosen alone", () => Make().Delete_greys_on_a_project_chosen_with_a_file_saying_the_project_is_removed_chosen_alone(ref shared));
            Flow.Step("Delete on a file a project links from elsewhere removes only the link one command of Undo and leaves the file", () => Make().Delete_on_a_file_a_project_links_from_elsewhere_removes_only_the_link_one_command_of_Undo_and_leaves_the_file(ref shared));
            Flow.Step("a file or folder pasted where its name is the folder holding it is refused before any question and nothing moves", () => Make().A_file_or_folder_pasted_where_its_name_is_the_folder_holding_it_is_refused_before_any_question_and_nothing_moves(ref shared));
            Flow.Step("a folder is copied off the windows thread and Stop takes the copy away", () => Make().A_folder_is_copied_off_the_windows_thread_and_Stop_takes_the_copy_away(ref shared));
            Flow.Step("a move that fails once Replace was answered puts the file it replaced back", () => Make().A_move_that_fails_once_Replace_was_answered_puts_the_file_it_replaced_back(ref shared));
            Flow.Step("the explorers keys open and close a folder go up from its file and open a file on enter", () => Make().The_explorers_keys_open_and_close_a_folder_go_up_from_its_file_and_open_a_file_on_enter(ref shared));
            Flow.Step("a folder with nothing in it shows no chevron and gets one as a file comes and loses it as the file goes", () => Make().A_folder_with_nothing_in_it_shows_no_chevron_and_gets_one_as_a_file_comes_and_loses_it_as_the_file_goes(ref shared));
            Flow.Step("files dropped from outside on a folders row are copied into it as one command and elsewhere they open", () => Make().Files_dropped_from_outside_on_a_folders_row_are_copied_into_it_as_one_command_and_elsewhere_they_open(ref shared));
            Flow.Step("an HTML page opens in the browser from the explorer its editors menu and the keys", () => Make().An_HTML_page_opens_in_the_browser_from_the_explorer_its_editors_menu_and_the_keys(ref shared));
            Flow.Step("a file renamed in the explorer keeps its tab in both splits its undo its bookmark and its breakpoint", () => Make().A_file_renamed_in_the_explorer_keeps_its_tab_in_both_splits_its_undo_its_bookmark_and_its_breakpoint(ref shared));
            Flow.Step("Delete of a file a folder or several is one command Undo brings back from the Trash and Redo sends again", () => Make().Delete_of_a_file_a_folder_or_several_is_one_command_Undo_brings_back_from_the_Trash_and_Redo_sends_again(ref shared));
            Flow.Step("a delete the Trash refuses keeps the open file and its unsaved edit and one it takes goes with them kept in Local History", () => Make().A_delete_the_Trash_refuses_keeps_the_open_file_and_its_unsaved_edit_and_one_it_takes_goes_with_them_kept_in_Local_History(ref shared));
            Flow.Step("a game engines companion files follow their file renamed moved copied and deleted each one command of Undo", () => Make().A_game_engines_companion_files_follow_their_file_renamed_moved_copied_and_deleted_each_one_command_of_Undo(ref shared));
            Flow.Step("XAML names a file renamed or moved by its new path in the same command of Undo", () => Make().XAML_names_a_file_renamed_or_moved_by_its_new_path_in_the_same_command_of_Undo(ref shared));
            Flow.Step("the explorers rename delete and reveal run from its menu and from each keymaps keys", () => Make().The_explorers_rename_delete_and_reveal_run_from_its_menu_and_from_each_keymaps_keys(ref shared));
        }
        finally
        {
            shared?.Close();
            DisposeAll(toDispose);
        }
    }

    /// <summary>On Linux what the Explorer deletes on another drive than home's goes to that drive's own Trash, and Undo and
    /// Redo find it there, as a file, a folder and several chosen together do in the home one (#3120); where that drive
    /// takes none, a folder is carried to the home one off the window's thread (#3125).</summary>
    [AvaloniaFact]
    public void On_Linux_a_file_a_folder_or_several_deleted_on_another_drive_go_to_its_own_Trash_and_back()
    {
        OtherDrive.Needed();
        Flow.StepApart("Delete of a file a folder or several on another drive is one command Undo brings back from its own Trash and Redo sends there again",
            () => new ExplorerFilesTests(OtherDrive.Create("files-")), t =>
            {
                MainWindow? window = null;
                try
                {
                    t.Delete_of_a_file_a_folder_or_several_is_one_command_Undo_brings_back_from_the_Trash_and_Redo_sends_again(ref window);
                }
                finally
                {
                    window?.Close();
                }
            });
        Flow.StepApart("a folder carried to the home Trash goes off the windows thread, Stop leaving it whole, and Undo and Redo carry it the same way",
            () => new ExplorerFilesTests(OtherDrive.Create("files-")), t => t.A_folder_carried_to_the_home_Trash_goes_off_the_windows_thread_Stop_leaving_it_whole_and_Undo_and_Redo_carry_it_the_same_way());
    }

    private void New_class_rename_and_delete_change_the_disk_the_tabs_and_the_explorer(ref MainWindow? shared)
    {
        MainWindow window = OpenOrSwitch(ref shared);
        string models = PathNames.Canonical(Path.Combine(folder, "Models"));

        Assert.Null(window.CreateClass(models, "Order"));
        string order = Path.Combine(models, "Order.cs");
        Assert.Equal("namespace Shop.Models;\n\npublic class Order\n{\n    \n}\n", File.ReadAllText(order));
        Assert.Equal("Order.cs", window.EditorArea.Active?.Name);
        Assert.Contains(window.ExplorerView.Tree.Rows, r => r.Name == "Order.cs");
        Assert.Equal("Order.cs is already there", window.CreateFile(models, "Order.cs", string.Empty)?.English);

        // Made by Add as by New Item, it is taken back by Undo, and never what was done before it.
        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.ExplorerView.FocusRows();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => !File.Exists(order), () => $"Undo to take back the class Add made: {window.Status}");
        Assert.Null(window.CreateClass(models, "Order"));

        Assert.Null(Ui.Await(window.RenameAsync(order, "Purchase.cs"), "the rename"));
        string purchase = Path.Combine(models, "Purchase.cs");
        Assert.True(File.Exists(purchase));
        Assert.False(File.Exists(order));
        Assert.Equal(["Purchase.cs"], window.EditorArea.Documents.Select(d => d.Name));

        Assert.Null(Ui.Await(window.RenameAsync(models, "Domain"), "the rename"));
        Assert.Equal(PathNames.Canonical(Path.Combine(folder, "Domain", "Purchase.cs")), Assert.Single(window.EditorArea.Documents).Path);

        window.Confirm = (_, _, _) => Task.FromResult(true);
        string moved = Path.Combine(folder, "Domain", "Purchase.cs");
        Task<bool> deleting = window.DeleteAsync(PathNames.Canonical(moved));
        Assert.True(Ui.Await(deleting, "the delete"));
        Assert.False(File.Exists(moved));
        Assert.True(File.Exists(Path.Combine(trash, "Purchase.cs")));
        Assert.Empty(window.EditorArea.Documents);
        Assert.DoesNotContain(window.ExplorerView.Tree.Rows, r => r.Name == "Purchase.cs");

        string domain = PathNames.Canonical(Path.Combine(folder, "Domain"));
        File.WriteAllText(Path.Combine(domain, "Alpha.cs"), "class Alpha { }\n");
        File.WriteAllText(Path.Combine(domain, "Beta.cs"), "class Beta { }\n");
        window.OpenFile(Path.Combine(domain, "Alpha.cs"));
        window.OpenFile(Path.Combine(domain, "Beta.cs"));
        window.OpenFile(Path.Combine(domain, "Alpha.cs"));
        Ui.Settle();
        Assert.Null(Ui.Await(window.RenameAsync(domain, "Models"), "the rename"));
        Assert.Equal(PathNames.Canonical(Path.Combine(folder, "Models", "Alpha.cs")), window.EditorArea.Active?.Path);
        Assert.Equal(2, window.EditorArea.Documents.Count);

        // Typed as a person types it: the folder first, and the file's .cs by habit.
        string project = PathNames.Canonical(folder);
        Assert.Null(window.CreateType(project, "Shapes/Circle.cs", "Class"));
        string circle = Path.Combine(project, "Shapes", "Circle.cs");
        Assert.True(File.Exists(circle), $"Shapes/Circle.cs made no Shapes/Circle.cs, but {string.Join(", ", Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(project, f)))}");
        Assert.Equal("namespace Shop.Shapes;\n\npublic class Circle\n{\n    \n}\n", File.ReadAllText(circle));
        Assert.Equal(PathNames.Canonical(circle), window.EditorArea.Active?.Path);

        Assert.Equal("Circle.Shape is not a C# name", window.CreateType(project, "Circle.Shape", "Class")?.English);
    }

    /// <summary>New Class in a project that names its own RootNamespace begins the type's namespace with it, as the rest of its
    /// code and the SDK's item templates do, never with the project file's name.</summary>
    private void New_class_in_a_project_with_its_own_RootNamespace_begins_its_namespace_with_it(ref MainWindow? shared)
    {
        File.Delete(Path.Combine(folder, "Shop.csproj"));
        File.WriteAllText(Path.Combine(folder, "Shop.Core.Impl.csproj"), TestProjects.Library("<RootNamespace>Shop.Core</RootNamespace>"));
        MainWindow window = OpenOrSwitch(ref shared);
        string models = PathNames.Canonical(Path.Combine(folder, "Models"));
        Ui.WaitFor(() => window.ProjectOf(models) is { IsEvaluated: true }, "the project evaluated", TimeSpan.FromMinutes(1));

        Assert.Null(window.CreateClass(models, "Order"));
        string written = File.ReadAllText(Path.Combine(models, "Order.cs"));
        Assert.True(written == "namespace Shop.Core.Models;\n\npublic class Order\n{\n    \n}\n",
            $"New Class took a namespace other than the project's RootNamespace and the folder's:\n{written}");
    }

    /// <summary>New Folder in a project keeps the folder in its project file by a Folder item, as Visual Studio does, and a
    /// folder made inside it takes its place; a class made in it, or the folder deleted, takes the item out, a rename takes it
    /// along, and each is one command Undo takes back whole, the folder made with it; a file another program writes into it
    /// takes the item out too (#2297, #2388).</summary>
    private void A_folder_made_in_a_project_keeps_its_item_until_it_holds_a_file_or_goes_each_one_command_of_Undo(ref MainWindow? shared)
    {
        string project = Path.Combine(folder, "Shop.csproj");
        string written = File.ReadAllText(project);
        string root = PathNames.Canonical(folder);
        string reports = Path.Combine(root, "Reports");
        MainWindow window = OpenOrSwitch(ref shared);
        List<string> asked = Answer(window);

        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Kind != NodeKind.File && r.Into is { } into && PathNames.Same(into, root)));
        Assert.True(window.Perform(AppActions.NewFolder), $"New Folder did not run on the project's folder: {window.Status}");
        NamePopup popup = Assert.IsType<NamePopup>(window.Popup);
        window.KeyTextInput("Reports");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => !window.IsPopupOpen, () => $"New Folder to make Reports: {popup.Problem}");
        Assert.True(Directory.Exists(reports), $"New Folder made no Reports: {window.Status}");
        Assert.True(Kept("Reports") == File.ReadAllText(project), $"New Folder in Shop did not keep Reports in Shop.csproj as Visual Studio does:\n{File.ReadAllText(project)}");

        Assert.Null(Ui.Await(window.CreateFolderAsync(reports, "Monthly"), "New Folder Monthly"));
        Assert.True(Kept("Reports\\Monthly") == File.ReadAllText(project), $"Monthly made in Reports was not kept in Reports' place:\n{File.ReadAllText(project)}");
        Step(EditorActions.Undo, "Undone");
        Assert.False(Directory.Exists(Path.Combine(reports, "Monthly")), $"Undo of New Folder left Monthly: {window.Status}");
        Assert.Equal(Kept("Reports"), File.ReadAllText(project));
        Step(EditorActions.Redo, "Redone");
        Assert.True(Directory.Exists(Path.Combine(reports, "Monthly")) && Kept("Reports\\Monthly") == File.ReadAllText(project),
            $"Redo of New Folder did not make Monthly again with its item: {window.Status}\n{File.ReadAllText(project)}");
        Step(EditorActions.Undo, "Undone");

        Assert.Null(window.CreateClass(reports, "Summary"));
        Assert.True(written == File.ReadAllText(project), $"Reports, holding Summary.cs, kept its Folder item, which only an empty folder needs:\n{File.ReadAllText(project)}");
        Step(EditorActions.Undo, "Undone");
        Assert.False(File.Exists(Path.Combine(reports, "Summary.cs")), $"Undo of New Class left Summary.cs: {window.Status}");
        Assert.Equal(Kept("Reports"), File.ReadAllText(project));

        Assert.Null(Ui.Await(window.RenameAsync(reports, "Summaries"), "the rename"));
        Assert.Equal(Kept("Summaries"), File.ReadAllText(project));
        string summaries = Path.Combine(root, "Summaries");
        Assert.True(Ui.Await(window.DeleteAsync(summaries), "the delete"), $"Summaries was not deleted: {window.Status}");
        Assert.True(written == File.ReadAllText(project), $"Summaries deleted left its Folder item, naming a folder no longer there:\n{File.ReadAllText(project)}");
        Step(EditorActions.Undo, "Undone");
        Assert.True(Directory.Exists(summaries) && Kept("Summaries") == File.ReadAllText(project),
            $"Undo of the delete did not bring Summaries back with its item: {window.Status}\n{File.ReadAllText(project)}");

        string notes = TestFolders.Write(root, "Notes.txt", "notes\n");
        Assert.Null(Ui.Await(Moved(window.PutAsync([notes], summaries, copy: false)), "the move"));
        Assert.True(written == File.ReadAllText(project), $"Summaries, holding the Notes.txt moved into it, kept its Folder item:\n{File.ReadAllText(project)}");
        Step(EditorActions.Undo, "Undone");
        Assert.True(File.Exists(notes) && Kept("Summaries") == File.ReadAllText(project), $"Undo of the move did not put Notes.txt and Summaries' item back: {window.Status}");
        Assert.Equal(["Undo", "Redo", "Undo", "Undo", "Delete", "Undo", "Undo"], asked);

        // Another program's file in a kept folder, which the watcher hears, lets its item go too.
        File.WriteAllText(Path.Combine(summaries, "draft.txt"), "draft\n");
        Ui.WaitFor(() => written == File.ReadAllText(project), () => $"Summaries' item to go once another program wrote a file into it:\n{File.ReadAllText(project)}");

        // The project's text keeping one folder, as Visual Studio writes it.
        string Kept(string kept) => written.With($"  <ItemGroup>\n    <Folder Include=\"{kept}\\\" />\n  </ItemGroup>\n");

        void Step(string action, string done)
        {
            window.ExplorerView.Reveal(root);
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Kind != NodeKind.File && r.Into is { } into && PathNames.Same(into, root)));
            Ui.Run(window, action);
            Ui.WaitFor(() => window.Status?.StartsWith(done, StringComparison.Ordinal) == true || window.Status?.StartsWith("Cannot", StringComparison.Ordinal) == true,
                () => $"{action} to end: {window.Status}");
        }
    }

    private void A_delete_the_Trash_refuses_keeps_the_open_file_and_its_unsaved_edit_and_one_it_takes_goes_with_them_kept_in_Local_History(ref MainWindow? shared)
    {
        string notes = PathNames.Canonical(Path.Combine(folder, "Notes.txt"));
        File.WriteAllText(notes, "groceries\n");
        MainWindow window = OpenOrSwitch(ref shared);
        window.Autosaves = false;
        window.OpenFile(notes);
        window.EditorArea.CodeEditor.Focus();
        window.KeyTextInput("milk, ");
        Ui.Settle();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        // A Trash that is a file takes nothing, as one on another volume or a locked file would refuse.
        string full = Path.Combine(trash, "full");
        File.WriteAllText(full, string.Empty);
        Trash.Folder = full;
        try
        {
            Ui.ClickRow(window, Assert.Single(window.ExplorerView.Tree.Rows, r => r.Name == "Notes.txt"));
            Ui.Press(window, "BACK_SPACE");
            Assert.StartsWith("Notes.txt could not be deleted", window.Status, StringComparison.Ordinal);
            Assert.True(File.Exists(notes), "The file left although the Trash refused it");
            OpenDocument open = Assert.Single(window.EditorArea.Documents);
            Assert.Equal("milk, groceries\n", open.Text.Snapshot.ToString());
            Assert.True(File.ReadAllText(notes) == "milk, groceries\n" || open.IsModified, "The unsaved edit was marked saved without being written, so it would be lost");

            Trash.Folder = trash;
            window.EditorArea.CodeEditor.Focus();
            window.KeyTextInput("eggs, ");
            Ui.Settle();
            Assert.True(window.EditorArea.Active!.IsModified);
            // The Explorer's keys back by Cmd+1, not a click on its row, which so soon after the first is a double click opening it.
            Ui.Run(window, AppActions.FocusExplorer);
            Assert.True(window.ExplorerView.Rows().IsKeyboardFocusWithin && window.ExplorerView.SelectedNodes.Select(n => n.Name).SequenceEqual(["Notes.txt"]),
                $"Focus Explorer left the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name}, [{string.Join(", ", window.ExplorerView.SelectedNodes.Select(n => n.Name))}] chosen");
            Ui.Press(window, "BACK_SPACE");
            Ui.WaitFor(() => !File.Exists(notes) && window.EditorArea.Documents.Count == 0, "Notes.txt deleted and its tab closed");
            string trashed = File.ReadAllText(Path.Combine(trash, "Notes.txt"));
            Assert.True(trashed == "milk, eggs, groceries\n", $"The Trash has Notes.txt without what was typed into it before the delete, so the edit is lost: '{trashed}'");
            Passenger.App.History.LocalHistory history = window.LocalHistory!;
            Ui.WaitFor(() => history.Snapshot().Events.Any(e => e.Kind == Passenger.App.History.HistoryKind.Deleted && e.Path == notes), "Local History to keep the deletion");
            string? kept = history.Snapshot().Events.Last(e => e.Kind == Passenger.App.History.HistoryKind.Deleted && e.Path == notes).Before is { } hash
                && history.Content(hash) is { } bytes ? System.Text.Encoding.UTF8.GetString(bytes) : null;
            Assert.True(kept == "milk, eggs, groceries\n", $"Local History kept Notes.txt as deleted without what was typed into it: '{kept}'");
        }
        finally
        {
            Trash.Folder = trash;
            window.Autosaves = true;
        }
    }

    /// <summary>A folder pasted as a copy (#4118): the window goes on meanwhile, saying what it copies; stopped, nothing of it stays and nothing
    /// is kept to undo, and let go, it is one command of Undo.</summary>
    private void A_folder_is_copied_off_the_windows_thread_and_Stop_takes_the_copy_away(ref MainWindow? shared)
    {
        string models = PathNames.Canonical(Path.Combine(folder, "Models"));
        string into = Path.Combine(folder, "Copies");
        string copy = Path.Combine(into, "Models");
        TestFolders.Write(models, "deep/Part.txt", "part\n");
        Directory.CreateDirectory(into);
        string beside = TestFolders.Write(folder, "Beside.txt", "beside\n");
        MainWindow window = OpenOrSwitch(ref shared);
        window.OpenFile(beside);
        foreach (bool stops in new[] { true, false })
        {
            TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                Task holding = MadeFolders.HoldNextCarry(release.Task);
                Task<IReadOnlyList<string>> put = window.PutAsync([models], into, copy: true);
                Ui.PumpUntil(() => holding.IsCompleted || put.IsCompleted, "the copy to be held on its way");
                Assert.False(put.IsCompleted, $"The folder was copied before the window went on: {window.Status}");
                Assert.Equal(WindowWords.CopyingTo("Models", "Copies").Shown, window.Status);
                CodeEditor editor = window.EditorArea.CodeEditor;
                editor.Focus();
                int typed = editor.Document.Snapshot.Length;
                window.KeyTextInput("a");
                Assert.True(editor.Document.Snapshot.Length == typed + 1, "A key typed while a folder was copied did not reach the editor");
                if (stops)
                {
                    Assert.True(window.Perform(AppActions.StopWork), $"Stop Background Work did not run: {window.Status}");
                }
                release.SetResult();
                Assert.Equal(stops ? 0 : 1, Ui.Await(put, "the paste to end").Count);
            }
            finally
            {
                release.TrySetResult();
            }
            Assert.True(File.Exists(Path.Combine(copy, "deep", "Part.txt")) != stops, $"The copy is {(stops ? "there though it was stopped" : "not there")}: {window.Status}");
            if (stops)
            {
                Assert.Equal(WindowWords.StoppedCopying("Models").Shown, window.Status);
                Assert.False(Directory.Exists(copy), "A copy stopped left a part of it");
                Assert.NotEqual(WindowWords.CopyCommand("Models", "Copies"), window.EditorArea.Commands.ToUndo(null)?.Name);
            }
        }
        window.Confirm = (_, _, _) => Task.FromResult(true);
        Ui.ClickRow(window, Row(window, "Shop.csproj"));
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => !Directory.Exists(copy), () => $"one Undo to take the copy away: {window.Status}");
        Assert.True(File.Exists(Path.Combine(models, "deep", "Part.txt")), "Undo of a copy took the folder copied");
    }

    /// <summary>A file moved over another of its name (#4119): one that can't be moved is refused before any question, and where the move fails
    /// after Replace was answered, the file there is back in its place.</summary>
    private void A_move_that_fails_once_Replace_was_answered_puts_the_file_it_replaced_back(ref MainWindow? shared)
    {
        string from = Path.Combine(folder, "From");
        string into = Path.Combine(folder, "Into");
        string moving = TestFolders.Write(from, "same.txt", "the one moved\n");
        string there = TestFolders.Write(into, "same.txt", "the one there\n");
        MainWindow window = OpenOrSwitch(ref shared);
        int asked = 0;
        IDisposable? held = null;
        window.Confirm = (_, _, _) =>
        {
            asked++;
            held = Kept();
            return Task.FromResult(true);
        };
        try
        {
            Assert.Empty(Ui.Await(window.PutAsync([moving], into, copy: false), "the move refused once Replace was answered"));
            Assert.Equal(1, asked);
            Assert.True(File.Exists(moving) && File.Exists(there) && File.ReadAllText(there) == "the one there\n", $"The file Replace was answered for is not back where it was: {window.Status}");

            Assert.Empty(Ui.Await(window.PutAsync([moving], into, copy: false), "the move refused again"));
            Assert.True(asked == 1, "A file that can't be moved was asked about first");
        }
        finally
        {
            held?.Dispose();
            window.Confirm = (_, _, _) => Task.FromResult(true);
        }

        // Another program has the file on Windows; elsewhere its folder lets nothing out.
        IDisposable Kept()
        {
            if (OperatingSystem.IsWindows())
            {
                return new FileStream(moving, FileMode.Open, FileAccess.Read, FileShare.Read);
            }
            UnixFileMode mode = File.GetUnixFileMode(from);
            File.SetUnixFileMode(from, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            return new LetGo(() =>
            {
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(from, mode);
                }
            });
        }
    }

    private sealed class LetGo(Action run) : IDisposable
    {
        public void Dispose() => run();
    }

    /// <summary>A folder or file cut or copied and pasted where its name is the folder holding it (Docs/Docs beside Docs) is
    /// refused before any question: replacing that folder would send what was pasted to the Trash with it.</summary>
    private void A_file_or_folder_pasted_where_its_name_is_the_folder_holding_it_is_refused_before_any_question_and_nothing_moves(ref MainWindow? shared)
    {
        string root = PathNames.Canonical(folder);
        string outer = TestFolders.Write(root, "Docs/outer.md", "outer\n");
        string inner = TestFolders.Write(root, "Docs/Docs/inner.md", "inner\n");
        string notes = TestFolders.Write(root, "Notes/Notes", "notes\n");
        MainWindow window = OpenOrSwitch(ref shared);
        List<string> asked = Questions(window);
        foreach (string held in (string[])[Path.Combine(root, "Docs", "Docs"), notes])
        {
            foreach (string action in (string[])[EditorActions.Cut, EditorActions.Copy])
            {
                Choose(held);
                Ui.Run(window, action);
                Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Kind != NodeKind.File && r.Into is { } into && PathNames.Same(into, root)));
                Ui.Run(window, EditorActions.Paste);
                string refusal = Refusals.ReplacesItsFolder(Path.GetFileName(held)).Shown;
                Ui.WaitFor(() => window.Status == refusal, () => $"{action} and Paste of {Path.GetRelativePath(root, held)} beside the folder holding it to be refused: '{window.Status}'");
            }
        }
        Assert.True(asked.Count == 0, $"A paste over the folder holding what was pasted asked [{string.Join(" | ", asked)}], where it is refused unasked");
        Assert.True(File.ReadAllText(outer) == "outer\n" && File.ReadAllText(inner) == "inner\n" && File.ReadAllText(notes) == "notes\n",
            $"A refused paste moved or changed what it would have replaced: the folder holds [{string.Join(", ", Left(root))}]");
        Assert.True(!Directory.EnumerateFileSystemEntries(trash).Any(), $"A refused paste put [{string.Join(", ", Left(trash))}] in the Trash");
        Assert.Null(window.EditorArea.Commands.ToUndo(null));

        void Choose(string path)
        {
            window.ExplorerView.Reveal(path);
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == path));
        }
    }

    /// <summary>The files a game engine keeps beside one of its project's follow it in the Explorer as the engine's own editor
    /// takes them, each change one command of Undo: a Unity script's and a folder's .meta renamed and moved with them, its id
    /// kept; a copy's made with the original's settings under an id of its own; each deleted with its asset under one question
    /// naming the asset, Undo bringing both back; a native asset renamed naming its main object so, one Unity keeps in binary
    /// said and left. A Godot script's .uid goes to the Trash with it.</summary>
    private void A_game_engines_companion_files_follow_their_file_renamed_moved_copied_and_deleted_each_one_command_of_Undo(ref MainWindow? shared)
    {
        const string Meta = "fileFormatVersion: 2\nguid: 0123456789abcdef0123456789abcdef\nMonoImporter:\n  executionOrder: 7\n";
        const string FolderMeta = "fileFormatVersion: 2\nguid: 11112222333344445555666677778888\nfolderAsset: yes\n";
        const string NativeMeta = "fileFormatVersion: 2\nguid: 99990000aaaabbbbccccddddeeeeffff\nNativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 7400000\n";
        string unity = PathNames.Canonical(TestFolders.Create("unity-companions-"));
        string godot = PathNames.Canonical(TestFolders.Create("godot-companions-"));
        extraFolders.Add(unity);
        extraFolders.Add(godot);
        TestFolders.Write(unity, "ProjectSettings/ProjectVersion.txt", $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
        string scripts = Path.Combine(unity, "Assets", "Scripts");
        string mover = TestFolders.Write(unity, "Assets/Scripts/Mover.cs", "public class Mover { }\n");
        TestFolders.Write(unity, "Assets/Scripts/Mover.cs.meta", Meta);
        TestFolders.Write(unity, "Assets/Scripts.meta", FolderMeta);
        string code = Directory.CreateDirectory(Path.Combine(unity, "Assets", "Code")).FullName;
        string clip = TestFolders.Write(unity, "Assets/Clip.anim", Clip("Clip"));
        TestFolders.Write(unity, "Assets/Clip.anim.meta", NativeMeta);
        string baked = TestFolders.Write(unity, "Assets/Baked.asset", "\0\0\0\0binary");
        TestFolders.Write(unity, "Assets/Baked.asset.meta", NativeMeta);
        MainWindow window = OpenOrSwitch(ref shared, unity);
        List<string> asked = Questions(window);

        // A native asset renamed names its main object after it, as Unity's own rename does; one Unity keeps in binary is left, said.
        Assert.Null(Ui.Await(EnglishOf(window.RenameAsync(clip, "Walk Cycle.anim")), "the clip's rename"));
        string walking = Path.Combine(unity, "Assets", "Walk Cycle.anim");
        Assert.True(File.ReadAllText(walking) == Clip("Walk Cycle") && File.Exists(walking + ".meta"),
            $"Clip.anim renamed kept its main object's name, which Unity then warns of: {File.ReadAllText(walking)}");
        Undone("Rename");
        Assert.True(File.ReadAllText(clip) == Clip("Clip"), $"Undo of the rename left the clip named {File.ReadAllText(clip)}");
        Ui.Await(EnglishOf(window.RenameAsync(baked, "Cooked.asset")), "the binary asset's rename");
        Assert.True(File.ReadAllText(Path.Combine(unity, "Assets", "Cooked.asset")) == "\0\0\0\0binary"
            && window.Status?.Contains(App.CSharp.AssistWords.UnityNameLeft("Cooked.asset", "Cooked").English, StringComparison.Ordinal) == true,
            $"A binary asset renamed was written, or its name left unsaid: {window.Status}");

        Assert.Null(Ui.Await(EnglishOf(window.RenameAsync(mover, "Walker.cs")), "the rename"));
        string walker = Path.Combine(scripts, "Walker.cs");
        Assert.True(File.Exists(walker + ".meta") && File.ReadAllText(walker + ".meta") == Meta && !File.Exists(mover + ".meta"),
            $"Mover.cs renamed left its .meta behind, so Unity gives Walker.cs a new id and its scenes lose it: [{string.Join(", ", Left(scripts))}]");
        Undone("Rename");
        Assert.True(File.ReadAllText(mover + ".meta") == Meta && !File.Exists(walker + ".meta"), $"Undo of the rename left [{string.Join(", ", Left(scripts))}]");

        Assert.Null(Ui.Await(Moved(window.PutAsync([scripts], code, copy: false)), "the move"));
        Assert.True(File.ReadAllText(Path.Combine(code, "Scripts.meta")) == FolderMeta && !File.Exists(scripts + ".meta"),
            $"Scripts moved into Code left its .meta behind: [{string.Join(", ", Left(Path.Combine(unity, "Assets")))}]");
        Undone("Move");
        Assert.True(File.ReadAllText(scripts + ".meta") == FolderMeta && !File.Exists(Path.Combine(code, "Scripts.meta")), $"Undo of the move left [{string.Join(", ", Left(Path.Combine(unity, "Assets")))}]");

        Assert.Single(Ui.Await(window.PutAsync([mover, mover + ".meta"], code, copy: true), "the copy of the script"));
        Assert.Single(Ui.Await(window.PutAsync([scripts], code, copy: true), "the copy of the folder"));
        string[] copies = [Path.Combine(code, "Mover.cs.meta"), Path.Combine(code, "Scripts", "Mover.cs.meta"), Path.Combine(code, "Scripts.meta")];
        string[] ids = [.. copies.Select(c => File.Exists(c) ? File.ReadAllLines(c)[1] : "none"), "guid: 0123456789abcdef0123456789abcdef", "guid: 11112222333344445555666677778888"];
        Assert.True(ids.Distinct().Count() == 5 && ids.Take(3).All(i => System.Text.RegularExpressions.Regex.IsMatch(i, "^guid: [0-9a-f]{32}$")),
            $"A copy kept its original's id, or was given none, so Unity takes the two for one asset: {string.Join(", ", ids)}");
        Assert.True(File.ReadAllText(copies[0]).Replace(ids[0], "guid: 0123456789abcdef0123456789abcdef", StringComparison.Ordinal) == Meta,
            $"The script's copy lost its original's import settings: {File.ReadAllText(copies[0])}");
        Assert.True(File.ReadAllText(mover + ".meta") == Meta && File.ReadAllText(scripts + ".meta") == FolderMeta, "A copy changed its original's .meta");

        asked.Clear();
        window.ExplorerView.Reveal(mover);
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == mover));
        Ui.Press(window, "DELETE");
        Ui.WaitFor(() => Finished(window, "Moved"), "Mover.cs to go to the Trash");
        Assert.True(!File.Exists(mover + ".meta") && asked.Count == 1 && asked[0].Contains("Mover.cs", StringComparison.Ordinal) && !asked[0].Contains(".meta", StringComparison.Ordinal),
            $"Delete on Mover.cs asked [{string.Join(" | ", asked)}] and left [{string.Join(", ", Left(scripts))}], where its .meta goes with it unasked");
        Undone("Delete");
        Assert.True(File.Exists(mover) && File.ReadAllText(mover + ".meta") == Meta, $"Undo of the delete left [{string.Join(", ", Left(scripts))}]");

        TestFolders.Write(godot, "project.godot", "config_version=5\n");
        string player = TestFolders.Write(godot, "player.gd", "extends Node\n");
        TestFolders.Write(godot, "player.gd.uid", "uid://cplayerscrpt1\n");
        window = OpenOrSwitch(ref shared, godot);
        Questions(window);
        window.ExplorerView.Reveal(player);
        Ui.Settle();
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == player));
        Ui.Press(window, "DELETE");
        Ui.WaitFor(() => Finished(window, "Moved"), "player.gd to go to the Trash");
        Assert.False(File.Exists(player + ".uid"), $"Delete on player.gd left its .uid, which Godot's own Delete takes: {window.Status}");

        // A clip as Unity writes one, its main object named.
        static string Clip(string name) => $"%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!74 &7400000\nAnimationClip:\n  m_ObjectHideFlags: 0\n  m_Name: {name}\n  serializedVersion: 7\n";

        // Undo from the Explorer, the Assets folder's row chosen, once the command named so.
        void Undone(string command)
        {
            Assert.StartsWith(command, window.EditorArea.Commands.ToUndo(null)?.Name.English ?? string.Empty, StringComparison.Ordinal);
            window.ExplorerView.Reveal(code);
            Ui.Settle();
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Path == code));
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => window.Status?.StartsWith("Undone", StringComparison.Ordinal) == true || window.Status?.StartsWith("Cannot", StringComparison.Ordinal) == true,
                () => $"Undo of the {command}: {window.Status}");
        }
    }

    /// <summary>An include and a StartupUri follow the file they name, in a tab or not, and a XAML file moved still names what it did from its
    /// new folder (#4288); one moved to another project is told.</summary>
    private void XAML_names_a_file_renamed_or_moved_by_its_new_path_in_the_same_command_of_Undo(ref MainWindow? shared)
    {
        const string App = "<Application StartupUri=\"Main.axaml\">\n  <ResourceInclude Source=\"/Styles/Colors.axaml\" />\n</Application>\n", Main = "<Window>\n  <StyleInclude Source=\"Styles/Colors.axaml\" />\n</Window>\n";
        string shop = PathNames.Canonical(Path.GetDirectoryName(TestFolders.Write(folder, "Shop/Shop.csproj", TestProjects.Library()))!), other = PathNames.Canonical(Path.GetDirectoryName(TestFolders.Write(folder, "Other/Other.csproj", TestProjects.Library()))!);
        string app = PathNames.Canonical(TestFolders.Write(folder, "Shop/App.axaml", App)), main = PathNames.Canonical(TestFolders.Write(folder, "Shop/Main.axaml", Main)), colors = PathNames.Canonical(TestFolders.Write(folder, "Shop/Styles/Colors.axaml", "<ResourceDictionary />\n"));
        File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution>\n  <Project Path=\"Shop/Shop.csproj\" />\n  <Project Path=\"Other/Other.csproj\" />\n</Solution>\n");
        MainWindow window = OpenOrSwitch(ref shared);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        Ui.WaitFor(() => window.Session.Projects.Count == 2, "both projects listed");
        window.OpenFile(app);
        Ui.Settle();
        string Now(string path) => window.EditorArea.TextOf(path)!.ToString();

        Assert.Null(Ui.Await(window.RenameAsync(colors, "Palette.axaml"), "the rename"));
        Assert.Equal(App.Replace("Colors", "Palette", StringComparison.Ordinal), Now(app));
        Assert.Equal(Main.Replace("Colors", "Palette", StringComparison.Ordinal), Now(main));
        Undo();
        Assert.True(Now(app) == App && Now(main) == Main && File.Exists(colors), $"One Undo did not take back the rename with the names that followed it: {window.Status}");

        string views = Directory.CreateDirectory(Path.Combine(shop, "Views")).FullName, moved = Path.Combine(views, "Main.axaml");
        Assert.Single(Ui.Await(window.PutAsync([main], views, copy: false), "the move"));
        Assert.Equal(App.Replace("Main.axaml", "Views/Main.axaml", StringComparison.Ordinal), Now(app));
        Assert.Equal(Main.Replace("Styles/", "../Styles/", StringComparison.Ordinal), Now(moved));
        Undo();
        Assert.True(Now(app) == App && Now(main) == Main, $"One Undo did not take back the move with the names that followed it: {window.Status}");

        Assert.Single(Ui.Await(window.PutAsync([colors], other, copy: false), "the move to another project"));
        Assert.Equal(App, Now(app));
        Assert.Contains(Passenger.App.CSharp.AssistWords.XamlSourceLeft(file: Words.Verbatim("App.axaml"), sources: Words.Verbatim("/Styles/Colors.axaml")).Shown, window.Status, StringComparison.Ordinal);

        void Undo()
        {
            Ui.ClickRow(window, window.ExplorerView.Tree.Rows[0]);
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => File.Exists(main) && File.Exists(colors), () => $"Undo to end: {window.Status}");
            Ui.Await(window.EditorArea.Commands.WrittenAsync(), "Undo's writes");
            Ui.Settle();
        }
    }

    /// <summary>Two dots in a row inside a name are the name's own (release..notes.txt): New File, New Folder and Rename take
    /// them, and refuse only ".." as a whole name or one of its folders, which would climb out of the folder.</summary>
    private void A_name_with_two_dots_in_a_row_is_made_and_renamed_to_and_only_a_part_climbing_out_is_refused(ref MainWindow? shared)
    {
        string root = PathNames.Canonical(folder);
        string models = Path.Combine(root, "Models");
        MainWindow window = OpenOrSwitch(ref shared);

        Assert.Null(window.CreateFile(models, "release..notes.txt", "notes\n"));
        Assert.Null(Ui.Await(window.CreateFolderAsync(models, "v1..2"), "New Folder"));
        Assert.Null(Ui.Await(window.RenameAsync(Path.Combine(models, "release..notes.txt"), "notes..old.txt"), "the rename"));
        Assert.True(File.ReadAllText(Path.Combine(models, "notes..old.txt")) == "notes\n" && Directory.Exists(Path.Combine(models, "v1..2"))
            && !File.Exists(Path.Combine(models, "release..notes.txt")), $"Names with two dots in a row were not made or renamed to: Models holds [{string.Join(", ", Left(models))}]");
        foreach (string climbing in (string[])["..", "../out.txt", "Sub/../out.txt"])
        {
            Assert.Equal($"{climbing} is not a file name", window.CreateFile(models, climbing, string.Empty)?.English);
        }
        Assert.False(File.Exists(Path.Combine(root, "out.txt")), "A name climbing out of its folder made a file outside it");

        // Either slash parts a name's folders, and one at its start leaves it in the folder it is typed for, wherever a name is asked (#4121).
        string deep = Path.Combine(models, "Deep");
        foreach ((string typed, string name) in (IEnumerable<(string, string)>)[("/Deep/one.txt", "one.txt"), ("\\Deep\\two.txt", "two.txt"), ("Deep\\Form.cs", "Form.cs"), ("Deep/Form.Designer.cs", "Form.Designer.cs")])
        {
            Assert.Null(window.CreateFile(models, typed, "// made\n"));
            Assert.True(File.Exists(Path.Combine(deep, name)), $"New File {typed} made no Deep/{name}: [{string.Join(", ", Left(models))}]");
        }
        Assert.Null(Ui.Await(window.CreateFolderAsync(models, "/Deep\\Down/"), "New Folder"));
        Assert.True(Directory.Exists(Path.Combine(deep, "Down")), "New Folder /Deep\\Down/ made no Deep/Down");
        foreach (string none in (string[])["/", "Deep/"])
        {
            Assert.Equal(WindowWords.NameNeeded.English, window.CreateFile(models, none, string.Empty)?.English);
        }
        Assert.Null(Ui.Await(window.RenameAsync(Path.Combine(deep, "Form.cs"), "\\Forms/Main.cs"), "the rename"));
        Assert.True(File.Exists(Path.Combine(deep, "Forms", "Main.cs")) && File.Exists(Path.Combine(deep, "Forms", "Main.Designer.cs")),
            $"A form renamed into a folder left a file of it behind: [{string.Join(", ", Directory.EnumerateFiles(deep, "*", SearchOption.AllDirectories))}]");
        Answer(window);
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows[0]);
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.Exists(Path.Combine(deep, "Form.cs")) && File.Exists(Path.Combine(deep, "Form.Designer.cs")) && !Directory.Exists(Path.Combine(deep, "Forms")),
            () => $"one Undo to take the form back out and its folder away: {window.Status}");
        Task<IReadOnlyList<string>> duplicated = window.PutAsync([Path.Combine(deep, "two.txt")], deep, copy: true);
        Ui.WaitFor(() => window.Popup is NamePopup, "the copy's name asked for");
        ((NamePopup)window.Popup!).Text = string.Empty;
        window.KeyTextInput("/Copies\\two.txt");
        Ui.Press(window, "ENTER");
        string copy = Path.Combine(deep, "Copies", "two.txt");
        Assert.True(Ui.Await(duplicated, "the copy") is [{ } put] && put == copy && File.Exists(copy), $"The copy went to no Deep/Copies: {window.Status}");
        Ui.ClickRow(window, window.ExplorerView.Tree.Rows[0]);
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => !Directory.Exists(Path.Combine(deep, "Copies")), () => $"one Undo to take the copy away with its folder: {window.Status}");
    }

    private void A_file_renamed_in_the_explorer_keeps_its_tab_in_both_splits_its_undo_its_bookmark_and_its_breakpoint(ref MainWindow? shared)
    {
        string models = PathNames.Canonical(Path.Combine(folder, "Models"));
        string order = Path.Combine(models, "Order.cs");
        File.WriteAllText(order, "namespace Shop.Models;\n\npublic class Order\n{\n    public int Total;\n}\n");
        MainWindow window = OpenOrSwitch(ref shared);
        window.Autosaves = false;
        try
        {
            window.OpenFile(order);
            EditorArea area = window.EditorArea;
            OpenDocument document = Assert.Single(area.Documents);
            area.CodeEditor.GoTo(new TextPosition(4, 21));
            window.KeyTextInput(" // the sum");
            area.CodeEditor.GoTo(new TextPosition(4, 0));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.Run(window, AppActions.ToggleBookmark);
            Assert.True(window.Perform(AppActions.SplitRight));
            Ui.Settle();

            bool heard = false;
            window.FolderWatcher!.Changed += (_, changes) => heard |= changes.Paths.Any(p => Path.GetFileName(p) is "Order.cs" or "Purchase.cs");
            Assert.Null(Ui.Await(window.RenameAsync(order, "Purchase.cs"), "the rename"));
            // The folder watcher hears of the move after it, and must not take it for the file deleted.
            Ui.WaitFor(() => heard, "the folder watcher to hear of the move");
            Ui.Settle();
            string purchase = Path.Combine(models, "Purchase.cs");
            Assert.False(File.Exists(order), "Order.cs is still on disk after its rename");
            Assert.Equal("namespace Shop.Models;\n\npublic class Order\n{\n    public int Total; // the sum\n}\n", File.ReadAllText(purchase));
            Assert.True(ReferenceEquals(document, Assert.Single(area.Documents)), "The renamed file was closed and opened again, losing its undo and carets");
            Assert.Equal(purchase, document.Path);
            Assert.True(area.Groups.Count == 2, "The rename closed the file's second split");
            Assert.All(area.Groups, group => Assert.Same(document, Assert.Single(group.Tabs).Document));
            Assert.Equal(["Purchase.cs", "Purchase.cs"], window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains(StyleClasses.TabName)).Select(t => t.Text));
            Assert.Empty(window.Debugger.Breakpoints.In(order));
            Assert.Equal(4, Assert.Single(window.Debugger.Breakpoints.In(purchase)).Line);
            Assert.Contains(new LineMark(4, LineMarkKind.Breakpoint), area.CodeEditor.LineMarks);
            Assert.Equal(purchase, Assert.Single(window.Bookmarks.All).Path);
            Assert.Equal([4], document.Bookmarks);

            area.CodeEditor.GoTo(new TextPosition(0, 0));
            area.CodeEditor.Focus();
            Ui.Press(window, "Enter");
            Assert.Equal(5, Assert.Single(window.Debugger.Breakpoints.In(purchase)).Line);
            area.CodeEditor.TryExecute(EditorActions.Undo);
            area.CodeEditor.TryExecute(EditorActions.Undo);
            Ui.Settle();
            Assert.Equal("namespace Shop.Models;\n\npublic class Order\n{\n    public int Total;\n}\n", document.Text.Snapshot.ToString());
            Assert.Equal(4, Assert.Single(window.Debugger.Breakpoints.In(purchase)).Line);
        }
        finally
        {
            window.Autosaves = true;
        }
    }

    /// <summary>Files dragged in from the system's file manager: on a folder's row, lit while they are over it, they are copied into
    /// it, one command of Undo; on a file's row, as anywhere else, they open where they are.</summary>
    private void Files_dropped_from_outside_on_a_folders_row_are_copied_into_it_as_one_command_and_elsewhere_they_open(ref MainWindow? shared)
    {
        Directory.CreateDirectory(Path.Combine(folder, "into"));
        string[] own = ["beside.txt", "left.txt", "apart.txt"];
        Array.ForEach(own, name => File.WriteAllText(Path.Combine(folder, name), name + "\n"));
        string outside = PathNames.Canonical(TestFolders.Create("dropped-"));
        string[] dropped = [TestFolders.Write(outside, "one.txt", "one\n"), TestFolders.Write(outside, "two.txt", "two\n")];
        try
        {
            MainWindow window = OpenOrSwitch(ref shared);
            // Undo of more than one file asks first.
            window.Confirm = (_, _, _) => Task.FromResult(true);
            Drop(Row(window, "into"));
            string[] copies = [Path.Combine(folder, "into", "one.txt"), Path.Combine(folder, "into", "two.txt")];
            Ui.WaitFor(() => copies.All(File.Exists), () => $"both files copied into the folder they were dropped on: {window.Status}");
            Assert.True(dropped.All(File.Exists), "A drop from the file manager moved the files rather than copy them");
            Assert.DoesNotContain(window.EditorArea.Documents, d => dropped.Contains(d.Path));
            Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
            Ui.WaitFor(() => !copies.Any(File.Exists), () => $"one Undo to take both copies back: {window.Status}");

            // Dragged out of the Explorer onto the editors, a file opens as one dragged from outside does.
            Point from = Middle(Ui.Row(window.ExplorerView, Row(window, "beside.txt")));
            Ui.Drag(window, from, Middle(window.EditorArea));
            Ui.WaitFor(() => window.EditorArea.Active?.Name == "beside.txt", () => $"the file dragged onto the editors to open, where {window.EditorArea.Active?.Name ?? "nothing"} is shown");

            Drop(Row(window, "beside.txt"));
            Ui.WaitFor(() => dropped.All(path => window.EditorArea.Documents.Any(d => d.Path == path)), "the files dropped on a file's row to open");

            // In the group under the pointer, which lights, not the one worked in last; from outside too (#4300).
            Assert.True(window.Perform(AppActions.SplitRight), $"The editors were not split: {window.Status}");
            Ui.Settle();
            Passenger.App.Editors.EditorGroup left = window.EditorArea.Groups[0], right = window.EditorArea.Groups[1];
            Assert.Same(right, window.EditorArea.ActiveGroup);
            Ui.Drag(window, Middle(Ui.Row(window.ExplorerView, Row(window, "left.txt"))), Middle(left));
            Ui.WaitFor(() => window.EditorArea.Active?.Name == "left.txt", () => $"the file dragged onto the left group to open: {window.Status}");
            Assert.True(window.EditorArea.ActiveGroup == left && left.Tabs.Any(t => t.Document.Name == "left.txt") && !right.Tabs.Any(t => t.Document.Name == "left.txt"), "A file dragged onto the left group opened in the other");
            string third = TestFolders.Write(outside, "three.txt", "three\n");
            Ui.Drop(window, right, third);
            Ui.WaitFor(() => right.Tabs.Any(t => t.Document.Path == third), "the file dropped from outside on the right group to open there");

            // An editor window of its own takes what is let go over it, as it stands over the main one.
            window.EditorArea.OpenInNewWindow(right, window.EditorArea.Active!);
            Ui.Settle();
            Passenger.App.Editors.EditorWindow apart = Assert.Single(window.EditorArea.Windows);
            window.EditorArea.SetActiveGroup(left);
            PixelPoint over = apart.Groups[0].PointToScreen(new Point(apart.Groups[0].Bounds.Width / 2, apart.Groups[0].Bounds.Height / 2));
            Ui.Drag(window, Middle(Ui.Row(window.ExplorerView, Row(window, "apart.txt"))), window.PointToClient(over));
            Ui.WaitFor(() => apart.Groups[0].Tabs.Any(t => t.Document.Name == "apart.txt"), () => $"the file dragged onto the editor window to open in it, where [{string.Join(", ", left.Tabs.Select(t => t.Document.Name))}] are in the main one");

            Point Middle(Control of) => of.TranslatePoint(new Point(of.Bounds.Width / 2, of.Bounds.Height / 2), window)!.Value;

            void Drop(ExplorerNode row) => Ui.Drop(window, Ui.Row(window.ExplorerView, row), dropped);
        }
        finally
        {
            TestFolders.Delete(outside);
        }
    }

    /// <summary>An HTML page opens in the person's browser from the Explorer's Open In, from its editor's menu and from the
    /// keys Rider gives Open in Browser, the window handing the browser the file's address (headless, recorded and opened
    /// nowhere); a file that is no page is refused, saying why.</summary>
    private void An_HTML_page_opens_in_the_browser_from_the_explorer_its_editors_menu_and_the_keys(ref MainWindow? shared)
    {
        File.WriteAllText(Path.Combine(folder, "index.html"), "<!doctype html>\n<title>Shop</title>\n");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "notes\n");
        MainWindow window = OpenOrSwitch(ref shared);
        string page = Row(window, "index.html").Path!;
        Uri address = new(page);
        Ui.ChooseFromRowMenu(window, Row(window, "index.html"), "Open In", "Browser");
        Assert.Equal([address], window.Browsed);

        window.OpenFile(page);
        Ui.Settle();
        Ui.ChooseFromEditorMenu(window, "Open In", "Browser");
        Assert.Equal([address, address], window.Browsed);
        window.EditorArea.CodeEditor.Focus();
        Ui.Press(window, Ui.Shortcut(AppActions.OpenInBrowser));
        Assert.Equal([address, address, address], window.Browsed);

        window.OpenFile(Path.Combine(folder, "notes.txt"));
        Ui.Settle();
        window.EditorArea.CodeEditor.Focus();
        Ui.Press(window, Ui.Shortcut(AppActions.OpenInBrowser));
        Assert.True(window.Browsed.Count == 3, $"Open in Browser opened {window.Browsed[^1]}, which is no HTML page");
        Assert.Equal("notes.txt is not an HTML page", window.Status);
    }

    /// <summary>Delete on a file chosen with others (Ctrl+click, Cmd+click on macOS) asks once, by their count, and moves
    /// every one to the Trash, closing their tabs and saying so in one line; a file chosen alone is asked of by its name, as
    /// before.</summary>
    private void Delete_on_files_chosen_together_asks_once_and_moves_them_all_to_the_Trash_and_one_chosen_alone_is_asked_of_by_name(ref MainWindow? shared)
    {
        string[] names = ["a.txt", "b.txt", "c.txt", "d.txt", "e.txt"];
        foreach (string name in names)
        {
            File.WriteAllText(Path.Combine(folder, name), name);
        }
        MainWindow window = OpenOrSwitch(ref shared);
        List<string> asked = Questions(window);
        foreach (string name in (string[])["a.txt", "b.txt", "c.txt", "e.txt"])
        {
            window.OpenFile(Path.Combine(folder, name));
        }
        Ui.Settle();

        // Each row found first, as finding one chooses it.
        ExplorerNode[] rows = [.. names.Select(name => Row(window, name))];
        Ui.ClickRow(window, rows[0]);
        AlsoChoose(window, rows[1]);
        AlsoChoose(window, rows[2]);
        Ui.Press(window, "DELETE");
        Ui.WaitFor(() => Finished(window, "Moved"), "the three files chosen to go to the Trash");
        string[] left = [.. names.Where(name => File.Exists(Path.Combine(folder, name)))];
        Assert.True(left.SequenceEqual(["d.txt", "e.txt"]), $"Delete on three files chosen left [{string.Join(", ", left)}], so the rest of those chosen were not deleted: '{window.Status}'");
        Assert.True(asked.SequenceEqual(["Move 3 files to the Trash?"]), $"Delete on three files chosen asked [{string.Join(" | ", asked)}], where one question of all three was due");
        Assert.All(["a.txt", "b.txt", "c.txt"], name => Assert.True(File.Exists(Path.Combine(trash, name)), $"{name} is not in the Trash, so it cannot be put back"));
        Assert.True(window.EditorArea.Documents.Select(d => d.Name).SequenceEqual(["e.txt"]),
            $"The tabs left are [{string.Join(", ", window.EditorArea.Documents.Select(d => d.Name))}], so a file deleted still shows as open");
        Assert.Equal("Moved a.txt, b.txt and c.txt to the Trash", window.Status);

        asked.Clear();
        Ui.ClickRow(window, rows[3]);
        Ui.Press(window, "DELETE");
        Ui.WaitFor(() => !File.Exists(Path.Combine(folder, "d.txt")) || window.Status?.Contains("could not", StringComparison.Ordinal) == true, "d.txt to go to the Trash");
        Assert.True(asked.SequenceEqual(["Move d.txt to the Trash?"]), $"Delete on a file chosen alone asked [{string.Join(" | ", asked)}], not of it by its name");
        Assert.Equal("Moved d.txt to the Trash", window.Status);
        Assert.True(File.Exists(Path.Combine(folder, "e.txt")) && window.EditorArea.Documents.Count == 1, "Delete on a file chosen alone took a file not chosen");
    }

    /// <summary>The Explorer's Delete, of a file, a folder or several chosen together, is one command of global undo named
    /// after them: Undo asks by that name and brings each back from the Trash with what it held, the Trash keeping it no
    /// more, and Redo sends it there again. On Windows through the Recycle Bin itself, and in a folder on another drive than
    /// home's on Linux through that drive's own Trash.</summary>
    private void Delete_of_a_file_a_folder_or_several_is_one_command_Undo_brings_back_from_the_Trash_and_Redo_sends_again(ref MainWindow? shared)
    {
        bool elsewhere = OperatingSystem.IsLinux() && OtherDrive.Holds(folder);
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "notes\n");
        File.WriteAllText(Path.Combine(folder, "Models", "Order.cs"), "class Order { }\n");
        File.WriteAllText(Path.Combine(folder, "a.txt"), "a\n");
        File.WriteAllText(Path.Combine(folder, "b.txt"), "b\n");
        MainWindow window = OpenOrSwitch(ref shared, setTrash: false);
        Trash.Folder = OperatingSystem.IsWindows() || elsewhere ? null : trash;
        if (OperatingSystem.IsLinux())
        {
            FreedesktopTrash.Home = trash;
        }
        List<string> asked = Questions(window);
        try
        {
            Deleted(["Notes.txt"], "Delete Notes.txt", () => Ui.ClickRow(window, Row(window, "Notes.txt")));
            Deleted(["Models"], "Delete Models", () => Ui.ClickRow(window, Row(window, "Models")));
            Deleted(["a.txt", "b.txt"], "Delete a.txt and b.txt", () =>
            {
                ExplorerNode a = Row(window, "a.txt");
                ExplorerNode b = Row(window, "b.txt");
                Ui.ClickRow(window, a);
                AlsoChoose(window, b);
            });
        }
        finally
        {
            if (OperatingSystem.IsLinux())
            {
                FreedesktopTrash.Home = null;
            }
            Trash.Folder = trash;
        }

        // Deletes what choose picks, then takes the delete back and makes it again, each item checked on disk and in the Trash.
        void Deleted(string[] names, string command, Action choose)
        {
            string[] paths = [.. names.Select(name => PathNames.Canonical(Path.Combine(folder, name)))];
            Dictionary<string, string> held = paths.ToDictionary(path => path, Contents);
            choose();
            Ui.Press(window, "DELETE");
            Ui.WaitFor(() => paths.All(path => !Path.Exists(path)) || window.Status?.Contains("could not", StringComparison.Ordinal) == true, $"{command} to go to the Trash");
            CommandHistory.Command done = window.EditorArea.Commands.ToUndo(null)
                ?? throw new Xunit.Sdk.XunitException($"{command} left no command for Undo to take back: {window.Status}");
            Assert.Equal(command, done.Name.English);
            Trashed[] went = [.. done.Deleted.Select(d => d.Went ?? throw new Xunit.Sdk.XunitException($"The Trash kept {Path.GetFileName(d.Path)} nowhere Passenger finds"))];
            Assert.True(went.Length == names.Length && went.All(Trash.Holds), $"{command} put [{string.Join(", ", went.Select(w => w.At))}] in the Trash, not each of {string.Join(", ", names)}");
            Assert.True(!elsewhere || went.All(w => OtherDrive.Holds(w.At)), $"{command} on {OtherDrive.Top} put [{string.Join(", ", went.Select(w => w.At))}] elsewhere than that drive's own Trash");

            asked.Clear();
            Step(EditorActions.Undo);
            Ui.WaitFor(() => paths.All(Path.Exists) || window.Status?.Contains("Cannot", StringComparison.Ordinal) == true,
                () => $"Undo of {command} to bring each back; asked [{string.Join(" | ", asked)}], the status bar saying '{window.Status}'");
            Assert.True(asked.SequenceEqual([$"Undo {command}? It brings back {Plural.Listed(names)}."]), $"Undo of {command} asked [{string.Join(" | ", asked)}]");
            Assert.All(paths, path => Assert.True(Contents(path) == held[path], $"Undo of {command} brought {Path.GetFileName(path)} back holding {Contents(path)}, not {held[path]}"));
            Assert.True(!went.Any(Trash.Holds), $"After Undo of {command} the Trash still holds [{string.Join(", ", went.Where(Trash.Holds).Select(w => w.At))}]");

            asked.Clear();
            Step(EditorActions.Redo);
            Ui.WaitFor(() => paths.All(path => !Path.Exists(path)) || window.Status?.Contains("Cannot", StringComparison.Ordinal) == true,
                () => $"Redo of {command} to send each to the Trash again; asked [{string.Join(" | ", asked)}], the status bar saying '{window.Status}'");
            Assert.True(asked.SequenceEqual([$"Redo {command}? It deletes {Plural.Listed(names)}."]), $"Redo of {command} asked [{string.Join(" | ", asked)}]");
            CommandHistory.Command again = window.EditorArea.Commands.ToUndo(null) ?? throw new Xunit.Sdk.XunitException($"Redo of {command} left nothing to undo");
            Assert.True(again.Deleted.All(d => d.Went is { } there && Trash.Holds(there)), $"Redo of {command} left the Trash without each of {string.Join(", ", names)}");
        }

        // Undo or Redo from the Explorer, the project's row chosen in it.
        void Step(string action)
        {
            Ui.ClickRow(window, Row(window, "Shop.csproj"));
            Ui.Run(window, action);
        }

        // A file's text, or a folder's files and their texts, as one string to compare.
        static string Contents(string path) => File.Exists(path) ? File.ReadAllText(path)
            : string.Join("|", Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
                .Select(file => $"{Path.GetRelativePath(path, file)}={File.ReadAllText(file)}"));
    }

    /// <summary>A folder of many files on a drive whose own Trash another user holds goes to the home Trash by a carry off
    /// the window's thread: the status bar says so and a key typed meanwhile lands at once; Stop leaves the folder whole
    /// where it was, with nothing for Undo and nothing in the Trash; let go, it goes, and Undo and Redo carry it back and
    /// there again the same way (#3125).</summary>
    private void A_folder_carried_to_the_home_Trash_goes_off_the_windows_thread_Stop_leaving_it_whole_and_Undo_and_Redo_carry_it_the_same_way()
    {
        Trash.Folder = null;
        if (OperatingSystem.IsLinux())
        {
            FreedesktopTrash.Home = trash;
        }
        Directory.CreateDirectory(OtherDrive.Trash);
        using IDisposable another = FoldersUp.HeldByAnother(OtherDrive.Trash);
        string models = PathNames.Canonical(Path.Combine(folder, "Models"));
        for (int i = 0; i < 2000; i++)
        {
            File.WriteAllText(Path.Combine(models, $"Part{i}.txt"), $"{i}\n");
        }
        string held = Contents(models);
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "notes\n");
        MainWindow window = Open();
        Questions(window);
        window.OpenFile(Path.Combine(folder, "Notes.txt"));
        Ui.Settle();
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            // Stopped partway, the folder stays whole where it was and nothing is kept to undo.
            Task holding = MadeFolders.HoldNextCarry(release.Task);
            Ui.ClickRow(window, Row(window, "Models"));
            Ui.Press(window, "DELETE", settle: false);
            Carried(holding, "the delete", "Moving Models to the Trash: copying it to another disk…", "a");
            Assert.True(window.Perform(AppActions.StopWork), $"Stop Background Work did not run: {window.Status}");
            release.SetResult();
            Ui.WaitFor(() => window.Status == "Stopped moving Models to the Trash: it stays where it was", () => $"Stop of the delete's carry; the status says '{window.Status}'");
            Assert.True(Contents(models) == held, "Stop of the delete's carry left the folder otherwise than it was");
            Assert.True(window.EditorArea.Commands.ToUndo(null) is null, $"A delete stopped left '{window.EditorArea.Commands.ToUndo(null)?.Name.English}' to undo");
            Assert.True(!Directory.Exists(Path.Combine(trash, "info")) || !Directory.EnumerateFileSystemEntries(Path.Combine(trash, "info")).Any(),
                "A delete stopped left its record in the home Trash");

            // Let go, it goes; Undo carries it back and Redo there again, each the window's work as it goes.
            Ui.ClickRow(window, Row(window, "Models"));
            Ui.Press(window, "DELETE");
            Ui.WaitFor(() => !Directory.Exists(models) || window.Status?.Contains("could not", StringComparison.Ordinal) == true, "Models to go to the home Trash");
            CommandHistory.Command done = window.EditorArea.Commands.ToUndo(null) ?? throw new Xunit.Sdk.XunitException($"The delete left nothing to undo: {window.Status}");
            Assert.True(done.Deleted is [{ Went: { } went }] && PathNames.IsUnder(went.At, trash), $"Models went to {done.Deleted.FirstOrDefault()?.Went?.At}, not the home Trash");
            foreach ((string action, string stage, string key) in new[] { (EditorActions.Undo, "Putting Models back from the Trash: copying it from another disk…", "b"), (EditorActions.Redo, "Moving Models to the Trash: copying it to another disk…", "c") })
            {
                release = new(TaskCreationOptions.RunContinuationsAsynchronously);
                holding = MadeFolders.HoldNextCarry(release.Task);
                Ui.ClickRow(window, Row(window, "Shop.csproj"));
                Ui.Run(window, action, settle: false);
                Carried(holding, action, stage, key);
                release.SetResult();
                bool back = action == EditorActions.Undo;
                string said = back ? "Undone: Delete Models" : "Redone: Delete Models";
                Ui.WaitFor(() => window.Status == said || window.Status?.StartsWith("Cannot", StringComparison.Ordinal) == true,
                    () => $"{action} of the delete to carry Models {(back ? "back" : "to the Trash")}; the status says '{window.Status}'");
                Assert.True(window.Status == said && Directory.Exists(models) == back, $"{action} of the delete left Models {(Directory.Exists(models) ? "there" : "gone")}: '{window.Status}'");
                Assert.True(!back || Contents(models) == held, "Undo of the delete carried the folder back otherwise than it was");
            }
        }
        finally
        {
            release.TrySetResult();
            window.Close();
        }

        // A carry held on its way: the window says its stage and takes a key typed meanwhile at once.
        void Carried(Task holding, string what, string stage, string key)
        {
            Ui.PumpUntil(() => holding.IsCompleted || window.Status?.Contains("could not", StringComparison.Ordinal) == true
                || window.Status?.StartsWith("Cannot", StringComparison.Ordinal) == true, $"{what}'s carry of Models to be held");
            Assert.True(holding.IsCompleted, $"{what} carried nothing: {window.Status}");
            Assert.Equal(stage, window.Status);
            CodeEditor editor = window.EditorArea.CodeEditor;
            string before = editor.Document.Snapshot.ToString();
            editor.Focus();
            editor.Selections = SelectionSet.Single(0);
            window.KeyTextInput(key);
            Assert.True(editor.Document.Snapshot.ToString() == key + before,
                $"A key typed while {what} carried the folder did not reach the editor, so the window was not answering: '{editor.Document.Snapshot}'");
        }

        // A folder's files and their texts, as one string to compare.
        static string Contents(string path) => string.Join("|", Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(file => $"{Path.GetRelativePath(path, file)}={File.ReadAllText(file)}"));
    }

    /// <summary>A folder chosen with a file inside it goes to the Trash once, the file with it: the question is of the
    /// folder alone, and nothing is said to have failed for the file gone before its turn.</summary>
    private void Delete_on_a_folder_chosen_with_a_file_inside_it_moves_the_folder_once_with_the_file(ref MainWindow? shared)
    {
        string order = Path.Combine(folder, "Models", "Order.cs");
        File.WriteAllText(order, "class Order { }\n");
        MainWindow window = OpenOrSwitch(ref shared);
        List<string> asked = Questions(window);
        ExplorerNode file = Row(window, Path.Combine("Models", "Order.cs"));

        Ui.ClickRow(window, Row(window, "Models"));
        AlsoChoose(window, file);
        Ui.Press(window, "DELETE");
        Ui.WaitFor(() => Finished(window, "Moved"), "the folder chosen to go to the Trash");
        Assert.True(window.Status == "Moved Models to the Trash", $"Delete on a folder and a file in it said '{window.Status}', where the folder went once with the file");
        Assert.True(asked.SequenceEqual(["Move the folder Models and everything in it to the Trash?"]),
            $"Delete on a folder and a file in it asked [{string.Join(" | ", asked)}], where one question of the folder was due");
        Assert.False(Directory.Exists(Path.Combine(folder, "Models")), "The folder chosen stayed");
        Assert.True(File.Exists(Path.Combine(trash, "Models", "Order.cs")), "The file chosen inside the folder is not in the Trash with it, so it cannot be put back");
        Assert.True(Directory.EnumerateFileSystemEntries(trash).Select(Path.GetFileName).SequenceEqual(["Models"]),
            $"The Trash holds [{string.Join(", ", Directory.EnumerateFileSystemEntries(trash).Select(Path.GetFileName))}], so the file went apart from its folder");
    }

    /// <summary>Delete on rows chosen together greys while one of them would only leave the solution (a project), which
    /// Remove takes chosen alone with its own questions: the row's menu and the keys say which row and why, and nothing is
    /// asked or deleted.</summary>
    private void Delete_greys_on_a_project_chosen_with_a_file_saying_the_project_is_removed_chosen_alone(ref MainWindow? shared)
    {
        File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution>\n  <Project Path=\"Shop.csproj\" />\n</Solution>\n");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "groceries\n");
        MainWindow window = OpenOrSwitch(ref shared);
        List<string> asked = Questions(window);
        ExplorerNode project = Assert.Single(window.ExplorerView.Tree.Rows, r => r.Kind == NodeKind.Project);
        ExplorerNode notes = Row(window, "Notes.txt");

        Ui.ClickRow(window, project);
        AlsoChoose(window, notes);
        string why = Refusals.RemovedAlone("Shop", "the solution").Shown;
        Ui.RightClick(Ui.Row(window.ExplorerView, notes));
        Assert.True(window.ExplorerView.SelectedNodes.Count == 2, "A right-click on a row chosen with another chose it alone, so its menu is not of both");
        ContextMenu menu = window.ExplorerView.OpenMenu ?? throw new Xunit.Sdk.XunitException("A right-click on Notes.txt opened no menu");
        MenuItem delete = menu.Items.OfType<MenuItem>().Single(i => (string?)i.Header is "Delete…" or "Remove…");
        menu.Close();
        Ui.Settle();
        Assert.True(!delete.IsEnabled && (string?)delete.Header == "Delete…" && Equals(ToolTip.GetTip(delete), why),
            $"The menu's {delete.Header} of a project and a file chosen is {(delete.IsEnabled ? "enabled" : "greyed")}, saying '{ToolTip.GetTip(delete)}', so the person is not told why it takes neither");
        Ui.Press(window, "DELETE");
        Assert.Equal(why, window.Status);
        Assert.True(asked.Count == 0 && File.Exists(Path.Combine(folder, "Notes.txt")) && File.ReadAllText(Path.Combine(folder, "Shop.slnx")).Contains("Shop.csproj", StringComparison.Ordinal),
            "Delete on a project and a file chosen asked or deleted something");
    }

    /// <summary>Delete on a file a project links from outside its folder is that row's Remove: asked of the link by its path
    /// from the project, it takes the link out of the project file and leaves the file on disk, out of the Trash, for any
    /// other project linking it, one command Undo puts back.</summary>
    private void Delete_on_a_file_a_project_links_from_elsewhere_removes_only_the_link_one_command_of_Undo_and_leaves_the_file(ref MainWindow? shared)
    {
        File.Delete(Path.Combine(folder, "Shop.csproj"));
        string util = PathNames.Canonical(TestFolders.Write(folder, "Shared/Util.cs", "class Util { }\n"));
        string lib = TestFolders.Write(folder, "Lib/Lib.csproj", TestProjects.Library());
        string linking = TestProjects.Library().With("  <ItemGroup>\n    <Compile Include=\"../Shared/Util.cs\" Link=\"Shared/Util.cs\" />\n  </ItemGroup>\n");
        File.WriteAllText(lib, linking);
        File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution>\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
        MainWindow window = OpenOrSwitch(ref shared);
        List<string> asked = Questions(window);
        Ui.WaitFor(() => Links(window), "MSBuild to evaluate Lib with its link to Util.cs");
        ExplorerNode linked = Row(window, Path.Combine("Shared", "Util.cs"));
        Assert.True(linked.LinkedBy is not null, "Util.cs's row under Lib is no link of Lib's, so Delete would move the file itself to the Trash");

        Ui.ClickRow(window, linked);
        Ui.RightClick(Ui.Row(window.ExplorerView, linked));
        ContextMenu menu = window.ExplorerView.OpenMenu ?? throw new Xunit.Sdk.XunitException("A right-click on the linked Util.cs opened no menu");
        string[] headers = [.. menu.Items.OfType<MenuItem>().Select(i => i.Header as string).OfType<string>()];
        menu.Close();
        Ui.Settle();
        Assert.True(headers.Contains("Remove…") && !headers.Contains("Delete…"), $"The linked Util.cs's menu offers [{string.Join(", ", headers)}], not Remove for a link whose file stays");
        Ui.Press(window, "DELETE");
        Ui.WaitFor(() => !Links(window) || window.Status?.Contains("could not", StringComparison.Ordinal) == true, () => $"the link to Util.cs to go: {window.Status}");
        Assert.True(asked.SequenceEqual(["Remove the link to ../Shared/Util.cs from Lib? The file stays where it is."]),
            $"Delete on the linked Util.cs asked [{string.Join(" | ", asked)}], not of its link with the file staying");
        Assert.True(File.Exists(util) && !Directory.EnumerateFileSystemEntries(trash).Any(), "Delete on a link moved the file itself to the Trash, out from under every other project linking it");
        Assert.True(File.ReadAllText(lib) == TestProjects.Library(), $"Removing the link left Lib.csproj as\n{File.ReadAllText(lib)}");
        Assert.Equal("Removed the link to ../Shared/Util.cs from Lib", window.Status);
        CommandHistory.Command done = window.EditorArea.Commands.ToUndo(null) ?? throw new Xunit.Sdk.XunitException("Removing the link left nothing for Undo");
        Assert.Equal("Remove the Link to ../Shared/Util.cs from Lib", done.Name.English);

        Ui.ClickRow(window, Row(window, Path.Combine("Lib", "Lib.csproj")));
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => Links(window), () => $"Undo to put the link back: {window.Status}, Lib.csproj\n{File.ReadAllText(lib)}");
        Assert.Equal(linking, File.ReadAllText(lib));

        // Whether Lib's evaluation holds Util.cs.
        bool Links(MainWindow window) => window.Projects.Any(p => p.Evaluated?.Items.Any(i => PathNames.Same(i.Path, util)) == true);
    }

    /// <summary>The Explorer's menu and keys are the window's actions: a row's Rename and Delete run from its menu and
    /// from the keys of the keymap chosen, Visual Studio's Ctrl+R, R (⌘R, R on macOS) and Delete, VS Code's F2 and
    /// Delete, as Rider's RenameElement and $Delete are bound in each; F2 renames nothing in Visual Studio's, where
    /// Rider gives it none. Open In's file manager shows the row's file there (headless, it opens nothing).</summary>
    private void The_explorers_rename_delete_and_reveal_run_from_its_menu_and_from_each_keymaps_keys(ref MainWindow? shared)
    {
        foreach (string name in (string[])["One.txt", "Two.txt", "Three.txt", "Four.txt"])
        {
            File.WriteAllText(Path.Combine(folder, name), name);
        }
        MainWindow window = OpenOrSwitch(ref shared);
        List<string> asked = Answer(window);
        try
        {
            Ui.ChooseFromRowMenu(window, Row(window, "One.txt"), "Rename…");
            Renamed(window, "Uno.txt");
            Ui.ChooseFromRowMenu(window, Row(window, "Uno.txt"), "Delete…");
            Gone(window, "Uno.txt", "the delete from the row's menu");
            Ui.ChooseFromRowMenu(window, Row(window, "Four.txt"), "Open In", FileManager.Name.English);
            Assert.Equal([Row(window, "Four.txt").Path!], window.ShownInFileManager);

            Pick(window, Row(window, "Two.txt"));
            Ui.Press(window, "F2");
            Assert.False(window.Popup is NamePopup, "F2 renamed a row in Visual Studio's keymap, which gives Rename Ctrl+R, R");
            Ui.Press(window, OperatingSystem.IsMacOS() ? "meta R , R" : "control R , R");
            Renamed(window, "Dos.txt");
            Pick(window, Row(window, "Dos.txt"));
            Ui.Press(window, "DELETE");
            Gone(window, "Dos.txt", "Delete in Visual Studio's keymap");

            window.ApplySettings(window.Settings with { Keymap = KeymapPreset.VSCode });
            Ui.Settle();
            Pick(window, Row(window, "Three.txt"));
            Ui.Press(window, "F2");
            Renamed(window, "Tres.txt");
            Pick(window, Row(window, "Tres.txt"));
            Ui.Press(window, "DELETE");
            Gone(window, "Tres.txt", "Delete in VS Code's keymap");
        }
        finally
        {
            window.ApplySettings(window.Settings with { Keymap = KeymapPreset.VisualStudio });
        }

        void Renamed(MainWindow window, string name)
        {
            NamePopup popup = window.Popup as NamePopup ?? throw new Xunit.Sdk.XunitException($"No rename was asked for, to {name}: the status bar says '{window.Status}'");
            popup.Text = string.Empty;
            window.KeyTextInput(name);
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => !window.IsPopupOpen, $"the rename to {name} to finish: {popup.Problem}");
            Assert.True(File.Exists(Path.Combine(folder, name)), $"Nothing was renamed {name}: {window.Status}");
        }

        void Gone(MainWindow window, string name, string what)
        {
            // The delete asks first, which Answer agrees to: nothing asked means the keys deleted nothing.
            Ui.Settle();
            Assert.True(window.Status?.StartsWith("Moved", StringComparison.Ordinal) == true || asked.Count > 0 && asked[^1] == "Delete",
                $"{what} did not delete {name}: the status bar says '{window.Status}'");
            asked.Clear();
            Ui.WaitFor(() => Finished(window, "Moved"), $"{what} to move {name} to the Trash");
            Assert.True(!File.Exists(Path.Combine(folder, name)) && File.Exists(Path.Combine(trash, name)), $"{what} left {name} out of the Trash: '{window.Status}'");
        }
    }

    private void The_explorers_keys_open_and_close_a_folder_go_up_from_its_file_and_open_a_file_on_enter(ref MainWindow? shared)
    {
        File.WriteAllText(Path.Combine(folder, "Models", "Order.cs"), "class Order { }\n");
        MainWindow window = OpenOrSwitch(ref shared);
        ExplorerNode order = Row(window, Path.Combine("Models", "Order.cs"));
        ExplorerNode models = window.ExplorerView.Tree.Rows.Holder(order)!;
        TreeKeysCheck.Press(window, window.ExplorerView.Tree.Rows, models, "the Explorer");
        Ui.Press(window, "Down");
        Ui.Press(window, "Enter");
        Assert.True(window.EditorArea.Active?.Path == order.Path, $"Enter on a file in the Explorer did not open it: the status bar says '{window.Status}'");
    }

    /// <summary>A folder with nothing in it shows no chevron in the Explorer, in a project's folder and outside any, gets one
    /// as a file comes into it and loses it as the file goes, where every folder showed one that opened to nothing; a folder
    /// holding a file shows one from the first (#2294).</summary>
    private void A_folder_with_nothing_in_it_shows_no_chevron_and_gets_one_as_a_file_comes_and_loses_it_as_the_file_goes(ref MainWindow? shared)
    {
        TestFolders.Write(folder, "Views/Main.cs", "class Main { }\n");
        string plain = TestFolders.Create("files-plain-");
        Directory.CreateDirectory(Path.Combine(plain, "Models"));
        TestFolders.Write(plain, "Views/Main.cs", "class Main { }\n");
        // In the project's folder, as its evaluation holds it; then in a folder of no project's, as the disk holds it.
        foreach (string target in (string[])[folder, plain])
        {
            MainWindow window = OpenOrSwitch(ref shared, target);
            Ui.WaitFor(() => !RowIn(window, target, "Models").HasChildren && !Chevron(window, RowIn(window, target, "Models")), "the empty Models folder's chevron to go");
            Assert.True(RowIn(window, target, "Views").HasChildren && Chevron(window, RowIn(window, target, "Views")), "Views, holding a file, shows no chevron");
            string order = Path.Combine(target, "Models", "Order.cs");
            File.WriteAllText(order, "class Order { }\n");
            Ui.WaitFor(() => RowIn(window, target, "Models").HasChildren && Chevron(window, RowIn(window, target, "Models")), "Models' chevron to come once Order.cs came into it");
            File.Delete(order);
            Ui.WaitFor(() => !RowIn(window, target, "Models").HasChildren && !Chevron(window, RowIn(window, target, "Models")), "Models' chevron to go once Order.cs went");
        }
    }

    private static ExplorerNode RowIn(MainWindow window, string root, string name)
    {
        string path = PathNames.Canonical(Path.Combine(root, name));
        window.ExplorerView.Reveal(path);
        Ui.Settle();
        return window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Path == path) ?? throw new InvalidOperationException($"The Explorer shows no row for {name}");
    }

    /// <summary>Whether a row of the Explorer draws its chevron.</summary>
    private static bool Chevron(MainWindow window, ExplorerNode row) =>
        window.ExplorerView.GetVisualDescendants().OfType<ListBoxItem>().FirstOrDefault(i => i.DataContext == row)?.GetVisualDescendants().OfType<RowGlyphs>().FirstOrDefault()?.HasChevron == true;

    /// <summary>Chooses a row with the keys in the Explorer, as Focus Explorer and the arrows would: a click there, on the
    /// place another row was just clicked at, would be a double click, which opens the file.</summary>
    private static void Pick(MainWindow window, ExplorerNode row)
    {
        window.ExplorerView.Choose(row);
        window.ExplorerView.FocusRows();
        Ui.Settle();
        Assert.True(window.Actions.Context().ToolWindow?.Id == ToolWindowIds.Explorer, $"The Explorer did not take the keys on {row.Name}");
    }
}
