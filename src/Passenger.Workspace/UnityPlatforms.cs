using System.Text.Json;
using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>A platform Unity builds a player for: its name as Unity's Build Profiles list it, the build target Unity's build
/// takes (BuildTarget's name), whether it is the platform's dedicated server, the folder of the editor's PlaybackEngines its
/// build support installs into, and the stem of Unity Hub's ids for that support's modules (<c>windows</c> of
/// <c>windows-coreclr</c>).</summary>
public sealed record UnityPlatform(string Name, string Target, bool Server, string Engines, string Module)
{
    /// <summary>Whether its player runs on this machine: one of this system's desktop.</summary>
    public bool RunsHere => Target == UnityPlatforms.ThisMachine;
}

/// <summary>Whether Unity builds a platform's player on CoreCLR, which Passenger runs and debugs.</summary>
public enum UnityPlayerSupport
{
    /// <summary>Its build support is installed and builds a CoreCLR player.</summary>
    Builds,

    /// <summary>A CoreCLR player is offered for it, its <see cref="UnityPlatformSupport.Module"/> not installed.</summary>
    NotInstalled,

    /// <summary>Its player runs on another backend alone, its <see cref="UnityPlatformSupport.Backends"/>.</summary>
    OtherBackend,

    /// <summary>The editor offers no CoreCLR player for it.</summary>
    NoCoreClr,

    /// <summary>Its build support is not installed, and the editor names none of its modules (no Hub list beside it).</summary>
    Unlisted,
}

/// <summary>What an editor builds of a platform: whether a CoreCLR player, the backends its installed support or Hub's
/// modules name where that is all, and the module that would bring a CoreCLR player where it is not installed.</summary>
public sealed record UnityPlatformSupport(UnityPlatform Platform, UnityPlayerSupport Support, IReadOnlyList<string> Backends, string? Module);

/// <summary>A module of an editor as Unity Hub lists it in the editor's modules.json: its id, its name, and the module it
/// belongs to (empty for a top one).</summary>
public sealed record UnityModule(string Id, string Name, string Parent);

/// <summary>The platforms Unity builds players for, and whether an installed editor builds each on CoreCLR, as the editor's
/// own files say it: an installed platform's support by the variations its PlaybackEngines folder carries, each named for
/// the backend it runs on (<c>macos_arm64_player_development_coreclr</c>), and one not installed by the modules Unity Hub
/// lists for the editor (modules.json), a module bringing a CoreCLR player named for it (<c>windows-coreclr</c>, "Windows
/// Build Support (CoreCLR)"). Nothing is downloaded or installed.</summary>
public static class UnityPlatforms
{
    /// <summary>The backend Passenger runs and debugs, as Unity names it.</summary>
    public const string CoreClr = "CoreCLR";

    /// <summary>The backends a variation's name may give, by the word it is named with.</summary>
    private static readonly (string Word, string Backend)[] BackendWords = [("coreclr", CoreClr), ("il2cpp", "IL2CPP"), ("mono", "Mono")];

    /// <summary>The file Unity Hub lists an editor's modules in, in the editor's version folder.</summary>
    public const string ModulesFile = "modules.json";

    /// <summary>The most of a modules.json read: Unity Hub's are a few kilobytes.</summary>
    private const long MostModules = 4L << 20;

    /// <summary>Every platform offered, in the order Unity's Build Profiles list them.</summary>
    public static IReadOnlyList<UnityPlatform> All { get; } =
    [
        new("Windows", "StandaloneWindows64", false, "WindowsStandaloneSupport", "windows"),
        new("macOS", "StandaloneOSX", false, "MacStandaloneSupport", "mac"),
        new("Linux", "StandaloneLinux64", false, "LinuxStandaloneSupport", "linux"),
        new("Windows Server", "StandaloneWindows64", true, "WindowsStandaloneSupport", "windows-server"),
        new("macOS Server", "StandaloneOSX", true, "MacStandaloneSupport", "mac-server"),
        new("Linux Server", "StandaloneLinux64", true, "LinuxStandaloneSupport", "linux-server"),
        new("Android", "Android", false, "AndroidPlayer", "android"),
        new("iOS", "iOS", false, "iOSSupport", "ios"),
        new("tvOS", "tvOS", false, "AppleTVSupport", "appletv"),
        new("visionOS", "VisionOS", false, "VisionOSPlayer", "visionos"),
        new("Web", "WebGL", false, "WebGLSupport", "webgl"),
    ];

    /// <summary>The build target of this machine's desktop player.</summary>
    public static string ThisMachine => OperatingSystem.IsWindows() ? "StandaloneWindows64" : OperatingSystem.IsLinux() ? "StandaloneLinux64" : "StandaloneOSX";

    /// <summary>The platform of a name (its own, in any letter case), or null.</summary>
    public static UnityPlatform? Named(string name) => All.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The folder a project's player for a platform is exported to by default: Builds, then the platform's name.</summary>
    public static string DefaultFolder(string project, UnityPlatform platform) => Path.Combine(project, "Builds", platform.Name.Replace(' ', '-'));

    /// <summary>Where Unity writes a platform's player in <paramref name="folder"/>, named <paramref name="name"/>: a macOS app
    /// bundle, a Windows .exe, a Linux executable, an Android .apk, else the folder itself (an Xcode project, a web page).</summary>
    public static string OutputIn(string folder, UnityPlatform platform, string name) => platform.Target switch
    {
        "StandaloneOSX" => Path.Combine(folder, name + ".app"),
        "StandaloneWindows64" => Path.Combine(folder, name + ".exe"),
        "StandaloneLinux64" => Path.Combine(folder, name + ".x86_64"),
        "Android" => Path.Combine(folder, name + ".apk"),
        _ => folder,
    };

