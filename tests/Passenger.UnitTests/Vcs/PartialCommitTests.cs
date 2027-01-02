using System.Text;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.UnitTests.Vcs;

public sealed class PartialCommitTests
{
    [Fact]
    public void A_partial_commit_takes_only_the_changes_and_lines_chosen_with_their_line_endings() => Cases.All(
        ("a choice follows the changes it still makes and leaves new ones out", () => Cases.Each<(string, bool)>(
        [
            ("A\nb\nc\nd\nEE\n", true),
            ("A\nB\nC\nD\nE\n", false),
            ("a\nb\nc\nd\nE\n", false),
            ("A\nx\nb\nc\nd\nE\n", true),
        ], row => A_choice_follows_the_changes_it_still_makes_and_leaves_new_ones_out(row.Item1, row.Item2))),
        ("a choice made against another last commit follows nothing", A_choice_made_against_another_last_commit_follows_nothing),
        ("lines of the file now take the changed lines they name and a deletion beside them whole", () => Cases.Each<(string, string)>(
        [
            ("4-5", "4"),
            (" 2 , 5 ", "2 5"),
            ("6", "7"),
            ("1-7", "2 4 7"),
        ], row => Lines_of_the_file_now_take_the_changed_lines_they_name_and_a_deletion_beside_them_whole(row.Item1, row.Item2))),
        ("lines chosen take their own part of a change", () => Cases.Each<(string, string, string, string, string)>(
        [
            ("a\nb\nc\nd\n", "A\nB\nC\nd\n", "1", "", "a\nB\nc\nd\n"),
            ("a\nb\n", "a\nx\ny\nb\n", "2", "", "a\ny\nb\n"),
            ("a\nb\nc\nd\n", "a\nX\nd\n", "", "2", "a\nb\nd\n"),
            ("a\nb\nc\nd\n", "a\nd\n", "0", "", "a\nd\n"),
            // Where one of the two ends in no break, each line still ends in one but the last.
            ("a", "a\nx\ny\nz\n", "1-2", "", "a\nx\ny\n"),
            ("a\nb\nc\nd\n", "a", "", "1", "a\nc\nd\n"),
            ("a\nb\nc\nd\n", "a", "", "2-3", "a\nb"),
            ("a\nb\nc\n", "a\nB", "", "1", "a\nB\nc\n"),
        ], row => Lines_chosen_take_their_own_part_of_a_change(row.Item1, row.Item2, row.Item3, row.Item4, row.Item5))),
        ("a change is held in the index where the file differs from it nowhere among its lines", () => Cases.Each<(string, string)>(
        [
            ("a\nb\nc\nd\ne\nf\n", "FFF"),
            ("A\nb\nnew\nc\nd\nf\n", "TTT"),
            ("a\nb\nnew\nc\nd\ne\nf\n", "FTF"),
            ("a\nb\nc\nd\nf\n", "FFT"),
        ], row => A_change_is_held_in_the_index_where_the_file_differs_from_it_nowhere_among_its_lines(row.Item1, row.Item2))));

    private const string Head = "a\nb\nc\nd\ne\n";

    /// <summary>The first of "A" and "E" chosen, the text edited again: which changes of the new text stay chosen.</summary>
    private void A_choice_follows_the_changes_it_still_makes_and_leaves_new_ones_out(string next, bool keepsFirst)
    {
        FileDiff diff = FileDiff.Compare(Head, new TextDocument("A\nb\nc\nd\nE\n").Snapshot);
        FileDiff edited = diff.Compare(new TextDocument(next).Snapshot);
        IReadOnlyList<DiffHunk> expected = keepsFirst ? [edited.Hunks[0]] : [];
        Assert.Equal(expected, new PartialCommit(diff, [diff.Hunks[0]]).Following(edited));
    }

    private void A_choice_made_against_another_last_commit_follows_nothing()
    {
        FileDiff diff = FileDiff.Compare(Head, new TextDocument("A\nb\nc\nd\nE\n").Snapshot);
        FileDiff other = FileDiff.Compare("a\nb\nc\nd\nf\n", diff.Text);
        Assert.Empty(new PartialCommit(diff, [diff.Hunks[0]]).Following(other));
    }
    /// <summary>"a".."h" with line 2 changed, lines 4 and 5 changed, and "g" deleted from between "f" and "h".</summary>
    private static FileDiff Changed() => FileDiff.Compare("a\nb\nc\nd\ne\nf\ng\nh\n", new TextDocument("a\nB\nc\nD\nE\nf\nh\n").Snapshot);

