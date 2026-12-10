using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Xaml.Dialects;

/// <summary>What MAUI's source generator asks of the C# a page's expression stands in, to tell a type named by a XAML prefix
/// (<c>local:Helper</c>) from a prefix C# reads as something else: whether a name is a member the code reaches or a
/// namespace or type it reaches by name, which type a prefixed name resolves to, whether the call an argument stands in
/// has a parameter of a prefix's name, and whether a member chain steps from a type; each asked as the generator asks it
/// of the page's project, the class the page makes and its <c>x:DataType</c>. What the expression declares itself is
/// <see cref="MauiExpressionNames"/>'s.</summary>
public sealed class MauiExpressionScope(Compilation compilation, ITypeSymbol? root, ITypeSymbol? data)
{
    /// <summary>Each compilation's global usings, read once.</summary>
    private static readonly ConditionalWeakTable<Compilation, IReadOnlyList<GlobalUsing>> Usings = [];

    /// <summary>Whether a name is a field or property, or with <paramref name="methods"/> a method, of the data type or the
    /// page, a static one of a class the page is nested in, or of a type a global using static imports.</summary>
    public bool HasMember(string name, bool methods)
    {
        if (HasMember(data, name, methods) || HasMember(root, name, methods))
        {
            return true;
        }
        for (INamedTypeSymbol? enclosing = root?.ContainingType; enclosing is not null; enclosing = enclosing.ContainingType)
        {
            if (HasStatic(enclosing, name, nested: false, methods, root))
            {
                return true;
            }
        }
        return GlobalUsings().Any(u => u is { Static: true, Target: INamedTypeSymbol type } && HasStatic(type, name, nested: false, methods, null));
    }

    /// <summary>Whether a name is a type nested in the page, its bases or a class it is nested in, that the page may reach;
    /// a namespace or type of a namespace the page is in, of the global namespace, or of one a global using imports; a
    /// static member or nested type of a type a global using static imports; or a global using's alias.</summary>
    public bool HasNamespaceOrType(string name)
    {
        if (NestedTypes(name, -1, null))
        {
            return true;
        }
        for (INamespaceSymbol? space = root?.ContainingNamespace; space is { IsGlobalNamespace: false }; space = space.ContainingNamespace)
        {
            if (space.GetMembers(name).Any())
            {
                return true;
            }
        }
        if (compilation.GlobalNamespace.GetMembers(name).Any() || OptionUsings().Any(u => u.GetMembers(name).Any()))
        {
            return true;
        }
        return GlobalUsings().Any(u => u.Alias is not null ? u.Alias == name
            : u.Static ? u.Target is INamedTypeSymbol type && HasStatic(type, name, nested: true, methods: true, null)
            : (u.Target as INamespaceSymbol ?? Namespace(u.Written))?.GetMembers(name).Any() == true);
    }

