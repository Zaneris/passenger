using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.Tests;

/// <summary>The Git log over histories of hundreds and thousands of commits with merges, tags and names in other
/// scripts: each commit listed as git has it, read without a copy of git's output on the UI thread, and its graph drawn
/// with pens its theme made once.</summary>
public sealed class GitLogTests : IDisposable
{
    private readonly List<string> folders = [];

    public void Dispose()
    {
        foreach (string folder in folders)
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>The Git log as one flow, each step the check one test made in an instance of its own: two thousand
    /// commits read with no copy of git's output on the window's thread, each lane's line running unbroken to the
    /// commit it joins with every row's author and date lined up, a line too long to follow cut short in arrows that lead
    /// to its other end, a merge's subject muted and HEAD's dot ringed, a merge commit listing the merged branch's files, each opening its diff against the first parent,
    /// and a wheel step down the log costing what it does down a short one.</summary>
    [AvaloniaFact]
    public void The_log_reads_thousands_of_commits_cheaply_and_draws_each_lane_unbroken_to_its_commit()
    {
        Flow.StepApart<GitLogTests>("reading two thousand commits into the log makes no copy of gits output on the ui thread", t => t.Reading_two_thousand_commits_into_the_log_makes_no_copy_of_gits_output_on_the_ui_thread());
        Flow.StepApart<GitLogTests>("each lanes line runs unbroken to the commit it joins and every rows author and date line up", t => t.Each_lanes_line_runs_unbroken_to_the_commit_it_joins_and_every_rows_author_and_date_line_up());
        Flow.StepApart<GitLogTests>("a line too long to follow is cut short in arrows that lead to its other end", t => t.A_line_too_long_to_follow_is_cut_short_in_arrows_that_lead_to_its_other_end());
        Flow.StepApart<GitLogTests>(
            "subjects line up beside narrow graphs and stay put as a wide merge scrolls away",
            t => t.Subjects_line_up_beside_narrow_graphs_and_stay_put_as_a_wide_merge_scrolls_away());
        Flow.StepApart<GitLogTests>(
            "authors and dates stay put as the widest values scroll away",
            t => t.Authors_and_dates_stay_put_as_the_widest_values_scroll_away());
        Flow.StepApart<GitLogTests>(
            "a rows columns give way as columns the author first then each subject to its least then each label to its own",
            t => t.A_rows_columns_give_way_as_columns_the_author_first_then_each_subject_to_its_least_then_each_label_to_its_own());
        Flow.StepApart<GitLogTests>(
            "long and short lines meet at their Git parents and a narrow log keeps every arrow in reach",
            t => t.Long_and_short_lines_meet_at_their_Git_parents_and_a_narrow_log_keeps_every_arrow_in_reach());
        Flow.StepApart<GitLogTests>(
            "the last row leads to its own parent beside the arrow from the row above",
            t => t.The_last_row_leads_to_its_own_parent_beside_the_arrow_from_the_row_above());
        Flow.StepApart<GitLogTests>("heads branch stays named in cubicles narrow log its subject giving way first", t => t.Heads_branch_stays_named_in_Cubicles_narrow_log_its_subject_giving_way_first());
        Flow.StepApart<GitLogTests>("a merges subject is muted and heads dot is ringed", t => t.A_merges_subject_is_muted_and_heads_dot_is_ringed());
        Flow.StepApart<GitLogTests>("a merge commit lists the merged branchs files each opening its diff against the first parent", t => t.A_merge_commit_lists_the_merged_branchs_files_each_opening_its_diff_against_the_first_parent());
        Flow.StepApart<GitLogTests>("a scroll step down two thousand commits hands the rows other commits never making one again", t => t.A_scroll_step_down_two_thousand_commits_hands_the_rows_other_commits_never_making_one_again());
    }

    /// <summary>Reading the log again over 2,000 commits allocates on the UI thread less than a copy of git's output for
    /// the 1,900 more than over 100 would take as text, the least of three reads each; every commit is listed as git has
    /// it.</summary>
    private void Reading_two_thousand_commits_into_the_log_makes_no_copy_of_gits_output_on_the_ui_thread()
    {
        (long few, int fewText) = Read(100);
        (long many, int manyText) = Read(2000);
        long text = (manyText - fewText) * (long)sizeof(char);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Reading the log allocated {few / 1024:N0} KB on the UI thread over 100 commits, {many / 1024:N0} KB over 2,000; git's output for the 1,900 more is {text / 1024:N0} KB as text");
        Assert.True(many - few < text,
            $"Reading 1,900 commits more into the log allocated {(many - few) / 1024:N0} KB more on the UI thread, where git's output for them is {text / 1024:N0} KB as text: the window's thread made a copy of it");

        (long Least, int Text) Read(int commits)
        {
            string root = Repository(commits);
            MainWindow window = Ui.OpenFolder(root, languageServer: false, width: 1300, height: 900);
            window.Perform(AppActions.ShowGit);
            GitLogView log = window.GitLog;
            Ui.Landed(() => log.Rows.Count == commits, $"the log's {commits} commits");
            string output = TestGit.Run(root, "log", "--date-order", "--format=%H%x1f%P%x1f%an%x1f%ae%x1f%at%x1f%D%x1f%s%x1e", "--branches", "--tags", "HEAD", "--");
            Listed(output, log);
            long least = long.MaxValue;
            for (int read = 0; read < 3; read++)
            {
                Ui.Settle();
                long before = GC.GetAllocatedBytesForCurrentThread();
                Task loading = log.LoadAsync();
                Ui.Landed(() => loading.IsCompleted, "the log read again");
                Ui.Settle();
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            Listed(output, log);
            window.Close();
            return (least, output.Length);
        }
    }

    /// <summary>Over a merged branch and one not merged, each lane's line runs on unbroken from row to row, in its own lane
    /// until the row of the commit it waits for, and every row's author and date stand at one place, however many lanes
    /// its part of the graph crosses.</summary>
    private void Each_lanes_line_runs_unbroken_to_the_commit_it_joins_and_every_rows_author_and_date_line_up()
    {
        string root = PathNames.Canonical(TestFolders.Create("gitlanes-"));
        folders.Add(root);
        File.WriteAllText(Path.Combine(root, "Notes.txt"), "base\n");
        TestGit.Init(root);
        void Commit(string text, string message)
        {
            File.WriteAllText(Path.Combine(root, "Notes.txt"), text);
            // A week and more before, so each row's date is written whole, as long as a date gets.
            TestGit.Run(root, "commit", "-q", "-am", message, "--date", "2026-01-15T10:00:00");
        }
        TestGit.Run(root, "switch", "-q", "-c", "feature");
        Commit("feature\n", "On feature");
        TestGit.Run(root, "switch", "-q", "main");
        File.WriteAllText(Path.Combine(root, "Other.txt"), "main\n");
        TestGit.Run(root, "add", "Other.txt");
        TestGit.Run(root, "commit", "-q", "-m", "On main");
        TestGit.Run(root, "merge", "-q", "--no-edit", "feature");
        TestGit.Run(root, "switch", "-q", "-c", "topic");
        Commit("topic\n", "On topic");
        TestGit.Run(root, "switch", "-q", "main");
        Commit("main again\n", "Main again");
        TestGit.Run(root, "branch", "another-name-for-the-same-commit");
        TestGit.Run(root, "tag", "release");
        MainWindow window = Ui.OpenFolder(root, languageServer: false, width: 1300, height: 900);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Count == 6, "the log's six commits");
        Assert.True(log.Rows.Count(r => r.Width > 1) >= 3, $"The history laid out {log.Rows.Count(r => r.Width > 1)} rows in two lanes, where its branches make three or more");
        ListBox list = CommitList(log);
        Ui.Settle();
        Control[] rows = [.. log.Rows.Select(r => list.GetRealizedContainers().Single(c => ReferenceEquals(c.DataContext, r)))];

        List<string> broken = [];
        for (int i = 0; i + 1 < rows.Length; i++)
        {
            Control upper = Graph(rows[i]);
            Control lower = Graph(rows[i + 1]);
            for (int lane = 0; lane < log.Rows[i].Below.Count; lane++)
            {
                if (log.Rows[i].Below[lane] is null)
                {
                    continue;
                }
                Point[] at = [Place(upper, lane, upper.Bounds.Height - 0.5), Place(lower, lane, 0.5), Place(upper, -1, upper.Bounds.Height - 0.5), Place(lower, -1, 0.5)];
                Color[] seen = Ui.Pixels(window, at);
                if (seen[0] == seen[2] || seen[1] == seen[3])
                {
                    broken.Add($"lane {lane} between '{log.Rows[i].Commit.Subject}' ({(seen[0] == seen[2] ? "not drawn at its foot" : "drawn")}) and "
                        + $"'{log.Rows[i + 1].Commit.Subject}' ({(seen[1] == seen[3] ? "not drawn at its head" : "drawn")})");
                }
            }
        }
        Assert.True(broken.Count == 0, $"The graph's lines break where one row meets the next: {string.Join("; ", broken)}");

        TextBlock[] cells = [.. rows
            .SelectMany(row => row.GetVisualDescendants())
            .OfType<TextBlock>()];
        TextBlock title = cells.Single(t => t.Text == "Main again");
        TextBlock branch = cells.Single(t => t.Text == "main");
        Assert.True(Left(title) + title.Bounds.Width <= Left(branch),
            $"The branch's label begins at {Left(branch)}, inside the subject ending at {Left(title) + title.Bounds.Width}: the label stands over the words it follows");
        Assert.True(cells.Any(t => t.Text == "+2"),
            "No \"+2\" stands beside main's label, where the commit's other branch and tag are told only in its tip");

        double[] authors = [.. rows.Select(row => Left(Cells(row).First()))];
        double[] dates = [.. rows.Select(row => Left(Cells(row).Last()))];
        Assert.True(authors.Distinct().Count() == 1 && dates.Distinct().Count() == 1,
            $"The rows' authors stand at [{string.Join(", ", authors)}] and their dates at [{string.Join(", ", dates)}], where each column stands at one place");

        // In the smallest window the subject gives way, never the date or the author.
        window.Width = MainWindow.SmallestWidth;
        Ui.Settle();
        string[] cut = [.. rows.SelectMany(Cells).Where(cell => cell.TextLayout.TextLines.Any(line => line.HasCollapsed)).Select(cell => cell.Text ?? string.Empty)];
        Assert.True(cut.Length == 0, $"In the smallest window the log cut [{string.Join("; ", cut)}], where a row's subject gives way and its author and date stay whole");
        window.Close();

        // A lane's middle in a row's part of the graph, or (lane -1) a place right of every lane, where only its ground is.
        Point Place(Control graph, int lane, double y) =>
            graph.TranslatePoint(new Point(lane < 0 ? graph.Bounds.Width - 2 : 10 + (lane * 12), y), window)!.Value;

        // Where a cell begins in the list.
        double Left(Control cell) => cell.TranslatePoint(default, list)!.Value.X;
    }

    /// <summary>Over five branches each merged long after its one commit, the graph is as wide as the lines near each row,
    /// never one lane for each merged branch: a line to a parent far below is cut short in an arrow under the merge and
    /// one over the parent, each arrow's tip naming the commit at its other end and its click choosing that commit.</summary>
    private void A_line_too_long_to_follow_is_cut_short_in_arrows_that_lead_to_its_other_end()
    {
        const int Branches = 5;
        string root = MergedLate(Branches, 40);
        MainWindow window = Ui.OpenFolder(root, languageServer: false, width: 1300, height: 900);
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Count == 1 + 40 + (Branches * 3), "the log's commits");
        GraphRow widest = log.Rows.MaxBy(r => r.Width)!;
        Assert.True(widest.Width <= 3,
            $"The graph is {widest.Width} lanes wide at '{widest.Commit.Subject}', where a line too long to follow takes no lane between its ends: each merged branch held one open the whole way down");

        GraphRow merge = log.Rows.First(r => r.Commit.Subject == "Merge side 1");
        GraphRow side = log.Rows.First(r => r.Commit.Subject == "Side 1");
        int under = IndexOf(merge) + 1;
        int over = IndexOf(side) - 1;
        Assert.True(log.Rows[under].Arrows.Any(a => a.Down && a.To == side.Commit.Hash) && log.Rows[over].Arrows.Any(a => !a.Down && a.To == merge.Commit.Hash),
            $"The line from '{merge.Commit.Subject}' to '{side.Commit.Subject}', {over - under + 1} rows long, is cut short in arrows "
            + $"[{string.Join("; ", log.Rows[under].Arrows)}] under the merge and [{string.Join("; ", log.Rows[over].Arrows)}] over its parent, where each leads to the other end");

        // Two branches reuse a lane under successive merges. Their lines must still look distinct.
        Ui.Settle();
        ListBox list = CommitList(log);
        Point[] shafts = [.. list.GetRealizedContainers()
            .Where(c => c.DataContext is GraphRow r && r.Arrows.Any(a => a.Down))
            .Take(2)
            .Select(c =>
            {
                GraphArrow arrow = ((GraphRow)c.DataContext!).Arrows.Single(a => a.Down);
                return Graph(c).TranslatePoint(new Point(10 + (arrow.Lane * 12), 2), window)!.Value;
            })];
        Color[] colours = Ui.Pixels(window, shafts);
        Assert.True(colours[0] != colours[1],
            $"Two branches' arrows in one lane under successive merges are both drawn {colours[0]}: a person cannot tell the lines apart");

        int downColour = log.Rows[under].Arrows.Single(a => a.To == side.Commit.Hash).Colour;
        int upColour = log.Rows[over].Arrows.Single(a => a.To == merge.Commit.Hash).Colour;
        Assert.True(downColour == upColour,
            $"The arrow under the merge is colour {downColour} and the one over its parent {upColour}: the two ends of one line do not match");
        Follow(log, under, side.Commit.Hash, side.Commit.Subject);
        Follow(log, over, merge.Commit.Hash, merge.Commit.Subject);

        // Go to the Line's Other End follows the merge's line from its row, and back from the side commit's, one of its lines.
        log.Select(merge.Commit);
        Ui.Settle();
        Assert.True(log.OtherEnds.SequenceEqual([side.Commit.Hash]),
            $"The merge's lines cut short lead to [{string.Join(", ", log.OtherEnds)}], where only its line to {side.Commit.Subject} is cut, so the action leads nowhere else");
        Assert.True(window.Perform(AppActions.GitLogOtherEnd), $"Go to the Line's Other End was refused on the merge: {window.Status}");
        Ui.Landed(() => log.Selected?.Hash == side.Commit.Hash, "the side commit chosen by Go to the Line's Other End from the merge");
        Assert.True(log.OtherEnds.Contains(merge.Commit.Hash), $"From {side.Commit.Subject} the lines cut short lead to [{string.Join(", ", log.OtherEnds)}], not back to the merge");
        Assert.True(window.Perform(AppActions.GitLogOtherEnd), $"Go to the Line's Other End was refused on {side.Commit.Subject}: {window.Status}");
        if (log.OtherEnds.Count > 1)
        {
            ChoicePopup ends = Assert.IsType<ChoicePopup>(window.Popup);
            Assert.True(ends.Rows.Count == log.OtherEnds.Count, $"The popup offers {ends.Rows.Count} of the {log.OtherEnds.Count} commits at the other ends of the lines");
            window.KeyTextInput(merge.Commit.Subject);
            Ui.Settle();
            Ui.Press(window, "ENTER");
        }
        Ui.Landed(() => log.Selected?.Hash == merge.Commit.Hash, "the merge chosen again by Go to the Line's Other End from its side commit");
        Assert.True(FollowWhyNot() is null, $"The merge's menu greys Go to the Line's Other End: {FollowWhyNot()}");
        log.Select(log.Rows.First(r => r.Commit.Subject == "Main 20").Commit);
        Ui.Settle();
        Assert.True(!window.Perform(AppActions.GitLogOtherEnd) && log.Selected?.Subject == "Main 20",
            $"Go to the Line's Other End ran on 'Main 20', whose lines are all drawn whole, and chose '{log.Selected?.Subject}'");
        Assert.True(FollowWhyNot() == Refusals.NoLineCutShort.Shown,
            $"On 'Main 20' the menu's Go to the Line's Other End says '{FollowWhyNot()}', where it is offered greyed saying why, as Cherry-Pick is");

        // The row under the merge carries its arrow only while the merge is shown, and its graph keeps the one lane it needs.
        log.FilterText = log.Rows[under].Commit.Hash;
        Ui.Landed(() => log.Rows.Count == 1, "the commit under the merge alone");
        GraphRow alone = log.Rows[0];
        Assert.True(alone.Arrows.Count == 0 && alone.ParentLanes.Count == 0 && alone.Width == 1,
            $"The commit listed alone by the filter draws {alone.Arrows.Count} arrows and {alone.ParentLanes.Count} lines to parents across {alone.Width} lanes, "
            + "which lead to commits the filter hid");
        Ui.Settle();
        double kept = Graph(list.GetRealizedContainers().Single()).Bounds.Width;
        Assert.True(kept < 10 + 12 + 14,
            $"The one commit the filter lists keeps a graph {kept} wide, the lanes the whole log's rows need, so its subject stands far from its one lane");

        log.FilterText = "side";
        Ui.Landed(() => log.Rows.Count == Branches * 3, "the side commits, merges and commits after them");
        GraphRow filtered = log.Rows.Single(r => r.Commit.Hash == merge.Commit.Hash);
        Assert.True(filtered.ParentLanes.Count == 1 && filtered.Below[filtered.ParentLanes[0]]?.Hash == side.Commit.Hash && filtered.Commit.Parents.Count == 2,
            $"Filtered to the side commits, the merge joins lanes [{string.Join(", ", filtered.ParentLanes)}] of its {filtered.Commit.Parents.Count} parents, "
            + "where it joins only the listed side commit and keeps both parents in its details");

        log.FilterText = merge.Commit.Author;
        Ui.Landed(() => log.Rows.Count == 1 + 40 + (Branches * 3), "every commit by the same author");
        Follow(log, under, side.Commit.Hash, side.Commit.Subject);
        Assert.True(log.FilterText == merge.Commit.Author, $"Following an arrow changed the filter to '{log.FilterText}', losing what the person typed");

        // The comparison omits side 1 but keeps side 2 and its merge.
        GitLogView compared = window.GitWindow.ShowCompare(
            new LogRange("refs/heads/side1", "side1", "refs/heads/main", "main"),
            new LogRange("refs/heads/main", "main", "refs/heads/side1", "side1"));
        Ui.Landed(() => compared.Rows.Count == log.Rows.Count - 2, "main without side 1 and its base");
        string second = log.Rows.Single(r => r.Commit.Subject == "Side 2").Commit.Hash;
        IEnumerable<GraphArrow> arrows = compared.Rows.SelectMany(row => row.Arrows);
        Assert.True(!arrows.Any(arrow => arrow.To == side.Commit.Hash) && arrows.Any(arrow => arrow.To == second),
            $"The comparison's arrows lead to [{string.Join(", ", arrows.Select(a => a.To[..7]))}]: one to side 1, which it leaves out, or none to side 2, which it lists");
        window.Close();

        int IndexOf(GraphRow row) => log.Rows.ToList().IndexOf(row);

        // Why the commits' menu greys Go to the Line's Other End on the commit chosen, as its tip says; null where it runs.
        string? FollowWhyNot()
        {
            list.RaiseEvent(new Avalonia.Input.ContextRequestedEventArgs());
            Ui.Settle();
            ContextMenu menu = list.ContextMenu!;
            MenuItem follow = menu.Items.OfType<MenuItem>().Single(i => MenuChoice.NameOf(i) == ActionTitles.GitLogOtherEnd.Shown);
            string? why = follow.IsEnabled ? null : Ui.WordsOf(follow, ToolTip.TipProperty);
            menu.Close();
            Ui.Settle();
            return why;
        }
    }

