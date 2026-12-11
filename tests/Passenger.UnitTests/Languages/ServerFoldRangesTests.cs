using Passenger.Editor;
using Passenger.Languages;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.UnitTests.Languages;

/// <summary>A language server's folding ranges laid as the editor's own regions, each from the end of its first line: as
/// Razor answers a component (its markup's elements by the HTML server's lines, its C# and its own blocks ended past their
/// closers), an element taking in its end tag, a block its closing brace, but a line whose code goes on past either left
/// showing; and the HTML server's comments, regions, start tags over several lines and embedded script, lines the server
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

    [Fact]
    public void A_servers_ranges_fold_as_the_editors_own_regions_their_closers_in_their_placeholders() => Cases.Each<(string Holds, string Text, LspFoldingRange[] Ranges, (int, int, string, FoldKind)[] Regions)>(
    [
        ("a components elements take in their end tags and its C# blocks their closing braces but a line code goes on past stays showing", Component, ComponentRanges,
        [
            (2, 11, "…</table>", FoldKind.Tag), (3, 10, "…</tbody>", FoldKind.Tag), (4, 9, FoldPlaceholder.InBraces, FoldKind.Code), (6, 8, "…</tr>", FoldKind.Tag),
            (13, 23, FoldPlaceholder.BeforeBrace, FoldKind.Code), (16, 22, FoldPlaceholder.InBraces, FoldKind.Body), (18, 20, FoldPlaceholder.Hidden, FoldKind.Code),
            (19, 20, FoldPlaceholder.Hidden, FoldKind.Code),
        ]),
        ("an end tag code goes on past stays showing", "<div>\n    <p>one</p>\n</div> <span>after</span>\n", [new(0, 5, 1, null, null)],
            [(0, 1, FoldPlaceholder.Hidden, FoldKind.Tag)]),
        ("a start tag over several lines takes in its end", "<Greeting\n    Name=\"Ada\"\n    Times=\"3\" />\n", [new(0, 9, 1, null, null)],
            [(0, 2, FoldPlaceholder.BeforeEmptyTagEnd, FoldKind.Tag)]),
        ("an end tag of an element the first line does not start stays showing", "<div>\n    <p>one\n    two\n</p>\n", [new(0, 5, 2, null, null)],
            [(0, 2, FoldPlaceholder.Hidden, FoldKind.Code)]),
        ("a comment takes in its end and a region its last line", "<!-- one\n     two -->\n<!-- #region Shop -->\n<p>a</p>\n<!-- #endregion -->\n",
            [new(0, null, 1, null, FoldingRangeKinds.Comment), new(2, null, 4, null, FoldingRangeKinds.Region)],
            [(0, 1, FoldPlaceholder.BeforeXmlCommentEnd, FoldKind.Comment), (2, 4, FoldPlaceholder.Hidden, FoldKind.Region)]),
        ("an embedded scripts block ends with the line the server ends it with", "function shout(text) {\n    return text;\n}\nshout(\"hi\");\n",
            [new(0, null, 2, null, null)], [(0, 2, FoldPlaceholder.Hidden, FoldKind.Code)]),
        ("lines the server counts apart land on the editors", "@code {\n    string s = \"a\u2028b\";\n    void M()\n    {\n    }\n}\n",
            [new(0, 7, 6, 1, null), new(3, 12, 5, 5, FoldingRangeKinds.Implementation)],
            [(0, 5, FoldPlaceholder.BeforeBrace, FoldKind.Code), (2, 4, FoldPlaceholder.InBraces, FoldKind.Body)]),
        ("a range folding no line once laid or past the text is passed over", "<p>\n    one</p>\n<div>\n    two\n</div>\n",
            [new(0, 3, 0, null, null), new(2, 5, 9, null, null), new(2, 5, 3, null, null), new(2, 5, 3, null, null)],
            [(2, 4, "…</div>", FoldKind.Tag)]),
    ], row => Laid(row.Text, row.Ranges, row.Regions), row => row.Holds);

    private static void Laid(string code, LspFoldingRange[] ranges, (int First, int Last, string Placeholder, FoldKind Kind)[] expected)
    {
        TextSnapshot text = TextSnapshot.From(code);
        FoldList laid = ServerFoldRanges.Laid(text, ranges);
        Assert.Equal(expected, laid.Select(r => (text.GetLineFromOffset(r.Start), text.GetLineFromOffset(r.End), r.Placeholder, r.Kind)).ToArray());
        Assert.All(laid, r => Assert.Equal(text.GetLine(text.GetLineFromOffset(r.Start)).End, r.Start));
        // What a placeholder shows after its ellipsis is what the region ends with.
        Assert.All(laid, r => Assert.EndsWith(r.Placeholder[(r.Placeholder.IndexOf('…', StringComparison.Ordinal) + 1)..], code[..r.End], StringComparison.Ordinal));
    }
}
