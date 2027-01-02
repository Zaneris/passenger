using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Roslyn.Extension;
using Passenger.TestTables;

namespace Passenger.UnitTests.Roslyn;

/// <summary>What of a file the projects that use its own see (<see cref="DeclaredWords"/>): a change they can't see leaves its
/// hash, one they can moves it.</summary>
public sealed class DeclaredWordsTests
{
    private const string Price = """
        namespace Shop;

        public class Price(int rate)
        {
            public const int Least = 5;

            public int Of(string what, int times = 1) { return Rounded(what.Length * rate * times); }

            public int Rate => rate;

            public int Twice { get { return rate * 2; } }

            public string? Name { get; set; } = "price";

            private static int Rounded(int pence) => pence - (pence % Least);
        }
        """;

    [Fact]
    public Task What_other_projects_see_of_a_file_moves_its_hash_and_nothing_else_does() => Cases.AllAsync(
        ("a method's body", () => Stays("rate * times", "rate + times")),
        ("a body written as an expression", () => Stays("pence % Least", "pence % 7")),
        ("a property's expression", () => Stays("Rate => rate", "Rate => rate + 1")),
        ("an accessor's body", () => Stays("rate * 2", "rate + rate")),
        ("a comment and the room between words", () => Stays("public int Rate", "// The rate.\n    public  int Rate")),
        ("a parameter's type", () => Moves("string what", "object what")),
        ("a default a caller is compiled with", () => Moves("times = 1", "times = 2")),
        ("a constant a caller is compiled with", () => Moves("Least = 5", "Least = 10")),
        ("who may use a member", () => Moves("private static int Rounded", "internal static int Rounded")),
        ("an attribute", () => Moves("public int Rate", "[System.Obsolete] public int Rate")),
        ("a member more", () => Moves("public int Rate => rate;", "public int Rate => rate;\n\n    public int More() => 1;")),
        ("a body where there was none", () => Moves("{ get; set; }", "{ get { return null; } set; }")),
        ("what a struct's accessor keeps a field for", () => Differ("public struct Tag { public string Of { get => \"\"; } }", "public struct Tag { public string Of { get => field; } }")),
        ("what a struct keeps of its own parameter", () => Differ("public record struct Tag(int N) { } public struct Of(string s) { public int Size() => 1; }",
            "public record struct Tag(int N) { } public struct Of(string s) { public int Size() => s.Length; }")),
        ("a union's body", () => Differ("public union Pet(int, string) { public int Of() => 1; }", "public union Pet(int, string) { public int Of() => 2; }")),
        ("whether an interface's method has a body, which one who implements it then need not write", () => Differ("public interface ITag { int Of(); }", "public interface ITag { int Of() => 1; }")),
        ("whether a method is async, as a call of it not awaited is told", () => Differ("class A { public Task Of() { return null; } }", "class A { public async Task Of() { return null; } }")),
        ("what a field begins as, a lambda too", () => Differ("class A { public System.Func<int> Of = () => 1; }", "class A { public System.Func<int> Of = () => 2; }")),
        ("what an attribute says of a parameter", () => Differ("class A { bool Of([NotNullWhen(true)] string? s) { return s is null; } }", "class A { bool Of([NotNullWhen(false)] string? s) { return s is null; } }")),
        ("how nullable what follows is, said in a body too", () => Moves("{ return rate * 2; }", "{\n#nullable disable\nreturn rate * 2; }")));

    private static Task Stays(string was, string now)
    {
        Assert.Equal(Of(Price), Of(Changed(was, now)));
        return Task.CompletedTask;
    }

    private static Task Moves(string was, string now)
    {
        Assert.NotEqual(Of(Price), Of(Changed(was, now)));
        return Task.CompletedTask;
    }

    private static Task Differ(string was, string now)
    {
        Assert.NotEqual(Of(was), Of(now));
        return Task.CompletedTask;
    }

    private static string Changed(string was, string now)
    {
        Assert.Contains(was, Price, StringComparison.Ordinal);
        return Price.Replace(was, now, StringComparison.Ordinal);
    }

    private static string Of(string code) => Convert.ToHexString(DeclaredWords.HashOf((CompilationUnitSyntax)CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.Preview)).GetRoot()));
}