    private void Subjects_line_up_beside_narrow_graphs_and_stay_put_as_a_wide_merge_scrolls_away()
    {
        string root = MergedLate(5, 40, later: 2);
        // Keep the five-way merge at the top without moving the checked-out branch.
        string wide = TestGit.Run(
            root,
            "commit-tree",
            "HEAD^{tree}",
            "-p", "HEAD",
            "-p", "side1",
            "-p", "side2",
            "-p", "side3",
            "-p", "side4",
            "-m", "Wide merge");
        TestGit.Run(root, "tag", "wide", wide.Trim());

        MainWindow window = Ui.OpenFolder(root, languageServer: false, width: 1300, height: 900);
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.FirstOrDefault()?.Commit.Subject == "Wide merge", "the five-way merge");
        ListBox list = CommitList(log);
        list.ScrollIntoView(0);
        Ui.Settle();

        double left = SubjectLeft("Merge side 5");
        Assert.True(left < SubjectLeft("Wide merge") && left == SubjectLeft("Later 0"),
            $"Subjects begin at {left} beside a narrow graph, {SubjectLeft("Wide merge")} beside the five-way merge and {SubjectLeft("Later 0")} further down: "
            + "a narrow graph's subjects move with the widest merge, or do not line up");

        ScrollViewer scroll = list.GetVisualDescendants().OfType<ScrollViewer>().First();
        double height = Graph(list.GetRealizedContainers().First()).Bounds.Height;
        scroll.Offset = new Vector(0, 3 * height);
        Ui.Settle();
        Assert.True(SubjectLeft("Merge side 5") == left,
            $"With the wide merge scrolled away, 'Merge side 5' begins at {SubjectLeft("Merge side 5")}, not {left}: the subjects jump as the log scrolls");
        window.Close();

