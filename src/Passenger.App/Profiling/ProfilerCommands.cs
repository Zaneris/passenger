using System.Globalization;
using Passenger.App.Containers;
using Passenger.App.Debugging;
using Passenger.App.Docking;
using Passenger.App.Editors;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.App.Testing;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Profiler;
using Passenger.Text;

namespace Passenger.App.Profiling;

/// <summary>What a window lends its profiler: its session and that session's builds and runs, the tool windows' frame
/// and the window's actions, the Run console a profiled program writes to, the status bar (its refusals heard at once),
/// the store's folder, the system's file panel for a snapshot to open, going to a place in the code, choosing a control
/// of a process in the Live Visual Tree, the editors, whose text a control's XAML place is read in, the choice of a
/// .NET program in a running container (Attach to Process's dialog), and such a program made ready to profile:
/// Passenger's tools put in its container, its id there, and the place it is recorded at; and a tab of the Terminal
/// window a program runs in, shown, for a configuration that uses the terminal; and whether a run records the runtime's
/// task events for the Async page, as Settings says at its start, and that setting changed as Settings changes it.</summary>
public sealed record ProfilerParts(
    Func<ProjectSession> Session,
    Func<BuildRunController> Builds,
    DockHost Dock,
    ActionRegistry Actions,
    OutputView RunConsole,
    Action<Words> Say,
    Action<Words> Refuse,
    Func<string> StateFolder,
    Func<Task<string?>> PickSnapshot,
    Action<string, TextPosition> Navigate,
    Action<string, Lsp.LspPosition> NavigateToServer,
    Func<int, long, bool> RevealControl,
    EditorArea Editors,
    Func<Task<DotnetProcess?>> ChooseInContainer,
    Func<DotnetProcess, ContainerPaths, Action<Words>, CancellationToken, Task<(DotnetProcess Target, ProfilePlace Place)>> InContainer,
    Action<string> ShowInFileManager,
    Func<Words, Words, Words, Task<bool>> Confirm,
    Func<RunConfiguration, string?, Task<Words?>>? ProfileAspire = null,
    Func<string, System.Diagnostics.ProcessStartInfo, Task<TerminalRun>>? InTerminal = null,
    Func<bool>? RecordsAsync = null,
    Action<bool>? RecordAsync = null,
    Action<Words, string, Func<string, Words?>>? AskName = null,
    Func<IReadOnlyList<INamedRun>>? ShownRuns = null);

/// <summary>The window's profiler: Profile builds and starts the chosen configuration under the sampling profiler (an
/// Avalonia app with the inspector in it, which records its frames), or Attach Profiler profiles the program Run or Debug
/// started from now on, in a container too (else one chosen among the running containers' .NET programs), there by
/// Passenger's container tools; the Performance Profiler window follows the run, Get Snapshot (or the program's end)
/// shows where its time went and a memory snapshot what its heap holds, snapshots written before open again, and a
/// method or a control named there opens in the code. The run is the session's (<see cref="ProjectSession.Profiling"/>),
/// ended with its folder. A UI-thread object of the window.</summary>
public sealed class ProfilerCommands
{
    private static Words NothingRunning => ProfilingWords.NothingRunning;

    /// <summary>What Attach Profiler says when its choice among the containers' programs was closed with none chosen.</summary>
    private static Words NoneChosen => ProfilingWords.NoneChosen;

    private static Words NoneProfiling => ProfilingWords.NoneProfiling;

    /// <summary>What Attach Profiler, Get Memory Snapshot and Get Snapshot do, as the refusal for the debugger's pause chooses
    /// its words by them (<see cref="Refusals.PausedInDebugger"/>).</summary>
    private const string ToProfile = "profile";
    private const string ToTakeHeap = "heap";
    private const string ToGetSnapshot = "snapshot";

    private readonly ProfilerParts parts;
    private readonly ToolWindow window;
    private ProfilerView? view;

    /// <summary>Whether a run begun now records the runtime's task events, which the Async page reads.</summary>
    private bool Tasks => parts.RecordsAsync?.Invoke() ?? false;

    /// <summary>The folder's snapshots as last listed, which the view lists as it is built.</summary>
    private (string Folder, IReadOnlyList<SnapshotFile> Files)? listed;
    private string profilingName = string.Empty;

    /// <summary>What the link beside the run's snapshot profiles: its configuration building Release, with the arguments it
    /// was given; null where the run is of no program Profile built, or none is offered.</summary>
    private (RunConfiguration Configuration, string? Arguments)? release;

    /// <summary>The run whose memory snapshots the person let the runtime write into its program's output.</summary>
    private ProfilingSession? intoOutputAgreed;

    /// <summary>Ends the start under way, which waits for the program to reach the profiler: Kill while it starts.</summary>
    private CancellationTokenSource? starting;
    private Task<SnapshotRead>? snapshotting;

    /// <summary>The process the snapshot shown came from, none for one opened from its file.</summary>
    private int? shownProcess;

    public ProfilerCommands(ProfilerParts parts)
    {
        this.parts = parts;
        window = new ToolWindow(ToolWindowIds.Profiler, ToolWindowTitles.Profiler, IconKeys.Profile, Make, ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.Profiler,
            Serves = ToolWindowServes.EveryFolder,
            Comes = ToolWindowComes.WithDebugging,
            Leaves = ToolWindowLeaves.Emptied(() => view?.ForgetSnapshot()),
            Action = AppActions.ShowProfiler,
            Tools = () => view?.Pages,
            Menus = [new MenuPlace("Tools", 0, 1)],
            ExpandAll = () => view?.ExpandAll(),
            CollapseAll = () => view?.CollapseAll(),
            TreeShown = () => view?.TreeShown == true,
            Renames = () => view?.Renames,
        };
        parts.Dock.Add(window);
        // Each line's share stands beside it while its recording is in sight.
        window.FollowShown(MarkTimes);
        parts.Editors.Opened += (_, document) => MarkTimes(document);
        parts.Actions.Add(new IdeAction(AppActions.Profile, ActionTitles.Profile, ActionGroups.Run, context =>
        {
            if (!parts.Builds().Hurry(AppActions.Profile))
            {
                IdeErrors.Observe(ProfileReportingAsync());
            }
        })
        {
            WhyNot = _ => parts.Builds().Hurries(AppActions.Profile) ? null : WhyNotProfile(Session) ?? Session.ComposeDotnet.WhyNothing(Session.Configurations.Chosen, "profile") ?? (Session.Configurations.Chosen is null ? Session.NothingTo("profile")
                : Session.Configurations.Chosen is { IsMultiple: true } several ? LaunchPlan.SeveralProjects(several.Name)
                : Session.Configurations.Chosen?.OnlyRuns is { } runs ? runs
                : Session.Configurations.Chosen is { UnityEditor: true } unity ? PlayedInUnity(Session) is null ? Refusals.UnityEditorProfiled(unity.Name) : null
                : Session.Configurations.Chosen?.NotDebugged(Session.Projects) ?? Session.Configurations.ChosenWhyNotHere),
            Menus = [new MenuPlace("Run", 0, 2)],
        });
        // Nothing of the folder's running, it offers the programs of the engine's running containers to choose from.
        parts.Actions.Add(new IdeAction(AppActions.AttachProfiler, ActionTitles.AttachProfiler, ActionGroups.Run, context => IdeErrors.Observe(AttachReportingAsync()))
        {
            WhyNot = _ => Busy(Session) ?? (Attachable(out Words? _) is { } target ? Paused(target) : null),
            Menus = [new MenuPlace("Run", 3, 0)],
        });
        parts.Actions.Add(new IdeAction(AppActions.MemorySnapshot, ActionTitles.MemorySnapshot, ActionGroups.Run, context => IdeErrors.Observe(MemorySnapshotAsync()))
        {
            WhyNot = _ => Session.Profiling is not { } run ? NoneProfiling : Held(ToTakeHeap) ?? run.WhyNoHeap,
        });
        // The setting, which each run takes as it begins.
        parts.Actions.Add(new IdeAction(AppActions.ProfileAsyncOperations, ActionTitles.ProfileAsyncOperations, ActionGroups.Run, _ => parts.RecordAsync?.Invoke(!Tasks))
        {
            Sets = nameof(Passenger.App.Settings.AppSettings.ProfileAsyncOperations),
            IsChecked = _ => Tasks,
        });
    }

    /// <summary>The Performance Profiler tool window's view, built as it is first shown or asked for: each profile's start,
    /// run and snapshot shows the window first, so only the folder's kept snapshots are kept for it until then.</summary>
    public ProfilerView View => view ?? (ProfilerView)window.Content;

    private ProfilerView Make()
    {
        ProfilerView made = view = new ProfilerView();
        made.TreeShownChanged += (_, _) => window.FollowTree();
        made.AsyncPage.RecordsNow = () => Tasks;
        made.LinesShown += (_, _) => MarkTimes();
        made.StopRequested += (_, _) => IdeErrors.Observe(SnapshotAsync());
        made.ActionRequested += (_, action) =>
        {
            if (parts.Actions.Run(action) is { } why)
            {
                parts.Refuse(why);
            }
        };
        made.KillRequested += (_, _) =>
        {
            if (starting is { } start)
            {
                start.Cancel();
            }
            else
            {
                Session.Profiled?.Kill();
            }
        };
        made.ReleaseRequested += (_, _) =>
        {
            if (release is { } optimized)
            {
                IdeErrors.Observe(ProfileReportingAsync(optimized.Arguments, optimized.Configuration));
            }
        };
        made.OpenRequested += (_, method) => IdeErrors.Observe(OpenMethodAsync(method));
        made.FramesPage.ControlOpened += (_, control) => IdeErrors.Observe(OpenControlAsync(control));
        made.GamePage.FunctionOpened += (_, opened) => IdeErrors.Observe(OpenScriptAsync(opened.Function, opened.Folder));
        made.ScriptOpened += (_, opened) => IdeErrors.Observe(OpenScriptAsync(opened.Function, opened.Folder));
        made.UnityPage.MethodOpened += (_, method) => IdeErrors.Observe(OpenMethodAsync(new ProfiledMethod(method.Name, method.Code)));
        made.GamePage.MethodOpened += (_, method) => IdeErrors.Observe(OpenMethodAsync(new ProfiledMethod(method.Name, method.Code)));
        made.OpenSnapshotRequested += (_, _) => IdeErrors.Observe(PickSnapshotAsync());
        made.OpenKeptRequested += (_, path) => IdeErrors.Observe(OpenSnapshotAsync(path));
        made.RenameRequested += (_, file) => Rename(file);
        made.RemoveRequested += (_, files) => IdeErrors.Observe(RemoveAsync(files));
        made.CompareRequested += (_, two) => IdeErrors.Observe(CompareAsync(two.Before, two.After));
        made.RevealSnapshotsRequested += (_, _) =>
        {
            Directory.CreateDirectory(SnapshotFolder);
            parts.ShowInFileManager(SnapshotFolder);
        };
        made.MemoryRequested += (_, _) => IdeErrors.Observe(MemorySnapshotAsync());
        if (listed is ({ } folder, { } files))
        {
            made.ShowKept(folder, files, Facts.Runs);
        }
        return made;
    }

