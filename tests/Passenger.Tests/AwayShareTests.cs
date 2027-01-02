using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Welcome;
using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A folder open from another machine's share whose host goes away and comes back (#3774): a folder of this machine's
/// is taken for the share, what answers for its host said by the test, and while it is away the folder's files are gone from
/// the disk, as the system says at once of every file there. What the window shows stays, and what changed meanwhile is read
/// once the host is back; gone from a host that answers, the folder is gone as any.</summary>
public sealed class AwayShareTests : IDisposable
{
    private readonly string share = PathNames.Canonical(TestFolders.Create("away-share-"));
    private readonly string aside = PathNames.Canonical(TestFolders.Create("away-aside-"));
    private volatile bool away;
    private volatile bool askedOnWindow;
    private volatile ManualResetEventSlim? unanswered;

    /// <summary>How many times the host was asked for a file and answered.</summary>
    private int looked;

    /// <summary>Whether the host answers, but later than the window waits for it.</summary>
    private volatile bool slow;

    public AwayShareTests()
    {
        TestFolders.Write(Code, "Shop.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
        TestFolders.Write(Code, "App/App.csproj", TestProjects.Library());
        TestFolders.Write(Code, "App/One.cs", "class One;\n");
        TestFolders.Write(Code, "App/Two.cs", "class Two;\n");
        TestFolders.Write(Code, "Lib/Lib.csproj", TestProjects.Library());
        TestFolders.Write(Code, "Lib/Three.cs", "class Three;\n");
        TestGit.Run(Code, "init", "-q", "-b", "trunk");
        TestGit.Author(Code);
        TestGit.Run(Code, "add", "-A");
        TestGit.Run(Code, "commit", "-q", "-m", "First");
        RemoteVolumes.StandIn = share;
        RemoteVolume.StandIn = _ =>
        {
            askedOnWindow |= Dispatcher.UIThread.CheckAccess();
            unanswered?.Wait();
            if (slow)
            {
                using ManualResetEventSlim never = new();
                never.Wait(Waits.Of(RemoteVolume.AtOnce) * 5);
            }
            return !away;
        };
        ShareFiles.StandIn = path =>
        {
            unanswered?.Wait();
            Interlocked.Increment(ref looked);
            return away ? ShareAnswer.Unreached : File.Exists(path) ? ShareAnswer.There : ShareAnswer.Gone;
        };
    }

    private string Code => Path.Combine(share, "code");

    private string One => Path.Combine(Code, "App", "One.cs");

    private string Two => Path.Combine(Code, "App", "Two.cs");

    public void Dispose()
    {
        away = false;
        // Asked once more, so it is asked again by no timer.
        RemoteVolume.Of(share)?.Answers();
        RemoteVolume.StandIn = null;
        ShareFiles.StandIn = null;
        RemoteVolumes.StandIn = null;
        TestFolders.Delete(share);
        TestFolders.Delete(aside);
    }

    [AvaloniaFact]
    public void A_folder_on_a_share_whose_host_goes_away_stays_as_it_is_until_the_host_says_what_became_of_it()
    {
        Flow.StepApart<AwayShareTests>("the solution its tabs and its branch stay while the host is away and what changed meanwhile is read once it is back",
            t => t.The_solution_its_tabs_and_its_branch_stay_while_the_host_is_away_and_what_changed_meanwhile_is_read_once_it_is_back());
        Flow.StepApart<AwayShareTests>("a folder deleted on a share that answers is gone as any", t => t.A_folder_deleted_on_a_share_that_answers_is_gone_as_any());
        Flow.StepApart<AwayShareTests>("a folder deleted while its host was away is gone once it is back", t => t.A_folder_deleted_while_its_host_was_away_is_gone_once_it_is_back());
        Flow.StepApart<AwayShareTests>("the solution closes and another folder opens while the host is away keeping what was typed",
            t => t.The_solution_closes_and_another_folder_opens_while_the_host_is_away_keeping_what_was_typed());
        Flow.StepApart<AwayShareTests>("the window goes on typing in tabs opening and saving with its thread asking the share nothing",
            t => t.The_window_goes_on_typing_in_tabs_opening_and_saving_with_its_thread_asking_the_share_nothing());
        Flow.StepApart<AwayShareTests>("a file of a share open beside a folder of this machine's has the window's thread wait for no host, and lets go of the share as it closes",
            t => t.A_file_of_a_share_open_beside_a_folder_of_this_machines_has_the_windows_thread_wait_for_no_host());
        Flow.StepApart<AwayShareTests>("a look at the open files is held by no share that does not answer and takes what was written there once it does",
            t => t.A_look_at_the_open_files_is_held_by_no_share_that_does_not_answer_and_takes_what_was_written_there_once_it_does());
        Flow.StepApart<AwayShareTests>("a rename with its share not answering is made and says how many open files went by their text from before",
            t => t.A_rename_with_its_share_not_answering_is_made_and_says_how_many_open_files_went_by_their_text_from_before());
        Flow.StepApart<AwayShareTests>("a path taken as written while the host was away is no second file once it is back",
            t => t.A_path_taken_as_written_while_the_host_was_away_is_no_second_file_once_it_is_back());
        Flow.StepApart<AwayShareTests>("a folder on a share that does not answer is not opened and opens once it does",
            t => t.A_folder_on_a_share_that_does_not_answer_is_not_opened_and_opens_once_it_does());
        Flow.StepApart<AwayShareTests>("a dialog that starts beside the folder opened last starts at the home folder where its share does not answer",
            t => t.A_dialog_that_starts_beside_the_folder_opened_last_starts_at_the_home_folder_where_its_share_does_not_answer());
        Flow.StepApart<AwayShareTests>("closing the solution on a slow share asks about the terminals programs once",
            t => t.Leaving_a_folder_on_a_slow_share_asks_about_the_terminals_programs_once(opens: false));
        Flow.StepApart<AwayShareTests>("opening another folder over one on a slow share asks about the terminals programs once",
            t => t.Leaving_a_folder_on_a_slow_share_asks_about_the_terminals_programs_once(opens: true));
    }

    /// <summary>The host stops answering with nothing known of it: each question of it waits. The window's thread asks the disk of
    /// no path of the share itself, and once a question of its went unanswered it waits for no other.</summary>
    private void The_window_goes_on_typing_in_tabs_opening_and_saving_with_its_thread_asking_the_share_nothing()
    {
        MainWindow window = Opened();
        window.OpenFile(One);
        window.OpenFile(Two);
        Ui.Settle();
        using ManualResetEventSlim answers = new();
        unanswered = answers;
        int asked = PathNames.ResolvedOnThisThread;
        window.EditorArea.CodeEditor.Focus();
        window.KeyTextInput("// two ");
        window.EditorArea.Activate(window.EditorArea.Find(One)!);
        window.EditorArea.CodeEditor.Focus();
        window.KeyTextInput("// one ");
        Assert.NotNull(window.OpenFile(Path.Combine(Code, "Lib", "Three.cs")));
        ExplorerNode row = window.ExplorerView.Rows().Items.OfType<ExplorerNode>().First(n => n.Name == "Lib");
        window.ExplorerView.Rows().ContainerFromItem(row)!.RaiseEvent(new Avalonia.Input.ContextRequestedEventArgs());
        window.OpenContextMenu?.Close();
        window.EditorArea.CodeEditor.RequestContextMenu();
        window.OpenContextMenu?.Close();
        window.Perform(AppActions.Save);
        window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Find(Two)!);
        Ui.PumpUntil(() => RemoteVolume.Of(Code)!.IsAway, "the share known to be away");
        window.KeyTextInput("more ");
        window.Perform(AppActions.Save);
        Assert.True(PathNames.ResolvedOnThisThread == asked, $"The window's thread asked the disk of {PathNames.ResolvedOnThisThread - asked} paths while the share's host didn't answer");
        Assert.False(askedOnWindow, "The host was asked on the window's thread");
        Assert.Contains("// one ", Text(window, One), StringComparison.Ordinal);

        unanswered = null;
        answers.Set();
        Back();
        Ui.WaitFor(() => File.ReadAllText(One) == Text(window, One), "the save asked for meanwhile landing by itself");
        Assert.Contains("more ", File.ReadAllText(One), StringComparison.Ordinal);
        Assert.False(window.EditorArea.Find(One)!.IsModified, "The file saved by itself says that it isn't saved");
        Assert.Null(window.OpenFile(Path.Combine(Code, "Lib", "Three.cs")));
        window.Close();
    }

