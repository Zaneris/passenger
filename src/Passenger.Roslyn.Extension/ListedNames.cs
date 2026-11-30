using Microsoft.CodeAnalysis;

namespace Passenger.Roslyn.Extension;

/// <summary>How the code's types and members are named in a list of them: by name, never with the keyword of their kind
/// (an event is Spoke, not event Spoke).</summary>
internal static class ListedNames
{
    /// <summary>A type: with the types it is nested in and its type parameters.</summary>
    public static readonly SymbolDisplayFormat Type = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

    /// <summary>A member: its name, with its parameters' types and how each is passed, as an overload is told apart.</summary>
    public static readonly SymbolDisplayFormat Member = new(
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        memberOptions: SymbolDisplayMemberOptions.IncludeParameters,
        parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeParamsRefOut,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);
}
