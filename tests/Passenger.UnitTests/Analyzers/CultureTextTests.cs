extern alias Analyzers;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Analyzers::Passenger.Analyzers;

namespace Passenger.UnitTests.Analyzers;

/// <summary>PSG0019 (<see cref="CultureText"/>) and PSG0020 (<see cref="CultureReads"/>) over code compiled in memory:
/// text cased, compared, sorted or matched, a fractional number or a moment read, and a moment written, in the machine's
/// culture is flagged where it is written, and the same work with its choice written, or none a culture changes, is passed
/// over.</summary>
public class CultureTextTests
{
    [Fact]
    public Task Text_cased_compared_sorted_or_matched_in_the_machines_culture_is_flagged() => Cases.EachAsync<(string code, string written)>(
    [
        ("string a = s.ToUpper();", "s.ToUpper()"),
        ("char c = char.ToLower(s[0]);", "char.ToLower(s[0])"),
        ("bool b = s.StartsWith(\"id\");", "s.StartsWith(\"id\")"),
        ("int i = s.IndexOf(\"\\n\");", "s.IndexOf(\"\\n\")"),
        ("int i = string.Compare(s, t, true);", "string.Compare(s, t, true)"),
        ("string[] o = [.. names.OrderBy(n => n)];", "names.OrderBy(n => n)"),
        ("string[] o = [.. names.Order()];", "names.Order()"),
        ("var o = names.Select(n => (n, 1)).OrderBy(p => p);", "names.Select(n => (n, 1)).OrderBy(p => p)"),
        ("new List<string>().Sort();", "new List<string>().Sort()"),
        ("var set = new SortedSet<string>();", "new SortedSet<string>()"),
        ("bool b = Regex.IsMatch(s, \"file\", RegexOptions.IgnoreCase);", "Regex.IsMatch(s, \"file\", RegexOptions.IgnoreCase)"),
        ("var r = new Regex(\"id\", RegexOptions.IgnoreCase | RegexOptions.Multiline);", "new Regex(\"id\", RegexOptions.IgnoreCase | RegexOptions.Multiline)"),
    ], async row =>
    {
        (string code, string written) = row;
        List<string> flagged = await FlaggedAsync(Within(code), "PSG0019");
        Assert.True(flagged.SequenceEqual([written]), $"PSG0019 flagged [{string.Join(", ", flagged)}] in\n{code}\nwhere [{written}] works in the "
            + "machine's culture, so under Turkish \"file\" upper-cases to \"FİLE\" and \"ID\" lower-cases to \"ıd\"");
    });

    [Fact]
    public async Task A_generated_regex_ignoring_case_needs_the_invariant_culture_or_one_named()
    {
        const string Code = """
            public static partial class Patterns
            {
                [GeneratedRegex("^id$", RegexOptions.IgnoreCase)]
                private static partial Regex Ignoring();
                [GeneratedRegex("^id$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
                private static partial Regex Invariant();
                [GeneratedRegex("^id$", RegexOptions.IgnoreCase, "en-US")]
                private static partial Regex Named();
                private static partial Regex Ignoring() => null!;
                private static partial Regex Invariant() => null!;
                private static partial Regex Named() => null!;
            }
            """;
        List<string> flagged = await FlaggedAsync(Code, "PSG0019");
        Assert.True(flagged.SequenceEqual(["GeneratedRegex(\"^id$\", RegexOptions.IgnoreCase)"]), $"PSG0019 flagged [{string.Join(", ", flagged)}] where only the "
            + "[GeneratedRegex] ignoring case with neither CultureInvariant nor a culture named matches in the machine's culture");
    }

