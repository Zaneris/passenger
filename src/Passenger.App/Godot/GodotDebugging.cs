using Passenger.App.Debugging;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Workspace;

namespace Passenger.App.Godot;

/// <summary>Debugging a Godot game in C#: its user code is the session's own folders and the game's project alone, never
/// Godot's assemblies (GodotSharp, which Godot carries built unoptimized with its symbols), nor the glue Godot's source
/// generators write into the game's build under the project's own cache folder, so Just My Code steps over both and a
/// recording records neither.</summary>
public static class GodotDebugging
{
    /// <summary>The user's code in a game of the Godot project at <paramref name="project"/> (as the session names it), the
    /// session's own folders given as <paramref name="own"/>.</summary>
    public static OwnCode OwnIn(IReadOnlyList<string> own, string project)
    {
        bool held = own.Any(each => PathNames.Same(each, project) || PathNames.IsUnder(project, each));
        return new OwnCode(held ? own : [.. own, project], Alone: true, Apart: [Path.Combine(project, IgnoredFolders.GodotCache)]);
    }

    /// <summary>What the debugger of a game evaluates as Godot first calls into the game's .NET (GodotPlugins' entry, before
    /// any of the game's code), as Godot runs no startup hook: Passenger's hook makes the entry each thread starts through
    /// where the debugger's trace of a thread's start can read before it (<see cref="UpdateHandlerHook.PlacingAt"/>).</summary>
    public static DapFirstCall ThreadStarts => UpdateHandlerHook.PlacingAt("GodotPlugins", "GodotPlugins.Main", "InitializeFromEngine");
}
