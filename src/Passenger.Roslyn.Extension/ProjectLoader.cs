using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Composition;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.LanguageServer.Handler;
using Microsoft.CodeAnalysis.LanguageServer.HostWorkspace;
using Microsoft.CodeAnalysis.LanguageServer.HostWorkspace.FileWatching;
using Microsoft.CodeAnalysis.MSBuild;
using Microsoft.CodeAnalysis.Options;
using Microsoft.CodeAnalysis.Shared.TestHooks;
using Microsoft.Extensions.Logging;
using Passenger.Core;
using Passenger.Languages.CSharp;

namespace Passenger.Roslyn.Extension;

// The server's internal types, reached through the publicized assemblies the extension is compiled against.

/// <summary>Projects loaded from the design-time builds Passenger gives (<see cref="Load"/>) or, for a project it names
/// without them or one the server finds changed, asks it for (<see cref="ProjectMethods.Info"/>).</summary>
internal sealed class PassengerProjectLoader : LanguageServerProjectLoader, ILspService
{
    /// <summary>Each project's design-time builds as given, read as its load takes them, so a batch's reading is spread over
    /// the server's parallel loads rather than done one after another in the notification.</summary>
    private readonly ConcurrentDictionary<string, (string Infos, IReadOnlyList<ProjectDiagnostic>? Logged)> given = new(StringComparer.Ordinal);
    private readonly IClientLanguageServerManager client;
    private readonly LspServices services;

    /// <summary>The files each project's last load left out as renamed only in letter case (<see cref="Recased"/>).</summary>
    private readonly ConcurrentDictionary<string, HashSet<string>> recased = new(global::Roslyn.Utilities.PathUtilities.Comparer);

    public PassengerProjectLoader(LspServices services, IGlobalOptionService options, ILoggerFactory loggers, IAsynchronousOperationListenerProvider listeners,
        ServerConfigurationFactory configuration, IBinLogPathProvider binaryLogs, DotnetCliHelper dotnet)
        : base(services, options, loggers, listeners, configuration, binaryLogs, dotnet)
    {
        client = services.GetRequiredService<IClientLanguageServerManager>();
        this.services = services;
        analyzersFollowed = AnalyzersKept.Follow(_workspaceFactory.HostWorkspace);
        IdleCollection.Begin(_logger);
        AnalyzerCopies.Follow(_workspaceFactory.HostProjectFactory.FileChangeWatcher, projects =>
        {
            foreach (string project in projects)
            {
                _projectsToReload.AddWork(project, (int)ProjectReloadPriority.Medium);
            }
        });
    }

    /// <summary>The host workspace followed for as long as the server runs, so its analysis lets go of the analyzers a
    /// project no longer has (<see cref="AnalyzersKept"/>).</summary>
    private readonly IDisposable analyzersFollowed;

    /// <summary>Loads projects, again for those loaded already, and says the load is complete once each has loaded.</summary>
    public async Task Load(LoadProjectsParams request, IProgress<global::Roslyn.LanguageServer.Protocol.WorkDoneProgress> progress)
    {
        if (request.Solution is { } solution)
        {
            _workspaceFactory.HostProjectFactory.SolutionPath = solution;
        }
        if (request.Restore is { } restore)
        {
            Volatile.Write(ref restoredWith, restore);
        }
        await using WorkDoneProgressTracker? tracker = request.Projects.Count > 0 ? new WorkDoneProgressTracker(progress, request.Projects.Count) : null;
        ImmutableArray<LoadedProject>.Builder loading = ImmutableArray.CreateBuilder<LoadedProject>(request.Projects.Count);
        foreach (ProjectToOpen project in request.Projects)
        {
            if (project.Infos is { } infos)
            {
                given[project.Path] = (infos, project.Diagnostics);
                AnalyzerCopies.Building(project.Path, OutputsOf(infos));
            }
            else
            {
                // Named again before its load took what it was given: that is of before what it changed for, so it is asked for.
                given.TryRemove(project.Path, out _);
            }
            // A program found in the folder as the server started, before it was told not to look, is this loader's alone.
            if (project.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                && services.GetService<ILspMiscellaneousFilesWorkspaceProvider>() is Microsoft.CodeAnalysis.LanguageServer.FileBasedPrograms.FileBasedProgramsProjectSystem own)
            {
                await own.TryUnloadProjectAsync(project.Path).ConfigureAwait(false);
            }
            LoadedProject loaded = await BeginLoadingProjectAsync(project.Path).ConfigureAwait(false);
            // One loaded already loads again with what it was given; one just begun is the same work, done once.
            _projectsToReload.AddWork(loaded.ProjectFilePath, (int)ProjectReloadPriority.Medium);
            loading.Add(loaded);
        }
        // As the server's own solution/open does, then until the reloads asked for here are done too.
        await WaitForProjectLoadsAsync(loading.MoveToImmutable(), tracker).ConfigureAwait(false);
        await ReloadsDoneAsync().ConfigureAwait(false);
        await ProjectInitializationHandler.SendProjectInitializationCompleteNotificationAsync(client).ConfigureAwait(false);
    }

