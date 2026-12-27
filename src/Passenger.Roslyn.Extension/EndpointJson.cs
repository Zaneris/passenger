using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeRefactorings;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Editing;
using Microsoft.CodeAnalysis.Text;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>What a minimal API's endpoints read and write as JSON, of which .NET tells nothing: in an app for native AOT
/// each answers with an error until a source-generated context names its types and the app's JSON options hold it. Offered
/// at an endpoint that lacks one, it does so for all of the project's.</summary>
[ExportCodeRefactoringProvider(LanguageNames.CSharp, Name = nameof(EndpointJson))]
[Shared]
internal sealed class EndpointJson : CodeRefactoringProvider
{
    [ImportingConstructor]
    public EndpointJson()
    {
    }

    public override async Task ComputeRefactoringsAsync(CodeRefactoringContext context)
    {
        (Document document, TextSpan span, CancellationToken cancel) = context;
        if (!IsForAot(document.Project) || await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root
            || root.FindNode(span, getInnermostNodeForTie: true).AncestorsAndSelf().OfType<InvocationExpressionSyntax>().FirstOrDefault(c => CalledBy(c)?.StartsWith("Map", StringComparison.Ordinal) == true) is not { } call
            // Within a handler's own code nothing is asked about its endpoint.
            || span.Start > call.ArgumentList.OpenParenToken.Span.End && !call.ArgumentList.Arguments.Any(a => a.Expression is LiteralExpressionSyntax && a.Span.Contains(span))
            || await RouteReading.JsonAsync(document.Project, (document, call.Span), cancel).ConfigureAwait(false) is not { } found)
        {
            return;
        }
        context.RegisterRefactoring(CodeAction.Create(Wordings.EndpointJson(found.Name).English,
            async all => await RouteReading.JsonAsync(document.Project, null, all).ConfigureAwait(false) is { } every ? await every.Contexts.MadeAsync(all).ConfigureAwait(false) : document.Project.Solution,
            nameof(EndpointJson)), call.Span);
    }

    /// <summary>Whether a project is analyzed for native AOT or trimming, as its properties have the build say.</summary>
    private static bool IsForAot(Project project) => ((string[])["build_property.EnableAotAnalyzer", "build_property.EnableTrimAnalyzer"])
        .Any(p => project.AnalyzerOptions.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(p, out string? on) && string.Equals(on, "true", StringComparison.OrdinalIgnoreCase));
}

internal static partial class RouteReading
{
    private const string JsonOptions = "ConfigureHttpJsonOptions";

