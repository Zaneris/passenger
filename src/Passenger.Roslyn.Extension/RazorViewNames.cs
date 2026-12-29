using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;

namespace Passenger.Roslyn.Extension;

/// <summary>The actions, controllers and views a .NET Framework view names in strings (<c>Html.ActionLink("Pay", "Index", "Orders")</c>,
/// <c>Html.Partial("_Row")</c>, <c>Layout = "…"</c>), each with where its action or controller is declared, by what the call takes the
/// string for; and at a place in one, what may stand there.</summary>
public sealed class RazorViewNames : IExtensionWorkspaceMessageHandler<RazorViewNamesAsked, RazorViewNamesFound>
{
    private const string Mvc = "System.Web.Mvc.";

    /// <summary>What ASP.NET MVC's own methods call the parameters that take such a name.</summary>
    private static readonly Dictionary<string, RazorNameKind> Kinds = new(StringComparer.Ordinal)
    {
        ["actionName"] = RazorNameKind.Action, ["controllerName"] = RazorNameKind.Controller, ["partialViewName"] = RazorNameKind.View, ["viewName"] = RazorNameKind.View, ["masterName"] = RazorNameKind.View,
    };

    public async Task<RazorViewNamesFound> ExecuteAsync(RazorViewNamesAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        if (await XamlCodeDocument.MakeAsync(context.Solution, message.Path, message.Code, cancellationToken).ConfigureAwait(false) is not { } made
            || await made.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model
            || await made.Document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
        {
            return new RazorViewNamesFound([], []);
        }
        Controllers controllers = new(context.Solution, model.Compilation);
        List<RazorViewName> names = [];
        List<string> offered = [];
        foreach (LiteralExpressionSyntax literal in root.DescendantNodes().OfType<LiteralExpressionSyntax>().Where(static l => l.IsKind(SyntaxKind.StringLiteralExpression)))
        {
            // Between its quotes: a name still open to its line's end has none after it.
            int from = literal.SpanStart + (literal.Token.Text.StartsWith('@') ? 2 : 1), to = literal.Span.End - (literal.Token.Text is { Length: > 1 } written && written.EndsWith('"') ? 1 : 0);
            if (made.WrittenAt(from) is not int start || made.WrittenAt(Math.Max(from, to)) is not int end || KindOf(literal, model, cancellationToken) is not ({ } kind, var call))
            {
                continue;
            }
            string value = literal.Token.ValueText;
            bool asked = message.At is { } at && start <= at && at <= end;
            string? area = Area(call, model) is { } given ? given.Known ? given.Value : null : message.Area ?? string.Empty;
            string? controller = kind == RazorNameKind.Action ? ControllerIn(call, model, cancellationToken) is { } named ? named.Value : message.Controller : null;
            IReadOnlyList<INamedTypeSymbol> types = area is null ? [] : controllers.Named(kind == RazorNameKind.Controller ? value : controller, area);
            ISymbol? declared = kind switch
            {
                RazorNameKind.Action => types.SelectMany(Controllers.ActionsOf).FirstOrDefault(a => a.Name.Equals(value, StringComparison.OrdinalIgnoreCase)).Method,
                RazorNameKind.Controller => types.FirstOrDefault(),
                _ => null,
            };
            bool missing = declared is null && value.Length > 0 && area is not null && kind switch
            {
                RazorNameKind.Action => types.Count > 0 && types.All(Controllers.IsWhole),
                RazorNameKind.Controller => controllers.AreAllKnown && !controllers.HasAnywhere(value),
                _ => false,
            };
            names.Add(new RazorViewName(start, end, kind, value, controller, declared is null ? null : SymbolNames.Named(context.Solution, declared), missing));
            if (asked && area is not null)
            {
                offered = kind switch
                {
                    RazorNameKind.Action => [.. types.SelectMany(Controllers.ActionsOf).Select(static a => a.Name)],
                    RazorNameKind.Controller => [.. controllers.In(area).Select(Controllers.NameOf)],
                    _ => [],
                };
            }
        }
        return new RazorViewNamesFound(names, [.. offered.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)]);
    }