    /// <summary>Whether a type nested in the page, its bases or a class it is nested in, of a name and, but at -1, an arity,
    /// is one the page may reach, each added to <paramref name="found"/> where it is given (those of the first of a class's
    /// bases that has any), else the first said at once.</summary>
    private bool NestedTypes(string name, int arity, List<(ITypeSymbol Type, bool IsType)>? found)
    {
        int before = found?.Count ?? 0;
        for (ITypeSymbol? enclosing = root; enclosing is not null; enclosing = enclosing.ContainingType)
        {
            for (ITypeSymbol? type = enclosing; type is not null; type = type.BaseType)
            {
                bool here = false;
                foreach (INamedTypeSymbol nested in type.GetTypeMembers(name))
                {
                    if ((arity >= 0 && nested.Arity != arity) || !compilation.IsSymbolAccessibleWithin(nested, root!))
                    {
                        continue;
                    }
                    if (found is null)
                    {
                        return true;
                    }
                    found.Add((nested, true));
                    here = true;
                }
                if (here)
                {
                    break;
                }
            }
            if (found is not null && found.Count > before)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a type, its bases or (an interface) the interfaces it extends have a property or field, or with
    /// <paramref name="methods"/> a method, of a name, as MAUI's generator asks of the data type and the page.</summary>
    public static bool HasMember(ITypeSymbol? type, string name, bool methods)
    {
        for (ITypeSymbol? at = type; at is not null; at = at.BaseType)
        {
            if (at.GetMembers(name).Any(m => Named(m, methods)))
            {
                return true;
            }
        }
        return type is { TypeKind: TypeKind.Interface } && type.AllInterfaces.Any(i => i.GetMembers(name).Any(m => Named(m, methods)));
    }

    private static bool Named(ISymbol member, bool methods) => member is IPropertySymbol or IFieldSymbol || (methods && member is IMethodSymbol);

    /// <summary>Whether a type or its bases have a static member of a name (with <paramref name="methods"/> a method too), or
    /// with <paramref name="nested"/> a nested type, one <paramref name="within"/> may reach where it is given.</summary>
    private bool HasStatic(INamedTypeSymbol type, string name, bool nested, bool methods, ITypeSymbol? within)
    {
        for (INamedTypeSymbol? at = type; at is not null; at = at.BaseType)
        {
            if (at.GetMembers(name).Any(m => ((m.IsStatic && m is not ITypeSymbol && (methods || m is not IMethodSymbol)) || (nested && m is ITypeSymbol))
                && (within is null || compilation.IsSymbolAccessibleWithin(m, within))))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The namespace a using names, by its parts from the global namespace; null where none is.</summary>
    private INamespaceSymbol? Namespace(string written)
    {
        string name = written.Trim();
        if (name.StartsWith("global::", StringComparison.Ordinal))
        {
            name = name["global::".Length..];
        }
        INamespaceSymbol? at = name.Length == 0 ? null : compilation.GlobalNamespace;
        foreach (string part in name.Split('.'))
        {
            at = part.Trim() is { Length: > 0 } segment ? at?.GetMembers(segment).OfType<INamespaceSymbol>().FirstOrDefault() : null;
        }
        return at;
    }

    private IReadOnlyList<GlobalUsing> GlobalUsings() => Usings.GetValue(compilation, Read);

    /// <summary>The namespaces the compilation's options import.</summary>
    private IEnumerable<INamespaceSymbol> OptionUsings() =>
        compilation is CSharpCompilation csharp ? csharp.Options.Usings.Select(Namespace).OfType<INamespaceSymbol>() : [];

    /// <summary>A compilation's global usings, each with what it names.</summary>
    private static IReadOnlyList<GlobalUsing> Read(Compilation compilation)
    {
        List<GlobalUsing> found = [];
        foreach (SyntaxTree tree in compilation.SyntaxTrees)
        {
            if (tree.GetRoot() is not CompilationUnitSyntax unit)
            {
                continue;
            }
            SemanticModel? model = null;
            foreach (UsingDirectiveSyntax directive in unit.Usings)
            {
                if (directive.GlobalKeyword.IsKind(SyntaxKind.None))
                {
                    continue;
                }
                if (directive.NamespaceOrType is { } named)
                {
                    model ??= compilation.GetSemanticModel(tree);
                    found.Add(new GlobalUsing(directive.Alias?.Name.Identifier.ValueText, !directive.StaticKeyword.IsKind(SyntaxKind.None),
                        model.GetSymbolInfo(named).Symbol, named.ToString()));
                }
                else if (directive.Alias is { } alias)
                {
                    found.Add(new GlobalUsing(alias.Name.Identifier.ValueText, false, null, string.Empty));
                }
            }
        }
        return found;
    }

    /// <summary>The type a C# name written for a prefixed type names (<c>global::App.Outer.Inner</c>), its namespaces then its
    /// types read in turn; null for one the compilation lacks.</summary>
    public ITypeSymbol? TypeNamed(string written)
    {
        string name = written.StartsWith("global::", StringComparison.Ordinal) ? written["global::".Length..] : written;
        INamespaceOrTypeSymbol? at = compilation.GlobalNamespace;
        foreach (string part in name.Split('.'))
        {
            at = at switch
            {
                INamespaceSymbol space => (INamespaceOrTypeSymbol?)space.GetTypeMembers(part).FirstOrDefault() ?? space.GetNamespaceMembers().FirstOrDefault(n => n.Name == part),
                ITypeSymbol type => type.GetTypeMembers(part).FirstOrDefault(),
                _ => null,
            };
        }
        return at as ITypeSymbol;
    }

    /// <summary>Whether the call, constructor or indexer an argument list opened at <paramref name="open"/> belongs to has a
    /// parameter of a name, its target read from the text before it and stepped through the page's names; and whether that
    /// target was found to take arguments at all (<paramref name="resolved"/>).</summary>
    internal bool TakesParameter(string code, int open, bool indexer, string parameter, IReadOnlyList<MauiLiteral> literals,
        IReadOnlyDictionary<string, string> types, out bool resolved)
    {
        resolved = false;
        if (MauiCallText.CalledOn(code, open, !indexer, literals) is not (string chain, bool created))
        {
            return false;
        }
        if (indexer || created)
        {
            if (chain == "new" && !indexer)
            {
                return false;
            }
            IEnumerable<ImmutableArray<IParameterSymbol>> lists = indexer
                ? Targets(chain, types).SelectMany(t => AllMembers(t, null)).OfType<IPropertySymbol>().Where(p => p.IsIndexer).Select(p => p.Parameters)
                : Targets(chain, types).OfType<INamedTypeSymbol>().SelectMany(t => t.InstanceConstructors).Select(c => c.Parameters);
            bool any = false;
            foreach (ImmutableArray<IParameterSymbol> list in lists)
            {
                any = true;
                if (list.Any(p => p.Name == parameter))
                {
                    resolved = true;
                    return true;
                }
            }
            resolved = any;
            return false;
        }
        int dot = MauiCallText.LastDot(chain);
        if (dot < 0)
        {
            (string alone, int arity, _) = MauiCallText.Part(chain);
            return !chain.Contains(':', StringComparison.Ordinal) && alone.Length > 0
                && (Callable(data, alone, arity, parameter, ref resolved) | Callable(root, alone, arity, parameter, ref resolved));
        }
        (string method, int methodArity, _) = MauiCallText.Part(chain[(dot + 1)..]);
        if (dot == 0 || method.Length == 0)
        {
            return false;
        }
        foreach (ITypeSymbol type in Targets(chain[..dot], types))
        {
            if (Callable(type, method, methodArity, parameter, ref resolved))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a type has a method, or a property or field of a delegate, of a name callable with an arity, with a
    /// parameter of a name; <paramref name="found"/> set where it has one callable at all.</summary>
    private static bool Callable(ITypeSymbol? type, string name, int arity, string parameter, ref bool found)
    {
        if (type is null)
        {
            return false;
        }
        foreach (IMethodSymbol method in AllMembers(type, name).OfType<IMethodSymbol>().Where(m => Invocable(m, arity)))
        {
            found = true;
            if (method.Parameters.Any(p => p.Name == parameter))
            {
                return true;
            }
        }
        if (arity > 0)
        {
            return false;
        }
        foreach (ISymbol member in AllMembers(type, name).OfType<IPropertySymbol>().Concat<ISymbol>(AllMembers(type, name).OfType<IFieldSymbol>()))
        {
            if ((member is IPropertySymbol property ? property.Type : ((IFieldSymbol)member).Type) is INamedTypeSymbol { DelegateInvokeMethod: { } invoke })
            {
                found = true;
                if (invoke.Parameters.Any(p => p.Name == parameter))
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>The types a chain a call is made on stands for (<c>Owner.Items</c>, <c>local:Helper</c>, <c>Make()</c>): from a
    /// prefixed type, from the data type's and the page's members, then as a namespace's type from the page's or the data
    /// type's namespace, else from the global namespace.</summary>
    private List<ITypeSymbol> Targets(string chain, IReadOnlyDictionary<string, string> types)
    {
        bool global = chain.StartsWith("global::", StringComparison.Ordinal);
        List<string> parts = MauiCallText.Parts(global ? chain["global::".Length..] : chain);
        if (chain.Length == 0 || parts.Any(p => p.Length == 0))
        {
            return [];
        }
        int colon = parts[0].IndexOf(':', StringComparison.Ordinal);
        if (!global && colon > 0 && (colon + 1 >= parts[0].Length || parts[0][colon + 1] != ':'))
        {
            (string name, _, List<string> suffixes) = MauiCallText.Part(parts[0][(colon + 1)..]);
            if (name.Length == 0 || !types.TryGetValue(parts[0][..colon] + ":" + name, out string? written) || TypeNamed(written) is not { } prefixed)
            {
                return [];
            }
            return Stepped(suffixes.Count == 0 ? [prefixed] : Suffixed([prefixed], suffixes, true), parts, 1);
        }
        bool plain = parts.All(p => MauiCallText.Part(p).Suffixes.Count == 0);
        if (!global)
        {
            if (FromRoots(parts) is { Count: > 0 } members)
            {
                return members;
            }
            if (plain && (Walk(root?.ContainingNamespace, parts) ?? Walk(data?.ContainingNamespace, parts)) is { } named)
            {
                return [named];
            }
            if (!plain && NamespaceThenMembers(parts, root?.ContainingNamespace) is { } called)
            {
                return called;
            }
        }
        return plain ? Walk(compilation.GlobalNamespace, parts) is { } globally ? [globally] : []
            : NamespaceThenMembers(parts, compilation.GlobalNamespace) ?? [];
    }

    /// <summary>Whether a prefixed type's chain (<c>local:Helper.Seven</c>, from <paramref name="typeStart"/>) is better read
    /// as the type than as the expression's own name of the type's name: the type steps through the chain's members and
    /// the name, as the code reaches it, does not.</summary>
    internal bool PrefersPrefixedType(string code, SyntaxNode syntax, int at, int typeStart, IReadOnlyList<MauiLiteral> literals, ITypeSymbol prefixed)
    {
        List<string> chain = MauiCallText.AccessChain(code, typeStart, literals);
        if (chain.Count < 2)
        {
            return false;
        }
        (string name, int arity, List<string> suffixes) = MauiCallText.Part(chain[0]);
        return suffixes.Count == 0 && (arity == 0 || prefixed is not INamedTypeSymbol named || named.Arity == arity)
            && StepsChain([(prefixed, true)], chain, 1)
            && !NameStepsChain(syntax, at, name, arity, suffixes, chain);
    }

    /// <summary>Whether a chain's first name, as the code reaches it, steps through the rest: the expression's own name, the
    /// data type's, the page's or a class around it's member, else (where none of those has it) a global using's static,
    /// alias or namespace, or a namespace's type or namespace the page sees.</summary>
    private bool NameStepsChain(SyntaxNode syntax, int at, string name, int arity, List<string> suffixes, List<string> chain)
    {
        if (MauiExpressionNames.Declares(syntax, at, name))
        {
            return true;
        }
        List<(ITypeSymbol Type, bool IsType)> members = [];
        bool shadowed = false;
        if (data is not null && HasMember(data, name, methods: true))
        {
            shadowed = true;
            RootReceivers(data, name, arity, suffixes, instance: true, staticOnly: false, members);
        }
        if (root is not null)
        {
            if (HasMember(root, name, methods: true) || NestedTypes(name, arity, members))
            {
                shadowed = true;
            }
            RootReceivers(root, name, arity, suffixes, instance: false, staticOnly: false, members);
            for (INamedTypeSymbol? enclosing = root.ContainingType; enclosing is not null; enclosing = enclosing.ContainingType)
            {
                if (HasStatic(enclosing, name, nested: false, methods: true, root))
                {
                    shadowed = true;
                    RootReceivers(enclosing, name, arity, suffixes, instance: false, staticOnly: true, members);
                }
            }
        }
        bool stepped = members.Count > 0 && StepsChain(members, chain, 1);
        if (stepped || shadowed)
        {
            return stepped;
        }
        List<(ITypeSymbol Type, bool IsType)> imported = [];
        foreach (GlobalUsing used in GlobalUsings())
        {
            if (used.Static)
            {
                if (used.Target is INamedTypeSymbol type)
                {
                    for (INamedTypeSymbol? based = type; based is not null && suffixes.Count == 0; based = based.BaseType)
                    {
                        imported.AddRange(based.GetTypeMembers(name, arity).Where(t => root is null || compilation.IsSymbolAccessibleWithin(t, root)).Select(t => ((ITypeSymbol)t, true)));
                    }
                    RootReceivers(type, name, arity, suffixes, instance: false, staticOnly: true, imported);
                }
                continue;
            }
            if (used.Alias == name && suffixes.Count == 0)
            {
                if (used.Target is ITypeSymbol aliased && (arity == 0 || (aliased is INamedTypeSymbol named && named.Arity == arity)))
                {
                    imported.Add((aliased, true));
                }
                else if (used.Target is INamespaceSymbol space && arity == 0 && StepsFromNamespace(space, chain, 1))
                {
                    return true;
                }
            }
        }
        if (suffixes.Count == 0)
        {
            foreach (INamespaceSymbol space in ImportedNamespaces())
            {
                imported.AddRange(space.GetTypeMembers(name, arity).Select(t => ((ITypeSymbol)t, true)));
                if (arity == 0 && space.GetNamespaceMembers().FirstOrDefault(n => n.Name == name) is { } inner && StepsFromNamespace(inner, chain, 1))
                {
                    return true;
                }
            }
        }
        return imported.Count > 0 && StepsChain(imported, chain, 1);
    }

    /// <summary>What a type's member of a name gives the chain's first part as it is written (a call's return types, a
    /// property's or field's), read from an instance or the type, its statics alone where <paramref name="staticOnly"/>.</summary>
    private void RootReceivers(ITypeSymbol type, string name, int arity, List<string> suffixes, bool instance, bool staticOnly,
        List<(ITypeSymbol Type, bool IsType)> found)
    {
        if (suffixes.Count > 0 && suffixes[0] == "()")
        {
            List<ITypeSymbol> returned = [.. AllMembers(type, name).OfType<IMethodSymbol>()
                .Where(m => !(staticOnly && !m.IsStatic) && !(instance && m.IsStatic) && Invocable(m, arity) && (root is null || compilation.IsSymbolAccessibleWithin(m, root)) && !m.ReturnsVoid)
                .Select(m => m.ReturnType)];
            if (arity == 0)
            {
                returned.AddRange(Delegated(Values(type, name, !instance, !staticOnly)));
            }
            found.AddRange(Suffixed(returned, suffixes.Count > 1 ? suffixes.GetRange(1, suffixes.Count - 1) : [], false).Select(t => (t, false)));
        }
        else if (arity == 0)
        {
            List<ITypeSymbol> values = Values(type, name, !instance, !staticOnly);
            found.AddRange((suffixes.Count == 0 ? Distinct(values) : Suffixed(values, suffixes, false)).Select(t => (t, false)));
        }
    }

    /// <summary>The types of a type's properties and fields of a name the page may reach, static ones where
    /// <paramref name="statics"/>, instance ones where <paramref name="instances"/>.</summary>
    private List<ITypeSymbol> Values(ITypeSymbol type, string name, bool statics, bool instances) =>
        [.. AllMembers(type, name).Where(m => m is IPropertySymbol or IFieldSymbol && (m.IsStatic ? statics : instances) && (root is null || compilation.IsSymbolAccessibleWithin(m, root)))
            .Select(m => m is IPropertySymbol property ? property.Type : ((IFieldSymbol)m).Type)];

    /// <summary>The return types of the delegates among types, but void's.</summary>
    private static IEnumerable<ITypeSymbol> Delegated(IEnumerable<ITypeSymbol> types) =>
        types.Select(t => t is INamedTypeSymbol { DelegateInvokeMethod: { ReturnsVoid: false, ReturnType: { } returned } } ? returned : null).OfType<ITypeSymbol>();

    /// <summary>Whether a chain read on from a namespace reaches a type and steps through the members after it.</summary>
    private bool StepsFromNamespace(INamespaceSymbol? space, List<string> chain, int from)
    {
        for (int i = from; space is not null && i < chain.Count; i++)
        {
            (string name, int arity, List<string> suffixes) = MauiCallText.Part(chain[i]);
            if (name.Length == 0)
            {
                return false;
            }
            if (space.GetTypeMembers(name, arity).FirstOrDefault() is { } type)
            {
                return suffixes.Count == 0 && i < chain.Count - 1 && StepsChain([(type, true)], chain, i + 1);
            }
            if (arity > 0 || suffixes.Count > 0)
            {
                return false;
            }
            space = space.GetNamespaceMembers().FirstOrDefault(n => n.Name == name);
        }
        return false;
    }

    /// <summary>Whether receivers (types, or values of types) step through a chain's parts from one on, its last a member or
    /// a method called for nothing.</summary>
    private bool StepsChain(List<(ITypeSymbol Type, bool IsType)> receivers, List<string> chain, int from)
    {
        for (int i = from; i < chain.Count; i++)
        {
            if (receivers.Count == 0)
            {
                return false;
            }
            bool last = i == chain.Count - 1;
            receivers = Step(receivers, chain[i], last, out bool ends);
            if (last)
            {
                return receivers.Count > 0 || ends;
            }
        }
        return receivers.Count > 0;
    }

    /// <summary>Receivers stepped through one chain part: a call's return types (an extension method's on a value with none
    /// of its own), a type's nested types, a member's types; <paramref name="ends"/> where the last part is a method it may
    /// call for nothing.</summary>
    private List<(ITypeSymbol Type, bool IsType)> Step(List<(ITypeSymbol Type, bool IsType)> receivers, string part, bool last, out bool ends)
    {
        ends = false;
        (string name, int arity, List<string> suffixes) = MauiCallText.Part(part);
        List<(ITypeSymbol Type, bool IsType)> next = [];
        if (name.Length == 0)
        {
            return next;
        }
        void Add(ITypeSymbol type, bool isType)
        {
            if (!next.Any(n => n.IsType == isType && SymbolEqualityComparer.Default.Equals(n.Type, type)))
            {
                next.Add((type, isType));
            }
        }
        foreach ((ITypeSymbol type, bool isType) in receivers)
        {
            if (type.TypeKind == TypeKind.Dynamic)
            {
                Add(type, false);
                continue;
            }
            if (suffixes.Count > 0 && suffixes[0] == "()")
            {
                List<ITypeSymbol> returned = [];
                foreach (IMethodSymbol method in AllMembers(type, name).OfType<IMethodSymbol>()
                    .Where(m => m.IsStatic == isType && Invocable(m, arity) && (root is null || compilation.IsSymbolAccessibleWithin(m, root))))
                {
                    if (!method.ReturnsVoid)
                    {
                        returned.Add(method.ReturnType);
                    }
                    else if (suffixes.Count == 1 && last)
                    {
                        ends = true;
                    }
                }
                if (arity == 0)
                {
                    returned.AddRange(Delegated(Values(type, name, isType, !isType)));
                }
                if (!isType && returned.Count == 0 && !ends)
                {
                    Extended(type, name, arity, returned, ref ends, suffixes.Count == 1 && last);
                }
                foreach (ITypeSymbol stepped in Suffixed(returned, suffixes.GetRange(1, suffixes.Count - 1), false))
                {
                    Add(stepped, false);
                }
                continue;
            }
            for (ITypeSymbol? at = type; isType && suffixes.Count == 0 && at is not null; at = at.BaseType)
            {
                foreach (INamedTypeSymbol nested in at.GetTypeMembers(name, arity).Where(n => root is null || compilation.IsSymbolAccessibleWithin(n, root)))
                {
                    Add(nested, true);
                }
            }
            if (arity == 0)
            {
                List<ITypeSymbol> values = Values(type, name, isType, !isType);
                foreach (ITypeSymbol value in suffixes.Count == 0 ? Distinct(values) : Suffixed(values, suffixes, false))
                {
                    Add(value, false);
                }
            }
            if (last && suffixes.Count == 0 && next.Count == 0
                && AllMembers(type, name).OfType<IMethodSymbol>().Any(m => m.IsStatic == isType && Invocable(m, arity) && (root is null || compilation.IsSymbolAccessibleWithin(m, root))))
            {
                ends = true;
            }
        }
        return next;
    }

    /// <summary>The return types of the extension methods of a name the page's namespaces bring for a receiver's type.</summary>
    private void Extended(ITypeSymbol receiver, string name, int arity, List<ITypeSymbol> returned, ref bool ends, bool mayEnd)
    {
        foreach (INamespaceSymbol space in ImportedNamespaces())
        {
            foreach (INamedTypeSymbol type in space.GetTypeMembers().Where(t => t.MightContainExtensionMethods && (root is null || compilation.IsSymbolAccessibleWithin(t, root))))
            {
                foreach (IMethodSymbol method in type.GetMembers(name).OfType<IMethodSymbol>().Where(m => m.IsExtensionMethod))
                {
                    if (method.ReduceExtensionMethod(receiver) is not { } reduced || !Invocable(reduced, arity))
                    {
                        continue;
                    }
                    if (!reduced.ReturnsVoid)
                    {
                        returned.Add(reduced.ReturnType);
                    }
                    else if (mayEnd)
                    {
                        ends = true;
                    }
                }
            }
        }
    }

    /// <summary>The namespaces the page sees: those it is in, the global namespace, the options' and each global using's.</summary>
    private IEnumerable<INamespaceSymbol> ImportedNamespaces()
    {
        for (INamespaceSymbol? space = root?.ContainingNamespace; space is { IsGlobalNamespace: false }; space = space.ContainingNamespace)
        {
            yield return space;
        }
        yield return compilation.GlobalNamespace;
        foreach (INamespaceSymbol space in OptionUsings())
        {
            yield return space;
        }
        foreach (GlobalUsing used in GlobalUsings().Where(u => !u.Static && u.Alias is null))
        {
            if ((used.Target as INamespaceSymbol ?? Namespace(used.Written)) is { } space)
            {
                yield return space;
            }
        }
    }

    /// <summary>Types stepped through a chain's parts from one on.</summary>
    private static List<ITypeSymbol> Stepped(List<ITypeSymbol> types, List<string> parts, int from)
    {
        for (int i = from; i < parts.Count && types.Count > 0; i++)
        {
            types = StepOnTypes(types, parts[i]);
        }
        return types;
    }

    /// <summary>A chain's types from the page (<c>this</c>) or from the data type's and the page's members.</summary>
    private List<ITypeSymbol> FromRoots(List<string> parts)
    {
        (string first, int arity, List<string> suffixes) = MauiCallText.Part(parts[0]);
        List<ITypeSymbol> types = [];
        if (arity == 0 && first == "this")
        {
            if (root is null)
            {
                return [];
            }
            types = suffixes.Count == 0 ? [root] : Suffixed([root], suffixes, false);
        }
        else
        {
            if (data is not null)
            {
                types.AddRange(StepOnTypes([data], parts[0]));
            }
            if (root is not null && !SymbolEqualityComparer.Default.Equals(root, data))
            {
                types.AddRange(StepOnTypes([root], parts[0]));
            }
        }
        return Stepped(types, parts, 1);
    }

    /// <summary>A chain read as namespaces down to a type, then that type's calls and members; null where it reads none.</summary>
    private static List<ITypeSymbol>? NamespaceThenMembers(List<string> parts, INamespaceSymbol? start)
    {
        for (int i = 0; start is not null && i < parts.Count; i++)
        {
            (string name, int arity, List<string> suffixes) = MauiCallText.Part(parts[i]);
            if (name.Length == 0)
            {
                return null;
            }
            if (start.GetTypeMembers(name, arity).FirstOrDefault() is { } type)
            {
                List<ITypeSymbol> found = Stepped(suffixes.Count == 0 ? [type] : Suffixed([type], suffixes, true), parts, i + 1);
                return found.Count > 0 ? found : null;
            }
            if (arity > 0 || suffixes.Count > 0)
            {
                return null;
            }
            start = start.GetNamespaceMembers().FirstOrDefault(n => n.Name == name);
        }
        return null;
    }

    /// <summary>A chain read as namespaces then types and their members from a namespace; null where it reads none.</summary>
    private static ITypeSymbol? Walk(INamespaceSymbol? start, List<string> parts)
    {
        ITypeSymbol? type = null;
        foreach (string part in parts)
        {
            (string name, int arity, _) = MauiCallText.Part(part);
            if (name.Length == 0)
            {
                return null;
            }
            if (type is { } stepping)
            {
                type = Member(stepping, name, arity);
            }
            else if (start is { } space)
            {
                type = space.GetTypeMembers(name, arity).FirstOrDefault();
                start = type is null && arity == 0 ? space.GetNamespaceMembers().FirstOrDefault(n => n.Name == name) : start;
                if (type is null && (arity > 0 || start is null))
                {
                    return null;
                }
                continue;
            }
            if (type is null)
            {
                return null;
            }
        }
        return type;
    }

    /// <summary>A type's nested type of a name and arity, else (with none) its property's or field's type; null for none.</summary>
    private static ITypeSymbol? Member(ITypeSymbol type, string name, int arity)
    {
        for (ITypeSymbol? at = type; at is not null; at = at.BaseType)
        {
            if (at.GetTypeMembers(name, arity).FirstOrDefault() is { } nested)
            {
                return nested;
            }
        }
        return arity > 0 ? null
            : AllMembers(type, name).OfType<IPropertySymbol>().FirstOrDefault()?.Type ?? AllMembers(type, name).OfType<IFieldSymbol>().FirstOrDefault()?.Type;
    }

    /// <summary>Types stepped through one chain part: a call's return types, else a member's types, then its calls and indexers.</summary>
    private static List<ITypeSymbol> StepOnTypes(List<ITypeSymbol> types, string part)
    {
        (string name, int arity, List<string> suffixes) = MauiCallText.Part(part);
        if (name.Length == 0)
        {
            return [];
        }
        if (suffixes.Count > 0 && suffixes[0] == "()")
        {
            List<ITypeSymbol> returned = [];
            foreach (ITypeSymbol type in types)
            {
                returned.AddRange(AllMembers(type, name).OfType<IMethodSymbol>().Where(m => Invocable(m, arity) && !m.ReturnsVoid).Select(m => m.ReturnType));
                if (arity == 0 && Member(type, name, 0) is INamedTypeSymbol { DelegateInvokeMethod: { ReturnsVoid: false, ReturnType: { } delegated } })
                {
                    returned.Add(delegated);
                }
            }
            return suffixes.Count == 1 ? Distinct(returned) : Suffixed(returned, suffixes.GetRange(1, suffixes.Count - 1), false);
        }
        List<ITypeSymbol> members = [.. types.Select(t => Member(t, name, arity)).OfType<ITypeSymbol>()];
        return suffixes.Count == 0 ? Distinct(members) : Suffixed(members, suffixes, false);
    }

    /// <summary>Types taken through calls (a delegate's return type) and indexers (an array's element, an indexer's type) in
    /// turn; a constructor's or static root's first call keeping its type.</summary>
    private static List<ITypeSymbol> Suffixed(List<ITypeSymbol> types, List<string> suffixes, bool constructed)
    {
        List<ITypeSymbol> current = Distinct(types);
        for (int i = 0; i < suffixes.Count && current.Count > 0; i++)
        {
            if (suffixes[i] == "()" && i == 0 && constructed)
            {
                continue;
            }
            current = Distinct(suffixes[i] == "()"
                ? [.. current.Select(t => t is INamedTypeSymbol { DelegateInvokeMethod: { ReturnsVoid: false, ReturnType: { } returned } } ? returned : null).OfType<ITypeSymbol>()]
                : [.. current.SelectMany(t => t is IArrayTypeSymbol array ? new[] { array.ElementType }
                    : AllMembers(t, null).OfType<IPropertySymbol>().Where(p => p.IsIndexer).Select(p => p.Type))]);
        }
        return current;
    }

    /// <summary>Whether a method may be called with as many generic arguments as given, or with none every one inferred from
    /// its parameters.</summary>
    private static bool Invocable(IMethodSymbol method, int arity) =>
        arity > 0 ? method.Arity == arity : method.TypeParameters.All(t => method.Parameters.Any(p => Holds(p.Type, t)));

    /// <summary>Whether a type is or holds a type parameter.</summary>
    private static bool Holds(ITypeSymbol type, ITypeParameterSymbol parameter) => SymbolEqualityComparer.Default.Equals(type, parameter) || type switch
    {
        INamedTypeSymbol named => named.TypeArguments.Any(a => Holds(a, parameter)) || (named.ContainingType is { } containing && Holds(containing, parameter)),
        IArrayTypeSymbol array => Holds(array.ElementType, parameter),
        IPointerTypeSymbol pointer => Holds(pointer.PointedAtType, parameter),
        IFunctionPointerTypeSymbol function => Holds(function.Signature.ReturnType, parameter) || function.Signature.Parameters.Any(p => Holds(p.Type, parameter)),
        _ => false,
    };

    private static List<ITypeSymbol> Distinct(IEnumerable<ITypeSymbol> types) => [.. types.Distinct<ITypeSymbol>(SymbolEqualityComparer.Default)];

    /// <summary>A type's members of a name (every one for none): its own, its bases', then its interfaces'.</summary>
    private static IEnumerable<ISymbol> AllMembers(ITypeSymbol type, string? name)
    {
        for (ITypeSymbol? at = type; at is not null; at = at.BaseType)
        {
            foreach (ISymbol member in name is null ? at.GetMembers() : at.GetMembers(name))
            {
                yield return member;
            }
        }
        foreach (INamedTypeSymbol face in type.AllInterfaces)
        {
            foreach (ISymbol member in name is null ? face.GetMembers() : face.GetMembers(name))
            {
                yield return member;
            }
        }
    }

    /// <summary>A global using: its alias, or whether it imports a type's static members, what it names and how it is written.</summary>
    private sealed record GlobalUsing(string? Alias, bool Static, ISymbol? Target, string Written);
}