    private void Lines_of_the_file_now_take_the_changed_lines_they_name_and_a_deletion_beside_them_whole(string ranges, string starts)
    {
        FileDiff diff = Changed();
        (IReadOnlyList<DiffHunk> hunks, string? why) = PartialCommit.Touched(diff, ranges);
        Assert.Null(why);
        // Each change named by the line of the file now where it starts (a deletion's by the line after it).
        Assert.Equal(starts, string.Join(' ', hunks.Select(h => h.NewStart + 1)));
    }

    [Fact]
    public void What_a_partial_commit_or_an_unstage_leaves_in_the_index_keeps_every_staged_change_it_did_not_take_byte_for_byte() => Cases.All(
        ("a partial commit leaves what it did not take staged with what it took in", () => Cases.Each<(string, string, string)>(
        [
            ("a\nb\nC\nd\ne\nf\n", "A\nb\nc\nd\ne\nf\n", "A\nb\nC\nd\ne\nf\n"),
            ("A\nB\nc\nd\ne\nf\n", "a\nb\nc\nd\ne\nF\n", "A\nB\nc\nd\ne\nF\n"),
            ("a\nb\nY\nd\ne\nf\n", "a\nb\nX\nd\ne\nf\n", "a\nb\nX\nd\ne\nf\n"),
            ("a\nb\nnew\nc\nd\ne\nf\n", "a\nb\nc\nD\ne\nf\n", "a\nb\nnew\nc\nD\ne\nf\n"),
            ("a\nb\nc\nnew\nd\ne\nf\n", "a\nb\nC\nd\ne\nf\n", "a\nb\nC\nnew\nd\ne\nf\n"),
            ("b\nc\nd\ne\nf\n", "a\nb\nc\nd\ne\n", "b\nc\nd\ne\n"),
            ("a\nb\nc\nd\ne\nf", "A\nb\nc\nd\ne\nf\n", "A\nb\nc\nd\ne\nf"),
            ("a\r\nb\nc\nd\ne\nf\n", "a\nb\nc\nd\ne\nF\r\n", "a\r\nb\nc\nd\ne\nF\r\n"),
        ], row => A_partial_commit_leaves_what_it_did_not_take_staged_with_what_it_took_in(row.Item1, row.Item2, row.Item3))),
        ("a wide text is restaged by its lines and one wide in part is not", A_wide_text_is_restaged_by_its_lines_and_one_wide_in_part_is_not),
        ("an eight bit text is restaged byte for byte", An_eight_bit_text_is_restaged_byte_for_byte),
        ("a change unstaged gives back the last commits lines where the index changed them and keeps the rest", () => Cases.Each<(string, int, int, string)>(
        [
            ("A\nb\nc\nd\nE\nf\n", 0, 1, "a\nb\nc\nd\nE\nf\n"),
            ("a\nb\nnew\nc\nd\nE\nf\n", 2, 0, "a\nb\nc\nd\nE\nf\n"),
            ("a\nc\nd\nE\nf\n", 1, 1, "a\nb\nc\nd\nE\nf\n"),
            ("a\nb\nc\nd\ne\nf\nlast\n", 6, 0, "a\nb\nc\nd\ne\nf\n"),
        ], row => A_change_unstaged_gives_back_the_last_commits_lines_where_the_index_changed_them_and_keeps_the_rest(row.Item1, row.Item2, row.Item3, row.Item4))),
        ("unstaging keeps the index byte for byte beyond the change and refuses one wide in part", Unstaging_keeps_the_index_byte_for_byte_beyond_the_change_and_refuses_one_wide_in_part),
        ("unstaging a line of a staged change gives back that line alone", Unstaging_a_line_of_a_staged_change_gives_back_that_line_alone),
        ("lines staged and unstaged on top of what is staged change no other, over random files", Lines_staged_and_unstaged_on_top_of_what_is_staged_change_no_other),
        ("lines staged or unstaged one after another end as the file or the last commit, over random files", Lines_staged_or_unstaged_one_after_another_end_as_the_file_or_the_last_commit),
        ("lines staged or unstaged leave what the index holds beside them", () => Cases.Each<(string Head, string File, string Held, string Lines, bool Stages, string Expected)>(
        [
            ("a\nz\n", "a\nX\nY\nz\n", "a\nX\nz\n", "2", true, "a\nX\nY\nz\n"),
            ("a\nz\n", "a\nX\nY\nz\n", "a\nX\nY\nz\n", "1", false, "a\nY\nz\n"),
            // A line edited since it was staged gives way to what it became, alone.
            ("a\nz\n", "a\nX\nthe line now\nz\n", "a\nthe line then\nz\n", "2", true, "a\nthe line now\nz\n"),
            ("a\nz\n", "a\nX\nthe line now\nz\n", "a\nthe line then\nz\n", "1", true, "a\nX\nthe line then\nz\n"),
            ("a\nz\n", "a\nX\nthe line now\nz\n", "a\nX\nthe line then\nz\n", "2", false, "a\nX\nz\n"),
            ("a\nz\n", "a\nX\nthe line now\nY\nz\n", "a\nX\nthe line then\nz\n", "3", true, "a\nX\nthe line then\nY\nz\n"),
            // What the index holds that the file took back since stays.
            ("a\nb\nz\n", "a\nb\nX\nz\n", "a\nB\nz\n", "2", true, "a\nB\nX\nz\n"),
        ], row => Lines_staged_or_unstaged_leave_what_the_index_holds_beside_them(row))));

