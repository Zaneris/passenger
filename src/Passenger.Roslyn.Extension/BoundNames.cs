using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Text;

namespace Passenger.Roslyn.Extension;

/// <summary>Where the folder's <c>[Bind]</c>s name a property that is to be renamed: a name left behind builds, and the field is silently no
/// longer filled in, or, left out by Exclude, filled in again.</summary>
public sealed class BoundNames : IExtensionWorkspaceMessageHandler<BoundNamesAsked, BoundNamesFound>
{
    public async Task<BoundNamesFound> ExecuteAsync(BoundNamesAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        Solution solution = context.Solution;
        if (SyntaxReads.DocumentIdsOf(solution, message.Path).Select(solution.GetDocument).OfType<Document>().FirstOrDefault() is not { } declaring
            || await declaring.Project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation
            || DocumentationCommentId.GetFirstSymbolForDeclarationId(message.Id, compilation) is not IPropertySymbol { IsIndexer: false } property)
        {
            return new BoundNamesFound([]);
        }
        HashSet<string> asked = [.. BoundList.Kin(property)];
        List<CodePlace> places = [];
        IEnumerable<ProjectId> reaching = solution.GetProjectDependencyGraph().GetProjectsThatTransitivelyDependOnThisProject(declaring.Project.Id).Append(declaring.Project.Id);
        foreach (Document document in reaching.SelectMany(p => solution.GetProject(p)!.Documents))
        {
            foreach (BoundList list in await BoundList.InAsync(document, cancellationToken).ConfigureAwait(false))
            {
                foreach (BoundName name in list.Names.Where(n => n.Tree is { FilePath.Length: > 0 } && list.Alike.Equals(n.Value, property.Name)))
                {
                    if ((await list.PropertiesAsync(name.Value, solution, cancellationToken).ConfigureAwait(false)).SelectMany(BoundList.Kin).Any(asked.Contains))
                    {
                        SourceText text = await name.Tree!.GetTextAsync(cancellationToken).ConfigureAwait(false);
                        places.Add(new CodePlace(name.Tree.FilePath, SyntaxReads.PlaceAt(text, name.Span.Start), SyntaxReads.PlaceAt(text, name.Span.End)));
                    }
                }
            }
        }
        return new BoundNamesFound([.. places.DistinctBy(static p => (p.Path, p.Start))]);
    }
}

/// <summary>The names in a document's <c>[Bind]</c>s that the model surely has no property of.</summary>
public sealed class BoundChecks : IExtensionDocumentMessageHandler<BoundChecksAsked, BoundChecksFound>
{
    public async Task<BoundChecksFound> ExecuteAsync(BoundChecksAsked message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken)
    {
        Document document = context.Document();
        SourceText text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        SyntaxTree? own = await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false);
        List<BoundMissing> missing = [];
        foreach (BoundList list in (await BoundList.InAsync(document, cancellationToken).ConfigureAwait(false)).Where(static l => l.IsKnown))
        {
            foreach (BoundName name in list.Names)
            {
                if ((await list.PropertiesAsync(name.Value, context.Solution, cancellationToken).ConfigureAwait(false)).Count == 0)
                {
                    // One a constant of another file holds is told of where this one gives it.
                    TextSpan at = name.Tree == own ? name.Span : name.Given;
                    missing.Add(new BoundMissing(name.Value, list.Models[^1].ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), list.CasedAs(name.Value),
                        SyntaxReads.PlaceAt(text, at.Start), SyntaxReads.PlaceAt(text, at.End)));
                }
            }
        }
        return new BoundChecksFound(missing);
    }
}

/// <summary>A name in a <c>[Bind]</c>: the span it is written at alone and its tree, none where no one string holds it whole (a <c>nameof</c>,
/// which a rename follows by itself), and the span of what gives it in the attribute.</summary>
internal sealed record BoundName(string Value, SyntaxTree? Tree, TextSpan Span, TextSpan Given);

/// <summary>The names a <c>[Bind]</c> gives ASP.NET's model binding and the types whose properties they are, read as each framework reads
/// them: MVC 5's Include and Exclude, in any letter case; ASP.NET Core's arguments, in the property's own. Each is split at its commas.</summary>
internal sealed class BoundList
{
    private const string Framework = "System.Web.Mvc.BindAttribute";
    private const string Core = "Microsoft.AspNetCore.Mvc.BindAttribute";

    /// <summary>What stands in a string for a part that can't be read, so no name beside it is taken for a whole one.</summary>
    private const char Unread = '\0';