        double SubjectLeft(string subject) => list.GetVisualDescendants()
            .OfType<TextBlock>()
            .Single(t => t.Text == subject)
            .TranslatePoint(default, list)!.Value.X;
    }

    private void Authors_and_dates_stay_put_as_the_widest_values_scroll_away()
    {
        string root = PathNames.Canonical(TestFolders.Create("gitlog-columns-"));
        folders.Add(root);
        TestGit.Run(root, "init", "-q", "-b", "main");

        // The oldest commit has both the longest name and a date with wider digits in the window font.
        StringBuilder stream = new();
        for (int i = 1; i <= 40; i++)
        {
            string author = i == 1 ? "Alexander Robertson" : "Maya Chen";
            DateTimeOffset when = i == 1
                ? new DateTime(2025, 12, 8, 20, 8, 0, DateTimeKind.Local)
                : new DateTime(2025, 12, 1, 11, 11, 0, DateTimeKind.Local);
            stream.Append("commit refs/heads/main\n");
            stream.Append(
                CultureInfo.InvariantCulture,
                $"committer {author} <test@passenger.invalid> {when.ToUnixTimeSeconds()} +0000\n");
            stream.Append(CultureInfo.InvariantCulture, $"data 2\n{i:00}\n\n");
        }
        TestGit.Feed(root, stream.ToString(), "fast-import", "--quiet");

        MainWindow window = Ui.OpenFolder(
            root,
            languageServer: false,
            width: 1640,
            height: 900);
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Count == 40, "the log's forty commits");
        ListBox list = CommitList(log);
        Ui.Settle();

        (double Author, double Date) before = Positions(log.Rows[1]);

        list.ScrollIntoView(log.Rows.Count - 1);
        Ui.Settle();
        Assert.True(list.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Alexander Robertson"),
            "The oldest commit's long author, Alexander Robertson, is not shown whole at the log's foot, where the author column is wide enough for it");
        Assert.True(Positions(log.Rows[^2]) == before,
            $"At the log's foot the author and date begin at {Positions(log.Rows[^2])}, not {before}: the columns move as the longest name scrolls into view");

        list.ScrollIntoView(0);
        Ui.Settle();
        Assert.True(Positions(log.Rows[1]) == before,
            $"Back at the top the author and date begin at {Positions(log.Rows[1])}, not {before}: the columns move as the longest name scrolls out of view");
        window.Close();

        (double Author, double Date) Positions(GraphRow watched)
        {
            Control row = list.GetRealizedContainers()
                .Single(c => ReferenceEquals(c.DataContext, watched));
            TextBlock[] cells = [.. Cells(row)];
            return (Left(cells[0]), Left(cells[1]));
        }

        double Left(TextBlock cell)
        {
            Assert.True(cell.Bounds.Width > 0, $"'{cell.Text}' takes no room in its row, so its column cannot be placed");
            return cell.TranslatePoint(default, list)!.Value.X;
        }
    }

    /// <summary>As the window narrows, the author column goes on every row together, shown only where every row keeps its
    /// subject up to a readable least beside its label at its least, so a wider log never shows a row more cut than a
    /// narrower one, from 1280 beside a long author and +N, with one remote and with two; then subjects narrow to that readable
    /// least, labels to theirs (a name of seven letters whole, a longer one its end), and only then subjects further, every
    /// label reading apart from the others; and the log read again lays it out alike.</summary>
    private void A_rows_columns_give_way_as_columns_the_author_first_then_each_subject_to_its_least_then_each_label_to_its_own()
    {
        string root = LongNames();
        MainWindow window = Ui.OpenFolder(root, languageServer: false, width: 1400, height: 900);
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Count == 12, "the twelve commits");
        ListBox list = CommitList(log);
        bool authorsBefore = false;
        for (int width = (int)MainWindow.SmallestWidth; width <= 1400; width += 40)
        {
            window.Width = width;
            Ui.Settle();
            (ShrinkingRow Line, GraphRow Row)[] lines = Lines();
            bool[] authors = [.. lines.Select(l => l.Line.Children[3].IsVisible).Distinct()];
            Assert.True(authors.Length == 1, $"At {width} wide some rows show their author and some do not: the author column goes row by row");
            Assert.True(authors[0] || !authorsBefore, $"At {width} wide the author column went, which showed {width - 40} wide: a wider log shows less");
            Assert.True(authors[0] || width < 1280,
                $"At {width} wide the author column is gone beside Margaret Hamilton's name and the labels' +N, where it showed from 1280 before remotes' labels were marked");
            authorsBefore = authors[0];
            foreach ((ShrinkingRow line, GraphRow row) in lines)
            {
                TextBlock subject = line.Children[1].GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == row.Commit.Subject);
                double room = line.Children[1].Bounds.Width;
                ShrinkingRow tags = (ShrinkingRow)line.Children[2];
                Border labelled = (Border)tags.Children[0];
                RefWords label = (RefWords)Tags.WordsOf(labelled);
                string name = label.Drawn.Words ?? string.Empty;
                bool gone = tags.IsVisible && ShrinkingRow.HasGone(tags);
                Control more = tags.Children[1];
                double given = tags.Bounds.Width - (more.IsVisible ? more.Bounds.Width + tags.Spacing : 0);
                double lacking = tags.IsVisible && !gone ? WidthOf(label, name) - label.TextLayout.TextLines[0].Width : 0;
                // A label longer than the most a label takes is cut at that most, however wide the log.
                bool narrowed = tags.IsVisible && !gone && Shown(label) != name && tags.Bounds.Width + lacking < tags.MaxWidth - 0.5;
                bool atLeast = !tags.IsVisible || gone || given <= ShrinkingRow.GetLeast(labelled) + 0.5 || Shown(label) == name;
                Assert.True(!authors[0] || (!gone && (!Cut(subject) || room >= 159)),
                    $"At {width} wide '{row.Commit.Subject}' shows its author beside a subject {room} wide and a label given {given} (gone: {gone}), "
                    + "where the author shows only beside every label and every subject at a readable least");
                Assert.True(!narrowed || room - 160 < lacking + 1,
                    $"At {width} wide the label '{name}' is cut, {lacking} short, while its subject keeps {room}, where the subject narrows to its readable least first");
                Assert.True(!Cut(subject) || room >= 159 || atLeast,
                    $"At {width} wide '{row.Commit.Subject}' is cut to {room} beside its label at {given}, above its least {ShrinkingRow.GetLeast(labelled)}: "
                    + "a subject goes below its readable least only once its label is at its own");
                Assert.True(!gone || room <= 49, $"At {width} wide the label '{label.Text}' went while its subject keeps {room}, where the subject narrows to its least first");
                Assert.True(name is not ("work" or "develop" or "tiles" or "glyphs") || gone || !Cut(label),
                    $"At {width} wide the label '{name}' is cut, where a label's least keeps a name of seven letters whole beside its +N");
            }
            AssertLabelsReadApart(width, authors[0]);

            // Read again, by Refresh or a filter cleared, the log lays its columns out as it first did.
            string first = Columns();
            int reads = log.Loads;
            Assert.True(window.Perform(AppActions.GitLogRefresh), $"Refresh Git Log was refused: {window.Status}");
            Ui.Landed(() => log.Loads > reads && log.Rows.Count == 12, "the log read again");
            Ui.Settle();
            Assert.True(Columns() == first, $"At {width} wide the log read again by Refresh lays its columns out as\n{Columns()}\nwhere it first did\n{first}");
            log.FilterText = "Publish";
            Ui.Settle();
            log.FilterText = string.Empty;
            Ui.Settle();
            Assert.True(Columns() == first, $"At {width} wide the log with its filter cleared lays its columns out as\n{Columns()}\nwhere it first did\n{first}");
        }

        // A second remote, with branches of the first's names, a long one too.
        TestGit.Run(root, "remote", "add", "origin", "https://example.invalid/tiles.git");
        TestGit.Run(root, "remote", "add", "upstream", "https://example.invalid/upstream.git");
        TestGit.Run(root, "update-ref", "refs/remotes/upstream/glyphs", "main~4");
        TestGit.Run(root, "update-ref", "refs/remotes/upstream/csbugs060-3075", "main~7");
        ReadAgain("the log read again with its two remotes");
        Assert.True(log.Branches?.Remotes.Count == 2, $"The log's remotes are {log.Branches?.Remotes.Count}, not origin and upstream");
        for (int width = (int)MainWindow.SmallestWidth; width <= 1600; width += 40)
        {
            window.Width = width;
            Ui.Settle();
            bool author = Lines().All(l => l.Line.Children[3].IsVisible);
            Assert.True(author || width < 1280, $"At {width} wide the author column is gone with two remotes, where it shows from 1280");
            AssertLabelsReadApart(width, author, "o/", "u/");
        }

        // Remotes of one initial keep as much of their names as tells them apart, the author still from 1280.
        TestGit.Run(root, "remote", "add", "octo", "https://example.invalid/octo.git");
        TestGit.Run(root, "update-ref", "refs/remotes/octo/glyphs", "main~4");
        TestGit.Run(root, "update-ref", "refs/remotes/octo/tiles", "main~11");
        ReadAgain("the log read again with its three remotes");
        for (int width = (int)MainWindow.SmallestWidth; width <= 1600; width += 40)
        {
            window.Width = width;
            Ui.Settle();
            bool author = Lines().All(l => l.Line.Children[3].IsVisible);
            Assert.True(author || width < 1280, $"At {width} wide the author column is gone with three remotes, where it shows from 1280");
            AssertLabelsReadApart(width, author, "or/", "oc/", "u/");
        }

        // Two of origin's long names ending in one digit (3082, 3092), each with a +N, read apart by their last two, wherever the author then shows.
        TestGit.Run(root, "update-ref", "-d", "refs/remotes/octo/tiles");
        TestGit.Run(root, "update-ref", "refs/remotes/origin/csbugs060-3092", "main~11");
        TestGit.Run(root, "update-ref", "refs/remotes/upstream/release", "main~11");
        ReadAgain("the log read again with two names ending alike");
        for (int width = 1280; width <= 1400; width += 20)
        {
            window.Width = width;
            Ui.Settle();
            AssertLabelsReadApart(width, Lines().All(l => l.Line.Children[3].IsVisible), "or/", "oc/", "u/");
        }
        window.Close();

        (ShrinkingRow Line, GraphRow Row)[] Lines() => [.. list.GetRealizedContainers()
            .Select(c => (c.GetVisualDescendants().OfType<ShrinkingRow>().First(), (GraphRow)c.DataContext!))];

        void ReadAgain(string what)
        {
            int read = log.Loads;
            Assert.True(window.Perform(AppActions.GitLogRefresh), $"Refresh Git Log was refused: {window.Status}");
            Ui.Landed(() => log.Loads > read && log.Rows.Count == 12, what);
            Ui.Settle();
        }

        // What each label draws whole and as it shows, by its ref as git names it, over the log's rows from its foot to its top.
        Dictionary<string, (string Whole, string Says)> Labels(int width)
        {
            Dictionary<string, (string, string)> labels = new(StringComparer.Ordinal);
            foreach (int at in (int[])[log.Rows.Count - 1, 0])
            {
                list.ScrollIntoView(at);
                Ui.Settle();
                foreach ((ShrinkingRow line, GraphRow row) in Lines())
                {
                    ShrinkingRow tags = (ShrinkingRow)line.Children[2];
                    if (!tags.IsVisible || ShrinkingRow.HasGone(tags))
                    {
                        continue;
                    }
                    RefWords label = (RefWords)Tags.WordsOf((Border)tags.Children[0]);
                    labels[label.Text!] = (label.Drawn.Words, Shown(label));
                    // A cut subject ends a letter's room or less from its label, however short the label's form.
                    TextBlock subject = line.Children[1].GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == row.Commit.Subject);
                    double gap = tags.Children[0].TranslatePoint(default, line)!.Value.X - subject.TranslatePoint(new Point(subject.TextLayout.TextLines[0].Width, 0), line)!.Value.X;
                    Assert.True(!Cut(subject) || gap is >= 7.5 and <= 20,
                        $"At {width} wide '{row.Commit.Subject}', cut, ends {gap:0.#} from its label, which reads '{Shown(label)}', where the room a shorter label leaves is the subject's");
                }
            }
            return labels;
        }

        // Each label whole or its end after a cut, a remote's of several after its remote's name or start, and no two alike.
        void AssertLabelsReadApart(int width, bool author, params string[] starts)
        {
            Dictionary<string, (string Whole, string Says)> labels = Labels(width);
            string all = string.Join(", ", labels.Select(l => l.Value.Whole == l.Value.Says ? l.Key : $"{l.Key} as {l.Value.Says}"));
            foreach ((string name, (string whole, string says)) in labels)
            {
                string start = starts.FirstOrDefault(s => whole == name && name.Contains('/', StringComparison.Ordinal) && name.StartsWith(s[..^1], StringComparison.Ordinal)) ?? string.Empty;
                string branch = start.Length > 0 ? whole[(whole.IndexOf('/') + 1)..] : whole;
                bool cut = says.StartsWith(start + "\u2026", StringComparison.Ordinal);
                string end = cut ? says[(start.Length + 1)..] : branch;
                Assert.True(says == whole || (says == start + (cut ? "\u2026" : string.Empty) + end && branch.EndsWith(end, StringComparison.Ordinal)),
                    $"At {width} wide the label '{name}' reads '{says}', where it is cut from its start, after its remote's start where there are several [{all}]");
                Assert.True(!cut || (author ? end.Length >= (start.Length > 2 ? 1 : 2) : branch.Length > 7 && (!branch.StartsWith("csbugs", StringComparison.Ordinal) || end.Length >= 4)),
                    $"At {width} wide{(author ? " beside the author" : "")} the label '{name}' reads '{says}', where its least keeps its end, and without the author a name of seven letters whole [{all}]");
            }
            Assert.True(labels.Values.Select(l => l.Says).Distinct(StringComparer.Ordinal).Count() == labels.Count && labels.Count >= 9,
                $"At {width} wide two refs' labels read alike, or few show: [{all}]");
        }

        // Each row shown: whether its author shows, the author's and its label's widths and where its date begins.
        string Columns() => string.Join("\n", Lines().OrderBy(l => l.Row.Commit.Time).Select(l =>
            $"{l.Row.Commit.Subject}: {l.Line.Children[3].IsVisible} {l.Line.Children[3].Bounds.Width} {Label(l.Line)} {l.Line.Children[4].Bounds.X}"));

        // A row's label's width, 0 where it has none.
        static double Label(ShrinkingRow line) => line.Children[2] is ShrinkingRow { IsVisible: true } tags ? tags.Children[0].Bounds.Width : 0;

        static bool Cut(TextBlock text) => text.TextLayout.TextLines.Any(l => l.HasCollapsed);

        // How wide a label draws words, whole.
        static double WidthOf(TextBlock label, string words)
        {
            using TextLayout laid = new(words, new Typeface(label.FontFamily, label.FontStyle, label.FontWeight, label.FontStretch), label.FontSize, null);
            return laid.Width;
        }

        // What a label's words show, as cut.
        static string Shown(TextBlock text) => string.Concat(text.TextLayout.TextLines.SelectMany(l => l.TextRuns).Select(r => r.Text.ToString()));
    }

    private void Long_and_short_lines_meet_at_their_Git_parents_and_a_narrow_log_keeps_every_arrow_in_reach()
    {
        string root = ManyBranches();
        MainWindow window = Ui.OpenFolder(root, languageServer: false, width: 1400, height: 900);
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Count == 100, "the hundred commits");

        IReadOnlyList<GraphRow> rows = log.Rows;
        CheckConnections(root, rows);

        // The near merge shares the line already running to the base. Returning arrows must not displace it.
        GraphRow basis = rows[^2];
        GraphRow merge = rows[^4];
        GraphRow fan = rows[^3];
        Assert.True(merge.ParentLanes[1] == rows[^5].Lane && basis.Lane == rows[^5].Lane,
            $"The near merge joins lane {merge.ParentLanes[1]} and the base sits in lane {basis.Lane}, not the lane {rows[^5].Lane} already running to it: "
            + "the arrows coming back displaced a line a person was following");
        Assert.True(fan.Arrows.Count == 20, $"The commit twenty lines meet at draws {fan.Arrows.Count} arrows, so some lines lead nowhere");

        ListBox list = CommitList(log);
        Control RowOf(GraphRow row) => list.GetRealizedContainers()
            .Single(c => ReferenceEquals(c.DataContext, row));

        // The six-parent merge fits even in the narrow window. A wider section must not squeeze it.
        GraphRow wideMerge = rows.Single(r => r.Commit.Parents.Count == 6);
        list.ScrollIntoView(wideMerge);
        Ui.Settle();
        double mergeWidth = Graph(RowOf(wideMerge)).Bounds.Width;
        window.Width = MainWindow.SmallestWidth;
        Ui.Settle();
        Assert.True(Graph(RowOf(wideMerge)).Bounds.Width == mergeWidth,
            $"In the smallest window the six-parent merge's graph narrowed from {mergeWidth} to {Graph(RowOf(wideMerge)).Bounds.Width}, squeezed by a wider section");

        list.ScrollIntoView(rows.Count - 1);
        Ui.Settle();
        Control container = RowOf(fan);
        Control graph = Graph(container);
        TextBlock subject = container.GetVisualDescendants()
            .OfType<TextBlock>()
            .Single(t => t.Text == fan.Commit.Subject);
        TextBlock date = container.GetVisualDescendants()
            .OfType<ShrinkingRow>()
            .First()
            .Children[^1]
            .GetVisualDescendants()
            .OfType<TextBlock>()
            .Single();
        Assert.True(subject.Bounds.Width >= 48, $"Beside {fan.Arrows.Count} arrows the subject keeps {subject.Bounds.Width} pixels, fewer than its first letters need");
        Assert.True(date.Bounds.Width > 0 && !date.TextLayout.TextLines.Any(line => line.HasCollapsed),
            $"The date beside {fan.Arrows.Count} arrows was cut to {date.Bounds.Width} pixels.");

        // Locate each arrow by the shaft it actually drew. The first two lanes carry the nearby commits.
        Point Shaft(int x) => graph.TranslatePoint(new Point(x, graph.Bounds.Height - 2), window)!.Value;
        Point[] samples = [.. Enumerable.Range(0, (int)graph.Bounds.Width)
            .Select(Shaft)];
        Color[] pixels = Ui.Pixels(window, samples);
        int[] shafts = [.. Enumerable.Range(1, pixels.Length - 1)
            .Where(x => pixels[x - 1] == pixels[0] && pixels[x] != pixels[0])
            .Skip(2)];
        GraphArrow[] arrows = [.. fan.Arrows.OrderBy(a => a.Lane)];
        Assert.True(shafts.Length == arrows.Length, $"The narrow log draws {shafts.Length} of the {arrows.Length} arrows, so some are out of reach");
        for (int i = 0; i < arrows.Length; i++)
        {
            Ui.Hover(graph, new Point(shafts[i] + 1, graph.Bounds.Height / 2));
            Assert.True(ToolTip.GetTip(graph) is string tip && tip.Contains(GitHashes.Short(arrows[i].To), StringComparison.Ordinal),
                $"The arrow drawn {i + 1}th tells '{ToolTip.GetTip(graph)}', not the commit {GitHashes.Short(arrows[i].To)} its line leads to");
        }
        Ui.Click(graph, new Point(shafts[^1] + 1, graph.Bounds.Height / 2));
        Ui.Landed(() => log.Selected?.Hash == arrows[^1].To, "the outermost arrow's child");
        window.Close();
    }

    /// <summary>Trace each parent reported by Git through the window's rows, including both ends of a cut.</summary>
    private static void CheckConnections(string root, IReadOnlyList<GraphRow> rows)
    {
        string history = TestGit.Run(
            root,
            "log",
            "--branches",
            "--date-order",
            "--format=%H %P");
        string[] records = history.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.True(rows.Count == records.Length, $"The log lists {rows.Count} commits where git lists {records.Length}");
        Dictionary<string, int> index = rows
            .Select((row, i) => (row.Commit.Hash, i))
            .ToDictionary(pair => pair.Hash, pair => pair.i);

        int cuts = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            string[] hashes = records[i].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            GraphRow row = rows[i];
            Assert.True(row.Commit.Hash == hashes[0], $"Row {i} is {row.Commit.Hash}, where git's order has {hashes[0]} there");
            string[] joined = [.. row.ParentLanes.Select(lane => row.Below[lane]!.Hash)];
            Assert.True(joined.SequenceEqual(hashes[1..]),
                $"Row {i}'s dot joins [{string.Join(", ", joined)}], not its parents [{string.Join(", ", hashes[1..])}] in git's order: its lines lead to the wrong commits");
            for (int p = 0; p < row.ParentLanes.Count; p++)
            {
                int lane = row.ParentLanes[p];
                string parent = hashes[p + 1];
                int end = index[parent];
                if (end - i <= 30)
                {
                    for (int next = i + 1; next <= end; next++)
                    {
                        Assert.True(rows[next].Above[lane] is { Cut: false } line && line.Hash == parent,
                            $"Lane {lane} above row {next} is {rows[next].Above[lane]}, where row {i}'s short line to {parent} runs unbroken");
                    }
                    continue;
                }

                cuts++;
                GraphArrow[] downs = [.. rows[i + 1].Arrows.Where(a => a.Down && a.Lane == lane)];
                GraphArrow[] ups = [.. rows[end - 1].Arrows.Where(a => !a.Down && a.To == row.Commit.Hash)];
                Assert.True(downs is [{ } down] && ups is [{ } up] && down.To == parent && rows[end].Above[up.Lane]?.Hash == parent && down.Colour == up.Colour,
                    $"Row {i}'s line to {parent}, {end - i} rows long, is cut in [{string.Join("; ", downs)}] under it and [{string.Join("; ", ups)}] over its parent, "
                    + "where one arrow of one colour at each end leads to the other");
            }
        }
        Assert.True(rows.Sum(r => r.Arrows.Count) == 2 * cuts,
            $"The rows draw {rows.Sum(r => r.Arrows.Count)} arrows for {cuts} lines cut short, where each cut line has one at each end");
    }

    private void The_last_row_leads_to_its_own_parent_beside_the_arrow_from_the_row_above()
    {
        string root = MergedLate(1, 1, later: Git.LogLength - 3);
        MainWindow window = Ui.OpenFolder(root, languageServer: false);
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Count == Git.LogLength, "the first part of the log");

        int last = log.Rows.Count - 1;
        string side = log.Rows[last - 1].Commit.Parents[1];
        string first = log.Rows[last].Commit.Parents[0];
        GraphRow foot = log.Rows[last];
        Assert.True(foot.Arrows.Any(a => a.Down && a.To == side) && foot.Arrows.Any(a => a.Down && a.To == first),
            $"The log's last row draws [{string.Join("; ", foot.Arrows)}], where it leads both to the side commit the row above merged and to its own parent, unread below");

        Follow(log, last, side, GitHashes.Short(side)!);
        Assert.True(log.Selected?.Subject == "Side 1", $"Following the arrow to the side commit chose '{log.Selected?.Subject}', not Side 1, read on to it");
        // Both commits now lead to First. Click the new last row's own arrow.
        Follow(log, log.Rows.Count - 1, first, GitHashes.Short(first)!, fromDot: true);
        Assert.True(log.Selected?.Subject == "First" && log.Rows[^1].Arrows.Count == 0,
            $"Following the last row's own arrow chose '{log.Selected?.Subject}' and left [{string.Join("; ", log.Rows[^1].Arrows)}] at the log's end, "
            + "where it reads on to First, whose row leads nowhere further");
        window.Close();
    }

    /// <summary>The arrow names its destination, by hash alone before it is read, and a click chooses it.</summary>
    private static void Follow(
        GitLogView log,
        int row,
        string hash,
        string name,
        bool fromDot = false)
    {
        ListBox list = CommitList(log);
        list.ScrollIntoView(row);
        Ui.Settle();
        Control graph = Graph(list.GetRealizedContainers()
            .Single(c => ReferenceEquals(c.DataContext, log.Rows[row])));
        GraphArrow arrow = log.Rows[row].Arrows.Single(a => a.To == hash && a.FromDot == fromDot);
        Point at = new(10 + (arrow.Lane * 12), graph.Bounds.Height / 2);
        // The last row also has a diagonal through the sample area from its own dot.
        if (row < log.Rows.Count - 1)
        {
            double behind = arrow.Down ? -2.5 : 2.5;
            TopLevel window = TopLevel.GetTopLevel(list)!;
            Point Sample(double x, double y) => graph.TranslatePoint(new Point(at.X + x, at.Y + y), window)!.Value;
            Color[] pixels = Ui.Pixels(
                window,
                [Sample(2.5, behind), Sample(2.5, -behind), Sample(5, -behind)]);
            Assert.True(pixels[2] != pixels[0] && pixels[2] == pixels[1],
                $"Around the arrow to {name} the graph draws [{string.Join(", ", pixels)}], where its head stands out from its shaft only on the side it points to");
        }
        Ui.Hover(graph, at);
        Assert.True(ToolTip.GetTip(graph) is string tip && tip.Contains(name, StringComparison.Ordinal),
            $"The arrow to {name} tells '{ToolTip.GetTip(graph)}', not where its line leads");
        Ui.Click(graph, at);
        Ui.Landed(() => log.Selected?.Hash == hash, $"{name} chosen by a click on the arrow leading to it");
    }

    /// <summary>Under Cubicle at the smallest window, its Git log narrow beside Problems put at the bottom right, HEAD's row
    /// keeps its branch's label, its subject giving way first, to nothing where it must, where every label but a plain
    /// five-letter one went, HEAD's too; the other rows' labels go before their subjects narrow past their least (#3246).</summary>
    private void Heads_branch_stays_named_in_Cubicles_narrow_log_its_subject_giving_way_first()
    {
        using IDisposable worn = CarriedThemes.Wearing("Cubicle");
        string root = LongNames();
        MainWindow window = Ui.OpenFolder(root, languageServer: false, width: MainWindow.SmallestWidth, height: 900);
        try
        {
            window.Perform(AppActions.ShowGit);
            window.DockHost.Move(window.DockHost[ToolWindowIds.Problems], Passenger.App.Docking.ToolAnchor.BottomRight);
            window.DockHost.Show(ToolWindowIds.Problems);
            GitLogView log = window.GitLog;
            Ui.Landed(() => log.Rows.Count == 12, "the twelve commits");
            Ui.Settle();
            string head = log.Selected?.Hash ?? throw new InvalidOperationException("The log chose no row, where it chooses HEAD's");
            ShrinkingRow line = CommitList(log).GetRealizedContainers().Where(c => ((GraphRow)c.DataContext!).Commit.Hash == head)
                .Select(c => c.GetVisualDescendants().OfType<ShrinkingRow>().First()).Single();
            ShrinkingRow tags = (ShrinkingRow)line.Children[2];
            TextBlock label = Tags.WordsOf((Border)tags.Children[0]);
            string shown = string.Concat(label.TextLayout.TextLines.SelectMany(l => l.TextRuns).Select(r => r.Text.ToString()));
            Assert.True(tags.IsVisible && !ShrinkingRow.HasGone(tags) && tags.Bounds.Width > 0 && shown == "work",
                $"HEAD's row in a log {line.Bounds.Width} wide shows its label as '{shown}' ({(ShrinkingRow.HasGone(tags) ? "gone" : $"{tags.Bounds.Width} wide")}), "
                + "where HEAD's branch stays named, its subject giving way first");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A merge's subject is muted beside the work it brought in, and the dot of HEAD's commit, where the working tree
    /// stands, has a ring the dot of the commit below it lacks.</summary>
    private void A_merges_subject_is_muted_and_heads_dot_is_ringed()
    {
        string root = MergedLate(1, 2);
        // Refs of every kind at three commits, for the labels' order below.
        TestGit.Run(root, "remote", "add", "origin", "https://example.invalid/tiles.git");
        TestGit.Run(root, "tag", "v9");
        TestGit.Run(root, "update-ref", "refs/remotes/origin/main", "HEAD");
        TestGit.Run(root, "branch", "aaa");
        TestGit.Run(root, "update-ref", "refs/remotes/origin/aaa", "HEAD~1");
        TestGit.Run(root, "tag", "zz", "HEAD~1");
        TestGit.Run(root, "update-ref", "refs/remotes/origin/a0", "main~3");
        TestGit.Run(root, "branch", "zz-local", "main~3");
        // A second remote with branches of the names origin has, alone at their commits.
        TestGit.Run(root, "remote", "add", "upstream", "https://example.invalid/upstream.git");
        TestGit.Run(root, "update-ref", "refs/remotes/upstream/main", "main~2");
        TestGit.Run(root, "update-ref", "refs/remotes/upstream/a0", "main~4");
        MainWindow window = Ui.OpenFolder(root, languageServer: false, width: 1300, height: 900);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Count == 6, "the log's six commits");
        ListBox list = CommitList(log);
        Ui.Settle();
        Control RowOf(string subject) => list.GetRealizedContainers().Single(c => ((GraphRow)c.DataContext!).Commit.Subject == subject);
        bool Muted(string subject) => RowOf(subject).GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == subject).Classes.Contains(StyleClasses.Muted);
        Assert.True(Muted("Merge side 1") && !Muted("After side 1") && !Muted("Main 0"),
            $"The subjects muted are the merge's ({Muted("Merge side 1")}), the commit after it's ({Muted("After side 1")}) and main's ({Muted("Main 0")}), where only the merge's is");

        // HEAD is main's tip, the first row; where its ring stands, the row below has only its ground.
        GraphRow head = log.Rows[0];
        Assert.True(head.Commit.Subject == "After side 1", $"The log's first row is '{head.Commit.Subject}', not HEAD's commit 'After side 1', whose ring is looked for there");
        Color[] seen = [.. new[] { RowOf("After side 1"), RowOf("Merge side 1") }.SelectMany(row =>
        {
            Control graph = Graph(row);
            double x = 10 + (head.Lane * 12) + 6.5;
            return Ui.Pixels(window, [graph.TranslatePoint(new Point(x, graph.Bounds.Height / 2), window)!.Value,
                graph.TranslatePoint(new Point(graph.Bounds.Width - 2, 2), window)!.Value]);
        })];
        Assert.True(seen[0] != seen[1] && seen[2] == seen[3],
            $"Beside the dot of HEAD's commit the graph shows {seen[0]} on its ground {seen[1]}, and beside the next commit's {seen[2]} on {seen[3]}, where HEAD's dot alone is ringed");

        // A label names the current branch, a local one, a tag, then a remote's, by its remote too where there are two.
        Cases.Each(new (string Holds, string Subject, string Label, string? Mark)[]
        {
            ("the current branch before a local one, a tag and a remote's", "After side 1", "main", null),
            ("a tag, marked as the branches panel marks it, before a remote's branch", "Merge side 1", "zz", IconKeys.Label),
            ("a local branch before a remote's", "Main 0", "zz-local", null),
            ("a second remote's branch by its remote's name too", "Main 1", "upstream/main", IconKeys.Remote),
            ("a second remote's branch of a name origin has too", "First", "upstream/a0", IconKeys.Remote),
        }, row =>
        {
            Border tag = RowOf(row.Subject).GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains(StyleClasses.Tag));
            RefWords label = (RefWords)Tags.WordsOf(tag);
            IReadOnlyList<string> refs = log.Rows.Single(r => r.Commit.Subject == row.Subject).Commit.Refs;
            string? marked = tag.GetVisualDescendants().OfType<RowIcon>().SingleOrDefault(mark => mark.IsVisible)?.DataKey;
            Assert.True(label.Drawn.Words == row.Label && marked == row.Mark,
                $"'{row.Subject}' is labelled '{label.Drawn.Words}' marked {marked ?? "with nothing"} of [{string.Join(", ", refs)}], not '{row.Label}' marked {row.Mark ?? "with nothing"}");
            // A screen reader hears the ref as git names it, its kind with it, as the tip says it.
            string? heard = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(label).GetName();
            Assert.True(heard is not null && refs.Contains(heard) && heard.EndsWith(row.Label, StringComparison.Ordinal) && (row.Mark != IconKeys.Label || heard == "tag: " + row.Label),
                $"A screen reader hears '{row.Subject}'s label as '{heard}', not as one of [{string.Join(", ", refs)}]");
        }, row => row.Holds);
        // The branches panel marks a remote's branch with the label's cloud.
        Assert.True(log.Branches!.Select("upstream/a0"));
        Ui.Settle();
        TreeList branches = log.Branches.GetVisualDescendants().OfType<TreeList>().Single();
        Assert.True(branches.ContainerFromItem(log.Branches.Selected!)?.GetVisualDescendants().OfType<RowIcon>().Any(mark => mark.IsVisible && mark.DataKey == IconKeys.Remote) == true,
            "The branches panel marks upstream/a0, a remote's branch, otherwise than the log's label does");

        // Alone in its one lane, HEAD's ring keeps the gap a dot leaves the subject.
        log.FilterText = head.Commit.Hash;
        Ui.Landed(() => log.Rows.Count == 1, "HEAD's commit alone");
        Ui.Settle();
        Control lone = list.GetRealizedContainers().Single();
        double start = lone.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == head.Commit.Subject).TranslatePoint(default, Graph(lone))!.Value.X;
        Assert.True(start - 10 >= 13,
            $"The subject begins {start - 10} from the centre of HEAD's dot, where its ring of 6.5 drawn 1.6 wide leaves less than the 6 a dot leaves its subject");
        window.Close();
    }

    // A row's author and date, after its graph and subject.
    private static IEnumerable<TextBlock> Cells(Control row) =>
        row.GetVisualDescendants()
            .OfType<ShrinkingRow>()
            .First()
            .Children
            .TakeLast(2)
            .Select(slot => slot.GetVisualDescendants().OfType<TextBlock>().First());

    private static ListBox CommitList(GitLogView log) => log.GetVisualDescendants()
        .OfType<ListBox>()
        .Single(l => l.ItemsSource is IReadOnlyList<GraphRow>);

    /// <summary>A row's part of the graph.</summary>
    private static Control Graph(Control row) => row.GetVisualDescendants().OfType<Control>().First(c => c.GetType().Name == "Graph");

    /// <summary>A merge commit chosen in the log lists what the branch it merged brought in, against its first parent, and a
    /// file of it opens its diff against that parent.</summary>
    private void A_merge_commit_lists_the_merged_branchs_files_each_opening_its_diff_against_the_first_parent()
    {
        const string Shop = "class Shop\n{\n    int count;\n}\n";
        string root = PathNames.Canonical(TestFolders.Create("gitlog-merge-"));
        folders.Add(root);
        File.WriteAllText(Path.Combine(root, "Shop.cs"), Shop);
        TestGit.Init(root);
        TestGit.Run(root, "switch", "-q", "-c", "side");
        string merged = Shop.Replace("int count", "long count", StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(root, "Shop.cs"), merged);
        File.WriteAllText(Path.Combine(root, "Side.md"), "side\n");
        TestGit.Run(root, "add", "-A");
        TestGit.Run(root, "commit", "-q", "-m", "Side");
        TestGit.Run(root, "switch", "-q", "main");
        File.WriteAllText(Path.Combine(root, "Main.md"), "main\n");
        TestGit.Run(root, "add", "-A");
        TestGit.Run(root, "commit", "-q", "-m", "Main");
        TestGit.Run(root, "merge", "-q", "--no-ff", "-m", "Merge side", "side");

        MainWindow window = Ui.OpenFolder(root, languageServer: false);
        window.Perform(AppActions.ShowGit);
        GitLogView log = window.GitLog;
        Ui.Landed(() => log.Rows.Any(r => r.Commit.Subject == "Merge side"), "the log with the merge");
        CommitInfo merge = log.Rows.First(r => r.Commit.Subject == "Merge side").Commit;
        // HEAD's commit chosen as the log opens, its message shown; the commit chosen filtered away, the pane says why it is empty.
        string Said() => string.Join(" | ", log.GetVisualDescendants().OfType<EmptyState>().Where(e => e.IsEffectivelyVisible).Select(e => e.Text));
        Ui.Landed(() => log.Selected?.Hash == merge.Hash && log.Details.Contains("Merge side", StringComparison.Ordinal) && Said().Length == 0,
            $"HEAD's commit, the merge, chosen as the log opened with its message shown, where {log.Selected?.Subject ?? "no commit"} is chosen and the log says [{Said()}]");
        log.FilterText = log.Rows.First(r => r.Commit.Subject == "Side").Commit.Hash[..7];
        Ui.Landed(() => log.Rows.Count == 1 && log.Selected is null && Said() == ToolWindowWords.ChooseCommitToSee.Shown,
            $"the log narrowed to the side branch's commit, which leaves no commit chosen, saying a commit is to be chosen, where it says [{Said()}]");
        log.FilterText = string.Empty;
        Ui.Settle();
        log.Select(merge);
        Ui.Landed(() => log.Details.Contains("Merge side", StringComparison.Ordinal), "the merge commit's details");
        string listed = string.Join(", ", log.Files.Select(f => $"{f.Name} ({f.Kind})").Order(StringComparer.Ordinal));
        Assert.True(listed == "Shop.cs (Modified), Side.md (Added)", $"The merge commit chosen in the log listed [{listed}], where the branch it merged brought in Shop.cs and Side.md");

        ListBox files = log.FileList.List;
        // Enter on the row a click gave the keys shows its diff, as a double click does.
        Ui.Click(Ui.Row(files, log.FileList.RowOf(log.Files.First(f => f.Name == "Shop.cs"))));
        Ui.Press(window, "ENTER");
        OpenDiffs.Landed(window, "the diff of Shop.cs in the merge, by Enter on its row").Close();
        Ui.Settle();
        Ui.DoubleClick(Ui.Row(files, log.FileList.RowOf(log.Files.First(f => f.Name == "Shop.cs"))));
        IDiffHost shown = OpenDiffs.Landed(window, "the diff of Shop.cs in the merge");
        DiffView diff = OpenDiffs.ViewOf(shown);
        Assert.True(diff.Left.Document.Snapshot.ToString() == Shop, $"The merge's diff of Shop.cs has on its left \"{diff.Left.Document.Snapshot}\", not the first parent's text");
        Assert.Equal(merged, diff.Right.Document.Snapshot.ToString());
        shown.Close();
        A_details_scroll_bar_goes_with_the_lines_that_needed_it(log);
        window.Close();
    }

    /// <summary>A commit's details shown after a longer commit's stand as they do with none shown before: a scroll bar the
    /// longer ones needed goes with them, though lines wrapped for its room would need it again.</summary>
    private static void A_details_scroll_bar_goes_with_the_lines_that_needed_it(GitLogView log)
    {
        TextBox details = log.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsReadOnly && b.IsEffectivelyVisible);
        ScrollViewer scroll = details.GetVisualDescendants().OfType<ScrollViewer>().First();
        ScrollBar bar = scroll.GetVisualDescendants().OfType<ScrollBar>().Single(b => b.Orientation == Orientation.Vertical);
        TextPresenter words = details.GetVisualDescendants().OfType<TextPresenter>().Single();
        Show("iiiiiiiiii");
        (double letter, double wide) = (words.TextLayout.Width / 10, scroll.Viewport.Width);
        int lines = 0;
        while (!bar.IsVisible && lines < 100)
        {
            lines++;
            Show(string.Join("\n", Enumerable.Repeat("i", lines + 1)));
        }
        Assert.True(lines is > 0 and < 100 && letter > 0, $"The details hold {lines} lines of letters {letter} wide, so no line's wrapping tells whether they keep their bar");
        for (int letters = (int)(wide / letter); letters > (wide / letter) - (24 / letter); letters--)
        {
            string shorter = string.Join("\n", Enumerable.Repeat(new string('i', letters), lines));
            Show(string.Empty);
            Show(shorter);
            (bool Bar, int Lines) first = (bar.IsVisible, words.TextLayout.TextLines.Count);
            Show(string.Join("\n", Enumerable.Repeat("i", 3 * lines)));
            Assert.True(bar.IsVisible, $"{3 * lines} lines in details that hold {lines} show no scroll bar");
            Show(shorter);
            (bool Bar, int Lines) after = (bar.IsVisible, words.TextLayout.TextLines.Count);
            Assert.True(after == first, $"{lines} lines {letters * letter:0} wide in details {wide:0} wide stand {first} shown first, and {after} after longer ones");
        }

        void Show(string text)
        {
            details.Text = text;
            Ui.Settle();
        }
    }

    /// <summary>A wheel step down a log of 2,000 commits allocates on the UI thread what one down 100 does, and the rows
    /// on screen are handed other commits as it scrolls, none made again.</summary>
    private void A_scroll_step_down_two_thousand_commits_hands_the_rows_other_commits_never_making_one_again()
    {
        LongListsTests.Holds("The Git log", "commits", 100, 2000, commits =>
        {
            string root = Linear(commits);
            MainWindow window = Ui.OpenFolder(root, languageServer: false, width: 1300, height: 900);
            window.Perform(AppActions.ShowGit);
            Ui.Landed(() => window.GitLog.Rows.Count == commits, $"the log's {commits} commits");
            return (CommitList(window.GitLog), window.Close);
        });
    }

    /// <summary>The log lists each commit of git's output (records ended by 0x1E, fields apart at 0x1F) as git has it: its
    /// hash, parents, author, email, time, branches and tags (less HEAD's arrow) and subject, in git's order.</summary>
    private static void Listed(string output, GitLogView log)
    {
        string[] records = [.. output.Split('\x1e').Select(r => r.Trim('\n')).Where(r => r.Length > 0)];
        Assert.Equal(records.Length, log.Rows.Count);
        for (int i = 0; i < records.Length; i++)
        {
            string[] field = records[i].Split('\x1f');
            CommitInfo commit = log.Rows[i].Commit;
            string expected = string.Join(" | ", field[0], field[1], field[2], field[3], field[4], field[5].Replace("HEAD -> ", string.Empty, StringComparison.Ordinal), field[6]);
            string listed = string.Join(" | ", commit.Hash, string.Join(' ', commit.Parents), commit.Author, commit.Email,
                commit.Time.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), string.Join(", ", commit.Refs), commit.Subject);
            Assert.True(expected == listed, $"The log's commit {i} is listed as\n{listed}\nwhere git has it as\n{expected}");
        }
    }

    /// <summary>A repository of this many commits on main, every tenth a merge of a commit made beside it on side, each
    /// hundredth tagged, by authors with names in other scripts and subjects in them too.</summary>
    private string Repository(int commits)
    {
        string root = PathNames.Canonical(TestFolders.Create("gitlog-"));
        folders.Add(root);
        TestGit.Run(root, "init", "-q", "-b", "main");
        StringBuilder stream = new();
        int made = 0;
        int mark = 0;
        int tip = 0;
        while (made < commits)
        {
            if (tip > 0 && made % 10 == 8 && made + 2 <= commits)
            {
                Commit("side", tip, 0);
                Commit("main", 0, mark);
            }
            else
            {
                Commit("main", 0, 0);
            }
        }
        ChildResult imported = Ui.AwaitPumped(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("git", ["fast-import", "--quiet"], root), stream.ToString(),
            TimeSpan.FromMinutes(1).Scaled())), "git fast-import", TimeSpan.FromMinutes(1) + TestFolders.Spare);
        Assert.True(imported.Succeeded, $"git fast-import made no repository of {commits} commits: {imported.Error}");
        TestGit.Run(root, "reset", "-q", "--hard");
        return root;

        void Commit(string branch, int from, int merge)
        {
            string[] authors = ["Zoë Ångström", "Łukasz Żółć", "山田 太郎", "Ада Лавлейс", "Passenger Tests"];
            string author = authors[made % authors.Length];
            string subject = made % 3 == 0 ? $"Commit {made}: café crème, 日本語, emoji 😀" : $"Commit {made}";
            string text = $"{made}\n";
            mark++;
            stream.Append(CultureInfo.InvariantCulture, $"commit refs/heads/{branch}\nmark :{mark}\n");
            stream.Append(CultureInfo.InvariantCulture, $"author {author} <author{made % authors.Length}@passenger.invalid> {1_700_000_000 + (made * 60)} +0000\n");
            stream.Append(CultureInfo.InvariantCulture, $"committer Passenger Tests <tests@passenger.invalid> {1_700_000_000 + (made * 60)} +0000\n");
            stream.Append(CultureInfo.InvariantCulture, $"data {Encoding.UTF8.GetByteCount(subject)}\n{subject}\n");
            if (from > 0)
            {
                stream.Append(CultureInfo.InvariantCulture, $"from :{from}\n");
            }
            if (merge > 0)
            {
                stream.Append(CultureInfo.InvariantCulture, $"merge :{merge}\n");
            }
            stream.Append(CultureInfo.InvariantCulture, $"M 644 inline {branch}.txt\ndata {Encoding.UTF8.GetByteCount(text)}\n{text}\n");
            if (made % 100 == 50)
            {
                stream.Append(CultureInfo.InvariantCulture, $"reset refs/tags/v{made}\nfrom :{mark}\n\n");
            }
            if (branch == "main")
            {
                tip = mark;
            }
            made++;
        }
    }

    /// <summary>Twenty distant branches and a nearby merge lead to commit 2. The six-parent merge at 76
    /// has arms spanning 29 to 33 rows, so either off-by-one at the cut breaks a connection.</summary>
    private string ManyBranches()
    {
        string root = PathNames.Canonical(TestFolders.Create("gitlog-many-"));
        folders.Add(root);
        TestGit.Run(root, "init", "-q", "-b", "main");
        StringBuilder stream = new();
        for (int i = 1; i <= 100; i++)
        {
            bool topic = i is 5 or (>= 43 and <= 47) or > 80;
            string branch = topic ? $"topic-{i}" : "main";
            string subject = $"Change number {i} on {branch}";
            int parent = i switch
            {
                3 => 1,
                5 or > 80 => 2,
                6 => 4,
                >= 43 and <= 48 => 42,
                _ => i - 1,
            };
            // Equal and out-of-order commit dates along a stretch of main.
            int minute = i is 56 or 57 ? 59 : i;
            stream.Append(CultureInfo.InvariantCulture, $"commit refs/heads/{branch}\nmark :{i}\n");
            stream.Append(CultureInfo.InvariantCulture, $"committer Passenger Tests <tests@passenger.invalid> {1_700_000_000 + minute * 60} +0000\n");
            stream.Append(CultureInfo.InvariantCulture, $"data {subject.Length}\n{subject}\n");
            if (parent > 0)
            {
                stream.Append(CultureInfo.InvariantCulture, $"from :{parent}\n");
            }
            if (i == 4)
            {
                stream.Append("merge :2\n");
            }
            if (i == 76)
            {
                stream.Append("merge :47\nmerge :46\nmerge :45\nmerge :44\nmerge :43\n");
            }
            stream.Append('\n');
        }
        TestGit.Feed(root, stream.ToString(), "fast-import", "--quiet");
        return root;
    }

    /// <summary>A repository of twelve commits with long subjects by authors of names short and longer, its tip on the
    /// current branch work with main, a tag and a remote's branch, two of a remote's branches of long names below it, two
    /// alone, a long branch's name further down, a short one with a tag below it, a remote's of a long name, develop with a
    /// tag, and a tag of a long name.</summary>
    private string LongNames()
    {
        string root = PathNames.Canonical(TestFolders.Create("gitlog-names-"));
        folders.Add(root);
        TestGit.Run(root, "init", "-q", "-b", "main");
        StringBuilder stream = new();
        // The longest name sets the author column between its least and most, as Margaret Hamilton's does.
        string[] authors = ["Ada Lovelace", "Margaret Hamilton", "Grace Hopper"];
        for (int i = 1; i <= 12; i++)
        {
            string subject = $"Publish the tile index {i} with every exporter's checksums written beside it";
            stream.Append(CultureInfo.InvariantCulture, $"commit refs/heads/main\nmark :{i}\n");
            stream.Append(CultureInfo.InvariantCulture, $"committer {authors[i % 3]} <tests@passenger.invalid> {1_700_000_000 + (i * 60)} +0000\n");
            stream.Append(CultureInfo.InvariantCulture, $"data {subject.Length}\n{subject}\n");
            if (i > 1)
            {
                stream.Append(CultureInfo.InvariantCulture, $"from :{i - 1}\n");
            }
            stream.Append('\n');
        }
        foreach ((string name, int at) in (ReadOnlySpan<(string, int)>)[("heads/work", 12), ("tags/nightly", 12), ("remotes/origin/work", 12), ("heads/develop", 3), ("tags/v0.9.0", 3),
            ("heads/feature/a-very-long-branch-name-for-the-vector-tile-exporter", 9), ("heads/fix/cache", 6), ("tags/v1.0.0", 6),
            ("remotes/origin/tiles", 10), ("remotes/origin/glyphs", 7), ("remotes/origin/csbugs060-3071", 11), ("remotes/origin/csbugs060-3082", 11),
            ("remotes/origin/csbugs060-3075", 4), ("tags/v0.1.0-preview.3", 2)])
        {
            stream.Append(CultureInfo.InvariantCulture, $"reset refs/{name}\nfrom :{at}\n\n");
        }
        TestGit.Feed(root, stream.ToString(), "fast-import", "--quiet");
        TestGit.Run(root, "symbolic-ref", "HEAD", "refs/heads/work");
        TestGit.Run(root, "reset", "-q", "--hard");
        return root;
    }

    /// <summary>A repository of branches each made of one commit off the branch before (the first off main's first),
    /// committed early, then <paramref name="main"/> commits on main, then each branch merged in turn with a commit of
    /// main's after it, so every merge's line to its branch's commit runs past main's commits to the log's foot.</summary>
    private string MergedLate(int branches, int main, int later = 0)
    {
        string root = PathNames.Canonical(TestFolders.Create("gitlog-long-"));
        folders.Add(root);
        TestGit.Run(root, "init", "-q", "-b", "main");
        TestGit.Author(root);
        StringBuilder stream = new();
        int time = 0;
        Commit("main", "First", from: 0, merge: 0);
        for (int branch = 1; branch <= branches; branch++)
        {
            Commit($"side{branch}", $"Side {branch}", from: branch, merge: 0);
        }
        int tip = 1;
        for (int commit = 0; commit < main; commit++)
        {
            tip = Commit("main", $"Main {commit}", tip, merge: 0);
        }
        for (int branch = 1; branch <= branches; branch++)
        {
            tip = Commit("main", $"Merge side {branch}", tip, merge: 1 + branch);
            tip = Commit("main", $"After side {branch}", tip, merge: 0);
        }
        for (int commit = 0; commit < later; commit++)
        {
            tip = Commit("main", $"Later {commit}", tip, merge: 0);
        }
        ChildResult imported = Ui.AwaitPumped(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("git", ["fast-import", "--quiet"], root), stream.ToString(),
            TimeSpan.FromMinutes(1).Scaled())), "git fast-import", TimeSpan.FromMinutes(1) + TestFolders.Spare);
        Assert.True(imported.Succeeded, $"git fast-import made no repository: {imported.Error}");
        TestGit.Run(root, "reset", "-q", "--hard");
        return root;

        // A commit, each a minute after the last, marked by its place in the stream.
        int Commit(string branch, string subject, int from, int merge)
        {
            time++;
            stream.Append(CultureInfo.InvariantCulture, $"commit refs/heads/{branch}\nmark :{time}\n");
            stream.Append(CultureInfo.InvariantCulture, $"committer Passenger Tests <tests@passenger.invalid> {1_700_000_000 + (time * 60)} +0000\n");
            stream.Append(CultureInfo.InvariantCulture, $"data {subject.Length}\n{subject}\n");
            if (from > 0)
            {
                stream.Append(CultureInfo.InvariantCulture, $"from :{from}\n");
            }
            if (merge > 0)
            {
                stream.Append(CultureInfo.InvariantCulture, $"merge :{merge}\n");
            }
            stream.Append(CultureInfo.InvariantCulture, $"M 644 inline {branch}.txt\ndata {subject.Length + 1}\n{subject}\n\n");
            return time;
        }
    }

    /// <summary>A repository of this many commits on main, one after another, each adding a file: its history alone,
    /// which is all the log reads, none of its files checked out (a sparse checkout of nothing).</summary>
    private string Linear(int commits)
    {
        string root = PathNames.Canonical(TestFolders.Create("gitlog-"));
        folders.Add(root);
        TestGit.Run(root, "init", "-q", "-b", "main");
        StringBuilder stream = new();
        for (int commit = 0; commit < commits; commit++)
        {
            string subject = $"Commit {commit}";
            string text = $"class C{commit}x0 {{ }}\n";
            stream.Append(CultureInfo.InvariantCulture, $"commit refs/heads/main\ncommitter Passenger Tests <tests@passenger.invalid> {1_700_000_000 + (commit * 60)} +0000\n");
            stream.Append(CultureInfo.InvariantCulture, $"data {Encoding.UTF8.GetByteCount(subject)}\n{subject}\n");
            stream.Append(CultureInfo.InvariantCulture, $"M 644 inline src/Area0/C{commit}x0.cs\ndata {Encoding.UTF8.GetByteCount(text)}\n{text}\n");
        }
        ChildResult imported = Ui.AwaitPumped(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.Command("git", ["fast-import", "--quiet"], root), stream.ToString(),
            TimeSpan.FromMinutes(1).Scaled())), "git fast-import", TimeSpan.FromMinutes(1) + TestFolders.Spare);
        Assert.True(imported.Succeeded, $"git fast-import made no repository of {commits} commits: {imported.Error}");
        TestGit.Run(root, "sparse-checkout", "set", "--no-cone", "/none");
        TestGit.Run(root, "reset", "-q", "--hard");
        return root;
    }
}
