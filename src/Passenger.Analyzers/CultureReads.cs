using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.Analyzers;

/// <summary>PSG0020: a fractional number or a moment read from text in the culture of the machine the code runs on (a
/// float's, double's, decimal's, Half's, DateTime's, DateTimeOffset's, TimeSpan's, DateOnly's or TimeOnly's Parse, TryParse
/// and their Exact forms, and Convert's, given no provider or a null one), and a moment written in it (its ToString, a hole
/// of an interpolated string, or a string joined by +), but in a round-trip format (o, r, s, u; a TimeSpan in any but g and
/// G), which reads alike in every culture. A whole number reads alike in every culture, and a provider the code names, the
/// current culture too, is its choice. Looked at in every project but a test project (one that reaches xunit's Fact).</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CultureReads : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = [Rules.CultureRead];

    private const string Reading = "give it CultureInfo.InvariantCulture where a program wrote the text, or the person's culture where a person typed it";
    private const string Writing = "say it to a person through Moments, or write it for a program in the invariant culture or a round-trip format (o, s, u)";

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (start.Compilation.GetTypeByMetadataName("System.IFormatProvider") is not { } provider
                || start.Compilation.GetTypeByMetadataName("Xunit.FactAttribute") is not null)
            {
                return;
            }
            Kinds kinds = new(start.Compilation, new FormatCultures(start.Compilation, provider));
            start.RegisterOperationAction(c =>
            {
                if (kinds.Of(c.Operation) is { } said)
                {
                    c.ReportDiagnostic(Diagnostic.Create(Rules.CultureRead, c.Operation.Syntax.GetLocation(), said[0], said[1], said[2]));
                }
            }, OperationKind.Invocation, OperationKind.Interpolation, OperationKind.InterpolatedStringAppendFormatted, OperationKind.Binary);
        });
    }

    /// <summary>What the rule knows of this compilation's types.</summary>
    private sealed class Kinds(Compilation compilation, FormatCultures cultures)
    {
        private readonly INamedTypeSymbol? convert = compilation.GetTypeByMetadataName("System.Convert");
        private readonly INamedTypeSymbol? timeSpan = compilation.GetTypeByMetadataName("System.TimeSpan");
        private readonly INamedTypeSymbol? half = compilation.GetTypeByMetadataName("System.Half");

        /// <summary>The rule's message's words for an operation that reads a number or a moment, or writes a moment, in the
        /// machine's culture; null for any other.</summary>
        public string[]? Of(IOperation operation) => operation switch
        {
            IInvocationOperation call when call.TargetMethod.Name is "Parse" or "TryParse" or "ParseExact" or "TryParseExact"
                && Read(call.TargetMethod.ContainingType) && Machines(call) => [$"{call.TargetMethod.ContainingType.Name}.{call.TargetMethod.Name}", "reads its text", Reading],
            IInvocationOperation call when Symbols.Same(call.TargetMethod.ContainingType, convert) && call.TargetMethod.Name.StartsWith("To", StringComparison.Ordinal)
                && call.TargetMethod.Parameters.FirstOrDefault()?.Type.SpecialType == SpecialType.System_String && Read(call.TargetMethod.ReturnType)
                && !call.TargetMethod.Parameters.Any(p => p.Name == "fromBase") && Machines(call) => [$"Convert.{call.TargetMethod.Name}", "reads its text", Reading],
            IInvocationOperation { TargetMethod.Name: "ToString" } call when Moment(call.Instance) is { } kind && Machines(call)
                && !RoundTrips(kind, Format(call.Arguments.FirstOrDefault(a => a.Parameter?.Type.SpecialType == SpecialType.System_String)?.Value)) =>
                [$"{kind.Name}.ToString", "writes the moment", Writing],
            IInterpolationOperation hole => Hole(hole.Parent, hole.Expression, hole.FormatString),
            IInterpolatedStringAppendOperation { AppendCall: IInvocationOperation append } => Hole(operation.Parent,
                append.Arguments.FirstOrDefault(a => a.Parameter?.Ordinal == 0)?.Value, append.Arguments.FirstOrDefault(a => a.Parameter?.Name == "format")?.Value),
            IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, Type.SpecialType: SpecialType.System_String } join
                when (Moment(join.LeftOperand) ?? Moment(join.RightOperand)) is { } kind && !RoundTrips(kind, null) => [kind.Name, "is joined to a string", Writing],
            _ => null,
        };

        private string[]? Hole(IOperation? text, IOperation? value, IOperation? format) =>
            Moment(value) is { } kind && cultures.Of(text) is { } given && Unnamed(given.Provider) && !RoundTrips(kind, Format(format))
                ? [kind.Name, "is written in an interpolated string", Writing] : null;

        /// <summary>Whether a call names no provider: it takes none, or is given null.</summary>
        private bool Machines(IInvocationOperation call) => Unnamed(call.Arguments.FirstOrDefault(a => Symbols.Same(a.Parameter?.Type, cultures.Provider))?.Value);

        /// <summary>Whether <paramref name="given"/> names no provider: none, null or a default.</summary>
        private static bool Unnamed(IOperation? given) => FormatCultures.Unwrapped(given) is null or { ConstantValue: { HasValue: true, Value: null } } or IDefaultValueOperation;

        /// <summary>Whether text read as <paramref name="type"/> is read by a culture: a fractional number or a moment.</summary>
        private bool Read(ITypeSymbol type) => type.SpecialType is SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal
            or SpecialType.System_DateTime || Symbols.Same(type, half) || Symbols.Same(type, timeSpan) || Symbols.IsMoment(type);

        /// <summary>The moment type <paramref name="value"/> holds (a TimeSpan among them), null where it holds none.</summary>
        private INamedTypeSymbol? Moment(IOperation? value)
        {
            ITypeSymbol? type = FormatCultures.Unwrapped(value)?.Type;
            if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
            {
                type = nullable.TypeArguments[0];
            }
            return type is INamedTypeSymbol named && (Symbols.IsMoment(named) || Symbols.Same(named, timeSpan)) ? named : null;
        }

        /// <summary>Whether a moment of <paramref name="kind"/> written in <paramref name="format"/> reads alike in every
        /// culture: a round-trip format, or a TimeSpan in any but the general ones.</summary>
        private bool RoundTrips(INamedTypeSymbol kind, string? format) => Symbols.Same(kind, timeSpan)
            ? format is not ("g" or "G" or "?")
            : format is "o" or "O" or "r" or "R" or "s" or "u";

        /// <summary>A format written as a constant, "?" where it is made as the code runs, null where there is none.</summary>
        private static string? Format(IOperation? format) => format switch
        {
            null => null,
            { ConstantValue: { HasValue: true, Value: string written } } => written,
            { ConstantValue: { HasValue: true, Value: null } } => null,
            _ => "?",
        };
    }
}
