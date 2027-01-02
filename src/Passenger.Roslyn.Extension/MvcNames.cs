using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Roslyn.Extension;

/// <summary>A string by which ASP.NET MVC is given an action, a controller or a view: where it stands between its quotes, and what it names.</summary>
internal sealed record MvcName(int Start, int End, RazorNameKind Kind, string Value)
{
    /// <summary>The controller and the area it stands in.</summary>
    public (string? Controller, string Area) Within { get; init; }

    /// <summary>For an action, the controller it is of, where that is known.</summary>
    public string? Controller { get; init; }

    public ISymbol? Declared { get; init; }

    /// <summary>The documentation ids of all it names: each method of an action's name.</summary>
    public IEnumerable<string> Ids { get; init; } = [];

    /// <summary>Whether there surely is none of the name.</summary>
    public bool Missing { get; init; }

    /// <summary>What may stand there in its place.</summary>
    public Func<IEnumerable<string>> Offered { get; init; } = static () => [];
}

/// <summary>The actions, controllers and views C# names in strings for ASP.NET MVC 5's own methods, in a view as in a controller, each by what
/// the call takes the string for.</summary>
internal sealed class MvcNames(Solution solution, SemanticModel model, CancellationToken cancel)
{
    private const string Mvc = "System.Web.Mvc.";

    /// <summary>What ASP.NET MVC's own methods call the parameters that take such a name.</summary>
    private static readonly Dictionary<string, RazorNameKind> Kinds = new(StringComparer.Ordinal)
    {
        ["actionName"] = RazorNameKind.Action, ["controllerName"] = RazorNameKind.Controller, ["partialViewName"] = RazorNameKind.View, ["viewName"] = RazorNameKind.View, ["masterName"] = RazorNameKind.View,
    };

    private readonly Controllers controllers = new(solution, model.Compilation);

    public Controllers Controllers => controllers;

    /// <summary>The names in some code, each read for the controller and the area <paramref name="within"/> says its place is in.</summary>
    public IEnumerable<MvcName> In(SyntaxNode root, Func<SyntaxNode, (string? Controller, string Area)> within)
    {
        foreach (LiteralExpressionSyntax literal in root.DescendantNodes().OfType<LiteralExpressionSyntax>().Where(static l => l.IsKind(SyntaxKind.StringLiteralExpression)))
        {
            if (KindOf(literal) is not ({ } kind, var call))
            {
                continue;
            }
            // Between its quotes: a name still open to its line's end has none after it.
            int from = literal.SpanStart + (literal.Token.Text.StartsWith('@') ? 2 : 1), to = literal.Span.End - (literal.Token.Text is { Length: > 1 } written && written.EndsWith('"') ? 1 : 0);
            string value = literal.Token.ValueText;
            (string? own, string ownArea) = within(literal);
            string? area = Area(call) is { } given ? given.Value : ownArea;
            string? controller = kind == RazorNameKind.Action ? ControllerIn(call) is { } named ? named.Value : own : null;
            IReadOnlyList<INamedTypeSymbol> types = area is null ? [] : controllers.Named(kind == RazorNameKind.Controller ? value : controller, area);
            IReadOnlyList<ISymbol> declared = kind switch
            {
                RazorNameKind.Action => [.. types.SelectMany(Controllers.ActionsOf).Where(a => a.Name.Equals(value, StringComparison.OrdinalIgnoreCase)).Select(static a => a.Method)],
                RazorNameKind.Controller => types,
                _ => [],
            };
            yield return new MvcName(from, to, kind, value)
            {
                Within = (own, ownArea),
                Controller = controller,
                Declared = declared.FirstOrDefault(),
                Ids = declared.Select(static d => d.GetDocumentationCommentId()).OfType<string>(),
                Missing = declared.Count == 0 && value.Length > 0 && area is not null && kind switch
                {
                    RazorNameKind.Action => types.Count > 0 && types.All(Controllers.IsWhole),
                    RazorNameKind.Controller => controllers.AreAllKnown && !controllers.HasAnywhere(value),
                    _ => false,
                },
                Offered = () => area is null ? [] : kind switch
                {
                    RazorNameKind.Action => types.SelectMany(Controllers.ActionsOf).Select(static a => a.Name),
                    RazorNameKind.Controller => controllers.In(area).Select(Controllers.NameOf),
                    _ => [],
                },
            };
        }
    }

