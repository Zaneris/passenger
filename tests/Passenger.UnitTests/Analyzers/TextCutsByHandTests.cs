extern alias Analyzers;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Analyzers::Passenger.Analyzers;

namespace Passenger.UnitTests.Analyzers;

/// <summary>PSG0021 (<see cref="TextCutsByHand"/>) over code compiled in memory: a string cut short where it runs long by a
/// range, Substring or Remove, under a condition on its length or at most its length by Math.Min, is flagged wherever
/// TextCuts can be reached but inside it, with an ellipsis or bare (Annotate's author cut so, #2880); a cut at a place found
/// in the text, a cut from its end, a span's or a byte array's, and a cut of known length no condition holds, pass.</summary>
public class TextCutsByHandTests
{
    [Fact]
    public Task A_text_cut_short_where_it_runs_long_is_flagged_with_its_mark_or_bare() => Cases.EachAsync<(string Code, string Cut)>(
    [
        ("string author = line.Author.Length > 14 ? line.Author[..14] : line.Author;", "line.Author"),
        ("string cut = name.Length > 40 ? name[..39] + \"…\" : name;", "name"),
        ("string letters = name[..Math.Min(2, name.Length)];", "name"),
        ("string said = name.Substring(0, Math.Min(name.Length, 200));", "name"),
        ("string kept = name.Length <= 9 ? name : name.Remove(9);", "name"),
        ("string body = string.Empty; if (name.Length > 99) { body = name[0..99]; }", "name"),
        ("string shown = name is { Length: > 8 } ? name[..8] : name;", "name"),
        ("string? hash = Hash(); string? shortened = hash?[..Math.Min(8, hash.Length)];", "hash"),
        ("bool stamped = name.Length > 15 && Parse(name[..14]);", "name"),
        ("const int Longest = 9; string fitted = name.Length > Longest ? name[..(Longest - 1)] + \"…\" : name;", "name"),
    ], async row =>
    {
        List<string> flagged = await FlaggedAsync(Home + Within("Labels", row.Code));
        Assert.True(flagged.SequenceEqual(["Labels: " + row.Cut]), $"PSG0021 flagged [{string.Join(", ", flagged)}] in\n{row.Code}\nwhere {row.Cut} is cut "
            + "where it runs long at a count of code units, which may split an emoji or a letter from its marks");
    });

    [Fact]
    public async Task A_cut_at_a_found_place_from_the_end_of_a_span_inside_the_home_or_where_the_home_cannot_be_reached_is_passed_over()
    {
        const string Code = """
            string head = name[..name.IndexOf(':')];
            int equals = name.IndexOf('='); string key = name.Length > 0 && equals > 0 ? name[..equals] : name;
            string before = name[..Math.Min(equals, name.Length)];
            string reached = equals <= name.Length ? name[..equals] : name;
            string stem = name.Length > 4 ? name[..^4] : name;
            string hash = Hash()![..12];
            ReadOnlySpan<char> part = name.AsSpan(0, Math.Min(name.Length, 8));
            ReadOnlySpan<char> spanned = part[..Math.Min(part.Length, 4)];
            byte[] bytes = new byte[9]; byte[] first = bytes[..Math.Min(8, bytes.Length)];
            """;
        List<string> flagged = await FlaggedAsync(Home.Replace("=> text;", "=> text.Length > longest ? text[..longest] : text;") + Within("Reader", Code));
        Assert.True(flagged.Count == 0, $"PSG0021 flagged [{string.Join(", ", flagged)}]: a cut at a place the text holds, from its end, of a span or bytes, "
            + "of known length, or inside Passenger.Core.TextCuts fails the build though no person reads a character it splits");

        List<string> unreached = await FlaggedAsync(Within("Elsewhere", "string cut = name.Length > 40 ? name[..39] : name;"));
        Assert.True(unreached.Count == 0, $"PSG0021 flagged [{string.Join(", ", unreached)}] in a program that cannot reach TextCuts, which has no other way to cut");
    }

    /// <summary>A stand-in for Core's TextCuts, the rule's home.</summary>
    private const string Home = "namespace Passenger.Core { public static class TextCuts { public static string To(string text, int longest) => text; } } ";

    /// <summary>A class of that name whose method holds the code, over a name, a line's author and a hash.</summary>
    private static string Within(string type, string code) =>
        $"public static class {type} {{ public sealed record Line(string Author); public static string? Hash() => null; public static bool Parse(string text) => true; "
        + $"public static void Read(string name, Line line) {{ {code} }} }}";

    /// <summary>Each place PSG0021 flags, as its class and the text it cuts; the code compiled with no error first.</summary>
    private static async Task<List<string>> FlaggedAsync(string code)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText("using System;\n#nullable enable\n" + code, new CSharpParseOptions(LanguageVersion.Latest));
        IEnumerable<MetadataReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p) is { } name && (name.StartsWith("System.", StringComparison.Ordinal) || name is "netstandard.dll" or "mscorlib.dll"))
            .Select(p => MetadataReference.CreateFromFile(p));
        CSharpCompilation compilation = CSharpCompilation.Create("Cuts", [tree], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Diagnostic[] errors = [.. compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)];
        Assert.True(errors.Length == 0, $"The case does not compile:\n{code}\n{string.Join('\n', errors.Select(e => e.ToString()))}");
        ImmutableArray<Diagnostic> found = await compilation.WithAnalyzers([new TextCutsByHand()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        return [.. found.Where(d => d.Id == "PSG0021").OrderBy(d => d.Location.SourceSpan.Start).Select(d =>
        {
            SyntaxNode node = tree.GetRoot().FindNode(d.Location.SourceSpan);
            return $"{node.AncestorsAndSelf().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().First().Identifier.Text}: {d.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Split(' ')[0]}";
        })];
    }
}