    [Fact]
    public async Task Text_worked_with_its_choice_written_is_passed_over()
    {
        string code = Within("""
            string a = s.ToUpperInvariant() + s.ToLower(CultureInfo.CurrentCulture) + char.ToUpperInvariant(s[0]);
            bool b = s.StartsWith("id", StringComparison.Ordinal) && s.EndsWith('x') && s.Contains("id") && s.IndexOf('i') > 0
                && string.Compare(s, t, StringComparison.OrdinalIgnoreCase) > 0 && string.Equals(s, t);
            string[] o = [.. names.OrderBy(n => n, StringComparer.Ordinal).ThenBy(n => n.Length), .. names.Order(StringComparer.CurrentCulture)];
            var set = new SortedSet<string>(StringComparer.Ordinal);
            bool m = Regex.IsMatch(s, "file", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) && Regex.IsMatch(s, "file");
            int[] counts = [.. new[] { 2, 1 }.Order()];
            """);
        List<string> flagged = await FlaggedAsync(code, "PSG0019");
        Assert.True(flagged.Count == 0, $"PSG0019 flagged [{string.Join(", ", flagged)}]: an invariant or ordinal choice, a culture named, a char's ordinal "
            + "search and a number's sort work alike in every culture");
    }

    [Fact]
    public async Task A_fractional_number_or_moment_read_or_a_moment_written_in_the_machines_culture_is_flagged_and_its_choice_passed_over()
    {
        string code = Within("""
            double d = double.Parse(s);
            bool parsed = float.TryParse(s, out float f) && DateTime.TryParse(s, out DateTime when);
            string w = $"{DateTime.Now:yyyy-MM-dd}";
            string x = DateTime.Now.ToString();
            int n = int.Parse(s);
            double e = double.Parse(s, CultureInfo.InvariantCulture) + double.Parse(s, CultureInfo.CurrentCulture);
            string y = string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:HH:mm}") + $"{DateTime.Now:o}" + DateTime.Now.ToString("u") + $"{TimeSpan.Zero}";
            int hex = Convert.ToInt32(s, 16);
            """);
        List<string> flagged = await FlaggedAsync(code, "PSG0020");
        string[] expected = ["double.Parse(s)", "float.TryParse(s, out float f)", "DateTime.TryParse(s, out DateTime when)", "{DateTime.Now:yyyy-MM-dd}", "DateTime.Now.ToString()"];
        Assert.True(flagged.SequenceEqual(expected), $"PSG0020 flagged [{string.Join(", ", flagged)}] where [{string.Join(", ", expected)}] read or write in "
            + "the machine's culture, so Turkish reads 1.5 as 15: a whole number, a provider named, a round-trip format and a TimeSpan's own read alike everywhere");
    }

    /// <summary>A class whose method holds the code, given strings s and t and a list of names.</summary>
    private static string Within(string code) =>
        $"public static class Text {{ public static void Work(string s, string t, List<string> names) {{ {code} }} }}";

    /// <summary>The text of each place the rule flags; the code compiled with no error first.</summary>
    private static async Task<List<string>> FlaggedAsync(string code, string rule)
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText("using System;\nusing System.Collections.Generic;\nusing System.Globalization;\nusing System.Linq;\n"
            + "using System.Text.RegularExpressions;\n" + code, new CSharpParseOptions(LanguageVersion.Latest));
        IEnumerable<MetadataReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p) is { } name && (name.StartsWith("System.", StringComparison.Ordinal) || name is "netstandard.dll" or "mscorlib.dll"))
            .Select(p => MetadataReference.CreateFromFile(p));
        CSharpCompilation compilation = CSharpCompilation.Create("Texts", [tree], references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Diagnostic[] errors = [.. compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)];
        Assert.True(errors.Length == 0, $"The case does not compile:\n{code}\n{string.Join('\n', errors.Select(e => e.ToString()))}");
        ImmutableArray<Diagnostic> found = await compilation.WithAnalyzers([new CultureText(), new CultureReads()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        return [.. found.Where(d => d.Id == rule).OrderBy(d => d.Location.SourceSpan.Start).Select(d => d.Location.SourceTree!.GetText().ToString(d.Location.SourceSpan))];
    }
}
