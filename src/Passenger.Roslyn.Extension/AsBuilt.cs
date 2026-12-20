using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.LanguageServer.Handler;
using Microsoft.CodeAnalysis.LanguageServer.Handler.Diagnostics;
using Microsoft.CodeAnalysis.Shared.Extensions;
using Passenger.Core;
using Roslyn.Utilities;

namespace Passenger.Roslyn.Extension;

/// <summary>Solution-wide analysis of the files no tab holds, as a build analyses them: its errors and warnings alone, the
/// project's analyzers and the server's own run by the compiler's driver with the build's severity filter, so each analyzer
/// a project's options leave below a warning skips its work as it does on a build (a code-style suggestion, whose every
/// check of a large method's functions could hold a core for minutes, #3005). An open file's own pull keeps every severity.
/// Each project is analysed once as the server holds it, every source of the pull sharing it. Any thread.</summary>
internal static class AsBuilt
{
    /// <summary>What a build would report under no file filter: hidden diagnostics and messages left out.</summary>
    private const SeverityFilter BuildFilter = SeverityFilter.Hidden | SeverityFilter.Info;

    /// <summary>Each project's errors and warnings, by the analyzers asked for, worked out once as the server holds it.</summary>
    private static readonly ConditionalWeakTable<Project, Analyses> Kept = new();

    /// <summary>The instance of each analyzer that only this analysis starts: an analyzer keeps the severity it was started
    /// with (a code-style analyzer's least reported severity), and the server's own instance must keep reporting suggestions
    /// to the files it analyses at once.</summary>
    private static readonly ConditionalWeakTable<DiagnosticAnalyzer, DiagnosticAnalyzer> Own = new();

    /// <summary>A document's source of solution-wide analysis.</summary>
    public static IDiagnosticSource ForDocument(TextDocument document, AnalyzerFilter filter) => new DocumentSource(document, filter);

    /// <summary>A project's own source of solution-wide analysis: what its analysis reports in no document.</summary>
    public static IDiagnosticSource ForProject(Project project, AnalyzerFilter filter) => new ProjectSource(project, filter);

    /// <summary>The project's errors and warnings as a build reports them, by document, those in none under null.</summary>
    internal static Task<Analysis> AnalyseAsync(Project project, AnalyzerFilter filter, CancellationToken cancel) =>
        Kept.GetValue(project, static _ => new Analyses()).Of(project, filter).GetValueAsync(cancel);

    /// <summary>A project's analysis: its errors and warnings by document, those in no document apart.</summary>
    internal sealed record Analysis(ImmutableDictionary<DocumentId, ImmutableArray<DiagnosticData>> InDocuments, ImmutableArray<DiagnosticData> InNone);

    /// <summary>A project's analyses, one for each filter of analyzers asked for.</summary>
    private sealed class Analyses
    {
        private readonly Dictionary<AnalyzerFilter, AsyncLazy<Analysis>> byFilter = [];

        public AsyncLazy<Analysis> Of(Project project, AnalyzerFilter filter)
        {
            lock (byFilter)
            {
                if (!byFilter.TryGetValue(filter, out AsyncLazy<Analysis>? lazy))
                {
                    byFilter[filter] = lazy = AsyncLazy.Create(static (state, cancel) => ComputeAsync(state.project, state.filter, cancel), (project, filter));
                }
                return lazy;
            }
        }
    }

    private static async Task<Analysis> ComputeAsync(Project project, AnalyzerFilter filter, CancellationToken cancel)
    {
        await AskedFirst.AnsweredAsync(cancel).ConfigureAwait(false);
        Compilation? compilation = project.SupportsCompilation ? await project.GetCompilationAsync(cancel).ConfigureAwait(false) : null;
        List<Diagnostic> found = [];
        if (compilation is not null)
        {
            found.AddRange(await CompiledAsync(project, compilation, filter, cancel).ConfigureAwait(false));
        }
        if ((filter & AnalyzerFilter.NonCompilerAnalyzer) != 0)
        {
            found.AddRange(await WorkspaceAnalyzedAsync(project, compilation, cancel).ConfigureAwait(false));
        }
        Dictionary<DocumentId, ImmutableArray<DiagnosticData>.Builder> inDocuments = [];
        ImmutableArray<DiagnosticData>.Builder inNone = ImmutableArray.CreateBuilder<DiagnosticData>();
        foreach (Diagnostic diagnostic in found.Where(d => d.Severity >= DiagnosticSeverity.Warning && !d.IsSuppressed))
        {
            if (await DocumentOfAsync(project, diagnostic.Location, cancel).ConfigureAwait(false) is { } document)
            {
                (inDocuments.TryGetValue(document.Id, out ImmutableArray<DiagnosticData>.Builder? list) ? list : inDocuments[document.Id] = ImmutableArray.CreateBuilder<DiagnosticData>())
                    .Add(DiagnosticData.Create(diagnostic, document));
            }
            else
            {
                inNone.Add(DiagnosticData.Create(diagnostic, project));
            }
        }
        return new Analysis(inDocuments.ToImmutableDictionary(d => d.Key, d => d.Value.ToImmutable()), inNone.ToImmutable());
    }

