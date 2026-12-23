using System.Collections.Concurrent;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeRefactorings;
using Microsoft.CodeAnalysis.Text;

namespace Passenger.Roslyn.Extension;

/// <summary>The refactorings at a place that read the code as written and bind none of it, so they answer before the
/// project has compiled (<see cref="CodeActionParts.Unbound"/>): each of the server's refactoring providers is run over a
/// copy of the document's project that holds that document alone and one reference that refuses to be read, so a provider
/// that binds anything, or asks for the compilation at all, stops there and lists nothing. Any thread.</summary>
internal static class UnboundRefactorings
{
    /// <summary>The providers found binding at some place, by their types' full names, which a listing runs no more: those
    /// the window has kept from sessions before (<see cref="Know"/>), and this server's.</summary>
    private static readonly ConcurrentDictionary<string, bool> Binding = new(StringComparer.Ordinal);

    /// <summary>The providers found binding, by their types' full names.</summary>
    public static string[] Bound => [.. Binding.Keys.Order(StringComparer.Ordinal)];

    /// <summary>Takes in the providers the window has found binding before.</summary>
    public static void Know(IEnumerable<string> binding)
    {
        foreach (string name in binding)
        {
            Binding.TryAdd(name, true);
        }
    }

    /// <summary>The refactorings at a span of a document that bind nothing, in the order of their providers: as found over
    /// the unbound copy by the providers never found binding, or, <paramref name="ofDocument"/>, by every provider over the
    /// copy and then found again over the document itself by those that listed, whose actions are the document's own.</summary>
    public static async Task<ImmutableArray<CodeRefactoring>> OfAsync(TextDocument document, ICodeRefactoringService refactorings, TextSpan span, bool ofDocument,
        CancellationToken cancel)
    {
        if (refactorings is not CodeRefactoringService service || document is not Document)
        {
            return [];
        }
        Solution alone = Alone(document);
        CodeRefactoringProvider[] providers = [.. service.GetProviders(document).Where(p => ofDocument || !Binding.ContainsKey(NameOf(p)))];
        CodeRefactoring?[] found = await Task.WhenAll(providers.Select(provider => UnboundAsync(service, alone, document.Id, span, provider, cancel))).ConfigureAwait(false);
        if (!ofDocument)
        {
            return [.. found.OfType<CodeRefactoring>()];
        }
        CodeRefactoring?[] again = await Task.WhenAll(providers.Where((_, i) => found[i] is not null)
            .Select(provider => service.GetRefactoringFromProviderAsync(document, span, provider, cancel))).ConfigureAwait(false);
        return [.. again.OfType<CodeRefactoring>()];
    }

    private static string NameOf(CodeRefactoringProvider provider) => provider.GetType().FullName ?? provider.GetType().Name;

    /// <summary>The solution with the document's project holding it alone, and no project, analyzer or metadata reference.</summary>
    private static Solution Alone(TextDocument document)
    {
        Project project = document.Project;
        return project.Solution.RemoveDocuments([.. project.DocumentIds.Where(id => id != document.Id)])
            .WithProjectReferences(project.Id, [])
            .WithProjectAnalyzerReferences(project.Id, [])
            .WithProjectMetadataReferences(project.Id, []);
    }

    /// <summary>A provider's refactorings over its own copy of <paramref name="alone"/>, whose reference ends the provider's
    /// work as it is read; null where it listed none, or bound something.</summary>
    private static async Task<CodeRefactoring?> UnboundAsync(CodeRefactoringService service, Solution alone, DocumentId document, TextSpan span,
        CodeRefactoringProvider provider, CancellationToken cancel)
    {
        CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        Solution copy = alone.WithProjectMetadataReferences(document.ProjectId, [new Unreadable(bound)]);
        try
        {
            return copy.GetDocument(document) is { } unbound ? await service.GetRefactoringFromProviderAsync(unbound, span, provider, bound.Token).ConfigureAwait(false) : null;
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            Binding.TryAdd(NameOf(provider), true);
            return null;
        }
        finally
        {
            // Whatever of the copy's work goes on finds itself cancelled.
            bound.Cancel();
            bound.Dispose();
        }
    }

    /// <summary>A reference whose metadata, asked for by whatever binds the copy's code, cancels the work that asked: what
    /// cancels it is that work's own token, so the server's own reports of a failure pass it over as a cancellation.</summary>
    private sealed class Unreadable(CancellationTokenSource asking) : PortableExecutableReference(MetadataReferenceProperties.Assembly)
    {
        private readonly CancellationToken token = asking.Token;

        protected override DocumentationProvider CreateDocumentationProvider() => DocumentationProvider.Default;

        protected override Metadata GetMetadataImpl()
        {
            try
            {
                asking.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The provider's work had ended, cancelled as it did.
            }
            throw new OperationCanceledException(token);
        }

        protected override PortableExecutableReference WithPropertiesImpl(MetadataReferenceProperties properties) => new Unreadable(asking);
    }
}
