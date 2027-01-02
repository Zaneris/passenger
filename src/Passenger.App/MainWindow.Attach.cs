using Passenger.App.Containers;
using Passenger.App.Debugging;
using Passenger.Core;
using Passenger.Profiler;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>Attach to Process and Reattach to Process: the .NET programs running on this machine and in the container
/// engine's running containers, listed in a dialog, and the debugger attached to the one chosen as a session like any
/// other, which Detach (the debugger's own action) lets go of again with the program running on. On macOS it asks
/// nothing more of the system than a debugged start does: the runtime is reached through its debugger pipes, never the
/// task port. A container's program is debugged by Passenger's adapter inside its container, over docker exec
/// (<see cref="ContainerTools"/>).</summary>
public partial class MainWindow
{
    /// <summary>The programs attached to in this window, newest last: by name and command line too (and container), so
    /// one started again under another process id is found again.</summary>
    private readonly List<DotnetProcess> attachedTo = [];

    /// <summary>Where the programs Attach to Process lists run, as last chosen in the folder (kept with it).</summary>
    private AttachScope attachScope = AttachScope.Anywhere;

    /// <summary>The last session Attach to Process or Reattach opened, which Rerun reattaches.</summary>
    private Debugging.DebugSession? attachSession;

    /// <summary>Whether the Debug window shows the program attached to last, which its Rerun attaches to again.</summary>
    private bool AttachedShown => session.Debug.Chosen is { Session: { } shown } && shown == attachSession;

    /// <summary>Why the Debug window's Rerun can't start the program it shows again.</summary>
    private Words? WhyNotRerunDebugged() => AttachedShown ? null : session.Debug.Chosen is { } shown ? buildRun.WhyNotRerunDebugged(shown) : Refusals.NothingDebugged;

    /// <summary>The Attach to Process dialog open over the window, or null.</summary>
    public AttachToProcessDialog? AttachToProcessDialog { get; private set; }

    /// <summary>Where this window's container tools come from, which its sessions hold: by default beside the app, a dev
    /// build's artifacts and the state's cache, downloaded from <see cref="Releases"/>' release of this version.</summary>
    public ContainerToolsSource? ContainerToolsFrom { get; init; }

    /// <summary>Where this window's debugger's hosts for other processors come from, which its sessions hold: by default beside the app (a
    /// build of one's own) and the state's cache, downloaded from <see cref="Releases"/>' release of this version.</summary>
    public DebuggerHosts? DebuggerHostsFrom { get; init; }

    /// <summary>Attach to Process and Reattach to Process, in the Run menu before Edit Configurations.</summary>
    private void AddAttaching()
    {
        Add(A.AttachToProcess, ActionTitles.AttachToProcess, ActionGroups.Debug, _ => ShowAttachToProcess(), menu: ("Run", 0, 10));
        Add(A.ReattachToProcess, ActionTitles.ReattachToProcess, ActionGroups.Debug, context => IdeErrors.Observe(Reattach()),
            _ => attachedTo.Count == 0 ? DebuggingWords.NothingAttached : null, ("Run", 0, 11));
    }

    /// <summary>Every .NET program a debugger can be attached to: this machine's, its .NET Framework programs after .NET's,
    /// then those in running containers, unless <paramref name="inContainers"/> is false, where no engine is asked.</summary>
    public Task<IReadOnlyList<DotnetProcess>> AttachableAsync(bool inContainers = true, CancellationToken cancel = default)
    {
        ContainerEngine engine = Engine;
        return BackgroundWork.Run(async () =>
        {
            Task<IReadOnlyList<DotnetProcess>> containers = inContainers ? ContainerProcesses.ListAsync(engine, cancel) : Task.FromResult<IReadOnlyList<DotnetProcess>>([]);
            IReadOnlyList<DotnetProcess> local = [.. DotnetProcesses.List().Select(Unity.UnityDebugging.Known), .. DotnetProcesses.OnNetFramework()];
            IReadOnlyList<DotnetProcess> contained;
            try
            {
                contained = await containers;
            }
            catch (Exception unread) when (unread is ContainerCommandException or ContainerToolsException or IOException or TimeoutException
                or System.Text.Json.JsonException or FileNotFoundException)
            {
                IdeLog.Write(IdeLog.Debugger, $"Attach to Process could not list the containers' programs: {unread.Message}");
                contained = [];
            }
            return (IReadOnlyList<DotnetProcess>)[.. local, .. contained];
        }, cancel);
    }

    /// <summary>The dialog over the window, searched for what is given; the program chosen there is attached to.</summary>
    public AttachToProcessDialog ShowAttachToProcess(string search = "")
    {
        AttachToProcessDialog dialog = new(() => AttachableAsync(), WasAttached, search, scope: attachScope);
        dialog.ScopeChanged += (_, chosen) =>
        {
            attachScope = chosen;
            KeepWorkspace();
        };
        AttachToProcessDialog = dialog;
        dialog.Closed += (_, _) =>
        {
            if (AttachToProcessDialog == dialog)
            {
                AttachToProcessDialog = null;
            }
        };
        IdeErrors.Observe(Chosen());
        return dialog;

        async Task Chosen()
        {
            if (await dialog.ShowDialog<DotnetProcess?>(this) is { } chosen && await AttachAsync(chosen) is { } problem)
            {
                status.Text = problem;
            }
        }
    }

