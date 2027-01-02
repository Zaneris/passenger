using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Serialization;
using Roslyn.Utilities;

namespace Passenger.Roslyn.Extension;

/// <summary>What a project shows those that reference it: its options and references and each file's declarations, the bodies
/// of its members and the space between words left out, as Roslyn's own top-level equivalence leaves them. A change inside a
/// method moves the analysis of its own project alone, never that of every project above it. Any thread.</summary>
internal static class Surfaces
{
    private static readonly ConditionalWeakTable<Project, AsyncLazy<Checksum>> Projects = new();

    /// <summary>Each file's, kept by its state, which a change elsewhere in the solution leaves as it was: the hash alone, as the
    /// state outlives the solution it was read from, and whatever held that would hold its compilations.</summary>
    private static readonly ConditionalWeakTable<TextDocumentState, StrongBox<Checksum>> Files = new();

    public static Task<Checksum> OfAsync(Project project, CancellationToken cancel) =>
        Projects.GetValue(project, static held => AsyncLazy.Create(static (held, cancel) => MadeOfAsync(held, cancel), held)).GetValueAsync(cancel);

    private static async Task<Checksum> MadeOfAsync(Project project, CancellationToken cancel)
    {
        ProjectStateChecksums state = await project.State.GetStateChecksumsAsync(cancel).ConfigureAwait(false);
        List<Checksum> parts = [state.Info, state.CompilationOptions, state.ParseOptions, state.MetadataReferences.Checksum];
        IEnumerable<Document> made = (await project.GetSourceGeneratedDocumentsAsync(cancel).ConfigureAwait(false)).OrderBy(d => d.Id.Id);
        foreach (Document document in project.Documents.Concat(made))
        {
            if (!Files.TryGetValue(document.State, out StrongBox<Checksum>? kept))
            {
                Files.AddOrUpdate(document.State, kept = new StrongBox<Checksum>(await OfAsync(document, cancel).ConfigureAwait(false)));
            }
            parts.Add(kept.Value);
        }
        foreach (ProjectReference reference in project.ProjectReferences.OrderBy(r => r.ProjectId.Id))
        {
            if (project.Solution.GetProject(reference.ProjectId) is { } referenced)
            {
                parts.Add(await OfAsync(referenced, cancel).ConfigureAwait(false));
            }
        }
        return Checksum.Create(parts.ToImmutableArray());
    }

    private static async Task<Checksum> OfAsync(Document document, CancellationToken cancel) =>
        await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is CompilationUnitSyntax root ? Checksum.Create(ImmutableCollectionsMarshal.AsImmutableArray(DeclaredWords.HashOf(root)))
            : await document.State.GetChecksumAsync(cancel).ConfigureAwait(false);
}
