using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Passenger.Roslyn.Extension;

/// <summary>JSON read or written through reflection, where .NET tells that it won't work trimmed or published with native
/// AOT, changed to what System.Text.Json's generator writes for the type (<see cref="JsonContexts"/>): at one call, or at
/// every one of a file, a project or the solution at once.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(JsonFixes))]
[Shared]
internal sealed class JsonFixes : CodeFixProvider
{
    [ImportingConstructor]
    public JsonFixes()
    {
    }

    public override ImmutableArray<string> FixableDiagnosticIds => [AotFixes.NotTrimmed, AotFixes.NotAot];

    public override FixAllProvider GetFixAllProvider() => Every.Instance;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        if (await CallAsync(context.Document, context.Span, context.CancellationToken).ConfigureAwait(false) is not { } call
            || await JsonContexts.OfAsync(context.Document.Project, context.CancellationToken).ConfigureAwait(false) is not { } contexts)
        {
            return;
        }
        Document document = context.Document;
        context.RegisterCodeFix(CodeAction.Create(Wordings.SourceGeneratedJson(contexts.NameFor(call)).English, cancel => MadeAsync(document.Project, [(document, call)], cancel), nameof(JsonFixes)),
            context.Diagnostics);
    }

    private static async Task<Solution> MadeAsync(Project project, IReadOnlyList<(Document Document, JsonCall Call)> calls, CancellationToken cancel)
    {
        if (calls.Count == 0 || await JsonContexts.OfAsync(project, cancel).ConfigureAwait(false) is not { } contexts)
        {
            return project.Solution;
        }
        foreach ((Document document, JsonCall call) in calls)
        {
            contexts.Take(document.Id, call);
        }
        return await contexts.MadeAsync(cancel).ConfigureAwait(false);
    }

    private static async Task<JsonCall?> CallAsync(Document document, TextSpan span, CancellationToken cancel) =>
        await SyntaxReads.BoundAsync(document, cancel).ConfigureAwait(false) is ({ } root, { } model)
            && SyntaxReads.CallAt(root, span) is { } call ? JsonCall.Of(model, call, cancel) : null;

    /// <summary>Every call of a scope, a project's together, as they share its context.</summary>
    private sealed class Every : FixAllProvider
    {
        public static readonly Every Instance = new();

        public override IEnumerable<FixAllScope> GetSupportedFixAllScopes() => [FixAllScope.Document, FixAllScope.Project, FixAllScope.Solution];

        public override async Task<CodeAction?> GetFixAsync(FixAllContext all)
        {
            Solution solution = all.Solution;
            IEnumerable<Project> projects = all.Scope == FixAllScope.Solution ? solution.Projects.Where(p => p.Language == LanguageNames.CSharp) : [all.Project];
            List<(ProjectId Project, List<(DocumentId Document, TextSpan At)> Places)> found = [];
            foreach (Project project in projects)
            {
                List<(DocumentId, TextSpan)> places = [];
                foreach (Document document in all.Scope == FixAllScope.Document ? [all.Document!] : project.Documents)
                {
                    ImmutableArray<Diagnostic> told = await all.GetDocumentDiagnosticsAsync(document).ConfigureAwait(false);
                    places.AddRange(told.Select(d => d.Location.SourceSpan).Distinct().Select(at => (document.Id, at)));
                }
                found.Add((project.Id, places));
            }
            return CodeAction.Create(all.CodeActionEquivalenceKey ?? nameof(JsonFixes), cancel => FixedAsync(solution, found, cancel), nameof(JsonFixes));
        }

        private static async Task<Solution> FixedAsync(Solution solution, IReadOnlyList<(ProjectId Project, List<(DocumentId Document, TextSpan At)> Places)> found, CancellationToken cancel)
        {
            foreach ((ProjectId id, List<(DocumentId Document, TextSpan At)> places) in found.Where(f => f.Places.Count > 0))
            {
                Project project = solution.GetProject(id)!;
                List<(Document, JsonCall)> calls = [];
                foreach ((DocumentId document, TextSpan at) in places)
                {
                    if (await CallAsync(project.GetDocument(document)!, at, cancel).ConfigureAwait(false) is { } call)
                    {
                        calls.Add((project.GetDocument(document)!, call));
                    }
                }
                solution = await MadeAsync(project, calls, cancel).ConfigureAwait(false);
            }
            return solution;
        }
    }
}
