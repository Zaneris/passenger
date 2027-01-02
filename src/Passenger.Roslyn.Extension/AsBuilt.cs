using System.Collections.Concurrent;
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
/// Each project is analysed once for what it is made of, every source of every pull sharing it until that changes. Any
/// thread.</summary>
internal static class AsBuilt
{
    /// <summary>What a build would report under no file filter: hidden diagnostics and messages left out.</summary>
    private const SeverityFilter BuildFilter = SeverityFilter.Hidden | SeverityFilter.Info;

    /// <summary>Each project's analysis under way, by the part asked for (<see cref="UnderWay"/>).</summary>
    private static readonly SolutionKept<(ProjectId Project, Part Part), UnderWay> Running = new(static (solution, key) => solution.ContainsProject(key.Project));

    /// <summary>What of a project's analysis is asked for: the build's, by its analyzers, or what is reported into a file from elsewhere
    /// in the project (<see cref="ReportedElsewhere"/>), which each file asked about shares as well.</summary>
    internal readonly record struct Part(AnalyzerFilter Filter, bool Elsewhere = false);

    /// <summary>Each project's last two analyses done, by the part asked for, kept for its workspace with a checksum of
    /// what each was worked out from (<see cref="InputsOfAsync"/>). The server's refresh after each load and generators' run
    /// has every pull ask again, over a solution whose projects are new objects; a project made of what it was, or of what it
    /// was before that (a branch checked out and back, a restore after a clean), is taken as done, so a solution loaded again
    /// as it stood is not analysed whole again, one project at a time, minutes on a large one (#3173).</summary>
    private static readonly SolutionKept<(ProjectId Project, Part Part), Pair> Done =
        new(static (solution, key) => solution.ContainsProject(key.Project));

    /// <summary>A project's latest analysis and the one before, each with the checksum of what it was worked out from.</summary>
    private sealed record Pair((Checksum Inputs, Analysis Found) Latest, (Checksum Inputs, Analysis Found)? Before);

    /// <summary>What every project's analysis of a workspace was worked out under beside its own checksum: the solution's
    /// fallback options (code style the client sets) and its own analyzers. Held weakly; either changed lets go of
    /// <see cref="Done"/>.</summary>
    private static readonly ConditionalWeakTable<Microsoft.CodeAnalysis.Workspace, Under> Analysed = new();

    /// <summary>Each project's checksum of what its analysis is worked out from, made once as the server holds it.</summary>
    private static readonly ConditionalWeakTable<Project, AsyncLazy<Checksum>> Inputs = new();

    private sealed class Under
    {
        public WeakReference<object>? Options;
        public WeakReference<object>? Analyzers;
    }

    /// <summary>The instance of each analyzer that only this analysis starts: an analyzer keeps the severity it was started
    /// with (a code-style analyzer's least reported severity), and the server's own instance must keep reporting suggestions
    /// to the files it analyses at once.</summary>
    private static readonly ConditionalWeakTable<DiagnosticAnalyzer, DiagnosticAnalyzer> Own = new();

    /// <summary>A document's source of solution-wide analysis.</summary>
    public static IDiagnosticSource ForDocument(TextDocument document, AnalyzerFilter filter) => new DocumentSource(document, filter);

    /// <summary>A project's own source of solution-wide analysis: what its analysis reports in no document.</summary>
    public static IDiagnosticSource ForProject(Project project, AnalyzerFilter filter) => new ProjectSource(project, filter);