    /// <summary>The diagnostics of the server's analyzers, its compiler analyzer's among them, as the compiler's driver reports
    /// them under the build's filter, programmatic suppressions applied: the server's analyzers with the options it gives
    /// them, the project's with the project's alone. A project that failed to load keeps only the compiler's syntax errors,
    /// as the server's analysis does.</summary>
    private static async Task<ImmutableArray<Diagnostic>> CompiledAsync(Project project, Compilation compilation, AnalyzerFilter filter, CancellationToken cancel)
    {
        DiagnosticAnalyzerService service = (DiagnosticAnalyzerService)project.Solution.Services.GetRequiredService<IDiagnosticAnalyzerService>();
        bool loaded = await project.HasSuccessfullyLoadedAsync(cancel).ConfigureAwait(false);
        ImmutableArray<DiagnosticAnalyzer> analyzers = [.. service.GetDiagnosticAnalyzersInProcess(project, diagnosticIds: null, filter)
            .Where(a => !a.IsWorkspaceDiagnosticAnalyzer() && (loaded || !a.IsCompilerAnalyzer())).Distinct()];
        ImmutableArray<Diagnostic> parsed = !loaded && (filter & AnalyzerFilter.CompilerAnalyzer) != 0 ? compilation.GetParseDiagnostics(cancel) : [];
        if (analyzers.IsEmpty)
        {
            return parsed;
        }
        AsyncQueue<CompilationEvent> events = new();
        Compilation driven = compilation.WithSemanticModelProvider(CachingSemanticModelProvider.Instance).WithEventQueue(events);
        try
        {
            (AnalyzerDriver driver, AnalysisScope scope) = await StartedAsync(project, driven, analyzers, OwnOf, BuildFilter, cancel).ConfigureAwait(false);
            using (driver)
            {
                driver.AttachQueueAndStartProcessingEvents(events, scope, usingPrePopulatedEventQueue: false, cancel);
                // Asked only to drive the analyzers' events: the compiler analyzer reports what the server's analysis does of them.
                _ = driven.GetDiagnostics(cancel);
                ImmutableArray<Diagnostic> analysed = await driver.GetDiagnosticsAsync(driven, cancel).ConfigureAwait(false);
                return driver.ApplyProgrammaticSuppressionsAndFilterDiagnostics(parsed.AddRange(analysed), driven, cancel);
            }
        }
        finally
        {
            // A library's symbols may keep the driven copy alive long after (#3356), but its files' bound models go with its analysis.
            CachingSemanticModelProvider.Instance.ClearCache(driven);
        }
    }

    /// <summary>The compiler's driver over a compilation, started with a severity filter for the server's analyzers of the
    /// project, each as <paramref name="instance"/> gives it, with the options the server gives it: a project's own analyzers
    /// the project's alone, the server's its own. The caller disposes of it.</summary>
    internal static async Task<(AnalyzerDriver Driver, AnalysisScope Scope)> StartedAsync(Project project, Compilation compilation,
        ImmutableArray<DiagnosticAnalyzer> analyzers, Func<DiagnosticAnalyzer, DiagnosticAnalyzer> instance, SeverityFilter filter, CancellationToken cancel)
    {
        DiagnosticAnalyzerService service = (DiagnosticAnalyzerService)project.Solution.Services.GetRequiredService<IDiagnosticAnalyzerService>();
        DiagnosticAnalyzerService.HostAnalyzerInfo host = service.GetOrCreateHostAnalyzerInfo_OnlyCallInProcess(project);
        ImmutableArray<DiagnosticAnalyzer> run = [.. analyzers.Select(instance)];
        HashSet<DiagnosticAnalyzer> projects = [.. analyzers.Where(a => !host.IsHostAnalyzer(a)).Select(instance)];
        CompilationWithAnalyzersOptions options = new(project.State.HostAnalyzerOptions, onAnalyzerException: null, concurrentAnalysis: false,
            logAnalyzerExecutionTime: false, reportSuppressedDiagnostics: false, analyzerExceptionFilter: null,
            getAnalyzerConfigOptionsProvider: projects.Count == 0 ? null
                : analyzer => (projects.Contains(analyzer) ? project.State.ProjectAnalyzerOptions : project.State.HostAnalyzerOptions).AnalyzerConfigOptionsProvider);
        AnalysisScope scope = AnalysisScope.CreateForBatchCompile(compilation, options.Options?.AdditionalFiles ?? [], run);
        AnalyzerDriver driver = compilation.CreateAnalyzerDriver(run, new AnalyzerManager(run), filter);
        try
        {
            driver.Initialize(compilation, options, new AnalyzerDriver.CompilationData(compilation), scope, categorizeDiagnostics: false, trackSuppressedDiagnosticIds: false, cancel);
            await driver.WhenInitializedTask.ConfigureAwait(false);
            return (driver, scope);
        }
        catch (Exception)
        {
            driver.Dispose();
            throw;
        }
    }

