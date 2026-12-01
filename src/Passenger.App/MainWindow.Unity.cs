using Passenger.App.Debugging;
using Passenger.App.EditorLinks;
using Passenger.App.Unity;
using Passenger.Core;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>The Unity Editor open on the folder's Unity project, driven from here through Passenger's package linked to the
/// window (<see cref="UnityEditorLink"/>), else the Visual Studio Editor package's messenger in it (<see cref="UnityMessenger"/>):
/// Play, Pause, Resume, Stop and Refresh as its own buttons and menu do, and Debug, which attaches the debugger to the editor
/// first, the project's own code alone the user's, then plays. The editor is found among the .NET programs running, by its
/// project; one that does not answer says why. Open in Unity Editor starts the editor of the project's version where Unity
/// Hub installed it.</summary>
public partial class MainWindow
{
    private void AddUnity()
    {
        Add(A.UnityPlay, ActionTitles.UnityPlay, ActionGroups.Unity, _ => IdeErrors.Observe(ToUnityEditorAsync(A.UnityPlay, UnityMessageType.Play)), NoUnityEditor,
            ("Tools", 2, 0));
        Add(A.UnityDebug, ActionTitles.UnityDebug, ActionGroups.Unity, _ => IdeErrors.Observe(ToUnityEditorAsync(A.UnityDebug, UnityMessageType.Play, debug: true)),
            NoUnityEditor, ("Tools", 2, 1));
        Add(A.UnityPause, ActionTitles.UnityPause, ActionGroups.Unity, _ => IdeErrors.Observe(ToUnityEditorAsync(A.UnityPause, UnityMessageType.Pause)), NoUnityEditor,
            ("Tools", 2, 2));
        Add(A.UnityResume, ActionTitles.UnityResume, ActionGroups.Unity, _ => IdeErrors.Observe(ToUnityEditorAsync(A.UnityResume, UnityMessageType.Unpause)),
            NoUnityEditor, ("Tools", 2, 3));
        Add(A.UnityStop, ActionTitles.UnityStop, ActionGroups.Unity, _ => IdeErrors.Observe(ToUnityEditorAsync(A.UnityStop, UnityMessageType.Stop)), NoUnityEditor,
            ("Tools", 2, 4));
        Add(A.UnityRefresh, ActionTitles.UnityRefresh, ActionGroups.Unity, _ => IdeErrors.Observe(ToUnityEditorAsync(A.UnityRefresh, UnityMessageType.Refresh)),
            NoUnityEditor, ("Tools", 2, 5));
        Add(A.UnityOpen, ActionTitles.UnityOpen, ActionGroups.Unity, _ => IdeErrors.Observe(OpenUnityEditorAsync()),
            context => NoUnityEditor(context) ?? (PassengerApp.ShowsNoWindow ? Refusals.UnityEditorUnseen : null), ("Tools", 2, 6));

        Words? NoUnityEditor(ActionContext _) => Folder is null ? Refusals.NoFolder : session.Workspace?.Unity is null ? Refusals.NoUnityProject
            : AgentsOwn ? Refusals.UnityEditorIsPersons : null;
    }

    /// <summary>Tells the Unity Editor open on the folder's project to do what <paramref name="message"/> asks, with the
    /// debugger attached to it first where <paramref name="debug"/>: what it came to told under <paramref name="id"/>.</summary>
    private async Task ToUnityEditorAsync(string id, UnityMessageType message, bool debug = false)
    {
        UiThread.Check();
        if (session.Workspace?.Unity is { } project && BeginWork(id, UnityWording.FindingEditor(Path.GetFileName(project))) is { } working)
        {
            using Working held = working;
            await ToUnityEditorAsync(held, project, message, debug);
        }
    }

    /// <summary>The toolbar's Run and Debug of a Unity Editor configuration (<see cref="Run.RunConfiguration.UnityEditor"/>):
    /// Play in Unity Editor, or Debug in Unity Editor; null once the editor plays, else why not.</summary>
    private async Task<Words?> PlayInUnityEditorAsync(bool debug)
    {
        UiThread.Check();
        string id = debug ? A.UnityDebug : A.UnityPlay;
        if (actions![id]!.WhyNot(actions.Context()) is { } why)
        {
            return why;
        }
        if (session.Workspace?.Unity is not { } project || BeginWork(id, UnityWording.FindingEditor(Path.GetFileName(project))) is not { } working)
        {
            return ActionWork.Busy(work.Of(id)!);
        }
        using Working held = working;
        return await ToUnityEditorAsync(held, project, UnityMessageType.Play, debug);
    }

    /// <summary>The Unity projects whose editor plays because Passenger asked, kept by project as the editor links again
    /// after each reload of its scripts (entering Play mode among them), which Stop stops.</summary>
    private readonly HashSet<string> unityPlays = new(PathNames.Comparer);

    /// <summary>Whether a Unity Editor linked here plays because Passenger asked it to.</summary>
    private bool PlaysInUnityEditor => session.UnityEditors.Editors.Any(e => unityPlays.Contains(e.Project));

