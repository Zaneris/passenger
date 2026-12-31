using System.Collections.Concurrent;
using System.Text;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>How many lines a change adds and removes, said beside each changed file (#3728): in the Commit window, of what
/// a commit would take, with its groups' totals; in a diff's bar; and in a commit's, a stash's and a branch's files, a
/// file's number in a list always its diff's own.</summary>
public sealed class ChangedLinesTests : IDisposable
{
    private readonly string folder = TestFolders.Create("lines-");

    public ChangedLinesTests() => TestFolders.Prepare(() =>
    {
        Write("Shop.cs", "one\ntwo\nthree\nfour\nfive\n");
        Write("Gone.txt", "a\nb\nc\n");
        Write("src/Old.txt", "1\n2\n3\n4\n5\n6\n");
        File.WriteAllBytes(Path.Combine(folder, "asset.bin"), [1, 0, 2]);
        TestGit.Init(folder);
        Write("Shop.cs", "ONE\ntwo\nthree\nfour\nfive\nsix\nseven\n");
        File.Delete(Path.Combine(folder, "Gone.txt"));
        Git("mv", "src/Old.txt", "src/New.txt");
        Write("src/New.txt", "1\n2\n3\n4\n5\n6\n7\n");
        Write("Fresh.txt", "x\ny");
        File.WriteAllBytes(Path.Combine(folder, "asset.bin"), [1, 0, 3]);
    }, folder);

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void Every_list_of_changed_files_and_every_diff_says_how_many_lines_a_change_adds_and_removes()
    {
        Flow.StepApart<ChangedLinesTests>("the commit window says each file's, and the total of those ticked", t => t.The_commit_window_says_each_files_and_the_total_of_those_ticked());
        Flow.StepApart<ChangedLinesTests>("a diff says the row's own, and what is typed counts that file alone", t => t.A_diff_says_the_rows_own_and_what_is_typed_counts_that_file_alone());
        Flow.StepApart<ChangedLinesTests>("a file staged in part, or some of whose changes are ticked, says those", t => t.A_file_staged_in_part_or_some_of_whose_changes_are_ticked_says_those());
        Flow.StepApart<ChangedLinesTests>("a commit's, a stash's and a branch's files say theirs", t => t.A_commits_a_stashs_and_a_branchs_files_say_theirs());
        Flow.StepApart<ChangedLinesTests>("Settings hides them everywhere and nothing is counted", t => t.Settings_hides_them_everywhere_and_nothing_is_counted());
    }

    private void The_commit_window_says_each_files_and_the_total_of_those_ticked()
    {
        MainWindow window = Open();
        try
        {
            CommitView commit = Counted(window);
            Assert.Equal(new LinesChanged(3, 1), Row(commit, "Shop.cs").Lines);
            Assert.Equal(new LinesChanged(0, 3), Row(commit, "Gone.txt").Lines);
            Assert.Equal(new LinesChanged(1, 0), Row(commit, "New.txt").Lines);
            Assert.Equal(new LinesChanged(2, 0), Row(commit, "Fresh.txt").Lines);
            Assert.Null(Row(commit, "asset.bin").Lines);
            Assert.Equal(new LinesChanged(4, 4), Group(commit, "Changes").Lines);
            Assert.True(Group(commit, "Unversioned Files").Lines is null, "New files not ticked count in a total, though no commit takes them");

            LinesText said = Said(commit, Row(commit, "Shop.cs"))!;
            Assert.Equal(LinesText.Spoken(new LinesChanged(3, 1)).Shown, AutomationProperties.GetName(said));
            Assert.Equal(LinesText.Spoken(new LinesChanged(3, 1)).Shown, ToolTip.GetTip(said));
            Assert.True(Said(commit, Row(commit, "asset.bin")) is null, "A file that is not text says a number of lines");
            Assert.True(Said(commit, Group(commit, "Changes")) is not null, "The group's total does not show beside its count");

            Row(commit, "Gone.txt").IsChosen = false;
            Ui.Landed(() => Group(commit, "Changes").Lines == new LinesChanged(4, 1), "the total without the file unticked");
            Row(commit, "Fresh.txt").IsChosen = true;
            Ui.Landed(() => Group(commit, "Unversioned Files").Lines == new LinesChanged(2, 0), "the total of the new file ticked");

            Write("Shop.cs", "one\ntwo\nthree\n");
            Ui.WaitFor(() => Row(commit, "Shop.cs").Lines == new LinesChanged(0, 2), () => $"the lines of a file written anew on disk, where it says {Row(commit, "Shop.cs").Lines}");
        }
        finally
        {
            window.Close();
        }
    }

    private void A_diff_says_the_rows_own_and_what_is_typed_counts_that_file_alone()
    {
        MainWindow window = Open();
        try
        {
            CommitView commit = Counted(window);
            IDiffHost shown = Ui.Landed(window.ShowDiffAsync(Path.Combine(folder, "Shop.cs")), "the diff of Shop.cs")!;
            Ui.Settle();
            DiffView view = shown.View!;
            Assert.Equal(new LinesChanged(3, 1), InBar(view)?.Lines);

            int passes = window.Vcs.Lines.Passes;
            LinesCounted other = window.Vcs.Lines.Of(window.Vcs.ToCommit(Row(commit, "New.txt").Change)!.Value)!;
            view.Right.Focus();
            view.Right.GoTo(new TextPosition(1, 0));
            window.KeyTextInput("zero");
            Ui.WaitFor(() => Row(commit, "Shop.cs").Lines == new LinesChanged(4, 2) && InBar(view)?.Lines == new LinesChanged(4, 2),
                () => $"the row and the diff to say what is typed and not saved, where they say {Row(commit, "Shop.cs").Lines} and {InBar(view)?.Lines}");
            Assert.Equal(new LinesChanged(5, 5), Group(commit, "Changes").Lines);
            Assert.True(window.Vcs.Lines.Passes == passes, "Typing in an open file had the changed files counted again");
            Assert.Same(other, window.Vcs.Lines.Of(window.Vcs.ToCommit(Row(commit, "New.txt").Change)!.Value));
        }
        finally
        {
            window.EditorArea.SaveAll();
            window.Close();
        }
    }

    private void A_file_staged_in_part_or_some_of_whose_changes_are_ticked_says_those()
    {
        Write("Shop.cs", "ONE\ntwo\nthree\nfour\nfive\n");
        Git("add", "Shop.cs");
        Write("Shop.cs", "ONE\ntwo\nthree\nfour\nfive\nsix\nseven\n");
        MainWindow window = Open();
        try
        {
            CommitView commit = Counted(window);
            Assert.Equal(new LinesChanged(1, 1), Row(commit, "Shop.cs").Lines);
            Git("reset", "-q", "--", "Shop.cs");
            Ui.Await(window.Vcs.RefreshAsync(), "the status read again");
            Ui.WaitFor(() => Row(commit, "Shop.cs").Lines == new LinesChanged(3, 1), () => $"the whole change once nothing of it is staged, where it says {Row(commit, "Shop.cs").Lines}");

            FileDiff diff = Ui.Await(window.Vcs.WorkingDiffAsync(Path.Combine(folder, "Shop.cs")), "Shop.cs compared with its last commit");
            Row(commit, "Shop.cs").ChooseHunk(diff, 0, take: false);
            Ui.Landed(() => Row(commit, "Shop.cs").Lines == new LinesChanged(2, 0), "the lines of the change left ticked");
            Assert.Equal(new LinesChanged(3, 3), Group(commit, "Changes").Lines);
        }
        finally
        {
            window.Close();
        }
    }

    private void A_commits_a_stashs_and_a_branchs_files_say_theirs()
    {
        Git("add", "-A");
        Git("commit", "-q", "-m", "Second");
        Write("Shop.cs", "ONE\n");
        Write("Made.txt", "m\n");
        Git("stash", "push", "-q", "-u", "-m", "Kept");
        Write("Fresh.txt", "x\ny\nz\n");
        MainWindow window = Open();
        try
        {
            window.Perform(AppActions.ShowGit);
            GitLogView log = window.GitLog;
            Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == "Second"), "the log with the second commit");
            log.Select(log.Rows.First(r => r.Commit.Subject == "Second").Commit);
            Ui.Landed(() => log.Files.Count == 5, "the commit's files");
            Assert.Equal(new LinesChanged(3, 1), OfFile(log.FileList, "Shop.cs"));
            Assert.Equal(new LinesChanged(0, 3), OfFile(log.FileList, "Gone.txt"));
            Assert.Equal(new LinesChanged(1, 0), OfFile(log.FileList, "New.txt"));
            Assert.Null(OfFile(log.FileList, "asset.bin"));

            WorkingTreeDiffView beside = window.ShowWorkingTreeDiff(new WorkingTreeComparison("HEAD", "HEAD"))!;
            Ui.Landed(() => beside.Files.Count == 1, "the one file that differs from HEAD");
            Assert.Equal(new LinesChanged(1, 0), Said(beside.List, beside.RowOf(beside.Files[0]))?.Lines);

            window.Perform(AppActions.Commit);
            window.CommitView.ShowStashes(true);
            StashesView stashes = window.CommitView.Stashes;
            Ui.Landed(() => stashes.Rows.Count > 0, "the stash listed");
            Ui.Await(stashes.ChooseAsync(0, "Shop.cs"), "the stash opened");
            Ui.Settle();
            ListBox list = stashes.GetVisualDescendants().OfType<ListBox>().First();
            Assert.Equal(new LinesChanged(0, 6), Said(list, stashes.Rows.OfType<ChangedFile>().First(r => r.Change.Name == "Shop.cs"))?.Lines);
            Assert.Equal(new LinesChanged(1, 0), Said(list, stashes.Rows.OfType<ChangedFile>().First(r => r.Change.Name == "Made.txt"))?.Lines);
        }
        finally
        {
            window.Close();
        }

        static LinesChanged? OfFile(ChangedFileList files, string name) => Said(files.List, files.RowOf(files.Files.First(f => f.Name == name)))?.Lines;
    }

    private void Settings_hides_them_everywhere_and_nothing_is_counted()
    {
        MainWindow window = Open();
        try
        {
            CommitView commit = Counted(window);
            DiffView view = Ui.Landed(window.ShowDiffAsync(Path.Combine(folder, "Shop.cs")), "the diff of Shop.cs")!.View!;
            Ui.Settle();
            window.ApplySettings(window.Settings with { ShowChangedLines = false });
            Ui.Settle();
            Assert.True(Said(commit, Row(commit, "Shop.cs")) is null && Said(commit, Group(commit, "Changes")) is null && InBar(view) is null,
                "Settings turned the lines off, and the Commit window or a diff still says them");
            int passes = window.Vcs.Lines.Passes;
            Write("Fresh.txt", "x\ny\nz\n");
            Ui.Await(window.Vcs.RefreshAsync(), "the status read again");
            Ui.Settle();
            Assert.True(window.Vcs.Lines.Passes == passes, "Lines nobody is shown were counted");

            window.ApplySettings(window.Settings with { ShowChangedLines = true });
            Ui.WaitFor(() => Row(commit, "Fresh.txt").Lines == new LinesChanged(3, 0) && Said(commit, Row(commit, "Fresh.txt")) is not null, "the lines back, of the files as they are now");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What git holds otherwise than the working tree, or has no lines of: each counted as its diff shows it, or not
    /// at all; and of files counted once only one written since is counted again.</summary>
    [Fact]
    public async Task Files_of_other_encodings_and_breaks_count_as_their_diffs_and_those_without_lines_not_at_all_each_once_for_its_contents()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string tree = TestFolders.Create("lines-kinds-");
        try
        {
            Put(".gitattributes", "told.txt -diff\nstored.txt filter=gone\nwide.txt working-tree-encoding=UTF-16LE-BOM eol=crlf\n*.id ident\n");
            Put("told.txt", "a\n");
            Put("stored.txt", "a\n");
            Put("breaks.txt", "a\nb\n");
            Put("end.txt", "a\nb\n");
            Put("made.id", "$Id$\nb\n");
            File.WriteAllBytes(Path.Combine(tree, "utf16.txt"), [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("a\nb\n")]);
            File.WriteAllBytes(Path.Combine(tree, "wide.txt"), [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("a\r\nb\r\n")]);
            TestGit.Init(tree);
            Put("told.txt", "b\n");
            Put("stored.txt", "b\n");
            Put("breaks.txt", "a\r\nb\r\nc\r\n");
            Put("end.txt", "a\nb");
            // As git checks it out, its $Id$ expanded.
            File.Delete(Path.Combine(tree, "made.id"));
            TestGit.Run(tree, "checkout", "--", "made.id");
            File.AppendAllText(Path.Combine(tree, "made.id"), "c\n");
            File.WriteAllBytes(Path.Combine(tree, "utf16.txt"), [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("a\nB\nc\n")]);
            File.WriteAllBytes(Path.Combine(tree, "wide.txt"), [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("a\r\nb\r\nc\r\n")]);
            string[] names = ["told.txt", "stored.txt", "breaks.txt", "end.txt", "made.id", "utf16.txt", "wide.txt"];
            foreach (string name in names)
            {
                // Long enough ago that the file's stamp tells it from any write to come.
                File.SetLastWriteTimeUtc(Path.Combine(tree, name), DateTime.UtcNow.AddMinutes(-5));
            }

            Git git = (await Passenger.Vcs.Git.OpenAsync(tree, cancel)).Tree!;
            string? head = (await git.StatusAsync()).Head;
            FileVersions[] files = [.. names.Select(n => new FileVersions(FileVersions.Head, Path.Combine(tree, n), FileVersions.WorkingTree, Path.Combine(tree, n)))];
            ConcurrentDictionary<FileVersions, LinesCounted> counted = [];
            await git.CountLinesAsync(head, files, counted, new Dictionary<string, OpenText>(), () => { }, cancel);
            LinesChanged?[] expected = [null, null, new(1, 0), new(0, 0), new(1, 0), new(2, 1), new(1, 0)];
            Assert.Equal(names.Zip(expected).Select(e => $"{e.First} {e.Second}"), files.Zip(names).Select(f => $"{f.Second} {counted[f.First].Lines}"));

            Dictionary<FileVersions, LinesCounted> before = new(counted);
            Put("end.txt", "z\n");
            await git.CountLinesAsync(head, files, counted, new Dictionary<string, OpenText>(), () => { }, cancel);
            Assert.Equal(new LinesChanged(1, 2), counted[files[3]].Lines);
            string[] again = [.. files.Zip(names).Where(f => !ReferenceEquals(before[f.First], counted[f.First])).Select(f => f.Second)];
            Assert.True(again.SequenceEqual(["end.txt"]), $"One file was written, and {string.Join(", ", again)} were counted again");
        }
        finally
        {
            TestFolders.Delete(tree);
        }

        void Put(string name, string text) => File.WriteAllText(Path.Combine(tree, name), text);
    }

    /// <summary>What a key typed in an open file costs the window's thread stays what it is however many other files changed.</summary>
    [AvaloniaFact]
    public void A_file_typed_in_costs_the_same_among_two_thousand_changed_files_as_among_twenty()
    {
        long few = Typed(20);
        long many = Typed(2_000);
        TestContext.Current.TestOutputHelper?.WriteLine($"A file's lines counted again as it was typed in allocated {few:N0} bytes among 20 changed files, {many:N0} among 2,000");
        Assert.True(many < few + (2_000 * 16), $"A file typed in allocated {many:N0} bytes among 2,000 changed files, {few:N0} among 20: the others were looked at again");

        static long Typed(int files)
        {
            string tree = TestFolders.Create("lines-many-");
            try
            {
                File.WriteAllText(Path.Combine(tree, "Shop.cs"), "a\n");
                TestGit.Init(tree);
                File.WriteAllText(Path.Combine(tree, "Shop.cs"), "b\n");
                for (int i = 0; i < files; i++)
                {
                    File.WriteAllText(Path.Combine(tree, $"New{i:D4}.txt"), "new\n");
                }
                MainWindow window = Ui.OpenFolder(tree, languageServer: false);
                window.OpenFile(Path.Combine(tree, "Shop.cs"));
                window.Perform(AppActions.Commit);
                CommitView commit = window.CommitView;
                Ui.Landed(() => Group(commit, "Changes").Lines == new LinesChanged(1, 1), "Shop.cs counted");
                string path = Path.Combine(tree, "Shop.cs");
                long least = long.MaxValue;
                for (int round = 0; round < 4; round++)
                {
                    TextSnapshot text = TextSnapshot.From(string.Concat(Enumerable.Repeat("c\n", round + 2)));
                    FileDiff diff = FileDiff.Compare("a\n", text);
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    window.Vcs.Lines.Edit(path, text, diff);
                    least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                    Assert.Equal(new LinesChanged(round + 2, 1), Row(commit, "Shop.cs").Lines);
                }
                window.Close();
                return least;
            }
            finally
            {
                TestFolders.Delete(tree);
            }
        }
    }

    private MainWindow Open() => Ui.OpenFolder(folder, languageServer: false);

    /// <summary>The Commit window shown with its files' lines counted.</summary>
    private static CommitView Counted(MainWindow window)
    {
        window.Perform(AppActions.Commit);
        CommitView commit = window.CommitView;
        Ui.Landed(() => commit.Rows.OfType<CommitGroup>().Any(g => g.Name == "Changes" && g.Lines is not null), "the changed files listed, their lines counted");
        return commit;
    }

    private static CommitGroup Group(CommitView commit, string name) => commit.Rows.OfType<CommitGroup>().Single(g => g.Name == name);

    private static CommitRow Row(CommitView commit, string name) => commit.Rows.OfType<CommitGroup>().SelectMany(g => g.Rows).Single(r => r.Change.Name == name);

    /// <summary>The lines a row of a list shows; null where it shows none.</summary>
    private static LinesText? Said(Control view, object row)
    {
        ListBox list = view as ListBox ?? view.GetVisualDescendants().OfType<ListBox>().First();
        return Ui.Row(list, row).GetVisualDescendants().OfType<LinesText>().SingleOrDefault(l => l.IsEffectivelyVisible);
    }

    private static LinesText? InBar(DiffView view) => view.GetVisualDescendants().OfType<LinesText>().SingleOrDefault(l => l.IsEffectivelyVisible);

    private void Write(string name, string text) => TestFolders.Write(folder, name, text);

    private string Git(params string[] arguments) => TestGit.Run(folder, arguments);
}