    /// <summary>Whether a platform's player is CoreCLR's, by the variations its PlaybackEngines folder carries
    /// (<paramref name="variations"/>, null where that folder is not there) and the modules Unity Hub lists for the editor
    /// (<paramref name="modules"/>, null where it lists none). Pure.</summary>
    public static UnityPlatformSupport Judge(UnityPlatform platform, IReadOnlyList<string>? variations, IReadOnlyList<UnityModule>? modules)
    {
        // A dedicated server's variations say "server"; every other of the folder is the player's.
        IReadOnlyList<string>? its = variations is null ? null : [.. variations.Where(v => Words(v).Contains("server") == platform.Server)];
        bool installed = its is not null && (platform.Server ? its.Count > 0 : variations!.Count == 0 || its.Count > 0);
        IReadOnlyList<string> carried = installed ? BackendsOf(its!) : [];
        IReadOnlyList<UnityModule> offered = modules is null ? [] : [.. modules.Where(m => m.Parent.Length == 0 && StemOf(m.Id) == platform.Module)];
        UnityModule? coreclr = offered.FirstOrDefault(m => BackendOf(m.Id) == CoreClr);
        if (carried.Contains(CoreClr) || installed && carried.Count == 0 && coreclr is not null)
        {
            return new UnityPlatformSupport(platform, UnityPlayerSupport.Builds, [CoreClr], null);
        }
        if (carried.Count > 0)
        {
            return new UnityPlatformSupport(platform, UnityPlayerSupport.OtherBackend, carried, null);
        }
        if (!installed && coreclr is not null)
        {
            return new UnityPlatformSupport(platform, UnityPlayerSupport.NotInstalled, [CoreClr], coreclr.Name);
        }
        if (modules is null && !installed)
        {
            return new UnityPlatformSupport(platform, UnityPlayerSupport.Unlisted, [], null);
        }
        IReadOnlyList<string> named = [.. offered.Select(m => BackendOf(m.Id)).OfType<string>().Distinct()];
        return new UnityPlatformSupport(platform, named.Count > 0 ? UnityPlayerSupport.OtherBackend : UnityPlayerSupport.NoCoreClr, named, null);
    }

    /// <summary>The backends variations' names give, CoreCLR first.</summary>
    private static IReadOnlyList<string> BackendsOf(IEnumerable<string> variations) =>
        [.. BackendWords.Where(b => variations.Any(v => Words(v).Contains(b.Word))).Select(b => b.Backend)];

    /// <summary>The words of a variation's name, between its underscores, in lower case.</summary>
    private static string[] Words(string variation) => variation.ToLowerInvariant().Split('_');

    /// <summary>The backend a module's id ends with (<c>linux-il2cpp</c>), or null.</summary>
    private static string? BackendOf(string id) => BackendWords.FirstOrDefault(b => id.EndsWith("-" + b.Word, StringComparison.Ordinal)).Backend;

    /// <summary>A module's id without the backend it ends with.</summary>
    private static string StemOf(string id) => BackendOf(id) is not null ? id[..id.LastIndexOf('-')] : id;

    /// <summary>The PlaybackEngines folders of an editor: beside Unity.app and inside it on macOS, its Data's elsewhere.</summary>
    public static IReadOnlyList<string> EnginesOf(UnityEditor editor) => OperatingSystem.IsMacOS()
        ? [Path.Combine(editor.Folder, "PlaybackEngines"), Path.Combine(MacBundles.Of(editor.Executable) ?? Path.Combine(editor.Folder, "Unity.app"), "Contents", "PlaybackEngines")]
        : [Path.Combine(Path.GetDirectoryName(editor.Executable)!, "Data", "PlaybackEngines")];

    /// <summary>The modules Unity Hub lists for an editor, from its modules.json's text; null where it does not read as one.</summary>
    public static IReadOnlyList<UnityModule>? ReadModules(string json)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(json);
            return read.RootElement.ValueKind != JsonValueKind.Array ? null
                : [.. read.RootElement.EnumerateArray().Where(m => m.ValueKind == JsonValueKind.Object)
                    .Select(m => new UnityModule(JsonMembers.Text(m, "id") ?? string.Empty, JsonMembers.Text(m, "name") ?? string.Empty, JsonMembers.Text(m, "parent") ?? string.Empty))
                    .Where(m => m.Id.Length > 0)];
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>What an editor builds of each platform, read from its folders; it reads the disk, so off the window's thread.</summary>
    public static IReadOnlyList<UnityPlatformSupport> Of(UnityEditor editor)
    {
        IReadOnlyList<UnityModule>? modules = null;
        string listed = Path.Combine(editor.Folder, ModulesFile);
        try
        {
            FileInfo file = new(listed);
            modules = file.Exists && file.Length <= MostModules ? ReadModules(File.ReadAllText(listed)) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            modules = null;
        }
        IReadOnlyList<string> engines = EnginesOf(editor);
        return [.. All.Select(p => Judge(p, VariationsOf(engines, p.Engines), modules))];
    }

    /// <summary>The variations a platform's PlaybackEngines folder carries, by name: none where it has no Variations folder,
    /// null where the platform's folder is in none of the editor's.</summary>
    private static IReadOnlyList<string>? VariationsOf(IReadOnlyList<string> engines, string folder)
    {
        foreach (string support in engines.Select(e => Path.Combine(e, folder)).Where(Directory.Exists))
        {
            string variations = Path.Combine(support, "Variations");
            try
            {
                return Directory.Exists(variations) ? [.. Directory.EnumerateDirectories(variations).Select(Path.GetFileName).OfType<string>()] : [];
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                return [];
            }
        }
        return null;
    }
}
