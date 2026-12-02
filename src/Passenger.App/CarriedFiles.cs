namespace Passenger.App;

/// <summary>Files Passenger carries that are no code of the Mac app's own: beside the app, or in a macOS bundle its
/// Resources, which Gatekeeper reads as sealed data. The web servers go there because codesign takes a folder under
/// Contents/MacOS named with a dot (a package's .github) for a nested bundle; the debug relays because Gatekeeper refuses
/// a notarized app carrying another platform's Mach-O (an iOS simulator's) among its code; the recorder as what another
/// program loads.</summary>
public static class CarriedFiles
{
    private static readonly string Relays = FolderIn(AppContext.BaseDirectory, "debugger", "relay");

    /// <summary>The recorder a program Passenger debugs loads to record its calls, built for this machine's system and
    /// processor; null where this Passenger carries none (built with no cargo).</summary>
    public static string? Recorder =>
        Path.Combine(Folder("debugger", "recorder"), OperatingSystem.IsWindows() ? "passenger_recorder.dll" : OperatingSystem.IsMacOS() ? "libpassenger_recorder.dylib" : "libpassenger_recorder.so")
            is { } library && File.Exists(library) ? library : null;

    /// <summary>The folder carried as <paramref name="parts"/> below the app.</summary>
    public static string Folder(params string[] parts) => FolderIn(AppContext.BaseDirectory, parts);

    /// <summary>The debug relay Passenger carries for <paramref name="runtime"/> (an app's runtime identifier), whether
    /// this Passenger carries it or not.</summary>
    public static string Relay(string runtime, string file) => Path.Combine(Relays, runtime, file);

    /// <summary>The folder carried as <paramref name="parts"/> below an app in <paramref name="appFolder"/>: there, unless
    /// only the macOS bundle's Resources beside it holds it.</summary>
    public static string FolderIn(string appFolder, params string[] parts)
    {
        string beside = Path.Combine([appFolder, .. parts]);
        string resources = Path.GetFullPath(Path.Combine([appFolder, "..", "Resources", .. parts]));
        return !Directory.Exists(beside) && Directory.Exists(resources) ? resources : beside;
    }
}
