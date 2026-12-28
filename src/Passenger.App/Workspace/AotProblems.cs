using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.MSBuild;
using Passenger.App.Packages;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>What won't work in the folder's apps once published with native AOT, in every file, open or not: what the compiler
/// found as they were last built (<see cref="AotReadiness"/>), at the calls that bring it in or at its package's reference, and
/// the endpoints whose JSON types the app doesn't know, which no compiler tells of. A folder with no such app costs a look at its
/// projects' properties. First of all stands what an app can't be published on this machine for want of.</summary>
public sealed class AotProblems(ProjectSession session, EditorArea editors) : LookedAgain<Problem>
{
    /// <summary>Whether any app was looked through, so an empty list says that nothing was found.</summary>
    public bool HasLooked { get; private set; }

    /// <summary>The endpoints that answer with an error, as last read.</summary>
    public IReadOnlyList<JsonEndpoint> Endpoints { get; private set; } = [];

    /// <summary>What a person is told as a project is about to be published: how much is known not to work; nothing where nothing is.</summary>
    public IReadOnlyList<Words> BeforePublish(string project)
    {
        int endpoints = Endpoints.Count(e => PathNames.Same(e.Project, project));
        AotProgram? program = session.AotReadiness.Now.FirstOrDefault(p => PathNames.Same(p.Project, project));
        return [.. session.MissingAotTools.Now.Where(m => PathNames.Same(m.Project, project)).Select(m => m.Said), .. new[]
        {
            program is null || program.Findings.Count == 0 ? null : program.Partial ? CutShort(program) : PackagesWords.AotBeforePublish(count: program.Findings.Count),
            endpoints == 0 ? null : PackagesWords.AotEndpointsBeforePublish(count: endpoints),
        }.OfType<Words>()];
    }

    /// <summary>The endpoints of one file, as its text stands at the language server.</summary>
    public async Task<IReadOnlyList<JsonEndpoint>> EndpointsInAsync(string path, CancellationToken cancel) =>
        session.ProjectOf(path) is { } project && HasNoReflection(project) ? await AskAsync([project.Path], path, cancel) : [];

    /// <summary>An endpoint's finding, in words.</summary>
    public static Words Said(JsonEndpoint endpoint) => PackagesWords.AotEndpointUntold(types: Plural.Listed([.. endpoint.Types.Select(t => Words.Code(t))]));

    /// <summary>Whether a project is an app for native AOT whose JSON is read and written with no reflection, as it is unless the
    /// project says otherwise.</summary>
    private static bool HasNoReflection(ProjectModel project) => project.Exists && Says(project, MSBuildNames.PublishAot, "true") && !Says(project, MSBuildNames.JsonReflection, "true");

    private static bool Says(ProjectModel project, string property, string value) => string.Equals(project.Property(property), value, StringComparison.OrdinalIgnoreCase);

    private async Task<IReadOnlyList<JsonEndpoint>> AskAsync(IReadOnlyList<string> projects, string? path, CancellationToken cancel)
    {
        if (projects.Count == 0 || session.CSharp is not { IsReady: true, Session: { } server })
        {
            return [];
        }
        try
        {
            return (await server.ExtensionAsync<JsonEndpointsFound>(Handlers.JsonEndpoints, new JsonEndpointsAsked(projects, path), cancel)).Endpoints;
        }
        catch (LanguageServerFailed)
        {
            // Asked again as the code next changes.
            return [];
        }
    }

    protected override async Task<IReadOnlyList<Problem>> FindAsync()
    {
        IReadOnlyList<AotProgram> programs = session.AotReadiness.Now;
        IReadOnlyList<ProjectModel> projects = session.Projects;
        // Which are asked about is worked out there: a look comes with every change of a web project's code.
        Endpoints = await AskAsync(await BackgroundWork.Run(() => projects.Where(HasNoReflection).Select(p => p.Path).ToArray()), null, CancellationToken.None);
        IReadOnlyList<MissingAotTool> tools = session.MissingAotTools.Now;
        HasLooked = programs.Count > 0 || Endpoints.Count > 0 || tools.Count > 0;
        if (!HasLooked)
        {
            return [];
        }
        IReadOnlyList<JsonEndpoint> endpoints = Endpoints;
        UnstatedPackage[] unplaced = [.. session.UnstatedPackages.Now.Where(p => p.Found is { Unplaced: > 0 })];
        Dictionary<string, string> owners = programs.SelectMany(p => p.Sources.Keys).Concat(endpoints.Select(e => e.Path)).Distinct(PathNames.Comparer)
            .ToDictionary(p => p, p => session.ProjectOf(p)?.Name ?? string.Empty, PathNames.Comparer);
        Dictionary<string, TextSnapshot> edited = session.AotReadiness.Edits;
        Func<string, TextSnapshot?> texts = ServerPlaces.Texts(editors);
        return await BackgroundWork.Run<IReadOnlyList<Problem>>(() =>
        [
            .. tools.Select(t => OfProject(t.Project, t.Said, null)),
            .. programs.Where(p => p.Partial).Select(p => OfProject(p.Project, CutShort(p), null)),
            .. unplaced.Select(p => OfProject(p.Project, p.Said, MSBuildDocument.PlaceOf(p.Project, p.BroughtBy.DefaultIfEmpty(p.Id)))),
            .. endpoints.Select(e => At(e.Path, new LspPosition(e.Start.Line, e.Start.Character), Said(e), null, ProblemSeverity.Warning)),
            .. programs.SelectMany(p => p.Sources.Keys).Distinct(PathNames.Comparer).SelectMany(path => texts(path) is { } text
                ? AotReadiness.In(path, [.. programs.Where(p => p.Sources.ContainsKey(path))], edited.GetValueOrDefault(path), text)
                    .Select(e => At(path, e.At.Start, e.Said, e.Code, e.Stale ? ProblemSeverity.Message : ProblemSeverity.Warning)) : []),
        ]);

        Problem At(string path, LspPosition at, Words said, string? code, ProblemSeverity severity) =>
            new(severity, said.English, code, path, ServerPlaces.PositionOf(texts(path), at), owners[path] is { Length: > 0 } owner ? owner : null) { Worded = said };
    }

    private static Problem OfProject(string project, Words said, TextPosition? at) =>
        new(ProblemSeverity.Warning, said.English, null, project, at ?? new TextPosition(0, 0), Path.GetFileNameWithoutExtension(project)) { Worded = said, Unplaced = at is null };

    private Words CutShort(AotProgram program) =>
        PackagesWords.AotCutShort(project: Words.Verbatim(Path.GetFileNameWithoutExtension(program.Project)), size: Sizes.Words(session.AotReadiness.Bound), count: program.Findings.Count);

    /// <summary>Whether an app had been looked through as last compared: the first look's finding nothing is news too.</summary>
    private bool hadLooked;

    protected override bool Same(IReadOnlyList<Problem> one, IReadOnlyList<Problem> other)
    {
        bool same = hadLooked == HasLooked && one.SequenceEqual(other);
        hadLooked = HasLooked;
        return same;
    }
}