    /// <summary>The most parts a string is followed through: constants that name each other in a circle end here.</summary>
    private const int MostParts = 4096;

    /// <summary>How the framework compares a name with a property's.</summary>
    public required StringComparer Alike { get; init; }

    /// <summary>The types a name may be a property of: the model, with what it is a collection of, or each class a metadata class speaks for.</summary>
    public required IReadOnlyList<ITypeSymbol> Models { get; init; }

    /// <summary>Whether what derives from the model may have the property: a class hands its attribute down, and an abstract model is made as another.</summary>
    public required bool Derives { get; init; }

    /// <summary>Whether a name no property is found for surely has none: the models are whole, and no code of the app's own binds them.</summary>
    public required bool IsKnown { get; init; }

    public required IReadOnlyList<BoundName> Names { get; init; }

    public static async Task<IReadOnlyList<BoundList>> InAsync(Document document, CancellationToken cancel)
    {
        SourceText text = await document.GetTextAsync(cancel).ConfigureAwait(false);
        if (document.Project.Language != LanguageNames.CSharp || !text.ToString().Contains("Bind", StringComparison.Ordinal)
            || await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root)
        {
            return [];
        }
        AttributeSyntax[] named = [.. root.DescendantNodes().OfType<AttributeSyntax>().Where(static a => NameOf(a) is "Bind")];
        if (named.Length == 0 || await document.GetSemanticModelAsync(cancel).ConfigureAwait(false) is not { } model)
        {
            return [];
        }
        List<BoundList> lists = [];
        foreach (AttributeSyntax attribute in named)
        {
            string? type = model.GetTypeInfo(attribute, cancel).Type?.ToDisplayString();
            if (type is Framework or Core
                && await OfAsync(document.Project.Solution, model, attribute, type == Core, cancel).ConfigureAwait(false) is { } list)
            {
                lists.Add(list);
            }
        }
        return lists;
    }

    private static async Task<BoundList?> OfAsync(Solution solution, SemanticModel model, AttributeSyntax attribute, bool isCore, CancellationToken cancel)
    {
        ISymbol? target = attribute.Parent?.Parent switch
        {
            ParameterSyntax parameter => model.GetDeclaredSymbol(parameter, cancel),
            TypeDeclarationSyntax type => model.GetDeclaredSymbol(type, cancel),
            _ => null,
        };
        ITypeSymbol[] models = target switch
        {
            IParameterSymbol { Type: var type } => [.. ModelsOf(type)],
            INamedTypeSymbol type => [type, .. await SpokenForAsync(type, solution, cancel).ConfigureAwait(false)],
            _ => [],
        };
        if (models.Length == 0)
        {
            return null;
        }
        return new BoundList
        {
            Alike = isCore ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase,
            Models = models,
            Derives = target is INamedTypeSymbol || models[^1].IsAbstract,
            IsKnown = !IsBoundByOwnCode(target!) && models.All(IsWhole),
            Names = [.. (attribute.ArgumentList?.Arguments ?? []).Where(a => isCore ? a.NameEquals is null : a.NameEquals?.Name.Identifier.ValueText is "Include" or "Exclude")
                .SelectMany(static a => StringsIn(a.Expression)).SelectMany(given => NamesIn(given, model, cancel))],
        };
    }

    /// <summary>The properties a name may be: the models' own, else those of what derives from them where <see cref="Derives"/>.</summary>
    public async Task<IReadOnlyList<IPropertySymbol>> PropertiesAsync(string name, Solution solution, CancellationToken cancel)
    {
        IPropertySymbol[] own = [.. Models.SelectMany(PropertiesOf).Where(p => Alike.Equals(p.Name, name))];
        if (own.Length > 0 || !Derives)
        {
            return own;
        }
        List<IPropertySymbol> derived = [];
        foreach (INamedTypeSymbol type in Models.OfType<INamedTypeSymbol>().Where(static t => t is { TypeKind: TypeKind.Class, IsSealed: false }))
        {
            derived.AddRange((await SymbolFinder.FindDerivedClassesAsync(type, solution, transitive: true, cancellationToken: cancel).ConfigureAwait(false))
                .SelectMany(static t => t.GetMembers().OfType<IPropertySymbol>()).Where(p => Alike.Equals(p.Name, name)));
        }
        return derived;
    }

    /// <summary>The property of the models' own that a name differs from in letter case alone; null for none.</summary>
    public string? CasedAs(string name) => Models.SelectMany(PropertiesOf).FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Name;

