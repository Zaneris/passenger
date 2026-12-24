using System.Globalization;
using Passenger.Editor;
using Passenger.TestTables;
using Passenger.Text;

namespace Passenger.UnitTests.Editor;

/// <summary>The blocks the indentation guides are drawn down, as each way of reading a language finds them.</summary>
public class CodeBlocksTests
{
    [Fact]
    public void Sticky_headers_keep_the_outer_class_past_hundreds_of_methods_and_take_the_closest_levels()
    {
        TextSnapshot text = TextSnapshot.From("class C\n{\n" +
            string.Concat(Enumerable.Repeat("    void M()\n    {\n        Work();\n    }\n", 250)) + "}");
        List<FoldRegion> folds = [new(text.GetLine(0).End, text.Length, "")];
        for (int line = 2; line < 1002; line += 4)
        {
            folds.Add(new(text.GetLine(line).End, text.GetLine(line + 3).End, ""));
        }
        CodeBlocks scopes = new();
        scopes.Read(text, FoldList.Of(folds), BlockReading.Brackets, 998, 1002, 4);
        Span<int> headers = stackalloc int[5];
        Assert.Equal(2, scopes.Headings(text, 1000, 4, headers));
        Assert.Equal(0, headers[0]);
        Assert.Equal(998, headers[1]);
        Assert.Equal(1, scopes.Headings(text, 1000, 4, headers[..1]));
        Assert.Equal(998, headers[0]);
        Assert.Equal(1, scopes.Headings(text, 998, 4, headers));
        Assert.Equal(0, headers[0]);
        Assert.Equal(0, scopes.Headings(text, 1000, 4, []));
        // Two blocks opened on one line are one header.
        folds.Insert(1, new(text.GetLine(0).End, text.GetLine(1001).End, ""));
        scopes.Read(text, FoldList.Of(folds), BlockReading.Brackets, 998, 1002, 4);
        Assert.Equal(2, scopes.Headings(text, 1000, 4, headers));
    }