    /// <summary>A file of the share opened by hand in a folder of this machine's (#4244): its host gone, a change in the folder and what a
    /// build does first leave the window working, none of its own thread's questions of the file asked there.</summary>
    private void A_file_of_a_share_open_beside_a_folder_of_this_machines_has_the_windows_thread_wait_for_no_host()
    {
        string here = PathNames.Canonical(TestFolders.Create("away-beside-"));
        string own = TestFolders.Write(here, "Own.cs", "class Own;\n");
        MainWindow window = Ui.OpenFolder(here, languageServer: false, autosaves: false);
        window.OpenFile(own);
        window.OpenFile(One);
        Ui.WaitFor(() => window.EditorArea.Find(One) is not null, "the share's file open");
        Ui.Settle();
        using ManualResetEventSlim answers = new();
        unanswered = answers;
        bool onWindow = false;
        Assert.True(RemoteVolume.Near(One, () =>
        {
            onWindow = Dispatcher.UIThread.CheckAccess();
            return false;
        }, true), "The window's thread waited for a host that does not answer");
        Assert.False(onWindow, "The window's thread asked the disk of a share's file itself, which stands still while its host is away");
        File.WriteAllText(own, "class Own { }\n");
        Ui.PumpUntil(() => Text(window, own)?.Contains("{ }", StringComparison.Ordinal) == true, "the folder's own file followed as another program writes it");
        window.EditorArea.CodeEditor.Focus();
        window.KeyTextInput("// typed ");
        Assert.Contains("// typed ", Text(window, One), StringComparison.Ordinal);
        Assert.False(askedOnWindow, "The host was asked on the window's thread");

        unanswered = null;
        answers.Set();
        Back();
        window.EditorArea.CodeEditor.Document.MarkSaved();
        Assert.True(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Find(One)!), "The share's file did not close");
        Assert.False(RemoteVolume.Of(One)!.IsWorkedOn, "The share is worked on still with no file of it open");
        window.Close();
        TestFolders.Delete(here);
    }

    /// <summary>The look at every open file before an agent's call, a person's Rename or refactoring: with the host answering nothing it
    /// ends all the same, naming the files it read nothing of, each time; and once the host answers, they hold what was written. One begun
    /// before, as the window came in front, which has read the files already, answers for none of them.</summary>
    private void A_look_at_the_open_files_is_held_by_no_share_that_does_not_answer_and_takes_what_was_written_there_once_it_does()
    {
        MainWindow window = Opened();
        window.OpenFile(One);
        window.OpenFile(Two);
        Ui.Settle();
        using IDisposable heldBack = window.FolderWatcher!.HoldBack();
        int before = Volatile.Read(ref looked);
        window.Session.Vcs.TakeOpenFilesFromDisk();
        Assert.True(Waiting.Until(() => Volatile.Read(ref looked) >= before + 2, TimeSpan.FromSeconds(30)), "The look as the window came in front asked the host of no file");
        TestFolders.Write(Code, "App/Two.cs", "class TwoWritten;\n");
        using ManualResetEventSlim answers = new();
        unanswered = answers;
        try
        {
            for (int look = 0; look < 2; look++)
            {
                DiskLooks taken = Ui.AwaitPumped(window.EditorArea.TakeDiskTextsAsync(CancellationToken.None), "the look at the open files, their share's host answering nothing", TimeSpan.FromMinutes(1));
                Assert.True(taken.Unanswered.Select(d => d.Path).Order(StringComparer.Ordinal).SequenceEqual([One, Two]),
                    $"Look {look + 1}, the host answering nothing, names [{string.Join(", ", taken.Unanswered.Select(d => d.Path))}] as not read, the share known to be away: {RemoteVolume.Of(Code)!.IsAway}");
            }
        }
        finally
        {
            // Whatever failed, nothing is left waiting on the host as the step ends.
            unanswered = null;
            answers.Set();
        }
        Back();
        Assert.Empty(Ui.AwaitPumped(window.EditorArea.TakeDiskTextsAsync(CancellationToken.None), "the look at the open files, their share's host there again", TimeSpan.FromMinutes(1)).Unanswered);
        Ui.WaitFor(() => Text(window, Two) == "class TwoWritten;\n", () => $"what was written on the share taken: {Text(window, Two)}");
        window.Close();
    }

    /// <summary>A person's Rename, agreed to once the host answers nothing: made in the text as the editor holds it, what it came to ending
    /// with how many open files could not be read again first, as a change made in one of them may be missed.</summary>
    private void A_rename_with_its_share_not_answering_is_made_and_says_how_many_open_files_went_by_their_text_from_before()
    {
        TestFolders.Write(Code, "project.godot", "config_version=5\n");
        string player = TestFolders.Write(Code, "player.gd", "extends Node\n\n\nfunc _ready() -> void:\n\tvar speed := 1\n\tprint(speed)\n");
        MainWindow window = Opened();
        window.OpenFile(One);
        window.OpenFile(player);
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "var spe");
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming is not null, "Rename's box");
        window.KeyTextInput("pace");

        using ManualResetEventSlim answers = new();
        unanswered = answers;
        try
        {
            Ui.Press(window, "ENTER", settle: false);
            Ui.PumpUntil(() => window.Status?.EndsWith(Passenger.App.CSharp.AssistWords.ShareTakenAsLastRead(2).Shown, StringComparison.Ordinal) == true,
                "the Rename to say that two open files were not read again", TimeSpan.FromMinutes(1));
            Assert.Contains("\tvar pace := 1\n\tprint(pace)\n", Text(window, player), StringComparison.Ordinal);
        }
        finally
        {
            unanswered = null;
            answers.Set();
        }
        Back();
        window.Close();
    }

    private void A_path_taken_as_written_while_the_host_was_away_is_no_second_file_once_it_is_back()
    {
        // Another way to write the folder: a link to it, or on Windows its name in capitals.
        string alias = Path.Combine(share, OperatingSystem.IsWindows() ? "CODE" : "alias");
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(alias, Code);
        }
        MainWindow window = Opened();
        window.OpenFile(One);
        Goes(window);
        foreach (string name in new[] { "One.cs", "Two.cs" })
        {
            window.OpenFile(Path.Combine(alias, "App", name));
        }
        Ui.Settle();
        Assert.Equal([One], window.EditorArea.Documents.Select(d => d.Path));
        ComesBack();
        Back();
        foreach (string name in new[] { "One.cs", "Two.cs", "One.cs" })
        {
            Assert.Null(window.OpenFile(Path.Combine(alias, "App", name)));
        }
        Ui.Settle();
        Assert.Equal([One, Two], window.EditorArea.Documents.Select(d => d.Path));
        Assert.Equal(One, window.EditorArea.Active?.Path);
        Assert.Equal(Code, window.Folder);
        window.OpenFolder(alias);
        Ui.Settle();
        Assert.Equal(Code, window.Folder);
        window.Close();
    }

    private void A_folder_on_a_share_that_does_not_answer_is_not_opened_and_opens_once_it_does()
    {
        string here = PathNames.Canonical(TestFolders.Create("away-here-"));
        MainWindow window = Ui.OpenFolder(here, languageServer: false, autosaves: false);
        away = true;
        window.OpenFolder(Code);
        Ui.WaitFor(() => window.Status == RemoteVolumeWords.NotAnswering(share).Shown, () => $"the share said not to answer: {window.Status}");
        Assert.Equal(here, window.Folder);
        away = false;
        window.OpenFolder(Code);
        Ui.WaitFor(() => window.Folder == Code && window.WorkspaceModel?.Projects.Count == 2, () => $"the folder on the share open: {window.Folder}, {window.Status}");
        window.Close();
        TestFolders.Delete(here);
    }

    private void A_dialog_that_starts_beside_the_folder_opened_last_starts_at_the_home_folder_where_its_share_does_not_answer()
    {
        string state = TestFolders.Create("away-state-");
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = state, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(Code);
        Ui.WaitFor(() => window.Folder == Code && window.RecentSolutions.Count > 0, () => $"the folder on the share open and recent: {window.Folder}, {window.Status}");
        window.CloseSolution();
        Ui.WaitFor(() => window.Folder is null, "the folder on the share closed");
        Assert.Equal(share, StartsAt());

        askedOnWindow = false;
        unanswered = new ManualResetEventSlim();
        try
        {
            Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StartsAt());
        }
        finally
        {
            unanswered.Set();
        }
        Assert.False(askedOnWindow, "The window's thread asked the share where a dialog starts, and would wait as long as its host is away");
        window.Close();
        TestFolders.Delete(state);

        string StartsAt()
        {
            Passenger.App.Vcs.CloneDialog dialog = window.ShowCloneRepository();
            string folder = dialog.Folder;
            dialog.Close();
            return folder;
        }
    }

    private void The_solution_its_tabs_and_its_branch_stay_while_the_host_is_away_and_what_changed_meanwhile_is_read_once_it_is_back()
    {
        MainWindow window = Opened();
        string[] rows = Rows(window);
        string typed = Typed(window, One);
        window.OpenFile(Two);
        Ui.Settle();

        // A break over at once is not told.
        away = true;
        Assert.False(Ui.Await(RemoteVolume.Of(Code)!.AnswersAsync(), "the share asked while it is away"));
        away = false;
        Assert.True(Ui.Await(RemoteVolume.Of(Code)!.AnswersAsync(), "the share asked once it is back"));
        Ui.Hold(TimeSpan.FromSeconds(3), "a share is told to be away once it stayed so for 2 s");
        Assert.Null(window.ShareAwaySaid);

        Goes(window);
        // Come in front, it looks for what it may have missed; and past the time a folder gone has to come back.
        Ui.Await(window.AgentCalling(), "the look at the folder");
        Ui.Hold(TimeSpan.FromSeconds(4), "a folder found gone is left once it stayed so for 2 s");
        Stays();
        Assert.Equal(WindowWords.ShareAwayKept(share).Shown, window.ShareAwaySaid);
        foreach (string id in new[] { AppActions.Build, AppActions.RebuildSolution, AppActions.RunProgram, AppActions.Debug, AppActions.Commit })
        {
            Assert.Equal((id, Refusals.ShareAway(share).Shown), (id, window.Actions.WhyNot(id, window.Actions.Context())?.Shown));
        }
        Assert.NotEqual(Refusals.ShareAway(share).Shown, window.Actions.WhyNot(AppActions.Stop, window.Actions.Context())?.Shown);

        TestFolders.Write(aside, "code/App/Two.cs", "class TwoAway;\n");
        TestFolders.Write(aside, "code/App/Made.cs", "class Made;\n");
        ComesBack();
        Ui.WaitFor(() => window.FileIndex.Files.Contains(Path.Combine("App", "Made.cs")) && Text(window, Two) == "class TwoAway;\n",
            () => $"what changed on the share meanwhile read: {Path.GetFileName(Two)} reads \"{Text(window, Two)}\", and the status bar says \"{window.Status}\"", TimeSpan.FromMinutes(1));
        Stays(but: "Made.cs");
        Assert.Null(window.ShareAwaySaid);
        Assert.NotEqual(Refusals.ShareAway(share).Shown, window.Actions.WhyNot(AppActions.Commit, window.Actions.Context())?.Shown);

        // Followed again as before.
        TestFolders.Write(Code, "App/Later.cs", "class Later;\n");
        Ui.WaitFor(() => window.FileIndex.Files.Contains(Path.Combine("App", "Later.cs")), "a file made on the share, there again, heard of");
        TestGit.Run(Code, "switch", "-q", "-c", "topic");
        Ui.WaitFor(() => window.Vcs.Branch == "topic", () => $"the branch switched on the share, there again: {window.Vcs.Branch}");
        Assert.False(askedOnWindow, "The host was asked on the window's thread");
        window.Close();

        void Stays(string? but = null)
        {
            Assert.Equal(Code, window.Folder);
            Assert.Equal(["App", "Lib"], window.WorkspaceModel!.Projects.Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.Equal([One, Two], window.EditorArea.Documents.Select(d => d.Path));
            Assert.Equal(typed, Text(window, One));
            Assert.Equal("trunk", window.Vcs.Branch);
            Assert.Equal(rows, Rows(window).Where(r => r != but));
        }
    }

    private void A_folder_deleted_on_a_share_that_answers_is_gone_as_any()
    {
        MainWindow window = Opened();
        window.OpenFile(One);
        TestFolders.Delete(Code);
        Ui.WaitFor(() => window.Folder is null, () => $"the window to leave the folder deleted: the status bar says \"{window.Status}\"");
        Assert.Equal(WindowWords.RecentGone(RecentRow.Home(Code)).Shown, window.Status);
        Assert.Empty(window.EditorArea.Documents);
        window.Close();
    }

    private void A_folder_deleted_while_its_host_was_away_is_gone_once_it_is_back()
    {
        MainWindow window = Opened();
        Goes(window);
        Ui.Hold(TimeSpan.FromSeconds(3), "a folder found gone is left once it stayed so for 2 s");
        Assert.Equal(Code, window.Folder);
        away = false;
        Ui.WaitFor(() => window.Folder is null, () => $"the window to leave the folder its host, back, says is gone: the status bar says \"{window.Status}\"", TimeSpan.FromMinutes(1));
        window.Close();
    }

    private void The_solution_closes_and_another_folder_opens_while_the_host_is_away_keeping_what_was_typed()
    {
        MainWindow window = Opened();
        string typed = Typed(window, One);
        window.OpenFile(Two);
        Goes(window);
        Assert.Null(window.CloseSolution());
        Assert.Null(window.Folder);
        OpenDocument kept = Assert.Single(window.EditorArea.Documents);
        Assert.Equal((One, true, typed), (kept.Path, kept.IsModified, kept.Text.Snapshot.ToString()));
        Assert.Equal(WindowWords.KeptUnsavedAway(count: 1, share: Words.Verbatim(share)).Shown, window.KeptUnsavedSaid);
        Ui.Settle();

        // Its folder opened again once the host is back, what was typed is saved there.
        ComesBack();
        Assert.True(RemoteVolume.Of(share)!.Answers());
        window.OpenFolder(Code);
        Ui.WaitFor(() => window.Folder == Code && window.Vcs.Branch == "trunk", "the folder open again");
        Assert.Null(window.KeptUnsavedSaid);
        Assert.Equal(typed, Text(window, One));

        // And another opens over it while the host is away.
        string other = PathNames.Canonical(TestFolders.Create("away-other-"));
        TestFolders.Write(other, "notes.md", "# Notes\n");
        Goes(window);
        window.OpenFolder(other);
        Ui.WaitFor(() => window.Folder == other, () => $"another folder open while the share is away: {window.Folder ?? "none"} is, and the status bar says \"{window.Status}\"");
        Assert.Equal(typed, Text(window, One));
        Assert.NotNull(window.KeptUnsavedSaid);
        ComesBack();
        // Nothing asks a share no folder is open on: the save does.
        window.EditorArea.SaveAsked(window.EditorArea.Find(One)!);
        Ui.WaitFor(() => File.ReadAllText(One) == typed, "what was typed saved where it was");

        // A host gone with nothing known of it yet, its question left waiting: the solution closes once it is taken for away.
        window.OpenFolder(Code);
        Ui.WaitFor(() => window.Folder == Code && window.Vcs.Branch == "trunk", "the folder open once more");
        typed = Typed(window, One);
        using (ManualResetEventSlim answers = new())
        {
            unanswered = answers;
            Assert.Equal(EditorWords.WaitingForShare(share).Shown, window.CloseSolution()?.Shown);
            Ui.PumpUntil(() => window.Folder is null, "the solution closed though its share does not answer");
            Assert.Equal(typed, Assert.Single(window.EditorArea.Documents).Text.Snapshot.ToString());
            unanswered = null;
            answers.Set();
        }
        window.Close();
        TestFolders.Delete(other);
    }

    /// <summary>A share that answers each question late (#4007): the folder on it is left once the person agreed to end what runs in
    /// the terminal, asked no second time; a leaving given up asks anew the next time.</summary>
    private void Leaving_a_folder_on_a_slow_share_asks_about_the_terminals_programs_once(bool opens)
    {
        string other = PathNames.Canonical(TestFolders.Create("away-other-"));
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, Unseen = false };
        window.Show();
        window.OpenFolder(Code);
        Ui.WaitFor(() => window.Folder == Code && window.Vcs.Branch == "trunk", "the folder on the share open");
        TerminalRig.OpenTerminal(window, OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh", []);
        TerminalRig.Run(window, OperatingSystem.IsWindows() ? "ping -n 600 127.0.0.1" : "sleep 600");
        Ui.WaitFor(() => window.TerminalPanel.Programs.Count == 1, "a program running in the terminal");

        slow = true;
        Leave();
        Ui.Press(Asked(), "ENTER");
        Assert.True(window.Folder == Code && window.TerminalPanel.Programs.Count == 1, "Enter on the question left the folder or ended the program");
        Leave();
        Button yes = Asked().GetVisualDescendants().OfType<Button>().Single(b => Ui.WordsOf(b) == (opens ? WindowWords.EndAndOpen : WindowWords.EndAndClose).Shown);
        Ui.Click(yes, settle: false);
        Ui.PumpUntil(() => !yes.IsAttachedToVisualTree(), "the question closed");
        Ui.PumpUntil(() => window.Folder != Code || window.OwnedWindows.OfType<ConfirmDialog>().Any(), "the folder left, or the question again");
        Assert.True(!window.OwnedWindows.OfType<ConfirmDialog>().Any(), "Agreed to, the question about what runs in the terminal came again");
        Ui.WaitFor(() => window.Folder == (opens ? other : null), () => $"the folder left, where {window.Folder ?? "none"} is open and the status bar says \"{window.Status}\"");
        window.Close();
        TestFolders.Delete(other);

        void Leave()
        {
            if (opens)
            {
                window.OpenFolder(other);
            }
            else
            {
                window.CloseSolution();
            }
        }

        ConfirmDialog Asked()
        {
            Ui.PumpUntil(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), "the question about what runs in the terminal");
            return DialogButtonsTests.Check(window.OwnedWindows.OfType<ConfirmDialog>().Single());
        }
    }

    private MainWindow Opened()
    {
        MainWindow window = Ui.OpenFolder(Code, languageServer: false, autosaves: false);
        Ui.WaitFor(() => window.Vcs.Branch == "trunk" && window.WorkspaceModel?.Projects.Count == 2, "the solution on the share open with its branch");
        return window;
    }

    /// <summary>The host goes: from then on it doesn't answer, no file of the folder is there, and the folder's watch says it went.</summary>
    private void Goes(MainWindow window)
    {
        Ui.Settle();
        away = true;
        // Windows moves no folder with one watched inside it, so its files are copied and deleted there.
        foreach (string file in Directory.GetFiles(Code, "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(aside, PathNames.Relative(file, share)!);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to, overwrite: true);
        }
        TestFolders.Delete(Code);
        window.FolderWatcher!.Fail(window.FolderWatcher.Top, new DirectoryNotFoundException("The share's host went away"));
        Ui.WaitFor(() => RemoteVolume.Of(Code)!.IsAway, "the share known to be away");
    }

    /// <summary>Waits until the share is known to be back, asked every 10 s.</summary>
    private void Back() => Ui.WaitFor(() => !RemoteVolume.Of(Code)!.IsAway, "the share known to be back", TimeSpan.FromMinutes(1));

    private void ComesBack()
    {
        foreach (string file in Directory.GetFiles(Path.Combine(aside, "code"), "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(share, PathNames.Relative(file, aside)!);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to, overwrite: true);
        }
        TestFolders.Delete(Path.Combine(aside, "code"));
        away = false;
    }

    private static string Typed(MainWindow window, string path)
    {
        window.OpenFile(path);
        window.EditorArea.CodeEditor.Focus();
        window.KeyTextInput("// typed ");
        Ui.Settle();
        return Text(window, path)!;
    }

    private static string? Text(MainWindow window, string path) => window.EditorArea.Find(path)?.Text.Snapshot.ToString();

    private static string[] Rows(MainWindow window) => [.. window.ExplorerView.Rows().Items.OfType<ExplorerNode>().Select(n => n.Name)];
}
