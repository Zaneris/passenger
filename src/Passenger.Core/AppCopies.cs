using System.Reflection;
using System.Text.Json;

namespace Passenger.Core;

/// <summary>What a helper the app carries takes from the app beside it in place of a copy of its own: each file its
/// .deps.json names that its folder lacks, its build having left it out as the same as the app's (Passenger.App.csproj's
/// TakeAppCopies), found at the same place in the folder the helper host runs from. An assembly by its name, a satellite by
/// its culture and name, a native library by the names an import gives it. Framework-free, linked into the helper host
/// and the previewers, so it answers only what the helper's own .deps.json names.</summary>
public sealed class AppCopies
{
    /// <summary>The AppContext data naming the app's folder, which the helper host gives the helper it runs.</summary>
    public const string FolderData = "Passenger.AppCopies.Folder";

    /// <summary>A helper that takes nothing from the app.</summary>
    public static AppCopies None { get; } = new(new Dictionary<string, string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal));

    private static readonly Lazy<AppCopies> given = new(Read);

    private readonly IReadOnlyDictionary<string, string> assemblies;
    private readonly IReadOnlyDictionary<string, string> natives;

    private AppCopies(IReadOnlyDictionary<string, string> assemblies, IReadOnlyDictionary<string, string> natives)
    {
        this.assemblies = assemblies;
        this.natives = natives;
    }

    /// <summary>The copies of the helper this process runs, as its host gave them; none where no helper host started it.</summary>
    public static AppCopies Given => given.Value;

    /// <summary>What the helper whose .deps.json is <paramref name="deps"/> takes from the app in <paramref name="appFolder"/>:
    /// each file it names that is missing beside it and there at the same place in the app's folder.</summary>
    public static AppCopies Of(string deps, string appFolder)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(deps))!;
        Dictionary<string, string> assemblies = new(StringComparer.Ordinal);
        Dictionary<string, string> natives = new(StringComparer.Ordinal);
        try
        {
            using FileStream stream = File.OpenRead(deps);
            using JsonDocument read = JsonDocument.Parse(stream, LenientJson.Document);
            JsonElement? targets = JsonMembers.Object(read.RootElement, "targets");
            foreach (JsonProperty target in JsonMembers.Properties(read.RootElement, "targets"))
            {
                foreach (JsonProperty library in JsonMembers.Properties(targets, target.Name))
                {
                    foreach (JsonProperty asset in JsonMembers.Properties(library.Value, "runtime"))
                    {
                        Take(assemblies, Path.GetFileNameWithoutExtension(asset.Name), LocalPath(asset));
                    }
                    foreach (JsonProperty asset in JsonMembers.Properties(library.Value, "resources"))
                    {
                        Take(assemblies, $"{JsonMembers.Text(asset.Value, "locale")}/{Path.GetFileNameWithoutExtension(asset.Name)}", asset.Name);
                    }
                    foreach (JsonProperty asset in JsonMembers.Properties(library.Value, "native"))
                    {
                        string local = LocalPath(asset);
                        string stem = Path.GetFileNameWithoutExtension(local);
                        foreach (string name in (string[])[Path.GetFileName(local), stem, stem.StartsWith("lib", StringComparison.Ordinal) ? stem[3..] : "lib" + stem])
                        {
                            Take(natives, name, local);
                        }
                    }
                }
            }
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException)
        {
            return None;
        }
        return new AppCopies(assemblies, natives);

        void Take(Dictionary<string, string> into, string key, string local)
        {
            if (!File.Exists(Path.Combine(folder, local)) && Path.Combine(appFolder, local) is var app && File.Exists(app))
            {
                into.TryAdd(key, app);
            }
        }
    }

    /// <summary>Where the app holds an assembly the helper took from it; null for one the helper carries or names not.</summary>
    public string? Assembly(AssemblyName wanted) =>
        wanted.Name is { } name && assemblies.TryGetValue(string.IsNullOrEmpty(wanted.CultureName) ? name : $"{wanted.CultureName}/{name}", out string? path) ? path : null;

    /// <summary>Where the app holds a native library the helper took from it, by the name an import gives; null otherwise.</summary>
    public string? Native(string library) =>
        natives.TryGetValue(library, out string? path) || natives.TryGetValue(Path.GetFileNameWithoutExtension(library), out path) ? path : null;

    /// <summary>Where a runtime or native asset lies below the helper's folder: its localPath, else a runtime-specific asset's
    /// own path and any other's name, as the host places them.</summary>
    private static string LocalPath(JsonProperty asset) =>
        JsonMembers.Text(asset.Value, "localPath") ?? (asset.Name.StartsWith("runtimes/", StringComparison.Ordinal) ? asset.Name : Path.GetFileName(asset.Name));

    private static AppCopies Read() =>
        AppContext.GetData(FolderData) is string { Length: > 0 } app && AppContext.GetData("APP_CONTEXT_DEPS_FILES") is string { Length: > 0 } deps
            ? Of(deps.Split(';', StringSplitOptions.RemoveEmptyEntries)[0], app)
            : None;
}
