using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

internal static partial class RouteReading
{
    private readonly record struct CallSite(string Name, TextSpan Span);

    // Keep offsets by document. A controller-only project never needs the names of all its invocations.
    private static readonly SolutionKept<ProjectId, CallIndex> Indexes = SolutionKept.ByProject<CallIndex>();

    private sealed class CallIndex
    {
        public DocumentReadsKept<CallSite[]> Registrations { get; } = new();
        public DocumentReadsKept<ILookup<string, TextSpan>> Names { get; } = new();
    }

    private static IEnumerable<CallSite> Sites(SyntaxNode root)
    {
        foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (NameOf(call.Expression) is { } name)
            {
                yield return new CallSite(name, call.Span);
            }
        }
    }

    private static async Task<DocumentReadsKept<CallSite[]>.Read> RegistrationsAsync(Document document, CancellationToken cancel)
    {
        SyntaxNode? root = await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false);
        CallSite[] sites = root is null ? [] : [.. Sites(root)
            .Where(s => MapNames.Contains(s.Name) || MapsControllers(s.Name) || Registers(s.Name))];
        return new(sites, Bound: false);
    }

    private static async Task<DocumentReadsKept<ILookup<string, TextSpan>>.Read> NamesAsync(Document document, CancellationToken cancel)
    {
        SyntaxNode? root = await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false);
        IEnumerable<CallSite> sites = root is null ? [] : Sites(root);
        return new(sites.ToLookup(s => s.Name, s => s.Span, StringComparer.Ordinal), Bound: false);
    }

    private static bool MapsControllers(string name) =>
        name is "MapControllers" or "MapControllerRoute" or "MapDefaultControllerRoute" or "MapAreaControllerRoute";

    /// <summary>Whether a method of the services or the host's builder registers its first type argument as a service that
    /// a handler takes unasked: a scoped, singleton or transient one, a typed HTTP client, or an EF Core context (Aspire's
    /// integrations' AddNpgsqlDbContext among them); never a keyed one, which a handler takes only by its attribute.</summary>
    private static bool Registers(string name) => name is "AddScoped" or "AddSingleton" or "AddTransient" or "TryAddScoped" or "TryAddSingleton"
        or "TryAddTransient" or "AddHttpClient"
        || name.StartsWith("Add", StringComparison.Ordinal) && name.EndsWith("DbContext", StringComparison.Ordinal)
        || name is "AddDbContextPool" or "AddDbContextFactory" or "AddPooledDbContextFactory";

    private sealed class RouteCalls
    {
        private readonly Dictionary<ProjectId, Calls> projects = [];

        public RouteCalls(Solution solution, IReadOnlyList<string>? testProjects)
        {
            Indexes.LetGoOfGone(solution);
            TestProjects = new(testProjects ?? [], PathNames.Comparer);
        }

        public HashSet<string> TestProjects { get; }

        public async Task<Calls> InAsync(Project project, CancellationToken cancel)
        {
            if (projects.TryGetValue(project.Id, out Calls? known))
            {
                return known;
            }

            CallIndex index = Indexes.Of(project.Solution).GetOrAdd(project.Id, static _ => new CallIndex());
            Document[] documents = [.. project.Documents.Where(d => d.FilePath is not null)];
            Calls calls = new(documents, index);
            IReadOnlyList<CallSite[]> registrations = await index.Registrations.OfAsync(
                project,
                documents,
                RegistrationsAsync,
                cancel).ConfigureAwait(false);
            for (int i = 0; i < documents.Length; i++)
            {
                foreach (CallSite site in registrations[i])
                {
                    if (MapsControllers(site.Name))
                    {
                        calls.Controllers.Add(new Site(documents[i], site.Span));
                    }
                    else if (MapNames.Contains(site.Name))
                    {
                        calls.Endpoints.Add(new Site(documents[i], site.Span));
                    }
                    else if (await documents[i].GetSyntaxTreeAsync(cancel).ConfigureAwait(false) is { } tree)
                    {
                        calls.Services.Add((tree, site.Span));
                    }
                }
            }
            projects.Add(project.Id, calls);
            return calls;
        }

        public async Task<IEnumerable<Site>> NamedAsync(Project project, string name, CancellationToken cancel)
        {
            Calls calls = await InAsync(project, cancel).ConfigureAwait(false);
            calls.Names ??= await calls.Index.Names.OfAsync(
                project,
                calls.Documents,
                NamesAsync,
                cancel).ConfigureAwait(false);
            return calls.Named(name);
        }
    }

    private sealed class Calls(Document[] documents, CallIndex index)
    {
        public Document[] Documents { get; } = documents;
        public CallIndex Index { get; } = index;
        public List<Site> Endpoints { get; } = [];
        public List<(SyntaxTree Tree, TextSpan Span)> Services { get; } = [];
        public List<Site> Controllers { get; } = [];
        public List<ControllerMap>? ControllerMaps { get; set; }
        public IReadOnlyList<ILookup<string, TextSpan>>? Names { get; set; }

        public IEnumerable<Site> Named(string name)
        {
            for (int i = 0; i < Documents.Length; i++)
            {
                foreach (TextSpan span in Names![i][name])
                {
                    yield return new Site(Documents[i], span);
                }
            }
        }
    }

    private readonly record struct Site(Document Document, TextSpan Span)
    {
        public async Task<(InvocationExpressionSyntax Call, SemanticModel Model)?> BindAsync(CancellationToken cancel) =>
            await BoundAsync(Document, cancel).ConfigureAwait(false) is { } bound
                && bound.Root.FindNode(Span, getInnermostNodeForTie: true) is InvocationExpressionSyntax invocation
                    ? (invocation, bound.Model)
                    : null;
    }
}
