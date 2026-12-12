using Microsoft.CodeAnalysis;

namespace Passenger.Roslyn.Extension;

/// <summary>A program's solution, whose generator drivers made the code the program holds, brought to the solution as it
/// stands with those drivers kept, so a generator that diffs against its last run (MAUI's XAML patches) diffs against what
/// the program holds.</summary>
internal static class FollowedSolutions
{
    /// <summary>The program's solution (<paramref name="kept"/>) brought to the documents of <paramref name="solution"/>, its
    /// generator drivers kept: each project's documents, additional documents and analyzer config files changed, added and
    /// removed as they stand there. Null where a project came or went, or one's references or options moved, which no driver
    /// is kept through.</summary>
    public static async Task<Solution?> FollowedAsync(Solution kept, Solution solution, CancellationToken cancel)
    {
        SolutionChanges changes = solution.GetChanges(kept);
        if (changes.GetAddedProjects().Any() || changes.GetRemovedProjects().Any())
        {
            return null;
        }
        Solution followed = kept;
        foreach (Microsoft.CodeAnalysis.ProjectChanges project in changes.GetProjectChanges().ToList())
        {
            Project now = project.NewProject;
            Project before = project.OldProject;
            if (project.GetAddedMetadataReferences().Any() || project.GetRemovedMetadataReferences().Any() || project.GetAddedProjectReferences().Any()
                || project.GetRemovedProjectReferences().Any() || project.GetAddedAnalyzerReferences().Any() || project.GetRemovedAnalyzerReferences().Any()
                || !Equals(now.ParseOptions, before.ParseOptions) || !SameOptions(now.CompilationOptions, before.CompilationOptions))
            {
                return null;
            }
            foreach (DocumentId id in project.GetChangedDocuments(onlyGetDocumentsWithTextChanges: true))
            {
                followed = followed.WithDocumentText(id, await now.GetDocument(id)!.GetTextAsync(cancel).ConfigureAwait(false));
            }
            foreach (DocumentId id in project.GetAddedDocuments())
            {
                Document added = now.GetDocument(id)!;
                followed = followed.AddDocument(id, added.Name, await added.GetTextAsync(cancel).ConfigureAwait(false), added.Folders, added.FilePath);
            }
            followed = followed.RemoveDocuments([.. project.GetRemovedDocuments()]);
            foreach (DocumentId id in project.GetChangedAdditionalDocuments())
            {
                followed = followed.WithAdditionalDocumentText(id, await now.GetAdditionalDocument(id)!.GetTextAsync(cancel).ConfigureAwait(false));
            }
            foreach (DocumentId id in project.GetAddedAdditionalDocuments())
            {
                TextDocument added = now.GetAdditionalDocument(id)!;
                followed = followed.AddAdditionalDocument(id, added.Name, await added.GetTextAsync(cancel).ConfigureAwait(false), added.Folders, added.FilePath);
            }
            followed = followed.RemoveAdditionalDocuments([.. project.GetRemovedAdditionalDocuments()]);
            foreach (DocumentId id in project.GetChangedAnalyzerConfigDocuments())
            {
                followed = followed.WithAnalyzerConfigDocumentText(id, await now.GetAnalyzerConfigDocument(id)!.GetTextAsync(cancel).ConfigureAwait(false));
            }
            foreach (DocumentId id in project.GetAddedAnalyzerConfigDocuments())
            {
                TextDocument added = now.GetAnalyzerConfigDocument(id)!;
                followed = followed.AddAnalyzerConfigDocument(id, added.Name, await added.GetTextAsync(cancel).ConfigureAwait(false), added.Folders, added.FilePath);
            }
            followed = followed.RemoveAnalyzerConfigDocuments([.. project.GetRemovedAnalyzerConfigDocuments()]);
        }
        return followed;
    }

    /// <summary>Whether two projects' compilation options are alike but for their provider of syntax tree options: an object
    /// Roslyn makes anew whenever a project's options are set again, alike too, its
    /// answers made from the project's analyzer config files, which are followed as documents.</summary>
    private static bool SameOptions(CompilationOptions? now, CompilationOptions? before) =>
        Equals(now?.WithSyntaxTreeOptionsProvider(null), before?.WithSyntaxTreeOptionsProvider(null));
}
