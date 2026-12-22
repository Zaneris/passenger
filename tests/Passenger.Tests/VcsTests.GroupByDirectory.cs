using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;

namespace Passenger.Tests;

public sealed partial class VcsTests
{
    /// <summary>Group By | Directory lists the Commit window's changes under their folders, a folder holding one folder alone
    /// as one row with it; a folder's box, at any depth, takes every file under it out of the commit, under its folders in
    /// Held Back, or puts it back under Changes; a folder closed hides its files and keeps them chosen; Group By
    /// again lists them flat, and the folder keeps it once opened again; a folder of new files left holding a folder alone
    /// is one row with it; the Git window's files are grouped alike, a closed folder kept, each Group By turning all.</summary>
    private void Group_by_directory_lists_changes_under_their_folders_and_a_folders_box_chooses_every_file_under_it()
    {
        // tools.cs sorts after the folders' files flat as well as grouped, so the rows keep their order as the grouping turns.
        string[] files = ["src/App/Main.cs", "src/App/View.cs", "src/Lib/Deep/Util.cs", "docs/guide/intro.md", "tools.cs"];
        foreach (string file in files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, file))!);
            File.WriteAllText(Path.Combine(folder, file), "one\n");
        }
        Git("add", "-A");
        Git("commit", "-q", "-m", "Files");
        foreach (string file in files)
        {
            File.AppendAllText(Path.Combine(folder, file), "two\n");
        }
        string state = TestFolders.Create("group-state-");
        try
        {
            MainWindow window = OpenWithState(state);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Rows.OfType<CommitGroup>().Any(g => g.Name == "Changes" && g.Rows.Count == 5), "the five changed files under Changes");
            Assert.Empty(commit.Rows.OfType<CommitFolder>());

            GroupBy(commit);
            Ui.Landed(() => commit.Rows.OfType<CommitFolder>().Any(), "the changes listed under their folders");
            Assert.Equal(
                ["Changes", "  docs/guide", "    intro.md", "  src", "    App", "      Main.cs", "      View.cs", "    Lib/Deep", "      Util.cs", "  tools.cs"],
                commit.Rows.Select(Shown));

            ListBox list = Find(commit, commit.Rows);
            Assert.True(!Words(list, commit, "Util.cs").Contains("src/Lib/Deep"), $"Util.cs under its folders still says its folder beside its name: {Words(list, commit, "Util.cs")}");
            string named = Heard(list, commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Util.cs"));
            string ticked = OperatingSystem.IsMacOS() ? SharedWords.RowTicked(row: Passenger.Core.Words.Verbatim("Util.cs")).Shown : "Util.cs";
            Assert.True(named.StartsWith(ticked, StringComparison.Ordinal) && named.Contains(SharedWords.TreeRowLevel(level: Passenger.Core.Numbers.Words(4)).Shown, StringComparison.Ordinal), $"A screen reader hears the Commit window's row of Util.cs as \"{named}\", not by its name at level 4");
            Ui.Click(Box(list, Folder(commit, "src")));
            Assert.Equal(["intro.md", "tools.cs"], ChosenNames(commit));
            string[] held = ["Changes", "  docs/guide", "    intro.md", "  tools.cs", CommitView.HeldBackGroup, "  src", "    App", "      Main.cs", "      View.cs", "    Lib/Deep", "      Util.cs"];
            Ui.Landed(() => commit.Rows.Select(Shown).SequenceEqual(held), $"src's files under their folders in Held Back, where it lists [{string.Join(", ", commit.Rows.Select(Shown))}]");
            Assert.True(Folder(commit, "src").IsChosen == false && Folder(commit, "App").IsChosen == false, "Unticking src left a folder under it ticked");

            Ui.Click(Box(list, Folder(commit, "App")));
            Assert.Equal(["Main.cs", "View.cs", "intro.md", "tools.cs"], ChosenNames(commit));
            string[] back = ["Changes", "  docs/guide", "    intro.md", "  src/App", "    Main.cs", "    View.cs", "  tools.cs", CommitView.HeldBackGroup, "  src/Lib/Deep", "    Util.cs"];
            Ui.Landed(() => commit.Rows.Select(Shown).SequenceEqual(back), $"App's files back under Changes, where it lists [{string.Join(", ", commit.Rows.Select(Shown))}]");

            Ui.Click(Ui.Row(list, Folder(commit, "src/App")).GetVisualDescendants().OfType<RowExpander>().Single());
            Assert.DoesNotContain(commit.Rows, r => r is CommitRow { Change.Name: "Main.cs" });
            Assert.Equal(["Main.cs", "View.cs", "intro.md", "tools.cs"], ChosenNames(commit));

            GroupBy(commit);
            Ui.Landed(() => !commit.Rows.OfType<CommitFolder>().Any(), "the changes listed flat again");
            Assert.Equal(["Changes", "  intro.md", "  Main.cs", "  View.cs", "  tools.cs", CommitView.HeldBackGroup, "  Util.cs"], commit.Rows.Select(Shown));
            Assert.True(Words(list, commit, "intro.md").Contains("docs/guide"), $"intro.md listed flat again does not say its folder beside its name: {Words(list, commit, "intro.md")}");
            Assert.Equal(["Main.cs", "View.cs", "intro.md", "tools.cs"], ChosenNames(commit));

            GroupBy(commit);
            Ui.Landed(() => commit.Rows.OfType<CommitFolder>().Any(), "the changes under their folders again");
            window.Close();

            MainWindow again = OpenWithState(state);
            Ui.Landed(() => again.CommitView.Rows.OfType<CommitFolder>().Any(), "the changes still grouped by directory once the folder is opened again");

            // A new folder left holding a folder alone is one row with it, its file listed once however often it is closed and opened.
            CommitView view = again.CommitView;
            TestFolders.Write(folder, "new/Deep/Fresh.cs", "class Fresh { }\n");
            TestFolders.Write(folder, "new/Other.cs", "class Other { }\n");
            string[] Unversioned() => [.. view.Rows.SkipWhile(r => r is not CommitGroup { Name: "Unversioned Files" }).TakeWhile(r => r is not CommitGroup { Name: CommitView.HeldBackGroup }).Select(Shown)];
            Ui.WaitFor(() => Unversioned().SequenceEqual(["Unversioned Files", "  new", "    Deep", "      Fresh.cs", "    Other.cs"]), () => $"the new files under their folders, where it lists [{string.Join(", ", Unversioned())}]");
            File.Delete(Path.Combine(folder, "new", "Other.cs"));
            Ui.WaitFor(() => !Unversioned().Any(r => r.EndsWith("Other.cs", StringComparison.Ordinal)), () => $"the deleted file gone, where it lists [{string.Join(", ", Unversioned())}]");
            string[] open = ["Unversioned Files", "  new/Deep", "    Fresh.cs"];
            Assert.Equal(open, Unversioned());
            ListBox rows = Find(view, view.Rows);
            for (int i = 0; i < 3; i++)
            {
                Ui.Click(Ui.Row(rows, Folder(view, "new/Deep")).GetVisualDescendants().OfType<RowExpander>().Single());
                Assert.Equal(open[..2], Unversioned());
                Ui.Click(Ui.Row(rows, Folder(view, "new/Deep")).GetVisualDescendants().OfType<RowExpander>().Single());
                Assert.Equal(open, Unversioned());
            }

            // The Git log's list of a commit's files is grouped as the Commit window is.
            again.Perform(AppActions.ShowGit);
            GitLogView log = again.GitLog;
            Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == "Files"), "the log with the commit of the files");
            Passenger.Vcs.CommitInfo committed = log.Rows.First(r => r.Commit.Subject == "Files").Commit;
            log.Select(committed);
            Ui.Landed(() => log.Files.Count == 5, "the commit's five files");
            ListBox logList = log.FileList.List;
            string[] under = ["docs/guide", "intro.md", "src", "App", "Main.cs", "View.cs", "Lib/Deep", "Util.cs", "tools.cs"];
            Assert.Equal(under, Names(logList));
            Assert.True(!LogWords(logList, "Util.cs").Contains("src/Lib/Deep"), $"Util.cs under its folders in the log still says its folder: {LogWords(logList, "Util.cs")}");

            // A folder closed by its chevron stays closed as another commit is chosen and this one again.
            Ui.Click(Ui.Row(logList, Named(logList, "src")).GetVisualDescendants().OfType<RowExpander>().Single());
            string[] closed = ["docs/guide", "intro.md", "src", "tools.cs"];
            Assert.Equal(closed, Names(logList));
            log.Select(log.Rows.First(r => r.Commit.Subject == "First").Commit);
            Ui.Landed(() => log.Files.Count == 1, "the first commit's one file");
            log.Select(committed);
            Ui.Landed(() => log.Files.Count == 5, "the commit's five files again");
            Assert.True(Names(logList).SequenceEqual(closed), $"src, closed, opened by itself as its commit was chosen again: [{string.Join(", ", Names(logList))}]");
            Ui.Click(Ui.Row(logList, Named(logList, "src")).GetVisualDescendants().OfType<RowExpander>().Single());
            Assert.Equal(under, Names(logList));

            // Its folders take a tree's keys, a screen reader hears each row by its words and level, and Enter shows a file's diff.
            TreeKeysCheck.Press(again, logList.ItemsSource!, (ITreeRow)Named(logList, "docs/guide"), "the Git log's files");
            Assert.Equal(under, Names(logList));
            foreach ((string name, int level) in (ReadOnlySpan<(string, int)>)[("src", 1), ("Lib/Deep", 2), ("Util.cs", 3), ("tools.cs", 1)])
            {
                string heard = Heard(logList, Named(logList, name));
                Assert.True(heard.StartsWith($"{name}, level {level}", StringComparison.Ordinal), $"A screen reader hears the log's row of {name} as \"{heard}\", not by its name at level {level}");
            }
            Ui.Click(Ui.Row(logList, Named(logList, "Util.cs")));
            Ui.Press(again, "ENTER");
            OpenDiffs.Landed(again, "the diff of Util.cs in the commit, by Enter on its row under its folders").Close();
            Ui.Settle();

            // A branch's files beside the working tree are listed alike, the first file shown chosen: About.cs, first flat, is not.
            TestFolders.Write(folder, "About.cs", "class About { }\n");
            WorkingTreeDiffView beside = again.ShowWorkingTreeDiff(new WorkingTreeComparison("HEAD", "HEAD"))!;
            Ui.Landed(() => beside.Files.Count == 7, "the seven files that differ from HEAD");
            Assert.Equal(["docs/guide", "intro.md", "new/Deep", "Fresh.cs", "src", "App", "Main.cs", "View.cs", "Lib/Deep", "Util.cs", "About.cs", "tools.cs"], Names(beside.List));
            Assert.True(ReferenceEquals(beside.List.SelectedItem, Named(beside.List, "intro.md")),
                $"The tab opened with row {beside.List.SelectedIndex} chosen, not intro.md, the first file it shows under their folders");
            Ui.Click(beside.GroupBy.Button);
            Ui.Choose(beside.GroupBy.OpenMenu, "Directory");
            Ui.Landed(() => beside.List.ItemCount == 7, "the branch's files listed flat");
            Assert.True(ReferenceEquals(beside.List.SelectedItem, Named(beside.List, "intro.md")), $"Listed flat, the tab has row {beside.List.SelectedIndex} chosen, not intro.md still");

            // The log, out of sight meanwhile, is flat as it shows again, as the Commit window is; its own Group By turns all back.
            again.GitWindow.ShowLog();
            Ui.Landed(() => logList.ItemCount == 5, "the log's files listed flat");
            Assert.True(LogWords(logList, "Util.cs").Contains("src/Lib/Deep"), $"Util.cs listed flat in the log does not say its folder: {LogWords(logList, "Util.cs")}");
            Assert.True(!again.CommitView.Rows.OfType<CommitFolder>().Any(), "Group By in the Git window left the Commit window grouped by directory");
            Ui.Click(log.FileList.GroupBy.Button);
            Ui.Choose(log.FileList.GroupBy.OpenMenu, "Directory");
            Ui.Landed(() => logList.ItemCount == under.Length && again.CommitView.Rows.OfType<CommitFolder>().Any(), "the log's files and the Commit window's under their folders again");
            again.Close();
        }
        finally
        {
            TestFolders.Delete(state);
        }

        // A row's first words: a folder's name, a file's name.
        static string Name(ListBox list, object item) => Ui.Row(list, item).GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible).Text ?? string.Empty;

        static string[] Names(ListBox list) => [.. list.Items.Select(item => Name(list, item!))];

        static object Named(ListBox list, string name) => list.Items.Cast<object>().First(item => Name(list, item) == name);

        // What a screen reader says of a row: its words, then its level and place.
        static string Heard(ListBox list, object item) => ControlAutomationPeer.CreatePeerForElement(Ui.Row(list, item)).GetName();

        static string LogWords(ListBox list, string name) => string.Join(" ", list.Items
            .Select(item => Ui.Row(list, item!).GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList())
            .First(words => words.FirstOrDefault() == name));

        static string Shown(object row) => row switch
        {
            CommitGroup group => group.Name,
            CommitFolder folder => new string(' ', 2 * folder.Depth) + folder.Name,
            CommitRow file => new string(' ', 2 * file.Depth) + file.Change.Name,
            _ => row.ToString() ?? string.Empty,
        };
    }

    /// <summary>The Commit window's Group By | Directory, chosen as a person chooses it.</summary>
    private static void GroupBy(CommitView commit)
    {
        Ui.Click(commit.GetVisualDescendants().OfType<Button>().First(b => AutomationProperties.GetName(b) == "Group By"));
        Ui.Choose(commit.GroupByMenu, "Directory");
    }

    private static CommitFolder Folder(CommitView commit, string name) => commit.Rows.OfType<CommitFolder>().Single(f => f.Name == name);

    /// <summary>The words a file's row of the Commit window shows: its name, its letter and its folder.</summary>
    private static string Words(ListBox list, CommitView commit, string name) => string.Join(" ",
        Ui.Row(list, commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == name)).GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsVisible).Select(t => t.Text));

    private static CheckBox Box(ListBox list, object row) => Ui.Row(list, row).GetVisualDescendants().OfType<CheckBox>().First(b => b.IsVisible);

    private static string[] ChosenNames(CommitView commit) => [.. commit.Chosen.Select(c => c.Name).Order(StringComparer.Ordinal)];

    private MainWindow OpenWithState(string state)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, StateFolder = state };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        window.Perform(AppActions.ShowCommit);
        return window;
    }
}
