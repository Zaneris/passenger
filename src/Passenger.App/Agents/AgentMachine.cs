using Passenger.Core;

namespace Passenger.App.Agents;

/// <summary>The system an agent's files lie on, as its maker documents each.</summary>
public enum AgentSystem
{
    MacOS,
    Windows,
    Linux,
}

/// <summary>A machine as the agents installed on it are looked for (<see cref="AgentSurface"/>): its system, the person's
/// home, the variables that move an agent's files, and the commands on the PATH. <see cref="Here"/> is this machine's, or
/// the folder <see cref="HomeVariable"/> names in the home's place (a test run's), where no variable of the person's is
/// read and the only commands are those in its <c>bin</c>: a test never reads the person's own agents.</summary>
public sealed record AgentMachine(AgentSystem System, string Home, Func<string, string?> Variable, Func<string, string?> Command)
{
    [IdentifierHome]
    public const string HomeVariable = "PASSENGER_AGENTS_HOME";

    /// <summary>The folder of the stand-in home whose programs are its only commands.</summary>
    public const string StandInCommands = "bin";

    /// <summary>The system this process runs on.</summary>
    public static AgentSystem ThisSystem =>
        OperatingSystem.IsWindows() ? AgentSystem.Windows : OperatingSystem.IsMacOS() ? AgentSystem.MacOS : AgentSystem.Linux;

    /// <summary>This machine, or the stand-in home <see cref="HomeVariable"/> names.</summary>
    public static AgentMachine Here()
    {
        if (Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } named)
        {
            string home = Path.GetFullPath(named);
            return new(ThisSystem, home, _ => null, name => Programs.CommandIn([Path.Combine(home, StandInCommands)], name));
        }
        return new(ThisSystem, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            name => Environment.GetEnvironmentVariable(name) is { Length: > 0 } set ? set : null, Programs.Command);
    }

    /// <summary>A path as the person is shown it: from the open folder where it lies in it, from ~ where it lies in this
    /// home, anywhere else whole.</summary>
    public string Shown(string path, string? folder) =>
        folder is not null && PathNames.IsUnder(path, folder) ? PathNames.Shown(path, folder) : PathNames.FromHome(path, Home);

    /// <summary>A path below the home.</summary>
    public string InHome(params string[] parts) => Path.Combine([Home, .. parts]);

    /// <summary>A path below the folder a variable names where it names a full path, else below the home's
    /// <paramref name="otherwise"/>.</summary>
    public string Under(string variable, string[] otherwise, params string[] parts) =>
        Variable(variable) is { } set && Path.IsPathRooted(set) ? Path.Combine([set, .. parts]) : Path.Combine([Home, .. otherwise, .. parts]);

    /// <summary>A path below the folder applications keep the person's settings in: Application Support on macOS, the
    /// roaming application data on Windows, XDG's settings folder on Linux.</summary>
    public string InApplicationSettings(params string[] parts) => System switch
    {
        AgentSystem.MacOS => InHome(["Library", "Application Support", .. parts]),
        AgentSystem.Windows => Under("APPDATA", ["AppData", "Roaming"], parts),
        _ => Under(XdgFolders.ConfigVariable, [XdgFolders.ConfigUnderHome], parts),
    };
}