    /// <summary>The documentation ids a rename of a property reaches it by: its own, those it overrides and those of the interfaces it is for.</summary>
    public static IEnumerable<string> Kin(IPropertySymbol property)
    {
        for (IPropertySymbol? at = property; at is not null; at = at.OverriddenProperty)
        {
            IPropertySymbol declared = at.OriginalDefinition;
            IEnumerable<IPropertySymbol> meant = declared.ContainingType.AllInterfaces.SelectMany(i => i.GetMembers(declared.Name)).OfType<IPropertySymbol>()
                .Where(m => SymbolEqualityComparer.Default.Equals(declared.ContainingType.FindImplementationForInterfaceMember(m), declared)).Select(static m => m.OriginalDefinition);
            foreach (string id in meant.Prepend(declared).Select(static m => m.GetDocumentationCommentId()).OfType<string>())
            {
                yield return id;
            }
        }
    }

    private static IEnumerable<IPropertySymbol> PropertiesOf(ITypeSymbol type)
    {
        IEnumerable<ITypeSymbol> declaring = type.TypeKind == TypeKind.Interface ? type.AllInterfaces.Prepend(type) : Bases(type);
        return declaring.SelectMany(static t => t.GetMembers().OfType<IPropertySymbol>()).Where(static p => p is { IsIndexer: false, IsStatic: false });
    }

    private static IEnumerable<ITypeSymbol> Bases(ITypeSymbol type)
    {
        for (ITypeSymbol? at = type; at is not null; at = at.BaseType)
        {
            yield return at;
        }
    }

