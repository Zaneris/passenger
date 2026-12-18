using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Tags;

namespace Passenger.Roslyn.Extension;

/// <summary>What a C# completion item names (<see cref="CompletionKind"/>), from its tags and the overloads it stands for.
/// An item's tags are those of one of its overloads, not always the same one, so it names an extension method only where
/// every overload is one: a type's static methods, some of them declared as extension methods, are methods. Compiled into
/// the unit tests too.</summary>
internal static class CompletionItemNames
{
    /// <summary>What an item of these tags and display suffix names, by its overloads where they were read (null where not).</summary>
    public static CompletionKind Of(ImmutableArray<string> tags, string? suffix, IReadOnlyList<ISymbol>? overloads) =>
        tags.Contains(WellKnownTags.ExtensionMethod) || tags.Contains(WellKnownTags.Method)
            ? ((overloads is [_, ..] ? overloads.All(IsExtension) : tags.Contains(WellKnownTags.ExtensionMethod)) ? CompletionKind.ExtensionMethod : CompletionKind.AsListed)
        : tags.Contains(WellKnownTags.Parameter) ? (suffix == ":" ? CompletionKind.NamedArgument : CompletionKind.Parameter)
        : tags.Contains(WellKnownTags.Local) || tags.Contains(WellKnownTags.RangeVariable) ? CompletionKind.Local
        : CompletionKind.AsListed;

    /// <summary>Whether a symbol is an extension method, declared with <c>this</c> or in an extension block.</summary>
    private static bool IsExtension(ISymbol symbol) => symbol is IMethodSymbol { IsExtensionMethod: true } or IMethodSymbol { ContainingType.IsExtension: true };
}
