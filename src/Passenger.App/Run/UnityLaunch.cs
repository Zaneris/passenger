using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>A Unity project's player as a launch starts it: built first by the project's editor (<see cref="UnityPlayers"/>),
/// then its program run in the project's folder with its log on its standard output (<c>-logFile -</c>), so the Run window
/// shows it; where nobody sees the window that starts it, in Unity's batch mode with no graphics, which opens no window.
/// Debugged, the project's own scripts alone are the user's code.</summary>
public static class UnityLaunch
{
    /// <summary>A player's flags writing its log to its standard output.</summary>
    private static readonly IReadOnlyList<string> LogToOutput = ["-logFile", "-"];

    /// <summary>A player's flags running it with no window and nothing drawn.</summary>
    private static readonly IReadOnlyList<string> Windowless = ["-batchmode", "-nographics"];

    /// <summary>The plan of a Unity project's player configuration: the program where the project's editor builds it, its
    /// own arguments after Passenger's, in the environment given; headless where <paramref name="unseen"/>.</summary>
    public static LaunchPlan Plan(RunConfiguration configuration, IReadOnlyDictionary<string, string> environment, bool unseen)
    {
        string project = configuration.Project;
        List<string> arguments = [.. LogToOutput, .. unseen ? Windowless : []];
        int leading = arguments.Count;
        arguments.AddRange(CommandLine.Split(System.Environment.ExpandEnvironmentVariables(configuration.Arguments)));
        return new LaunchPlan
        {
            Name = configuration.Name,
            Program = UnityPlayers.ProgramIn(UnityPlayers.OutputIn(project)),
            Arguments = arguments,
            Leading = leading,
            WorkingDirectory = configuration.WorkingDirectory is { Length: > 0 } given
                ? Path.TrimEndingDirectorySeparator(PathNames.Canonical(Path.Combine(project, System.Environment.ExpandEnvironmentVariables(given))))
                : project,
            Environment = environment,
            Project = project,
            Console = configuration.Console,
            Unity = project,
            Unseen = unseen,
            Own = Passenger.App.Unity.UnityDebugging.OwnOfPlayer(project),
        };
    }
}