    /// <summary>A parameter's type, and what it holds where it is a collection: the values, of a dictionary.</summary>
    private static IEnumerable<ITypeSymbol> ModelsOf(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments: [var held] })
        {
            type = held;
        }
        if (type is IArrayTypeSymbol { ElementType: var element })
        {
            return [element];
        }
        ITypeSymbol? item = type.SpecialType == SpecialType.System_String ? null : type.AllInterfaces.Prepend(type).OfType<INamedTypeSymbol>()
            .FirstOrDefault(static i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)?.TypeArguments[0];
        return item is INamedTypeSymbol { Name: "KeyValuePair", TypeArguments: [_, var value] } ? [type, value] : item is not null ? [type, item] : [type];
    }

    /// <summary>The classes that name a class as the one holding their attributes (<c>[MetadataType(typeof(OrderMetadata))]</c>).</summary>
    private static async Task<IReadOnlyList<ITypeSymbol>> SpokenForAsync(INamedTypeSymbol type, Solution solution, CancellationToken cancel)
    {
        List<ITypeSymbol> spoken = [];
        foreach (ReferenceLocation use in (await SymbolFinder.FindReferencesAsync(type, solution, cancel).ConfigureAwait(false)).SelectMany(static r => r.Locations))
        {
            if (await use.Location.SourceTree!.GetRootAsync(cancel).ConfigureAwait(false) is var root
                && root.FindNode(use.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<AttributeSyntax>() is { Parent.Parent: TypeDeclarationSyntax declared } attribute
                && NameOf(attribute) is "MetadataType" or "ModelMetadataType"
                && await use.Document.GetSemanticModelAsync(cancel).ConfigureAwait(false) is { } model && model.GetDeclaredSymbol(declared, cancel) is { } named)
            {
                spoken.Add(named);
            }
        }
        return spoken;
    }

    /// <summary>Whether all a type may have is seen: a class or a struct that derives from nothing unknown, and that isn't asked at run time what it has.</summary>
    private static bool IsWhole(ITypeSymbol type) => type is { TypeKind: TypeKind.Class or TypeKind.Struct, SpecialType: SpecialType.None } && !IsBoundByOwnCode(type)
        && Bases(type).All(static t => t.TypeKind != TypeKind.Error) && !type.AllInterfaces.Any(static i => i.Name is "ICustomTypeDescriptor" or "IDynamicMetaObjectProvider" or "IFormCollection")
        && Bases(type).All(static t => t.Name is not "NameValueCollection");

    private static bool IsBoundByOwnCode(ISymbol target) => target.GetAttributes().Any(static a =>
        a.AttributeClass is { } type && Bases(type).Any(static t => t.Name is "CustomModelBinderAttribute" or "ModelBinderAttribute"));

    /// <summary>The name an attribute is written by, without its namespace and its "Attribute".</summary>
    private static string NameOf(AttributeSyntax attribute)
    {
        string name = attribute.Name.GetLastToken().ValueText;
        return name.EndsWith(nameof(Attribute), StringComparison.Ordinal) ? name[..^nameof(Attribute).Length] : name;
    }

    /// <summary>The strings an argument gives: itself, or each of an array's.</summary>
    private static IEnumerable<ExpressionSyntax> StringsIn(ExpressionSyntax given) => given switch
    {
        ImplicitArrayCreationExpressionSyntax { Initializer.Expressions: var items } => items,
        ArrayCreationExpressionSyntax { Initializer.Expressions: var items } => items,
        CollectionExpressionSyntax { Elements: var items } => items.OfType<ExpressionElementSyntax>().Select(static e => e.Expression),
        _ => [given],
    };

    /// <summary>The names between a string's commas, each with the one literal that holds it whole, where one does.</summary>
    private static IEnumerable<BoundName> NamesIn(ExpressionSyntax given, SemanticModel model, CancellationToken cancel)
    {
        StringBuilder whole = new();
        List<(int From, int To, SyntaxTree Tree, int At)> written = [];
        foreach ((string text, SyntaxTree? tree, int at) in PartsOf(given, model, cancel))
        {
            if (tree is not null)
            {
                written.Add((whole.Length, whole.Length + text.Length, tree, at));
            }
            whole.Append(text);
        }
        int start = 0;
        foreach (string between in whole.ToString().Split(','))
        {
            string name = between.Trim();
            int from = start + (between.Length - between.TrimStart().Length), to = from + name.Length;
            start += between.Length + 1;
            if (name.Length > 0 && !name.Contains(Unread))
            {
                (int From, int To, SyntaxTree Tree, int At) = written.FirstOrDefault(w => w.From <= from && to <= w.To);
                yield return new BoundName(name, Tree, Tree is null ? default : new TextSpan(At + from - From, name.Length), given.Span);
            }
        }
    }

    /// <summary>A constant string's parts in their order, each with the place its text is written at as it reads, none for one computed: literals
    /// joined, an interpolated string's, and those of the constants it names.</summary>
    private static IEnumerable<(string Text, SyntaxTree? Tree, int At)> PartsOf(ExpressionSyntax given, SemanticModel model, CancellationToken cancel)
    {
        Stack<(SyntaxNode Node, SemanticModel Model)> left = new([(given, model)]);
        for (int parts = 0; parts < MostParts && left.TryPop(out (SyntaxNode Node, SemanticModel Model) part); parts++)
        {
            switch (part.Node)
            {
                case ParenthesizedExpressionSyntax { Expression: var inner }:
                    left.Push((inner, part.Model));
                    break;
                case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } joined:
                    left.Push((joined.Right, part.Model));
                    left.Push((joined.Left, part.Model));
                    break;
                case InterpolatedStringExpressionSyntax { Contents: var contents }:
                    foreach (InterpolatedStringContentSyntax content in contents.Reverse())
                    {
                        left.Push((content is InterpolationSyntax { Expression: var hole } ? hole : content, part.Model));
                    }
                    break;
                case InterpolatedStringTextSyntax { TextToken: var token }:
                    yield return Written(token);
                    break;
                case LiteralExpressionSyntax { Token: var token } literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
                    yield return Written(token);
                    break;
                case ExpressionSyntax expression when InitializerOf(part.Model.GetSymbolInfo(expression, cancel).Symbol, cancel) is { } initializer
                    && SyntaxReads.ModelOf(part.Model.Compilation, initializer.SyntaxTree) is { } its:
                    left.Push((initializer, its));
                    break;
                default:
                    yield return (part.Model.GetConstantValue(part.Node, cancel) switch
                    {
                        { HasValue: true, Value: string value } => value,
                        { HasValue: true, Value: null } => string.Empty,
                        _ => Unread.ToString(),
                    }, null, 0);
                    break;
            }
        }
    }

    /// <summary>What a constant written in C# is given.</summary>
    private static ExpressionSyntax? InitializerOf(ISymbol? symbol, CancellationToken cancel) =>
        symbol is IFieldSymbol { IsConst: true } ? (symbol.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancel) as VariableDeclaratorSyntax)?.Initializer?.Value : null;

    /// <summary>A string's text and where it starts, where it is written as it reads.</summary>
    private static (string Text, SyntaxTree? Tree, int At) Written(SyntaxToken token) =>
        token.ValueText.Length > 0 && token.Text.IndexOf(token.ValueText, StringComparison.Ordinal) is >= 0 and int at ? (token.ValueText, token.SyntaxTree, token.SpanStart + at) : (token.ValueText, null, 0);
}
