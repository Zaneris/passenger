using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Simplification;

namespace Passenger.WindowsForms.Fixes;

/// <summary>What stands for a value where there is no Windows: the default of its type, but for a task, which somebody awaits, one that is done and gives the default.</summary>
internal static class Nothing
{
    public static SyntaxNode Of(SyntaxGenerator made, Compilation compilation, ITypeSymbol type)
    {
        const string Tasks = "System.Threading.Tasks.Task";
        if (compilation.GetTypeByMetadataName(Tasks) is not { } task)
        {
            return made.DefaultExpression(type);
        }
        if (SymbolEqualityComparer.Default.Equals(type, task))
        {
            return made.MemberAccessExpression(Named(), "CompletedTask");
        }
        return type is INamedTypeSymbol { TypeArguments: { Length: 1 } gives } && SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, compilation.GetTypeByMetadataName(Tasks + "`1"))
            ? made.InvocationExpression(made.MemberAccessExpression(Named(), made.GenericName("FromResult", gives)), Of(made, compilation, gives[0])) : made.DefaultExpression(type);

        SyntaxNode Named() => made.TypeExpression(task).WithAdditionalAnnotations(Simplifier.Annotation, Simplifier.AddImportsAnnotation);
    }
}