    /// <summary>The open folder's snapshots listed on the Snapshots page, or kept for it until it is built.</summary>
    private void ShowKept(string folder, IReadOnlyList<SnapshotFile> files)
    {
        listed = (folder, files);
        view?.ShowKept(folder, files, Facts.Runs);
    }

    /// <summary>What a window keeping no state holds of its recordings while it stands.</summary>
    private SnapshotsState unkept = new();

    /// <summary>What is kept of the open folder's recordings beside their traces.</summary>
    private SnapshotsState Facts => Session.State?.Snapshots.Value ?? unkept;

    private void Keep(SnapshotsState facts)
    {
        unkept = facts;
        Session.State?.Snapshots.Set(facts);
    }

    /// <summary>The files of the recordings the person named, the last to go of those past the cap.</summary>
    private HashSet<string> Named() => [.. Facts.Runs.Where(r => r.Value.Name is not null).Select(r => r.Key)];

    /// <summary>What was kept of the recordings removed for good let go.</summary>
    private void LetGo(IReadOnlyList<SnapshotFile> removed)
    {
        if (removed.Any(file => Facts.Runs.ContainsKey(file.Name)))
        {
            Keep(removed.Aggregate(Facts, (facts, file) => facts.With(file.Name, null)));
        }
    }

    /// <summary>Delete on the Snapshots page: the recordings go to the Trash, a game's frames beside a trace with it, and what was kept
    /// of each goes; one that can't is said, and stays listed.</summary>
    private async Task RemoveAsync(IReadOnlyList<SnapshotFile> files)
    {
        List<SnapshotFile> gone = [];
        Words? kept = null;
        foreach (SnapshotFile file in files)
        {
            try
            {
                await Trash.MoveAsync(file.Path, () => null);
                gone.Add(file);
                if (File.Exists(GameProfile.PathOf(file.Path)))
                {
                    await Trash.MoveAsync(GameProfile.PathOf(file.Path), () => null);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                kept = ProfilingWords.SnapshotNotDeleted(name: View.NameOf(file), why: RefusedException.Of(error));
            }
        }
        LetGo(gone);
        if (kept is not null)
        {
            parts.Say(kept);
        }
        if (listed is ({ } folder, { } shown))
        {
            ShowKept(folder, [.. shown.Except(gone)]);
        }
    }

    /// <summary>Rename on the Snapshots page: the name the person gives a recording, kept beside its trace.</summary>
    private void Rename(SnapshotFile file) => parts.AskName?.Invoke(ProfilingWords.RenameSnapshot, View.NameOf(file), name =>
    {
        SnapshotFacts known = Facts.Runs.GetValueOrDefault(file.Name) ?? new SnapshotFacts();
        Keep(Facts.With(file.Name, known with { Name = name }));
        if (listed is ({ } folder, { } files))
        {
            ShowKept(folder, files);
        }
        return null;
    });

    /// <summary>Two kept recordings compared on the Comparison page, both read again from their traces, off the UI thread; a
    /// reading one another asked for later overtook is dropped.</summary>
    public async Task CompareAsync(SnapshotFile before, SnapshotFile after)
    {
        ProjectSession comparing = Session;
        int asked = ++showings;
        IReadOnlyList<string> folders = OwnFolders(comparing);
        IReadOnlyDictionary<string, SnapshotFacts> known = Facts.Runs;
        parts.Say(ProfilingWords.ComparingSnapshots);
        try
        {
            RunComparison compared = await BackgroundWork.Run(() =>
            {
                Snapshot was = Read(before);
                Snapshot now = Read(after);
                return new RunComparison(was, now, MethodSources.OwnAmong(was.Candidates.Concat(now.Candidates).Select(c => c.ModuleFile), OwnIn(folders)));
            });
            if (asked != showings || comparing != Session || comparing.IsEnded)
            {
                return;
            }
            Remember(before, compared.Before);
            Remember(after, compared.After);
            parts.Dock.Show(ToolWindowIds.Profiler);
            View.ShowComparison(compared, before, after);
            (Words was, Words now) = View.NamedApart(before, after);
            parts.Say(ProfilingWords.SnapshotsCompared(was, now));
        }
        catch (Exception error) when (error is InvalidOperationException || TraceFailures.Of(error))
        {
            parts.Refuse(ProfilingWords.NotCompared(RefusedException.Of(error)));
        }

        Snapshot Read(SnapshotFile file)
        {
            Snapshot read = Snapshot.Read(file.Path);
            if (known.TryGetValue(file.Name, out SnapshotFacts? facts))
            {
                read.Recall(facts);
            }
            return read;
        }
    }

    /// <summary>How many snapshots and comparisons were asked for or shown: one read for longer than it took another to come is not
    /// shown over that.</summary>
    private int showings;

    /// <summary>What a recording read again tells that was not kept of it, one of before anything was, kept from now on.</summary>
    private void Remember(SnapshotFile file, Snapshot read)
    {
        SnapshotFacts? known = Facts.Runs.GetValueOrDefault(file.Name);
        if (known?.LengthMs is null)
        {
            Keep(Facts.With(file.Name, read.Facts(known?.Name)));
            if (listed is ({ } folder, { } files))
            {
                ShowKept(folder, files);
            }
        }
    }

    private ProjectSession Session => parts.Session();

    /// <summary>The window follows another session from now: what the profiler window showed of the last one's run, which
    /// that folder's end ended, goes with it, its memory snapshots too, and Get Snapshot no longer answers with that run's
    /// reading.</summary>
    public void Rebind()
    {
        snapshotting = null;
        if (view is not null && (view.IsFollowing || view.CanKill))
        {
            view.Stopped(ProfilingWords.EndedWithFolder(profilingName));
        }
        view?.ForgetMemory();
    }

    /// <summary>Where the open folder's snapshots are kept, a .nettrace file a run: beside its state, the newest
    /// <see cref="Snapshots.Kept"/>. With no folder open, the store's own.</summary>
    public string SnapshotFolder => Path.Combine(Session.Folder is not { } folder ? parts.StateFolder() : State.ProjectState.FolderOf(parts.StateFolder(), folder), "snapshots");

    /// <summary>Lists the open folder's snapshots in the profiler window, after taking off those past the cap; read off
    /// the UI thread.</summary>
    public async Task KeepSnapshotsAsync(bool trim = false)
    {
        ProjectSession profiled = Session;
        CancellationToken closing = profiled.Aspire.ClosingToken;
        string kept = SnapshotFolder;
        HashSet<string> named = Named();
        using IDisposable held = BackgroundWork.Scope();
        // Held by the scope, and back on no thread of the window's, which may be gone by then.
        (IReadOnlyList<SnapshotFile> files, IReadOnlyList<SnapshotFile> removed) = await BackgroundWork.Unheld(() =>
        {
            IReadOnlyList<SnapshotFile> trimmed = trim ? Snapshots.Trim(kept, named) : [];
            return (Snapshots.List(kept), trimmed);
        }).ConfigureAwait(false);
        if (closing.IsCancellationRequested)
        {
            return;
        }
        try
        {
            await UiThread.InvokeAsync(() =>
            {
                if (!closing.IsCancellationRequested && !profiled.IsEnded && profiled == Session && kept == SnapshotFolder)
                {
                    LetGo(removed);
                    ShowKept(kept, files);
                }
                return true;
            }).WaitAsync(closing).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (closing.IsCancellationRequested)
        {
        }
    }

    /// <summary>Resolves and builds the chosen configuration, then starts its plan under the profiler from its first
    /// instruction, with these arguments in place of its own if given. Null once it runs, or what stopped it, which the
    /// profiler window says too (all but a failed build, which the Build window shows).</summary>
    public async Task<Words?> ProfileAsync(string? arguments = null, RunConfiguration? configuration = null)
    {
        ProjectSession profiled = Session;
        if (WhyNotProfile(profiled, configuration) is { } busy)
        {
            return busy;
        }
        // A Unity project's configuration plays in the person's editor, profiled there once it plays.
        if ((configuration ?? profiled.Configurations.Chosen) is { UnityEditor: true } && PlayedInUnity(profiled) is { } played)
        {
            return Paused(played) ?? await AttachTargetAsync(played);
        }
        if ((configuration ?? profiled.Configurations.Chosen) is { } chosen && profiled.Aspire.IsAspire(chosen) && parts.ProfileAspire is { } aspire)
        {
            return await aspire(chosen, arguments);
        }
        Words name = (configuration ?? profiled.Configurations.Chosen)?.Name is { } chosenName ? Words.Verbatim(chosenName) : ProfilingWords.TheProgram;
        if (parts.Actions.Work.Begin(AppActions.Profile, ProfilingWords.WorkingOut(name)) is not { } work)
        {
            return parts.Actions.Work.Busy(AppActions.Profile);
        }
        launching = profiled;
        try
        {
            Words? problem = await LaunchAsync(profiled, arguments, work, configuration);
            if (problem is not null)
            {
                work.Tell(false, problem);
            }
            return problem;
        }
        finally
        {
            if (launching == profiled)
            {
                launching = null;
            }
            // Last, as its end is what the toolbar's buttons follow.
            work.Dispose();
        }
    }

    /// <summary>The folder whose Profile has yet to hand its run over (resolving, building, or waiting for the program to
    /// reach the profiler): another Profile or Attach Profiler there would start a run the window could not reach.</summary>
    private ProjectSession? launching;

    /// <summary>Why another run cannot be profiled in a folder now: one is, or one is still starting.</summary>
    private Words? Busy(ProjectSession folder) => folder.Profiling is not null || launching is not null ? Refusals.Profiling : null;

    /// <summary>Why Profile cannot start another program: the one it started last goes on after its snapshot, and Kill, Stop
    /// and the folder's end reach one such program at a time.</summary>
    private static Words? GoesOn(ProjectSession folder) =>
        folder.Profiled is { Run.HasExited: false } program ? ProfilingWords.GoesOn(program.Name) : null;

    /// <summary>Why Profile cannot start a program now: the Run console it writes to is another configuration's program's,
    /// running or about to, whose output it would clear and whose typing it would take, but for a Run of the same that waits
    /// for the last to shut down, whose place it takes. What runs of the configuration
    /// profiled is ended first (<see cref="BuildRunController.EndRunningAsync"/>).</summary>
    private Words? RunConsoleTaken(ProjectSession folder, RunConfiguration? chosen) =>
        parts.Actions.Work.Of(AppActions.RunProgram) is { } running && !(chosen is not null && parts.Builds().Awaits(chosen.Name)) ? ActionWork.Busy(running)
        : folder.Runner.IsRunning && (chosen is null || !parts.Builds().RunsOwnProgram(chosen.Name)) ? ProfilingWords.RunConsoleTaken
        : null;

    /// <summary>Why Profile cannot start now, or null when it can.</summary>
    private Words? WhyNotProfile(ProjectSession folder, RunConfiguration? configuration = null)
    {
        RunConfiguration? chosen = configuration ?? folder.Configurations.Chosen;
        if (folder.Folder is not null && !folder.Trusted)
        {
            return Refusals.Untrusted;
        }
        return Busy(folder) ?? (chosen is not null && folder.Aspire.IsAspire(chosen) ? null
            : GoesOn(folder) ?? (chosen?.Console == ConsoleKind.Terminal ? null : RunConsoleTaken(folder, chosen)));
    }

    private async Task<Words?> LaunchAsync(ProjectSession profiled, string? arguments, Working work, RunConfiguration? configuration)
    {
        BuildRunController builds = parts.Builds();
        if ((configuration ?? profiled.Configurations.Chosen) is not { } chosen)
        {
            return profiled.NothingTo("profile");
        }
        if (chosen.IsContainer)
        {
            return await LaunchInContainersAsync(profiled, chosen, work);
        }
        return await builds.WithStepsAsync(chosen, work, "profile", () => LaunchAsync(profiled, chosen, arguments, work));
    }

    /// <summary>Starts a configuration's program under the profiler, what ran of it ended; null once it runs, else why not.</summary>
    private async Task<Words?> LaunchAsync(ProjectSession profiled, RunConfiguration chosen, string? arguments, Working work)
    {
        using IDisposable held = BackgroundWork.Scope();
        BuildRunController builds = parts.Builds();
        (LaunchPlan? plan, Words? problem, bool unresolved) = await builds.PrepareAsync(chosen, arguments, work, collects: true, refuses: BuildRunController.NotDebugged);
        // A failed build is the Build window's to show, a stop or the folder's end nobody's.
        if (plan is null && !unresolved)
        {
            return problem;
        }
        ConfigurationCopy? copied = null;
        if (plan is not null)
        {
            (plan, copied) = await RecordableAsync(plan);
        }
        using ConfigurationCopy? startedOn = copied;
        parts.Dock.Show(ToolWindowIds.Profiler);
        if ((plan is null ? problem : plan.Functions ? Refusals.FunctionsUnprofiled(plan.Name)
            : plan.MacCatalyst is not null ? Refusals.MacCatalystUnprofiled(plan.Name)
            : plan.WhyNot("profile")) is { } why)
        {
            plan?.Dashboard?.Dispose();
            View.Stopped(why);
            return why;
        }
        // .NET Framework's debugging library loads only into a process of its program's processor, which the debugger's host is.
        (string? host, Words? unhosted) = plan!.OnNetFramework is null ? (null, null) : await profiled.Debug.HostAsync(plan.RunsAs, work, work.Stopping);
        if (unhosted is not null)
        {
            plan.Dashboard?.Dispose();
            View.Stopped(unhosted);
            return unhosted;
        }
        // Its logs and traces' dashboard, ended with the program once it runs, else with this start.
        Telemetry.RunDashboard? dashboard = plan.Dashboard;
        OutputView run = parts.RunConsole;
        // An Avalonia app is profiled with the inspector in it, which records its frames into the run's trace.
        (LaunchPlan listened, Godot.GodotGame? game) = profiled.Listened(plan);
        LaunchPlan launched = profiled.InspectedProfile(listened);
        LiveApp? inspected = profiled.ProfiledApp;
        // A configuration that uses the terminal runs in a tab of the Terminal window, its keys its own, the Run console left as it is.
        bool inTerminal = launched.Console == ConsoleKind.Terminal && parts.InTerminal is not null;
        using CancellationTokenSource stop = new();
        // The toolbar's Stop ends the start as the window's Kill does.
        using CancellationTokenRegistration toolbarStop = work.Stopping.Register(stop.Cancel);
        work.Say(ProfilingWords.Starting(chosen.Name));
        try
        {
            ProfileTarget target = new(launched.Program, launched.Arguments, launched.WorkingDirectory, launched.Environment)
            {
                Called = launched.Godot is not null || launched.ByAppHost || startedOn is not null ? launched.ProgramName : null,
                OwnDesktop = launched.OnOwnDesktop ? launched.OwnDesktopWhy : null,
                Leaving = start => launched.Leaving(start),
            };
            if (!inTerminal)
            {
                IdeErrors.Observe(profiled.Runner.LetGoOfLeft());
                run.Clear();
                foreach (Words note in plan!.Notes)
                {
                    run.Say(note);
                }
                builds.ShowInRun(chosen.Name);
            }
            // What the program says it needs is heard from the Run console it writes to; one in the terminal needs nothing more.
            builds.HearProfiled(inTerminal ? null : run, chosen.Name);
            ConsoleSink console = run.Sink;
            // Its output, which what it leaves running may go on writing to the console past its end.
            List<TextReader> streams = [];
            CancellationTokenSource letGo = new();
            ProfilingSession running;
            TerminalRun? tab = null;
            // Kill is there while the program starts; the folder's end ends it too.
            starting = stop;
            profiled.ProfileStarting = stop;
            View.Starting(chosen.Name);
            // Held until the program has reached the profiler (or never will), not while it runs: that is the person's.
            using (BackgroundWork.Scope())
            {
                ProgramPump pump = (reader, error, lines) =>
                {
                    lock (streams)
                    {
                        streams.Add(reader);
                    }
                    return console.PumpAsync(reader, error ? ConsoleStream.Error : ConsoleStream.Output, letGo.Token, lines);
                };
                // A game of GDScript alone runs no .NET code to sample: Godot's own profiler's frames are the whole run.
                (tab, running) = inTerminal ? await StartInTerminalAsync(chosen.Name, launched, target, host, stop.Token)
                    : (null, launched.ScriptsAlone ? await ProfilingSession.StartFramesAsync(target, SnapshotFolder, pump)
                        : launched.OnNetFramework is not null ? await ProfilingSession.StartHeldAsync(target, SnapshotFolder, host, pump, stop.Token)
                        : await ProfilingSession.StartAsync(target, SnapshotFolder, SocketFolders.Own(State.StateStore.DefaultRoot), pump, stop.Token, Tasks));
            }
            starting = null;
            if (game is not null)
            {
                Record(running, game);
            }
            profiled.Profiling = running;
            if (!inTerminal)
            {
                builds.FollowInRun(plan, running.ProcessId, running.ExitedAsync());
            }
            TaskCompletionSource landed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            ProfiledProgram program = new(running, chosen.Name, target.Name, landed.Task)
            {
                Terminal = tab,
                DropOutput = async () =>
                {
                    letGo.Cancel();
                    await running.Reading.Ended();
                    ChildProcesses.DropOutput(streams);
                },
            };
            profiled.Profiled = program;
            ConsoleInput? input = running.Input is { } writer ? ProgramInput.Of(writer) : null;
            // Only its end puts the run away, however that comes: a snapshot leaves the program running.
            builds.Keep(dashboard, running.ExitedAsync(), () => false, said =>
            {
                if (inTerminal)
                {
                    parts.Say(said);
                }
                else
                {
                    run.Say(said);
                }
            });
            dashboard = null;
            IdeErrors.Observe(running.ExitedAsync().ContinueWith(_ => UiThread.Post(() =>
            {
                game?.Dispose();
                Ended(profiled, program, inspected, input, landed);
            }), TaskScheduler.Default));
            if (profiled.IsEnded)
            {
                // Its folder was left as it started: it ends with the folder's other programs.
                program.Kill();
                return Refusals.SolutionClosed;
            }
            profilingName = chosen.Name;
            release = profiled.Workspace is { } workspace && chosen.AsRelease(workspace, profiled.BuildChoices) is { } optimized ? (optimized, arguments) : null;
            if (!inTerminal)
            {
                run.Input = input;
            }
            View.Running(chosen.Name, () => running.Elapsed, heapTip: HeapTip(running));
            Words said = !running.Samples ? FramesAloneSaid(chosen.Name)
                : inTerminal ? plan!.Notes.Count == 0 ? ProfilingWords.ProfilingInTerminal(chosen.Name) : ProfilingWords.ProfilingInTerminalNoted(chosen.Name, plan.Notes.Aggregate(Clauses.Then))
                : ProfilingWords.Profiling(chosen.Name);
            parts.Say(said);
            work.Tell(true, said);
            return null;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Killed as it started, or its folder closed: the start ended the program and its port.
            inspected?.Dispose();
            game?.Dispose();
            if (profiled.IsEnded)
            {
                // Its Kill goes, unless the next folder's Profile has started since.
                if (starting == stop)
                {
                    View.Stopped();
                }
                return Refusals.SolutionClosed;
            }
            profiled.Profiling = null;
            Words stopped = ProfilingWords.StoppedAsStarted(chosen.Name);
            View.Stopped(stopped);
            parts.Say(stopped);
            return stopped;
        }
        catch (Exception error) when (error is ProfilingException or System.ComponentModel.Win32Exception || DiagnosticsFailures.Of(error))
        {
            inspected?.Dispose();
            game?.Dispose();
            profiled.Profiling = null;
            View.Stopped(RefusedException.Of(error));
            return RefusedException.Of(error);
        }
        finally
        {
            if (starting == stop)
            {
                starting = null;
            }
            if (profiled.ProfileStarting == stop)
            {
                profiled.ProfileStarting = null;
            }
            dashboard?.Dispose();
        }
    }

    /// <summary>The plan as Profile starts it: on a copy of its runtime configuration where its build turned off what the
    /// recording asked for comes by, the event sources that tell of async operations and of an Avalonia app's frames, and the
    /// startup hooks the frames' inspector goes in by; every other limit of the build's stands. As it was, with no copy,
    /// for any other program, or one that starts on its own configuration alone (<see cref="LaunchPlan.StartedOn"/>).</summary>
    private async Task<(LaunchPlan Plan, ConfigurationCopy? Configuration)> RecordableAsync(LaunchPlan plan)
    {
        bool framed = LiveApp.KeptOut(plan, wpf: false) || LiveApp.Inspected(plan, wpf: false) is not null;
        string[] needed = framed ? [RuntimeSwitches.EventSource, RuntimeSwitches.StartupHooks] : Tasks ? [RuntimeSwitches.EventSource] : [];
        if (needed.Length == 0 || plan.Built is not { } assembly || plan.Configured() is null)
        {
            return (plan, null);
        }
        try
        {
            if (await ConfigurationCopy.OfAsync(assembly, needed) is { } copy)
            {
                if (plan.StartedOn(copy) is { } started)
                {
                    return (started, copy);
                }
                copy.Dispose();
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"{plan.Name} is profiled as its build made it, without what that turned off: {error.Message}");
        }
        return (plan, null);
    }

    /// <summary>Starts a program to profile in a tab of the Terminal window, shown, its keys going to it: held at its start by
    /// its runtime until the profiler records it there, then let go, so the run has it from its first instruction (a game of
    /// GDScript alone, which runs no .NET code, is not held, its run Godot's own frames; nor one on .NET Framework, sampled by the
    /// sampler <paramref name="host"/> runs from as it is there). A start that fails, or is stopped,
    /// ends the program, its tab saying how it ended; one that fails is a <see cref="ProfilingException"/> saying why.</summary>
    private async Task<(TerminalRun Tab, ProfilingSession Running)> StartInTerminalAsync(string name, LaunchPlan launched, ProfileTarget target, string? host, CancellationToken stop)
    {
        string program = GodotConsole.Program(launched, launched.Program);
        System.Diagnostics.ProcessStartInfo start = ChildProcesses.Command(program, launched.Arguments, launched.WorkingDirectory);
        ChildProcesses.WithVariables(start, launched.Environment);
        if (!launched.ScriptsAlone && launched.OnNetFramework is null)
        {
            ChildProcesses.WithVariables(start, HeldStart.Variables(changeable: false));
        }
        TerminalRun tab;
        try
        {
            tab = await parts.InTerminal!(name, start);
        }
        catch (LaunchException failed)
        {
            throw new ProfilingException(RefusedException.Of(failed), failed);
        }
        try
        {
            // Through Godot's console wrapper, the game is the process the wrapper starts.
            await GodotConsole.FollowAsync(tab, launched.Program, program);
            return (tab, launched.ScriptsAlone ? ProfilingSession.AttachFrames(tab.Debuggee, target.Name, SnapshotFolder)
                : launched.OnNetFramework is not null ? await ProfilingSession.AttachHeldAsync(tab.Debuggee, target.Name, SnapshotFolder, host, stop)
                : await ProfilingSession.AttachAsync(tab.Debuggee, target.Name, SnapshotFolder, stop, resume: true, Tasks));
        }
        catch (LaunchException unfollowed)
        {
            throw new ProfilingException(RefusedException.Of(unfollowed), unfollowed);
        }
        catch (Exception failed) when (failed is ProfilingException or OperationCanceledException)
        {
            tab.End();
            throw;
        }
    }

    /// <summary>Profile of a container configuration: brought up as Run brings it (its log in the Run console, Stop taking it
    /// down), the one .NET service it profiles held at its start until the one recording of a service records it there
    /// (<see cref="RecordServiceAsync"/>), which lets it go, so the run has it from its first instruction; the rest run as Run
    /// runs them. The program is the container's, not Kill's: Get Snapshot ends the recording and the run goes on, and Stop
    /// reads the snapshot before the containers go.</summary>
    private async Task<Words?> LaunchInContainersAsync(ProjectSession profiled, RunConfiguration chosen, Working work)
    {
        BuildRunController builds = parts.Builds();
        using CancellationTokenSource stop = new();
        // The window's Kill, and the folder's end, end the start as the toolbar's Stop does: its containers taken down.
        using CancellationTokenRegistration killed = stop.Token.Register(work.Cancel);
        starting = stop;
        profiled.ProfileStarting = stop;
        parts.Dock.Show(ToolWindowIds.Profiler);
        View.Starting(chosen.Name);
        Words? failed;
        try
        {
            failed = await builds.ProfileContainersAsync(chosen, work);
        }
        finally
        {
            if (starting == stop)
            {
                starting = null;
            }
            if (profiled.ProfileStarting == stop)
            {
                profiled.ProfileStarting = null;
            }
        }
        if (profiled.IsEnded)
        {
            return Refusals.SolutionClosed;
        }
        // A start that failed once recording had begun read its snapshot as it took its containers down, which the window shows.
        bool recorded = profiled.ContainerRun?.Profiled is not null;
        Words? why = failed ?? (recorded ? null : NoneProfiled(chosen.Name, profiled.ContainerRun));
        if (why is not null && !recorded)
        {
            View.Stopped(why);
        }
        return why;
    }

    /// <summary>Why a container configuration's Profile recorded nothing: each service it held for the profiler that the
    /// profiler could not reach, with why, else that it started none.</summary>
    private static Words NoneProfiled(string name, ContainerRun? run) => run?.Unreached is { Count: > 0 } unreached
        ? ProfilingWords.NoServiceProfilerReaches(name, unreached.Select(u => LaunchWords.ServiceNoted(u.Key, u.Value)).Aggregate(Clauses.Then))
        : ProfilingWords.NoServiceToProfile(name);

    /// <summary>What a memory snapshot of a run does to its program and the disk; null where none can be taken.</summary>
    private static Words? HeapTip(ProfilingSession run) => run.WhyNoHeap is null ? ProfilingWords.MemorySnapshotTip(held: run.OnNetFramework ? "moment" : "whole") : null;

    /// <summary>A run handed over to the window: the session's, the profiler window following it, and its snapshot read at its
    /// program's end (or its recording's, in a container) unless Get Snapshot read it first.</summary>
    private void Follow(ProjectSession profiled, ProfilingSession running, string name, bool killable)
    {
        profiled.Profiling = running;
        profilingName = name;
        release = null;
        View.Running(name, () => running.Elapsed, killable, HeapTip(running));
        parts.Dock.Show(ToolWindowIds.Profiler);
        parts.Say(running.Samples ? ProfilingWords.ProfilingFromNow(name) : FramesAloneSaid(name));
        IdeErrors.Observe(running.ExitedAsync().ContinueWith(_ => UiThread.Post(() =>
        {
            if (profiled.Profiling == running && profiled == Session)
            {
                IdeErrors.Observe(SnapshotAsync());
            }
            else if (profiled.IsEnded)
            {
                // Its folder's end let go of the run, read by no one.
                BackgroundWork.Track(running.DisposeAsync().AsTask());
            }
        }), TaskScheduler.Default));
    }

    /// <summary>What the status says of a snapshot read: what it holds, and that it is kept among the Snapshots page's, which
    /// names their folder, deep in Passenger's state, with a button that shows it. One whose trace was cut short says so,
    /// as its program's end where the program has <paramref name="ended"/>.</summary>
    public static Words SnapshotSaid(string name, Snapshot snapshot, bool ended = false) => snapshot.FramesAlone
        ? ProfilingWords.SnapshotOfFrames(name, snapshot.GameFrames.Count)
        : snapshot.CutShort is { } cut
        ? ended ? ProfilingWords.SnapshotEndedEarly(name, snapshot.Samples) : ProfilingWords.SnapshotCutShort(name, cut.TrimEnd('.'), snapshot.Samples)
        : ProfilingWords.SnapshotOf(name, snapshot.Samples);

    /// <summary>What Profile says of a Godot game of GDScript alone it runs, whose run is Godot's own frames.</summary>
    public static Words FramesAloneSaid(string name) => ProfilingWords.FramesAlone(name);

    /// <summary>A Godot game's own frame profile recorded beside the run's samples, ended as the run is read.</summary>
    private static void Record(ProfilingSession running, Godot.GodotGame game)
    {
        Passenger.Profiler.GameRecording recording = new(game.Framework, game.Folder, !game.Headless) { Passengers = Godot.GodotAgent.IsScript };
        running.Game = recording;
        game.Profile(recording);
    }

    /// <summary>A Unity Editor's Play mode's frames recorded beside the run's samples of the editor; why not, where they can't be.</summary>
    private static Words? Record(ProfilingSession running, Unity.UnityPlayMode play)
    {
        Passenger.Profiler.GameRecording recording = new(play.Framework, play.Editor.Project, draws: true) { Kind = Passenger.Profiler.FrameEngine.Unity };
        running.Game = recording;
        return play.RecordFrames(recording);
    }

    /// <summary>A program Profile started has ended (by itself, killed, or with its folder) and the Run console has the last
    /// of what it wrote: a run still recording shows its snapshot, and the run is put away.</summary>
    private void Ended(ProjectSession profiled, ProfiledProgram program, LiveApp? inspected, ConsoleInput? input, TaskCompletionSource landed)
    {
        try
        {
            inspected?.Dispose();
            OutputView run = parts.RunConsole;
            // Typing goes on to whatever has had the Run console since.
            if (run.Input == input)
            {
                run.Input = null;
            }
            run.Flush();
            if (program.Terminal is null && !profiled.IsEnded)
            {
                IdeErrors.Observe(LeaveStartedAsync(profiled, program, run));
            }
            if (profiled.Profiled == program)
            {
                profiled.Profiled = null;
            }
            if (profiled.Profiling == program.Run && profiled == Session)
            {
                // Read, then put away.
                IdeErrors.Observe(SnapshotAsync());
                return;
            }
            BackgroundWork.Track(program.Run.DisposeAsync().AsTask());
            if (profiled == Session)
            {
                ShowKill();
            }
        }
        finally
        {
            landed.TrySetResult();
        }
    }

    /// <summary>What a profiled program left running as it ended by itself is the person's from now on, as a program Run
    /// started leaves it: named in the console, its output shown there until the next start.</summary>
    private static async Task LeaveStartedAsync(ProjectSession profiled, ProfiledProgram program, OutputView console)
    {
        bool held = !program.Run.Killed && !program.Run.Reading.IsCompleted;
        IReadOnlyList<LeftProgram> left = await program.Run.LeaveStartedAsync();
        if (left.Count > 0)
        {
            console.Say(ProcessRunner.LeftRunning(left));
        }
        if (held)
        {
            profiled.Runner.ShowsLeft(program.DropOutput);
        }
    }

    /// <summary>Kill is there while the program Profile started runs, unless the window follows another's run.</summary>
    private void ShowKill() =>
        view?.ShowKill(starting is not null || Session.Profiled is { } program
            && (Session.Profiling is not { } recording || recording.Place is null && recording.ProcessId == program.Run.ProcessId));

    /// <summary>Attach Profiler: profiles the program Debug, Run or Profile started, from now until Get Snapshot or its end;
    /// an Avalonia app's inspector records its frames for as long, and the program goes on as it was after. A program in a
    /// container (the one debugged there, <paramref name="inContainer"/>, or, with <paramref name="choose"/> and nothing of
    /// the folder's running, one chosen among the running containers' .NET programs) is recorded there by Passenger's tools,
    /// a program held at its start let go once recording. Null once it is profiled, else why not.</summary>
    public Task<Words?> AttachAsync(DotnetProcess? inContainer = null, bool choose = false)
    {
        UiThread.Check();
        if (inContainer is not null)
        {
            AttachTarget there = InContainer(inContainer, ContainerPaths.None, resume: true);
            return Paused(there) is { } held ? Task.FromResult<Words?>(held) : AttachTargetAsync(there);
        }
        AttachTarget? target = Attachable(out Words? problem);
        if ((problem ?? (target is null ? null : Paused(target))) is { } refused)
        {
            return Task.FromResult<Words?>(refused);
        }
        // A service of a run of services, recorded through its run, which Stop reads first.
        if (target?.Run is { } run)
        {
            return Busy(Session) is { } busy ? Task.FromResult<Words?>(busy) : parts.Builds().ProfileServiceAsync(run, target.Name);
        }
        return AttachTargetAsync(target, choose);
    }

    /// <summary>The one recording of a service of a run of services, a container run's or an Aspire AppHost's, held at its
    /// start (its run's Profile) or as it runs (<paramref name="asItRuns"/>): its program recorded where its kind runs it
    /// (<see cref="ServiceProgram.Recorded"/>, else on this machine), a program held at its start let go once recording, the
    /// profiler window following it, and the run told what Stop, a restart and Rerun end first
    /// (<see cref="ServiceRun.Profiled"/>, <see cref="ServiceRun.EndProfiling"/>). Null once it records, else why not.</summary>
    public async Task<Words?> RecordServiceAsync(ServiceRun run, IRunService service, ServiceProgram program, bool asItRuns, CancellationToken stop)
    {
        UiThread.Check();
        ProjectSession profiled = Session;
        // Profile's own start (a container configuration's) is under way as its held service is recorded: that is no other.
        if (profiled.Profiling is not null || asItRuns && launching is not null)
        {
            return Refusals.Profiling;
        }
        string name = run.NameOf(service);
        bool ours = launching is null;
        launching ??= profiled;
        ProfilingSession recording;
        try
        {
            View.Starting(name);
            parts.Dock.Show(ToolWindowIds.Profiler);
            string snapshots = SnapshotFolder;
            string file = FileName(service.Name);
            bool tasks = Tasks;
            using (BackgroundWork.Scope())
            {
                recording = program.Recorded is { } place
                    ? await ProfilingSession.AttachAsync(program.Id, file, snapshots, place, resume: true, stop, tasks)
                    : await BackgroundWork.Run(() => ProfilingSession.AttachAsync(program.Id, file, snapshots, stop, resume: true, tasks), stop);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            View.Stopped(ProfilingWords.StoppedAsStarted(name));
            throw;
        }
        catch (Exception refused) when (refused is ProfilingException or System.ComponentModel.Win32Exception || DiagnosticsFailures.Of(refused))
        {
            Words why = ProfilingWords.CouldNotProfile(service.Name, RefusedException.Of(refused));
            if (profiled == Session && !profiled.IsEnded)
            {
                View.Stopped(why);
            }
            return why;
        }
        finally
        {
            if (ours && launching == profiled)
            {
                launching = null;
            }
        }
        if (profiled != Session || profiled.IsEnded || run.IsStopped || profiled.Profiling is not null)
        {
            // Its run, or its folder, ended as the recording began, or another took the window meanwhile: read by no one.
            await recording.DisposeAsync();
            return profiled != Session || profiled.IsEnded ? Refusals.SolutionClosed
                : run.IsStopped ? ProfilingWords.StoppedAsRecordingBegan(run.Name, service.Name) : Refusals.Profiling;
        }
        Follow(profiled, recording, name, killable: false);
        run.Profiled = service;
        run.EndProfiling = () => profiled.Profiling == recording && profiled == Session ? SnapshotAsync() : Task.CompletedTask;
        return null;
    }

    private async Task<Words?> AttachTargetAsync(AttachTarget? target, bool choose = false)
    {
        UiThread.Check();
        ProjectSession profiled = Session;
        if (Busy(profiled) is { } busy)
        {
            return busy;
        }
        launching = profiled;
        string snapshotFolder = SnapshotFolder;
        try
        {
            if (target is null && choose)
            {
                DotnetProcess? chosen = await parts.ChooseInContainer();
                if (profiled != Session || profiled.IsEnded)
                {
                    return Refusals.SolutionClosed;
                }
                if (chosen is null)
                {
                    return NoneChosen;
                }
                target = InContainer(chosen, ContainerPaths.None, resume: true);
            }
            return target is null ? NothingRunning : await AttachTargetAsync(profiled, target, snapshotFolder);
        }
        finally
        {
            if (launching == profiled)
            {
                launching = null;
            }
        }
    }

    /// <summary>The attach itself, its work said in the status bar from the first moment to the run's hand-over, Stop ending
    /// it; a program the debugger pauses as it waits is said to hold it.</summary>
    private async Task<Words?> AttachTargetAsync(ProjectSession profiled, AttachTarget target, string snapshotFolder)
    {
        parts.Dock.Show(ToolWindowIds.Profiler);
        if (parts.Actions.Work.Begin(AppActions.AttachProfiler, ProfilingWords.Attaching(target.Name)) is not { } work)
        {
            return parts.Actions.Work.Busy(AppActions.AttachProfiler);
        }
        using (work)
        {
            if (target.Watched is { } app)
            {
                int? started = await BackgroundWork.Run(() => DotnetProcesses.Under(target.ProcessId, app));
                if (started is not int process)
                {
                    Words why = ProfilingWords.WatchYetToStart(target.Name, app);
                    if (profiled == Session && !profiled.IsEnded)
                    {
                        View.Stopped(why);
                    }
                    return why;
                }
                target = target with { ProcessId = process };
            }
            if (profiled.IsEnded || profiled != Session)
            {
                return Refusals.SolutionClosed;
            }
            if (Paused(target) is { } paused)
            {
                View.Stopped(paused);
                return paused;
            }
            ProfilingSession running;
            Godot.GodotGame? game = target.Elsewhere is null ? profiled.Games.FirstOrDefault(g => g.ProcessId == target.ProcessId) : null;
            Action unfollow = SayPauses(work, target.ProcessId, target.Elsewhere?.Container, target.Name, ToProfile);
            bool tasks = Tasks;
            try
            {
                using (BackgroundWork.Scope())
                {
                    bool onFramework = target.Elsewhere is null && OperatingSystem.IsWindows()
                        && await BackgroundWork.Run(() => DotnetProcesses.OnNetFramework().Any(p => p.Id == target.ProcessId));
                    (string? host, Words? unhosted) = onFramework ? await profiled.Debug.HostAsync(DotnetProcesses.ProcessorOf(target.ProcessId), work, work.Stopping) : (null, null);
                    if (unhosted is not null)
                    {
                        throw new ProfilingException(unhosted);
                    }
                    if (tasks && !onFramework && target.Elsewhere is null && game is not { ScriptsAlone: true })
                    {
                        // The task events wait out the program's start, which the debugger may have paused it in meanwhile.
                        await ProgramStarts.WaitOutAsync(target.ProcessId,
                            UiThread.Marshal<TimeSpan>(due => work.Say(new ProgramStarting(due).Saying(target.Name, ProfilerWords.RecordingAsyncOperations))), work.Stopping);
                        if (Paused(target) is { } pausedSince)
                        {
                            View.Stopped(pausedSince);
                            return pausedSince;
                        }
                    }
                    // A game of GDScript alone runs no .NET code to sample: Godot's own profiler's frames are the whole run.
                    running = target.Elsewhere is not null ? await AttachElsewhereAsync(target, snapshotFolder, work)
                        : game is { ScriptsAlone: true } ? ProfilingSession.AttachFrames(target.ProcessId, target.File, snapshotFolder)
                        : onFramework ? await ProfilingSession.AttachHeldAsync(target.ProcessId, target.File, snapshotFolder, host, work.Stopping)
                        : await ProfilingSession.AttachAsync(target.ProcessId, target.File, snapshotFolder, work.Stopping, tasks: tasks);
                }
            }
            catch (Exception failed) when (failed is ProfilingException || failed is OperationCanceledException && work.IsStopped)
            {
                Words why = failed is ProfilingException ? RefusedException.Of(failed) : ProfilingWords.StoppedAsStarted(target.Name);
                if (profiled == Session && !profiled.IsEnded)
                {
                    View.Stopped(why);
                }
                return why;
            }
            finally
            {
                unfollow();
            }
            if (profiled.IsEnded || profiled != Session || profiled.Profiling is not null)
            {
                await running.DisposeAsync();
                return profiled.IsEnded || profiled != Session ? Refusals.SolutionClosed : Refusals.Profiling;
            }
            if (game is not null)
            {
                Record(running, game);
            }
            Words? unrecorded = target.Elsewhere is null && profiled.UnityPlay is { State: LiveAppState.Connected } play && play.ProcessId == target.ProcessId
                ? Record(running, play) : null;
            // Profile's own program, profiled again, is still Kill's to end.
            Follow(profiled, running, target.Name, killable: target.Elsewhere is null && profiled.Profiled?.Run.ProcessId == target.ProcessId);
            if (unrecorded is not null)
            {
                // Its samples are recorded all the same.
                parts.Refuse(unrecorded);
            }
            return null;
        }
    }

    /// <summary>Why a program cannot be profiled now: the debugger holds it paused.</summary>
    private Words? Paused(AttachTarget target) => Paused(target.ProcessId, target.Elsewhere?.Container, target.Name, ToProfile);

    /// <summary>Why a program (of this machine, or of a container by its id there) cannot be profiled or have its heap read
    /// now, <paramref name="doing"/> it: the debugger holds it paused.</summary>
    private Words? Paused(int processId, string? container, string name, string doing) =>
        Session.Debug.Debugging(processId, container) is { State: DebugState.Paused } ? Refusals.PausedInDebugger(name, doing) : null;

    /// <summary>Has a wait for a program's runtime say, while the debugger pauses that program, that it waits for it to go on,
    /// and its own stage again once it does, until the returned action ends it.</summary>
    private Action SayPauses(Working work, int processId, string? container, string name, string doing)
    {
        if (Session.Debug.Debugging(processId, container) is not { } debugged)
        {
            return () => { };
        }
        string? waiting = null;
        void Said(object? sender, EventArgs e)
        {
            if (debugged.State == DebugState.Paused)
            {
                waiting ??= work.Stage.Shown;
                work.Say(Refusals.PausedInDebugger(name, doing));
            }
            else if (waiting is { } stage)
            {
                waiting = null;
                work.Say(stage);
            }
        }
        debugged.StateChanged += Said;
        return () => debugged.StateChanged -= Said;
    }

    /// <summary>A program in a container to profile there: by its name in its container, its file's name its program's, its
    /// PDBs' paths made this machine's through <paramref name="paths"/>.</summary>
    private static AttachTarget InContainer(DotnetProcess program, ContainerPaths paths, bool resume) =>
        new(program.Id, ProgramNames.In(program.Program, program.Container!), FileName(program.Program)) { Elsewhere = program, Paths = paths, Resume = resume };

    /// <summary>Attach Profiler in a container, under the attach's work: Passenger's tools put in it as the window's (each
    /// stage said, Stop ending it), then the program recorded there.</summary>
    private async Task<ProfilingSession> AttachElsewhereAsync(AttachTarget target, string snapshotFolder, Working work)
    {
        try
        {
            (DotnetProcess found, ProfilePlace place) = await parts.InContainer(target.Elsewhere!, target.Paths ?? ContainerPaths.None,
                UiThread.Marshal<Words>(said => work.Say(said)), work.Stopping);
            work.Say(ProfilingWords.Recording(target.Name));
            return await ProfilingSession.AttachAsync(found.Id, target.File, snapshotFolder, place, target.Resume, work.Stopping, Tasks);
        }
        catch (OperationCanceledException) when (work.IsStopped)
        {
            throw new ProfilingException(ProfilingWords.StoppedAsStarted(target.Name));
        }
        catch (Exception failed) when (failed is ContainerToolsException or ContainerCommandException or FileNotFoundException or TimeoutException
            or System.Text.Json.JsonException or OperationCanceledException)
        {
            throw new ProfilingException(ProfilingWords.CouldNotProfile(target.Name, RefusedException.Of(failed)), failed);
        }
    }

    /// <summary>The program Attach Profiler profiles, of those the folder runs (<see cref="ProjectSession.Running"/>): the
    /// selected Aspire service, else the chosen Debug tab's (in its container, too), else the container run's service Profile
    /// records, else the one Profile started that goes on after its snapshot, else the one Run runs, in the Run console or the
    /// terminal, of several parts the one whose tab is shown (an Avalonia app by the process its inspector said it is; under Hot Reload, the app dotnet watch started,
    /// found as the attach begins).</summary>
    private AttachTarget? Attachable(out Words? problem)
    {
        ProjectSession current = Session;
        IReadOnlyList<RunningProgram> running = current.Running;
        problem = null;
        if (current.Aspire.SelectedService is { } selected)
        {
            if (selected.ProcessId is not > 0 || selected.Stopping.IsCancellationRequested
                || running.FirstOrDefault(p => p.Service == selected)?.Services is not { } app)
            {
                problem = ProfilingWords.SelectedServiceGone(selected.Plan.Name);
                return null;
            }
            return new(selected.ProcessId.Value, ((IRunService)selected).Name, FileName(selected.Plan.ProgramName)) { Run = app };
        }
        if (running.FirstOrDefault(p => p.Tab is { } tab && tab == current.Debug.Chosen) is { Tab.Session: { } debugging } debugged)
        {
            // A container's program, by its id there, recorded there through the debugger's own map of its paths.
            if (debugging is { Elsewhere: true, Place: { } place, ProcessStarted: { IsCompletedSuccessfully: true } started })
            {
                string program = place.Program ?? string.Create(CultureInfo.InvariantCulture, $"process {started.Result}");
                DotnetProcess there = new(started.Result, program, string.Empty, string.Empty, true) { Container = place.Where };
                return new AttachTarget(there.Id, debugged.Name, FileName(Path.GetFileNameWithoutExtension(program))) { Elsewhere = there, Paths = place.Paths };
            }
            // Its process on this machine: a container's process id names none of this one's.
            if (debugged.Process is int process)
            {
                LiveApp? app = debugged.App is { ProcessId: int inspected } live && inspected == process ? live : null;
                string program = app?.Plan?.Built ?? debugging.Program;
                return new(process, app?.Name ?? Path.GetFileNameWithoutExtension(program), FileName(Path.GetFileNameWithoutExtension(program)));
            }
        }
        // A container run's service as it runs (Run's log is the CLI's, no program of this machine's): the one Profile records.
        if (current.ServiceRuns.OfType<ContainerRun>().FirstOrDefault() is { } containers && containers.Plan.Profiled() is { } service)
        {
            return new(0, service.Service, FileName(service.Service)) { Run = containers };
        }
        if (running.FirstOrDefault(p => p.Kind == RunningKind.Profile) is { Process: int profiling } profile && current.Profiled is { } profiled)
        {
            return new(profiling, profile.Name, profiled.File);
        }
        // Of several parts, the one whose tab is shown; of several with none shown, the person says which by showing it.
        RunningProgram[] runs = [.. running.Where(p => p.Kind == RunningKind.Run)];
        RunningProgram? alone = runs.FirstOrDefault(p => p.Part is { } part && parts.ShownRuns?.Invoke().Contains(part) == true) ?? runs.FirstOrDefault(p => p.Part is null) ?? (runs is [var only] ? only : null);
        if (alone is null && runs.Length > 0)
        {
            problem = ProfilingWords.SeveralRun(Plural.Listed(Words.Names(runs.Select(p => p.Name))));
            return null;
        }
        if (alone is { Plan: { } plan } ran && (ran.App?.ProcessId ?? ran.Process) is int run)
        {
            string name = ran.App?.Name ?? plan.Name;
            string program = ran.App?.Plan?.Built is { } built ? Path.GetFileNameWithoutExtension(built) : plan.ProgramName;
            // Under Hot Reload the process Run started is dotnet watch's own, and the app one it started in turn.
            return new(run, name, FileName(program), ran.Part is null && parts.Builds().WatchesHotReload ? program : null);
        }
        // A game Godot's editor plays, heard through Passenger's addon there: its process sampled, Godot's frames relayed.
        if (current.Game is { Relayed: true, State: LiveTree.LiveAppState.Connected, ProcessId: int played } game)
        {
            return new(played, game.Name, FileName(game.Name));
        }
        return PlayedInUnity(current);
    }

    /// <summary>The Unity Editor linked to the window as it plays: its process, whose Play mode's frames Unity records for the
    /// run (<see cref="Unity.UnityPlayMode.RecordFrames"/>); null while none plays.</summary>
    private static AttachTarget? PlayedInUnity(ProjectSession session) =>
        session.UnityPlay is { State: LiveAppState.Connected, ProcessId: int editor } play ? new(editor, play.Name, FileName(play.Name)) : null;

    /// <summary>A program Attach Profiler can profile: its process, its name as the window says it and as its snapshot's
    /// file is named, and, when the process is dotnet watch's, the app's program to find among the ones it started.</summary>
    private sealed record AttachTarget(int ProcessId, string Name, string File, string? Watched = null)
    {
        /// <summary>The program in a container, recorded there; null for one of this machine's.</summary>
        public DotnetProcess? Elsewhere { get; init; }

        /// <summary>The run of services whose service by <see cref="Name"/> this is, recorded through the run.</summary>
        public ServiceRun? Run { get; init; }

        /// <summary>How its PDBs' paths are this machine's, for one in a container.</summary>
        public ContainerPaths? Paths { get; init; }

        /// <summary>Whether a program held at its start is let go once recording: one the debugger holds is the debugger's.</summary>
        public bool Resume { get; init; }
    }

    /// <summary>A name made fit for a file's: what a file system refuses, and a colon, as dashes.</summary>
    private static string FileName(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == ':' || c == '/' || c == '\\' ? '-' : c)).Trim();

    /// <summary>A control the Frames page names: its XAML opened at its element, and, when the snapshot is of the app the
    /// Live Visual Tree follows, the control chosen there.</summary>
    private async Task OpenControlAsync(UiControl control)
    {
        bool revealed = shownProcess is int process && parts.RevealControl(process, control.Id);
        if (control.File is { } named && await FoundPaths.FileAsync(named) is { } file)
        {
            int line = AppPlaces.LineOf(control, path => CSharp.ServerPlaces.TextOf(parts.Editors, path));
            parts.Navigate(file, new TextPosition(Math.Max(0, line - 1), 0));
        }
        else if (!revealed)
        {
            parts.Say(ProfilingWords.MadeInCode(control.Label));
        }
    }

    /// <summary>Shows a snapshot in the profiler window, its controls' rows naming their elements' lines in the editor's
    /// count, each file read once for it.</summary>
    private void Show(Snapshot snapshot, string name, IReadOnlyDictionary<MethodCode, MethodLines> own, bool released = false, bool beside = false)
    {
        showings++;
        builtFiles.Clear();
        Func<string, TextSnapshot?> texts = CSharp.ServerPlaces.Texts(parts.Editors);
        View.FramesPage.LineOf = control => AppPlaces.LineOf(control, texts);
        View.Show(snapshot, name, released, own, beside);
        // Room for its rows as it comes, until the person sizes the window themselves.
        parts.Dock.Lift(ToolWindowIds.Profiler);
    }

    /// <summary>The folders whose code is the person's own: the open one and its solution's projects beside it.</summary>
    private static IReadOnlyList<string> OwnFolders(ProjectSession of) => of.Folder is { } folder ? [folder, .. of.Reached] : [];

    /// <summary>The methods of a snapshot written in some folders, by their lines, those a build makes left out; read off the
    /// UI thread.</summary>
    private static async Task<IReadOnlyDictionary<MethodCode, MethodLines>> OwnCodeAsync(Snapshot snapshot, IReadOnlyList<string> folders)
    {
        if (folders.Count == 0)
        {
            return new Dictionary<MethodCode, MethodLines>();
        }
        IReadOnlyDictionary<MethodCode, MethodLines> found = await MethodSources.LinesAsync(snapshot, snapshot.Candidates).ConfigureAwait(false);
        return await BackgroundWork.Unheld(() =>
        {
            Func<string, bool> written = OwnIn(folders);
            return found.Where(f => written(f.Value.File)).ToDictionary(f => f.Key, f => f.Value with { File = PathNames.Canonical(f.Value.File) });
        }).ConfigureAwait(false);
    }

    /// <summary>Whether a file a PDB names is written in some folders, not made there by a build, each file's place asked of
    /// the disk once.</summary>
    private static Func<string, bool> OwnIn(IReadOnlyList<string> folders)
    {
        Dictionary<string, bool> asked = new(StringComparer.Ordinal);
        return file =>
        {
            if (!asked.TryGetValue(file, out bool own))
            {
                string named = FoundPaths.Canonical(file);
                asked[file] = own = folders.Any(folder => PathNames.IsUnder(named, folder)) && !named.Split('/', '\\').Contains("obj", StringComparer.OrdinalIgnoreCase);
            }
            return own;
        };
    }

    /// <summary>The open files' lines marked with their shares of the recording shown, none while the window is hidden.</summary>
    private void MarkTimes()
    {
        foreach (OpenDocument document in parts.Editors.Documents)
        {
            MarkTimes(document);
        }
    }

    private void MarkTimes(OpenDocument document)
    {
        if (!window.IsShown || view is not { Snapshot: { Samples: > 0 } snapshot } || !document.HoldsText)
        {
            document.Times = null;
            return;
        }
        // Lines of methods told apart alone: a container's say where each method begins, not where its time went.
        List<OwnLine> here = [.. view.OwnLines.Where(l => l is { Exact: true, Checksum: not null } && PathNames.Same(l.File, document.Path))];
        if (here.Count == 0 || As(document.Path, here[0].Checksum!.Value) is not { } built)
        {
            document.Times = null;
            return;
        }
        int[] moved = TestReachState.Moved(built.Lines, TestReachState.LinesOf(document.Text.Snapshot.ToString()));
        List<LineTime> times = [.. here.GroupBy(l => built.Compiled is null ? l.Line : built.Compiled.EditorLineOf(l.Line - 1) + 1)
            .Where(l => l.Key <= moved.Length && moved[l.Key - 1] > 0)
            .Select(l => new LineTime(moved[l.Key - 1], Math.Min(1, (double)l.Max(of => of.Spot.Total) / snapshot.Samples)))
            .Where(l => l.Share >= LeastShare).OrderBy(l => l.Line)];
        document.Times = times.Count == 0 ? null : new TimedLines(document.Text, times);
    }

    /// <summary>A file as a recorded program was built from it: a hash of each of its lines, and its compiler's count of them where that is
    /// not the editor's.</summary>
    private sealed record BuiltFile(uint[] Lines, Lsp.ServerLines? Compiled);

    /// <summary>The files of the recording shown as they were built, by the hash their symbols record; null for one being looked for, or
    /// whose text then is nowhere to be had, no line of which can be placed.</summary>
    private readonly Dictionary<(string Path, string Hash), BuiltFile?> builtFiles = [];

    private BuiltFile? As(string path, (string Algorithm, string Hash) recorded)
    {
        if (!builtFiles.TryGetValue((path, recorded.Hash), out BuiltFile? file))
        {
            builtFiles[(path, recorded.Hash)] = null;
            IdeErrors.Observe(FindBuiltAsync(path, recorded));
        }
        return file;
    }

    /// <summary>Finds a file's text as it was built, the disk's, else one the folder keeps, and marks the open file by it.</summary>
    private async Task FindBuiltAsync(string path, (string Algorithm, string Hash) recorded)
    {
        DapChecksum[] hashes = [new(recorded.Algorithm, recorded.Hash)];
        byte[]? text = await BackgroundWork.Run(() => BuiltTexts.OnDisk(path, hashes)) ?? await Session.KeptTextAsync(path, hashes);
        if (text is null)
        {
            return;
        }
        builtFiles[(path, recorded.Hash)] = await BackgroundWork.Run(() => FileText.FromBytes(text) is { IsBinary: false } read
            ? new BuiltFile(TestReachState.LinesOf(read.Text), CSharp.ServerPlaces.Compiled(path, TextSnapshot.From(read.Text))) : null);
        foreach (OpenDocument document in parts.Editors.Documents.Where(d => PathNames.Same(d.Path, path)))
        {
            MarkTimes(document);
        }
    }

    /// <summary>The least share said beside a line: less is written as none.</summary>
    private const double LeastShare = 0.0005;

    /// <summary>Ends the run (Get Snapshot) and shows what it found: the last run's snapshot, or why it has none. Asked
    /// again while the snapshot is read (Get Snapshot as the program ends, say), it answers with that same reading. While
    /// the debugger holds the program paused, the run's end could not be read, so it is refused and the run goes on.</summary>
    public Task<SnapshotRead> SnapshotAsync()
    {
        if (Held(ToGetSnapshot) is { } paused)
        {
            parts.Refuse(paused);
            return Task.FromResult(new SnapshotRead(null, paused));
        }
        if (Session.Profiling is { } run)
        {
            Session.Profiling = null;
            snapshotting = ReadSnapshotAsync(Session, run);
        }
        return snapshotting ?? Task.FromResult(new SnapshotRead(null, ProfilingWords.NothingProfiled));
    }

    /// <summary>Why the run's program cannot be acted on now, <paramref name="doing"/> it: the debugger holds it paused.</summary>
    private Words? Held(string doing) =>
        Session.Profiling is { HasExited: false } run ? Paused(run.ProcessId, run.Place?.Where, profilingName, doing) : null;

    /// <summary>An agent's end of a run whose program the debugger holds paused, which cannot be read until it goes on: the
    /// run let go unread, the program going on as it was, so that another may begin; and why. Null when it is not held.</summary>
    public Words? LetGoHeld()
    {
        if (Session.Profiling is not { } run || Held(ToProfile) is not { } paused)
        {
            return null;
        }
        Session.Profiling = null;
        Words why = ProfilingWords.LetGoUnread(paused);
        View.Stopped(why);
        parts.Refuse(why);
        // A program Profile started goes on, Kill's to end, and is put away once it has ended.
        BackgroundWork.Track(Session.Profiled?.Run == run ? run.LetGoAsync().AsTask() : run.DisposeAsync().AsTask());
        ShowKill();
        return why;
    }

    private async Task<SnapshotRead> ReadSnapshotAsync(ProjectSession profiled, ProfilingSession run)
    {
        bool dispose = profiled.Profiled?.Run != run;
        CancellationToken closing = profiled.Aspire.ClosingToken;
        string name = profilingName;
        string kept = SnapshotFolder;
        IReadOnlyList<string> folders = OwnFolders(profiled);
        HashSet<string> named = Named();
        parts.Say(ProfilingWords.ReadingSnapshot(name));
        using IDisposable held = BackgroundWork.Scope();
        try
        {
            if (run.Game is { Kind: Passenger.Profiler.FrameEngine.Unity } && profiled.UnityPlay is { } play)
            {
                await play.EndFramesAsync().ConfigureAwait(false);
            }
            // Held by the scope, and back on no thread of the window's, which may be gone by then.
            Snapshot snapshot = await BackgroundWork.Unheld(() => run.StopAsync()).ConfigureAwait(false);
            Words read = SnapshotSaid(name, snapshot, Ended(run));
            IReadOnlyDictionary<MethodCode, MethodLines> own = await OwnCodeAsync(snapshot, folders).ConfigureAwait(false);
            if (closing.IsCancellationRequested)
            {
                // Its folder was left as it was read: it is that folder's to list when it opens again.
                return new SnapshotRead(snapshot, read);
            }
            (IReadOnlyList<SnapshotFile> files, IReadOnlyList<SnapshotFile> removed) = await BackgroundWork.Unheld(() =>
            {
                IReadOnlyList<SnapshotFile> trimmed = Snapshots.Trim(kept, named);
                return (Snapshots.List(kept), trimmed);
            }).ConfigureAwait(false);
            try
            {
                await UiThread.InvokeAsync(() =>
                {
                    if (!closing.IsCancellationRequested && profiled == Session && !profiled.IsEnded)
                    {
                        shownProcess = run.Place is null ? run.ProcessId : null;
                        Show(snapshot, name, own, released: release is not null);
                        parts.Dock.Show(ToolWindowIds.Profiler);
                        LetGo(removed);
                        Keep(Facts.With(Path.GetFileNameWithoutExtension(snapshot.TracePath), snapshot.Facts(null)));
                        ShowKept(kept, files);
                        parts.Say(read);
                    }
                    return true;
                }).WaitAsync(closing).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (closing.IsCancellationRequested)
            {
            }
            return new SnapshotRead(snapshot, read);
        }
        catch (Exception error) when (error is InvalidOperationException or TimeoutException || TraceFailures.Of(error))
        {
            Words unread = TraceFailures.Broken(error) && Ended(run) ? ProfilingWords.EndedBeforeWhole(name, RefusedException.Of(error)) : ProfilingWords.SnapshotUnread(RefusedException.Of(error));
            if (!closing.IsCancellationRequested)
            {
                try
                {
                    await UiThread.InvokeAsync(() =>
                    {
                        if (!closing.IsCancellationRequested && profiled == Session && !profiled.IsEnded)
                        {
                            View.Stopped(unread);
                            parts.Refuse(unread);
                        }
                        return true;
                    }).WaitAsync(closing).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (closing.IsCancellationRequested)
                {
                }
            }
            return new SnapshotRead(null, unread);
        }
        finally
        {
            // A program Profile started goes on, Kill's to end, and is put away once it has ended.
            if (dispose)
            {
                await run.DisposeAsync().ConfigureAwait(false);
            }
            if (!closing.IsCancellationRequested)
            {
                try
                {
                    await UiThread.InvokeAsync(() =>
                    {
                        if (!closing.IsCancellationRequested && profiled == Session && !profiled.IsEnded)
                        {
                            ShowKill();
                        }
                        return true;
                    }).WaitAsync(closing).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (closing.IsCancellationRequested)
                {
                }
            }
        }
    }

    /// <summary>Whether a run's program, on this machine, has ended: a trace cut short is then its end's doing.</summary>
    private static bool Ended(ProfilingSession run) => run.Place is null && run.HasExited;

    /// <summary>Get Memory Snapshot: the running program's heap, listed on the Memory page with the run's earlier ones to
    /// compare it with; the run goes on. One given up (<paramref name="cancel"/>) is said so.</summary>
    public async Task<MemorySnapshot?> MemorySnapshotAsync(CancellationToken cancel = default) => (await MemorySnapshotAsync(ask: true, cancel)).Heap;

    /// <summary>Get Memory Snapshot, or why there is none. Where only the program's runtime can write it, putting
    /// createdump's lines into the program's output, the person is asked first, once for the run; an agent's
    /// (<paramref name="ask"/> false), which asked for it with no one to ask, is taken, its note saying so. One the debugger
    /// holds paused is refused, its work, said from the first moment, Stop ends, and one whose program ends says so.</summary>
    public async Task<(MemorySnapshot? Heap, string? Note)> MemorySnapshotAsync(bool ask, CancellationToken cancel = default)
    {
        if (Session.Profiling is not { } run)
        {
            parts.Refuse(NoneProfiling);
            return (null, "no program is being profiled");
        }
        if (Held(ToTakeHeap) is { } paused)
        {
            parts.Refuse(paused);
            return (null, paused.English);
        }
        if (run.WhyNoHeap is { } none)
        {
            parts.Refuse(ProfilingWords.NoMemorySnapshot(none));
            return (null, none);
        }
        string name = profilingName;
        if (parts.Actions.Work.Begin(AppActions.MemorySnapshot, ProfilingWords.TakingMemorySnapshot(name)) is not { } work)
        {
            Words busy = parts.Actions.Work.Busy(AppActions.MemorySnapshot);
            parts.Refuse(busy);
            return (null, busy.English);
        }
        using IDisposable held = BackgroundWork.Scope();
        using CancellationTokenSource stopping = CancellationTokenSource.CreateLinkedTokenSource(cancel, work.Stopping);
        Action unfollow = SayPauses(work, run.ProcessId, run.Place?.Where, name, ToTakeHeap);
        try
        {
            MemorySnapshot heap;
            string? note = null;
            try
            {
                heap = await run.TakeMemorySnapshotAsync(intoOutput: run == intoOutputAgreed, stopping.Token);
            }
            catch (DumpIntoOutputException only) when (!run.HasExited)
            {
                if (ask && !await parts.Confirm(ProfilingWords.GetMemorySnapshot, ProfilingWords.TakeIntoOutputAsked(only.Why), ProfilingWords.TakeSnapshotAnswer))
                {
                    Words declined = ProfilingWords.HeapDeclined(name);
                    parts.Say(declined);
                    work.Tell(false, declined);
                    return (null, only.Message);
                }
                intoOutputAgreed = run;
                note = $"{only.Message}: it was taken so, and the program's output carries createdump's lines";
                heap = await run.TakeMemorySnapshotAsync(intoOutput: true, stopping.Token);
            }
            View.ShowMemory(heap);
            Words taken = heap.Lacks is null ? ProfilingWords.HeapTaken(heap.Name, name, heap.Objects, Sizes.Words(heap.Bytes))
                : ProfilingWords.HeapTakenFromDump(heap.Name, name, heap.Objects, Sizes.Words(heap.Bytes));
            parts.Say(taken);
            work.Tell(true, taken);
            return (heap, note ?? heap.Lacks?.English);
        }
        catch (Exception error) when (error is HeapUnreadableException or ProfilingException or OperationCanceledException || DiagnosticsFailures.Of(error))
        {
            if (error is not OperationCanceledException && await EndedAsync(run))
            {
                Words ended = ProfilingWords.EndedBeforeHeap(name);
                parts.Refuse(ended);
                work.Tell(false, ended);
                return (null, ended.English);
            }
            Words why = error is OperationCanceledException ? ProfilingWords.ItWasStopped : RefusedException.Of(error);
            parts.Refuse(ProfilingWords.NoMemorySnapshot(why));
            work.Tell(false, ProfilingWords.NoMemorySnapshot(why));
            return (null, why.English);
        }
        finally
        {
            unfollow();
            work.Dispose();
        }
    }

    /// <summary>Whether a run's program has ended, or ends within a moment: what a snapshot of it failed on as it ended.</summary>
    private static async Task<bool> EndedAsync(ProfilingSession run)
    {
        if (!run.HasExited)
        {
            // Bounded: a program that goes on was not what failed the snapshot.
            await Task.WhenAny(run.ExitedAsync(), run.PutAway, Task.Delay(Waits.Of(TimeSpan.FromSeconds(2))));
        }
        return run.HasExited;
    }

    /// <summary>Opens a snapshot written before (a .nettrace file, Passenger's or dotnet-trace's) in the profiler window, beside a run under
    /// way, which goes on; read, and not shown, where another was asked for or came meanwhile.</summary>
    public async Task<Snapshot?> OpenSnapshotAsync(string path)
    {
        parts.Dock.Show(ToolWindowIds.Profiler);
        parts.Say(ProfilingWords.ReadingFile(Path.GetFileName(path)));
        int asked = ++showings;
        ProjectSession opening = Session;
        try
        {
            IReadOnlyList<string> folders = OwnFolders(opening);
            (Snapshot snapshot, IReadOnlyDictionary<MethodCode, MethodLines> own) = await BackgroundWork.Run(async () =>
            {
                Snapshot read = Snapshot.Read(path);
                return (read, await OwnCodeAsync(read, folders));
            });
            if (asked != showings || opening != Session)
            {
                return snapshot;
            }
            shownProcess = null;
            string file = Path.GetFileNameWithoutExtension(path);
            SnapshotFile? listing = listed is ({ } folder, { } files) && PathNames.Same(folder, Path.GetDirectoryName(path) ?? string.Empty) ? files.FirstOrDefault(f => f.Name == file) : null;
            SnapshotFacts? known = listing is null ? null : Facts.Runs.GetValueOrDefault(file);
            if (known is not null)
            {
                snapshot.Recall(known);
            }
            if (listing is not null)
            {
                Remember(listing, snapshot);
            }
            Show(snapshot, known?.Name ?? file, own, beside: starting is not null || Session.Profiling is not null);
            ShowKill();
            parts.Say(snapshot.CutShort is { } cut ? ProfilingWords.FileSamplesCutShort(Path.GetFileName(path), snapshot.Samples, cut.TrimEnd('.'))
                : ProfilingWords.FileSamples(Path.GetFileName(path), snapshot.Samples));
            return snapshot;
        }
        catch (Exception error) when (error is InvalidOperationException || TraceFailures.Of(error))
        {
            parts.Refuse(ProfilingWords.NotASnapshot(Path.GetFileName(path), RefusedException.Of(error)));
            return null;
        }
    }

    private async Task PickSnapshotAsync()
    {
        if (await parts.PickSnapshot() is { } path)
        {
            await OpenSnapshotAsync(path);
        }
    }

    private async Task ProfileReportingAsync(string? arguments = null, RunConfiguration? configuration = null)
    {
        if (await ProfileAsync(arguments, configuration) is { } problem)
        {
            parts.Refuse(problem);
        }
    }

    private async Task AttachReportingAsync()
    {
        if (await AttachAsync(choose: true) is { } problem)
        {
            parts.Refuse(problem);
        }
    }

    /// <summary>A Godot script function opened at its line, its <c>res://</c> path under the game's folder.</summary>
    private async Task OpenScriptAsync(ScriptFunction function, string folder)
    {
        string named = function.File.StartsWith(Passenger.Workspace.GodotResPaths.Scheme, StringComparison.Ordinal) && folder.Length > 0
            ? Passenger.Workspace.GodotResPaths.ScriptFileOf(folder, function.File) ?? function.File
            : function.File;
        if (await FoundPaths.FileAsync(named) is not { } file)
        {
            parts.Refuse(ProfilingWords.ScriptNotAmongFiles(function.Name, function.File));
            return;
        }
        parts.Navigate(file, new TextPosition(Math.Max(0, function.Line - 1), 0));
    }

    /// <summary>A method a row names opened at its source: by its module's PDB where it has one (read in its container for
    /// a program there), at the line its row's samples were at the most, else its first statement's; else by Roslyn's symbol
    /// search for its name in its type.</summary>
    private async Task OpenMethodAsync(ProfiledMethod method)
    {
        using IDisposable held = BackgroundWork.Scope();
        if (method.Code is { } code && (method.In ?? View.Snapshot) is { } snapshot)
        {
            (string File, int Line)? place = method.At;
            if (place is null && (await MethodSources.LinesAsync(snapshot, [code])).TryGetValue(code, out MethodLines? lines))
            {
                place = (lines.File, method.Offsets is { } offsets ? lines.Costliest(offsets) : lines.First);
            }
            if (place is { } at && await FoundPaths.FileAsync(at.File) is { } file)
            {
                // The PDB's line is its compiler's, counted apart from the editor's in a file holding a break only it counts.
                parts.Navigate(file, CSharp.ServerPlaces.PositionOfCompiled(file, CSharp.ServerPlaces.TextOf(parts.Editors, file), new Lsp.LspPosition(at.Line - 1, 0)));
                return;
            }
        }
        await OpenByNameAsync(method.Name);
    }

    /// <summary>A method found by its name in its type: a state machine's or a lambda's by the method it was written in, a
    /// generic type's by its name without its arguments; one of no type of the open code's is not looked for elsewhere.</summary>
    private async Task OpenByNameAsync(string method)
    {
        if (FrameName.Of(method) is not { } split || Session.CSharp?.Session is not { IsLoaded: true } server)
        {
            parts.Refuse(ProfilingWords.NotInOpenCode(method));
            return;
        }
        string name = split.Method;
        string[] nesting = split.Type.Split('+');
        // The compiler's own types (<>c, <CrunchAsync>d__0) are named for nothing written: the type is the one holding them.
        string written = nesting.LastOrDefault(t => !t.StartsWith('<')) ?? nesting[0];
        string typeName = written[(written.LastIndexOf('.') + 1)..].Split('`')[0];
        string generated = nesting[^1].StartsWith('<') && name == "MoveNext" ? nesting[^1] : name;
        // Roslyn names a constructor by its type, and a lambda's or a state machine's method is the one that holds it.
        string query = split.IsConstructor ? typeName : generated.Split('>')[0].TrimStart('<').Split('|')[0];
        IReadOnlyList<Lsp.SymbolInformation> found;
        try
        {
            found = await server.SymbolsAsync(query, CancellationToken.None);
        }
        catch (Lsp.LanguageServerFailed failed)
        {
            parts.Refuse(ProfilingWords.NotLookedFor(method, failed.Why));
            return;
        }
        if (found.FirstOrDefault(s => s.Name.StartsWith(query, StringComparison.Ordinal) && InType(s.Owner, typeName))?.Location is not { } location)
        {
            parts.Refuse(ProfilingWords.NotInOpenCode(method));
            return;
        }
        parts.NavigateToServer(Lsp.DocumentUris.ToPath(location.Uri), location.Range.Start);
    }

    /// <summary>Whether a symbol Roslyn lists is in a type of this name, its owner (<see cref="Lsp.SymbolInformation.Owner"/>)
    /// named with the type's namespace or outer types, and with its type parameters (Box&lt;T&gt;).</summary>
    private static bool InType(string? owner, string type)
    {
        string named = owner is { } c && c.IndexOf('<', StringComparison.Ordinal) is int angle and >= 0 ? c[..angle] : owner ?? string.Empty;
        return named == type || named.EndsWith($".{type}", StringComparison.Ordinal);
    }
}

/// <summary>A profiled run's snapshot as read at its end, or none, and what the person is told of it: the profiler window
/// and the status bar say the same.</summary>
public sealed record SnapshotRead(Snapshot? Snapshot, Words Message);

/// <summary>A program Profile started: its run, which records it until Get Snapshot or its end and holds it after; its
/// configuration's name, as the window says it, and its program's, as its snapshots' files are named; and its end, done
/// once the Run console has the last of what it wrote.</summary>
public sealed record ProfiledProgram(ProfilingSession Run, string Name, string File, Task Landed)
{
    /// <summary>The tab of the Terminal window it runs in, for a configuration that uses the terminal; null for one writing
    /// to the Run console.</summary>
    public TerminalRun? Terminal { get; init; }

    /// <summary>Has its output, which what it left running may still write to, read into nothing from here on.</summary>
    public required Func<Task> DropOutput { get; init; }

    /// <summary>Ends the program (Kill, Stop, its folder's end): its terminal tab's, with all it started, else the run's own.</summary>
    public void Kill()
    {
        if (Terminal is { } tab)
        {
            tab.End();
        }
        else
        {
            Run.Kill();
        }
    }
}
