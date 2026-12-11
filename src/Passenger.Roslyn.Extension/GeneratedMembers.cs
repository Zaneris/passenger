using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Passenger.Languages.CSharp;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>What source generators add to the types the solution's own files declare, as the compilation has it, whichever
/// generator made it: each member declared in generated code alone that the asking project's code reaches (XAML compiled into
/// it among that code), an extension block's property too, with where a person goes to it in the type's own files; and, of
/// a project asked whole, each type generated code alone declares that the asking project's code reaches, with its members,
/// the assembly attributes generated code declares, each of its project's assembly, and the files given its generators. A
/// multi-targeted project's frameworks are each read, a member, type or attribute any of them makes counted once.</summary>
public sealed class GeneratedMembers : IExtensionWorkspaceMessageHandler<GeneratedMembersAsked, GeneratedMembersFound>
{
    public async Task<GeneratedMembersFound> ExecuteAsync(GeneratedMembersAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        Solution solution = context.Solution;
        IAssemblySymbol? asking = message.Asking is { } path && solution.Projects.FirstOrDefault(p => SamePath(p.FilePath, path)) is { } asker
            && await asker.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is { } its ? its.Assembly : null;
        Dictionary<string, Found> found = new(StringComparer.Ordinal);
        HashSet<string> inputs = new(StringComparer.Ordinal);
        Dictionary<string, (MemberAttribute Attribute, string Assembly)> attributes = new(StringComparer.Ordinal);
        foreach (Project project in solution.Projects.Where(p => message.Projects.Any(path => SamePath(p.FilePath, path))))
        {
            if (await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            {
                continue;
            }
            HashSet<INamedTypeSymbol> types = new(SymbolEqualityComparer.Default);
            HashSet<string> made = new(StringComparer.Ordinal);
            foreach (SourceGeneratedDocument generated in await project.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false))
            {
                if (await generated.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false) is { } tree)
                {
                    made.Add(tree.FilePath);
                    TypesDeclaredIn(compilation.GetSemanticModel(tree), await tree.GetRootAsync(cancellationToken).ConfigureAwait(false), types, partialOnly: false, cancellationToken);
                }
            }
            Add(solution, compilation, types, found, Internals(compilation.Assembly, asking), cancellationToken);
            foreach (AttributeData declared in compilation.Assembly.GetAttributes())
            {
                if (declared.ApplicationSyntaxReference?.SyntaxTree.FilePath is { } file && made.Contains(file) && Attribute(declared) is { } attribute)
                {
                    string assembly = compilation.Assembly.Name;
                    attributes.TryAdd($"{assembly}:{attribute.Name}({string.Join(',', attribute.Arguments)}{string.Concat((attribute.Named ?? []).Select(n => $",{n.Name}={n.Value}"))})",
                        (attribute, assembly));
                }
            }
            if (project.AnalyzerReferences.Any(r => !r.GetGenerators(project.Language).IsEmpty))
            {
                inputs.UnionWith(project.AdditionalDocuments.Concat<TextDocument>(project.AnalyzerConfigDocuments).Select(d => d.FilePath).OfType<string>());
            }
        }
        foreach (string file in message.Files)
        {
            foreach (DocumentId id in DocumentIdsOf(solution, file))
            {
                if (solution.GetDocument(id) is not { } document || document is SourceGeneratedDocument
                    || await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root
                    || !root.DescendantNodes(Holds).OfType<TypeDeclarationSyntax>().Any(t => t.Modifiers.Any(m => m.ValueText == "partial"))
                    || await document.Project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
                {
                    continue;
                }
                HashSet<INamedTypeSymbol> types = new(SymbolEqualityComparer.Default);
                TypesDeclaredIn(compilation.GetSemanticModel(root.SyntaxTree), root, types, partialOnly: true, cancellationToken);
                Add(solution, compilation, types, found, Internals(compilation.Assembly, asking), cancellationToken);
            }
        }
        return new GeneratedMembersFound([.. found.Where(t => t.Value.Members.Count > 0 || t.Value.Shape is not null)
            .Select(t => new GeneratedType(t.Key, t.Value.Files, [.. t.Value.Members.Values], t.Value.Shape, t.Value.Assembly))], [.. inputs.Order(StringComparer.Ordinal)],
            [.. attributes.Values.Select(a => a.Attribute)], [.. attributes.Values.Select(a => a.Assembly)]);
    }

    /// <summary>Whether the asking project's code reaches an assembly's internal symbols: its own (any framework's), or one
    /// that gives it access; every one where no project asks.</summary>
    private static bool Internals(IAssemblySymbol assembly, IAssemblySymbol? asking) =>
        asking is null || assembly.Name == asking.Name || assembly.GivesAccessTo(asking);

