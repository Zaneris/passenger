using Passenger.App.Godot;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The person's Godot editor as an agent's acts reach it (<see cref="Mcp.PassengerTools.EngineEditor"/>): the
/// editor on the folder's Godot project connected through Passenger's addon, or why none is (an agent's own Passenger no
/// editor of its own links to, the addon not in the project, older than one that takes them, or no editor open); and a
/// scene played there, debugged here.</summary>
public partial class MainWindow
{
    /// <summary>The first version of Passenger's addon that takes an agent's acts on the scenes its editor edits.</summary>
    internal const int AddonActs = 6;

    /// <summary>Whether an agent's acts reach the editor on a Godot project from this window: a person's always, an agent's
    /// own only where an editor linked to it, which read its state (<see cref="ListsForEditors"/>), so is the agent's own.</summary>
    private bool DrivesGodotEditorOn(string folder) => !AgentsOwn || session.GodotEditors.Editors.Any(e => PathNames.Same(e.Project, folder));

    /// <summary>The editor on a Godot project (<see cref="GodotSceneOf"/>'s) an agent's act goes to; throws saying why there is none.</summary>
    internal async Task<GodotEditorPeer> GodotEditorForAgentAsync(string folder)
    {
        UiThread.Check();
        if (!DrivesGodotEditorOn(folder))
        {
            throw new RefusedException(Refusals.GodotEditorOfPerson);
        }
        if (session.GodotEditors.Editors.FirstOrDefault(e => PathNames.Same(e.Project, folder) && e.Addon >= AddonActs) is { } editor)
        {
            return editor;
        }
        string name = Path.GetFileName(folder);
        if (session.GodotEditors.Editors.FirstOrDefault(e => PathNames.Same(e.Project, folder)) is { } older)
        {
            throw new RefusedException(Refusals.GodotAddonOlder(name, older.Addon));
        }
        bool addon = await BackgroundWork.Run(() => FileText.Load(Path.Combine(folder, GodotProject.FileName)) is { } project
            && GodotPlugins.Read(folder, GodotAddon.Enabled(project.Text)).Any(p => GodotAddon.Is(p) && p.Enabled));
        string? opens = session.Configurations.All.FirstOrDefault(c => c.GodotEditor)?.Name;
        throw new RefusedException(Refusals.NoGodotEditor(name, addon, opens));
    }

    /// <summary>The Godot project an agent's act is on and its scene (res://) by the path the agent gave: a path of the open
    /// folder's in its own project, else, in a folder of one Godot project, res:// or uid:// as given or none. Throws where
    /// there is no Godot project, the path is in none, or the folder's several projects leave which one unsaid.</summary>
    internal (string Folder, string? Scene) GodotSceneOf(string? given)
    {
        string atHand = GodotAtHand() ?? throw new RefusedException(Refusals.NoGodotProject);
        if (given is null or "" || given.StartsWith(GodotResPaths.Scheme, StringComparison.Ordinal) || given.StartsWith(GodotUids.Scheme, StringComparison.Ordinal))
        {
            // The person's active tab, which says the project at hand, is not the agent's to see.
            return GodotProjectFolders() is { Count: > 1 } several
                ? throw new RefusedException(Refusals.GodotProjectUnnamed([.. several.Select(p => PathNames.Shown(p, Folder))]))
                : (atHand, given is "" ? null : given);
        }
        string full = PathNames.Canonical(Path.GetFullPath(given, Folder ?? atHand));
        return GodotOfFile(full) is { } folder && GodotResPaths.Of(folder, full) is { } scene ? (folder, scene)
            : throw new ArgumentException($"{given} is in no Godot project of {PathNames.Shown(Folder ?? atHand, null)}");
    }

    /// <summary>Plays a scene of the folder's Godot game (res://; null for its main scene) in the person's Godot editor,
    /// debugged here, as Run in Godot Editor plays it: null once the editor took it, else why not.</summary>
    internal Task<Words?> PlayInGodotEditorForAgentAsync(string folder, string? scene, CancellationToken cancel)
    {
        UiThread.Check();
        if (!DrivesGodotEditorOn(folder))
        {
            return Task.FromResult<Words?>(Refusals.GodotEditorOfPerson);
        }
        ProjectModel? project = session.RunProjects.FirstOrDefault(p => p.GodotFolder is { } at && PathNames.Same(at, folder));
        if (project is null)
        {
            return Task.FromResult<Words?>(Refusals.NoGodotProject);
        }
        RunConfiguration? game = session.Configurations.Chosen is { GodotInEditor: true } chosen && PathNames.Same(chosen.Project, project.Path) ? chosen
            : session.Configurations.All.FirstOrDefault(c => c.Generated && !c.GodotEditor && PathNames.Same(c.Project, project.Path));
        return game is null ? Task.FromResult<Words?>(LaunchWords.NoGameConfiguration(project.Shown))
            : PlayInGodotEditorAsync(game with { GodotInEditor = true, GodotScene = scene }, debug: true, cancel);
    }
}
