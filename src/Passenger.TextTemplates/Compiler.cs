using System.Collections.Immutable;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.VisualBasic;
using LanguageVersion = Microsoft.CodeAnalysis.CSharp.LanguageVersion;
using LanguageVersionFacts = Microsoft.CodeAnalysis.CSharp.LanguageVersionFacts;

namespace Passenger.TextTemplates;

/// <summary>A template's class compiled in memory by the compiler the language server carries.</summary>
internal static class Compiler
{
    /// <summary>What Entity Framework's helpers are told by that Visual Studio's object model isn't there.</summary>
    private const string WithoutVisualStudio = "PREPROCESSED_TEMPLATE";

    /// <summary>The compiler's assemblies come from its folder, before the first use of any.</summary>
    public static void TakeFrom(string folder) => AssemblyLoadContext.Default.Resolving += (context, wanted) =>
        wanted.Name?.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal) == true && Path.Combine(folder, wanted.Name + ".dll") is var path && File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;

    /// <summary>The assembly and its symbols, null where the code has errors, which are told as they stand in the template by its line marks.</summary>
    public static (byte[] Assembly, byte[] Symbols)? Compile(string code, bool isVisualBasic, string? version, IEnumerable<string> references, Action<Diagnostic> told)
    {
        SourceText text = SourceText.From(code, System.Text.Encoding.UTF8);
        IEnumerable<MetadataReference> metadata = references.Select(r => MetadataReference.CreateFromFile(r));
        Compilation compilation = isVisualBasic
            ? VisualBasicCompilation.Create("Template", [VisualBasicSyntaxTree.ParseText(text, VisualBasicParseOptions.Default.WithLanguageVersion(Microsoft.CodeAnalysis.VisualBasic.LanguageVersion.Latest).WithPreprocessorSymbols(new KeyValuePair<string, object>(WithoutVisualStudio, true)))], metadata,
                new VisualBasicCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optionStrict: OptionStrict.Off))
            : CSharpCompilation.Create("Template", [CSharpSyntaxTree.ParseText(text, CSharpParseOptions.Default.WithLanguageVersion(Version(version)).WithPreprocessorSymbols(WithoutVisualStudio))], metadata, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using MemoryStream assembly = new();
        using MemoryStream symbols = new();
        EmitResult result = compilation.Emit(assembly, symbols, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
        foreach (Diagnostic diagnostic in result.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning))
        {
            told(diagnostic);
        }
        return result.Success ? (assembly.ToArray(), symbols.ToArray()) : null;
    }

    private static LanguageVersion Version(string? asked) => LanguageVersionFacts.TryParse(asked, out LanguageVersion version) ? version : LanguageVersion.Latest;
}