    /// <summary>What a part of the project's analysis reports, by document, what lies in none apart: as done before where the
    /// project is made of what it was (<see cref="Done"/>), which opening a file of it, as it stands, leaves it; and as it is being
    /// worked out of the same already, for an ask since let go too (<see cref="UnderWay"/>).</summary>
    internal static async Task<Analysis> AnalyseAsync(Project project, Part part, CancellationToken cancel)
    {
        Checksum inputs = await InputsOfAsync(project, cancel).ConfigureAwait(false);
        ConcurrentDictionary<(ProjectId, Part), Pair> done = DoneUnder(project.Solution);
        ConcurrentDictionary<(ProjectId, Part), UnderWay> running = Running.Of(project.Solution);
        UnderWay work;
        // Looked for among those done and those under way at once: one ending meanwhile would be in neither.
        lock (running)
        {
            done.TryGetValue((project.Id, part), out Pair? kept);
            if (kept?.Latest is { } latest && latest.Inputs == inputs)
            {
                return latest.Found;
            }
            if (kept?.Before is { } before && before.Inputs == inputs)
            {
                done[(project.Id, part)] = new Pair(before, kept.Latest);
                return before.Found;
            }
            if (!running.TryGetValue((project.Id, part), out UnderWay? held) || held.Inputs != inputs || !held.Join())
            {
                held?.Overtaken();
                running[(project.Id, part)] = held = new UnderWay(inputs, stop => part.Elsewhere ? ReportedElsewhere.AnalyseAsync(project, stop) : ComputeAsync(project, part.Filter, stop), Ended);
            }
            work = held;
        }
        try
        {
            return await work.Found.WaitAsync(cancel).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            // Stopped just as it was joined.
            return await AnalyseAsync(project, part, cancel).ConfigureAwait(false);
        }
        finally
        {
            work.Leave();
        }

        void Ended(UnderWay ended, Analysis? found)
        {
            lock (running)
            {
                if (running.TryRemove(new KeyValuePair<(ProjectId, Part), UnderWay>((project.Id, part), ended)) && found is not null)
                {
                    done.TryGetValue((project.Id, part), out Pair? kept);
                    done[(project.Id, part)] = new Pair((inputs, found), kept?.Latest);
                }
            }
        }
    }

    /// <summary>The analyses done in the solution's workspace, let go of where its fallback options or own analyzers are no
    /// longer those they were worked out under.</summary>
    private static ConcurrentDictionary<(ProjectId, Part), Pair> DoneUnder(Solution solution)
    {
        ConcurrentDictionary<(ProjectId, Part), Pair> done = Done.Of(solution);
        Under under = Analysed.GetValue(solution.Workspace, static _ => new Under());
        lock (under)
        {
            if (!Is(under.Options, solution.FallbackAnalyzerOptions) || !Is(under.Analyzers, solution.AnalyzerReferences))
            {
                done.Clear();
                // Those under way are of the options before: what they come to is their askers' alone.
                ConcurrentDictionary<(ProjectId, Part), UnderWay> running = Running.Of(solution);
                foreach (UnderWay before in running.Values)
                {
                    before.Overtaken();
                }
                running.Clear();
                under.Options = new WeakReference<object>(solution.FallbackAnalyzerOptions);
                under.Analyzers = new WeakReference<object>(solution.AnalyzerReferences);
            }
        }
        return done;

        static bool Is(WeakReference<object>? held, object now) => held is not null && held.TryGetTarget(out object? then) && ReferenceEquals(then, now);
    }

    /// <summary>A checksum of what a project's analysis is worked out from: the project as it stands (its files, options,
    /// references and analyzers), the code its generators made, and what every project it references declares
    /// (<see cref="Surfaces"/>). Not Roslyn's diagnostic checksum, which moves with each run of the generators the server
    /// asks after every load, whatever they made.</summary>
    internal static Task<Checksum> InputsOfAsync(Project project, CancellationToken cancel) =>
        Inputs.GetValue(project, static held => AsyncLazy.Create(static (held, cancel) => MadeOfAsync(held, cancel), held)).GetValueAsync(cancel);

    private static async Task<Checksum> MadeOfAsync(Project project, CancellationToken cancel)
    {
        List<Checksum> parts = [await project.State.GetChecksumAsync(cancel).ConfigureAwait(false)];
        foreach (SourceGeneratedDocument made in (await project.GetSourceGeneratedDocumentsAsync(cancel).ConfigureAwait(false)).OrderBy(d => d.Id.Id))
        {
            parts.Add(await made.State.GetChecksumAsync(cancel).ConfigureAwait(false));
        }
        foreach (ProjectReference reference in project.ProjectReferences.OrderBy(r => r.ProjectId.Id))
        {
            if (project.Solution.GetProject(reference.ProjectId) is { } referenced)
            {
                parts.Add(await Surfaces.OfAsync(referenced, cancel).ConfigureAwait(false));
            }
        }
        return Checksum.Create(parts.ToImmutableArray());
    }

