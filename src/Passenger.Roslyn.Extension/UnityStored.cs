using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;

namespace Passenger.Roslyn.Extension;

/// <summary>Where a Unity project's assets store a field or call a method of the solution's code (<see cref="UnityStoredReads.StoresAsync"/>).</summary>
public sealed class UnityStored : IExtensionWorkspaceMessageHandler<UnityStoredAsked, UnityStoredFound>
{
    public Task<UnityStoredFound> ExecuteAsync(UnityStoredAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        UnityStoredReads.StoresAsync(context.Solution, message.Path, message.Id, cancellationToken);
}

/// <summary>The member an asset names on a script's objects by its property path or its name (<see cref="UnityStoredReads.MemberAsync"/>).</summary>
public sealed class UnityMember : IExtensionWorkspaceMessageHandler<UnityMemberAsked, SymbolsFound>
{
    public async Task<SymbolsFound> ExecuteAsync(UnityMemberAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        await UnityStoredReads.MemberAsync(context.Solution, message, cancellationToken).ConfigureAwait(false) is { } member
            ? new SymbolsFound([SymbolNames.Named(context.Solution, member)], 0)
            : new SymbolsFound([], 0);
}

/// <summary>A member as Unity's serialization reaches it on a script's objects: a field by the path a property takes through
/// the fields of the script's class and its bases, into a <c>[Serializable]</c> type a field holds, a list's or an array's
/// items (<c>stats.hp</c>, <c>waves.Array.data[].count</c>), an auto-property's by its backing field's name; a method by its
/// name on the class or a base. Read from the solution's own types, whichever project declares them.</summary>
internal static class UnityStoredReads
{
    /// <summary>How many fields deep a field is followed into the types holding it, as Unity's own depth limit for nested data.</summary>
    private const int Deepest = 10;

    /// <summary>The most places answered, past any project's scripts.</summary>
    private const int Most = 2000;

    /// <summary>The places a member (by its documentation id, declared in a file) may be stored or called from: each type of
    /// the solution's own that is its declaring type or derives from it, with the member's name (a method's) or its path from
    /// there (a field's), and the types whose fields hold one of those as nested data, with the path through them.</summary>
    public static async Task<UnityStoredFound> StoresAsync(Solution solution, string path, string id, CancellationToken cancel)
    {
        if (await SymbolOfAsync(solution, path, id, cancel).ConfigureAwait(false) is not { ContainingType: { } declaring } member)
        {
            return new UnityStoredFound([]);
        }
        IReadOnlyList<INamedTypeSymbol> types = await SourceTypesAsync(solution, cancel).ConfigureAwait(false);
        List<UnityStore> stores = [];
        HashSet<(string, string)> seen = [];
        Queue<(INamedTypeSymbol Type, string Path, int Depth)> holders = new([(declaring, StoredName(member), 0)]);
        while (holders.TryDequeue(out (INamedTypeSymbol Type, string Path, int Depth) holder) && stores.Count < Most)
        {
            cancel.ThrowIfCancellationRequested();
            if (!seen.Add((KeyOf(holder.Type), holder.Path)))
            {
                continue;
            }
            string held = KeyOf(holder.Type);
            foreach (INamedTypeSymbol type in types.Where(t => Chain(t).Any(up => KeyOf(up) == held)))
            {
                stores.Add(new UnityStore(Named(type), type.Name, [.. Files(solution, type)], holder.Path));
            }
            if (member is IMethodSymbol || holder.Depth >= Deepest || !Nests(holder.Type))
            {
                continue;
            }
            foreach (INamedTypeSymbol type in types)
            {
                foreach (IFieldSymbol field in type.GetMembers().OfType<IFieldSymbol>().Where(f => !f.IsStatic && !f.IsConst && !f.IsReadOnly))
                {
                    if (HoldsAs(field.Type, holder.Type) is { } through)
                    {
                        holders.Enqueue((type, $"{StoredName(field)}{through}.{holder.Path}", holder.Depth + 1));
                    }
                }
            }
        }
        return new UnityStoredFound(stores);
    }

    /// <summary>The member a property path or a method's name reaches on a script's class (declared in its file under its
    /// name), through its bases and the types its fields hold; null where nothing is reached.</summary>
    public static async Task<ISymbol?> MemberAsync(Solution solution, UnityMemberAsked asked, CancellationToken cancel)
    {
        INamedTypeSymbol? type = null;
        foreach (DocumentId id in SyntaxReads.DocumentIdsOf(solution, asked.Path))
        {
            if (solution.GetDocument(id) is { } document && await SyntaxReads.BoundAsync(document, cancel).ConfigureAwait(false) is ({ } root, { } model))
            {
                type = root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<BaseTypeDeclarationSyntax>()
                    .Where(t => t.Identifier.ValueText == asked.Type).Select(t => model.GetDeclaredSymbol(t, cancel)).OfType<INamedTypeSymbol>().FirstOrDefault();
            }
            if (type is not null)
            {
                break;
            }
        }
        if (asked.Method)
        {
            return type is null ? null : Chain(type).SelectMany(t => t.GetMembers(asked.Member)).OfType<IMethodSymbol>().FirstOrDefault(m => m.MethodKind == MethodKind.Ordinary);
        }
        ISymbol? reached = null;
        foreach (string part in asked.Member.Split('.'))
        {
            if (part == "Array" || part.StartsWith("data[", StringComparison.Ordinal))
            {
                type = ElementOf(type);
                continue;
            }
            if (type is null || Chain(type).SelectMany(t => t.GetMembers()).OfType<IFieldSymbol>().FirstOrDefault(f => !f.IsStatic && StoredName(f) == part) is not { } field)
            {
                return null;
            }
            reached = field.AssociatedSymbol ?? field;
            type = field.Type as INamedTypeSymbol ?? (field.Type as IArrayTypeSymbol)?.ElementType as INamedTypeSymbol;
        }
        return reached;
    }

