using System.Text.Json.Nodes;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Host;

namespace Passenger.App.Workspace;

/// <summary>A folder's projects as MSBuild last evaluated them, kept in the folder's place in the store, so the folder
/// opens on them before any is evaluated again: each with what its evaluation read (the project file, its imports
/// outside the SDK and package folders, the folders its wildcards walked, each as it was), so one whose inputs changed
/// since is evaluated again and the rest are not; and the SDK they were evaluated with, a change of which evaluates
/// them all.</summary>
public sealed record ProjectModelCache : IStateDocument<ProjectModelCache>
{
    public static bool IsSnapshot => true;

    /// <summary>The folder of the SDK whose MSBuild evaluated them.</summary>
    public string? Sdk { get; init; }

    /// <summary>What each project's evaluation was given, as a key (<see cref="ProjectModels.GivenOf"/>), by its path: an
    /// evaluation stands only for a project given the same, as its solution and configuration give it now.</summary>
    public IReadOnlyDictionary<string, string> Given { get; init; } = new Dictionary<string, string>();

    /// <summary>Each project's evaluation, complete, by its path.</summary>
    public IReadOnlyDictionary<string, EvaluatedProject> Projects { get; init; } = new Dictionary<string, EvaluatedProject>();

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned, ForgetWindowsTargeted, ForgetAll, ForgetUncarried, ForgetUnpublishable, ForgetAll,
        ForgetUnrestored, ForgetUndefined, ForgetUnversioned, ForgetUnserved, ForgetUncentral, ForgetGodotless,
        ForgetUnfoldered, ForgetUnbundled, ForgetGodotFoldered, ForgetUnconfigured, ForgetUndeclared, ForgetFunctionless, ForgetUnshared,
        ForgetMauiless, ForgetUnassembled, ForgetUnanalyzed, ForgetFeatures, ForgetIncapable, ForgetUnpinned, ForgetWindowsTargeted, ForgetUnpinned, ForgetUnsystemed, ForgetUnkinded, ForgetUnkinded, ForgetUnfiled, ForgetToolless];

    /// <summary>The evaluations of projects holding a file a custom tool makes code of, kept before they carried which tool.</summary>
    private static void ForgetToolless(JsonObject document) => Forget(document, kept => kept["items"] is JsonArray items
        && items.Any(i => Path.GetExtension(Text(i?["path"]))?.ToLowerInvariant() is ".settings" or ".resx" or ".xsd" or ".tt"));

    /// <summary>The evaluations of database projects, kept before they carried their own kinds of files.</summary>
    private static void ForgetUnfiled(JsonObject document) => Forget(document, kept => Text(kept["path"]) is { } path && DatabaseProjects.Is(path));

    /// <summary>The evaluations of .NET Framework's projects, kept before they carried the kinds a project names, by which an
    /// ASP.NET app is told from a library, and again before the packages its packages.config lists, by which tests are found.</summary>
    private static void ForgetUnkinded(JsonObject document) => Forget(document, kept => kept["targetFrameworks"] is JsonArray frameworks
        && frameworks.Any(f => Text(f) is { } framework && FrameworkNames.IsNetFramework(framework)));

    /// <summary>The evaluations of projects under central package management, kept before they carried its versions and
    /// whether it pins what comes only through others, and again before each version said where it is written and whether the
    /// framework decides it, by which the NuGet window moves one.</summary>
    private static void ForgetUnpinned(JsonObject document) => Forget(document, kept =>
        kept["properties"] is JsonObject properties && properties.ContainsKey(CarriedProperties.ManagePackageVersionsCentrally));

    /// <summary>Every evaluation, kept before they carried a project's capabilities and whether its restore succeeded, by
    /// which New Item tells a template dotnet new refuses in it.</summary>
    private static void ForgetIncapable(JsonObject document) => document.Remove("projects");

    /// <summary>Every evaluation, kept before they carried the feature files a project's Reqnroll or SpecFlow generator
    /// takes, by which a feature's steps bind in the projects that compile it.</summary>
    private static void ForgetFeatures(JsonObject document) => document.Remove("projects");

    /// <summary>The evaluations of projects referencing others, kept before they carried which of those their compiler loads
    /// as analyzers and generators, whose builds older than their sources the projects using them say, are evaluated again.</summary>
    private static void ForgetUnanalyzed(JsonObject document) => Forget(document, kept => kept["dependencies"] is JsonArray frameworks
        && frameworks.Any(f => f?["projects"] is JsonArray { Count: > 0 }));

    /// <summary>Every evaluation, kept before they carried the assemblies a project references by themselves, which its
    /// Dependencies list and Add Reference offers to take out.</summary>
    private static void ForgetUnassembled(JsonObject document) => document.Remove("projects");

    /// <summary>The evaluations of projects that target a platform, kept before they carried UseMaui, by which a .NET MAUI
    /// app is told from another platform's app, are evaluated again.</summary>
    private static void ForgetMauiless(JsonObject document) => Forget(document, kept => kept["targetFrameworks"] is JsonArray frameworks
        && frameworks.Any(f => Text(f) is { } framework && FrameworkNames.PlatformOf(framework) is not null));

    /// <summary>The evaluations of projects importing a shared project's items, kept before each item said whether a shared
    /// project brings it in, by which the shared files show under the shared project rather than among the project's own.</summary>
    private static void ForgetUnshared(JsonObject document) => Forget(document, kept => kept["inputs"] is JsonArray inputs
        && inputs.Any(i => Text(i?["path"])?.EndsWith(EvaluatedItem.SharedItemsExtension, StringComparison.OrdinalIgnoreCase) == true));

    /// <summary>Every evaluation, kept before they carried the Azure Functions version a Functions app sets, by which func
    /// runs it.</summary>
    private static void ForgetFunctionless(JsonObject document) => document.Remove("projects");

    /// <summary>Every evaluation, kept before they carried the configurations and platforms a project declares, which a
    /// folder with no solution chooses its builds' from.</summary>
    private static void ForgetUndeclared(JsonObject document) => document.Remove("projects");

    /// <summary>Every evaluation, kept before they stamped the .editorconfig and .globalconfig files looked for over a
    /// project's sources, whose coming or going since would leave the language server loading the project as it was.</summary>
    private static void ForgetUnconfigured(JsonObject document) => document.Remove("projects");

    /// <summary>The evaluations of projects naming a Godot folder, kept before they carried whether Godot.NET.Sdk builds a
    /// project, by which Godot runs only its game and a plain .NET project naming one runs as itself, are evaluated again.</summary>
    private static void ForgetGodotFoldered(JsonObject document) =>
        Forget(document, kept => kept["properties"] is JsonObject properties && properties.ContainsKey(CarriedProperties.GodotProjectDir));

    /// <summary>Every evaluation, kept before they carried a project's package id, by which its CSS isolation bundle is known
    /// from a stylesheet that happens to be named like one.</summary>
    private static void ForgetUnbundled(JsonObject document) => document.Remove("projects");

    /// <summary>Every evaluation, kept before they carried the package folders a project's restore resolved, whose files
    /// an editor opens read-only.</summary>
    private static void ForgetUnfoldered(JsonObject document) => document.Remove("projects");

    /// <summary>Every evaluation, kept before they carried the Godot project Godot.NET.Sdk builds a project for, by which
    /// it has its game's and editor's run configurations.</summary>
    private static void ForgetGodotless(JsonObject document) => document.Remove("projects");

    /// <summary>Every evaluation, kept before they carried the Directory.Packages.props a package change writes.</summary>
    private static void ForgetUncentral(JsonObject document) => document.Remove("projects");

    /// <summary>The evaluations kept before they carried the system and processor a project's program runs as here, by which
    /// its packages with no native library for it are found.</summary>
    private static void ForgetUnsystemed(JsonObject document) => Forget(document, kept =>
        kept["properties"] is not JsonObject properties || !properties.ContainsKey(MSBuildNames.NETCoreSdkRuntimeIdentifier));

    /// <summary>Every evaluation, kept before they carried whether a web SDK builds the project, by which its wwwroot shows
    /// as its web root.</summary>
    private static void ForgetUnserved(JsonObject document) => document.Remove("projects");

    /// <summary>Every evaluation, kept before they carried each framework's C# version, which its C# files are parsed with.</summary>
    private static void ForgetUnversioned(JsonObject document) => document.Remove("projects");

    /// <summary>Every evaluation, kept before they carried each framework's preprocessor symbols, which its C# files are
    /// parsed with.</summary>
    private static void ForgetUndefined(JsonObject document) => document.Remove("projects");

    /// <summary>Every evaluation, kept before they carried where a project's restore and build output are, by which its XAML
    /// finds its packages and its preview its build.</summary>
    private static void ForgetUnrestored(JsonObject document) => document.Remove("projects");

    /// <summary>Every evaluation, kept before they carried IsPublishable, by which Publish offers a library that asks for it.</summary>
    private static void ForgetUnpublishable(JsonObject document) => document.Remove("projects");

    /// <summary>Every evaluation, kept before they stamped the Directory.Build.props, .targets and Directory.Packages.props
    /// MSBuild looks for above a project and the props and targets a restore writes, which may have come since unseen.</summary>
    private static void ForgetAll(JsonObject document) => document.Remove("projects");

    /// <summary>Every evaluation, kept before they carried the properties a project's container run configurations are found
    /// by (<see cref="CarriedProperties"/>): shown from the cache, such a project would have none until it changed.</summary>
    private static void ForgetUncarried(JsonObject document) => document.Remove("projects");

    /// <summary>The evaluations of projects that target Windows, kept before they said which frameworks they reference
    /// (whether one runs only on Windows), and again before they carried the options they give their runtime (a Windows
    /// Forms layout's), are evaluated again.</summary>
    private static void ForgetWindowsTargeted(JsonObject document) => Forget(document, kept => kept["targetFrameworks"] is JsonArray frameworks
        && frameworks.Any(f => Text(f) is { } framework && FrameworkNames.PlatformOf(framework) == FrameworkNames.Windows));

    /// <summary>A step of a folder's kept projects (evaluated or built) taking out each one whose kept entry
    /// <paramref name="stale"/> finds was kept before what it now needs, so it is evaluated or built again.</summary>
    internal static void Forget(JsonObject document, Func<JsonNode, bool> stale)
    {
        if (document["projects"] is not JsonObject projects)
        {
            return;
        }
        foreach (string path in projects.Where(p => p.Value is { } kept && stale(kept)).Select(p => p.Key).ToList())
        {
            projects.Remove(path);
        }
    }

    /// <summary>A kept value's text; null where it is none.</summary>
    internal static string? Text(JsonNode? kept) =>
        kept is JsonValue value && value.GetValueKind() == System.Text.Json.JsonValueKind.String ? value.GetValue<string>() : null;

    /// <summary>An entry left out that has no path, or is not complete (a multi-targeted project's outer evaluation alone).</summary>
    public ProjectModelCache Clamped() => this with
    {
        Projects = (Projects ?? new Dictionary<string, EvaluatedProject>()).Where(p => p.Value is { Path.Length: > 0, Complete: true }).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
        Given = new Dictionary<string, string>(Given ?? new Dictionary<string, string>(), StringComparer.Ordinal),
    };
}
