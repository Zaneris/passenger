using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Text;

namespace Passenger.Roslyn.Extension;

/// <summary>Where the folder's C# names a property that is to be renamed for ASP.NET's model binding, in a string or as the member that holds its
/// attributes: a name left behind builds, and the field is silently no longer filled in, or what it may hold no longer checked. One that another
/// model goes by too is told apart, as that model would be the one left behind.</summary>
public sealed class BoundNames : IExtensionWorkspaceMessageHandler<BoundNamesAsked, BoundNamesFound>
{
    public async Task<BoundNamesFound> ExecuteAsync(BoundNamesAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        Solution solution = context.Solution;
        if (SyntaxReads.DocumentIdsOf(solution, message.Path).Select(solution.GetDocument).OfType<Document>().FirstOrDefault() is not { } declaring
            || await declaring.Project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation
            || DocumentationCommentId.GetFirstSymbolForDeclarationId(message.Id, compilation) is not { } renamed || renamed is not (IPropertySymbol { IsIndexer: false } or IFieldSymbol))
        {
            return new BoundNamesFound([], []);
        }
        HashSet<string> follows = renamed is IPropertySymbol own ? [.. BoundList.Kin(own)] : [message.Id];
        List<CodePlace> places = [];
        List<BoundLeft> left = [];
        // The whole solution's, as what another project's model goes by is not this one's alone.
        IReadOnlyList<MetadataTwin> twins = await MetadataTwin.InAsync(solution, cancellationToken).ConfigureAwait(false);
        // One that holds attributes itself, renamed for its own class, leaves the models that take them there.
        foreach (MetadataTwin twin in twins.Where(t => t.Members.Any(m => follows.Contains(m.GetDocumentationCommentId()!))))
        {
            left.AddRange(BoundList.PropertiesOf(twin.Model).Where(p => p.Name == renamed.Name && !BoundList.Kin(p).Any(follows.Contains)).SelectMany(static p => p.Locations)
                .Where(static l => l.IsInSource).Take(1).Select(l => new BoundLeft(Placed(l), twin.Model.Name)));
        }
        if (renamed is not IPropertySymbol property)
        {
            return new BoundNamesFound([], left);
        }
        foreach (MetadataTwin twin in twins.Where(t => Speaks(t.Model)).ToList())
        {
            if (twin.Members.FirstOrDefault(m => m.Name == property.Name) is not { } member)
            {
                continue;
            }
            // What the property overrides or implements C#'s own rename takes along, for whoever has it.
            if (!follows.Contains(member.GetDocumentationCommentId()!) && await twin.OtherAsync(member, twins, follows, solution, cancellationToken).ConfigureAwait(false) is { } other)
            {
                left.AddRange(member.Locations.Where(static l => l.IsInSource).Take(1).Select(l => new BoundLeft(Placed(l), other)));
                continue;
            }
            follows.Add(member.GetDocumentationCommentId()!);
            places.AddRange(await PlacesOfAsync(member, solution, cancellationToken).ConfigureAwait(false));
        }
        // By its file, which several projects or frameworks may compile.
        Dictionary<(string Path, TextSpan Span), (SyntaxTree Tree, bool Speaks, string? Other)> written = [];
        foreach (Document document in solution.Projects.SelectMany(static p => p.Documents))
        {
            foreach (BoundList list in await BoundList.InAsync(document, cancellationToken).ConfigureAwait(false))
            {
                foreach (BoundName name in list.Names.Where(n => n.Tree is { FilePath.Length: > 0 } && list.Alike.Equals(n.Value, property.Name)))
                {
                    ILookup<bool, IPropertySymbol> named = (await list.PropertiesAsync(name.Value, solution, cancellationToken).ConfigureAwait(false)).ToLookup(p => BoundList.Kin(p).Any(follows.Contains));
                    (_, bool speaks, string? other) = written.GetValueOrDefault((name.Tree!.FilePath, name.Span));
                    written[(name.Tree.FilePath, name.Span)] = (name.Tree, speaks || named[true].Any(), other ?? named[false].FirstOrDefault()?.ContainingType.Name);
                }
            }
        }
        foreach (((string path, TextSpan span), (SyntaxTree tree, _, string? other)) in written.Where(static w => w.Value.Speaks))
        {
            SourceText text = await tree.GetTextAsync(cancellationToken).ConfigureAwait(false);
            CodePlace place = new(path, SyntaxReads.PlaceAt(text, span.Start), SyntaxReads.PlaceAt(text, span.End));
            if (other is null)
            {
                places.Add(place);
            }
            else
            {
                left.Add(new BoundLeft(place, other));
            }
        }
        return new BoundNamesFound([.. places.DistinctBy(static p => (p.Path, p.Start))], [.. left.DistinctBy(static l => (l.Place.Path, l.Place.Start))]);

        bool Speaks(INamedTypeSymbol model) => BoundList.PropertiesOf(model).Where(p => p.Name == property.Name).SelectMany(BoundList.Kin).Any(follows.Contains);
    }

