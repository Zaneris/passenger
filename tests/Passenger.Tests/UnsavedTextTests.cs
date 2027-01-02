using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.History;
using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Text no save could take as the system ended the session, over real files: the window closes asking nothing, the
/// file on disk as it was, and the next one on the same state says so over the file, or over the editors where no tab can show
/// it, offering it back; what the person answers holds in every window from then on; and where Local History keeps none of it
/// the close asks, as nothing else has the text.</summary>
public sealed class UnsavedTextTests : IDisposable
{
    private const string OnDisk = "one\ntwo\nthree\n";
    private const string Typed = "typed one\ntwo\nthree\n";

    private readonly string root = PathNames.Canonical(TestFolders.Create("unsaved-text-"));
    private readonly string state = TestFolders.Create("unsaved-state-");

    private string Folder => Path.Combine(root, "shop");

    private string Notes => Path.Combine(Folder, "Notes.txt");

    public UnsavedTextTests() => TestFolders.Write(Folder, "Notes.txt", OnDisk);

    public void Dispose()
    {
        foreach (string file in Directory.Exists(root) ? Directory.GetFiles(root, "*", SearchOption.AllDirectories) : [])
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
        TestFolders.Delete(root);
        TestFolders.Delete(state);
    }

    [AvaloniaFact]
    public void Text_no_save_took_as_the_session_ended_is_offered_at_the_next_start_and_never_written_over_the_file()
    {
        Flow.StepApart<UnsavedTextTests>("put back it is in the editor as one undoable step and the file on disk is as it was", t => t.Put_back_it_is_in_the_editor_as_one_undoable_step_and_the_file_on_disk_is_as_it_was());
        Flow.StepApart<UnsavedTextTests>("over a file changed since it is compared alone and hidden it stays a version", t => t.Over_a_file_changed_since_it_is_compared_alone_and_hidden_it_stays_a_version());
        Flow.StepApart<UnsavedTextTests>("a file deleted since is said over the editors and its text brings it back", t => t.A_file_deleted_since_is_said_over_the_editors_and_its_text_brings_it_back());
        Flow.StepApart<UnsavedTextTests>("a folder gone with the text open says so once it is back", t => t.A_folder_gone_with_the_text_open_says_so_once_it_is_back());
        Flow.StepApart<UnsavedTextTests>("a folder renamed with the text open says so where it is now", t => t.A_folder_renamed_with_the_text_open_says_so_where_it_is_now());
        Flow.StepApart<UnsavedTextTests>("a DB Deck consoles text is offered back wherever its consoles are kept and never written beside them", t => t.A_consoles_text_is_offered_back_wherever_its_consoles_are_kept_and_never_written_beside_them());
        Flow.StepApart<UnsavedTextTests>("text Local History does not keep holds up the sessions end with a question", t => t.Text_Local_History_does_not_keep_holds_up_the_sessions_end_with_a_question());
        Flow.StepApart<UnsavedTextTests>("text saved undone or let go of is offered to nobody and its content goes at once", t => t.Text_saved_undone_or_let_go_of_is_offered_to_nobody_and_its_content_goes_at_once());
        Flow.StepApart<UnsavedTextTests>("text another Passenger still holds is offered only once it has ended", t => t.Text_another_Passenger_still_holds_is_offered_only_once_it_has_ended());
        Flow.StepApart<UnsavedTextTests>("keeping a text costs the windows thread nothing of its size", t => t.Keeping_a_text_costs_the_windows_thread_nothing_of_its_size());
    }

    private void Put_back_it_is_in_the_editor_as_one_undoable_step_and_the_file_on_disk_is_as_it_was()
    {
        LeftUnsaved();
        MainWindow window = Open();
        Said(window);
        UnsavedText left = window.EditorArea.Active!.LeftUnsaved!;
        Assert.Equal(EditorWords.UnsavedHere(Moments.Words(left.Time, MomentParts.InSentence)).Shown, window.EditorArea.ActiveGroup.BannerText);

        // The file still another program's to write, whether to make it writable is asked as at any change of it.
        window.Confirm = (_, _, _) => Task.FromResult(false);
        Ui.Click(Link(window, "PutUnsavedBackLink"));
        Ui.Landed(() => window.EditorArea.ActiveGroup.BannerText is null, "the banner gone once the text is back");
        Assert.True(Text(window) == Typed && window.EditorArea.Active!.IsModified, $"Put back, the editor holds, changed {window.EditorArea.Active!.IsModified}:\n{Text(window)}");
        Assert.Equal(OnDisk, File.ReadAllText(Notes));
        Ui.Press(window, Ui.Command("Z"));
        Assert.True(Text(window) == OnDisk && !window.EditorArea.Active!.IsModified, $"One undo left the editor with, changed {window.EditorArea.Active!.IsModified}:\n{Text(window)}");
        window.Close();
        Assert.Null(Reopened(out MainWindow again));
        again.Close();
    }