    /// <summary>What is found of a type: its own files, its generated members, its shape where generated code alone
    /// declares it, and the assembly its project compiles it into.</summary>
    private sealed class Found(string assembly)
    {
        public string Assembly { get; } = assembly;

        public List<string> Files { get; } = [];

        public Dictionary<(string, string, int), GeneratedMember> Members { get; } = [];

        public GeneratedShape? Shape { get; set; }

        /// <summary>A member of its kind (<see cref="Kind"/>), placed where a person goes to it, once however many
        /// frameworks make it.</summary>
        public void Add(ISymbol member, string kind, string? path, Place? at)
        {
            IReadOnlyList<IParameterSymbol> parameters = member is IMethodSymbol method ? method.Parameters : [];
            Members.TryAdd((member.Name, kind, parameters.Count), new GeneratedMember(member.Name, kind, TypeOf(TypeOfMember(member)), member.IsStatic, Writable(member),
                [.. parameters.Select(p => TypeOf(p.Type))], [.. parameters.Select(p => p.Name)], [.. member.GetAttributes().Select(Attribute).OfType<MemberAttribute>()], path, at));
        }

        /// <summary>A property of one of its extension blocks, with the type the block extends: written where its setter is
        /// public, as the class's static method it compiles to is called with the element.</summary>
        public void AddExtension(IPropertySymbol property, ITypeSymbol receiver, string? path, Place? at)
        {
            Members.TryAdd((property.Name, $"P:{receiver.ToDisplayString()}", 0), new GeneratedMember(property.Name, "P", TypeOf(property.Type), property.IsStatic,
                property.SetMethod is { DeclaredAccessibility: Accessibility.Public }, [], [], [.. property.GetAttributes().Select(Attribute).OfType<MemberAttribute>()],
                path, at, TypeOf(receiver)));
        }
    }

    /// <summary>The properties a static class's extension blocks declare, each with its block's receiver: none of a generic
    /// block, or of one taking its receiver by reference, which no element is.</summary>
    private static IEnumerable<(IPropertySymbol Property, ITypeSymbol Receiver)> ExtensionProperties(INamedTypeSymbol type) =>
        !type.IsStatic ? [] : type.GetTypeMembers()
            .Where(b => b is { IsExtension: true, TypeParameters.IsEmpty: true, ExtensionParameter: { RefKind: RefKind.None } })
            .SelectMany(b => b.GetMembers().OfType<IPropertySymbol>().Where(p => !p.IsIndexer).Select(p => (p, b.ExtensionParameter!.Type)));

    /// <summary>Whether a walk for the types a file declares goes into a node: a namespace's or a type's.</summary>
    private static bool Holds(SyntaxNode node) => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax;

    /// <summary>The types a tree declares, nested ones too, but extension blocks, whose properties are their class's: its
    /// partial ones alone where <paramref name="partialOnly"/>.</summary>
    private static void TypesDeclaredIn(SemanticModel model, SyntaxNode root, HashSet<INamedTypeSymbol> types, bool partialOnly, CancellationToken cancel)
    {
        foreach (MemberDeclarationSyntax declaration in root.DescendantNodes(Holds).OfType<MemberDeclarationSyntax>())
        {
            if (declaration is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax && (!partialOnly || declaration.Modifiers.Any(m => m.ValueText == "partial"))
                && model.GetDeclaredSymbol(declaration, cancel) is INamedTypeSymbol { IsExtension: false } type)
            {
                types.Add(type);
            }
        }
    }

