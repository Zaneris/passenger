using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Evaluation.Context;
using Microsoft.Build.Exceptions;
using Microsoft.Build.Execution;
using Microsoft.Build.Framework;
using Passenger.Core;

namespace Passenger.Host;

/// <summary>Design-time builds for Roslyn's server: each project (each target framework of a multi-targeted one) built to
/// its compiler's command line without compiling, with its documents, additional files, .editorconfig files and outputs,
/// written as the ProjectFileInfo the server's project loader reads. One session at a time uses MSBuild's nodes
/// (half the processors; none with an old MSBuild, <see cref="Formats"/>), yielding after the projects of the file shown
/// if another request waits.</summary>
internal static class DesignTimeBuilds
{
    /// <summary>The global properties of a design-time build that runs the compiler's task for its command line, alone.</summary>
    private static readonly Dictionary<string, string> Defaults = new(StringComparer.OrdinalIgnoreCase)
    {
        [MSBuildNames.DesignTimeBuild] = "true",
        ["NonExistentFile"] = "__NonExistentSubDir__\\__NonExistentFile__",
        ["BuildProjectReferences"] = "false",
        ["BuildingProject"] = "false",
        ["ProvideCommandLineArgs"] = "true",
        ["SkipCompilerExecution"] = "true",
        ["ContinueOnError"] = "ErrorAndContinue",
        ["ShouldUnsetParentConfigurationAndPlatform"] = "false",
        // Else Compile's dependencies make (and on macOS sign) obj/…/apphost, which a build beside this one makes too. Never
        // UseAppHost=false, which every build this one runs takes, and a self-contained one refuses (NETSDK1067).
        ["ComputeNETCoreBuildOutputFiles"] = "false",
        // Unity.Sdk's IL post-processing (Unity's MSBuild mode) runs after Compile on the assembly no design-time build makes.
        ["SkipILPostProcessing"] = "true",
    };

    /// <summary>One build session at a time: MSBuild's build manager is the process's.</summary>
    private static readonly SemaphoreSlim Session = new(1, 1);
    private static int waiting;

    /// <summary>The design-time builds that generate XAML's output or a .resx's strongly typed class in obj/ and the IDE's
    /// own builds holding them off (<see cref="HoldAsync"/>) take turns: both write WPF's obj/…/App.g.cs, Avalonia's
    /// obj/…/Avalonia/resources and the resources' .resources and classes, which Windows lets one writer open at a time, and
    /// would rewrite them under the other's compiler. Other design-time builds write nothing a build reads, and never wait.</summary>
    private static readonly object Turns = new();

    /// <summary>The targets a design-time build runs that write what the project's build then reads: WPF's markup
    /// compilation, and Avalonia's resources (before CoreCompile, so in a design-time build too, unless up to date).</summary>
    private static readonly string[] Generating = [MSBuildNames.DesignTimeMarkupCompilation, "GenerateAvaloniaResources"];

    private static readonly List<string> Running = [];
    private static int holds;
    private static TaskCompletionSource unheld = Completed();
    private static TaskCompletionSource idle = Completed();

    private static volatile NodeReach reach;

    /// <summary>Whether the MSBuild loaded hands its nodes' words and exceptions on, and keeps what it resolved of a project's
    /// references, through BinaryFormatter, as each before 17 does: the host's runtime has none, so a session with nodes
    /// ends at the first of them, its builds never answered.</summary>
    private static bool Formats => !SaidByNewer.Loaded;

    /// <summary>Whether MSBuild reaches the nodes it starts here. Once it did not, each session builds in the host's own
    /// process alone, one project at a time, for as long as the host lives.</summary>
    public static NodeReach Reach => reach;

    /// <summary>Builds the projects asked, handing each over as it is built. Cancelled, it starts no other project and
    /// cancels the builds running, so the session ends at once for the next request's.</summary>
    public static async Task Run(BuildParams asked, Action<BuiltProject> built, CancellationToken cancel)
    {
        while (await RunSession(asked, built, cancel).ConfigureAwait(false) is { } rest)
        {
            asked = rest;
        }
    }

    /// <summary>Returns the projects left for another session: where another window needs its turn, or where MSBuild reached
    /// no node it started, whose end ends every build of the session (<see cref="Reach"/>).</summary>
    private static async Task<BuildParams?> RunSession(
        BuildParams asked,
        Action<BuiltProject> built,
        CancellationToken cancel)
    {
        Interlocked.Increment(ref waiting);
        try
        {
            await Session.WaitAsync(cancel).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref waiting);
        }

        try
        {
            Dictionary<string, string> global = new(Defaults, StringComparer.OrdinalIgnoreCase);
            foreach ((string name, string value) in asked.Properties)
            {
                global[name] = value;
            }
            if (Formats)
            {
                // Else each project is warned about a file the host can neither read nor write.
                global["DisableRarCache"] = "true";
            }
            DiagnosticLogger diagnostics = new();
            using ProjectCollection collection = new(global, loggers: null, ToolsetDefinitionLocations.Default);
            BuildParameters parameters = new(collection)
            {
                EnableNodeReuse = false,
                MaxNodeCount = asked.Alone || Formats || reach != NodeReach.Reached ? 1 : Math.Max(Environment.ProcessorCount / 2, 1),
                Loggers = [diagnostics],
            };
            EvaluationContext context = EvaluationContext.Create(EvaluationContext.SharingPolicy.Shared);
            HashSet<(int Id, long Began)> before = SessionProcesses.Running();
            using Nodes nodes = new(parameters, cancel);
            ConcurrentDictionary<string, bool> landed = new(StringComparer.Ordinal);
            BuildManager.DefaultBuildManager.BeginBuild(parameters);
            HostLog.Building(diagnostics.Writing);
            try
            {
                using CancellationTokenRegistration stopping = nodes.Stopping.Register(BuildManager.DefaultBuildManager.CancelAllSubmissions);
                if (asked.First > 0 && asked.First < asked.Projects.Count)
                {
                    await BuildAll(asked.Projects.Take(asked.First)).ConfigureAwait(false);
                    // Reuse the nodes unless that would hold another window behind the whole solution.
                    if (!nodes.Unreached && Volatile.Read(ref waiting) > 0)
                    {
                        return asked with { Projects = [.. asked.Projects.Skip(asked.First)], First = 0 };
                    }
                    if (!nodes.Unreached)
                    {
                        await BuildAll(asked.Projects.Skip(asked.First)).ConfigureAwait(false);
                    }
                }
                else
                {
                    await BuildAll(asked.Projects).ConfigureAwait(false);
                }
                return nodes.Unreached ? Unlanded() : null;

                Task BuildAll(IEnumerable<string> projects) => Parallel.ForEachAsync(
                    projects,
                    new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount, CancellationToken = nodes.Stopping },
                    async (path, _) =>
                    {
                        BuiltProject project = await Build(path, collection, context, Own(path), diagnostics, nodes).ConfigureAwait(false);
                        // One the session's end took with it is built by the next.
                        if (!nodes.Unreached)
                        {
                            landed[path] = true;
                            built(project);
                        }
                    });
            }
            catch (OperationCanceledException) when (nodes.Unreached && !cancel.IsCancellationRequested)
            {
                return Unlanded();
            }
            finally
            {
                HostLog.Building(null);
                End(before, nodes);
            }