    private void Over_a_file_changed_since_it_is_compared_alone_and_hidden_it_stays_a_version()
    {
        LeftUnsaved();
        File.SetAttributes(Notes, FileAttributes.Normal);
        File.WriteAllText(Notes, "one\ntwo\nthree by another\n");
        MainWindow window = Open();
        Said(window);
        Assert.False(Link(window, "PutUnsavedBackLink").IsVisible, "The old text is offered over what another program wrote since, which it would take away");

        Ui.Click(Link(window, "CompareUnsavedLink"));
        HistoryTab history = window.LocalHistoryWindow.Shown!;
        Ui.Landed(() => history.Selected is { IsUnsaved: true } && history.Diff is not null, "the text beside the file now");
        Assert.Equal((Typed, "one\ntwo\nthree by another\n"), (history.Diff!.Left.Document.Snapshot.ToString(), history.Diff.Right.Document.Snapshot.ToString()));

        // Another window on the file, whose banner goes with this one's.
        MainWindow beside = Open();
        Said(beside);
        Ui.Click(Link(window, "HideUnsavedLink"));
        Ui.Landed(() => window.EditorArea.ActiveGroup.BannerText is null && beside.EditorArea.ActiveGroup.BannerText is null, "the banner hidden in both windows");
        beside.Close();
        window.Close();
        Assert.Null(Reopened(out MainWindow again));
        HistoryTab kept = again.ShowLocalHistory(Notes)!;
        Ui.Landed(() => kept.Rows.Any(r => r.IsUnsaved), "the text hidden still among the file's versions");
        again.Close();
        Assert.Equal("one\ntwo\nthree by another\n", File.ReadAllText(Notes));
    }

    private void A_file_deleted_since_is_said_over_the_editors_and_its_text_brings_it_back()
    {
        LeftUnsaved();
        File.SetAttributes(Notes, FileAttributes.Normal);
        File.Delete(Notes);
        MainWindow window = Open(file: null);
        Ui.Landed(() => window.UnsavedSaid is not null, "the text of the file deleted said over the editors");

        Ui.ClickButton(window, EditorWords.CompareUnsaved.Shown);
        HistoryTab history = window.LocalHistoryWindow.Shown!;
        Ui.Landed(() => history.Selected is { IsUnsaved: true } && history.Diff is not null, "the text beside no file");
        Assert.Equal(Typed, history.Diff!.Left.Document.Snapshot.ToString());

        // In the folder's own history it is that file's row, whatever changed elsewhere since.
        TestFolders.Write(Folder, "Other.txt", "made since\n");
        HistoryTab all = window.ShowLocalHistory(Folder)!;
        Ui.Landed(() => all.Rows.Any(r => r.IsUnsaved), "the text in the folder's history");
        all.Select(all.Rows.First(r => r.IsUnsaved));
        Ui.Landed(() => all.Files.Count > 0, "the file the text was typed in");
        Assert.Equal([(Notes, LocalHistory.Hash(System.Text.Encoding.UTF8.GetBytes(Typed)))], all.Files.Select(f => (f.Path, f.Then!)));
        Ui.Await(history.RevertAsync(), "the revert to the text");
        Ui.Landed(() => window.UnsavedSaid is null, "the banner gone once the file holds the text");
        Assert.Equal(Typed, File.ReadAllText(Notes));
        window.Close();
    }

    private void A_folder_gone_with_the_text_open_says_so_once_it_is_back()
    {
        MainWindow window = Open();
        Type(window);
        Directory.Delete(Folder, recursive: true);
        Ui.WaitFor(() => window.Folder is null, () => $"the window to leave the folder gone: the status bar says \"{window.Status}\"");
        Ui.CloseAsSessionEnds(window);
        Assert.False(window.IsVisible, "The session's end was held up by text kept for the next start");
        Assert.False(Directory.Exists(Folder), "The folder gone was made again to keep what was typed in it");

        TestFolders.Write(Folder, "Notes.txt", OnDisk);
        Said(window = Open());
        window.Close();
    }

