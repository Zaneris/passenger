namespace Passenger.Core;

/// <summary>macOS's app bundles: a bundle is a folder whose name ends in .app (in any letter case), its programs in its
/// Contents/MacOS folder and everything it holds under Contents, which its seal covers, read from paths alone but for what
/// its Info.plist says (<see cref="InfoAsync"/>).</summary>
public static class MacBundles
{
    /// <summary>The key of a bundle's Info.plist that names it: its bundle identifier, which names a sandboxed app's container.</summary>
    public const string IdentifierKey = "CFBundleIdentifier";

    /// <summary>Whether a folder is named as a bundle is: its name ends in .app.</summary>
    public static bool Named(string folder) => Path.TrimEndingDirectorySeparator(folder).EndsWith(".app", StringComparison.OrdinalIgnoreCase);

    /// <summary>The bundle a file is a program of (<c>X.app/Contents/MacOS/file</c>); null for any other, or none.</summary>
    public static string? Of(string? program) =>
        Path.GetDirectoryName(program) is { } programs && Path.GetFileName(programs) == "MacOS"
        && Path.GetDirectoryName(programs) is { } contents && Path.GetFileName(contents) == "Contents"
        && Path.GetDirectoryName(contents) is { } bundle && Named(bundle)
            ? bundle : null;

    /// <summary>Whether a path lies in a bundle's Contents (<c>X.app/Contents/…</c>), or is that folder, where a file added
    /// breaks the bundle's seal.</summary>
    public static bool Holds(string path)
    {
        for (string? at = Path.TrimEndingDirectorySeparator(path); !string.IsNullOrEmpty(at); at = Path.GetDirectoryName(at))
        {
            if (Path.GetFileName(at) == "Contents" && Path.GetDirectoryName(at) is { } bundle && Named(bundle))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The folder a bundle keeps its programs in.</summary>
    public static string Programs(string bundle) => Path.Combine(bundle, "Contents", "MacOS");

    /// <summary>What a bundle's Info.plist holds under <paramref name="key"/>, as plutil reads it in either form a property
    /// list takes (a build writes one binary), within <paramref name="limit"/>; null where plutil could not say.</summary>
    public static async Task<string?> InfoAsync(string bundle, string key, TimeSpan limit, CancellationToken cancel)
    {
        ChildResult read = await ChildProcesses.RunAsync(ChildProcesses.Command("/usr/bin/plutil", ["-extract", key, "raw", "-o", "-", Path.Combine(bundle, "Contents", "Info.plist")]),
            limit: limit, cancel: cancel).ConfigureAwait(false);
        return read.Succeeded ? read.Output.Trim() : null;
    }
}
