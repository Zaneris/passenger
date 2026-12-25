using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Symbols.Metadata.PE;
using Microsoft.CodeAnalysis.Debugging;
using Microsoft.CodeAnalysis.ExpressionEvaluator;

namespace Passenger.Debugger.ExpressionEvaluator.Compiler;

/// <summary>What a Visual Basic frame's code names without its namespace, for an expression the C# compiler binds: its file's
/// imports, its project's, which C#'s have none of, and the members of the modules in those and in its own namespaces. That
/// compiler takes a group of imports for each namespace a method lies in, so all stand in the outermost's.</summary>
internal static class VisualBasicImports
{
    private const string ModuleAttribute = "StandardModuleAttribute";
    private const string RuntimeLibrary = "Microsoft.VisualBasic";

    /// <summary>A Visual Basic method's debug information, its imports as the C# compiler takes them.</summary>
    public static MethodDebugInfo<TypeSymbol, LocalSymbol> Of(MethodDebugInfo<TypeSymbol, LocalSymbol> read, PEMethodSymbol method, CSharpCompilation compilation)
    {
        List<string> namespaces = [];
        for (NamespaceSymbol? within = method.ContainingNamespace; within is not null; within = within.ContainingNamespace)
        {
            namespaces.Add(within.IsGlobalNamespace ? string.Empty : within.ToDisplayString());
        }
        // The file's own come first, so its alias is the one of two alike; an XML namespace is no name of C#'s.
        List<ImportRecord> imports = [.. read.ImportRecordGroups.SelectMany(group => group)
            .Where(import => import.TargetKind is ImportTargetKind.Namespace && import.TargetString is not null || import.TargetKind is ImportTargetKind.Type && import.TargetType is not null)];
        HashSet<string> aliases = new(StringComparer.Ordinal);
        imports.RemoveAll(import => import.Alias is { } alias && !aliases.Add(alias));
        HashSet<string> searched = [.. namespaces, .. imports.Where(import => import is { Alias: null, TargetKind: ImportTargetKind.Namespace }).Select(import => import.TargetString!)];
        imports.AddRange(ModulesIn(searched, compilation).Select(module => new ImportRecord(ImportTargetKind.Type, targetType: module)));
        return new MethodDebugInfo<TypeSymbol, LocalSymbol>(read.HoistedLocalScopeRecords,
            [.. Enumerable.Repeat(ImmutableArray<ImportRecord>.Empty, namespaces.Count - 1), [.. imports]],
            read.ExternAliasRecords, read.DynamicLocalMap, read.TupleLocalMap, read.DefaultNamespaceName, read.LocalVariableNames, read.LocalConstants, read.ReuseSpan,
            read.ContainingDocumentName, read.IsPrimaryConstructor);
    }

    /// <summary>The modules in some namespaces, whose members Visual Basic names by themselves. Only an assembly of Visual
    /// Basic's holds any, which its runtime library is or references.</summary>
    private static IEnumerable<NamedTypeSymbol> ModulesIn(IReadOnlySet<string> namespaces, CSharpCompilation compilation) =>
        from assembly in compilation.GetBoundReferenceManager().ReferencedAssemblies
        where Of(assembly.Identity) || assembly.Modules[0].ReferencedAssemblies.Any(Of)
        from name in namespaces
        let found = name.Length == 0 ? assembly.GlobalNamespace : name.Split('.').Aggregate((NamespaceSymbol?)assembly.GlobalNamespace, (within, part) => within?.GetNestedNamespace(part))
        where found is not null
        from type in found.GetTypeMembers()
        where type is { TypeKind: TypeKind.Class, IsSealed: true, Arity: 0 } && type.GetAttributes().Any(attribute => attribute.AttributeClass?.Name == ModuleAttribute)
        select type;

    private static bool Of(AssemblyIdentity assembly) => assembly.Name.StartsWith(RuntimeLibrary, StringComparison.Ordinal);
}