    /// <summary>What a string is taken for: by the parameter of ASP.NET MVC's it is given to, or as a view's layout. Null for any other.</summary>
    private static (RazorNameKind Kind, InvocationExpressionSyntax? Call)? KindOf(LiteralExpressionSyntax literal, SemanticModel model, CancellationToken cancel)
    {
        if (literal.Parent is AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "Layout" } } layout && layout.Right == literal)
        {
            return (RazorNameKind.Layout, null);
        }
        if (literal.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax call } } argument)
        {
            return null;
        }
        // One still being written fits no overload yet: those it may become say alike what they call the place.
        return MethodsOf(call, model, cancel).Select(m => ParameterOf(m, argument)?.Name).OfType<string>().Where(Kinds.ContainsKey).Select(n => ((RazorNameKind, InvocationExpressionSyntax?)?)(Kinds[n], call)).FirstOrDefault();
    }

    private static IEnumerable<IMethodSymbol> MethodsOf(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancel)
    {
        SymbolInfo info = model.GetSymbolInfo(call, cancel);
        IEnumerable<ISymbol> found = info.Symbol is { } one ? [one] : info.CandidateSymbols.Length > 0 ? info.CandidateSymbols : model.GetMemberGroup(call.Expression, cancel);
        return found.OfType<IMethodSymbol>().Where(static m => m.ContainingType.ToDisplayString().StartsWith(Mvc, StringComparison.Ordinal));
    }

    private static IParameterSymbol? ParameterOf(IMethodSymbol method, ArgumentSyntax argument)
    {
        int index = ((ArgumentListSyntax)argument.Parent!).Arguments.IndexOf(argument);
        return argument.NameColon is { Name.Identifier.ValueText: var name } ? method.Parameters.FirstOrDefault(p => p.Name == name) : index < method.Parameters.Length ? method.Parameters[index] : null;
    }

    /// <summary>The controller a call names beside its action: its name, a null one where code gives it; null where it names none.</summary>
    private static Told? ControllerIn(InvocationExpressionSyntax? call, SemanticModel model, CancellationToken cancel) =>
        call?.ArgumentList.Arguments.FirstOrDefault(a => MethodsOf(call, model, cancel).Any(m => ParameterOf(m, a)?.Name == "controllerName")) is { } named
            ? named.Expression.IsKind(SyntaxKind.NullLiteralExpression) ? null : new Told(model.GetConstantValue(named.Expression, cancel) is { HasValue: true, Value: string value } ? value : null) : null;

    /// <summary>The area a call's route values name, unknown where code gives it; null where they name none.</summary>
    private static Told? Area(InvocationExpressionSyntax? call, SemanticModel model) =>
        call?.ArgumentList.Arguments.Select(static a => a.Expression).OfType<AnonymousObjectCreationExpressionSyntax>().SelectMany(static o => o.Initializers)
            .FirstOrDefault(static i => string.Equals(i.NameEquals?.Name.Identifier.ValueText, "area", StringComparison.OrdinalIgnoreCase)) is { } area
            ? new Told(model.GetConstantValue(area.Expression) is { HasValue: true, Value: string value } ? value : null) : null;

    private sealed record Told(string? Value)
    {
        public bool Known => Value is not null;
    }

    /// <summary>The controllers a view's project knows: its own and those of what it refers to.</summary>
    private sealed class Controllers(Solution solution, Compilation compilation)
    {
        private const string Suffix = "Controller";

        private readonly INamedTypeSymbol? root = compilation.GetTypeByMetadataName(Mvc + "ControllerBase");
        private IReadOnlyList<INamedTypeSymbol>? all;

        private IReadOnlyList<INamedTypeSymbol> All => all ??= root is null ? [] : [.. Types(compilation.GlobalNamespace)
            .Where(t => t is { TypeKind: TypeKind.Class, IsAbstract: false } && t.Name.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase) && t.Name.Length > Suffix.Length && Bases(t).Contains(root, SymbolEqualityComparer.Default))];

        public static string NameOf(INamedTypeSymbol controller) => controller.Name[..^Suffix.Length];

        /// <summary>Whether every controller there may be is among them: no factory of the project's own makes any, and all it refers to is read.</summary>
        public bool AreAllKnown => All.Count > 0 && Types(compilation.Assembly.GlobalNamespace).All(static t => t.AllInterfaces.All(static i => i.ToDisplayString() != Mvc + "IControllerFactory"));

        /// <summary>Whether any project of the solution declares a controller of a name, which may be loaded without being referred to.</summary>
        public bool HasAnywhere(string name) => All.Any(c => NameOf(c).Equals(name, StringComparison.OrdinalIgnoreCase))
            || solution.Projects.Any(p => p.TryGetCompilation(out Compilation? other) && other.ContainsSymbolsWithName(n => n.Equals(name + Suffix, StringComparison.OrdinalIgnoreCase), SymbolFilter.Type));

        /// <summary>The controllers of a name in an area, "" for the site's own; where the namespaces tell no area apart, each of the name.</summary>
        public IReadOnlyList<INamedTypeSymbol> Named(string? name, string area)
        {
            if (name is null)
            {
                return [];
            }
            INamedTypeSymbol[] named = [.. All.Where(c => NameOf(c).Equals(name, StringComparison.OrdinalIgnoreCase))];
            return named.Where(c => AreaOf(c).Equals(area, StringComparison.OrdinalIgnoreCase)).ToArray() is { Length: > 0 } own ? own : named;
        }

        public IEnumerable<INamedTypeSymbol> In(string area) => All.Where(c => AreaOf(c).Equals(area, StringComparison.OrdinalIgnoreCase)).ToArray() is { Length: > 0 } own ? own : All;

        /// <summary>The area a controller is in, as its namespace has it (Shop.Areas.Admin.Controllers); "" for the site's own.</summary>
        private static string AreaOf(INamedTypeSymbol controller)
        {
            string[] parts = controller.ContainingNamespace.ToDisplayString().Split('.');
            int at = Array.IndexOf(parts, "Areas");
            return at >= 0 && at + 1 < parts.Length ? parts[at + 1] : string.Empty;
        }

        /// <summary>A controller's actions by the names they are reached by.</summary>
        public static IEnumerable<(string Name, IMethodSymbol Method)> ActionsOf(INamedTypeSymbol controller) => Bases(controller)
            .TakeWhile(static t => !t.ToDisplayString().StartsWith(Mvc, StringComparison.Ordinal)).SelectMany(static t => t.GetMembers().OfType<IMethodSymbol>())
            .Where(static m => m is { MethodKind: MethodKind.Ordinary, DeclaredAccessibility: Accessibility.Public, IsStatic: false, IsGenericMethod: false } && !m.GetAttributes().Any(static a => a.AttributeClass?.Name == "NonActionAttribute"))
            .Select(static m => (m.GetAttributes().FirstOrDefault(static a => a.AttributeClass?.Name == "ActionNameAttribute")?.ConstructorArguments.FirstOrDefault().Value as string ?? m.Name, m));

        /// <summary>Whether a controller's actions are all known: what it derives from is, and it answers no unknown one by code of its own.</summary>
        public static bool IsWhole(INamedTypeSymbol controller) => Bases(controller).TakeWhile(static t => !t.ToDisplayString().StartsWith(Mvc, StringComparison.Ordinal))
            .All(static t => t.TypeKind != TypeKind.Error && t.GetMembers("HandleUnknownAction").IsEmpty && t.GetMembers("CreateActionInvoker").IsEmpty);

        private static IEnumerable<INamedTypeSymbol> Bases(INamedTypeSymbol type)
        {
            for (INamedTypeSymbol? at = type; at is not null; at = at.BaseType)
            {
                yield return at;
            }
        }

        private static IEnumerable<INamedTypeSymbol> Types(INamespaceSymbol space) =>
            space.GetTypeMembers().Concat(space.GetNamespaceMembers().Where(static n => n.Name != "System" || !n.ContainingNamespace.IsGlobalNamespace).SelectMany(Types));
    }
}