    /// <summary>What the index holds of "a".."f" once a commit took its changes: the staged text with the committed
    /// changes taken in, each staged change left out of the commit still there; where both changed the same lines,
    /// the committed lines.</summary>
    private void A_partial_commit_leaves_what_it_did_not_take_staged_with_what_it_took_in(string staged, string committed, string expected)
    {
        const string Head = "a\nb\nc\nd\ne\nf\n";
        byte[]? restaged = PartialCommit.Restaged(Encoding.UTF8.GetBytes(Head), Encoding.UTF8.GetBytes(staged), Encoding.UTF8.GetBytes(committed));
        Assert.Equal(expected, restaged is null ? null : Encoding.UTF8.GetString(restaged));
    }

    /// <summary>A UTF-16 text is merged by its own lines, each byte of what it holds kept; a text UTF-16 in one of the
    /// three and not the others can't be read alike, and nothing is made of it.</summary>
    private void A_wide_text_is_restaged_by_its_lines_and_one_wide_in_part_is_not()
    {
        static byte[] Wide(string text) => [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(text)];
        byte[]? restaged = PartialCommit.Restaged(Wide("a\r\nb\r\nc\r\n"), Wide("a\r\nB\u5496\r\nc\r\n"), Wide("A\r\nb\r\nc\r\n"));
        Assert.Equal(Wide("A\r\nB\u5496\r\nc\r\n"), restaged);
        Assert.Null(PartialCommit.Restaged(Wide("a\nb\n"), Encoding.UTF8.GetBytes("a\nB\n"), Wide("A\nb\n")));
    }

    /// <summary>Bytes that are not UTF-8 (Latin-1's, a UTF-8 BOM) come back as they were wherever no change reached.</summary>
    private void An_eight_bit_text_is_restaged_byte_for_byte()
    {
        byte[] head = [0xEF, 0xBB, 0xBF, (byte)'a', 0xE9, (byte)'\n', (byte)'b', (byte)'\n', (byte)'c', 0xFF, (byte)'\n'];
        byte[] staged = [0xEF, 0xBB, 0xBF, (byte)'a', 0xE9, (byte)'\n', (byte)'B', (byte)'\n', (byte)'c', 0xFF, (byte)'\n'];
        byte[] committed = [0xEF, 0xBB, 0xBF, (byte)'a', 0xE9, (byte)'\n', (byte)'b', (byte)'\n', (byte)'C', 0xFE, (byte)'\n'];
        Assert.Equal([0xEF, 0xBB, 0xBF, (byte)'a', 0xE9, (byte)'\n', (byte)'B', (byte)'\n', (byte)'C', 0xFE, (byte)'\n'], PartialCommit.Restaged(head, staged, committed));
    }

    /// <summary>A change taken out of the index puts back the last commit's lines wherever the index changed those the file's
    /// change has there, a replacement, a line added or one deleted alike, and keeps what else it holds; one that meets no
    /// change the index holds leaves it as it was.</summary>
    private void A_change_unstaged_gives_back_the_last_commits_lines_where_the_index_changed_them_and_keeps_the_rest(string staged, int start, int count, string expected)
    {
        const string Head = "a\nb\nc\nd\ne\nf\n";
        byte[]? unstaged = PartialCommit.Unstaged(Encoding.UTF8.GetBytes(Head), Encoding.UTF8.GetBytes(staged), [new DiffHunk(start, count, start, 1)]);
        Assert.Equal(expected, unstaged is null ? null : Encoding.UTF8.GetString(unstaged));
    }

