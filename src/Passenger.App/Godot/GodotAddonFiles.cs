using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Godot;

/// <summary>Passenger's addon for Godot's editor as Passenger carries it (<c>Godot/Addon</c>), read as every plugin of
/// Passenger's is (<see cref="PluginFiles.Carried"/>).</summary>
public static class GodotAddonFiles
{
    private static readonly Lazy<IReadOnlyList<(string Name, string Text)>> Read = new(() => PluginFiles.Carried(typeof(GodotAddonFiles).Assembly, "Godot/Addon/"));

    /// <summary>The variable that has the addon print each act an agent asks of the edited scene, with what it answered and
    /// the scene it acted in, to its editor's output: a test's.</summary>
    [IdentifierHome]
    public const string TraceVariable = "PASSENGER_ADDON_TRACE";

    /// <summary>The files, as written into a project.</summary>
    public static IReadOnlyList<(string Name, string Text)> Carried => Read.Value;
}