    private void A_folder_renamed_with_the_text_open_says_so_where_it_is_now()
    {
        MainWindow window = Open();
        Type(window);
        KeepsNow(window);
        string renamed = Path.Combine(root, "renamed");
        Directory.Move(Folder, renamed);
        Ui.WaitFor(() => window.Folder is null, () => $"the window to leave the folder renamed: the status bar says \"{window.Status}\"");
        Ui.CloseAsSessionEnds(window);
        Assert.False(window.IsVisible, "The session's end was held up by text kept for the next start");

        window = Open(Path.Combine(renamed, "Notes.txt"), renamed);
        Said(window);
        Assert.Equal(OnDisk, Text(window));
        window.Close();
    }

    /// <summary>A query typed in a DB Deck console and never saved is offered back as a file's text is, its consoles kept in the
    /// state folder or in the folder's .passenger, which is shared: nothing of the text is written there.</summary>
    private void A_consoles_text_is_offered_back_wherever_its_consoles_are_kept_and_never_written_beside_them()
    {
        const string saved = "SELECT 1;\n";
        string kept = ProjectState.FolderOf(state, Folder);
        Cases.Each<(string Path, bool Console)>(
        [
            (Path.Combine(root, PassengerFolder.Name, "folders", "shop", "consoles", "Shop.sql"), true),
            (Path.Combine(kept + "-other", "consoles", "Shop.sql"), false),
            (Path.Combine(root, "elsewhere", PassengerFolder.Name, "consoles", "Shop.sql"), false),
            (Path.Combine(Folder, PassengerFolder.Name, "database.json"), false),
            (Path.Combine(Folder, "consoles", "Shop.sql"), false),
        ], row => Assert.Equal(row.Console, Passenger.App.Database.DatabaseState.IsConsole(row.Path, Folder, kept)));
        foreach (string place in new[] { kept, Path.Combine(Folder, PassengerFolder.Name) })
        {
            string console = PathNames.Canonical(TestFolders.Write(Path.Combine(place, "consoles"), "Shop.sql", saved));
            MainWindow window = Open(console);
            File.SetAttributes(console, FileAttributes.ReadOnly);
            Type(window);
            Ui.CloseAsSessionEnds(window);
            Assert.False(window.IsVisible, $"The session's end was held up by a question about the console in {place}, whose text is kept");
            Ui.Settle();
            Assert.Equal(saved, File.ReadAllText(console));
            Assert.DoesNotContain(Directory.GetFiles(Folder, "*", SearchOption.AllDirectories), f => File.ReadAllText(f).Contains("typed ", StringComparison.Ordinal));

            // With no tab of it, said over the editors by its name alone; Compare shows it beside the console now.
            window = Open();
            Ui.Landed(() => window.UnsavedSaid is not null, "the console's text said over the editors");
            Assert.DoesNotContain("consoles", window.UnsavedSaid!, StringComparison.Ordinal);
            Ui.ClickButton(window, EditorWords.CompareUnsaved.Shown);
            HistoryTab history = window.LocalHistoryWindow.Shown!;
            Ui.Landed(() => history.Selected is { IsUnsaved: true } && history.Diff is not null, "the console's text beside the console now");
            Assert.Equal(("typed " + saved, saved), (history.Diff!.Left.Document.Snapshot.ToString(), history.Diff.Right.Document.Snapshot.ToString()));

            window.OpenFile(console);
            Said(window);
            window.Confirm = (_, _, _) => Task.FromResult(false);
            Ui.Click(Link(window, "PutUnsavedBackLink"));
            Ui.Landed(() => window.EditorArea.ActiveGroup.BannerText is null, "the banner gone once the query is back");
            Assert.True(Text(window) == "typed " + saved && window.EditorArea.Active!.IsModified, $"Put back, the console holds, changed {window.EditorArea.Active!.IsModified}:\n{Text(window)}");
            File.SetAttributes(console, FileAttributes.Normal);
            Ui.Run(window, AppActions.Save);
            Ui.Settle();
            Assert.Equal("typed " + saved, File.ReadAllText(console));
            window.Close();
            window = Open(console);
            Ui.Await(window.LocalHistory!.UnsavedAsync(), "the texts never saved");
            Ui.Settle();
            Assert.Null(window.EditorArea.Active!.LeftUnsaved);
            window.Close();
        }
    }

