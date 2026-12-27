using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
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
            return !away;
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
    }

    private void The_solution_its_tabs_and_its_branch_stay_while_the_host_is_away_and_what_changed_meanwhile_is_read_once_it_is_back()
    {
        MainWindow window = Opened();
        string[] rows = Rows(window);
        string typed = Typed(window, One);
        window.OpenFile(Two);
        Ui.Settle();

        Goes(window);
        // Come in front, it looks for what it may have missed; and past the time a folder gone has to come back.
        Ui.Await(window.AgentCalling(), "the look at the folder");
        Ui.Hold(TimeSpan.FromSeconds(4), "a folder found gone is left once it stayed so for 2 s");
        Stays();

        TestFolders.Write(aside, "code/App/Two.cs", "class TwoAway;\n");
        TestFolders.Write(aside, "code/App/Made.cs", "class Made;\n");
        ComesBack();
        Ui.WaitFor(() => window.FileIndex.Files.Contains(Path.Combine("App", "Made.cs")) && Text(window, Two) == "class TwoAway;\n",
            () => $"what changed on the share meanwhile read: {Path.GetFileName(Two)} reads \"{Text(window, Two)}\", and the status bar says \"{window.Status}\"", TimeSpan.FromMinutes(1));
        Stays(but: "Made.cs");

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
        window.EditorArea.SaveAsked(window.EditorArea.Find(One)!);
        Ui.Settle();
        Assert.Equal(typed, File.ReadAllText(One));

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
