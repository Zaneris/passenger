extern alias Analyzers;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Analyzers::Passenger.Analyzers;

namespace Passenger.UnitTests.Analyzers;

/// <summary>PSG0001 (<see cref="IdentifierLiterals"/>) over code compiled in memory: an identifier written outside its home is
/// flagged where it is written, as a literal or as an interpolated string's text however the string is built, and one its home
/// writes, one named from the home, or text that only holds one, is passed over.</summary>
public class IdentifierLiteralsTests
{
    [Fact]
    public Task An_identifier_written_outside_its_home_is_flagged_where_it_is_written() => Cases.EachAsync<(string code, string written)>(
    [
        ("string s = \"demo.open\";", "\"demo.open\""),
        ("string s = $\"{n}.kit\";", ".kit"),
        ("string s = $\"demo.open\";", "demo.open"),
        ("string s = $@\"{n}.kit\";", ".kit"),
        ("string s = $\"\"\"{n}.kit\"\"\";", ".kit"),
        ("string s = string.Create(CultureInfo.InvariantCulture, $\"{n}.kit\");", ".kit"),
        ("FormattableString s = $\"{n}.kit\";", ".kit"),
        ("string s = n > 0 ? $\"{n}.kit\" : \"\";", ".kit"),
    ], async row =>
    {
        (string code, string written) = row;
        List<string> flagged = await FlaggedAsync(Home + Within("Writer", code));

        Assert.True(flagged.SequenceEqual(["Writer: " + written]), $"PSG0001 flagged [{string.Join(", ", flagged)}] in\n{code}\nwhere [{written}] "
            + "is an identifier written outside its home, so a misspelt one would find nothing where the build should refuse it");
    });

    [Fact]
    public async Task An_identifier_its_home_writes_one_named_from_it_or_text_holding_one_is_passed_over()
    {
        const string Code = """
            string a = $"{n}{Ids.Kit}";
            string b = $"{n}.kit.bak";
            string c = string.Create(CultureInfo.InvariantCulture, $"{Ids.Open}:{n}");
            string d = $"{n} demo.open";
            """;
        List<string> flagged = await FlaggedAsync(Home + Within("Writer", Code));
        Assert.True(flagged.Count == 0, $"PSG0001 flagged [{string.Join(", ", flagged)}]: an identifier named from its home, and text that holds one "
            + "among more, write no identifier by hand");

        List<string> home = await FlaggedAsync(Home.Replace("public const string Open", "public static string Of(int n) => $\"{n}.kit\"; public const string Open",
            StringComparison.Ordinal));
        Assert.True(home.Count == 0, $"PSG0001 flagged [{string.Join(", ", home)}] inside the home, which writes its identifiers itself");
    }

    /// <summary>The attribute PSG0001 reads by its name, and a home holding an id and a file's extension.</summary>
    private const string Home = "namespace Passenger { [AttributeUsage(AttributeTargets.Class)] internal sealed class IdentifierHomeAttribute : Attribute { } } "
        + "[Passenger.IdentifierHome] public static class Ids { public const string Open = \"demo.open\"; public const string Kit = \".kit\"; } ";

    /// <summary>A class of that name whose method holds the code, given an int n.</summary>
    private static string Within(string type, string code) => $"public static class {type} {{ public static void Write(int n) {{ {code} }} }}";

    /// <summary>Each place PSG0001 flags, as its class and its text; the code compiled with no error first.</summary>
    private static async Task<List<string>> FlaggedAsync(string code)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText("using System;\nusing System.Globalization;\n" + code, new CSharpParseOptions(LanguageVersion.Latest));
        IEnumerable<MetadataReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p) is { } name && (name.StartsWith("System.", StringComparison.Ordinal) || name is "netstandard.dll" or "mscorlib.dll"))
            .Select(p => MetadataReference.CreateFromFile(p));
        CSharpCompilation compilation = CSharpCompilation.Create("Writes", [tree], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Diagnostic[] errors = [.. compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)];
        Assert.True(errors.Length == 0, $"The case does not compile:\n{code}\n{string.Join('\n', errors.Select(e => e.ToString()))}");
        ImmutableArray<Diagnostic> found = await compilation.WithAnalyzers([new IdentifierLiterals()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        return [.. found.Where(d => d.Id == "PSG0001").OrderBy(d => d.Location.SourceSpan.Start).Select(d =>
        {
            SyntaxNode node = tree.GetRoot().FindNode(d.Location.SourceSpan);
            string text = d.Location.SourceTree!.GetText().ToString(d.Location.SourceSpan);
            return $"{node.AncestorsAndSelf().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>().First().Identifier.Text}: {text}";
        })];
    }
}
