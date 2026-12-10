using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Passenger.Xaml.Dialects;

/// <summary>What MAUI's source generator asks of the C# a page's expression stands in, to tell a type named by a XAML prefix
/// (<c>local:Helper</c>) from a prefix C# reads as something else: whether a name is a member the code reaches, and whether
/// one is a namespace or type it reaches by name, each asked as the generator asks it of the page's project, the class the
/// page makes and its <c>x:DataType</c>. What the expression declares itself (a lambda's parameter) is not asked.</summary>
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
        for (ITypeSymbol? enclosing = root; enclosing is not null; enclosing = enclosing.ContainingType)
        {
            for (ITypeSymbol? type = enclosing; type is not null; type = type.BaseType)
            {
                if (type.GetTypeMembers(name).Any(nested => compilation.IsSymbolAccessibleWithin(nested, root!)))
                {
                    return true;
                }
            }
        }
        for (INamespaceSymbol? space = root?.ContainingNamespace; space is { IsGlobalNamespace: false }; space = space.ContainingNamespace)
        {
            if (space.GetMembers(name).Any())
            {
                return true;
            }
        }
        if (compilation.GlobalNamespace.GetMembers(name).Any()
            || (compilation is CSharpCompilation csharp && csharp.Options.Usings.Any(u => Namespace(u)?.GetMembers(name).Any() == true)))
        {
            return true;
        }
        return GlobalUsings().Any(u => u.Alias is not null ? u.Alias == name
            : u.Static ? u.Target is INamedTypeSymbol type && HasStatic(type, name, nested: true, methods: true, null)
            : (u.Target as INamespaceSymbol ?? Namespace(u.Written))?.GetMembers(name).Any() == true);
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
                if (directive.Alias is { } alias)
                {
                    found.Add(new GlobalUsing(alias.Name.Identifier.ValueText, false, null, string.Empty));
                    continue;
                }
                if (directive.NamespaceOrType is { } named)
                {
                    model ??= compilation.GetSemanticModel(tree);
                    found.Add(new GlobalUsing(null, !directive.StaticKeyword.IsKind(SyntaxKind.None), model.GetSymbolInfo(named).Symbol, named.ToString()));
                }
            }
        }
        return found;
    }

    /// <summary>A global using: its alias, or whether it imports a type's static members, what it names and how it is written.</summary>
    private sealed record GlobalUsing(string? Alias, bool Static, ISymbol? Target, string Written);
}