    /// <summary>Attaches the debugger to a .NET program, its session named <paramref name="named"/> (else for the program),
    /// the Debug window open on its frames, beside any other program debugged, another process of its name among them: null once open, else why not, as the status
    /// bar says. Its last session, still attached (Reattach), is let go of first. A container's program is attached to inside
    /// its container, Passenger's tools copied in first where they are not; a program of another processor by the debugger's
    /// host for it, downloaded first where this build has none (<see cref="DebugController.HostAsync"/>). One is under way at a time, one given up let end first.</summary>
    public async Task<Words?> AttachAsync(DotnetProcess process, string? named = null)
    {
        UiThread.Check();
        if (process.WhyNot is { } why)
        {
            return Refusals.Unattached(process.Program, why);
        }
        if (work.Of(AppActions.AttachToProcess) is { IsStopped: true })
        {
            await attaching.Ended();
        }
        if (work.Begin(AppActions.AttachToProcess, DebuggingWords.Attaching(process.Program)) is not { } begun)
        {
            return work.Busy(AppActions.AttachToProcess);
        }
        Task<Words?> under = AttachAsync(process, named, begun);
        attaching = under;
        return await under;
    }

    /// <summary>The last attach begun, under way or ended.</summary>
    private Task attaching = Task.CompletedTask;

    private async Task<Words?> AttachAsync(DotnetProcess process, string? named, Working begun)
    {
        using Working held = begun;
        using IDisposable background = BackgroundWork.Scope();
        DotnetProcess target = process;
        AdapterPlace? place = null;
        string name = named ?? process.Program;
        if (process.Container is { } container)
        {
            name = Run.ProgramNames.In(named ?? process.Program, container);
            try
            {
                (target, place) = await InContainerAsync(process, container, held);
            }
            catch (Exception failed) when (failed is ContainerToolsException or ContainerCommandException or FileNotFoundException or OperationCanceledException or TimeoutException
                or System.Text.Json.JsonException)
            {
                return failed is OperationCanceledException ? DebuggingWords.AttachingStopped(name) : DebuggingWords.CouldNotAttach(name, RefusedException.Of(failed));
            }
            if (target.WhyNot is { } blocked)
            {
                return Refusals.Unattached(name, blocked);
            }
        }
        IReadOnlyList<string> folders = session.Debug.Own();
        // A Unity editor is the person's own, which Stop lets go on running, Play mode and all.
        (OwnCode? own, bool kept) = place is null ? await BackgroundWork.Run(() => (Unity.UnityDebugging.OwnIn(target, folders), Unity.UnityDebugging.IsEditor(target))) : (null, false);
        attachedTo.RemoveAll(p => Same(p, target));
        attachedTo.Add(target);
        ShowToolWindow(ToolWindowIds.Debug);
        Bottom.Debug.ShowTab(console: false);
        string program = name;
        name = session.Debug.NameAttached(program, target.Id, target.Container);
        Words? refused = await session.Debug.AttachAsync(target.Id, name, hotReload: place is not null && target.HotReload, place: place, work: held, own: own, kept: kept,
            attachedAs: program);
        attachSession = session.Debug.SessionNamed(name);
        Bottom.Debug.ShowRerun();
        if (refused is not null && target.Note is { } note && place is not null)
        {
            return Run.LaunchWords.WithCaveat(refused, note);
        }
        if (refused is null && target.Note is { } known)
        {
            Say(DebuggingWords.DebuggingNoted(name, known));
        }
        return refused;
    }

    /// <summary>What attaching in a container takes: the program by its id there, reached through Passenger's tools
    /// (<see cref="ProgramInContainerAsync"/>), and the adapter's place, docker exec, its paths the open folder's files as
    /// the image was built from them (<see cref="ContainerReach.PathsAsync"/>), else as the folder has them by name
    /// (<see cref="WorkspaceSources"/>).</summary>
    private async Task<(DotnetProcess Target, AdapterPlace Place)> InContainerAsync(DotnetProcess process, string container, Working held)
    {
        (string? folder, string? indexed, IReadOnlyList<string> files) = (session.Folder, session.Index.Root, session.Index.Files);
        (DotnetProcess target, ContainerReach reach) = await ProgramInContainerAsync(process, container, UiThread.Marshal<Words>(said => held.Say(said)), held.Stopping);
        (ContainerPaths paths, WorkspaceSources? sources) = await BackgroundWork.Run(async () =>
            (folder is null ? ContainerPaths.None : await reach.PathsAsync(folder, held.Stopping), indexed is null ? null : new WorkspaceSources(indexed, files)), held.Stopping);
        return (target, reach.Adapter(process.Program, paths) with { Sources = sources });
    }

