using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

/// <summary>A project's types (<see cref="Importables"/>) read for the question a list asks of them before the project has
/// compiled: which namespaces' using the compiler's fix would offer for the name at a caret (<see cref="UsingsAt"/>).</summary>
internal sealed class ImportableNames(Importables found)
{
    public Importables Found { get; } = found;

    private readonly Dictionary<string, List<string>> byName = Named(found);

    private readonly Dictionary<string, HashSet<string>> byNamespace = found.Namespaces!.ToDictionary(n => n.Name, n => n.Types.ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);

    private readonly HashSet<string> nested = [.. found.Nested ?? []];

    private static Dictionary<string, List<string>> Named(Importables found)
    {
        Dictionary<string, List<string>> named = new(StringComparer.Ordinal);
        foreach (ImportableNamespace space in found.Namespaces!.Where(n => n.Name.Length > 0))
        {
            foreach (string type in space.Types)
            {
                (named.TryGetValue(type, out List<string>? holding) ? holding : named[type] = []).Add(space.Name);
            }
        }
        return named;
    }

    /// <summary>The namespaces whose using the compiler's fix would offer for the type a name stands for at
    /// <paramref name="caret"/>, as the server finds a fix for a problem the caret touches: a name in a place only a type
    /// takes that nothing the file or its project imports, declares or aliases names, and no type nested anywhere bears,
    /// which other namespaces hold; none where any of that is unsure.</summary>
    public IReadOnlyList<string> UsingsAt(SyntaxNode root, int caret)
    {
        List<string> found = [];
        foreach (SimpleNameSyntax name in root.FindToken(caret).Parent?.AncestorsAndSelf().OfType<SimpleNameSyntax>().Take(1) ?? [])
        {
            if (name.Span.Start > caret || name.Span.End < caret || !TypeOnly(name, out bool attribute))
            {
                continue;
            }
            string written = name.Identifier.ValueText;
            string meta = name is GenericNameSyntax generic ? $"{written}`{generic.TypeArgumentList.Arguments.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : written;
            string[] candidates = attribute ? [meta + "Attribute", meta] : [meta];
            if (nested.Contains(written) || candidates.Any(c => Visible(root, name, written, c)))
            {
                continue;
            }
            found.AddRange(candidates.SelectMany(c => byName.GetValueOrDefault(c) ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        }
        return found;
    }

    /// <summary>Whether a name stands where only a type can, and as an attribute's name.</summary>
    private static bool TypeOnly(SimpleNameSyntax name, out bool attribute)
    {
        attribute = name.Parent is AttributeSyntax;
        return attribute || (name.Parent is not QualifiedNameSyntax and not AliasQualifiedNameSyntax && SyntaxFacts.IsInTypeOnlyContext(name));
    }

    /// <summary>Whether a name may already stand for a type where it is written, or be sure to bind otherwise: what the
    /// file or the project imports holds it, or an alias, a declaration of the file or a type parameter is named so.</summary>
    private bool Visible(SyntaxNode root, SimpleNameSyntax name, string written, string meta)
    {
        if (Found.Statics && nested.Contains(written))
        {
            return true;
        }
        IEnumerable<string> spaces = [string.Empty, .. Found.Imported ?? []];
        foreach (SyntaxNode around in name.Ancestors())
        {
            SyntaxList<UsingDirectiveSyntax> usings = around switch
            {
                CompilationUnitSyntax unit => unit.Usings,
                BaseNamespaceDeclarationSyntax space => space.Usings,
                _ => default,
            };
            if (usings.Any(u => u.Alias?.Name.Identifier.ValueText == written || u.StaticKeyword.IsKind(SyntaxKind.StaticKeyword)))
            {
                return true;
            }
            spaces = spaces.Concat(usings.Where(u => u.Alias is null && u.NamespaceOrType is NameSyntax).Select(u => Written((NameSyntax)u.NamespaceOrType)));
            if (around is BaseNamespaceDeclarationSyntax declared)
            {
                string space = Written(declared.Name);
                for (int dot = space.Length; dot > 0; dot = space.LastIndexOf('.', dot - 1))
                {
                    spaces = spaces.Append(space[..dot]);
                }
            }
            if (around is TypeDeclarationSyntax or MethodDeclarationSyntax or DelegateDeclarationSyntax or LocalFunctionStatementSyntax
                && around.ChildNodes().OfType<TypeParameterListSyntax>().Any(list => list.Parameters.Any(p => p.Identifier.ValueText == written)))
            {
                return true;
            }
        }
        return (Found.Aliased ?? []).Contains(written)
            || root.DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Any(t => t.Identifier.ValueText == written)
            || root.DescendantNodes().OfType<DelegateDeclarationSyntax>().Any(d => d.Identifier.ValueText == written)
            || spaces.Any(s => byNamespace.TryGetValue(s, out HashSet<string>? types) && types.Contains(meta));
    }

    /// <summary>A namespace's name as written, without <c>global::</c> or white space.</summary>
    private static string Written(NameSyntax name) => name switch
    {
        AliasQualifiedNameSyntax qualified => Written(qualified.Name),
        QualifiedNameSyntax dotted => $"{Written(dotted.Left)}.{Written(dotted.Right)}",
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => name.ToString(),
    };
}