    private static CodePlace Placed(Location at)
    {
        FileLinePositionSpan lines = at.GetLineSpan();
        return new CodePlace(lines.Path, SyntaxReads.PlaceOf(lines.StartLinePosition), SyntaxReads.PlaceOf(lines.EndLinePosition));
    }

    /// <summary>Where a member is declared and used in the solution's own files.</summary>
    private static async Task<IEnumerable<CodePlace>> PlacesOfAsync(ISymbol member, Solution solution, CancellationToken cancel)
    {
        IEnumerable<ReferencedSymbol> found = await SymbolFinder.FindReferencesAsync(member, solution, cancel).ConfigureAwait(false);
        return [.. member.Locations.Concat(found.SelectMany(static f => f.Locations).Where(static l => l.Document is not SourceGeneratedDocument).Select(static l => l.Location))
            .Where(static l => l.IsInSource && l.SourceTree!.FilePath.Length > 0).Select(Placed)];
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
        foreach (MetadataTwin twin in (await MetadataTwin.InAsync(document, cancellationToken).ConfigureAwait(false)).Where(static t => BoundList.IsWhole(t.Model)))
        {
            HashSet<string> had = [.. BoundList.PropertiesOf(twin.Model).Select(static p => p.Name)];
            missing.AddRange(twin.Members.Where(m => !had.Contains(m.Name)).Select(m => new BoundMissing(m.Name, twin.Model.Name, null, SyntaxReads.PlaceAt(text, twin.Given.Start), SyntaxReads.PlaceAt(text, twin.Given.End))
            {
                Metadata = twin.Metadata.Name,
            }));
        }
        return new BoundChecksFound(missing);
    }
}

/// <summary>The model's property that a member of the class holding its attributes speaks for, which a rename begun there is of.</summary>
public sealed class TwinModel : IExtensionWorkspaceMessageHandler<TwinModelAsked, TwinModelFound>
{
    public async Task<TwinModelFound> ExecuteAsync(TwinModelAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        IReadOnlyList<MetadataTwin> twins = await MetadataTwin.InAsync(context.Solution, cancellationToken).ConfigureAwait(false);
        Dictionary<string, (MetadataTwin Twin, ISymbol Member, IPropertySymbol Property)> spoken = new(StringComparer.Ordinal);
        foreach (MetadataTwin twin in twins)
        {
            if (twin.Members.FirstOrDefault(m => m.GetDocumentationCommentId() == message.Id) is { } member
                && BoundList.PropertiesOf(twin.Model).FirstOrDefault(p => p.Name == member.Name && p.Locations.Any(static l => l.IsInSource)) is { } property)
            {
                spoken.TryAdd(twin.Model.ToDisplayString(), (twin, member, property));
            }
        }
        // A member of a class used for itself is renamed as that class's own.
        return new TwinModelFound(spoken.Count == 1 && spoken.Values.Single() is var one
            && await one.Twin.OtherAsync(one.Member, twins, BoundList.Kin(one.Property).ToHashSet(), context.Solution, cancellationToken).ConfigureAwait(false) is null ? SymbolNames.Named(context.Solution, one.Property) : null);
    }
}

