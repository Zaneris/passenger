using Passenger.Editor;
using Passenger.TestTables;
using Passenger.Text;

namespace Passenger.UnitTests.Editor;

/// <summary>The blocks the indentation guides are drawn down, as each way of reading a language finds them.</summary>
public class CodeBlocksTests
{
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
            ("a block in a call's brackets is at its opening bracket's depth, as rainbow braces count it", BlockReading.Brackets,
                "void M()\n{\n    items.ForEach(item =>\n    {\n        Use(item);\n    });\n}", None, 4, [new(1, 5, 0, 0), new(3, 4, 4, 2)]),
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

    [Fact]
    public void A_blank_line_is_passed_by_every_guide_and_a_directive_by_none()
    {
        TextSnapshot text = TextSnapshot.From("class C\n{\n#if DEBUG\n    void M()\n\n        Work();\n#endif\n}");
        CodeBlocks read = new();
        read.Read(text, [], BlockReading.Brackets, 0, 7, 4);
        Assert.Equal(int.MaxValue, read.Width(4));
        Assert.Equal(0, read.Width(2));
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