    /// <summary>Each type's members declared in generated code alone, where the type's own files declare it too; each type
    /// generated code alone declares whole: the internal ones of either only where the asking project reaches them
    /// (<paramref name="internals"/>).</summary>
    private static void Add(Solution solution, Compilation compilation, HashSet<INamedTypeSymbol> types, Dictionary<string, Found> found, bool internals, CancellationToken cancel)
    {
        foreach (INamedTypeSymbol type in types)
        {
            List<SyntaxReference> own = [.. type.DeclaringSyntaxReferences.Where(r => solution.GetDocument(r.SyntaxTree) is { FilePath: { Length: > 0 } } and not SourceGeneratedDocument)];
            if (own.Count == 0)
            {
                Whole(type, compilation.Assembly.Name, found, internals);
                continue;
            }
            if (own.Count == type.DeclaringSyntaxReferences.Length)
            {
                continue;
            }
            string name = MetadataNameOf(type);
            if (!found.TryGetValue(name, out Found? entry))
            {
                found[name] = entry = new Found(compilation.Assembly.Name);
            }
            foreach (SyntaxReference reference in own.OrderBy(r => r.SyntaxTree.FilePath, StringComparer.Ordinal))
            {
                if (!entry.Files.Contains(reference.SyntaxTree.FilePath))
                {
                    entry.Files.Add(reference.SyntaxTree.FilePath);
                }
            }
            (string Path, Place At)? declared = NamePlace(own.OrderBy(r => r.SyntaxTree.FilePath, StringComparer.Ordinal).First(), cancel);
            foreach (ISymbol member in type.GetMembers())
            {
                if (Kind(member) is not { } kind || member.IsImplicitlyDeclared || member.DeclaredAccessibility == Accessibility.Private
                    || (!internals && member.DeclaredAccessibility is Accessibility.Internal or Accessibility.ProtectedAndInternal) || !SymbolNames.IsGenerated(member, solution))
                {
                    continue;
                }
                (string Path, Place At)? at = MakerOf(member, solution, compilation, cancel) is { } maker
                    && maker.DeclaringSyntaxReferences.FirstOrDefault(r => solution.GetDocument(r.SyntaxTree) is { FilePath: { Length: > 0 } } and not SourceGeneratedDocument) is { } made
                    ? NamePlace(made, cancel) : declared;
                if (at is not { } place)
                {
                    continue;
                }
                entry.Add(member, kind, place.Path, place.At);
            }
            foreach ((IPropertySymbol property, ITypeSymbol receiver) in ExtensionProperties(type))
            {
                if (Reached(property, internals) && SymbolNames.IsGenerated(property, solution) && declared is { } place)
                {
                    entry.AddExtension(property, receiver, place.Path, place.At);
                }
            }
        }
    }

    /// <summary>A type generated code alone declares, with every member of it the asking project's code reaches, where that
    /// code reaches the type: neither file-local nor in or of a type of less than internal access, or less than public where
    /// it reaches no internal one (<paramref name="internals"/>).</summary>
    private static void Whole(INamedTypeSymbol type, string assembly, Dictionary<string, Found> found, bool internals)
    {
        string name = MetadataNameOf(type);
        if (type.IsFileLocal || type.IsImplicitlyDeclared || found.ContainsKey(name))
        {
            return;
        }
        for (INamedTypeSymbol? at = type; at is not null; at = at.ContainingType)
        {
            if (!Reached(at, internals))
            {
                return;
            }
        }
        Found entry = found[name] = new Found(assembly);
        entry.Shape = new GeneratedShape(type.ContainingNamespace is { IsGlobalNamespace: false } space ? space.ToDisplayString() : string.Empty, type.MetadataName,
            type.ContainingType is { } outer ? MetadataNameOf(outer) : null,
            type.TypeKind switch
            {
                TypeKind.Struct => "struct",
                TypeKind.Interface => "interface",
                TypeKind.Enum => "enum",
                TypeKind.Delegate => "delegate",
                _ => "class",
            },
            type.BaseType is { } baseType ? TypeOf(baseType) : null, [.. type.Interfaces.Select(TypeOf)], [.. type.GetAttributes().Select(Attribute).OfType<MemberAttribute>()],
            type.IsAbstract && !type.IsStatic, type.IsStatic,
            type.TypeKind == TypeKind.Struct || type.InstanceConstructors.Any(c => c.Parameters.IsEmpty && Reached(c, internals)),
            [.. type.TypeParameters.Select(p => p.Name)]);
        foreach (ISymbol member in type.GetMembers())
        {
            if (Kind(member) is not { } kind || member.IsImplicitlyDeclared || !Reached(member, internals))
            {
                continue;
            }
            entry.Add(member, kind, null, null);
        }
        foreach ((IPropertySymbol property, ITypeSymbol receiver) in ExtensionProperties(type))
        {
            if (Reached(property, internals))
            {
                entry.AddExtension(property, receiver, null, null);
            }
        }
    }

    /// <summary>Whether the asking project's code reaches a symbol by its access alone: public; internal or protected internal
    /// where it reaches the assembly's internal symbols.</summary>
    private static bool Reached(ISymbol symbol, bool internals) =>
        symbol.DeclaredAccessibility is Accessibility.Public || (internals && symbol.DeclaredAccessibility is Accessibility.Internal or Accessibility.ProtectedOrInternal);

