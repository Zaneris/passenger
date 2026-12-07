using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.Analyzers;

/// <summary>PSG0019: text cased, compared, sorted or matched by the culture of the machine it runs on, with no choice
/// written: a string's or a char's ToUpper and ToLower given no culture, a string's Compare, CompareTo, StartsWith,
/// EndsWith, IndexOf and LastIndexOf given no StringComparison, CompareOptions or culture, strings (or tuples holding them)
/// sorted, searched or ranked by the default comparer (Order, OrderBy, ThenBy, Min, Max, MinBy, MaxBy, Sort, BinarySearch,
/// a sorted collection made with none, Comparer&lt;string&gt;.Default), and a regular expression, a [GeneratedRegex] too,
/// ignoring case with neither CultureInvariant nor a culture named. Every choice written passes, the current culture's
/// too. Looked at in every project but a test project (one that reaches xunit's Fact).</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CultureText : DiagnosticAnalyzer
{
    private const int IgnoreCase = 1;
    private const int CultureInvariant = 512;

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rules.CultureText];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Xunit.FactAttribute") is not null)
            {
                return;
            }
            Kinds kinds = new(start.Compilation);
            start.RegisterOperationAction(c => Report(c.ReportDiagnostic, c.Operation, kinds.Of(c.Operation)),
                OperationKind.Invocation, OperationKind.MethodReference, OperationKind.ObjectCreation, OperationKind.PropertyReference);
            // A [GeneratedRegex] method is generated code by its generator's part, so its attributes are read from each tree.
            start.RegisterSemanticModelAction(c =>
            {
                foreach (AttributeSyntax written in c.SemanticModel.SyntaxTree.GetRoot(c.CancellationToken).DescendantNodes().OfType<AttributeSyntax>())
                {
                    if (c.SemanticModel.GetOperation(written, c.CancellationToken) is IAttributeOperation attribute)
                    {
                        Report(c.ReportDiagnostic, attribute, kinds.Of(attribute));
                    }
                }
            });
        });
    }

    private const string Casing = "ToUpperInvariant or ToLowerInvariant, or the culture of the words a person reads";
    private const string Comparing = "StringComparison.Ordinal or OrdinalIgnoreCase, or the person's culture where a person reads the words (WordsMatch)";
    private const string Sorting = "StringComparer.Ordinal, or Collation.Shown for a list a person reads";
    private const string Matching = "RegexOptions.CultureInvariant";

    private static void Report(Action<Diagnostic> report, IOperation operation, string[]? said)
    {
        if (said is not null)
        {
            report(Diagnostic.Create(Rules.CultureText, operation.Syntax.GetLocation(), said[0], said[1], said[2]));
        }
    }

    /// <summary>What the rule knows of this compilation's types.</summary>
    private sealed class Kinds(Compilation compilation)
    {
        private readonly INamedTypeSymbol? comparison = compilation.GetTypeByMetadataName("System.StringComparison");
        private readonly INamedTypeSymbol? options = compilation.GetTypeByMetadataName("System.Globalization.CompareOptions");
        private readonly INamedTypeSymbol? culture = compilation.GetTypeByMetadataName("System.Globalization.CultureInfo");
        private readonly INamedTypeSymbol? enumerable = compilation.GetTypeByMetadataName("System.Linq.Enumerable");
        private readonly INamedTypeSymbol? list = compilation.GetTypeByMetadataName("System.Collections.Generic.List`1");
        private readonly INamedTypeSymbol? array = compilation.GetTypeByMetadataName("System.Array");
        private readonly INamedTypeSymbol? comparer = compilation.GetTypeByMetadataName("System.Collections.Generic.Comparer`1");
        private readonly INamedTypeSymbol? icomparer = compilation.GetTypeByMetadataName("System.Collections.Generic.IComparer`1");
        private readonly INamedTypeSymbol? regex = compilation.GetTypeByMetadataName("System.Text.RegularExpressions.Regex");
        private readonly INamedTypeSymbol? regexOptions = compilation.GetTypeByMetadataName("System.Text.RegularExpressions.RegexOptions");
        private readonly INamedTypeSymbol? generated = compilation.GetTypeByMetadataName("System.Text.RegularExpressions.GeneratedRegexAttribute");
        private readonly ImmutableArray<INamedTypeSymbol?> sorted = [.. new[]
        {
            "System.Collections.Generic.SortedSet`1", "System.Collections.Generic.SortedDictionary`2", "System.Collections.Generic.SortedList`2",
        }.Select(compilation.GetTypeByMetadataName)];

        /// <summary>The rule's message's words for an operation that cases, compares, sorts or matches text by the machine's
        /// culture with no choice written: what it is, what it does and what to write instead; null for any other.</summary>
        public string[]? Of(IOperation operation) => operation switch
        {
            IInvocationOperation call => Called(call.TargetMethod, call.Arguments),
            IMethodReferenceOperation named => Called(named.Method, []),
            IObjectCreationOperation { Constructor: { } made } when sorted.Any(s => Symbols.Same(made.ContainingType.OriginalDefinition, s))
                && TextKey(made.ContainingType.TypeArguments[0]) && !made.Parameters.Any(Compares) => [$"new {made.ContainingType.Name}<string>", "sorts", Sorting],
            IObjectCreationOperation { Constructor: { } made } creation when Symbols.Same(made.ContainingType, regex) && IgnoresCase(creation.Arguments) =>
                ["new Regex", "matches", Matching],
            IAttributeOperation { Operation: IObjectCreationOperation { Constructor: { } made } creation } when Symbols.Same(made.ContainingType, generated)
                && !made.Parameters.Any(p => p.Name == "cultureName") && IgnoresCase(creation.Arguments) => ["[GeneratedRegex]", "matches", Matching],
            IPropertyReferenceOperation { Property: { Name: "Default" } property } when Symbols.Same(property.ContainingType.OriginalDefinition, comparer)
                && TextKey(property.ContainingType.TypeArguments[0]) => ["Comparer<string>.Default", "compares", Sorting],
            _ => null,
        };

        private string[]? Called(IMethodSymbol method, ImmutableArray<IArgumentOperation> arguments)
        {
            INamedTypeSymbol home = method.ContainingType;
            if (home.SpecialType == SpecialType.System_String)
            {
                return method.Name switch
                {
                    "ToUpper" or "ToLower" when method.Parameters.Length == 0 => [method.Name, "cases", Casing],
                    "Compare" or "CompareTo" or "StartsWith" or "EndsWith" or "IndexOf" or "LastIndexOf"
                        when !method.Parameters.Any(Chooses) && method.Parameters.FirstOrDefault()?.Type.SpecialType != SpecialType.System_Char =>
                        [method.Name, "compares", Comparing],
                    _ => null,
                };
            }
            if (home.SpecialType == SpecialType.System_Char && method.Name is "ToUpper" or "ToLower" && method.Parameters.Length == 1)
            {
                return [$"char.{method.Name}", "cases", Casing];
            }
            if (Symbols.Same(home, regex) && IgnoresCase(arguments))
            {
                return [$"Regex.{method.Name}", "matches", Matching];
            }
            if (method.Parameters.Any(Compares))
            {
                return null;
            }
            bool sorts = Symbols.Same(home, enumerable) && method.Name switch
            {
                "Order" or "OrderDescending" => TextKey(method.TypeArguments[0]),
                "OrderBy" or "OrderByDescending" or "ThenBy" or "ThenByDescending" or "MinBy" or "MaxBy" => TextKey(method.TypeArguments[1]),
                "Min" or "Max" => TextKey(method.ReturnType),
                _ => false,
            } || method.Name is "Sort" or "BinarySearch" && (Symbols.Same(home.OriginalDefinition, list) && TextKey(home.TypeArguments[0])
                || Symbols.Same(home, array) && arguments.FirstOrDefault()?.Value is { } given && Unconverted(given).Type is IArrayTypeSymbol { ElementType: { } element }
                    && TextKey(element));
            return sorts ? [method.Name, "sorts", Sorting] : null;
        }

        /// <summary>Whether a parameter names how text compares: a StringComparison, CompareOptions or culture.</summary>
        private bool Chooses(IParameterSymbol parameter) => Symbols.Same(parameter.Type, comparison) || Symbols.Same(parameter.Type, options)
            || Symbols.Same(parameter.Type, culture);

        /// <summary>Whether a parameter takes a comparer, or a comparison to sort by.</summary>
        private bool Compares(IParameterSymbol parameter) => parameter.Type is INamedTypeSymbol type
            && (Symbols.Same(type.OriginalDefinition, icomparer) || type.Name is "IComparer" or "Comparison" or "IEqualityComparer");

        private bool IgnoresCase(ImmutableArray<IArgumentOperation> arguments) => arguments.Any(a => Symbols.Same(a.Parameter?.Type, regexOptions)
            && a.Value.ConstantValue is { HasValue: true, Value: int set } && Ignores(set));

        private static bool Ignores(int set) => (set & IgnoreCase) != 0 && (set & CultureInvariant) == 0;

        /// <summary>Whether values of <paramref name="type"/> compare as strings: a string, or a tuple holding one.</summary>
        private static bool TextKey(ITypeSymbol type) => type.SpecialType == SpecialType.System_String
            || type is INamedTypeSymbol { IsTupleType: true } tuple && tuple.TupleElements.Any(e => TextKey(e.Type))
            || type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable && TextKey(nullable.TypeArguments[0]);

        private static IOperation Unconverted(IOperation operation) =>
            operation is IConversionOperation { IsImplicit: true } conversion ? Unconverted(conversion.Operand) : operation;
    }
}
