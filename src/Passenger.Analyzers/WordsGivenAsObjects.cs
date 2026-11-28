using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.Analyzers;

/// <summary>PSG0015: Words given to a control as an object: assigned to a property of one that takes any object (its
/// Content, Header) but those the code keeps (Tag), by an indexer or SetValue but of ShownWords' properties, or passed as an
/// object to a method of Avalonia's (ToolTip.SetTip, an item added). The control shows them by ToString in the language of
/// that moment, never again; ShownWords is the one way a control is given words.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class WordsGivenAsObjects() : HomeOnlyRule(Rules.WordsGivenAsObject, "Passenger.Editor.ShownWords", OperationKind.Conversion)
{
    /// <summary>A control's properties that hold an object for the code, never shown.</summary>
    private static readonly string[] Kept = ["Tag", "DataContext"];

    protected override Func<IOperation, object[]?>? Finder(Compilation compilation)
    {
        if (compilation.GetTypeByMetadataName("Passenger.Core.Words") is not { } words || compilation.GetTypeByMetadataName("Avalonia.AvaloniaObject") is not { } control
            || compilation.GetTypeByMetadataName("Passenger.Editor.ShownWords") is not { } shown)
        {
            return null;
        }
        return operation => operation is IConversionOperation { IsImplicit: true, Type.SpecialType: SpecialType.System_Object, Operand.Type: { } of } given
            && Symbols.Same(of, words) ? Taker(given, control, shown) : null;
    }

    /// <summary>What takes the object: a control's property assigned it (by an indexer or SetValue, one not ShownWords'),
    /// or an Avalonia method given it; null for anything else.</summary>
    private static object[]? Taker(IConversionOperation given, INamedTypeSymbol control, INamedTypeSymbol shown) => given.Parent switch
    {
        ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property: { IsIndexer: true } indexer, Arguments.Length: 1 } index }
            when Derives(indexer.ContainingType, control) => Shown(index.Arguments[0].Value, shown) ? null : [$"{Named(index.Arguments[0].Value)}, set by an indexer,"],
        ISimpleAssignmentOperation { Target: IPropertyReferenceOperation { Property: { } property } } when Derives(property.ContainingType, control) && !Kept.Contains(property.Name) =>
            [$"A {property.ContainingType.Name}'s {property.Name}"],
        IArgumentOperation { Parent: IInvocationOperation { TargetMethod: { } method } call } when Avalonias(method.ContainingType) =>
            method.Name == "SetValue" && call.Arguments.Length > 0 && Shown(call.Arguments[0].Value, shown) ? null : [$"{method.ContainingType.Name}.{method.Name}"],
        _ => null,
    };

    /// <summary>Whether a property given is one of ShownWords', which says the words into the control.</summary>
    private static bool Shown(IOperation key, INamedTypeSymbol shown) => Unconverted(key) is IFieldReferenceOperation { Field.ContainingType: { } type } && Symbols.Same(type, shown);

    private static string Named(IOperation key) => Unconverted(key) is IMemberReferenceOperation { Member: { } member } ? $"{member.ContainingType.Name}.{member.Name}" : "A property";

    private static IOperation Unconverted(IOperation operation) => operation is IConversionOperation { IsImplicit: true } conversion ? Unconverted(conversion.Operand) : operation;

    private static bool Avalonias(INamedTypeSymbol type) =>
        type.ContainingNamespace?.ToDisplayString() is { } space && (space == "Avalonia" || space.StartsWith("Avalonia.", StringComparison.Ordinal));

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
