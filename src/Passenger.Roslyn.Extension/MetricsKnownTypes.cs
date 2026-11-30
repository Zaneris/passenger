using Microsoft.CodeAnalysis;

namespace Microsoft.CodeAnalysis.CodeMetrics;

/// <summary>The two attribute types used by Roslyn's coupling calculation.</summary>
internal sealed class MetricsKnownTypes(Compilation compilation)
{
    private readonly INamedTypeSymbol? compilerGenerated = Find(compilation, "System.Runtime.CompilerServices.CompilerGeneratedAttribute");
    private readonly INamedTypeSymbol? generatedCode = Find(compilation, "System.CodeDom.Compiler.GeneratedCodeAttribute");

    internal bool IsGenerated(INamedTypeSymbol? attribute) =>
        attribute is not null && (SymbolEqualityComparer.Default.Equals(attribute, compilerGenerated)
            || SymbolEqualityComparer.Default.Equals(attribute, generatedCode));

    private static INamedTypeSymbol? Find(Compilation compilation, string name)
    {
        if (compilation.Assembly.GetTypeByMetadataName(name) is { } own)
        {
            return own;
        }
        INamedTypeSymbol? found = null;
        foreach (INamedTypeSymbol type in compilation.GetTypesByMetadataName(name))
        {
            if (type.DeclaredAccessibility != Accessibility.Public
                && (type.DeclaredAccessibility != Accessibility.Internal || !type.ContainingAssembly.GivesAccessTo(compilation.Assembly)))
            {
                continue;
            }
            if (found is not null)
            {
                return null;
            }
            found = type;
        }
        return found;
    }
}