/// <summary>A class and the one that holds its members' attributes for it, where the attribute naming that one is written
/// (<c>[MetadataType(typeof(OrderMetadata))]</c>, ASP.NET Core's <c>[ModelMetadataType]</c>).</summary>
internal sealed record MetadataTwin(INamedTypeSymbol Model, INamedTypeSymbol Metadata, TextSpan Given)
{
    /// <summary>The members that speak for the model's properties of their names: public ones, a field as well as a property.</summary>
    public IEnumerable<ISymbol> Members => BoundList.Bases(Metadata).SelectMany(static t => t.GetMembers())
        .Where(static m => m is { DeclaredAccessibility: Accessibility.Public, IsStatic: false, IsImplicitlyDeclared: false } and (IPropertySymbol { IsIndexer: false } or IFieldSymbol));

    /// <summary>Who else goes by a member that holds attributes for a model's property: another model with a property of its name that takes them
    /// there, or the class that holds it, where that is used for itself; null where it speaks for the property alone, which goes by
    /// <paramref name="follows"/>.</summary>
    public async Task<string?> OtherAsync(ISymbol member, IReadOnlyList<MetadataTwin> twins, IReadOnlySet<string> follows, Solution solution, CancellationToken cancel)
    {
        string id = member.GetDocumentationCommentId()!;
        if (twins.FirstOrDefault(t => t.Members.Any(m => m.GetDocumentationCommentId() == id) && BoundList.PropertiesOf(t.Model).FirstOrDefault(p => p.Name == member.Name) is { } its
            && !BoundList.Kin(its).Any(follows.Contains)) is { } another)
        {
            return another.Model.Name;
        }
        foreach (INamedTypeSymbol holder in new[] { Metadata, member.ContainingType }.DistinctBy(static t => t.GetDocumentationCommentId()))
        {
            foreach (ReferenceLocation use in (await SymbolFinder.FindReferencesAsync(holder, solution, cancel).ConfigureAwait(false)).SelectMany(static r => r.Locations))
            {
                if (await IsForItselfAsync(use, twins, cancel).ConfigureAwait(false))
                {
                    return holder.Name;
                }
            }
        }
        return null;
    }

    /// <summary>Whether a use of a class that holds attributes is of it as a class of its own: not where it is named alone (a typeof, as the
    /// attribute has it, a nameof), nor where another such class or a model it speaks for derives from it.</summary>
    private static async Task<bool> IsForItselfAsync(ReferenceLocation use, IReadOnlyList<MetadataTwin> twins, CancellationToken cancel)
    {
        SyntaxNode root = await use.Location.SourceTree!.GetRootAsync(cancel).ConfigureAwait(false);
        SyntaxNode node = root.FindNode(use.Location.SourceSpan, findInsideTrivia: true, getInnermostNodeForTie: true);
        if (node.FirstAncestorOrSelf<CrefSyntax>() is not null || node.FirstAncestorOrSelf<TypeOfExpressionSyntax>() is not null
            || node.AncestorsAndSelf().OfType<InvocationExpressionSyntax>().Any(static c => c.Expression is IdentifierNameSyntax { Identifier.ValueText: "nameof" }))
        {
            return false;
        }
        if (node.FirstAncestorOrSelf<BaseListSyntax>() is not { Parent: TypeDeclarationSyntax declared })
        {
            return true;
        }
        return await use.Document.GetSemanticModelAsync(cancel).ConfigureAwait(false) is not { } model || model.GetDeclaredSymbol(declared, cancel) is not { } deriving
            || !twins.Any(t => BoundList.Bases(t.Metadata).Append(t.Model).Any(b => b.GetDocumentationCommentId() == deriving.GetDocumentationCommentId()));
    }

    /// <summary>Every class of a solution that has another hold its attributes.</summary>
    public static async Task<IReadOnlyList<MetadataTwin>> InAsync(Solution solution, CancellationToken cancel)
    {
        List<MetadataTwin> twins = [];
        foreach (Document document in solution.Projects.SelectMany(static p => p.Documents))
        {
            twins.AddRange(await InAsync(document, cancel).ConfigureAwait(false));
        }
        return twins;
    }