    /// <summary>Stop's end of what the Unity editors linked here play because Passenger asked: each told to stop.</summary>
    private async Task StopInUnityEditorAsync()
    {
        UiThread.Check();
        List<Task> stopping = [];
        foreach (UnityEditorPeer peer in session.UnityEditors.Editors.Where(e => unityPlays.Remove(e.Project)))
        {
            stopping.Add(peer.AskAsync("stop", [], UnityEditorLink.Answering));
        }
        await Task.WhenAll(stopping);
    }

    /// <summary>Tells the editor on <paramref name="project"/> what <paramref name="message"/> asks, the debugger attached first
    /// where <paramref name="debug"/>, told to <paramref name="held"/>: null once done, else why not, said.</summary>
    private async Task<Words?> ToUnityEditorAsync(Working held, string project, UnityMessageType message, bool debug)
    {
        string name = Path.GetFileName(project);
        // Passenger's package linked here first, else the Visual Studio Editor package's messenger, found by the editor's process.
        UnityEditorPeer? linked = session.UnityEditors.Editors.FirstOrDefault(e => PathNames.Same(e.Project, project));
        DotnetProcess? editor = linked is null || debug ? await BackgroundWork.Run(() => RunningUnityEditor(project)) : null;
        if (editor is null && (linked is null || debug))
        {
            return Told(Refusals.NoUnityEditorOn(name));
        }
        using UnityMessenger? messenger = linked is null ? new(editor!.Id) : null;
        if (messenger is not null
            && await messenger.AskAsync(new UnityMessage(UnityMessageType.Ping), UnityMessageType.Pong, UnityMessenger.Answering, CancellationToken.None) is null)
        {
            return Told(Refusals.UnityEditorSilent(name));
        }
        if (debug && await AttachAsync(UnityDebugging.Known(editor!)) is { } unattached)
        {
            return Told(unattached);
        }
        if (linked is not null)
        {
            try
            {
                await linked.RequestAsync(UnityMethod(message), [], UnityEditorLink.Answering);
            }
            catch (Exception refused) when (refused is EditorRefused or EditorUnanswered)
            {
                return Told(((IWordedFailure)refused).Why);
            }
            if (message == UnityMessageType.Play)
            {
                unityPlays.Add(project);
                buildRun.TakeConsole(UnityConsole(project), UnityWording.ConsoleFollows(name));
            }
            else if (message == UnityMessageType.Stop)
            {
                unityPlays.Remove(project);
            }
        }
        else
        {
            await messenger!.SendAsync(new UnityMessage(message), CancellationToken.None);
        }
        held.Tell(true, message switch
        {
            UnityMessageType.Play => UnityWording.Plays(name),
            UnityMessageType.Pause => UnityWording.Pauses(name),
            UnityMessageType.Unpause => UnityWording.Resumes(name),
            UnityMessageType.Stop => UnityWording.Stops(name),
            _ => UnityWording.Refreshes(name),
        });
        return null;

        Words Told(Words why)
        {
            Refuse(why);
            held.Tell(false, why);
            return why;
        }
    }

    /// <summary>Open in Unity Editor: the editor of the version the folder's project was last opened with, where Unity Hub
    /// installed it, started on the project as the person's own program, which outlives this Passenger; nothing where an
    /// editor has the project open already.</summary>
    private async Task OpenUnityEditorAsync()
    {
        UiThread.Check();
        if (session.Workspace?.Unity is not { } project || BeginWork(A.UnityOpen, UnityWording.FindingEditor(Path.GetFileName(project))) is not { } working)
        {
            return;
        }
        using Working held = working;
        string name = Path.GetFileName(project);
        (DotnetProcess? running, Passenger.Workspace.UnityEditor? installed, string? version) = await BackgroundWork.Run(() =>
            (RunningUnityEditor(project), Passenger.Workspace.UnityEditors.For(project), Passenger.Workspace.UnityProject.EditorVersion(project)));
        if (running is not null)
        {
            held.Tell(true, UnityWording.OpenAlready(name));
            return;
        }
        if (installed is null)
        {
            Words why = Refusals.NoUnityEditorInstalled(name, version ?? "?");
            Refuse(why);
            held.Tell(false, why);
            return;
        }
        ChildProcesses.StartApart(ChildProcesses.Command(installed.Executable, [UnityPrograms.ProjectFlag, project]));
        held.Tell(true, UnityWording.Opening(name, installed.Version));
    }

    /// <summary>The name the Run window's console of a Unity project's editor goes by: its Unity Editor configuration's.</summary>
    private static string UnityConsole(string project) => $"{Path.GetFileName(project)}: {Run.RunConfiguration.UnityEditorName}";

    /// <summary>The method of Passenger's package that asks what a Visual Studio Editor package's message asks.</summary>
    private static string UnityMethod(UnityMessageType message) => message switch
    {
        UnityMessageType.Play => "play",
        UnityMessageType.Pause => "pause",
        UnityMessageType.Unpause => "unpause",
        UnityMessageType.Stop => "stop",
        _ => "refresh",
    };

    /// <summary>The Unity editor running with the project open, found among the .NET programs by its command line, or null;
    /// it asks the system of each, so off the window's thread.</summary>
    private static DotnetProcess? RunningUnityEditor(string project) => DotnetProcesses.List().FirstOrDefault(p => UnityPrograms.Of(p) is
        { Kind: UnityProgramKind.Editor, Project: { } open } && PathNames.Same(PathNames.Canonical(Path.GetFullPath(open)), project));
}
