using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Roslyn.Extension;

/// <summary>A component a component's markup shows: its type as metadata names it, the render mode it is given there, and
/// whether it lies within another's tag that is given one.</summary>
internal sealed record ComponentUse(string Type, ExpressionSyntax? Mode, bool Within);

/// <summary>An attribute a tag is given: its name, whether the generator wrote it as a parameter the component's class has, and
/// what it is given; none for one written as text alone.</summary>
internal sealed record GivenAttribute(string Name, bool Known, ExpressionSyntax? Value);

/// <summary>A tag of a component's markup: the component's type as metadata names it, or an element's name, what it is given,
/// whether attributes worked out as the page runs join them, and the name its form's sending has.</summary>
internal sealed class ComponentTag(string? component, string? element, SyntaxNode call)
{
    public string? Component { get; } = component;

    public string? Element { get; } = element;

    /// <summary>The call that opens it.</summary>
    public SyntaxNode Call { get; } = call;

    public List<GivenAttribute> Attributes { get; } = [];

    public bool Joined { get; set; }

    public ExpressionSyntax? Named { get; set; }
}

/// <summary>What a file of the C# Razor's generator makes of a component says of it, read by its syntax alone and once a tree:
/// the names of types are written whole there. A component's markup and its code may be two files, read as one
/// (<see cref="With"/>). What a person's own C# in it names is read by its last word, so a type merely mentioned counts as
/// one that may be shown some other way.</summary>
internal sealed class ComponentReading
{
    private static readonly ConditionalWeakTable<SyntaxTree, StrongBox<ComponentReading?>> Read = [];

    /// <summary>The components that show a program's pages, by the names a tag gives them.</summary>
    public static readonly HashSet<string> Routers = new(StringComparer.Ordinal)
    {
        "Microsoft.AspNetCore.Components.Routing.Router", "Microsoft.AspNetCore.Components.RouteView", "Microsoft.AspNetCore.Components.Authorization.AuthorizeRouteView",
    };

    /// <summary>The class's name as metadata has it.</summary>
    public required string Name { get; init; }

    public required IReadOnlyList<string> Routes { get; init; }

    /// <summary>The render mode the component gives itself with <c>@rendermode</c>.</summary>
    public required ExpressionSyntax? Mode { get; init; }

    public required IReadOnlyList<ComponentUse> Uses { get; init; }

    /// <summary>The tags of its markup that C# makes, components' and elements', in order.</summary>
    public required IReadOnlyList<ComponentTag> Tags { get; init; }

    /// <summary>The handlers of its elements' events that only an interactive page runs: every one but a form's submit, which a
    /// static page posts, and a binding's.</summary>
    public required IReadOnlyList<ExpressionSyntax> Handlers { get; init; }

    public required IReadOnlyList<PropertyDeclarationSyntax> Injects { get; init; }

    /// <summary>The namespaces its code uses, its <c>_Imports.razor</c> files' among them.</summary>
    public required IReadOnlySet<string> Usings { get; init; }

    /// <summary>What stands for its routes and usings, which lie at the top of the file that writes them.</summary>
    public required IReadOnlyList<SyntaxNode> Directives { get; init; }

    /// <summary>The last word of every type it names otherwise than by a tag of its markup.</summary>
    public required IReadOnlySet<string> Mentions { get; init; }

    /// <summary>The last word of every layout it names for pages (<c>@layout</c>, a router's <c>DefaultLayout</c>) and of the page
    /// it names for addresses of none: each shown by the router, wherever that is.</summary>
    public required IReadOnlySet<string> Laid { get; init; }