    public static async Task<IReadOnlyList<MetadataTwin>> InAsync(Document document, CancellationToken cancel)
    {
        if (await BoundList.ReadAsync(document, ["MetadataType"], static root => root.DescendantNodes().OfType<AttributeSyntax>().Where(static a => BoundList.NameOf(a) is "MetadataType" or "ModelMetadataType"), cancel).ConfigureAwait(false)
            is not (var named, { } model))
        {
            return [];
        }
        List<MetadataTwin> twins = [];
        foreach (AttributeSyntax attribute in named)
        {
            if (model.GetTypeInfo(attribute, cancel).Type?.ToDisplayString() is "System.ComponentModel.DataAnnotations.MetadataTypeAttribute" or "Microsoft.AspNetCore.Mvc.ModelMetadataTypeAttribute"
                && attribute.Parent?.Parent is TypeDeclarationSyntax declared && model.GetDeclaredSymbol(declared, cancel) is { } type
                && attribute.ArgumentList?.Arguments.FirstOrDefault()?.Expression is TypeOfExpressionSyntax { Type: var holder } && model.GetTypeInfo(holder, cancel).Type is INamedTypeSymbol metadata)
            {
                twins.Add(new MetadataTwin(type, metadata, holder.Span));
            }
        }
        return twins;
    }
}

/// <summary>A name in a <c>[Bind]</c>: the span it is written at alone and its tree, none where no one string holds it whole (a <c>nameof</c>,
/// which a rename follows by itself), and the span of what gives it in the attribute.</summary>
internal sealed record BoundName(string Value, SyntaxTree? Tree, TextSpan Span, TextSpan Given);

