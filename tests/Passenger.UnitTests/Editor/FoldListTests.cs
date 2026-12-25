using System.Text;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.UnitTests.Editor;

/// <summary>A document's fold regions and rows above lines kept in runs: the regions found again take what the person folded
/// by where each starts, making again only the runs that changes, so a file of thousands of regions copies none of the
/// others; the lines the folded ones hide, carried through edits, are those read afresh, reading again only the regions an
/// edit reaches; and the rows above lines carried through edits, or set in the place of others, stand where each edit and
/// each setting puts them, copying the runs they reach alone.</summary>
public class FoldListTests
{
    [Fact]
    public void Folds_and_rows_above_lines_kept_in_runs_remake_only_what_changed() => Cases.All(
        ("Folded at starts folds the regions starting there and opens the rest", Folded_at_starts_folds_the_regions_starting_there_and_opens_the_rest),
        ("Folded at reads each region where the edits since carried it", Folded_at_reads_each_region_where_the_edits_since_carried_it),
        ("Regions carried in runs are those carried one by one, wherever the edits begin and end", Regions_carried_in_runs_are_those_carried_one_by_one),
        ("Folding one region of six thousand four hundred copies one run of them", Folding_one_region_of_six_thousand_four_hundred_copies_one_run_of_them),
        ("Folded lines carried through random edits are those read afresh and an edit copies the runs it reaches", Folded_lines_carried_through_random_edits_are_those_read_afresh_and_an_edit_copies_the_runs_it_reaches),
        ("Rows above lines carried through random edits stand where each edit puts them and an edit copies the runs it reaches", Rows_above_lines_carried_through_random_edits_stand_where_each_edit_puts_them_and_an_edit_copies_the_runs_it_reaches),
        ("Rows above lines set in the place of others among random edits stand as a plain list holds them and copy only their runs", Rows_above_lines_set_in_the_place_of_others_among_random_edits_stand_as_a_plain_list_holds_them_and_copy_only_their_runs));

    private void Folded_at_starts_folds_the_regions_starting_there_and_opens_the_rest()
    {
        FoldList open = FoldList.Of(Regions(300, folded: [7, 8, 200]));
        int[] starts = [Start(7), Start(130), Start(299)];
        FoldList folded = open.FoldedAt(starts);
        for (int i = 0; i < folded.Count; i++)
        {
            bool expected = i is 7 or 130 or 299;
            Assert.True(folded[i].Folded == expected, $"Region {i} is {(folded[i].Folded ? "folded" : "open")}, folded at {string.Join(", ", starts)}");
            Assert.Equal(open[i] with { Folded = expected }, folded[i]);
        }
        Assert.Same(folded, folded.FoldedAt(starts));
        Assert.DoesNotContain(folded.FoldedAt([]), r => r.Folded);
    }

    private void Folded_at_reads_each_region_where_the_edits_since_carried_it()
    {
        FoldList carried = FoldList.Of(Regions(300, folded: [])).Through([new TextEdit(0, 0, "// one more line\n")]);
        int shift = "// one more line\n".Length;
        FoldList folded = carried.FoldedAt([Start(150) + shift]);
        Assert.Equal(150, Assert.Single(Enumerable.Range(0, folded.Count), i => folded[i].Folded));
        Assert.Equal(Start(150) + shift, folded[150].Start);
        Assert.Equal(carried, folded.FoldedAt([]));
    }

