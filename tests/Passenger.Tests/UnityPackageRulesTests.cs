using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.App.Unity;

namespace Passenger.Tests;

/// <summary>Passenger's package for Unity is compiled by Unity alone, on a person's machine, where one error keeps every editor from
/// linking: its C# is compiled here with .NET's assemblies and none of Unity's, and holds no error but those of Unity's types missing.</summary>
public sealed class UnityPackageRulesTests
{
    /// <summary>What a type that isn't there gives: its name not found as a type or in an expression, the variable an unknown method was
    /// to set, and a member asked of one of .NET's or the package's own types that has the name of Unity's.</summary>
    private static readonly HashSet<string> OfMissingTypes = ["CS0246", "CS0103", "CS0165", "CS1061"];

    /// <summary>What Unity defines for the package with every module it asks of there.</summary>
    private static readonly string[] Modules = ["PASSENGER_UI_MODULE", "PASSENGER_PHYSICS", "PASSENGER_PHYSICS_2D", "UNITY_MSBUILD_ENABLED"];

    [Fact]
    public void The_Unity_packages_code_has_no_error_but_of_Unitys_types_missing_here() =>
        Cases.Each(new (string With, string[] Symbols)[] { ("no module of Unity's", []), ("each module of Unity's", Modules) }, row =>
        {
            (string Name, string Text)[] code = [.. UnityPackageFiles.Carried.Where(f => f.Name.EndsWith(".cs", StringComparison.Ordinal))];
            Diagnostic[] errors = Errors(code, row.Symbols);
            Assert.True(code.Length > 10 && errors.Count(e => e.Id == "CS0246") > 100, $"With {code.Length} files and {errors.Length} errors, this read nothing that needs Unity");
            Diagnostic[] own = [.. errors.Where(e => !OfMissingTypes.Contains(e.Id))];
            Assert.True(own.Length == 0, $"Unity would not compile Passenger's package, with {row.With}:\n{string.Join('\n', own.Select(e => e.ToString()))}");

            // A name used twice in a method, which reading the syntax doesn't find (#4130).
            Assert.Contains(Errors([.. code, ("Twice.cs", "class Twice { void M(object o) { if (o is string named) { if (o is int named) { } } } }")], row.Symbols), e => e.Id == "CS0136");
        }, row => row.With);

    private static Diagnostic[] Errors(IEnumerable<(string Name, string Text)> code, string[] symbols)
    {
        CSharpParseOptions options = new(LanguageVersion.Latest, preprocessorSymbols: symbols);
        string runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        IEnumerable<MetadataReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetDirectoryName(p) == runtime).Select(p => MetadataReference.CreateFromFile(p));
        return [.. CSharpCompilation.Create("Package", code.Select(f => CSharpSyntaxTree.ParseText(f.Text, options, f.Name)), references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error)];
    }
}