    /// <summary>Takes projects out of the solution: what references one reads its assembly from now on, as a project never
    /// loaded is read. Whether it held any of them.</summary>
    public async Task<bool> Unload(UnloadProjectsParams request)
    {
        bool held = false;
        foreach (string project in request.Projects)
        {
            given.TryRemove(project, out _);
            AnalyzerCopies.LetGo(project);
            held |= await TryUnloadProjectAsync(project).ConfigureAwait(false);
        }
        return held;
    }

    /// <summary>Loads again the projects that hold any of the files as documents, which lets go of those gone from disk, and
    /// says how many once they have.</summary>
    public async Task<int> LetGoAsync(IReadOnlyList<string> paths)
    {
        Solution solution = _workspaceFactory.HostWorkspace.CurrentSolution;
        HashSet<string> holding = new(StringComparer.Ordinal);
        foreach (string path in paths)
        {
            foreach (DocumentId document in SyntaxReads.DocumentIdsOf(solution, path))
            {
                if (solution.GetProject(document.ProjectId)?.FilePath is { } project)
                {
                    holding.Add(project);
                }
            }
        }
        if (holding.Count == 0)
        {
            return 0;
        }
        foreach (string project in holding)
        {
            _projectsToReload.AddWork(project, (int)ProjectReloadPriority.Medium);
        }
        await ReloadsDoneAsync().ConfigureAwait(false);
        return holding.Count;
    }

    /// <summary>Until the server's reload queue has run every batch it was given, a batch's failure included: each batch
    /// chains the next onto the queue's task, so a task that is still the queue's once done was the last.</summary>
    private async Task ReloadsDoneAsync()
    {
        Task last;
        do
        {
            last = _projectsToReload._updateTask;
            await Task.WhenAny(last).ConfigureAwait(false);
        }
        while (!ReferenceEquals(last, _projectsToReload._updateTask));
    }

    /// <summary>Says in the server's log what a deletion's projects did before the server was told of it.</summary>
    public void LetGo(int projects, int files, TimeSpan took) =>
        _logger.LogInformation("{Projects} project(s) holding {Files} file(s) gone from disk loaded again without them in {Seconds:0.00} s, then told they are gone", projects, files, took.TotalSeconds);

    /// <summary>The global properties the server's restores are given, as the last load said (<see cref="LoadProjectsParams.Restore"/>).</summary>
    private IReadOnlyDictionary<string, string> restoredWith = new Dictionary<string, string>();

