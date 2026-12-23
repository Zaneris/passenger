using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.State;
using Passenger.App.Vcs;
using Passenger.App.Welcome;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>The folder a window shows gone from disk by another program's doing (#3480): the window says which went on the
/// Welcome screen, a worktree's offering its repository's others there, each opening what the window had open; nothing
/// typed is lost by it, and a folder gone for a moment is no folder gone.</summary>
[AboutMacOS("the word of FSEvents that a watched folder itself went, and its watch once the folder is back")]
public sealed class FolderGoneTests : IDisposable
{
    private static readonly string Below = Path.Combine("src", "App.slnx");

    private readonly string root = PathNames.Canonical(TestFolders.Create("folder-gone-"));

    /// <summary>The repository's main worktree, and two linked to it, each holding the solution below its top.</summary>
    private string Main => Path.Combine(root, "shop");

    private string Gone => Path.Combine(root, "shop-orders");

    private string Other => Path.Combine(root, "shop-prices");

    public void Dispose() => TestFolders.Delete(root);

    [AvaloniaFact]
    public void A_window_whose_folder_is_gone_says_so_and_offers_what_to_go_on_with_losing_nothing_typed()
    {
        Flow.StepApart<FolderGoneTests>("a removed worktrees window names it on the Welcome screen and opens its solution in the worktree chosen there",
            t => t.A_removed_worktrees_window_names_it_on_the_Welcome_screen_and_opens_its_solution_in_the_worktree_chosen_there());
        Flow.StepApart<FolderGoneTests>("Open Worktree lists the worktrees left with the main one first once the windows own is gone",
            t => t.Open_Worktree_lists_the_worktrees_left_with_the_main_one_first_once_the_windows_own_is_gone());
        Flow.StepApart<FolderGoneTests>("a file with changes stays open once its folder is gone until it is saved elsewhere or closed without saving",
            t => t.A_file_with_changes_stays_open_once_its_folder_is_gone_until_it_is_saved_elsewhere_or_closed_without_saving());
        Flow.StepApart<FolderGoneTests>("text saved into a worktree as git removes it stays open whether the save was left behind or went",
            t => t.Text_saved_into_a_worktree_as_git_removes_it_stays_open_whether_the_save_was_left_behind_or_went());
        Flow.StepApart<FolderGoneTests>("the files of one worktree gone hold nothing back in the next and stay with those of it once it goes too",
            t => t.The_files_of_one_worktree_gone_hold_nothing_back_in_the_next_and_stay_with_those_of_it_once_it_goes_too());
        Flow.StepApart<FolderGoneTests>("a folder gone for a moment keeps its window and is followed again",
            t => t.A_folder_gone_for_a_moment_keeps_its_window_and_is_followed_again());
        Flow.StepApart<FolderGoneTests>("a worktree git let go of with something of it left behind is gone too",
            t => t.A_worktree_git_let_go_of_with_something_of_it_left_behind_is_gone_too());
        Flow.StepApart<FolderGoneTests>("a folder in no repository gone is named on the Welcome screen with nothing offered",
            t => t.A_folder_in_no_repository_gone_is_named_on_the_Welcome_screen_with_nothing_offered());
        Flow.StepApart<FolderGoneTests>("a persons worktree removed is not made again to keep what the window had open there nor added to where something of it is left",
            t => t.A_persons_worktree_removed_is_not_made_again_to_keep_what_the_window_had_open_there_nor_added_to_where_something_of_it_is_left());
    }