    private void Text_Local_History_does_not_keep_holds_up_the_sessions_end_with_a_question()
    {
        string ignored = TestFolders.Write(Folder, "node_modules/kept/index.txt", OnDisk);
        MainWindow window = Open(ignored);
        File.SetAttributes(ignored, FileAttributes.ReadOnly);
        Type(window);
        AskedAndLeft(window);

        window = Open();
        Type(window);
        window.ApplySettings(window.Settings with { KeepLocalHistory = false });
        File.SetAttributes(Notes, FileAttributes.ReadOnly);
        AskedAndLeft(window);
        Assert.Null(Reopened(out MainWindow again));
        Assert.DoesNotContain(again.LocalHistory!.Snapshot().Events, e => e.Kind == HistoryKind.Unsaved);
        again.Close();

        static void AskedAndLeft(MainWindow window)
        {
            Ui.CloseAsSessionEnds(window);
            Ui.WaitFor(() => window.OwnedWindows.OfType<ChoiceDialog>().Any(), "the question of the text nothing else has");
            Ui.ClickButton(window.OwnedWindows.OfType<ChoiceDialog>().Single(), WindowWords.CloseWithoutSaving.Shown);
            Ui.WaitFor(() => !window.IsVisible, "the window closed as answered");
        }
    }

    private void Text_saved_undone_or_let_go_of_is_offered_to_nobody_and_its_content_goes_at_once()
    {
        MainWindow window = Open();
        LocalHistory history = window.LocalHistory!;
        Type(window);
        KeepsNow(window);
        string typed = Blob(Typed);
        Assert.True(File.Exists(typed), "What was typed is not kept");
        Assert.DoesNotContain(history.Snapshot().Events, e => e.Kind == HistoryKind.Unsaved);

        window.KeyTextInput("more ");
        KeepsNow(window);
        Ui.WaitFor(() => !File.Exists(typed), "the text a later one stands for to go from the store");
        Ui.Run(window, AppActions.Save);
        Ui.Settle();
        Assert.True(File.Exists(Blob("typed more one\ntwo\nthree\n")), "The save's own version went with the text it took");

        window.EditorArea.CodeEditor.GoTo(new TextPosition(1, 0));
        window.KeyTextInput("undone ");
        KeepsNow(window);
        string undone = Blob("typed more one\nundone two\nthree\n");
        Assert.True(File.Exists(undone), "What was typed after the save is not kept");
        Ui.Press(window, Ui.Command("Z"));
        Assert.False(window.EditorArea.Active!.IsModified, "One undo did not take back what was typed since the save");
        Ui.WaitFor(() => !File.Exists(undone), "the text undone to go from the store");
        window.Close();
        Assert.Null(Reopened(out MainWindow again));

        // Let go of by the person's own answer as they quit: a version, and nothing offered.
        File.SetAttributes(Notes, FileAttributes.ReadOnly);
        Type(again);
        again.Close();
        Ui.WaitFor(() => again.OwnedWindows.OfType<ChoiceDialog>().Any(), "the person's own close to ask");
        Ui.ClickButton(again.OwnedWindows.OfType<ChoiceDialog>().Single(), WindowWords.CloseWithoutSaving.Shown);
        Ui.WaitFor(() => !again.IsVisible, "the window closed as answered");
        Assert.Null(Reopened(out MainWindow last));
        Assert.Contains(last.LocalHistory!.Snapshot().Events, e => e.Kind == HistoryKind.Unsaved);
        last.Close();

        string Blob(string text)
        {
            string hash = LocalHistory.Hash(System.Text.Encoding.UTF8.GetBytes(text));
            return Path.Combine(history.Root, "blobs", hash[..2], hash[2..]);
        }
    }

    private void Text_another_Passenger_still_holds_is_offered_only_once_it_has_ended()
    {
        LeftUnsaved();
        // Kept by a program that runs, as another Passenger on the same state does, in place of this process.
        using System.Diagnostics.Process other = ChildProcesses.Start(OperatingSystem.IsWindows()
            ? ChildProcesses.Command("ping.exe", ["-n", "600", "127.0.0.1"]) : ChildProcesses.Command("sleep", ["600"]));
        long began = (long)Math.Round(DotnetProcesses.StartedAt(other.Id)!.Value.Subtract(DateTime.UnixEpoch).TotalSeconds);
        string log = LogFile();
        long own = (long)Math.Round(DotnetProcesses.StartedAt(Environment.ProcessId)!.Value.Subtract(DateTime.UnixEpoch).TotalSeconds);
        File.WriteAllText(log, File.ReadAllText(log).Replace($"\"w\":\"{Environment.ProcessId}-{own}\"", $"\"w\":\"{other.Id}-{began}\"", StringComparison.Ordinal));
        Assert.Null(Reopened(out MainWindow window));

        ChildProcesses.Kill(other);
        other.WaitForExit();
        window.Activate();
        Ui.Landed(() => window.EditorArea.Active!.LeftUnsaved is not null, "the text offered once the Passenger holding it ended");
        window.Close();
    }