    /// <summary>Lists of one run and of several, their offsets close together, so edits often begin or end where a run does and
    /// regions come to hold nothing: each region is carried as it is alone, one ending where text is put in never taking it.</summary>
    private void Regions_carried_in_runs_are_those_carried_one_by_one()
    {
        // The first run's last region ends where the text goes in, the second run beginning there; then all of a region deleted.
        FoldList runs = FoldList.Of([.. Enumerable.Range(0, 64).Select(i => new FoldRegion(i, 64, "...")), new FoldRegion(64, 70, "..."), new FoldRegion(66, 68, "...")]);
        FoldList typed = runs.Through([new TextEdit(64, 0, "ab")]);
        Assert.Equal((63, 64), (typed[63].Start, typed[63].End));
        Assert.Equal((66, 72), (typed[64].Start, typed[64].End));
        FoldList emptied = FoldList.Of([new FoldRegion(4, 8, "...")]).Through([new TextEdit(4, 4, string.Empty)]).Through([new TextEdit(4, 0, "ab")]);
        Assert.Equal((6, 4), (emptied[0].Start, emptied[0].End));

        Random random = new(3683);
        for (int round = 0; round < 400; round++)
        {
            bool several = round % 4 == 0;
            FoldRegion[] plain = [.. Enumerable.Range(0, several ? random.Next(65, 200) : random.Next(1, 6)).Select(_ => random.Next(several ? 120 : 40)).Order().Select(start => new FoldRegion(start, start + random.Next(1, 9), "..."))];
            FoldList carried = FoldList.Of([.. plain]);
            for (int step = 0; step < 8; step++)
            {
                List<TextEdit> edits = [];
                int at = random.Next(several ? 110 : 20);
                for (int i = random.Next(1, 3); i > 0; i--)
                {
                    int length = random.Next(3) == 0 ? random.Next(1, 12) : 0;
                    edits.Add(new TextEdit(at, length, new string('x', random.Next(length == 0 ? 1 : 0, 4))));
                    at += length + random.Next(1, 9);
                }
                carried = carried.Through(edits);
                plain = [.. plain.Select(r => r with { Start = TextEditing.MapOffset(r.Start, edits, afterInsertions: true), End = TextEditing.MapOffset(r.End, edits, afterInsertions: false) })];
                Assert.True(carried.SequenceEqual(plain), $"Round {round}, step {step} (seed 3683), after {string.Join(", ", edits)}: the regions carried in runs are not those carried one by one");
            }
        }
    }

    private void Folding_one_region_of_six_thousand_four_hundred_copies_one_run_of_them()
    {
        FoldList open = FoldList.Of(Regions(6400, folded: []));
        int[] one = [Start(3200)];
        Assert.True(open.FoldedAt(one)[3200].Folded, "The region was not folded");
        GC.Collect();
        long before = GC.GetAllocatedBytesForCurrentThread();
        FoldList folded = open.FoldedAt(one);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(folded[3200].Folded, "The region was not folded");
        Assert.True(allocated < 8 * 1024,
            $"Folding one region of 6,400 allocated {allocated:N0} bytes, where its run of 64 and the list of 100 runs take about 6 KB: the other regions were copied");
    }