    /// <summary>This analysis's own instance of an analyzer, made as the server makes one; the server's own where it can't be.</summary>
    private static DiagnosticAnalyzer OwnOf(DiagnosticAnalyzer analyzer) => Own.GetValue(analyzer, static shared =>
    {
        try
        {
            return Activator.CreateInstance(shared.GetType(), nonPublic: true) as DiagnosticAnalyzer ?? shared;
        }
        catch (Exception failed) when (failed is MissingMethodException or MemberAccessException or System.Reflection.TargetInvocationException)
        {
            return shared;
        }
    });

    /// <summary>What the server's analyzers of whole documents report (a file that could not be read, a generator's
    /// diagnostics), as its own analysis of a project asks them.</summary>
    private static async Task<List<Diagnostic>> WorkspaceAnalyzedAsync(Project project, Compilation? compilation, CancellationToken cancel)
    {
        DiagnosticAnalyzerService service = (DiagnosticAnalyzerService)project.Solution.Services.GetRequiredService<IDiagnosticAnalyzerService>();
        List<Diagnostic> found = [];
        foreach (DocumentDiagnosticAnalyzer analyzer in service.GetDiagnosticAnalyzersInProcess(project, diagnosticIds: null, AnalyzerFilter.NonCompilerAnalyzer).OfType<DocumentDiagnosticAnalyzer>())
        {
            foreach (TextDocument document in project.AdditionalDocuments.Concat(project.Documents))
            {
                SyntaxTree? tree = document is Document source ? await source.GetSyntaxTreeAsync(cancel).ConfigureAwait(false) : null;
                found.AddRange(await DiagnosticAnalyzerService.DocumentAnalysisExecutor.ComputeDocumentDiagnosticAnalyzerDiagnosticsAsync(analyzer, document, AnalysisKind.Syntax,
                    compilation, tree, cancel).ConfigureAwait(false));
                found.AddRange(await DiagnosticAnalyzerService.DocumentAnalysisExecutor.ComputeDocumentDiagnosticAnalyzerDiagnosticsAsync(analyzer, document, AnalysisKind.Semantic,
                    compilation, tree, cancel).ConfigureAwait(false));
            }
        }
        return found;
    }

    /// <summary>The document of the project a diagnostic is reported in: a source file, one a generator made, or an
    /// additional file; none for a place in no document of it.</summary>
    private static async Task<TextDocument?> DocumentOfAsync(Project project, Location location, CancellationToken cancel)
    {
        if (location.SourceTree is { } tree)
        {
            return project.GetDocument(tree)
                ?? (await project.GetSourceGeneratedDocumentsAsync(cancel).ConfigureAwait(false)).FirstOrDefault(d => d.FilePath == tree.FilePath);
        }
        return location.Kind == LocationKind.ExternalFile && location.GetLineSpan().Path is { Length: > 0 } path
            ? project.AdditionalDocuments.FirstOrDefault(d => d.FilePath is { } file && PathNames.Same(file, path))
            : null;
    }

    /// <summary>A document's errors and warnings of its project's analysis; none of a Razor file's generated code, whose
    /// problems Razor reports itself.</summary>
    private sealed class DocumentSource(TextDocument document, AnalyzerFilter filter) : AbstractDocumentDiagnosticSource<TextDocument>(document)
    {
        public override async Task<ImmutableArray<DiagnosticData>> GetDiagnosticsAsync(RequestContext context, CancellationToken cancellationToken)
        {
            if (Document is SourceGeneratedDocument generated && generated.IsRazorSourceGeneratedDocument())
            {
                return [];
            }
            Analysis analysis = await AnalyseAsync(Document.Project, filter, cancellationToken).ConfigureAwait(false);
            return analysis.InDocuments.TryGetValue(Document.Id, out ImmutableArray<DiagnosticData> found) ? found : [];
        }
    }

    /// <summary>A project's errors and warnings of its analysis that lie in no document of it.</summary>
    private sealed class ProjectSource(Project project, AnalyzerFilter filter) : AbstractProjectDiagnosticSource(project)
    {
        public override async Task<ImmutableArray<DiagnosticData>> GetDiagnosticsAsync(RequestContext context, CancellationToken cancellationToken) =>
            (await AnalyseAsync(Project, filter, cancellationToken).ConfigureAwait(false)).InNone;
    }
}
