using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Text;

namespace Passenger.Roslyn.Extension;

/// <summary>What of the folder's C# goes with an action of ASP.NET MVC 5 as it is renamed or looked for: the strings that name it
/// (<c>RedirectToAction("Pay")</c>, <c>[ActionName("Pay")]</c>) and those that name a view as it is named, the methods that answer by its
/// name (one for GET, one for POST), and whether it shows the view of its own name.</summary>
public sealed class ActionNames : IExtensionWorkspaceMessageHandler<ActionNamesAsked, ActionNamesFound>
{
    private static readonly ActionNamesFound None = new(null, null, string.Empty, null, [], [], []);

    public async Task<ActionNamesFound> ExecuteAsync(ActionNamesAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (SyntaxReads.DocumentIdsOf(context.Solution, message.Path).Select(context.Solution.GetDocument).OfType<Document>().FirstOrDefault() is not { } declaring
            || await declaring.Project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation
            || await AskedAsync(message, context.Solution, declaring, compilation, cancellationToken).ConfigureAwait(false) is not (INamedTypeSymbol controller, { } action)
            || !new Controllers(context.Solution, compilation).Has(controller))
        {
            return None;
        }
        IMethodSymbol[] answering = [.. Controllers.ActionsOf(controller).Where(a => a.Name.Equals(action, StringComparison.OrdinalIgnoreCase)).Select(static a => a.Method)];
        // One of another name (DeleteConfirmed, which answers by "Delete") keeps it: what goes with the action is the string that says so.
        IMethodSymbol[] own = [.. answering.Where(static m => Controllers.NamedBy(m) is null)];
        if (answering.Length == 0)
        {
            return None;
        }
        List<ActionNameUse> uses = [];
        foreach (IMethodSymbol method in answering.Except(own, SymbolEqualityComparer.Default).Cast<IMethodSymbol>())
        {
            if (Controllers.NamedBy(method)?.ApplicationSyntaxReference is { } said
                && (await said.GetSyntaxAsync(cancellationToken).ConfigureAwait(false)).DescendantNodes().OfType<LiteralExpressionSyntax>().FirstOrDefault() is { } literal && SyntaxReads.Exact(literal.Token))
            {
                SourceText text = await literal.SyntaxTree.GetTextAsync(cancellationToken).ConfigureAwait(false);
                uses.Add(new ActionNameUse(literal.SyntaxTree.FilePath, SyntaxReads.PlaceAt(text, literal.SpanStart + 1), SyntaxReads.PlaceAt(text, literal.Span.End - 1), RazorNameKind.Action, literal.Token.ValueText));
            }
        }
        HashSet<string> ids = [.. answering.Select(static m => m.GetDocumentationCommentId()).OfType<string>()];
        IEnumerable<ProjectId> reaching = context.Solution.GetProjectDependencyGraph().GetProjectsThatTransitivelyDependOnThisProject(declaring.Project.Id).Append(declaring.Project.Id);
        foreach (Document document in reaching.SelectMany(p => context.Solution.GetProject(p)!.Documents).Where(static d => d.FilePath is not null))
        {
            SourceText text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
            if (!text.ToString().Contains(action, StringComparison.OrdinalIgnoreCase) || await SyntaxReads.BoundAsync(document, cancellationToken).ConfigureAwait(false) is not (var root, { } model))
            {
                continue;
            }
            uses.AddRange(new MvcNames(context.Solution, model, cancellationToken).In(root, node => Within(node, model))
                .Where(n => n.Kind == RazorNameKind.Action ? n.Ids.Any(ids.Contains) : n.Kind == RazorNameKind.View && n.Value.Contains(action, StringComparison.OrdinalIgnoreCase))
                .Select(n => new ActionNameUse(document.FilePath!, SyntaxReads.PlaceAt(text, n.Start), SyntaxReads.PlaceAt(text, n.End), n.Kind, n.Value) { Controller = n.Within.Controller, Area = n.Within.Area }));
        }
        IMethodSymbol? asked = own.FirstOrDefault(m => m.GetDocumentationCommentId() == message.Id) ?? own.FirstOrDefault();
        List<CodePlace> others = [];
        foreach (IMethodSymbol other in own.Where(m => !SymbolEqualityComparer.Default.Equals(m, asked)))
        {
            IEnumerable<ReferencedSymbol> found = await SymbolFinder.FindReferencesAsync(other, context.Solution, cancellationToken).ConfigureAwait(false);
            others.AddRange(other.Locations.Concat(found.SelectMany(static f => f.Locations).Where(static l => l.Document is not SourceGeneratedDocument).Select(static l => l.Location))
                .Where(static l => l.IsInSource && l.SourceTree!.FilePath.Length > 0).Select(static l => l.GetLineSpan())
                .Select(static l => new CodePlace(l.Path, SyntaxReads.PlaceOf(l.StartLinePosition), SyntaxReads.PlaceOf(l.EndLinePosition))));
        }
        return new ActionNamesFound(Controllers.NameOf(controller), Controllers.AreaOf(controller), action, asked is null ? null : SymbolNames.Named(context.Solution, asked),
            [.. ids], [.. others.DistinctBy(static p => (p.Path, p.Start))], [.. uses.DistinctBy(static u => (u.Path, u.Start))])
        {
            ShowsOwnView = answering.SelectMany(static m => m.DeclaringSyntaxReferences).Any(r => ShowsOwn(r.GetSyntax(cancellationToken))),
            IsTaken = message.Name is { } name && Controllers.ActionsOf(controller).Any(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                && !answering.Contains(a.Method, SymbolEqualityComparer.Default) && answering.Any(m => AnswerAlike(m, a.Method))),
        };
    }