    internal void A_removed_worktrees_window_names_it_on_the_Welcome_screen_and_opens_its_solution_in_the_worktree_chosen_there()
    {
        MainWindow window = OnWorktree();
        window.OpenFile(Path.Combine(Gone, "src", "Order.cs"));
        Remove(Gone);
        Left(window, WindowWords.WorktreeGone(Path.GetFileName(Gone), RecentRow.Home(Gone)));
        Assert.Empty(window.EditorArea.Documents);
        Assert.Null(window.KeptUnsavedSaid);
        Offers(window, Main, Other);

        // The first is the main worktree, chosen and holding the keys the empty search had.
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.WorkspaceModel?.OpenedAs is { } opened && PathNames.Same(opened, Path.Combine(Main, Below)),
            () => $"the solution the window had, in the main worktree: it has {window.WorkspaceModel?.OpenedAs ?? "nothing"} open");
        Assert.Empty(window.Welcome.Offered);
        Assert.Null(window.Welcome.Left);
    }

    internal void Open_Worktree_lists_the_worktrees_left_with_the_main_one_first_once_the_windows_own_is_gone()
    {
        MainWindow window = OnWorktree();
        Remove(Gone);
        Left(window, WindowWords.WorktreeGone(Path.GetFileName(Gone), RecentRow.Home(Gone)));
        Assert.Null(window.Actions.WhyNot(AppActions.Worktrees, window.Actions.Context())?.Shown);
        Assert.True(window.Perform(AppActions.Worktrees), window.Status);
        Ui.WaitFor(() => window.Popup is WorktreesPopup, () => $"Open Worktree's list: the status bar says \"{window.Status}\"");
        WorktreesPopup popup = (WorktreesPopup)window.Popup!;
        Assert.Equal([Main, Other], popup.Rows.Select(row => PathNames.Canonical(row.Worktree.Folder)), PathNames.Comparer);
        Ui.Press(window, "DOWN");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.WorkspaceModel?.OpenedAs is { } opened && PathNames.Same(opened, Path.Combine(Other, Below)),
            () => $"the solution the window had, in the worktree chosen: it has {window.WorkspaceModel?.OpenedAs ?? "nothing"} open");
    }

    internal void A_file_with_changes_stays_open_once_its_folder_is_gone_until_it_is_saved_elsewhere_or_closed_without_saving()
    {
        MainWindow window = OnWorktree();
        window.OpenFile(Path.Combine(Gone, "src", "Notes.txt"));
        Changed(window, "a note ");
        window.OpenFile(Path.Combine(Gone, "src", "Order.cs"));
        string typed = Changed(window, "// Typed. ");
        // Asked for no save meanwhile: what is typed is in the window alone as the folder goes.
        Remove(Gone, "--force");
        Ui.WaitFor(() => window.Folder is null, () => $"the window to leave the folder gone: the status bar says \"{window.Status}\"");
        Assert.True(window.EditorArea.Documents.Count == 2 && window.EditorArea.Documents.All(d => d.IsModified),
            $"The files typed in were not kept with their changes: {string.Join(", ", window.EditorArea.Documents.Select(d => $"{d.Name} {(d.IsModified ? "changed" : "unchanged")}"))} are open");
        Assert.NotNull(window.KeptUnsavedSaid);

        string elsewhere = Path.Combine(Main, "src", "Order.cs");
        window.PickSaveElsewhere = document => Task.FromResult<string?>(Path.Combine(Main, "src", document.Name));
        Ui.ClickButton(window, WindowWords.SaveElsewhere.Shown);
        Ui.WaitFor(() => window.EditorArea.ActiveFile is { IsModified: false } saved && PathNames.Same(saved.Path, elsewhere),
            () => $"the file written elsewhere open there in place of the one kept: {window.EditorArea.ActiveFile?.Path ?? "nothing"} is in front, and the status bar says \"{window.Status}\"");
        Assert.Equal(typed, File.ReadAllText(elsewhere));
        Assert.False(File.Exists(Path.Combine(Gone, "src", "Order.cs")), "Saving elsewhere wrote into the folder gone too");
        OpenDocument last = Assert.Single(window.EditorArea.Documents, d => d.IsModified);
        Assert.NotNull(window.KeptUnsavedSaid);

        window.Confirm = (_, _, _) => Task.FromResult(true);
        Ui.ClickButton(window, WindowWords.CloseWithoutSaving.Shown);
        Ui.WaitFor(() => !window.EditorArea.Documents.Contains(last), "the file closed without saving, as the person agreed");
        Assert.Null(window.KeptUnsavedSaid);
    }

    internal void Text_saved_into_a_worktree_as_git_removes_it_stays_open_whether_the_save_was_left_behind_or_went()
    {
        MainWindow window = OnWorktree();
        string part = Path.Combine(Gone, "src", "Parts", "Part.cs");
        string notes = Path.Combine(Gone, "src", "Notes.txt");
        // Git deletes a worktree's .git among the first; what is typed then is saved by the clock or by leaving the window.
        window.OpenFile(part);
        window.OpenFile(notes);
        File.Delete(Path.Combine(Gone, ".git"));
        string noted = Changed(window, "a note ");
        window.OpenFile(part);
        string typed = Changed(window, "// Typed. ");
        // Held by another program on Windows, that file's save is still on its way as the rest goes.
        using (FileStream? held = OperatingSystem.IsWindows() ? new(part, FileMode.Open, FileAccess.Read, FileShare.Read) : null)
        {
            Assert.True(window.EditorArea.SaveAll() && window.EditorArea.Documents.All(d => !d.IsModified), "The files typed in were to be saved as an autosave saves them");
            Directory.Delete(Path.Combine(Main, ".git", "worktrees", Path.GetFileName(Gone)), recursive: true);
            foreach (string file in Directory.GetFiles(Path.Combine(Gone, "src")))
            {
                File.Delete(file);
            }
            Ui.WaitFor(() => window.Folder is null, () => $"the window to leave the worktree gone: it shows {window.Folder}, and the status bar says \"{window.Status}\"");
        }
        Assert.True(File.Exists(part) && !File.Exists(notes), "One save was to be left behind and the other to go");
        Assert.Equal([(notes, noted), (part, typed)], window.EditorArea.Documents.Where(d => d.IsModified).OrderBy(d => d.Path, StringComparer.Ordinal).Select(d => (d.Path, d.Text.Snapshot.ToString())));
        Assert.Equal(WindowWords.KeptUnsaved(path: RecentRow.Home(Gone), count: 2).Shown, window.KeptUnsavedSaid);
    }

    internal void The_files_of_one_worktree_gone_hold_nothing_back_in_the_next_and_stay_with_those_of_it_once_it_goes_too()
    {
        MainWindow window = OnWorktree();
        string order = Path.Combine(Gone, "src", "Order.cs");
        window.OpenFile(order);
        string first = Changed(window, "// Typed. ");
        Remove(Gone, "--force");
        Ui.WaitFor(() => window.Folder is null, () => $"the window to leave the first worktree: the status bar says \"{window.Status}\"");
        Assert.True(window.Perform(AppActions.Worktrees), window.Status);
        Ui.WaitFor(() => window.Popup is WorktreesPopup, () => $"Open Worktree's list: the status bar says \"{window.Status}\"");
        Ui.Press(window, "DOWN");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.Folder is { } shown && PathNames.IsUnder(shown, Other) && window.Vcs.Branch == "prices", () => $"the next worktree open: the window shows {window.Folder ?? "nothing"}");
        OpenDocument kept = window.EditorArea.Documents.Single(d => PathNames.Same(d.Path, order));
        Assert.Equal(WindowWords.KeptUnsaved(path: RecentRow.Home(Gone), count: 1).Shown, window.KeptUnsavedSaid);
        Assert.Null(Ui.Await(window.EditorArea.SaveAllLandedAsync(null, CancellationToken.None), "what a build or a commit saves first")?.Shown);
        Assert.True(window.Perform(AppActions.SaveAll), window.Status);
        Ui.Settle();
        Assert.True(kept.IsModified && !File.Exists(order), "Save All brought back the worktree gone, to write into it what was typed");

        // A worktree made again there is another: a file opened of it is saved as any other is.
        TestFolders.Delete(Gone);
        TestGit.Run(Main, "worktree", "add", "-q", Gone, "orders");
        string again = Path.Combine(Gone, "src", "Notes.txt");
        window.OpenFile(again);
        string noted = Changed(window, "a note ");
        window.EditorArea.SaveAll();
        Assert.Equal(noted, File.ReadAllText(again));
        Assert.True(kept.IsModified && !File.ReadAllText(order).Contains("Typed", StringComparison.Ordinal), "What was typed in the worktree gone went into the one made in its place unasked");

        // The next one goes too: each folder's files are kept, the banner naming the one of the file in front.
        string part = Path.Combine(Other, "src", "Parts", "Part.cs");
        window.OpenFile(part);
        string second = Changed(window, "// Typed too. ");
        Remove(Other, "--force");
        Ui.WaitFor(() => window.Folder is null, () => $"the window to leave the next worktree: the status bar says \"{window.Status}\"");
        Assert.Equal([(order, first), (part, second)], window.EditorArea.Documents.Where(d => d.IsModified).OrderBy(d => d.Path, StringComparer.Ordinal).Select(d => (d.Path, d.Text.Snapshot.ToString())));
        Assert.Equal(WindowWords.KeptUnsaved(path: RecentRow.Home(Other), count: 1).Shown, window.KeptUnsavedSaid);
        window.OpenFile(order);
        Assert.Equal(WindowWords.KeptUnsaved(path: RecentRow.Home(Gone), count: 1).Shown, window.KeptUnsavedSaid);

        // The window's close asks of them, and given up leaves both as they were.
        window.Close();
        Ui.WaitFor(() => window.OwnedWindows.OfType<ChoiceDialog>().Any(), "the question of the changes no file took");
        Ui.Press(window.OwnedWindows.OfType<ChoiceDialog>().Single(), "ESCAPE");
        Assert.True(window.IsVisible && window.EditorArea.Documents.Count(d => d.IsModified) == 2, "The window closed, or a file kept did, with the question given up");
    }

    internal void A_folder_gone_for_a_moment_keeps_its_window_and_is_followed_again()
    {
        MainWindow window = OnWorktree();
        window.OpenFile(Path.Combine(Gone, "src", "Order.cs"));
        string away = Path.Combine(root, "away");
        Goes();
        Directory.Move(away, Gone);
        Ui.Settle();
        FolderBack();

        // Heard gone, and there again before the window looks a second time.
        Goes();
        window.FolderWatcher!.Fail(window.FolderWatcher.Top, new DirectoryNotFoundException("The folder was moved"));
        Ui.PumpUntil(() => window.AwaitsFolder, "the folder found gone");
        Assert.Single(window.EditorArea.Documents);
        // What changed in it while it was away is read as it is back.
        TestFolders.Write(away, "src/Order.cs", "class OrderAway;\n");
        TestFolders.Write(away, "src/Away.cs", "class Away;\n");
        Directory.Move(away, Gone);
        Ui.Settle();
        Assert.False(window.AwaitsFolder, "The folder there again is still looked for");
        Ui.WaitFor(() => window.FileIndex.Files.Contains("Away.cs") && window.EditorArea.Documents.Single().Text.Snapshot.ToString() == "class OrderAway;\n",
            "what changed in the folder while it was away read");
        FolderBack();

        void Goes()
        {
            // Git still reading the worktree would keep Windows from deleting it.
            Ui.Settle();
            if (!OperatingSystem.IsWindows())
            {
                Directory.Move(Gone, away);
                return;
            }
            // Windows moves no folder with one watched inside it, so there it is deleted and made again.
            foreach (string file in Directory.GetFiles(Gone, "*", SearchOption.AllDirectories))
            {
                TestFolders.Write(away, PathNames.Relative(file, Gone)!, File.ReadAllText(file));
            }
            Directory.Delete(Gone, recursive: true);
        }

        void FolderBack()
        {
            Assert.Equal(Path.Combine(Gone, "src"), window.Folder);
            Assert.True(window.WorkspaceModel?.OpenedAs is { } opened && PathNames.Same(opened, Path.Combine(Gone, Below)), $"The window lost its solution: it has {window.WorkspaceModel?.OpenedAs ?? "nothing"} open");
            Assert.Single(window.EditorArea.Documents);
            string made = $"Made{window.FileIndex.Files.Count}.cs";
            TestFolders.Write(Gone, $"src/{made}", "class Made;\n");
            Ui.WaitFor(() => window.FileIndex.Files.Contains(made), "a file made in the folder, there again, heard of");
        }
    }

    internal void A_worktree_git_let_go_of_with_something_of_it_left_behind_is_gone_too()
    {
        MainWindow window = OnWorktree();
        string part = Path.Combine(Gone, "src", "Parts", "Part.cs");
        window.OpenFile(part);
        string typed = Changed(window, "// Typed. ");
        // What git leaves on Windows of a worktree it removes while a program holds a file in it: that, and folders.
        TestFolders.Write(Gone, "src/bin/held.dll", "held");
        Directory.Delete(Path.Combine(Main, ".git", "worktrees", Path.GetFileName(Gone)), recursive: true);
        foreach (string file in Directory.GetFiles(Path.Combine(Gone, "src")).Append(part).Append(Path.Combine(Gone, ".git")))
        {
            File.Delete(file);
        }
        Ui.WaitFor(() => window.Folder is null, () => $"the window to leave the worktree gone: it shows {window.Folder}, and the status bar says \"{window.Status}\"");
        Assert.Equal(WindowWords.WorktreeGone(Path.GetFileName(Gone), RecentRow.Home(Gone)).Shown, window.Status);
        Offers(window, Main, Other);

        // Its folder stands, yet what was typed is not written into what is left, now or by a save nobody asked for.
        Assert.True(Directory.Exists(Path.GetDirectoryName(part)), "The folder of the file typed in was to be left standing");
        OpenDocument kept = Assert.Single(window.EditorArea.Documents);
        Assert.False(window.EditorArea.SaveAll(), "A save nobody asked for took the file into what is left of the worktree");
        Assert.True(kept.IsModified && kept.Text.Snapshot.ToString() == typed && !File.Exists(part), "What was typed went into what is left of the worktree, its tab closed or saying it is saved");
        Assert.NotNull(window.KeptUnsavedSaid);
    }

    internal void A_folder_in_no_repository_gone_is_named_on_the_Welcome_screen_with_nothing_offered()
    {
        string plain = Path.GetDirectoryName(TestFolders.Write(root, "plain/Notes.txt", "a note\n"))!;
        MainWindow window = Ui.OpenFolder(plain, languageServer: false);
        Directory.Delete(plain, recursive: true);
        Left(window, WindowWords.RecentGone(RecentRow.Home(plain)));
        Assert.Empty(window.Welcome.Offered);
        Assert.Equal(Refusals.NoFolder.Shown, window.Actions.WhyNot(AppActions.Worktrees, window.Actions.Context())?.Shown);
    }

    /// <summary>A window on the person's own state keeps the folder's documents in its .passenger, which goes with the
    /// worktree: none is written there as the window leaves, nor as it closes.</summary>
    internal void A_persons_worktree_removed_is_not_made_again_to_keep_what_the_window_had_open_there_nor_added_to_where_something_of_it_is_left()
    {
        string settings = TestFolders.Create("folder-gone-state-");
        using IDisposable persons = StateStore.TakeAsPersons(settings);
        try
        {
            MakeWorktrees();
            MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
            window.Show();
            window.KeepLayout();
            window.OpenFolder(Gone);
            Ui.WaitFor(() => window.Vcs.Branch == "orders", "the worktree's repository read");
            string kept = Path.Combine(Gone, PassengerFolder.Name);
            Ui.WaitFor(() => Directory.Exists(kept), "the worktree's .passenger made");
            window.OpenFile(Path.Combine(Gone, "src", "Order.cs"));
            Ui.Settle();
            StateStore.LandWaiting();
            Remove(Gone);
            Ui.WaitFor(() => window.Folder is null, () => $"the window to leave the worktree gone: the status bar says \"{window.Status}\"");
            StateStore.LandWaiting();
            Assert.False(Directory.Exists(kept), $"The worktree removed was made again to keep the window's state in it: {string.Join(", ", Left(Gone))}");
            TestFolders.Delete(Gone);
            TestGit.Run(Main, "worktree", "add", "-q", Gone, "orders");

            // Opened again, and removed with a file a program holds left behind.
            window.OpenFolder(Gone);
            Ui.WaitFor(() => window.Vcs.Branch == "orders" && Directory.Exists(kept), "the worktree made again open");
            window.OpenFile(Path.Combine(Gone, "src", "Order.cs"));
            Ui.Settle();
            StateStore.LandWaiting();
            TestFolders.Write(Gone, "bin/held.dll", "held");
            Directory.Delete(Path.Combine(Main, ".git", "worktrees", Path.GetFileName(Gone)), recursive: true);
            File.Delete(Path.Combine(Gone, ".git"));
            Directory.Delete(kept, recursive: true);
            Directory.Delete(Path.Combine(Gone, "src"), recursive: true);
            foreach (string file in Directory.GetFiles(Gone))
            {
                File.Delete(file);
            }
            Ui.WaitFor(() => window.Folder is null, () => $"the window to leave the worktree let go of: the status bar says \"{window.Status}\"");
            window.Close();
            StateStore.LandWaiting();
            Assert.False(Directory.Exists(kept), $"The window's state was written into what is left of the worktree: {string.Join(", ", Left(Gone))}");
        }
        finally
        {
            TestFolders.Delete(settings);
        }

        static string[] Left(string folder) => Directory.Exists(folder) ? Directory.GetFileSystemEntries(folder, "*", SearchOption.AllDirectories) : [];
    }

    /// <summary>A window on the solution of the worktree that is to go, its repository read.</summary>
    private MainWindow OnWorktree()
    {
        MakeWorktrees();
        MainWindow window = Ui.OpenFolder(Path.Combine(Gone, Below), languageServer: false);
        Ui.WaitFor(() => window.Vcs.Branch == "orders", "the worktree's repository read");
        return window;
    }

    /// <summary>The repository with its solution, and the two worktrees linked to it.</summary>
    private void MakeWorktrees()
    {
        TestFolders.Write(Main, Below, "<Solution />\n");
        TestFolders.Write(Main, "src/Order.cs", "class Order;\n");
        TestFolders.Write(Main, "src/Notes.txt", "notes\n");
        TestFolders.Write(Main, "src/Parts/Part.cs", "class Part;\n");
        TestFolders.Write(Main, ".gitignore", "bin/\n");
        TestGit.Init(Main);
        TestGit.Run(Main, "worktree", "add", "-q", "-b", "orders", Gone);
        TestGit.Run(Main, "worktree", "add", "-q", "-b", "prices", Other);
    }

    /// <summary>Git removes a worktree as a person's script has it do. Windows lets it delete no folder a program works in at
    /// that moment: it then says it failed, having let go of the worktree and deleted what it could.</summary>
    private void Remove(string worktree, params string[] how)
    {
        try
        {
            TestGit.Run(Main, ["worktree", "remove", .. how, worktree]);
        }
        catch (Xunit.Sdk.XunitException) when (OperatingSystem.IsWindows() && !Directory.Exists(Path.Combine(Main, ".git", "worktrees", Path.GetFileName(worktree))))
        {
            // Its folder stands, and the window is to leave it all the same.
        }
    }

    /// <summary>Types at the start of the file shown: its text then.</summary>
    private static string Changed(MainWindow window, string typed)
    {
        window.EditorArea.CodeEditor.Focus();
        window.KeyTextInput(typed);
        OpenDocument document = window.EditorArea.ActiveFile!;
        Assert.True(document.IsModified, "Nothing was typed in the file");
        return document.Text.Snapshot.ToString();
    }

    /// <summary>The window left its folder, saying so on the Welcome screen.</summary>
    private static void Left(MainWindow window, Words said)
    {
        Ui.WaitFor(() => window.Folder is null, () => $"the window to leave the folder gone: it shows {window.Folder}, and the status bar says \"{window.Status}\"");
        Assert.Equal(said.Shown, window.Welcome.Left);
        Assert.Equal(said.Shown, window.Status);
        Assert.True(window.Welcome.IsEffectivelyVisible, "The Welcome screen is not shown");
    }

    private static void Offers(MainWindow window, params string[] folders)
    {
        Ui.WaitFor(() => window.Welcome.Offered.Count > 0, "the repository's other worktrees offered on the Welcome screen");
        Assert.Equal(folders, window.Welcome.Offered.Select(row => PathNames.Canonical(row.Worktree.Folder)), PathNames.Comparer);
    }
}
