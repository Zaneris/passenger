using Passenger.Editor;
using Passenger.Languages;

namespace Passenger.UnitTests.Languages;

/// <summary>A card's code laid out to its width: a line too wide broken only between its tokens, after a '.', '(' or ',' or
/// at a space, one outside every bracket first, never inside a name or a quoted string, what follows indented a step past
/// the line's own indent, a signature's parameters a step past the line they follow, one step for the whole code; its colours moved with their text; code that fits left as it is.</summary>
public sealed class CodeLinesTests
{
    [Fact]
    public void Code_too_wide_breaks_only_between_its_tokens_and_code_that_fits_is_left_as_it_is() => Cases.All(
        ("a dotted name breaks after its dots, never inside a name", () => Cases.Each<(string Code, int Columns, string Laid)>(
        [
            ("void System.Text.Json.JsonSerializer.Serialize(", 20, "void System.Text.\n    Json.\n    JsonSerializer.\n    Serialize("),
            ("void System.Text.Json.JsonSerializer.Serialize(\n    System.IO.Stream utf8Json,", 24,
                "void System.Text.Json.\n    JsonSerializer.\n    Serialize(\n        System.IO.Stream\n            utf8Json,"),
            ("    System.IO.Stream utf8Json,", 20, "    System.IO.Stream\n        utf8Json,"),
            ("Log(string format = \"a. b, c\")", 16, "Log(string\n    format =\n    \"a. b, c\")"),
        ], row => Assert.Equal(row.Laid, CodeLines.Of(row.Code, row.Columns)?.Text))),
        ("a signature breaks between its type and its name first, its parameters a step past the line they follow", () => Cases.Each<(string Code, int Columns, string Laid)>(
        [
            ("IRawCaptures? Raw.TryGetObject<IRawCaptures>(\n    string key)", 40, "IRawCaptures?\n    Raw.TryGetObject<IRawCaptures>(\n        string key)"),
            ("(awaitable) Task<IReadOnlyDictionary<string, int>> Raw.ReadAsync<int>(\n    Func<int, bool> wanted,\n    int most) where T : new()", 52,
                "(awaitable) Task<IReadOnlyDictionary<string, int>>\n    Raw.ReadAsync<int>(\n        Func<int, bool> wanted,\n        int most) where T : new()"),
            ("    Func<IReadOnlyList<string>, bool> wanted,", 40, "    Func<IReadOnlyList<string>, bool>\n        wanted,"),
            ("Dictionary<string, IRawCaptures> Raw.All()", 20, "Dictionary<string,\n    IRawCaptures>\n    Raw.All()"),
            ("IRawCaptures? Raw.TryGetObject<IRawCaptures>(\n    string key)", 29, "IRawCaptures? Raw.\n  TryGetObject<IRawCaptures>(\n      string key)"),
            ("(awaitable) Task<IReadOnlyDictionary<string, int>>", 29, "(awaitable)\n    Task<IReadOnlyDictionary<\n    string, int>>"),
        ], row => Assert.Equal(row.Laid, CodeLines.Of(row.Code, row.Columns)?.Text))),
        ("a parameter moved in under its head takes a shorter step where its first word would not fit", () => Assert.Equal(
            "RawCaptures.\n   TryGetObject(\n       CancellationToken\n          cancel)", CodeLines.Of("RawCaptures.TryGetObject(\n    CancellationToken cancel)", 24)?.Text)),
        ("a break between two parts is told apart from one inside a part", () => Cases.Each<(string Code, int Columns, int Inside)>(
        [
            ("IRawCaptures? Raw.TryGetObject<IRawCaptures>(\n    string key)", 40, 0),
            ("    Func<IReadOnlyList<string>, bool> wanted,", 40, 0),
            ("Dictionary<string, IRawCaptures> Raw.All()", 20, 1),
            ("(awaitable) Task<IReadOnlyDictionary<string, int>>", 29, 1),
            ("void System.Text.Json.JsonSerializer.Serialize(", 20, 3),
        ], row => Assert.Equal(row.Inside, CodeLines.Of(row.Code, row.Columns)?.Inside))),
        ("a token wider than the width stands alone past it, and every line takes a shorter step where one would not fit at the step", () => Cases.Each<(string Code, int Columns, string Laid)>(
        [
            ("JsonSerializerOptions.Default", 10, "JsonSerializerOptions.\n   Default"),
            ("    System.Text.Json.Serialization.Metadata", 20, "    System.Text.\n      Json.\n      Serialization.\n      Metadata"),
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
        // And those of a parameter moved in under a head that broke.
        const string under = "IRawCaptures? Raw.TryGetObject(\n    string key)";
        CodeLines head = CodeLines.Of(under, 24)!;
        SyntaxSpan key = head.Map([new SyntaxSpan(under.IndexOf("string", StringComparison.Ordinal), 6, TokenKind.Keyword)])[0];
        Assert.Equal(("        string key)", "string"), (head.Text.Split('\n')[^1], head.Text.Substring(key.Start, key.Length)));
    }
}
