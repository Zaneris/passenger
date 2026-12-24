namespace Passenger.Tests;

/// <summary>The person's own Godot user folders, which no test run writes (<see cref="PersonsFolders"/>): every Godot the run's
/// Passengers start keeps its user folders in the run's (<see cref="TestRun"/>). They are Application Support's and Caches' Godot on
/// macOS; XDG's data, config and cache folders' godot (else ~/.local/share's, ~/.config's and ~/.cache's) on Linux; APPDATA's and
/// LOCALAPPDATA's Godot on Windows.</summary>
public static class PersonsGodot
{
    /// <summary>The folders, as the person's environment names them as the run begins.</summary>
    public static IReadOnlyList<string> Folders { get; } = Of(Environment.GetEnvironmentVariable);

    internal static PersonsFolders Held { get; } = new(() => Folders, "The person's own Godot user folders", "by a Godot the run started in the person's, or by another program meanwhile: Godot run by hand, another test run",
        $"Every Godot a test's Passenger starts keeps its user folders in the run's own, which {Passenger.App.Godot.GodotUserFolders.HomeVariable} names, unless its window, its run configuration or its test host gives it a test's");

    /// <summary>The folders a Godot keeps the user's settings, data and caches in, by the variables that place them.</summary>
    internal static IReadOnlyList<string> Of(Func<string, string?> variable)
    {
        string home = variable("HOME") is { Length: > 0 } set ? set : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            return [.. ((string[])["APPDATA", "LOCALAPPDATA"]).Select(variable).OfType<string>().Where(Path.IsPathRooted).Select(folder => Path.Combine(folder, "Godot"))];
        }
        if (OperatingSystem.IsMacOS())
        {
            return [Path.Combine(home, "Library", "Application Support", "Godot"), Path.Combine(home, "Library", "Caches", "Godot")];
        }
        // Godot passes over an XDG folder that is not a full path, as it does one unset.
        string Xdg(string name, string fallback) => variable(name) is { Length: > 0 } given && Path.IsPathRooted(given) ? given : Path.Combine(home, fallback);
        return [Path.Combine(Xdg("XDG_DATA_HOME", Path.Combine(".local", "share")), "godot"), Path.Combine(Xdg("XDG_CONFIG_HOME", ".config"), "godot"),
            Path.Combine(Xdg("XDG_CACHE_HOME", ".cache"), "godot")];
    }
}
