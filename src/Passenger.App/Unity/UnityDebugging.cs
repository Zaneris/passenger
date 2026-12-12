using Passenger.App.Debugging;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Unity;

/// <summary>Debugging Unity's programs: each named as the editor on its project or a player, and its user code only the
/// project's own (its assets and embedded packages), never Unity's assemblies, which its editor runs unoptimized, nor the
/// packages Unity fetched into the project's Library; where Unity compiled that code for release before the debugger came,
/// the console says how Unity compiles it for debugging.</summary>
public static class UnityDebugging
{
    /// <summary>The editor's flag starting it with its code compiled for release.</summary>
    private const string ReleaseFlag = "-releaseCodeOptimization";

    /// <summary>A program as Attach to Process lists it: a Unity program known by its name and kind, and an editor started
    /// for release noted so; any other as it is. It reads the disk, so off the window's thread.</summary>
    public static DotnetProcess Known(DotnetProcess process)
    {
        if (UnityPrograms.Of(process) is not { } unity)
        {
            return process;
        }
        bool release = unity.Kind == UnityProgramKind.Editor && process.CommandWords.Any(word => word.Equals(ReleaseFlag, StringComparison.OrdinalIgnoreCase));
        return process with { Known = Named(unity).Shown, Note = release ? UnityWording.ReleaseCodeOptimization : process.Note };
    }

    /// <summary>Whether a process is a Unity editor, the person's own program, which a debugger leaves running as it lets go.
    /// It reads the disk, so off the window's thread.</summary>
    public static bool IsEditor(DotnetProcess process) => UnityPrograms.Of(process) is { Kind: UnityProgramKind.Editor };

    /// <summary>What a Unity program is debugged as: its project's or its own name, and whether it is the editor or a player.</summary>
    public static Words Named(UnityProgram unity) =>
        unity.Kind == UnityProgramKind.Editor ? UnityWording.EditorProgram(unity.Name) : UnityWording.PlayerProgram(unity.Name);

    /// <summary>The user's code in a Unity program, the session's own folders given as <paramref name="own"/>: the project's
    /// own folders in place of the one holding it (the editor's, or an own folder that is a project), the others as they
    /// are, no other module the user's, and the program's relative paths named from the project, where Unity compiles its
    /// packages; null for a program not Unity's. It reads the disk, so off the window's thread.</summary>
    public static OwnCode? OwnIn(DotnetProcess process, IReadOnlyList<string> own)
    {
        if (UnityPrograms.Of(process) is not { } unity)
        {
            return null;
        }
        string? project = unity.Project is { } named ? PathNames.Canonical(Path.GetFullPath(named)) : null;
        List<string> folders = [];
        foreach (string folder in own)
        {
            string? holds = project is not null && (PathNames.Same(project, folder) || PathNames.IsUnder(project, folder)) ? project
                : UnityProject.IsProject(folder) ? folder
                : null;
            folders.AddRange(holds is null ? [folder] : UnityProject.OwnFolders(holds));
        }
        return new OwnCode([.. folders.Distinct(PathNames.Comparer)], Alone: true,
            unity.Kind == UnityProgramKind.Editor ? UnityWording.EditorOptimized : UnityWording.PlayerOptimized, PathsFrom: project);
    }

    /// <summary>The user's code in the player Passenger builds of <paramref name="project"/> and launches: the project's own
    /// scripts alone, a player built for release said so, its relative paths named from the project.</summary>
    public static OwnCode OwnOfPlayer(string project) => new(UnityProject.OwnFolders(project), Alone: true, UnityWording.PlayerOptimized, PathsFrom: project);
}
