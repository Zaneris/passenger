using Microsoft.CodeAnalysis;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>A class diagram's types read as the compiler binds them, each found by the name a .cd writes it with, else by
/// its map id, else, renamed or moved, by its file.</summary>
internal static class DiagramReads
{
    /// <summary>How a .cd names a type: its namespace, the types it is nested in and its type parameters, each name as the
    /// code writes it.</summary>
    private static readonly SymbolDisplayFormat Named = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters);

    /// <summary>How a member's type is shown: by its own name, as C# writes it.</summary>
    private static readonly SymbolDisplayFormat Typed = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>A type's name as a .cd writes it.</summary>
    internal static string NameOf(INamedTypeSymbol type) => type.OriginalDefinition.ToDisplayString(Named);

    public static async Task<DiagramFound> TypesAsync(Solution solution, DiagramAsked asked, IReadOnlySet<ProjectId> unchosen, CancellationToken cancel)
    {
        Declared declared = await Declared.OfAsync(CSharpProjects.ByPath(solution, unchosen), cancel).ConfigureAwait(false);
        List<Declared.Type?> found = [.. asked.Types.Select(t => t.Name is { } name ? declared.Named(name) : t.Id is { } id ? declared.WithId(id) : null)];
        // A type no name finds is the one its file declares that no other asked finds: renamed, or moved to another namespace.
        for (int i = 0; i < found.Count; i++)
        {
            if (found[i] is null && asked.Types[i] is { File: { Length: > 0 } file })
            {
                List<Declared.Type> left = [.. declared.InFile(file).Where(t => !found.Contains(t))];
                found[i] = left.Count == 1 ? left[0] : null;
            }
        }
        IReadOnlyList<string> derived = asked.DerivedOf is { } of && declared.Named(of) is { } basis
            ? [.. declared.All.Where(t => t.Bases.Contains(basis.Name, StringComparer.Ordinal)).Select(t => t.Name)]
            : [];
        return new DiagramFound([.. found.Select(t => t is null ? null : Diagrammed(t, declared))], derived);
    }

    private static DiagramType Diagrammed(Declared.Type type, Declared declared)
    {
        INamedTypeSymbol symbol = type.Symbol;
        Location? at = symbol.Locations.FirstOrDefault(l => l.IsInSource);
        string? path = at?.SourceTree?.FilePath;
        string? folder = Path.GetDirectoryName(type.Project);
        string? file = path is null || folder is null ? null : PathNames.Route(path, folder).Replace('/', '\\');
        List<DiagramMember> members = [];
        foreach (ISymbol member in symbol.GetMembers())
        {
            if (Listed(member) && member.Locations.FirstOrDefault(l => l.IsInSource) is { } written)
            {
                (string? holds, bool many) = member switch
                {
                    IFieldSymbol field => Held(field.Type, declared),
                    IPropertySymbol { IsIndexer: false } property => Held(property.Type, declared),
                    _ => (null, false),
                };
                members.Add(new DiagramMember(MemberName(member), DependencyIds.Member(type.Project, DependencyMap.IdOf(member)), member.ToDisplayString(ListedNames.Member),
                    SymbolKinds.Of(member), AccessOf(member), TypeOf(member), written.SourceTree?.FilePath, PlaceOf(written), holds, many));
            }
        }
        return new DiagramType(type.Name, DependencyIds.Type(type.Project, DependencyMap.IdOf(symbol)), symbol.ToDisplayString(ListedNames.Type),
            DependencyMap.KindOf(symbol), AccessOf(symbol), path, at is null ? null : PlaceOf(at), file, type.Bases, members);
    }

    /// <summary>A member's name as a .cd writes it: a constructor's its type's, as Class Designer shows it.</summary>
    private static string MemberName(ISymbol member) => member switch
    {
        IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor } => member.ContainingType.Name,
        IMethodSymbol { MethodKind: MethodKind.Destructor } => "~" + member.ContainingType.Name,
        _ => member.Name,
    };

    /// <summary>Whether a diagram lists a member: one the code declares, a field, property, event, method, constructor or
    /// operator, never an accessor or what the compiler made.</summary>
    private static bool Listed(ISymbol member) => !member.IsImplicitlyDeclared && member switch
    {
        IFieldSymbol or IPropertySymbol or IEventSymbol => true,
        IMethodSymbol method => method.MethodKind is MethodKind.Ordinary or MethodKind.Constructor or MethodKind.StaticConstructor or MethodKind.UserDefinedOperator
            or MethodKind.Conversion or MethodKind.Destructor,
        _ => false,
    };

    /// <summary>The type a member is of, a method's return type; none for a constructor, a destructor or an enum's member.</summary>
    private static string? TypeOf(ISymbol member) => member switch
    {
        IFieldSymbol { ContainingType.TypeKind: TypeKind.Enum } => null,
        IFieldSymbol field => field.Type.ToDisplayString(Typed),
        IPropertySymbol property => property.Type.ToDisplayString(Typed),
        IEventSymbol raised => raised.Type.ToDisplayString(Typed),
        IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor or MethodKind.Destructor } => null,
        IMethodSymbol method => method.ReturnType.ToDisplayString(Typed),
        _ => null,
    };

    /// <summary>The solution's type a field or property of a type holds, by its name, and whether it holds several of them:
    /// an array's or a sequence's elements; none for any other.</summary>
    private static (string? Name, bool Many) Held(ITypeSymbol type, Declared declared)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments: [{ } inner] })
        {
            type = inner;
        }
        if (type is INamedTypeSymbol named && declared.Named(NameOf(named)) is { } one)
        {
            return (one.Name, false);
        }
        ITypeSymbol? element = type switch
        {
            IArrayTypeSymbol array => array.ElementType,
            INamedTypeSymbol { SpecialType: not SpecialType.System_String } sequence => (sequence.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T
                ? sequence : sequence.AllInterfaces.FirstOrDefault(i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T))?.TypeArguments[0],
            _ => null,
        };
        return element is INamedTypeSymbol held && declared.Named(NameOf(held)) is { } many ? (many.Name, true) : (null, false);
    }

    /// <summary>A declaration's access as C# writes it.</summary>
    private static string AccessOf(ISymbol symbol) => symbol.DeclaredAccessibility switch
    {
        Accessibility.Public => "public",
        Accessibility.Protected => "protected",
        Accessibility.Internal => "internal",
        Accessibility.ProtectedOrInternal => "protected internal",
        Accessibility.ProtectedAndInternal => "private protected",
        _ => "private",
    };

    private static Place PlaceOf(Location location)
    {
        Microsoft.CodeAnalysis.Text.LinePosition start = location.GetLineSpan().StartLinePosition;
        return new Place(start.Line, start.Character);
    }

    /// <summary>Every type the chosen projects declare, by its name as a .cd writes it, the first project's where two declare
    /// one name.</summary>
    private sealed class Declared
    {
        private readonly Dictionary<string, Type> byName = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Type> byId = new(StringComparer.Ordinal);

        /// <summary>A type declared: its name, its project's file, the symbol, and the names of its base class and the
        /// interfaces it lists that the solution declares, the base first.</summary>
        public sealed record Type(string Name, string Project, INamedTypeSymbol Symbol, IReadOnlyList<string> Bases);

        public IEnumerable<Type> All => byName.Values;

        public Type? Named(string name) => byName.GetValueOrDefault(name);

        public Type? WithId(string id) => byId.GetValueOrDefault(id);

        /// <summary>The types first declared in a file as a .cd names it, from its project's folder.</summary>
        public IEnumerable<Type> InFile(string file)
        {
            string written = file.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar);
            return byName.Values.Where(t => t.Symbol.Locations.FirstOrDefault(l => l.IsInSource)?.SourceTree?.FilePath is { } path
                && Path.GetDirectoryName(t.Project) is { } folder && PathNames.Same(Path.Combine(folder, written), path));
        }

        public static async Task<Declared> OfAsync(Dictionary<string, Project> projects, CancellationToken cancel)
        {
            Declared declared = new();
            List<(string Project, INamedTypeSymbol Symbol)> all = [];
            foreach ((string path, Project project) in projects.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                if (await project.GetCompilationAsync(cancel).ConfigureAwait(false) is not { } compilation)
                {
                    continue;
                }
                Walk(compilation.Assembly.GlobalNamespace, path, all, cancel);
            }
            foreach ((string project, INamedTypeSymbol symbol) in all)
            {
                declared.byName.TryAdd(NameOf(symbol), new Type(NameOf(symbol), project, symbol, []));
            }
            // The bases named once every type is known, those of another project found by name.
            foreach ((string name, Type type) in declared.byName.ToList())
            {
                INamedTypeSymbol symbol = type.Symbol;
                IEnumerable<INamedTypeSymbol> bases = symbol.TypeKind is TypeKind.Class && symbol.BaseType is { } basis ? [basis, .. symbol.Interfaces] : symbol.Interfaces;
                Type named = type with { Bases = [.. bases.Select(NameOf).Where(declared.byName.ContainsKey).Distinct(StringComparer.Ordinal)] };
                declared.byName[name] = named;
                declared.byId.TryAdd(DependencyIds.Type(named.Project, DependencyMap.IdOf(symbol)), named);
            }
            return declared;
        }

        private static void Walk(INamespaceOrTypeSymbol container, string project, List<(string, INamedTypeSymbol)> all, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            foreach (INamespaceOrTypeSymbol member in container.GetMembers().OfType<INamespaceOrTypeSymbol>())
            {
                if (member is INamedTypeSymbol type)
                {
                    if (type.Locations.Any(l => l.IsInSource) && !type.IsImplicitlyDeclared)
                    {
                        all.Add((project, type));
                    }
                }
                Walk(member, project, all, cancel);
            }
        }
    }
}