    /// <summary>The types a project's endpoints, or the one named, read and write as JSON, given to the context its JSON options
    /// hold, or to one they are made to hold; null where they lack none, or the app's builder isn't found.</summary>
    public static async Task<(JsonContexts Contexts, string Name)?> JsonAsync(Project project, (Document Document, TextSpan At)? only, CancellationToken cancel)
    {
        if (!IsWeb(project) || await project.GetCompilationAsync(cancel).ConfigureAwait(false) is not { } compilation
            || await JsonContexts.OfAsync(project, cancel).ConfigureAwait(false) is not { } contexts)
        {
            return null;
        }
        RouteCalls calls = new(project.Solution, null);
        ProjectRoutes reading = new(project, compilation, [], calls, cancel);
        HashSet<ITypeSymbol> types = new(SymbolEqualityComparer.Default);
        foreach (Site site in (await calls.InAsync(project, cancel).ConfigureAwait(false)).Endpoints.Where(s => only is not var (document, at) || (s.Document.Id == document.Id && s.Span == at)))
        {
            if (await site.BindAsync(cancel).ConfigureAwait(false) is { } bound)
            {
                types.UnionWith(await reading.JsonTypesAsync(bound.Call, bound.Model).ConfigureAwait(false));
            }
        }
        types.RemoveWhere(static t => !JsonCall.IsNamed(t));
        INamedTypeSymbol? held = null;
        foreach (Site site in await calls.NamedAsync(project, JsonOptions, cancel).ConfigureAwait(false))
        {
            if (await site.BindAsync(cancel).ConfigureAwait(false) is not { } bound)
            {
                continue;
            }
            foreach (IdentifierNameSyntax name in bound.Call.DescendantNodes().OfType<IdentifierNameSyntax>())
            {
                if (bound.Model.GetSymbolInfo(name, cancel).Symbol is INamedTypeSymbol named && contexts.Own.FirstOrDefault(c => SymbolEqualityComparer.Default.Equals(c.Context, named)) is { Context: { } context, Known: var known })
                {
                    held ??= context;
                    types.ExceptWith(known);
                }
            }
        }
        if (types.Count == 0)
        {
            return null;
        }
        ITypeSymbol[] lacked = [.. types.OrderBy(t => t.ToDisplayString(), StringComparer.Ordinal)];
        if (held is not null)
        {
            return (contexts, contexts.Tell(lacked, held, null, null));
        }
        foreach (string creates in (string[])["CreateSlimBuilder", "CreateBuilder", "CreateEmptyBuilder"])
        {
            foreach (Site site in await calls.NamedAsync(project, creates, cancel).ConfigureAwait(false))
            {
                if (await site.BindAsync(cancel).ConfigureAwait(false) is { } bound && bound.Model.GetSymbolInfo(bound.Call, cancel).Symbol?.ContainingType.ToDisplayString() == "Microsoft.AspNetCore.Builder.WebApplication"
                    && bound.Call.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Identifier.ValueText: var builder, Parent.Parent: LocalDeclarationStatementSyntax declared } })
                {
                    return (contexts, contexts.Tell(lacked, null, site.Document.Id, (declared.Parent as GlobalStatementSyntax ?? (SyntaxNode)declared, (after, _, context) => Holding(after, builder, context))));
                }
            }
        }
        return null;
    }

    /// <summary>The statement after the builder's that has the app's JSON options take their types from a context.</summary>
    private static SyntaxNode[] Holding(SyntaxNode declared, string builder, ExpressionSyntax context)
    {
        ExpressionStatementSyntax holding = (ExpressionStatementSyntax)SyntaxFactory.ParseStatement(
            $"{builder}.Services.{JsonOptions}(options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, Context.Default));");
        holding = holding.ReplaceNode(holding.DescendantNodes().OfType<IdentifierNameSyntax>().First(n => n.Identifier.ValueText == "Context"), context);
        holding = holding.WithLeadingTrivia(declared.GetLeadingTrivia().Reverse().TakeWhile(t => t.IsKind(SyntaxKind.WhitespaceTrivia))).WithTrailingTrivia(declared.GetTrailingTrivia().Where(t => t.IsKind(SyntaxKind.EndOfLineTrivia)));
        return [declared is GlobalStatementSyntax ? SyntaxFactory.GlobalStatement(holding) : holding];
    }

    private sealed partial class ProjectRoutes
    {
        /// <summary>The types one endpoint reads its body as and answers with, as JSON.</summary>
        public async Task<IReadOnlyList<ITypeSymbol>> JsonTypesAsync(InvocationExpressionSyntax map, SemanticModel model)
        {
            if (model.GetSymbolInfo(map, cancel).Symbol is not IMethodSymbol method || (method.ReducedFrom ?? method).ContainingType.ToDisplayString() != EndpointExtensions
                || Argument(map, method, "handler") is not { } handler || HandlerOf(handler, model) is not { } handled)
            {
                return [];
            }
            registrations = (await calls.InAsync(project, cancel).ConfigureAwait(false)).Services;
            bool bodied = method.Name is "MapPost" or "MapPut" or "MapPatch";
            string template = Constant(Argument(map, method, "pattern"), model, cancel) ?? string.Empty;
            List<ITypeSymbol> types = [];
            if (Bind(template, handled.Parameters, apiController: true, bodied, minimal: true).Body is { SpecialType: not SpecialType.System_String } body)
            {
                types.Add(body);
            }
            Answered(handled.ReturnType, types);
            if (handled.DeclaringSyntaxReferences is [var written] && await written.GetSyntaxAsync(cancel).ConfigureAwait(false) is { } code)
            {
                SemanticModel within = code.SyntaxTree == model.SyntaxTree ? model : compilation.GetSemanticModel(code.SyntaxTree);
                foreach (InvocationExpressionSyntax call in code.DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    // Results.Ok(order) says no more than that it answers: what it is given does.
                    if (within.GetSymbolInfo(call, cancel).Symbol is IMethodSymbol { IsStatic: true } result && result.ContainingType.ToDisplayString() is "Microsoft.AspNetCore.Http.Results" or "Microsoft.AspNetCore.Http.TypedResults"
                        && (Argument(call, result, "value") ?? Argument(call, result, "data") ?? Argument(call, result, "error")) is { } value && within.GetTypeInfo(value, cancel).Type is { } given)
                    {
                        Answered(given, types);
                    }
                }
            }
            return types;
        }

        /// <summary>What a handler's answer has written as JSON: what a task gives, each of the results it may be, a text or a
        /// result with nothing in it none.</summary>
        private static void Answered(ITypeSymbol type, List<ITypeSymbol> types)
        {
            if (type.SpecialType is SpecialType.System_Void or SpecialType.System_String)
            {
                return;
            }
            string space = type.ContainingNamespace?.ToDisplayString() ?? string.Empty;
            if (type is INamedTypeSymbol { Name: "Task" or "ValueTask" } task && space == "System.Threading.Tasks"
                || type is INamedTypeSymbol && type.AllInterfaces.Prepend(type).Any(i => i.ToDisplayString() == "Microsoft.AspNetCore.Http.IResult"))
            {
                foreach (ITypeSymbol held in ((INamedTypeSymbol)type).TypeArguments)
                {
                    Answered(held, types);
                }
                return;
            }
            types.Add(type);
        }
    }
}
