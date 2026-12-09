using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.Analyzers;

/// <summary>PSG0021: a string cut short where it runs long by hand: its leading part taken by a range from its start, by
/// Substring from 0 or by Remove, at a limit the code writes (a constant), at most its length by Math.Min or under a
/// condition on its length (a ?:, an if, the left of an &amp;&amp;), anywhere but inside TextCuts, whose To cuts at a whole
/// character; a cut at a place found in the text passes. Looked at wherever TextCuts can be reached but in a test project
/// (one that reaches xunit's Fact), whose words no person reads.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TextCutsByHand() : HomeOnlyRule(Rules.TextCutByHand, "Passenger.Core.TextCuts", OperationKind.ImplicitIndexerReference, OperationKind.Invocation)
{
    protected override Func<IOperation, object[]?>? Finder(Compilation compilation)
    {
        if (compilation.GetTypeByMetadataName("Xunit.FactAttribute") is not null)
        {
            return null;
        }
        return operation => Cut(operation) is ({ } text, { } count) && (AtMostLength(count, Written(text)) || (IsLimit(count) && UnderLength(operation, Written(text))))
            ? [text.Syntax.ToString()]
            : null;
    }

    /// <summary>The string a leading cut is of and the count it is cut at; none for any other operation.</summary>
    private static (IOperation? Text, IOperation? Count) Cut(IOperation operation)
    {
        switch (operation)
        {
            case IImplicitIndexerReferenceOperation { Instance.Type.SpecialType: SpecialType.System_String, Argument: IRangeOperation range } indexed
                when (range.LeftOperand is null || Bare(range.LeftOperand).ConstantValue is { HasValue: true, Value: 0 })
                    && range.RightOperand is { } end && Bare(end) is not IUnaryOperation { OperatorKind: UnaryOperatorKind.Hat }:
                return (Receiver(indexed.Instance), Bare(end));
            case IInvocationOperation { Instance.Type.SpecialType: SpecialType.System_String, TargetMethod.Name: "Substring", Arguments.Length: 2 } call
                when call.Arguments[0].Value.ConstantValue is { HasValue: true, Value: 0 }:
                return (Receiver(call.Instance!), Bare(call.Arguments[1].Value));
            case IInvocationOperation { Instance.Type.SpecialType: SpecialType.System_String, TargetMethod.Name: "Remove", Arguments.Length: 1 } call:
                return (Receiver(call.Instance!), Bare(call.Arguments[0].Value));
            default:
                return (null, null);
        }
    }

    /// <summary>What a conditional access (<c>text?[..8]</c>) is of, else the receiver itself.</summary>
    private static IOperation Receiver(IOperation instance) =>
        instance is IConditionalAccessInstanceOperation && instance.Parent?.Parent is IConditionalAccessOperation access ? access.Operation : instance;

    /// <summary>An operation with the conversions the compiler put around it (an int made an Index) left out.</summary>
    private static IOperation Bare(IOperation operation) => operation is IConversionOperation { IsImplicit: true } converted ? Bare(converted.Operand) : operation;

    /// <summary>An operation as written, its white space left out, by which a text is told wherever its length is read.</summary>
    private static string Written(IOperation operation) => string.Concat(operation.Syntax.ToString().Where(c => !char.IsWhiteSpace(c)));

    /// <summary>Whether a count is a limit, a constant, rather than a place found in the text.</summary>
    private static bool IsLimit(IOperation count) => Bare(count).ConstantValue.HasValue;

    /// <summary>Whether an operation reads the length of the text written so.</summary>
    private static bool IsLength(IOperation operation, string text) =>
        Bare(operation) is IPropertyReferenceOperation { Property.Name: "Length", Instance: { } of } && Written(Receiver(of)) == text;

    /// <summary>Whether a count is Math.Min of the text's length and a limit: the text, at most that long.</summary>
    private static bool AtMostLength(IOperation count, string text) =>
        count is IInvocationOperation { TargetMethod: { Name: "Min", ContainingType: { Name: "Math", ContainingNamespace.Name: "System" } }, Arguments.Length: 2 } least
        && least.Arguments.Any(a => IsLength(a.Value, text)) && least.Arguments.Any(a => IsLimit(a.Value));

    /// <summary>Whether the cut stands where a condition comparing the text's length holds or fails: a branch of a ?: or an
    /// if, or the right of an &amp;&amp;.</summary>
    private static bool UnderLength(IOperation cut, string text)
    {
        for (IOperation at = cut; at.Parent is { } above; at = above)
        {
            IOperation? condition = above switch
            {
                IConditionalOperation chosen when !ReferenceEquals(at, chosen.Condition) => chosen.Condition,
                IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd } both when ReferenceEquals(at, both.RightOperand) => both.LeftOperand,
                _ => null,
            };
            if (condition is not null && Compares(condition, text))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a condition compares the text's length: by &lt;, &lt;=, &gt; or &gt;=, by a relational pattern of
    /// it, or by a pattern of the text whose Length is relational.</summary>
    private static bool Compares(IOperation condition, string text) => condition.DescendantsAndSelf().Any(operation => operation switch
    {
        IBinaryOperation { OperatorKind: BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual } compared =>
            IsLength(compared.LeftOperand, text) || IsLength(compared.RightOperand, text),
        IIsPatternOperation tested when IsLength(tested.Value, text) => Relational(tested.Pattern),
        IIsPatternOperation tested when Written(Bare(tested.Value)) == text => tested.Pattern.DescendantsAndSelf().OfType<IPropertySubpatternOperation>()
            .Any(p => p.Member is IPropertyReferenceOperation { Property.Name: "Length" } && Relational(p.Pattern)),
        _ => false,
    });

    /// <summary>Whether a pattern compares by &lt;, &lt;=, &gt; or &gt;= (&gt; 8).</summary>
    private static bool Relational(IPatternOperation pattern) => pattern.DescendantsAndSelf().OfType<IRelationalPatternOperation>().Any();
}
