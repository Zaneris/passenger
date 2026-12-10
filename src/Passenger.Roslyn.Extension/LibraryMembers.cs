using Microsoft.CodeAnalysis;

namespace Passenger.Roslyn.Extension;

/// <summary>A library's member a file names by its name and its kind, as its documentation id's letter writes it (P, F, M,
/// E): one its type declares, else one an extension block of it declares (a static class's C# extension property, which
/// MAUI's XAML sets).</summary>
internal static class LibraryMembers
{
    public static ISymbol? Named(INamedTypeSymbol type, string name, string? kind) =>
        type.GetMembers(name).FirstOrDefault(m => KindOf(m) == kind)
        ?? type.GetTypeMembers().Where(t => t.IsExtension).SelectMany(t => t.GetMembers(name)).FirstOrDefault(m => KindOf(m) == kind);

    /// <summary>A member's kind as its documentation id's letter.</summary>
    private static string? KindOf(ISymbol member) => member switch
    {
        IPropertySymbol => "P",
        IFieldSymbol => "F",
        IMethodSymbol => "M",
        IEventSymbol => "E",
        _ => null,
    };
}