    /// <summary>What the window's thread allocates to keep a small file's text and one 200 times as long is alike: the text is
    /// taken as a snapshot, read, hashed and written elsewhere.</summary>
    private void Keeping_a_text_costs_the_windows_thread_nothing_of_its_size()
    {
        // And a longer one less often, so its writes are no more a second: 5 s after a change up to 256 K, at most a minute.
        Assert.Equal([5, 5, 20, 60], new[] { 0, 256 * 1024, 1024 * 1024, 20 * 1024 * 1024 }.Select(length => (int)UnsavedTexts.PauseFor(length).TotalSeconds));
        string line = new string('x', 99) + "\n";
        string small = TestFolders.Write(Folder, "Small.txt", string.Concat(Enumerable.Repeat(line, 100)));
        string large = TestFolders.Write(Folder, "Large.txt", string.Concat(Enumerable.Repeat(line, 20_000)));
        MainWindow window = Open(small);
        long little = Kept();
        window.OpenFile(large);
        Ui.Settle();
        long much = Kept();
        window.EditorArea.SaveAll();
        window.Close();
        Assert.True(much < little + 20_000, $"Keeping a text of 2 MB took {much:N0} bytes of the window's thread, where one of 10 KB took {little:N0}");

        long Kept()
        {
            long least = long.MaxValue;
            for (int i = 0; i < 5; i++)
            {
                window.EditorArea.CodeEditor.Focus();
                window.KeyTextInput("k");
                Ui.Settle();
                OpenDocument document = window.EditorArea.Active!;
                long before = GC.GetAllocatedBytesForCurrentThread();
                Task<bool> keeping = window.LocalHistory!.KeepUnsaved(document.Path, document.AsTyped);
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                Assert.True(Ui.Await(keeping, "the text kept"), "The text was not kept");
            }
            return least;
        }
    }

    /// <summary>A window on the folder typed in, its file made read-only by another program, and the system's end of the
    /// session: it closes asking nothing, the file on disk as it was.</summary>
    private void LeftUnsaved()
    {
        MainWindow window = Open();
        File.SetAttributes(Notes, FileAttributes.ReadOnly);
        Type(window);
        Ui.CloseAsSessionEnds(window);
        Assert.False(window.IsVisible, $"The session's end was held up by [{string.Join(", ", window.OwnedWindows.Select(w => w.Title))}], with the text kept");
        Assert.Equal(OnDisk, File.ReadAllText(Notes));
        Ui.Settle();
    }

    private static void Type(MainWindow window)
    {
        window.Confirm = (_, _, _) => Task.FromResult(false);
        window.EditorArea.CodeEditor.Focus();
        window.KeyTextInput("typed ");
        Ui.Settle();
        Assert.True(window.EditorArea.Active is { IsModified: true }, "What was typed was saved at once, so nothing here could be lost");
    }

    private static void KeepsNow(MainWindow window)
    {
        OpenDocument document = window.EditorArea.Active!;
        Assert.Empty(Ui.Await(window.UnsavedTexts.KeepNowAsync([document]), "the text kept"));
    }

    private static void Said(MainWindow window) =>
        Ui.Landed(() => window.EditorArea.Active?.LeftUnsaved is not null && window.EditorArea.ActiveGroup.BannerText is not null, "the file saying what was typed in it was not saved");

    /// <summary>What a window opened next finds never saved of the file, once its history is read.</summary>
    private UnsavedText? Reopened(out MainWindow window)
    {
        window = Open();
        Ui.Await(window.LocalHistory!.UnsavedAsync(), "the texts never saved");
        Ui.Settle();
        return window.EditorArea.Active!.LeftUnsaved;
    }

    private static Button Link(MainWindow window, string name) =>
        window.EditorArea.ActiveGroup.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);

    private string LogFile() => Path.Combine(ProjectState.FolderOf(state, Folder), "localHistory", "changes.log");

    private MainWindow Open() => Open(Notes);

    private MainWindow Open(string? file, string? folder = null)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = state, StartsLanguageServer = false };
        window.Show();
        window.OpenFolder(folder ?? Folder);
        if (file is not null)
        {
            window.OpenFile(file);
            window.EditorArea.CodeEditor.Focus();
        }
        Ui.Settle();
        return window;
    }

    private static string Text(MainWindow window) => window.EditorArea.Active!.Text.Snapshot.ToString();
}
