using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.Core;
using Passenger.Packages;

namespace Passenger.App.Migrations;

/// <summary>Where the <c>dotnet ef</c> a project runs comes from: the local tool manifest dotnet finds from its folder up,
/// else the person's global tool; for Entity Framework 6, its ef6 out of the project's own package (<see cref="Ef6"/>).</summary>
public enum EfToolPlace
{
    Local,
    Global,
    Package,
}

/// <summary>The <c>dotnet ef</c> a project would run: where it is (the manifest naming it, or the global tool's program) and
/// its version.</summary>
public sealed record EfTool(EfToolPlace Place, string Version, string Where)
{
    /// <summary>How the tool is named to the person: "the local dotnet-ef 10.0.12" or "the global dotnet-ef 10.0.2".</summary>
    public string Shown => $"the {(Place == EfToolPlace.Local ? "local" : "global")} {EfTools.Id} {Version}";

    /// <summary>The command that runs it with these arguments in a folder: <c>dotnet tool run</c> for the local tool, which
    /// finds its manifest from there; the global tool's own program, on the IDE's .NET.</summary>
    public ProcessStartInfo Command(IEnumerable<string> arguments, string folder)
    {
        if (Place == EfToolPlace.Local)
        {
            return ChildProcesses.DotnetCommand(["tool", "run", EfTools.Id, .. arguments], folder);
        }
        ProcessStartInfo start = ChildProcesses.DotnetCommand(arguments, folder);
        start.FileName = Where;
        // The tool's apphost finds the runtime the IDE runs builds on, whatever the PATH it was started with says.
        start.Environment[RuntimeVariables.Root] = Dotnet.Root(folder);
        return start;
    }

    /// <summary>The ef.dll inside dotnet-ef 10's or 11's package, which <see cref="EfLaunch"/> starts as dotnet ef would: the
    /// local tool's in the package cache the folder's restores use, where it may be asked of the disk (<paramref name="places"/>),
    /// the global tool's in its store; null for another version or a package not there (a local tool not restored).</summary>
    public string? EfDll(string folder, PackagePlaces places)
    {
        string[]? inside = Major switch
        {
            10 => ["tools", "net8.0", "any", "tools", "net8.0", "any", "ef.dll"],
            11 => ["tools", "net10.0", "any", "tools", "net", "ef.dll"],
            _ => null,
        };
        if (inside is null)
        {
            return null;
        }
        string version = Version.ToLowerInvariant();
        string? package = Place == EfToolPlace.Local
            ? places.CacheOf(folder) is { } packages ? Path.Combine(packages, EfTools.Id, version) : null
            : Path.Combine(Path.GetDirectoryName(Where)!, ".store", EfTools.Id, version, EfTools.Id, version);
        string? efDll = package is null ? null : Path.Combine([package, .. inside]);
        return efDll is not null && File.Exists(efDll) ? efDll : null;
    }

    /// <summary>The tool's major version; 0 when its version does not read.</summary>
    public int Major => int.TryParse(Version.Split('.')[0], out int major) ? major : 0;
}

/// <summary>Finds a project's <c>dotnet ef</c> as dotnet finds it (a local tool manifest from its folder up, else the
/// person's global tool), and writes the local tool manifest Passenger makes for one.</summary>
public static class EfTools
{
    /// <summary>The tool's package and command.</summary>
    public const string Id = "dotnet-ef";

    /// <summary>The project's tool from its folder: the local one, else the global one; null with neither.</summary>
    public static EfTool? Find(string folder) => Local(folder) ?? Global();

    /// <summary>The local tool a manifest from the folder up names; null with none.</summary>
    public static EfTool? Local(string folder)
    {
        foreach (string manifest in Manifests(folder))
        {
            if (Read(manifest) is not { } read)
            {
                continue;
            }
            if (read["tools"] is JsonObject tools
                && tools.FirstOrDefault(t => t.Key.Equals(Id, StringComparison.OrdinalIgnoreCase)).Value is JsonObject tool
                && tool["version"]?.GetValue<string>() is { Length: > 0 } version)
            {
                return new EfTool(EfToolPlace.Local, version, manifest);
            }
            if (read["isRoot"] is JsonValue root && root.TryGetValue(out bool isRoot) && isRoot)
            {
                break;
            }
        }
        return null;
    }

    /// <summary>The manifest a local tool installed from the folder goes in: the nearest one from the folder up, else null,
    /// when Passenger makes one (<see cref="NewManifest"/>).</summary>
    public static string? NearestManifest(string folder) => Manifests(folder).FirstOrDefault(m => Read(m) is not null);

    /// <summary>A manifest of no tools, as <c>dotnet new tool-manifest</c> writes it, the root of the folder's tools.</summary>
    public const string NewManifest = """
        {
          "version": 1,
          "isRoot": true,
          "tools": {}
        }

        """;

    /// <summary>The person's global tool, from their tools folder under the CLI's home (<see cref="Dotnet.CliHome"/>); null
    /// with none.</summary>
    public static EfTool? Global()
    {
        if (Dotnet.CliHome() is not { } home)
        {
            return null;
        }
        string tools = Path.Combine(home, ".dotnet", "tools");
        string program = Path.Combine(tools, OperatingSystem.IsWindows() ? $"{Id}.exe" : Id);
        string store = Path.Combine(tools, ".store", Id);
        if (!Programs.Runs(program) || !Directory.Exists(store))
        {
            return null;
        }
        return VersionOrder.Newest(Directory.EnumerateDirectories(store)) is { } newest ? new EfTool(EfToolPlace.Global, Path.GetFileName(newest), program) : null;
    }

    /// <summary>Whether the tool's package at a version is in the package cache the folder's restores use, where it may be
    /// asked of the disk (<paramref name="places"/>), so restoring the folder's local tools reaches no feed.</summary>
    public static bool Cached(string version, string folder, PackagePlaces places) =>
        places.CacheOf(folder) is { } packages && File.Exists(Path.Combine(packages, Id, version.ToLowerInvariant(), $"{Id}.{version.ToLowerInvariant()}.nupkg"));

    /// <summary>Each folder's manifests from the folder up, nearest first, as dotnet looks for them, in the person's folders
    /// alone (<see cref="FoldersUp"/>): a tool another user's manifest names is none of the project's.</summary>
    private static IEnumerable<string> Manifests(string folder)
    {
        foreach (string at in FoldersUp.From(folder))
        {
            foreach (string named in new[] { Path.Combine(".config", "dotnet-tools.json"), "dotnet-tools.json" })
            {
                if (FoldersUp.Found(at, named) is { } manifest && File.Exists(manifest))
                {
                    yield return manifest;
                }
            }
        }
    }

    private static JsonObject? Read(string manifest)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(manifest), documentOptions: LenientJson.Document) as JsonObject;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // A manifest that does not read names no tool; dotnet says so itself if it is run.
            return null;
        }
    }
}
