using Passenger.Core;

namespace Passenger.App.Unity;

/// <summary>The user folders a Unity editor Passenger starts keeps its preferences, caches and application support in: the
/// person's own, unless <see cref="HomeVariable"/> names a folder for them (a test run's), which New Project's editor then
/// takes: CoreFoundation's home on macOS, HOME and XDG's on Linux, APPDATA and LOCALAPPDATA on Windows.</summary>
public static class UnityUserFolders
{
    /// <summary>The variable naming a folder under which a Unity editor Passenger starts keeps its user folders in place of
    /// the person's: a test run's.</summary>
    [IdentifierHome]
    public const string HomeVariable = "PASSENGER_UNITY_HOME";

    /// <summary>The variable CoreFoundation takes the home from on macOS, whatever HOME says.</summary>
    private const string FixedHome = "CFFIXED_USER_HOME";

    /// <summary>The variables keeping an editor's user folders under <see cref="HomeVariable"/>'s folder; null where it names none.</summary>
    public static IReadOnlyDictionary<string, string>? OfVariable()
    {
        if (Environment.GetEnvironmentVariable(HomeVariable) is not { Length: > 0 } home)
        {
            return null;
        }
        string full = Directory.CreateDirectory(Path.GetFullPath(home)).FullName;
        return OperatingSystem.IsMacOS() ? new Dictionary<string, string> { [FixedHome] = full }
            : OperatingSystem.IsWindows() ? new Dictionary<string, string> { ["APPDATA"] = Path.Combine(full, "Roaming"), ["LOCALAPPDATA"] = Path.Combine(full, "Local") }
            : new Dictionary<string, string>
            {
                ["HOME"] = full,
                [XdgFolders.ConfigVariable] = Path.Combine(full, XdgFolders.ConfigUnderHome),
                [XdgFolders.DataVariable] = Path.Combine(full, XdgFolders.DataUnderHome),
                [XdgFolders.CacheVariable] = Path.Combine(full, XdgFolders.CacheUnderHome),
            };
    }
}