    /// <summary>The field or method of a member's own type, declared in its own files and marked with an attribute (what a
    /// generator makes members of), that the member's generated code first names; null where it names none.</summary>
    private static ISymbol? MakerOf(ISymbol member, Solution solution, Compilation compilation, CancellationToken cancel)
    {
        foreach (SyntaxReference reference in member.DeclaringSyntaxReferences)
        {
            SyntaxNode node = reference.GetSyntax(cancel);
            SemanticModel model = compilation.GetSemanticModel(reference.SyntaxTree);
            foreach (SimpleNameSyntax name in node.DescendantNodes(n => n is not AttributeListSyntax).OfType<SimpleNameSyntax>())
            {
                SymbolInfo bound = model.GetSymbolInfo(name, cancel);
                foreach (ISymbol named in bound.Symbol is { } symbol ? [symbol] : bound.CandidateSymbols)
                {
                    ISymbol definition = named.OriginalDefinition;
                    if (definition is IFieldSymbol or IMethodSymbol { MethodKind: MethodKind.Ordinary } or IPropertySymbol
                        && !SymbolEqualityComparer.Default.Equals(definition, member.OriginalDefinition)
                        && SymbolEqualityComparer.Default.Equals(definition.ContainingType, member.ContainingType.OriginalDefinition)
                        && !definition.GetAttributes().IsEmpty && !SymbolNames.IsGenerated(definition, solution))
                    {
                        return definition;
                    }
                }
            }
        }
        return null;
    }

    /// <summary>Where a declaration's name is, in its file.</summary>
    private static (string Path, Place At)? NamePlace(SyntaxReference reference, CancellationToken cancel)
    {
        SyntaxNode node = reference.GetSyntax(cancel);
        SyntaxToken name = DeclaredNames.Of(node) ?? node.GetFirstToken();
        return reference.SyntaxTree.FilePath is { Length: > 0 } path ? (path, PlaceOf(name.GetLocation().GetLineSpan().StartLinePosition)) : null;
    }

    /// <summary>A member's kind as a documentation id names it, for one XAML may name: a property but an indexer, a field, an
    /// ordinary method, an event; null for any other.</summary>
    private static string? Kind(ISymbol member) => member switch
    {
        IPropertySymbol { IsIndexer: false, ExplicitInterfaceImplementations.IsEmpty: true } => "P",
        IFieldSymbol => "F",
        IMethodSymbol { MethodKind: MethodKind.Ordinary, ExplicitInterfaceImplementations.IsEmpty: true } => "M",
        IEventSymbol { ExplicitInterfaceImplementations.IsEmpty: true } => "E",
        _ => null,
    };

    private static ITypeSymbol TypeOfMember(ISymbol member) => member switch
    {
        IPropertySymbol property => property.Type,
        IFieldSymbol field => field.Type,
        IMethodSymbol method => method.ReturnType,
        IEventSymbol @event => @event.Type,
        _ => throw new ArgumentException($"{member.Kind} has no type", nameof(member)),
    };

    /// <summary>Whether the project's own code can set it: a property with a setter it reaches, a field neither read-only nor
    /// constant, an event.</summary>
    private static bool Writable(ISymbol member) => member switch
    {
        IPropertySymbol property => property.SetMethod is { DeclaredAccessibility: not Accessibility.Private },
        IFieldSymbol field => !field.IsReadOnly && !field.IsConst,
        IEventSymbol => true,
        _ => false,
    };

    /// <summary>A type as its metadata names it; one no metadata name holds (a pointer, a function pointer) an object.</summary>
    private static MemberType TypeOf(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => TypeOf(array.ElementType) with { IsArray = true },
        ITypeParameterSymbol parameter => new MemberType(parameter.Name, [], false, true),
        INamedTypeSymbol named => new MemberType(MetadataNameOf(named.OriginalDefinition), [.. named.TypeArguments.Select(TypeOf)], false, false),
        _ => new MemberType("System.Object", [], false, false),
    };

    /// <summary>A named type's metadata name: its namespace's and its own with its arity, a nested one's after its declaring
    /// type's and a '+'.</summary>
    private static string MetadataNameOf(INamedTypeSymbol type)
    {
        if (type.ContainingType is { } outer)
        {
            return $"{MetadataNameOf(outer)}+{type.MetadataName}";
        }
        return type.ContainingNamespace is { IsGlobalNamespace: false } space ? $"{space.ToDisplayString()}.{type.MetadataName}" : type.MetadataName;
    }

    /// <summary>An attribute by its class's metadata name, its constructor's and named arguments as text; none for one whose
    /// class is unknown.</summary>
    private static MemberAttribute? Attribute(AttributeData attribute) => attribute.AttributeClass is { } named
        ? new MemberAttribute(MetadataNameOf(named), [.. attribute.ConstructorArguments.Select(Text)],
            [.. attribute.NamedArguments.Select(argument => new NamedArgument(argument.Key, Text(argument.Value)))])
        : null;

    /// <summary>An attribute's argument as text: a <c>typeof</c> as the type's metadata name; null for one that is not a constant.</summary>
    private static string? Text(TypedConstant argument) => argument switch
    {
        { Kind: TypedConstantKind.Type, Value: INamedTypeSymbol type } => MetadataNameOf(type),
        { Kind: TypedConstantKind.Primitive or TypedConstantKind.Enum, Value: { } value } => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
        _ => null,
    };
}
