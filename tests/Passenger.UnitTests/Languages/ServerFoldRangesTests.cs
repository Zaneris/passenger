using Passenger.Editor;
using Passenger.Languages;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.UnitTests.Languages;

/// <summary>A language server's folding ranges laid as the editor's own regions, each from the end of its first line: as
/// Razor answers a component (its markup's elements by the HTML server's lines, its C# and its own blocks ended past their
/// closers), an element taking in its end tag, a block its closing brace, but a line whose code goes on past either left
/// showing; the HTML server's comments, regions, start tags over several lines and embedded style and script; CSS's and
/// TypeScript's ranges by whole lines taking in their closers, a run of line comments left to the grammar; lines the server
/// counts apart from the editor's, and what folds no line passed over.</summary>
public sealed class ServerFoldRangesTests
{
    /// <summary>A component as Razor answers it: the HTML server's ranges end on the line before their end tag, Roslyn's and
    /// Razor's own past their closer, a member's body named Roslyn's way, and an initializer and an argument list ending
    /// before <c>).ToArray();</c>.</summary>
    private const string Component = "@page \"/orders\"\n\n<table class=\"orders\">\n    <tbody>\n        @foreach (var order in orders)\n        {\n"
        + "            <tr>\n                <td>@order.Id</td>\n            </tr>\n        }\n    </tbody>\n</table>\n\n@code {\n    private Order[] orders = [];\n\n"
        + "    private void Load()\n    {\n        orders = Enumerable.Range(1, 3).Select(i => new Order\n        {\n            Id = i\n        }).ToArray();\n"
        + "    }\n}\n";

    private static readonly LspFoldingRange[] ComponentRanges =
    [
        new(4, 38, 9, 9, null),
        new(19, 9, 21, 9, null),
        new(18, 61, 21, 10, null),
        new(16, 23, 22, 5, FoldingRangeKinds.Implementation),
        new(6, 16, 7, null, null),
        new(3, 11, 9, null, null),
        new(2, 22, 10, null, null),
        new(13, 7, 23, 1, null),
    ];

    /// <summary>A stylesheet as CSS's server answers it: a rule and a block nested in another ending on the line before their
    /// closing brace, a rule whose brace ends its last line, a comment and a region.</summary>
    private const string Stylesheet = "/* #region Buttons */\n.button {\n  color: red;\n}\n.inline { color: blue;\n  margin: 0; }\n/* a comment\n   over lines */\n"
        + "@media (min-width: 600px) {\n  .button {\n    color: green;\n  }\n}\n/* #endregion */\n";

    /// <summary>A script as TypeScript's server answers it: blocks and an object ending on the line before their closing brace,
    /// an array, a call's arguments and a callback's call on the closer's own line, the callback's line going on past its
    /// brace, imports, a region, a doc comment, and a run of line comments.</summary>
    private const string Script = "import { a } from './a';\nimport { b } from './b';\n\n// one\n// two\n// #region Shapes\nexport class Square {\n"
        + "  area(side: number): number {\n    if (side > 0) {\n      return side * side;\n    } else {\n      return 0;\n    }\n  }\n}\n// #endregion\n\n"
        + "/**\n * Doc.\n */\nconst point = {\n  x: 1,\n  y: 2,\n};\nconst list = [\n  1,\n  2,\n];\nsetTimeout(() => {\n  console.log(point);\n}, 10);\n"
        + "call(\n  1,\n  2,\n);\n";

    /// <summary>A page as the HTML server answers it: its elements ending on the line before their end tags, its style's rule on
    /// the line before its brace, its script's function and object on their closers' lines, and its script's comments.</summary>
    private const string Page = "<!DOCTYPE html>\n<html>\n<head>\n  <style>\n    .card {\n      color: red;\n    }\n  </style>\n</head>\n<body>\n  <script>\n"
        + "    function shout(text) {\n      // one\n      // two\n      return {\n        text,\n      };\n    }\n  </script>\n</body>\n</html>\n";

