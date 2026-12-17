using Passenger.Editor;
using Passenger.Text;

namespace Passenger.UnitTests.Editor;

public class CodeBlocksTests
{
    [Fact]
    public void Language_ranges_keep_their_opening_across_directives_and_blank_lines()
    {
        TextSnapshot text = TextSnapshot.From("class C\n{\n#if DEBUG\n\t  void M()\n\t  {\n\n\t      Work();\n\t  }\n#endif\n}");
        CodeBlocks result = new();
        result.Read(text, [new(text.GetLine(0).End, text.Length, ""), new(text.GetLine(3).End, text.GetLine(7).End, "")], "csharp", 0, 9, 4);
        Assert.Equal([new CodeBlock(0, 9, 0, 0), new CodeBlock(3, 7, 6, 1)], result.Blocks);
        Assert.Equal(int.MaxValue, result.Width(5));
        Assert.Equal(0, result.Width(8));
    }

    [Fact]
    public void Prose_and_aligned_arguments_have_no_guide()
    {
        TextSnapshot text = TextSnapshot.From("Paragraph\n    indented\n```cs\nif (ready) {\n    Send(first,\n         second);\n}\n```");
        CodeBlocks result = new();
        result.Read(text, [], "markdown", 0, 7, 4);
        Assert.Equal(new CodeBlock(3, 5, 0, 0), Assert.Single(result.Blocks));
        foreach (string language in new[] { "plaintext", "csv", "log", "git-commit", "diff", "ignore", "dotenv", "properties", "ini", "patch" })
        {
            Assert.False(CodeBlocks.Supports(language));
        }
    }

    [Fact]
    public void Markup_attributes_and_nested_elements_have_separate_extents()
    {
        foreach (string language in new[] { "xml", "xaml", "msbuild", "html", "razor" })
        {
            TextSnapshot text = TextSnapshot.From("<Project>\n  <Item\n    Include=\"a\"\n    Name=\"b\" />\n</Project>");
            CodeBlocks result = new();
            result.Read(text, [new(9, text.Length, "", Kind: FoldKind.Tag)], language, 0, 4, 2);
            Assert.Equal([new CodeBlock(0, 4, 0, 0), new CodeBlock(1, 3, 2, 1)], result.Blocks);
        }
    }

    [Fact]
    public void Braces_inside_comments_and_raw_text_do_not_open_blocks()
    {
        foreach (string language in new[] { "csharp", "json", "javascript", "typescript", "css", "scss", "less", "graphql", "proto", "gdshader" })
        {
            TextSnapshot text = TextSnapshot.From("{\n  /* {\n    {\n  */\n  \"\"\"\n    [\n  \"\"\"\n  [\n    1\n  ]\n}");
            CodeBlocks result = new();
            result.Read(text, [], language, 0, 10, 4);
            Assert.Equal([new CodeBlock(0, 9, 0, 0), new CodeBlock(7, 8, 2, 1)], result.Blocks);
        }
    }

    [Fact]
    public void Indentation_and_scenarios_keep_their_parent()
    {
        foreach (string language in new[] { "python", "gdscript", "fsharp", "vb", "sql", "cql", "shellscript", "code", "yaml", "gherkin" })
        {
            TextSnapshot text = TextSnapshot.From("Feature: A:\n  Scenario: B:\n    Given a value\nNext");
            CodeBlocks result = new();
            result.Read(text, [], language, 0, 3, 2);
            Assert.Equal([new CodeBlock(0, 2, 0, 0), new CodeBlock(1, 2, 2, 1)], result.Blocks);
        }
    }

    [Fact]
    public void A_warm_window_in_ten_thousand_lines_reuses_its_storage()
    {
        TextSnapshot text = TextSnapshot.From(string.Concat(Enumerable.Repeat("if ready:\n    run()\n", 5000)));
        CodeBlocks result = new();
        result.Read(text, [], "python", 5000, 5100, 4);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int line = 5000; line < 5100; line++)
        {
            result.Read(text, [], "python", line, line + 100, 4);
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, bytes);
        Assert.Contains(result.Blocks, b => b.Opening == 5100);
    }
}