    /// <summary>A list's item type, or the type itself for any other.</summary>
    private static INamedTypeSymbol? ElementOf(INamedTypeSymbol? type) =>
        type is { IsGenericType: true, TypeArguments: [INamedTypeSymbol item] } && type.ConstructedFrom.ToDisplayString() == "System.Collections.Generic.List<T>" ? item : type;

    /// <summary>How a field of a type holds another as nested data: as itself (empty), or as an array's or a list's items
    /// (<c>.Array.data[]</c>); null where it holds none.</summary>
    private static string? HoldsAs(ITypeSymbol field, INamedTypeSymbol held) => field switch
    {
        INamedTypeSymbol named when KeyOf(named) == KeyOf(held) => string.Empty,
        IArrayTypeSymbol { Rank: 1, ElementType: INamedTypeSymbol item } when KeyOf(item) == KeyOf(held) => ".Array.data[]",
        INamedTypeSymbol list when ElementOf(list) is { } item && !ReferenceEquals(item, list) && KeyOf(item) == KeyOf(held) => ".Array.data[]",
        _ => null,
    };

    /// <summary>Whether Unity stores a type's fields inside the field holding it: a <c>[Serializable]</c> class or struct, never
    /// one of Unity's objects, which a field references instead.</summary>
    private static bool Nests(INamedTypeSymbol type) => type.IsSerializable && !Chain(type).Any(t => t.ToDisplayString() == "UnityEngine.Object");

    /// <summary>The name Unity stores a field under: an auto-property's by its backing field's, as the compiler names it.</summary>
    private static string StoredName(ISymbol member) => member switch
    {
        IFieldSymbol { AssociatedSymbol: IPropertySymbol property } => $"<{property.Name}>k__BackingField",
        IPropertySymbol property => $"<{property.Name}>k__BackingField",
        _ => member.Name,
    };

    private static IEnumerable<INamedTypeSymbol> Chain(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? up = type; up is not null && up.SpecialType != SpecialType.System_Object; up = up.BaseType)
        {
            yield return up.OriginalDefinition;
        }
    }

    /// <summary>A type told apart from another of another compilation's view of it: its assembly and its whole name.</summary>
    private static string KeyOf(INamedTypeSymbol type) => $"{type.OriginalDefinition.ContainingAssembly?.Name}|{type.OriginalDefinition.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}";

    /// <summary>A type's whole name as Unity writes a UnityEvent call's type before its assembly: its namespace's and its own.</summary>
    private static string Named(INamedTypeSymbol type) => type.ContainingNamespace is { IsGlobalNamespace: false } space ? $"{space.ToDisplayString()}.{type.MetadataName}" : type.MetadataName;

    private static IEnumerable<string> Files(Solution solution, INamedTypeSymbol type) =>
        type.Locations.Where(l => l.IsInSource && l.SourceTree is not null).Select(l => solution.GetDocument(l.SourceTree!)?.FilePath).OfType<string>().Distinct(StringComparer.Ordinal);

    /// <summary>Every type the solution's own C# projects declare, each once.</summary>
    private static async Task<IReadOnlyList<INamedTypeSymbol>> SourceTypesAsync(Solution solution, CancellationToken cancel)
    {
        List<INamedTypeSymbol> types = [];
        foreach (Project project in solution.Projects.Where(p => p.Language == LanguageNames.CSharp))
        {
            if (await project.GetCompilationAsync(cancel).ConfigureAwait(false) is { } compilation)
            {
                types.AddRange(compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type, cancel).OfType<INamedTypeSymbol>());
            }
        }
        return [.. types.DistinctBy(KeyOf)];
    }

    /// <summary>The member a documentation id names in the compilation of a project holding a file.</summary>
    private static async Task<ISymbol?> SymbolOfAsync(Solution solution, string path, string id, CancellationToken cancel)
    {
        foreach (DocumentId document in SyntaxReads.DocumentIdsOf(solution, path))
        {
            if (solution.GetProject(document.ProjectId) is { } project && await project.GetCompilationAsync(cancel).ConfigureAwait(false) is { } compilation
                && DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation) is { } found)
            {
                return found;
            }
        }
        return null;
    }
}