    /// <summary>What a load restores: the projects of the solution open restored with the solution, whose restore leaves
    /// its MSBuild nodes with the server, those it passes over together (<see cref="RestoredTogether"/>), and the rest on their
    /// own; each under the folder's build configuration, given the dotnet restore the server starts through its environment
    /// (<see cref="RestoreEnvironment"/>), and begun once nothing of Passenger's restores them too.</summary>
    public override async ValueTask<ImmutableArray<string>> GetPathsToRestoreAsync(ImmutableArray<string> projectsThatNeedRestore, CancellationToken cancellationToken)
    {
        // The restore is the last a batch of loads does, so its end is the batch's, however it went.
        Task batch = _projectsToReload._updateTask;
        ServerRestore restore = new(Interlocked.Increment(ref restores));
        RestoreTurn turn = await client.SendRequestAsync<ServerRestore, RestoreTurn>(ProjectMethods.Restore, restore, cancellationToken).ConfigureAwait(false);
        // It fails only where Passenger is gone, which lets go of the turn itself.
        UnawaitedWork.Dismiss(TellEndedAsync(batch, restore));
        HashSet<string> leftOut = new(turn.LeftOut, global::Roslyn.Utilities.PathUtilities.Comparer);
        ImmutableArray<string> apart = [.. projectsThatNeedRestore.Where(leftOut.Contains).Order(StringComparer.Ordinal)];
        ImmutableArray<string> paths = await PathsToRestoreAsync(projectsThatNeedRestore, leftOut, cancellationToken).ConfigureAwait(false);
        if (apart.Length == 0 || _workspaceFactory.HostProjectFactory.SolutionPath is not { } solution)
        {
            return [.. paths, .. apart];
        }
        try
        {
            return [.. paths, RestoredTogether.PathOf(solution, apart, Path.GetTempPath(), Write)];
        }
        catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(unwritten, "The {Count} project(s) the solution's restore passes over are restored one by one", apart.Length);
            return [.. paths, .. apart];
        }
    }

    private static void Write(string file, string text)
    {
        using StreamWriter written = new(new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.Read));
        written.Write(text);
    }

    /// <summary>How many restores the server has asked for.</summary>
    private int restores;

    private async Task TellEndedAsync(Task batch, ServerRestore restore)
    {
        await batch.Ended().ConfigureAwait(false);
        await client.SendNotificationAsync(ProjectMethods.RestoreEnded, restore, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>What restores the projects but those <paramref name="leftOut"/> of the solution's build.</summary>
    private async ValueTask<ImmutableArray<string>> PathsToRestoreAsync(ImmutableArray<string> projectsThatNeedRestore, HashSet<string> leftOut, CancellationToken cancellationToken)
    {
        RestoreEnvironment.Give(Volatile.Read(ref restoredWith));
        foreach (string project in projectsThatNeedRestore.Where(packagesGone.ContainsKey))
        {
            packagesGone[project] = true;
            // The next batch, which waits for this restore: its assets may come out as they were, which the server loads nothing for.
            _projectsToReload.AddWork(project, (int)ProjectReloadPriority.Medium);
        }
        projectsThatNeedRestore = projectsThatNeedRestore.RemoveAll(leftOut.Contains);
        if (_workspaceFactory.HostProjectFactory.SolutionPath is not { } solution || HoldsSite(solution))
        {
            return projectsThatNeedRestore;
        }
        ImmutableHashSet<string> inSolution;
        try
        {
            inSolution = (await SolutionFileReader.ReadSolutionFileAsync(solution, DiagnosticReportingMode.Throw, cancellationToken).ConfigureAwait(false)).Item2
                .Select(p => p.ProjectPath).ToImmutableHashSet(global::Roslyn.Utilities.PathUtilities.Comparer);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            _logger.LogWarning(error, "Unable to read solution '{SolutionPath}' to determine restore scope; restoring {ProjectCount} project(s) individually.", solution, projectsThatNeedRestore.Length);
            return projectsThatNeedRestore;
        }
        ImmutableArray<string> outside = [.. projectsThatNeedRestore.Where(p => !inSolution.Contains(p))];
        return outside.Length == projectsThatNeedRestore.Length ? projectsThatNeedRestore
            : [GoneProjects.Filter(solution, Path.GetTempPath(), Write)?.Path ?? solution, .. outside];
    }

    /// <summary>Whether a solution lists a web site of no project file, by which .NET's own MSBuild refuses the solution whole (MSB4249).</summary>
    private static bool HoldsSite(string solution)
    {
        const string Kind = "E24C65DC-7377-472B-9ABA-BC803B73C61A";
        try
        {
            return File.ReadAllText(solution).Contains(Kind, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Public as the publicized base declares it; the runtime takes a public override of a protected method.
    public override async Task<RemoteProjectLoadResult?> TryLoadProjectInMSBuildHostAsync(BuildHostProcessManager buildHostProcessManager, string projectPath, CancellationToken cancellationToken)
    {
        if (given.TryRemove(projectPath, out (string Infos, IReadOnlyList<ProjectDiagnostic>? Logged) held))
        {
            return Loaded(projectPath, Read(held.Infos), held.Logged);
        }
        ProjectInfoResult answer = await client.SendRequestAsync<ProjectInfoParams, ProjectInfoResult>(ProjectMethods.Info, new ProjectInfoParams(projectPath), cancellationToken).ConfigureAwait(false);
        if (answer.Infos is null)
        {
            // What MSBuild said of a project file that does not read, with its code and place, else why there is no build.
            return Result(projectPath, [], answer.Diagnostics is { Count: > 0 } said ? Logged(said)
                : [new DiagnosticLogItem(DiagnosticLogItemKind.Error, answer.Problem ?? "Passenger's project host gave no design-time build", projectPath)]);
        }
        return Loaded(projectPath, Read(answer.Infos), answer.Diagnostics);
    }

    /// <summary>The projects whose packages were gone from the package folders as they last loaded, each to be restored by the
    /// batch that loaded it, and whether that restore was asked: the load after it says what is still gone.</summary>
    private readonly ConcurrentDictionary<string, bool> packagesGone = new(global::Roslyn.Utilities.PathUtilities.Comparer);

    /// <summary>What the server loads of a project's builds. One whose packages are gone since its last restore is given no
    /// assets file, without which the server restores it (it reads the assets alone, which still name every package), and one
    /// warning that it is to be restored in place of all its builds logged without them: the load after the restore says what
    /// still stands.</summary>
    private RemoteProjectLoadResult Loaded(string projectPath, ProjectFileInfo[] infos, IReadOnlyList<ProjectDiagnostic>? logged)
    {
        bool restored = packagesGone.TryRemove(projectPath, out bool asked) && asked;
        if (restored || logged?.FirstOrDefault(d => d is { Error: true, PackageGone: true }) is not { } gone
            || !GlobalOptionService.GetOption(LanguageServerProjectSystemOptionsStorage.EnableAutomaticRestore))
        {
            return Result(projectPath, infos, Logged(FirstRestored(projectPath, infos) ? [.. (logged ?? []).Where(d => d.Error)] : logged));
        }
        packagesGone[projectPath] = false;
        return Result(projectPath, [.. infos.Select(i => i with { ProjectAssetsFilePath = null })],
            [new DiagnosticLogItem(DiagnosticLogItemKind.Warning, ProjectDiagnostic.ToRestore + gone.Logged, projectPath)]);
    }

    /// <summary>The projects last loaded with no restore of theirs on disk.</summary>
    private readonly ConcurrentDictionary<string, bool> unrestored = new(global::Roslyn.Utilities.PathUtilities.Comparer);

    /// <summary>Whether a load is the one before the project's first restore, which the server begins as its batch ends: its warnings
    /// are of what that restore brings (.NET Framework's reference assemblies), and the load after it makes again those that
    /// still hold. A restore that failed says so itself.</summary>
    private bool FirstRestored(string projectPath, ProjectFileInfo[] infos)
    {
        if (!infos.Any(i => i.ProjectAssetsFilePath is { Length: > 0 } assets && !File.Exists(assets)))
        {
            unrestored.TryRemove(projectPath, out _);
            return false;
        }
        return unrestored.TryAdd(projectPath, true) && GlobalOptionService.GetOption(LanguageServerProjectSystemOptionsStorage.EnableAutomaticRestore);
    }

    /// <summary>What the builds logged, as the server's log items, each with its code and place (<see cref="ProjectDiagnostic.Logged"/>):
    /// an error of the project's last restore, or of a package gone since, a warning, as the server loads nothing of a project
    /// whose load met an error, so would never restore it again.</summary>
    private static DiagnosticLogItem[] Logged(IReadOnlyList<ProjectDiagnostic>? logged) =>
        [.. (logged ?? []).Select(d => new DiagnosticLogItem(d is { Error: true, Restored: false, PackageGone: false } ? DiagnosticLogItemKind.Error : DiagnosticLogItemKind.Warning, d.Logged, d.Project))];

    private RemoteProjectLoadResult Result(string projectPath, ProjectFileInfo[] infos, DiagnosticLogItem[] problems)
    {
        Dictionary<string, bool> deep = new(StringComparer.Ordinal);
        AnalyzerCopies.Building(projectPath, infos.SelectMany(i => (string?[])[i.OutputFilePath, i.IntermediateOutputFilePath]));
        string[][] arguments = AnalyzerCopies.Given(projectPath, [.. infos.Select(i => (Path.GetDirectoryName(i.FilePath) ?? ".", WithAnalyzersOfCalled(i)))]);
        // Depth is read by C#'s parser alone, so only a C# project's files are left out for it.
        ProjectFileInfo[] read = [.. infos.Select((info, at) => info.Language == LanguageNames.CSharp
            ? info with { Documents = [.. info.Documents.Where(d => !TooDeep(d.FilePath, info, deep))], CommandLineArgs = arguments[at] }
            : info with { CommandLineArgs = arguments[at] })];
        DiagnosticLogItem[] said = [.. problems, .. deep.Where(d => d.Value).Select(d => new DiagnosticLogItem(DiagnosticLogItemKind.Warning,
            $"{Path.GetFileName(d.Key)} is nested too deeply for the C# language server to read, so it is left out and what it declares reads as missing", projectPath))];
        return Made(projectPath, Recased(projectPath, read), said);
    }

    /// <summary>A project's builds without each file renamed only in letter case from one the project holds that they no
    /// longer name, the project loading again once it has let go of the old name: the server adds a load's new files before
    /// it lets go of those gone, and its files' paths compare ignoring case, so such a rename (myClass.cs to MyClass.cs)
    /// would fail the load for good. Each load judges what the project holds as it runs, whichever loads went before; a
    /// file the load before left out, its old name still held, is the server's to take.</summary>
    private ProjectFileInfo[] Recased(string projectPath, ProjectFileInfo[] infos)
    {
        HashSet<string> left = recased.TryRemove(projectPath, out HashSet<string>? before) ? before : [];
        HashSet<string> held = new(StringComparer.Ordinal);
        foreach (Project project in _workspaceFactory.HostWorkspace.CurrentSolution.Projects.Where(p => global::Roslyn.Utilities.PathUtilities.Comparer.Equals(p.FilePath, projectPath)))
        {
            held.UnionWith(project.Documents.Concat<TextDocument>(project.AdditionalDocuments).Select(d => d.FilePath).OfType<string>());
        }
        HashSet<string> named = new(infos.SelectMany(i => i.Documents.Concat(i.AdditionalDocuments)).Select(d => d.FilePath), StringComparer.Ordinal);
        ILookup<string, string> heldAnyCase = held.ToLookup(path => path, StringComparer.OrdinalIgnoreCase);
        HashSet<string> leaving = new(named.Where(path => !held.Contains(path) && !left.Contains(path) && heldAnyCase[path].Any(old => !named.Contains(old))), StringComparer.Ordinal);
        if (leaving.Count == 0)
        {
            return infos;
        }
        recased[projectPath] = leaving;
        _logger.LogInformation("{Project} loads without {Files}, renamed in letter case alone from a file it holds, then again with them",
            Path.GetFileName(projectPath), string.Join(", ", leaving.Select(Path.GetFileName)));
        _projectsToReload.AddWork(projectPath, (int)ProjectReloadPriority.Medium);
        return [.. infos.Select(i => i with { Documents = [.. i.Documents.Where(d => !leaving.Contains(d.FilePath))], AdditionalDocuments = [.. i.AdditionalDocuments.Where(d => !leaving.Contains(d.FilePath))] })];
    }

    /// <summary>Whether a C# file goes past the brackets a parser is given, which ends the server where it goes deeper than
    /// its stack: each file read once for all of a project's frameworks, one that can't be read left to the server. Read
    /// sharing its deletion, so a folder moving or going on Windows never waits on the read.</summary>
    private static bool TooDeep(string path, ProjectFileInfo info, Dictionary<string, bool> deep)
    {
        if (deep.TryGetValue(path, out bool known))
        {
            return known;
        }
        string text;
        try
        {
            using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new(file);
            text = reader.ReadToEnd();
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return deep[path] = false;
        }
        // The text as it stands goes first, on this thread: real code passes it.
        return deep[path] = DeepText.TooDeep(text, csharp: true) && DeepText.Read(text.Length, () =>
            CodeBrackets.DeepAt(Microsoft.CodeAnalysis.Text.SourceText.From(text), Parsing(info)) is not null);
    }

    /// <summary>The analyzers Passenger gives a project whose methods are called by their names alone, carried beside the extension
    /// (Passenger.Unity.Analyzers, ASP.NET's among them).</summary>
    private static readonly string AnalyzersOfCalled = Path.Combine(Path.GetDirectoryName(typeof(PassengerProjectLoader).Assembly.Location) ?? ".", "Passenger.Unity.Analyzers.dll");

    /// <summary>A build's compiler arguments, those of a project Unity generated (its capability Unity) or of .NET Framework's ASP.NET with
    /// Passenger's analyzers for their ways after them, where they are carried.</summary>
    private static string[] WithAnalyzersOfCalled(ProjectFileInfo info) =>
        (info.ProjectCapabilities.Contains("Unity", StringComparer.OrdinalIgnoreCase) || IsAspNet(info)) && File.Exists(AnalyzersOfCalled)
            ? [.. info.CommandLineArgs, $"-analyzer:{AnalyzersOfCalled}"]
            : info.CommandLineArgs;

    /// <summary>Whether a build is compiled with .NET Framework's System.Web; .NET's own assembly of that name holds nothing of it.</summary>
    private static bool IsAspNet(ProjectFileInfo info) => info.Language == LanguageNames.CSharp && info.TargetFrameworkIdentifier == ".NETFramework"
        && info.CommandLineArgs.Any(a => a.TrimEnd('"').EndsWith("System.Web.dll", StringComparison.OrdinalIgnoreCase));

    /// <summary>What a framework's build parses its files with: its preprocessor symbols and C# version.</summary>
    private static Microsoft.CodeAnalysis.CSharp.CSharpParseOptions Parsing(ProjectFileInfo info) =>
        Microsoft.CodeAnalysis.CSharp.CSharpCommandLineParser.Default.Parse(info.CommandLineArgs, Path.GetDirectoryName(info.FilePath) ?? ".", sdkDirectory: null).ParseOptions;

    private RemoteProjectLoadResult Made(string projectPath, ProjectFileInfo[] infos, DiagnosticLogItem[] problems) => new()
    {
        ProjectFileInfos = ImmutableArray.Create(infos),
        DiagnosticLogItems = ImmutableArray.Create(problems),
        ProjectRestorePath = projectPath,
        ProjectFactory = _workspaceFactory.HostProjectFactory,
        // A file-based program's project is named by its C# file.
        IsFileBasedProgram = projectPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase),
        IsMiscellaneousFile = false,
        HasFileBasedAppDirectives = projectPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase),
        HasAllInformation = true,
        PreferredBuildHostKind = BuildHostProcessKind.NetCore,
        ActualBuildHostKind = BuildHostProcessKind.NetCore,
    };

    /// <summary>Design-time builds read from the JSON Passenger's host writes (Roslyn's ProjectFileInfo), what they say their
    /// reference assemblies stand for taken as they are (<see cref="BuiltSources"/>).</summary>
    private static ProjectFileInfo[] Read(string json)
    {
        BuiltSources.Built(json);
        return JsonSerializer.Deserialize<ProjectFileInfo[]>(json, JsonSettings.SingleLineSerializerOptions) ?? [];
    }

    /// <summary>What a project's design-time builds say it builds, read alone, so the analyzers any project of a load loads
    /// from another's build are known before either loads (<see cref="AnalyzerCopies"/>).</summary>
    private static IEnumerable<string?> OutputsOf(string json) =>
        (JsonSerializer.Deserialize<BuiltOutputs[]>(json, OutputsRead) ?? []).SelectMany(o => (string?[])[o.OutputFilePath, o.IntermediateOutputFilePath]);

    /// <summary>The server's options for reading a ProjectFileInfo, its members' names taken in any case.</summary>
    private static readonly JsonSerializerOptions OutputsRead = new(JsonSettings.SingleLineSerializerOptions) { PropertyNameCaseInsensitive = true };

    /// <summary>The outputs of a ProjectFileInfo, as its JSON names them.</summary>
    private sealed record BuiltOutputs(string? OutputFilePath, string? IntermediateOutputFilePath);
}

[ExportCSharpVisualBasicLspServiceFactory(typeof(PassengerProjectLoader), WellKnownLspServerKinds.Any)]
[Shared]
internal sealed class PassengerProjectLoaderFactory : ILspServiceFactory
{
    private readonly IGlobalOptionService options;
    private readonly IAsynchronousOperationListenerProvider listeners;
    private readonly ServerConfigurationFactory configuration;

    [ImportingConstructor]
    public PassengerProjectLoaderFactory(IGlobalOptionService options, IAsynchronousOperationListenerProvider listeners, ServerConfigurationFactory configuration)
    {
        this.options = options;
        this.listeners = listeners;
        this.configuration = configuration;
    }

    public ILspService CreateILspService(LspServices lspServices, WellKnownLspServerKinds serverKind) =>
        new PassengerProjectLoader(lspServices, options, lspServices.GetRequiredService<ILoggerFactory>(), listeners, configuration,
            lspServices.GetRequiredService<IBinLogPathProvider>(), lspServices.GetRequiredService<DotnetCliHelper>());
}

/// <summary><see cref="ProjectMethods.Load"/>: loads the projects named, through <see cref="PassengerProjectLoader"/>, its
/// progress reported to the client.</summary>
[Method(ProjectMethods.Load)]
internal sealed class LoadProjectsHandler(PassengerProjectLoader loader, WorkDoneProgressManager progress) : ILspServiceNotificationHandler<LoadProjectsParams>
{
    public bool MutatesSolutionState => false;

    public bool RequiresLSPSolution => false;

    public async Task HandleNotificationAsync(LoadProjectsParams request, RequestContext requestContext, CancellationToken cancellationToken)
    {
        int count = request.Projects.Count;
        string loading = string.Format(System.Globalization.CultureInfo.CurrentCulture, LanguageServerResources.Loading_0_projects, count);
        await using IWorkDoneProgressReporter reporter = await progress.CreateWorkDoneProgressAsync(reportProgressToClient: true, loading, loading,
            string.Format(System.Globalization.CultureInfo.CurrentCulture, LanguageServerResources.Loaded_0_projects, count), clientCanCancel: false, cancellationToken).ConfigureAwait(false);
        await loader.Load(request, reporter).ConfigureAwait(false);
    }
}

[ExportCSharpVisualBasicLspServiceFactory(typeof(LoadProjectsHandler), WellKnownLspServerKinds.Any)]
[Shared]
internal sealed class LoadProjectsHandlerFactory : ILspServiceFactory
{
    [ImportingConstructor]
    public LoadProjectsHandlerFactory()
    {
    }

    public ILspService CreateILspService(LspServices lspServices, WellKnownLspServerKinds serverKind) =>
        new LoadProjectsHandler(lspServices.GetRequiredService<PassengerProjectLoader>(), lspServices.GetRequiredService<WorkDoneProgressManager>());
}

/// <summary><see cref="ProjectMethods.Unload"/>: projects let go of, through <see cref="PassengerProjectLoader"/>.</summary>
[Method(ProjectMethods.Unload)]
internal sealed class UnloadProjectsHandler(PassengerProjectLoader loader) : ILspServiceRequestHandler<UnloadProjectsParams, bool>
{
    public bool MutatesSolutionState => false;

    public bool RequiresLSPSolution => false;

    public Task<bool> HandleRequestAsync(UnloadProjectsParams request, RequestContext context, CancellationToken cancellationToken) => loader.Unload(request);
}

[ExportCSharpVisualBasicLspServiceFactory(typeof(UnloadProjectsHandler), WellKnownLspServerKinds.Any)]
[Shared]
internal sealed class UnloadProjectsHandlerFactory : ILspServiceFactory
{
    [ImportingConstructor]
    public UnloadProjectsHandlerFactory()
    {
    }

    public ILspService CreateILspService(LspServices lspServices, WellKnownLspServerKinds serverKind) => new UnloadProjectsHandler(lspServices.GetRequiredService<PassengerProjectLoader>());
}

/// <summary><see cref="ProjectMethods.Deleted"/>: files gone from disk taken as workspace/didChangeWatchedFiles once the
/// projects holding them have loaded again without them (<see cref="PassengerProjectLoader.LetGoAsync"/>).</summary>
[Method(ProjectMethods.Deleted)]
internal sealed class FilesDeletedHandler(PassengerProjectLoader loader, LspDidChangeWatchedFilesHandler watched)
    : ILspServiceNotificationHandler<global::Roslyn.LanguageServer.Protocol.DidChangeWatchedFilesParams>
{
    public bool MutatesSolutionState => false;

    public bool RequiresLSPSolution => false;

    public async Task HandleNotificationAsync(global::Roslyn.LanguageServer.Protocol.DidChangeWatchedFilesParams request, RequestContext requestContext, CancellationToken cancellationToken)
    {
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            int projects = await loader.LetGoAsync([.. request.Changes.Select(change => change.Uri.GetDocumentFilePathFromUri())]).ConfigureAwait(false);
            if (projects > 0)
            {
                loader.LetGo(projects, request.Changes.Length, System.Diagnostics.Stopwatch.GetElapsedTime(began));
            }
        }
        finally
        {
            // Taken as gone whatever the loads came to.
            await ((Microsoft.CommonLanguageServerProtocol.Framework.INotificationHandler<global::Roslyn.LanguageServer.Protocol.DidChangeWatchedFilesParams, RequestContext>)watched)
                .HandleNotificationAsync(request, requestContext, cancellationToken).ConfigureAwait(false);
        }
    }
}

[ExportCSharpVisualBasicLspServiceFactory(typeof(FilesDeletedHandler), WellKnownLspServerKinds.Any)]
[Shared]
internal sealed class FilesDeletedHandlerFactory : ILspServiceFactory
{
    [ImportingConstructor]
    public FilesDeletedHandlerFactory()
    {
    }

    public ILspService CreateILspService(LspServices lspServices, WellKnownLspServerKinds serverKind) =>
        new FilesDeletedHandler(lspServices.GetRequiredService<PassengerProjectLoader>(), lspServices.GetRequiredService<LspDidChangeWatchedFilesHandler>());
}

/// <summary><see cref="ProjectMethods.Ready"/>: answered by a server that has Passenger's loader, with the words its log
/// says a project loaded in, a batch of loads ended in and a restore in, in its own language.</summary>
[Method(ProjectMethods.Ready)]
internal sealed class LoaderReadyHandler : ILspServiceRequestHandler<LoaderReadyParams, LoaderReady>
{
    public bool MutatesSolutionState => false;

    public bool RequiresLSPSolution => false;

    public Task<LoaderReady> HandleRequestAsync(LoaderReadyParams request, RequestContext context, CancellationToken cancellationToken) =>
        Task.FromResult(new LoaderReady(LanguageServerResources.Successfully_completed_load_of_0, LanguageServerResources.Completed_reload_of_0_projects_in_1)
        {
            Restore = new RestoreWords(LanguageServerResources.Restore, LanguageServerResources.Restoring_0, LanguageServerResources.Running_dotnet_restore_on_0,
                LanguageServerResources.Failed_to_run_restore_on_0, LanguageServerResources.Restore_complete),
        });
}

/// <summary>What <see cref="ProjectMethods.Ready"/> is asked with: nothing.</summary>
internal sealed record LoaderReadyParams;

[ExportCSharpVisualBasicLspServiceFactory(typeof(LoaderReadyHandler), WellKnownLspServerKinds.Any)]
[Shared]
internal sealed class LoaderReadyHandlerFactory : ILspServiceFactory
{
    [ImportingConstructor]
    public LoaderReadyHandlerFactory()
    {
    }

    public ILspService CreateILspService(LspServices lspServices, WellKnownLspServerKinds serverKind) => new LoaderReadyHandler();
}