    [Fact]
    public void A_servers_ranges_fold_as_the_editors_own_regions_their_closers_in_their_placeholders() => Cases.Each<(string Holds, string Text, LspFoldingRange[] Ranges, string? LineComment, (int, int, string, FoldKind)[] Regions)>(
    [
        ("a components elements take in their end tags and its C# blocks their closing braces but a line code goes on past stays showing", Component, ComponentRanges, null,
        [
            (2, 11, "…</table>", FoldKind.Tag), (3, 10, "…</tbody>", FoldKind.Tag), (4, 9, FoldPlaceholder.InBraces, FoldKind.Code), (6, 8, "…</tr>", FoldKind.Tag),
            (13, 23, FoldPlaceholder.BeforeBrace, FoldKind.Code), (16, 22, FoldPlaceholder.InBraces, FoldKind.Body), (18, 20, FoldPlaceholder.Hidden, FoldKind.Code),
            (19, 20, FoldPlaceholder.Hidden, FoldKind.Code),
        ]),
        ("an end tag code goes on past stays showing", "<div>\n    <p>one</p>\n</div> <span>after</span>\n", [new(0, 5, 1, null, null)], null,
            [(0, 1, FoldPlaceholder.Hidden, FoldKind.Tag)]),
        ("a start tag over several lines takes in its end", "<Greeting\n    Name=\"Ada\"\n    Times=\"3\" />\n", [new(0, 9, 1, null, null)], null,
            [(0, 2, FoldPlaceholder.BeforeEmptyTagEnd, FoldKind.Tag)]),
        ("an end tag of an element the first line does not start stays showing", "<div>\n    <p>one\n    two\n</p>\n", [new(0, 5, 2, null, null)], null,
            [(0, 2, FoldPlaceholder.Hidden, FoldKind.Code)]),
        ("a comment takes in its end and a region its last line", "<!-- one\n     two -->\n<!-- #region Shop -->\n<p>a</p>\n<!-- #endregion -->\n",
            [new(0, null, 1, null, FoldingRangeKinds.Comment), new(2, null, 4, null, FoldingRangeKinds.Region)], null,
            [(0, 1, FoldPlaceholder.BeforeXmlCommentEnd, FoldKind.Comment), (2, 4, FoldPlaceholder.Hidden, FoldKind.Region)]),
        ("a pages style and script fold to their closers whichever line the server ends them with", Page,
            [new(1, null, 19, null, null), new(2, null, 7, null, null), new(3, null, 6, null, null), new(4, null, 5, null, null), new(9, null, 18, null, null),
                new(10, null, 17, null, null), new(11, null, 17, null, null), new(12, null, 13, null, FoldingRangeKinds.Comment), new(14, null, 16, null, null)], null,
            [
                (1, 20, "…</html>", FoldKind.Tag), (2, 8, "…</head>", FoldKind.Tag), (3, 7, "…</style>", FoldKind.Tag), (4, 6, FoldPlaceholder.BeforeBrace, FoldKind.Code),
                (9, 19, "…</body>", FoldKind.Tag), (10, 18, "…</script>", FoldKind.Tag), (11, 17, FoldPlaceholder.BeforeBrace, FoldKind.Code),
                (12, 13, FoldPlaceholder.Hidden, FoldKind.Comment), (14, 16, FoldPlaceholder.BeforeBrace, FoldKind.Code),
            ]),
        ("a stylesheets rules fold to their closing braces from the line before them", Stylesheet,
            [new(0, null, 13, null, FoldingRangeKinds.Region), new(1, null, 2, null, null), new(4, null, 5, null, null), new(6, null, 7, null, FoldingRangeKinds.Comment),
                new(8, null, 11, null, null), new(9, null, 10, null, null)], null,
            [
                (0, 13, FoldPlaceholder.Hidden, FoldKind.Region), (1, 3, FoldPlaceholder.BeforeBrace, FoldKind.Code), (4, 5, FoldPlaceholder.Hidden, FoldKind.Code),
                (6, 7, FoldPlaceholder.BeforeCommentEnd, FoldKind.Comment), (8, 12, FoldPlaceholder.BeforeBrace, FoldKind.Code), (9, 11, FoldPlaceholder.BeforeBrace, FoldKind.Code),
            ]),
        ("a scripts blocks literals and arguments fold to their closers and a lone semicolon after one but a line going on stays showing and its line comments are the grammars", Script,
            [new(0, null, 1, null, FoldingRangeKinds.Imports), new(3, null, 4, null, FoldingRangeKinds.Comment), new(5, null, 15, null, FoldingRangeKinds.Region),
                new(6, null, 13, null, null), new(7, null, 12, null, null), new(8, null, 9, null, null), new(10, null, 11, null, null),
                new(17, null, 19, null, FoldingRangeKinds.Comment), new(20, null, 22, null, null), new(24, null, 27, null, null), new(28, null, 30, null, null),
                new(28, null, 29, null, null), new(31, null, 34, null, null)], "//",
            [
                (0, 1, FoldPlaceholder.Hidden, FoldKind.Imports), (5, 15, FoldPlaceholder.Hidden, FoldKind.Region), (6, 14, FoldPlaceholder.BeforeBrace, FoldKind.Code),
                (7, 13, FoldPlaceholder.BeforeBrace, FoldKind.Code), (8, 9, FoldPlaceholder.Hidden, FoldKind.Code), (10, 12, FoldPlaceholder.BeforeBrace, FoldKind.Code),
                (17, 19, FoldPlaceholder.BeforeCommentEnd, FoldKind.Comment), (20, 23, FoldPlaceholder.BeforeBrace, FoldKind.Code),
                (24, 27, FoldPlaceholder.BeforeBracket, FoldKind.Code), (28, 29, FoldPlaceholder.Hidden, FoldKind.Code),
                (31, 34, FoldPlaceholder.BeforeParenthesis, FoldKind.Code),
            ]),
        ("lines the server counts apart land on the editors", "@code {\n    string s = \"a\u2028b\";\n    void M()\n    {\n    }\n}\n",
            [new(0, 7, 6, 1, null), new(3, 12, 5, 5, FoldingRangeKinds.Implementation)], null,
            [(0, 5, FoldPlaceholder.BeforeBrace, FoldKind.Code), (2, 4, FoldPlaceholder.InBraces, FoldKind.Body)]),
        ("a range folding no line once laid or past the text is passed over", "<p>\n    one</p>\n<div>\n    two\n</div>\n",
            [new(0, 3, 0, null, null), new(2, 5, 9, null, null), new(2, 5, 3, null, null), new(2, 5, 3, null, null)], null,
            [(2, 4, "…</div>", FoldKind.Tag)]),
    ], row => Laid(row.Text, row.Ranges, row.LineComment, row.Regions), row => row.Holds);

    private static void Laid(string code, LspFoldingRange[] ranges, string? lineComment, (int First, int Last, string Placeholder, FoldKind Kind)[] expected)
    {
        TextSnapshot text = TextSnapshot.From(code);
        FoldList laid = ServerFoldRanges.Laid(text, ranges, lineComment);
        Assert.Equal(expected, laid.Select(r => (text.GetLineFromOffset(r.Start), text.GetLineFromOffset(r.End), r.Placeholder, r.Kind)).ToArray());
        Assert.All(laid, r => Assert.Equal(text.GetLine(text.GetLineFromOffset(r.Start)).End, r.Start));
        // What a placeholder shows after its ellipsis is what the region ends with.
        Assert.All(laid, r => Assert.EndsWith(r.Placeholder[(r.Placeholder.IndexOf('…', StringComparison.Ordinal) + 1)..], code[..r.End], StringComparison.Ordinal));
    }
}
