using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Which engine's editor an agent's act goes to (<see cref="Mcp.PassengerTools.EngineEditor"/>): the folder's
/// project's, Godot's or Unity's, and where the folder holds both, the one the scene's path is in.</summary>
public partial class MainWindow
{
    /// <summary>Whether the act on the scene an agent named (none for the one edited) goes to Godot's editor, else to the
    /// Unity Editor; throws where the folder holds neither project, or both and no scene's path tells which.</summary>
    internal bool EditsGodot(string? scene)
    {
        UiThread.Check();
        bool godot = GodotProjectFolders().Count > 0;
        string? unity = session.Workspace?.Unity;
        if (!godot || unity is null)
        {
            return godot || (unity is null ? throw new RefusedException(Refusals.NoEngineProject) : false);
        }
        if (scene is null or "")
        {
            throw new RefusedException(Refusals.EngineProjectUnnamed);
        }
        if (scene.StartsWith(GodotResPaths.Scheme, StringComparison.Ordinal) || scene.StartsWith(GodotUids.Scheme, StringComparison.Ordinal))
        {
            return true;
        }
        return GodotOfFile(PathNames.Canonical(Path.GetFullPath(scene, Folder ?? unity))) is not null;
    }
}
