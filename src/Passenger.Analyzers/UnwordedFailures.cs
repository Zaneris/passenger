using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.Analyzers;

/// <summary>PSG0016: a failure made from a message written in the code (a literal or interpolated message with a letter in
/// it), where what fails reaches a person through another's answer (the debugger's, whose failures its answer carries to
/// the window): made from a message, it carries it in one language, a worded failure's (IWordedFailure) too, whose words
/// constructor keeps words. A failure of a call made wrongly (an argument's exception) no person's action reaches, and
/// passes, as does one only a bug reaches (UnreachableException), whose English a bug report reads, and one made in a place
/// marked [VerbatimWords], which only an agent, a log or another program reads.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnwordedFailures() : HomeOnlyRule(Rules.UnwordedFailure, "Passenger.Core.IWordedFailure", OperationKind.ObjectCreation)
{
    protected override Func<IOperation, object[]?>? Finder(Compilation compilation)
    {
        if (compilation.GetTypeByMetadataName("Passenger.Core.IWordedFailure") is null || compilation.GetTypeByMetadataName("System.Exception") is not { } exception
            || compilation.GetTypeByMetadataName("System.ArgumentException") is not { } argument)
        {
            return null;
        }
        INamedTypeSymbol? unreachable = compilation.GetTypeByMetadataName("System.Diagnostics.UnreachableException");
        return operation => operation is IObjectCreationOperation { Type: INamedTypeSymbol type } made && Derives(type, exception) && !Derives(type, argument)
            && (unreachable is null || !Derives(type, unreachable))
            && made.Arguments.FirstOrDefault(a => a.Parameter is { Name: "message", Type.SpecialType: SpecialType.System_String }) is { } message
            && Text(message.Value) is { } text && text.Any(char.IsLetter)
            ? [type.Name, text.Length > 60 ? text.Substring(0, 60) + "…" : text]
            : null;
    }

    protected override bool Passes(ISymbol? containing) => WordsAttributes.InVerbatim(containing);

    /// <summary>The text of a literal or an interpolation, its holes as {}.</summary>
    private static string? Text(IOperation operation) => operation switch
    {
        ILiteralOperation { ConstantValue: { HasValue: true, Value: string text } } => text,
        IInterpolatedStringOperation interpolated => string.Concat(interpolated.Parts.Select(p => p is IInterpolatedStringTextOperation t ? Text(t.Text) : "{}")),
        IConversionOperation { IsImplicit: true } conversion => Text(conversion.Operand),
        _ => null,
    };

    private static bool Derives(INamedTypeSymbol? type, INamedTypeSymbol from)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (Symbols.Same(type, from))
            {
                return true;
            }
        }
        return false;
    }
}