    /// <summary>This file's reading and another's of the same component.</summary>
    public ComponentReading With(ComponentReading other) => new()
    {
        Name = Name,
        Routes = [.. Routes, .. other.Routes],
        Mode = Mode ?? other.Mode,
        Uses = [.. Uses, .. other.Uses],
        Tags = [.. Tags, .. other.Tags],
        Handlers = [.. Handlers, .. other.Handlers],
        Injects = [.. Injects, .. other.Injects],
        Mentions = new HashSet<string>(Mentions.Concat(other.Mentions), StringComparer.Ordinal),
        Laid = new HashSet<string>(Laid.Concat(other.Laid), StringComparer.Ordinal),
        Usings = new HashSet<string>(Usings.Concat(other.Usings), StringComparer.Ordinal),
        Directives = [.. Directives, .. other.Directives],
    };

    /// <summary>What a tree says of the component it is made of; null for one of no component.</summary>
    public static ComponentReading? Of(SyntaxNode root) => Read.GetValue(root.SyntaxTree, _ => new StrongBox<ComponentReading?>(Reading(root))).Value;

    private static ComponentReading? Reading(SyntaxNode root)
    {
        if (root.DescendantNodes(static n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<ClassDeclarationSyntax>()
            .FirstOrDefault(static c => c.Modifiers.Any(SyntaxKind.PartialKeyword) && !c.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Any(static n => n.Name.ToString().StartsWith("__Blazor", StringComparison.Ordinal))) is not { } component)
        {
            return null;
        }
        UsingDirectiveSyntax[] usings = [.. root.DescendantNodes(static n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<UsingDirectiveSyntax>()
            .Where(static u => u is { Name: not null, Alias: null } && !u.StaticKeyword.IsKind(SyntaxKind.StaticKeyword))];
        List<Shown> shown = [];
        List<(ExpressionSyntax Handler, Shown? Within)> handlers = [];
        HashSet<string> mentions = new(StringComparer.Ordinal);
        HashSet<string> laid = new(StringComparer.Ordinal);
        Stack<Shown?> open = new();
        List<ComponentTag> tags = [];
        Stack<ComponentTag> within = new();
        foreach (SyntaxNode node in root.DescendantNodes())
        {
            switch (node)
            {
                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: var called } } call:
                    ReadTag(called, call, component.Span.Contains(call.SpanStart));
                    ReadCall(called, call, component.Span.Contains(call.SpanStart));
                    break;
                case TypeOfExpressionSyntax { Type: NameSyntax layout } type when LaysOut(type, open.TryPeek(out Shown? tag) ? tag?.Type : null):
                    laid.Add(Last(layout));
                    break;
                case TypeOfExpressionSyntax type when !NamesAssembly(type):
                    Mention(type.Type);
                    break;
            }
        }
        return new ComponentReading
        {
            Name = MetadataName(component),
            Routes = [.. component.AttributeLists.SelectMany(static l => l.Attributes).Where(IsRoute)
                .Select(static a => (a.ArgumentList?.Arguments.FirstOrDefault()?.Expression as LiteralExpressionSyntax)?.Token.ValueText).OfType<string>()],
            Mode = component.Members.OfType<ClassDeclarationSyntax>().Where(static c => c.Identifier.ValueText.EndsWith("RenderModeAttribute", StringComparison.Ordinal))
                .SelectMany(static c => c.Members.OfType<PropertyDeclarationSyntax>()).FirstOrDefault(static p => p.Identifier.ValueText == "ModeImpl")?.ExpressionBody?.Expression,
            Tags = tags,
            Uses = [.. shown.Select(static s => new ComponentUse(s.Type, s.Mode, s.Within?.Moded == true))],
            Handlers = [.. handlers.Where(static h => h.Within?.Moded != true).Select(static h => h.Handler)],
            Injects = [.. component.Members.OfType<PropertyDeclarationSyntax>()
                .Where(static p => p.AttributeLists.SelectMany(static l => l.Attributes).Any(static a => Last(a.Name) is "InjectAttribute" or "Inject"))],
            Mentions = mentions,
            Laid = laid,
            Usings = new HashSet<string>(usings.Select(static u => u.Name!.ToString().Replace("global::", string.Empty, StringComparison.Ordinal)), StringComparer.Ordinal),
            Directives = [.. usings.Select(static u => (SyntaxNode)u.Name!),
                .. component.AttributeLists.SelectMany(static l => l.Attributes).Where(IsRoute).SelectMany(static a => a.ArgumentList?.Arguments.Select(static g => g.Expression) ?? [])],
        };

        static bool IsRoute(AttributeSyntax attribute) => Last(attribute.Name) is "RouteAttribute" or "Route";

        void ReadTag(SimpleNameSyntax called, InvocationExpressionSyntax call, bool inComponent)
        {
            SeparatedSyntaxList<ArgumentSyntax> given = call.ArgumentList.Arguments;
            switch (called.Identifier.ValueText)
            {
                case "OpenComponent" or "OpenElement":
                    within.Push(new ComponentTag((called as GenericNameSyntax)?.TypeArgumentList.Arguments.FirstOrDefault() is { } type ? MetadataName(type) : null,
                        given is [_, { Expression: LiteralExpressionSyntax element }] ? element.Token.ValueText : null, call));
                    if (inComponent)
                    {
                        tags.Add(within.Peek());
                    }
                    break;
                case "CloseComponent" or "CloseElement":
                    within.TryPop(out _);
                    break;
                case "AddAttribute" or "AddComponentParameter" when within.TryPeek(out ComponentTag? of) && given is [_, { Expression: var name }, ..]:
                    bool known = name is not LiteralExpressionSyntax;
                    of.Attributes.Add(new GivenAttribute(name.DescendantTokens().LastOrDefault(static t => t.IsKind(SyntaxKind.IdentifierToken) || t.IsKind(SyntaxKind.StringLiteralToken)).ValueText, known,
                        given.Count > 2 ? given[2].Expression : null));
                    break;
                case "AddMultipleAttributes" when within.TryPeek(out ComponentTag? joined):
                    joined.Joined = true;
                    break;
                case "AddNamedEvent" when within.TryPeek(out ComponentTag? sent) && given is [.., { Expression: var form }]:
                    sent.Named = form;
                    break;
            }
        }

        void ReadCall(SimpleNameSyntax called, InvocationExpressionSyntax call, bool inComponent)
        {
            SeparatedSyntaxList<ArgumentSyntax> given = call.ArgumentList.Arguments;
            switch (called.Identifier.ValueText)
            {
                // One shown through the generator's inference of its type arguments is in a class of its own, its caller unread.
                case "OpenComponent" when called is GenericNameSyntax { TypeArgumentList.Arguments: [var type] }:
                    if (inComponent)
                    {
                        shown.Add(new Shown(MetadataName(type), open.TryPeek(out Shown? around) ? around : null));
                        open.Push(shown[^1]);
                    }
                    else
                    {
                        Mention(type);
                        open.Push(null);
                    }
                    break;
                case "OpenComponent":
                    open.Push(null);
                    break;
                case "CloseComponent":
                    open.TryPop(out _);
                    break;
                case "AddComponentRenderMode" when given is [{ Expression: var mode }] && open.TryPeek(out Shown? of) && of is not null:
                    of.Mode = Given(mode);
                    break;
                case "AddAttribute" when inComponent && given is [_, { Expression: LiteralExpressionSyntax name }, { Expression: var value }, ..]
                    && name.Token.ValueText is ['o', 'n', ..] and not "onsubmit" && Handler(value) is { } handler:
                    handlers.Add((handler, open.TryPeek(out Shown? inside) ? inside : null));
                    break;
                default:
                    if (called is GenericNameSyntax generic)
                    {
                        foreach (TypeSyntax argument in generic.TypeArgumentList.Arguments)
                        {
                            Mention(argument);
                        }
                    }
                    break;
            }
        }

        void Mention(TypeSyntax type)
        {
            foreach (SimpleNameSyntax name in type.DescendantNodesAndSelf().OfType<SimpleNameSyntax>())
            {
                mentions.Add(name.Identifier.ValueText);
            }
        }
    }