    /// <summary>Random edits (typing, breaks of each kind, deletions within a line and across lines, up to three at once) to
    /// files of regions folded at random, nested, side by side and several to a line: after each, the folded lines carried
    /// through it are those read afresh from the regions carried, range by range, with the lines hidden before each, and
    /// so is what a count of the rows above lines in each range comes to; and an edit among six thousand folded regions
    /// allocates about what one among sixty does.</summary>
    private void Folded_lines_carried_through_random_edits_are_those_read_afresh_and_an_edit_copies_the_runs_it_reaches()
    {
        Random random = new(2855);
        string[] typed = ["x", "\n", "\r\n", "\r", "    ", "ab\ncd\n", "", "}\n\n    void M()\n    {\n"];
        for (int round = 0; round < 16; round++)
        {
            TextDocument document = new(round % 4 == 3 ? Lines(900).Replace("\n", "\r\n", StringComparison.Ordinal) : Lines(900));
            IReadOnlyList<FoldRegion> folds = Nested(random, document.Snapshot, round % 2 == 0 ? 400 : 40);
            FoldLines lines = new(document.Snapshot, folds);
            RowAboveList above = RowAboveList.Of([.. Enumerable.Range(0, 900).Where(i => i % 3 != 1).Select(i => Row(document.Snapshot, i))]);
            RangeSums sums = lines.Hidden.Sums((document.Snapshot, above), AboveIn);
            DocumentChangedEventArgs? change = null;
            document.ChangedFirst += (_, heard) => change = heard;
            for (int step = 0; step < 120; step++)
            {
                TextSnapshot text = document.Snapshot;
                List<TextEdit> edits = [];
                int from = 0;
                for (int i = random.Next(1, 4); i > 0 && from <= text.Length; i--)
                {
                    int at = random.Next(from, Math.Min(text.Length, from + (text.Length / 3)) + 1);
                    int length = random.Next(5) switch
                    {
                        0 or 1 => 0,
                        2 => Math.Min(text.Length - at, random.Next(1, 4)),
                        3 => Math.Min(text.Length - at, random.Next(10, 80)),
                        _ => Math.Min(text.Length - at, random.Next(200, 900)),
                    };
                    string put = typed[random.Next(typed.Length)];
                    if (length > 0 || put.Length > 0)
                    {
                        edits.Add(new TextEdit(at, length, put));
                    }
                    from = at + length + 1;
                }
                if (edits.Count == 0)
                {
                    continue;
                }
                string where = $"Round {round}, step {step} (seed 2855), after {string.Join(", ", edits.Select(e => $"{e.Length} at {e.Start} for {e.Text.Length}"))}";
                document.Edit(edits, SelectionSet.Single(0), SelectionSet.Single(0));
                FoldLines before = lines;
                folds = FoldList.Of(folds).Through(change!.Edits);
                lines = lines.Through(change, folds);
                above = above.Through(change);
                sums = lines.Hidden.Sums((change.After, above), AboveIn, before.Hidden, sums);
                TextSnapshot now = document.Snapshot;
                FoldLines fresh = new(now, folds);
                Assert.True(lines.Hidden.SequenceEqual(fresh.Hidden),
                    $"{where}: the lines carried hide {Said(lines.Hidden)}, where the regions hide {Said(fresh.Hidden)}");
                Assert.True(lines.Hidden.SameAs(fresh.Hidden) && fresh.Hidden.SameAs(lines.Hidden), $"{where}: the same ranges are told apart");
                Assert.True(lines.HiddenCount == fresh.HiddenCount, $"{where}: {lines.HiddenCount} lines carried as hidden, where {fresh.HiddenCount} are");
                RangeSums counted = fresh.Hidden.Sums((now, above), AboveIn);
                for (int k = 0; k <= fresh.Hidden.Count; k++)
                {
                    Assert.True(lines.Hidden.LinesBefore(k) == fresh.Hidden.LinesBefore(k),
                        $"{where}: {lines.Hidden.LinesBefore(k)} lines carried as hidden before range {k}, where {fresh.Hidden.LinesBefore(k)} are");
                    Assert.True(sums.Before(k) == counted.Before(k),
                        $"{where}: {sums.Before(k)} rows above lines carried as hidden before range {k}, where {counted.Before(k)} are");
                }
                for (int line = random.Next(7); line < now.LineCount; line += 7)
                {
                    Assert.True(lines.IsHidden(line) == fresh.IsHidden(line) && lines.Shown(line) == fresh.Shown(line) && lines.RowOf(line) == fresh.RowOf(line),
                        $"{where}: line {line} carried as on row {lines.RowOf(line)} behind line {lines.Shown(line)}, where it is on row {fresh.RowOf(line)} behind {fresh.Shown(line)}");
                    Assert.True(lines.LineOfRow(line) == fresh.LineOfRow(line), $"{where}: row {line} carried as line {lines.LineOfRow(line)}, where it is line {fresh.LineOfRow(line)}");
                }
                if (step % 30 == 29)
                {
                    // Folded otherwise, as a person folds and unfolds: read afresh, then carried again.
                    folds = [.. folds.Select(r => r with { Folded = random.Next(3) > 0 })];
                    lines = new FoldLines(now, folds);
                    sums = lines.Hidden.Sums((now, above), AboveIn);
                }
            }
        }
        (long fewKey, long fewBreak) = Edited(60);
        (long manyKey, long manyBreak) = Edited(6_000);
        Assert.True(manyKey <= fewKey, $"A key among 6,000 folded regions allocated {manyKey:N0} bytes carrying their lines, against {fewKey:N0} among 60: it read the folds again");
        Assert.True(manyBreak < fewBreak + (4 * 1024),
            $"A line break among 6,000 folded regions allocated {manyBreak:N0} bytes carrying their lines, against {fewBreak:N0} among 60, where the list of 94 runs takes about 3 KB: the ranges it did not reach were copied");

        static int AboveIn((TextSnapshot Text, RowAboveList Above) state, int first, int last) =>
            state.Above.CountBefore(last + 1 < state.Text.LineCount ? state.Text.GetLineStart(last + 1) : int.MaxValue) - state.Above.CountBefore(state.Text.GetLineStart(first));

        static string Said(IReadOnlyList<(int First, int Last)> ranges) => string.Join(" ", ranges.Select(r => $"{r.First}-{r.Last}"));

        // The least a key, and a line break, in the middle of a file of methods all folded allocates carrying their lines, of three.
        static (long Key, long Break) Edited(int methods)
        {
            StringBuilder source = new();
            for (int i = 0; i < methods; i++)
            {
                source.Append("    void M").Append(i).Append("()\n    {\n        int value;\n    }\n\n");
            }
            TextDocument document = new(source.ToString());
            TextSnapshot text = document.Snapshot;
            FoldList folds = FoldList.Of([.. Enumerable.Range(0, methods).Select(i => new FoldRegion(text.GetLine(i * 5).End, text.GetLine((i * 5) + 3).End, "{...}", Folded: true))]);
            FoldLines lines = new(text, folds);
            Assert.Equal(methods, lines.Hidden.Count);
            (long Key, long Break) least = (long.MaxValue, long.MaxValue);
            DocumentChangedEventArgs? change = null;
            document.ChangedFirst += (_, heard) => change = heard;
            // On the blank line between two methods in the middle, which no fold hides.
            int middle = text.GetLineStart(((methods / 2) * 5) + 4);
            for (int i = 0; i < 3; i++)
            {
                least.Key = Math.Min(least.Key, Carried("x"));
                least.Break = Math.Min(least.Break, Carried("\n"));
            }
            Assert.True(lines.Hidden.SequenceEqual(new FoldLines(document.Snapshot, folds).Hidden), $"The lines of {methods} folded methods carried through three keys and breaks are not those read afresh");
            return least;

            // What carrying the lines through text typed there allocates.
            long Carried(string typed)
            {
                document.Edit([new TextEdit(middle, 0, typed)], SelectionSet.Single(middle), SelectionSet.Single(middle + 1));
                folds = folds.Through(change!.Edits);
                long before = GC.GetAllocatedBytesForCurrentThread();
                lines = lines.Through(change, folds);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            }
        }
    }

