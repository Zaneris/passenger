using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>The user folders a Unity editor Passenger starts keeps its preferences, caches and application support in: the
/// person's own, unless <see cref="HomeVariable"/> names a folder for them (a test run's), which New Project's editor then
/// takes: CoreFoundation's home on macOS, HOME and XDG's on Linux, APPDATA and LOCALAPPDATA on Windows. Unity Hub keeps its own
/// folder among them (<see cref="Hub"/>).</summary>
public static class UnityUserFolders
{
    /// <summary>The variable naming a folder under which a Unity editor Passenger starts keeps its user folders in place of
    /// the person's: a test run's.</summary>
    [IdentifierHome]
    public const string HomeVariable = "PASSENGER_UNITY_HOME";

    /// <summary>The variable CoreFoundation takes the home from on macOS, whatever HOME says.</summary>
    private const string FixedHome = "CFFIXED_USER_HOME";

    /// <summary>The name of Unity Hub's folder.</summary>
    private const string HubFolder = "UnityHub";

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

    /// <summary>The variable naming the person's settings of Unity's Package Manager in place of the file in their home.</summary>
    [IdentifierHome]
    private const string PackageManagerVariable = "UPM_USER_CONFIG_FILE";

    /// <summary>The person's settings of Unity's Package Manager, their logins to registries among them, whether or not the
    /// file is there: .upmconfig.toml in their home, else the one <see cref="PackageManagerVariable"/> names; under
    /// <see cref="HomeVariable"/>'s folder where it names one.</summary>
    public static string PackageManagerSettings =>
        Environment.GetEnvironmentVariable(HomeVariable) is { Length: > 0 } own ? Path.Combine(Path.GetFullPath(own), PackageManagerFile)
        : Environment.GetEnvironmentVariable(PackageManagerVariable) is { Length: > 0 } named && Path.IsPathFullyQualified(named) ? named
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), PackageManagerFile);

    private const string PackageManagerFile = ".upmconfig.toml";

    /// <summary>Where Unity Hub keeps its settings and its list of editors, whether or not anything is there: UnityHub among
    /// the person's application support on macOS, roaming application data on Windows and settings on Linux, where it has
    /// been unityhub too.</summary>
    public static IReadOnlyList<string> Hub
    {
        get
        {
            IReadOnlyDictionary<string, string>? own = OfVariable();
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsMacOS())
            {
                return [Path.Combine(own?[FixedHome] ?? home, "Library", "Application Support", HubFolder)];
            }
            if (OperatingSystem.IsWindows())
            {
                return [Path.Combine(own?["APPDATA"] ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), HubFolder)];
            }
            string? settings = XdgFolders.Config(name => own?.GetValueOrDefault(name) ?? XdgFolders.Own(name));
            return settings is null ? [] : [Path.Combine(settings, HubFolder), Path.Combine(settings, "unityhub")];
        }
    }
}
