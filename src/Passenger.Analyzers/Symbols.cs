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

    /// <summary>Whether text is words apart that a person reads rather than a name, a path or an identifier: a hole of an
    /// interpolation among them ("in {}"), one of them a word of lower-case letters ("UTF-8 BOM" and "Count = 3" are names), or a
    /// title as a command or a heading has one, two words or more of letters alone, the first with a capital ("Set Data Breakpoint").</summary>
    public static bool IsPhrase(string text)
    {
        if (!text.Trim().Contains(' '))
        {
            return false;
        }
        string[] apart = text.TrimEnd('…').Split(' ');
        return text.Split(' ', '\n').Any(word => word.Trim(',', '.', ':', ';', '(', ')', '!', '?').Length > 1 && word.Trim(',', '.', ':', ';', '(', ')', '!', '?').All(char.IsLower))
            || (char.IsUpper(text[0]) && apart.All(word => word.Length > 1 && word.All(char.IsLetter)));
    }

    /// <summary>Whether a constant's text is words a person reads: a phrase (<see cref="IsPhrase"/>), or one word as a title
    /// has it, a capital and lower-case letters ("Install…"), where a name has none, or more, or a sign in it.</summary>
    public static bool IsTitled(string text) => IsPhrase(text)
        || (text.TrimEnd('…') is { Length: > 1 } word && char.IsUpper(word[0]) && word.Skip(1).All(char.IsLower));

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
