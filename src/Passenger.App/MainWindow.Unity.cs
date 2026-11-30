using Passenger.App.Debugging;
using Passenger.App.Unity;
using Passenger.Core;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>The Unity Editor open on the folder's Unity project, driven from here through the Visual Studio Editor package's
/// messenger in it (<see cref="UnityEditorLink"/>): Play, Pause, Resume, Stop and Refresh as its own buttons and menu do, and
/// Debug, which attaches the debugger to the editor first, the project's own code alone the user's, then plays. The editor is
/// found among the .NET programs running, by its project; one that does not answer says why. Open in Unity Editor starts
/// the editor of the project's version where Unity Hub installed it.</summary>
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
        if (session.Workspace?.Unity is not { } project || BeginWork(id, UnityWording.FindingEditor(Path.GetFileName(project))) is not { } working)
        {
            return;
        }
        using Working held = working;
        string name = Path.GetFileName(project);
        DotnetProcess? editor = await BackgroundWork.Run(() => RunningUnityEditor(project));
        if (editor is null)
        {
            Told(held, Refusals.NoUnityEditorOn(name));
            return;
        }
        using UnityEditorLink link = new(editor.Id);
        if (await link.AskAsync(new UnityMessage(UnityMessageType.Ping), UnityMessageType.Pong, UnityEditorLink.Answering, CancellationToken.None) is null)
        {
            Told(held, Refusals.UnityEditorSilent(name));
            return;
        }
        if (debug && await AttachAsync(UnityDebugging.Known(editor)) is { } unattached)
        {
            Told(held, unattached);
            return;
        }
        await link.SendAsync(new UnityMessage(message), CancellationToken.None);
        held.Tell(true, message switch
        {
            UnityMessageType.Play => UnityWording.Plays(name),
            UnityMessageType.Pause => UnityWording.Pauses(name),
            UnityMessageType.Unpause => UnityWording.Resumes(name),
            UnityMessageType.Stop => UnityWording.Stops(name),
            _ => UnityWording.Refreshes(name),
        });

        void Told(Working working, Words why)
        {
            Refuse(why);
            working.Tell(false, why);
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

    /// <summary>The Unity editor running with the project open, found among the .NET programs by its command line, or null;
    /// it asks the system of each, so off the window's thread.</summary>
    private static DotnetProcess? RunningUnityEditor(string project) => DotnetProcesses.List().FirstOrDefault(p => UnityPrograms.Of(p) is
        { Kind: UnityProgramKind.Editor, Project: { } open } && PathNames.Same(PathNames.Canonical(Path.GetFullPath(open)), project));
}
