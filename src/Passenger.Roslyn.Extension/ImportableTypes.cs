using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;

namespace Passenger.Roslyn.Extension;

/// <summary>The types a document's project can name (<see cref="Importables"/>), read from its compilation once the
/// person's questions under way are answered: what the window keeps between sessions to offer a missing type's using
/// before the project has compiled.</summary>
public sealed class ImportableTypes : IExtensionDocumentMessageHandler<ImportablesAsked, Importables>
{
    /// <summary>The version of each project's declarations its types were last given at.</summary>
    private static readonly ConcurrentDictionary<ProjectId, VersionStamp> Given = new();

    public async Task<Importables> ExecuteAsync(ImportablesAsked message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken)
    {
        await AskedFirst.AnsweredAsync(cancellationToken).ConfigureAwait(false);
        Project project = context.Document().Project;
        VersionStamp version = await project.GetDependentSemanticVersionAsync(cancellationToken).ConfigureAwait(false);
        if ((Given.TryGetValue(project.Id, out VersionStamp given) && given == version)
            || await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
        {
            return new Importables(project.FilePath, null, null, false, null, null);
        }
        SortedSet<string> imported = new(StringComparer.Ordinal);
        SortedSet<string> aliased = new(StringComparer.Ordinal);
        bool statics = false;
        foreach (SyntaxTree tree in compilation.SyntaxTrees)
        {
            if (await tree.GetRootAsync(cancellationToken).ConfigureAwait(false) is not CompilationUnitSyntax unit)
            {
                continue;
            }
            foreach (UsingDirectiveSyntax used in unit.Usings.Where(u => u.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword)))
            {
                if (used.Alias is { } alias)
                {
                    aliased.Add(alias.Name.Identifier.ValueText);
                }
                else if (used.StaticKeyword.IsKind(SyntaxKind.StaticKeyword))
                {
                    statics = true;
                }
                else if (used.NamespaceOrType is { } named)
                {
                    imported.Add(Written(named));
                }
            }
        }
        SortedDictionary<string, SortedSet<string>> types = new(StringComparer.Ordinal);
        SortedSet<string> nested = new(StringComparer.Ordinal);
        Read(compilation.GlobalNamespace);
        Given[project.Id] = version;
        return new Importables(project.FilePath, [.. imported], [.. aliased], statics, [.. nested],
            [.. types.Select(t => new ImportableNamespace(t.Key, [.. t.Value]))]);

        void Read(INamespaceSymbol space)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = space.IsGlobalNamespace ? string.Empty : space.ToDisplayString();
            foreach (INamedTypeSymbol type in space.GetTypeMembers().Where(t => t.CanBeReferencedByName && compilation.IsSymbolAccessibleWithin(t, compilation.Assembly)))
            {
                (types.TryGetValue(name, out SortedSet<string>? held) ? held : types[name] = new SortedSet<string>(StringComparer.Ordinal)).Add(type.MetadataName);
                NestedIn(type);
            }
            foreach (INamespaceSymbol inner in space.GetNamespaceMembers())
            {
                Read(inner);
            }
        }

        void NestedIn(INamedTypeSymbol type)
        {
            foreach (INamedTypeSymbol inner in type.GetTypeMembers().Where(t => t.CanBeReferencedByName))
            {
                nested.Add(inner.Name);
                NestedIn(inner);
            }
        }
    }

    /// <summary>A using's namespace as a name is written, without <c>global::</c> or white space.</summary>
    private static string Written(TypeSyntax name) => name switch
    {
        AliasQualifiedNameSyntax qualified => Written(qualified.Name),
        QualifiedNameSyntax dotted => $"{Written(dotted.Left)}.{Written(dotted.Right)}",
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => name.ToString(),
    };
}