    /// <summary>The controller and the action's name that are asked of: the action given, the one a method answers by its own name, or the one a
    /// string at a place names. Null for a method that answers by none, or by another.</summary>
    private static async Task<(INamedTypeSymbol? Controller, string? Action)> AskedAsync(ActionNamesAsked asked, Solution solution, Document document, Compilation compilation, CancellationToken cancel)
    {
        if (asked.Id is { } id)
        {
            return DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation) is not IMethodSymbol method ? default
                : asked.Action is { } action ? (method.ContainingType, action) : Controllers.IsAction(method) && Controllers.NamedBy(method) is null ? (method.ContainingType, method.Name) : default;
        }
        if (asked.At is not { } at || await SyntaxReads.BoundAsync(document, cancel).ConfigureAwait(false) is not (var root, { } model))
        {
            return default;
        }
        SourceText text = await document.GetTextAsync(cancel).ConfigureAwait(false);
        int offset = text.Lines.GetPosition(new LinePosition(at.Line, at.Character));
        if (root.FindToken(offset).Parent is not LiteralExpressionSyntax literal || !literal.IsKind(SyntaxKind.StringLiteralExpression) || !SyntaxReads.Exact(literal.Token))
        {
            return default;
        }
        if (literal.FirstAncestorOrSelf<AttributeSyntax>()?.Parent?.Parent is MethodDeclarationSyntax declared && model.GetDeclaredSymbol(declared, cancel) is { } named && Controllers.IsAction(named)
            && Controllers.NamedBy(named)?.ApplicationSyntaxReference?.Span.Contains(offset) == true)
        {
            return (named.ContainingType, literal.Token.ValueText);
        }
        return new MvcNames(solution, model, cancel).In(root, node => Within(node, model)).FirstOrDefault(n => n.Kind == RazorNameKind.Action && n.Start <= offset && offset <= n.End) is { Declared: IMethodSymbol { ContainingType: { } type } } name
            ? (type, name.Value) : default;
    }

    /// <summary>Whether two methods of one action's name would answer the same request, which ASP.NET refuses as ambiguous: MVC takes those that
    /// name their requests (HttpPost) before those that don't. One chosen by code of the site's own isn't judged.</summary>
    private static bool AnswerAlike(IMethodSymbol left, IMethodSymbol right) =>
        RequestsOf(left) is { } some && RequestsOf(right) is { } others && (some.Count == 0 && others.Count == 0 || some.Overlaps(others));

    /// <summary>The requests a method says it answers, none for any; null where an attribute of the site's own says.</summary>
    private static HashSet<string>? RequestsOf(IMethodSymbol method)
    {
        HashSet<string> requests = new(StringComparer.OrdinalIgnoreCase);
        foreach (AttributeData attribute in method.GetAttributes())
        {
            for (INamedTypeSymbol? type = attribute.AttributeClass; type is not null; type = type.BaseType)
            {
                if (type.Name == "ActionMethodSelectorAttribute" && attribute.AttributeClass!.Name is var name)
                {
                    if (attribute.AttributeClass.ContainingNamespace.ToDisplayString() != "System.Web.Mvc")
                    {
                        return null;
                    }
                    if (name.StartsWith("Http", StringComparison.Ordinal))
                    {
                        requests.Add(name["Http".Length..^nameof(Attribute).Length]);
                    }
                    else if (name == "AcceptVerbsAttribute")
                    {
                        // By their names, or as flags of one number, which are read here as unknown.
                        string[] said = [.. attribute.ConstructorArguments.Where(static a => a.Kind == TypedConstantKind.Array).SelectMany(static a => a.Values).Select(static v => v.Value).OfType<string>()];
                        if (said.Length == 0)
                        {
                            return null;
                        }
                        requests.UnionWith(said);
                    }
                }
            }
        }
        return requests;
    }

    /// <summary>Whether a method answers with a view it doesn't name, which is then the one of its own name.</summary>
    private static bool ShowsOwn(SyntaxNode method) => method.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(static call =>
        SyntaxReads.NameOf(call.Expression) is "View" or "PartialView" && call.ArgumentList.Arguments.All(static a => a.NameColon?.Name.Identifier.ValueText is null or "model" && !a.Expression.IsKind(SyntaxKind.StringLiteralExpression)));

    /// <summary>The controller some C# stands in, and its area.</summary>
    private static (string? Controller, string Area) Within(SyntaxNode node, SemanticModel model) =>
        node.FirstAncestorOrSelf<ClassDeclarationSyntax>() is { } type && model.GetDeclaredSymbol(type) is INamedTypeSymbol declared && Controllers.IsNamedSo(declared) ? (Controllers.NameOf(declared), Controllers.AreaOf(declared)) : (null, string.Empty);
}