    /// <summary>Lets go of the analyses done of projects the solution no longer has, as a pull begins.</summary>
    public static void LetGoOfGone(Solution solution) => Done.LetGoOfGone(solution);

    /// <summary>A project's analysis: its errors and warnings by document, those in no document apart.</summary>
    internal sealed record Analysis(ImmutableDictionary<DocumentId, ImmutableArray<DiagnosticData>> InDocuments, ImmutableArray<DiagnosticData> InNone);

    /// <summary>A project's analysis being worked out, shared by every ask of the project made of the same. The client lets its asks
    /// go and asks again at each word that the solution moved (its projects loaded, their generators run), and most projects are
    /// then what they were: begun anew each time, a project was analysed twice as it stood. So it goes on for
    /// <see cref="Unasked"/> after the last ask let go, and ends then, or once the project is asked about made of something else.</summary>
    private sealed class UnderWay
    {
        /// <summary>How long it goes on with nobody asking: longer than the next ask takes to come, its generators run first.</summary>
        private static readonly TimeSpan Unasked = TimeSpan.FromSeconds(10);

        /// <summary>At once, by the timer: an end made here would run <c>ended</c>, which takes the caller's lock, under this one's.</summary>
        private static readonly TimeSpan AtOnce = TimeSpan.FromMilliseconds(1);

        private readonly CancellationTokenSource stop = new();
        private int asking = 1;
        private bool overtaken;

        /// <param name="ended">Told what it came to, null for nothing, before any ask hears it.</param>
        public UnderWay(Checksum inputs, Func<CancellationToken, Task<Analysis>> work, Action<UnderWay, Analysis?> ended)
        {
            Inputs = inputs;
            Found = Task.Run(async () =>
            {
                Analysis? found = null;
                try
                {
                    return found = await work(stop.Token).ConfigureAwait(false);
                }
                finally
                {
                    ended(this, found);
                }
            });
            // Its fault is each ask's own to hear, and no one's once all have let go.
            UnawaitedWork.Dismiss(Found);
        }

        /// <summary>The checksum of what it is worked out from.</summary>
        public Checksum Inputs { get; }

        public Task<Analysis> Found { get; }

        /// <summary>Takes one more ask; false where it was stopped already.</summary>
        public bool Join()
        {
            lock (stop)
            {
                if (stop.IsCancellationRequested)
                {
                    return false;
                }
                asking++;
                stop.CancelAfter(Timeout.InfiniteTimeSpan);
                return true;
            }
        }

        public void Leave()
        {
            lock (stop)
            {
                if (--asking == 0)
                {
                    stop.CancelAfter(overtaken ? AtOnce : Unasked);
                }
            }
        }

        /// <summary>The project is asked about made of something else, so nobody asks for this one again: it ends with the last ask it has.</summary>
        public void Overtaken()
        {
            lock (stop)
            {
                overtaken = true;
                if (asking == 0)
                {
                    stop.CancelAfter(AtOnce);
                }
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
            Analysis analysis = await AnalyseAsync(Document.Project, new Part(filter), cancellationToken).ConfigureAwait(false);
            return analysis.InDocuments.TryGetValue(Document.Id, out ImmutableArray<DiagnosticData> found) ? found : [];
        }
    }

    /// <summary>A project's errors and warnings of its analysis that lie in no document of it.</summary>
    private sealed class ProjectSource(Project project, AnalyzerFilter filter) : AbstractProjectDiagnosticSource(project)
    {
        public override async Task<ImmutableArray<DiagnosticData>> GetDiagnosticsAsync(RequestContext context, CancellationToken cancellationToken) =>
            (await AnalyseAsync(Project, new Part(filter), cancellationToken).ConfigureAwait(false)).InNone;
    }
}
