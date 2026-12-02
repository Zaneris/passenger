using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Passenger.Analyzers;

/// <summary>What the rules ask of symbols.</summary>
internal static class Symbols
{
    /// <summary>Whether <paramref name="one"/> is <paramref name="other"/>; never where there is no first.</summary>
    public static bool Same(ISymbol? one, ISymbol? other) => one is not null && SymbolEqualityComparer.Default.Equals(one, other);

    /// <summary>Whether <paramref name="symbol"/> is <paramref name="home"/> or inside it: one of its members, a type
    /// nested in it, or a local function or lambda of one of those.</summary>
    public static bool Within(ISymbol? symbol, INamedTypeSymbol home)
    {
        for (ISymbol? at = symbol; at is not null; at = at.ContainingSymbol)
        {
            if (Same(at, home))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a type holds a moment a person may read: a DateTime, DateTimeOffset, DateOnly or TimeOnly, or one
    /// of them that may be null.</summary>
    public static bool IsMoment(ITypeSymbol? type) => (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments.Length: 1 } nullable
        ? nullable.TypeArguments[0] : type) switch
    {
        { SpecialType: SpecialType.System_DateTime } => true,
        INamedTypeSymbol { Name: "DateTimeOffset" or "DateOnly" or "TimeOnly", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } } => true,
        _ => false,
    };

    /// <summary>Whether an operation writes a moment as text: its ToString (in any format or culture) or one of its own
    /// ToShortDateString and the like.</summary>
    public static bool WritesMoment(IOperation operation) => operation is IInvocationOperation
    {
        TargetMethod.Name: "ToString" or "ToShortDateString" or "ToLongDateString" or "ToShortTimeString" or "ToLongTimeString", Instance.Type: { } of,
    } && IsMoment(of);
}