/// <summary>The names a <c>[Bind]</c>, or a call of MVC 5's TryUpdateModel or UpdateModel, gives ASP.NET's model binding and the types whose
/// properties they are, read as each framework reads them: MVC 5's in any letter case, ASP.NET Core's in the property's own; an attribute's split at
/// their commas, a call's each whole.</summary>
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

    /// <summary>The nodes of a document that <paramref name="chosen"/> takes, and its semantic model, read only where its text has one of the
    /// words and a node is taken; null otherwise.</summary>
    public static async Task<(IReadOnlyList<SyntaxNode> Nodes, SemanticModel Model)?> ReadAsync(Document document, string[] words, Func<SyntaxNode, IEnumerable<SyntaxNode>> chosen, CancellationToken cancel)
    {
        if (document.Project.Language != LanguageNames.CSharp)
        {
            return null;
        }
        string text = (await document.GetTextAsync(cancel).ConfigureAwait(false)).ToString();
        return words.Any(word => text.Contains(word, StringComparison.Ordinal)) && await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is { } root
            && chosen(root).ToArray() is { Length: > 0 } nodes && await document.GetSemanticModelAsync(cancel).ConfigureAwait(false) is { } model ? (nodes, model) : null;
    }

    public static async Task<IReadOnlyList<BoundList>> InAsync(Document document, CancellationToken cancel)
    {
        if (await ReadAsync(document, ["Bind", "UpdateModel"], static root => root.DescendantNodes().Where(static n => n is AttributeSyntax attribute && NameOf(attribute) is "Bind"
            || n is InvocationExpressionSyntax call && SyntaxReads.CalledBy(call) is "TryUpdateModel" or "UpdateModel"), cancel).ConfigureAwait(false) is not (var named, { } model))
        {
            return [];
        }
        List<BoundList> lists = [.. named.OfType<InvocationExpressionSyntax>().Select(call => OfCall(model, call, cancel)).OfType<BoundList>()];
        foreach (AttributeSyntax attribute in named.OfType<AttributeSyntax>())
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

    /// <summary>The names a call gives to fill in, or to leave out, of the model given it: null for a method of another's.</summary>
    private static BoundList? OfCall(SemanticModel model, InvocationExpressionSyntax call, CancellationToken cancel)
    {
        if (model.GetSymbolInfo(call, cancel).Symbol is not IMethodSymbol { TypeArguments: [var filled], ContainingType: var type } method || type.ToDisplayString() != "System.Web.Mvc.Controller")
        {
            return null;
        }
        ITypeSymbol[] models = [.. ModelsOf(filled)];
        return new BoundList
        {
            Alike = StringComparer.OrdinalIgnoreCase,
            Models = models,
            Derives = false,
            IsKnown = models.All(IsWhole),
            Names = [.. ((string[])["includeProperties", "excludeProperties"]).Select(parameter => SyntaxReads.Argument(call, method, parameter)).OfType<ExpressionSyntax>()
                .SelectMany(given => StringsIn(Followed(given, model, cancel))).SelectMany(given => NamesIn(given, model, cancel, isSplit: false))],
        };
    }

    /// <summary>What a local or a field of the file's own is first given, where an argument is one; the argument itself otherwise.</summary>
    private static ExpressionSyntax Followed(ExpressionSyntax given, SemanticModel model, CancellationToken cancel) =>
        given is IdentifierNameSyntax && model.GetSymbolInfo(given, cancel).Symbol is { } held && held is ILocalSymbol or IFieldSymbol { IsReadOnly: true }
            && held.DeclaringSyntaxReferences.FirstOrDefault(r => r.SyntaxTree == model.SyntaxTree)?.GetSyntax(cancel) is VariableDeclaratorSyntax { Initializer.Value: var value } ? value : given;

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

    public static IEnumerable<IPropertySymbol> PropertiesOf(ITypeSymbol type)
    {
        IEnumerable<ITypeSymbol> declaring = type.TypeKind == TypeKind.Interface ? type.AllInterfaces.Prepend(type) : Bases(type);
        return declaring.SelectMany(static t => t.GetMembers().OfType<IPropertySymbol>()).Where(static p => p is { IsIndexer: false, IsStatic: false });
    }

    public static IEnumerable<ITypeSymbol> Bases(ITypeSymbol type)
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
    public static bool IsWhole(ITypeSymbol type) => type is { TypeKind: TypeKind.Class or TypeKind.Struct, SpecialType: SpecialType.None } && !IsBoundByOwnCode(type)
        && Bases(type).All(static t => t.TypeKind != TypeKind.Error) && !type.AllInterfaces.Any(static i => i.Name is "ICustomTypeDescriptor" or "IDynamicMetaObjectProvider" or "IFormCollection")
        && Bases(type).All(static t => t.Name is not "NameValueCollection");

    private static bool IsBoundByOwnCode(ISymbol target) => target.GetAttributes().Any(static a =>
        a.AttributeClass is { } type && Bases(type).Any(static t => t.Name is "CustomModelBinderAttribute" or "ModelBinderAttribute"));

    /// <summary>The name an attribute is written by, without its namespace and its "Attribute".</summary>
    public static string NameOf(AttributeSyntax attribute)
    {
        string name = attribute.Name.GetLastToken().ValueText;
        return name.EndsWith(nameof(Attribute), StringComparison.Ordinal) ? name[..^nameof(Attribute).Length] : name;
    }

    /// <summary>The strings an argument gives: itself, or each of an array's.</summary>
    private static IEnumerable<ExpressionSyntax> StringsIn(ExpressionSyntax given) => given switch
    {
        ImplicitArrayCreationExpressionSyntax { Initializer.Expressions: var items } => items,
        ArrayCreationExpressionSyntax { Initializer.Expressions: var items } => items,
        InitializerExpressionSyntax { Expressions: var items } => items,
        CollectionExpressionSyntax { Elements: var items } => items.OfType<ExpressionElementSyntax>().Select(static e => e.Expression),
        _ => [given],
    };

    /// <summary>The names between a string's commas, or the string as one, each with the one literal that holds it whole, where one does.</summary>
    private static IEnumerable<BoundName> NamesIn(ExpressionSyntax given, SemanticModel model, CancellationToken cancel, bool isSplit = true)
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
        foreach (string between in isSplit ? whole.ToString().Split(',') : [whole.ToString()])
        {
            string name = isSplit ? between.Trim() : between;
            int from = start + between.IndexOf(name, StringComparison.Ordinal), to = from + name.Length;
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
