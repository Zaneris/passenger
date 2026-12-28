using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.UnitTests.Languages;

/// <summary>A frame stopped at a place of a C# file sees the method holding it, with that method's lambdas and local
/// functions, and nothing else of the file: a hover evaluates a name there and nowhere else. A frame stopped in a lambda, a
/// local function or a query clause the compiler makes a lambda of sees only its own body, top-level statements are one
/// method, a property's accessors are each their own, and a primary constructor's parameters and base call are its own text;
/// a breakpoint on a line beginning a query clause stops in that clause.</summary>
public sealed class MethodBoundsTests
{
    private const string Code = """
        using System;

        var total = Add(1, 2);
        Func<int, int> twice = x => x * total;
        Console.WriteLine(Local(total));

        int Local(int value) => value + total;

        sealed class Order(int start) : Base(start)
        {
            private int count = start;

            public Order() : this(0)
            {
                count = 1;
            }

            public int Count => count + 0;

            public string Name { get; set; } = "named";

            public int Twice
            {
                get => count * 2;
                set { count = value / 2; }
            }

            public void Add(int more)
            {
                Action add = () => count += more;
                void Again() => count -= more + 1;
                add();
            }

            public void Other(int more) => count -= more;

            public int[] Big(int[] numbers, int limit) =>
                (from x in numbers
                 join y in numbers on x equals y + limit
                 where x > limit
                 select x * 2).ToArray();
        }

        class Base(int first);
        """;

    [Fact]
    public void A_frame_sees_the_method_it_stopped_in_and_nothing_else_and_a_place_in_no_code_that_runs_is_in_none() => Cases.All(
        ("a frame sees the method it stopped in, its lambdas, local functions and query clauses, and nothing else", () => Cases.Each(
        [
            ("var total", "x * total", true),
            ("x * total", "Local(total)", false),
            ("value + total", "x * total", false),
            ("count = 1", "this(0)", true),
            ("count * 2", "value / 2", false),
            ("Action add", "count -= more + 1", true),
            ("count += more", "Again()", false),
            ("count += more", "count -= more;", false),
            ("Base(start)", "int start", true),
            ("x > limit", "x * 2", false),
            ("x * 2", "in numbers", false),
            ("y + limit", "x equals", false),
            ("in numbers", "x > limit", true),
        ], row =>
        {
            (string stopped, string hovered, bool sees) = row;
            ParsedText parsed = new(CSharpParsing.Parse(Code), TextSnapshot.From(Code));
            TextPosition stop = parsed.Text.GetPosition(Code.IndexOf(stopped, StringComparison.Ordinal));
            int at = Code.IndexOf(hovered, StringComparison.Ordinal);
            TextRange? method = MethodBounds.At(parsed, stop.Line, stop.Column);
            Assert.True(method is { } seen && (seen.Start <= at && at <= seen.End) == sees,
                $"A frame stopped at {stopped} would {(sees ? "not " : "")}evaluate {hovered} hovered, its method read as {(method is { } read ? Code[read.Start..read.End] : "none")}");
        })),
        ("a breakpoint on a line beginning a query clause stops in the expression the compiler makes a lambda of, one on a line beginning a statement in none", () => Cases.Each(
        [
            ("where x > limit", (string?)"x > limit"),
            ("join y in numbers", "x equals"),
            ("select x * 2", "x * 2"),
            ("(from x in numbers", (string?)null),
        ], row =>
        {
            (string line, string? body) = row;
            ParsedText parsed = new(CSharpParsing.Parse(Code), TextSnapshot.From(Code));
            int? bound = MethodBounds.QueryClauseOn(parsed, parsed.Text.GetLineFromOffset(Code.IndexOf(line, StringComparison.Ordinal)));
            Assert.True(bound == (body is null ? null : Code.IndexOf(body, StringComparison.Ordinal)),
                $"A breakpoint on the line beginning {line} binds at {(bound is int at ? Code[at..Math.Min(Code.Length, at + 12)] : "the line's statement")}, where it binds at {body ?? "the line's statement"}");
        })),
        ("the names a member declares are its own, with its lambdas' and queries' and its class's parameters, never its type's members", () => Cases.Each(
        [
            ("Console.WriteLine(Local", "total twice x value", "count Order"),
            ("count += more;", "more add start value", "count Again numbers"),
            ("where x > limit", "x y numbers limit start", "count more"),
            ("private int count", "start", "Count"),
        ], row =>
        {
            (string code, string declares, string not) = row;
            ParsedText parsed = new(CSharpParsing.Parse(Code), TextSnapshot.From(Code));
            IReadOnlySet<string> names = MethodBounds.NamesIn(parsed, parsed.Text.GetLineFromOffset(Code.IndexOf(code, StringComparison.Ordinal)))!;
            Assert.True(declares.Split(' ').All(names.Contains) && !not.Split(' ').Any(names.Contains),
                $"At {code} the names declared are {string.Join(" ", names)}, where {declares} are and {not} are not");
        })),
        ("a frame reads what an expression on a line names only where that line is its method's", () => Cases.Each(
        [
            // Where the frame stopped, the line the expression is written on, the expression, whether the frame reads it there.
            ("Console.WriteLine(Local", "var total", "total", true),
            ("Console.WriteLine(Local", "int Local(int value)", "value", false),
            ("Console.WriteLine(Local", "int Local(int value)", "total", true),
            ("Console.WriteLine(Local", "Func<int, int> twice", "x", false),
            ("Console.WriteLine(Local", "count += more;", "more", false),
            ("value + total", "var total", "total", false),
            ("Action add", "void Again()", "count", true),
            ("add();", "public void Other(int more)", "more", false),
            ("add();", "private int count", "count", true),
            ("return_missing", "var total", "total", false),
            ("Action add", "private int count", "more", false),
        ], row =>
        {
            (string stopped, string line, string expression, bool reads) = row;
            ParsedText parsed = new(CSharpParsing.Parse(Code), TextSnapshot.From(Code));
            int at = Code.IndexOf(stopped, StringComparison.Ordinal);
            TextPosition stop = at < 0 ? new TextPosition(-1, 0) : parsed.Text.GetPosition(at);
            Assert.True(MethodBounds.Reads(parsed, stop, parsed.Text.GetLineFromOffset(Code.IndexOf(line, StringComparison.Ordinal)), expression) == reads,
                $"A frame stopped at {stopped} would {(reads ? "not read" : "read")} {expression} for the line of {line}");
        })),
        ("a place in no code that runs is in no method", () =>
        {
            ParsedText parsed = new(CSharpParsing.Parse(Code), TextSnapshot.From(Code));
            TextPosition type = parsed.Text.GetPosition(Code.IndexOf("sealed class Order", StringComparison.Ordinal));
            Assert.Null(MethodBounds.At(parsed, type.Line, type.Column));
            Assert.Null(MethodBounds.At(parsed, parsed.Text.LineCount + 3, 0));
            Assert.Null(MethodBounds.At(parsed, -1, 0));
            Assert.Null(MethodBounds.NamesIn(parsed, type.Line));
        }));
}