    /// <summary>The mode a tag is given: what the local the generator keeps it in (<c>__renderMode</c>) is made with, else as written.</summary>
    private static ExpressionSyntax Given(ExpressionSyntax mode) => mode is IdentifierNameSyntax { Identifier.ValueText: ['_', '_', ..] and var kept }
        ? mode.Ancestors().OfType<BlockSyntax>().SelectMany(static b => b.Statements).OfType<LocalDeclarationStatementSyntax>().SelectMany(static l => l.Declaration.Variables)
            .FirstOrDefault(v => v.Identifier.ValueText == kept)?.Initializer?.Value ?? mode
        : mode;

    /// <summary>The handler an element's event is given, a binding's none.</summary>
    private static ExpressionSyntax? Handler(ExpressionSyntax value) =>
        value is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Create", Expression: var factory }, ArgumentList.Arguments: [_, { Expression: var handler }, ..] }
        && factory.ToString().EndsWith("EventCallback.Factory", StringComparison.Ordinal) ? handler : null;

    /// <summary>Whether a type is named only for the assembly it is in (<c>typeof(App).Assembly</c>), which shows nothing.</summary>
    public static bool NamesAssembly(TypeOfExpressionSyntax type) => type.Parent is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Assembly" };

    /// <summary>Whether a type is named as a layout, or as the page of no address: by <c>@layout</c>, or to one of Blazor's own
    /// tags that show pages.</summary>
    private static bool LaysOut(TypeOfExpressionSyntax type, string? tag) => type.Ancestors().FirstOrDefault(static n => n is AttributeSyntax
            or InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AddComponentParameter" or "AddAttribute" } }) switch
        {
            AttributeSyntax attribute => Last(attribute.Name) is "LayoutAttribute" or "Layout",
            InvocationExpressionSyntax { ArgumentList.Arguments: [_, { Expression: var name }, ..] } => tag is not null && Routers.Contains(tag)
                && name.DescendantTokens().LastOrDefault(static t => t.IsKind(SyntaxKind.IdentifierToken) || t.IsKind(SyntaxKind.StringLiteralToken)).ValueText is "DefaultLayout" or "NotFoundPage",
            _ => false,
        };

    /// <summary>A name's last word.</summary>
    public static string Last(NameSyntax name) => name switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => string.Empty,
    };

