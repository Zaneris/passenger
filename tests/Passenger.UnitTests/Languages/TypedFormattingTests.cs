using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.UnitTests.Languages;

/// <summary>A ';' or a '}' just typed in C# is formatted around only where it is the code's own and ends something: a
/// statement's or a declaration's ';', a block's '}'; never a ';' of a for loop's header, nor one or a '}' in a string,
/// a comment or a branch left out. A block a line break opened is laid out only where the caret stands on a line of its
/// own between the code's own '{' and its '}', with nothing else between.</summary>
public sealed class TypedFormattingTests
{
    private const string Code = """
        using System;

        static class Loop
        {
            static int field=1;

            static void Run()
            {
                for (var i=0;i<10;i+=1)
                {
                    var x=i+1;
                }
                var named=$"{field}";
                var text="a;b}";
                // x=1; y}
                /* x=2; } */
                var list=new int[] { 1,2 };
        #if NEVER
                var gone=3;
        #endif
            }
        }
        """;

    [Fact]
    public void A_character_or_a_block_is_laid_out_only_where_the_code_ends_or_opens_it() => Cases.All(
        ("a character is formatted around only where the code ends something with it", () => Cases.Each(
        [
            ("field=1;", true),
            ("var x=i+1;\n        }", true),
            ("for (var i=0;", false),
            ("\"a;b}", false),
            ("// x=1;", false),
            ("/* x=2; }", false),
            ("var gone=3;", false),
        ], row =>
        {
            int caret = Code.IndexOf(row.Item1, StringComparison.Ordinal) + row.Item1.Length;
            ParsedText parsed = new(CSharpParsing.Parse(Code), TextSnapshot.From(Code));
            char typed = Code[caret - 1];
            Assert.True(TypedFormatting.Formats(parsed, caret, typed) == row.Item2,
                $"The '{typed}' ending \"{row.Item1}\" would {(row.Item2 ? "not " : "")}be formatted around");
        })),
        ("a block is laid out only where the caret stands alone between the code's own braces", () => Cases.Each(
        [
            ("var item = new() {\n    |\n};", true),
            ("var items = new[] {\r\n    |\r\n};", true),
            ("var item = new() {\n    // kept\n    |\n};", false),
            ("var text = $\"{\n    |\n}\";", false),
        ], row =>
        {
            string body = row.Item1;
            string code = "static class Opened\n{\n    static void Run()\n    {\n        " + body.Replace("|", "", StringComparison.Ordinal) + "\n    }\n}\n";
            int caret = code.IndexOf(body[..body.IndexOf('|', StringComparison.Ordinal)], StringComparison.Ordinal) + body.IndexOf('|', StringComparison.Ordinal);
            ParsedText parsed = new(CSharpParsing.Parse(code), TextSnapshot.From(code));
            Assert.True(TypedFormatting.OpensBlock(parsed, caret) == row.Item2, $"The block around the caret in \"{body}\" would {(row.Item2 ? "not " : "")}be laid out");
        })),
        ("no block is laid out at the file's ends", () =>
        {
            const string Braces = "class A\n{\n}";
            ParsedText parsed = new(CSharpParsing.Parse(Braces), TextSnapshot.From(Braces));
            Assert.False(TypedFormatting.OpensBlock(parsed, 0), "A block was laid out at the file's start");
            Assert.False(TypedFormatting.OpensBlock(parsed, Braces.Length), "A block was laid out at the file's end");
        }),
        ("a line break goes a level in on an unfinished statement's first line and back to the statement after the ';' that ends it on a later line", () => Cases.Each(
        [
            // #2014's chain: Enter after its start goes a level in, after its ';' back to the statement.
            ("serviceCollection\n|", "    "),
            ("serviceCollection\n    .AddLogging()\n    .AddCors();\n|", ""),
            ("serviceCollection\n|.AddLogging();", "    "),
            ("var query = from x in items\n|", "    "),
            ("var total = 1 +\n|", "    "),
            ("if (ready)\n    Run();\n|", ""),
            ("if (ready)\n    Run();\nelse\n    Stop();\n|", ""),
            ("Run(1,\n    2);\n|", ""),
            // Enter's own indentation stays: a continuation line, a one-line statement, brackets, bodies to come.
            ("serviceCollection\n    .AddLogging()\n|", null),
            ("var x = 1;\n|", null),
            ("Run(\n|", null),
            ("if (ready)\n|", null),
            ("while (ready)\n|", null),
            ("items.ForEach(x =>\n|", null),
            ("done:\n|", null),
            ("for (var i = 0;\n|", null),
            ("var text = \"\"\"\n    a\n|", null),
            ("/* a\n|", null),
            ("var s = \"a;\n|", null),
            ("// a\n|", null),
        ], row =>
        {
            string body = row.Item1;
            string prefix = "static class Chained\n{\n    static void Run()\n    {\n        ";
            int mark = body.IndexOf('|', StringComparison.Ordinal);
            string written = body.Replace("|", "", StringComparison.Ordinal).Replace("\n", "\n        ", StringComparison.Ordinal);
            int caret = prefix.Length + body[..mark].Replace("\n", "\n        ", StringComparison.Ordinal).Length;
            string code = prefix + written + "\n    }\n}\n";
            ParsedText parsed = new(CSharpParsing.Parse(code), TextSnapshot.From(code));
            string? indent = TypedFormatting.LineBreakIndent(parsed, caret, new IndentOptions());
            string? expected = row.Item2 is { } relative ? "        " + relative : null;
            Assert.True(indent == expected, $"The line after \"{body}\" took {(indent is null ? "Enter's own" : $"'{indent}'")}, not {(expected is null ? "Enter's own" : $"'{expected}'")}");
        })),
        ("a declaration's expression body ended on a later line goes back to the declaration", () =>
        {
            const string Members = "static class Bodied\n{\n    static int Answer =>\n        42;\n    \n}\n";
            ParsedText parsed = new(CSharpParsing.Parse(Members), TextSnapshot.From(Members));
            int caret = Members.IndexOf("42;\n", StringComparison.Ordinal) + "42;\n    ".Length;
            Assert.Equal("    ", TypedFormatting.LineBreakIndent(parsed, caret, new IndentOptions()));
        }));
}
