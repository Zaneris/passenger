using System.Collections.Immutable;
using System.Composition;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Diagnostics.Telemetry;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.LanguageServer.Handler;
using Microsoft.CodeAnalysis.LanguageServer.Handler.Diagnostics;
using Microsoft.CodeAnalysis.Options;
using Microsoft.CodeAnalysis.SolutionCrawler;
using Roslyn.LanguageServer.Protocol;
using Roslyn.Utilities;

namespace Passenger.Roslyn.Extension;

/// <summary>An open document's diagnostics from analysing its whole project (<see cref="ExtensionMethods.ProjectWideSource"/>),
/// in place of the server's NonLocal source, which runs every analyzer over every file of the project for them: only the
/// analyzers that can report outside the document they analyse, those registering compilation-end or symbol-start actions
/// (a symbol's end, registered per symbol from its start, may report in another half of a partial type) by the compiler
/// driver's own count, run as the server runs them, at every severity. Any other analyzer reports in the file
/// it analyses, which that file's own pull answers; on a project with one huge method the server's source took minutes
/// after each pause in typing (#3011). Any thread.</summary>
internal static class ReportedElsewhere
{
    /// <summary>The analyzers of each project, as the server holds it, that can report outside the document they analyse.</summary>
    private static readonly ConditionalWeakTable<Project, AsyncLazy<ImmutableArray<DiagnosticAnalyzer>>> Kept = new();

    /// <summary>The server's analyzers of the project that register a compilation-end or a symbol-start action there.</summary>
    internal static Task<ImmutableArray<DiagnosticAnalyzer>> AnalyzersAsync(Project project, CancellationToken cancel) =>
        Kept.GetValue(project, static held => AsyncLazy.Create(static (held, cancel) => CountedAsync(held, cancel), held)).GetValueAsync(cancel);

    private static async Task<ImmutableArray<DiagnosticAnalyzer>> CountedAsync(Project project, CancellationToken cancel)
    {
        DiagnosticAnalyzerService service = (DiagnosticAnalyzerService)project.Solution.Services.GetRequiredService<IDiagnosticAnalyzerService>();
        ImmutableArray<DiagnosticAnalyzer> analyzers = [.. service.GetDiagnosticAnalyzersInProcess(project, diagnosticIds: null, AnalyzerFilter.NonCompilerAnalyzer)
            .Where(a => !a.IsWorkspaceDiagnosticAnalyzer()).Distinct()];
        if (analyzers.IsEmpty || await project.GetCompilationAsync(cancel).ConfigureAwait(false) is not { } compilation)
        {
            return [];
        }
        // Started as the server starts them, the same instances, so each registers what it does there.
        (AnalyzerDriver driver, AnalysisScope scope) = await AsBuilt.StartedAsync(project, compilation, analyzers, static a => a, SeverityFilter.None, cancel)
            .ConfigureAwait(false);
        using (driver)
        {
            ImmutableArray<DiagnosticAnalyzer>.Builder elsewhere = ImmutableArray.CreateBuilder<DiagnosticAnalyzer>();
            foreach (DiagnosticAnalyzer analyzer in analyzers)
            {
                AnalyzerActionCounts counts = await driver.GetAnalyzerActionCountsAsync(analyzer, compilation.Options, scope, cancel).ConfigureAwait(false);
                if (counts.CompilationEndActionsCount > 0 || counts.SymbolStartActionsCount > 0)
                {
                    elsewhere.Add(analyzer);
                }
            }
            return elsewhere.ToImmutable();
        }
    }

    /// <summary>A document's diagnostics that its project's analysis by <see cref="AnalyzersAsync"/> reports in it from
    /// elsewhere, as the server's NonLocal source reports them.</summary>
    private sealed class Source(TextDocument document) : AbstractDocumentDiagnosticSource<TextDocument>(document)
    {
        public override async Task<ImmutableArray<DiagnosticData>> GetDiagnosticsAsync(RequestContext context, CancellationToken cancellationToken)
        {
            await AskedFirst.AnsweredAsync(cancellationToken).ConfigureAwait(false);
            ImmutableArray<DiagnosticAnalyzer> analyzers = await AnalyzersAsync(Document.Project, cancellationToken).ConfigureAwait(false);
            if (analyzers.IsEmpty)
            {
                return [];
            }
            DiagnosticAnalyzerService service = (DiagnosticAnalyzerService)Solution.Services.GetRequiredService<IDiagnosticAnalyzerService>();
            ImmutableArray<DiagnosticData> found = await service.GetDiagnosticsForIdsInProcessAsync(Document.Project, [Document.Id], diagnosticIds: null, analyzers,
                includeLocalDocumentDiagnostics: false, cancellationToken).ConfigureAwait(false);
            return [.. found.Where(d => !d.IsSuppressed)];
        }
    }

    /// <summary>Gives the source as the server gives its NonLocal one: with solution-wide analysis on.</summary>
    [Export(typeof(IDiagnosticSourceProvider))]
    [Shared]
    internal sealed class Provider : IDiagnosticSourceProvider
    {
        private readonly IGlobalOptionService options;

        [ImportingConstructor]
        public Provider(IGlobalOptionService options) => this.options = options;

        public bool IsDocument => true;

        public string Name => ExtensionMethods.ProjectWideSource;

        public bool HasInterFileDependencies => true;

        public bool IsEnabled(ClientCapabilities clientCapabilities) => true;

        public async ValueTask<ImmutableArray<IDiagnosticSource>> CreateDiagnosticSourcesAsync(RequestContext context, CancellationToken cancellationToken)
        {
            TextDocument document = await context.GetRequiredTextDocumentAsync(cancellationToken).ConfigureAwait(false);
            return options.GetBackgroundAnalysisScope(document.Project.Language) == BackgroundAnalysisScope.FullSolution ? [new Source(document)] : [];
        }
    }
}
