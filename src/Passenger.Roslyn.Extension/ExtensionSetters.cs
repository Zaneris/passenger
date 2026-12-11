using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Roslyn.Extension;

/// <summary>The C# extension properties code sets by calling each one's setter on its class, as MAUI's XAML generator writes
/// a page's InitializeComponent (<c>LabelExtensions.set_Tag(label, "a")</c>), which MAUI's Hot Reload patch sets none of.</summary>
internal static class ExtensionSetters
{
    /// <summary>Each set, in order: the class's setter called with the value it gives, and the type it takes the element as.</summary>
    public static List<(string Set, ITypeSymbol Element)> In(SemanticModel model, SyntaxNode root, CancellationToken cancel)
    {
        List<(string, ITypeSymbol)> sets = [];
        foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (call.ArgumentList.Arguments is [_, var value] && model.GetSymbolInfo(call, cancel).Symbol is IMethodSymbol { IsStatic: true, Parameters: [var element, _] } method
                && method.ContainingType.GetTypeMembers().Where(t => t.IsExtension).SelectMany(t => t.GetMembers().OfType<IPropertySymbol>())
                    .Any(p => SymbolEqualityComparer.Default.Equals(p.SetMethod?.AssociatedExtensionImplementation, method.OriginalDefinition)))
            {
                sets.Add(($"{method.ContainingType.ToDisplayString()}.{method.Name}({value.Expression})", element.Type));
            }
        }
        return sets;
    }
}