    /// <summary>Unstaging keeps every byte the index held where no change reached, its line breaks included, and refuses a
    /// text wide in one of the two and not the other.</summary>
    private void Unstaging_keeps_the_index_byte_for_byte_beyond_the_change_and_refuses_one_wide_in_part()
    {
        byte[] head = [(byte)'a', 0xE9, (byte)'\r', (byte)'\n', (byte)'b', (byte)'\r', (byte)'\n', (byte)'c', 0xFF, (byte)'\r', (byte)'\n'];
        byte[] staged = [(byte)'A', 0xE9, (byte)'\r', (byte)'\n', (byte)'b', (byte)'\r', (byte)'\n', (byte)'C', 0xFE, (byte)'\r', (byte)'\n'];
        Assert.Equal([(byte)'A', 0xE9, (byte)'\r', (byte)'\n', (byte)'b', (byte)'\r', (byte)'\n', (byte)'c', 0xFF, (byte)'\r', (byte)'\n'],
            PartialCommit.Unstaged(head, staged, [new DiffHunk(2, 1, 2, 1)]));
        byte[] wide = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("a\nB\n")];
        Assert.Null(PartialCommit.Unstaged(Encoding.UTF8.GetBytes("a\nb\n"), wide, [new DiffHunk(1, 1, 1, 1)]));
    }

    /// <summary>A change is held whole in the index where the file's text differs from the index's nowhere among its lines: a
    /// replacement, a line added and a line taken out alike; one the index holds none or part of is not.</summary>
    private void A_change_is_held_in_the_index_where_the_file_differs_from_it_nowhere_among_its_lines(string index, string held)
    {
        const string Head = "a\nb\nc\nd\ne\nf\n";
        TextSnapshot text = new TextDocument("A\nb\nnew\nc\nd\nf\n").Snapshot;
        FileDiff diff = FileDiff.Compare(Head, text);
        Assert.Equal(3, diff.Hunks.Count);
        Assert.Equal(held, string.Concat(diff.HeldIn(FileDiff.Compare(index, text)).Select(h => h ? 'T' : 'F')));
    }

    /// <summary>Lines chosen take their own part of a change: of the file's side a replaced line its replacement and an added
    /// line itself, of the last commit's a replaced line its replacement and a deleted line its deletion; every line of a
    /// side chosen takes the change whole.</summary>
    private void Lines_chosen_take_their_own_part_of_a_change(string head, string now, string file, string last, string expected)
    {
        FileDiff diff = FileDiff.Compare(head, new TextDocument(now).Snapshot);
        Assert.Equal(expected, new PartialCommit(diff, PartialCommit.LinesChosen(diff, Lines(file), Lines(last))).Content());

        static IReadOnlyList<(int, int)> Lines(string range) => range.Length == 0 ? [] : range.Split('-') is [{ } one] ? [(int.Parse(one), int.Parse(one))]
            : range.Split('-') is [{ } first, { } last] ? [(int.Parse(first), int.Parse(last))] : [];
    }

    /// <summary>A line staged or unstaged (from 0, of the file) leaves every other line the index holds, one the file has since
    /// edited too, unless it is the one that line became.</summary>
    private void Lines_staged_or_unstaged_leave_what_the_index_holds_beside_them((string Head, string File, string Held, string Lines, bool Stages, string Expected) row)
    {
        FileDiff diff = FileDiff.Compare(row.Head, new TextDocument(row.File).Snapshot);
        int line = int.Parse(row.Lines);
        Assert.Equal(row.Expected, Staged(new PartialCommit(diff, PartialCommit.LinesChosen(diff, [(line, line)], [])), row.Held, row.Stages));
    }

    /// <summary>Of files of lines unlike each other, whose every state of the index is made by one set of lines staged: staging
    /// or unstaging others on top leaves the index as with the two sets joined, or the one without the other.</summary>
    private void Lines_staged_and_unstaged_on_top_of_what_is_staged_change_no_other()
    {
        Random random = new(4217);
        for (int round = 0; round < 4000; round++)
        {
            (FileDiff diff, List<DiffHunk> parts) = Made(random, words: 1000);
            HashSet<DiffHunk> staged = [.. parts.Where(_ => random.Next(2) == 0)], chosen = [.. parts.Where(_ => random.Next(3) == 0)];
            bool stages = random.Next(2) == 0;
            string held = With(diff, staged);
            string expected = With(diff, stages ? staged.Union(chosen) : staged.Except(chosen));
            Same(expected, Staged(new PartialCommit(diff, [.. chosen]), held, stages), diff, held, chosen, stages);
        }
    }

    /// <summary>Of files whose lines are often alike, so which of them the index holds can be read in several ways: each line
    /// staged adds itself alone or was held, each unstaged takes itself alone or was not, and going on ends as the file or as
    /// the last commit.</summary>
    private void Lines_staged_or_unstaged_one_after_another_end_as_the_file_or_the_last_commit()
    {
        Random random = new(4217);
        for (int round = 0; round < 3000; round++)
        {
            (FileDiff diff, List<DiffHunk> parts) = Made(random, words: 4);
            bool stages = random.Next(2) == 0;
            string held = With(diff, stages ? [] : parts);
            string end = With(diff, stages ? parts : []);
            DiffHunk[] order = [.. parts];
            random.Shuffle(order);
            for (int pass = 0; pass < order.Length && held != end; pass++)
            {
                foreach (DiffHunk part in order)
                {
                    string next = Staged(new PartialCommit(diff, [part]), held, stages) ?? "nothing";
                    int grown = Lines(next) - Lines(held), grows = (part.NewCount - part.OldCount) * (stages ? 1 : -1);
                    Assert.True(grown == 0 || grown == grows, $"{(stages ? "Staging" : "Unstaging")} {part} of {Shown(diff)} made {Written(held)} {Written(next)}");
                    held = next;
                }
            }
            Same(end, held, diff, "each line in turn", order, stages);
        }
    }

    private static void Same(string expected, string? got, FileDiff diff, string held, IEnumerable<DiffHunk> chosen, bool stages) => Assert.True(expected == got,
        $"{(stages ? "Staging" : "Unstaging")} {string.Join(", ", chosen)} of {Shown(diff)} where the index holds {Written(held)} left {Written(got ?? "nothing")}, not {Written(expected)}");

    private static string Shown(FileDiff diff) => $"{Written(diff.Head)} -> {Written(diff.Text.ToString())}";

    private static int Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;

    private static string Written(string text) => text.Replace("\n", "|");

    private static string With(FileDiff diff, IEnumerable<DiffHunk> parts) => new PartialCommit(diff, [.. parts]).Content();

    private static string? Staged(PartialCommit chosen, string held, bool stages) =>
        chosen.Staged(Encoding.UTF8.GetBytes(chosen.Diff.Head), Encoding.UTF8.GetBytes(held), Encoding.UTF8.GetBytes(chosen.Diff.Text.ToString()), stages) is { } bytes
            ? Encoding.UTF8.GetString(bytes) : null;

    /// <summary>A random file and its last commit, a break ending each or not, with the parts a person can choose line by line.</summary>
    private static (FileDiff Diff, List<DiffHunk> Parts) Made(Random random, int words)
    {
        List<string> head = [.. Enumerable.Range(0, random.Next(9)).Select(_ => $"w{random.Next(words)}")];
        List<string> file = [.. head];
        for (int edits = random.Next(1, 7); edits > 0; edits--)
        {
            int at = random.Next(file.Count + 1);
            if (random.Next(3) == 0 && at < file.Count)
            {
                file.RemoveAt(at);
            }
            else
            {
                file.Insert(at, $"w{random.Next(words)}");
            }
        }
        FileDiff diff = FileDiff.Compare(Text(head), new TextDocument(Text(file)).Snapshot);
        int lines = file.Count, lasts = head.Count;
        return (diff, [.. Enumerable.Range(0, lines).SelectMany(l => PartialCommit.LinesChosen(diff, [(l, l)], []))
            .Concat(Enumerable.Range(0, lasts).SelectMany(l => PartialCommit.LinesChosen(diff, [], [(l, l)]))).Where(part => part.OldCount <= 1 && part.NewCount <= 1).Distinct()]);

        string Text(List<string> of) => string.Join('\n', of) + (of.Count > 0 && random.Next(4) > 0 ? "\n" : string.Empty);
    }

    /// <summary>Unstaging a line of a change the index holds gives back that line alone, the change's other lines kept.</summary>
    private void Unstaging_a_line_of_a_staged_change_gives_back_that_line_alone()
    {
        byte[]? unstaged = PartialCommit.Unstaged(Encoding.UTF8.GetBytes("a\nb\nc\nd\n"), Encoding.UTF8.GetBytes("A\nB\nc\nd\n"), [new DiffHunk(1, 1, 1, 1)]);
        Assert.Equal("A\nb\nc\nd\n", unstaged is null ? null : Encoding.UTF8.GetString(unstaged));
    }
}