    /// <summary>Regions of a text made at random, in the order they start: each from a place on a line to one on a later
    /// line or its own, some holding one inside, some starting where another ends, two in three folded.</summary>
    private static FoldRegion[] Nested(Random random, TextSnapshot text, int count)
    {
        List<FoldRegion> made = [];
        for (int i = 0; i < count; i++)
        {
            int line = random.Next(text.LineCount - 1);
            int last = Math.Min(text.LineCount - 1, line + random.Next(0, random.Next(4) == 0 ? 60 : 6));
            int start = random.Next(3) == 0 ? text.GetLineStart(line) + random.Next(text.GetLine(line).Length + 1) : text.GetLine(line).End;
            int end = random.Next(3) == 0 ? text.GetLineStart(last) + random.Next(text.GetLine(last).Length + 1) : text.GetLine(last).End;
            made.Add(new FoldRegion(Math.Min(start, end), Math.Max(start, end), "...", Folded: random.Next(3) > 0));
            if (last - line > 3 && random.Next(2) == 0)
            {
                made.Add(new FoldRegion(text.GetLine(line + 1).End, text.GetLine(last - 1).End, "...", Folded: random.Next(3) > 0));
            }
            if (random.Next(4) == 0 && last + 2 < text.LineCount)
            {
                made.Add(new FoldRegion(text.GetLine(last).End, text.GetLine(last + 2).End, "...", Folded: true));
            }
        }
        return [.. made.OrderBy(r => r.Start).ThenByDescending(r => r.End)];
    }