            BuildParams Unlanded() => asked with
            {
                Projects = [.. asked.Projects.Where(p => !landed.ContainsKey(p))],
                First = asked.Projects.Take(asked.First).Count(p => !landed.ContainsKey(p)),
            };

            Dictionary<string, string> Own(string path) => asked.Each?.ContainsKey(path) == true
                ? new(HostProperties.Of(global, asked.Each, path), StringComparer.OrdinalIgnoreCase) : global;
        }
        finally
        {
            Session.Release();
        }
    }

    /// <summary>Targets of one project run in a session of their own, in the host's own process alone, once no other session is
    /// under way: for a question a design-time build's properties would answer wrongly.</summary>
    public static async Task<(ProjectInstance Built, IReadOnlyList<BuildDiagnostic> Logged, string? Ended)> AskAsync(Project project, string[] targets, CancellationToken cancel)
    {
        await Session.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            DiagnosticLogger diagnostics = new();
            BuildParameters parameters = new(project.ProjectCollection) { EnableNodeReuse = false, MaxNodeCount = 1, Loggers = [diagnostics] };
            HashSet<(int Id, long Began)> before = SessionProcesses.Running();
            using Nodes nodes = new(parameters, cancel);
            BuildManager.DefaultBuildManager.BeginBuild(parameters);
            HostLog.Building(diagnostics.Writing);
            try
            {
                using CancellationTokenRegistration stopping = nodes.Stopping.Register(BuildManager.DefaultBuildManager.CancelAllSubmissions);
                return await SubmitAsync(project, project.CreateProjectInstance(), targets, null, diagnostics, nodes).ConfigureAwait(false);
            }
            finally
            {
                HostLog.Building(null);
                End(before, nodes);
            }
        }
        finally
        {
            Session.Release();
        }
    }

    /// <summary>Ends MSBuild's session, with nothing of it left for the next and no process it started
    /// (<see cref="SessionProcesses"/>), whatever MSBuild ends it with.</summary>
    private static void End(HashSet<(int Id, long Began)> before, Nodes nodes)
    {
        try
        {
            BuildManager.DefaultBuildManager.EndBuild();
        }
        catch (BuildAbortedException) when (nodes.Unreached)
        {
            // Said once more, where the session's builds have said it.
        }
        finally
        {
            // A referenced project's output or a file changed before the next request: nothing of this one is reused.
            BuildManager.DefaultBuildManager.ResetCaches();
            if (SessionProcesses.WaitOut(before, nodes.Unreached) && reach == NodeReach.Unreached)
            {
                reach = NodeReach.OtherRights;
                HostLog.Write("The processes MSBuild did not reach run with other rights than this one");
            }
        }
    }

    /// <summary>A session's nodes. One MSBuild started and could not reach ends the session's builds, which MSBuild would else
    /// leave waiting for ever where they come after that one, and each session from then on does without
    /// (<see cref="Reach"/>).</summary>
    private sealed class Nodes(BuildParameters parameters, CancellationToken cancel) : IDisposable
    {
        private readonly CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        private int unreached;

        /// <summary>Cancelled as the session's request is, and once a node was not reached.</summary>
        public CancellationToken Stopping => stop.Token;

        /// <summary>Whether MSBuild could not reach a node it started for the session.</summary>
        public bool Unreached => Volatile.Read(ref unreached) != 0;

        /// <summary>A build of the session ended, with what MSBuild ended it where it threw: a node not reached is told by the
        /// program MSBuild names as the one it started, which its words name in every language.</summary>
        public void Ended(Exception? thrown)
        {
            if (parameters.MaxNodeCount > 1 && thrown is not null && thrown.Message.Contains(parameters.NodeExeLocation, StringComparison.Ordinal)
                && Interlocked.Exchange(ref unreached, 1) == 0)
            {
                // Before anything that may fail: the next session is one without nodes, or it would end as this one did.
                reach = NodeReach.Unreached;
                if (!OpensOwnPipe())
                {
                    reach = NodeReach.Restricted;
                }
                HostLog.Write("MSBuild reached none of the processes it started to build projects beside each other"
                    + (reach == NodeReach.Restricted ? ", as this process runs with restricted rights: the system lets it open no pipe made for its user alone, not even its own" : string.Empty)
                    + $". Design-time builds run in this process alone from now on, one at a time: {thrown.Message}");
                stop.Cancel();
            }
        }

        /// <summary>Whether this process opens a pipe it made as MSBuild's nodes make theirs (off Windows a socket in /tmp).</summary>
        private static bool OpensOwnPipe()
        {
            string name = $"{(OperatingSystem.IsWindows() ? string.Empty : "/tmp/")}passenger-host-{Guid.NewGuid():N}";
            try
            {
                using NamedPipeServerStream made = new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                using NamedPipeClientStream opened = new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                opened.Connect(TimeSpan.FromSeconds(1));
                return true;
            }
            catch (Exception refused) when (refused is UnauthorizedAccessException or SocketException { SocketErrorCode: SocketError.AccessDenied })
            {
                return false;
            }
            catch (Exception failed) when (failed is IOException or SocketException or TimeoutException)
            {
                // Not opened for a reason of its own, which says nothing of rights.
                return true;
            }
        }

        public void Dispose() => stop.Dispose();
    }

    /// <summary>Holds XAML-generating design-time builds off for a build of the IDE's own until <paramref name="release"/>
    /// is cancelled: told first of those running, if any, then that they are held once none runs.</summary>
    public static async Task HoldAsync(Action<HoldState> told, CancellationToken release)
    {
        string[] running;
        Task drained;
        lock (Turns)
        {
            if (holds++ == 0)
            {
                unheld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            if (Running.Count > 0 && idle.Task.IsCompleted)
            {
                idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            running = [.. Running];
            drained = running.Length == 0 ? Task.CompletedTask : idle.Task;
        }
        try
        {
            if (running.Length > 0)
            {
                told(new HoldState(running, false));
            }
            await drained.WaitAsync(release).ConfigureAwait(false);
            told(new HoldState([], true));
            await Task.Delay(Timeout.Infinite, release).ConfigureAwait(false);
        }
        finally
        {
            lock (Turns)
            {
                if (--holds == 0)
                {
                    unheld.TrySetResult();
                }
            }
        }
    }

    /// <summary>A XAML-generating design-time build's turn, begun once no build of the IDE's holds them off; disposed as
    /// it ends.</summary>
    private static async Task<IDisposable> TurnAsync(string path, CancellationToken cancel)
    {
        while (true)
        {
            Task heldOff;
            lock (Turns)
            {
                if (holds == 0)
                {
                    Running.Add(path);
                    return new Turn(path);
                }
                heldOff = unheld.Task;
            }
            await heldOff.WaitAsync(cancel).ConfigureAwait(false);
        }
    }

    private static TaskCompletionSource Completed()
    {
        TaskCompletionSource completed = new();
        completed.SetResult();
        return completed;
    }

    private sealed class Turn(string path) : IDisposable
    {
        public void Dispose()
        {
            lock (Turns)
            {
                Running.Remove(path);
                if (Running.Count == 0)
                {
                    idle.TrySetResult();
                }
            }
        }
    }

    private static async Task<BuiltProject> Build(string path, ProjectCollection collection, EvaluationContext context, Dictionary<string, string> global, DiagnosticLogger diagnostics,
        Nodes nodes)
    {
        long began = DateTime.UtcNow.Ticks;
        Stamp file = Stamps.Project(path);
        IReadOnlyList<Stamp> folders = Evaluation.Walked(path);
        IReadOnlyList<Stamp> above = [.. Evaluation.LookedFor(path, null)];
        string? language = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".csproj" or ".cs" => "C#",
            ".vbproj" => "Visual Basic",
            _ => null,
        };
        if (language is null || file.Ticks == 0)
        {
            return new BuiltProject(path, RawJson.EmptyArray, [file], language is null ? null : $"{path} does not exist");
        }
        List<Project> loaded = [];
        try
        {
            Project outer = Evaluation.Load(path, collection, context, global, null);
            loaded.Add(outer);
            // As the evaluation found them, not as the builds leave obj/.
            List<Stamp> looked = [.. Evaluation.Before(above, Evaluation.LookedFor(path, outer))];
            IReadOnlyList<string> frameworks = Evaluation.FrameworksOf(outer);
            List<Project> each = frameworks.Count == 0 ? [outer] : [.. frameworks.Select(f => Evaluation.Load(path, collection, context, global, f))];
            loaded.AddRange(each.Where(p => p != outer));
            looked.AddRange(Evaluation.ConfigsLookedFor(each));
            looked.AddRange(Evaluation.PackagesLookedFor(each));
            FileGlobs[] globs = [.. outer.GetAllGlobs().Select(g => new FileGlobs([.. g.IncludeGlobs.Select(Full)], [.. g.Excludes.Select(Full)], [.. g.Removes.Select(Full)]))];
            List<RoslynProjectFileInfo> infos = [];
            List<BuildDiagnostic> said = [];
            List<EvaluatedItem> made = [];
            // The project file's own folder: a project MSBuild built on another node comes back with none.
            string directory = Path.GetDirectoryName(path)! + Path.DirectorySeparatorChar;
            // A restore arriving during a build must invalidate it, rather than look like an input it read.
            IReadOnlyList<Stamp> restored = [.. each
                .Select(p => p.GetPropertyValue(CarriedProperties.ProjectAssetsFile) is { Length: > 0 } asset ? Path.GetFullPath(asset, p.DirectoryPath) : null)
                .OfType<string>()
                .Distinct(PathNames.Comparer)
                .Select(Stamps.File)];
            foreach (Project project in each)
            {
                (ProjectInstance instance, IReadOnlyList<BuildDiagnostic> logged, string? ended) = await BuildAsync(path, project, diagnostics, nodes).ConfigureAwait(false);
                // Asked of the project: one built on another node comes back with no targets.
                IReadOnlyList<(string Code, string Page)> standIns = [];
                if (language == "C#" && project.Targets.ContainsKey(MSBuildNames.DesignTimeMarkupCompilation))
                {
                    (logged, standIns) = StandIn(instance, directory, logged, looked);
                }
                said.AddRange(logged.Where(d => !said.Contains(d)));
                // A .resx whose class the build wrote has it written again as it changes.
                looked.AddRange(StronglyTyped(instance).Select(r => Stamps.File(PathOf(r, directory))));
                RoslynProjectFileInfo info = AsUnityCompiles(AsPostProcessed(Read(language, path, directory, instance, globs), instance), instance, looked);
                if (info.CommandLineArgs.Length == 0 && !logged.Any(d => d.Error))
                {
                    return new BuiltProject(path, RawJson.EmptyArray, [file], $"{Path.GetFileName(path)}{(info.TargetFramework is { } framework ? $" ({framework})" : string.Empty)}: {Unexplained(ended)}");
                }
                if (standIns.Count > 0)
                {
                    info = info with
                    {
                        Documents = [.. info.Documents, .. standIns.Select(s => Document(s.Code, string.Empty, directory))],
                        CommandLineArgs = [.. info.CommandLineArgs, .. standIns.Select(s => s.Code)],
                    };
                    made.AddRange(standIns.Select(s => new EvaluatedItem(MSBuildNames.Compile, s.Code, DependentUpon: Path.GetRelativePath(Path.GetDirectoryName(s.Code)!, s.Page), Made: true)));
                }
                infos.Add(info);
                made.AddRange(Made(project, instance, directory).Where(m => !made.Any(known => PathNames.Same(known.Path, m.Path))));
            }
            if (!said.Any(d => d.PackageGone) && restored.Select(assets => RestoredPackages.Gone(assets.Path, File.Exists)).FirstOrDefault(g => g is not null) is (string id, string version))
            {
                // Only build files or code of it were to be read, which the SDK passes over where they are not.
                said.Add(new BuildDiagnostic(true, $"Package {id}, version {version} is not in the package folder any more", path, PackageGone: true));
            }
            IReadOnlyList<Stamp> heads = [.. Evaluation.IncludedHeads(path, infos.SelectMany(i => i.Documents).Select(d => new EvaluatedItem(MSBuildNames.Compile, d.FilePath)))];
            IReadOnlyList<Stamp> inputs = Evaluation.Inputs(file, loaded, Evaluation.OutsideRoots(outer), [.. restored, .. looked, .. heads]);
            IReadOnlyList<Stamp> walked = Evaluation.Folders(path, folders, infos.SelectMany(i => i.Documents.Concat(i.AdditionalDocuments)).Select(d => d.FilePath));
            return new BuiltProject(path, new RawJson(JsonSerializer.SerializeToUtf8Bytes(infos, RoslynProjectInfos.Written)), [.. inputs, .. walked], null, said, made);
        }
        catch (Exception error) when (error is InvalidProjectFileException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            // A project file that does not read is said with MSBuild's code and the place in it MSBuild names; a fix to what broke has it built again.
            return new BuiltProject(path, RawJson.EmptyArray, Evaluation.Failed(path, file, error, above, began), error.Message, error is InvalidProjectFileException { ProjectFile: { Length: > 0 } broken } invalid
                && PathNames.Same(broken, path) ? [new BuildDiagnostic(true, invalid.BaseMessage, path, Code: invalid.ErrorCode, Line: Math.Max(invalid.LineNumber, 0), Column: Math.Max(invalid.ColumnNumber, 0))] : null);
        }
        finally
        {
            foreach (Project project in loaded)
            {
                collection.UnloadProject(project);
            }
        }
    }

    /// <summary>Compile and CoreCompile, XAML's markup compilation where a project has it, and the resources' generation
    /// where MSBuild writes a .resx's strongly typed class, then one of the documents, with the warnings and errors logged.
    /// WPF's runs as a build runs it, after the references and before Compile's own targets, so it reads what a build's read
    /// and leaves a build's output up to date. One that generates XAML's output (<see cref="Generating"/>) or a class takes
    /// its turn with the IDE's own builds (<see cref="HoldAsync"/>).</summary>
    private static async Task<(ProjectInstance Built, IReadOnlyList<BuildDiagnostic> Logged, string? Ended)> BuildAsync(string path, Project project, DiagnosticLogger diagnostics, Nodes nodes)
    {
        ProjectInstance instance = project.CreateProjectInstance();
        if (!instance.Targets.ContainsKey(MSBuildNames.Compile) || !instance.Targets.ContainsKey(MSBuildNames.CoreCompile))
        {
            return (instance, [], $"the project has no {(instance.Targets.ContainsKey(MSBuildNames.Compile) ? MSBuildNames.CoreCompile : MSBuildNames.Compile)} target");
        }
        bool typed = instance.Targets.ContainsKey(MSBuildNames.ResGen) && StronglyTyped(instance).Any();
        string[] targets =
        [
            .. instance.Targets.ContainsKey(MSBuildNames.DesignTimeMarkupCompilation) ? [MSBuildNames.ResolveReferences, MSBuildNames.DesignTimeMarkupCompilation] : (string[])[],
            .. typed ? [MSBuildNames.PrepareResourceNames, MSBuildNames.ResGen] : (string[])[],
            MSBuildNames.Compile, MSBuildNames.CoreCompile,
        ];
        using IDisposable? turn = typed || Generating.Any(instance.Targets.ContainsKey) ? await TurnAsync(project.FullPath, nodes.Stopping).ConfigureAwait(false) : null;
        // A program's project, and those of the programs it references, are in this process's memory alone: no other node has them.
        HostServices? inMemory = null;
        if (ProgramFiles.IsProgram(path))
        {
            inMemory = new HostServices();
            inMemory.SetNodeAffinity(string.Empty, NodeAffinity.InProc);
        }
        return await SubmitAsync(project, instance, targets, inMemory, diagnostics, nodes).ConfigureAwait(false);
    }

    /// <summary>Targets of a project built in the session under way: the project as they left it, what they logged, and where
    /// MSBuild ended them.</summary>
    private static async Task<(ProjectInstance Built, IReadOnlyList<BuildDiagnostic> Logged, string? Ended)> SubmitAsync(Project project, ProjectInstance instance, string[] targets,
        HostServices? inMemory, DiagnosticLogger diagnostics, Nodes nodes)
    {
        BuildRequestData request = new(instance, targets, inMemory, BuildRequestDataFlags.ProvideProjectStateAfterBuild);
        TaskCompletionSource<BuildResult> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        BuildSubmission submission = BuildManager.DefaultBuildManager.PendBuildRequest(request);
        diagnostics.Register(submission.SubmissionId, project.FullPath);
        submission.ExecuteAsync(s =>
        {
            try
            {
                done.TrySetResult(s.BuildResult);
            }
            catch (Exception error)
            {
                done.TrySetException(error);
            }
        }, null);
        BuildResult result = await done.Task.ConfigureAwait(false);
        nodes.Ended(result.Exception);
        string? ended = diagnostics.Ended(submission.SubmissionId) ?? (result.Exception is { } thrown ? $"MSBuild ended the build ({thrown.Message.TrimEnd('.')})" : null);
        return (result.ProjectStateAfterBuild ?? instance, diagnostics.Take(submission.SubmissionId, result.OverallResult == BuildResultCode.Failure), ended);
    }

    /// <summary>Why a design-time build that logged no error gave no compiler command line, as Problems says it under the
    /// project: where MSBuild said the build ended first (<see cref="DiagnosticLogger.Ended"/>), and what to look at next.</summary>
    private static string Unexplained(string? ended) => ended is null
        ? "its design-time build gave no compiler command line, and MSBuild logged no error saying why: a build of the project shows all MSBuild says of it"
        : $"{ended}, so its design-time build gave no compiler command line: a build of the project shows all MSBuild says of it";

    /// <summary>The .resx files whose strongly typed class MSBuild writes as it makes the resources (StronglyTypedLanguage).</summary>
    private static IEnumerable<ProjectItemInstance> StronglyTyped(ProjectInstance instance) =>
        instance.GetItems(MSBuildNames.EmbeddedResource).Where(r => r.GetMetadataValue(MSBuildNames.StronglyTypedLanguage).Length > 0);

    /// <summary>What begins the name of a file a design-time build compiles for a moment alone, no document of the project's.</summary>
    private const string TemporaryCode = "TemporaryGeneratedFile_";

    /// <summary>The code a build's targets wrote under the project's intermediate output for it to compile (its global
    /// usings and assembly attributes, XAML's code, a .resx's class): the Compile items the built project has that its
    /// evaluation had not, each naming as its DependentUpon the file of the project's it is made from, where the build's
    /// items say (<see cref="MadeFrom"/>).</summary>
    private static IEnumerable<EvaluatedItem> Made(Project evaluated, ProjectInstance built, string directory)
    {
        string[] outputs = [.. ((string[])[MSBuildNames.IntermediateOutputPath, MSBuildNames.BaseIntermediateOutputPath]).Select(built.GetPropertyValue)
            .Where(output => output.Length > 0).Select(output => Path.TrimEndingDirectorySeparator(Path.GetFullPath(BuildReads.Separated(output), directory)))];
        HashSet<string> written = new(evaluated.GetItems(MSBuildNames.Compile).Select(i => i.GetMetadataValue(MSBuildNames.FullPath)), PathNames.Comparer);
        Dictionary<string, string> from = MadeFrom(built, directory);
        foreach (ProjectItemInstance item in built.GetItems(MSBuildNames.Compile))
        {
            string full = PathOf(item, directory);
            if (!written.Contains(full) && outputs.Any(output => PathNames.IsUnder(full, output))
                && !Path.GetFileName(full).StartsWith(TemporaryCode, StringComparison.Ordinal))
            {
                string? source = from.GetValueOrDefault(Path.ChangeExtension(full, null));
                yield return new EvaluatedItem(MSBuildNames.Compile, full, DependentUpon: source is null ? null : Path.GetRelativePath(Path.GetDirectoryName(full)!, source), Made: true);
            }
        }
    }

    /// <summary>The folder under the intermediate output that holds the stand-ins for XAML's code.</summary>
    private const string StandIns = "passenger";

    /// <summary>Gives each page whose code WPF's markup compiler made none of a stand-in (<see cref="MarkupStandIns"/>),
    /// named with its page to be compiled as that code would be: what the compiler lacked is then the output of a project referenced, built
    /// later or anew, so those outputs are read again as they change (<paramref name="looked"/>). Its errors are passed on
    /// but where such an output isn't there yet, which says nothing of the page.</summary>
    private static (IReadOnlyList<BuildDiagnostic> Logged, IReadOnlyList<(string Code, string Page)> Made) StandIn(ProjectInstance built, string directory,
        IReadOnlyList<BuildDiagnostic> logged, List<Stamp> looked)
    {
        List<(string Code, string Page)> made = [];
        string intermediate = Path.GetFullPath(BuildReads.Separated(built.GetPropertyValue(MSBuildNames.IntermediateOutputPath)), directory);
        HashSet<string> code = new(built.GetItems(MSBuildNames.Compile).Select(c => PathOf(c, directory)), PathNames.Comparer);
        Func<string, string, string?> typeOf = MarkupStandIns.TypesOf([.. built.GetItems("ReferencePath").Select(r => PathOf(r, directory))]);
        foreach (string type in (string[])[MSBuildNames.ApplicationDefinition, MSBuildNames.Page])
        {
            foreach (ProjectItemInstance page in built.GetItems(type))
            {
                string full = PathOf(page, directory), place = Path.ChangeExtension(PlaceOf(page, full, directory), ".g.cs");
                if (code.Contains(Path.Combine(intermediate, place)) || code.Contains(Path.Combine(intermediate, Path.ChangeExtension(place, ".i.cs"))))
                {
                    continue;
                }
                string standIn = Path.Combine(intermediate, StandIns, place);
                try
                {
                    if (MarkupStandIns.Of(File.ReadAllText(full), Path.GetRelativePath(Path.GetDirectoryName(standIn)!, full), type == MSBuildNames.ApplicationDefinition, typeOf) is not { } written)
                    {
                        continue;
                    }
                    if (!File.Exists(standIn) || File.ReadAllText(standIn) != written)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(standIn)!);
                        // Nobody is told of it before it is written.
                        using StreamWriter file = new(new FileStream(standIn, FileMode.Create, FileAccess.Write, FileShare.Read));
                        file.Write(written);
                    }
                }
                catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
                {
                    continue;
                }
                made.Add((standIn, full));
            }
        }
        string[] outputs = made.Count == 0 && !logged.Any(IsMarkups) ? []
            : [.. built.GetItems("ReferencePath").Where(r => r.GetMetadataValue("ReferenceSourceTarget") == MSBuildNames.ProjectReference).Select(r => PathOf(r, directory))];
        looked.AddRange(outputs.Select(Stamps.File));
        return (outputs.All(File.Exists) ? logged : [.. logged.Where(d => !IsMarkups(d))], made);

        static bool IsMarkups(BuildDiagnostic said) => said.Code is { Length: 6 } code && code.StartsWith("MC", StringComparison.Ordinal);
    }

    /// <summary>Where a page's code goes under the intermediate output, by the page's own path.</summary>
    private static string PlaceOf(ProjectItemInstance page, string full, string directory) =>
        page.GetMetadataValue(MSBuildNames.Link) is { Length: > 0 } link ? BuildReads.Separated(link)
            : PathNames.IsUnder(full, directory) ? Path.GetRelativePath(directory, full)
            : Path.GetFileName(full);

    /// <summary>The file each piece of made code comes from, by the code's path without its extension: a .resx's class, named
    /// as its item names it, else after the resources file MSBuild makes of the .resx; and XAML's code, at its page's place
    /// under the intermediate output (.g, and .g.i at design time).</summary>
    private static Dictionary<string, string> MadeFrom(ProjectInstance built, string directory)
    {
        string intermediate = Path.GetFullPath(BuildReads.Separated(built.GetPropertyValue(MSBuildNames.IntermediateOutputPath)), directory);
        Dictionary<string, string> from = new(PathNames.Comparer);
        foreach (ProjectItemInstance resource in StronglyTyped(built))
        {
            string named = resource.GetMetadataValue(MSBuildNames.StronglyTypedFileName);
            from.TryAdd(named.Length > 0 ? Path.ChangeExtension(Path.GetFullPath(BuildReads.Separated(named), directory), null)
                : Path.Combine(intermediate, resource.GetMetadataValue(MSBuildNames.ManifestResourceName)), PathOf(resource, directory));
        }
        foreach (ProjectItemInstance page in built.GetItems(MSBuildNames.Page).Concat(built.GetItems(MSBuildNames.ApplicationDefinition)))
        {
            string full = PathOf(page, directory);
            string code = Path.Combine(intermediate, Path.ChangeExtension(PlaceOf(page, full, directory), null));
            from.TryAdd(code + ".g", full);
            from.TryAdd(code + ".g.i", full);
        }
        return from;
    }

    /// <summary>A build of a project Unity generated with the compiler's arguments Unity's editor last gave its assembly
    /// (<see cref="UnityArguments"/>), its response file and the folder of the editor's compilations read again as they
    /// change (<paramref name="looked"/>); any other build as it is.</summary>
    private static RoslynProjectFileInfo AsUnityCompiles(RoslynProjectFileInfo info, ProjectInstance instance, List<Stamp> looked)
    {
        if (!info.ProjectCapabilities.Contains(UnityArguments.Capability, StringComparer.OrdinalIgnoreCase)
            || instance.GetPropertyValue(MSBuildNames.AssemblyName) is not { Length: > 0 } assembly || Path.GetDirectoryName(info.FilePath) is not { } folder)
        {
            return info;
        }
        looked.Add(Stamps.Folder(UnityArguments.ArtifactsOf(folder)));
        if (UnityArguments.ResponseFileOf(folder, assembly) is not { } response)
        {
            return info;
        }
        looked.Add(Stamps.File(response));
        try
        {
            return info with { CommandLineArgs = UnityArguments.Corrected(info.CommandLineArgs, UnityArguments.Read(File.ReadAllText(response))) };
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            // Unity writing it again: its stamp has the build read again once it has.
            return info;
        }
    }

    /// <summary>A project of Unity's MSBuild mode (Unity.Sdk) built without its IL post-processing (<see cref="Defaults"/>)
    /// has its outputs in its unprocessed copy's folders (named -NoILPP after its configuration), where the projects that
    /// reference it, built as Unity.Sdk builds a reference, read them in the configuration's own: its outputs as theirs, so
    /// the server takes each such reference as the project.</summary>
    private static RoslynProjectFileInfo AsPostProcessed(RoslynProjectFileInfo info, ProjectInstance instance)
    {
        // Its folder is named for the configuration as Unity.Sdk's props read it, before the SDK gives an empty one Debug.
        if (instance.GetPropertyValue("_UnprocessedCopyIntermediateOutputPath") is not { Length: > 0 } copy
            || Path.GetFileName(copy.TrimEnd('/', '\\').Replace('\\', '/')) is not { Length: > 0 } unprocessed
            || instance.GetPropertyValue("Configuration") is not { Length: > 0 } configuration)
        {
            return info;
        }
        // Unity.Sdk writes its folders with backslashes, which MSBuild turns to the system's off Windows: either may stand.
        string? Own(string? output) => output?.Replace($"/{unprocessed}/", $"/{configuration}/", StringComparison.Ordinal)
            .Replace($"\\{unprocessed}\\", $"\\{configuration}\\", StringComparison.Ordinal);
        return info with
        {
            OutputFilePath = Own(info.OutputFilePath),
            OutputRefFilePath = Own(info.OutputRefFilePath),
            IntermediateOutputFilePath = Own(info.IntermediateOutputFilePath),
            GeneratedFilesOutputDirectory = Own(info.GeneratedFilesOutputDirectory),
        };
    }

    /// <summary>A built project read into the ProjectFileInfo the server takes.</summary>
    private static RoslynProjectFileInfo Read(string language, string path, string directory, ProjectInstance instance, FileGlobs[] globs)
    {
        string? Absolute(string? value) => string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(Path.Combine(directory, value));
        string? Property(string name) => instance.GetProperty(name)?.EvaluatedValue is { Length: > 0 } value ? value : null;
        string[] arguments = language == "C#" ? [.. instance.GetItems("CscCommandLineArgs").Select(i => i.EvaluatedInclude)]
            : VisualBasicArguments.AsWritten([.. instance.GetItems("VbcCommandLineArgs").Select(i => i.EvaluatedInclude)]);
        return new RoslynProjectFileInfo
        {
            Language = language,
            FilePath = path,
            OutputFilePath = Absolute(Property(CarriedProperties.TargetPath)),
            OutputRefFilePath = Absolute(Property("TargetRefPath")),
            GeneratedFilesOutputDirectory = Absolute(Property("CompilerGeneratedFilesOutputPath")),
            IntermediateOutputFilePath = Absolute(instance.GetItems("IntermediateAssembly").FirstOrDefault()?.EvaluatedInclude),
            DefaultNamespace = Property(CarriedProperties.RootNamespace) ?? string.Empty,
            TargetFramework = Property(MSBuildNames.TargetFramework),
            TargetFrameworkIdentifier = Property(MSBuildNames.TargetFrameworkIdentifier),
            TargetFrameworkVersion = Property(MSBuildNames.TargetFrameworkVersion),
            ProjectAssetsFilePath = Property(CarriedProperties.ProjectAssetsFile),
            CommandLineArgs = arguments,
            Documents = [.. instance.GetItems(MSBuildNames.Compile).Where(i => !Path.GetFileName(i.EvaluatedInclude).StartsWith(TemporaryCode, StringComparison.Ordinal)).Select(i => Document(i, directory))],
            AdditionalDocuments = [.. instance.GetItems(MSBuildNames.AdditionalFiles).Select(i => Document(i, directory))],
            AnalyzerConfigDocuments = [.. instance.GetItems(MSBuildNames.EditorConfigFiles).Select(i => Document(i, directory))],
            // A program's #:ref is to the other program's project, which the server knows by its C# file.
            ProjectReferences = [.. instance.GetItems(MSBuildNames.ProjectReference).Select(r => new ProjectFileReference(
                r.GetMetadataValue(ProgramFiles.RefMetadata) is { Length: > 0 } program ? program : r.EvaluatedInclude,
                Aliases(r), !r.GetMetadataValue(MSBuildNames.ReferenceOutputAssembly).Equals("false", StringComparison.OrdinalIgnoreCase)))],
            PackageReferences = [.. instance.GetItems(MSBuildNames.PackageReference).Select(p => new PackageReferenceItem(p.EvaluatedInclude, p.GetMetadataValue(MSBuildNames.Version))).Distinct()],
            ProjectCapabilities = [.. instance.GetItems(MSBuildNames.ProjectCapability).Select(c => c.EvaluatedInclude)],
            ContentFilePaths = [.. instance.GetItems(MSBuildNames.Content).Select(c => PathOf(c, directory))],
            CodePage = int.TryParse(Property("CodePage"), out int page) && page > 0 ? page : 0,
            ChecksumAlgorithm = Property("ChecksumAlgorithm") ?? Property("PdbChecksumAlgorithm"),
            FileGlobs = globs,
            Implementations = [.. instance.GetItems("ReferencePath").Where(r => r.GetMetadataValue("ReferenceSourceTarget") == MSBuildNames.ProjectReference)
                .Select(r => new ReferenceImplementation(r.GetMetadataValue("ReferenceAssembly"), r.GetMetadataValue(MSBuildNames.FullPath)))
                .Where(r => r.Reference.Length > 0 && !PathNames.Same(r.Reference, r.Implementation))],
        };
    }

    private static string[] Aliases(ProjectItemInstance item) =>
        item.GetMetadataValue("Aliases") is { Length: > 0 } aliases ? [.. aliases.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)] : [];

    /// <summary>A document's place: where it is, where it shows (its Link, else its path in the project, else its name),
    /// and the project's folders it is under.</summary>
    private static DocumentFileInfo Document(ProjectItemInstance item, string directory) => Document(item.EvaluatedInclude, item.GetMetadataValue(MSBuildNames.Link), directory);

    private static DocumentFileInfo Document(string spec, string link, string directory)
    {
        string full = Path.GetFullPath(Path.Combine(directory, BuildReads.Separated(spec)));
        string logical = link.Length > 0 ? link
            : !Path.IsPathRooted(spec) ? spec
            : PathNames.IsUnder(full, directory) ? PathNames.Below(full, directory).ToString()
            : Path.GetFileName(full);
        string? folder = link.Length > 0 ? Path.GetDirectoryName(link) : Path.GetDirectoryName(Path.GetRelativePath(directory, spec));
        string[] folders = folder is { Length: > 0 } ? folder.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries) : [];
        return new DocumentFileInfo(full, logical, link.Length > 0, false, folders);
    }

    /// <summary>Where an item of a built project lies, from the project's folder as its FullPath is in the host: a project
    /// MSBuild built on another node comes back with no folder, its items' FullPath then read from wherever the host's
    /// process stands, another project's folder while MSBuild builds that one in the host.</summary>
    private static string PathOf(ProjectItemInstance item, string directory) => Path.GetFullPath(Path.Combine(directory, BuildReads.Separated(item.EvaluatedInclude)));

    private static string Full(string glob) => Path.GetFullPath(glob);

    /// <summary>The errors and warnings each build logged, by its submission, each the built project's: one logged in a
    /// build of another project the build ran (an MSBuild task's) left the built project unloaded all the same. A target of
    /// another project the session already built and failed is not run again but taken from its results, said only as
    /// failed before: its build's errors are then the taker's too, as if it had run there.</summary>
    private sealed class DiagnosticLogger : ILogger
    {
        private readonly ConcurrentDictionary<int, (string Project, List<BuildDiagnostic> Logged)> bySubmission = new();

        /// <summary>The errors each project's build logged, by its node and project context, with the submissions that took a
        /// target it failed from the session's results.</summary>
        private readonly Dictionary<(int Node, int Project), (List<Logged> Errors, List<int> Takers)> builds = [];

        /// <summary>The errors logged in each project's own file's builds, whichever build of the session ran them, by the project.</summary>
        private readonly Dictionary<string, List<Logged>> ofProject = new(PathNames.Comparer);

        /// <summary>The name of each target running and the place of each task running, by its build's node, project context
        /// and target (and task) id, which name a task that fails; with each task's submission and its place in the order the
        /// tasks began, which say whose task writes to the host's console (<see cref="Writing"/>).</summary>
        private readonly Dictionary<(int Node, int Project, int Target), string> targets = [];
        private readonly Dictionary<(int Node, int Project, int Target, int Task), (string? File, int Line, int Column, int Submission, long Began)> tasks = [];
        private long began;

        /// <summary>Where each submission's build first ended without an error of its own: a task that failed saying nothing,
        /// or the compiler's target skipped.</summary>
        private readonly ConcurrentDictionary<int, string> ended = new();

        /// <summary>The kinds of event, each with the exception met reading it, the host's log has named (<see cref="Hear"/>).</summary>
        private readonly ConcurrentDictionary<(Type Said, Type Met), bool> missed = new();

        /// <summary>MSBuild's node in the host's own process, where a task's writes to the console are the host's.</summary>
        private const int OwnNode = 1;

        public LoggerVerbosity Verbosity { get; set; } = LoggerVerbosity.Quiet;

        public string? Parameters { get; set; }

        public void Register(int submission, string project) => bySubmission[submission] = (project, []);

        /// <summary>Where a submission's build ended where MSBuild logged no error saying so, as a clause ("the task Stamp of
        /// the target Prepare failed at Lib.csproj(9,5) without logging an error"); null where nothing did.</summary>
        public string? Ended(int submission) => ended.TryRemove(submission, out string? why) ? why : null;

        /// <summary>What a submission's build logged. One that <paramref name="failed"/> without an error has those logged in its project by
        /// another build of the session: where that ran a target before this one came to it, MSBuild fails this one and says nothing.</summary>
        public IReadOnlyList<BuildDiagnostic> Take(int submission, bool failed)
        {
            if (failed && bySubmission.TryGetValue(submission, out (string Project, List<BuildDiagnostic> Logged) silent))
            {
                Logged[] elsewhere;
                lock (builds)
                {
                    elsewhere = ofProject.TryGetValue(silent.Project, out List<Logged>? logged) ? [.. logged] : [];
                }
                bool says;
                lock (silent.Logged)
                {
                    says = silent.Logged.Any(d => d.Error);
                }
                foreach (Logged error in says ? [] : elsewhere)
                {
                    Add(submission, true, error);
                }
            }
            if (!bySubmission.TryRemove(submission, out (string Project, List<BuildDiagnostic> Logged) built))
            {
                return [];
            }
            lock (built.Logged)
            {
                return [.. built.Logged];
            }
        }

        public void Initialize(IEventSource eventSource)
        {
            eventSource.ErrorRaised += (_, e) => Hear(e, Raised);
            eventSource.WarningRaised += (_, e) => Hear(e, Raised);
            eventSource.MessageRaised += (_, e) =>
            {
                if (e is TargetSkippedEventArgs skipped)
                {
                    Hear(skipped, Skipped);
                }
            };
            eventSource.TargetStarted += (_, e) => Hear(e, Started);
            eventSource.TargetFinished += (_, e) => Hear(e, Finished);
            eventSource.TaskStarted += (_, e) => Hear(e, Started);
            eventSource.TaskFinished += (_, e) => Hear(e, Finished);
        }

        /// <summary>Hears one event, whatever comes of it: MSBuild ends the whole session at an exception out of a logger, and
        /// leaves the builds begun after it waiting for ever. The host's log says the first of each kind.</summary>
        private void Hear<T>(T said, Action<T> heard) where T : BuildEventArgs
        {
            try
            {
                heard(said);
            }
            catch (Exception unheard)
            {
                Unheard(typeof(T), unheard);
            }
        }

        private void Unheard(Type said, Exception met)
        {
            if (missed.TryAdd((said, met.GetType()), true))
            {
                HostLog.Write($"Passenger.Host: what MSBuild said of a build ({said.Name}) could not be read, and is left out: {met}");
            }
        }

        private void Raised(BuildErrorEventArgs e) => Error(e.BuildEventContext, new Logged(e.Message, e.File, e.LineNumber, e.ColumnNumber, e.ProjectFile, e.Code,
            e.SenderName == MSBuildNames.ResolvePackageAssets && e.Code?.StartsWith("NU", StringComparison.Ordinal) == true,
            e.SenderName == MSBuildNames.ResolvePackageAssets && e.Code == PackageGone));

        private void Raised(BuildWarningEventArgs e) =>
            Add(e.BuildEventContext?.SubmissionId, false, new Logged(e.Message, e.File, e.LineNumber, e.ColumnNumber, e.ProjectFile, e.Code));

        private void Skipped(TargetSkippedEventArgs e)
        {
            if (e.BuildEventContext is not { } at)
            {
                return;
            }
            if (SaidByNewer.FailedIn(e) is { } original && original.SubmissionId != at.SubmissionId)
            {
                Took(at.SubmissionId, original);
            }
            if (e.TargetName is MSBuildNames.Compile or MSBuildNames.CoreCompile && SaidByNewer.FalseCondition(e) is { } condition)
            {
                End(at.SubmissionId, $"{e.TargetName} was skipped, its condition {condition.Written} being false ({condition.Evaluated})");
            }
        }

        private void Started(TargetStartedEventArgs e)
        {
            if (e.BuildEventContext is { } at)
            {
                lock (targets)
                {
                    targets[(at.NodeId, at.ProjectContextId, at.TargetId)] = e.TargetName;
                }
            }
        }

        private void Finished(TargetFinishedEventArgs e)
        {
            if (e.BuildEventContext is { } at)
            {
                lock (targets)
                {
                    targets.Remove((at.NodeId, at.ProjectContextId, at.TargetId));
                }
            }
        }

        private void Started(TaskStartedEventArgs e)
        {
            if (e.BuildEventContext is { } at)
            {
                (int line, int column) = SaidByNewer.PlaceOf(e);
                lock (targets)
                {
                    tasks[(at.NodeId, at.ProjectContextId, at.TargetId, at.TaskId)] = (e.TaskFile, line, column, at.SubmissionId, ++began);
                }
            }
        }

        private void Finished(TaskFinishedEventArgs e)
        {
            if (e.BuildEventContext is not { } at)
            {
                return;
            }
            string? target;
            (string? File, int Line, int Column, int, long) place;
            lock (targets)
            {
                tasks.Remove((at.NodeId, at.ProjectContextId, at.TargetId, at.TaskId), out place);
                targets.TryGetValue((at.NodeId, at.ProjectContextId, at.TargetId), out target);
            }
            if (!e.Succeeded)
            {
                End(at.SubmissionId, $"the task {e.TaskName} of the target {target ?? "?"} failed{Where(at.SubmissionId, (place.File, place.Line, place.Column))} without logging an error");
            }
        }

        /// <summary>The project whose build runs in the host now: the one build of the session, else, as far as the log has
        /// said, the one of the last task begun on MSBuild's node in the host and not ended, the others waiting on builds it
        /// runs (an MSBuild task's) or yielded; null where none runs.</summary>
        public string? Writing()
        {
            int submission = (int[])[.. bySubmission.Keys] is [int only] ? only : -1;
            if (submission < 0)
            {
                lock (targets)
                {
                    long last = 0;
                    foreach (((int Node, int, int, int) at, (string?, int, int, int Submission, long Began) task) in tasks)
                    {
                        if (at.Node == OwnNode && task.Began > last)
                        {
                            (last, submission) = (task.Began, task.Submission);
                        }
                    }
                }
            }
            return bySubmission.TryGetValue(submission, out (string Project, List<BuildDiagnostic>) built) ? built.Project : null;
        }

        /// <summary>Where a submission's build ended, its first end kept: a failing task's callers fail after it.</summary>
        private void End(int submission, string why)
        {
            if (bySubmission.ContainsKey(submission))
            {
                ended.TryAdd(submission, why);
            }
        }

        /// <summary>A task's place as MSBuild writes one, its file from the built project's folder where it lies under it
        /// (" at Lib.csproj(9,5)"), whole elsewhere (an SDK's targets); nothing where its place is unknown.</summary>
        private string Where(int submission, (string? File, int Line, int Column) place)
        {
            if (place.File is not { Length: > 0 } file || !bySubmission.TryGetValue(submission, out (string Project, List<BuildDiagnostic> Logged) built))
            {
                return string.Empty;
            }
            string shown = PathNames.Shown(file, Path.GetDirectoryName(built.Project));
            return place.Line <= 0 ? $" at {shown}" : $" at {shown}({place.Line},{place.Column})";
        }

        /// <summary>An error, its build's and that of each submission that took a target its build failed.</summary>
        private void Error(BuildEventContext? context, Logged error)
        {
            if (context is null)
            {
                return;
            }
            Add(context.SubmissionId, true, error);
            int[] takers;
            lock (builds)
            {
                (List<Logged> Errors, List<int> Takers) build = BuildOf(context);
                build.Errors.Add(error);
                takers = [.. build.Takers];
                if (error.Logger is { Length: > 0 } project)
                {
                    (ofProject.TryGetValue(project, out List<Logged>? logged) ? logged : ofProject[project] = []).Add(error);
                }
            }
            foreach (int taker in takers)
            {
                Add(taker, true, error);
            }
        }

        /// <summary>A submission taking a failed target from the results of the build <paramref name="original"/> names: the
        /// errors that build logged, and any it logs still, are the submission's too.</summary>
        private void Took(int submission, BuildEventContext original)
        {
            Logged[] errors;
            lock (builds)
            {
                (List<Logged> Errors, List<int> Takers) build = BuildOf(original);
                if (build.Takers.Contains(submission))
                {
                    return;
                }
                build.Takers.Add(submission);
                errors = [.. build.Errors];
            }
            foreach (Logged error in errors)
            {
                Add(submission, true, error);
            }
        }

        private (List<Logged> Errors, List<int> Takers) BuildOf(BuildEventContext context)
        {
            if (!builds.TryGetValue((context.NodeId, context.ProjectContextId), out (List<Logged> Errors, List<int> Takers) build))
            {
                build = ([], []);
                builds[(context.NodeId, context.ProjectContextId)] = build;
            }
            return build;
        }

        /// <summary>A message about a file of the project's own other than its project file (a .feature a generator read)
        /// begun with that file from the project's folder and its place, as MSBuild writes one: "Features/A.feature(2,1): ";
        /// one logged in another project's build begun with that project's file, or its own file named, from the built
        /// project's folder ("../Helper/Helper.csproj: "); and the file it names, canonical, with the place in it (none for
        /// a project's file it names alone), or none where it names no file but the built project's.</summary>
        private static (string Message, (string Path, int Line, int Column)? File) Placed(string? message, string? file, int line, int column, string? logger, string built)
        {
            string folder = Path.GetDirectoryName(built)!;
            string place = line <= 0 ? string.Empty : column <= 0 ? $"({line})" : $"({line},{column})";
            if (!string.IsNullOrEmpty(logger) && !PathNames.Same(logger, built) && Path.GetDirectoryName(logger) is { Length: > 0 } other)
            {
                string? named = string.IsNullOrEmpty(file) ? null : Path.GetFullPath(file, other);
                return named is not null && !PathNames.Same(named, logger) && PathNames.IsUnder(named, other)
                    ? ($"{PathNames.Route(named, folder)}{place}: {message}", (PathNames.Canonical(named), line, column))
                    : ($"{PathNames.Route(logger, folder)}: {message}", (PathNames.Canonical(logger), 0, 0));
            }
            if (string.IsNullOrEmpty(file))
            {
                return (message ?? string.Empty, null);
            }
            string full = Path.GetFullPath(file, folder);
            if (PathNames.Same(full, built) || !PathNames.IsUnder(full, folder))
            {
                return (message ?? string.Empty, null);
            }
            return ($"{PathNames.Shown(full, folder)}{place}: {message}", (PathNames.Canonical(full), line, column));
        }

        private void Add(int? submission, bool error, Logged logged)
        {
            if (submission is { } id && bySubmission.TryGetValue(id, out (string Project, List<BuildDiagnostic> Logged) built))
            {
                // A place in the built project's own file is kept apart from the words, which name only another's.
                bool own = !string.IsNullOrEmpty(logged.File) && (string.IsNullOrEmpty(logged.Logger) || PathNames.Same(logged.Logger, built.Project))
                    && PathNames.Same(Path.GetFullPath(logged.File, Path.GetDirectoryName(built.Project)!), built.Project);
                (string said, (string Path, int Line, int Column)? other) = Placed(logged.Message, logged.File, logged.Line, logged.Column, logged.Logger, built.Project);
                (int line, int column) = own ? (logged.Line, logged.Column) : other is { } named ? (named.Line, named.Column) : (0, 0);
                BuildDiagnostic diagnostic = new(error, said, built.Project, logged.Restored, string.IsNullOrEmpty(logged.Code) ? null : logged.Code,
                    Math.Max(line, 0), Math.Max(column, 0), other?.Path, logged.PackageGone);
                lock (built.Logged)
                {
                    built.Logged.Add(diagnostic);
                }
            }
        }

        /// <summary>An error or warning as MSBuild logged it, by the project file whose build logged it, and whether it is NuGet's
        /// from the restore's assets (<see cref="BuildDiagnostic.Restored"/>), or the SDK's of a package gone since
        /// (<see cref="BuildDiagnostic.PackageGone"/>).</summary>
        private readonly record struct Logged(string? Message, string? File, int Line, int Column, string? Logger, string? Code, bool Restored = false, bool PackageGone = false);

        /// <summary>The SDK's error for a package the restore's assets name that no package folder holds.</summary>
        private const string PackageGone = "NETSDK1064";

        public void Shutdown()
        {
        }
    }
}