    /// <summary>A program in a container reached through Passenger's tools (<see cref="ContainerTools.ReachAsync"/>) and found
    /// there by its id: the one of its command line, or, one named by its id alone (a debugged session's), as it is; its note
    /// given the container's caveat.</summary>
    private Task<(DotnetProcess Target, ContainerReach Reach)> ProgramInContainerAsync(DotnetProcess process, string container, Action<Words> say, CancellationToken stop)
    {
        ContainerEngine engine = Engine;
        ContainerToolsSource source = session.ContainerTools;
        return BackgroundWork.Run(async () =>
        {
            ContainerReach reach = await ContainerTools.ReachAsync(engine, container, source, say, stop);
            if (process.Id != 0 && process.CommandLine.Length == 0)
            {
                return (process with { Note = reach.Noted(process.Note) }, reach);
            }
            IReadOnlyList<DotnetProcess> there = await reach.ProcessesAsync(stop);
            DotnetProcess found = process.Id != 0 && there.FirstOrDefault(p => p.Id == process.Id && p.CommandLine == process.CommandLine) is { } same ? same
                : there.FirstOrDefault(p => p.CommandLine == process.CommandLine)
                ?? throw new ContainerToolsException(ContainerWords.ProgramGone(Words.Verbatim(process.Program), Words.Verbatim(container)));
            return (found with { Note = reach.Noted(found.Note ?? process.Note) }, reach);
        }, stop);
    }

    /// <summary>A program in a container made ready for the profiler (Attach Profiler's): reached and found by its id there
    /// (<see cref="ProgramInContainerAsync"/>), and the place it is recorded at, docker exec, the paths its PDBs name made
    /// this machine's through <paramref name="paths"/> (as they are where it was built here).</summary>
    private async Task<(DotnetProcess Target, ProfilePlace Place)> ProfiledInContainerAsync(DotnetProcess process, ContainerPaths paths, Action<Words> say,
        CancellationToken stop)
    {
        string container = process.Container ?? throw new ArgumentException($"{process.Program} runs on this machine, in no container", nameof(process));
        (DotnetProcess target, ContainerReach reach) = await ProgramInContainerAsync(process, container, say, stop);
        return (target, reach.Recorder(paths));
    }

    /// <summary>Attach Profiler's choice among the .NET programs of the engine's running containers, in Attach to Process's
    /// dialog (null when cancelled): what it offers when nothing of the folder's runs.</summary>
    private async Task<DotnetProcess?> ChooseProfiledAsync()
    {
        ContainerEngine engine = Engine;
        AttachToProcessDialog dialog = new(() => BackgroundWork.Run(async () =>
        {
            try
            {
                return await ContainerProcesses.ListAsync(engine, CancellationToken.None);
            }
            catch (Exception unread) when (unread is ContainerCommandException or ContainerToolsException or IOException or TimeoutException
                or System.Text.Json.JsonException or FileNotFoundException)
            {
                IdeLog.Write(IdeLog.Debugger, $"Attach Profiler could not list the containers' programs: {unread.Message}");
                return (IReadOnlyList<DotnetProcess>)[];
            }
        }), _ => false, purpose: AttachPurpose.Profiler);
        AttachToProcessDialog = dialog;
        dialog.Closed += (_, _) =>
        {
            if (AttachToProcessDialog == dialog)
            {
                AttachToProcessDialog = null;
            }
        };
        return await dialog.ShowDialog<DotnetProcess?>(this);
    }

    /// <summary>Reattach to Process: the program last attached to, by its process while it runs, else the one running
    /// under its name and command line (in its container), or its name; the dialog, searched for it, when several are
    /// or none is.</summary>
    private async Task Reattach()
    {
        DotnetProcess last = attachedTo[^1];
        using Working? looking = BeginWork(AppActions.ReattachToProcess, DebuggingWords.LookingToAttach(last.Program));
        if (looking is null)
        {
            return;
        }
        status.Text = DebuggingWords.LookingToAttachSaid(last.Program);
        IReadOnlyList<DotnetProcess> running = await AttachableAsync();
        List<DotnetProcess> candidates = running.FirstOrDefault(p => p.Id == last.Id && Same(p, last)) is { } same ? [same]
            : running.Where(p => Same(p, last)).ToList() is { Count: > 0 } alike ? alike
            : [.. running.Where(p => p.Program == last.Program && p.Container == last.Container)];
        if (candidates is [{ } only])
        {
            Words? problem = await AttachAsync(only);
            if (problem is not null)
            {
                status.Text = problem;
            }
            looking.Tell(problem is null, problem ?? DebuggingWords.AttachedTo(only.Program));
            return;
        }
        status.Text = (candidates.Count == 0
            ? last.Container is { } container ? DebuggingWords.NoneRunningIn(last.Program, container) : DebuggingWords.NoneRunning(last.Program)
            : DebuggingWords.SeveralNamed(candidates.Count, last.Program));
        ShowAttachToProcess(last.Program);
    }

    private bool WasAttached(DotnetProcess process) => attachedTo.Any(p => Same(p, process));

    private static bool Same(DotnetProcess one, DotnetProcess other) =>
        one.Name == other.Name && one.CommandLine == other.CommandLine && one.Container == other.Container;
}