    /// <summary>What a string is taken for: by the parameter of ASP.NET MVC's it is given to, or as a view's layout. Null for any other.</summary>
    private (RazorNameKind Kind, InvocationExpressionSyntax? Call)? KindOf(LiteralExpressionSyntax literal)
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
        return MethodsOf(call).Select(m => ParameterOf(m, argument)?.Name).OfType<string>().Where(Kinds.ContainsKey).Select(n => ((RazorNameKind, InvocationExpressionSyntax?)?)(Kinds[n], call)).FirstOrDefault();
    }

    private IEnumerable<IMethodSymbol> MethodsOf(InvocationExpressionSyntax call)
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
    private Told? ControllerIn(InvocationExpressionSyntax? call) =>
        call?.ArgumentList.Arguments.FirstOrDefault(a => MethodsOf(call).Any(m => ParameterOf(m, a)?.Name == "controllerName")) is { } named
            ? named.Expression.IsKind(SyntaxKind.NullLiteralExpression) ? null : new Told(model.GetConstantValue(named.Expression, cancel) is { HasValue: true, Value: string value } ? value : null) : null;

    /// <summary>The area a call's route values name, unknown where code gives it; null where they name none.</summary>
    private Told? Area(InvocationExpressionSyntax? call) =>
        call?.ArgumentList.Arguments.Select(static a => a.Expression).OfType<AnonymousObjectCreationExpressionSyntax>().SelectMany(static o => o.Initializers)
            .FirstOrDefault(static i => string.Equals(i.NameEquals?.Name.Identifier.ValueText, "area", StringComparison.OrdinalIgnoreCase)) is { } area
            ? new Told(model.GetConstantValue(area.Expression) is { HasValue: true, Value: string value } ? value : null) : null;

    private sealed record Told(string? Value);
}

/// <summary>The controllers a view's project knows: its own and those of what it refers to.</summary>
internal sealed class Controllers(Solution solution, Compilation compilation)
{
    private const string Mvc = "System.Web.Mvc.";
    private const string Suffix = "Controller";

    private readonly INamedTypeSymbol? root = compilation.GetTypeByMetadataName(Mvc + "ControllerBase");
    private IReadOnlyList<INamedTypeSymbol>? all;

    private IReadOnlyList<INamedTypeSymbol> All => all ??= root is null ? [] : [.. Types(compilation.GlobalNamespace)
        .Where(t => t is { TypeKind: TypeKind.Class, IsAbstract: false } && IsNamedSo(t) && Bases(t).Contains(root, SymbolEqualityComparer.Default))];

    public bool Has(INamedTypeSymbol type) => All.Contains(type, SymbolEqualityComparer.Default);

    /// <summary>Whether a type is named as a controller is.</summary>
    public static bool IsNamedSo(INamedTypeSymbol type) => type.Name.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase) && type.Name.Length > Suffix.Length;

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
    public static string AreaOf(INamedTypeSymbol controller)
    {
        string[] parts = controller.ContainingNamespace.ToDisplayString().Split('.');
        int at = Array.IndexOf(parts, "Areas");
        return at >= 0 && at + 1 < parts.Length ? parts[at + 1] : string.Empty;
    }

    /// <summary>A controller's actions by the names they are reached by.</summary>
    public static IEnumerable<(string Name, IMethodSymbol Method)> ActionsOf(INamedTypeSymbol controller) => Bases(controller)
        .TakeWhile(static t => !t.ToDisplayString().StartsWith(Mvc, StringComparison.Ordinal)).SelectMany(static t => t.GetMembers().OfType<IMethodSymbol>())
        .Where(IsAction)
        .Select(static m => (NamedBy(m)?.ConstructorArguments.FirstOrDefault().Value as string ?? m.Name, m));

    /// <summary>Whether a method is an action by the name it answers by: public, and not said to be none.</summary>
    public static bool IsAction(IMethodSymbol method) => method is { MethodKind: MethodKind.Ordinary, DeclaredAccessibility: Accessibility.Public, IsStatic: false, IsGenericMethod: false } && !method.GetAttributes().Any(static a => a.AttributeClass?.Name == "NonActionAttribute");

    /// <summary>The attribute that says what name a method answers by; null for one that answers by its own.</summary>
    public static AttributeData? NamedBy(IMethodSymbol method) => method.GetAttributes().FirstOrDefault(static a => a.AttributeClass?.Name == "ActionNameAttribute");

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