    [Fact]
    public void A_brace_on_its_own_pins_the_declaration_and_repeated_lookups_allocate_nothing()
    {
        TextSnapshot text = TextSnapshot.From("class C\n{\n    void Work()\n    {\n        Save();\n    }\n}");
        CodeBlocks scopes = new();
        scopes.Read(text, [], BlockReading.Brackets, 0, 6, 4);
        Span<int> headers = stackalloc int[5];
        Assert.Equal(2, scopes.Headings(text, 4, 4, headers));
        Assert.Equal(0, headers[0]);
        Assert.Equal(2, headers[1]);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int total = 0;
        for (int i = 0; i < 10000; i++)
        {
            total += scopes.Headings(text, 4, 4, headers);
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(20000, total);
        Assert.Equal(0, bytes);
    }

    /// <summary>What is pinned over a block's code is the line its heading begins on: a signature's first line where it runs
    /// over several, the declaration over a brace of its own, and nothing for a bare pair of brackets.</summary>
    [Fact]
    public void A_blocks_heading_is_the_line_it_begins_on_however_many_it_runs_over() =>
        Cases.Each(new (string Holds, BlockReading Reading, string Source, int Line, int[] Headings)[]
        {
            ("a signature over several lines, the bracket closing it on its own", BlockReading.Brackets, "function shop(\n  a,\n  b\n) {\n  if (a) {\n    sell();\n  }\n}", 5, [0, 4]),
            ("a signature whose last line closes a bracket within it", BlockReading.Brackets, "function Shop({\n  a,\n  b,\n}: Props) {\n  sell();\n}", 4, [0]),
            ("an else beside the brace it follows is its own", BlockReading.Brackets, "if (a) {\n  b();\n} else {\n  c();\n}", 3, [2]),
            ("a brace of its own under a heading over two lines", BlockReading.Brackets, "void M(int a,\n       int b)\n{\n    Sell();\n}", 3, [0]),
            ("a bare block after a statement has none", BlockReading.Brackets, "void M() {\n    Open();\n    {\n        Sell();\n    }\n}", 3, [0]),
            ("an object in a list has none of its own", BlockReading.Brackets, "{\n  \"items\": [\n    {\n      \"a\": 1\n    },\n    {\n      \"b\": 2\n    }\n  ]\n}", 6, [1]),
            ("a def whose arguments run over lines", BlockReading.Colons, "def sell(\n    a,\n):\n    run()", 3, [0]),
        }, row =>
        {
            TextSnapshot text = TextSnapshot.From(row.Source);
            CodeBlocks read = new();
            read.Read(text, [], row.Reading, 0, text.LineCount - 1, 4);
            int[] headings = new int[5];
            Assert.Equal(row.Headings, headings[..read.Headings(text, row.Line, 4, headings)]);
        }, row => row.Holds);

    [Fact]
    public void Each_reading_finds_the_blocks_its_languages_write_and_none_where_they_mean_nothing() =>
        Cases.Each(new (string Holds, BlockReading Reading, string Source, Func<TextSnapshot, FoldRegion[]> Folds, int Tab, CodeBlock[] Blocks)[]
        {
            ("a fold keeps its opening across a directive and a blank line, a tab counted to its stop", BlockReading.Brackets,
                "class C\n{\n#if DEBUG\n\t  void M()\n\t  {\n\n\t      Work();\n\t  }\n#endif\n}",
                text => [new(text.GetLine(0).End, text.Length, ""), new(text.GetLine(3).End, text.GetLine(7).End, "")], 4,
                [new(0, 9, 0, 0), new(3, 7, 6, 1)]),
            ("a raw string ending a block is the block's", BlockReading.Brackets,
                "{\n    var s = \"\"\"\n        text\n        \"\"\";\n}", None, 4, [new(0, 3, 0, 0)]),
            ("brackets in a comment or a raw string open nothing", BlockReading.Brackets,
                "{\n  /* {\n    {\n  */\n  \"\"\"\n    [\n  \"\"\"\n  [\n    1\n  ]\n}", None, 4, [new(0, 9, 0, 0), new(7, 8, 2, 1)]),
            ("a label or a case breaks no block, a selector opens one", BlockReading.Brackets,
                "#main {\n  a {\n  case 1:\n    b;\n  }\n}", None, 2, [new(0, 4, 0, 0), new(1, 3, 2, 1)]),
            ("an element whose attributes run on has its own extent", BlockReading.Elements,
                "<Project>\n  <Item\n    Include=\"a\"\n    Name=\"b\" />\n</Project>", text => [new(9, text.Length, "", Kind: FoldKind.Tag)], 2,
                [new(0, 4, 0, 0), new(1, 3, 2, 1)]),
            ("a colon opens a block", BlockReading.Colons, "def run():\n  if ready:\n    work()\nrun()", None, 2, [new(0, 2, 0, 0), new(1, 2, 2, 1)]),
            ("deeper lines make a block", BlockReading.Indentation, "BEGIN\n  IF @ready = 1\n    EXEC work\nEND", None, 2,
                [new(0, 2, 0, 0), new(1, 2, 2, 1)]),
            ("aligned arguments are no block", BlockReading.Indentation, "Send(first,\n     second);\nnext", None, 2, []),
            ("a list at its parent's indent is inside it", BlockReading.Yaml, "service:\n  ports:\n  - 8080\nother: true", None, 2,
                [new(0, 2, 0, 0), new(1, 2, 2, 1)]),
            ("a list's next item stands beside the one before, not inside it", BlockReading.Yaml,
                "steps:\n  - uses: a\n    with: b\n  - name: c\n    run: d", None, 2, [new(0, 4, 0, 0), new(1, 2, 2, 1), new(3, 4, 2, 1)]),
            ("a block ends at its last line of code, and a leaf before a blank line opens none", BlockReading.Yaml,
                "a:\n  b: 1\n\nc: 2", None, 2, [new(0, 1, 0, 0)]),
            ("a comment between blocks after a blank line belongs to neither", BlockReading.Yaml,
                "a:\n  b:\n    c: 1\n\n# note\nd: 2", None, 2, [new(0, 2, 0, 0), new(1, 2, 2, 1)]),
            ("a scenario is inside its feature", BlockReading.Gherkin,
                "Feature: Search\n  Scenario: Empty query\n    Given a blank field\nFeature: Replace", None, 2, [new(0, 2, 0, 0), new(1, 2, 2, 1)]),
            ("prose has none, a fence's code has its own", BlockReading.Fenced,
                "Paragraph\n    indented\n```cs\nif (ready) {\n    Send(first,\n         second);\n}\n```", None, 4, [new(3, 5, 0, 0)]),
            ("a flat list has none", BlockReading.None, "a\n  b\n    c", None, 2, []),
        }, row =>
        {
            TextSnapshot text = TextSnapshot.From(row.Source);
            CodeBlocks read = new();
            read.Read(text, row.Folds(text), row.Reading, 0, text.LineCount - 1, row.Tab);
            Assert.Equal(row.Blocks, read.Blocks);
        }, row => row.Holds);

    private static FoldRegion[] None(TextSnapshot text) => [];

    /// <summary>Where the highlighter colours brackets by depth, each block's depth is its opening bracket's, wherever the
    /// reading begins; and the language's folds are its blocks whatever the lines above them read as: one begun far above,
    /// one after a heading over several lines, one beside the block ending on its line, one after a string the reading
    /// began inside.</summary>
    [Fact]
    public void A_block_takes_its_opening_brackets_depth_and_a_fold_is_a_block_wherever_the_reading_begins()
    {
        string methods = string.Concat(Enumerable.Range(0, 150).Select(i => $"    void M{i}()\n    {{\n    }}\n"));
        string prose = string.Concat(Enumerable.Repeat("    } {\n", 140));
        Cases.Each(new (string Holds, string Source, Func<TextSnapshot, FoldRegion[]> Folds, string From, CodeBlock[] Blocks)[]
        {
            ("a block in a call's brackets is at its opening bracket's depth, as rainbow braces count it",
                "void M()\n{\n    items.ForEach(item =>\n    {\n        Use(item);\n    });\n}", None, "void", [new(1, 5, 0, 0), new(3, 4, 4, 2)]),
            ("a bracket ending its line is the block's, the bracket beginning the next line one inside it",
                "if (a) {\n    b(new[] {\n        { 1 },\n    });\n}", None, "if", [new(0, 3, 0, 0), new(1, 2, 4, 2)]),
            ("a fold after a heading over several lines stands where its closing line does, at the depth of its bracket",
                "class C\n{\n    void M(int a,\n        int b)\n    {\n        a++;\n    }\n}", text => [Fold(text, 0, 7), Fold(text, 3, 6)], "class",
                [new(0, 7, 0, 0), new(3, 6, 4, 1)]),
            ("a fold beginning where another ends stands beside it",
                "Run(first =>\n{\n    A();\n}, second =>\n{\n    B();\n});", text => [Fold(text, 0, 3), Fold(text, 3, 6)], "Run", [new(0, 3, 0, 1), new(3, 6, 0, 1)]),
            ("a fold begun more folds above than a screen holds still holds its lines",
                "class C\n{\n" + methods + "    void Deep()\n    {\n        Work();\n    }\n}",
                text => [Fold(text, 0, 456), .. Enumerable.Range(0, 150).Select(i => Fold(text, 2 + (i * 3), 4 + (i * 3))), Fold(text, 452, 455)], "        Work",
                [new(0, 456, 0, 0), new(452, 455, 4, 1)]),
            ("a fold after a string the reading began inside is a block, the string's own lines none",
                "var s = \"\"\"\n" + prose + "    \"\"\";\nvoid M()\n{\n    Work();\n}", text => [Fold(text, 142, 145)], "    Work", [new(142, 145, 0, 0)]),
        }, row =>
        {
            TextSnapshot text = TextSnapshot.From(row.Source);
            int from = text.GetLineFromOffset(row.Source.IndexOf(row.From, StringComparison.Ordinal));
            FoldRegion[] folds = row.Folds(text);
            foreach (IReadOnlyList<FoldRegion> held in (IReadOnlyList<FoldRegion>[])[folds, FoldList.Of(folds)])
            {
                CodeBlocks read = new();
                read.Read(text, held, BlockReading.Brackets, from, text.LineCount - 1, 4, new Depths());
                Assert.Equal(row.Blocks, read.Blocks.Where(b => b.Last >= from));
            }
        }, row => row.Holds);
    }

    /// <summary>A reading begun inside a string over many lines, as the highlighter tells its lines, reads none of them as
    /// code: the block after the string is found, in the function begun above the string, and what the string says opens
    /// none; in Markdown, whose string is a fence's code, that code is what is read.</summary>
    [Fact]
    public void A_reading_begun_inside_a_string_passes_the_strings_lines_as_the_highlighter_tells_them()
    {
        string source = "def a():\n    \"\"\"Doc\n" + string.Concat(Enumerable.Repeat("    for each:\n        prose\n", 100)) + "    \"\"\"\n    if ready:\n        run()\n";
        TextSnapshot text = TextSnapshot.From(source);
        int run = text.GetLineFromOffset(source.IndexOf("        run", StringComparison.Ordinal));
        CodeBlocks read = new();
        read.Read(text, [], BlockReading.Colons, run, run, 4, new Strings(2, run - 2));
        CodeBlock[] below = [new(0, run, 0, 0), new(run - 1, run, 4, 1)];
        Assert.Equal(below, read.Blocks.Where(b => b.Last >= run));

        // In Markdown the string is a fence's code: begun inside it, the code is read and the prose after its end is not.
        string fence = "```py\n" + string.Concat(Enumerable.Repeat("pass\n", 140)) + "if ready:\n    run()\n```\nprose:\n    more\n";
        text = TextSnapshot.From(fence);
        read.Read(text, [], BlockReading.Fenced, 141, text.LineCount - 1, 4, new Strings(1, 143));
        CodeBlock[] fenced = [new(141, 142, 0, 0)];
        Assert.Equal(fenced, read.Blocks);
    }

    /// <summary>Read by indentation, the blocks begun far above the lines read still hold them (a YAML file's first key,
    /// three thousand lines up, and a list's parent at the list's own indent), found once: read again after a change
    /// below them they cost the lines asked for, not the lines up to them, and after a change above they are found anew.</summary>
    [Fact]
    public void Blocks_read_by_indentation_begun_far_above_hold_their_lines_and_are_found_once()
    {
        string source = "jobs:\n  build:\n    steps:\n" + string.Concat(Enumerable.Range(0, 1000).Select(i => $"    - name: step {i}\n      run: |\n        make {i}\n")) + "  last: true\n";
        TextSnapshot text = TextSnapshot.From(source);
        CodeBlocks read = new();
        (int Opening, int Column)[] Above() => [.. read.Blocks.Where(b => b.Opening < 2900 && b.Last >= 2950).Select(b => (b.Opening, b.Column))];
        long Sought(TextSnapshot of)
        {
            long before = TextSnapshot.LinesSought;
            read.Read(of, [], BlockReading.Yaml, 2900, 2950, 2);
            return TextSnapshot.LinesSought - before;
        }

        (int Opening, int Column)[] whole = [(0, 0), (1, 2), (2, 4)];
        long first = Sought(text);
        Assert.Equal(whole, Above());

        TextSnapshot below = text.Replace(text.GetLineStart(2940), 0, "#");
        read.Edited(text.GetLineStart(2940));
        long again = Sought(below);
        Assert.Equal(whole, Above());
        Assert.True(again * 4 < first, $"Read again after a change below them, the blocks above cost {again} lines sought where finding them cost {first}: they were looked for again");

        TextSnapshot above = below.Replace(0, "jobs:".Length, "# off");
        read.Edited(0);
        read.Read(above, [], BlockReading.Yaml, 2900, 2950, 2);
        (int Opening, int Column)[] left = [(1, 2), (2, 4)];
        Assert.Equal(left, Above());
    }

    /// <summary>A highlighter telling the lines that begin inside a string: those from one line to another.</summary>
    private sealed class Strings(int first, int last) : IBraceMatcher
    {
        public BracePair? PairAt(TextSnapshot text, int offset, bool far = false) => null;

        public bool? BeginsInString(TextSnapshot text, int line) => line >= first && line <= last;
    }

    /// <summary>A fold of whole lines, from the end of its first line to the end of its last.</summary>
    private static FoldRegion Fold(TextSnapshot text, int first, int last) => new(text.GetLine(first).End, text.GetLine(last).End, "");

    /// <summary>The brackets open before a place, counted from the text's start: what a highlighter colouring them by depth answers.</summary>
    private sealed class Depths : IBraceMatcher
    {
        public BracePair? PairAt(TextSnapshot text, int offset, bool far = false) => null;

        public int? DepthAt(TextSnapshot text, int offset)
        {
            int depth = 0;
            for (int i = 0; i < offset; i++)
            {
                depth += text[i] is '(' or '[' or '{' ? 1 : text[i] is ')' or ']' or '}' ? -1 : 0;
            }
            return depth;
        }
    }

    [Fact]
    public void A_blank_line_is_passed_by_every_guide_and_a_directive_by_none()
    {
        TextSnapshot text = TextSnapshot.From("class C\n{\n#if DEBUG\n    void M()\n\n        Work();\n#endif\n}");
        CodeBlocks read = new();
        read.Read(text, [], BlockReading.Brackets, 0, 7, 4);
        Assert.Equal(int.MaxValue, read.Width(4));
        Assert.Equal(0, read.Width(2));
    }

    /// <summary>A line holding only a line break Roslyn counts and the editor doesn't (a lone carriage return, U+0085, U+2028,
    /// U+2029), or a form feed, holds no code in any reading, read from the top or from far below, where the blocks above
    /// are looked for: it opens and closes no block, as an empty line in its place does, a fold begun on it too; it shows its
    /// mark at its indent, so no guide crosses it there.</summary>
    [Fact]
    public void A_line_holding_only_a_break_roslyn_counts_holds_no_code_in_any_reading()
    {
        static string Filler(string line) => string.Concat(Enumerable.Repeat(line, 150));
        Cases.Each(new (string Holds, BlockReading Reading, string Source, Func<TextSnapshot, FoldRegion[]> Folds)[]
        {
            ("none", BlockReading.None, "a\n\n  b", None),
            ("indentation", BlockReading.Indentation, "BEGIN\n\n  IF @ready = 1\n\n" + Filler("    EXEC work\n") + "    EXEC last\nEND", None),
            ("brackets", BlockReading.Brackets, "class C\n{\n\n    void M()\n    {\n\n" + Filler("        Work();\n") + "    }\n}", None),
            ("brackets, a fold begun on the line", BlockReading.Brackets, "void M()\n\n{\n    Work();\n}", text => [Fold(text, 1, 4)]),
            ("elements", BlockReading.Elements, "<Project>\n\n  <Item>\n\n" + Filler("    <Name />\n") + "  </Item>\n</Project>", None),
            ("colons", BlockReading.Colons, "class A:\n\n    def b(self):\n\n" + Filler("        work()\n") + "        last()\nrun()", None),
            ("yaml", BlockReading.Yaml, "jobs:\n\n  build:\n\n" + Filler("    - run: make\n") + "other: true", None),
            ("gherkin", BlockReading.Gherkin, "Feature: Search\n\n  Scenario: Empty\n\n" + Filler("    Given a blank field\n") + "Feature: Replace", None),
            ("fenced", BlockReading.Fenced, "```py\nif ready:\n\n" + Filler("    run()\n") + "```\nprose", None),
        }, row =>
        {
            TextSnapshot blank = TextSnapshot.From(row.Source);
            foreach (char only in (char[])['\r', '\u0085', '\u2028', '\u2029', '\f'])
            {
                TextSnapshot written = TextSnapshot.From(row.Source.Replace("\n\n", $"\n{only}\r\n", StringComparison.Ordinal));
                foreach (int start in (int[])[0, blank.LineCount - 3])
                {
                    (CodeBlock[] Blocks, int[] Widths) Read(TextSnapshot text)
                    {
                        CodeBlocks read = new();
                        read.Read(text, row.Folds(text), row.Reading, start, text.LineCount - 1, 4);
                        return ([.. read.Blocks], row.Reading == BlockReading.None ? [] : [.. Enumerable.Range(start, text.LineCount - start).Select(read.Width)]);
                    }
                    (CodeBlock[] Blocks, int[] Widths) found = Read(written);
                    (CodeBlock[] Blocks, int[] Widths) empty = Read(blank);
                    int[] widths = [.. empty.Widths.Select((width, i) => written.GetLineText(start + i) is [char alone] && alone == only ? 0 : width)];
                    string named = ((int)only).ToString("X4", CultureInfo.InvariantCulture);
                    Assert.True(empty.Blocks.SequenceEqual(found.Blocks),
                        $"With U+{named} alone on a line, read from line {start}, the blocks were {string.Join(", ", found.Blocks)} where an empty line gives {string.Join(", ", empty.Blocks)}: a guide stops or stands where the code gives none");
                    Assert.True(widths.SequenceEqual(found.Widths),
                        $"With U+{named} alone on a line, read from line {start}, its width was not its indent: a guide crosses the mark it shows, or stops short of it");
                }
            }
        }, row => row.Holds);
    }

    [Fact]
    public void A_warm_window_in_ten_thousand_lines_reuses_its_storage()
    {
        TextSnapshot text = TextSnapshot.From(string.Concat(Enumerable.Repeat("if ready:\n    run()\n", 5000)));
        CodeBlocks read = new();
        read.Read(text, [], BlockReading.Colons, 5000, 5100, 4);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int line = 5000; line < 5100; line++)
        {
            read.Read(text, [], BlockReading.Colons, line, line + 100, 4);
        }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Contains(read.Blocks, b => b.Opening == 5100);
    }
}