    private static string MetadataName(ClassDeclarationSyntax type)
    {
        string name = type.Identifier.ValueText + Arity(type.TypeParameterList?.Parameters.Count ?? 0);
        string space = string.Join('.', type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(static n => n.Name.ToString()));
        return space.Length == 0 ? name : $"{space}.{name}";
    }

    /// <summary>A type written whole (<c>global::Shop.Pages.Grid&lt;int&gt;</c>), as metadata names its definition.</summary>
    private static string MetadataName(TypeSyntax type) => type switch
    {
        AliasQualifiedNameSyntax alias => MetadataName(alias.Name),
        QualifiedNameSyntax qualified => $"{MetadataName(qualified.Left)}.{MetadataName(qualified.Right)}",
        GenericNameSyntax generic => generic.Identifier.ValueText + Arity(generic.TypeArgumentList.Arguments.Count),
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => type.ToString(),
    };

    private static string Arity(int parameters) => parameters == 0 ? string.Empty : FormattableString.Invariant($"`{parameters}");

    private sealed class Shown(string type, Shown? within)
    {
        public string Type { get; } = type;

        public Shown? Within { get; } = within;

        /// <summary>Whether it, or one its tag lies within, is given a mode.</summary>
        public bool Moded => Mode is not null || Within?.Moded == true;

        public ExpressionSyntax? Mode { get; set; }
    }
}