    /// <summary>Random edits (typing, line breaks, deletions within a line and across lines) to a file of rows above lines:
    /// after each, the list carried through it holds the rows a plain list moved row by row holds, by offset, word and
    /// count before every line's start; and an edit among twenty thousand rows allocates what one among two thousand does.</summary>
    private void Rows_above_lines_carried_through_random_edits_stand_where_each_edit_puts_them_and_an_edit_copies_the_runs_it_reaches()
    {
        Random random = new(1464);
        TextDocument document = new(Lines(3000));
        List<RowAbove> model = [.. Enumerable.Range(0, 3000).Where(i => i % 3 != 1).Select(i => Row(document.Snapshot, i))];
        RowAboveList list = RowAboveList.Of(model);
        document.ChangedFirst += (_, change) =>
        {
            list = list.Through(change);
            model = [.. model.Where(r => !TakenAway(change, r.Offset)).Select(r => r with { Offset = TextEditing.MapOffset(r.Offset, change.Edits, afterInsertions: true) })];
        };
        string[] typed = ["x", "\n", "    ", "int y;\n", ""];
        for (int step = 0; step < 200; step++)
        {
            TextSnapshot text = document.Snapshot;
            int at = random.Next(text.Length + 1);
            int length = random.Next(4) switch
            {
                0 => 0,
                1 => Math.Min(text.Length - at, random.Next(1, 4)),
                2 => Math.Min(text.Length - at, random.Next(10, 80)),
                _ => Math.Min(text.Length - at, random.Next(200, 900)),
            };
            document.Edit([new TextEdit(at, length, typed[random.Next(typed.Length)])], SelectionSet.Single(at), SelectionSet.Single(at));
            TextSnapshot now = document.Snapshot;
            Assert.True(list.Count == model.Count, $"Step {step} (seed 1464): {list.Count} rows above carried, where {model.Count} stand");
            int i = 0;
            foreach (RowAbove row in list)
            {
                Assert.True(row.Offset == model[i].Offset && row.Words[0].Text == model[i].Words[0].Text,
                    $"Step {step} (seed 1464): row {i} stands at {row.Offset} saying {row.Words[0].Text}, where it stands at {model[i].Offset} saying {model[i].Words[0].Text}");
                i++;
            }
            for (int line = random.Next(20); line < now.LineCount; line += 401)
            {
                int start = now.GetLineStart(line);
                Assert.True(list.CountBefore(start) == model.Count(r => r.Offset < start), $"Step {step} (seed 1464): {list.CountBefore(start)} rows above stand before line {line + 1}, where {model.Count(r => r.Offset < start)} do");
            }
        }
        long few = Edited(2_000);
        long many = Edited(20_000);
        Assert.True(many < few + 1024, $"An edit among 20,000 rows above lines allocated {many:N0} bytes, against {few:N0} among 2,000: the runs it did not reach were copied");

        // The least an edit in the middle of a file of rows above every line allocates carrying them, of three.
        static long Edited(int lines)
        {
            TextDocument document = new(Lines(lines));
            RowAboveList rows = RowAboveList.Of([.. Enumerable.Range(0, lines).Select(i => Row(document.Snapshot, i))]);
            long least = long.MaxValue;
            document.ChangedFirst += (_, change) =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                rows = rows.Through(change);
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            };
            int middle = document.Snapshot.GetLineStart(lines / 2) + 6;
            for (int i = 0; i < 3; i++)
            {
                document.Edit([new TextEdit(middle, 0, "x")], SelectionSet.Single(middle), SelectionSet.Single(middle + 1));
            }
            return least;
        }
    }

    /// <summary>Random runs of rows above lines set in the place of others, as a host sets what changed of a file's rows,
    /// among random edits that carry them: after each, the list holds the rows a plain list holds, by offset, word and count
    /// before a line's start, and draws otherwise than before; and setting one row among twenty thousand allocates what one
    /// among two thousand does.</summary>
    private void Rows_above_lines_set_in_the_place_of_others_among_random_edits_stand_as_a_plain_list_holds_them_and_copy_only_their_runs()
    {
        Random random = new(2651);
        TextDocument document = new(Lines(3000));
        List<RowAbove> model = [.. Enumerable.Range(0, 3000).Where(i => i % 3 != 1).Select(i => Row(document.Snapshot, i))];
        RowAboveList list = RowAboveList.Of(model);
        document.ChangedFirst += (_, change) =>
        {
            list = list.Through(change);
            model = [.. model.Where(r => !TakenAway(change, r.Offset)).Select(r => r with { Offset = TextEditing.MapOffset(r.Offset, change.Edits, afterInsertions: true) })];
        };
        for (int step = 0; step < 300; step++)
        {
            TextSnapshot text = document.Snapshot;
            if (step % 4 == 3)
            {
                int at = random.Next(text.Length + 1);
                document.Edit([new TextEdit(at, Math.Min(text.Length - at, random.Next(40)), random.Next(2) == 0 ? "\n    x" : "y")], SelectionSet.Single(at), SelectionSet.Single(at));
            }
            else
            {
                int index = random.Next(model.Count + 1);
                int count = random.Next(Math.Min(model.Count - index, random.Next(4) == 0 ? 300 : 3) + 1);
                int low = index == 0 ? -1 : model[index - 1].Offset;
                int high = index + count < model.Count ? model[index + count].Offset : text.Length + 1;
                List<RowAbove> rows = [.. Enumerable.Range(low + 1, Math.Max(0, high - low - 1)).OrderBy(_ => random.Next()).Take(random.Next(5)).Order()
                    .Select(offset => new RowAbove(offset, [new RowAboveWord($"set at step {step}")]))];
                RowAboveList before = list;
                list = list.Replaced(index, count, rows);
                model.RemoveRange(index, count);
                model.InsertRange(index, rows);
                Assert.True(RowAboveList.DrawnAlike(before, list) == (count == 0 && rows.Count == 0),
                    $"Step {step} (seed 2651): {count} rows from {index} set as {rows.Count} others drew {(count == 0 && rows.Count == 0 ? "otherwise" : "alike")}");
            }
            Assert.True(list.Count == model.Count, $"Step {step} (seed 2651): the list holds {list.Count} rows above lines, where {model.Count} stand");
            int i = 0;
            foreach (RowAbove row in list)
            {
                Assert.True(row.Offset == model[i].Offset && row.Words[0].Text == model[i].Words[0].Text,
                    $"Step {step} (seed 2651): row {i} stands at {row.Offset} saying {row.Words[0].Text}, where it stands at {model[i].Offset} saying {model[i].Words[0].Text}");
                i++;
            }
            Assert.True(RowAboveList.DrawnAlike(list, RowAboveList.Of(model)), $"Step {step} (seed 2651): the list draws otherwise than its rows made whole");
            TextSnapshot now = document.Snapshot;
            for (int line = random.Next(20); line < now.LineCount; line += 401)
            {
                int start = now.GetLineStart(line);
                Assert.True(list.CountBefore(start) == model.Count(r => r.Offset < start), $"Step {step} (seed 2651): {list.CountBefore(start)} rows above stand before line {line + 1}, where {model.Count(r => r.Offset < start)} do");
            }
        }
        long few = Set(2_000);
        long many = Set(20_000);
        Assert.True(many < few + 1024, $"Setting one row above a line among 20,000 allocated {many:N0} bytes, against {few:N0} among 2,000: the runs it did not reach were copied");

        // The least setting one row in the middle of a file of rows above every line allocates, of three.
        static long Set(int lines)
        {
            TextSnapshot text = new TextDocument(Lines(lines)).Snapshot;
            RowAboveList rows = RowAboveList.Of([.. Enumerable.Range(0, lines).Select(i => Row(text, i))]);
            RowAbove[] one = [new RowAbove(text.GetLineStart(lines / 2) + 4, [new RowAboveWord("1 usage")])];
            long least = long.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                rows = rows.Replaced(lines / 2, 1, one);
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            return least;
        }
    }

    private static string Lines(int count)
    {
        StringBuilder text = new();
        for (int i = 0; i < count; i++)
        {
            text.Append("    int value").Append(i).Append(";\n");
        }
        return text.ToString();
    }

    private static RowAbove Row(TextSnapshot text, int line) => new(text.GetLineStart(line) + 4, [new RowAboveWord($"{line} usages")]);

    private static bool TakenAway(DocumentChangedEventArgs change, int offset) =>
        change.Edits.Any(e => e.Start <= offset && offset < e.End && change.Before.GetLineFromOffset(e.Start) != change.Before.GetLineFromOffset(e.End));

    /// <summary>Where region <paramref name="index"/> starts: forty characters past the one before, each 200 long.</summary>
    private static int Start(int index) => index * 40;

    private static FoldRegion[] Regions(int count, int[] folded) =>
        [.. Enumerable.Range(0, count).Select(i => new FoldRegion(Start(i), Start(i) + 200, "{...}", Folded: folded.Contains(i)))];
}
