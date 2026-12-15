using Passenger.Editor;
using Passenger.Languages;

namespace Passenger.UnitTests.Languages;

/// <summary>A card's code laid out to its width: a line too wide broken only between its tokens, after a '.', '(' or ',' or
/// at a space, never inside a name or a quoted string, what follows indented a step past the line's own indent, its colours
/// moved with their text; code that fits left as it is.</summary>
public sealed class CodeLinesTests
{
    [Fact]
    public void Code_too_wide_breaks_only_between_its_tokens_and_code_that_fits_is_left_as_it_is() => Cases.All(
        ("a dotted name breaks after its dots, never inside a name", () => Cases.Each<(string Code, int Columns, string Laid)>(
        [
            ("void System.Text.Json.JsonSerializer.Serialize(", 20, "void System.Text.\n    Json.\n    JsonSerializer.\n    Serialize("),
            ("    System.IO.Stream utf8Json,", 20, "    System.IO.Stream\n        utf8Json,"),
            ("Log(string format = \"a. b, c\")", 16, "Log(string\n    format =\n    \"a. b, c\")"),
        ], row => Assert.Equal(row.Laid, CodeLines.Of(row.Code, row.Columns)?.Text))),
        ("a token wider than the width stands alone past it, one wider than the indent's room indented less", () => Cases.Each<(string Code, int Columns, string Laid)>(
        [
            ("JsonSerializerOptions.Default", 10, "JsonSerializerOptions.\n   Default"),
            ("    System.Text.Json.Serialization.Metadata", 18, "    System.Text.\n        Json.\n    Serialization.\n        Metadata"),
        ], row => Assert.Equal(row.Laid, CodeLines.Of(row.Code, row.Columns)?.Text))),
        ("code that fits is left as it is", () => Assert.Null(CodeLines.Of("int Twice(int value)\nint Thrice(int value)", 21))),
        ("its colours move with their text", Its_colours_move_with_their_text));

    private void Its_colours_move_with_their_text()
    {
        const string code = "System.Text.Json.JsonSerializer.Serialize(stream)";
        CodeLines laid = CodeLines.Of(code, 24)!;
        SyntaxSpan[] spans = [new(0, 6, TokenKind.Namespace), new(17, 14, TokenKind.Class), new(32, 9, TokenKind.Method), new(42, 6, TokenKind.Parameter)];
        foreach ((SyntaxSpan given, SyntaxSpan moved) in spans.Zip(laid.Map(spans)))
        {
            Assert.Equal(code.Substring(given.Start, given.Length), laid.Text.Substring(moved.Start, moved.Length));
        }
    }
}
