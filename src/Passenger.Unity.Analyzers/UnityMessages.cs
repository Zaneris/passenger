using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Passenger.Unity.Analyzers;

/// <summary>Unity calls a script's messages (Update, OnCollisionEnter) by their names alone, so a private one is used and
/// its parameters are given however its body reads them: the server's findings of an unused private member (IDE0051) and
/// of an unused parameter (IDE0060) are suppressed on a method of a MonoBehaviour or ScriptableObject named as one of the
/// messages Unity's scripting reference lists for that class (<see cref="UnityScriptMessages"/>).</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnityMessages : DiagnosticSuppressor
{
    private const string UnusedMember = "IDE0051";
    private const string UnusedParameter = "IDE0060";

    private static readonly SuppressionDescriptor Called = new("PSU0001", UnusedMember, "Unity calls a script's messages by their names");
    private static readonly SuppressionDescriptor Given = new("PSU0002", UnusedParameter, "Unity gives a script's messages their parameters");

    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions { get; } = [Called, Given];

    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        foreach (Diagnostic diagnostic in context.ReportedDiagnostics)
        {
            if (diagnostic.Location.SourceTree is not { } tree)
            {
                continue;
            }
            SyntaxNode found = tree.GetRoot(context.CancellationToken).FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
            if (found.AncestorsAndSelf().OfType<MethodDeclarationSyntax>().FirstOrDefault() is { } method
                && context.GetSemanticModel(tree).GetDeclaredSymbol(method, context.CancellationToken) is IMethodSymbol symbol && IsMessage(symbol))
            {
                context.ReportSuppression(Suppression.Create(diagnostic.Id == UnusedMember ? Called : Given, diagnostic));
            }
        }
    }

    /// <summary>Whether Unity calls a method as a message: an instance method named as one of those its class's Unity base
    /// lists (<see cref="UnityScriptMessages.Of"/>).</summary>
    private static bool IsMessage(IMethodSymbol method) =>
        !method.IsStatic && method.MethodKind == MethodKind.Ordinary && method.ContainingType is { } type
        && UnityScriptMessages.Of(type).Any(m => m.Name == method.Name);
}
