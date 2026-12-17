using Passenger.App.Unity;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The Unity Editor as an agent's acts reach it outside Play mode (<see cref="Mcp.PassengerTools.EngineEditor"/>): the
/// editor on the folder's Unity project connected through Passenger's package, or why none is (an agent's own Passenger no
/// editor of its own links to, the package not in the project or older than one that takes them, no editor open), and none
/// while it plays, whose scenes the app_ tools reach then.</summary>
public partial class MainWindow
{
    /// <summary>The first link version of Passenger's Unity package that takes an agent's edits.</summary>
    internal const int UnityPackageActs = 2;

    /// <summary>The editor on the folder's Unity project an agent's act goes to, with the project; throws saying why there is none.</summary>
    internal async Task<(UnityEditorPeer Editor, string Project)> UnityEditorForAgentAsync()
    {
        UiThread.Check();
        if (session.Workspace?.Unity is not { } project)
        {
            throw new RefusedException(Refusals.NoUnityProject);
        }
        string name = Path.GetFileName(project);
        // An editor linked to an agent's own Passenger read its state, so it is the agent's: any other is the person's.
        if (session.UnityEditors.Editors.FirstOrDefault(e => PathNames.Same(e.Project, project)) is not { } linked)
        {
            if (AgentsOwn)
            {
                throw new RefusedException(Refusals.UnityEditorOfPerson);
            }
            bool package = await BackgroundWork.Run(() => File.Exists(Path.Combine(UnityPackage.FolderIn(project), UnityPackage.Manifest)));
            throw new RefusedException(Refusals.NoUnityEditor(name, package));
        }
        if (linked.Package < UnityPackageActs)
        {
            throw new RefusedException(Refusals.UnityPackageOlder(name, linked.Package));
        }
        return linked.Playing ? throw new RefusedException(Refusals.UnityEditorPlays(name)) : (linked, project);
    }

    /// <summary>A scene's or prefab's path as Unity names it in the project (Assets/Scenes/Main.unity) by the path an agent
    /// gave: one of the open folder's, or one of the project's as Unity writes it. Throws where it lies outside the project.</summary>
    internal string UnityAssetOf(string project, string given)
    {
        string full = PathNames.Canonical(Path.GetFullPath(given, Folder ?? project));
        if (PathNames.IsUnder(full, project) && PathNames.Relative(full, project) is { } relative)
        {
            return relative;
        }
        string unity = given.Replace('\\', '/');
        return unity.StartsWith(UnityProject.Assets + "/", StringComparison.Ordinal) || unity.StartsWith(UnityProject.Packages + "/", StringComparison.Ordinal) ? unity
            : throw new ArgumentException($"{given} is in no Unity project of {PathNames.Shown(Folder ?? project, null)}");
    }
}
