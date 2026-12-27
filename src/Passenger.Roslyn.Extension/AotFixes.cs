using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Simplification;
using Microsoft.CodeAnalysis.Text;

namespace Passenger.Roslyn.Extension;

/// <summary>What stands in the way of native AOT and .NET tells of but has no change for: an app's folder read from where
/// its assembly lies, which is nowhere once it is one file, and an array made of a type the code names.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(AotFixes))]
[Shared]
internal sealed class AotFixes : CodeFixProvider
{
    /// <summary>A call into what trimming may take away (RequiresUnreferencedCode).</summary>
    public const string NotTrimmed = "IL2026";

    /// <summary>A call into what writes code as it runs (RequiresDynamicCode).</summary>
    public const string NotAot = "IL3050";

    /// <summary>Assembly.Location, empty in an app of one file.</summary>
    private const string NoLocation = "IL3000";

    [ImportingConstructor]
    public AotFixes()
    {
    }

    public override ImmutableArray<string> FixableDiagnosticIds => [NotAot, NoLocation];

    public override FixAllProvider GetFixAllProvider() => FixAllProvider.Create(static async (all, document, told) =>
        await EditedAsync(document, told, all.CodeActionEquivalenceKey, all.CancellationToken).ConfigureAwait(false));

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        if (await SyntaxReads.BoundAsync(context.Document, context.CancellationToken).ConfigureAwait(false) is not ({ } root, { } model))
        {
            return;
        }
        foreach (Diagnostic told in context.Diagnostics)
        {
            if (Change(root, model, told, context.CancellationToken) is { } change)
            {
                context.RegisterCodeFix(CodeAction.Create((change.Key == nameof(Wordings.AppBaseDirectory) ? Wordings.AppBaseDirectory : Wordings.ArrayByNew).English,
                    async cancel => await EditedAsync(context.Document, [told], change.Key, cancel).ConfigureAwait(false) ?? context.Document, change.Key), told);
            }
        }
    }

    private static async Task<Document?> EditedAsync(Document document, ImmutableArray<Diagnostic> told, string? key, CancellationToken cancel)
    {
        if (await SyntaxReads.BoundAsync(document, cancel).ConfigureAwait(false) is not ({ } root, { } model))
        {
            return null;
        }
        SyntaxEditor editor = new(root, document.Project.Solution.Services);
        foreach ((string Key, SyntaxNode At, Func<SyntaxNode, SyntaxGenerator, SyntaxNode> Made) change in told.Select(d => Change(root, model, d, cancel)).OfType<(string Key, SyntaxNode At, Func<SyntaxNode, SyntaxGenerator, SyntaxNode> Made)>()
            .Where(c => c.Key == key).DistinctBy(c => c.At).OrderBy(c => c.At.Span.Length))
        {
            editor.ReplaceNode(change.At, change.Made);
        }
        return document.WithSyntaxRoot(editor.GetChangedRoot());
    }

    /// <summary>The change for one place told of, by the member that says it; null where there is none that keeps what the code does.</summary>
    private static (string Key, SyntaxNode At, Func<SyntaxNode, SyntaxGenerator, SyntaxNode> Made)? Change(SyntaxNode root, SemanticModel model, Diagnostic told, CancellationToken cancel)
    {
        TextSpan at = told.Location.SourceSpan;
        return told.Id == NoLocation ? Folder(root.FindNode(at, getInnermostNodeForTie: true), model, cancel)
            : SyntaxReads.CallAt(root, at) is { } call ? Array(call, model, cancel) : null;
    }

    /// <summary>The folder of an assembly's file: the app's own. Its name is needed without the separator BaseDirectory ends
    /// in, but where it only begins a path joined there.</summary>
    private static (string, SyntaxNode, Func<SyntaxNode, SyntaxGenerator, SyntaxNode>)? Folder(SyntaxNode at, SemanticModel model, CancellationToken cancel)
    {
        ExpressionSyntax? location = at.AncestorsAndSelf().OfType<ExpressionSyntax>().FirstOrDefault(e => model.GetOperation(e, cancel) is IPropertyReferenceOperation { Property: { Name: "Location", ContainingType.Name: "Assembly" } });
        while (location?.Parent is ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression })
        {
            location = (ExpressionSyntax)location.Parent;
        }
        if (location?.Parent is not ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax folder }
            || model.GetSymbolInfo(folder, cancel).Symbol is not IMethodSymbol { Name: "GetDirectoryName", ContainingType: { Name: "Path" } path }
            || path.ToDisplayString() != "System.IO.Path" || model.Compilation.GetTypeByMetadataName("System.AppContext") is not { } app)
        {
            return null;
        }
        SyntaxNode outer = folder;
        while (outer.Parent is ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression })
        {
            outer = outer.Parent;
        }
        bool joined = outer.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Arguments: [var first, _, ..], Parent: InvocationExpressionSyntax joining } } argument && argument == first
            && model.GetSymbolInfo(joining, cancel).Symbol is IMethodSymbol { Name: "Combine" or "Join", ContainingType.Name: "Path" };
        return (nameof(Wordings.AppBaseDirectory), outer is PostfixUnaryExpressionSyntax ? outer : folder, (now, write) =>
        {
            SyntaxNode directory = write.MemberAccessExpression(JsonCall.Named(write, app), "BaseDirectory");
            return (joined ? directory : write.InvocationExpression(write.MemberAccessExpression(JsonCall.Named(write, path), "TrimEndingDirectorySeparator"), directory)).WithTriviaFrom(now);
        });
    }

    /// <summary>Array.CreateInstance of a type the code names, of one length: that array made by new.</summary>
    private static (string, SyntaxNode, Func<SyntaxNode, SyntaxGenerator, SyntaxNode>)? Array(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancel)
    {
        if (model.GetOperation(call, cancel) is not IInvocationOperation { TargetMethod: { Name: "CreateInstance", ContainingType.SpecialType: SpecialType.System_Array, Parameters: [_, { Type.SpecialType: SpecialType.System_Int32 }] },
                Arguments: [{ Value: ITypeOfOperation { TypeOperand: { } element } }, _] }
            || element is INamedTypeSymbol { IsUnboundGenericType: true } || element.SpecialType == SpecialType.System_Void || element.IsRefLikeType || element is IArrayTypeSymbol or IPointerTypeSymbol)
        {
            return null;
        }
        return (nameof(Wordings.ArrayByNew), call, (now, write) =>
        {
            InvocationExpressionSyntax called = (InvocationExpressionSyntax)now;
            SeparatedSyntaxList<ArgumentSyntax> given = called.ArgumentList.Arguments;
            ArgumentSyntax length = given.First(a => a.NameColon is { Name.Identifier.ValueText: "length" } || (a.NameColon is null && a == given[^1]));
            return write.ArrayCreationExpression(JsonCall.Named(write, element), length.Expression.WithoutTrivia()).WithAdditionalAnnotations(Simplifier.Annotation).WithTriviaFrom(now);
        });
    }
}
